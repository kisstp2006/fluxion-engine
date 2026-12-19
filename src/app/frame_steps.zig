// SPDX-License-Identifier: MIT OR Apache-2.0

//! One frame, in order: the engine's own passes and the game's stages
//! between them, as lists `App.step` runs. Read top to bottom, they are
//! what a frame does.
//!
//! A pass is a function of the app. **After every pass the signals it said
//! are heard**, so what a timer's `timeout`, a button's `pressed` or a
//! particle emitter's `finished` sets off happens before the next pass, and
//! nothing waits for a later one to be heard. A stage's systems are heard
//! after each system the same way: see `core/schedule.zig`.
//!
//! What a pass moves by is `app.time.delta`: the frame's, or inside the
//! fixed steps, the step's.

const std = @import("std");

const App = @import("../App.zig");
const Interface = @import("../ui/interface.zig");
const Stage = @import("../core/schedule.zig").Stage;
const States = @import("../core/states.zig");
const animation = @import("../animation/animation.zig");
const expressions = @import("../animation/expressions.zig");
const avatars = @import("../animation/avatars.zig");
const springs = @import("../animation/springs.zig");
const skeleton = @import("../render/skeleton.zig");
const ragdolls3d = @import("../physics3d/ragdolls3d.zig");
const cameras = @import("../render/cameras.zig");
const current_scene = @import("../scene/current_scene.zig");
const display = @import("display.zig");
const game_clocks = @import("../time/game_clocks.zig");
const hierarchy = @import("../scene/hierarchy.zig");
const layers = @import("../render/layers.zig");
const particles = @import("../render/particles.zig");
const particles3d = @import("../render/particles3d.zig");
const decals = @import("../render/decals.zig");
const ray_casts = @import("../physics/ray_casts.zig");
const ray_casts3d = @import("../physics3d/ray_casts3d.zig");

/// Whether this engine was built with the 3D world: see `-D3d`.
const has_3d = @import("engine_options").has_3d;
const sprite_frames = @import("../animation/sprite_frames.zig");
const tile_chunks = @import("../tiles/tile_chunks.zig");
const timer = @import("../time/timer.zig");
const touch_button = @import("../ui/touch_button.zig");
const tree = @import("../scene/tree.zig");
const switching = @import("../scene/switching.zig");
const tween = @import("../animation/tween.zig");
const web = @import("../net/web.zig");
const session = @import("../net/session.zig");

const FrameStats = @import("frame_stats.zig").FrameStats;

const log = std.log.scoped(.fluxion_engine);

/// One thing a frame does.
pub const Step = union(enum) {
    /// The engine's own work, after which the signals are heard.
    pass: *const fn (app: *App) anyerror!void,
    /// The game's systems of a stage.
    stage: Stage,
    /// As many fixed steps as the time that passed makes room for, each one
    /// of these steps; with `app.time.delta` the step's and the input's
    /// edges counted since the last.
    fixed_steps: []const Step,
};

/// What every frame does with the window's news, even one that runs
/// nothing else because the program is in the background.
pub const news = [_]Step{
    // The web's answers, whoever asked: nothing on its way is lost while
    // the program is away.
    .{ .pass = web.collect },
    // What the session's peers sent: a server whose window is behind
    // another keeps its players.
    .{ .pass = session.collect },
    .{ .pass = touch_button.update },
    .{ .pass = actions },
    .{ .pass = fitGameArea },
};

