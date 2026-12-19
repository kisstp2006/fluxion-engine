// SPDX-License-Identifier: MIT OR Apache-2.0

//! The 3D layer: every `MeshInstance3D` a camera sees, lit as real surfaces
//! are, drawn with a depth test before the 2D world and the interface go
//! over it.
//!
//! What is drawn is gathered each frame, surface by surface, left out where
//! its mesh is off the camera's frustum, and sorted: solid surfaces grouped
//! by how they are drawn - one draw for every instance of a surface with the
//! same shader, pictures, material and sides culled - then see-through ones
//! back to front, after them.
//!
//! **Light.** A surface is lit by how much of it is metal and how rough it
//! is - the model a glTF material is written for - by up to four
//! `DirectionalLight3D`s, the eight `PointLight3D`s and `SpotLight3D`s
//! nearest it that reach it, of the sixty-four the frame keeps (those the
//! camera sees, nearest first), and the light from everywhere. Colours are
//! made linear as they are read - a picture's, a material's - and light
//! adds up as it does: brighter than white where it is.
//!
//! **Shadows.** A light with `shadow` on has what it lights cast one: see
//! `shadows3d.zig`. Before the world is drawn, what each such light sees of
//! it is drawn into the shadow atlas - each mesh with `cast_shadow` whose
//! box is in a light's view, drawn by its own shader's caster - and the
//! world is then lit through it. A light keeps its tiles from draw to draw,
//! and a view whose light and casters are as they were - its signature the
//! same - is not drawn again: a still room's lamps cost nothing after the
//! first frame, in every render view that sees them.
//!
//! **Cookies.** A spot light's `cookie` is drawn into a tile of the cookie
//! atlas - sixteen pictures at most in a frame - the first frame it is
//! needed, and the light takes its colours across its cone.
//!
//! **Decals.** The forty-eight `Decal`s nearest the camera are laid onto
//! the surfaces inside their boxes by the surfaces' shader, their pictures
//! tiles of the same atlas: see `decals.zig`.
//!
//! **The environment.** The first `Environment` that is visible says what
//! is behind everything, the light from everywhere, the fog, and how the
//! light becomes a picture: exposure, tone and glow - see `post3d.zig`.
//! With none, a little grey light from everywhere, and the light as it is.
//!
//! **Smoothing.** With `Lighting.antialias`, the project's `msaa_3d` -
//! several samples a pixel, as many as the device has up to it - and its
//! `screen_space_aa`. Its `taa` draws the view through a projection moved
//! by a part of a pixel each frame (`Smoothing.jitter`) and adds the light
//! to what the view gathered, taken back along each pixel's motion: see
//! `post3d.zig` and `render/smoothing.zig`. Last frame's view and
//! projection are kept without the jitter, and every motion is worked out
//! without it.
//!
//! **Worlds.** A draw sees the world its camera is in: everything under a
//! `World3D` is one of its own - its meshes, lights, environment and fog -
//! and the rest is the main world. See `worlds3d.zig`.
//!
//! **Fog volumes.** The eight `FogVolume`s nearest the camera are walked
//! through on the way to each pixel of a surface: see `fog_volumes.zig`.
//! Drawn over something - a skybox - they are over it too where no surface
//! is: see `fog_backdrop.zig`.
//!
//! A surface's material is, first found: the material of a `Material3D`
//! beside the `MeshInstance3D`, the surface's own, or plain. A material
//! that names a `.shader3d` is drawn with it - see `shader3d.zig` - given
//! the numbers the material's file gives it, and over them the entity's.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");
const rhi = @import("fluxion_rhi");
const shader = @import("fluxion_shader");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const Color = @import("../math/color.zig").Color;
const hierarchy = @import("../scene/hierarchy.zig");
const Transform3D = @import("../scene/transform3d.zig").Transform3D;
const components3d = @import("render3d_components.zig");
const lightmaps = @import("lightmaps.zig");
const mesh = @import("mesh.zig");
const MorphWeights3D = @import("morph.zig").MorphWeights3D;
const post3d = @import("post3d.zig");
const culling = @import("culling.zig");
const merge3d = @import("merge3d.zig");
const World2D = @import("render_components.zig").World2D;
const debug3d = @import("debug3d.zig");
const reflection_probes = @import("reflection_probes.zig");
const probe_volumes = @import("probe_volumes.zig");
const material_maps = @import("material_maps.zig");
const screenFlip = @import("material.zig").screenFlip;
const shader3d = @import("shader3d.zig");
const smoothing = @import("smoothing.zig");
const smooth = @import("fluxion_smooth");
const shadow_moments = @import("shadow_moments.zig");
const froxel_fog = @import("froxel_fog.zig");
const shaders = @import("shaders.zig");
const shadows3d = @import("shadows3d.zig");
const area_lobes = @import("area_lobes.zig");
const shading = @import("shading.zig");
const UniformBlocks = @import("uniform_blocks.zig").UniformBlocks;
const View3D = @import("view3d.zig").View3D;
const fog_volumes = @import("fog_volumes.zig");
const decals = @import("decals.zig");
const fog_backdrop = @import("fog_backdrop.zig");
const sky = @import("sky.zig");
const skyboxes = @import("skyboxes.zig");
const worlds3d = @import("worlds3d.zig");
const billboards = @import("billboards.zig");

const MeshInstance3D = components3d.MeshInstance3D;
const MaterialHandle = @import("materials.zig").MaterialHandle;
const Material3D = components3d.Material3D;
const Material3DData = components3d.Material3DData;
const DirectionalLight3D = components3d.DirectionalLight3D;
const PointLight3D = components3d.PointLight3D;
const SpotLight3D = components3d.SpotLight3D;
const AreaLight3D = components3d.AreaLight3D;
const Falloff = components3d.Falloff;
const lightmapper = @import("fluxion_lightmapper");
const Environment = components3d.Environment;
const Sky3D = components3d.Sky3D;
const SkyBox3D = components3d.SkyBox3D;
const GiMode = components3d.GiMode;
const LightmapGI = components3d.LightmapGI;

const Frame = shader3d.Frame;
const Look = shader3d.Look;
const Lights = shader3d.Lights;
const Instance = shader3d.Instance;
const Way = shader3d.Way;

const log = std.log.scoped(.fluxion_engine);

/// The light from everywhere a world gets with no `Environment`.
pub const ambient: Color = .{ .r = 0.25, .g = 0.25, .b = 0.25, .a = 1 };

/// What lights a world that has no light of its own, where it is asked for:
/// an editor's view of a scene with none.
pub const preview_light: struct { toward: math.Vec3, color: Color } = .{
    .toward = .init(0.4, 0.8, 0.45),
    .color = .{ .r = 0.9, .g = 0.9, .b = 0.88, .a = 1 },
};

/// A picture's colour, as light adds up.
/// The frame's light from everywhere, in linear colour: a sky's where it
/// sheds some, else the environment's ambient light, else the editor's
/// grey. What a surface takes where nothing else lights it, and what a
/// fog volume gives back in its colour.
fn ambientOf(environment: ?Environment, lit: ?sky.Lit) [3]f32 {
    if (lit) |held| if (held.sky.ambient_energy > 0) return sky.ambientOf(held);
    if (environment) |held| {
        const around = linear(held.ambient_color);
        return .{ around[0] * held.ambient_energy, around[1] * held.ambient_energy, around[2] * held.ambient_energy };
    }
    return .{ ambient.r, ambient.g, ambient.b };
}

pub fn linear(c: Color) [4]f32 {
    return .{ toLinear(c.r), toLinear(c.g), toLinear(c.b), c.a };
}

fn toLinear(v: f32) f32 {
    const x = @max(v, 0);
    return if (x <= 0.04045) x / 12.92 else std.math.pow(f32, (x + 0.055) / 1.055, 2.4);
}

const no_params = std.math.maxInt(u32);
/// What an item that no skeleton bends has for its skin.
const no_skin = std.math.maxInt(u32);

/// The side of a cell of the world the probes' light is worked out once
/// for, in metres: see `Renderer3D.giOf`.
const probe_cell = 1.0;

fn cellIndex(along: f32) i32 {
    return @intFromFloat(std.math.clamp(@floor(along / probe_cell), -1.0e6, 1.0e6));
}

/// A probes' sample a draw worked out, and for which cell.
const ProbeCell = struct {
    at: u32,
    /// How much of the first sun reaches it, where the probes baked that.
    sun: f32,
    middle: [3]f32,

    /// What a mesh lit by it is told, as `Renderer3D.giOf` says.
    fn gi(self: ProbeCell) [4]f32 {
        return .{ -@as(f32, @floatFromInt(self.at)) - 1, self.sun, 0, 0 };
    }
};

/// How much of a still pixel temporal antialiasing takes from this frame,
/// once the view has gathered a few: the rest is what it gathered.
const taa_blend = 0.1;

/// An entity's place this frame and last, by the frame `App.smoothing`
/// counts: what the motion pass takes a vertex back through.
const Places = struct { now: math.Mat4, before: math.Mat4, frame: u64 };

/// What bends by each of a skeleton's bones - the first three rows of its
/// place times its inverse bind matrix - this frame and last, as `Places`.
const BonesKept = struct {
    now: std.ArrayList(Bend) = .empty,
    before: std.ArrayList(Bend) = .empty,
    frame: u64,

    fn deinit(self: *BonesKept, gpa: Allocator) void {
        self.now.deinit(gpa);
        self.before.deinit(gpa);
    }
};

/// The first three rows of what bends by a bone: its place times its
/// inverse bind matrix, as the 3D shader's `Skin` block has it.
const Bend = [3][4]f32;

/// A skeleton this draw bends meshes by: where its bones' bends are in
/// `bends` this frame and in `bends_before` last frame, and its pose's
/// revision, for what a shadow keeps.
const Bending = struct { first: u32, count: u32, revision: u64 };

/// Which `Skin` block a draw binds: a skeleton's bones, all of a mesh's
/// with no sets of them - `set` nought - or those of one of its sets, by
/// where the set's bones are.
const SkinKey = struct { skeleton: ecs.Entity, set: usize };

/// A mesh as an entity's `MorphWeights3D` draws it: its vertices moved by
/// its morphs, in a buffer of the entity's own - see `Renderer3D.morphedOf`.
const Morphed = struct {
    buffer: rhi.Buffer,
    vertices: []mesh.Vertex,
    /// The weights and the making of the mesh - `mesh.Kept.stamp` - they
    /// were moved for, once they are.
    weights: [mesh.max_morphs]f32 = @splat(0),
    stamp: u64 = 0,
    made: bool = false,
    /// Counts up each time they are moved again: for what a shadow keeps.
    revision: u64 = 0,
    /// The frame it was last drawn in.
    frame: u64,

    fn deinit(self: *Morphed, gpa: Allocator, device: *rhi.Device) void {
        device.destroyBuffer(self.buffer);
        gpa.free(self.vertices);
    }
};

/// The flat normal map: what a material with none is read with.
const flat_normal = [4]u8{ 128, 128, 255, 255 };

/// The coarsest level of `made` whose distance from the whole would cover
/// no more than `threshold` pixels on `view`'s picture, where `bounds` is:
/// null for the whole mesh.
fn lodOf(made: *const mesh.Mesh, bounds: math.Aabb, model: math.Mat4, view: View3D, threshold: f32) ?usize {
    // A mesh a skeleton bends is drawn whole: its levels are measured as it
    // was made, and only its shadows take them, where a texel hides them.
    if (made.lods.len == 0 or made.skin.len > 0 or !(threshold > 0)) return null;
    // Pixels a metre is there: nearest side of the box, for a box the
    // camera is in drawn whole.
    const per_metre = switch (view.projection) {
        .perspective => per: {
            const far = distanceTo(bounds, view.position);
            if (!(far > 0)) return null;
            break :per view.height / (2 * far * @tan(view.fov / 2));
        },
        .orthogonal => view.height / (2 * @max(view.size, 1e-6)),
    };
    return coarsest(made.lods, scaleOf(model) * per_metre, threshold);
}

/// The mesh's units to metres: its largest scale.
fn scaleOf(model: math.Mat4) f32 {
    return @max(model.cols[0].xyz().len(), model.cols[1].xyz().len(), model.cols[2].xyz().len());
}

/// The coarsest of `lods` whose distance from the whole, `per_unit` pixels
/// a unit of the mesh, is no more than `threshold` pixels: null for the
/// whole mesh.
fn coarsest(lods: []const mesh.Lod, per_unit: f32, threshold: f32) ?usize {
    if (!(threshold > 0) or !(per_unit > 0)) return null;
    var chosen: ?usize = null;
    for (lods, 0..) |level, at| {
        if (level.distance * per_unit > threshold) break;
        chosen = at;
    }
    return chosen;
}

/// How many texels a metre at `at` is on the tile of `shadow_view`, the
/// most either way across it: the steepest the tile's picture changes
/// there. Endless at or behind a lamp.
fn texelsPerMetre(shadow_view: shadows3d.View, at: math.Vec3) f32 {
    const m = shadow_view.render;
    const clip = m.mulVec4(at.vec4(1));
    if (!(clip.w > 1e-6)) return std.math.inf(f32);
    var most: f32 = 0;
    // How x and y over w change with the place: each row's part, less w's.
    inline for (.{ "x", "y" }) |axis| {
        const across = @field(clip, axis);
        var gradient: [3]f32 = undefined;
        for (&gradient, 0..) |*g, i| g.* = (@field(m.cols[i], axis) * clip.w - m.cols[i].w * across) / (clip.w * clip.w);
        most = @max(most, @sqrt(gradient[0] * gradient[0] + gradient[1] * gradient[1] + gradient[2] * gradient[2]));
    }
    return most * @as(f32, @floatFromInt(shadow_view.tile.size)) / 2;
}

/// How many pixels across `box` is on `view`'s picture at most: its
/// diagonal, at its nearest side's distance. Endless for a box the camera
/// is in.
fn pixelsAcross(box: math.Aabb, view: View3D) f32 {
    const per_metre = switch (view.projection) {
        .perspective => per: {
            const far = distanceTo(box, view.position);
            if (!(far > 0)) return std.math.inf(f32);
            break :per view.height / (2 * far * @tan(view.fov / 2));
        },
        .orthogonal => view.height / (2 * @max(view.size, 1e-6)),
    };
    return box.max.sub(box.min).len() * per_metre;
}

/// How far `point` is from the nearest side of `box`: nought inside it.
fn distanceTo(box: math.Aabb, point: math.Vec3) f32 {
    const nearest = point.max(box.min).min(box.max);
    return nearest.sub(point).len();
}

/// What the draws of a frame drew together.
pub const Totals = struct {
    meshes: u32 = 0,
    draw_calls: u32 = 0,
    triangles: u64 = 0,
    culled: u32 = 0,
    shadow_views_drawn: u32 = 0,
    /// How long the draws took, part by part, in nanoseconds: gathering and
    /// uploading what is drawn, the shadows, the geometry pass and the
    /// screen's occlusion, the surfaces, and turning the light into a
    /// picture.
    parts_ns: [parts]u64 = @splat(0),

    pub const parts = 5;
    pub const part_names = [parts][]const u8{ "gather", "shadows", "geometry", "surfaces", "post" };
    /// The views of a frame whose parts the card's clock times, each with
    /// a mark before its first part and after each: `timed_views` times
    /// `parts + 1` marks from nought, in the order drawn. See `gpuParts`.
    pub const timed_views = rhi.max_timestamps / (parts + 1);

    /// What the card spent on each part, in nanoseconds, every view timed
    /// together, from the marks of a frame its device gave back.
    pub fn gpuParts(timings: *const rhi.Timings) [parts]u64 {
        var out: [parts]u64 = @splat(0);
        for (0..timed_views) |view| for (&out, 0..) |*sum, part| {
            const first = view * (parts + 1) + part;
            sum.* += timings.between(first, first + 1) orelse 0;
        };
        return out;
    }

    fn add(self: *Totals, drew: *const Renderer3D) void {
        for (&self.parts_ns, drew.parts_ns) |*sum, ns| sum.* += ns;
        self.meshes += drew.drawn;
        self.draw_calls += drew.draw_calls;
        self.triangles += drew.triangles;
        self.culled += drew.culled;
        self.shadow_views_drawn += drew.shadow_views_drawn;
    }
};

/// What is drawn of one surface, before it is sorted.
/// What a pass has bound so far, for each binding asked for again with
/// the same thing to be skipped. Every backend keeps what is bound for the
/// whole of a pass, across pipelines, so only a change need be a command:
/// hundreds of surfaces in a row read the same frame, lights, shadow map
/// and fog, and often the same pictures. Made afresh at each pass's start,
/// and after anything that binds behind its back.
const Binder = struct {
    list: *rhi.CommandList,
    pipeline: ?rhi.Pipeline = null,
    uniforms: [slots]?Range = @splat(null),
    textures: [slots]?Picture = @splat(null),
    vertices: [3]?Vertices = @splat(null),
    index: ?rhi.Buffer = null,
    /// How many commands were not written: the frame's numbers say it.
    skipped: u32 = 0,

    const slots = 16;
    const Range = struct { buffer: rhi.Buffer, offset: u32, size: u32 };
    const Picture = struct { texture: rhi.Texture, sampler: rhi.Sampler };
    const Vertices = struct { buffer: rhi.Buffer, offset: u32 };

    fn setPipeline(self: *Binder, pipeline: rhi.Pipeline) !void {
        if (self.pipeline) |held| if (std.meta.eql(held, pipeline)) {
            self.skipped += 1;
            return;
        };
        self.pipeline = pipeline;
        try self.list.setPipeline(pipeline);
    }

    fn uniform(self: *Binder, slot: u32, buffer: rhi.Buffer) !void {
        if (self.same(Range, &self.uniforms, slot, .{ .buffer = buffer, .offset = 0, .size = 0 })) return;
        try self.list.setUniformBuffer(slot, buffer);
    }

    fn uniformRange(self: *Binder, slot: u32, buffer: rhi.Buffer, offset: u32, size: u32) !void {
        if (self.same(Range, &self.uniforms, slot, .{ .buffer = buffer, .offset = offset, .size = size })) return;
        try self.list.setUniformBufferRange(slot, buffer, offset, size);
    }

    fn texture(self: *Binder, slot: u32, picture: rhi.Texture, sampler: rhi.Sampler) !void {
        if (self.same(Picture, &self.textures, slot, .{ .texture = picture, .sampler = sampler })) return;
        try self.list.setTexture(slot, picture, sampler);
    }

    fn vertexBuffer(self: *Binder, slot: u32, buffer: rhi.Buffer, offset: u32) !void {
        if (self.same(Vertices, &self.vertices, slot, .{ .buffer = buffer, .offset = offset })) return;
        try self.list.setVertexBuffer(slot, buffer, offset);
    }

    fn indexBuffer(self: *Binder, buffer: rhi.Buffer) !void {
        if (self.index) |held| if (std.meta.eql(held, buffer)) {
            self.skipped += 1;
            return;
        };
        self.index = buffer;
        try self.list.setIndexBuffer(buffer, .u32);
    }

    /// Whether `slot` holds `value` already; else it does from now on. A
    /// slot past what is kept is never the same.
    fn same(self: *Binder, comptime T: type, kept: []?T, slot: u32, value: T) bool {
        if (slot >= kept.len) return false;
        if (kept[slot]) |held| if (std.meta.eql(held, value)) {
            self.skipped += 1;
            return true;
        };
        kept[slot] = value;
        return false;
    }
};

const Item = struct {
    way: u8,
    transparent: bool,
    /// Drawn over everything else, with a depth of its own: on one of the
    /// view's `front_layers`.
    front: bool = false,
    compiled: *shader3d.Compiled,
    gpu: mesh.Gpu,
    /// The whole mesh's indices, or a coarser level's.
    index_buffer: rhi.Buffer,
    /// Whether its depth was drawn before its light this draw.
    depth_first: bool = false,
    /// Whether it is a surface's line: drawn with its light and in no other pass.
    outline: bool = false,
    /// Whether it reads what was drawn before it.
    transmits: bool = false,
    first_index: u32,
    index_count: u32,
    /// Albedo, emission, metal and roughness, normal, occlusion.
    textures: [5]rhi.Texture,
    maps: rhi.Texture,
    sampler: rhi.Sampler,
    /// Its material's numbers, among the frame's.
    look: u32,
    /// Its shader's own numbers, among the frame's, or `no_params`.
    params: u32,
    /// How far in front of the camera its middle is.
    depth: f32,
    /// How far from the camera its nearest point is.
    near: f32 = 0,
    /// Where its `Instance` is in `gathered`.
    instance: u32,
    /// The bones it is bent by, among this draw's skins, or `no_skin`.
    skin: u32 = no_skin,
    /// Which moving of its vertices by its morphs it draws - see
    /// `Morphed.revision` - or nought for a mesh drawn as it was made.
    morph: u64 = 0,
    /// Whether its depth is drawn by its shader's solid caster: the
    /// engine's own, its alpha cutting nothing, reading no picture.
    solid: bool = false,

    /// Solid ones first, grouped by how they are drawn and then nearest
    /// first; see-through ones after, furthest first.
    fn lessThan(a: Item, b: Item) bool {
        return before({}, a, b);
    }

    fn before(_: void, a: Item, b: Item) bool {
        if (a.front != b.front) return !a.front;
        if (a.transparent != b.transparent) return !a.transparent;
        if (a.transparent) return a.depth > b.depth;
        return switch (order(a, b)) {
            .lt => true,
            .gt => false,
            .eq => a.depth < b.depth,
        };
    }

    fn order(a: Item, b: Item) std.math.Order {
        const keys_a = keysOf(a);
        const keys_b = keysOf(b);
        for (keys_a, keys_b) |x, y| {
            if (x != y) return std.math.order(x, y);
        }
        return .eq;
    }

    fn keysOf(item: Item) [15]u64 {
        return .{
            @as(u64, item.way) | @as(u64, @intFromBool(item.outline)) << 8, @intFromPtr(item.compiled), item.textures[0].toInt(),
            item.textures[1].toInt(), item.textures[2].toInt(),                item.textures[3].toInt(),
            item.textures[4].toInt(), item.sampler.toInt(),                    item.gpu.vertices.toInt(),
            item.first_index,         @as(u64, item.look) << 32 | item.params, item.index_count,
            item.skin,                item.index_buffer.toInt(),         item.maps.toInt(),
        };
    }

    /// Whether `b` is drawn in the same draw as `a`.
    fn joins(a: Item, b: Item) bool {
        return a.front == b.front and order(a, b) == .eq and std.meta.eql(a.gpu, b.gpu);
    }
};

/// What a material is drawn as, the same for every surface that has it in
/// a draw: see `Renderer3D.surfaceLookOf`.
const SurfaceLook = struct {
    compiled: *shader3d.Compiled,
    textures: [5]rhi.Texture,
    /// What it reads past those: see `material_maps.zig`.
    maps: rhi.Texture,
    sampler: rhi.Sampler,
    look: u32,
    way: u8,
    blend: bool,
    /// Its alpha cuts nothing: its depth may be the solid caster's.
    solid: bool,
    /// Whether a line is drawn round it.
    outline: bool = false,
    /// Whether it lets light through: see `seen_behind.zig`.
    transmits: bool = false,
};

/// A point or spot light the frame keeps.
const Lamp = struct {
    place: math.Vec3,
    range: f32,
    /// Its colour times its energy, linear.
    color: [3]f32,
    attenuation: f32,
    /// The way it shines; nought for a point light.
    aim: math.Vec3,
    /// The cosine of the edge of its cone; -2 for a point light.
    edge: f32,
    cone: f32,
    /// How far it is from the camera.
    distance: f32,
    /// Its entity: which light it is from draw to draw.
    entity: u64 = 0,
    /// Half a spot light's cone, in radians.
    angle: f32 = 0,
    /// One where it falls off with the distance, nought toward its range.
    falloff: f32 = 0,
    /// Its gloss, times one.
    specular: f32 = 1,
    /// The nearest its light is counted from: see `lightmapper.lampNear`.
    near: f32 = lightmapper.least_lamp_distance,
    /// How wide it is: half a rectangle across and up, or a ball's radius and
    /// nought. Noughts for a point.
    half_size: [2]f32 = .{ 0, 0 },
    /// A spot light's up: its cookie's top.
    up: math.Vec3 = .unit_y,
    /// Its cookie's picture, and the tile of the cookie atlas it is in.
    cookie: rhi.Texture = .none,
    cookie_tile: u32 = 0,
    /// Its shadow, where it casts one.
    shadow: ?shadows3d.Settings = null,
    /// How much of its light the air throws back, a metre.
    air: f32 = 0,

    fn nearer(_: void, a: Lamp, b: Lamp) bool {
        return a.distance < b.distance;
    }
};

/// A sun the frame is lit by.
const Sun = struct {
    toward: math.Vec3,
    /// Its colour times its energy, linear.
    color: [4]f32,
    /// Its shadow, where it casts one.
    shadow: ?shadows3d.Sun = null,
    /// How much of its light the air throws back, a metre.
    air: f32 = 0,
};

/// A surface drawn into one view of the shadow atlas.
const ShadowItem = struct {
    view: u32,
    item: Item,
    /// Its caster stands: see `Caster.stands`.
    stands: bool = false,

    fn before(_: void, a: ShadowItem, b: ShadowItem) bool {
        if (a.view != b.view) return a.view < b.view;
        return Item.order(a.item, b.item) == .lt;
    }

    /// Drawn in one call: one view's, the same surface, all standing or all
    /// moving - the two are drawn into different atlases.
    fn joins(a: ShadowItem, b: ShadowItem) bool {
        return a.view == b.view and a.stands == b.stands and Item.joins(a.item, b.item);
    }
};

/// A surface that casts a shadow, and where its mesh is.
const Caster = struct {
    item: Item,
    bounds: math.Aabb,
    /// Its mesh's coarser levels and which surface of each it is, the
    /// mesh's units to metres and the pixels its level may be off by: each
    /// view of the atlas draws the coarsest its own texels allow, as the
    /// camera's picture does with its pixels. Empty for a mesh without.
    lods: []const mesh.Lod = &.{},
    surface: u32 = 0,
    scale: f32 = 1,
    threshold: f32 = 0,
    /// The level the camera draws it at, null for the whole mesh: a view of
    /// the atlas draws none finer.
    level: ?usize = null,
    /// Whether it is a still mesh the lightmap holds - whose shadow is in
    /// the bake, and which a baked sun's live shadow leaves out.
    still: bool = false,
    /// Whether it stands where it stood: a still mesh of the tree or of a
    /// batch, bent by no skeleton, whose shader reads no time. A view's
    /// standing casters are drawn into the standing atlas and copied from
    /// there while only what moves changes.
    stands: bool = false,

    fn lessThan(a: Caster, b: Caster) bool {
        return Item.order(a.item, b.item) == .lt;
    }
};

