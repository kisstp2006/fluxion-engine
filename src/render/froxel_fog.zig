// SPDX-License-Identifier: MIT OR Apache-2.0

//! Fog in froxels (Wronski 2014, Hillaire 2015): the fog volumes worked out
//! in a grid fitted to the camera's view - a cell for every eight by eight
//! pixels, `slices` deep, the slices thinner near the camera - once a
//! frame, and every surface fogged by one reading of it.
//!
//! - **Light.** Each cell, a slice at a time: how thick the volumes are
//!   there (`fog_volumes.density_part`), the colour they give off, and -
//!   where they scatter - the suns' light and every lamp's that reaches it
//!   past their shadows, more of it looking toward the light, as dust
//!   throws it on. A light with `volumetric` is thrown back by the air
//!   itself, with no volume: thin dust that hides nothing, so its beam shows
//!   in an empty room and the grid is worked out for it alone. Each frame a cell is worked out at a different depth
//!   inside it, and mixed with what it was last frame, taken back through
//!   last frame's view: a few frames gathered, its shadows' and its noise's
//!   steps smoothed away.
//! - **Integration.** Each cell, front to back: the light given off on the
//!   way to its far side, and how much of what is behind still shows. The
//!   column is carried from one slice to the next in full floats, each slice
//!   taking on its own cell, where the device draws into them; otherwise
//!   each slice sums its column again from the front.
//! - **As bright as it likes.** Next to a lamp whose light falls with the
//!   distance the light is spiked, and a half float holds nothing past
//!   65504: what goes over it is infinite, an infinity through a tone curve
//!   is no number at all, and no number is drawn black, a dark core in the
//!   whitest place. So a lamp's spike is taken as far as a cell is wide, and
//!   a cell's light stops at what the grid can hold.
//! - **Applied.** A surface reads the grid where it is: `shader_part`, in
//!   the surfaces' shader, in place of walking the volumes per pixel.
//!
//! Each view keeps a grid of its own - its light this frame and last, and
//! the integrated grid - among what it gathers over frames
//! (`Smoothing.histories`), so a tool's views and a picture in picture each
//! gather theirs. A device that makes no volume of half floats drawn into
//! and filtered walks the volumes per pixel as before: `supported`. So does
//! an orthographic camera.

const std = @import("std");
const Allocator = std.mem.Allocator;

const math = @import("fluxion_math");
const rhi = @import("fluxion_rhi");
const shader = @import("fluxion_shader");

const shader3d = @import("shader3d.zig");
const fog_volumes = @import("fog_volumes.zig");
const smooth = @import("fluxion_smooth");
const smooth_rhi = @import("fluxion_smooth_rhi");
const UniformBlocks = @import("uniform_blocks.zig").UniformBlocks;

const log = std.log.scoped(.fluxion_engine);

/// The grid's slices, and pixels a cell across.
pub const slices = 64;
pub const cell_pixels = 8;
/// Where the grid begins and ends along the camera's view, in metres; a
/// surface nearer than `near` is not fogged by it.
pub const near = 0.4;
pub const far = 96.0;
/// How much of a cell is this frame's, once it has a last.
pub const blend = 0.08;
/// Where the surfaces' shader reads the grid.
pub const slot = 15;
/// Which of a view's kept pictures are the grid's: its light, this frame's
/// and last's, and the integrated grid.
pub const light_history = 1;
pub const integrated_history = 2;

pub const format: rhi.Format = .rgba16_float;

/// How much light a metre of air throws back, for a light's `volumetric`.
pub fn airOf(volumetric: f32) f32 {
    return @max(volumetric, 0) * air_per_volumetric;
}

const air_per_volumetric = 0.02;

/// Whether `device` keeps the grid: volumes of half floats drawn into and
/// read filtered.
pub fn supported(device: *rhi.Device) bool {
    const support = device.caps().formatSupport(format);
    return support.dimensions.contains(.d3) and support.render_target and support.sampled and support.filterable;
}

