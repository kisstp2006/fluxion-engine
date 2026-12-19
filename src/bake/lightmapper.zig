// SPDX-License-Identifier: MIT OR Apache-2.0

//! The lightmap baker: the light from everywhere on a world's still meshes,
//! worked out by tracing rays, into a picture of their lightmap UVs side by
//! side, and a grid of probes for the meshes that move.
//!
//! It is given plain numbers - triangles in the world, their materials and
//! pictures, the lights and the sky - and gives back plain numbers. The
//! engine gathers them from its world and keeps what comes back as a
//! `.lightmap` (`render/lightmap_bake.zig`). It is built for speed whatever
//! the engine is built as, since tracing rays is nearly all it does.
//!
//! Light is counted as the engine's shader counts it: a surface of albedo
//! `a` lit by `E` shows `a * E`, a light of colour `c` falling at `n . l`
//! lights it by `c * (n . l)`, and the sky lights an open floor by its
//! colour. What a texel holds is that `E`: the sky's light, the lights'
//! own on it where they are baked whole, and every light bounced to it.

const std = @import("std");
const builtin = @import("builtin");
const testing = std.testing;
const Allocator = std.mem.Allocator;

pub const bvh = @import("bvh.zig");
const Vec3 = bvh.Vec3;
const dot = bvh.dot;
const cross = bvh.cross;
const length = bvh.length;
const normalize = bvh.normalize;
const splat = bvh.splat;
const vec = bvh.vec;

/// A picture a material or a light reads: four bytes a texel, its colours
/// as they are stored (sRGB), its top row first.
pub const Image = struct {
    width: u32,
    height: u32,
    pixels: []const u8,
};

pub const Material = struct {
    /// Linear, times its picture's where it has one: what a bounce keeps
    /// of the light.
    albedo: [3]f32 = .{ 1, 1, 1 },
    albedo_image: ?u32 = null,
    /// Linear, its energy counted in, times its picture's: what it gives off.
    emission: [3]f32 = .{ 0, 0, 0 },
    emission_image: ?u32 = null,
    /// When positive, add the picture times this energy to `emission`
    /// instead of multiplying it into the colour, as the renderer does.
    emission_image_energy: f32 = 0,
    /// Its picture's alpha times this under `cut` is not there: a hole a
    /// ray passes through. Null for a material with none.
    alpha: f32 = 1,
    cut: ?f32 = null,
    /// Whether its back is a side of its own; a back that is not is the
    /// inside of something, and dark.
    two_sided: bool = false,
};

/// A mesh baked: the triangles that name it make it.
pub const Instance = struct {
    /// Whether it has a place in the lightmap: one with lightmap UVs. One
    /// without still stands in the light's way and bounces it.
    lit: bool,
    /// How many texels across its lightmap UVs need at least: what keeps
    /// their charts apart.
    least_texels: u32,
    /// How many times `Settings.texels_per_unit` it is baked with.
    scale: f32 = 1,
};

/// One triangle, in the world.
pub const Triangle = struct {
    positions: [3][3]f32,
    normals: [3][3]f32,
    uvs: [3][2]f32,
    lightmap_uvs: [3][2]f32,
    instance: u32,
    material: u32,
};

/// The nearest a lamp's light is counted from, whatever its size: nearer,
/// a light that falls off with the distance would grow without end, and a
/// wall beside a bulb be lit hundreds of times over. The renderer counts
/// from the same, so what is baked and what is drawn agree.
pub const least_lamp_distance: f32 = 0.05;

/// The nearest a lamp `size` across is counted from: its middle is inside
/// it, and nothing is lit from nearer than its edge.
pub fn lampNear(size: f32) f32 {
    return @max(size * 0.5, least_lamp_distance);
}

/// How much of a lamp's light reaches `d` from it, by its range.
pub fn lampFade(light: Light, d: f32) f32 {
    if (light.by_distance) {
        var near = d / light.range;
        near = near * near;
        near = @max(1 - near * near, 0);
        return near * near * std.math.pow(f32, @max(d, lampNear(light.size)), -light.attenuation);
    }
    return std.math.pow(f32, @max(1 - d / light.range, 0), light.attenuation);
}

/// How much of a spot light's light is left `cosine` from its way, by its
/// cone.
pub fn coneFade(light: Light, cosine: f32) f32 {
    if (light.by_distance) {
        const rim = @max((1 - @max(cosine, light.cone)) / @max(1 - light.cone, 0.0001), 0.0001);
        return 1 - std.math.pow(f32, rim, light.cone_attenuation);
    }
    const t = std.math.clamp((cosine - light.cone) / @max(1 - light.cone, 0.0001), 0, 1);
    return std.math.pow(f32, t, light.cone_attenuation);
}

/// How much of a whole sky of a rectangle a surface facing `n` sees, `to` its
/// middle from the surface and half of it `across` and `along`: as the
/// shader's `rectLamp` works out what a surface scatters of it. Near it, its
/// edges summed, cut at the surface's horizon; far off, what a disc of its
/// area gives; between, the two mixed, so no ring shows where one ends.
fn rectScattered(to: Vec3, across: Vec3, along: Vec3, n: Vec3) f32 {
    const far = dot(to, to) / (dot(across, across) + dot(along, along));
    var seen: f32 = 0;
    if (far > 16) seen = @max(dot(n, rectFlow(to, across, along)), 0);
    if (far < 36) {
        const b = basisOf(n);
        const corners = [4]Vec3{ to - across - along, to + across - along, to + across + along, to - across + along };
        const t = std.math.clamp((far - 16) / 20, 0, 1);
        const by = t * t * (3 - 2 * t);
        seen = rectSeen(corners, b[0], b[1], n) * (1 - by) + seen * by;
    }
    return seen;
}

/// What an edge of a polygon, from `a` to `b` round the sphere, adds to what
/// the polygon gives a surface: the shader's `edgeFlow`, Hill and Heitz's fit.
fn edgeFlow(a: Vec3, b: Vec3) Vec3 {
    const x = dot(a, b);
    const y = @abs(x);
    const top = 0.8543985 + (0.4965155 + 0.0145206 * y) * y;
    const under = 3.4175940 + (4.1616724 + y) * y;
    const v = top / under;
    const part = if (x > 0) v else 0.5 / @sqrt(@max(1 - x * x, 0.0000001)) - v;
    return cross(a, b) * splat(part);
}

/// The shader's `rectFlow`: a way pointing at the light a rectangle gives,
/// whose length is the share of a whole sky of it a surface facing that way
/// gets. Far from it, what a disc of its area gives.
fn rectFlow(to: Vec3, across: Vec3, along: Vec3) Vec3 {
    const far = dot(to, to);
    if (far > 16 * (dot(across, across) + dot(along, along))) {
        const facing = cross(across, along) * splat(1.27323954);
        return to * splat(@abs(dot(to, facing)) / (far * (far + length(facing))));
    }
    const a = normalize(to - across - along);
    const b = normalize(to + across - along);
    const c = normalize(to + across + along);
    const d = normalize(to - across + along);
    return edgeFlow(a, b) + edgeFlow(b, c) + edgeFlow(c, d) + edgeFlow(d, a);
}

/// Where the arc from `a` to `b` crosses the horizon, in a space whose `z` is
/// up: the shader's `rectCut`.
fn rectCut(a: Vec3, b: Vec3) Vec3 {
    return normalize(a * splat(-b[2]) + b * splat(a[2]));
}

/// What an edge gives of it over the horizon, `z` up: the shader's
/// `rectEdgeOver`.
fn rectEdgeOver(a: Vec3, b: Vec3) f32 {
    if (a[2] <= 0 and b[2] <= 0) return 0;
    if (a[2] <= 0) return edgeFlow(rectCut(b, a), b)[2];
    if (b[2] <= 0) return edgeFlow(a, rectCut(a, b))[2];
    return edgeFlow(a, b)[2];
}

/// How a surface whose up is `z` sees the rectangle with the `corners`, from
/// here, as a share of a whole sky of it: the shader's `rectSeen`, the edges
/// over its horizon and the arc of the horizon between where they go under
/// and where they come back.
fn rectSeen(corners: [4]Vec3, x: Vec3, y: Vec3, z: Vec3) f32 {
    var c: [4]Vec3 = undefined;
    for (corners, 0..) |corner, i| c[i] = normalize(Vec3{ dot(corner, x), dot(corner, y), dot(corner, z) });
    var sum = rectEdgeOver(c[0], c[1]) + rectEdgeOver(c[1], c[2]) + rectEdgeOver(c[2], c[3]) + rectEdgeOver(c[3], c[0]);
    const highest = @max(@max(c[0][2], c[1][2]), @max(c[2][2], c[3][2]));
    const lowest = @min(@min(c[0][2], c[1][2]), @min(c[2][2], c[3][2]));
    if (highest > 0 and lowest <= 0) {
        var gone: Vec3 = .{ 1, 0, 0 };
        var back: Vec3 = .{ 1, 0, 0 };
        for (0..4) |i| {
            const a = c[i];
            const b = c[(i + 1) % 4];
            if (a[2] > 0 and b[2] <= 0) gone = rectCut(a, b);
            if (b[2] > 0 and a[2] <= 0) back = rectCut(b, a);
        }
        sum += edgeFlow(gone, back)[2];
    }
    return @max(sum, 0);
}

pub const Light = struct {
    kind: Kind,
    /// Where a lamp is.
    position: [3]f32 = .{ 0, 0, 0 },
    /// Toward a sun; the way a spot light shines.
    direction: [3]f32 = .{ 0, -1, 0 },
    /// Linear, its energy counted in.
    color: [3]f32,
    range: f32 = 0,
    attenuation: f32 = 1,
    /// The cosine of a spot light's edge, and how it fades toward it.
    cone: f32 = -1,
    cone_attenuation: f32 = 1,
    /// Whether it falls off with the distance - `attenuation` the power -
    /// rather than toward its range: see the engine's `Falloff`.
    by_distance: bool = false,
    /// How big a lamp is across, in units; how wide a sun looks, in radians.
    size: f32 = 0,
    /// Half an area light across and half up, in units: it faces along
    /// `direction`, and `up` is its up.
    halves: [2]f32 = .{ 0, 0 },
    /// A cookie's top, and how wide a spot light's is: the tangent of half
    /// its cone.
    up: [3]f32 = .{ 0, 1, 0 },
    spread: f32 = 1,
    cookie: ?u32 = null,
    /// Whether its own light on a texel is baked; its light bounced always
    /// is. A light baked whole is not drawn over the lightmap.
    direct: bool,

    pub const Kind = enum { sun, point, spot, area };
};

pub const Scene = struct {
    triangles: []const Triangle,
    instances: []const Instance,
    materials: []const Material,
    images: []const Image,
    lights: []const Light,
    /// The probe volumes baked with it: see `bakeVolume`.
    volumes: []const VolumeGrid = &.{},
    /// The lights whose sight from each volume ray's end is kept - every
    /// one, those whose light is not baked and those dark now as well, so
    /// that one lit later lights the volume - the first `volume_lights`.
    volume_lights: []const Light = &.{},
};

pub const Settings = struct {
    /// How many texels a unit of surface has, across.
    texels_per_unit: f32 = 8,
    /// The most texels the lightmap is across.
    max_size: u32 = 2048,
    /// How many times light bounces.
    bounces: u32 = 3,
    /// How many rays a texel sends for the light bounced to it.
    rays: u32 = 64,
    /// How many rays a light that has a size is looked at with.
    light_rays: u32 = 16,
    denoise: bool = true,
    /// How far apart the probes are.
    probe_spacing: f32 = 2,
    /// The light of the sky, where a ray meets nothing.
    sky: [3]f32 = .{ 0, 0, 0 },
    seed: u64 = 0x5EED,
    /// How many threads to bake on, the calling one counted; nought for
    /// one a core.
    threads: u32 = 0,
};