/// `list` in the order `lessThan` gives, those equal as they were: their
/// indices sorted, not they - an `Item` is large, and moving it about was
/// most of what sorting a frame's cost - and then each copied once into
/// `scratch`, which takes the list's place.
fn sortStable(comptime T: type, gpa: Allocator, list: *std.ArrayList(T), scratch: *std.ArrayList(T), order: *std.ArrayList(u32), comptime before: fn (T, T) bool) Allocator.Error!void {
    const items = list.items;
    if (items.len < 2) return;
    order.clearRetainingCapacity();
    try order.ensureTotalCapacity(gpa, items.len);
    for (0..items.len) |at| order.appendAssumeCapacity(@intCast(at));
    const Context = struct {
        items: []const T,
        pub fn lessThan(context: @This(), a: u32, b: u32) bool {
            const x = context.items[a];
            const y = context.items[b];
            if (before(x, y)) return true;
            if (before(y, x)) return false;
            return a < b;
        }
    };
    std.sort.pdq(u32, order.items, Context{ .items = items }, Context.lessThan);
    scratch.clearRetainingCapacity();
    try scratch.ensureTotalCapacity(gpa, items.len);
    for (order.items) |at| scratch.appendAssumeCapacity(items[at]);
    std.mem.swap(std.ArrayList(T), list, scratch);
}

const DistanceFade = struct {
    enabled: bool,
    begin: f32,
    length: f32,

    fn amount(self: DistanceFade, distance: f32) f32 {
        if (!self.enabled) return 1;
        const begin = @max(self.begin, 0);
        return 1 - std.math.clamp((distance - begin) / @max(self.length, 0.001), 0, 1);
    }
};

/// Lighting a draw asks for beyond the world's own.
pub const Lighting = struct {
    /// Light a world that has no `DirectionalLight3D` with `preview_light`.
    preview: bool = false,
    /// Smooth its edges as the project says: `msaa_3d` and
    /// `screen_space_aa`. Off, one sample a pixel and nothing over it.
    antialias: bool = false,
    /// A reflection probe's face: the light as it is drawn, before the
    /// screen's effects, kept in `captured` rather than drawn into the
    /// target; no reflection probe read, and nothing the geometry pass
    /// feeds. See `render/reflection_probes.zig`.
    capture: bool = false,
    /// Whether the lights' live shadows are drawn.
    shadows: bool = true,
    /// Which view this is, for what is gathered over frames - a camera, a
    /// render view - so that a picture of it taken after the frame, into
    /// another target, is the same view. None: the target drawn into.
    view: ?u64 = null,
};

