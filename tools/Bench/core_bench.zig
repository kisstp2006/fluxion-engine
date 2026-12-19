// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the C# core's bench (tools/Bench/Fluxion.Core.Bench) measures of the
//! tree, done by this engine: a tree of entities built, named and walked,
//! paths and names looked up, a component read by entity, entities hung
//! elsewhere, branches despawned, a headless frame, and a Flux script's
//! update and await of the next frame, and a scene of scripted entities read
//! with the frame that starts them, and written. Each case is the best of
//! several runs.
//!
//! zig build bench-core -Doptimize=ReleaseFast

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Entity = fx.Entity;
const Transform2D = fx.Transform2D;
const Parent = fx.Parent;

const parent_count = 100;
const children_each = 99;
const entity_count = parent_count * (children_each + 1);
const runs = 5;
const lookups = 100_000;
const walks = 1_000;
const moves = 100;
const warm_up_frames = 1_000;
const measured_frames = 20_000;
const script_count = 10_000;
const script_warm_up_frames = 100;
const script_frames = 500;
/// What the C# bench's `Mover` script does: a field of its own moved on each frame.
const mover_script =
    \\struct Mover {
    \\    var x: float = 0;
    \\
    \\    fn update(self, dt: float) {
    \\        self.x += dt;
    \\    }
    \\}
;
/// What the C# bench's `Checker` script does: the mover, asking its entity
/// whether it is alive first, an engine call on each frame.
const checker_script =
    \\struct Checker {
    \\    var x: float = 0;
    \\
    \\    fn update(self, dt: float) {
    \\        if (self.entity.alive()) { self.x += dt; }
    \\    }
    \\}
;
/// What the C# bench's `Guard` script holds: five fields a scene gives, one
/// seen as it starts.
const guard_script =
    \\var started = 0;
    \\struct Guard {
    \\    @export var hp: int = 10;
    \\    @export var speed: float = 1.5;
    \\    @export var motto: string = "halt";
    \\    @export var path: [vec2];
    \\    @export @entity var target: any = null;
    \\
    \\    fn ready(self) {
    \\        if (self.hp == 42) { started += 1; }
    \\    }
    \\}
;
/// The guard's next version, as the C# reload bench's: one field more.
const guard_script_next =
    \\var started = 0;
    \\struct Guard {
    \\    @export var hp: int = 10;
    \\    @export var speed: float = 1.5;
    \\    @export var motto: string = "halt";
    \\    @export var path: [vec2];
    \\    @export @entity var target: any = null;
    \\    @export var armor: int = 5;
    \\
    \\    fn ready(self) {
    \\        if (self.hp == 42) { started += 1; }
    \\    }
    \\}
;
/// What the C# bench's `Waiter` script does: a loop that moves a field and awaits the next frame.
const waiter_script =
    \\struct Waiter {
    \\    var x: float = 0;
    \\
    \\    fn ready(self) {
    \\        self.run();
    \\    }
    \\
    \\    fn run(self) {
    \\        while (true) {
    \\            self.x += 1.0;
    \\            await app.nextFrame();
    \\        }
    \\    }
    \\}
;

const Tree = struct {
    roots: [parent_count]Entity,
    children: [parent_count * children_each]Entity,
};

fn since(io: std.Io, began: std.Io.Timestamp) f64 {
    return @floatFromInt(began.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds);
}

/// The C# bench's scene, as this engine writes a script: its file, and its
/// fields as `exports`.
fn sceneOfGuards(gpa: std.mem.Allocator, count: usize) ![]u8 {
    var text: std.Io.Writer.Allocating = .init(gpa);
    errdefer text.deinit();
    const w = &text.writer;
    try w.writeAll("{ \"fluxion_scene\": 3, \"entities\": [\n");
    for (0..count) |index| {
        try w.print("  {{ \"uuid\": \"00000000-0000-4000-8000-{d:0>12}\", \"Script\": {{ \"source\": \"res://guard.flux\" }}, " ++
            "\"exports\": {{ \"hp\": 42, \"speed\": 2.5, \"motto\": \"go\", \"path\": [[0, 0], [16, 0]], " ++
            "\"target\": \"00000000-0000-4000-8000-000000000000\" }} }}{s}\n", .{ index, if (index + 1 < count) "," else "" });
    }
    try w.writeAll("] }\n");
    return text.toOwnedSlice();
}

fn headlessApp(gpa: std.mem.Allocator, io: std.Io) !*App {
    return App.create(gpa, .{ .headless = true, .io = io });
}