/// What the surfaces' shader adds to read the grid: the texture, and what
/// fogs a colour seen at a point. Wants the `Frame` block's `FOG_GRID`,
/// `VIEW_PROJECTION` and `SCREEN`.
pub const shader_part =
    \\// The fog in froxels, integrated: what the light gives off on the way to
    \\// each cell's far side in `rgb`, how much of what is behind shows in `a`.
    \\texture3d FROXEL_FOG : 15;
    \\
    \\// A colour seen at `p`, behind the fog on the way to it, read from the
    \\// grid: nothing nearer than its first slice, and none of it for a point
    \\// right at its start. Each cell is what its whole holds, worked out at
    \\// a different place in it each frame and gathered: read between them,
    \\// a smooth fall, with no steps.
    \\vec3 froxelFog(vec3 color, vec3 p) {
    \\    vec4 c = VIEW_PROJECTION * vec4(p, 1.0);
    \\    float d = max(c.w, 0.0001);
    \\    vec2 ndc = c.xy / d;
    \\    float count = FOG_GRID.w;
    \\    float w = log(max(d / FOG_GRID.y, 0.000001)) / FOG_GRID.z;
    \\    vec3 at = vec3(ndc.x * 0.5 + 0.5, ndc.y * 0.5 * SCREEN.z + 0.5, w - 0.5 / count);
    \\    at.z = clamp(at.z, 0.5 / count, 1.0 - 0.5 / count);
    \\    vec4 fog = mix(vec4(0.0, 0.0, 0.0, 1.0), sample_level(FROXEL_FOG, at, 0.0), clamp(w * count, 0.0, 1.0));
    \\    return color * fog.a + fog.rgb;
    \\}
    \\
;

/// What each slice's pass is told.
const Block = extern struct {
    /// The grid's cells across, down and deep, and the slice drawn.
    grid: [4]f32,
    /// Where it begins along the view, where it ends, the log of the one
    /// over the other, and how far into its slice a cell is worked out this
    /// frame.
    depths: [4]f32,
    /// As far as the picture's right and top edges are from the middle, a
    /// unit along the view; how a picture drawn into is read; how much of a
    /// cell is this frame's.
    right: [4]f32,
    up: [4]f32,
    /// How many lamps there are, whether last frame's grid holds, and how
    /// far across and down its cell this frame works each cell out at.
    lamps: [4]f32,
};

const block_part =
    \\uniform Froxel : 1 {
    \\    vec4 GRID;
    \\    vec4 DEPTHS;
    \\    vec4 RIGHT;
    \\    vec4 UP;
    \\    vec4 LAMPS;
    \\}
    \\
;

const vertex_part =
    \\attribute vec2 CORNER : 0;
    \\varying vec2 UV;
    \\
    \\vertex {
    \\    vec2 ndc = CORNER * 2.0 - vec2(1.0);
    \\    UV = vec2(CORNER.x, ndc.y * 0.5 * RIGHT.w + 0.5);
    \\    position = vec4(ndc, 0.0, 1.0);
    \\}
    \\
    \\// Which way through the cell at `uv`, a unit along the view.
    \\vec3 froxelWay(vec2 uv) {
    \\    vec2 ndc = vec2(uv.x * 2.0 - 1.0, (uv.y - 0.5) * 2.0 * RIGHT.w);
    \\    return CAMERA_FORWARD.xyz + RIGHT.xyz * ndc.x + UP.xyz * ndc.y;
    \\}
    \\
;

/// The light pass: a cell's fog and the light it gives off, mixed with last
/// frame's.
const light_source = shader3d.frame_block ++ block_part ++ shader3d.lights_block ++
    \\uniform Shadows : 4 {
    \\
++ shader3d.shadows_fields ++
    \\}
    \\
    \\texture3d HISTORY : 0;
    \\texture2d_shadow SHADOW_MAP : 5;
    \\texture2d SHADOW_DEPTH : 6;
    \\texture2d COOKIE_ATLAS : 7;
    \\