pub const Renderer3D = struct {
    device: *rhi.Device,
    /// Null where the device draws into no depth format, and nothing 3D is
    /// drawn.
    depth_format: ?rhi.Format,
    /// The engine's own shader: a material with none of its own. This and
    /// the passes below are made by `prepare`, the first time anything 3D
    /// is drawn: null until then.
    /// The engine's own shader, by the shading of what it draws.
    plains: [shading.program_count]?shader3d.Compiled = @splat(null),
    /// Whether `prepare` failed.
    prepare_failed: bool = false,
    post: ?post3d.Post3D = null,
    /// What smooth surfaces reflect: see `render/reflection_probes.zig`.
    reflections: ?reflection_probes.Reflections = null,
    /// The light from everywhere of probe volumes: see `render/probe_volumes.zig`.
    volumes: ?probe_volumes.Volumes = null,
    /// The light of the last draw with `Lighting.capture`, until the next
    /// draw of its size.
    captured: ?rhi.Texture = null,
    frame: rhi.Buffer,
    /// The same, for what is drawn on the camera's front layers: its
    /// shadows looked for `front_shadow_reach` toward each light.
    front_frame: rhi.Buffer,
    /// Which of the two the surfaces drawn now read.
    frame_in_use: rhi.Buffer,
    lights: rhi.Buffer,
    instances: rhi.Buffer,
    /// How many instances the buffer has room for. Grown, never shrunk.
    capacity: u32,
    white: rhi.Texture,
    flat: rhi.Texture,
    /// The depth the last draw drew into - one sample a pixel, at its size
    /// - for what goes over it with a depth test; null after a draw with
    /// several.
    last_depth: ?rhi.Texture = null,

    gathered: std.ArrayList(Instance) = .empty,
    items: std.ArrayList(Item) = .empty,
    staging: std.ArrayList(Instance) = .empty,
    lamps: std.ArrayList(Lamp) = .empty,
    /// This draw's materials' numbers, each once.
    looks: std.ArrayList(Look) = .empty,
    look_found: std.AutoHashMapUnmanaged(u64, u32) = .empty,
    /// What each material a draw meets is drawn as - its shader, look and
    /// pictures - worked out the first time a surface has it, by its
    /// handle: hundreds of surfaces share a few dozen materials.
    surface_looks: std.AutoHashMapUnmanaged(u64, SurfaceLook) = .empty,
    /// This draw's shaders' own numbers, each set once.
    param_bytes: std.ArrayList(u8) = .empty,
    param_sets: std.ArrayList(struct { start: u32, len: u32 }) = .empty,
    param_found: std.AutoHashMapUnmanaged(u64, u32) = .empty,
    /// Both, in one buffer a draw binds a part of, the materials' first.
    blocks: UniformBlocks = .{ .label = "3D materials" },
    /// Where each material's numbers are in `blocks`, and each set of a
    /// shader's.
    look_offsets: std.ArrayList(u32) = .empty,
    param_offsets: std.ArrayList(u32) = .empty,
    /// This draw's skeletons, each once, by the skeleton's entity; their
    /// bones' bends this frame and last, one skeleton's after another's.
    bendings: std.AutoHashMapUnmanaged(ecs.Entity, Bending) = .empty,
    bends: std.ArrayList(Bend) = .empty,
    bends_before: std.ArrayList(Bend) = .empty,
    /// This draw's `Skin` blocks - a skeleton's bones as a mesh's surface is
    /// bent by them, each skeleton and set of bones once - with the pose's
    /// revision, for what a shadow keeps; by skeleton and set; and where
    /// each is in `blocks`.
    skins: std.ArrayList(shader3d.Skin) = .empty,
    skin_revisions: std.ArrayList(u64) = .empty,
    skin_found: std.AutoHashMapUnmanaged(SkinKey, u32) = .empty,
    skin_offsets: std.ArrayList(u32) = .empty,

    /// Each entity's place this frame and last, and each skeleton's bones:
    /// see `placeBefore`. Forgotten a few frames after last drawn.
    places: std.AutoHashMapUnmanaged(ecs.Entity, Places) = .empty,
    bones_kept: std.AutoHashMapUnmanaged(ecs.Entity, BonesKept) = .empty,
    /// Each entity's mesh at its morphs' weights, while they are not all
    /// nought: see `morphedOf`. Let go a few frames after it was last drawn.
    morphed: std.AutoHashMapUnmanaged(ecs.Entity, Morphed) = .empty,
    /// Each gathered instance's place last frame, its first three rows, as
    /// `gathered` has them; this draw's skins as they were last frame, as
    /// `skins` has them, and where their numbers are.
    gathered_before: std.ArrayList([3][4]f32) = .empty,
    previous_skins: std.ArrayList(shader3d.Skin) = .empty,
    previous_skin_offsets: std.ArrayList(u32) = .empty,
    /// The motion pass's instances: `staging`'s, each with its place last
    /// frame where its lamps and its light from everywhere were, which
    /// that pass does not read. Made the first time it is drawn.
    motion_staging: std.ArrayList(Instance) = .empty,
    motion_instances: ?rhi.Buffer = null,
    motion_capacity: u32 = 0,
    /// Whether this draw draws how far each pixel moved: for temporal
    /// antialiasing, and the motion vectors' debug view.
    wants_motion: bool = false,
    /// Last frame's view and projection, as `App.smoothing` saw this view,
    /// and what it saw of it.
    previous_view_projection: math.Mat4 = .identity,
    seen: smoothing.Seen = .{ .previous = .identity, .fresh = true, .frames = 1 },
    /// Whether this draw is gathered over frames - temporal antialiasing -
    /// and so drawn through a projection moved by `jitter`: on the screen
    /// from minus one to one, and in pixels.
    taa: bool = false,
    jitter: [4]f32 = @splat(0),
    /// The jitter's cycle this draw: a longer one where the world is drawn
    /// smaller than the picture and gathered up to it.
    jitter_cycle: smooth.Jitter = .{},
    /// How many levels finer the surfaces' pictures are read: the log of
    /// the scale the world is drawn at where it is gathered up to the
    /// picture, so they keep the picture's detail; nought otherwise.
    texture_bias: f32 = 0,
    /// Whether the geometry pass drew what is on the camera's front layers:
    /// then the depth it leaves is theirs, not the world's.
    geometry_fronted: bool = false,
    /// Whether the geometry pass drew into the frame's own depth, every solid
    /// surface there, so that the surfaces' light is drawn over it with no
    /// pass of depth before: see `draw`.
    depth_shared: bool = false,
    /// Whether this draw drew the motion pass, with how many draws, and the
    /// picture of how far each pixel moved.
    motion_drawn: bool = false,
    motion_draws: u32 = 0,
    motion: ?rhi.Texture = null,

    /// Every shadow's numbers, as the shader's `Shadows` block says.
    shadows: rhi.Buffer,
    /// The baked light from everywhere: the probes' samples for the meshes
    /// that move, as the shader's `Probes` block says, and the lightmap the
    /// frame reads, the lightmap asset's; read across at its edges.
    probes: rhi.Buffer,
    probe_data: shader3d.Probes = .{ .samples = @splat(@splat(0)), .energy = .{ 1, 0, 0, 0 } },
    lightmap: ?rhi.Texture = null,
    lightmap_has_sun: bool = false,
    /// The first sun's baked shadow on the lightmap's texels, where it holds one.
    /// Whether the first sun's shadow is the bake's this draw - its
    /// `bake` is `shadows`, and the lightmap holds its shadow: the still
    /// meshes take it from the lightmap, what moves from the probes, and
    /// its live shadow is cast by what moves alone.
    sun_baked: bool = false,
    lightmap_sampler: rhi.Sampler,
    /// What the first `LightmapGI` with its data baked, which this draw
    /// reads; null for none.
    baked: ?*const lightmaps.Lightmap = null,
    /// The atlas the frame's shadows are drawn into, made the first time a
    /// light casts one and let go a few frames after none does; its size.
    atlas: ?rhi.Texture = null,
    atlas_size: u32 = 0,
    atlas_idle: u32 = 0,
    /// What it is made as: null where the device reads no depth, and no
    /// shadows are drawn.
    atlas_format: ?rhi.Format,
    /// Bound where the atlas is read when there is none: a depth of one.
    no_shadow: rhi.Texture,
    /// The atlas read by comparing, and as it is.
    comparing: rhi.Sampler,
    reading: rhi.Sampler,
    plan: shadows3d.Plan = .{},
    /// The tiles each light keeps in the atlas, and what was drawn into them.
    shadow_cache: ?shadows3d.Cache = null,
    /// Whether nothing has been drawn into the atlas since it was made.
    atlas_fresh: bool = false,
    /// What clears one tile of the atlas, when its view is drawn again.
    tile_clear: ?TileClear = null,
    /// What casts into the atlas and stands, each view's in its own tile as
    /// in the atlas: made the first time a view has a mover in it, and let
    /// go with the atlas. See `drawShadows`.
    standing_atlas: ?rhi.Texture = null,
    depth_copy: ?DepthCopy = null,
    /// Whose standing casters each tile of the standing atlas holds: the
    /// signature they were drawn under, which names the view and its tile.
    standing_tiles: std.AutoHashMapUnmanaged(shadows3d.Tile, u64) = .empty,
    shadow_copies: u32 = 0,
    /// The shadows' moments, where the project asks for them and the device
    /// keeps them: made the first time, and whether this draw reads them.
    moments: ?shadow_moments.ShadowMoments = null,
    moments_read: bool = false,
    /// The fog in froxels, where the device makes volumes - made by
    /// `prepare` - and the grid this draw's surfaces read, where it drew
    /// one: see `render/froxel_fog.zig`.
    froxels: ?froxel_fog.FroxelFog = null,
    froxel: ?rhi.Texture = null,
    /// Whether this draw reads the fog volumes from the froxels.
    froxel_on: bool = false,
    /// The atlas as a picture a person can look at, made when asked for.
    atlas_picture: ?AtlasPicture = null,
    signatures: std.ArrayList(u64) = .empty,
    redraw: std.ArrayList(bool) = .empty,
    /// Per view: drawn as its standing casters copied in and its movers over
    /// them; its standing casters drawn again into the standing atlas; and
    /// their signature.
    copied: std.ArrayList(bool) = .empty,
    restood: std.ArrayList(bool) = .empty,
    standing_signatures: std.ArrayList(u64) = .empty,
    suns: std.ArrayList(Sun) = .empty,
    shadow_lamps: std.ArrayList(shadows3d.Lamp) = .empty,
    casters: std.ArrayList(Caster) = .empty,
    shadow_items: std.ArrayList(ShadowItem) = .empty,
    /// A view's shadow items' keys and their sorted copies: see `sortShadowItems`.
    shadow_keys: std.ArrayList([15]u64) = .empty,
    shadow_scratch: std.ArrayList(ShadowItem) = .empty,
    /// Where sorting writes: the order found, and the sorted copies.
    sort_order: std.ArrayList(u32) = .empty,
    sorted_items: std.ArrayList(Item) = .empty,
    sorted_casters: std.ArrayList(Caster) = .empty,
    /// The spot lights' cookies, a tile each, made the first time a light
    /// has one; what picture each tile holds, drawn again only when that
    /// changes; and what draws one into its tile.
    cookie_atlas: ?rhi.Texture = null,
    cookie_tiles: [cookie_across * cookie_across]rhi.Texture = @splat(.none),
    cookie_copy: ?CookieCopy = null,
    /// What surfaces that let light through read: made the first time one is
    /// drawn.
    seen_behind: ?@import("seen_behind.zig").SeenBehind = null,
    material_maps: ?material_maps.MaterialMaps = null,
    /// Each view's `Frame`, in one buffer the shadow pass binds a part of.
    shadow_frames: UniformBlocks = .{ .label = "3D shadow views" },
    frame_offsets: std.ArrayList(u32) = .empty,
    /// The frame's numbers, as the last draw wrote them.
    frame_data: Frame = undefined,

    /// What the last draw drew: meshes, the draws they took, and their
    /// triangles; how many meshes were drawn whole, and at each coarser
    /// level.
    lod_levels: [mesh.max_lods + 1]u32 = @splat(0),
    drawn: u32 = 0,
    draw_calls: u32 = 0,
    triangles: u64 = 0,
    /// How many bindings the last draw did not write, as each pass had
    /// them bound already: see `Binder`.
    bindings_skipped: u32 = 0,
    /// What the draws leave out beyond the camera's frustum: see
    /// `render/culling.zig`. The project's rendering settings', each draw,
    /// unless `culling_override` says otherwise.
    culling: culling.Settings = .{},
    culling_override: ?culling.Settings = null,
    /// What is shown in place of the picture, which effects are off, and
    /// which light alone is drawn: see `render/debug3d.zig`.
    debug: debug3d.Debug = .{},
    /// The meshes that stand still, in their tree; those that moved this
    /// frame, and what a search of the tree found.
    statics: culling.Still = .{},
    moving: std.ArrayList(Moving) = .empty,
    found: std.ArrayList(u32) = .empty,
    /// The near walls drawn small on the CPU, and whether the frame has any;
    /// the meshes that could be among them, the largest first.
    occlusion: culling.Occlusion = .{},
    occlusion_ready: bool = false,
    /// What the camera of the draw sees: a sun's shadow falling nowhere in
    /// it is not cast.
    seen_frustum: math.Frustum = .{ .planes = @splat(.{ .normal = .zero, .d = 0 }) },
    occluder_order: std.ArrayList(Occluder) = .empty,
    /// What the last gather left out for being too small on the picture or
    /// hidden behind the near walls, and how many of those it drew.
    left_small: u32 = 0,
    left_hidden: u32 = 0,
    occluders_drawn: u32 = 0,
    /// The still meshes merged, by what they share; the parts of the one
    /// being made, and the lightmap they were made under.
    batches: std.ArrayList(merge3d.Batch) = .empty,
    batch_of: std.AutoHashMapUnmanaged(merge3d.Key, u32) = .empty,
    merge_parts: std.ArrayList(MergePart) = .empty,
    batches_baked: ?*const lightmaps.Lightmap = null,
    /// How many batches the last gather drew, and of how many meshes.
    batches_drawn: u32 = 0,
    merged_drawn: u32 = 0,
    /// What every draw of the frame drew together - each render view's, and
    /// the screen's - and of the frame before, which `tick` ends.
    this_frame: Totals = .{},
    last_frame: Totals = .{},
    /// Whether this frame's draws mark the card's clock between their
    /// parts, as `Totals.gpuParts` reads them, and how many have.
    gpu_timed: bool = false,
    gpu_views: u32 = 0,
    /// The meshes it left out for being off the camera's frustum.
    culled: u32 = 0,
    /// The point and spot lights it kept, and the samples a pixel it drew
    /// with.
    lamps_kept: u32 = 0,
    samples: u32 = 1,
    /// The views of the atlas the last draw used, how many of them it drew
    /// again - the rest were as they were - the surfaces drawn into them, and
    /// the draws they took.
    shadow_views: u32 = 0,
    shadow_views_drawn: u32 = 0,
    shadow_casters: u32 = 0,
    shadow_draws: u32 = 0,
    /// The meshes the last draw lit from the lightmap, and the probes'
    /// samples it worked out.
    gi_lightmapped: u32 = 0,
    gi_probed: u32 = 0,
    /// The probes' samples the draw worked out, by the cell of the world
    /// each was worked out at: what every mesh whose middle is in a cell
    /// shares. See `giOf`.
    probe_cells: std.AutoArrayHashMapUnmanaged([3]i32, ProbeCell) = .empty,
    /// The fog volumes the last draw walked through.
    fog_volumes_kept: u32 = 0,
    /// The fog volumes' block, and the world the draw sees.
    fog: rhi.Buffer,
    /// The decals' numbers, as `decals.Block` says, and the decals the
    /// draw keeps.
    decal_block: rhi.Buffer,
    /// The fog volumes over what the world is drawn over: made the first
    /// time it is. See `fog_backdrop.zig`.
    fog_backdrop: ?fog_backdrop.FogBackdrop = null,
    /// The sky's noise, which every surface reads the clouds' shadow from,
    /// and what draws a `Sky3D`.
    sky_draw: ?sky.SkyDraw = null,
    /// Whether the last draw drew a sky: for the tests.
    sky_drawn: bool = false,
    /// How long this draw's parts took: see `Totals.parts_ns`.
    parts_ns: [Totals.parts]u64 = @splat(0),
    /// The sky over this draw, if any: what the sun is seen through.
    lit_sky: ?Sky3D = null,
    /// How much light from everywhere reaches each pixel, from the screen:
    /// for this draw, where it asks for it.
    screen_ao: ?rhi.Texture = null,
    /// Whether this draw drew the geometry pass, and with how many draws.
    geometry_drawn: bool = false,
    geometry_draws: u32 = 0,
    /// What the front layers' frame says, this draw.
    front_data: Frame = undefined,
    decals_kept: std.ArrayList(decals.Kept) = .empty,
    /// Every picture a lamp or a decal of the draw shines: see
    /// `placePictures`.
    shone: std.ArrayList(Shone) = .empty,
    /// The sprites, labels and particles: see `billboards.zig`. Null where
    /// nothing 3D is drawn.
    billboards: ?billboards.Billboards = null,
    worlds: worlds3d.Filter = .{ .asks = false, .world = .none },

    const initial_capacity = 64;
    /// Draws an atlas no light has needed is kept for.
    const atlas_kept = 3;
    /// How large a cookie's tile is, and how many there are across.
    const cookie_size = shader3d.cookie_tile;
    const cookie_across = 4;

    /// What every draw needs and nothing has to compile: its buffers, its
    /// pictures of one texel and its samplers. The rest is `prepare`'s.
    pub fn init(device: *rhi.Device) !Renderer3D {
        const frame = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(Frame), .dynamic = true, .label = "3D frame" });
        errdefer device.destroyBuffer(frame);
        const front_frame = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(Frame), .dynamic = true, .label = "3D front frame" });
        errdefer device.destroyBuffer(front_frame);
        const lights = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(Lights), .dynamic = true, .label = "3D lights" });
        errdefer device.destroyBuffer(lights);
        const instances = try device.createBuffer(.{ .kind = .vertex, .size = initial_capacity * @sizeOf(Instance), .dynamic = true, .label = "3D instances" });
        errdefer device.destroyBuffer(instances);
        const white_texel = [4]u8{ 255, 255, 255, 255 };
        const white = try device.createTexture(.{ .width = 1, .height = 1, .data = &white_texel, .label = "no picture" });
        errdefer device.destroyTexture(white);
        const flat = try device.createTexture(.{ .width = 1, .height = 1, .data = &flat_normal, .label = "no normal map" });
        errdefer device.destroyTexture(flat);
        const shadow_block = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(shadows3d.Shadows), .dynamic = true, .label = "3D shadows" });
        errdefer device.destroyBuffer(shadow_block);
        const probes = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(shader3d.Probes), .dynamic = true, .label = "3D probes" });
        errdefer device.destroyBuffer(probes);
        const fog = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(fog_volumes.Block), .dynamic = true, .label = "3D fog volumes" });
        errdefer device.destroyBuffer(fog);
        const decal_block = try device.createBuffer(.{ .kind = .uniform, .size = @sizeOf(decals.Block), .dynamic = true, .label = "3D decals" });
        errdefer device.destroyBuffer(decal_block);
        const lightmap_sampler = try device.createSampler(.{});
        errdefer device.destroySampler(lightmap_sampler);
        const atlas_format = atlasFormat(device);
        const no_shadow = try noShadow(device, atlas_format, white);
        errdefer if (no_shadow != white) device.destroyTexture(no_shadow);
        const filtered = if (atlas_format) |format| device.caps().formatSupport(format).filterable else false;
        const comparing = try device.createSampler(.{
            .min_filter = if (filtered) .linear else .nearest,
            .mag_filter = if (filtered) .linear else .nearest,
            .compare = .less_equal,
        });
        errdefer device.destroySampler(comparing);
        const reading = try device.createSampler(.nearest);
        errdefer device.destroySampler(reading);
        const self: Renderer3D = .{
            .device = device,
            .depth_format = depthFormat(device),
            .frame = frame,
            .front_frame = front_frame,
            .frame_in_use = frame,
            .lights = lights,
            .instances = instances,
            .capacity = initial_capacity,
            .white = white,
            .flat = flat,
            .shadows = shadow_block,
            .probes = probes,
            .fog = fog,
            .decal_block = decal_block,
            .lightmap_sampler = lightmap_sampler,
            .atlas_format = atlas_format,
            .no_shadow = no_shadow,
            .comparing = comparing,
            .reading = reading,
        };
        if (atlas_format == null) log.warn("the {t} backend reads no depth here: 3D lights cast no shadows", .{device.info().backend});
        if (self.depth_format == null) log.warn("the {t} backend draws into no depth format here: nothing 3D is drawn", .{device.info().backend});
        return self;
    }

    /// The shaders and passes the 3D world is drawn with: made the first
    /// time it is drawn, so that an app that draws nothing 3D - a project
    /// manager, a 2D game - never compiles them. Nothing where the device
    /// draws into no depth. One that fails fails every draw after it the
    /// same way, rather than compile it all again each frame.
    pub fn prepare(self: *Renderer3D, gpa: Allocator) !void {
        if (self.plains[@intFromEnum(shading.Program.pbr)] != null) return;
        if (self.prepare_failed) return error.ShaderFailed;
        const depth_format = self.depth_format orelse return;
        errdefer self.prepare_failed = true;
        const device = self.device;
        var problems: std.Io.Writer.Allocating = .init(gpa);
        defer problems.deinit();
        const first_plain = &self.plains[@intFromEnum(shading.Program.pbr)];
        first_plain.* = shader3d.compile(gpa, device, shader3d.plain, "3D", &problems.writer) catch |err| {
            log.err("the 3D shader: {s}", .{problems.written()});
            return err;
        };
        errdefer {
            first_plain.*.?.deinit(device);
            first_plain.* = null;
        }
        self.post = try .init(gpa, device, depth_format);
        errdefer {
            self.post.?.deinit(gpa);
            self.post = null;
        }
        self.sky_draw = try .init(gpa, device);
        errdefer {
            self.sky_draw.?.deinit(gpa, device);
            self.sky_draw = null;
        }
        self.billboards = try .init(gpa, device);
        errdefer {
            self.billboards.?.deinit(gpa);
            self.billboards = null;
        }
        self.reflections = try .init(gpa, device);
        errdefer {
            self.reflections.?.deinit();
            self.reflections = null;
        }
        self.volumes = try .init(gpa, device);
        // The froxels where the device makes volumes; elsewhere, or where
        // its shaders are refused, each pixel walks the fog as before.
        if (froxel_fog.supported(device)) self.froxels = froxel_fog.FroxelFog.init(gpa, device) catch |err| blk: {
            log.warn("the fog in froxels is not drawn here ({t}): each pixel walks the fog volumes", .{err});
            break :blk null;
        };
    }

    /// What the shadow atlas is made as: the most precise depth the device
    /// draws into, reads, and compares through its four texels at once -
    /// every soft and sharp edge is read so, and compared texel by texel it
    /// would show the texels' steps - or failing that the most precise it
    /// reads at all.
    fn atlasFormat(device: *rhi.Device) ?rhi.Format {
        const formats = [_]rhi.Format{ .depth32_float, .depth24_stencil8, .depth16_unorm };
        for (formats) |format| {
            const support = device.caps().formatSupport(format);
            if (support.render_target and support.sampled and support.filterable) return format;
        }
        for (formats) |format| {
            const support = device.caps().formatSupport(format);
            if (support.render_target and support.sampled) return format;
        }
        return null;
    }

    /// A depth texture of one texel, at one: what is read where there is no
    /// atlas, by a shader that reads none of it. `white` where there is no
    /// depth to read.
    fn noShadow(device: *rhi.Device, format: ?rhi.Format, white: rhi.Texture) !rhi.Texture {
        const depth = format orelse return white;
        const texture = try device.createTexture(.{ .width = 1, .height = 1, .format = depth, .usage = .{ .sampled = true, .render_target = true }, .label = "no shadow" });
        errdefer device.destroyTexture(texture);
        const list = device.begin();
        try list.beginPass(.{ .depth = .{ .texture = texture } });
        try list.endPass();
        try device.submit();
        return texture;
    }

    /// The most precise depth the device draws into.
    fn depthFormat(device: *rhi.Device) ?rhi.Format {
        for ([_]rhi.Format{ .depth32_float, .depth24_stencil8, .depth16_unorm }) |format| {
            if (device.caps().formatSupport(format).render_target) return format;
        }
        return null;
    }

    pub fn deinit(self: *Renderer3D, gpa: Allocator) void {
        const device = self.device;
        self.statics.deinit(gpa);
        self.moving.deinit(gpa);
        self.found.deinit(gpa);
        self.occlusion.deinit(gpa);
        self.occluder_order.deinit(gpa);
        for (self.batches.items) |*batch| batch.deinit(gpa, device);
        self.batches.deinit(gpa);
        self.batch_of.deinit(gpa);
        self.merge_parts.deinit(gpa);
        if (self.billboards) |*held| held.deinit(gpa);
        if (self.post) |*held| held.deinit(gpa);
        for (&self.plains) |*kept| if (kept.*) |*held| held.deinit(device);
        self.blocks.deinit(gpa, device);
        self.bendings.deinit(gpa);
        self.bends.deinit(gpa);
        self.bends_before.deinit(gpa);
        self.skins.deinit(gpa);
        self.skin_revisions.deinit(gpa);
        self.skin_found.deinit(gpa);
        self.skin_offsets.deinit(gpa);
        self.places.deinit(gpa);
        var kept_bones = self.bones_kept.valueIterator();
        while (kept_bones.next()) |held| held.deinit(gpa);
        self.bones_kept.deinit(gpa);
        var morphed = self.morphed.valueIterator();
        while (morphed.next()) |held| held.deinit(gpa, device);
        self.morphed.deinit(gpa);
        self.gathered_before.deinit(gpa);
        self.previous_skins.deinit(gpa);
        self.previous_skin_offsets.deinit(gpa);
        self.motion_staging.deinit(gpa);
        if (self.motion_instances) |held| device.destroyBuffer(held);
        self.look_offsets.deinit(gpa);
        self.param_offsets.deinit(gpa);
        device.destroyBuffer(self.frame);
        device.destroyBuffer(self.front_frame);
        device.destroyBuffer(self.lights);
        device.destroyBuffer(self.instances);
        device.destroyTexture(self.white);
        device.destroyTexture(self.flat);
        device.destroyBuffer(self.shadows);
        device.destroyBuffer(self.probes);
        device.destroyBuffer(self.fog);
        device.destroyBuffer(self.decal_block);
        if (self.fog_backdrop) |*backdrop| backdrop.deinit(gpa, device);
        if (self.sky_draw) |*held| held.deinit(gpa, device);
        if (self.reflections) |*held| held.deinit();
        if (self.volumes) |*held| held.deinit();
        device.destroySampler(self.lightmap_sampler);
        if (self.atlas) |atlas| device.destroyTexture(atlas);
        if (self.standing_atlas) |held| device.destroyTexture(held);
        if (self.depth_copy) |*copy| copy.deinit(device);
        self.copied.deinit(gpa);
        self.restood.deinit(gpa);
        self.standing_signatures.deinit(gpa);
        self.standing_tiles.deinit(gpa);
        if (self.shadow_cache) |*cache| cache.deinit(gpa);
        if (self.tile_clear) |*clear| clear.deinit(device);
        if (self.moments) |*held| held.deinit(gpa, device);
        if (self.froxels) |*held| held.deinit(gpa, device);
        if (self.atlas_picture) |*picture| picture.deinit(device);
        self.signatures.deinit(gpa);
        self.probe_cells.deinit(gpa);
        self.redraw.deinit(gpa);
        if (self.no_shadow != self.white) device.destroyTexture(self.no_shadow);
        device.destroySampler(self.comparing);
        device.destroySampler(self.reading);
        self.plan.deinit(gpa);
        self.suns.deinit(gpa);
        self.shadow_lamps.deinit(gpa);
        self.casters.deinit(gpa);
        self.shadow_items.deinit(gpa);
        self.shadow_keys.deinit(gpa);
        self.shadow_scratch.deinit(gpa);
        self.sort_order.deinit(gpa);
        self.sorted_items.deinit(gpa);
        self.sorted_casters.deinit(gpa);
        self.shadow_frames.deinit(gpa, device);
        self.frame_offsets.deinit(gpa);
        if (self.cookie_atlas) |atlas| device.destroyTexture(atlas);
        if (self.cookie_copy) |*copy| copy.deinit(device);
        if (self.seen_behind) |*held| held.deinit(gpa, device);
        if (self.material_maps) |*held| held.deinit(gpa, device);
        self.gathered.deinit(gpa);
        self.items.deinit(gpa);
        self.staging.deinit(gpa);
        self.lamps.deinit(gpa);
        self.decals_kept.deinit(gpa);
        self.shone.deinit(gpa);
        self.looks.deinit(gpa);
        self.look_found.deinit(gpa);
        self.surface_looks.deinit(gpa);
        self.param_bytes.deinit(gpa);
        self.param_sets.deinit(gpa);
        self.param_found.deinit(gpa);
        self.* = undefined;
    }

    /// Every picture a frame draws into let go of, each made again by the
    /// next draw: the light and depth and the passes after, the sky's
    /// picture and the shadow atlas. What a window resized does to them, for
    /// a driver that moved them out of a full card into the machine's
    /// memory (`app/memory_watch.zig`), where every frame drew into them
    /// across the bus.
    pub fn remakeTargets(self: *Renderer3D, gpa: Allocator) void {
        self.last_depth = null;
        // The occlusion picture is one of the targets: the next frame's
        // shadows, drawn before it is made again, would bind it gone.
        self.screen_ao = null;
        if (self.post) |*held| held.forgetTargets();
        if (self.sky_draw) |*drawer| drawer.forgetPicture(self.device);
        if (self.atlas) |atlas| {
            self.device.destroyTexture(atlas);
            self.atlas = null;
            self.atlas_size = 0;
            if (self.shadow_cache) |*cache| cache.deinit(gpa);
            self.shadow_cache = null;
        }
        self.dropStandingAtlas();
    }

    /// The standing atlas goes with the atlas, as their tiles' signatures
    /// do with the cache.
    fn dropStandingAtlas(self: *Renderer3D) void {
        if (self.standing_atlas) |held| self.device.destroyTexture(held);
        self.standing_atlas = null;
        self.standing_tiles.clearRetainingCapacity();
    }

    /// A tile of the standing atlas drawn again under `signature`: what any
    /// tile it lies over held is gone.
    fn keepStanding(self: *Renderer3D, gpa: Allocator, tile: shadows3d.Tile, signature: u64) !void {
        var stale: std.ArrayList(shadows3d.Tile) = .empty;
        defer stale.deinit(gpa);
        var it = self.standing_tiles.keyIterator();
        while (it.next()) |held| {
            const apart = held.x + held.size <= tile.x or tile.x + tile.size <= held.x or held.y + held.size <= tile.y or tile.y + tile.size <= held.y;
            if (!apart) try stale.append(gpa, held.*);
        }
        for (stale.items) |held| _ = self.standing_tiles.remove(held);
        try self.standing_tiles.put(gpa, tile, signature);
    }

    /// One more frame: targets no draw has used for a few are let go - a
    /// window dragged bigger leaves every size it passed through.
    pub fn tick(self: *Renderer3D, gpa: Allocator) void {
        self.last_frame = self.this_frame;
        self.this_frame = .{};
        self.gpu_views = 0;
        self.last_depth = null;
        if (self.post) |*held| held.tick();
        if (self.shadow_cache) |*cache| cache.frame += 1;
        if (self.atlas) |atlas| {
            self.atlas_idle += 1;
            if (self.atlas_idle > atlas_kept) {
                self.device.destroyTexture(atlas);
                self.atlas = null;
                self.atlas_size = 0;
                if (self.shadow_cache) |*cache| cache.deinit(gpa);
                self.shadow_cache = null;
                self.dropStandingAtlas();
            }
        }
    }

    /// Draw the 3D world through `view` into `into`, which is `width` by
    /// `height` pixels: in place of what is there, behind it all `clear` -
    /// or the environment's background - or over it as it is with null.
    pub fn draw(self: *Renderer3D, app: *App, into: rhi.RenderTarget, width: u32, height: u32, view: View3D, clear: ?Color, lighting: Lighting) !void {
        self.drawn = 0;
        self.draw_calls = 0;
        self.bindings_skipped = 0;
        self.triangles = 0;
        self.lod_levels = @splat(0);
        self.culled = 0;
        defer self.this_frame.add(self);
        self.lamps_kept = 0;
        self.shadow_views = 0;
        self.shadow_views_drawn = 0;
        self.shadow_copies = 0;
        self.shadow_casters = 0;
        self.shadow_draws = 0;
        self.gi_lightmapped = 0;
        self.gi_probed = 0;
        self.probe_cells.clearRetainingCapacity();
        self.fog_volumes_kept = 0;
        self.geometry_draws = 0;
        self.parts_ns = @splat(0);
        var clock: PartClock = .start(app.io, gpuBase(self));
        if (width == 0 or height == 0) return;
        const gpa = app.gpa;
        const device = self.device;
        const clip = device.clip();
        const view_projection = view.matrix(clip);
        self.worlds = .of(app, view);
        // A view seen, for what is gathered over frames: a reflection
        // probe's face is no view of its own.
        const view_key = lighting.view orelse smoothing.keyOf(into);
        self.seen = if (lighting.capture) .{ .previous = view_projection, .fresh = true, .frames = 1 } else try app.smoothing.see(gpa, view_key, view_projection, width, height);
        self.previous_view_projection = self.seen.previous;
        self.motion_drawn = false;
        self.motion_draws = 0;
        self.motion = null;
        // Last draw's screen occlusion is not this one's: a view's own, let
        // go of while it was not drawn, and never the shadows' to read.
        self.screen_ao = null;

        const depth_format = self.depth_format orelse {
            if (clear) |color| try clearOnly(device, into, color);
            return;
        };
        try self.prepare(gpa);
        const post = &self.post.?;
        var environment = environmentIn(app, self.worlds);
        if (environment) |*held| self.debugEffects(held);
        var background = clear;
        if (environment) |held| if (clear != null and held.background == .color) {
            background = held.background_color;
        };

        const frustum: math.Frustum = .fromViewProjection(view_projection, clip);
        const rendering: Project.Rendering = app.renderingNow();
        // At the project's scale, for the game's own picture: what is drawn,
        // and what the frame's numbers say of it.
        const scale = if (lighting.antialias) std.math.clamp(rendering.scale_3d, 0.25, 2) else 1;
        const drawn_width: u32 = @max(1, @as(u32, @intFromFloat(@round(@as(f32, @floatFromInt(width)) * scale))));
        const drawn_height: u32 = @max(1, @as(u32, @intFromFloat(@round(@as(f32, @floatFromInt(height)) * scale))));
        var drawn_view = view;
        drawn_view.width = @floatFromInt(drawn_width);
        drawn_view.height = @floatFromInt(drawn_height);
        // Gathered over frames where the project asks and the geometry pass
        // can be drawn: drawn a part of a pixel aside, a little differently
        // each frame - every pass of the world, the sky and the front layers
        // alike - with each pixel's motion, which leaves the jitter out.
        const taa_wanted = lighting.antialias and !lighting.capture and rendering.screen_space_aa == .taa;
        self.taa = taa_wanted and self.debug.has(.taa) and post.drawsGeometry() and view.projection == .perspective;
        self.wants_motion = !lighting.capture and (self.debug.view == .motion_vectors or self.taa);
        self.jitter = @splat(0);
        var drawn_projection = view_projection;
        // Drawn smaller than the picture, gathered up to it: temporal
        // upscaling, over a longer cycle.
        const upscaled = self.taa and (drawn_width < width or drawn_height < height);
        self.jitter_cycle = app.smoothing.jitterFor(if (upscaled) 1 / scale else 1);
        self.texture_bias = if (upscaled) @log2(scale) else 0;
        if (self.taa) {
            const jitter = self.jitter_cycle;
            const frame = app.smoothing.tracker.frame;
            const offset = jitter.offset(frame);
            self.jitter = .{ 2 * offset[0] / drawn_view.width, 2 * offset[1] / drawn_view.height, offset[0], offset[1] };
            drawn_projection = jitter.apply(view_projection, frame, drawn_view.width, drawn_view.height);
        }
        try self.findBaked(app);
        try self.gatherLamps(app, view, frustum);
        try self.gatherSuns(app);
        self.probe_data.energy[2] = if (self.sun_baked) 1 else 0;
        // Under a sky, its first sun is what lights the world now: the sun
        // through the air by day, the moon by night - and casts its shadow.
        const lit: ?sky.Lit = if (skyFor(app, self.worlds, view)) |found| self.litBy(app, found) else null;
        self.lit_sky = if (lit) |held| held.sky else null;
        if (lit) |held| if (self.suns.items.len > 0) {
            const now = sky.nowOf(held);
            const first = &self.suns.items[0];
            first.toward = now.toward;
            first.color = .{ now.light[0], now.light[1], now.light[2], 1 };
            if (first.shadow) |*shadow| shadow.toward = now.toward;
        };
        if (lighting.shadows and self.debug.has(.shadows)) try self.planShadows(gpa, view, rendering) else {
            self.plan.views.clearRetainingCapacity();
            self.plan.block = .none();
        }
        if (self.reflections) |*held| try held.show(app, view.position, frustum, self.baked);
        if (self.volumes) |*held| try held.show(app, view.position, self.baked, self.frame_data.ambient[0..3].*);
        self.culling = self.culling_override orelse .{
            .tree = rendering.culling_tree,
            .occlusion = rendering.occlusion_culling,
            .small_pixels = rendering.small_object_pixels,
            .merge = rendering.merge_static_meshes,
        };
        try self.gather(app, drawn_view, frustum, self.plan.views.items.len > 0, rendering.lod_threshold);
        try self.gatherShadowItems(gpa);
        try sortStable(Item, gpa, &self.items, &self.sorted_items, &self.sort_order, Item.lessThan);
        self.staging.clearRetainingCapacity();
        try self.staging.ensureTotalCapacity(gpa, self.items.items.len + self.shadow_items.items.len);
        for (self.items.items) |item| self.staging.appendAssumeCapacity(self.gathered.items[item.instance]);
        for (self.shadow_items.items) |shadowed| self.staging.appendAssumeCapacity(self.gathered.items[shadowed.item.instance]);
        try self.upload(gpa);
        try decals.gather(app, &self.decals_kept, view, frustum, self.worlds);
        try self.placePictures(gpa);
        const bottom_left = device.caps().features.render_target_origin_bottom_left;
        for (self.decals_kept.items) |*decal| if (!decal.picture.isNone()) {
            decal.place = cookieRect(decal.tile, bottom_left);
        };
        // Down to a tile of four pixels: a decal of a few is a soft dot.
        const smallest: f32 = if (self.atlasMips()) 6 else 0;
        try device.updateBuffer(self.decal_block, 0, std.mem.asBytes(&decals.blockOf(self.decals_kept.items, cookie_size * cookie_across, smallest)));
        const fog = try fog_volumes.gather(app, view, frustum, @floatCast(app.interface.seconds), self.worlds, ambientOf(environment, lit));
        self.fog_volumes_kept = @intFromFloat(fog.count[0]);
        try device.updateBuffer(self.fog, 0, std.mem.asBytes(&fog));
        // The fog volumes in froxels: for a camera that sees in perspective,
        // drawn into the game's own picture, where the project asks.
        self.froxel = null;
        self.froxel_on = self.froxels != null and rendering.froxel_fog and (self.fog_volumes_kept > 0 or self.airLit()) and view.projection == .perspective and !lighting.capture;
        try self.uploadFrame(app, drawn_view, drawn_projection, environment, lighting, lit);
        const flat = &self.billboards.?;
        try flat.gather(app, view, frustum, self.worlds);
        self.parts_ns[0] = clock.lap();
        try self.drawShadows(gpa);
        self.parts_ns[1] = clock.lap();
        const shadow_map = if (self.shadow_views > 0) self.atlas.? else self.no_shadow;
        if (self.froxel_on) {
            const camera = self.cameraOf(drawn_view, view_projection);
            self.froxel = try self.froxels.?.draw(gpa, device, &app.smoothing.histories, view_key, drawn_width, drawn_height, .{
                .right = camera.right,
                .up = camera.up,
                .flip = screenFlip(device),
                .frame = app.smoothing.tracker.frame,
                .gathered = !self.seen.fresh,
            }, .{
                .frame = self.frame,
                .lights = self.lights,
                .shadows = self.shadows,
                .fog = self.fog,
                .shadow_map = shadow_map,
                .comparing = self.comparing,
                .reading = self.reading,
                .cookies = self.cookie_atlas orelse self.white,
                .cookie_sampler = self.cookieSampler(),
                .lamps = self.lamps_kept,
            });
        }

        const samples = if (lighting.antialias) post.samplesFor(rendering.msaa_3d.samples()) else 1;
        self.samples = samples;
        const targets = try post.targetsAt(gpa, drawn_width, drawn_height, samples);
        // Where temporal antialiasing cannot be drawn, the edge smoother.
        const fxaa = lighting.antialias and (rendering.screen_space_aa == .fxaa or (taa_wanted and !self.taa and self.debug.has(.taa)));
        var look: post3d.Look = if (lighting.capture) post3d.Look.of(environment, false).withoutGeometry() else .of(environment, fxaa);
        look.seconds = @floatCast(app.interface.seconds);
        // An editor's own view is not bent: its clicks and handles are on the
        // world as it is.
        if (lighting.preview or lighting.capture) look.lens_distortion = 0;
        // What is drawn on the front layers: its own frame, the screen's
        // occlusion - the world's behind it - not read.
        {
            var front = self.frame_data;
            front.front_layer = 1;
            front.ao_strength = 0;
            if (view.front_shadow_reach > 0) front.shadow_reach = view.front_shadow_reach;
            // Seen through a field of view of its own, where the camera has one.
            if (view.front_fov > 0 and view.projection == .perspective) {
                var narrower = drawn_view;
                narrower.fov = std.math.clamp(view.front_fov, 0.01, std.math.pi - 0.01);
                front.view_projection = narrower.matrix(clip);
                if (self.taa) front.view_projection = self.jitter_cycle.apply(front.view_projection, app.smoothing.tracker.frame, drawn_view.width, drawn_view.height);
            }
            try device.updateBuffer(self.front_frame, 0, std.mem.asBytes(&front));
            self.front_data = front;
        }
        // What the screen's effects read, drawn first: which way each pixel's
        // surface faces, how far and how smooth; and from it, how much light
        // from everywhere reaches each.
        self.screen_ao = null;
        self.geometry_drawn = false;
        self.depth_shared = false;
        if ((look.readsGeometry() or self.wants_motion) and post.drawsGeometry() and view.projection == .perspective) {
            post.camera = self.cameraOf(drawn_view, view_projection);
            post.camera.frame = self.frame_data.noise;
            const geometry = try post.geometryOf(targets);
            // How far each pixel moved wants every surface's depth, however
            // far.
            const reach = if (self.wants_motion) std.math.inf(f32) else look.geometryReach();
            // Where it draws every solid surface - all of them, however far,
            // one sample a pixel, none on the camera's front layers - the
            // depth it leaves is the depth the surfaces would draw first,
            // their corners placed by the same lines and cut by the same
            // alpha: drawn into the frame's own, the pass that would draw it
            // again is left out.
            self.depth_shared = rendering.depth_prepass and samples == 1 and reach == std.math.inf(f32) and !self.anyFront();
            try self.drawGeometry(geometry.color, if (self.depth_shared) targets.depth else geometry.depth, depth_format, drawn_width, drawn_height, shadow_map, reach);
            self.geometry_drawn = true;
            if (self.wants_motion) {
                const drawn = try post.motionDrawnOf(targets, self.geometry_fronted);
                try self.drawMotion(drawn.color, drawn.depth orelse if (self.depth_shared) targets.depth else geometry.depth, self.geometry_fronted, depth_format, drawn_width, drawn_height, shadow_map);
                self.motion = try post.motionOf(gpa, targets);
                self.motion_drawn = true;
            }
            if (look.ssao) {
                self.screen_ao = try post.occlusionOf(gpa, targets, look, self.gatheringOf(app, view_key));
                self.frame_data.ao_strength = 1;
                self.frame_data.ao_light = look.ssao_light_affect;
                try device.updateBuffer(self.frame, 0, std.mem.asBytes(&self.frame_data));
            }
        }
        self.parts_ns[2] = clock.lap();
        const list = device.begin();
        // The sky, worked out into a picture of its own before the frame's
        // pass, by the draw that clears: under a skybox, the skybox's.
        self.sky_drawn = false;
        if (clear != null) if (lit) |held| if (self.sky_draw) |*drawer| {
            const size = sky.pictureSize(held.sky, drawn_width, drawn_height);
            const eye = skyboxes.seenFrom(app, view) orelse view.position;
            var block = sky.blockOf(held, drawn_view, drawn_projection, eye, app.interface.seconds, size[0], size[1], sky.flipOf(device));
            // Gathered over frames with temporal antialiasing: the clouds'
            // steps start further on each frame, and last frame's sky is
            // taken back by the way each pixel looks.
            block.previous = self.previous_view_projection;
            if (self.taa) block.gather = .{ 1, @floatFromInt(app.smoothing.tracker.frame % 4096), if (self.seen.fresh) 1 else taa_blend, 0 };
            self.sky_drawn = try drawer.drawPicture(gpa, device, list, drawn_view, block, size, post.light_format, &app.smoothing.histories, view_key);
        };
        var sky_waits = self.sky_drawn;
        // Drawn already where the geometry pass drew into the frame's depth.
        const depth_first = self.depth_shared or (rendering.depth_prepass and try self.drawDepthFirst(list, targets.depth, depth_format, samples, drawn_width, drawn_height, shadow_map));
        try list.beginPass(.{
            .color = .{
                .target = .{ .texture = targets.drawnInto() },
                .load = .clear,
                .clear_color = if (background) |color| linear(color) else .{ 0, 0, 0, 0 },
                .resolve = if (targets.multisampled != null) .{ .texture = targets.light } else null,
            },
            .depth = .{ .texture = targets.depth, .load = if (depth_first) .load else .clear },
        });
        try list.setViewport(.{ .width = @floatFromInt(drawn_width), .height = @floatFromInt(drawn_height) });
        // Over what is behind, the fog on the way to it - walked per pixel;
        // the froxels' is laid over it after the sky, below.
        if (clear == null and self.fog_volumes_kept > 0 and self.froxel == null) {
            if (self.fog_backdrop == null) self.fog_backdrop = fog_backdrop.FogBackdrop.init(gpa, device) catch null;
            if (self.fog_backdrop) |*backdrop| try backdrop.draw(gpa, device, list, drawn_view, self.frame, self.fog, post.light_format, depth_format, samples);
        }
        const pass: billboards.Billboards.Pass = .{
            .list = list,
            .frame = self.frame,
            .fog = self.fog,
            .lights = self.lights,
            .shadows = self.shadows,
            .shadow_map = shadow_map,
            .comparing = self.comparing,
            .reading = self.reading,
            .cookies = self.cookie_atlas orelse self.white,
            .cookie_sampler = self.cookieSampler(),
            .color_format = post.light_format,
            .depth_format = depth_format,
            .samples = samples,
        };
        const items = self.items.items;
        var bind: Binder = .{ .list = list };
        var start: usize = 0;
        var fronted = false;
        var seen_behind: ?rhi.Texture = null;
        self.frame_in_use = self.frame;
        // The froxels' fog over what is behind everything, after the sky.
        var behind_waits = self.froxel != null;
        const behind: froxel_fog.Backdrop = .{ .color_format = post.light_format, .depth_format = depth_format, .samples = samples };
        while (start < items.len) {
            // The sky where no solid surface was drawn: before what is seen
            // through, and before what is drawn over everything - and the
            // fog in front of it.
            if ((sky_waits or behind_waits) and (items[start].transparent or items[start].front)) {
                if (sky_waits) try self.sky_draw.?.drawOver(gpa, device, list, post.light_format, depth_format, samples);
                if (behind_waits) try froxel_fog.drawBackdrop(&self.froxels.?, device, list, self.froxel.?, behind);
                sky_waits = false;
                behind_waits = false;
                bind = .{ .list = list, .skipped = bind.skipped };
            }
            // What is drawn over everything comes last: the world's own
            // pictures first, then a pass of its own, the picture kept and
            // the depth cleared.
            if (items[start].front and !fronted) {
                fronted = true;
                try flat.drawRest(pass);
                try list.endPass();
                try list.beginPass(.{
                    .color = .{
                        .target = .{ .texture = targets.drawnInto() },
                        .load = .load,
                        .resolve = if (targets.multisampled != null) .{ .texture = targets.light } else null,
                    },
                    .depth = .{ .texture = targets.depth, .load = .clear },
                });
                try list.setViewport(.{ .width = @floatFromInt(drawn_width), .height = @floatFromInt(drawn_height) });
                bind = .{ .list = list, .skipped = bind.skipped };
                self.frame_in_use = self.front_frame;
            }
            var end = start + 1;
            while (end < items.len and Item.joins(items[start], items[end])) end += 1;
            var first = items[start];
            // What lets light through reads the world as it is drawn so far: taken
            // when the first comes, a pass of its own, and the world's again.
            if (first.transmits) {
                if (seen_behind == null and !first.front) {
                    try flat.drawRest(pass);
                    try list.endPass();
                    if (self.seen_behind == null) self.seen_behind = try .init(gpa, device, post.light_format);
                    seen_behind = try self.seen_behind.?.take(gpa, device, list, targets.light, drawn_width, drawn_height);
                    try list.beginPass(.{
                        .color = .{
                            .target = .{ .texture = targets.drawnInto() },
                            .load = .load,
                            .resolve = if (targets.multisampled != null) .{ .texture = targets.light } else null,
                        },
                        .depth = .{ .texture = targets.depth, .load = .load },
                    });
                    try list.setViewport(.{ .width = @floatFromInt(drawn_width), .height = @floatFromInt(drawn_height) });
                    bind = .{ .list = list, .skipped = bind.skipped };
                }
                first.textures[4] = seen_behind orelse self.white;
            }
            // A surface's line: where its shader has none it is drawn without.
            if (first.outline) {
                const line = first.compiled.outlinePipelineOf(device, post.light_format, depth_format, samples) catch {
                    start = end;
                    continue;
                };
                try bind.setPipeline(line);
                try self.bindSurface(&bind, first, start, shadow_map);
                try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(end - start) });
                self.draw_calls += 1;
                self.triangles += @as(u64, first.index_count / 3) * (end - start);
                start = end;
                continue;
            }
            // The pictures cut by their alpha after the solid surfaces, and
            // the see-through ones among the see-through, the furthest
            // first: they bind what they draw with, and the pass's bindings
            // are not known after them.
            if (first.transparent and !fronted) if (try flat.drawFurtherThan(pass, first.depth)) {
                bind = .{ .list = list, .skipped = bind.skipped };
            };
            // A shader whose pipeline the device refuses is drawn as the
            // engine's own, and is not asked again.
            const way: shader3d.Way = .of(first.way);
            const pipeline = self.litPipelineOf(first.compiled, post.light_format, depth_format, samples, way, first.depth_first) catch |err| blk: {
                const plain = self.plainOf(first.compiled.shading);
                if (first.compiled == plain) return err;
                first.params = no_params;
                break :blk try self.litPipelineOf(plain, post.light_format, depth_format, samples, way, first.depth_first);
            };
            try bind.setPipeline(pipeline);
            try self.bindSurface(&bind, first, start, shadow_map);
            try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(end - start) });
            self.draw_calls += 1;
            self.triangles += @as(u64, first.index_count / 3) * (end - start);
            start = end;
        }
        if (sky_waits) try self.sky_draw.?.drawOver(gpa, device, list, post.light_format, depth_format, samples);
        if (behind_waits) try froxel_fog.drawBackdrop(&self.froxels.?, device, list, self.froxel.?, behind);
        if (!fronted) try flat.drawRest(pass);
        // The pictures and words over everything, with the surfaces there -
        // in the world's pass where none of those is.
        var front_pass = pass;
        front_pass.frame = self.frame_in_use;
        try flat.drawFront(front_pass);
        try list.endPass();
        try device.submit();
        self.drawn = @intCast(items.len);
        self.bindings_skipped += bind.skipped;
        self.parts_ns[3] = clock.lap();
        defer self.parts_ns[4] = clock.lap();

        // A capture keeps its light as it is: a reflection probe folds it.
        if (lighting.capture) {
            self.captured = targets.light;
            return;
        }
        // What this view gathered over frames, and what this frame gathers
        // into: a tenth of a still pixel this frame's, more while the view
        // has gathered only a few.
        var taa: ?post3d.Taa = null;
        if (self.taa and self.motion_drawn) {
            const gathered: [2]u32 = if (upscaled) .{ width, height } else .{ drawn_width, drawn_height };
            const pair = try app.smoothing.histories.pair(gpa, device, .{ .view = view_key }, gathered[0], gathered[1], post.light_format);
            const blend: f32 = if (pair.fresh or self.seen.fresh) 1 else @max(1 / @as(f32, @floatFromInt(self.seen.frames)), taa_blend);
            taa = .{ .previous = pair.previous, .next = pair.next, .blend = blend, .size = if (upscaled) gathered else .{ 0, 0 } };
        }
        try post.finish(gpa, targets, into, width, height, if (self.geometry_drawn) look else look.withoutGeometry(), clear == null, if (self.froxel) |grid| .{ .grid = grid, .numbers = .{ 1, froxel_fog.near, @log(froxel_fog.far / froxel_fog.near), froxel_fog.slices } } else null, taa, self.gatheringOf(app, view_key));
        // A debug view of one of the frame's pictures, over it: where this
        // frame drew that picture.
        if (self.debug.view.picture()) |picture| {
            const shown: ?rhi.Texture = switch (picture) {
                .shadow_atlas => if (self.shadow_views > 0) self.atlas else null,
                .raw_occlusion => if (self.screen_ao != null) targets.occlusion[0] else null,
                .smoothed_occlusion => if (self.screen_ao != null) targets.occlusion[1] else null,
                .geometry_normals, .geometry_depth => if (self.geometry_drawn) targets.geometry else null,
                .motion => self.motion,
            };
            if (shown) |texture| try post.show(gpa, into, width, height, texture, picture.mode());
        }
        // What goes over it with a depth test reads its depth: where it is
        // one sample a pixel, and as large as the picture.
        self.last_depth = if (samples == 1 and drawn_width == width and drawn_height == height) targets.depth else null;
    }

    /// The solid surfaces' depth, drawn into `depth` before their light:
    /// each by its shader's caster. Whether any was; a surface whose depth
    /// pipeline the device refuses is drawn as ever after.
    fn drawDepthFirst(self: *Renderer3D, list: *rhi.CommandList, depth: rhi.Texture, depth_format: rhi.Format, samples: u32, width: u32, height: u32, shadow_map: rhi.Texture) !bool {
        const device = self.device;
        const items = self.items.items;
        if (items.len == 0 or items[0].transparent) return false;
        try list.beginPass(.{ .depth = .{ .texture = depth } });
        try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
        var bind: Binder = .{ .list = list };
        defer self.bindings_skipped += bind.skipped;
        var start: usize = 0;
        while (start < items.len and !items[start].transparent and !items[start].front) {
            var end = start + 1;
            while (end < items.len and Item.joins(items[start], items[end])) end += 1;
            defer start = end;
            const first = items[start];
            if (first.outline) continue;
            const pipeline = first.compiled.depthFirstPipelineOf(device, depth_format, samples, Way.of(first.way).cull, first.solid) catch continue;
            for (items[start..end]) |*item| item.depth_first = true;
            try bind.setPipeline(pipeline);
            try self.bindDepth(&bind, first, start, shadow_map);
            try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(end - start) });
        }
        try list.endPass();
        return true;
    }

    /// What a surface is drawn with, besides its pipeline: the frame, its
    /// look, the lights and its pictures, its vertices and its instances
    /// from `start`.
    fn bindSurface(self: *Renderer3D, bind: *Binder, first: Item, start: usize, shadow_map: rhi.Texture) !void {
        try bind.uniform(0, self.frame_in_use);
        try self.bindMaterial(bind, first);
        try bind.texture(shader3d.shadow_map_slot, shadow_map, self.comparing);
        try self.bindShadowDepth(bind, shadow_map);
        try self.bindShared(bind);
        try bind.vertexBuffer(0, first.gpu.vertices, 0);
        try bind.vertexBuffer(1, self.instances, @intCast(start * @sizeOf(Instance)));
        try self.bindSkin(bind, first);
        try bind.indexBuffer(first.index_buffer);
    }

    /// Where the screen's effects gather over frames: with temporal
    /// antialiasing, which draws the screen's motion, into view `view`'s
    /// pictures - a tenth of a still pixel this frame's.
    fn gatheringOf(self: *const Renderer3D, app: *App, view: u64) ?post3d.Gathering {
        if (!self.taa or self.motion == null) return null;
        return .{ .histories = &app.smoothing.histories, .view = view, .blend = if (self.seen.fresh) 1 else taa_blend };
    }

    /// What a surface reads the shadows' depths from: the atlas as it is,
    /// or the moments' picture where this draw reads it.
    fn bindShadowDepth(self: *Renderer3D, bind: *Binder, shadow_map: rhi.Texture) !void {
        if (self.moments_read and self.shadow_views > 0) {
            const held = &self.moments.?;
            return bind.texture(shader3d.shadow_depth_slot, held.texture.?, held.blurred);
        }
        try bind.texture(shader3d.shadow_depth_slot, shadow_map, self.reading);
    }

    /// `bindSurface` for its depth alone: a solid one's pictures are not
    /// read, and left as they were.
    fn bindDepth(self: *Renderer3D, bind: *Binder, first: Item, start: usize, shadow_map: rhi.Texture) !void {
        if (!first.solid) return self.bindSurface(bind, first, start, shadow_map);
        try bind.uniform(0, self.frame);
        try self.bindNumbers(bind, first);
        try bind.texture(shader3d.shadow_map_slot, shadow_map, self.comparing);
        try self.bindShadowDepth(bind, shadow_map);
        try self.bindShared(bind);
        try bind.vertexBuffer(0, first.gpu.vertices, 0);
        try bind.vertexBuffer(1, self.instances, @intCast(start * @sizeOf(Instance)));
        try self.bindSkin(bind, first);
        try bind.indexBuffer(first.index_buffer);
    }

    /// A surface's own numbers and pictures: its look, its shader's
    /// numbers, and the five pictures.
    fn bindMaterial(self: *Renderer3D, bind: *Binder, first: Item) !void {
        try self.bindNumbers(bind, first);
        for (first.textures, 0..) |texture, slot| try bind.texture(@intCast(slot), texture, first.sampler);
        try bind.texture(shader3d.material_maps_slot, first.maps, first.sampler);
    }

    /// Its look's numbers and its shader's.
    fn bindNumbers(self: *Renderer3D, bind: *Binder, first: Item) !void {
        try bind.uniformRange(1, self.blocks.buffer.?, self.look_offsets.items[first.look], @sizeOf(Look));
        if (first.params != no_params) {
            const set = self.param_sets.items[first.params];
            try bind.uniformRange(shader3d.params_slot, self.blocks.buffer.?, self.param_offsets.items[first.params], set.len);
        }
    }

    /// What every surface of the draw reads alike: the lights, the shadows'
    /// numbers, the cookies, the probes, the fog and the lightmap.
    fn bindShared(self: *Renderer3D, bind: *Binder) !void {
        try bind.uniform(2, self.lights);
        try bind.uniform(shader3d.shadows_slot, self.shadows);
        try bind.texture(shader3d.cookie_slot, self.cookie_atlas orelse self.white, self.cookieSampler());
        try bind.uniform(shader3d.probes_slot, self.probes);
        try bind.uniform(fog_volumes.slot, self.fog);
        try bind.uniform(decals.slot, self.decal_block);
        try bind.texture(shader3d.lightmap_slot, self.lightmap orelse self.white, self.lightmap_sampler);
        if (self.sky_draw) |*held| try bind.texture(shader3d.sky_noise_slot, held.noise, held.repeating);
        try bind.texture(shader3d.screen_ao_slot, self.screen_ao orelse self.white, self.lightmap_sampler);
        if (self.reflections) |*held| {
            try bind.uniform(reflection_probes.slot, held.block);
            try bind.texture(reflection_probes.atlas_slot, held.atlasOr(self.white), held.sampler);
        }
        // The froxels' fog, or a volume of none: a volume either way, as the
        // shader reads one there.
        if (self.froxels) |*held| try bind.texture(froxel_fog.slot, self.froxel orelse held.none, held.sampler);
        if (self.volumes) |*held| {
            try bind.uniform(probe_volumes.slot, held.block);
            try bind.texture(probe_volumes.light_slot, held.light orelse self.white, held.nearest);
            try bind.texture(probe_volumes.depth_slot, held.depth orelse self.white, held.nearest);
        }
    }

    /// The geometry pass: the solid surfaces - and, after them, what is on
    /// the camera's front layers, its depth its own - drawn as which way
    /// they face, how far and how smooth, into `color`.
    ///
    /// Only what comes within `reach` of the camera: what the effects are
    /// seen on near by, at a fraction of the frame's draws. Further off the
    /// screen reads as nothing drawn.
    /// Whether anything this draw gathered is on the camera's front layers.
    fn anyFront(self: *const Renderer3D) bool {
        for (self.items.items) |item| if (item.front) return true;
        return false;
    }

    fn drawGeometry(self: *Renderer3D, color: rhi.Texture, depth: rhi.Texture, depth_format: rhi.Format, width: u32, height: u32, shadow_map: rhi.Texture, reach: f32) !void {
        const device = self.device;
        const items = self.items.items;
        const list = device.begin();
        try list.beginPass(.{ .color = .{ .target = .{ .texture = color }, .load = .clear, .clear_color = .{ 0, 0, 0, 0 } }, .depth = .{ .texture = depth, .load = .clear } });
        try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
        var bind: Binder = .{ .list = list };
        self.frame_in_use = self.frame;
        var fronted = false;
        var start: usize = 0;
        while (start < items.len) {
            var end = start + 1;
            while (end < items.len and Item.joins(items[start], items[end])) end += 1;
            defer start = end;
            const first = items[start];
            if (first.transparent or first.outline) continue;
            // Nearest first within a run: what is past the reach is left.
            var last = start;
            while (last < end and (items[last].front or items[last].near <= reach)) last += 1;
            if (last == start) continue;
            if (first.front and !fronted) {
                fronted = true;
                try list.endPass();
                try list.beginPass(.{ .color = .{ .target = .{ .texture = color }, .load = .load }, .depth = .{ .texture = depth, .load = .clear } });
                try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
                self.bindings_skipped += bind.skipped;
                bind = .{ .list = list };
                self.frame_in_use = self.front_frame;
            }
            const pipeline = first.compiled.geometryPipelineOf(device, depth_format, Way.of(first.way).cull) catch continue;
            try bind.setPipeline(pipeline);
            try self.bindSurface(&bind, first, start, shadow_map);
            try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(last - start) });
            self.geometry_draws += 1;
            // Its depth is the frame's: its light is drawn over it, as over
            // a pass of depth before.
            if (self.depth_shared) for (items[start..last]) |*drawn| {
                drawn.depth_first = true;
            };
        }
        try list.endPass();
        try device.submit();
        self.bindings_skipped += bind.skipped;
        self.frame_in_use = self.frame;
        self.geometry_fronted = fronted;
    }

    /// The motion pass: how far each pixel's surface moved on the screen
    /// since last frame, into `color`, for the surfaces whose place moved,
    /// which a skeleton bends, or that are on the camera's front layers -
    /// those nought. The rest moved only as the camera did: the motion
    /// picture works that out from the geometry pass's depth.
    ///
    /// Over that depth, tested against it, where it is the world's; where
    /// the camera's front layers drew over it, into a `depth` of its own,
    /// everything solid drawn so that what hides a moved surface hides it
    /// here too, and the front layers after, over it.
    fn drawMotion(self: *Renderer3D, color: rhi.Texture, depth: rhi.Texture, own_depth: bool, depth_format: rhi.Format, width: u32, height: u32, shadow_map: rhi.Texture) !void {
        const device = self.device;
        const items = self.items.items;
        const instances = self.motion_instances orelse return;
        const list = device.begin();
        try list.beginPass(.{ .color = .{ .target = .{ .texture = color }, .load = .clear, .clear_color = .{ 0, 0, 0, 0 } }, .depth = .{ .texture = depth, .load = if (own_depth) .clear else .load } });
        try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
        var bind: Binder = .{ .list = list };
        self.frame_in_use = self.frame;
        var fronted = false;
        var start: usize = 0;
        while (start < items.len) {
            var end = start + 1;
            while (end < items.len and Item.joins(items[start], items[end])) end += 1;
            defer start = end;
            const first = items[start];
            if (first.transparent or first.outline) continue;
            // A run with nothing that moved is the camera's move alone -
            // but where the depth is this pass's own, it hides what did.
            var drawn = own_depth or first.front or first.skin != no_skin;
            if (!drawn) for (items[start..end]) |item| {
                if (self.movedOf(item)) {
                    drawn = true;
                    break;
                }
            };
            if (!drawn) continue;
            if (first.front and !fronted) {
                fronted = true;
                try list.endPass();
                try list.beginPass(.{ .color = .{ .target = .{ .texture = color }, .load = .load }, .depth = .{ .texture = depth, .load = .clear } });
                try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
                self.bindings_skipped += bind.skipped;
                bind = .{ .list = list };
                self.frame_in_use = self.front_frame;
            }
            const pipeline = first.compiled.motionPipelineOf(device, depth_format, Way.of(first.way).cull) catch continue;
            try bind.setPipeline(pipeline);
            try self.bindSurface(&bind, first, start, shadow_map);
            try bind.vertexBuffer(1, instances, @intCast(start * @sizeOf(Instance)));
            if (first.skin != no_skin) try bind.uniformRange(shader3d.previous_skin_slot, self.blocks.buffer.?, self.previous_skin_offsets.items[first.skin], @sizeOf(shader3d.Skin));
            try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(end - start) });
            self.motion_draws += 1;
        }
        try list.endPass();
        try device.submit();
        self.bindings_skipped += bind.skipped;
        self.frame_in_use = self.frame;
    }

    /// What the screen's effects are told of `view`: the way through each
    /// pixel - checked against `view_projection`, so a device that turns
    /// the picture upside down is read so - and where the first sun is on
    /// the screen.
    fn cameraOf(self: *Renderer3D, view: View3D, view_projection: math.Mat4) post3d.Camera {
        const forward = view.forward();
        const tall = @tan(view.fov / 2);
        const aspect = if (view.height > 0) view.width / view.height else 1;
        var right = view.right().scale(tall * aspect);
        var up = view.up().scale(tall);
        const ndcOf = struct {
            fn at(m: math.Mat4, p: math.Vec3) ?[2]f32 {
                const c = m.mulVec4(p.vec4(1));
                if (c.w <= 0.0001) return null;
                return .{ c.x / c.w, c.y / c.w };
            }
        }.at;
        if (ndcOf(view_projection, view.position.add(forward).add(up))) |ndc| if (ndc[1] < 0) {
            up = up.neg();
        };
        if (ndcOf(view_projection, view.position.add(forward).add(right))) |ndc| if (ndc[0] < 0) {
            right = right.neg();
        };
        var camera: post3d.Camera = .{ .view_projection = view_projection, .eye = view.position, .forward = forward, .right = right, .up = up, .previous_view_projection = self.previous_view_projection, .jitter = self.jitter };
        if (self.suns.items.len > 0) {
            const first = self.suns.items[0];
            camera.sun_toward = first.toward;
            camera.sun_color = first.color[0..3].*;
            // Its shadow, where it has one this draw: what lights the air.
            if (first.shadow != null and self.shadow_views > 0 and self.plan.block.suns[0][0] >= 0) {
                camera.shadows = self.shadows;
                camera.shadow_depth = self.atlas;
            }
        }
        if (self.suns.items.len > 0) {
            const toward = self.suns.items[0].toward;
            if (toward.y > -0.05) if (ndcOf(view_projection, view.position.add(toward.scale(view.far * 0.5)))) |ndc| {
                const flip = screenFlip(self.device);
                camera.sun_uv = .{ ndc[0] * 0.5 + 0.5, ndc[1] * 0.5 * flip + 0.5 };
                // The sun as it is seen, not the colour its light was given.
                const sky_now: Sky3D = self.lit_sky orelse .{};
                camera.sun_light = sky.discColor(sky_now, toward, self.suns.items[0].color[0..3].*);
                const off = @max(@abs(ndc[0]), @abs(ndc[1]));
                camera.sun_seen = std.math.clamp(1.6 - off * 0.6, 0, 1) * std.math.clamp(toward.y * 10 + 0.5, 0, 1);
            };
        }
        return camera;
    }

    /// The frame's numbers: the camera, the suns, the light from
    /// everywhere and the fog - and every lamp kept.
    fn uploadFrame(self: *Renderer3D, app: *App, view: View3D, view_projection: math.Mat4, environment: ?Environment, lighting: Lighting, lit: ?sky.Lit) !void {
        const forward = view.forward();
        var frame: Frame = .{
            .view_projection = view_projection,
            .previous_view_projection = self.previous_view_projection,
            .jitter = self.jitter,
            .noise = if (self.taa) .{ 1, @floatFromInt(app.smoothing.tracker.frame % 4096), self.texture_bias, 0 } else @splat(0),
            .fog_grid = if (self.froxel_on) .{ 1, froxel_fog.near, @log(froxel_fog.far / froxel_fog.near), froxel_fog.slices } else @splat(0),
            .camera_position = .{ view.position.x, view.position.y, view.position.z, 1 },
            .camera_forward = .{ forward.x, forward.y, forward.z, if (view.projection == .orthogonal) 1 else 0 },
            .sun_directions = @splat(@splat(0)),
            .sun_colors = @splat(@splat(0)),
            .ambient = .{ ambient.r, ambient.g, ambient.b, 1 },
            .fog_color = @splat(0),
            .fog_height = @splat(0),
            .screen = .{ view.width, view.height, screenFlip(self.device), 0 },
            .time = @floatCast(app.interface.seconds),
        };
        for (self.suns.items, 0..) |sun, at| {
            frame.sun_directions[at] = .{ sun.toward.x, sun.toward.y, sun.toward.z, sun.air };
            frame.sun_colors[at] = sun.color;
        }
        if (self.suns.items.len == 0 and lighting.preview) {
            const toward = preview_light.toward.norm();
            frame.sun_directions[0] = .{ toward.x, toward.y, toward.z, 0 };
            frame.sun_colors[0] = linear(preview_light.color);
        }
        const around = ambientOf(environment, lit);
        frame.ambient = .{ around[0], around[1], around[2], 1 };
        if (environment) |held| {
            if (held.fog) {
                const fog = linear(held.fog_color);
                frame.fog_color = .{ fog[0], fog[1], fog[2], @max(held.fog_density, 0) };
                frame.fog_height = .{ held.fog_height, @max(held.fog_height_density, 0), 1, 0 };
            }
        }
        // A sky's clouds, the sun's light through its air, and the light
        // it sheds from everywhere.
        if (lit) |held| {
            const clouds = sky.cloudsOf(held.sky, app.interface.seconds);
            frame.clouds = clouds.clouds;
            frame.cloud_shape = clouds.shape;
        }
        frame.debug_view = self.debug.view.inShader();
        frame.indirect = if (self.debug.has(.indirect_light)) 1 else 0;
        try self.device.updateBuffer(self.frame, 0, std.mem.asBytes(&frame));
        self.frame_data = frame;
        try self.device.updateBuffer(self.shadows, 0, std.mem.asBytes(&self.plan.block));
        try self.device.updateBuffer(self.probes, 0, std.mem.asBytes(&self.probe_data));

        var lights: Lights = .{
            .places = @splat(@splat(0)),
            .colors = @splat(@splat(0)),
            .aims = @splat(@splat(0)),
            .cones = @splat(@splat(0)),
            .ups = @splat(@splat(0)),
            .cookies = @splat(@splat(0)),
            .air = @splat(@splat(0)),
            .lobes = area_lobes.table,
        };
        const bottom_left = self.device.caps().features.render_target_origin_bottom_left;
        for (self.lamps.items, 0..) |lamp, at| {
            lights.places[at] = .{ lamp.place.x, lamp.place.y, lamp.place.z, lamp.range };
            lights.colors[at] = .{ lamp.color[0], lamp.color[1], lamp.color[2], lamp.attenuation };
            lights.aims[at] = .{ lamp.aim.x, lamp.aim.y, lamp.aim.z, lamp.edge };
            lights.cones[at] = .{ lamp.cone, lamp.falloff, lamp.specular, lamp.near };
            lights.ups[at] = .{ lamp.up.x, lamp.up.y, lamp.up.z, @tan(lamp.angle) };
            lights.air[at] = .{ lamp.air, lamp.half_size[0], lamp.half_size[1], 0 };
            if (!lamp.cookie.isNone()) lights.cookies[at] = cookieRect(lamp.cookie_tile, bottom_left);
        }
        try self.device.updateBuffer(self.lights, 0, std.mem.asBytes(&lights));
    }

    /// The first visible `LightmapGI` with what it baked: what this draw
    /// reads the light from everywhere from, its picture made for the
    /// device the first time.
    fn findBaked(self: *Renderer3D, app: *App) !void {
        self.baked = null;
        self.lightmap = null;
        self.lightmap_has_sun = false;
        self.probe_data.energy = .{ 1, 0, 0, 0 };
        var it = try ecs.Query(.{LightmapGI}).over(&app.world);
        while (it.next()) |chunk| {
            for (chunk.slice(LightmapGI), chunk.entities) |gi, entity| {
                if (gi.data.isNone()) continue;
                if (!self.worlds.admits(app, entity)) continue;
                if (!app.inherited.of(app.gpa, &app.world, entity).visible) continue;
                const held = app.lightmaps.get(gi.data) orelse continue;
                self.baked = held;
                self.lightmap = try app.lightmaps.textureOf(self.device, gi.data);
                // The sun's baked shadow in its alpha, where the lightmap holds one.
                self.lightmap_has_sun = app.lightmaps.hasSun(gi.data);
                self.probe_data.energy = .{ @max(gi.energy, 0), if (self.lightmap_has_sun) 1 else 0, 0, 0 };
                return;
            }
        }
    }

    /// Whether the lightmap holds the mesh of `entity`: it has a place there.
    fn inBake(self: *const Renderer3D, app: *App, entity: ecs.Entity) bool {
        const baked = self.baked orelse return false;
        const uuid = app.uuidOf(entity) orelse return false;
        return baked.placeOf(uuid) != null;
    }

    /// Where a mesh's light from everywhere is read, as `Instance.gi` says:
    /// its place in the lightmap, the probes' light round it - one more of
    /// the frame's probe samples - or the environment's.
    fn giOf(self: *Renderer3D, app: *App, entity: ecs.Entity, mode: GiMode, bounds: math.Aabb) [4]f32 {
        const baked = self.baked orelse return @splat(0);
        if (mode == .off) return @splat(0);
        if (mode == .static) if (app.uuidOf(entity)) |uuid| if (baked.placeOf(uuid)) |place| {
            self.gi_lightmapped += 1;
            return place;
        };
        // The probes' light where its middle is: worked out once for every
        // mesh whose middle is in the same cell of the world - the probes
        // stand metres apart, and their light changes little across a cell -
        // so a frame's samples go round many more meshes. Once they are all
        // taken, the nearest cell's: never no light from everywhere at all,
        // which would show a still mesh in the sky's light alone, a mesh at
        // a time as the camera moves.
        const middle = bounds.center();
        const key: [3]i32 = .{ cellIndex(middle.x), cellIndex(middle.y), cellIndex(middle.z) };
        if (self.probe_cells.get(key)) |cell| return cell.gi();
        if (self.gi_probed == shader3d.most_probe_samples) return self.nearestProbeCell(middle);
        const at_middle: [3]f32 = .{ (@as(f32, @floatFromInt(key[0])) + 0.5) * probe_cell, (@as(f32, @floatFromInt(key[1])) + 0.5) * probe_cell, (@as(f32, @floatFromInt(key[2])) + 0.5) * probe_cell };
        const light = baked.probeLight(at_middle) orelse baked.probeLight(middle.array()) orelse return @splat(0);
        const at = self.gi_probed;
        self.gi_probed += 1;
        for (0..3) |c| self.probe_data.samples[at * 3 + c] = light[c * 4 ..][0..4].*;
        // With it, how much of the first sun reaches it, where the probes
        // baked that: what a baked sun's light on it is times.
        const sun = baked.probeSun(at_middle) orelse baked.probeSun(middle.array()) orelse 1;
        const cell: ProbeCell = .{ .at = at, .sun = sun, .middle = at_middle };
        self.probe_cells.put(app.gpa, key, cell) catch {};
        return cell.gi();
    }

    /// The sample of the cell nearest `point` the draw worked out: where
    /// every sample is taken.
    fn nearestProbeCell(self: *const Renderer3D, point: math.Vec3) [4]f32 {
        var best: ?ProbeCell = null;
        var best_distance = std.math.floatMax(f32);
        for (self.probe_cells.values()) |cell| {
            const distance = point.distSq(.fromArray(cell.middle));
            if (distance < best_distance) {
                best_distance = distance;
                best = cell;
            }
        }
        return if (best) |cell| cell.gi() else @splat(0);
    }

    /// The point, spot and area lights the camera sees some of, nearest first,
    /// up to `shader3d.most_lamps`.
    fn gatherLamps(self: *Renderer3D, app: *App, view: View3D, frustum: math.Frustum) !void {
        const gpa = app.gpa;
        self.lamps.clearRetainingCapacity();
        {
            var it = try ecs.Query(.{ Transform3D, PointLight3D }).over(&app.world);
            while (it.next()) |chunk| {
                for (chunk.slice(PointLight3D), chunk.entities) |light, entity| {
                    // Baked whole: its light is in the lightmap.
                    if (light.bake == .all and self.baked != null) continue;
                    if (!self.worlds.admits(app, entity)) continue;
                    if (!self.lightShown(entity)) continue;
                    const placed = placedLight(app, entity) orelse continue;
                    var lamp = lampOf(placed.position, light.color, light.energy, light.range, light.attenuation, light.falloff);
                    lamp.specular = @max(light.specular, 0);
                    lamp.near = lightmapper.lampNear(@max(light.size, 0));
                    lamp.entity = entity.toInt();
                    lamp.air = froxel_fog.airOf(light.volumetric);
                    lamp.half_size = .{ @max(light.size, 0) * 0.5, 0 };
                    if (light.shadow) lamp.shadow = .{ .bias = light.shadow_bias, .normal_bias = light.shadow_normal_bias, .blur = light.shadow_blur, .size = @max(light.size, 0) };
                    // Its way and up, which turn its cookie; its cone is none.
                    lamp.aim = placed.forward().tryNorm() orelse .init(0, 0, -1);
                    lamp.up = placed.up().tryNorm() orelse .unit_y;
                    if (!light.cookie.isNone()) if (app.assets.get(light.cookie)) |held| {
                        lamp.cookie = held.gpu;
                    };
                    try self.keepLamp(gpa, view, frustum, lamp, .{
                        .enabled = light.distance_fade,
                        .begin = light.distance_fade_begin,
                        .length = light.distance_fade_length,
                    });
                }
            }
        }
        {
            var it = try ecs.Query(.{ Transform3D, SpotLight3D }).over(&app.world);
            while (it.next()) |chunk| {
                for (chunk.slice(SpotLight3D), chunk.entities) |light, entity| {
                    if (light.bake == .all and self.baked != null) continue;
                    if (!self.worlds.admits(app, entity)) continue;
                    if (!self.lightShown(entity)) continue;
                    const placed = placedLight(app, entity) orelse continue;
                    var lamp = lampOf(placed.position, light.color, light.energy, light.range, light.attenuation, light.falloff);
                    lamp.specular = @max(light.specular, 0);
                    lamp.near = lightmapper.lampNear(@max(light.size, 0));
                    lamp.entity = entity.toInt();
                    lamp.air = froxel_fog.airOf(light.volumetric);
                    lamp.half_size = .{ @max(light.size, 0) * 0.5, 0 };
                    lamp.aim = placed.forward().tryNorm() orelse continue;
                    lamp.angle = std.math.clamp(light.angle, 0, std.math.degreesToRadians(89.9));
                    lamp.edge = @cos(lamp.angle);
                    lamp.up = placed.up().tryNorm() orelse .unit_y;
                    if (!light.cookie.isNone()) if (app.assets.get(light.cookie)) |held| {
                        lamp.cookie = held.gpu;
                    };
                    lamp.cone = @max(light.angle_attenuation, 0.01);
                    if (light.shadow) lamp.shadow = .{ .bias = light.shadow_bias, .normal_bias = light.shadow_normal_bias, .blur = light.shadow_blur, .size = @max(light.size, 0) };
                    try self.keepLamp(gpa, view, frustum, lamp, .{
                        .enabled = light.distance_fade,
                        .begin = light.distance_fade_begin,
                        .length = light.distance_fade_length,
                    });
                }
            }
        }
        {
            var it = try ecs.Query(.{ Transform3D, AreaLight3D }).over(&app.world);
            while (it.next()) |chunk| {
                for (chunk.slice(AreaLight3D), chunk.entities) |light, entity| {
                    if (light.bake == .all and self.baked != null) continue;
                    if (!self.worlds.admits(app, entity)) continue;
                    if (!self.lightShown(entity)) continue;
                    const placed = placedLight(app, entity) orelse continue;
                    const halves = light.halves(placed.scale);
                    // What each of its points gives, so that from afar the whole
                    // of it gives what a point of this energy does.
                    const per_area = std.math.pi / (4 * halves[0] * halves[1]);
                    var lamp = lampOf(placed.position, light.color, @max(light.energy, 0) * per_area, light.range, 1, .range);
                    lamp.specular = @max(light.specular, 0);
                    lamp.entity = entity.toInt();
                    lamp.air = froxel_fog.airOf(light.volumetric);
                    lamp.half_size = halves;
                    lamp.aim = placed.forward().tryNorm() orelse continue;
                    lamp.up = placed.up().tryNorm() orelse .unit_y;
                    if (!light.cookie.isNone()) if (app.assets.get(light.cookie)) |held| {
                        lamp.cookie = held.gpu;
                    };
                    if (light.shadow) lamp.shadow = .{ .bias = light.shadow_bias, .normal_bias = light.shadow_normal_bias, .blur = light.shadow_blur, .size = @max(halves[0], halves[1]) };
                    try self.keepLamp(gpa, view, frustum, lamp, .{
                        .enabled = light.distance_fade,
                        .begin = light.distance_fade_begin,
                        .length = light.distance_fade_length,
                    });
                }
            }
        }
        std.sort.heap(Lamp, self.lamps.items, {}, Lamp.nearer);
        if (self.lamps.items.len > shader3d.most_lamps) self.lamps.shrinkRetainingCapacity(shader3d.most_lamps);
        self.lamps_kept = @intCast(self.lamps.items.len);
    }

    /// Whether a light kept shows in the air, with a fog volume or not.
    fn airLit(self: *const Renderer3D) bool {
        for (self.lamps.items) |lamp| if (lamp.air > 0) return true;
        for (self.suns.items) |sun| if (sun.air > 0) return true;
        return false;
    }

    fn keepLamp(self: *Renderer3D, gpa: Allocator, view: View3D, frustum: math.Frustum, lamp: Lamp, fade: DistanceFade) !void {
        if (lamp.color[0] + lamp.color[1] + lamp.color[2] <= 0) return;
        if (frustum.testSphere(.init(lamp.place, lamp.range)) == .outside) return;
        var kept = lamp;
        kept.distance = lamp.place.sub(view.position).len();
        const amount = fade.amount(kept.distance);
        if (amount <= 0) return;
        for (&kept.color) |*channel| channel.* *= amount;
        try self.lamps.append(gpa, kept);
    }

    /// The lamps a mesh within `bounds` is lit by: the nearest that reach
    /// it, up to `shader3d.lamps_per_mesh`, by their place in the frame's.
    fn lampsFor(self: *const Renderer3D, bounds: math.Aabb) [2][4]f32 {
        var which: [shader3d.lamps_per_mesh]u32 = undefined;
        var near: [shader3d.lamps_per_mesh]f32 = undefined;
        var count: usize = 0;
        for (self.lamps.items, 0..) |lamp, at| {
            const d = distanceSquared(bounds, lamp.place);
            if (d >= lamp.range * lamp.range) continue;
            if (count == which.len and d >= near[count - 1]) continue;
            var slot = @min(count, which.len - 1);
            while (slot > 0 and near[slot - 1] > d) : (slot -= 1) {
                near[slot] = near[slot - 1];
                which[slot] = which[slot - 1];
            }
            near[slot] = d;
            which[slot] = @intCast(at);
            count = @min(count + 1, which.len);
        }
        var out: [2][4]f32 = @splat(@splat(-1));
        for (which[0..count], 0..) |at, slot| out[slot / 4][slot % 4] = @floatFromInt(at);
        return out;
    }

    /// The environment with the effects `debug` turned off, off.
    fn debugEffects(self: *const Renderer3D, environment: *Environment) void {
        const on = self.debug;
        if (!on.has(.ssao)) environment.ssao = false;
        if (!on.has(.ssr)) environment.ssr = false;
        if (!on.has(.glow)) environment.glow = false;
        if (!on.has(.fog)) environment.fog = false;
        if (!on.has(.tonemap)) environment.tonemap = .linear;
        if (!on.has(.sun_effects)) {
            environment.sun_shafts = false;
            environment.god_rays = false;
            environment.lens_flare = false;
        }
        if (!on.has(.indirect_light)) environment.ambient_energy = 0;
    }

    /// Whether `entity`'s light is drawn: every light's, unless `debug`
    /// isolates one.
    fn lightShown(self: *const Renderer3D, entity: ecs.Entity) bool {
        return self.debug.light == 0 or entity.toInt() == self.debug.light;
    }

    /// What every surface of every mesh the camera sees is drawn as,
    /// unsorted - and with `casting`, what every mesh that casts a shadow
    /// casts it with. With `culling.tree`, the meshes that stand still are
    /// found in a tree of their boxes - a branch off the camera and every
    /// shadow's view passed over whole - and the rest one by one.
    fn gather(self: *Renderer3D, app: *App, view: View3D, frustum: math.Frustum, casting: bool, lod_threshold: f32) !void {
        const gpa = app.gpa;
        self.gathered.clearRetainingCapacity();
        self.gathered_before.clearRetainingCapacity();
        self.previous_skins.clearRetainingCapacity();
        self.forgetPlaces(gpa, app.smoothing.tracker.frame);
        self.items.clearRetainingCapacity();
        self.casters.clearRetainingCapacity();
        self.looks.clearRetainingCapacity();
        self.look_found.clearRetainingCapacity();
        self.surface_looks.clearRetainingCapacity();
        if (self.material_maps) |*held| held.startFrame(self.device);
        self.param_bytes.clearRetainingCapacity();
        self.param_sets.clearRetainingCapacity();
        self.param_found.clearRetainingCapacity();
        self.bendings.clearRetainingCapacity();
        self.bends.clearRetainingCapacity();
        self.bends_before.clearRetainingCapacity();
        self.skins.clearRetainingCapacity();
        self.skin_revisions.clearRetainingCapacity();
        self.skin_found.clearRetainingCapacity();
        self.occlusion_ready = false;
        self.seen_frustum = frustum;
        self.left_small = 0;
        self.left_hidden = 0;
        self.occluders_drawn = 0;
        self.batches_drawn = 0;
        self.merged_drawn = 0;
        const gathering: Gathering = .{ .app = app, .view = view, .frustum = frustum, .casting = casting, .lod_threshold = lod_threshold, .alpha = app.time.alpha() };

        var it = try ecs.Query(.{ Transform3D, MeshInstance3D }).over(&app.world);
        if (!self.culling.tree) {
            while (it.next()) |chunk| {
                for (chunk.slice(Transform3D), chunk.slice(MeshInstance3D), chunk.entities) |local, instance, entity| {
                    try self.gatherEntity(gathering, entity, local, instance, null, null);
                }
            }
            return;
        }

        // Each mesh told whether it stood still: what moves is gathered as
        // before - after the near walls are drawn, so they hide it too.
        const statics = &self.statics;
        statics.begin();
        self.moving.clearRetainingCapacity();
        while (it.next()) |chunk| {
            for (chunk.slice(Transform3D), chunk.slice(MeshInstance3D), chunk.entities) |local, instance, entity| {
                if (try statics.sync(gpa, &app.world, entity, local, instance, !instance.skeleton.isNone())) continue;
                try self.moving.append(gpa, .{ .entity = entity, .local = local, .instance = instance });
            }
        }
        try statics.sweep(gpa);
        var built = false;
        if (statics.wantsBuild()) {
            try statics.build(gpa, Placing{ .renderer = self, .app = app }, Placing.place);
            built = true;
        }
        try self.recheckStatics(app);
        // The batches made again with the tree, or under another lightmap,
        // or let go of when merging is turned off.
        if (built or self.batches_baked != self.baked or (!self.culling.merge and self.batches.items.len > 0)) try self.regroup(app);
        // What of the tree the camera sees, the near walls of it drawn.
        self.found.clearRetainingCapacity();
        try statics.tree.inFrustum(frustum, Finding{ .list = &self.found, .gpa = gpa }, Finding.add);
        if (self.culling.occlusion) try self.drawOccluders(app, view);
        for (self.moving.items) |held| try self.gatherEntity(gathering, held.entity, held.local, held.instance, null, null);
        var visited: usize = 0;
        // Each batch in its members' place, while they all stand as they
        // stood when it was made.
        for (self.batches.items, 0..) |*batch, number| {
            batch.now = false;
            if (!batch.live) continue;
            for (batch.members.items) |member| {
                const entry = &statics.entries.items[member];
                if (!entry.alive or !entry.in_tree or entry.batch != number) {
                    batch.live = false;
                    break;
                }
            }
            if (!batch.live) continue;
            if (frustum.testAabb(batch.bounds) == .outside and !(casting and self.inShadowViews(batch.bounds))) {
                // Off the camera and every shadow's view: its members too.
                batch.now = true;
                continue;
            }
            if (!try self.membersAsMade(app, view, batch)) continue;
            batch.now = true;
            visited += batch.members.items.len;
            const first = &statics.entries.items[batch.members.items[0]];
            try self.gatherEntity(gathering, first.entity, first.local, first.instance, null, batch);
        }
        for (self.found.items) |at| {
            const entry = &statics.entries.items[at];
            if (!entry.in_tree) continue;
            if (entry.batch != culling.Still.none and self.batches.items[entry.batch].now) continue;
            entry.gathered = statics.stamp;
            visited += 1;
            try self.gatherEntity(gathering, entry.entity, entry.local, entry.instance, placedOf(entry), null);
        }
        // What of it is off the camera but casts into a shadow's view.
        if (casting) for (self.plan.views.items) |shadow_view| {
            self.found.clearRetainingCapacity();
            const shadowed: ?culling.Tree.Shadowed = if (shadow_view.shine) |shine| .{ .seen = frustum, .shine = shine } else null;
            try statics.tree.search(shadow_view.frustum, shadowed, Finding{ .list = &self.found, .gpa = gpa }, Finding.add);
            for (self.found.items) |at| {
                const entry = &statics.entries.items[at];
                if (!entry.in_tree or entry.gathered == statics.stamp) continue;
                if (entry.batch != culling.Still.none and self.batches.items[entry.batch].now) continue;
                if (!self.takes(shadow_view, entry.bounds)) continue;
                entry.gathered = statics.stamp;
                visited += 1;
                try self.gatherEntity(gathering, entry.entity, entry.local, entry.instance, placedOf(entry), null);
            }
        };
        // The rest of the tree, passed over whole.
        self.culled += @intCast(statics.held() -| visited);
    }

    /// Whether `box` is in any view of the shadows' atlas.
    fn inShadowViews(self: *const Renderer3D, box: math.Aabb) bool {
        for (self.plan.views.items) |shadow_view| if (self.takes(shadow_view, box)) return true;
        return false;
    }

    /// Whether a mesh in `box` casts into some view of the atlas: what one
    /// that is not seen is gathered for.
    fn castsInto(self: *const Renderer3D, box: math.Aabb) bool {
        return self.inShadowViews(box);
    }

    /// Whether `shadow_view` takes what casts from `box`: in its frustum, as
    /// far as its lamp reaches - and, for a sun's, with its shadow falling
    /// somewhere the camera sees.
    fn takes(self: *const Renderer3D, shadow_view: shadows3d.View, box: math.Aabb) bool {
        if (!shadow_view.seen) return false;
        if (shadow_view.reach) |reach| if (!reach.intersectsAabb(box)) return false;
        if (shadow_view.frustum.testAabb(box) == .outside) return false;
        if (shadow_view.shine) |shine| if (culling.shadowMisses(self.seen_frustum, box, shine)) return false;
        return true;
    }

    /// Whether every member of `batch` is drawn by `view` and looks as it
    /// did when the batch was made: otherwise they are drawn one by one.
    fn membersAsMade(self: *Renderer3D, app: *App, view: View3D, batch: *const merge3d.Batch) !bool {
        if (batch.key.layers & view.cull_mask == 0) return false;
        for (batch.members.items) |member| {
            const entry = &self.statics.entries.items[member];
            if (!self.worlds.admits(app, entry.entity)) return false;
            if (!merge3d.looksAlike(app.inherited.of(app.gpa, &app.world, entry.entity), batch.looks)) return false;
            const own: MaterialHandle = ownMaterial(app, entry.entity);
            if (!own.isNone() and !std.meta.eql(own, batch.key.material)) return false;
        }
        return true;
    }

    /// One mesh of a batch: what it is and where.
    const MergePart = struct { vertices: []const mesh.Vertex, indices: []const u32, model: math.Mat4 };

    /// The still meshes in the tree sorted into batches by what they share,
    /// and each batch whose members changed made again: one of fewer than
    /// two let go, its member drawn alone.
    fn regroup(self: *Renderer3D, app: *App) !void {
        const gpa = app.gpa;
        const statics = &self.statics;
        for (self.batches.items) |*batch| batch.members.clearRetainingCapacity();
        for (statics.entries.items, 0..) |*entry, at| {
            entry.batch = culling.Still.none;
            if (!self.culling.merge or !entry.alive or !entry.in_tree) continue;
            // What shows a 2D world has a material of its own.
            if (app.world.has(entry.entity, World2D)) continue;
            const key = try self.mergeKeyOf(app, entry) orelse continue;
            const found = try self.batch_of.getOrPut(gpa, key);
            if (!found.found_existing) {
                found.value_ptr.* = @intCast(self.batches.items.len);
                try self.batches.append(gpa, .{ .key = key });
            }
            try self.batches.items[found.value_ptr.*].members.append(gpa, @intCast(at));
        }
        for (self.batches.items, 0..) |*batch, number| {
            if (batch.members.items.len < 2) {
                batch.drop(gpa, self.device);
                continue;
            }
            // What it is made of: each member, where it stands, its mesh.
            var hash: std.hash.Wyhash = .init(batch.members.items.len);
            for (batch.members.items) |member| {
                const entry = &statics.entries.items[member];
                hash.update(std.mem.asBytes(&member));
                hash.update(std.mem.asBytes(&entry.entity));
                hash.update(std.mem.asBytes(&entry.model));
                hash.update(std.mem.asBytes(&entry.mesh_bounds));
            }
            const made_of = hash.final();
            if (batch.kept == null or batch.made_of != made_of) {
                batch.drop(gpa, self.device);
                if (!try self.makeBatch(app, batch)) continue;
                batch.made_of = made_of;
            }
            batch.live = true;
            for (batch.members.items) |member| statics.entries.items[member].batch = @intCast(number);
        }
        self.batches_baked = self.baked;
    }

    /// What a still mesh shares with those it can be merged with, or null
    /// for one that cannot be: see `merge3d`.
    fn mergeKeyOf(self: *Renderer3D, app: *App, entry: *const culling.Still.Entry) !?merge3d.Key {
        const instance = entry.instance;
        if (!instance.skeleton.isNone() or instance.visibility_range > 0) return null;
        if (instance.gi_mode == .static and self.inBake(app, entry.entity)) return null;
        const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, instance) orelse return null;
        const made = &kept.mesh;
        if (kept.released or made.vertices.len == 0 or made.vertices.len > merge3d.most_vertices) return null;
        if (made.lods.len > 0 or made.skin.len > 0 or made.morphs.len > 0 or made.surfaces.len != 1) return null;
        const own: MaterialHandle = ownMaterial(app, entry.entity);
        const chosen = if (!own.isNone() and app.materials.get(own) != null) own else made.surfaces[0].material;
        const look = materialOf(app, chosen);
        if (look.transparency != .disabled or !look.shader.isNone() or shading.modelOf(look.shading).transmits(look)) return null;
        const looks = app.inherited.of(app.gpa, &app.world, entry.entity);
        if (!looks.visible or !std.meta.eql(looks.modulate, Color.white)) return null;
        return .{
            .cell = merge3d.cellOf(entry.bounds),
            .material = chosen,
            .layers = instance.layers,
            .cast_shadow = instance.cast_shadow,
            .gi_mode = @backingInt(instance.gi_mode),
            .render_layers = looks.render_layers,
            .shadows = @backingInt(looks.shadows),
            .unshaded = looks.unshaded,
        };
    }

    /// `batch`'s mesh made of its members': false where one has none now.
    fn makeBatch(self: *Renderer3D, app: *App, batch: *merge3d.Batch) !bool {
        const gpa = app.gpa;
        self.merge_parts.clearRetainingCapacity();
        for (batch.members.items) |member| {
            const entry = &self.statics.entries.items[member];
            const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, entry.instance) orelse return false;
            if (kept.released) return false;
            try self.merge_parts.append(gpa, .{ .vertices = kept.mesh.vertices, .indices = kept.mesh.indices, .model = entry.model });
        }
        const made = merge3d.merge(gpa, self.merge_parts.items, batch.key.material) catch |err| switch (err) {
            error.BadMesh => return false,
            else => |other| return other,
        };
        batch.kept = .{ .mesh = made, .stamp = app.meshes.stamp() };
        batch.bounds = made.bounds;
        batch.looks = app.inherited.of(gpa, &app.world, self.statics.entries.items[batch.members.items[0]].entity);
        return true;
    }

    /// What `gather` gathers each mesh with.
    const Gathering = struct {
        app: *App,
        view: View3D,
        frustum: math.Frustum,
        casting: bool,
        lod_threshold: f32,
        alpha: f32,
    };

    /// A mesh that moved this frame, gathered after the near walls are drawn.
    const Moving = struct { entity: ecs.Entity, local: Transform3D, instance: MeshInstance3D };

    /// Where a still mesh is kept as standing, and its box there - and the
    /// mesh's own box they were worked out of.
    const Placed = struct { model: math.Mat4, bounds: math.Aabb, mesh_bounds: math.Aabb };

    fn placedOf(entry: *const culling.Still.Entry) Placed {
        return .{ .model = entry.model, .bounds = entry.bounds, .mesh_bounds = entry.mesh_bounds };
    }

    /// What a tree's search gives, listed.
    const Finding = struct {
        list: *std.ArrayList(u32),
        gpa: Allocator,

        fn add(self: Finding, at: u32) anyerror!void {
            try self.list.append(self.gpa, at);
        }
    };

    /// A still mesh's place and box worked out as it goes into the tree:
    /// false for one whose place is still being eased towards where it
    /// stopped, or that draws nothing.
    const Placing = struct {
        renderer: *Renderer3D,
        app: *App,

        fn place(self: Placing, entry: *culling.Still.Entry) anyerror!bool {
            const app = self.app;
            const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, entry.instance) orelse return false;
            const now = hierarchy.resolve3D(&app.world, &app.snapshots3d, entry.entity, entry.local, 1) orelse return false;
            const before = hierarchy.resolve3D(&app.world, &app.snapshots3d, entry.entity, entry.local, 0) orelse return false;
            const model = now.matrix();
            if (!std.meta.eql(model, before.matrix())) return false;
            entry.model = model;
            entry.mesh_bounds = kept.mesh.bounds;
            entry.bounds = kept.mesh.bounds.transformed(model);
            return true;
        }
    };

    /// A few of the tree's meshes each frame, their place worked out again:
    /// one whose mesh changed under it - a shape's size, a mesh loaded in
    /// its place - goes out of the tree and back in where it now is, though
    /// it is off the camera and never visited.
    fn recheckStatics(self: *Renderer3D, app: *App) !void {
        const statics = &self.statics;
        const count = statics.entries.items.len;
        if (count == 0) return;
        const each = @max(count / culling.Still.recheck_frames, 1);
        for (0..@min(each, count)) |_| {
            statics.recheck_at = (statics.recheck_at + 1) % @as(u32, @intCast(count));
            const entry = &statics.entries.items[statics.recheck_at];
            if (!entry.alive or !entry.in_tree) continue;
            // Its material may have changed: whether it hides what is
            // behind it is worked out again.
            entry.occluder = .unknown;
            const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, entry.instance) orelse {
                statics.leave(entry);
                continue;
            };
            if (!std.meta.eql(kept.mesh.bounds, entry.mesh_bounds)) statics.leave(entry);
        }
    }

    /// The tree's meshes big and solid enough to hide what is behind them,
    /// the largest on the picture first, drawn into `occlusion`: what is
    /// gathered after is tested against it.
    fn drawOccluders(self: *Renderer3D, app: *App, view: View3D) !void {
        const gpa = app.gpa;
        const statics = &self.statics;
        self.occluder_order.clearRetainingCapacity();
        for (self.found.items) |at| {
            const entry = &statics.entries.items[at];
            if (!entry.in_tree) continue;
            if (entry.occluder == .unknown) entry.occluder = if (try self.canOcclude(app, entry)) .yes else .no;
            if (entry.occluder == .no) continue;
            const across = pixelsAcross(entry.bounds, view);
            if (across < occluder_pixels) continue;
            // What this view does not draw hides nothing in it.
            const instance = entry.instance;
            if (instance.layers & view.cull_mask == 0 or !self.worlds.admits(app, entry.entity)) continue;
            const looks = app.inherited.of(gpa, &app.world, entry.entity);
            if (!looks.visible or (instance.layers | looks.render_layers) & view.front_layers != 0) continue;
            try self.occluder_order.append(gpa, .{ .at = at, .across = across });
        }
        if (self.occluder_order.items.len == 0) return;
        std.sort.heap(Occluder, self.occluder_order.items, {}, Occluder.larger);
        try self.occlusion.begin(gpa, view.matrix(.gl), view.position, view.forward());
        // Placed here, drawn after in bands of rows on the program's threads.
        self.occlusion.queueing = true;
        for (self.occluder_order.items[0..@min(self.occluder_order.items.len, max_occluders)]) |held| {
            const entry = &statics.entries.items[held.at];
            const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, entry.instance) orelse continue;
            self.occlusion.drawMesh(kept.mesh.vertices, kept.mesh.indices, entry.model);
            self.occluders_drawn += 1;
        }
        self.occlusion.finish(app.io);
        self.occlusion_ready = self.occluders_drawn > 0;
    }

    /// How many pixels across on the picture a mesh is at least to hide
    /// others, and how many of them are drawn at most.
    const occluder_pixels = 48;
    const max_occluders = 48;
    /// How many triangles an occluder has at most: a wall, a floor, a box.
    const occluder_triangles = 1024;

    const Occluder = struct {
        at: u32,
        across: f32,

        fn larger(_: void, a: Occluder, b: Occluder) bool {
            return a.across > b.across;
        }
    };

    /// Whether a still mesh hides what is behind it wherever it is drawn:
    /// few triangles, each surface solid and drawn on its front side - on its
    /// back too makes no odds, as only a front is drawn into the small picture
    /// - by the plain shader, which moves no vertex, and its whole mesh drawn,
    /// not a part of it by a shadow alone.
    fn canOcclude(self: *Renderer3D, app: *App, entry: *const culling.Still.Entry) !bool {
        _ = self;
        const instance = entry.instance;
        if (!instance.skeleton.isNone()) return false;
        const looks = app.inherited.of(app.gpa, &app.world, entry.entity);
        if (looks.shadows == .only) return false;
        const kept: *mesh.Kept = try app.meshDrawnBy(entry.entity, instance) orelse return false;
        if (kept.mesh.indices.len == 0 or kept.mesh.indices.len > occluder_triangles * 3) return false;
        const own: MaterialHandle = ownMaterial(app, entry.entity);
        for (kept.mesh.surfaces) |surface| {
            const chosen = if (!own.isNone() and app.materials.get(own) != null) own else surface.material;
            const look = materialOf(app, chosen);
            if (look.transparency != .disabled or look.cull == .front or !look.shader.isNone() or shading.modelOf(look.shading).transmits(look)) return false;
        }
        return true;
    }

    /// What every surface of `entity`'s mesh is drawn as, and what it casts
    /// a shadow with: where it is worked out now, or `placed`.
    fn gatherEntity(self: *Renderer3D, gathering: Gathering, entity: ecs.Entity, local: Transform3D, instance: MeshInstance3D, still_placed: ?Placed, merged: ?*merge3d.Batch) !void {
        const app = gathering.app;
        const gpa = app.gpa;
        const view = gathering.view;
        const frustum = gathering.frustum;
        const casting = gathering.casting;
        const lod_threshold = gathering.lod_threshold;
        const alpha = gathering.alpha;
        const forward = view.forward();
        // On a layer the view does not see, it may still throw its shadow
        // into it - `Camera3D.shadow_layers` - but is never drawn.
        const shown = instance.layers & view.cull_mask != 0;
        if (!shown and instance.layers & view.shadow_layers == 0) return;
        if (!self.worlds.admits(app, entity)) return;
        const looks = app.inherited.of(gpa, &app.world, entity);
        if (!looks.visible) return;
        const front = (instance.layers | looks.render_layers) & view.front_layers != 0;
        // A batch is drawn as its first member, of its own mesh.
        const kept: *mesh.Kept = if (merged) |batch| &batch.kept.? else try app.meshDrawnBy(entity, instance) orelse return;
        if (kept.mesh.indices.len == 0 and !kept.released) return;
        const placed: ?Placed = if (merged) |batch| .{ .model = .identity, .bounds = batch.bounds, .mesh_bounds = kept.mesh.bounds } else still_placed;
        // A mesh a skeleton bends is drawn in the skeleton's space,
        // its box made from its bones' as they are now.
        const bent: ?Bent = if (!instance.skeleton.isNone() and kept.mesh.skin.len > 0) try self.bentBy(app, instance.skeleton, &kept.mesh, alpha) else null;
        // A still mesh's place and box are kept with it, while the mesh
        // they were worked out of is the one it has.
        const cached: ?Placed = if (placed) |held| (if (std.meta.eql(held.mesh_bounds, kept.mesh.bounds)) held else null) else null;
        const model = if (bent) |held| held.model else if (cached) |held| held.model else (hierarchy.resolve3D(&app.world, &app.snapshots3d, entity, local, alpha) orelse return).matrix();
        const bounds = if (bent) |held| kept.mesh.bentBounds(held.bones).transformed(model) else if (cached) |held| held.bounds else kept.mesh.bounds.transformed(model);
        // Past its range, neither it nor its shadow.
        if (instance.visibility_range > 0 and distanceTo(bounds, view.position) > instance.visibility_range) {
            self.culled += 1;
            return;
        }
        // Too small on the picture to be worth its draw: neither it nor its
        // shadow.
        if (self.culling.small_pixels > 0 and pixelsAcross(bounds, view) < self.culling.small_pixels) {
            self.culled += 1;
            self.left_small += 1;
            return;
        }
        // A shadow alone is never seen; none, never cast. Behind what was
        // drawn of the near walls, not seen - but its shadow is still cast.
        var seen = shown and looks.shadows != .only and frustum.testAabb(bounds) != .outside;
        if (seen and self.occlusion_ready and !front and self.occlusion.hides(bounds)) {
            seen = false;
            self.left_hidden += 1;
        }
        // Unseen, it is gathered only for a shadow that falls where some
        // view of the atlas takes it.
        const casts = casting and instance.cast_shadow and looks.shadows != .none and !front and (seen or self.castsInto(bounds));
        if (!seen) self.culled += 1;
        if (!seen and !casts) return;
        // A still mesh the lightmap holds: a baked sun's live shadow
        // leaves it out.
        const still = casts and self.sun_baked and instance.gi_mode == .static and self.inBake(app, entity);
        kept.used = app.meshes.clock;
        var gpu = try kept.uploaded(gpa, self.device);
        // Its morphs at their weights: its vertices moved, in a buffer of
        // the entity's own. One of a batch is still, and has none.
        var morph_revision: u64 = 0;
        if (merged == null and kept.mesh.morphs.len > 0) if (app.world.get(entity, MorphWeights3D)) |weights| {
            if (try self.morphedOf(app, entity, kept, weights)) |held| {
                gpu.vertices = held.buffer;
                morph_revision = held.revision;
            }
        };
        const depth = bounds.center().sub(view.position).dot(forward);
        const near = distanceTo(bounds, view.position);
        const own: MaterialHandle = if (merged) |batch| batch.key.material else ownMaterial(app, entity);
        if (merged) |batch| {
            self.batches_drawn += 1;
            self.merged_drawn += @intCast(batch.members.items.len);
        }
        // Far off, a coarser level in its place.
        const level = lodOf(&kept.mesh, bounds, model, view, lod_threshold * @max(instance.lod_bias, 0));
        const surfaces = if (level) |l| kept.mesh.lods[l].surfaces else kept.mesh.surfaces;
        const index_buffer = if (level) |l| gpu.lods[l] else gpu.indices;
        if (level) |l| self.lod_levels[l + 1] += 1 else self.lod_levels[0] += 1;
        const at: u32 = @intCast(self.gathered.items.len);
        // Where it was last frame: a batch of still meshes was where it is.
        const before = if (merged != null) model else try self.placeBefore(app, entity, model);
        try self.gathered_before.append(gpa, rowsOf(before));
        try self.gathered.append(gpa, .{
            .model = .{ model.cols[0].array(), model.cols[1].array(), model.cols[2].array(), model.cols[3].array() },
            .tint = linear(looks.tint(.white)),
            .lights = if (seen) self.lampsFor(bounds) else @splat(@splat(-1)),
            .gi = if (seen) self.giOf(app, entity, instance.gi_mode, bounds) else @splat(0),
        });
        for (surfaces, 0..) |surface, surface_at| {
            if (surface.index_count == 0) return;
            const chosen = if (!own.isNone() and app.materials.get(own) != null) own else surface.material;
            const drawn = try self.surfaceLookOf(app, chosen);
            var compiled = drawn.compiled;
            // Bent with the shader's skinned variant: where that
            // does not compile, the mesh is drawn as it was made.
            var skin: u32 = no_skin;
            if (bent) |held| if (compiled.skinnedOf(self.device)) |skinned| {
                compiled = skinned;
                skin = try self.skinOf(gpa, held, &kept.mesh, surface_at);
            };
            const item: Item = .{
                .way = drawn.way,
                .transparent = drawn.blend or drawn.transmits,
                .transmits = drawn.transmits,
                .front = front,
                .compiled = compiled,
                .gpu = gpu,
                .index_buffer = index_buffer,
                .first_index = surface.first_index,
                .index_count = surface.index_count,
                .textures = drawn.textures,
                .maps = drawn.maps,
                .sampler = drawn.sampler,
                .look = drawn.look,
                .params = try self.paramSetOf(app, compiled, chosen, entity),
                .depth = depth,
                .near = near,
                .instance = at,
                .skin = skin,
                .morph = morph_revision,
                .solid = drawn.solid and compiled.solid != null,
            };
            const blend = drawn.blend;
            if (seen) try self.items.append(gpa, item);
            if (seen and drawn.outline and !blend) {
                var line = item;
                line.outline = true;
                line.way = @intCast(Way.index(.{ .cull = .front, .blend = false }));
                try self.items.append(gpa, line);
            }
            // What is laid over what is behind it casts no shadow, nor what
            // lets light through.
            if (casts and !blend and !drawn.transmits) try self.casters.append(gpa, .{
                .item = item,
                .bounds = bounds,
                .still = still,
                .stands = (still_placed != null or merged != null) and bent == null and morph_revision == 0 and !compiled.reads_time,
                // A bent mesh's levels keep each bone's piece apart, but are
                // measured as it was made: it casts the coarsest a texel of
                // the view's own hides, no coarser - its shadow as the whole
                // mesh casts it, from far fewer triangles.
                .lods = kept.mesh.lods,
                .surface = @intCast(surface_at),
                .scale = scaleOf(model),
                .threshold = if (bent == null) lod_threshold * @max(instance.lod_bias, 0) else @min(lod_threshold * @max(instance.lod_bias, 0), 1),
                .level = level,
            });
        }
    }

    /// The pipeline a surface is lit with by `compiled`: as a debug view in
    /// the shader shows it while one is on, and after its depth where that
    /// was drawn first.
    fn litPipelineOf(self: *const Renderer3D, compiled: *shader3d.Compiled, color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: shader3d.Way, depth_first: bool) !rhi.Pipeline {
        const device = self.device;
        if (self.debug.view.inShader() > 0) return compiled.shownPipelineOf(device, color_format, depth_format, samples, way, depth_first);
        if (depth_first) return compiled.afterDepthPipelineOf(device, color_format, depth_format, samples, way);
        return compiled.pipelineOf(device, color_format, depth_format, samples, way);
    }

    /// The engine's own shader for a surface of `which` shading.
    fn plainOf(self: *Renderer3D, which: shading.Program) *shader3d.Compiled {
        return &self.plains[@intFromEnum(which)].?;
    }

    /// `plainOf`, compiled the first time a surface of that shading is drawn.
    fn plainFor(self: *Renderer3D, gpa: Allocator, which: shading.Program) !*shader3d.Compiled {
        const kept = &self.plains[@intFromEnum(which)];
        if (kept.* == null) {
            var problems: std.Io.Writer.Allocating = .init(gpa);
            defer problems.deinit();
            kept.* = shader3d.compileFor(gpa, self.device, shader3d.plain, shading.labelOf(which), which, &problems.writer) catch |err| {
                log.err("the {s} shader: {s}", .{ shading.labelOf(which), problems.written() });
                return err;
            };
        }
        return &kept.*.?;
    }

    /// What the material `chosen` is drawn as this draw: worked out the
    /// first time a surface has it, and kept until the next.
    fn surfaceLookOf(self: *Renderer3D, app: *App, chosen: MaterialHandle) !SurfaceLook {
        const key = @as(u64, chosen.index) << 32 | chosen.generation;
        const found = try self.surface_looks.getOrPut(app.gpa, key);
        if (found.found_existing) return found.value_ptr.*;
        errdefer _ = self.surface_looks.remove(key);
        const look = materialOf(app, chosen);
        const program = shading.modelOf(look.shading).program(look);
        const plain = try self.plainFor(app.gpa, program);
        var compiled = if (look.shader.isNone()) plain else app.shaders.compiled3DFor(app, look.shader, program) orelse plain;
        if (compiled.refused) compiled = plain;
        // Between levels too: a surface's pictures are asked for their
        // chains, and read from them once they have them.
        var sampler = app.assets.mipSamplerFor(if (look.texture_filter == .nearest) .nearest else .linear, .repeat);
        var textures: [5]rhi.Texture = .{ self.white, self.white, self.white, self.flat, self.white };
        const model = shading.modelOf(look.shading);
        for (model.pictures(look), 0..) |handle, slot| {
            if (handle.isNone()) continue;
            const held = app.assets.get(handle) orelse continue;
            app.assets.wantMips(handle);
            textures[slot] = held.gpu;
            if (slot == 0 and look.texture_filter == .texture) sampler = app.assets.mipSamplerFor(held.filter, .repeat);
        }
        var layered: shading.Layered = .{};
        model.layered(look, &layered);
        var sources: [shading.most_layers]material_maps.Source = undefined;
        for (layered.pictures[0..layered.count], sources[0..layered.count]) |handle, *source| {
            const held = app.assets.get(handle);
            source.* = if (held) |one| .{ .texture = one.gpu, .width = one.width, .height = one.height } else .{ .texture = self.white, .width = 1, .height = 1 };
        }
        if (self.material_maps == null) self.material_maps = try .init(app.gpa, self.device);
        const maps = try self.material_maps.?.of(app.gpa, self.device, sources[0..layered.count]);
        const blend = look.transparency == .alpha;
        const way: Way = .{ .cull = look.cull, .blend = blend };
        var seen = lookOf(look, !look.normal_texture.isNone() or compiled.writes_normal_map);
        seen.facing[3] = picturesTurned(app, look);
        seen.material_maps_side[0] = @log2(@as(f32, @floatFromInt(@max(maps.width, maps.height))));
        seen.material_maps_side[2] = if (layered.count > 0) 1 else 0;
        found.value_ptr.* = .{
            .compiled = compiled,
            .textures = textures,
            .maps = maps.texture,
            .sampler = sampler,
            .look = try self.lookIndex(app.gpa, seen),
            .way = @intCast(way.index()),
            .blend = blend,
            .solid = look.transparency != .scissor,
            .outline = model.outlined(look),
            .transmits = model.transmits(look),
        };
        return found.value_ptr.*;
    }

    /// Where `entity`, at `model` this frame, was last frame: its place then,
    /// once, however many views draw it this frame - or where it is now,
    /// for one not drawn last frame.
    fn placeBefore(self: *Renderer3D, app: *App, entity: ecs.Entity, model: math.Mat4) !math.Mat4 {
        const frame = app.smoothing.tracker.frame;
        const found = try self.places.getOrPut(app.gpa, entity);
        if (!found.found_existing) {
            found.value_ptr.* = .{ .now = model, .before = model, .frame = frame };
            return model;
        }
        const kept = found.value_ptr;
        if (kept.frame == frame) return kept.before;
        kept.before = if (kept.frame + 1 == frame) kept.now else model;
        kept.now = model;
        kept.frame = frame;
        return kept.before;
    }

    /// The bends of `skeleton`'s bones last frame, `now` this frame, as
    /// `placeBefore` says a place: the renderer's until the next frame.
    fn bonesBefore(self: *Renderer3D, app: *App, skeleton: ecs.Entity, now: []const Bend) ![]const Bend {
        const gpa = app.gpa;
        const frame = app.smoothing.tracker.frame;
        const found = try self.bones_kept.getOrPut(gpa, skeleton);
        if (!found.found_existing) found.value_ptr.* = .{ .frame = frame +% 2 };
        const kept = found.value_ptr;
        if (kept.frame == frame and kept.now.items.len == now.len) return kept.before.items;
        // Last frame's where it was drawn then and has as many bones; else
        // as it is now.
        const followed = kept.frame +% 1 == frame and kept.now.items.len == now.len;
        if (followed) {
            std.mem.swap(std.ArrayList(Bend), &kept.before, &kept.now);
        } else {
            kept.before.clearRetainingCapacity();
            try kept.before.appendSlice(gpa, now);
        }
        kept.now.clearRetainingCapacity();
        try kept.now.appendSlice(gpa, now);
        kept.frame = frame;
        return kept.before.items;
    }

    /// The places and bones not drawn for a few frames let go of, now and
    /// then.
    fn forgetPlaces(self: *Renderer3D, gpa: Allocator, frame: u64) void {
        if (frame % 64 != 0) return;
        var places = self.places.iterator();
        while (places.next()) |entry| if (entry.value_ptr.frame + 4 < frame) self.places.removeByPtr(entry.key_ptr);
        var bones = self.bones_kept.iterator();
        while (bones.next()) |entry| if (entry.value_ptr.frame +% 4 < frame) {
            entry.value_ptr.deinit(gpa);
            self.bones_kept.removeByPtr(entry.key_ptr);
        };
        self.forgetMorphed(gpa, frame);
    }

    /// The meshes moved by their morphs not drawn for a few frames let go
    /// of: those of an entity gone, or hidden, or whose weights went back
    /// to nought.
    fn forgetMorphed(self: *Renderer3D, gpa: Allocator, frame: u64) void {
        var morphed = self.morphed.iterator();
        while (morphed.next()) |entry| if (entry.value_ptr.frame + 4 < frame) {
            entry.value_ptr.deinit(gpa, self.device);
            self.morphed.removeByPtr(entry.key_ptr);
        };
    }

    /// The buffer `entity` draws `kept` from at `weights`, made the first
    /// time and its vertices moved again only when the weights or the mesh
    /// changed - each view of a frame draws the same. Null for weights all
    /// nought, and for a mesh whose vertices were let go: drawn as it was
    /// made.
    fn morphedOf(self: *Renderer3D, app: *App, entity: ecs.Entity, kept: *const mesh.Kept, weights: *const MorphWeights3D) !?*const Morphed {
        const held = &kept.mesh;
        const count = @min(held.morphs.len, mesh.max_morphs);
        if (held.vertices.len == 0 or weights.still(count)) return null;
        const gpa = app.gpa;
        const found = try self.morphed.getOrPut(gpa, entity);
        const morphed = found.value_ptr;
        // A mesh of other vertices: its buffer made again.
        if (found.found_existing and morphed.vertices.len != held.vertices.len) {
            morphed.deinit(gpa, self.device);
            self.morphed.removeByPtr(found.key_ptr);
            return self.morphedOf(app, entity, kept, weights);
        }
        if (!found.found_existing) {
            const vertices = gpa.alloc(mesh.Vertex, held.vertices.len) catch |err| {
                self.morphed.removeByPtr(found.key_ptr);
                return err;
            };
            const buffer = self.device.createBuffer(.{
                .kind = .vertex,
                .size = @intCast(vertices.len * @sizeOf(mesh.Vertex)),
                .dynamic = true,
                .label = "morphed mesh",
            }) catch |err| {
                gpa.free(vertices);
                self.morphed.removeByPtr(found.key_ptr);
                return err;
            };
            morphed.* = .{ .buffer = buffer, .vertices = vertices, .frame = 0 };
        }
        morphed.frame = app.smoothing.tracker.frame;
        if (morphed.made and morphed.stamp == kept.stamp and std.mem.eql(f32, morphed.weights[0..count], weights.weights[0..count])) return morphed;
        held.blendMorphs(weights.weights[0..count], morphed.vertices);
        try self.device.updateBuffer(morphed.buffer, 0, std.mem.sliceAsBytes(morphed.vertices));
        morphed.weights = weights.weights;
        morphed.stamp = kept.stamp;
        morphed.made = true;
        morphed.revision +%= 1;
        // Nought is a mesh drawn as it was made.
        if (morphed.revision == 0) morphed.revision = 1;
        return morphed;
    }

    /// Whether the instance of `item` moved since last frame.
    pub fn movedOf(self: *const Renderer3D, item: Item) bool {
        const now = self.gathered.items[item.instance].model;
        const before = self.gathered_before.items[item.instance];
        for (0..3) |row| for (0..4) |col| if (now[col][row] != before[row][col]) return true;
        return false;
    }

    /// Where a mesh a skeleton bends is drawn: in the skeleton's entity's
    /// space, with its bones there now - and the skeleton, whose bones'
    /// bends are worked out the first time it bends a mesh this draw.
    const Bent = struct { model: math.Mat4, bones: []const math.Mat4, skeleton: ecs.Entity, bending: Bending };

    /// Where the skeleton of `skeleton`'s `Skeleton3D` bends `bent`, or null
    /// where it has none, or fewer bones than the mesh names.
    fn bentBy(self: *Renderer3D, app: *App, skeleton: ecs.Entity, bent: *const mesh.Mesh, alpha: f32) !?Bent {
        const gpa = app.gpa;
        const bones = app.poses.globalsOf(app, skeleton) orelse return null;
        if (bones.len < bent.bone_bounds.len) return null;
        const placed = hierarchy.resolveEntity3D(&app.world, &app.snapshots3d, skeleton, alpha) orelse return null;
        const found = try self.bendings.getOrPut(gpa, skeleton);
        if (!found.found_existing) {
            errdefer _ = self.bendings.remove(skeleton);
            const pose = app.poses.of(app, skeleton).?;
            const held = app.skeletons.get(pose.skeleton).?;
            const count = @min(bones.len, held.bones.len);
            const first: u32 = @intCast(self.bends.items.len);
            const now = try self.bends.addManyAsSlice(gpa, count);
            for (bones[0..count], held.bones[0..count], now) |place, bone, *rows| {
                const bend = place.mul(bone.inverse_bind);
                for (0..3) |row| rows[row] = .{ bend.cols[0].array()[row], bend.cols[1].array()[row], bend.cols[2].array()[row], bend.cols[3].array()[row] };
            }
            const before = try self.bonesBefore(app, skeleton, self.bends.items[first..][0..count]);
            try self.bends_before.appendSlice(gpa, before);
            found.value_ptr.* = .{ .first = first, .count = @intCast(count), .revision = @as(u64, pose.revision) << 32 | skeleton.index };
        }
        return .{ .model = placed.matrix(), .bones = bones, .skeleton = skeleton, .bending = found.value_ptr.* };
    }

    /// Which of this draw's `Skin` blocks a surface of `bent_mesh` is bent
    /// by: its skeleton's first `mesh.max_draw_bones` bones, or those of
    /// the surface's set - the surface at `surface` of the whole mesh, for a
    /// coarser level's too. Made the first time one is wanted.
    fn skinOf(self: *Renderer3D, gpa: Allocator, bent: Bent, bent_mesh: *const mesh.Mesh, surface: usize) !u32 {
        const set: ?*const mesh.BoneSet = set: {
            if (bent_mesh.bone_sets.len == 0 or surface >= bent_mesh.surfaces.len) break :set null;
            const at = bent_mesh.surfaces[surface].bone_set;
            break :set if (at < bent_mesh.bone_sets.len) &bent_mesh.bone_sets[at] else null;
        };
        const key: SkinKey = .{ .skeleton = bent.skeleton, .set = if (set) |held| @intFromPtr(held.bones.ptr) else 0 };
        const found = try self.skin_found.getOrPut(gpa, key);
        if (found.found_existing) return found.value_ptr.*;
        errdefer _ = self.skin_found.remove(key);
        const bending = bent.bending;
        const now = self.bends.items[bending.first..][0..bending.count];
        const before = self.bends_before.items[bending.first..][0..bending.count];
        const skin = try self.skins.addOne(gpa);
        errdefer _ = self.skins.pop();
        const previous = try self.previous_skins.addOne(gpa);
        errdefer _ = self.previous_skins.pop();
        try self.skin_revisions.append(gpa, bending.revision);
        skin.* = .{ .bones = @splat(@splat(0)) };
        previous.* = .{ .bones = @splat(@splat(0)) };
        if (set) |held| {
            for (held.bones, 0..) |bone, at| if (bone < now.len) {
                skin.bones[at * 3 ..][0..3].* = now[bone];
                previous.bones[at * 3 ..][0..3].* = before[bone];
            };
        } else for (now[0..@min(now.len, mesh.max_draw_bones)], before[0..@min(now.len, mesh.max_draw_bones)], 0..) |rows, rows_before, at| {
            skin.bones[at * 3 ..][0..3].* = rows;
            previous.bones[at * 3 ..][0..3].* = rows_before;
        }
        found.value_ptr.* = @intCast(self.skins.items.len - 1);
        return found.value_ptr.*;
    }

    /// Each visible `DirectionalLight3D`, up to `shader3d.most_suns`, and
    /// what its shadow is where it casts one.
    fn gatherSuns(self: *Renderer3D, app: *App) !void {
        self.suns.clearRetainingCapacity();
        self.sun_baked = false;
        var it = try ecs.Query(.{ Transform3D, DirectionalLight3D }).over(&app.world);
        while (it.next()) |chunk| {
            for (chunk.slice(DirectionalLight3D), chunk.entities) |light, entity| {
                if (self.suns.items.len == shader3d.most_suns) return;
                if (light.bake == .all and self.baked != null) continue;
                if (!self.worlds.admits(app, entity)) continue;
                if (!self.lightShown(entity)) continue;
                const placed = placedLight(app, entity) orelse continue;
                const toward = placed.back().tryNorm() orelse continue;
                const c = linear(light.color);
                const e = @max(light.energy, 0);
                const index: u32 = @intCast(self.suns.items.len);
                if (index == 0) self.sun_baked = light.bake == .shadows and self.lightmap_has_sun;
                try self.suns.append(app.gpa, .{
                    .toward = toward,
                    .color = .{ c[0] * e, c[1] * e, c[2] * e, 1 },
                    .air = froxel_fog.airOf(light.volumetric),
                    .shadow = if (!light.shadow) null else .{
                        .index = index,
                        .toward = toward,
                        .settings = .{
                            .bias = light.shadow_bias,
                            .normal_bias = light.shadow_normal_bias,
                            .blur = light.shadow_blur,
                            // How much wider its shadow gets a unit further from what casts it.
                            .size = 2 * @tan(std.math.clamp(light.angular_size, 0, 1) / 2),
                        },
                        .cascades = light.shadow_cascades.count(),
                        .max_distance = @max(light.shadow_max_distance, 0.1),
                    },
                });
            }
        }
    }

    /// `found` lit by the draw's first sun - or, where its world has none,
    /// by the first anywhere, or by the preview's light.
    fn litBy(self: *Renderer3D, app: *App, found: Sky3D) sky.Lit {
        if (self.suns.items.len > 0) {
            const first = self.suns.items[0];
            return .{ .sky = found, .toward = first.toward, .light = first.color[0..3].* };
        }
        var it = ecs.Query(.{ Transform3D, DirectionalLight3D }).over(&app.world) catch return previewLit(found);
        while (it.next()) |chunk| {
            for (chunk.slice(DirectionalLight3D), chunk.entities) |light, entity| {
                if (!app.inherited.of(app.gpa, &app.world, entity).visible) continue;
                const placed = placedLight(app, entity) orelse continue;
                const toward = placed.back().tryNorm() orelse continue;
                const c = linear(light.color);
                const e = @max(light.energy, 0);
                return .{ .sky = found, .toward = toward, .light = .{ c[0] * e, c[1] * e, c[2] * e } };
            }
        }
        return previewLit(found);
    }

    fn previewLit(found: Sky3D) sky.Lit {
        const c = linear(preview_light.color);
        return .{ .sky = found, .toward = preview_light.toward.norm(), .light = c[0..3].* };
    }

    /// The views of the atlas this draw's shadows take: the suns' and the
    /// lamps' that cast one, those lighting more of the picture first.
    fn planShadows(self: *Renderer3D, gpa: Allocator, view: View3D, rendering: Project.Rendering) !void {
        self.plan.views.clearRetainingCapacity();
        self.plan.block = .none();
        const format = self.atlas_format orelse return;
        var suns: [shader3d.most_suns]shadows3d.Sun = undefined;
        var sun_count: usize = 0;
        for (self.suns.items) |sun| if (sun.shadow) |shadow| {
            suns[sun_count] = shadow;
            sun_count += 1;
        };
        self.shadow_lamps.clearRetainingCapacity();
        for (self.lamps.items, 0..) |lamp, at| {
            const settings = lamp.shadow orelse continue;
            // A lamp with no light has no shadow to cast.
            if (lamp.color[0] + lamp.color[1] + lamp.color[2] <= 0) continue;
            try self.shadow_lamps.append(gpa, .{
                .index = @intCast(at),
                .light = lamp.entity,
                .place = lamp.place,
                .range = lamp.range,
                .spot = if (lamp.edge > -1.5) .{ .aim = lamp.aim, .angle = lamp.angle } else null,
                .facing = if (lamp.half_size[1] > 0) lamp.aim else null,
                .settings = settings,
                .distance = lamp.distance,
            });
        }
        if (sun_count == 0 and self.shadow_lamps.items.len == 0) return;
        std.sort.heap(shadows3d.Lamp, self.shadow_lamps.items, {}, lightsMore);

        const device = self.device;
        const size = @min(rendering.shadow_atlas_size.pixels(), device.caps().limits.max_texture_2d);
        if (self.atlas == null or self.atlas_size != size) {
            if (self.atlas) |old| device.destroyTexture(old);
            self.atlas = null;
            if (self.shadow_cache) |*cache| cache.deinit(gpa);
            self.shadow_cache = null;
            self.dropStandingAtlas();
            self.atlas = try device.createTexture(.{ .width = size, .height = size, .format = format, .usage = .{ .sampled = true, .render_target = true }, .label = "shadow atlas" });
            self.atlas_size = size;
            self.shadow_cache = try .init(gpa, size);
            self.atlas_fresh = true;
        }
        self.atlas_idle = 0;
        // The moments where the project asks and the device keeps them; a
        // picture of them made for this atlas is written whole.
        self.moments_read = rendering.shadow_filter == .moments and shadow_moments.supported(device);
        if (self.moments_read) {
            if (self.moments == null) self.moments = try .init(gpa, device);
            if (try self.moments.?.fit(device, size)) self.atlas_fresh = true;
        } else if (self.moments) |*held| {
            held.deinit(gpa, device);
            self.moments = null;
        }
        try shadows3d.plan(gpa, &self.plan, &self.shadow_cache.?, view, suns[0..sun_count], self.shadow_lamps.items, .{
            .atlas = size,
            .filter = switch (rendering.shadow_filter) {
                .hard => .hard,
                .soft_low => .soft_low,
                .soft_medium => .soft_medium,
                .soft_high => .soft_high,
                .moments => if (self.moments_read) .moments else .soft_high,
            },
            .clip = device.clip(),
            .bottom_left = device.caps().features.render_target_origin_bottom_left,
        });
    }

    /// What each view of the atlas draws: the casters whose box is in it,
    /// sorted by view and then by how they are drawn.
    fn gatherShadowItems(self: *Renderer3D, gpa: Allocator) !void {
        self.shadow_items.clearRetainingCapacity();
        // The casters in the order they are drawn once, rather than every
        // view's again: each view's come out in that order, the views one
        // after another, as `ShadowItem.before` wants them.
        if (self.plan.views.items.len > 0) try sortStable(Caster, gpa, &self.casters, &self.sorted_casters, &self.sort_order, Caster.lessThan);
        for (self.plan.views.items, 0..) |shadow_view, at| {
            // A baked sun's own shadow is the bake's: what moves alone casts
            // into its views.
            const baked_sun = self.sun_baked and shadow_view.key.light == shadows3d.sunKey(0);
            const from = self.shadow_items.items.len;
            var relevelled = false;
            for (self.casters.items) |caster| {
                if (baked_sun and caster.still) continue;
                if (!self.takes(shadow_view, caster.bounds)) continue;
                const item = levelFor(caster, shadow_view) orelse continue;
                relevelled = relevelled or item.index_buffer.toInt() != caster.item.index_buffer.toInt();
                try self.shadow_items.append(gpa, .{ .view = @intCast(at), .item = item, .stands = caster.stands });
            }
            // A coarser level is another buffer and other indices, which
            // the order is by: the view's put in order again, the same way
            // every frame.
            if (relevelled) try self.sortShadowItems(gpa, from);
        }
        if (@import("builtin").optimize.runtimeSafety()) std.debug.assert(std.sort.isSorted(ShadowItem, self.shadow_items.items, {}, ShadowItem.before));
        self.shadow_casters = @intCast(self.shadow_items.items.len);
    }

    /// The shadow items from `from` on - one view's - in the order
    /// `ShadowItem.before` gives, those equal as they were: each one's keys
    /// worked out once and their indices sorted by them, then each item
    /// moved once. An item is large and its keys many: sorting the items
    /// themselves, their keys worked out again at each comparison, was most
    /// of what a frame's shadows cost the processor.
    fn sortShadowItems(self: *Renderer3D, gpa: Allocator, from: usize) !void {
        const items = self.shadow_items.items[from..];
        if (items.len < 2) return;
        self.shadow_keys.clearRetainingCapacity();
        try self.shadow_keys.ensureTotalCapacity(gpa, items.len);
        for (items) |shadowed| self.shadow_keys.appendAssumeCapacity(Item.keysOf(shadowed.item));
        self.sort_order.clearRetainingCapacity();
        try self.sort_order.ensureTotalCapacity(gpa, items.len);
        for (0..items.len) |at| self.sort_order.appendAssumeCapacity(@intCast(at));
        const Context = struct {
            keys: []const [15]u64,
            pub fn lessThan(context: @This(), a: u32, b: u32) bool {
                return switch (std.mem.order(u64, &context.keys[a], &context.keys[b])) {
                    .lt => true,
                    .gt => false,
                    .eq => a < b,
                };
            }
        };
        std.sort.pdq(u32, self.sort_order.items, Context{ .keys = self.shadow_keys.items }, Context.lessThan);
        self.shadow_scratch.clearRetainingCapacity();
        try self.shadow_scratch.ensureTotalCapacity(gpa, items.len);
        for (self.sort_order.items) |at| self.shadow_scratch.appendAssumeCapacity(items[at]);
        @memcpy(items, self.shadow_scratch.items);
    }

    /// What `caster` draws into `shadow_view`: the coarsest level of its
    /// mesh the view's texels allow at its nearest to the light, and never
    /// one finer than the camera draws - or null where that level has
    /// nothing of its surface.
    fn levelFor(caster: Caster, shadow_view: shadows3d.View) ?Item {
        if (caster.lods.len == 0) return caster.item;
        const nearest = if (shadow_view.reach) |reach| reach.center.max(caster.bounds.min).min(caster.bounds.max) else caster.bounds.center();
        const level = coarsest(caster.lods, caster.scale * texelsPerMetre(shadow_view, nearest), caster.threshold) orelse return caster.item;
        if (caster.level) |camera| if (camera >= level) return caster.item;
        const surface = caster.lods[level].surfaces[caster.surface];
        if (surface.index_count == 0) return null;
        var item = caster.item;
        item.index_buffer = item.gpu.lods[level];
        item.first_index = surface.first_index;
        item.index_count = surface.index_count;
        return item;
    }

    /// What a view of the atlas would draw, as one number: its light and
    /// tile, and each surface cast into it - where its mesh is, what it is
    /// and its material - or a new number every time, where a surface's
    /// shader reads the time.
    fn signatureOf(self: *const Renderer3D, shadow_view: shadows3d.View, items: []const ShadowItem) u64 {
        return self.signatureOfSome(shadow_view, items, false);
    }

    /// `signatureOf`, of every item or of those that stand alone.
    fn signatureOfSome(self: *const Renderer3D, shadow_view: shadows3d.View, items: []const ShadowItem, standing_only: bool) u64 {
        var hash: std.hash.Wyhash = .init(0);
        hash.update(std.mem.asBytes(&shadow_view.render));
        hash.update(std.mem.asBytes(&shadow_view.tile));
        for (items) |shadowed| {
            if (standing_only and !shadowed.stands) continue;
            const item = shadowed.item;
            if (item.compiled.reads_time) return self.shadow_cache.?.draw *% 0x9E37_79B9_7F4A_7C15 | 1;
            hash.update(std.mem.asBytes(&self.gathered.items[item.instance].model));
            hash.update(std.mem.asBytes(&@intFromPtr(item.compiled)));
            hash.update(std.mem.asBytes(&item.gpu));
            hash.update(std.mem.asBytes(&[_]u32{ item.first_index, item.index_count, item.way }));
            hash.update(std.mem.asBytes(&item.textures[0]));
            hash.update(std.mem.asBytes(&self.looks.items[item.look]));
            if (item.skin != no_skin) hash.update(std.mem.asBytes(&self.skin_revisions.items[item.skin]));
            hash.update(std.mem.asBytes(&item.morph));
            if (item.params != no_params) {
                const set = self.param_sets.items[item.params];
                hash.update(self.param_bytes.items[set.start..][0..set.len]);
            }
        }
        // Nought is "nothing drawn yet".
        return hash.final() | 1;
    }

    /// The shadow atlas as a picture to look at - 512 texels a side, the
    /// atlas's top at the top, nearer its light lighter, an empty tile black - or
    /// null when there is no atlas. An editor shows it beside `plan.views`.
    pub fn shadowAtlasPicture(self: *Renderer3D, gpa: Allocator) !?rhi.Texture {
        const atlas = self.atlas orelse return null;
        if (self.atlas_picture == null) self.atlas_picture = try .init(gpa, self.device);
        const picture = &self.atlas_picture.?;
        try picture.draw(self.device, atlas, self.reading);
        return picture.texture;
    }

    /// The views of the atlas whose signature is not what was drawn into
    /// their tiles last drawn again - each tile cleared, and what casts into
    /// it drawn, depth alone, by each surface's own shader's caster - in one
    /// pass; the others left as they are.
    fn drawShadows(self: *Renderer3D, gpa: Allocator) !void {
        const views = self.plan.views.items;
        if (views.len == 0) return;
        self.shadow_views = @intCast(views.len);
        const device = self.device;
        const atlas = self.atlas.?;
        const format = self.atlas_format.?;
        const cache = &self.shadow_cache.?;

        // Which views changed: the items are sorted by view. A view that did
        // and has something that moves in it is its standing casters,
        // copied in from the standing atlas - drawn there again only when
        // they changed - and the movers drawn over them: depth is the
        // nearest of what is drawn whichever comes first, so the tile is the
        // one drawing them all gives, bit for bit.
        const all = self.shadow_items.items;
        try self.signatures.resize(gpa, views.len);
        try self.redraw.resize(gpa, views.len);
        try self.copied.resize(gpa, views.len);
        try self.restood.resize(gpa, views.len);
        try self.standing_signatures.resize(gpa, views.len);
        var stale = false;
        var any_copied = false;
        {
            var at: usize = 0;
            for (views, 0..) |shadow_view, index| {
                const from = at;
                while (at < all.len and all[at].view == index) at += 1;
                const items = all[from..at];
                self.signatures.items[index] = self.signatureOf(shadow_view, items);
                const entry = cache.entries.getPtr(shadow_view.key).?;
                self.redraw.items[index] = self.atlas_fresh or entry.signature != self.signatures.items[index];
                stale = stale or self.redraw.items[index];
                var moves = false;
                for (items) |shadowed| moves = moves or !shadowed.stands;
                self.copied.items[index] = self.redraw.items[index] and moves;
                any_copied = any_copied or self.copied.items[index];
                self.restood.items[index] = false;
                if (self.copied.items[index]) {
                    self.standing_signatures.items[index] = self.signatureOfSome(shadow_view, items, true);
                    const held = self.standing_tiles.get(shadow_view.tile) orelse 0;
                    self.restood.items[index] = held != self.standing_signatures.items[index];
                }
            }
        }
        if (!stale) return;
        if (self.tile_clear == null) self.tile_clear = try .init(gpa, device, format);

        // Each view's frame: the draw's, seen from its light.
        self.shadow_frames.clear();
        self.frame_offsets.clearRetainingCapacity();
        for (views) |shadow_view| {
            var frame = self.frame_data;
            frame.view_projection = shadow_view.render;
            try self.frame_offsets.append(gpa, try self.shadow_frames.place(gpa, device, std.mem.asBytes(&frame)));
        }
        try self.shadow_frames.upload(device);
        const first_instance = self.items.items.len;

        // The standing casters of the views that copy them and whose
        // standing casters changed, into the standing atlas.
        if (any_copied) {
            var fresh_standing = false;
            if (self.standing_atlas == null) {
                self.standing_tiles.clearRetainingCapacity();
                self.standing_atlas = try device.createTexture(.{ .width = self.atlas_size, .height = self.atlas_size, .format = format, .usage = .{ .sampled = true, .render_target = true }, .label = "shadow atlas, standing" });
                fresh_standing = true;
            }
            if (self.depth_copy == null) self.depth_copy = try .init(gpa, device, format);
            var any_restood = false;
            for (views, 0..) |shadow_view, index| {
                if (!self.copied.items[index]) continue;
                if (fresh_standing) self.restood.items[index] = true;
                any_restood = any_restood or self.restood.items[index];
                if (self.restood.items[index]) try self.keepStanding(gpa, shadow_view.tile, self.standing_signatures.items[index]);
            }
            if (any_restood) {
                const list = device.begin();
                try list.beginPass(.{ .depth = .{ .texture = self.standing_atlas.?, .load = if (fresh_standing) .clear else .load, .clear_depth = 1 } });
                for (views, 0..) |shadow_view, index| {
                    if (!self.restood.items[index] or fresh_standing) continue;
                    const tile = shadow_view.tile;
                    try list.setViewport(.{ .x = @floatFromInt(tile.x), .y = @floatFromInt(tile.y), .width = @floatFromInt(tile.size), .height = @floatFromInt(tile.size) });
                    try list.setScissor(.{ .x = @intCast(tile.x), .y = @intCast(tile.y), .width = tile.size, .height = tile.size });
                    try self.tile_clear.?.draw(list);
                }
                var bind: Binder = .{ .list = list };
                defer self.bindings_skipped += bind.skipped;
                try self.castShadows(list, &bind, views, first_instance, .standing);
                try list.endPass();
                try device.submit();
            }
        }

        const list = device.begin();
        try list.beginPass(.{ .depth = .{ .texture = atlas, .load = if (self.atlas_fresh) .clear else .load, .clear_depth = 1 } });
        // Each view drawn again: its tile cleared, or its standing casters
        // copied in, before what casts into it.
        for (views, 0..) |shadow_view, index| {
            if (!self.redraw.items[index]) continue;
            cache.entries.getPtr(shadow_view.key).?.signature = self.signatures.items[index];
            self.shadow_views_drawn += 1;
            if (self.atlas_fresh and !self.copied.items[index]) continue;
            const tile = shadow_view.tile;
            try list.setViewport(.{ .x = @floatFromInt(tile.x), .y = @floatFromInt(tile.y), .width = @floatFromInt(tile.size), .height = @floatFromInt(tile.size) });
            try list.setScissor(.{ .x = @intCast(tile.x), .y = @intCast(tile.y), .width = tile.size, .height = tile.size });
            if (self.copied.items[index]) {
                try self.depth_copy.?.draw(list, self.standing_atlas.?, self.reading);
                self.shadow_copies += 1;
            } else try self.tile_clear.?.draw(list);
        }
        // After the tiles' clears and copies, which bind their own.
        var bind: Binder = .{ .list = list };
        defer self.bindings_skipped += bind.skipped;
        try self.castShadows(list, &bind, views, first_instance, .atlas);
        try list.endPass();
        try device.submit();
        if (self.moments_read) try self.moments.?.draw(gpa, device, atlas, self.atlas_size, views, self.redraw.items, &self.plan.block, device.caps().features.render_target_origin_bottom_left, screenFlip(device));
        self.atlas_fresh = false;
    }

    /// Which atlas a pass of `castShadows` draws into.
    const ShadowPass = enum { atlas, standing };

    /// Whether `shadowed` is drawn by a pass into `into`: into the atlas,
    /// each item of a view drawn again but a standing one its copy brings;
    /// into the standing atlas, each standing item of a view whose standing
    /// casters changed.
    fn drawnInto(self: *const Renderer3D, shadowed: ShadowItem, into: ShadowPass) bool {
        const view = shadowed.view;
        return switch (into) {
            .atlas => self.redraw.items[view] and !(self.copied.items[view] and shadowed.stands),
            .standing => self.restood.items[view] and shadowed.stands,
        };
    }

    /// What casts into the views a pass draws, depth alone, by each
    /// surface's own shader's caster.
    fn castShadows(self: *Renderer3D, list: *rhi.CommandList, bind: *Binder, views: []const shadows3d.View, first_instance: usize, into: ShadowPass) !void {
        const device = self.device;
        const format = self.atlas_format.?;
        const items = self.shadow_items.items;
        var start: usize = 0;
    var current: ?u32 = null;
    while (start < items.len) {
        var end = start + 1;
        while (end < items.len and ShadowItem.joins(items[start], items[end])) end += 1;
        const shadowed = items[start];
        // What this pass does not draw: a view as it was, whole; the
        // standing atlas's movers; the atlas's standing casters where
        // they are copied in.
        if (!self.drawnInto(shadowed, into)) {
            start = end;
            continue;
        }
        if (current != shadowed.view) {
            current = shadowed.view;
            const tile = views[shadowed.view].tile;
            try list.setViewport(.{ .x = @floatFromInt(tile.x), .y = @floatFromInt(tile.y), .width = @floatFromInt(tile.size), .height = @floatFromInt(tile.size) });
            try list.setScissor(.{ .x = @intCast(tile.x), .y = @intCast(tile.y), .width = tile.size, .height = tile.size });
        }
        var first = shadowed.item;
        // Both sides of every surface cast, whichever its material
        // draws: a wall or a roof made of one side stops the light that
        // comes at its back, as a solid one does.
        // A shader whose caster the device refuses casts as the engine's.
        const pipeline = first.compiled.casterPipelineOf(device, format, .disabled, first.solid) catch |err| blk: {
            const plain = self.plainOf(first.compiled.shading);
            if (first.compiled == plain) return err;
            first.params = no_params;
            break :blk try plain.casterPipelineOf(device, format, .disabled, false);
        };
        try bind.setPipeline(pipeline);
        try bind.uniformRange(0, self.shadow_frames.buffer.?, self.frame_offsets.items[shadowed.view], @sizeOf(Frame));
        if (first.solid) try self.bindNumbers(bind, first) else try self.bindMaterial(bind, first);
        try bind.texture(shader3d.shadow_map_slot, self.no_shadow, self.comparing);
        try bind.texture(shader3d.shadow_depth_slot, self.no_shadow, self.reading);
        try self.bindShared(bind);
        try bind.vertexBuffer(0, first.gpu.vertices, 0);
        try bind.vertexBuffer(1, self.instances, @intCast((first_instance + start) * @sizeOf(Instance)));
        try self.bindSkin(bind, first);
        try bind.indexBuffer(first.index_buffer);
        try list.drawIndexed(.{ .index_count = first.index_count, .first_index = first.first_index, .instance_count = @intCast(end - start) });
        self.shadow_draws += 1;
        start = end;
    }
}

    /// A picture a lamp or a decal of the draw shines onto surfaces, and
    /// the tile of the atlas it is in: both the keeper's own.
    const Shone = struct {
        picture: *rhi.Texture,
        tile: *u32,
    };

    /// Every kept lamp's cookie and every kept decal's picture into a tile
    /// of the cookie atlas: the one that holds the picture already, or one
    /// nothing of this draw needs, into which it is drawn.
    fn placePictures(self: *Renderer3D, gpa: Allocator) !void {
        self.shone.clearRetainingCapacity();
        for (self.lamps.items) |*lamp| if (!lamp.cookie.isNone()) try self.shone.append(gpa, .{ .picture = &lamp.cookie, .tile = &lamp.cookie_tile });
        for (self.decals_kept.items) |*decal| if (!decal.picture.isNone()) try self.shone.append(gpa, .{ .picture = &decal.picture, .tile = &decal.tile });
        if (self.shone.items.len == 0) return;
        const device = self.device;
        var fresh = false;
        if (self.cookie_atlas == null) {
            // With its smaller levels where the device makes them: a decal
            // seen from afar reads one, and does not sparkle.
            self.cookie_atlas = try device.createTexture(.{
                .width = cookie_size * cookie_across,
                .height = cookie_size * cookie_across,
                .usage = .{ .sampled = true, .render_target = true },
                .mip_levels = if (self.atlasMips()) 0 else 1,
                .label = "cookie atlas",
            });
            self.cookie_tiles = @splat(.none);
            fresh = true;
        }
        if (self.cookie_copy == null) self.cookie_copy = try .init(gpa, device);

        var used: [cookie_across * cookie_across]bool = @splat(false);
        var drawn: [cookie_across * cookie_across]bool = @splat(false);
        // Those already there first, so a new picture takes a tile nothing keeps.
        for (self.shone.items) |one| {
            for (self.cookie_tiles, 0..) |held, at| if (held == one.picture.*) {
                one.tile.* = @intCast(at);
                used[at] = true;
                break;
            };
        }
        for (self.shone.items) |one| {
            if (one.picture.isNone() or self.cookie_tiles[one.tile.*] == one.picture.*) continue;
            const free = std.mem.findScalar(bool, &used, false) orelse {
                // More pictures than tiles: this lamp shines plain, this
                // decal is left out.
                one.picture.* = .none;
                continue;
            };
            used[free] = true;
            drawn[free] = true;
            self.cookie_tiles[free] = one.picture.*;
            one.tile.* = @intCast(free);
            // Another with the same picture finds it there.
            for (self.shone.items) |other| if (other.picture.* == one.picture.*) {
                other.tile.* = @intCast(free);
            };
        }
        if (std.mem.findScalar(bool, &drawn, true) == null and !fresh) return;

        const copy = &self.cookie_copy.?;
        const list = device.begin();
        // Clear, what no picture covers lays nothing on: a decal reading past
        // its picture's edge.
        try list.beginPass(.{ .color = .{ .target = .{ .texture = self.cookie_atlas.? }, .load = if (fresh) .clear else .load, .clear_color = .{ 1, 1, 1, 0 } } });
        try list.setPipeline(copy.pipeline);
        try list.setVertexBuffer(0, copy.corners, 0);
        for (drawn, 0..) |draw_it, at| {
            if (!draw_it) continue;
            const x: f32 = @floatFromInt((at % cookie_across) * cookie_size);
            const y: f32 = @floatFromInt((at / cookie_across) * cookie_size);
            try list.setViewport(.{ .x = x, .y = y, .width = cookie_size, .height = cookie_size });
            try list.setTexture(0, self.cookie_tiles[at], copy.sampler);
            try list.draw(.{ .vertex_count = 4 });
        }
        try list.endPass();
        if (self.atlasMips()) try list.generateMips(self.cookie_atlas.?);
        try device.submit();
    }

    fn atlasMips(self: *const Renderer3D) bool {
        return self.device.caps().formatSupport(.rgba8_unorm).generate_mips;
    }

    /// What the cookie atlas is read with: smoothly, kept inside it.
    /// A bent item's bones and each vertex's, where its shader reads them.
    fn bindSkin(self: *const Renderer3D, bind: *Binder, item: Item) !void {
        if (item.skin == no_skin or !item.compiled.skin) return;
        try bind.uniformRange(shader3d.skin_slot, self.blocks.buffer.?, self.skin_offsets.items[item.skin], @sizeOf(shader3d.Skin));
        try bind.vertexBuffer(2, item.gpu.skin, 0);
    }

    fn cookieSampler(self: *const Renderer3D) rhi.Sampler {
        return if (self.cookie_copy) |copy| copy.sampler else self.reading;
    }

    /// Which of this draw's materials' numbers `look` is: one made for it,
    /// or the same one another gave.
    fn lookIndex(self: *Renderer3D, gpa: Allocator, look: Look) !u32 {
        const bytes = std.mem.asBytes(&look);
        const found = try self.look_found.getOrPut(gpa, std.hash.Wyhash.hash(0, bytes));
        if (found.found_existing and std.mem.eql(u8, std.mem.asBytes(&self.looks.items[found.value_ptr.*]), bytes)) return found.value_ptr.*;
        const at: u32 = @intCast(self.looks.items.len);
        try self.looks.append(gpa, look);
        if (!found.found_existing) found.value_ptr.* = at;
        return at;
    }

    /// Which of this draw's sets of numbers `compiled`'s own block is given -
    /// the material's, and over them `entity`'s - or `no_params` for a
    /// shader with none.
    fn paramSetOf(self: *Renderer3D, app: *App, compiled: *const shader3d.Compiled, material: MaterialHandle, entity: ecs.Entity) !u32 {
        const gpa = app.gpa;
        const block = compiled.params orelse return no_params;
        const start: u32 = @intCast(self.param_bytes.items.len);
        try self.param_bytes.resize(gpa, start + block.size);
        const bytes = self.param_bytes.items[start..];
        shaders.packLayers(block, &.{ app.materials.params(material), app.shader_params.of(entity) }, bytes);
        const found = try self.param_found.getOrPut(gpa, std.hash.Wyhash.hash(block.size, bytes));
        if (found.found_existing) {
            const set = self.param_sets.items[found.value_ptr.*];
            if (set.len == block.size and std.mem.eql(u8, self.param_bytes.items[set.start..][0..set.len], bytes)) {
                self.param_bytes.shrinkRetainingCapacity(start);
                return found.value_ptr.*;
            }
        }
        const at: u32 = @intCast(self.param_sets.items.len);
        try self.param_sets.append(gpa, .{ .start = start, .len = block.size });
        if (!found.found_existing) found.value_ptr.* = at;
        return at;
    }

    /// The sorted instances into the buffer, grown to hold them, and every
    /// material's and shader's numbers into one, each where the device binds
    /// a block from.
    /// The motion pass's instances: each drawn one's numbers, with its place
    /// last frame where its lamps and its light from everywhere were.
    fn uploadMotion(self: *Renderer3D, gpa: Allocator) !void {
        const device = self.device;
        const items = self.items.items;
        self.motion_staging.clearRetainingCapacity();
        try self.motion_staging.ensureTotalCapacity(gpa, items.len);
        for (items, self.staging.items[0..items.len]) |item, instance| {
            var moved = instance;
            const before = self.gathered_before.items[item.instance];
            moved.lights = .{ before[0], before[1] };
            moved.gi = before[2];
            self.motion_staging.appendAssumeCapacity(moved);
        }
        const count: u32 = @intCast(items.len);
        if (count == 0) return;
        if (self.motion_instances == null or count > self.motion_capacity) {
            var room = @max(self.motion_capacity, initial_capacity);
            while (room < count) room *= 2;
            const grown = try device.createBuffer(.{ .kind = .vertex, .size = room * @sizeOf(Instance), .dynamic = true, .label = "3D motion instances" });
            if (self.motion_instances) |held| device.destroyBuffer(held);
            self.motion_instances = grown;
            self.motion_capacity = room;
        }
        try device.updateBuffer(self.motion_instances.?, 0, std.mem.sliceAsBytes(self.motion_staging.items));
    }

    fn upload(self: *Renderer3D, gpa: Allocator) !void {
        const device = self.device;
        const count: u32 = @intCast(self.staging.items.len);
        if (count > self.capacity) {
            var room = self.capacity;
            while (room < count) room *= 2;
            const grown = try device.createBuffer(.{ .kind = .vertex, .size = room * @sizeOf(Instance), .dynamic = true, .label = "3D instances" });
            device.destroyBuffer(self.instances);
            self.instances = grown;
            self.capacity = room;
        }
        if (count > 0) try device.updateBuffer(self.instances, 0, std.mem.sliceAsBytes(self.staging.items));

        self.blocks.clear();
        self.look_offsets.clearRetainingCapacity();
        self.param_offsets.clearRetainingCapacity();
        for (self.looks.items) |*look| try self.look_offsets.append(gpa, try self.blocks.place(gpa, device, std.mem.asBytes(look)));
        for (self.param_sets.items) |set| try self.param_offsets.append(gpa, try self.blocks.place(gpa, device, self.param_bytes.items[set.start..][0..set.len]));
        self.skin_offsets.clearRetainingCapacity();
        for (self.skins.items) |*skin| try self.skin_offsets.append(gpa, try self.blocks.place(gpa, device, std.mem.asBytes(skin)));
        self.previous_skin_offsets.clearRetainingCapacity();
        if (self.wants_motion) {
            for (self.previous_skins.items) |*skin| try self.previous_skin_offsets.append(gpa, try self.blocks.place(gpa, device, std.mem.asBytes(skin)));
            try self.uploadMotion(gpa);
        }
        try self.blocks.upload(device);
    }
};

