// SPDX-License-Identifier: MIT OR Apache-2.0

//! Moment shadow maps (Peters and Klein 2015): the project's
//! `shadow_filter = moments`. Each tile of the shadows' atlas drawn again
//! is written into a picture of its own at half the size - every texel
//! the first four powers of the depths of the four atlas texels under it,
//! their mean - and its mipmaps made. Those powers can be blurred, unlike
//! depths: a texel of a coarser level is what the depths over all of it
//! say, so a shadow's edge of any width is read in a few readings, with no
//! grain and no bands, however wide its blur or how far a large light's
//! shadow falls from what casts it.
//!
//! **Depth.** What is written is how far from the light, from nought at the
//! view's near to one at its far - a lamp's perspective depth made even -
//! for the four powers to tell near depths apart everywhere.
//!
//! **Reading.** `shader_part` is the 3D shader's side, read in place of the
//! atlas's depth (`shader3d.shadow_depth_slot`): a light with a size first
//! reads the level as wide as it looks for what casts, and from it how
//! much of that casts and how far off (Yang's estimate, as variance soft
//! shadows have it), so the shadow spreads with how far it falls; then the
//! level as wide as its edge, four readings round it, and the four moments
//! asked how much of the light passes - Hamburger 4MSM. Where several
//! depths stand in one blur - a wall behind a shelf under a roof - four
//! moments let more through than passes; the least of what they let
//! through is taken as none (light bleeding reduction), which also darkens
//! and narrows a wide soft edge a little. So the moments suit lights of a
//! modest size best; a very large one's wide edges over layered rooms are
//! truer filtered from the depths, gathered over frames.
//!
//! **Where it is not.** Thirty-two-bit float pictures the device draws
//! into, filters and makes mipmaps of: `supported`. Elsewhere the engine
//! smooths shadows as `soft_high` does.

const std = @import("std");
const Allocator = std.mem.Allocator;

const rhi = @import("fluxion_rhi");
const shader = @import("fluxion_shader");

const shadows3d = @import("shadows3d.zig");
const UniformBlocks = @import("uniform_blocks.zig").UniformBlocks;

const log = std.log.scoped(.fluxion_engine);

pub const format: rhi.Format = .rgba32_float;

/// How far from its light a depth seen in a shadow view is, from nought at
/// its near to one at its far: `info` is the view's near, far, texel and
/// whether it is seen in perspective. Both sides read it.
const depth_part =
    \\float momentDepth(vec4 info, float depth) {
    \\    float d = info.x + depth * (info.y - info.x);
    \\    if (info.w > 0.5) {
    \\        d = info.x * info.y / max(info.y - depth * (info.y - info.x), 0.000001);
    \\    }
    \\    return clamp((d - info.x) / max(info.y - info.x, 0.000001), 0.0, 1.0);
    \\}
    \\
    \\vec4 momentsOf(float z) {
    \\    float z2 = z * z;
    \\    return vec4(z, z2, z2 * z, z2 * z2);
    \\}
    \\
;