/// What was baked.
pub const Result = struct {
    width: u32,
    height: u32,
    /// Linear light, red, green and blue a texel, its top row first.
    pixels: [][3]f32,
    /// Each instance's place in the picture: its lightmap UVs times `x`
    /// and `y`, moved by `z` and `w`. Nought for one not in it.
    places: [][4]f32,
    /// How much of `Settings.texels_per_unit` every instance was given: one
    /// where all of them fit at it, less where the picture, at its
    /// `max_size`, held them only smaller - and a shadow narrower than a
    /// texel then is lost. How many were cut further, to the picture's
    /// side, being larger than it at that; and how many with lightmap UVs
    /// did not fit at all, and have no place.
    density: f32 = 1,
    cut: u32 = 0,
    left_out: u32 = 0,
    probes: Probes,
    /// The scene's probe volumes, in its order.
    volumes: []Volume = &.{},

    pub fn deinit(self: *Result, gpa: Allocator) void {
        gpa.free(self.pixels);
        gpa.free(self.places);
        self.probes.deinit(gpa);
        for (self.volumes) |*volume| volume.deinit(gpa);
        gpa.free(self.volumes);
        self.* = undefined;
    }
};

/// A grid of probes: the light from everywhere at each, as twelve numbers.
pub const Probes = struct {
    /// Where the first is, how far apart they are, and how many each way.
    origin: [3]f32 = .{ 0, 0, 0 },
    spacing: f32 = 1,
    counts: [3]u32 = .{ 0, 0, 0 },
    /// `x` fastest, then `y`, then `z`: red, green and blue, each how lit a
    /// surface facing `n` is as `c0 + c1 n.x + c2 n.y + c3 n.z`.
    samples: [][12]f32 = &.{},
    /// Whether each is in the open; one inside something is not read.
    valid: []bool = &.{},
    /// How much of the first sun reaches each, nought hidden and 255 lit:
    /// its shadow on what moves, baked. Empty where none was baked.
    sun: []u8 = &.{},

    pub fn deinit(self: *Probes, gpa: Allocator) void {
        gpa.free(self.samples);
        gpa.free(self.valid);
        gpa.free(self.sun);
        self.* = .{};
    }
};

pub const Stage = enum(u8) { preparing, lighting, finishing, probes, done };

pub const Progress = struct {
    stage: Stage,
    done: u64,
    total: u64,
};

/// How a bake is followed and stopped from another thread.
pub const Control = struct {
    stage: std.atomic.Value(u8) = .init(@backingInt(Stage.preparing)),
    done: std.atomic.Value(u64) = .init(0),
    total: std.atomic.Value(u64) = .init(0),
    cancelled: std.atomic.Value(bool) = .init(false),

    pub fn progress(self: *const Control) Progress {
        return .{
            .stage = @fromBackingInt(self.stage.load(.acquire)),
            .done = self.done.load(.acquire),
            .total = self.total.load(.acquire),
        };
    }

    fn begin(self: *Control, stage: Stage, total: u64) void {
        self.done.store(0, .release);
        self.total.store(total, .release);
        self.stage.store(@backingInt(stage), .release);
    }
};

/// A bake on a thread of its own, from `start` to `finish`.
pub const Bake = struct {
    gpa: Allocator,
    scene: Scene,
    settings: Settings,
    control: Control = .{},
    thread: ?std.Thread = null,
    finished: std.atomic.Value(bool) = .init(false),
    outcome: (Allocator.Error || error{Cancelled})!Result = error.Cancelled,

    /// Start baking `scene`, which must stay as it is until `finish`. The
    /// work goes on threads of its own; without threads it is done here.
    pub fn start(gpa: Allocator, scene: Scene, settings: Settings) (Allocator.Error || std.Thread.SpawnError)!*Bake {
        const self = try gpa.create(Bake);
        errdefer gpa.destroy(self);
        self.* = .{ .gpa = gpa, .scene = scene, .settings = settings };
        if (builtin.single_threaded) {
            run(self);
        } else {
            self.thread = try std.Thread.spawn(.{}, run, .{self});
        }
        return self;
    }

    fn run(self: *Bake) void {
        self.outcome = bake(self.gpa, self.scene, self.settings, &self.control);
        self.control.stage.store(@backingInt(Stage.done), .release);
        self.finished.store(true, .release);
    }

    pub fn progress(self: *const Bake) Progress {
        return self.control.progress();
    }

    /// Ask it to stop: `finish` then says `error.Cancelled`.
    pub fn cancel(self: *Bake) void {
        self.control.cancelled.store(true, .release);
    }

    pub fn isFinished(self: *const Bake) bool {
        return self.finished.load(.acquire);
    }

    /// Wait for it, and let it go: what it baked, the caller's.
    pub fn finish(self: *Bake) (Allocator.Error || error{Cancelled})!Result {
        if (!builtin.single_threaded) if (self.thread) |thread| thread.join();
        const outcome = self.outcome;
        self.gpa.destroy(self);
        return outcome;
    }
};

/// Bake `scene` on this thread and as many more as `settings` says,
/// following `control`.
pub fn bake(gpa: Allocator, scene: Scene, settings: Settings, control: *Control) (Allocator.Error || error{Cancelled})!Result {
    var world = try World.init(gpa, scene, settings);
    defer world.deinit(gpa);
    if (control.cancelled.load(.acquire)) return error.Cancelled;

    var atlas = try Atlas.init(gpa, &world, settings);
    defer atlas.deinit(gpa);

    // Each texel's light: what falls straight on it, and what is bounced.
    control.begin(.lighting, atlas.texels.items.len);
    const direct = try gpa.alloc(Vec3, atlas.texels.items.len);
    defer gpa.free(direct);
    const bounced = try gpa.alloc(Vec3, atlas.texels.items.len);
    defer gpa.free(bounced);
    const inside = try gpa.alloc(bool, atlas.texels.items.len);
    defer gpa.free(inside);
    {
        var job: TexelJob = .{ .world = &world, .atlas = &atlas, .direct = direct, .bounced = bounced, .inside = inside };
        parallel(TexelJob, &job, atlas.texels.items.len, settings.threads, control);
    }
    if (control.cancelled.load(.acquire)) return error.Cancelled;

    control.begin(.finishing, 1);
    if (settings.denoise) try denoise(gpa, &atlas, bounced, inside);
    const pixels = try gpa.alloc([3]f32, @as(usize, atlas.size) * atlas.size);
    errdefer gpa.free(pixels);
    try atlas.fill(gpa, pixels, direct, bounced, inside);
    control.done.store(1, .release);

    var probes = try bakeProbes(gpa, &world, settings, control);
    errdefer probes.deinit(gpa);
    if (control.cancelled.load(.acquire)) return error.Cancelled;

    const volumes = try gpa.alloc(Volume, scene.volumes.len);
    var made: usize = 0;
    errdefer {
        for (volumes[0..made]) |*volume| volume.deinit(gpa);
        gpa.free(volumes);
    }
    for (scene.volumes) |grid| {
        volumes[made] = try bakeVolumeIn(gpa, &world, settings, grid, scene.volume_lights, control);
        made += 1;
    }

    const places = try gpa.alloc([4]f32, scene.instances.len);
    errdefer gpa.free(places);
    const size: f32 = @floatFromInt(atlas.size);
    for (places, atlas.rects) |*place, rect| {
        place.* = if (rect.size == 0) @splat(0) else .{
            // The end UVs land at texel centres, so bilinear filtering
            // never takes the neighbouring instance's light at an edge.
            @as(f32, @floatFromInt(rect.size - 1)) / size,
            @as(f32, @floatFromInt(rect.size - 1)) / size,
            (@as(f32, @floatFromInt(rect.x)) + 0.5) / size,
            (@as(f32, @floatFromInt(rect.y)) + 0.5) / size,
        };
    }
    return .{ .width = atlas.size, .height = atlas.size, .pixels = pixels, .places = places, .probes = probes, .volumes = volumes, .density = atlas.scale, .cut = atlas.cut, .left_out = atlas.left_out };
}

// -------------------------------------------------------------------------
// The world, as rays meet it
// -------------------------------------------------------------------------