/// The first three rows of `m`, each across its four columns: an affine
/// place as a shader's `dot` with a point reads it.
fn rowsOf(m: math.Mat4) [3][4]f32 {
    var out: [3][4]f32 = undefined;
    for (0..3) |row| for (0..4) |col| {
        out[row][col] = m.cols[col].array()[row];
    };
    return out;
}

/// Where the cookie in `tile` is in the cookie atlas, as the shader reads
/// it: across and down from where, and how far for the whole picture - up
/// the atlas, for a device that stores what is drawn bottom row first.
fn cookieRect(tile: u32, bottom_left: bool) [4]f32 {
    const across: f32 = Renderer3D.cookie_across;
    const u = @as(f32, @floatFromInt(tile % Renderer3D.cookie_across)) / across;
    const v = @as(f32, @floatFromInt(tile / Renderer3D.cookie_across)) / across;
    const s = 1 / across;
    return if (bottom_left) .{ u, 1 - v, s, -s } else .{ u, v, s, s };
}

/// The shadow atlas drawn into a picture to look at. Both are drawn into, so
/// on a device that stores what is drawn bottom row first they are turned
/// the same way, and reading the one at the other's place shows the atlas
/// its top at the top on every device.
const AtlasPicture = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,
    texture: rhi.Texture,

    const size = 512;

    const source =
        \\attribute vec2 corner : 0;
        \\varying vec2 at;
        \\texture2d depths : 0;
        \\vertex {
        \\    at = vec2(corner.x * 0.5 + 0.5, 0.5 - corner.y * 0.5);
        \\    position = vec4(corner, 0.0, 1.0);
        \\}
        \\fragment {
        \\    float d = sample_level(depths, at, 0.0).r;
        \\    // Most of a view's depth is near its far end: stretched, so what
        \\    // is drawn shows, and what is empty is black.
        \\    float near = 0.0;
        \\    if (d < 1.0) {
        \\        near = 0.15 + 0.85 * pow(1.0 - d, 0.125);
        \\    }
        \\    target = vec4(vec3(near), 1.0);
        \\}
    ;

    fn init(gpa: Allocator, device: *rhi.Device) !AtlasPicture {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compile(gpa, source, &said.writer) catch |err| {
            log.err("the shadow atlas picture's shader: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "shadow atlas picture",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .textures = &.{"depths"},
            .label = "shadow atlas picture",
        });
        errdefer device.destroyPipeline(pipeline);
        const corners = [6]f32{ -1, -1, 3, -1, -1, 3 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "shadow atlas picture" });
        errdefer device.destroyBuffer(buffer);
        const texture = try device.createTexture(.{ .width = size, .height = size, .usage = .{ .sampled = true, .render_target = true }, .label = "shadow atlas picture" });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer, .texture = texture };
    }

    fn deinit(self: *AtlasPicture, device: *rhi.Device) void {
        device.destroyTexture(self.texture);
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    fn draw(self: *const AtlasPicture, device: *rhi.Device, atlas: rhi.Texture, sampler: rhi.Sampler) !void {
        const list = device.begin();
        try list.beginPass(.{ .color = .{ .target = .{ .texture = self.texture } } });
        try list.setPipeline(self.pipeline);
        try list.setVertexBuffer(0, self.corners, 0);
        try list.setTexture(0, atlas, sampler);
        try list.draw(.{ .vertex_count = 3 });
        try list.endPass();
        try device.submit();
    }
};