/// The 3D shader's side: see the file's comment. Wants the `Shadows` block,
/// `SHADOW_DEPTH` bound to the moments, and `spiralTurned`.
pub const shader_part = depth_part ++
    \\// How much of a light passes a point at depth `z`, from the four moments
    \\// `m` of the depths round it, nought to one: Hamburger 4MSM (Peters and
    \\// Klein 2015), the moments drawn a little toward a half so a surface
    \\// lit flat on does not shadow itself.
    \\float momentLit(vec4 m, float z) {
    \\    vec4 b = mix(m, vec4(0.5), 0.00005);
    \\    float l32_d22 = -b.x * b.y + b.z;
    \\    float d22 = -b.x * b.x + b.y;
    \\    float spread = -b.y * b.y + b.w;
    \\    float d33_d22 = spread * d22 - l32_d22 * l32_d22;
    \\    float inv_d22 = 1.0 / d22;
    \\    float l32 = l32_d22 * inv_d22;
    \\    vec3 c = vec3(1.0, z, z * z);
    \\    c.y = c.y - b.x;
    \\    c.z = c.z - b.y - l32 * c.y;
    \\    c.y = c.y * inv_d22;
    \\    c.z = c.z * (d22 / d33_d22);
    \\    c.y = c.y - l32 * c.z;
    \\    c.x = c.x - dot(c.yz, b.xy);
    \\    float p = c.y / c.z;
    \\    float q = c.x / c.z;
    \\    float r = sqrt(max(p * p * 0.25 - q, 0.0));
    \\    float z1 = -p * 0.5 - r;
    \\    float z2 = -p * 0.5 + r;
    \\    vec4 pick = vec4(0.0);
    \\    if (z2 < z) {
    \\        pick = vec4(z1, z, 1.0, 1.0);
    \\    } else if (z1 < z) {
    \\        pick = vec4(z, z1, 0.0, 1.0);
    \\    }
    \\    float quotient = (pick.x * z2 - b.x * (pick.x + z2) + b.y) / ((z2 - pick.y) * (z - z1));
    \\    return 1.0 - clamp(pick.z + pick.w * quotient, 0.0, 1.0);
    \\}
    \\
    \\// The moments round `at` in a tile whose readable part is `rect`, over a
    \\// disc of `radius` texels of the atlas: four readings half as far out,
    \\// turned `turn` of the way round, each of the level whose bilinear
    \\// reading is `radius` across - a level's texel is two of the atlas's at
    \\// the first, twice as many each level - kept inside the tile.
    \\vec4 momentsRound(vec2 at, vec4 rect, float radius, float turn) {
    \\    float one = SHADOW_ATLAS.x;
    \\    // A tile's levels hold its own depths down to two texels across.
    \\    float across = (rect.z - rect.x) / one + 2.0;
    \\    float lod = clamp(log2(max(radius, 1.0)) - 2.0, 0.0, max(log2(across) - 2.0, 0.0));
    \\    vec2 pad = vec2(exp2(lod) * one);
    \\    vec2 low = rect.xy + pad;
    \\    vec2 high = max(rect.zw - pad, low);
    \\    vec4 sum = vec4(0.0);
    \\    for (int i = 0; i < 4; i = i + 1) {
    \\        vec2 off = spiralTurned(i, 4, turn) * (radius * 0.5 * one);
    \\        sum = sum + sample_level(SHADOW_DEPTH, clamp(at + off, low, high), lod);
    \\    }
    \\    return sum * 0.25;
    \\}
    \\
    \\// How lit `here` - in the atlas, with its depth - is in a view whose
    \\// readable part is `rect`, seen as `info` says, a texel being `texel`
    \\// metres there: its edge `radius` texels wide, and with a light `size`
    \\// across, wider by how far what casts the shadow is from where it falls.
    \\float momentShadow(vec3 here, vec4 rect, vec4 info, float texel, float radius, float size, float turn) {
    \\    float z = momentDepth(info, here.z);
    \\    float width = max(radius, 1.0);
    \\    if (size > 0.0) {
    \\        float search = clamp(radius + size / texel, 2.0, 24.0);
    \\        vec4 around = momentsRound(here.xy, rect, search, turn);
    \\        float casting = 1.0 - momentLit(around, z);
    \\        if (casting < 0.002) {
    \\            return 1.0;
    \\        }
    \\        float blocker = clamp((around.x - (1.0 - casting) * z) / casting, 0.0, z);
    \\        float caster = info.x + blocker * (info.y - info.x);
    \\        float receiver = info.x + z * (info.y - info.x);
    \\        float spreads = size * max(receiver - caster, 0.0) / mix(1.0, caster, info.w);
    \\        width = min(width + spreads / texel, 32.0);
    \\    }
    \\    // What the four moments let through where several depths stand in
    \\    // the blur - a wall behind a shelf under a roof - is more than
    \\    // passes: the least of it taken as none (light bleeding reduction).
    \\    float lit = momentLit(momentsRound(here.xy, rect, width, turn), z);
    \\    return clamp((lit - 0.3) / 0.7, 0.0, 1.0);
    \\}
    \\
;

/// What each tile's pass is told: the tile in the atlas's texture, low
/// corner and high, the view's near, far, texel and perspective, and one
/// over the atlas's side with how a picture drawn into is read.
const Tile = extern struct {
    bounds: [4]f32,
    info: [4]f32,
    texel: [4]f32,
};

const source =
    \\attribute vec2 CORNER : 0;
    \\varying vec2 UV;
    \\uniform Tile : 0 {
    \\    vec4 BOUNDS;
    \\    vec4 INFO;
    \\    vec4 TEXEL;
    \\}
    \\texture2d DEPTH : 0;
    \\
++ depth_part ++
    \\vertex {
    \\    vec2 ndc = CORNER * 2.0 - vec2(1.0);
    \\    UV = vec2(CORNER.x, ndc.y * 0.5 * TEXEL.z + 0.5);
    \\    position = vec4(ndc, 0.0, 1.0);
    \\}
    \\
    \\fragment {
    \\    vec2 at = mix(BOUNDS.xy, BOUNDS.zw, UV);
    \\    float h = TEXEL.x * 0.5;
    \\    vec4 sum = momentsOf(momentDepth(INFO, sample_level(DEPTH, at + vec2(-h, -h), 0.0).r))
    \\        + momentsOf(momentDepth(INFO, sample_level(DEPTH, at + vec2(h, -h), 0.0).r))
    \\        + momentsOf(momentDepth(INFO, sample_level(DEPTH, at + vec2(-h, h), 0.0).r))
    \\        + momentsOf(momentDepth(INFO, sample_level(DEPTH, at + vec2(h, h), 0.0).r));
    \\    target = sum * 0.25;
    \\}