++ shader3d.color_part ++ shader3d.spiral_part ++ shader3d.lamp_part ++ fog_volumes.density_part ++ fog_volumes.sunlit_part ++ vertex_part ++ fog_volumes.lamp_shadow_part ++
    \\fragment {
    \\    float w = (GRID.w + DEPTHS.w) / GRID.z;
    \\    float d = DEPTHS.x * exp(w * DEPTHS.z);
    \\    // Somewhere else in the cell each frame, across as well as deep.
    \\    vec3 way = froxelWay(UV + LAMPS.zw / GRID.xy);
    \\    vec3 at = CAMERA_POSITION.xyz + way * d;
    \\    vec4 medium = fogAt(at);
    \\    vec3 given = medium.rgb;
    \\    vec3 scatter = vec3(0.0);
    \\    if (medium.a > 0.0) {
    \\        scatter = fogScatterAt(at);
    \\    }
    \\    vec3 look = normalize(way);
    \\    // A cell's depth: how wide a shadow is read over.
    \\    float reach = d * DEPTHS.z / GRID.z;
    \\    // A cell's width: how far a lamp's spike is taken.
    \\    float wide = max(reach, length(RIGHT.xyz) * 2.0 / GRID.x * d);
    \\    [[dont_unroll]] for (int s = 0; s < 4; s = s + 1) {
    \\        vec3 c = SUN_COLORS[s].rgb;
    \\        // What throws it back: the volumes here, and the air, for this one.
    \\        vec3 takes = scatter + vec3(SUN_DIRECTIONS[s].w);
    \\        if (c.r + c.g + c.b > 0.0 && takes.r + takes.g + takes.b > 0.0) {
    \\            float facing = dot(look, SUN_DIRECTIONS[s].xyz);
    \\            float phase = 0.8775 / pow(1.1225 - 0.7 * facing, 1.5);
    \\            given = given + c * takes * (phase * fogSunShadow(s, at, reach));
    \\        }
    \\    }
    \\    [[dont_unroll]] for (int i = 0; i < 64; i = i + 1) {
    \\        if (float(i) < LAMPS.x) {
    \\            vec3 takes = scatter + vec3(LIGHT_AIR[i].x);
    \\            if (takes.r + takes.g + takes.b > 0.0) {
    \\                vec4 arriving = lampArriving(i, at);
    \\                if (arriving.r + arriving.g + arriving.b > 0.0) {
    \\                    vec3 l = (LIGHT_PLACES[i].xyz - at) / max(arriving.w, 0.0001);
    \\                    vec3 from = LIGHT_AIR[i].z > 0.0 ? rectWay(i, at, look) : l;
    \\                    float phase = 0.8775 / pow(1.1225 - 0.7 * dot(look, from), 1.5);
    \\                    vec3 light = arriving.rgb;
    \\                    // Falling with the distance, a cell holds what its
    \\                    // whole width gets, not the spike in the middle of it.
    \\                    if (LIGHT_CONES[i].y > 0.5) {
    \\                        float near = arriving.w * arriving.w;
    \\                        light = light * pow(near / max(near + wide * wide, 0.000001), LIGHT_COLORS[i].w * 0.5);
    \\                    }
    \\                    given = given + light * takes * (phase * fogLampShadow(i, at, l, reach, fract(LAMPS.z * 7.0 + LAMPS.w * 13.0)));
    \\                }
    \\            }
    \\        }
    \\    }
    \\    vec4 now = vec4(min(given, vec3(8192.0)), medium.a);
    \\    // Last frame's, where this cell's middle was then - not where it was
    \\    // worked out this frame: what the cell holds is the whole of it, and
    \\    // taken back from its middle a still cell reads itself.
    \\    if (LAMPS.y > 0.5) {
    \\        vec3 middle = CAMERA_POSITION.xyz + froxelWay(UV) * (DEPTHS.x * exp((GRID.w + 0.5) / GRID.z * DEPTHS.z));
    \\        vec4 then = PREVIOUS_VIEW_PROJECTION * vec4(middle, 1.0);
    \\        if (then.w > 0.0001) {
    \\            vec2 ndc = then.xy / then.w;
    \\            vec3 back = vec3(ndc.x * 0.5 + 0.5, ndc.y * 0.5 * RIGHT.w + 0.5, log(max(then.w / DEPTHS.x, 0.000001)) / DEPTHS.z);
    \\            if (back.x > 0.0 && back.y > 0.0 && back.z > 0.0 && back.x < 1.0 && back.y < 1.0 && back.z < 1.0) {
    \\                now = mix(sample_level(HISTORY, back, 0.0), now, UP.w);
    \\            }
    \\        }
    \\    }
    \\    // What the grid cannot hold stops here, and no number is nothing: it
    \\    // would stay in what is gathered and spread.
    \\    if (!(now.r + now.g + now.b + now.a < 1000000.0)) {
    \\        now = vec4(0.0);
    \\    }
    \\    target = max(now, vec4(0.0));
    \\}