/// What clears one tile of the shadow atlas: a quad over the viewport at the
/// far plane, its depth written whatever was there.
const TileClear = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,

    const source =
        \\attribute vec2 corner : 0;
        \\vertex {
        \\    position = vec4(corner * 2.0 - 1.0, 1.0, 1.0);
        \\}
        \\fragment {
        \\}
    ;

    fn init(gpa: Allocator, device: *rhi.Device, depth_format: rhi.Format) !TileClear {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compileWith(gpa, source, &said.writer, .{ .depth_only = true }) catch |err| {
            log.err("the shadow tile shader: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "shadow tile",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .topology = .triangle_strip,
            .depth = .{ .test_enabled = true, .write = true, .compare = .always },
            .color_format = null,
            .depth_format = depth_format,
            .label = "shadow tile",
        });
        errdefer device.destroyPipeline(pipeline);
        const corners = [8]f32{ 0, 0, 1, 0, 0, 1, 1, 1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "shadow tile quad" });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer };
    }

    fn deinit(self: *TileClear, device: *rhi.Device) void {
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    /// The tile the viewport is on cleared.
    fn draw(self: *const TileClear, list: *rhi.CommandList) !void {
        try list.setPipeline(self.pipeline);
        try list.setVertexBuffer(0, self.corners, 0);
        try list.draw(.{ .vertex_count = 4 });
    }
};