;

/// Whether `device` keeps moments: thirty-two-bit float pictures drawn
/// into, read filtered, with mipmaps made.
pub fn supported(device: *rhi.Device) bool {
    const support = device.caps().formatSupport(format);
    return support.render_target and support.sampled and support.filterable and support.generate_mips;
}

pub const ShadowMoments = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,
    /// The atlas's depths, read texel by texel; the moments, read blurred
    /// between texels and levels.
    nearest: rhi.Sampler,
    blurred: rhi.Sampler,
    blocks: UniformBlocks = .{ .label = "shadow moments" },
    /// The moments, half the atlas a side, with every level: made by the
    /// first `draw` for an atlas, again for another size.
    texture: ?rhi.Texture = null,
    size: u32 = 0,

    pub fn init(gpa: Allocator, device: *rhi.Device) !ShadowMoments {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compile(gpa, source, &said.writer) catch |err| {
            log.err("the shadow moments shader: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        std.debug.assert(module.block("Tile").?.size == @sizeOf(Tile));
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "shadow moments",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{.{ .location = 0, .format = .float2, .offset = 0 }},
            .buffers = &.{.{ .stride = 8 }},
            .topology = .triangle_strip,
            .color_format = format,
            .uniform_blocks = (try module.uniformBlockNames()).?,
            .textures = (try module.textureNames()).?,
            .label = "shadow moments",
        });
        errdefer device.destroyPipeline(pipeline);
        const corners = [8]f32{ 0, 0, 1, 0, 0, 1, 1, 1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "shadow moments quad" });
        errdefer device.destroyBuffer(buffer);
        const nearest = try device.createSampler(.nearest);
        errdefer device.destroySampler(nearest);
        const blurred = try device.createSampler(.{ .min_filter = .linear, .mag_filter = .linear, .mip_filter = .linear, .wrap_u = .clamp_to_edge, .wrap_v = .clamp_to_edge });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer, .nearest = nearest, .blurred = blurred };
    }

    pub fn deinit(self: *ShadowMoments, gpa: Allocator, device: *rhi.Device) void {
        if (self.texture) |held| device.destroyTexture(held);
        self.blocks.deinit(gpa, device);
        device.destroySampler(self.blurred);
        device.destroySampler(self.nearest);
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    /// The moments for an atlas `atlas` a side, made where they are not
    /// yet: true where they were, and every tile is to be written.
    pub fn fit(self: *ShadowMoments, device: *rhi.Device, atlas: u32) !bool {
        const size = @max(atlas / 2, 1);
        if (self.texture != null and self.size == size) return false;
        if (self.texture) |held| device.destroyTexture(held);
        self.texture = null;
        self.texture = try device.createTexture(.{
            .width = size,
            .height = size,
            .format = format,
            .mip_levels = 0,
            .usage = .{ .sampled = true, .render_target = true },
            .label = "shadow moments",
        });
        self.size = size;
        return true;
    }

    /// The tiles of `views` whose `redraw` is set written from the atlas
    /// `depth`, `atlas` a side, as `block` sees them, and the levels made
    /// again. `fit` first.
    pub fn draw(self: *ShadowMoments, gpa: Allocator, device: *rhi.Device, depth: rhi.Texture, atlas: u32, views: []const shadows3d.View, redraw: []const bool, block: *const shadows3d.Shadows, bottom_left: bool, flip: f32) !void {
        const moments = self.texture.?;
        const side: f32 = @floatFromInt(atlas);
        self.blocks.clear();
        var offsets: [shadows3d.most_views]u32 = undefined;
        var any = false;
        for (views, 0..) |view, at| {
            if (!redraw[at]) continue;
            const t = view.tile;
            const x0 = @as(f32, @floatFromInt(t.x)) / side;
            const x1 = @as(f32, @floatFromInt(t.x + t.size)) / side;
            const y0 = @as(f32, @floatFromInt(t.y)) / side;
            const y1 = @as(f32, @floatFromInt(t.y + t.size)) / side;
            const tile: Tile = .{
                .bounds = if (bottom_left) .{ x0, 1 - y1, x1, 1 - y0 } else .{ x0, y0, x1, y1 },
                .info = block.views[at],
                .texel = .{ 1 / side, 0, flip, 0 },
            };
            offsets[at] = try self.blocks.place(gpa, device, std.mem.asBytes(&tile));
            any = true;
        }
        if (!any) return;
        try self.blocks.upload(device);
        const list = device.begin();
        try list.beginPass(.{ .color = .{ .target = .{ .texture = moments }, .load = .load } });
        try list.setPipeline(self.pipeline);
        try list.setTexture(0, depth, self.nearest);
        try list.setVertexBuffer(0, self.corners, 0);
        for (views, 0..) |view, at| {
            if (!redraw[at]) continue;
            const t = view.tile;
            const rect: rhi.Rect = .{ .x = @intCast(t.x / 2), .y = @intCast(t.y / 2), .width = @max(t.size / 2, 1), .height = @max(t.size / 2, 1) };
            try list.setViewport(.{ .x = @floatFromInt(rect.x), .y = @floatFromInt(rect.y), .width = @floatFromInt(rect.width), .height = @floatFromInt(rect.height) });
            try list.setScissor(rect);
            try list.setUniformBufferRange(0, self.blocks.buffer.?, offsets[at], @sizeOf(Tile));
            try list.draw(.{ .vertex_count = 4 });
        }
        try list.endPass();
        try list.generateMips(moments);
        try device.submit();
    }
};