/// A hundred named roots, each with ninety-nine named children, made as this
/// engine makes them: the parent a component given at the spawn.
fn build(app: *App, tree: *Tree) !void {
    var name: [32]u8 = undefined;
    for (0..parent_count) |p| {
        const root = try app.world.spawnWith(.{Transform2D{}});
        try app.setName(root, try std.fmt.bufPrint(&name, "group {d}", .{p}));
        tree.roots[p] = root;
        for (0..children_each) |c| {
            const child = try app.world.spawnWith(.{ Transform2D{ .x = 1 }, Parent.of(root) });
            try app.setName(child, try std.fmt.bufPrint(&name, "child {d}", .{c}));
            tree.children[p * children_each + c] = child;
        }
    }
}

/// Every child of every root touched: its index added up, so none is skipped.
fn walkAll(app: *App, tree: *const Tree) usize {
    var seen: usize = 0;
    for (tree.roots) |root| {
        for (app.children(root)) |child| seen +%= child.index;
    }
    return seen;
}

pub fn main(init: std.process.Init) !void {
    const gpa = std.heap.smp_allocator;
    const io = init.io;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    var best_build: f64 = std.math.floatMax(f64);
    var best_destroy: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        const tree = try gpa.create(Tree);
        defer gpa.destroy(tree);
        const began = std.Io.Timestamp.now(io, .awake);
        try build(app, tree);
        best_build = @min(best_build, since(io, began) / entity_count);
        const ended = std.Io.Timestamp.now(io, .awake);
        for (tree.roots) |root| try app.despawnTree(root);
        best_destroy = @min(best_destroy, since(io, ended) / entity_count);
        if (app.world.count() != 0) return error.NotEverythingDespawned;
    }
    try out.print("a tree built, named and hung, each:        {d:8.1} ns\n", .{best_build});
    try out.print("its branches despawned, each:              {d:8.1} ns\n", .{best_destroy});

    const app = try headlessApp(gpa, io);
    defer app.destroy();
    const tree = try gpa.create(Tree);
    defer gpa.destroy(tree);
    try build(app, tree);

    var best_walk: f64 = std.math.floatMax(f64);
    var best_changed: f64 = std.math.floatMax(f64);
    var seen: usize = 0;
    for (0..runs) |_| {
        var began = std.Io.Timestamp.now(io, .awake);
        for (0..walks) |_| seen +%= walkAll(app, tree);
        best_walk = @min(best_walk, since(io, began) / (walks * parent_count * children_each));
        began = std.Io.Timestamp.now(io, .awake);
        for (0..walks / 10) |_| {
            // The world changes shape, as a spawn somewhere does.
            app.world.despawn(try app.world.spawn());
            seen +%= walkAll(app, tree);
        }
        best_changed = @min(best_changed, since(io, began) / (walks / 10));
    }
    try out.print("children walked, each:                     {d:8.2} ns\n", .{best_walk});
    try out.print("every family walked after a spawn:         {d:8.1} ns  ({d} seen)\n", .{ best_changed, seen });

    var best_path: f64 = std.math.floatMax(f64);
    var best_name: f64 = std.math.floatMax(f64);
    var found: usize = 0;
    for (0..runs) |_| {
        var began = std.Io.Timestamp.now(io, .awake);
        for (0..lookups) |_| {
            if (app.findPath(.none, "group 50/child 42") != null) found += 1;
        }
        best_path = @min(best_path, since(io, began) / lookups);
        began = std.Io.Timestamp.now(io, .awake);
        for (0..lookups) |_| {
            if (app.find("group 77") != null) found += 1;
        }
        best_name = @min(best_name, since(io, began) / lookups);
    }
    try out.print("a path of two names found:                 {d:8.1} ns\n", .{best_path});
    try out.print("an entity found by name:                   {d:8.1} ns  ({d} found)\n", .{ best_name, found });

    var best_read: f64 = std.math.floatMax(f64);
    var sum: f32 = 0;
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..walks / 10) |_| {
            for (tree.children) |child| sum += app.world.get(child, Transform2D).?.x;
        }
        best_read = @min(best_read, since(io, began) / (walks / 10 * tree.children.len));
    }
    try out.print("a component read by entity:                {d:8.2} ns  ({d})\n", .{ best_read, sum });

    var best_move: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..moves) |at| try app.setParent(tree.children[at], tree.roots[parent_count - 1], false);
        for (0..moves) |at| try app.setParent(tree.children[at], tree.roots[at / children_each], false);
        best_move = @min(best_move, since(io, began) / (2 * moves));
    }
    try out.print("an entity hung from another parent:        {d:8.1} ns\n", .{best_move});

    const frames_app = try headlessApp(gpa, io);
    defer frames_app.destroy();
    for (0..warm_up_frames) |_| _ = try frames_app.step();
    var best_frame: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..measured_frames) |_| _ = try frames_app.step();
        best_frame = @min(best_frame, since(io, began) / measured_frames);
    }
    try out.print("an empty headless frame:                   {d:8.1} ns\n", .{best_frame});

    const scripted = try headlessApp(gpa, io);
    defer scripted.destroy();
    try scripted.useScripts(.{});
    const mover = try scripted.addScript("mover.flux", mover_script);
    for (0..script_count) |_| _ = try scripted.world.spawnWith(.{fx.Script.of(mover)});
    for (0..script_warm_up_frames) |_| _ = try scripted.step();
    var best_scripted: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..script_frames) |_| _ = try scripted.step();
        best_scripted = @min(best_scripted, since(io, began) / script_frames);
    }
    try out.print("a script's update, of {d}:            {d:8.2} ns\n", .{ script_count, (best_scripted - best_frame) / script_count });

    const checking = try headlessApp(gpa, io);
    defer checking.destroy();
    try checking.useScripts(.{});
    const checker = try checking.addScript("checker.flux", checker_script);
    for (0..script_count) |_| _ = try checking.world.spawnWith(.{fx.Script.of(checker)});
    for (0..script_warm_up_frames) |_| _ = try checking.step();
    var best_checking: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..script_frames) |_| _ = try checking.step();
        best_checking = @min(best_checking, since(io, began) / script_frames);
    }
    try out.print("a script's update that asks its entity:     {d:8.2} ns\n", .{(best_checking - best_frame) / script_count});

    const waiting = try headlessApp(gpa, io);
    defer waiting.destroy();
    try waiting.useScripts(.{});
    const waiter = try waiting.addScript("waiter.flux", waiter_script);
    for (0..script_count) |_| _ = try waiting.world.spawnWith(.{fx.Script.of(waiter)});
    for (0..script_warm_up_frames) |_| _ = try waiting.step();
    var best_waiting: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..script_frames) |_| _ = try waiting.step();
        best_waiting = @min(best_waiting, since(io, began) / script_frames);
    }
    try out.print("an await of the next frame, of {d}:   {d:8.2} ns\n", .{ script_count, (best_waiting - best_frame) / script_count });

    const scene_text = try sceneOfGuards(gpa, script_count);
    defer gpa.free(scene_text);
    var best_scene_read: f64 = std.math.floatMax(f64);
    var best_scene_write: f64 = std.math.floatMax(f64);
    var written: usize = 0;
    for (0..runs + 1) |run| {
        const guarded = try headlessApp(gpa, io);
        defer guarded.destroy();
        try guarded.useScripts(.{});
        _ = try guarded.addScript("res://guard.flux", guard_script);
        const began = std.Io.Timestamp.now(io, .awake);
        _ = try fx.scene.read(guarded, scene_text, .{});
        _ = try guarded.step();
        const read = since(io, began) / script_count;
        const writing = std.Io.Timestamp.now(io, .awake);
        const bytes = try fx.scene.write(guarded, gpa, .{});
        const write = since(io, writing) / script_count;
        written = bytes.len;
        gpa.free(bytes);
        if (guarded.scripts.?.failures != 0 or guarded.scripts.?.instances.count() != script_count) return error.ScriptsFailed;
        // The first run warms up.
        if (run == 0) continue;
        best_scene_read = @min(best_scene_read, read);
        best_scene_write = @min(best_scene_write, write);
    }
    try out.print("a scripted entity read and started, of {d}: {d:8.0} ns\n", .{ script_count, best_scene_read });
    try out.print("a scripted entity written, of {d}:   {d:8.0} ns  ({d} bytes)\n", .{ script_count, best_scene_write, written / script_count });

    // The script every entity holds is reloaded: its newer text compiled, and each instance going on in it with its
    // fields kept. The C# reload bench does the same with the newer code built.
    const reloading = try headlessApp(gpa, io);
    defer reloading.destroy();
    try reloading.useScripts(.{});
    const guard = try reloading.addScript("res://guard.flux", guard_script);
    _ = try fx.scene.read(reloading, scene_text, .{});
    _ = try reloading.step();
    var best_reload: f64 = std.math.floatMax(f64);
    for (0..runs + 1) |run| {
        const began = std.Io.Timestamp.now(io, .awake);
        try reloading.scripts.?.setText(guard, if (run % 2 == 0) guard_script_next else guard_script);
        const took = since(io, began) / script_count;
        _ = try reloading.step();
        if (reloading.scripts.?.failures != 0 or reloading.scripts.?.instances.count() != script_count) return error.ScriptsFailed;
        // The first run warms up.
        if (run == 0) continue;
        best_reload = @min(best_reload, took);
    }
    try out.print("a script reloaded, of {d}:          {d:8.0} ns each\n", .{ script_count, best_reload });
}