/// What copies a tile of the standing atlas into the same tile of the atlas:
/// a quad over the tile whose every pixel gives the depth of the texel under
/// it in the other, read as it is. The two are one size and one format, and
/// a pixel's place is a texel's place in both, so the depth arrives bit for
/// bit, with no coordinate worked out on the way.
const DepthCopy = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,

    const source =
        \\attribute vec2 corner : 0;
        \\texture2d standing : 0;
        \\vertex {
        \\    position = vec4(corner * 2.0 - 1.0, 1.0, 1.0);
        \\}
        \\fragment {
        \\    frag_depth = texel_fetch(standing, ivec2(frag_coord), 0).r;
        \\}
    ;

    fn init(gpa: Allocator, device: *rhi.Device, depth_format: rhi.Format) !DepthCopy {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compileWith(gpa, source, &said.writer, .{ .depth_only = true }) catch |err| {
            log.err("the shadow copy shader: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "shadow copy",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .topology = .triangle_strip,
            .depth = .{ .test_enabled = true, .write = true, .compare = .always },
            .color_format = null,
            .depth_format = depth_format,
            .textures = &.{"standing"},
            .label = "shadow copy",
        });
        errdefer device.destroyPipeline(pipeline);
        const corners = [8]f32{ 0, 0, 1, 0, 0, 1, 1, 1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "shadow copy quad" });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer };
    }

    fn deinit(self: *DepthCopy, device: *rhi.Device) void {
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    /// The tile the viewport is on, as it is in `standing`.
    fn draw(self: *const DepthCopy, list: *rhi.CommandList, standing: rhi.Texture, reading: rhi.Sampler) !void {
        try list.setPipeline(self.pipeline);
        try list.setTexture(0, standing, reading);
        try list.setVertexBuffer(0, self.corners, 0);
        try list.draw(.{ .vertex_count = 4 });
    }
};