const World = struct {
    scene: Scene,
    settings: Settings,
    tree: bvh.Bvh,
    /// Each triangle's way, by its corners' order.
    faces: []Vec3,
    /// The box round everything, and how far a ray starts off a surface.
    lo: Vec3,
    hi: Vec3,
    lift: f32,

    fn init(gpa: Allocator, scene: Scene, settings: Settings) Allocator.Error!World {
        const corners = try gpa.alloc(bvh.Triangle, scene.triangles.len);
        defer gpa.free(corners);
        const faces = try gpa.alloc(Vec3, scene.triangles.len);
        errdefer gpa.free(faces);
        var lo = splat(std.math.floatMax(f32));
        var hi = splat(-std.math.floatMax(f32));
        for (scene.triangles, corners, faces) |t, *c, *f| {
            c.* = .{ vec(t.positions[0]), vec(t.positions[1]), vec(t.positions[2]) };
            f.* = normalize(cross(c[1] - c[0], c[2] - c[0]));
            for (c) |p| {
                lo = @min(lo, p);
                hi = @max(hi, p);
            }
        }
        if (scene.triangles.len == 0) {
            lo = splat(0);
            hi = splat(0);
        }
        const tree = try bvh.Bvh.build(gpa, corners);
        return .{
            .scene = scene,
            .settings = settings,
            .tree = tree,
            .faces = faces,
            .lo = lo,
            .hi = hi,
            .lift = @max(length(hi - lo) * 2e-5, 1e-4),
        };
    }

    fn deinit(self: *World, gpa: Allocator) void {
        self.tree.deinit(gpa);
        gpa.free(self.faces);
    }

    /// The filter that lets rays through the holes in what is cut.
    fn holes(self: *const World) Holes {
        return .{ .world = self };
    }

    const Holes = struct {
        world: *const World,

        pub fn keeps(self: Holes, triangle: u32, u: f32, v: f32) bool {
            const t = self.world.scene.triangles[triangle];
            const m = self.world.scene.materials[t.material];
            const cut = m.cut orelse return true;
            const image = m.albedo_image orelse return m.alpha >= cut;
            const uv = mix2(t.uvs, u, v);
            return self.world.texel(image, uv)[3] * m.alpha >= cut;
        }
    };

    /// What `image` holds at `uv`, its colour linear: the nearest texel,
    /// the picture repeating.
    fn texel(self: *const World, image: u32, uv: [2]f32) [4]f32 {
        const picture = self.scene.images[image];
        if (picture.width == 0 or picture.height == 0) return .{ 1, 1, 1, 1 };
        const w: f32 = @floatFromInt(picture.width);
        const h: f32 = @floatFromInt(picture.height);
        const fx = (uv[0] - @floor(uv[0])) * w;
        const fy = (uv[1] - @floor(uv[1])) * h;
        const x: usize = @min(@as(usize, @intFromFloat(fx)), picture.width - 1);
        const y: usize = @min(@as(usize, @intFromFloat(fy)), picture.height - 1);
        const at = (y * picture.width + x) * 4;
        const p = picture.pixels[at..][0..4];
        return .{ toLinear(p[0]), toLinear(p[1]), toLinear(p[2]), @as(f32, @floatFromInt(p[3])) / 255 };
    }

    /// What a surface keeps of the light, and gives off, where a ray met it.
    fn surfaceAt(self: *const World, hit: bvh.Hit) struct { albedo: Vec3, emission: Vec3 } {
        const t = self.scene.triangles[hit.triangle];
        const m = self.scene.materials[t.material];
        var albedo = vec(m.albedo);
        var emission = vec(m.emission);
        if (m.albedo_image != null or m.emission_image != null) {
            const uv = mix2(t.uvs, hit.u, hit.v);
            if (m.albedo_image) |image| {
                const c = self.texel(image, uv);
                albedo *= Vec3{ c[0], c[1], c[2] };
            }
            if (m.emission_image) |image| {
                const c = self.texel(image, uv);
                const picture = Vec3{ c[0], c[1], c[2] };
                if (m.emission_image_energy > 0) {
                    emission += picture * splat(m.emission_image_energy);
                } else emission *= picture;
            }
        }
        return .{ .albedo = albedo, .emission = emission };
    }

    /// The light of `light` on a surface at `p` facing `n`, as the engine's
    /// shader works it out, times how much of it is not in shadow: looked
    /// at with `rays` rays where it has a size.
    fn lightOn(self: *const World, light: Light, p: Vec3, n: Vec3, rays: u32, random: std.Random) Vec3 {
        const holes_filter = self.holes();
        switch (light.kind) {
            .sun => {
                const l = normalize(vec(light.direction));
                const facing = dot(n, l);
                if (facing <= 0) return splat(0);
                const count = if (light.size > 0) @max(rays, 1) else 1;
                var seen: f32 = 0;
                for (0..count) |_| {
                    const way = if (light.size > 0) inCone(l, light.size / 2, random) else l;
                    if (!self.tree.blocked(p, way, std.math.floatMax(f32), holes_filter)) seen += 1;
                }
                return vec(light.color) * splat(facing * seen / @as(f32, @floatFromInt(count)));
            },
            .point, .spot => {
                const place = vec(light.position);
                const to = place - p;
                const d = length(to);
                if (d >= light.range or d <= 0) return splat(0);
                const l = to / splat(d);
                const facing = dot(n, l);
                if (facing <= 0) return splat(0);
                var fade = lampFade(light, d);
                var color = vec(light.color);
                const aim = normalize(vec(light.direction));
                if (light.kind == .spot) fade *= coneFade(light, dot(-l, aim));
                if (fade <= 0) return splat(0);
                if (light.cookie) |image| color *= self.cookieAt(light, image, p, l);
                const count = if (light.size > 0) @max(rays, 1) else 1;
                var seen: f32 = 0;
                for (0..count) |_| {
                    const target = if (light.size > 0) place + inBall(random) * splat(light.size / 2) else place;
                    const toward = target - p;
                    const far = length(toward);
                    if (far <= 0) continue;
                    if (!self.tree.blocked(p, toward / splat(far), far * 0.999, holes_filter)) seen += 1;
                }
                return color * splat(facing * fade * seen / @as(f32, @floatFromInt(count)));
            },
            .area => {
                const to = vec(light.position) - p;
                const d = length(to);
                if (d >= light.range) return splat(0);
                const aim = normalize(vec(light.direction));
                // It gives light only in front of it.
                if (dot(to, aim) >= 0) return splat(0);
                const up = normalize(vec(light.up));
                const right = cross(aim, up);
                // No thinner than the engine's `AreaLight3D` makes one.
                const halves = [2]f32{ @max(light.halves[0], 0.005), @max(light.halves[1], 0.005) };
                // How much of it the surface sees, in closed form as the
                // shader's `rectLamp` has it, each point of it giving pi over
                // its area: from afar, the whole of it what a point of its
                // energy gives.
                const seen = rectScattered(to, right * splat(halves[0]), up * splat(halves[1]), n);
                if (seen <= 0) return splat(0);
                var near = d / light.range;
                near = near * near;
                near = @max(1 - near * near, 0);
                const whole = vec(light.color) * splat(seen * std.math.pi / (4 * halves[0] * halves[1]) * near * near);
                // How much of that is not in shadow, and its cookie's colour:
                // looked at from points of it, as many as the rays over the
                // surface's horizon, each counted by what it gives the surface.
                // Unshadowed and with no cookie, it is all of it, whatever the
                // rays: from points picked at random, the light a surface near
                // a large one gets would be a few near it, or none.
                const count = @max(rays, 1);
                var weights: f32 = 0;
                var through = splat(0);
                var counted: u32 = 0;
                var tries: u32 = 0;
                while (counted < count and tries < count * 4) : (tries += 1) {
                    const across = (random.float(f32) * 2 - 1) * halves[0];
                    const along = (random.float(f32) * 2 - 1) * halves[1];
                    const toward = to + right * splat(across) + up * splat(along);
                    const far = @max(length(toward), least_lamp_distance);
                    const l = toward / splat(far);
                    const facing = dot(n, l);
                    if (facing <= 0) continue;
                    counted += 1;
                    const weight = facing * @max(-dot(l, aim), 0) / (far * far);
                    weights += weight;
                    if (self.tree.blocked(p, l, far * 0.999, holes_filter)) continue;
                    var from = splat(weight);
                    if (light.cookie) |image| {
                        const c = self.texel(image, .{ std.math.clamp(0.5 + 0.5 * across / halves[0], 0.002, 0.998), std.math.clamp(0.5 - 0.5 * along / halves[1], 0.002, 0.998) });
                        from *= Vec3{ c[0], c[1], c[2] };
                    }
                    through += from;
                }
                if (weights > 0) return whole * through / splat(weights);
                // None of it found over the horizon, so little of it is: what
                // stands before its point nearest the surface says, or before
                // its middle.
                const nearest = to + right * splat(std.math.clamp(-dot(to, right), -halves[0], halves[0])) +
                    up * splat(std.math.clamp(-dot(to, up), -halves[1], halves[1]));
                for ([_]Vec3{ nearest, to }) |toward| {
                    const far = length(toward);
                    if (far <= 0 or dot(n, toward) <= 0) continue;
                    return if (self.tree.blocked(p, toward / splat(far), far * 0.999, holes_filter)) splat(0) else whole;
                }
                return whole;
            },
        }
    }

    /// Whether nothing stands between `light` - its middle - and `p`, and
    /// `p` is within its reach: whatever its colour now.
    fn sees(self: *const World, light: Light, p: Vec3) bool {
        switch (light.kind) {
            .sun => return !self.tree.blocked(p, normalize(vec(light.direction)), std.math.floatMax(f32), self.holes()),
            .point, .spot, .area => {
                const to = vec(light.position) - p;
                const d = length(to);
                if (d <= 0 or d >= light.range) return false;
                if (light.kind == .area and dot(to, normalize(vec(light.direction))) >= 0) return false;
                return !self.tree.blocked(p, to / splat(d), d * 0.999, self.holes());
            },
        }
    }

    /// A light's cookie's colour toward `p`, as the engine's shader reads
    /// it: across the cone for a spot light, all round for a point light.
    fn cookieAt(self: *const World, light: Light, image: u32, p: Vec3, l: Vec3) Vec3 {
        const place = vec(light.position);
        const aim = normalize(vec(light.direction));
        const up = normalize(vec(light.up));
        const off = p - place;
        const right = cross(aim, up);
        var uv: [2]f32 = undefined;
        if (light.kind == .spot) {
            const along = @max(dot(off, aim), 0.0001) * light.spread;
            uv = .{ 0.5 + 0.5 * dot(off, right) / along, 0.5 - 0.5 * dot(off, up) / along };
        } else {
            uv = .{
                0.5 + std.math.atan2(dot(-l, right), dot(-l, aim)) / std.math.tau,
                std.math.acos(std.math.clamp(dot(-l, up), -1, 1)) / std.math.pi,
            };
        }
        uv = .{ std.math.clamp(uv[0], 0.002, 0.998), std.math.clamp(uv[1], 0.002, 0.998) };
        const c = self.texel(image, uv);
        return .{ c[0], c[1], c[2] };
    }

    /// The light that comes along a ray from `origin` going `way`: what it
    /// meets gives off, and the light that falls on that - one light looked
    /// at each time it meets something, the rest of the way bounced on.
    /// `first_back` says whether the first thing it met was the inside of
    /// something.
    fn gather(self: *const World, origin: Vec3, way: Vec3, random: std.Random) struct { light: Vec3, first_back: bool } {
        const lights = self.scene.lights;
        var carried = splat(1);
        var light = splat(0);
        var o = origin;
        var d = way;
        // Each thing met lights the way back by the light falling on it:
        // light bounced once at the first, twice at the second.
        const bounces = @max(self.settings.bounces, 1);
        for (0..bounces) |bounce| {
            const hit = self.tree.nearest(o, d, std.math.floatMax(f32), self.holes()) orelse {
                light += carried * vec(self.settings.sky);
                break;
            };
            const t = self.scene.triangles[hit.triangle];
            const m = self.scene.materials[t.material];
            var face = self.faces[hit.triangle];
            var normal = normalize(mix3(t.normals, hit.u, hit.v));
            if (hit.back) {
                if (!m.two_sided) return .{ .light = light, .first_back = bounce == 0 };
                face = -face;
                normal = -normal;
            }
            if (dot(normal, face) <= 0) normal = face;
            const surface = self.surfaceAt(hit);
            light += carried * surface.emission;
            const p = o + d * splat(hit.t) + face * splat(self.lift);
            if (lights.len > 0) {
                const which = random.uintLessThan(usize, lights.len);
                const falling = self.lightOn(lights[which], p, normal, 1, random);
                light += carried * surface.albedo * falling * splat(@floatFromInt(lights.len));
            }
            if (bounce + 1 == bounces) break;
            carried *= surface.albedo;
            if (@reduce(.Max, carried) < 0.001) break;
            o = p;
            d = cosineAround(normal, random.float(f32), random.float(f32));
        }
        return .{ .light = light, .first_back = false };
    }
};

fn mix2(c: [3][2]f32, u: f32, v: f32) [2]f32 {
    const w = 1 - u - v;
    return .{ c[0][0] * w + c[1][0] * u + c[2][0] * v, c[0][1] * w + c[1][1] * u + c[2][1] * v };
}

fn mix3(c: [3][3]f32, u: f32, v: f32) Vec3 {
    return vec(c[0]) * splat(1 - u - v) + vec(c[1]) * splat(u) + vec(c[2]) * splat(v);
}

fn toLinear(byte: u8) f32 {
    const x = @as(f32, @floatFromInt(byte)) / 255;
    return if (x <= 0.04045) x / 12.92 else std.math.pow(f32, (x + 0.055) / 1.055, 2.4);
}

/// Two ways square to `n` and to each other.
fn basisOf(n: Vec3) [2]Vec3 {
    const other: Vec3 = if (@abs(n[0]) < 0.9) .{ 1, 0, 0 } else .{ 0, 1, 0 };
    const t = normalize(cross(other, n));
    return .{ t, cross(n, t) };
}

/// A way round `n`, more of them nearer it as the cosine says: from two
/// numbers between nought and one.
fn cosineAround(n: Vec3, r1: f32, r2: f32) Vec3 {
    const b = basisOf(n);
    const phi = std.math.tau * r1;
    const r = @sqrt(r2);
    return normalize(b[0] * splat(r * @cos(phi)) + b[1] * splat(r * @sin(phi)) + n * splat(@sqrt(@max(1 - r2, 0))));
}

/// A way anywhere, as likely as any other.
fn onSphere(r1: f32, r2: f32) Vec3 {
    const z = 1 - 2 * r1;
    const r = @sqrt(@max(1 - z * z, 0));
    const phi = std.math.tau * r2;
    return .{ r * @cos(phi), r * @sin(phi), z };
}

/// A way within `half` radians of `l`.
fn inCone(l: Vec3, half: f32, random: std.Random) Vec3 {
    const b = basisOf(l);
    const cos_max = @cos(half);
    const z = 1 - random.float(f32) * (1 - cos_max);
    const r = @sqrt(@max(1 - z * z, 0));
    const phi = std.math.tau * random.float(f32);
    return normalize(b[0] * splat(r * @cos(phi)) + b[1] * splat(r * @sin(phi)) + l * splat(z));
}

/// A point in the ball of one round nought.
fn inBall(random: std.Random) Vec3 {
    while (true) {
        const p: Vec3 = .{ random.float(f32) * 2 - 1, random.float(f32) * 2 - 1, random.float(f32) * 2 - 1 };
        if (dot(p, p) <= 1) return p;
    }
}

/// The `i`th of a sequence of points in the unit square that spread
/// evenly, moved round by `shift`.
fn spread2(i: u32, shift: [2]f32) [2]f32 {
    const a1 = 0.7548776662466927;
    const a2 = 0.5698402909980532;
    const fi: f64 = @floatFromInt(i);
    const x: f32 = @floatCast(@mod(0.5 + a1 * fi + shift[0], 1.0));
    const y: f32 = @floatCast(@mod(0.5 + a2 * fi + shift[1], 1.0));
    return .{ x, y };
}

fn randomFor(seed: u64, which: u64) std.Random.DefaultPrng {
    return .init(seed ^ (which *% 0x9E3779B97F4A7C15) ^ 0xD1B54A32D192ED03);
}

// -------------------------------------------------------------------------
// The lightmap: a square of each instance's lightmap UVs, and their texels
// -------------------------------------------------------------------------

const Rect = struct { x: u32 = 0, y: u32 = 0, size: u32 = 0 };

/// A texel a surface covers: where on it, which way it faces there, and
/// whose it is.
const Texel = struct {
    pixel: u32,
    position: Vec3,
    normal: Vec3,
    face: Vec3,
    instance: u32,
    /// How wide a texel is in the world, there.
    width: f32,
};