;

/// The integration: front to back through a column of cells, as far as
/// this slice's far side.
const integrate_source = shader3d.frame_block ++ block_part ++
    \\texture3d LIGHT : 0;
    \\
++ vertex_part ++
    \\fragment {
    \\    float length_a_view = length(froxelWay(UV));
    \\    vec3 given = vec3(0.0);
    \\    float through = 1.0;
    \\    float before = DEPTHS.x;
    \\    [[dont_unroll]] for (int i = 0; i < 128; i = i + 1) {
    \\        if (float(i) <= GRID.w) {
    \\            float after = DEPTHS.x * exp(float(i + 1) / GRID.z * DEPTHS.z);
    \\            float span = (after - before) * length_a_view;
    \\            vec4 cell = sample_level(LIGHT, vec3(UV, (float(i) + 0.5) / GRID.z), 0.0);
    \\            float kept = exp(-cell.a * span);
    \\            // With nothing to hide what is behind, as the air: all the
    \\            // cell's way across is what it gives off.
    \\            if (cell.a > 0.00001) {
    \\                given = given + cell.rgb / cell.a * (through * (1.0 - kept));
    \\            } else {
    \\                given = given + cell.rgb * (through * span);
    \\            }
    \\            through = through * kept;
    \\            before = after;
    \\        }
    \\    }
    \\    target = vec4(min(given, vec3(30000.0)), through);
    \\}
;

/// The integration a slice at a time: the column as far as the last slice's
/// far side, in full floats, and this slice's cell taken on - what
/// `integrate_source` works out again from the front for each slice, the
/// same sums in the same order.
const carry_source = shader3d.frame_block ++ block_part ++
    \\texture3d LIGHT : 0;
    \\texture2d CARRIED : 1;
    \\
++ vertex_part ++
    \\fragment {
    \\    float length_a_view = length(froxelWay(UV));
    \\    vec4 so_far = GRID.w > 0.5 ? sample_level(CARRIED, UV, 0.0) : vec4(0.0, 0.0, 0.0, 1.0);
    \\    vec3 given = so_far.rgb;
    \\    float through = so_far.a;
    \\    float before = DEPTHS.x * exp(GRID.w / GRID.z * DEPTHS.z);
    \\    float after = DEPTHS.x * exp((GRID.w + 1.0) / GRID.z * DEPTHS.z);
    \\    float span = (after - before) * length_a_view;
    \\    vec4 cell = sample_level(LIGHT, vec3(UV, (GRID.w + 0.5) / GRID.z), 0.0);
    \\    float kept = exp(-cell.a * span);
    \\    if (cell.a > 0.00001) {
    \\        given = given + cell.rgb / cell.a * (through * (1.0 - kept));
    \\    } else {
    \\        given = given + cell.rgb * (through * span);
    \\    }
    \\    through = through * kept;
    \\    target = vec4(given, through);
    \\}
;

/// A slice of the integrated grid from the column carried as far as its far
/// side: what `integrate_source` gives it.
const settle_source = shader3d.frame_block ++ block_part ++
    \\texture2d CARRIED : 0;
    \\
++ vertex_part ++
    \\fragment {
    \\    vec4 so_far = sample_level(CARRIED, UV, 0.0);
    \\    target = vec4(min(so_far.rgb, vec3(30000.0)), so_far.a);
    \\}
;

/// What the column is carried in from one slice to the next: full floats,
/// so each slice's sum is the one worked out from the front.
const carried_format: rhi.Format = .rgba32_float;

/// The fog over what is behind everything - the sky, a skybox, the colour
/// cleared to - where no surface is: drawn at the far plane, tested against
/// the frame's depth, what is there times how much of it shows, plus the
/// light given off on the way: the grid's last slice.
const backdrop_source = block_part ++
    \\attribute vec2 CORNER : 0;
    \\varying vec2 UV;
    \\texture3d FROXEL_FOG : 0;
    \\
    \\vertex {
    \\    vec2 ndc = CORNER * 2.0 - vec2(1.0);
    \\    UV = vec2(CORNER.x, ndc.y * 0.5 * RIGHT.w + 0.5);
    \\    position = vec4(ndc, 1.0, 1.0);
    \\}
    \\
    \\fragment {
    \\    target = sample_level(FROXEL_FOG, vec3(UV, 1.0 - 0.5 / GRID.z), 0.0);
    \\}
