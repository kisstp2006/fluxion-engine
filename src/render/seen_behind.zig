// SPDX-License-Identifier: BSD-3-Clause

//! What a surface that lets light through sees: the world as it was drawn when
//! the first such surface comes, its smaller levels what a rough one reads.
//! Taken once a view, and only for one that has such a surface.

const std = @import("std");
const Allocator = std.mem.Allocator;

const rhi = @import("fluxion_rhi");
const shader = @import("fluxion_shader");

const log = std.log.scoped(.fluxion_engine);

const source =
    \\attribute vec2 corner : 0;
    \\attribute vec2 place : 1;
    \\varying vec2 uv;
    \\texture2d picture : 0;
    \\vertex {
    \\    uv = place;
    \\    position = vec4(corner, 0.0, 1.0);
    \\}
    \\fragment {
    \\    target = sample_level(picture, uv, 0.0);
    \\}
;

pub const SeenBehind = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,
    sampler: rhi.Sampler,
    format: rhi.Format,
    picture: rhi.Texture = .none,
    width: u32 = 0,
    height: u32 = 0,

    pub fn init(gpa: Allocator, device: *rhi.Device, format: rhi.Format) !SeenBehind {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compile(gpa, source, &said.writer) catch |err| {
            log.err("the shader of what is seen behind: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = "seen behind",
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{ .{ .location = 0, .format = .float2, .offset = 0 }, .{ .location = 1, .format = .float2, .offset = 8 } },
            .buffers = &.{.{ .stride = 16 }},
            .topology = .triangle_strip,
            .textures = &.{"picture"},
            .color_format = format,
            .label = "seen behind",
        });
        errdefer device.destroyPipeline(pipeline);
        // Texel for texel: the picture's rows are the other way up where what is
        // drawn into has its first row at the top.
        const bottom_left = device.caps().features.render_target_origin_bottom_left;
        const v0: f32 = if (bottom_left) 0 else 1;
        const v1: f32 = if (bottom_left) 1 else 0;
        const corners = [16]f32{ -1, -1, 0, v0, 1, -1, 1, v0, -1, 1, 0, v1, 1, 1, 1, v1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = "seen behind" });
        errdefer device.destroyBuffer(buffer);
        const sampler = try device.createSampler(.{ .mip_filter = .linear });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer, .sampler = sampler, .format = format };
    }

    pub fn deinit(self: *SeenBehind, device: *rhi.Device) void {
        if (!self.picture.isNone()) device.destroyTexture(self.picture);
        device.destroySampler(self.sampler);
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    /// `from`, `width` by `height`, into the picture and its levels: outside any
    /// pass, in `list`. The picture is what the surfaces read after it.
    pub fn take(self: *SeenBehind, device: *rhi.Device, list: *rhi.CommandList, from: rhi.Texture, width: u32, height: u32) !rhi.Texture {
        const levels = device.caps().formatSupport(self.format).generate_mips;
        if (self.width != width or self.height != height) {
            if (!self.picture.isNone()) device.destroyTexture(self.picture);
            self.picture = try device.createTexture(.{
                .width = width,
                .height = height,
                .format = self.format,
                .usage = .{ .sampled = true, .render_target = true },
                .mip_levels = if (levels) 0 else 1,
                .label = "seen behind",
            });
            self.width = width;
            self.height = height;
        }
        try list.beginPass(.{ .color = .{ .target = .{ .texture = self.picture }, .load = .dont_care } });
        try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
        try list.setPipeline(self.pipeline);
        try list.setVertexBuffer(0, self.corners, 0);
        try list.setTexture(0, from, self.sampler);
        try list.draw(.{ .vertex_count = 4 });
        try list.endPass();
        if (levels) try list.generateMips(self.picture);
        return self.picture;
    }
};