const Atlas = struct {
    size: u32,
    rects: []Rect,
    texels: std.ArrayList(Texel),
    /// What every square was made, to fit, and how many were cut further:
    /// see `Result.density`.
    scale: f32 = 1,
    cut: u32 = 0,
    left_out: u32 = 0,
    /// Each pixel's texel, or none.
    owner: []u32,

    const none = std.math.maxInt(u32);

    fn init(gpa: Allocator, world: *const World, settings: Settings) Allocator.Error!Atlas {
        const scene = world.scene;
        const count = scene.instances.len;
        // How big each instance is in the world, and its lightmap UVs on
        // their square.
        const world_area = try gpa.alloc(f64, count);
        defer gpa.free(world_area);
        const map_area = try gpa.alloc(f64, count);
        defer gpa.free(map_area);
        @memset(world_area, 0);
        @memset(map_area, 0);
        for (scene.triangles) |t| {
            const p0 = vec(t.positions[0]);
            world_area[t.instance] += length(cross(vec(t.positions[1]) - p0, vec(t.positions[2]) - p0)) / 2;
            const a = t.lightmap_uvs;
            map_area[t.instance] += @abs((a[1][0] - a[0][0]) * (a[2][1] - a[0][1]) - (a[2][0] - a[0][0]) * (a[1][1] - a[0][1])) / 2;
        }

        const rects = try gpa.alloc(Rect, count);
        errdefer gpa.free(rects);
        const wanted = try gpa.alloc(u32, count);
        defer gpa.free(wanted);
        // And what each asked for before the picture's size held it in.
        const asked = try gpa.alloc(f32, count);
        defer gpa.free(asked);
        for (scene.instances, wanted, asked, world_area, map_area) |instance, *w, *a, wa, ma| {
            if (!instance.lit or ma <= 0 or wa <= 0) {
                w.* = 0;
                a.* = 0;
                continue;
            }
            const across = settings.texels_per_unit * std.math.clamp(instance.scale, 0.0625, 16) * @as(f32, @floatCast(@sqrt(wa / ma)));
            a.* = @max(@ceil(across), @as(f32, @floatFromInt(@max(instance.least_texels, 8))));
            w.* = std.math.clamp(@as(u32, @intFromFloat(@ceil(across))), @max(instance.least_texels, 8), settings.max_size);
        }

        // Largest first, on shelves in the smallest square that holds them,
        // each smaller where none does; at the last, those that still do not
        // fit are left out of it.
        const order = try gpa.alloc(u32, count);
        defer gpa.free(order);
        for (order, 0..) |*o, i| o.* = @intCast(i);
        const Larger = struct {
            fn lessThan(all: []const u32, a: u32, b: u32) bool {
                if (all[a] != all[b]) return all[a] > all[b];
                return a < b;
            }
        };
        std.sort.heap(u32, order, @as([]const u32, wanted), Larger.lessThan);
        const max_size = @max(settings.max_size, 16);
        const skyline = try gpa.alloc(Span, count + 2);
        defer gpa.free(skyline);
        var scale: f32 = 1;
        var size: u32 = 0;
        var left_out: u32 = 0;
        for (0..40) |step| {
            var side: u32 = @min(256, max_size);
            while (side < max_size and !pack(order, wanted, rects, side, scale, false, skyline)) side = @min(side * 2, max_size);
            if (pack(order, wanted, rects, side, scale, false, skyline)) {
                size = side;
                // Between this and the last that did not fit, the largest
                // that does: a few halvings of the step.
                if (step > 0 and side == max_size) {
                    var fits = scale;
                    var fails = scale / 0.85;
                    for (0..6) |_| {
                        const middle = (fits + fails) / 2;
                        if (pack(order, wanted, rects, side, middle, false, skyline)) fits = middle else fails = middle;
                    }
                    scale = fits;
                    _ = pack(order, wanted, rects, side, scale, false, skyline);
                }
                break;
            }
            scale *= 0.85;
        } else {
            size = max_size;
            _ = pack(order, wanted, rects, size, scale, true, skyline);
            for (wanted, rects) |w, r| {
                if (w > 0 and r.size == 0) left_out += 1;
            }
        }
        // What all of them were given of what they asked - `scale`, and
        // less where the picture's own size held them in - and those a
        // square larger than the picture was cut to it, past that.
        var least: f32 = 1;
        var cut: u32 = 0;
        for (asked, rects) |a, r| {
            if (a == 0 or r.size == 0) continue;
            const given = @as(f32, @floatFromInt(r.size)) / a;
            if (given < scale * 0.75) cut += 1 else least = @min(least, given);
        }
        if (cut > 0 and least == 1) least = scale;

        const owner = try gpa.alloc(u32, @as(usize, size) * size);
        errdefer gpa.free(owner);
        @memset(owner, none);
        var self: Atlas = .{ .size = size, .rects = rects, .texels = .empty, .owner = owner, .scale = least, .cut = cut, .left_out = left_out };
        errdefer self.texels.deinit(gpa);
        try self.raster(gpa, world, world_area, map_area);
        return self;
    }

    fn deinit(self: *Atlas, gpa: Allocator) void {
        gpa.free(self.rects);
        self.texels.deinit(gpa);
        gpa.free(self.owner);
    }

    /// A run of the skyline: what is packed so far, seen from above, as
    /// spans each as high as the squares under it reach.
    const Span = struct { x: u32, y: u32, width: u32 };

    /// Put each wanted square, times `scale`, in `order`, `side` across:
    /// each as low as it goes on the skyline of those before it, the
    /// leftmost of its lowest places - so a large square leaves no room
    /// beside it unused, as a shelf as tall as it would. Whether they all
    /// fit. With `leave_out`, one that does not is left out, and the rest
    /// go on. `skyline` has room for a span more than there are squares.
    fn pack(order: []const u32, wanted: []const u32, rects: []Rect, side: u32, scale: f32, leave_out: bool, skyline: []Span) bool {
        for (rects) |*r| r.* = .{};
        var count: usize = 1;
        skyline[0] = .{ .x = 0, .y = 0, .width = side };
        for (order) |i| {
            if (wanted[i] == 0) continue;
            const s = @min(scaled(wanted[i], scale), side);
            var best_y: u32 = std.math.maxInt(u32);
            var best_at: usize = 0;
            for (0..count) |at| {
                // The spans are in order across: one starting this far over
                // has no room for it, nor any after.
                if (skyline[at].x + s > side) break;
                var y: u32 = 0;
                var width: u32 = 0;
                var k = at;
                while (width < s) : (k += 1) {
                    y = @max(y, skyline[k].y);
                    width += skyline[k].width;
                }
                if (y + s <= side and y < best_y) {
                    best_y = y;
                    best_at = at;
                }
            }
            if (best_y == std.math.maxInt(u32)) {
                if (leave_out) continue;
                return false;
            }
            const x = skyline[best_at].x;
            rects[i] = .{ .x = x, .y = best_y, .size = s };
            // The spans it lies on whole give way to one at its top; one it
            // lies on part of keeps the rest.
            var covered: u32 = 0;
            var k = best_at;
            while (k < count and covered + skyline[k].width <= s) : (k += 1) covered += skyline[k].width;
            var made: [2]Span = undefined;
            made[0] = .{ .x = x, .y = best_y + s, .width = s };
            var added: usize = 1;
            if (covered < s) {
                const cut = s - covered;
                made[1] = .{ .x = skyline[k].x + cut, .y = skyline[k].y, .width = skyline[k].width - cut };
                added = 2;
                k += 1;
            }
            const removed = k - best_at;
            const tail = skyline[k..count];
            if (added != removed) @memmove(skyline[best_at + added ..][0..tail.len], tail);
            @memcpy(skyline[best_at..][0..added], made[0..added]);
            count = count + added - removed;
        }
        return true;
    }

    fn scaled(w: u32, scale: f32) u32 {
        return @max(@as(u32, @intFromFloat(@ceil(@as(f32, @floatFromInt(w)) * scale))), 4);
    }

    /// The texels each instance's triangles cover: each pixel the nearest
    /// triangle's, where its middle is, or the nearest point to it on a
    /// triangle half a texel off.
    fn raster(self: *Atlas, gpa: Allocator, world: *const World, world_area: []const f64, map_area: []const f64) Allocator.Error!void {
        const scene = world.scene;
        const pixel_count = @as(usize, self.size) * self.size;
        const nearest = try gpa.alloc(f32, pixel_count);
        defer gpa.free(nearest);
        @memset(nearest, std.math.floatMax(f32));
        const which = try gpa.alloc(u32, pixel_count);
        defer gpa.free(which);
        @memset(which, none);
        const shares = try gpa.alloc([2]f32, pixel_count);
        defer gpa.free(shares);

        for (scene.triangles, 0..) |t, ti| {
            const rect = self.rects[t.instance];
            if (rect.size == 0) continue;
            // One of no area in the world lights nothing.
            if (bvh.dot(world.faces[ti], world.faces[ti]) == 0) continue;
            const r: f32 = @floatFromInt(rect.size - 1);
            var c: [3][2]f32 = undefined;
            for (&c, t.lightmap_uvs) |*corner, uv| corner.* = .{
                @as(f32, @floatFromInt(rect.x)) + 0.5 + std.math.clamp(uv[0], 0, 1) * r,
                @as(f32, @floatFromInt(rect.y)) + 0.5 + std.math.clamp(uv[1], 0, 1) * r,
            };
            const x0 = clampPixel(@floor(@min(c[0][0], c[1][0], c[2][0]) - 1), rect.x, rect.size);
            const x1 = clampPixel(@ceil(@max(c[0][0], c[1][0], c[2][0]) + 1), rect.x, rect.size);
            const y0 = clampPixel(@floor(@min(c[0][1], c[1][1], c[2][1]) - 1), rect.y, rect.size);
            const y1 = clampPixel(@ceil(@max(c[0][1], c[1][1], c[2][1]) + 1), rect.y, rect.size);
            for (y0..y1) |y| for (x0..x1) |x| {
                const p: [2]f32 = .{ @as(f32, @floatFromInt(x)) + 0.5, @as(f32, @floatFromInt(y)) + 0.5 };
                const found = closestOnTriangle(c, p);
                if (found.distance > 0.75) continue;
                const at = y * self.size + x;
                if (found.distance < nearest[at]) {
                    nearest[at] = found.distance;
                    which[at] = @intCast(ti);
                    shares[at] = .{ found.u, found.v };
                }
            };
        }

        for (which, shares, 0..) |ti, share, at| {
            if (ti == none) continue;
            const t = scene.triangles[ti];
            const face = world.faces[ti];
            var normal = normalize(mix3(t.normals, share[0], share[1]));
            if (dot(normal, face) <= 0) normal = face;
            const rect = self.rects[t.instance];
            const texels_area = map_area[t.instance] * @as(f64, @floatFromInt(rect.size)) * @as(f64, @floatFromInt(rect.size));
            self.owner[at] = @intCast(self.texels.items.len);
            try self.texels.append(gpa, .{
                .pixel = @intCast(at),
                .position = mix3(t.positions, share[0], share[1]),
                .normal = normal,
                .face = face,
                .instance = t.instance,
                .width = @floatCast(@sqrt(world_area[t.instance] / @max(texels_area, 1e-12))),
            });
        }
    }

    fn clampPixel(x: f32, start: u32, size: u32) usize {
        const lo: f32 = @floatFromInt(start);
        const hi: f32 = @floatFromInt(start + size);
        return @intFromFloat(std.math.clamp(x, lo, hi));
    }

    /// The picture: each texel's light, and the pixels round each
    /// instance's charts filled from their neighbours, so a picture read
    /// across their edges reads its own.
    fn fill(self: *const Atlas, gpa: Allocator, pixels: [][3]f32, direct: []const Vec3, bounced: []const Vec3, inside: []const bool) Allocator.Error!void {
        @memset(pixels, .{ 0, 0, 0 });
        const known = try gpa.alloc(bool, pixels.len);
        defer gpa.free(known);
        @memset(known, false);
        // Whose square each pixel is in, for the filling to keep to it.
        const square = try gpa.alloc(u32, pixels.len);
        defer gpa.free(square);
        @memset(square, none);
        for (self.rects, 0..) |r, i| {
            for (r.y..r.y + r.size) |y| @memset(square[y * self.size + r.x ..][0..r.size], @intCast(i));
        }
        for (self.texels.items, direct, bounced, inside) |t, d, b, in| {
            if (in) continue;
            const light = d + b;
            pixels[t.pixel] = .{ light[0], light[1], light[2] };
            known[t.pixel] = true;
        }
        const next = try gpa.alloc(bool, pixels.len);
        defer gpa.free(next);
        for (0..8) |_| {
            @memcpy(next, known);
            var changed = false;
            for (0..self.size) |y| for (0..self.size) |x| {
                const at = y * self.size + x;
                if (known[at] or square[at] == none) continue;
                var sum = splat(0);
                var n: f32 = 0;
                for ([_]i32{ -1, 0, 1 }) |dy| for ([_]i32{ -1, 0, 1 }) |dx| {
                    const nx = @as(i64, @intCast(x)) + dx;
                    const ny = @as(i64, @intCast(y)) + dy;
                    if (nx < 0 or ny < 0 or nx >= self.size or ny >= self.size) continue;
                    const other: usize = @intCast(ny * self.size + nx);
                    if (!known[other] or square[other] != square[at]) continue;
                    sum += vec(pixels[other]);
                    n += 1;
                };
                if (n == 0) continue;
                const mean = sum / splat(n);
                pixels[at] = .{ mean[0], mean[1], mean[2] };
                next[at] = true;
                changed = true;
            };
            @memcpy(known, next);
            if (!changed) break;
        }
    }
};