;

/// What is drawn over is kept times the fog's alpha, and its colour added:
/// the alpha drawn into left as it was.
const over_behind: rhi.BlendState = .{ .enabled = true, .src_rgb = .one, .dst_rgb = .src_alpha, .src_alpha = .zero, .dst_alpha = .one };

/// A pass's shader and pipeline.
const Stage = struct {
    gpu: rhi.Shader = .none,
    pipeline: rhi.Pipeline = .none,

    fn deinit(self: *Stage, device: *rhi.Device) void {
        if (!self.pipeline.isNone()) device.destroyPipeline(self.pipeline);
        if (!self.gpu.isNone()) device.destroyShader(self.gpu);
        self.* = .{};
    }
};

/// What a frame's grid is drawn from: the renderer's blocks and pictures.
pub const Sources = struct {
    frame: rhi.Buffer,
    lights: rhi.Buffer,
    shadows: rhi.Buffer,
    fog: rhi.Buffer,
    shadow_map: rhi.Texture,
    comparing: rhi.Sampler,
    /// What reads it as it is, not by comparing.
    reading: rhi.Sampler,
    cookies: rhi.Texture,
    cookie_sampler: rhi.Sampler,
    lamps: u32,
};

/// The camera a frame's grid is fitted to.
pub const Camera = struct {
    /// As far as the picture's right and top edges are from the middle, a
    /// unit along the view.
    right: math.Vec3,
    up: math.Vec3,
    /// How a picture drawn into is read: `material.screenFlip`.
    flip: f32,
    /// The frame's number, and whether last frame's grid holds for it.
    frame: u64,
    gathered: bool,
};

