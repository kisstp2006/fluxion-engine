// SPDX-License-Identifier: MIT OR Apache-2.0

//! A game made at one size, shown in a window of any: `display.stretch_mode`
//! and `display.stretch_aspect` in the project file, over the size it says
//! the window opens at.
//!
//! | Mode | What it does |
//! | --- | --- |
//! | `disabled` | The game area is the window: a bigger window shows more. |
//! | `canvas` | The world and the interface are laid out at the project's size and drawn at the window's, scaled: sharp text at any size. |
//! | `picture` | Everything is drawn at the project's size, into a picture of its own, and the picture is scaled to the window: pixel art stays pixels. |
//!
//! | Aspect | What it does |
//! | --- | --- |
//! | `keep` | Always the project's shape: bars fill what the window has to spare. |
//! | `expand` | The spare room shows more: the area grows the long way, and the project's size is the least of it. |
//! | `keep_width` | As wide as the project: a taller window shows more below, a wider one has bars. |
//! | `keep_height` | As tall as the project: a wider window shows more at the sides, a taller one has bars. |
//!
//! `scale` draws it bigger on top of that - two shows half as much, twice
//! the size - and an `integer` scale mode takes only whole scales, so every
//! pixel of pixel art comes out the same size, with bars round what is left.
//!
//! What the game sees is its area: what the interface is laid out in, what
//! the camera's view is sized by, and where the pointer is - the window's
//! pixels, turned into the area's by `Input` as they come. The window's size
//! is `App.width` and `App.height` still; the area's is `App.game_area`.

const std = @import("std");
const testing = std.testing;

const math = @import("fluxion_math");

/// How the game's picture is fitted to its window: not at all, its canvas
/// laid out at the window's size, or its picture drawn small and stretched.
pub const Mode = enum {
    disabled,
    canvas,
    picture,

    pub const reflect_name = "StretchMode";
};

/// What gives way when the window is not the game's shape: nothing, with
/// bars; the game's view, growing; or the width or the height alone.
pub const Aspect = enum {
    keep,
    expand,
    keep_width,
    keep_height,

    pub const reflect_name = "StretchAspect";
};

/// Whether the stretch takes any scale, or only whole ones.
pub const ScaleMode = enum {
    fractional,
    integer,

    pub const reflect_name = "StretchScaleMode";
};

/// What a project asks of the window, and the size it was made at.
pub const Stretch = struct {
    mode: Mode = .disabled,
    aspect: Aspect = .keep,
    width: u32 = 0,
    height: u32 = 0,
    /// How big it is drawn on top of the stretch: see the file's comment.
    scale: f32 = 1,
    scale_mode: ScaleMode = .fractional,

    /// The game area for a window `width` by `height` pixels.
    pub fn areaOf(self: Stretch, width: u32, height: u32) GameArea {
        if (self.mode == .disabled or self.width == 0 or self.height == 0 or width == 0 or height == 0) return .window(width, height);
        const window_width: f32 = @floatFromInt(width);
        const window_height: f32 = @floatFromInt(height);
        // Drawn `scale` times as big: as though made that much smaller.
        const bigger = @max(self.scale, 0.01);
        const base_width = @as(f32, @floatFromInt(self.width)) / bigger;
        const base_height = @as(f32, @floatFromInt(self.height)) / bigger;
        const across = window_width / base_width;
        const down = window_height / base_height;
        var scale = @min(across, down);
        if (self.scale_mode == .integer and scale >= 1) scale = @floor(scale);

        // What the game has room for, at its own size: the project's, or
        // that and what the window has to spare, the way the aspect says.
        const more_across = self.aspect == .expand or (self.aspect == .keep_height and across >= down);
        const more_down = self.aspect == .expand or (self.aspect == .keep_width and down >= across);
        const room_width = if (more_across) @max(base_width, window_width / scale) else base_width;
        const room_height = if (more_down) @max(base_height, window_height / scale) else base_height;
        const shown_width = @round(room_width * scale);
        const shown_height = @round(room_height * scale);
        const shown: Rect = .{
            .x = @floor((window_width - shown_width) / 2),
            .y = @floor((window_height - shown_height) / 2),
            .width = shown_width,
            .height = shown_height,
        };
        var out: GameArea = switch (self.mode) {
            .disabled => unreachable,
            .canvas => .{ .width = whole(shown_width), .height = whole(shown_height), .scale = scale, .shown = shown },
            .picture => .{ .width = whole(room_width), .height = whole(room_height), .shown = shown },
        };
        out.apart = !(shown.x == 0 and shown.y == 0 and out.width == width and out.height == height);
        return out;
    }
};

fn whole(pixels: f32) u32 {
    return @max(1, @as(u32, @intFromFloat(@round(pixels))));
}

/// A rectangle of the window, in its pixels from the top left.
pub const Rect = struct {
    x: f32 = 0,
    y: f32 = 0,
    width: f32,
    height: f32,
};