const Closest = struct { u: f32, v: f32, distance: f32 };

/// The point of triangle `c` nearest `p`, as the second and third corners'
/// shares of it, and how far it is from `p`.
fn closestOnTriangle(c: [3][2]f32, p: [2]f32) Closest {
    const e1 = [2]f32{ c[1][0] - c[0][0], c[1][1] - c[0][1] };
    const e2 = [2]f32{ c[2][0] - c[0][0], c[2][1] - c[0][1] };
    const w = [2]f32{ p[0] - c[0][0], p[1] - c[0][1] };
    const twice = e1[0] * e2[1] - e1[1] * e2[0];
    if (@abs(twice) > 1e-12) {
        const u = (w[0] * e2[1] - w[1] * e2[0]) / twice;
        const v = (e1[0] * w[1] - e1[1] * w[0]) / twice;
        if (u >= 0 and v >= 0 and u + v <= 1) return .{ .u = u, .v = v, .distance = 0 };
    }
    // Outside: the nearest point of its three edges.
    var best: Closest = .{ .u = 0, .v = 0, .distance = std.math.floatMax(f32) };
    const edges = [_][2]u2{ .{ 0, 1 }, .{ 1, 2 }, .{ 2, 0 } };
    for (edges) |e| {
        const a = c[e[0]];
        const b = c[e[1]];
        const ab = [2]f32{ b[0] - a[0], b[1] - a[1] };
        const ap = [2]f32{ p[0] - a[0], p[1] - a[1] };
        const len2 = ab[0] * ab[0] + ab[1] * ab[1];
        const s = if (len2 > 0) std.math.clamp((ap[0] * ab[0] + ap[1] * ab[1]) / len2, 0, 1) else 0;
        const q = [2]f32{ a[0] + ab[0] * s, a[1] + ab[1] * s };
        const d = @sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]));
        if (d < best.distance) {
            // The shares of corners 1 and 2 at that point.
            var shares: [3]f32 = .{ 0, 0, 0 };
            shares[e[0]] = 1 - s;
            shares[e[1]] = s;
            best = .{ .u = shares[1], .v = shares[2], .distance = d };
        }
    }
    return best;
}

// -------------------------------------------------------------------------
// Lighting the texels, on threads
// -------------------------------------------------------------------------

const TexelJob = struct {
    world: *const World,
    atlas: *const Atlas,
    direct: []Vec3,
    bounced: []Vec3,
    inside: []bool,

    fn one(self: *TexelJob, i: usize) void {
        const world = self.world;
        const settings = world.settings;
        const texel = self.atlas.texels.items[i];
        var prng = randomFor(settings.seed, i);
        const random = prng.random();
        const lift = @max(world.lift, texel.width * 0.1);
        const origin = texel.position + texel.face * splat(lift);

        var direct = splat(0);
        for (world.scene.lights) |light| {
            if (!light.direct) continue;
            direct += world.lightOn(light, origin, texel.normal, settings.light_rays, random);
        }

        var bounced = splat(0);
        var backs: u32 = 0;
        const shift: [2]f32 = .{ random.float(f32), random.float(f32) };
        const rays = @max(settings.rays, 1);
        for (0..rays) |k| {
            const r = spread2(@intCast(k), shift);
            const way = cosineAround(texel.normal, r[0], r[1]);
            const got = world.gather(origin, way, random);
            if (got.first_back) backs += 1;
            bounced += got.light;
        }
        self.direct[i] = direct;
        self.bounced[i] = bounced / splat(@floatFromInt(rays));
        // A texel more than half of whose rays meet the inside of
        // something is in it: filled from its neighbours instead.
        self.inside[i] = backs * 2 > rays;
    }
};

/// Run `job.one(i)` for every `i` below `count`, in chunks, on threads,
/// counting what is done on `control` and stopping when it is cancelled.
/// Where no more threads can be had, on those there are.
fn parallel(comptime Job: type, job: *Job, count: usize, threads: u32, control: *Control) void {
    const Shared = struct {
        job: *Job,
        count: usize,
        next: std.atomic.Value(usize) = .init(0),
        control: *Control,

        const chunk = 64;

        fn work(self: *@This()) void {
            while (!self.control.cancelled.load(.acquire)) {
                const start = self.next.fetchAdd(chunk, .acq_rel);
                if (start >= self.count) break;
                const end = @min(start + chunk, self.count);
                for (start..end) |i| self.job.one(i);
                _ = self.control.done.fetchAdd(end - start, .acq_rel);
            }
        }
    };
    var shared: Shared = .{ .job = job, .count = count, .control = control };
    if (builtin.single_threaded) {
        shared.work();
        return;
    }
    const wanted: usize = if (threads > 0) threads else std.Thread.getCpuCount() catch 1;
    const extra = @min(@max(wanted, 1) - 1, 63);
    var spawned: [63]std.Thread = undefined;
    var running: usize = 0;
    defer for (spawned[0..running]) |thread| thread.join();
    for (0..extra) |_| {
        spawned[running] = std.Thread.spawn(.{}, Shared.work, .{&shared}) catch break;
        running += 1;
    }
    shared.work();
}

/// Smooth the bounced light, which is grainy from its few rays: each
/// texel's mixed with its neighbours' that face its way and lie near it.
fn denoise(gpa: Allocator, atlas: *const Atlas, bounced: []Vec3, inside: []const bool) Allocator.Error!void {
    const smoothed = try gpa.alloc(Vec3, bounced.len);
    defer gpa.free(smoothed);
    const size = atlas.size;
    for ([_]i32{ 1, 2 }) |step| {
        for (atlas.texels.items, 0..) |t, i| {
            if (inside[i]) {
                smoothed[i] = bounced[i];
                continue;
            }
            const x: i64 = t.pixel % size;
            const y: i64 = t.pixel / size;
            var sum = splat(0);
            var weights: f32 = 0;
            var dy: i32 = -2;
            while (dy <= 2) : (dy += 1) {
                var dx: i32 = -2;
                while (dx <= 2) : (dx += 1) {
                    const nx = x + dx * step;
                    const ny = y + dy * step;
                    if (nx < 0 or ny < 0 or nx >= size or ny >= size) continue;
                    const j = atlas.owner[@intCast(ny * size + nx)];
                    if (j == Atlas.none or inside[j]) continue;
                    const o = atlas.texels.items[j];
                    if (o.instance != t.instance) continue;
                    const facing = @max(dot(o.normal, t.normal), 0);
                    const apart = length(o.position - t.position) / @max(t.width * 2 * @as(f32, @floatFromInt(step)), 1e-6);
                    const w = std.math.pow(f32, facing, 8) * @exp(-apart * apart) * @exp(-@as(f32, @floatFromInt(dx * dx + dy * dy)) / 4.5);
                    sum += bounced[j] * splat(w);
                    weights += w;
                }
            }
            smoothed[i] = if (weights > 0) sum / splat(weights) else bounced[i];
        }
        @memcpy(bounced, smoothed);
    }
}

// -------------------------------------------------------------------------
// Probes
// -------------------------------------------------------------------------

/// The most probes a grid has each way.
const most_across = 32;

const ProbeJob = struct {
    world: *const World,
    probes: *Probes,

    fn one(self: *ProbeJob, i: usize) void {
        const world = self.world;
        const settings = world.settings;
        const counts = self.probes.counts;
        const x = i % counts[0];
        const y = (i / counts[0]) % counts[1];
        const z = i / (counts[0] * counts[1]);
        const at = vec(self.probes.origin) + Vec3{ @floatFromInt(x), @floatFromInt(y), @floatFromInt(z) } * splat(self.probes.spacing);
        var prng = randomFor(settings.seed ^ 0xABCDEF, i);
        const random = prng.random();

        // The light coming each way, as spherical harmonics of the first
        // two bands: four numbers a colour.
        var bands: [3][4]f32 = @splat(@splat(0));
        const rays = @max(settings.rays * 2, 64);
        var backs: u32 = 0;
        const shift: [2]f32 = .{ random.float(f32), random.float(f32) };
        for (0..rays) |k| {
            const r = spread2(@intCast(k), shift);
            const way = onSphere(r[0], r[1]);
            const got = world.gather(at, way, random);
            if (got.first_back) backs += 1;
            const basis = [4]f32{ 0.282095, 0.488603 * way[0], 0.488603 * way[1], 0.488603 * way[2] };
            const light: [3]f32 = got.light;
            for (0..3) |c| for (0..4) |b| {
                bands[c][b] += light[c] * basis[b];
            };
        }
        const weight = 4 * std.math.pi / @as(f32, @floatFromInt(rays));
        for (&bands) |*colour| for (colour) |*b| {
            b.* *= weight;
        };
        // The lights baked whole, from where they are: each a point of
        // light in the sky round the probe.
        for (world.scene.lights) |light| {
            if (!light.direct) continue;
            const toward = switch (light.kind) {
                .sun => normalize(vec(light.direction)),
                else => normalize(vec(light.position) - at),
            };
            // As bright as it lights a surface facing it.
            const falling: [3]f32 = world.lightOn(light, at, toward, settings.light_rays, random);
            const basis = [4]f32{ 0.282095, 0.488603 * toward[0], 0.488603 * toward[1], 0.488603 * toward[2] };
            for (0..3) |c| for (0..4) |b| {
                bands[c][b] += std.math.pi * falling[c] * basis[b];
            };
        }
        // How lit a surface facing each way is: the bands smoothed over the
        // half of the sky it faces.
        var out: [12]f32 = undefined;
        for (0..3) |c| {
            out[c * 4] = bands[c][0] * 0.282095;
            for (1..4) |b| out[c * 4 + b] = bands[c][b] * 0.488603 * (2.0 / 3.0);
        }
        self.probes.samples[i] = out;
        self.probes.valid[i] = backs * 4 <= rays;
    }
};

// -------------------------------------------------------------------------
// Probe volumes
// -------------------------------------------------------------------------

/// How many rays each probe of a volume sends unless its grid says - the
/// same ways for every probe, `volumeWay` - for what they meet and how far
/// it is; and the most it may.
pub const volume_rays = 64;
pub const most_volume_rays = 128;
/// A probe's distances: an unfolded octahedron this many texels across.
pub const volume_depth_side = 8;
/// The most lights whose sight from each ray's end is kept: a bit each.
pub const volume_lights = 16;

/// A grid of probes over a box of the world, baked for a probe volume.
pub const VolumeGrid = struct {
    origin: [3]f32,
    spacing: f32,
    counts: [3]u32,
    /// How many rays each probe sends: more see smaller things and leak
    /// less, for a longer bake, more memory and a dearer realtime relight.
    /// At most `most_volume_rays`.
    rays: u32 = volume_rays,

    pub fn count(self: VolumeGrid) usize {
        return @as(usize, self.counts[0]) * self.counts[1] * self.counts[2];
    }

    /// Where probe `i` is: `x` fastest, then `y`, then `z`.
    pub fn at(self: VolumeGrid, i: usize) [3]f32 {
        const x = i % self.counts[0];
        const y = (i / self.counts[0]) % self.counts[1];
        const z = i / (@as(usize, self.counts[0]) * self.counts[1]);
        return .{
            self.origin[0] + @as(f32, @floatFromInt(x)) * self.spacing,
            self.origin[1] + @as(f32, @floatFromInt(y)) * self.spacing,
            self.origin[2] + @as(f32, @floatFromInt(z)) * self.spacing,
        };
    }
};

