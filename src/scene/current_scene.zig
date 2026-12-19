// SPDX-License-Identifier: MIT OR Apache-2.0

//! The scene the game is playing: what `App.openScene` opened, its roots,
//! and the one `App.changeScene` asked for, opened at the end of the frame.
//!
//! What does not belong to the scene - an autoload, what the game spawned at
//! the top of the tree itself - stays when it changes.

const std = @import("std");
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const json = @import("fluxion_json");

const App = @import("../App.zig");
const scene = @import("scene.zig");
const hierarchy = @import("hierarchy.zig");
const SceneHandle = @import("../assets/scene_table.zig").SceneHandle;

const Entity = ecs.Entity;
const log = std.log.scoped(.fluxion_engine);

pub const CurrentScene = struct {
    /// The scene opened last; `.none` before one has.
    handle: SceneHandle = .none,
    /// Its roots: what the next scene takes away.
    roots: std.ArrayList(Entity) = .empty,
    /// The scene asked for, to open at the end of the frame.
    next: ?SceneHandle = null,

    pub fn deinit(self: *CurrentScene, gpa: Allocator) void {
        self.roots.deinit(gpa);
    }

    /// No scene playing, as a world thrown away leaves none.
    pub fn clear(self: *CurrentScene, _: *App) void {
        self.roots.clearRetainingCapacity();
        self.handle = .none;
    }

    /// The first living entity at the top of the scene - the one root of a
    /// scene that has one - or `.none` before a scene is open.
    pub fn root(self: *const CurrentScene, world: *const ecs.World) Entity {
        for (self.roots.items) |held| if (world.isAlive(held)) return held;
        return .none;
    }
};

/// Play `scene_handle` now: the roots of the one playing go, with
/// everything that hangs from them, and it is read in their place.
pub fn open(app: *App, scene_handle: SceneHandle) !void {
    const held = app.scenes.get(scene_handle) orelse return error.NoSuchScene;
    const playing = &app.current_scene;
    // Gone first, so the next is read with its own UUIDs even when it is
    // the same scene again.
    for (playing.roots.items) |root| try app.despawnTree(root);
    playing.roots.clearRetainingCapacity();
    playing.handle = .none;
    var made: std.ArrayList(Entity) = .empty;
    defer made.deinit(app.gpa);
    // What is wrong with the file is said with where it is - the line, the
    // column and the value's path - not only as an error's name.
    var diagnostics: json.Diagnostics = .{};
    // Pictures and material files read ahead for it that it did not ask
    // for are asked for by nothing now.
    defer app.assets.forgetAhead();
    defer app.materials.forgetAhead(app.gpa);
    _ = scene.read(app, held.bytes, .{ .spawned = &made, .diagnostics = &diagnostics }) catch |err| {
        if (err != error.OutOfMemory) log.err("{s}: {f}", .{ app.sceneSource(scene_handle) orelse "the scene", diagnostics });
        return err;
    };
    for (made.items) |e| {
        if (hierarchy.parentOf(&app.world, e).isNone() and !app.scene_components.keepsOut(&app.world, e)) try playing.roots.append(app.gpa, e);
    }
    playing.handle = scene_handle;
}

/// The scene `App.changeScene` asked for, opened: at the end of the frame,
/// before the engine's own passes, so what hung from the old one goes with
/// it this frame. One that does not open is said, and the old one is gone.
pub fn openAsked(app: *App) !void {
    const next = app.current_scene.next orelse return;
    app.current_scene.next = null;
    open(app, next) catch |err| {
        log.err("the scene {s} did not open: {t}", .{ app.sceneSource(next) orelse "?", err });
        app.warm_on_change = null;
        return;
    };
    // The world drawn once, where no one sees it, before the first frame of
    // it that is shown: see `App.changeSceneWarm`.
    if (app.warm_on_change) |options| {
        app.warm_on_change = null;
        const began = if (app.io) |io| std.Io.Timestamp.now(io, .awake) else null;
        var took: [6]u32 = @splat(0);
        var timed = options;
        timed.took_ms = &took;
        const drawn = @import("../render/layers.zig").warmUp(app, timed) catch |err| blk: {
            log.warn("the scene {s} was not drawn ahead: {t}", .{ app.sceneSource(next) orelse "?", err });
            break :blk 0;
        };
        if (app.io) |io| log.info("the scene {s} drawn ahead in {d} directions: {d} ms (each: {any} ms)", .{ app.sceneSource(next) orelse "?", drawn, @divTrunc(began.?.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds, 1_000_000), took[0..drawn] });
    }
}