const testing = std.testing;

test "the moments pass compiles for every backend" {
    var said: std.Io.Writer.Allocating = .init(testing.allocator);
    defer said.deinit();
    var module = shader.compile(testing.allocator, source, &said.writer) catch |err| {
        std.debug.print("{s}\n", .{said.written()});
        return err;
    };
    defer module.deinit();
    try testing.expect(module.glsl.fragment.len > 0 and module.hlsl.fragment.len > 0 and module.glsl_es.fragment.len > 0 and module.spirv.fragment.len > 0);
    try testing.expectEqual(@as(usize, @sizeOf(Tile)), module.block("Tile").?.size);
}

/// `momentLit`, as the shader has it, line for line: what the test below
/// asks of the shader's sums.
fn litOf(m: [4]f32, z: f32) f32 {
    var b: [4]f32 = undefined;
    for (&b, m) |*out, in| out.* = in + (0.5 - in) * 0.00005;
    const l32_d22 = -b[0] * b[1] + b[2];
    const d22 = -b[0] * b[0] + b[1];
    const spread = -b[1] * b[1] + b[3];
    const d33_d22 = spread * d22 - l32_d22 * l32_d22;
    const inv_d22 = 1 / d22;
    const l32 = l32_d22 * inv_d22;
    var c: [3]f32 = .{ 1, z, z * z };
    c[1] -= b[0];
    c[2] = c[2] - b[1] - l32 * c[1];
    c[1] *= inv_d22;
    c[2] *= d22 / d33_d22;
    c[1] -= l32 * c[2];
    c[0] -= c[1] * b[0] + c[2] * b[1];
    const p = c[1] / c[2];
    const q = c[0] / c[2];
    const r = @sqrt(@max(p * p * 0.25 - q, 0));
    const z1 = -p * 0.5 - r;
    const z2 = -p * 0.5 + r;
    var pick: [4]f32 = @splat(0);
    if (z2 < z) {
        pick = .{ z1, z, 1, 1 };
    } else if (z1 < z) {
        pick = .{ z, z1, 0, 1 };
    }
    const quotient = (pick[0] * z2 - b[0] * (pick[0] + z2) + b[1]) / ((z2 - pick[1]) * (z - z1));
    return 1 - std.math.clamp(pick[2] + pick[3] * quotient, 0, 1);
}

fn momentsOfMany(depths: []const f32) [4]f32 {
    var sum: [4]f32 = @splat(0);
    for (depths) |z| {
        sum[0] += z;
        sum[1] += z * z;
        sum[2] += z * z * z;
        sum[3] += z * z * z * z;
    }
    for (&sum) |*s| s.* /= @floatFromInt(depths.len);
    return sum;
}

test "four moments say how much of the light passes: all before what casts, none behind it, the share in between" {
    // One caster over all of it.
    const one = momentsOfMany(&.{ 0.3, 0.3, 0.3, 0.3 });
    try testing.expect(litOf(one, 0.25) > 0.97);
    try testing.expect(litOf(one, 0.4) < 0.03);
    // Half a caster, half the floor behind it: a point on that floor is
    // half lit, one in front of both wholly.
    const half = momentsOfMany(&.{ 0.3, 0.3, 0.7, 0.7 });
    try testing.expectApproxEqAbs(@as(f32, 0.5), litOf(half, 0.7), 0.1);
    try testing.expect(litOf(half, 0.2) > 0.97);
    // A quarter caster: three quarters lit.
    const quarter = momentsOfMany(&.{ 0.3, 0.7, 0.7, 0.7 });
    try testing.expectApproxEqAbs(@as(f32, 0.75), litOf(quarter, 0.7), 0.1);
}