/// The rest of a frame, unless the program is in the background.
pub const order = [_]Step{
    .{ .pass = tick },
    .{ .pass = fingers },
    .{ .pass = freshFrame },
    .{ .pass = feedInterface },
    .{ .pass = commands },
    // A dedicated server's terminal: the lines typed since the last frame,
    // the game's to read this one.
    .{ .pass = terminalLines },
    .{ .pass = States.changeAsked },
    .{ .pass = bodiesBeforeTheSteps },

    // The frame's input: each script's `input` and `unhandled_input`, then
    // the game's systems, then the engine's keys and what the pointer is
    // over - after the game's own input systems, which may take the
    // pointer with `input.setAsHandled`.
    .{ .pass = scriptsHearInput },
    .{ .stage = .input },
    .{ .pass = engineKeys },
    .{ .pass = pointerSpeed },
    .{ .pass = picking },

    .{ .fixed_steps = &fixed_step },

    // What moves with the frame's time, before the game's `.update`
    // systems: a timer's `timeout` or a tween's `finished` is heard by
    // what runs after.
    .{ .pass = freshInherited },
    .{ .pass = gameClocks },
    .{ .pass = frameTimers },
    .{ .pass = tween.update },
    .{ .pass = animation.update },
    .{ .pass = ragdolls },
    .{ .pass = skeletons },
    .{ .pass = sprite_frames.update },
    .{ .pass = scriptsUpdate },
    .{ .stage = .update },
    .{ .stage = .late },
    // Deferred signal calls: after `.late`, before the engine's own
    // passes, so what they despawn is gone by the draw.
    .{ .pass = deferredSignals },

    // The engine's own passes, after the game's: the scene `changeScene`
    // asked for, a load with no thread of its own worked a piece, whatever
    // hung from something despawned gone with it, every player's sound as
    // its component says and every emitter's particles moved on - and
    // then what the dead left let go of.
    .{ .pass = current_scene.openAsked },
    .{ .pass = backgroundLoads },
    .{ .pass = @import("../assets/streaming.zig").update },
    .{ .pass = tree.despawnOrphans },
    .{ .pass = tile_chunks.despawnOrphans },
    // What was spawned under something switched off this frame, off too
    // before anything is drawn.
    .{ .pass = switching.settle },
    .{ .pass = sound },
    .{ .pass = emitters },
    .{ .pass = scriptsEndOfFrame },
    // The frame's network news let go of, and what it sent gone out.
    .{ .pass = session.endOfFrame },
    .{ .pass = forgetTheDead },
    // A texture given its chain of levels is made again under its handle,
    // the old one let go of: before anything this frame - the layout's
    // pictures, the draw - takes the handle, never between the two.
    .{ .pass = textureMips },

    // Every animated sprite's frame in its Sprite, and every smoothed
    // camera a step nearer, after all that could change them; then what
    // the frame shows, laid out and drawn.
    .{ .pass = sprite_frames.show },
    .{ .pass = cameras.follow },
    .{ .pass = debugViews },
    // Every avatar's eyes on what it looks at, what hangs from it swung,
    // then its expressions - its look's among them - in its morphs, after
    // all that could change them.
    .{ .pass = avatars.update },
    .{ .pass = springBones },
    .{ .pass = expressions.update },
    .{ .pass = freshInherited },
    .{ .pass = layOut },
    .{ .pass = skeletons },
    .{ .pass = bones },
    .{ .pass = draw },
};

/// What each of `order`'s steps is called, in its order: what a frame's
/// stats name the step it spent longest in by.
pub const order_names = [_][]const u8{
    "tick",                 "fingers",             "freshFrame",                 "feedInterface",  "commands",         "terminalLines",           "States.changeAsked",
    "bodiesBeforeTheSteps", "scriptsHearInput",    "stage input",                "engineKeys",     "pointerSpeed",     "picking",                 "fixed steps",
    "freshInherited",       "gameClocks",          "frameTimers",                "tween.update",   "animation.update", "ragdolls3d.update",       "skeleton.update",
    "sprite_frames.update", "scriptsUpdate",       "stage update",               "stage late",     "deferredSignals",  "current_scene.openAsked", "backgroundLoads",
    "streaming.update",     "tree.despawnOrphans", "tile_chunks.despawnOrphans", "switching.settle", "sound",          "emitters",         "scriptsEndOfFrame",       "session.endOfFrame",
    "forgetTheDead",        "textureMips",         "sprite_frames.show",         "cameras.follow", "debugViews",       "avatars.update",          "springs.update",          "expressions.update",      "freshInherited",          "layOut",
    "skeleton.update",      "skeleton.drawBones",  "draw",
};

comptime {
    std.debug.assert(order_names.len == order.len);
}

/// One fixed step.
pub const fixed_step = [_]Step{
    .{ .pass = freshStep },
    .{ .pass = fixedTimers },
    .{ .pass = scriptsFixed },
    .{ .stage = .fixed },
    .{ .pass = navigationAvoidance },
    .{ .pass = physics },
    .{ .pass = fixedEdgesHeard },
};

/// Run `steps`, in order.
pub fn run(app: *App, steps: []const Step) anyerror!void {
    // The frame's own steps are each timed while its stats are kept: which
    // one a slow frame spent longest in.
    const timed = steps.ptr == &order and app.frame_stats.keeping();
    if (timed) app.frame_stats.step_names = &order_names;
    for (steps, 0..) |step, at| {
        const began = if (timed) app.frame_stats.start(app.io) else null;
        defer if (timed) app.frame_stats.stepTook(at, FrameStats.took(app.io, began));
        switch (step) {
            .pass => |pass| {
                try pass(app);
                try app.signals.drain(app);
            },
            .stage => |stage| try app.schedule.run(stage, app),
            .fixed_steps => |inner| {
                const started = app.frame_stats.start(app.io);
                defer app.frame_stats.fixed_ns += FrameStats.took(app.io, started);
                try fixedSteps(app, inner);
            },
        }
    }
}

