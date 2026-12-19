// SPDX-License-Identifier: MIT OR Apache-2.0

//! What a project says a game opens with, opened: its boot splash while it
//! reads, its autoloads - each named after its file and kept when the scene
//! changes - and then its main scene.

const std = @import("std");

const ecs = @import("fluxion_ecs");

const App = @import("../App.zig");
const Project = @import("Project.zig");
const plugins = @import("plugins.zig");
const background_load = @import("../assets/background_load.zig");
const components = @import("../scene/components.zig");
const layers = @import("../render/layers.zig");
const Script = @import("../script/script.zig").Script;

const log = std.log.scoped(.fluxion_engine);

/// Open what the project says a game opens with: its boot splash while it
/// reads, its autoloads - each named after its file and kept when the scene
/// changes - and then its main scene. What `Options.open_project` does at
/// `startup`.
pub fn open(app: *App) !void {
    const settings = app.project.settings orelse return;
    const application = settings.application;
    if (application.boot_splash.show) showBootSplash(app, application.boot_splash);
    try openAutoloads(app);
    // `--scene res://levels/two.json` opens that scene instead: for trying one.
    var main_scene = application.main_scene;
    if (app.commandArgument("scene")) |named| if (named.len > 0) {
        main_scene = named;
    };
    if (main_scene.len > 0) {
        readModelsOf(app, main_scene);
        try app.openScene(try app.loadScene(main_scene));
    }
}

/// The models the scene at `path` names, read first on the loading threads
/// - each model's meshes and pictures steps on whichever is free, this
/// thread helping - and then taken by the scene's own read as made: not one
/// after another on this thread, which was most of a large scene's start.
/// Where that goes wrong, the scene reads them itself as before, and says
/// what is wrong then.
fn readModelsOf(app: *App, path: []const u8) void {
    if (comptime !background_load.threaded) return;
    background_load.startModels(app, path) catch return;
    app.finishLoad(path) catch {};
}

/// The project's `application.autoload` list, made: each scene or script an
/// entity named after its file, which a scene change leaves - after the
/// singletons of the plugins it turns on, which those find. What
/// `openProject` does before the main scene, for a tool that opens another.
pub fn openAutoloads(app: *App) !void {
    const settings = app.project.settings orelse return;
    try plugins.openAutoloads(app);
    for (settings.application.autoload) |path| {
        // A row added to the list and never given a file.
        if (path.len == 0) continue;
        autoload(app, path, std.Io.Dir.path.stem(path)) catch |err| {
            log.err("the autoload {s} did not open: {t}", .{ path, err });
            return err;
        };
    }
}

/// One autoload: a script on an entity of its own, or a scene's instance,
/// named `name`.
pub fn autoload(app: *App, path: []const u8, name: []const u8) !void {
    const made = if (std.ascii.endsWithIgnoreCase(path, ".flux")) blk: {
        const file = try app.loadScript(path);
        break :blk try app.world.spawnWith(.{Script.of(file)});
    } else try app.instantiate(try app.loadScene(path), .none);
    try app.setFreeName(made, name);
}

/// A frame of the project's boot splash: its colour, and its picture in the
/// middle of the window. Nothing without a window.
fn showBootSplash(app: *App, splash: Project.Application.BootSplash) void {
    if (app.window == null) return;
    const kept = app.clear_color;
    defer app.clear_color = kept;
    app.clear_color = splash.color;
    var shown: ?ecs.Entity = null;
    if (splash.image.len > 0) {
        if (app.assets.loadTexture(splash.image, .{ .filter = .linear })) |picture| {
            const middle = app.screenToWorld(@as(f32, @floatFromInt(app.game_area.width)) / 2, @as(f32, @floatFromInt(app.game_area.height)) / 2);
            shown = app.world.spawnWith(.{ components.Transform2D.at(middle.x, middle.y), components.Sprite.of(picture) }) catch null;
        } else |err| log.warn("the boot splash's picture {s} did not read: {t}", .{ splash.image, err });
    }
    defer if (shown) |e| app.world.despawn(e);
    layers.render(app) catch |err| log.warn("the boot splash was not drawn: {t}", .{err});
}