/// What one of a probe's rays met.
pub const VolumeHit = struct {
    /// How far along it, in units; below nought where it met nothing - the sky.
    distance: f32 = -1,
    /// The way the surface met faces, toward the probe.
    normal: [3]f32 = .{ 0, 1, 0 },
    /// What it keeps of the light, and gives off.
    albedo: [3]f32 = .{ 0, 0, 0 },
    emission: [3]f32 = .{ 0, 0, 0 },
    /// Which of the first `volume_lights` lights it sees: bit `k` light `k`.
    lights: u32 = 0,
};

/// A volume baked: its light at each probe - as `Probes.samples` - whether
/// each is in the open, what each of its rays met, and how far each way
/// it sees: the mean of the distance and of its square, a texel each of an
/// unfolded octahedron.
pub const Volume = struct {
    grid: VolumeGrid,
    light: [][12]f32 = &.{},
    valid: []bool = &.{},
    hits: []VolumeHit = &.{},
    depth: [][volume_depth_side * volume_depth_side][2]f32 = &.{},

    pub fn deinit(self: *Volume, gpa: Allocator) void {
        gpa.free(self.light);
        gpa.free(self.valid);
        gpa.free(self.hits);
        gpa.free(self.depth);
        self.* = undefined;
    }
};

/// Ray `k` of `count` of every probe's: Fibonacci's spiral over the
/// sphere, so they are spread evenly.
pub fn volumeWay(k: usize, count: u32) [3]f32 {
    const golden = 2.399963229728653;
    const z = 1 - (2 * @as(f32, @floatFromInt(k)) + 1) / @as(f32, @floatFromInt(count));
    const r = @sqrt(@max(1 - z * z, 0));
    const phi = golden * @as(f32, @floatFromInt(k));
    return .{ r * @cos(phi), r * @sin(phi), z };
}

/// The way of texel (`x`, `y`) of a probe's unfolded octahedron of `side`.
pub fn octahedralWay(x: usize, y: usize, side: usize) [3]f32 {
    const s: f32 = @floatFromInt(side);
    var e: [2]f32 = .{ (@as(f32, @floatFromInt(x)) + 0.5) / s * 2 - 1, (@as(f32, @floatFromInt(y)) + 0.5) / s * 2 - 1 };
    var v: Vec3 = .{ e[0], e[1], 1 - @abs(e[0]) - @abs(e[1]) };
    if (v[2] < 0) {
        const fx: f32 = if (e[0] >= 0) 1 else -1;
        const fy: f32 = if (e[1] >= 0) 1 else -1;
        v = .{ (1 - @abs(e[1])) * fx, (1 - @abs(e[0])) * fy, v[2] };
    }
    _ = &e;
    return normalize(v);
}

/// Bake a probe volume over `grid` in `scene`: on this thread and as many
/// more as `settings` says, following `control`.
pub fn bakeVolume(gpa: Allocator, scene: Scene, settings: Settings, grid: VolumeGrid, control: *Control) (Allocator.Error || error{Cancelled})!Volume {
    var world = try World.init(gpa, scene, settings);
    defer world.deinit(gpa);
    return bakeVolumeIn(gpa, &world, settings, grid, scene.volume_lights, control);
}

fn bakeVolumeIn(gpa: Allocator, world: *const World, settings: Settings, grid: VolumeGrid, lights: []const Light, control: *Control) (Allocator.Error || error{Cancelled})!Volume {
    const total = grid.count();
    var volume: Volume = .{ .grid = grid };
    volume.grid.rays = std.math.clamp(grid.rays, 1, most_volume_rays);
    errdefer volume.deinit(gpa);
    volume.light = try gpa.alloc([12]f32, total);
    volume.valid = try gpa.alloc(bool, total);
    volume.hits = try gpa.alloc(VolumeHit, total * volume.grid.rays);
    volume.depth = try gpa.alloc([volume_depth_side * volume_depth_side][2]f32, total);
    // As a probe of the lightmap's - its light - then what its rays met.
    var probes: Probes = .{ .origin = grid.origin, .spacing = grid.spacing, .counts = grid.counts, .samples = volume.light, .valid = volume.valid };
    control.begin(.probes, total);
    var job: ProbeJob = .{ .world = world, .probes = &probes };
    parallel(ProbeJob, &job, total, settings.threads, control);
    if (control.cancelled.load(.acquire)) return error.Cancelled;
    var rays: VolumeJob = .{ .world = world, .volume = &volume, .lights = lights };
    parallel(VolumeJob, &rays, total, settings.threads, control);
    if (control.cancelled.load(.acquire)) return error.Cancelled;
    return volume;
}

const VolumeJob = struct {
    world: *const World,
    volume: *Volume,
    lights: []const Light,

    fn one(self: *VolumeJob, i: usize) void {
        const world = self.world;
        const grid = self.volume.grid;
        const at = vec(grid.at(i));
        const lights = self.lights;
        // As far as a probe's distances are kept: past it, the same.
        const reach = grid.spacing * 1.5;
        var distances: [most_volume_rays]f32 = undefined;
        for (0..grid.rays) |k| {
            const way = vec(volumeWay(k, grid.rays));
            const out = &self.volume.hits[i * grid.rays + k];
            out.* = .{};
            const hit = world.tree.nearest(at, way, std.math.floatMax(f32), world.holes()) orelse {
                distances[k] = reach;
                continue;
            };
            const t = world.scene.triangles[hit.triangle];
            const m = world.scene.materials[t.material];
            var face = world.faces[hit.triangle];
            var normal = normalize(mix3(t.normals, hit.u, hit.v));
            if (hit.back and m.two_sided) {
                face = -face;
                normal = -normal;
            }
            if (dot(normal, face) <= 0) normal = face;
            // A back that is the inside of something: dark, near.
            distances[k] = @min(hit.t, reach);
            out.distance = hit.t;
            out.normal = normal;
            if (hit.back and !m.two_sided) continue;
            const surface = world.surfaceAt(hit);
            out.albedo = surface.albedo;
            out.emission = surface.emission;
            const p = at + way * splat(hit.t) + face * splat(world.lift);
            for (lights[0..@min(lights.len, volume_lights)], 0..) |light, l| {
                if (world.sees(light, p)) out.lights |= @as(u32, 1) << @intCast(l);
            }
        }
        // How far it sees each way: each texel's rays weighted by how near
        // their way is to its - sharply, as DDGI does.
        for (0..volume_depth_side) |y| for (0..volume_depth_side) |x| {
            const texel = vec(octahedralWay(x, y, volume_depth_side));
            var mean: f32 = 0;
            var square: f32 = 0;
            var weight: f32 = 0;
            for (0..grid.rays) |k| {
                const w = std.math.pow(f32, @max(dot(texel, vec(volumeWay(k, grid.rays))), 0), 20);
                if (w <= 0) continue;
                mean += distances[k] * w;
                square += distances[k] * distances[k] * w;
                weight += w;
            }
            if (weight <= 0) {
                mean = reach;
                square = reach * reach;
                weight = 1;
            }
            self.volume.depth[i][y * volume_depth_side + x] = .{ mean / weight, square / weight };
        };
    }
};

fn bakeProbes(gpa: Allocator, world: *const World, settings: Settings, control: *Control) Allocator.Error!Probes {
    if (world.scene.triangles.len == 0) return .{};
    const extent: [3]f32 = world.hi - world.lo;
    const lo: [3]f32 = world.lo;
    var spacing = @max(settings.probe_spacing, 0.01);
    spacing = @max(spacing, @max(extent[0], extent[1], extent[2]) / (most_across - 1));
    var counts: [3]u32 = undefined;
    var origin: [3]f32 = undefined;
    for (0..3) |a| {
        // One in the middle of each cell the box is cut into, so none is on
        // a floor or a wall the box's edge is at.
        counts[a] = std.math.clamp(@as(u32, @intFromFloat(@floor(extent[a] / spacing))), 1, most_across);
        const span = @as(f32, @floatFromInt(counts[a] - 1)) * spacing;
        origin[a] = lo[a] + (extent[a] - span) / 2;
    }
    const total = @as(usize, counts[0]) * counts[1] * counts[2];
    var probes: Probes = .{ .origin = origin, .spacing = spacing, .counts = counts };
    probes.samples = try gpa.alloc([12]f32, total);
    errdefer gpa.free(probes.samples);
    probes.valid = try gpa.alloc(bool, total);
    errdefer gpa.free(probes.valid);
    control.begin(.probes, total);
    var job: ProbeJob = .{ .world = world, .probes = &probes };
    parallel(ProbeJob, &job, total, settings.threads, control);
    return probes;
}

/// How lit a surface facing `n` is at `at`, from the probes round it: the
/// nearest eight, by how near, those inside something left out. Null where
/// there are none.
pub fn probeLight(probes: Probes, at: [3]f32) ?[12]f32 {
    if (probes.samples.len == 0) return null;
    return probeBlend(probes, at, 12, probeSamples);
}

/// How much of the first sun reaches `at`, from the probes round it as
/// `probeLight` takes their light: null where the probes hold none.
pub fn probeSun(probes: Probes, at: [3]f32) ?f32 {
    if (probes.sun.len != probes.valid.len or probes.sun.len == 0) return null;
    const blended = probeBlend(probes, at, 1, probeSunOf) orelse return null;
    return blended[0];
}

fn probeSamples(probes: Probes, index: usize) [12]f32 {
    return probes.samples[index];
}

fn probeSunOf(probes: Probes, index: usize) [1]f32 {
    return .{@as(f32, @floatFromInt(probes.sun[index])) / 255};
}