fn fixedSteps(app: *App, steps: []const Step) anyerror!void {
    // A backlog too big to work through is dropped. See
    // `Time.max_fixed_steps`.
    app.time.dropBacklog();
    {
        // Inside, the edges are counted since the last step and
        // `time.delta` is the step. Both are put back with `defer`, so a
        // step that fails leaves nothing wrong for what comes after.
        app.input.clock = .fixed;
        defer app.input.clock = .frame;
        const frame_delta = app.time.delta;
        app.time.delta = app.time.fixed_delta;
        defer app.time.delta = frame_delta;
        app.debug.canvas = &app.debug_steps;
        defer app.debug.canvas = &app.debug_frame;
        app.debug_under.canvas = &app.debug_under_steps;
        defer app.debug_under.canvas = &app.debug_under_frame;

        while (app.time.takeFixedStep()) |_| try run(app, steps);
    }
    // A paused frame gives the fixed stage no time, and so no edges: a key
    // pressed on a pause menu must not reach the first step after it.
    if (app.time.delta == 0) app.input.endFixedStep();
}
/// Every action from this frame's keys, buttons, sticks and touch buttons,
/// for the interface and the first system alike.
fn actions(app: *App) anyerror!void {
    app.input.updateActions();
    for (app.tool_windows.items) |tool| tool.input.updateActions();
}

/// The area the game is drawn in, and the interface's scale, fitted to the
/// window as it is now.
fn fitGameArea(app: *App) anyerror!void {
    display.fitGameArea(app);
    display.fitInterface(app);
}

// The frame's start.

/// The clock moved on. Coming back from the background starts it again, so
/// the time away is not a frame.
fn tick(app: *App) anyerror!void {
    if (app.input.justResumed()) app.time.restart();
    app.time.tick();
}

/// What the fingers made - taps, swipes, two fingers' pinch - for the
/// scripts to hear with the rest of the frame's input.
fn fingers(app: *App) anyerror!void {
    app.input.trackFingers(app.time.unscaled_delta);
}

/// The 3D world's own passes, which an engine built without it has none
/// of: a ragdoll's bones, a skeleton's pose, and its bones drawn.
fn ragdolls(app: *App) anyerror!void {
    if (has_3d) try ragdolls3d.update(app);
}

fn skeletons(app: *App) anyerror!void {
    if (has_3d) try skeleton.update(app);
}

fn springBones(app: *App) anyerror!void {
    if (has_3d) try springs.update(app, app.time.delta);
}

fn bones(app: *App) anyerror!void {
    if (has_3d) try skeleton.drawBones(app);
}

/// What is inherited worked out afresh, the schedule told of the pause - a
/// game that wrote `paused` itself is taken at its word - and the frame's
/// debug shapes aged.
fn freshFrame(app: *App) anyerror!void {
    app.inherited.forget();
    app.smoothing.beginFrame();
    app.schedule.paused = app.paused;
    app.debug_frame.advance(app.time.delta);
    app.debug_3d_frame.advance(app.time.delta);
    app.debug_under_frame.advance(app.time.delta);
}

/// The interface's input, before the `.input` stage, so a game system can
/// ask `app.ui.wantsPointer()` about this frame. Only for a game that has
/// an interface.
fn feedInterface(app: *App) anyerror!void {
    if (!app.hasInterface()) return;
    if (!app.interface.fillFaces(&app.assets).isEmpty()) app.ui.setMeasurer(Interface.measurer(&app.interface.faces));
    // Asked of the system when the wheel turned, so a changed setting is
    // taken at once - and only then, since on Linux asking reads a file.
    if (app.input.wheel.x != 0 or app.input.wheel.y != 0) {
        if (app.window) |*window| app.interface.scroll_lines = window.scrollLines();
    }
    try app.interface.feed(app.gpa, &app.ui, &app.input, &app.clipboard, app.time.unscaled_delta);
}

/// What was asked for outside any system - between frames, by a tool - done
/// before the first system of this one.
fn commands(app: *App) anyerror!void {
    try app.commands.apply();
}

fn terminalLines(app: *App) anyerror!void {
    app.terminal_lines = app.terminal.take();
}

