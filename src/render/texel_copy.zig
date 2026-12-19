// SPDX-License-Identifier: MIT OR Apache-2.0

//! A picture drawn into another of a format, texel for texel where they are of
//! one size: the rows stay the rows, whichever way up what is drawn into has them.
//! What the RHI has no copy command for.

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

pub const TexelCopy = struct {
    gpu: rhi.Shader,
    pipeline: rhi.Pipeline,
    corners: rhi.Buffer,
    sampler: rhi.Sampler,

    pub fn init(gpa: Allocator, device: *rhi.Device, format: rhi.Format, label: []const u8) !TexelCopy {
        var said: std.Io.Writer.Allocating = .init(gpa);
        defer said.deinit();
        var module = shader.compile(gpa, source, &said.writer) catch |err| {
            log.err("the shader that copies a picture: {s}", .{said.written()});
            return err;
        };
        defer module.deinit();
        const gpu = try device.createShader(.{
            .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
            .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
            .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
            .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
            .label = label,
        });
        errdefer device.destroyShader(gpu);
        const pipeline = try device.createPipeline(.{
            .shader = gpu,
            .attributes = &.{ .{ .location = 0, .format = .float2, .offset = 0 }, .{ .location = 1, .format = .float2, .offset = 8 } },
            .buffers = &.{.{ .stride = 16 }},
            .topology = .triangle_strip,
            .textures = &.{"picture"},
            .color_format = format,
            .label = label,
        });
        errdefer device.destroyPipeline(pipeline);
        // The picture's rows are the other way up where what is drawn into has its
        // first row at the top.
        const bottom_left = device.caps().features.render_target_origin_bottom_left;
        const v0: f32 = if (bottom_left) 0 else 1;
        const v1: f32 = if (bottom_left) 1 else 0;
        const corners = [16]f32{ -1, -1, 0, v0, 1, -1, 1, v0, -1, 1, 0, v1, 1, 1, 1, v1 };
        const buffer = try device.createBuffer(.{ .kind = .vertex, .size = @sizeOf(@TypeOf(corners)), .data = std.mem.asBytes(&corners), .label = label });
        errdefer device.destroyBuffer(buffer);
        const sampler = try device.createSampler(.{ .mip_filter = .linear });
        return .{ .gpu = gpu, .pipeline = pipeline, .corners = buffer, .sampler = sampler };
    }

    pub fn deinit(self: *TexelCopy, device: *rhi.Device) void {
        device.destroySampler(self.sampler);
        device.destroyBuffer(self.corners);
        device.destroyPipeline(self.pipeline);
        device.destroyShader(self.gpu);
    }

    /// `from` over all of `into`'s `layer`, `width` by `height`: a pass of its own,
    /// so outside any.
    pub fn draw(self: *const TexelCopy, list: *rhi.CommandList, from: rhi.Texture, into: rhi.Texture, layer: u32, width: u32, height: u32) !void {
        try list.beginPass(.{ .color = .{ .target = .{ .texture = into }, .layer = layer, .load = .dont_care } });
        try list.setViewport(.{ .width = @floatFromInt(width), .height = @floatFromInt(height) });
        try list.setPipeline(self.pipeline);
        try list.setVertexBuffer(0, self.corners, 0);
        try list.setTexture(0, from, self.sampler);
        try list.draw(.{ .vertex_count = 4 });
        try list.endPass();
    }
};