/// What `take` gives of the nearest eight probes round `at`, by how near,
/// those inside something left out.
fn probeBlend(probes: Probes, at: [3]f32, comptime width: usize, take: fn (Probes, usize) [width]f32) ?[width]f32 {
    var cell: [3]usize = undefined;
    var frac: [3]f32 = undefined;
    for (0..3) |a| {
        const n: usize = probes.counts[a];
        if (n < 2) {
            cell[a] = 0;
            frac[a] = 0;
            continue;
        }
        const g = std.math.clamp((at[a] - probes.origin[a]) / probes.spacing, 0, @as(f32, @floatFromInt(n - 1)));
        const lo: usize = @min(@as(usize, @intFromFloat(@floor(g))), n - 2);
        cell[a] = lo;
        frac[a] = g - @as(f32, @floatFromInt(lo));
    }
    var sum: [width]f32 = @splat(0);
    var weights: f32 = 0;
    for (0..8) |corner| {
        var index: usize = 0;
        var w: f32 = 1;
        var stride: usize = 1;
        for (0..3) |a| {
            const up = (corner >> @intCast(a)) & 1 == 1;
            const n: usize = probes.counts[a];
            const c: usize = @min(cell[a] + @intFromBool(up), n - 1);
            index += c * stride;
            stride *= n;
            w *= if (up) frac[a] else 1 - frac[a];
        }
        if (w <= 0 or !probes.valid[index]) continue;
        for (&sum, take(probes, index)) |*s, v| s.* += v * w;
        weights += w;
    }
    if (weights <= 0) return null;
    for (&sum) |*s| s.* /= weights;
    return sum;
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// A quad as two triangles, facing `n`, its lightmap UVs the whole square.
fn quad(out: *std.ArrayList(Triangle), corners: [4][3]f32, n: [3]f32, instance: u32, material: u32) !void {
    const uv = [4][2]f32{ .{ 0, 0 }, .{ 1, 0 }, .{ 1, 1 }, .{ 0, 1 } };
    try out.append(testing.allocator, .{ .positions = .{ corners[0], corners[1], corners[2] }, .normals = .{ n, n, n }, .uvs = .{ uv[0], uv[1], uv[2] }, .lightmap_uvs = .{ uv[0], uv[1], uv[2] }, .instance = instance, .material = material });
    try out.append(testing.allocator, .{ .positions = .{ corners[0], corners[2], corners[3] }, .normals = .{ n, n, n }, .uvs = .{ uv[0], uv[2], uv[3] }, .lightmap_uvs = .{ uv[0], uv[2], uv[3] }, .instance = instance, .material = material });
}

/// The mean light of an instance's texels.
fn meanOf(result: Result, instance: u32) [3]f32 {
    const place = result.places[instance];
    const size: f32 = @floatFromInt(result.width);
    const x0: usize = @intFromFloat(place[2] * size);
    const y0: usize = @intFromFloat(place[3] * size);
    const across: usize = @intFromFloat(place[0] * size);
    var sum: [3]f64 = .{ 0, 0, 0 };
    // The middle half, away from the edges.
    for (y0 + across / 4..y0 + 3 * across / 4) |y| for (x0 + across / 4..x0 + 3 * across / 4) |x| {
        for (&sum, result.pixels[y * result.width + x]) |*s, v| s.* += v;
    };
    const middle = 3 * across / 4 - across / 4;
    const n: f64 = @floatFromInt(middle * middle);
    return .{ @floatCast(sum[0] / n), @floatCast(sum[1] / n), @floatCast(sum[2] / n) };
}

test "an area light from afar lights as a point of its energy, up close as much of the sky as it fills, and nothing behind it" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    // Far under all of it: only there for the rays to have something.
    try quad(&triangles, .{ .{ -1, -50, 1 }, .{ 1, -50, 1 }, .{ 1, -50, -1 }, .{ -1, -50, -1 } }, .{ 0, 1, 0 }, 0, 0);
    var materials = [_]Material{.{}};
    var world = try World.init(testing.allocator, .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = true, .least_texels = 8 }},
        .materials = &materials,
        .images = &.{},
        .lights = &.{},
    }, .{});
    defer world.deinit(testing.allocator);
    var prng: std.Random.DefaultPrng = .init(3);
    const random = prng.random();
    const up: Vec3 = .{ 0, 1, 0 };
    const area: Light = .{ .kind = .area, .position = .{ 0, 10, 0 }, .direction = .{ 0, -1, 0 }, .up = .{ 0, 0, 1 }, .color = .{ 8, 8, 8 }, .range = 1000, .halves = .{ 0.1, 0.1 }, .direct = true };
    const point: Light = .{ .kind = .point, .position = .{ 0, 10, 0 }, .color = .{ 8, 8, 8 }, .range = 1000, .attenuation = 2, .by_distance = true, .direct = true };
    const far = world.lightOn(area, .{ 0, 0, 0 }, up, 64, random);
    const as_point = world.lightOn(point, .{ 0, 0, 0 }, up, 64, random);
    try testing.expectApproxEqRel(as_point[0], far[0], 0.002);
    // Behind it, none.
    const behind = world.lightOn(area, .{ 0, 11, 0 }, .{ 0, -1, 0 }, 64, random);
    try testing.expectEqual(@as(f32, 0), behind[0]);
    // Right under a big one: a surface sees it fill its sky, each point of it
    // giving pi over its area, as the shader's `rectLamp` has it.
    var big = area;
    big.halves = .{ 50, 50 };
    const near = world.lightOn(big, .{ 0, 9.9, 0 }, up, 4000, random);
    try testing.expectApproxEqRel(8 * std.math.pi / (100.0 * 100.0), near[0], 0.15);
    // With nothing in its way, its light is the same whatever the rays.
    try testing.expectEqual(near, world.lightOn(big, .{ 0, 9.9, 0 }, up, 1, random));
}

test "an area light half behind a wall lights half as much, each point of it counted by what it gives" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    // Between the light and the floor, under the half of the light on -x;
    // off to one side, nothing in the way.
    try quad(&triangles, .{ .{ -50, 5, 50 }, .{ 0, 5, 50 }, .{ 0, 5, -50 }, .{ -50, 5, -50 } }, .{ 0, 1, 0 }, 0, 0);
    var materials = [_]Material{.{}};
    var world = try World.init(testing.allocator, .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = true, .least_texels = 8 }},
        .materials = &materials,
        .images = &.{},
        .lights = &.{},
    }, .{});
    defer world.deinit(testing.allocator);
    var prng: std.Random.DefaultPrng = .init(5);
    const random = prng.random();
    const up: Vec3 = .{ 0, 1, 0 };
    var light: Light = .{ .kind = .area, .position = .{ 0, 10, 0 }, .direction = .{ 0, -1, 0 }, .up = .{ 0, 0, 1 }, .color = .{ 8, 8, 8 }, .range = 1000, .halves = .{ 4, 4 }, .direct = true };
    const half = world.lightOn(light, .{ 0, 0, 0 }, up, 4000, random);
    light.position = .{ 0, 10, 200 };
    const whole = world.lightOn(light, .{ 0, 0, 200 }, up, 4000, random);
    try testing.expect(whole[0] > 0);
    try testing.expectApproxEqRel(whole[0] * 0.5, half[0], 0.05);
}

test "emission pictures multiply the colour or add their own light, including black texels and no picture" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -1, 0, 1 }, .{ 1, 0, 1 }, .{ 1, 0, -1 }, .{ -1, 0, -1 } }, .{ 0, 1, 0 }, 0, 0);
    var materials = [_]Material{.{ .emission = .{ 2, 0, 0 }, .emission_image = 0 }};
    const pixels = [_]u8{ 0, 255, 0, 255, 0, 0, 0, 255 };
    var world = try World.init(testing.allocator, .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = true, .least_texels = 8 }},
        .materials = &materials,
        .images = &.{.{ .width = 2, .height = 1, .pixels = &pixels }},
        .lights = &.{},
    }, .{});
    defer world.deinit(testing.allocator);
    const green: bvh.Hit = .{ .t = 0, .triangle = 0, .u = 0.25, .v = 0, .back = false };
    const black: bvh.Hit = .{ .t = 0, .triangle = 0, .u = 0.75, .v = 0, .back = false };
    try testing.expectEqual(Vec3{ 0, 0, 0 }, world.surfaceAt(green).emission);
    materials[0].emission_image_energy = 3;
    try testing.expectEqual(Vec3{ 2, 3, 0 }, world.surfaceAt(green).emission);
    try testing.expectEqual(Vec3{ 2, 0, 0 }, world.surfaceAt(black).emission);
    materials[0].emission_image = null;
    try testing.expectEqual(Vec3{ 2, 0, 0 }, world.surfaceAt(green).emission);
}

test "a lamp falls off toward its range, or with the distance cut off smoothly at its range; a cone's edge either way" {
    const near: Light = .{ .kind = .point, .color = .{ 1, 1, 1 }, .range = 10, .attenuation = 1, .direct = true };
    try testing.expectApproxEqAbs(@as(f32, 0.5), lampFade(near, 5), 1e-5);
    try testing.expectEqual(@as(f32, 0), lampFade(near, 10));
    var far = near;
    far.by_distance = true;
    // A half at twice the distance, near it; nothing at its range.
    try testing.expectApproxEqAbs(lampFade(far, 1) / 2, lampFade(far, 2), 0.01);
    try testing.expectEqual(@as(f32, 0), lampFade(far, 10));
    // Never brighter than at its edge, however near: no hot spot beside it.
    // As near as makes no difference, that is: the distance is counted from
    // the edge, and the cut toward the range from where it is, which this
    // near the lamp is a few parts in ten million.
    try testing.expectApproxEqRel(lampFade(far, least_lamp_distance), lampFade(far, 0.0001), 1e-5);
    far.size = 0.4;
    try testing.expectApproxEqRel(lampFade(far, 0.2), lampFade(far, 0.01), 1e-5);
    try testing.expect(lampFade(far, 0.2) < 6);
    const edge = @cos(std.math.degreesToRadians(30.0));
    var spot: Light = .{ .kind = .spot, .color = .{ 1, 1, 1 }, .range = 10, .cone = edge, .cone_attenuation = 1, .direct = true };
    try testing.expectApproxEqAbs(@as(f32, 1), coneFade(spot, 1), 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0), coneFade(spot, edge), 1e-5);
    spot.by_distance = true;
    // Bright to near the edge, and nothing at it.
    try testing.expect(coneFade(spot, @cos(std.math.degreesToRadians(20.0))) > 0.5);
    try testing.expectApproxEqAbs(@as(f32, 0), coneFade(spot, edge), 1e-4);
}

test "an open floor under the sky is lit by the sky, and a sun on it adds as much as it falls" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -2, 0, 2 }, .{ 2, 0, 2 }, .{ 2, 0, -2 }, .{ -2, 0, -2 } }, .{ 0, 1, 0 }, 0, 0);
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = true, .least_texels = 8 }},
        .materials = &.{.{ .albedo = .{ 0.5, 0.5, 0.5 } }},
        .images = &.{},
        .lights = &.{.{ .kind = .sun, .direction = .{ 0, 1, 0 }, .color = .{ 1, 0.5, 0.25 }, .direct = true }},
    };
    var control: Control = .{};
    var result = try bake(testing.allocator, scene, .{ .texels_per_unit = 4, .rays = 16, .sky = .{ 0.2, 0.3, 0.4 } }, &control);
    defer result.deinit(testing.allocator);
    const mean = meanOf(result, 0);
    // The sky everywhere above, the sun straight down: nothing to bounce.
    try testing.expectApproxEqAbs(@as(f32, 1.2), mean[0], 0.02);
    try testing.expectApproxEqAbs(@as(f32, 0.8), mean[1], 0.02);
    try testing.expectApproxEqAbs(@as(f32, 0.65), mean[2], 0.02);
}

test "a closed room lit by a lamp: a red wall's light falls on the one across from it, and the same seed bakes the same" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    // A box four across, its walls facing in: floor, ceiling, a red wall
    // at -x, a white one at +x, and the other two.
    const s: f32 = 2;
    try quad(&triangles, .{ .{ -s, -s, s }, .{ s, -s, s }, .{ s, -s, -s }, .{ -s, -s, -s } }, .{ 0, 1, 0 }, 0, 0);
    try quad(&triangles, .{ .{ -s, s, -s }, .{ s, s, -s }, .{ s, s, s }, .{ -s, s, s } }, .{ 0, -1, 0 }, 1, 0);
    try quad(&triangles, .{ .{ -s, -s, -s }, .{ -s, s, -s }, .{ -s, s, s }, .{ -s, -s, s } }, .{ 1, 0, 0 }, 2, 1);
    try quad(&triangles, .{ .{ s, -s, s }, .{ s, s, s }, .{ s, s, -s }, .{ s, -s, -s } }, .{ -1, 0, 0 }, 3, 0);
    try quad(&triangles, .{ .{ s, -s, -s }, .{ s, s, -s }, .{ -s, s, -s }, .{ -s, -s, -s } }, .{ 0, 0, 1 }, 4, 0);
    try quad(&triangles, .{ .{ -s, -s, s }, .{ -s, s, s }, .{ s, s, s }, .{ s, -s, s } }, .{ 0, 0, -1 }, 5, 0);
    var instances: [6]Instance = @splat(.{ .lit = true, .least_texels = 8 });
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &instances,
        .materials = &.{ .{ .albedo = .{ 0.8, 0.8, 0.8 } }, .{ .albedo = .{ 0.9, 0.1, 0.1 } } },
        .images = &.{},
        .lights = &.{.{ .kind = .point, .position = .{ 0, 1.5, 0 }, .color = .{ 4, 4, 4 }, .range = 10, .direct = false }},
    };
    const settings: Settings = .{ .texels_per_unit = 2, .rays = 32, .bounces = 2, .probe_spacing = 1.5 };
    var control: Control = .{};
    var result = try bake(testing.allocator, scene, settings, &control);
    defer result.deinit(testing.allocator);
    // The white wall across from the red one is redder than it is green.
    const across = meanOf(result, 3);
    try testing.expect(across[0] > across[1] * 1.1);
    // The floor is lit by bounces alone - the lamp's own light is not baked.
    const floor = meanOf(result, 0);
    try testing.expect(floor[1] > 0.05);
    // No probe is in the open but those inside the room, all of them.
    for (result.probes.valid) |v| try testing.expect(v);
    const middle = probeLight(result.probes, .{ 0, 0, 0 }).?;
    try testing.expect(middle[0] > 0);

    var again = try bake(testing.allocator, scene, settings, &control);
    defer again.deinit(testing.allocator);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(result.pixels), std.mem.sliceAsBytes(again.pixels));
}