/// What draws a picture into a tile of the cookie atlas: a quad over the
/// tile, the picture's top at the top.
const CookieCopy = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,
    sampler: rhi.Sampler,

    const source =
        \\attribute vec2 corner : 0;
        \\varying vec2 uv;
        \\texture2d picture : 0;
        \\vertex {
        \\    uv = vec2(corner.x, 1.0 - corner.y);
        \\    position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
        \\}
        \\fragment {
        \\    target = sample(picture, uv);
        \\}
    ;

    fn init(gpa: Allocator, device: *rhi.Device) !CookieCopy {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compile(gpa, source, &said.writer) catch |err| {
            log.err("the cookie shader: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "cookie",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .topology = .triangle_strip,
            .textures = &.{"picture"},
            .label = "cookie",
        });
        errdefer device.destroyPipeline(pipeline);
        const corners = [8]f32{ 0, 0, 1, 0, 0, 1, 1, 1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "cookie quad" });
        errdefer device.destroyBuffer(buffer);
        // Through the levels: a picture is read into its tile from the level
        // nearest its size, and the atlas from the one a decal wants.
        const sampler = try device.createSampler(.{ .mip_filter = .linear });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer, .sampler = sampler };
    }

    fn deinit(self: *CookieCopy, device: *rhi.Device) void {
        device.destroySampler(self.sampler);
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }
};

