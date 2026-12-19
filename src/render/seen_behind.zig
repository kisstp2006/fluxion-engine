// SPDX-License-Identifier: MIT OR Apache-2.0

//! What a surface that lets light through sees: the world as it was drawn when
//! the first such surface comes, its smaller levels what a rough one reads.
//! Taken once a view, and only for one that has such a surface.

const std = @import("std");
const Allocator = std.mem.Allocator;

const rhi = @import("fluxion_rhi");

const TexelCopy = @import("texel_copy.zig").TexelCopy;

pub const SeenBehind = struct {
    copy: TexelCopy,
    format: rhi.Format,
    /// One a size: views of several sizes draw each frame, and what a list
    /// recorded reads must stay.
    pictures: std.ArrayList(Picture) = .empty,

    const Picture = struct { texture: rhi.Texture, width: u32, height: u32 };

    pub fn init(gpa: Allocator, device: *rhi.Device, format: rhi.Format) !SeenBehind {
        return .{ .copy = try TexelCopy.init(gpa, device, format, "seen behind"), .format = format };
    }

    pub fn deinit(self: *SeenBehind, gpa: Allocator, device: *rhi.Device) void {
        for (self.pictures.items) |held| device.destroyTexture(held.texture);
        self.pictures.deinit(gpa);
        self.copy.deinit(device);
    }

    /// `from`, `width` by `height`, into the picture and its levels: outside any
    /// pass, in `list`. The picture is what the surfaces read after it.
    pub fn take(self: *SeenBehind, gpa: Allocator, device: *rhi.Device, list: *rhi.CommandList, from: rhi.Texture, width: u32, height: u32) !rhi.Texture {
        const levels = device.caps().formatSupport(self.format).generate_mips;
        const picture = for (self.pictures.items) |held| {
            if (held.width == width and held.height == height) break held.texture;
        } else made: {
            const texture = try device.createTexture(.{
                .width = width,
                .height = height,
                .format = self.format,
                .usage = .{ .sampled = true, .render_target = true },
                .mip_levels = if (levels) 0 else 1,
                .label = "seen behind",
            });
            errdefer device.destroyTexture(texture);
            try self.pictures.append(gpa, .{ .texture = texture, .width = width, .height = height });
            break :made texture;
        };
        try self.copy.draw(list, from, picture, 0, width, height);
        if (levels) try list.generateMips(picture);
        return picture;
    }
};
