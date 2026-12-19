// SPDX-License-Identifier: MIT OR Apache-2.0

//! A frame drawn, layer by layer: the render views' pictures first, then
//! the 3D world, the 2D world over it, the interface over that and `debug`
//! over everything - into the window, a capture, or an editor's view of the
//! world.
//!
//! A frame with a material in it that reads what is drawn under it is drawn
//! into a texture of its own - a surface cannot be read - and put on the
//! window after: see `render/screen.zig`.

const smoothing = @import("smoothing.zig");
const std = @import("std");
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const rhi = @import("fluxion_rhi");
const debugdraw_rhi = @import("fluxion_debugdraw_rhi");
const image = @import("fluxion_image");

const App = @import("../App.zig");
const cameras = @import("cameras.zig");
const view3d = @import("view3d.zig");
const skyboxes = @import("skyboxes.zig");
const View3D = view3d.View3D;
const Lighting = @import("renderer3d.zig").Lighting;
const view_textures = @import("view_textures.zig");
const Material = @import("shaders.zig").Material;
const GameArea = @import("stretch.zig").GameArea;
const View = @import("view.zig").View;
const Color = @import("../math/color.zig").Color;

/// Whether this engine was built with the 3D world: see `-D3d`.
const has_3d = @import("engine_options").has_3d;

/// What this frame is drawn into.
pub fn target(app: *App) rhi.RenderTarget {
    if (app.surface) |surface| return .{ .surface = surface };
    return .{ .texture = app.offscreen.? };
}

/// Draw the layers, back to front, into one target.
pub fn render(app: *App) !void {
    // A window kept hidden shows nothing yet: a frame put on it would show
    // it, on Wayland.
    if (app.window) |*window| if (window.hidden) return;
    try drawLayers(app, target(app), @floatFromInt(app.width), @floatFromInt(app.height));
    if (app.surface) |surface| try app.device.present(surface);
}

/// Every layer, in order, into whatever it is given. Separate from `render`,
/// so that `capture` can draw the same frame somewhere else.
///
/// A frame with a material in it that reads what is drawn under it is drawn
/// into a texture of its own - a surface cannot be read - and put on `into`
/// after. See `render/screen.zig`.
fn drawLayers(app: *App, into: rhi.RenderTarget, width: f32, height: f32) !void {
    app.sprites.time = @floatCast(app.interface.seconds);
    app.screen_texture.copies = 0;
    try view_textures.drawAll(app);
    // What the reflection probes see, before what reflects it is drawn: the
    // 3D passes made first where a 3D camera will draw this frame, so that
    // its first frame is captured as every other.
    const shows_3d = has_3d and app.world_on_screen and app.worlds().has3D();
    if (shows_3d and view3d.currentCamera(app) != null) try app.renderer3d.prepare(app.gpa);
    if (shows_3d) if (app.renderer3d.reflections) |*held| try held.capture(app);
    // The game area for a target this size: the window's, or a capture's.
    const area = app.stretch.areaOf(@intFromFloat(width), @intFromFloat(height));
    const area_width: f32 = @floatFromInt(area.width);
    const area_height: f32 = @floatFromInt(area.height);
    if (!area.apart and !readsScreen(app)) return drawLayersInto(app, into, area, area_width, area_height);
    const picture = try app.screen_texture.frameOf(area.width, area.height, app.clear_color);
    try drawLayersInto(app, .{ .texture = picture }, area, area_width, area_height);
    // A picture scaled to the window is sampled as the project's textures
    // are; a canvas is one pixel to one.
    const filter: rhi.Filter = if (app.stretch.mode == .picture) app.assets.default_filter else .nearest;
    const shown = area.shown;
    try app.screen_texture.present(picture, into, .{ .x = shown.x, .y = shown.y, .width = shown.width, .height = shown.height }, app.assets.samplerFor(filter, .clamp_to_edge), .black);
}

