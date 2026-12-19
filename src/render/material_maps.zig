// SPDX-License-Identifier: MIT OR Apache-2.0

//! The pictures a material reads past its five, as layers of one: a surface has
//! one slot for all of them, however many it has. A shading says which they are
//! (`shading.Layered`), and the layers are drawn from them the first time a look
//! needs them, a texel for a texel where they are of one size, and kept while
//! something draws with them. A layer holds what its picture holds, so what reads
//! it knows what it reads: `toLinear` for a colour.

const std = @import("std");
const Allocator = std.mem.Allocator;

const rhi = @import("fluxion_rhi");

const shading = @import("shading.zig");
const TexelCopy = @import("texel_copy.zig").TexelCopy;

/// Past this, what is read has more detail than a surface's other pictures would
/// be asked for, and costs its square for each.
const largest_side = 2048;
/// How many frames layers no draw asked for are kept.
const frames_kept = 120;

pub const Source = struct { texture: rhi.Texture, width: u32, height: u32 };

/// What is read: the layers, and how large each is.
pub const Layers = struct { texture: rhi.Texture, width: u32 = 1, height: u32 = 1 };

pub const MaterialMaps = struct {
    copy: TexelCopy,
    /// What a surface with none reads: one white layer, a texel across.
    empty: rhi.Texture,
    packs: std.ArrayList(Pack) = .empty,
    frame: u64 = 0,

    const format: rhi.Format = .rgba8_unorm;

    const Pack = struct {
        sources: [shading.most_layers]rhi.Texture,
        count: u32,
        layers: Layers,
        used: u64,
    };

    pub fn init(gpa: Allocator, device: *rhi.Device) !MaterialMaps {
        var copy = try TexelCopy.init(gpa, device, format, "material maps");
        errdefer copy.deinit(device);
        const white = [4]u8{ 255, 255, 255, 255 };
        const empty = try device.createTexture(.{
            .dimension = .d2_array,
            .width = 1,
            .height = 1,
            .depth_or_layers = 1,
            .format = format,
            .data = &white,
            .label = "no material maps",
        });
        return .{ .copy = copy, .empty = empty };
    }

    pub fn deinit(self: *MaterialMaps, gpa: Allocator, device: *rhi.Device) void {
        for (self.packs.items) |pack| device.destroyTexture(pack.layers.texture);
        self.packs.deinit(gpa);
        device.destroyTexture(self.empty);
        self.copy.deinit(device);
    }

    /// A frame starts: what has not been drawn with for a while is let go of. A
    /// replaced picture is a new source, so what was made from the old goes here.
    pub fn startFrame(self: *MaterialMaps, device: *rhi.Device) void {
        self.frame += 1;
        var i: usize = 0;
        while (i < self.packs.items.len) {
            if (self.frame - self.packs.items[i].used > frames_kept) {
                device.destroyTexture(self.packs.swapRemove(i).layers.texture);
            } else i += 1;
        }
    }

    /// The layers of `sources`, in their order. Records and submits a list of its
    /// own, so it is asked outside any.
    pub fn of(self: *MaterialMaps, gpa: Allocator, device: *rhi.Device, sources: []const Source) !Layers {
        if (sources.len == 0) return .{ .texture = self.empty };
        std.debug.assert(sources.len <= shading.most_layers);
        var key: [shading.most_layers]rhi.Texture = undefined;
        for (sources, key[0..sources.len]) |source, *k| k.* = source.texture;
        for (self.packs.items) |*pack| {
            if (pack.count == sources.len and std.mem.eql(rhi.Texture, pack.sources[0..pack.count], key[0..sources.len])) {
                pack.used = self.frame;
                return pack.layers;
            }
        }
        var width: u32 = 1;
        var height: u32 = 1;
        for (sources) |source| {
            width = @max(width, source.width);
            height = @max(height, source.height);
        }
        width = @min(width, largest_side);
        height = @min(height, largest_side);
        const levels = device.caps().formatSupport(format).generate_mips;
        const texture = try device.createTexture(.{
            .dimension = .d2_array,
            .width = width,
            .height = height,
            .depth_or_layers = @intCast(sources.len),
            .format = format,
            .usage = .{ .sampled = true, .render_target = true },
            .mip_levels = if (levels) 0 else 1,
            .label = "material maps",
        });
        errdefer device.destroyTexture(texture);
        const list = device.begin();
        for (sources, 0..) |source, layer| try self.copy.draw(list, source.texture, texture, @intCast(layer), width, height);
        if (levels) try list.generateMips(texture);
        try device.submit();
        const layers: Layers = .{ .texture = texture, .width = width, .height = height };
        try self.packs.append(gpa, .{ .sources = key, .count = @intCast(sources.len), .layers = layers, .used = self.frame });
        return layers;
    }
};