test "a cancelled bake stops, and says so" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -2, 0, 2 }, .{ 2, 0, 2 }, .{ 2, 0, -2 }, .{ -2, 0, -2 } }, .{ 0, 1, 0 }, 0, 0);
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = true, .least_texels = 8 }},
        .materials = &.{.{}},
        .images = &.{},
        .lights = &.{},
    };
    const job = try Bake.start(testing.allocator, scene, .{ .texels_per_unit = 64, .rays = 256 });
    job.cancel();
    try testing.expectError(error.Cancelled, job.finish());
}

test "probes round a probe inside something leave it out" {
    var samples = [_][12]f32{ @splat(1), @splat(3) };
    var valid = [_]bool{ true, false };
    const probes: Probes = .{ .origin = .{ 0, 0, 0 }, .spacing = 1, .counts = .{ 2, 1, 1 }, .samples = &samples, .valid = &valid };
    try testing.expectEqual(@as(f32, 1), probeLight(probes, .{ 0.9, 0, 0 }).?[0]);
}

test {
    _ = bvh;
}

test "a volume's probe over a floor: the rays down meet it as far off as they lean, its colour and which lights see it; up, the sky" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -50, 0, 50 }, .{ 50, 0, 50 }, .{ 50, 0, -50 }, .{ -50, 0, -50 } }, .{ 0, 1, 0 }, 0, 0);
    // A sun overhead, and a lamp under the floor that sees none of it.
    const lights = [_]Light{
        .{ .kind = .sun, .direction = .{ 0, 1, 0 }, .color = .{ 0, 0, 0 }, .direct = false },
        .{ .kind = .point, .position = .{ 0, -1, 0 }, .range = 10, .color = .{ 1, 1, 1 }, .direct = false },
    };
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{.{ .lit = false, .least_texels = 8 }},
        .materials = &.{.{ .albedo = .{ 0.5, 0.25, 0.125 } }},
        .images = &.{},
        .lights = &.{},
        .volume_lights = &lights,
    };
    var control: Control = .{};
    var volume = try bakeVolume(testing.allocator, scene, .{ .rays = 16, .sky = .{ 0.2, 0.3, 0.4 } }, .{ .origin = .{ 0, 1, 0 }, .spacing = 1, .counts = .{ 1, 1, 1 } }, &control);
    defer volume.deinit(testing.allocator);
    try testing.expect(volume.valid[0]);
    var down: usize = 0;
    for (0..volume.grid.rays) |k| {
        const way = volumeWay(k, volume.grid.rays);
        const hit = volume.hits[k];
        if (way[1] < -0.05) {
            down += 1;
            try testing.expectApproxEqAbs(1 / -way[1], hit.distance, 0.001);
            try testing.expectApproxEqAbs(@as(f32, 0.25), hit.albedo[1], 0.001);
            // The dark sun is seen, the lamp under the floor is not.
            try testing.expectEqual(@as(u32, 0b01), hit.lights);
        } else if (way[1] > 0.05) try testing.expect(hit.distance < 0);
    }
    try testing.expect(down > 20);
    // Its distances: straight down, the floor a unit off; up, as far as kept.
    const below = volume.depth[0][volumeDepthTexel(.{ 0, -1, 0 })];
    try testing.expectApproxEqAbs(@as(f32, 1), below[0], 0.15);
    const above = volume.depth[0][volumeDepthTexel(.{ 0, 1, 0 })];
    try testing.expectApproxEqAbs(@as(f32, 1.5), above[0], 0.01);

    // Finer: twice the rays, half again as many down, the floor as far.
    var fine = try bakeVolume(testing.allocator, scene, .{ .rays = 16, .sky = .{ 0.2, 0.3, 0.4 } }, .{ .origin = .{ 0, 1, 0 }, .spacing = 1, .counts = .{ 1, 1, 1 }, .rays = 128 }, &control);
    defer fine.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 128), fine.hits.len);
    var fine_down: usize = 0;
    for (0..128) |k| {
        if (volumeWay(k, 128)[1] < -0.05) fine_down += 1;
    }
    try testing.expect(fine_down > down * 3 / 2);
    try testing.expectApproxEqAbs(@as(f32, 1), fine.depth[0][volumeDepthTexel(.{ 0, -1, 0 })][0], 0.15);
}

/// The texel of a probe's unfolded octahedron whose way is nearest `way`.
fn volumeDepthTexel(way: [3]f32) usize {
    var best: usize = 0;
    var most: f32 = -2;
    for (0..volume_depth_side) |y| for (0..volume_depth_side) |x| {
        const d = dot(vec(octahedralWay(x, y, volume_depth_side)), vec(way));
        if (d > most) {
            most = d;
            best = y * volume_depth_side + x;
        }
    };
    return best;
}

test "bilinear lightmap sampling at UV endpoints never blends a neighbouring dark instance" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -2, 0, 2 }, .{ 2, 0, 2 }, .{ 2, 0, -2 }, .{ -2, 0, -2 } }, .{ 0, 1, 0 }, 0, 0);
    try quad(&triangles, .{ .{ 8, 0, -2 }, .{ 12, 0, -2 }, .{ 12, 0, 2 }, .{ 8, 0, 2 } }, .{ 0, -1, 0 }, 1, 0);
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{ .{ .lit = true, .least_texels = 8 }, .{ .lit = true, .least_texels = 8 } },
        .materials = &.{.{ .albedo = .{ 0, 0, 0 } }},
        .images = &.{},
        .lights = &.{.{ .kind = .sun, .direction = .{ 0, 1, 0 }, .color = .{ 1, 1, 1 }, .direct = true }},
    };
    var control: Control = .{};
    var result = try bake(testing.allocator, scene, .{ .texels_per_unit = 2, .rays = 1, .denoise = false }, &control);
    defer result.deinit(testing.allocator);
    for (result.places, 0..) |place, instance| {
        for ([_]f32{ 0, 1 }) |u| {
            const x = (place[2] + u * place[0]) * @as(f32, @floatFromInt(result.width)) - 0.5;
            const y: usize = @intFromFloat((place[3] + 0.5 * place[1]) * @as(f32, @floatFromInt(result.height)));
            const lo: usize = @intFromFloat(@floor(x));
            const frac = x - @floor(x);
            const hi = @min(lo + 1, result.width - 1);
            const sampled = result.pixels[y * result.width + lo][0] * (1 - frac) + result.pixels[y * result.width + hi][0] * frac;
            try testing.expectApproxEqAbs(@as(f32, if (instance == 0) 1 else 0), sampled, 0.001);
        }
    }
}

test "a small box's shadow on a floor is in the lightmap at the texels asked, and one too small for them says how much coarser it baked" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    // A floor four across, and a box twenty centimetres across on it.
    try quad(&triangles, .{ .{ -2, 0, 2 }, .{ 2, 0, 2 }, .{ 2, 0, -2 }, .{ -2, 0, -2 } }, .{ 0, 1, 0 }, 0, 0);
    const h: f32 = 0.1;
    try quad(&triangles, .{ .{ -h, 2 * h, h }, .{ h, 2 * h, h }, .{ h, 2 * h, -h }, .{ -h, 2 * h, -h } }, .{ 0, 1, 0 }, 1, 0);
    try quad(&triangles, .{ .{ -h, 0, h }, .{ h, 0, h }, .{ h, 2 * h, h }, .{ -h, 2 * h, h } }, .{ 0, 0, 1 }, 1, 0);
    try quad(&triangles, .{ .{ h, 0, -h }, .{ -h, 0, -h }, .{ -h, 2 * h, -h }, .{ h, 2 * h, -h } }, .{ 0, 0, -1 }, 1, 0);
    try quad(&triangles, .{ .{ h, 0, h }, .{ h, 0, -h }, .{ h, 2 * h, -h }, .{ h, 2 * h, h } }, .{ 1, 0, 0 }, 1, 0);
    try quad(&triangles, .{ .{ -h, 0, -h }, .{ -h, 0, h }, .{ -h, 2 * h, h }, .{ -h, 2 * h, -h } }, .{ -1, 0, 0 }, 1, 0);
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{ .{ .lit = true, .least_texels = 8 }, .{ .lit = true, .least_texels = 8 } },
        .materials = &.{.{ .albedo = .{ 0.5, 0.5, 0.5 } }},
        .images = &.{},
        // The sun half way up the sky to +x: the box's shadow falls as
        // long as it is high, toward -x.
        .lights = &.{.{ .kind = .sun, .direction = .{ 0.7071, 0.7071, 0 }, .color = .{ 1, 1, 1 }, .direct = true }},
    };
    var control: Control = .{};
    var result = try bake(testing.allocator, scene, .{ .texels_per_unit = 16, .rays = 8, .bounces = 1, .denoise = false }, &control);
    defer result.deinit(testing.allocator);
    try testing.expectEqual(@as(f32, 1), result.density);
    try testing.expectEqual(@as(u32, 0), result.left_out);
    // The floor in the box's shadow, beside it away from the sun: dark. On
    // its sunny side, and a metre off: the sun's light.
    const floorAt = struct {
        fn f(r: Result, x: f32, z: f32) f32 {
            const place = r.places[0];
            const size: f32 = @floatFromInt(r.width);
            const u = (x + 2) / 4;
            const v = (2 - z) / 4;
            const px: usize = @intFromFloat((u * place[0] + place[2]) * size);
            const py: usize = @intFromFloat((v * place[1] + place[3]) * size);
            return r.pixels[py * r.width + px][0];
        }
    }.f;
    try testing.expect(floorAt(result, -0.2, 0) < 0.2 * floorAt(result, 1, 1));
    try testing.expect(floorAt(result, 0.25, 0) > 0.8 * floorAt(result, 1, 1));

    // Held to sixteen texels across, the floor - larger than that - is cut
    // to it, and the box made smaller beside it.
    var small = try bake(testing.allocator, scene, .{ .texels_per_unit = 16, .max_size = 16, .rays = 4, .bounces = 1, .denoise = false }, &control);
    defer small.deinit(testing.allocator);
    try testing.expect(small.density < 1);
    try testing.expectEqual(@as(u32, 1), small.cut);
}

test "a large square leaves the room beside it to smaller ones: the skyline packs what shelves could not" {
    var wanted: [8]u32 = undefined;
    wanted[0] = 100;
    for (wanted[1..]) |*w| w.* = 28;
    var order: [8]u32 = undefined;
    for (&order, 0..) |*o, i| o.* = @intCast(i);
    var rects: [8]Rect = undefined;
    var skyline: [10]Atlas.Span = undefined;
    // On shelves 128 across, the 100 makes the first one 100 tall: one of
    // the 28s goes beside it and four under it, and two do not fit. Packed
    // low, four go beside it and three under it.
    try testing.expect(Atlas.pack(&order, &wanted, &rects, 128, 1, false, &skyline));
    for (rects, 0..) |a, i| {
        try testing.expect(a.size > 0 and a.x + a.size <= 128 and a.y + a.size <= 128);
        for (rects[i + 1 ..]) |b| try testing.expect(a.x + a.size <= b.x or b.x + b.size <= a.x or a.y + a.size <= b.y or b.y + b.size <= a.y);
    }
}

test "a mesh baked with twice the texels a unit is given a square twice as large" {
    var triangles: std.ArrayList(Triangle) = .empty;
    defer triangles.deinit(testing.allocator);
    try quad(&triangles, .{ .{ -1, 0, 1 }, .{ 1, 0, 1 }, .{ 1, 0, -1 }, .{ -1, 0, -1 } }, .{ 0, 1, 0 }, 0, 0);
    try quad(&triangles, .{ .{ 2, 0, 1 }, .{ 4, 0, 1 }, .{ 4, 0, -1 }, .{ 2, 0, -1 } }, .{ 0, 1, 0 }, 1, 0);
    const scene: Scene = .{
        .triangles = triangles.items,
        .instances = &.{ .{ .lit = true, .least_texels = 8 }, .{ .lit = true, .least_texels = 8, .scale = 2 } },
        .materials = &.{.{}},
        .images = &.{},
        .lights = &.{},
    };
    var control: Control = .{};
    var result = try bake(testing.allocator, scene, .{ .texels_per_unit = 16, .rays = 1, .bounces = 0, .denoise = false }, &control);
    defer result.deinit(testing.allocator);
    // A place is its square less a texel round it: 31 of 32, 63 of 64.
    const size: f32 = @floatFromInt(result.width);
    try testing.expectApproxEqAbs((result.places[0][0] * size + 1) * 2, result.places[1][0] * size + 1, 1e-3);
}