pub const FroxelFog = struct {
    light_stage: Stage = .{},
    integrate_stage: Stage = .{},
    /// The integration a slice at a time, where the device draws into full
    /// floats: the column carried on, and each slice settled from it.
    carry_stage: Stage = .{},
    settle_stage: Stage = .{},
    /// What the column is carried in, one written while the other is read,
    /// and how many cells across and down they are.
    carried: [2]rhi.Texture = @splat(.none),
    carried_cells: [2]u32 = @splat(0),
    corners: rhi.Buffer,
    sampler: rhi.Sampler,
    /// What reads a carried column, a cell as it is.
    nearest: rhi.Sampler,
    blocks: UniformBlocks = .{ .label = "froxel fog" },
    /// A volume of one cell with no fog in it: what the surfaces read where
    /// there is no grid.
    none: rhi.Texture,
    /// The fog over what is behind: its shader, and its pipelines by how
    /// many samples a pixel the frame is drawn with - made the first time
    /// each is drawn into - and this frame's block it reads.
    backdrop: ?shader.Module = null,
    backdrop_gpu: rhi.Shader = .none,
    backdrop_pipelines: [4]rhi.Pipeline = @splat(.none),
    backdrop_at: u32 = 0,

    pub fn init(gpa: Allocator, device: *rhi.Device) !FroxelFog {
        const corners = [8]f32{ 0, 0, 1, 0, 0, 1, 1, 1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "froxel fog quad" });
        errdefer device.destroyBuffer(buffer);
        const sampler = try device.createSampler(.{ .min_filter = .linear, .mag_filter = .linear, .wrap_u = .clamp_to_edge, .wrap_v = .clamp_to_edge, .wrap_w = .clamp_to_edge });
        errdefer device.destroySampler(sampler);
        const nearest = try device.createSampler(.{ .min_filter = .nearest, .mag_filter = .nearest, .wrap_u = .clamp_to_edge, .wrap_v = .clamp_to_edge });
        errdefer device.destroySampler(nearest);
        // Half floats: nothing given off, all of what is behind showing.
        const clear = [4]u16{ 0, 0, 0, 0x3C00 };
        const none = try device.createTexture(.{ .dimension = .d3, .width = 1, .height = 1, .depth_or_layers = 1, .format = format, .data = std.mem.asBytes(&clear), .label = "no froxel fog" });
        errdefer device.destroyTexture(none);
        var self: FroxelFog = .{ .corners = buffer, .sampler = sampler, .nearest = nearest, .none = none };
        errdefer self.deinit(gpa, device);
        try compile(gpa, device, &self.light_stage, light_source, format, "froxel fog, light");
        try compile(gpa, device, &self.integrate_stage, integrate_source, format, "froxel fog, integrated");
        const carrying = device.caps().formatSupport(carried_format);
        if (carrying.render_target and carrying.sampled) {
            try compile(gpa, device, &self.carry_stage, carry_source, carried_format, "froxel fog, carried");
            try compile(gpa, device, &self.settle_stage, settle_source, format, "froxel fog, settled");
        }
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        self.backdrop = shader.compile(gpa, backdrop_source, &said.writer) catch |err| {
            log.err("froxel fog, behind: {s}", .{said.written()});
            return err;
        };
        const held = &self.backdrop.?;
        self.backdrop_gpu = try device.createShader(.{
            .glsl = .{ .vertex = held.glsl.vertex, .fragment = held.glsl.fragment },
            .glsl_es = .{ .vertex = held.glsl_es.vertex, .fragment = held.glsl_es.fragment },
            .hlsl = .{ .vertex = held.hlsl.vertex, .fragment = held.hlsl.fragment },
            .spirv = .{ .vertex = held.spirv.vertex, .fragment = held.spirv.fragment },
            .label = "froxel fog, behind",
        });
        return self;
    }

    pub fn deinit(self: *FroxelFog, gpa: Allocator, device: *rhi.Device) void {
        for (self.backdrop_pipelines) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
        if (!self.backdrop_gpu.isNone()) device.destroyShader(self.backdrop_gpu);
        if (self.backdrop) |*held| held.deinit();
        self.light_stage.deinit(device);
        self.integrate_stage.deinit(device);
        self.carry_stage.deinit(device);
        self.settle_stage.deinit(device);
        for (self.carried) |texture| if (!texture.isNone()) device.destroyTexture(texture);
        self.blocks.deinit(gpa, device);
        device.destroyTexture(self.none);
        device.destroySampler(self.nearest);
        device.destroySampler(self.sampler);
        device.destroyBuffer(self.corners);
    }

    /// The cells across and down for a picture `width` by `height`.
    pub fn cellsFor(width: u32, height: u32) [2]u32 {
        return .{ @max(1, (width + cell_pixels - 1) / cell_pixels), @max(1, (height + cell_pixels - 1) / cell_pixels) };
    }

    /// The grid of view `view` - kept in `histories` - drawn for a picture
    /// `width` by `height` seen through `camera`: what the surfaces then
    /// read, the integrated grid. Last frame's light is taken up only where
    /// the view kept it, at this size.
    pub fn draw(self: *FroxelFog, gpa: Allocator, device: *rhi.Device, histories: *smooth_rhi.Histories, view: u64, width: u32, height: u32, camera: Camera, sources: Sources) !rhi.Texture {
        const cells = cellsFor(width, height);
        const light = try histories.volumes(gpa, device, .{ .view = view, .slot = light_history }, cells[0], cells[1], slices, format);
        const integrated = (try histories.volumes(gpa, device, .{ .view = view, .slot = integrated_history }, cells[0], cells[1], slices, format)).next;
        const gathered = camera.gathered and !light.fresh;
        const writing = light.next;
        const history = light.previous;

        // Each slice its block: the same but for which slice.
        // Where in each cell this frame: deep, by the first of one Halton
        // pair, across and down by another, so the three do not move
        // together.
        const offset = smooth.Jitter{ .length = 16 };
        const along = offset.offset(camera.frame)[0] + 0.5;
        const aside = offset.offset(camera.frame + 5);
        var base: Block = .{
            .grid = .{ @floatFromInt(cells[0]), @floatFromInt(cells[1]), slices, 0 },
            .depths = .{ near, far, @log(far / near), along },
            .right = .{ camera.right.x, camera.right.y, camera.right.z, camera.flip },
            .up = .{ camera.up.x, camera.up.y, camera.up.z, blend },
            .lamps = .{ @floatFromInt(sources.lamps), if (gathered) 1 else 0, aside[0], aside[1] },
        };
        self.blocks.clear();
        var offsets: [slices]u32 = undefined;
        for (&offsets, 0..) |*at, z| {
            base.grid[3] = @floatFromInt(z);
            at.* = try self.blocks.place(gpa, device, std.mem.asBytes(&base));
        }
        try self.blocks.upload(device);
        const buffer = self.blocks.buffer.?;
        self.backdrop_at = offsets[slices - 1];

        const list = device.begin();
        const across: f32 = @floatFromInt(cells[0]);
        const down: f32 = @floatFromInt(cells[1]);
        for (offsets, 0..) |at, z| {
            try list.beginPass(.{ .color = .{ .target = .{ .texture = writing }, .layer = @intCast(z), .load = .dont_care } });
            try list.setViewport(.{ .width = across, .height = down });
            try list.setPipeline(self.light_stage.pipeline);
            try list.setUniformBuffer(0, sources.frame);
            try list.setUniformBufferRange(1, buffer, at, @sizeOf(Block));
            try list.setUniformBuffer(2, sources.lights);
            try list.setUniformBuffer(shader3d.shadows_slot, sources.shadows);
            try list.setUniformBuffer(fog_volumes.slot, sources.fog);
            try list.setTexture(0, history, self.sampler);
            try list.setTexture(shader3d.shadow_map_slot, sources.shadow_map, sources.comparing);
            try list.setTexture(shader3d.shadow_depth_slot, sources.shadow_map, sources.reading);
            try list.setTexture(shader3d.cookie_slot, sources.cookies, sources.cookie_sampler);
            try list.setVertexBuffer(0, self.corners, 0);
            try list.draw(.{ .vertex_count = 4 });
            try list.endPass();
        }
        if (!self.carry_stage.pipeline.isNone()) {
            // The column carried on a slice at a time, each slice settled
            // from it: what is carried after slice z is in carried[z % 2].
            try self.keepCarried(device, cells);
            for (offsets, 0..) |at, z| {
                const into = self.carried[z % 2];
                const from = self.carried[(z + 1) % 2];
                try list.beginPass(.{ .color = .{ .target = .{ .texture = into }, .load = .dont_care } });
                try list.setViewport(.{ .width = across, .height = down });
                try list.setPipeline(self.carry_stage.pipeline);
                try list.setUniformBuffer(0, sources.frame);
                try list.setUniformBufferRange(1, buffer, at, @sizeOf(Block));
                try list.setTexture(0, writing, self.sampler);
                try list.setTexture(1, from, self.nearest);
                try list.setVertexBuffer(0, self.corners, 0);
                try list.draw(.{ .vertex_count = 4 });
                try list.endPass();
                try list.beginPass(.{ .color = .{ .target = .{ .texture = integrated }, .layer = @intCast(z), .load = .dont_care } });
                try list.setViewport(.{ .width = across, .height = down });
                try list.setPipeline(self.settle_stage.pipeline);
                try list.setUniformBuffer(0, sources.frame);
                try list.setUniformBufferRange(1, buffer, at, @sizeOf(Block));
                try list.setTexture(0, into, self.nearest);
                try list.setVertexBuffer(0, self.corners, 0);
                try list.draw(.{ .vertex_count = 4 });
                try list.endPass();
            }
        } else for (offsets, 0..) |at, z| {
            try list.beginPass(.{ .color = .{ .target = .{ .texture = integrated }, .layer = @intCast(z), .load = .dont_care } });
            try list.setViewport(.{ .width = across, .height = down });
            try list.setPipeline(self.integrate_stage.pipeline);
            try list.setUniformBuffer(0, sources.frame);
            try list.setUniformBufferRange(1, buffer, at, @sizeOf(Block));
            try list.setTexture(0, writing, self.sampler);
            try list.setVertexBuffer(0, self.corners, 0);
            try list.draw(.{ .vertex_count = 4 });
            try list.endPass();
        }
        try device.submit();
        return integrated;
    }

    /// The two pictures a column is carried in, `cells` across and down:
    /// made again when the grid's size changes.
    fn keepCarried(self: *FroxelFog, device: *rhi.Device, cells: [2]u32) !void {
        if (!self.carried[0].isNone() and std.meta.eql(self.carried_cells, cells)) return;
        for (&self.carried) |*texture| {
            if (!texture.isNone()) device.destroyTexture(texture.*);
            texture.* = .none;
        }
        self.carried_cells = @splat(0);
        for (&self.carried) |*texture| {
            texture.* = try device.createTexture(.{ .width = cells[0], .height = cells[1], .format = carried_format, .usage = .{ .render_target = true }, .label = "froxel fog, carried" });
        }
        self.carried_cells = cells;
    }
};