/// Bodies are synced before each fixed step. A frame with no time - and the
/// first, which has no time to step - is synced here instead, so the
/// queries find what was spawned, and so is a paused game's, whose steps
/// move no body.
fn bodiesBeforeTheSteps(app: *App) anyerror!void {
    app.bodies.beginFrame();
    if (has_3d) app.bodies3d.beginFrame();
    if (app.time.delta == 0 or app.paused) {
        try app.bodies.sync(app);
        if (has_3d) try app.bodies3d.sync(app);
    }
}

// The input.

fn scriptsHearInput(app: *App) anyerror!void {
    try app.passScripts(.input);
}

/// The engine's own keys: quitting, the fullscreen key, the debug views.
fn engineKeys(app: *App) anyerror!void {
    if (app.quit_key) |key| {
        if (app.input.justPressed(key)) app.quit();
    }
    if (app.fullscreen_key) |key| {
        if (app.input.justPressed(key)) app.toggleFullscreen() catch |err| {
            log.warn("could not change fullscreen: {t}", .{err});
        };
    }
    if (app.debug_key) |key| {
        if (app.input.justPressed(key)) app.debug_visible = !app.debug_visible;
    }
}

/// The pointer's speed, from everything this frame has said of it,
/// including what an `.input` system put in.
fn pointerSpeed(app: *App) anyerror!void {
    app.input.trackPointer(app.time.unscaled_delta);
}

/// What the pointer is over in the world, pressed and let go of: before the
/// first step.
fn picking(app: *App) anyerror!void {
    try app.picking.update(app);
    if (has_3d) try app.picking3d.update(app);
}

// A fixed step.

/// What is inherited worked out afresh, the step's debug shapes aged, and
/// where everything was before this step kept, to draw between steps.
fn freshStep(app: *App) anyerror!void {
    app.inherited.forget();
    app.debug_steps.advance(app.time.fixed_delta);
    app.debug_under_steps.advance(app.time.fixed_delta);
    try hierarchy.snapshot(app.gpa, &app.world, &app.snapshots);
    if (has_3d) try hierarchy.snapshot3D(app.gpa, &app.world, &app.snapshots3d);
}

fn fixedTimers(app: *App) anyerror!void {
    try timer.count(app, .fixed);
}

fn scriptsFixed(app: *App) anyerror!void {
    try app.passScripts(.{ .fixed = app.time.delta });
}

/// After the game's `.fixed` systems, so what they wrote into the components
/// is in this step. Nothing moves a paused game's bodies: there is one
/// physics. What the step found each area holding, and what each ray met,
/// is said before the systems of the next step run.
fn physics(app: *App) anyerror!void {
    if (app.paused) return;
    // A project with one world alone steps that world's physics alone.
    const kinds = app.worlds();
    if (kinds.has2D()) {
        try app.bodies.sync(app);
        try app.physics.step(app.time.delta, &app.jobs);
        try app.bodies.afterStep(app);
        try app.areas.update(app);
        try ray_casts.updateAll(app);
    }
    if (!has_3d or !kinds.has3D()) return;
    try app.bodies3d.sync(app);
    try app.physics3d.step(app.time.delta);
    try app.bodies3d.afterStep(app);
    try app.areas3d.update(app);
    try ray_casts3d.updateAll(app);
}

/// What the agents said they want this step, each given the velocity that
/// keeps it out of the others' way - heard before the physics step, so a
/// character moved by it moves in this step.
fn navigationAvoidance(app: *App) anyerror!void {
    if (app.paused) return;
    try app.navigation.avoid(app, app.time.delta);
}

/// Seen, so gone: the next step hears only what comes after.
fn fixedEdgesHeard(app: *App) anyerror!void {
    app.input.endFixedStep();
}

// What moves with the frame.

/// What is inherited worked out afresh: what the systems changed of it is
/// seen by what comes after.
fn freshInherited(app: *App) anyerror!void {
    app.inherited.forget();
}

fn gameClocks(app: *App) anyerror!void {
    app.clocks.step(app.time.delta, app, game_clocks.runsIn);
}

fn frameTimers(app: *App) anyerror!void {
    try timer.count(app, .update);
}

fn scriptsUpdate(app: *App) anyerror!void {
    try app.passScripts(.{ .update = app.time.delta });
}

fn deferredSignals(app: *App) anyerror!void {
    try app.signals.flushDeferred(app);
}

// The engine's own passes.

fn backgroundLoads(app: *App) anyerror!void {
    app.loads.work();
}