/// What the game is laid out and drawn at, and where on the window it goes.
pub const GameArea = struct {
    /// Its pixels: what the interface is laid out in and the camera's view
    /// is sized by.
    width: u32,
    height: u32,
    /// What world units and the interface's lengths are multiplied by on
    /// top of their own: the canvas's scale. One for a picture, which is
    /// scaled whole instead.
    scale: f32 = 1,
    /// Where on the window it is shown.
    shown: Rect,
    /// Drawn into a picture of its own and put on the window, rather than
    /// on the window itself: when it is not the whole window at one pixel
    /// to one.
    apart: bool = false,

    /// The window itself.
    pub fn window(width: u32, height: u32) GameArea {
        return .{
            .width = @max(width, 1),
            .height = @max(height, 1),
            .shown = .{ .width = @floatFromInt(@max(width, 1)), .height = @floatFromInt(@max(height, 1)) },
        };
    }

    /// How many of its pixels one of the window's is.
    pub fn ratio(self: GameArea) f32 {
        return @as(f32, @floatFromInt(self.width)) / self.shown.width;
    }

    /// A point on the window, in the area's pixels.
    pub fn toArea(self: GameArea, point: math.Vec2) math.Vec2 {
        const r = self.ratio();
        return .init((point.x - self.shown.x) * r, (point.y - self.shown.y) * r);
    }
};

test "keeping the width, a taller window shows more below and a wider one has bars" {
    const tall = (Stretch{ .mode = .canvas, .aspect = .keep_width, .width = 640, .height = 360 }).areaOf(1280, 1000);
    try testing.expectEqual(@as(f32, 2), tall.scale);
    try testing.expectEqual(@as(u32, 1280), tall.width);
    try testing.expectEqual(@as(u32, 1000), tall.height);
    const wide = (Stretch{ .mode = .canvas, .aspect = .keep_width, .width = 640, .height = 360 }).areaOf(1600, 720);
    try testing.expectEqual(@as(u32, 1280), wide.width);
    try testing.expectEqual(@as(f32, 160), wide.shown.x);
}

test "keeping the height, a wider window shows more at the sides and a taller one has bars" {
    const wide = (Stretch{ .mode = .canvas, .aspect = .keep_height, .width = 640, .height = 360 }).areaOf(1600, 720);
    try testing.expectEqual(@as(u32, 1600), wide.width);
    try testing.expectEqual(@as(u32, 720), wide.height);
    const tall = (Stretch{ .mode = .canvas, .aspect = .keep_height, .width = 640, .height = 360 }).areaOf(1280, 1000);
    try testing.expectEqual(@as(u32, 720), tall.height);
    try testing.expect(tall.shown.y > 0);
}

test "an integer scale is whole, with bars round what is left; a scale draws bigger" {
    // Two and a half times would fit; twice does.
    const whole_scale = (Stretch{ .mode = .picture, .width = 320, .height = 180, .scale_mode = .integer }).areaOf(800, 450);
    try testing.expectEqual(@as(f32, 640), whole_scale.shown.width);
    try testing.expectEqual(@as(f32, 80), whole_scale.shown.x);
    // Twice as big: half as much of the game shows, at the same place.
    const bigger = (Stretch{ .mode = .picture, .width = 640, .height = 360, .scale = 2 }).areaOf(1280, 720);
    try testing.expectEqual(@as(u32, 320), bigger.width);
    try testing.expectEqual(@as(f32, 1280), bigger.shown.width);
}

test "disabled, the game area is the window" {
    const frame = (Stretch{ .width = 640, .height = 360 }).areaOf(1280, 800);
    try testing.expectEqual(@as(u32, 1280), frame.width);
    try testing.expect(!frame.apart);
    try testing.expectEqual(@as(f32, 1), frame.scale);
}

test "a canvas keeping its shape is scaled into the window with bars at the sides" {
    const frame = (Stretch{ .mode = .canvas, .width = 640, .height = 360 }).areaOf(1600, 720);
    // Twice as tall: twice the size, and the spare width in two bars.
    try testing.expectEqual(@as(f32, 2), frame.scale);
    try testing.expectEqual(@as(u32, 1280), frame.width);
    try testing.expectEqual(@as(u32, 720), frame.height);
    try testing.expectEqual(@as(f32, 160), frame.shown.x);
    try testing.expect(frame.apart);
    // The pointer at the bar's edge is at the area's.
    try testing.expectEqual(@as(f32, 0), frame.toArea(.init(160, 0)).x);
}

test "an expanded canvas fills the window and shows more the long way" {
    const frame = (Stretch{ .mode = .canvas, .aspect = .expand, .width = 640, .height = 360 }).areaOf(1600, 720);
    try testing.expectEqual(@as(u32, 1600), frame.width);
    try testing.expectEqual(@as(f32, 2), frame.scale);
    // One pixel to one, all of the window: drawn straight on it.
    try testing.expect(!frame.apart);
}

test "a picture is drawn at the project's size and scaled whole" {
    const frame = (Stretch{ .mode = .picture, .width = 320, .height = 180 }).areaOf(1280, 800);
    try testing.expectEqual(@as(u32, 320), frame.width);
    try testing.expectEqual(@as(u32, 180), frame.height);
    try testing.expectEqual(@as(f32, 1), frame.scale);
    try testing.expectEqual(@as(f32, 1280), frame.shown.width);
    try testing.expectEqual(@as(f32, 720), frame.shown.height);
    try testing.expectEqual(@as(f32, 40), frame.shown.y);
    // Four of the window's pixels are one of the picture's.
    try testing.expectEqual(@as(f32, 0.25), frame.ratio());
    const point = frame.toArea(.init(640, 400));
    try testing.expectEqual(@as(f32, 160), point.x);
    try testing.expectEqual(@as(f32, 90), point.y);

    const wide = (Stretch{ .mode = .picture, .aspect = .expand, .width = 320, .height = 180 }).areaOf(1280, 800);
    try testing.expectEqual(@as(u32, 320), wide.width);
    try testing.expectEqual(@as(u32, 200), wide.height);
}