fn drawLayersInto(app: *App, into: rhi.RenderTarget, area: GameArea, width: f32, height: f32) !void {
    // 1. The 3D layer, through the current 3D camera when there is one,
    //    with a depth test, clearing the frame: the 2D layer goes over it.
    //    A skybox first, clearing it, and the world over it.
    var clear: ?Color = app.clear_color;
    const kinds = app.worlds();
    if (has_3d and app.world_on_screen and kinds.has3D()) if (view3d.currentCamera(app)) |camera| if (view3d.viewOf(app, camera, width, height)) |seen| {
        if (skyboxes.viewFor(app, seen)) |sky| {
            try app.renderer3d.draw(app, into, area.width, area.height, sky, clear, .{ .antialias = true, .view = smoothing.entityKey(camera, true) });
            clear = null;
        }
        try draw3D(app, into, area.width, area.height, seen, clear, .{ .antialias = true, .view = smoothing.entityKey(camera, false) });
        clear = null;
    };

    // 2. The 2D layer: sprites and text, sorted back to front, blended, no
    //    depth - or, with the world off the screen or a project with no 2D
    //    world, only the clearing the 3D layer did not do.
    const view = cameras.viewAt(app, area, width, height);
    if (app.world_on_screen and kinds.has2D()) {
        const under = try drawDebugUnder(app, into, view, clear);
        try app.sprites.draw(app.gpa, &app.world, &app.assets, &app.tile_sets, &app.snapshots, &app.inherited, into, view, under, app.time.alpha());
    } else if (clear != null) try clearTarget(app, into);

    // 3. The interface, on top, loading what the 2D layer left - with its
    //    glyphs drawn again when a font was read again since.
    if (app.interface.font_reloads != app.assets.font_reloads) {
        app.interface.forgetGlyphs();
        app.interface.font_reloads = app.assets.font_reloads;
    }
    try app.interface.draw(app.gpa, &app.device, app.interface.fillFaces(&app.assets), into, width, height);

    // 4. `debug`, over all of it: the world through the 2D camera, and the
    //    screen in pixels.
    if (app.world_on_screen and app.debug_visible) try drawDebug(app, into, view);
}

/// Whether a frame has something in it that reads what is drawn under it:
/// then it is drawn where it can be read. See `render/screen.zig`.
fn readsScreen(app: *App) bool {
    var it = ecs.Query(.{Material}).over(&app.world) catch return false;
    while (it.next()) |chunk| {
        for (chunk.slice(Material)) |held| {
            const compiled = app.shaders.compiledOf(held.shader) orelse continue;
            if (compiled.readsScreen()) return true;
        }
    }
    return false;
}

/// Draw the world - its sprites, its text and `debug` - through `view` into
/// `into`, a texture made with `.render_target = true` at the view's size,
/// cleared to the background first. An editor's scene view is this, and so
/// is a minimap; with `world_on_screen` off, it is the only place the world
/// is drawn.
///
/// ```zig
/// var view: fx.View = .screen(640, 360);
/// view.x = player.x;
/// view.zoom_x = 2;
/// view.zoom_y = 2;
/// try drawWorld(app, minimap, view);
/// ```
///
/// On OpenGL a texture drawn into is read bottom row first, so shown in the
/// interface it wants its `source` turned over; see `drawnUpsideDown`.
pub fn drawWorld(app: *App, into: rhi.Texture, view: View) !void {
    try drawWorldWithoutDebug(app, into, view);
    try drawDebugOverlay(app, into, view);
}

/// `drawWorld` without the `debug` lines over it, for an editor that draws
/// its interface preview over the world first and its marks last, with
/// `drawDebugOverlay`: a material there that reads the screen reads the
/// game's picture, not a selection's outline or a camera's frame.
pub fn drawWorldWithoutDebug(app: *App, into: rhi.Texture, view: View) !void {
    app.sprites.time = @floatCast(app.interface.seconds);
    try view_textures.drawAll(app);
    const clear = try drawDebugUnder(app, .{ .texture = into }, view, app.clear_color);
    try app.sprites.draw(app.gpa, &app.world, &app.assets, &app.tile_sets, &app.snapshots, &app.inherited, .{ .texture = into }, view, clear, app.time.alpha());
}