fn sound(app: *App) anyerror!void {
    try app.audio.update(app);
}

fn emitters(app: *App) anyerror!void {
    try particles.update(app, app.time.delta, .game);
    if (!has_3d) return;
    try particles3d.update(app, app.time.delta, .game);
    try decals.age(app, app.time.delta);
}

/// The scripts of the dead, and of what lost its `Script`, hear `exit` in
/// the frame it happened.
fn scriptsEndOfFrame(app: *App) anyerror!void {
    try app.passScripts(.end_of_frame);
}

fn forgetTheDead(app: *App) anyerror!void {
    app.forgetTheDead();
}

/// The chains of levels the last frame's 3D surfaces asked their pictures
/// for, made between frames: before this frame lays out or draws anything,
/// which would hold a texture the swap lets go of. See `Assets.wantMips`.
fn textureMips(app: *App) anyerror!void {
    app.assets.makeWantedMips();
}

fn debugViews(app: *App) anyerror!void {
    if (app.debug_visible and app.debug_views.any()) try app.debug_views.draw(app);
}

// What the frame shows.

/// The interface laid out - every `.ui` system under one root - and the
/// tool windows'.
fn layOut(app: *App) anyerror!void {
    if (app.hasInterface()) {
        app.interface.commands = &.{};
        app.ui.begin(app.interface.surface(@floatFromInt(app.game_area.width), @floatFromInt(app.game_area.height)));
        {
            // One root for every `.ui` system: fluxion-ui makes the first
            // element the root, so a second system's would land beside it.
            // `.grow`, because fluxion-ui gives a `.fit` root its content's
            // height.
            app.ui.open(.{ .width = .grow, .height = .grow });
            defer app.ui.close();
            try app.schedule.run(.ui, app);
        }
        app.interface.commands = try app.ui.end();
        app.cursors.want(app.ui.cursor());
        if (app.window) |*window| {
            app.cursors.apply(window);
            app.interface.applyTextInput(&app.ui, window.handle);
        }
    }
    for (app.tool_windows.items) |tool| try tool.layOut(app);
}

/// The frame drawn, and the tool windows'. Nothing to draw on while the
/// window is minimized, or while Android has taken the surface away.
/// The hash of the last reason the graphics device gave for a frame it
/// refused: the same one is said once.
var last_refusal: u64 = 0;

/// A frame the graphics device refused - what it was asked makes no sense,
/// a texture let go of while held - is said with the device's reason and
/// passed over, rather than ending the program: the next may be drawn, and
/// an editor keeps what was not saved. Any other error ends it as before.
pub fn refused(app: *App, err: anyerror) anyerror!void {
    if (err != error.InvalidArgument and err != error.InvalidHandle) return err;
    const reason = app.device.diagnostics();
    const hash = std.hash.Wyhash.hash(@intFromError(err), reason);
    if (hash == last_refusal) return;
    last_refusal = hash;
    log.warn("the graphics device refused a frame ({t}): {s}", .{ err, reason });
    // Where it was refused, in a build that traces errors.
    if (@errorReturnTrace()) |trace| std.debug.dumpErrorReturnTrace(trace);
}

fn draw(app: *App) anyerror!void {
    const started = app.frame_stats.start(app.io);
    defer app.frame_stats.draw_ns += FrameStats.took(app.io, started);
    if (app.windowMode() != .minimized and !app.input.surface_lost) layers.render(app) catch |err| try refused(app, err);
    for (app.tool_windows.items) |tool| tool.render(app) catch |err| try refused(app, err);
    // The pictures views keep from frame to frame, swapped; those no view
    // asked for lately let go of.
    app.smoothing.endFrame(&app.device);
    // Letting go of what the draw no longer needs is timed apart: meshes
    // unused for a while give their buffers back here.
    const tidying = app.frame_stats.start(app.io);
    if (has_3d) {
        app.meshes.tick(app.gpa, &app.device);
        app.renderer3d.tick(app.gpa);
    }
    // What the driver moved out of a full card, made again once it has room:
    // see `memory_watch.zig`.
    if (app.memory_watch.due(app.time.unscaled_delta)) if (app.memory_watch.saw(app.device.memory())) {
        log.info("the driver moved some of what the game drew into out of the card's memory: its render targets are made again, back in it", .{});
        if (has_3d) app.renderer3d.remakeTargets(app.gpa);
        app.screen_texture.forgetPictures();
    };
    app.frame_stats.tidy_ns += FrameStats.took(app.io, tidying);
}