pub const Backdrop = struct {
    color_format: rhi.Format,
    depth_format: rhi.Format,
    samples: u32,
};

/// The fog over what is behind everything, where no surface is: into the
/// frame's pass, its viewport set, after the sky and before what is seen
/// through. Of this frame's grid, `integrated`; what the pass binds is its
/// to bind again after.
pub fn drawBackdrop(self: *FroxelFog, device: *rhi.Device, list: *rhi.CommandList, integrated: rhi.Texture, into: Backdrop) !void {
    const which: usize = @min(std.math.log2_int(u32, @max(into.samples, 1)), 3);
    if (self.backdrop_pipelines[which].isNone()) {
        const held = &self.backdrop.?;
        self.backdrop_pipelines[which] = try device.createPipeline(.{
            .shader = self.backdrop_gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .topology = .triangle_strip,
            .depth = .{ .test_enabled = true, .write = false, .compare = .less_equal },
            .blend = over_behind,
            .color_format = into.color_format,
            .depth_format = into.depth_format,
            .samples = into.samples,
            .uniform_blocks = try slotNames(held, .blocks),
            .textures = try slotNames(held, .textures),
            .label = "froxel fog, behind",
        });
    }
    try list.setPipeline(self.backdrop_pipelines[which]);
    try list.setUniformBufferRange(1, self.blocks.buffer.?, self.backdrop_at, @sizeOf(Block));
    try list.setTexture(0, integrated, self.sampler);
    try list.setVertexBuffer(0, self.corners, 0);
    try list.draw(.{ .vertex_count = 4 });
}