/// Draw the 3D world through `view` into `into` - a texture made with
/// `.render_target = true` at the view's size - cleared to the background
/// first, with `debug_3d` over it: an editor's view of a 3D scene, through
/// a camera of its own. The 2D world is not drawn.
pub fn drawWorld3D(app: *App, into: rhi.Texture, view: View3D, lighting: Lighting) !void {
    if (!has_3d) return;
    var seen = view;
    seen.every_world = true;
    try draw3D(app, .{ .texture = into }, @intFromFloat(@max(view.width, 1)), @intFromFloat(@max(view.height, 1)), seen, app.clear_color, lighting);
}

/// How `warmUp` draws.
pub const WarmUp = struct {
    /// How many directions the world is drawn in, from where the current
    /// camera stands: ahead, right, behind, left, up and down - the first so
    /// many. Everything a camera turning about on the spot sees is made.
    views: u8 = 6,
    /// The width of what it draws into; nought is the window's.
    width: u32 = 0,
    /// Its height; nought is the window's.
    height: u32 = 0,
    /// Where it puts how long each direction took, in milliseconds - the
    /// first makes the pipelines, the rest mostly draw - if anywhere.
    took_ms: ?*[6]u32 = null,
};

/// Draw the 3D world, as it is now, into a target nobody sees, in a few
/// directions from the current camera: every pipeline the surfaces in sight
/// need is made then, rather than by the first frames a player sees. What a
/// game does behind a loading screen, or as it changes scene. How many
/// directions were drawn; none where there is no 3D world or no camera.
pub fn warmUp(app: *App, options: WarmUp) !u32 {
    if (!has_3d) return 0;
    if (!app.world_on_screen or !app.worlds().has3D()) return 0;
    const width = if (options.width > 0) options.width else @max(app.width, 1);
    const height = if (options.height > 0) options.height else @max(app.height, 1);
    const camera = view3d.currentCamera(app) orelse return 0;
    const first = view3d.viewOf(app, camera, @floatFromInt(width), @floatFromInt(height)) orelse return 0;
    const hidden = try app.device.createTexture(.{
        .width = width,
        .height = height,
        .usage = .{ .sampled = true, .render_target = true },
        .clear_color = app.clear_color.array(),
        .label = "warm-up",
    });
    defer app.device.destroyTexture(hidden);
    const math = @import("fluxion_math");
    const right = math.Vec3.init(1, 0, 0);
    const up = math.Vec3.init(0, 1, 0);
    const quarter = std.math.pi / 2.0;
    const turns = [6]math.Quat{
        .identity,
        math.Quat.fromAxisAngle(up, -quarter),
        math.Quat.fromAxisAngle(up, std.math.pi),
        math.Quat.fromAxisAngle(up, quarter),
        math.Quat.fromAxisAngle(right, quarter),
        math.Quat.fromAxisAngle(right, -quarter),
    };
    var drawn: u32 = 0;
    for (turns[0..@min(options.views, turns.len)], 0..) |turn, at| {
        const began = if (app.io) |io| std.Io.Timestamp.now(io, .awake) else null;
        var seen = first;
        seen.rotation = first.rotation.mul(turn).norm();
        try drawWorld3D(app, hidden, seen, .{ .antialias = true });
        drawn += 1;
        if (options.took_ms) |into| if (app.io) |io| {
            into[at] = @intCast(@divTrunc(began.?.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds, 1_000_000));
        };
    }
    return drawn;
}

/// The 3D world into a target `width` by `height`, and `debug_3d` over it,
/// hidden behind what is in front of it - or over all of it, after a draw
/// with several samples a pixel, whose depth cannot be drawn against.
fn draw3D(app: *App, into: rhi.RenderTarget, width: u32, height: u32, view: View3D, clear: ?Color, lighting: Lighting) !void {
    try app.renderer3d.draw(app, into, width, height, view, clear, lighting);
    if (!app.debug_visible or app.debug_3d_frame.isEmpty()) return;
    const through: debugdraw_rhi.View = .{
        .view_projection = view.matrix(app.device.clip()),
        .width = view.width,
        .height = view.height,
    };
    if (app.renderer3d.last_depth) |depth| if (app.debug_renderer_3d) |*renderer| {
        return renderer.draw(&.{&app.debug_3d_frame}, .{ .color = into, .depth = depth }, through);
    };
    try app.debug_renderer.draw(&.{&app.debug_3d_frame}, .{ .color = into }, through);
}