/// The material an entity is drawn with where its surfaces do not say:
/// the one that shows its `World2D`, or its `Material3D`.
fn ownMaterial(app: *App, entity: ecs.Entity) MaterialHandle {
    if (app.worlds2d.materialOn(entity)) |shown| return shown;
    return if (app.world.get(entity, Material3D)) |held| held.material else .none;
}

/// Which of a material's colour and glow have their rows from the bottom, as
/// the shader reads it: one for the colour, two for the glow. A `RenderView`'s
/// picture does on a backend that counts them so, and is read turned over,
/// so a mesh shows it the same way up on every backend.
fn picturesTurned(app: *App, look: Material3DData) f32 {
    var turned: f32 = 0;
    if (app.assets.get(look.albedo_texture)) |held| {
        if (held.upside_down) turned += 1;
    }
    if (app.assets.get(look.emission_texture)) |held| {
        if (held.upside_down) turned += 2;
    }
    return turned;
}

/// A material's numbers as the shader reads them.
fn lookOf(look: Material3DData, normal_map: bool) Look {
    const glow = linear(look.emission);
    const energy = look.emission_energy;
    var out: Look = .{
        .albedo_color = linear(look.albedo_color),
        // Its fourth number, the energy the picture is added by: nought
        // where it is multiplied in, or there is none.
        .emission_color = .{ glow[0] * energy, glow[1] * energy, glow[2] * energy, if (look.emission_mode == .add and !look.emission_texture.isNone()) energy else 0 },
        .uv_place = .{ look.uv_scale.x, look.uv_scale.y, look.uv_offset.x, look.uv_offset.y },
        .surface = .{
            0,
            0,
            look.normal_scale,
            if (look.occlusion_texture.isNone()) 0 else std.math.clamp(look.occlusion_strength, 0, 1),
        },
        .feel = .{
            if (look.unshaded) 1 else 0,
            if (look.vertex_color) 1 else 0,
            if (look.transparency == .scissor) look.alpha_scissor_threshold else 0,
            if (normal_map) 1 else 0,
        },
        .facing = .{ if (look.cull == .back) 0 else 1, if (look.transparency == .alpha) 1 else 0, 0, 0 },
        .coat = @splat(0),
    };
    shading.modelOf(look.shading).fill(look, &out);
    return out;
}

/// A lamp, from what a point or spot light says.
fn lampOf(place: math.Vec3, color: Color, energy: f32, range: f32, attenuation: f32, falloff: Falloff) Lamp {
    const c = linear(color);
    const e = @max(energy, 0);
    const by_distance = falloff == .distance;
    return .{
        .place = place,
        .range = @max(range, 0.001),
        .color = .{ c[0] * e, c[1] * e, c[2] * e },
        // A light that falls off with no power of the distance does not
        // fall off; one that fades toward its range by none would not end.
        .attenuation = if (by_distance) @max(attenuation, 0) else @max(attenuation, 0.01),
        .falloff = if (by_distance) 1 else 0,
        .aim = .zero,
        .edge = -2,
        .cone = 1,
        .distance = 0,
    };
}

/// Where a light is, when it is visible.
fn placedLight(app: *App, entity: ecs.Entity) ?Transform3D {
    if (!app.inherited.of(app.gpa, &app.world, entity).visible) return null;
    return app.drawnTransform3D(entity);
}

/// How far a point is from a box, squared: nought inside it.
fn distanceSquared(box: math.Aabb, p: math.Vec3) f32 {
    const dx = @max(box.min.x - p.x, 0, p.x - box.max.x);
    const dy = @max(box.min.y - p.y, 0, p.y - box.max.y);
    const dz = @max(box.min.z - p.z, 0, p.z - box.max.z);
    return dx * dx + dy * dy + dz * dz;
}

/// What a surface is drawn with: the `Material3D` beside its mesh's
/// instance, the instance's override, the surface's own, or plain.
fn materialOf(app: *App, handle: MaterialHandle) Material3DData {
    if (!handle.isNone()) if (app.materials.get(handle)) |held| return held.*;
    return .{};
}

/// Whether lamp `a` lights more of the picture than `b`: nearer the camera
/// for how far it reaches. Its shadow gets the larger tile.
fn lightsMore(_: void, a: shadows3d.Lamp, b: shadows3d.Lamp) bool {
    return a.range / @max(a.distance, 0.001) > b.range / @max(b.distance, 0.001);
}

/// The first of the marks this draw puts on the card's clock, if this
/// frame's draws are timed and there is room for one more.
fn gpuBase(self: *Renderer3D) ?Gpu {
    if (!self.gpu_timed or self.gpu_views >= Totals.timed_views) return null;
    defer self.gpu_views += 1;
    return .{ .device = self.device, .next = self.gpu_views * (Totals.parts + 1) };
}

/// Where a part clock marks the card's clock: the device, and the mark the
/// next lap writes.
const Gpu = struct {
    device: *rhi.Device,
    next: u32,

    /// Between submits, as a list of its own: whatever the device does
    /// before it is in the part before.
    fn mark(self: *Gpu) void {
        const list = self.device.begin();
        list.timestamp(self.next) catch return;
        self.device.submit() catch {};
        self.next += 1;
    }
};

/// A clock for a draw's parts: each `lap` is how long since the one before.
/// With no clock to read, every lap is nought. With `gpu`, each start and
/// lap also marks the card's clock, for `Totals.gpuParts`.
const PartClock = struct {
    io: ?std.Io,
    last: ?std.Io.Timestamp,
    gpu: ?Gpu,

    fn start(io: ?std.Io, gpu: ?Gpu) PartClock {
        var clock: PartClock = .{ .io = io, .last = if (io) |held| std.Io.Timestamp.now(held, .awake) else null, .gpu = gpu };
        if (clock.gpu) |*marks| marks.mark();
        return clock;
    }

    fn lap(self: *PartClock) u64 {
        if (self.gpu) |*marks| marks.mark();
        const io = self.io orelse return 0;
        const now = std.Io.Timestamp.now(io, .awake);
        defer self.last = now;
        const ns = self.last.?.durationTo(now).nanoseconds;
        return if (ns > 0) @intCast(ns) else 0;
    }
};

/// The `Sky3D` a draw that sees `worlds` through `view` is under: the
/// first visible one in its world - or, for the main world and a skybox's,
/// in either of the two, as the one sky over both.
fn skyFor(app: *App, worlds: worlds3d.Filter, view: View3D) ?Sky3D {
    const main_or_skybox = view.world.isNone() or app.world.getConst(view.world, SkyBox3D) != null;
    var fallback: ?Sky3D = null;
    var it = ecs.Query(.{Sky3D}).over(&app.world) catch return null;
    while (it.next()) |chunk| {
        for (chunk.slice(Sky3D), chunk.entities) |held, entity| {
            if (!app.inherited.of(app.gpa, &app.world, entity).visible) continue;
            if (worlds.admits(app, entity)) return held;
            if (!main_or_skybox or fallback != null) continue;
            const world = worlds3d.worldOf(app, entity);
            if (world.isNone() or app.world.getConst(world, SkyBox3D) != null) fallback = held;
        }
    }
    return fallback;
}

/// The first visible `Environment`, if there is one.
pub fn environmentOf(app: *App) ?Environment {
    return environmentIn(app, .of(app, .{}));
}

/// The first visible `Environment` in the world `worlds` sees.
pub fn environmentIn(app: *App, worlds: worlds3d.Filter) ?Environment {
    var it = ecs.Query(.{Environment}).over(&app.world) catch return null;
    while (it.next()) |chunk| {
        for (chunk.slice(Environment), chunk.entities) |held, entity| {
            if (!app.inherited.of(app.gpa, &app.world, entity).visible) continue;
            if (!worlds.admits(app, entity)) continue;
            return held;
        }
    }
    return null;
}

/// Clear a target and draw nothing: a device with no depth.
fn clearOnly(device: *rhi.Device, into: rhi.RenderTarget, color: Color) !void {
    const list = device.begin();
    try list.beginPass(.{ .color = .{ .target = into, .clear_color = color.array() } });
    try list.endPass();
    try device.submit();
}

test "a mesh is lit by the nearest lamps that reach it, nearest first, and no more than it can hold" {
    var renderer: Renderer3D = undefined;
    renderer.lamps = .empty;
    defer renderer.lamps.deinit(testing.allocator);
    const box: math.Aabb = .{ .min = .init(-1, -1, -1), .max = .init(1, 1, 1) };
    for (0..12) |i| {
        var lamp = lampOf(.init(@floatFromInt(2 + i), 0, 0), .white, 1, 20, 1, .range);
        if (i == 3) lamp.range = 0.5; // too short to reach
        try renderer.lamps.append(testing.allocator, lamp);
    }
    const chosen = renderer.lampsFor(box);
    try testing.expectEqual([4]f32{ 0, 1, 2, 4 }, chosen[0]);
    try testing.expectEqual([4]f32{ 5, 6, 7, 8 }, chosen[1]);
    const far: math.Aabb = .{ .min = .init(100, 0, 0), .max = .init(101, 1, 1) };
    try testing.expectEqual([4]f32{ -1, -1, -1, -1 }, renderer.lampsFor(far)[0]);
    try testing.expectEqual(@as(f32, 0), distanceSquared(box, .zero));
    try testing.expectEqual(@as(f32, 4), distanceSquared(box, .init(3, 0, 0)));
}

test "a picture with its rows from the bottom is read turned over by a material, and only that one" {
    const app = try @import("../test_helpers.zig").quarterSecondApp();
    defer app.destroy();
    const turned = try app.assets.addRenderTexture(2, 2, .linear, .{ 0, 0, 0, 0 }, true, "from the bottom");
    const upright = try app.assets.addRenderTexture(2, 2, .linear, .{ 0, 0, 0, 0 }, false, "from the top");
    try testing.expectEqual(@as(f32, 0), picturesTurned(app, .{}));
    try testing.expectEqual(@as(f32, 0), picturesTurned(app, .{ .albedo_texture = upright, .emission_texture = upright }));
    try testing.expectEqual(@as(f32, 1), picturesTurned(app, .{ .albedo_texture = turned, .emission_texture = upright }));
    try testing.expectEqual(@as(f32, 2), picturesTurned(app, .{ .emission_texture = turned }));
    try testing.expectEqual(@as(f32, 3), picturesTurned(app, .{ .albedo_texture = turned, .emission_texture = turned }));
}

test "a material's numbers are linear, as light adds up" {
    const look = lookOf(.{ .albedo_color = .{ .r = 0.5, .g = 1, .b = 0, .a = 0.5 }, .emission = .white, .emission_energy = 2, .cull = .disabled }, false);
    try testing.expectApproxEqAbs(@as(f32, 0.214041), look.albedo_color[0], 0.00001);
    try testing.expectEqual(@as(f32, 0.5), look.albedo_color[3]);
    try testing.expectEqual(@as(f32, 2), look.emission_color[0]);
    try testing.expectEqual(@as(f32, 1), look.facing[0]);
    // No occlusion picture, so none of it is read.
    try testing.expectEqual(@as(f32, 0), look.surface[3]);
    // The emission picture multiplied in: no energy to add it by. Added,
    // only where there is a picture.
    try testing.expectEqual(@as(f32, 0), look.emission_color[3]);
    try testing.expectEqual(@as(f32, 0), lookOf(.{ .emission_mode = .add, .emission_energy = 3 }, false).emission_color[3]);
    try testing.expectEqual(@as(f32, 3), lookOf(.{ .emission_mode = .add, .emission_energy = 3, .emission_texture = .{ .index = 1, .generation = 1 } }, false).emission_color[3]);
}

test "a lamp fades smoothly to nothing with its distance from the camera" {
    const fade: DistanceFade = .{ .enabled = true, .begin = 10, .length = 5 };
    try testing.expectEqual(@as(f32, 1), fade.amount(5));
    try testing.expectEqual(@as(f32, 1), fade.amount(10));
    try testing.expectApproxEqAbs(@as(f32, 0.5), fade.amount(12.5), 0.0001);
    try testing.expectEqual(@as(f32, 0), fade.amount(15));
    try testing.expectEqual(@as(f32, 1), (DistanceFade{ .enabled = false, .begin = 0, .length = 0 }).amount(100));
}

test "a caster's level in a view of the atlas is the coarsest that view's texels allow at its nearest to the light, and never finer than the camera's" {
    // A sun's view twenty metres across on a tile of 1024: 51.2 texels a
    // metre wherever it is.
    const sun: shadows3d.View = .{
        .render = math.proj.orthographic(.{ .left = -10, .right = 10, .bottom = -10, .top = 10, .near = -50, .far = 50, .clip = .gl }),
        .tile = .{ .x = 0, .y = 0, .size = 1024 },
        .frustum = undefined,
    };
    try testing.expectApproxEqAbs(@as(f32, 51.2), texelsPerMetre(sun, .init(3, 2, 0)), 1e-3);
    // A lamp's, a right angle wide on 512: 256 over the distance.
    const lamp: shadows3d.View = .{
        .render = math.proj.perspective(.{ .fov_y = std.math.pi / 2.0, .aspect = 1, .near = 0.1, .far = 50, .clip = .gl }),
        .tile = .{ .x = 0, .y = 0, .size = 512 },
        .frustum = undefined,
        .reach = .{ .center = .zero, .radius = 50 },
    };
    try testing.expectApproxEqAbs(@as(f32, 64), texelsPerMetre(lamp, .init(0, 0, -4)), 1e-3);

    var levels = [_]mesh.Lod{
        .{ .indices = &.{}, .surfaces = @constCast(&[_]mesh.Surface{.{ .first_index = 0, .index_count = 300 }}), .distance = 0.005 },
        .{ .indices = &.{}, .surfaces = @constCast(&[_]mesh.Surface{.{ .first_index = 0, .index_count = 90 }}), .distance = 0.015 },
        .{ .indices = &.{}, .surfaces = @constCast(&[_]mesh.Surface{.{ .first_index = 0, .index_count = 0 }}), .distance = 0.1 },
    };
    var item: Item = undefined;
    item.gpu = .{ .vertices = .none, .indices = .fromInt(1 << 32 | 1), .index_count = 900 };
    for (&item.gpu.lods, 0..) |*buffer, at| buffer.* = .fromInt(1 << 32 | (at + 2));
    item.index_buffer = item.gpu.indices;
    item.first_index = 0;
    item.index_count = 900;
    var caster: Caster = .{ .item = item, .bounds = .{ .min = .init(-1, -1, -1), .max = .init(1, 1, 1) }, .lods = &levels, .surface = 0, .scale = 1, .threshold = 1 };
    // 51.2 texels a metre: off by no more than one texel is the second
    // level, 0.015 of a metre off.
    const drawn = Renderer3D.levelFor(caster, sun).?;
    try testing.expectEqual(item.gpu.lods[1], drawn.index_buffer);
    try testing.expectEqual(@as(u32, 90), drawn.index_count);
    // The camera draws it coarser already: as the camera does.
    caster.level = 1;
    try testing.expectEqual(item.index_buffer, Renderer3D.levelFor(caster, sun).?.index_buffer);
    // Far enough on a lamp's tile, the coarsest - which has nothing of
    // this surface, so it casts nothing.
    caster.level = null;
    caster.bounds = .{ .min = .init(-1, -1, -40), .max = .init(1, 1, -38) };
    try testing.expectEqual(@as(?Item, null), Renderer3D.levelFor(caster, lamp));
}