fn compile(gpa: Allocator, device: *rhi.Device, stage: *Stage, source: []const u8, color_format: rhi.Format, label: []const u8) !void {
    var said: std.Io.Writer.Allocating = .init(gpa);
    defer said.deinit();
    var module = shader.compile(gpa, source, &said.writer) catch |err| {
        log.err("{s}: {s}", .{ label, said.written() });
        return err;
    };
    defer module.deinit();
    std.debug.assert(module.block("Froxel").?.size == @sizeOf(Block));
    stage.gpu = try device.createShader(.{
        .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
        .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
        .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
        .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
        .label = label,
    });
    stage.pipeline = try device.createPipeline(.{
        .shader = stage.gpu,
        .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
        .buffers = &.{.{ .stride = 8 }},
        .topology = .triangle_strip,
        .color_format = color_format,
        .uniform_blocks = try slotNames(&module, .blocks),
        .textures = try slotNames(&module, .textures),
        .label = label,
    });
}

/// The names of a module's blocks or textures by slot, a slot nothing is
/// at named by nothing: the passes take the slots the surfaces' shader
/// gives the same blocks and pictures, so theirs have gaps.
pub fn slotNames(module: *shader.Module, comptime which: enum { blocks, textures }) ![]const [:0]const u8 {
    const arena = module.arena.allocator();
    const items = if (which == .blocks) module.blocks else module.textures;
    var most: usize = 0;
    for (items) |item| most = @max(most, item.slot + 1);
    const names = try arena.alloc([:0]const u8, most);
    @memset(names, "");
    for (items) |item| names[item.slot] = try arena.dupeSentinel(u8, item.name, 0);
    return names;
}

const testing = std.testing;

test "the froxels' passes compile for every backend" {
    for ([_][]const u8{ light_source, integrate_source, carry_source, settle_source, backdrop_source }) |source| {
        var said: std.Io.Writer.Allocating = .init(testing.allocator);
        defer said.deinit();
        var module = shader.compile(testing.allocator, source, &said.writer) catch |err| {
            std.debug.print("{s}\n", .{said.written()});
            return err;
        };
        defer module.deinit();
        try testing.expect(module.glsl.fragment.len > 0 and module.hlsl.fragment.len > 0 and module.glsl_es.fragment.len > 0 and module.spirv.fragment.len > 0);
        try testing.expectEqual(@as(usize, @sizeOf(Block)), module.block("Froxel").?.size);
    }
}