/// Draw this frame's world-space debug lines over an editor preview: after
/// `drawWorldWithoutDebug` and `drawControlPreview`.
pub fn drawDebugOverlay(app: *App, into: rhi.Texture, view: View) !void {
    if (app.debug_visible) try drawDebug(app, .{ .texture = into }, view);
}

/// Whether a texture `drawWorld` drew into comes out upside down when drawn
/// as a picture: what the device says of what it draws - true on OpenGL,
/// whose framebuffers count rows from the bottom.
pub fn drawnUpsideDown(app: *const App) bool {
    return app.device.caps().features.render_target_origin_bottom_left;
}

/// Clear `into` to `clear` - the background, or nothing over a 3D layer
/// - and draw `debug_under` on it, for the sprites to go over: the colour
/// the sprites should clear to, which is none once this has cleared. With
/// nothing under the world - the usual case - no pass is made, and the
/// sprites clear as they always did.
fn drawDebugUnder(app: *App, into: rhi.RenderTarget, view: View, clear: ?Color) !?Color {
    app.debug_under_stats = .{};
    if (!app.debug_visible) return clear;
    if (app.debug_under_frame.isEmpty() and app.debug_under_steps.isEmpty()) return clear;
    try app.debug_renderer.draw(&.{ &app.debug_under_steps, &app.debug_under_frame }, .{
        .color = into,
        .clear = if (clear) |color| color.array() else null,
    }, .{
        .view_projection = view.matrix(app.device.clip()),
        .width = view.width,
        .height = view.height,
    });
    app.debug_under_stats = app.debug_renderer.stats;
    return null;
}

fn drawDebug(app: *App, into: rhi.RenderTarget, view: View) !void {
    try app.debug_renderer.draw(&.{ &app.debug_steps, &app.debug_frame }, .{ .color = into }, .{
        .view_projection = view.matrix(app.device.clip()),
        .width = view.width,
        .height = view.height,
    });
}

/// Start a frame from the background, for a frame that draws no world.
fn clearTarget(app: *App, into: rhi.RenderTarget) !void {
    const list = app.device.begin();
    try list.beginPass(.{ .color = .{ .target = into, .clear_color = app.clear_color.array() } });
    try list.endPass();
    try app.device.submit();
}

/// Draw one frame into a texture of its own and hand back the pixels: four
/// bytes each, top row first, owned by the caller. The same passes as a
/// frame on screen, so a capture shows what a player sees.
pub fn capture(app: *App, gpa: Allocator, width: u32, height: u32) ![]u8 {
    const texture = try app.device.createTexture(.{
        .width = width,
        .height = height,
        .usage = .{ .sampled = true, .render_target = true },
        .clear_color = app.clear_color.array(),
        .label = "capture",
    });
    defer app.device.destroyTexture(texture);

    try drawLayers(app, .{ .texture = texture }, @floatFromInt(width), @floatFromInt(height));
    return app.device.readTexture(texture, gpa);
}

/// Draw one frame at the target's size into a PNG file: what `--capture`
/// asks for. `res://` is taken, as everywhere. `error.NoIo` without
/// `Options.io`.
pub fn saveCapture(app: *App, path: []const u8) !void {
    const io = app.io orelse return error.NoIo;
    const file = try app.project.osPath(app.gpa, path);
    defer app.gpa.free(file);

    const pixels = try capture(app, app.gpa, app.width, app.height);
    defer app.gpa.free(pixels);

    try image.png.writeFile(app.gpa, io, file, .{
        .width = app.width,
        .height = app.height,
        .pixels = pixels,
        .row_pitch = app.width * 4,
    }, .{});
}
