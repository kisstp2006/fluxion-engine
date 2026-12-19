// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the engine gathers over frames so that its soft edges - shadows,
//! fog, antialiasing - come out smooth: fluxion-smooth's pieces, kept for
//! the app. Each frame it counts on; each view the 3D renderer draws is
//! seen, so last frame's view and projection are at hand to take a point
//! back through; the pictures views keep from frame to frame are swapped,
//! and let go of once no view asks for them. See
//! https://github.com/kisstp2006/fluxion-smooth.

const std = @import("std");
const Allocator = std.mem.Allocator;
const rhi = @import("fluxion_rhi");
const smooth = @import("fluxion_smooth");
const smooth_rhi = @import("fluxion_smooth_rhi");
const math = @import("fluxion_math");
const ecs = @import("fluxion_ecs");

pub const Seen = smooth.Tracker.Seen;

pub const Smoothing = struct {
    tracker: smooth.Tracker = .{},
    histories: smooth_rhi.Histories = .{},
    /// The blue noise as a texture: made the first time it is asked for.
    blue_noise: ?rhi.Texture = null,
    jitter: smooth.Jitter = .{},

    pub fn deinit(self: *Smoothing, gpa: Allocator, device: *rhi.Device) void {
        self.tracker.deinit(gpa);
        self.histories.deinit(gpa, device);
        if (self.blue_noise) |t| device.destroyTexture(t);
        self.* = .{};
    }

    /// A frame begins: the frame counted, the views not seen lately
    /// forgotten.
    pub fn beginFrame(self: *Smoothing) void {
        self.tracker.beginFrame();
    }

    /// The frame is drawn: the pictures no view asked for lately let go of.
    pub fn endFrame(self: *Smoothing, device: *rhi.Device) void {
        self.histories.endFrame(device);
    }

    /// The jitter for a picture gathered `ratio` times as large across as
    /// it is drawn: `jitter`, or, gathered larger, a longer cycle of it.
    pub fn jitterFor(self: *const Smoothing, ratio: f32) smooth.Jitter {
        if (ratio <= 1) return self.jitter;
        return .{ .length = @max(self.jitter.length, smooth.Jitter.upscaling(ratio).length) };
    }

    /// View `key` drawn this frame, `width` by `height`, through
    /// `view_projection`: last frame's, and whether what it gathered holds.
    pub fn see(self: *Smoothing, gpa: Allocator, key: u64, view_projection: math.Mat4, width: u32, height: u32) Allocator.Error!Seen {
        return self.tracker.see(gpa, key, view_projection, width, height);
    }

    /// View `key` cut away - a camera switched, a player sent across the
    /// map: what it gathered is not taken on.
    pub fn cut(self: *Smoothing, key: u64) void {
        self.tracker.cut(key);
    }

    /// The blue noise texture, made the first time.
    pub fn blueNoise(self: *Smoothing, device: *rhi.Device) rhi.Error!rhi.Texture {
        if (self.blue_noise) |t| return t;
        const made = try smooth_rhi.blueNoise(device);
        self.blue_noise = made;
        return made;
    }
};

/// The view seen through an entity - a camera, a render view - and, with
/// `skybox`, its skybox's.
pub fn entityKey(entity: ecs.Entity, skybox: bool) u64 {
    return entity.toInt() | (@as(u64, 1) << 62) | (@as(u64, @intFromBool(skybox)) << 61);
}

/// What a view is known by where it says nothing else: what it is drawn
/// into - the window's surface, or a texture.
pub fn keyOf(into: rhi.RenderTarget) u64 {
    return switch (into) {
        .surface => |s| s.toInt() | (@as(u64, 1) << 63),
        .texture => |t| t.toInt(),
    };
}

const testing = std.testing;
const App = @import("../App.zig");

test "each frame is counted and each 3D view drawn is seen, its last frame's view kept; a cut starts it again" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    const target = try app.device.createTexture(.{ .width = 64, .height = 48, .usage = .{ .sampled = true, .render_target = true } });
    defer app.device.destroyTexture(target);
    const first = app.smoothing.tracker.frame;
    _ = try app.step();
    try testing.expect(app.smoothing.tracker.frame == first + 1);

    var view: @import("view3d.zig").View3D = .{ .width = 64, .height = 48 };
    try app.drawWorld3D(target, view, .{});
    const key = keyOf(.{ .texture = target });
    try testing.expect(app.smoothing.tracker.knows(key));
    const before = app.smoothing.tracker.views.get(key).?.view_projection;

    _ = try app.step();
    view.position = .init(1, 2, 3);
    try app.drawWorld3D(target, view, .{});
    const kept = app.smoothing.tracker.views.get(key).?;
    try testing.expect(kept.frames == 2);
    try testing.expect(!kept.view_projection.eql(before));

    app.smoothing.cut(key);
    _ = try app.step();
    try app.drawWorld3D(target, view, .{});
    try testing.expect(app.smoothing.tracker.views.get(key).?.frames == 1);
}

test "the blue noise texture is made once, and let go of with the app" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    const a = try app.smoothing.blueNoise(&app.device);
    const b = try app.smoothing.blueNoise(&app.device);
    try testing.expect(a.eql(b));
}
