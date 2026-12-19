// SPDX-License-Identifier: MIT OR Apache-2.0

//! Flux scripts through a whole app, frame by frame: when each script is
//! called, what it reaches, what happens when one fails, a script read
//! again while the game runs, and a script in a scene.

const std = @import("std");
const testing = std.testing;

const App = @import("../App.zig");
const ecs = @import("fluxion_ecs");
const reflect = @import("fluxion_reflect");
const script = @import("script.zig");
const scene = @import("../scene/scene.zig");
const signals = @import("../core/signals.zig");

const flux = script.flux;
const Entity = ecs.Entity;
const components = @import("../scene/components.zig");
const Transform2D = components.Transform2D;
const Collider2D = components.Collider2D;
const Script = script.Script;
const tilemap = @import("../tiles/tilemap.zig");
const ScriptHandle = script.ScriptHandle;

const Counter = extern struct {
    value: i64 = 0,

    pub const reflect_name = "Counter";
};

const Marker = extern struct {
    on: bool = true,

    pub const reflect_name = "Marker";
};

const Health = extern struct {
    hp: f32 = 10,
    /// Who it is set on: a component's field that holds an entity.
    target: Entity = .none,

    pub const reflect_name = "Health";
    pub const signals = .{ .hit = struct { damage: f32, by: Entity } };
};

/// A headless app running scripts: a quarter of a second a frame, and one
/// step in each.
fn scripted(options: script.Options) !*App {
    const app = try App.create(testing.allocator, .{ .headless = true, .fixed_delta = 0.25 });
    errdefer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.registerComponents(.{ Counter, Marker, Health });
    try app.useScripts(options);
    return app;
}

/// The same, with a project at `root` to read scripts from.
fn scriptedAt(root: []const u8) !*App {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root, .fixed_delta = 0.25 });
    errdefer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.registerComponents(.{ Counter, Marker, Health });
    try app.useScripts(.{});
    return app;
}

/// A variable of a script's file.
fn global(app: *App, handle: ScriptHandle, name: []const u8) flux.Value {
    const scripts = app.scripts.?;
    return scripts.vm.get(scripts.moduleOf(handle).?, name).?;
}

fn globalText(app: *App, handle: ScriptHandle, name: []const u8) []const u8 {
    return global(app, handle, name).as(flux.object.String).bytes();
}

const door_script =
    \\var readied = 0;
    \\var updates = 0;
    \\var steps = 0;
    \\var exits = 0;
    \\var gone = 0;
    \\var named = "";
    \\
    \\struct Door {
    \\    var frames: int = 0;
    \\
    \\    fn ready(self) {
    \\        readied += 1;
    \\        named = self.entity.name();
    \\    }
    \\    fn fixed(self, dt: float) {
    \\        steps += 1;
    \\        self.entity.get(Counter).value += 1;
    \\    }
    \\    fn update(self, dt: float) {
    \\        updates += 1;
    \\        self.frames += 1;
    \\    }
    \\    fn exit(self) {
    \\        exits += 1;
    \\        if (!self.entity.alive()) gone += 1;
    \\    }
    \\    fn framesSoFar(self) int {
    \\        return self.frames;
    \\    }
    \\}
;

/// What the game's own systems saw of the script, step by step and frame by
/// frame.
const Seen = struct {
    var door: Entity = .none;
    var file: ScriptHandle = .none;
    var in_fixed: [8]i64 = undefined;
    var fixed_count: usize = 0;
    var in_update: [8]i64 = undefined;
    var update_count: usize = 0;

    fn reset(entity: Entity, handle: ScriptHandle) void {
        door = entity;
        file = handle;
        fixed_count = 0;
        update_count = 0;
    }

    fn fixed(app: *App) anyerror!void {
        in_fixed[fixed_count] = app.world.get(door, Counter).?.value;
        fixed_count += 1;
    }

    fn update(app: *App) anyerror!void {
        in_update[update_count] = global(app, file, "updates").asInt();
        update_count += 1;
    }
};

test "scripts that are no entity's run, their tasks with them, and leave the world's scripts alone" {
    const app = try scripted(.{ .run = false });
    defer app.destroy();
    // A host's own, beside the world's: an editor's plugins.
    const own = try script.Scripts.create(app, .{ .entities = false });
    defer own.destroy();
    const door = try own.add("door.flux", door_script);
    const tool = try own.add("tool.flux",
        \\var ticks = 0;
        \\fn go() {
        \\    await wait(1.0);
        \\    ticks += 1;
        \\}
    );
    const entity = try app.world.spawnWith(.{ Counter{}, Script.of(door) });
    _ = try own.vm.callName(own.moduleOf(tool).?, "go", &.{});
    for (0..5) |_| {
        try own.pass(.input);
        try own.pass(.{ .fixed = 0.25 });
        try own.pass(.{ .update = 0.25 });
        try own.pass(.end_of_frame);
    }
    try testing.expectEqual(@as(i64, 1), own.vm.get(own.moduleOf(tool).?, "ticks").?.asInt());
    try testing.expect(own.instanceOf(entity) == null);
    try testing.expectEqual(@as(i64, 0), own.vm.get(own.moduleOf(door).?, "readied").?.asInt());
}

test "a host's own scripts name methods as they like: the engine's are the world's" {
    const app = try scripted(.{ .run = false });
    defer app.destroy();
    const source =
        \\struct Panel {
        \\    fn draw(self, ui: any) {
        \\        print(ui);
        \\    }
        \\}
    ;
    const world = try flux.service.Analysis.init(testing.allocator, "panel.flux", source, app.scriptSetup());
    defer world.deinit();
    try testing.expectEqual(@as(usize, 1), world.diagnostics.items.items.len);
    const host = try flux.service.Analysis.init(testing.allocator, "panel.flux", source, app.hostScriptSetup());
    defer host.deinit();
    try testing.expectEqual(@as(usize, 0), host.diagnostics.items.items.len);
}

test "a script is readied once, then stepped and updated before the game's own systems" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("door.flux", door_script);
    const door = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    try app.setName(door, "front door");
    Seen.reset(door, file);
    try app.addSystem(.fixed, "look after fixed", Seen.fixed);
    try app.addSystem(.update, "look after update", Seen.update);

    for (0..3) |_| _ = try app.step();

    try testing.expectEqual(@as(i64, 1), global(app, file, "readied").asInt());
    try testing.expectEqualStrings("front door", globalText(app, file, "named"));
    // Each step's system saw that step's `fixed`, and each frame's system
    // that frame's `update`.
    try testing.expectEqualSlices(i64, &.{ 1, 2, 3 }, Seen.in_fixed[0..Seen.fixed_count]);
    try testing.expectEqualSlices(i64, &.{ 1, 2, 3 }, Seen.in_update[0..Seen.update_count]);
    // The instance keeps its own fields from frame to frame.
    const instance = app.scripts.?.instanceOf(door).?;
    try testing.expectEqual(@as(i64, 3), (try app.scripts.?.vm.callMethod(instance, "framesSoFar", &.{})).asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a paused game's scripts wait, and their tasks with them, but a pause menu's run" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("pause.flux",
        \\var games = 0;
        \\var menus = 0;
        \\var rang = 0;
        \\fn bell(by: int) { await wait(0.5); rang += by; }
        \\struct Game {
        \\    fn ready(self) { bell(1); }
        \\    fn update(self, dt: float) { games += 1; }
        \\}
        \\struct Menu {
        \\    fn ready(self) { bell(10); }
        \\    fn update(self, dt: float) { menus += 1; }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.named(file, "Game")});
    const menu = try app.world.spawnWith(.{ Script.named(file, "Menu"), @import("../scene/inherited.zig").Processing{ .mode = .when_paused } });
    _ = menu;

    app.setPaused(true);
    for (0..3) |_| _ = try app.step();
    try testing.expectEqual(@as(i64, 0), global(app, file, "games").asInt());
    try testing.expectEqual(@as(i64, 3), global(app, file, "menus").asInt());
    // The menu's bell rang; the game's is still waiting where it was.
    try testing.expectEqual(@as(i64, 10), global(app, file, "rang").asInt());

    app.setPaused(false);
    _ = try app.step();
    try testing.expectEqual(@as(i64, 10), global(app, file, "rang").asInt());
    _ = try app.step();
    try testing.expectEqual(@as(i64, 11), global(app, file, "rang").asInt());
    try testing.expectEqual(@as(i64, 3), global(app, file, "menus").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "the tasks of an entity that dies stop where they wait" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("gone.flux",
        \\var rang = 0;
        \\struct Bell {
        \\    fn ready(self) { self.ring(); }
        \\    fn ring(self) {
        \\        await wait(0.5);
        \\        rang += 1;
        \\        self.entity.get(Counter).value += 1;
        \\    }
        \\}
    );
    const kept = try app.world.spawnWith(.{ Counter{}, Script.named(file, "Bell") });
    const doomed = try app.world.spawnWith(.{ Counter{}, Script.named(file, "Bell") });
    _ = try app.step();
    app.world.despawn(doomed);
    for (0..3) |_| _ = try app.step();
    // Only the one still here rang: the other's wait ended with it.
    try testing.expectEqual(@as(i64, 1), global(app, file, "rang").asInt());
    try testing.expectEqual(@as(i64, 1), app.world.get(kept, Counter).?.value);
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script that despawns another in its update: the other's update does not come that frame, its exit does" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("pair.flux",
        \\var updates = 0;
        \\var exits = 0;
        \\struct Pair {
        \\    fn update(self, dt: float) {
        \\        updates += 1;
        \\        const counter = self.entity.get(Counter);
        \\        counter.value += 1;
        \\        if (counter.value == 2) app.find("second").?.despawn();
        \\    }
        \\    fn exit(self) { exits += 1; }
        \\}
    );
    _ = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    const second = try app.world.spawnWith(.{ Counter{ .value = 100 }, Script.of(file) });
    try app.setName(second, "second");
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "updates").asInt());
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 3), global(app, file, "updates").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "exits").asInt());
}

test "exit comes when the entity dies, loses its script or turns it off, and when the world is cleared" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("door.flux", door_script);
    const doomed = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    const stripped = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    const switched = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 4), global(app, file, "readied").asInt());
    try testing.expectEqual(@as(i64, 0), global(app, file, "exits").asInt());

    // Despawned in a system: `exit` at the end of that frame, with the
    // entity gone.
    const Despawner = struct {
        var target: Entity = .none;
        fn despawn(a: *App) anyerror!void {
            if (a.world.isAlive(target)) a.world.despawn(target);
        }
    };
    Despawner.target = doomed;
    try app.addSystem(.update, "despawn", Despawner.despawn);
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, file, "exits").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "gone").asInt());

    // Its `Script` taken off, or turned off: the entity is still there.
    try app.world.remove(stripped, Script);
    try app.world.setEnabled(switched, Script, false);
    _ = try app.step();
    try testing.expectEqual(@as(i64, 3), global(app, file, "exits").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "gone").asInt());
    try testing.expectEqual(@as(usize, 1), app.scripts.?.instances.count());

    // Turned on again, it is a new instance, readied again.
    try app.world.setEnabled(switched, Script, true);
    _ = try app.step();
    try testing.expectEqual(@as(i64, 5), global(app, file, "readied").asInt());

    app.clearWorld();
    try testing.expectEqual(@as(i64, 5), global(app, file, "exits").asInt());
    try testing.expectEqual(@as(i64, 3), global(app, file, "gone").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.instances.count());
}

test "a script that clears the world from inside a call lets go of every instance once" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("ender.flux",
        \\var exits = 0;
        \\struct Ender {
        \\    fn update(self, dt: float) { app.clearWorld(); }
        \\    fn exit(self) {
        \\        exits += 1;
        \\        app.clearWorld();
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "exits").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.instances.count());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    _ = try app.step();
}

test "a script that panics or never ends is stopped and counted, and the others go on" {
    const app = try scripted(.{ .budget = 10_000 });
    defer app.destroy();
    const file = try app.addScript("trouble.flux",
        \\var fine = 0;
        \\struct Spinner {
        \\    fn update(self, dt: float) {
        \\        var n = 0;
        \\        while (true) { n += 1; }
        \\    }
        \\}
        \\struct Thrower {
        \\    fn update(self, dt: float) { assert(false, "on purpose"); }
        \\}
        \\struct Fine {
        \\    fn update(self, dt: float) { fine += 1; }
        \\}
        \\// Inside the budget each call, and past it in two calls together.
        \\struct Busy {
        \\    fn update(self, dt: float) {
        \\        var n = 0;
        \\        while (n < 6000) { n += 1; }
        \\    }
        \\}
    );
    // First, one after the other: each call starts with the whole budget.
    _ = try app.world.spawnWith(.{Script.named(file, "Busy")});
    _ = try app.world.spawnWith(.{Script.named(file, "Busy")});
    _ = try app.world.spawnWith(.{Script.named(file, "Spinner")});
    _ = try app.world.spawnWith(.{Script.named(file, "Thrower")});
    _ = try app.world.spawnWith(.{Script.named(file, "Fine")});
    for (0..3) |_| _ = try app.step();

    try testing.expectEqual(@as(i64, 3), global(app, file, "fine").asInt());
    try testing.expectEqual(@as(usize, 6), app.scripts.?.failures);
    try testing.expect(app.scripts.?.vm.panic == null);
    try testing.expectEqual(@as(usize, 5), app.scripts.?.instances.count());
}

test "a struct that is not there, or a method with the wrong parameters, is said and left alone" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("gate.flux",
        \\var updates = 0;
        \\struct Gate {
        \\    fn update(self) { updates += 1; }
        \\}
    );
    const gate = try app.world.spawnWith(.{Script.named(file, "Door")});
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.instances.count());

    // The struct named after the file: made, and its `update`, which takes
    // no `dt`, is not called.
    app.world.get(gate, Script).?.* = .of(file);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.scripts.?.instances.count());
    try testing.expectEqual(@as(i64, 0), global(app, file, "updates").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script that does not compile gets a handle, and runs once its text does" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("late.flux", "struct Late { fn update(self, dt: float) {");
    try testing.expect(app.scripts.?.moduleOf(file) == null);
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.instances.count());

    try app.setScriptText(file,
        \\var updates = 0;
        \\struct Late { fn update(self, dt: float) { updates += 1; } }
    );
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, file, "updates").asInt());
}

test "a script reaches its entity's components, and a handle it keeps follows the component as rows move" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("keeper.flux",
        \\var had = false;
        \\var id = "";
        \\struct Keeper {
        \\    var kept: any = null;
        \\
        \\    fn ready(self) {
        \\        had = self.entity.has(Counter) and !self.entity.has(Marker);
        \\        id = self.entity.uuid();
        \\        self.kept = self.entity.get(Counter);
        \\        // Moves the entity to another table, and the one after it into
        \\        // its row.
        \\        self.entity.add(Marker).on = false;
        \\    }
        \\
        \\    fn update(self, dt: float) {
        \\        self.kept.value += 10;
        \\    }
        \\}
    );
    const keeper = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    const bystander = try app.world.spawnWith(.{ Counter{ .value = -1 }, Script.of(file) });
    try app.world.setEnabled(bystander, Script, false);
    const uuid = try app.ensureUuid(keeper);

    _ = try app.step();
    try testing.expect(global(app, file, "had").asBool());
    try testing.expectEqualStrings(&uuid.toString(), globalText(app, file, "id"));
    try testing.expectEqual(@as(i64, 10), app.world.get(keeper, Counter).?.value);
    try testing.expectEqual(@as(i64, -1), app.world.get(bystander, Counter).?.value);
    try testing.expect(!app.world.get(keeper, Marker).?.on);

    _ = try app.step();
    try testing.expectEqual(@as(i64, 20), app.world.get(keeper, Counter).?.value);

    // Taken off: the handle is gone, and using it stops the script.
    try app.world.remove(keeper, Counter);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, -1), app.world.get(bystander, Counter).?.value);
}

test "what a script prints goes where the options say, and a task wakes on the game's clock" {
    var out: std.Io.Writer.Allocating = .init(testing.allocator);
    defer out.deinit();
    const app = try scripted(.{ .out = &out.writer });
    defer app.destroy();
    const file = try app.addScript("greeter.flux",
        \\struct Greeter {
        \\    fn ready(self) {
        \\        print("hello", 3);
        \\        await wait(0.5);
        \\        print("half a second on");
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqualStrings("hello 3\n", out.written());
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqualStrings("hello 3\nhalf a second on\n", out.written());
}

const mover_before =
    \\struct Mover {
    \\    var hits: int = 0;
    \\    fn update(self, dt: float) {
    \\        self.hits += 1;
    \\        self.entity.get(Counter).value = self.hits;
    \\    }
    \\}
;

const mover_after =
    \\struct Mover {
    \\    var hits: int = 0;
    \\    fn update(self, dt: float) {
    \\        self.hits += 1;
    \\        self.entity.get(Counter).value = self.hits * 100;
    \\    }
    \\}
;

test "a script read again runs its new code in the instances it has, which keep their fields" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = mover_before });

    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.loadScript("res://mover.flux");
    try testing.expect((try app.loadScript("res://mover.flux")).eql(file));
    const mover = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), app.world.get(mover, Counter).?.value);

    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = mover_after });
    try testing.expect(try app.reloadScript(file));
    _ = try app.step();
    // The third update, in the new code: `hits` was kept.
    try testing.expectEqual(@as(i64, 300), app.world.get(mover, Counter).?.value);

    // Text that does not compile leaves the code that did running.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = "struct Mover {" });
    try testing.expect(try app.reloadScript(file));
    _ = try app.step();
    try testing.expectEqual(@as(i64, 400), app.world.get(mover, Counter).?.value);

    // Moved, it is found where it went, and read from there.
    try app.moveFile("res://mover.flux", "res://moved.flux");
    try testing.expect(app.findScript("res://moved.flux").?.eql(file));
    try testing.expect(app.findScript("res://mover.flux") == null);
    try testing.expect(try app.reloadScript(file));
    try testing.expect(!try app.reloadScript(.none));
}

test "every script under a folder is read again, the imported ones too, as an editor's plugin starts again" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.createDirPath(testing.io, "addons/kit");
    try tmp.dir.createDirPath(testing.io, "addons/kitchen");

    // As the editor reads them, running nothing, and as a plugin's VM does.
    for ([_]bool{ false, true }) |run| {
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kit/kit.flux", .data = "fn level() { return 1; }" });
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kitchen/oven.flux", .data = "fn heat() { return 1; }" });
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kit/settings.flux", .data =
            \\const kit = @import("kit.flux");
            \\fn level() { return kit.level(); }
            \\struct Settings {
            \\    @export var name: string = "";
            \\}
        });
        const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root });
        defer app.destroy();
        try app.useScripts(.{ .run = run });
        const settings = try app.loadScript("res://addons/kit/settings.flux");
        const oven = try app.loadScript("res://addons/kitchen/oven.flux");
        var arena: std.heap.ArenaAllocator = .init(testing.allocator);
        defer arena.deinit();
        try testing.expectEqual(@as(usize, 1), (try app.structFields(settings, "", arena.allocator())).len);
        const scripts = app.scripts.?;
        try testing.expectEqual(@as(i64, 1), (try scripts.vm.callName(scripts.moduleOf(settings).?, "level", &.{})).asInt());

        // A new export, and new code in the file it imports.
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kit/settings.flux", .data =
            \\const kit = @import("kit.flux");
            \\fn level() { return kit.level(); }
            \\struct Settings {
            \\    @export var name: string = "";
            \\    @export var level: int = 3;
            \\}
        });
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kit/kit.flux", .data = "fn level() { return 2; }" });
        try tmp.dir.writeFile(testing.io, .{ .sub_path = "addons/kitchen/oven.flux", .data = "fn heat() { return 2; }" });
        try app.reloadScriptsUnder("res://addons/kit");

        try testing.expectEqual(@as(usize, 2), (try app.structFields(settings, "", arena.allocator())).len);
        try testing.expectEqual(@as(i64, 2), (try scripts.vm.callName(scripts.moduleOf(settings).?, "level", &.{})).asInt());
        // A folder that only begins the same is another's.
        try testing.expectEqual(@as(i64, 1), (try scripts.vm.callName(scripts.moduleOf(oven).?, "heat", &.{})).asInt());
    }
}

test "a file loaded after another imported it is the module the import made: its structs are one type" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.createDirPath(testing.io, "scripts/night");
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/night/night.flux", .data =
        \\struct Night {
        \\    var hour: int = 12;
        \\}
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/night/walker.flux", .data =
        \\const nt = @import("night.flux");
        \\fn hour_of(n: nt.Night) int { return n.hour; }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/office.flux", .data =
        \\const nt = @import("night/night.flux");
        \\const walker = @import("night/walker.flux");
        \\fn hour() int { return walker.hour_of(nt.Night{}); }
    });

    // Every file in the order an export reads them: the one importing the
    // night first, the night itself, then one holding both - which takes
    // the night the first was made with.
    for ([_]bool{ false, true }) |run| {
        const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root });
        defer app.destroy();
        try app.useScripts(.{ .run = run });
        const walker = try app.loadScript("res://scripts/night/walker.flux");
        const night = try app.loadScript("res://scripts/night/night.flux");
        const office = try app.loadScript("res://scripts/office.flux");
        const scripts = app.scripts.?;
        try testing.expect(scripts.moduleOf(office) != null);
        try testing.expectEqual(scripts.moduleOf(night).?, scripts.vm.moduleNamed("res://scripts/night/night.flux").?);
        if (!run) {
            for ([_]ScriptHandle{ walker, night, office }) |handle| {
                const image = try app.compiledScript(handle, testing.allocator, .{});
                testing.allocator.free(image);
            }
        } else {
            try testing.expectEqual(@as(i64, 12), (try scripts.vm.callName(scripts.moduleOf(office).?, "hour", &.{})).asInt());
        }
    }
}

test "a script an editor changes is compiled afresh with those importing it, so its structs stay one type" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.createDirPath(testing.io, "scripts/night");
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/night/night.flux", .data =
        \\struct Night {
        \\    var hour: int = 12;
        \\}
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/night/walker.flux", .data =
        \\const nt = @import("night.flux");
        \\fn hour_of(n: nt.Night) int { return n.hour; }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/office.flux", .data =
        \\const nt = @import("night/night.flux");
        \\const walker = @import("night/walker.flux");
        \\fn hour() int { return walker.hour_of(nt.Night{}); }
    });
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root });
    defer app.destroy();
    try app.useScripts(.{ .run = false });
    const night = try app.loadScript("res://scripts/night/night.flux");
    const office = try app.loadScript("res://scripts/office.flux");
    const scripts = app.scripts.?;
    // The editor's unsaved text: the struct with a field more.
    try scripts.setText(night, "struct Night {\n    var hour: int = 12;\n    var stars: int = 3;\n}");
    const now = scripts.moduleOf(night).?;
    try testing.expectEqual(now, scripts.vm.moduleNamed("res://scripts/night/night.flux").?);
    // The table's importer, and the one only imported, hold the new module.
    const office_module = scripts.moduleOf(office).?;
    try testing.expect(std.mem.findScalar(*flux.object.Module, office_module.imports.items, now) != null);
    const walker = scripts.vm.moduleNamed("res://scripts/night/walker.flux").?;
    try testing.expect(std.mem.findScalar(*flux.object.Module, walker.imports.items, now) != null);
    for ([_]ScriptHandle{ night, office }) |handle| {
        const image = try app.compiledScript(handle, testing.allocator, .{});
        testing.allocator.free(image);
    }
}

test "a script imports the file beside it, and calls another entity's script" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.createDirPath(testing.io, "scripts");
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/numbers.flux", .data =
        \\fn twice(x: int) int { return x * 2; }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/bank.flux", .data =
        \\struct Bank {
        \\    var held: int = 0;
        \\    fn put(self, amount: int) int {
        \\        self.held += amount;
        \\        return self.held;
        \\    }
        \\}
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "scripts/saver.flux", .data =
        \\const numbers = @import("numbers.flux");
        \\const same = @import("res://scripts/numbers.flux");
        \\struct Saver {
        \\    fn ready(self) {
        \\        const bank = app.find("Bank").?.script();
        \\        self.entity.get(Counter).value = bank.put(numbers.twice(3)) + same.twice(1);
        \\        print(app.find("Nobody") == null, self.entity.script() != null);
        \\    }
        \\}
    });

    const app = try scriptedAt(root);
    defer app.destroy();
    const bank = try app.world.spawnWith(.{Script.of(try app.loadScript("res://scripts/bank.flux"))});
    try app.setName(bank, "Bank");
    const saver = try app.world.spawnWith(.{ Counter{}, Script.of(try app.loadScript("res://scripts/saver.flux")) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    // Six put in, and two beside it.
    try testing.expectEqual(@as(i64, 8), app.world.get(saver, Counter).?.value);
    const held = app.scripts.?.vm.getField(app.scripts.?.instanceOf(bank).?, "held").?;
    try testing.expectEqual(@as(i64, 6), held.asInt());

    // An editor outside the engine names the file by where it is on the
    // disk: what it imports is found beside it all the same.
    const on_disk = try app.project.osPath(testing.allocator, "res://scripts/saver.flux");
    defer testing.allocator.free(on_disk);
    const text = try tmp.dir.readFileAlloc(testing.io, "scripts/saver.flux", testing.allocator, .limited(1 << 16));
    defer testing.allocator.free(text);
    const a = try flux.service.Analysis.init(testing.allocator, on_disk, text, app.scriptSetup());
    defer a.deinit();
    try testing.expectEqual(@as(usize, 0), a.diagnostics.items.items.len);
}

test "a script saved while the game runs is read again when the watch next looks" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = mover_before });

    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.registerComponents(.{Counter});
    // Every half second: every other frame.
    try app.useScripts(.{ .watch = 0.5 });
    const file = try app.loadScript("res://mover.flux");
    const mover = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), app.world.get(mover, Counter).?.value);

    // The second frame's look finds it saved, before that frame's update.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = mover_after });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 200), app.world.get(mover, Counter).?.value);

    // Saved again, it waits for the next look, two frames on.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "mover.flux", .data = mover_before });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 300), app.world.get(mover, Counter).?.value);
    _ = try app.step();
    try testing.expectEqual(@as(i64, 4), app.world.get(mover, Counter).?.value);
}

test "a scene keeps an entity's script by its file and struct, and reading it loads the file" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.flux", .data = door_script });

    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.loadScript("res://door.flux");
    const door = try app.world.spawnWith(.{ Counter{}, Script.named(file, "Door") });
    try app.setName(door, "front door");
    const written = try scene.write(app, testing.allocator, .{});
    defer testing.allocator.free(written);
    try testing.expect(std.mem.find(u8, written, "\"res://door.flux\"") != null);
    try testing.expect(std.mem.find(u8, written, "\"Door\"") != null);

    const copy = try scriptedAt(root);
    defer copy.destroy();
    _ = try scene.read(copy, written, .{});
    // Written again before a frame has changed it, it is the same scene.
    const again = try scene.write(copy, testing.allocator, .{});
    defer testing.allocator.free(again);
    try testing.expectEqualStrings(written, again);

    _ = try copy.step();
    const loaded = copy.findScript("res://door.flux").?;
    try testing.expectEqual(@as(i64, 1), global(copy, loaded, "readied").asInt());
    try testing.expectEqualStrings("front door", globalText(copy, loaded, "named"));

    // Saved to the disc, the script is given a UUID beside it, and the scene
    // names it by that too.
    try copy.saveScene("res://level.json", .{});
    try tmp.dir.access(testing.io, "door.flux.uid", .{});
    const saved = try tmp.dir.readFileAlloc(testing.io, "level.json", testing.allocator, .limited(1 << 16));
    defer testing.allocator.free(saved);
    try testing.expect(std.mem.find(u8, saved, "\"uid\": \"uid://") != null);
}

test "an editor's analysis compiles a script as the game does, with app and self.entity" {
    const app = try App.create(testing.allocator, .{ .headless = true });
    defer app.destroy();
    const source = "struct Door { fn ready(self) { print(self.entity.name(), app); } }";

    const bare = try flux.service.newVm(testing.allocator, .{});
    defer bare.destroy();
    try testing.expectError(error.CompileFailed, bare.compile("door.flux", source));

    // No `useScripts` needed: an editor checks scripts it does not run.
    const set_up = try flux.service.newVm(testing.allocator, app.scriptSetup());
    defer set_up.destroy();
    _ = try set_up.compile("door.flux", source);
    try testing.expect(app.scripts == null);
}

test "an app that does not use scripts has none, and says so when asked for one" {
    const app = try App.create(testing.allocator, .{ .headless = true });
    defer app.destroy();
    try testing.expect(app.scripts == null);
    try testing.expectError(error.ScriptsNotUsed, app.loadScript("res://door.flux"));
    try testing.expect(!try app.reloadScript(.none));
    try testing.expect(app.findScript("res://door.flux") == null);
    _ = try app.step();
}

// ---------------------------------------------------------------------------
// Signals, both ways
// ---------------------------------------------------------------------------

const door_signals =
    \\struct Door {
    \\    /// When it opens.
    \\    signal opened(by: string, times: int);
    \\    var times: int = 0;
    \\
    \\    fn update(self, dt: float) {
    \\        self.times += 1;
    \\        self.opened.emit("hand", self.times);
    \\    }
    \\}
;

/// What the engine's methods heard of a script's signal.
const Heard = struct {
    var calls: usize = 0;
    var times: i64 = 0;
    var by: [16]u8 = undefined;
    var by_len: usize = 0;
    var at: Entity = .none;

    fn reset() void {
        calls = 0;
        times = 0;
        by_len = 0;
        at = .none;
    }

    fn onOpened(_: *App, self: Entity, who: []const u8, count: i64) !void {
        calls += 1;
        times = count;
        at = self;
        by_len = @min(who.len, by.len);
        @memcpy(by[0..by_len], who[0..by_len]);
    }
};

test "a script's signal is its entity's: listed, connected by name, and heard by the engine" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("door.flux", door_signals);
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_opened", Heard.onOpened);
    Heard.reset();

    // Listed before the first frame, from the struct: no instance is made yet.
    var infos: [8]signals.Info = undefined;
    const listed = app.signalsOf(door, &infos);
    try testing.expectEqual(@as(usize, 1), listed.len);
    try testing.expectEqualStrings("Script", listed[0].component);
    try testing.expectEqualStrings("opened", listed[0].name);
    try testing.expectEqualStrings("by: string, times: int", listed[0].signature);
    try testing.expectEqual(@as(?u8, 2), listed[0].arity);
    try testing.expectEqual(@as(usize, 0), listed[0].args.fields().len);
    try testing.expect(app.hasSignal(door, "opened"));
    try testing.expect(app.hasSignal(door, "Script.opened"));
    try testing.expect(!app.hasSignal(door, "closed"));

    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{});
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqual(@as(usize, 2), Heard.calls);
    try testing.expectEqual(@as(i64, 2), Heard.times);
    try testing.expectEqualStrings("hand", Heard.by[0..Heard.by_len]);
    try testing.expect(Heard.at.eql(listener));

    // Kept as a component's is, and written bare.
    var connections: [4]signals.Connection = undefined;
    const kept = app.connectionsFrom(door, &connections);
    try testing.expectEqual(@as(usize, 1), kept.len);
    try testing.expect(kept[0].known);
    try testing.expectEqualStrings("opened", kept[0].signal);
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "an engine signal calls a method its target's script declares, an entity arriving as a handle" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("hud.flux",
        \\var hits = 0;
        \\var total = 0.0;
        \\var who = "";
        \\struct Hud {
        \\    fn on_hit(self, damage: float, by: any) {
        \\        hits += 1;
        \\        total += damage;
        \\        who = by.name();
        \\    }
        \\}
    );
    const player = try app.world.spawnWith(.{Health{}});
    try app.setName(player, "player");
    const hud = try app.world.spawnWith(.{Script.of(file)});

    try testing.expect(app.hasMethod(hud, "on_hit"));
    try testing.expect(app.hasMethod(hud, "Script.on_hit"));
    try testing.expect(!app.hasMethod(hud, "on_miss"));
    var infos: [8]signals.MethodInfo = undefined;
    const methods = app.methodsOf(hud, &infos);
    try testing.expectEqual(@as(usize, 1), methods.len);
    try testing.expectEqualStrings("Script", methods[0].component);
    try testing.expectEqualStrings("on_hit", methods[0].name);
    // `any` is no type to write: the parameter is its name alone.
    try testing.expectEqualStrings("damage: float, by", methods[0].signature);
    try testing.expectEqual(@as(?u8, 2), methods[0].arity);

    try app.signal(player, Health, .hit).connect(.method(hud, "on_hit"), .{});
    // Before the first frame: the instance is made, and readied, to hear it.
    try app.emit(player, Health, .hit, .{ .damage = 2.5, .by = player });
    try app.signals.drain(app);
    try testing.expectEqual(@as(i64, 1), global(app, file, "hits").asInt());
    try testing.expectEqual(@as(usize, 1), app.scripts.?.instances.count());

    try app.emit(player, Health, .hit, .{ .damage = 1.5, .by = player });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "hits").asInt());
    try testing.expectEqual(@as(f64, 4.0), global(app, file, "total").asFloat());
    try testing.expectEqualStrings("player", globalText(app, file, "who"));
    try testing.expectEqual(@as(usize, 0), app.signals.failures);
}

test "a script reads what a tile says as the number or the truth it is" {
    const app = try scripted(.{});
    defer app.destroy();
    const set = try app.addTileSet("data.tileset",
        \\{ "fluxion_tileset": 1, "tile_size": [16, 16],
        \\  "data_layers": [{ "name": "damage", "type": "int" }, { "name": "water", "type": "bool" }, { "name": "slow", "type": "float" }],
        \\  "sources": [{ "id": 0, "tiles": [{ "at": [0, 0], "data": { "damage": 3, "water": true, "slow": 0.5 } }] }] }
    );
    const TileMap = @import("../tiles/tilemap.zig").TileMap;
    const map = try app.world.spawnWith(.{ Transform2D{}, TileMap{ .tile_set = set } });
    try app.setName(map, "ground");
    _ = try app.setTile(map, 1, 0, .at(0, 0, 0));
    const file = try app.addScript("reader.flux",
        \\var damage: any = null;
        \\var water: any = null;
        \\var slow: any = null;
        \\var cell_x: any = null;
        \\var cell_y: any = null;
        \\var nothing: any = 1;
        \\struct Reader {
        \\    fn ready(self) {
        \\        var ground = app.find("ground");
        \\        damage = app.tileDataAt(ground, vec2(20, 4), "damage");
        \\        water = app.tileData(ground, 1, 0, "water");
        \\        slow = app.tileData(ground, 1, 0, "slow");
        \\        var cell = app.cellAt(ground, vec2(20, 4)).?;
        \\        cell_x = cell.x;
        \\        cell_y = cell.y;
        \\        nothing = app.tileData(ground, 5, 5, "damage");
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();

    try testing.expectEqual(@as(i64, 3), global(app, file, "damage").asInt());
    try testing.expect(global(app, file, "water").asBool());
    try testing.expectEqual(@as(f64, 0.5), global(app, file, "slow").asFloat());
    try testing.expectEqual(@as(i64, 1), global(app, file, "cell_x").asInt());
    try testing.expectEqual(@as(i64, 0), global(app, file, "cell_y").asInt());
    try testing.expect(global(app, file, "nothing").tag == .null);
}

test "a script draws the game's chance, the same again from the same seed" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("dice.flux",
        \\var first = 0;
        \\var again = 0;
        \\var inside = true;
        \\struct Dice {
        \\    fn ready(self) {
        \\        app.seedRandom(42);
        \\        first = app.randomInt(1, 6);
        \\        app.seedRandom(42);
        \\        again = app.randomInt(1, 6);
        \\        var x = app.randomRange(2.0, 3.0);
        \\        inside = x >= 2.0 and x < 3.0 and app.randomIndex(3) < 3;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();

    const first = global(app, file, "first").asInt();
    try testing.expect(first >= 1 and first <= 6);
    try testing.expectEqual(first, global(app, file, "again").asInt());
    try testing.expect(global(app, file, "inside").asBool());
}

test "an entity is one handle to the scripts, wherever they are handed it" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("finder.flux",
        \\var name = "";
        \\var nobody = false;
        \\var mine = false;
        \\var placed = 0.0;
        \\var parented = false;
        \\var hung = false;
        \\var heard = false;
        \\var kept: any = null;
        \\var me: any = null;
        \\struct Finder {
        \\    fn ready(self) {
        \\        app.find("other").?.get(Transform2D).x += 1;
        \\        name = app.find("other").?.name();
        \\        nobody = app.find("nobody") == null;
        \\        mine = app.find("finder") == self.entity;
        \\        // A struct handed back is the script's own, which the next
        \\        // call does not write over.
        \\        var place = app.worldTransform(app.find("other")).?;
        \\        app.nameOf(self.entity);
        \\        placed = place.x;
        \\        var health = self.entity.get(Health);
        \\        health.target = app.find("other");
        \\        parented = health.target == app.find("other");
        \\        app.setParent(self.entity, app.find("other"), false);
        \\        hung = app.parentOf(self.entity) == app.find("other") and app.childAt(app.find("other"), 0) == self.entity;
        \\        kept = app.find("other");
        \\        me = self;
        \\    }
        \\    fn on_hit(self, damage: float, by: any) {
        \\        heard = by == kept;
        \\    }
        \\}
        \\struct Point {
        \\    var x: int = 0;
        \\}
        \\fn unparent() { app.findPath(app.find("other"), "finder").?.get(Health).target = null; }
        \\fn parentOf() { return app.findPath(app.find("other"), "finder").?.get(Health).target; }
        \\fn keptAlive() { return kept.alive(); }
        \\fn number() { const given: any = 5; return app.nameOf(given); }
        \\fn fraction() { const given: any = 1.5; return app.nameOf(given); }
        \\fn text() { const given: any = "other"; return app.nameOf(given); }
        \\fn component() { const given: any = app.find("finder").?.get(Transform2D); return app.nameOf(given); }
        \\fn stray() { const given: any = Point{}; return app.nameOf(given); }
    );
    const finder = try app.world.spawnWith(.{ Transform2D.at(0, 0), Health{}, Script.of(file) });
    try app.setName(finder, "finder");
    const other = try app.world.spawnWith(.{ Transform2D.at(5, 0), Health{} });
    try app.setName(other, "other");
    try app.signal(other, Health, .hit).connect(.method(finder, "on_hit"), .{});
    _ = try app.step();

    // Found, reached through, named and compared.
    try testing.expectEqual(@as(f32, 6), app.world.get(other, Transform2D).?.x);
    try testing.expectEqualStrings("other", globalText(app, file, "name"));
    try testing.expect(global(app, file, "nobody").asBool());
    try testing.expect(global(app, file, "mine").asBool());
    try testing.expectEqual(@as(f64, 6), global(app, file, "placed").asFloat());
    // Written into a component's field, and read back as the same handle.
    try testing.expect(global(app, file, "parented").asBool());
    try testing.expect(app.world.get(finder, Health).?.target.eql(other));
    // Hung from another from a script, and found there by a path.
    try testing.expect(global(app, file, "hung").asBool());
    try testing.expect(app.parentOf(finder).eql(other));

    // A signal's entity is the same handle too.
    try app.emit(other, Health, .hit, .{ .damage = 1, .by = other });
    _ = try app.step();
    try testing.expect(global(app, file, "heard").asBool());

    const scripts = app.scripts.?;
    const module = scripts.moduleOf(file).?;
    _ = try scripts.vm.callName(module, "unparent", &.{});
    try testing.expect(app.world.get(finder, Health).?.target.isNone());
    try testing.expect((try scripts.vm.callName(module, "parentOf", &.{})).tag == .null);

    // Anything else stops the script, saying what it gave.
    for ([_][2][]const u8{
        .{ "number", "`this value` is ?Entity, not int" },
        .{ "fraction", "`this value` is ?Entity, not float" },
        .{ "text", "`this value` is ?Entity, not string" },
        .{ "component", "`this value` is ?Entity, not Transform2D" },
        .{ "stray", "`this value` is ?Entity, not Point" },
    }) |case| {
        try testing.expectError(error.Panic, scripts.vm.callName(module, case[0], &.{}));
        try testing.expectEqualStrings(case[1], scripts.vm.panic.?.message);
        scripts.vm.clearPanic();
    }

    // Each handle is held while its entity lives, so the collector leaves
    // it though no script has it. A dead entity's is let go of at the end
    // of the frame, and the one the script kept answers as a dead entity's.
    var handles = scripts.handles.valueIterator();
    while (handles.next()) |handle| try testing.expect(scripts.vm.held.contains(handle.obj()));
    const other_handle = scripts.handles.get(other).?;
    // So is each component a script reached, one handle however often it
    // asked: the finder's Health three times and its Transform2D once, the
    // other's Transform2D once.
    try testing.expectEqual(@as(usize, 3), scripts.component_handles.count());
    var other_place: ?flux.Value = null;
    var asked = scripts.component_handles.iterator();
    while (asked.next()) |entry| {
        try testing.expect(scripts.vm.held.contains(entry.value_ptr.obj()));
        if (entry.key_ptr.entity.eql(other)) other_place = entry.value_ptr.*;
    }
    // Taken back to the root first, or it would go with the one it hangs from.
    try app.setParent(finder, .none, false);
    app.world.despawn(other);
    _ = try app.step();
    try testing.expect(!scripts.handles.contains(other));
    try testing.expect(!scripts.vm.held.contains(other_handle.obj()));
    try testing.expectEqual(@as(usize, 2), scripts.component_handles.count());
    try testing.expect(!scripts.vm.held.contains(other_place.?.obj()));
    try testing.expect(scripts.handles.contains(finder));
    try testing.expect(!(try scripts.vm.callName(module, "keptAlive", &.{})).asBool());
    try testing.expectEqual(@as(usize, 0), scripts.failures);
    try testing.expectEqual(@as(usize, 0), app.signals.failures);
}

test "a script's signal calls a method another script declares" {
    const app = try scripted(.{});
    defer app.destroy();
    const door_file = try app.addScript("door.flux", door_signals);
    const bell_file = try app.addScript("bell.flux",
        \\var rung = 0;
        \\var last = "";
        \\struct Bell {
        \\    fn ring(self, by: string, times: int) {
        \\        rung = times;
        \\        last = by;
        \\    }
        \\}
    );
    const door = try app.world.spawnWith(.{Script.of(door_file)});
    const bell = try app.world.spawnWith(.{Script.of(bell_file)});
    try app.connectNamed(door, "Script.opened", .method(bell, "ring"), .{});
    for (0..3) |_| _ = try app.step();
    try testing.expectEqual(@as(i64, 3), global(app, bell_file, "rung").asInt());
    try testing.expectEqualStrings("hand", globalText(app, bell_file, "last"));
}

test "a connection made while its script did not compile is heard once it does" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("door.flux", "struct Door { signal opened(by: string, times: int)");
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_opened", Heard.onOpened);
    Heard.reset();

    // Nothing declares it yet: kept as written, and not heard.
    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{});
    var connections: [4]signals.Connection = undefined;
    try testing.expect(!app.connectionsFrom(door, &connections)[0].known);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), Heard.calls);

    try app.setScriptText(file, door_signals);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), Heard.calls);
    try testing.expect(app.connectionsFrom(door, &connections)[0].known);
}

test "a scene keeps a connection to a script's signal, and it is heard after reading" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.flux", .data = door_signals });

    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.loadScript("res://door.flux");
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{ .flags = .{ .persist = true } });
    const written = try scene.write(app, testing.allocator, .{});
    defer testing.allocator.free(written);
    try testing.expect(std.mem.find(u8, written, "\"opened\"") != null);

    const copy = try scriptedAt(root);
    defer copy.destroy();
    try copy.addMethod("_on_opened", Heard.onOpened);
    Heard.reset();
    _ = try scene.read(copy, written, .{});
    var connections: [4]signals.Connection = undefined;
    _ = try copy.step();
    try testing.expectEqual(@as(usize, 1), Heard.calls);
    var found: usize = 0;
    var query = try ecs.Query(.{Script}).over(&copy.world);
    while (query.next()) |chunk| {
        for (chunk.entities) |entity| {
            const kept = copy.connectionsFrom(entity, &connections);
            found += kept.len;
            for (kept) |c| try testing.expect(c.known);
        }
    }
    try testing.expectEqual(@as(usize, 1), found);
}

const Touched = struct {
    var by: Entity = .none;
    var calls: usize = 0;

    fn onTouched(_: *App, _: Entity, who: Entity) !void {
        by = who;
        calls += 1;
    }
};

test "a script's instance or self.entity, emitted, reaches the engine as its entity" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("pad.flux",
        \\struct Pad {
        \\    signal touched(by: any);
        \\    signal pressed(by: any);
        \\    fn update(self, dt: float) {
        \\        self.touched.emit(self.entity);
        \\        self.pressed.emit(self);
        \\    }
        \\}
    );
    const pad = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_touched", Touched.onTouched);
    Touched.calls = 0;
    try app.connectNamed(pad, "touched", .method(listener, "_on_touched"), .{});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), Touched.calls);
    try testing.expect(Touched.by.eql(pad));

    app.disconnectNamed(pad, "touched", .method(listener, "_on_touched"));
    try app.connectNamed(pad, "pressed", .method(listener, "_on_touched"), .{});
    Touched.by = .none;
    _ = try app.step();
    try testing.expectEqual(@as(usize, 2), Touched.calls);
    try testing.expect(Touched.by.eql(pad));
    try testing.expectEqual(@as(usize, 0), app.signals.failures);
}

test "a signal a component and the script both declare is named by which" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("player.flux",
        \\struct Player {
        \\    signal hit(damage: float);
        \\}
    );
    const player = try app.world.spawnWith(.{ Health{}, Script.of(file) });
    try testing.expectError(error.AmbiguousSignal, app.signalNamed(player, "hit"));
    try testing.expectEqualStrings("Health", (try app.signalNamed(player, "Health.hit")).component);
    try testing.expectEqualStrings("Script", (try app.signalNamed(player, "Script.hit")).component);
    var infos: [8]signals.Info = undefined;
    try testing.expectEqual(@as(usize, 2), app.signalsOf(player, &infos).len);
}

test "an instance let go of is no longer its entity's: what it emits after is not the entity's" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("door.flux",
        \\var kept: any = null;
        \\struct Door {
        \\    signal opened(by: string, times: int);
        \\    fn ready(self) { kept = self; }
        \\}
        \\fn ring() { kept.opened.emit("ghost", 99); }
    );
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_opened", Heard.onOpened);
    Heard.reset();
    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{});
    _ = try app.step();

    // Heard while it is the entity's.
    const scripts = app.scripts.?;
    _ = try scripts.vm.callName(scripts.moduleOf(file).?, "ring", &.{});
    try app.signals.drain(app);
    try testing.expectEqual(@as(usize, 1), Heard.calls);

    // Its `Script` taken off, the entity lives on with its connection, and
    // the instance a script kept speaks for nobody.
    try app.world.remove(door, Script);
    _ = try app.step();
    _ = try scripts.vm.callName(scripts.moduleOf(file).?, "ring", &.{});
    try app.signals.drain(app);
    try testing.expectEqual(@as(usize, 1), Heard.calls);
}

test "what a script emits that the engine cannot carry stops the script, and is counted" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("talker.flux",
        \\struct Talker {
        \\    signal said(what: any);
        \\    fn update(self, dt: float) { self.said.emit([1, 2]); }
        \\}
    );
    const talker = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_opened", Heard.onOpened);
    try app.connectNamed(talker, "said", .method(listener, "_on_opened"), .{});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.scripts.?.failures);
    try testing.expectEqual(@as(usize, 0), app.signals.failures);
}

// ---------------------------------------------------------------------------
// An editor's scripts
// ---------------------------------------------------------------------------

const edited_door =
    \\print("the top level");
    \\var opened_at = stamp("a variable");
    \\fn stamp(what: string) int {
    \\    print(what);
    \\    return 1;
    \\}
    \\struct Door {
    \\    signal opened(by: string, times: int);
    \\    var hinge: int = stamp("a default");
    \\    fn ready(self) { print("ready"); }
    \\    fn update(self, dt: float) { print("update"); }
    \\    fn knock(self) { print("knock"); }
    \\}
;

test "an editor's scripts are compiled, listed and connected to, and none of their code runs" {
    var out: std.Io.Writer.Allocating = .init(testing.allocator);
    defer out.deinit();
    const app = try scripted(.{ .run = false, .out = &out.writer });
    defer app.destroy();
    const file = try app.addScript("door.flux", edited_door);
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.addMethod("_on_opened", Heard.onOpened);
    for (0..3) |_| _ = try app.step();

    // Not the top level, a variable, a default, `ready` or `update`.
    try testing.expectEqualStrings("", out.written());
    try testing.expect(app.scripts.?.instanceOf(door) == null);
    try testing.expect(app.scripts.?.moduleOf(file) != null);

    var infos: [8]signals.Info = undefined;
    const listed = app.signalsOf(door, &infos);
    try testing.expectEqual(@as(usize, 1), listed.len);
    try testing.expectEqualStrings("opened", listed[0].name);
    try testing.expect(app.hasMethod(door, "knock"));
    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{});
    var connections: [4]signals.Connection = undefined;
    try testing.expect(app.connectionsFrom(door, &connections)[0].known);
    try testing.expectError(error.NotRunning, app.callMethodOn(door, "knock", &.{}));

    // New text is compiled afresh: its signal is there, and still nothing
    // runs.
    try app.setScriptText(file, edited_door ++ "\nstruct Latch { signal closed(); }");
    try testing.expect(app.scripts.?.moduleOf(file) != null);
    app.world.get(door, Script).?.* = Script.named(file, "Latch");
    try testing.expect(app.hasSignal(door, "closed"));
    _ = try app.step();
    try testing.expectEqualStrings("", out.written());
    try testing.expect(app.scripts.?.instanceOf(door) == null);
}

test "a connection an editor made while its script did not compile is known once it does" {
    const app = try scripted(.{ .run = false });
    defer app.destroy();
    const file = try app.addScript("door.flux", "struct Door { signal opened(by: string, times: int)");
    const door = try app.world.spawnWith(.{Script.of(file)});
    const listener = try app.world.spawnWith(.{Counter{}});
    try app.connectNamed(door, "opened", .method(listener, "_on_opened"), .{});
    var connections: [4]signals.Connection = undefined;
    try testing.expect(!app.connectionsFrom(door, &connections)[0].known);

    // No instance is ever made, so the file's own reading has to find it.
    try app.setScriptText(file, door_signals);
    try testing.expect(app.connectionsFrom(door, &connections)[0].known);
    try testing.expect(app.scripts.?.instanceOf(door) == null);
}

test "a script reads the game's files and keeps a save in the player's, and reaches nowhere else" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "levels.txt", .data = "meadow" });

    const app = try scriptedAt(root);
    defer app.destroy();
    app.project.user_root = try std.Io.Dir.path.join(testing.allocator, &.{ root, "saves" });
    const file = try app.addScript("saver.flux",
        \\const json = @import("json");
        \\var level = "";
        \\var loaded = 0;
        \\var names = 0;
        \\var first = "";
        \\var refused = "";
        \\var escaped = "";
        \\var missing = "";
        \\var outside = true;
        \\
        \\fn save(slot: any) {
        \\    files.writeText("user://slots/one.json", json.stringify(slot, 2)) catch |e| print("not saved:", e.name);
        \\}
        \\
        \\fn load() any {
        \\    const text = files.readText("user://slots/one.json") catch return null;
        \\    return json.parse(text) catch null;
        \\}
        \\
        \\struct Saver {
        \\    fn ready(self) {
        \\        level = files.readText("res://levels.txt") catch "";
        \\        save({"level": 3});
        \\        loaded = load()["level"];
        \\        files.makeDir("user://slots/old") catch {};
        \\        const listed = files.list("user://slots") catch [];
        \\        names = listed.len;
        \\        first = listed[0];
        \\        refused = files.writeText("res://levels.txt", "broken") catch |e| e.name;
        \\        escaped = files.readText("user://../../outside.txt") catch |e| e.name;
        \\        missing = files.readText("user://none.json") catch |e| e.name;
        \\        outside = files.exists("levels.txt");
        \\        files.remove("user://slots/old") catch {};
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();

    try testing.expectEqual(@as(u32, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("meadow", globalText(app, file, "level"));
    try testing.expectEqual(@as(i64, 3), global(app, file, "loaded").asInt());
    try testing.expectEqual(@as(i64, 2), global(app, file, "names").asInt());
    try testing.expectEqualStrings("old/", globalText(app, file, "first"));
    try testing.expectEqualStrings("NotAllowed", globalText(app, file, "refused"));
    try testing.expectEqualStrings("OutsideProject", globalText(app, file, "escaped"));
    try testing.expectEqualStrings("FileNotFound", globalText(app, file, "missing"));
    try testing.expect(!global(app, file, "outside").asBool());
    try testing.expect(!app.fileExists("user://slots/old"));

    const saved = try app.readText(testing.allocator, "user://slots/one.json");
    defer testing.allocator.free(saved);
    try testing.expect(std.mem.find(u8, saved, "\"level\": 3") != null);
    const kept = try tmp.dir.readFileAlloc(testing.io, "levels.txt", testing.allocator, .limited(64));
    defer testing.allocator.free(kept);
    try testing.expectEqualStrings("meadow", kept);
}

test "a script asks for the game's actions, and holds one down as a button on the screen does" {
    const app = try scripted(.{});
    defer app.destroy();
    try app.input.actions.add(testing.allocator, .{ .name = "jump", .bindings = &.{.keyOf(.space)} });
    const file = try app.addScript("jumper.flux",
        \\var pressed = false;
        \\var down = false;
        \\var named = "";
        \\var across = 0.0;
        \\struct Jumper {
        \\    fn ready(self) {
        \\        app.pressAction("jump", 1.0);
        \\    }
        \\    fn update(self, dt: float) {
        \\        if (app.actionJustPressed("jump")) pressed = true;
        \\        down = app.actionDown("jump");
        \\        named = app.describeAction("jump");
        \\        across = app.actionVector("ui_left", "ui_right", "ui_up", "ui_down").x;
        \\        app.releaseAction("jump");
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    app.input.apply(.{ .key = .{ .window = .none, .key = .right, .scancode = @fromBackingInt(0), .action = .press, .mods = .{} } });
    _ = try app.step();

    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(global(app, file, "pressed").asBool());
    try testing.expect(global(app, file, "down").asBool());
    try testing.expectEqualStrings("Space", globalText(app, file, "named"));
    try testing.expectEqual(@as(f64, 1), global(app, file, "across").asFloat());
    try testing.expect(!app.actionDown("jump"));
}

test "an editor's analysis offers the project's scripts to import, and a name one declares with its import" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "project.fluxion", .data =
        \\{ "fluxion_project": 2, "application": { "name": "Shop" } }
    });
    try tmp.dir.createDirPath(testing.io, "lib");
    try tmp.dir.createDirPath(testing.io, ".hidden");
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "lib/coins.flux", .data = "enum Coin { copper, gold }\nfn mint() Coin { return .gold; }\n" });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = ".hidden/secret.flux", .data = "fn hush() {}\n" });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "shop.flux", .data = "" });
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root });
    defer app.destroy();

    var arena_state: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();
    const quoted = "const c = @import(\"\");\n";
    const files = try flux.service.complete(testing.allocator, arena, "res://shop.flux", quoted, @intCast(std.mem.find(u8, quoted, "\"\"").? + 1), app.scriptSetup());
    var labels: std.ArrayList(u8) = .empty;
    for (files.items) |item| try labels.print(arena, "{s} ", .{item.label});
    try testing.expect(std.mem.find(u8, labels.items, "res://lib/coins.flux ") != null);
    try testing.expect(std.mem.find(u8, labels.items, "math ") != null);
    try testing.expect(std.mem.find(u8, labels.items, "secret") == null);
    try testing.expect(std.mem.find(u8, labels.items, "res://shop.flux ") == null);

    const typed = "struct Shop {\n    fn ready(self) {\n        const c = Coi\n    }\n}\n";
    const names = try flux.service.complete(testing.allocator, arena, "res://shop.flux", typed, @intCast(std.mem.find(u8, typed, "Coi\n").? + 3), app.scriptSetup());
    const coin = for (names.items) |item| {
        if (std.mem.eql(u8, item.label, "Coin")) break item;
    } else return error.NotOffered;
    try testing.expectEqualStrings("coins.Coin", coin.insert.?);
    try testing.expectEqual(@as(u32, 0), coin.also.?.at);
    try testing.expectEqualStrings("const coins = @import(\"res://lib/coins.flux\");\n", coin.also.?.text);
}

test "an editor's analysis offers the project's actions inside the quotes of a call that names one" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "project.fluxion", .data =
        \\{ "fluxion_project": 2, "application": { "name": "Keys" },
        \\  "input": { "actions": [ { "name": "jump", "bindings": [ { "type": "key", "key": "space" } ] } ] } }
    });
    // An editor's app: its own actions are the built-in ones alone.
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root, .project_input = false });
    defer app.destroy();

    var arena_state: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();
    const Case = struct { source: []const u8, offered: bool };
    for ([_]Case{
        .{ .source = "struct Hero { fn update(self, dt: float) { if (app.actionDown(\"ju$\")) {} } }", .offered = true },
        .{ .source = "struct Hero { fn update(self, dt: float) { _ = app.actionAxis(\"ui_left\", \"$\"); } }", .offered = true },
        // A strength is no action's name, nor is what `find` looks for.
        .{ .source = "struct Hero { fn ready(self) { app.pressAction(\"jump\", \"$\"); } }", .offered = false },
        .{ .source = "struct Hero { fn ready(self) { _ = app.find(\"$\"); } }", .offered = false },
    }) |case| {
        const where = std.mem.findScalar(u8, case.source, '$').?;
        const source = try std.mem.concat(arena, u8, &.{ case.source[0..where], case.source[where + 1 ..] });
        const found = try flux.service.complete(testing.allocator, arena, "hero.flux", source, @intCast(where), app.scriptSetup());
        var jump: ?flux.service.Item = null;
        var accept = false;
        for (found.items) |item| {
            if (std.mem.eql(u8, item.label, "jump")) jump = item;
            if (std.mem.eql(u8, item.label, "ui_accept")) accept = true;
        }
        try testing.expectEqual(case.offered, jump != null);
        try testing.expectEqual(case.offered, accept);
        if (jump) |item| try testing.expectEqualStrings("Space", item.detail);
    }
}

test "an editor's analysis knows the engine's calls and types: app's, an entity's, a component's got by its type, an event's" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    var arena_state: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();

    // Checked as the game would compile them.
    const source =
        \\struct Hero {
        \\    fn ready(self) {
        \\        const sprite = self.entity.get(AnimatedSprite2D);
        \\        sprite.play("run");
        \\        sprite.play("run", 2.0, false, 1);
        \\        self.entity.get(Timer).start(1.0, 2);
        \\        app.moveAndSlide();
        \\        app.find("Door").?.get(AnimatedSprite2D).playBackwards(3);
        \\    }
        \\}
    ;
    const a = try flux.service.Analysis.init(testing.allocator, "hero.flux", source, app.scriptSetup());
    defer a.deinit();
    var said: std.ArrayList([]const u8) = .empty;
    for (a.diagnostics.items.items) |d| try said.append(arena, try arena.dupe(u8, d.message));
    try testing.expectEqual(@as(usize, 4), said.items.len);
    try testing.expectEqualStrings("`play` takes 0 to 3 arguments, and is given 4", said.items[0]);
    try testing.expectEqualStrings("`start` takes 1 argument, and is given 2", said.items[1]);
    try testing.expectEqualStrings("`moveAndSlide` takes 1 argument, and is given 0", said.items[2]);
    try testing.expectEqualStrings("the argument must be string, not int", said.items[3]);

    // Offered after the dot, with their signatures: an entity has app's
    // calls given an entity first, under the names that fit it; an event
    // asked with `is` has its kind's fields.
    const Case = struct { []const u8, []const u8 };
    for ([_]Case{
        .{ "fn f() { app.$ }", "moveAndSlide" },
        .{ "struct H { fn ready(self) { self.entity.$ } }", "get" },
        .{ "struct H { fn ready(self) { self.entity.$ } }", "globalPosition" },
        .{ "struct H { fn ready(self) { self.entity.$ } }", "parent" },
        .{ "struct H { fn ready(self) { self.entity.get(AnimatedSprite2D).$ } }", "playBackwards" },
        .{ "struct H { fn ready(self) { self.entity.get(AnimatedSprite2D).sprite_frames.$ } }", "addAnimation" },
        .{ "struct H { fn input(self, event) { if (event is KeyEvent) event.$ } }", "isActionPressed" },
    }) |case| {
        const where = std.mem.findScalar(u8, case[0], '$').?;
        const text = try std.mem.concat(arena, u8, &.{ case[0][0..where], case[0][where + 1 ..] });
        const found = try flux.service.complete(testing.allocator, arena, "hero.flux", text, @intCast(where), app.scriptSetup());
        const item = for (found.items) |item| {
            if (std.mem.eql(u8, item.label, case[1])) break item;
        } else {
            std.debug.print("{s} is not offered in `{s}`\n", .{ case[1], case[0] });
            return error.NotOffered;
        };
        try testing.expect(std.mem.startsWith(u8, item.detail, "fn "));
    }

    // An event's fields, once `is` says its kind; the methods the engine
    // calls, whole, where a struct's member is written.
    const fields = "struct H { fn input(self, event) { if (event is MouseButtonEvent) event.$ } }";
    const at = std.mem.findScalar(u8, fields, '$').?;
    const found = try flux.service.complete(testing.allocator, arena, "hero.flux", try std.mem.concat(arena, u8, &.{ fields[0..at], fields[at + 1 ..] }), @intCast(at), app.scriptSetup());
    for ([_][]const u8{ "button", "position", "double_click" }) |name| {
        for (found.items) |item| {
            if (std.mem.eql(u8, item.label, name)) break;
        } else return error.NotOffered;
    }
    // The components and the engine's other types, where one is given as a
    // value: `get(Sprite)`, `is KeyEvent`, `Key.escape`.
    for ([_][2][]const u8{
        .{ "struct H { fn ready(self) { self.entity.get(Spri$) } }", "Sprite" },
        .{ "struct H { fn ready(self) { self.entity.add(AnimatedSp$) } }", "AnimatedSprite2D" },
        .{ "struct H { fn input(self, event: InputEvent) { if (event is KeyE$) {} } }", "KeyEvent" },
        .{ "struct H { fn ready(self) { const k = Ke$ } }", "Key" },
    }) |case| {
        const cut = std.mem.findScalar(u8, case[0], '$').?;
        const got = try flux.service.complete(testing.allocator, arena, "hero.flux", try std.mem.concat(arena, u8, &.{ case[0][0..cut], case[0][cut + 1 ..] }), @intCast(cut), app.scriptSetup());
        for (got.items) |item| {
            if (std.mem.eql(u8, item.label, case[1])) break;
        } else {
            std.debug.print("{s} is not offered in `{s}`\n", .{ case[1], case[0] });
            return error.NotOffered;
        }
    }
    const hooks = "struct H {\n    fn upd$\n}\n";
    const hook_at = std.mem.findScalar(u8, hooks, '$').?;
    const offered = try flux.service.complete(testing.allocator, arena, "hero.flux", try std.mem.concat(arena, u8, &.{ hooks[0..hook_at], hooks[hook_at + 1 ..] }), @intCast(hook_at), app.scriptSetup());
    const update = for (offered.items) |item| {
        if (std.mem.eql(u8, item.label, "update")) break item;
    } else return error.NotOffered;
    try testing.expectEqualStrings("fn update(self, dt: float) {\n        \n    }", update.insert.?);
}

test "a script connects to and awaits the engine's signals: a component's, a timer's, and the next frame" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("watcher.flux",
        \\var fired = 0;
        \\var waited = false;
        \\var frames = 0;
        \\var hurt = 0.0;
        \\var by_whom = true;
        \\fn onTimeout() { fired += 1; }
        \\fn onHit(damage: float, by: any) {
        \\    hurt += damage;
        \\    by_whom = by != null;
        \\}
        \\struct Watcher {
        \\    fn ready(self) {
        \\        app.createTimer(0.25).get(Timer).timeout.connect(onTimeout);
        \\        self.entity.get(Health).hit.connect(onHit);
        \\        self.wait();
        \\        self.count();
        \\    }
        \\    fn wait(self) {
        \\        await app.createTimer(0.5).get(Timer).timeout;
        \\        waited = true;
        \\    }
        \\    fn count(self) {
        \\        await app.nextFrame();
        \\        frames += 1;
        \\        await app.nextFrame();
        \\        frames += 1;
        \\    }
        \\}
    );
    const watcher = try app.world.spawnWith(.{ Health{}, Script.of(file) });

    // A wait begun in a frame is over in the next, however early it began.
    _ = try app.step();
    try testing.expectEqual(@as(i64, 0), global(app, file, "frames").asInt());
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, file, "frames").asInt());
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "frames").asInt());

    try app.emit(watcher, Health, .hit, .{ .damage = 5, .by = .none });
    for (0..4) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 1), global(app, file, "fired").asInt());
    try testing.expect(global(app, file, "waited").asBool());
    try testing.expectEqual(@as(f64, 5), global(app, file, "hurt").asFloat());
    try testing.expect(!global(app, file, "by_whom").asBool());
    // The timers went with their timeouts, and their signals with them.
    try testing.expectEqual(@as(usize, 1), app.scripts.?.bridges.items.len);
}

test "a script asks how much its scripts hold: lists made and dropped every frame are collected as they go" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("shapes.flux",
        \\var peak = 0;
        \\var cycles = 0;
        \\var live = 0;
        \\var asked = false;
        \\
        \\struct Shapes {
        \\    fn update(self, dt: float) {
        \\        var shapes: [[vec2]] = [];
        \\        for (0..200) |i| {
        \\            const x = float(i);
        \\            shapes.push([vec2(x, 1), vec2(x, 2), vec2(x + 1, 2), vec2(x + 1, 1)]);
        \\        }
        \\        const stats = app.scriptStats();
        \\        if (stats.bytes > peak) peak = stats.bytes;
        \\        cycles = stats.cycles;
        \\        live = stats.live;
        \\        asked = stats.objects > 0 and stats.threshold > 0;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});

    for (0..300) |_| _ = try app.step();

    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(global(app, file, "asked").asBool());
    // Every frame drops some 200 lists of four: counted, they are collected
    // many times over, and what the scripts hold stays near one frame's.
    try testing.expect(global(app, file, "cycles").asInt() > 20);
    try testing.expect(global(app, file, "peak").asInt() < 4 * 1024 * 1024);
    try testing.expect(global(app, file, "live").asInt() < 2000);
    // From Zig, the same numbers: at least as many collections, since the
    // frame went on after the script asked.
    const stats = script.ScriptStats.of(app.scripts.?.vm);
    try testing.expect(stats.cycles >= @as(u64, @intCast(global(app, file, "cycles").asInt())));
}

test "a script writes dates in the game's culture, counts with them, reads ISO 8601, and runs a clock of its own" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("calendar.flux",
        \\var formatted = "";
        \\var named = "";
        \\var added = "";
        \\var parsed = "";
        \\var clock_text = "";
        \\var words = "";
        \\var styled = "";
        \\var day_name = "";
        \\var refused = "";
        \\var hours_seen = 0;
        \\var night: any = null;
        \\fn heard(hours: int) { hours_seen += hours; }
        \\struct Calendar {
        \\    fn ready(self) {
        \\        time.setLocale("en-US") catch {};
        \\        const d = time.utcDate(2026, 9, 25, 19, 42, 5);
        \\        formatted = d.format("yyyy-MM-dd HH:mm:ss");
        \\        named = d.format("EEEE, MMMM d");
        \\        added = d.addDays(7).addMonths(1).format("yyyy-MM-dd");
        \\        parsed = (time.parse("2026-09-25T18:00:00+02:00") catch return).toUtc().iso();
        \\        clock_text = time.minutes(65).format();
        \\        words = time.hours(26).format(.wide);
        \\        styled = d.formatStyle(.long, null);
        \\        day_name = d.weekdayName(.abbreviated);
        \\        const wrong: any = time.parse("the day after") catch null;
        \\        if (wrong == null) refused = "refused";
        \\        night = time.clock(time.utcDate(2026, 1, 1), 3600);
        \\        night.hour_passed.connect(heard);
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("2026-09-25 19:42:05", globalText(app, file, "formatted"));
    try testing.expectEqualStrings("Friday, September 25", globalText(app, file, "named"));
    try testing.expectEqualStrings("2026-11-02", globalText(app, file, "added"));
    try testing.expectEqualStrings("2026-09-25T16:00:00Z", globalText(app, file, "parsed"));
    try testing.expectEqualStrings("1:05:00", globalText(app, file, "clock_text"));
    try testing.expectEqualStrings("1 day, 2 hours", globalText(app, file, "words"));
    try testing.expectEqualStrings("September 25, 2026", globalText(app, file, "styled"));
    try testing.expectEqualStrings("Fri", globalText(app, file, "day_name"));
    try testing.expectEqualStrings("refused", globalText(app, file, "refused"));
    try testing.expectEqualStrings("en-US", try app.locale());

    // A frame is a quarter of a second, and the clock an hour a second.
    for (0..8) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 2), global(app, file, "hours_seen").asInt());
    // Paused, it stands.
    app.setPaused(true);
    for (0..8) |_| _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "hours_seen").asInt());
}

test "an editor's analysis knows time's calls and what they give" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    var arena_state: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();
    const source =
        \\fn f() {
        \\    time.date(2026);
        \\    time.now().addDays("one");
        \\}
    ;
    const a = try flux.service.Analysis.init(testing.allocator, "calendar.flux", source, app.scriptSetup());
    defer a.deinit();
    var said: std.ArrayList([]const u8) = .empty;
    for (a.diagnostics.items.items) |d| try said.append(arena, try arena.dupe(u8, d.message));
    try testing.expect(said.items.len >= 2);
    try testing.expectEqualStrings("`date` takes 3 to 6 arguments, and is given 1", said.items[0]);

    const text = "fn f() { time.now().$ }";
    const where = std.mem.findScalar(u8, text, '$').?;
    const shown = try std.mem.concat(arena, u8, &.{ text[0..where], text[where + 1 ..] });
    const found = try flux.service.complete(testing.allocator, arena, "calendar.flux", shown, @intCast(where), app.scriptSetup());
    for ([_][]const u8{ "formatStyle", "addDays", "relative", "year" }) |wanted| {
        for (found.items) |item| {
            if (std.mem.eql(u8, item.label, wanted)) break;
        } else {
            std.debug.print("{s} is not offered\n", .{wanted});
            return error.NotOffered;
        }
    }
}

test "a script makes entities and scenes, takes them out, and calls what it defers at the end of the frame" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "crate.json", .data =
        \\{ "fluxion_scene": 3, "entities": [ { "uuid": "00000000-0000-4000-8000-00000000000a", "name": "crate", "Counter": { "value": 7 } } ] }
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.addScript("maker.flux",
        \\var made_name = "";
        \\var crate_value = 0;
        \\var deferred = 0;
        \\var deferred_then = -1;
        \\var gone = true;
        \\fn later() { deferred += 1; }
        \\struct Maker {
        \\    fn ready(self) {
        \\        const child = self.entity.spawnChild();
        \\        _ = child.add(Marker);
        \\        child.setName("made");
        \\        made_name = child.name();
        \\        const crate = app.instantiate("res://crate.json", self.entity);
        \\        crate_value = crate.get(Counter).value;
        \\        app.callDeferred(later);
        \\        deferred_then = deferred;
        \\        child.despawn();
        \\        gone = !child.alive();
        \\    }
        \\}
    );
    const maker = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("made", globalText(app, file, "made_name"));
    try testing.expectEqual(@as(i64, 7), global(app, file, "crate_value").asInt());
    try testing.expectEqual(@as(i64, 0), global(app, file, "deferred_then").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "deferred").asInt());
    try testing.expect(global(app, file, "gone").asBool());
    try testing.expectEqual(@as(i64, 1), app.childCount(maker));
}

test "a script paints a tile map, by a tile's place on the sheet or by a cell it was given, mirrors one, and empties another" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("painter.flux",
        \\var size = 0.0;
        \\var column = -1;
        \\var was_empty = false;
        \\var used_width = 0;
        \\struct Painter {
        \\    fn ready(self) {
        \\        const map = self.entity;
        \\        for (range(4)) |x| app.paintTile(map, x, 0, 2, 1);
        \\        app.paintTile(map, 0, 5, 3, 0, 0);
        \\        const copied = app.tileAt(map, 1, 0);
        \\        app.setTile(map, 9, 0, copied.mirrored(true, false));
        \\        app.eraseTile(map, 0, 5);
        \\        was_empty = app.tileAt(map, 0, 5).isEmpty();
        \\        column = app.tileAt(map, 9, 0).x;
        \\        size = app.tileSizeOf(map)[0];
        \\        used_width = app.usedCells(map).?.size.x;
        \\    }
        \\}
    );
    const map = try app.world.spawnWith(.{ Transform2D{}, tilemap.TileMap{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(app.tileAt(map, 3, 0).eql(.at(0, 2, 1)));
    try testing.expect(app.tileAt(map, 9, 0).eql(tilemap.Cell.at(0, 2, 1).with(tilemap.Cell.flip_h, true)));
    try testing.expect(app.tileAt(map, 0, 5).isEmpty());
    try testing.expect(global(app, file, "was_empty").asBool());
    try testing.expectEqual(@as(i64, 2), global(app, file, "column").asInt());
    try testing.expect(global(app, file, "size").asFloat() > 0);
    try testing.expectEqual(@as(i64, 10), global(app, file, "used_width").asInt());
}

test "a script saves a branch of the world as a scene of its own, JSON and CBOR, and reads it back, its options made with .{ ... }" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.addScript("garden.flux",
        \\var json_size = 0;
        \\var cbor_size = 0;
        \\var read_back = 0;
        \\var total = 0;
        \\struct Garden {
        \\    fn ready(self) {
        \\        const garden = self.entity.spawnChild();
        \\        garden.setName("Garden");
        \\        for ([3, 4]) |value| garden.spawnChild().add(Counter).value = value;
        \\        app.saveScene("res://garden.json", .{ .root = garden }) catch return;
        \\        app.saveScene("res://garden.cbor", .{ .root = garden, .format = .cbor, .indent = 0 }) catch return;
        \\        json_size = files.size("res://garden.json") catch 0;
        \\        cbor_size = files.size("res://garden.cbor") catch 0;
        \\        garden.despawn();
        \\        const shelf = self.entity.spawnChild();
        \\        _ = app.readScene("res://garden.cbor", .{ .parent = shelf }) catch return;
        \\        const back = app.childAt(shelf, 0);
        \\        read_back = app.childCount(back);
        \\        for (app.children(back)) |plant| total += plant.get(Counter).value;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(global(app, file, "json_size").asInt() > global(app, file, "cbor_size").asInt());
    try testing.expect(global(app, file, "cbor_size").asInt() > 0);
    try testing.expectEqual(@as(i64, 2), global(app, file, "read_back").asInt());
    try testing.expectEqual(@as(i64, 7), global(app, file, "total").asInt());
}

test "a file is a value of its kind to a script, made from its path where one is wanted: one file, one value" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.flux", .data = "struct Door {}" });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "ball.json", .data =
        \\{ "fluxion_scene": 3, "entities": [ { "uuid": "00000000-0000-4000-8000-0000000000b1", "name": "Ball" } ] }
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.addScript("swap.flux",
        \\var before = "";
        \\var after = "";
        \\var same = false;
        \\struct Swap {
        \\    fn ready(self) {
        \\        before = self.entity.get(Script).source.?.resource_path;
        \\        const other = app.newEntity(null);
        \\        other.add(Script).source = "res://door.flux";
        \\        const door: ScriptFile = "res://door.flux";
        \\        same = other.get(Script).source == door;
        \\        after = door.resource_path;
        \\        const ball: Scene = "res://ball.json";
        \\        _ = app.instantiate(ball, null);
        \\        _ = app.instantiate("res://ball.json", null);
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("swap.flux", globalText(app, file, "before"));
    try testing.expectEqualStrings("res://door.flux", globalText(app, file, "after"));
    try testing.expect(global(app, file, "same").asBool());
    try testing.expect(app.find("Ball") != null);
}

test "the engine's enums list their members, found by name, as a script's own do" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("modes.flux",
        \\var names = "";
        \\var found = false;
        \\struct Modes {
        \\    fn ready(self) {
        \\        names = WindowMode.members().map(fn(m: WindowMode) string { return m.name(); }).join(",");
        \\        found = Key.from_name("space") == Key.space and WindowMode.from_name("sideways") == null;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("windowed,minimized,maximized,fullscreen,exclusive_fullscreen", globalText(app, file, "names"));
    try testing.expect(global(app, file, "found").asBool());
}

test "a script's @exports hold files, lists of anything and maps, from a scene and back to it" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.flux", .data = "struct Door {}" });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "chest.flux", .data =
        \\enum Metal { tin, gold }
        \\var told = "";
        \\struct Chest {
        \\    @export var opens: ?ScriptFile = null;
        \\    @export var moods: [Metal];
        \\    @export var spots: [vec3];
        \\    @export var worth: [Metal: int];
        \\    @export var stock: [string: float];
        \\    @export var keys: [ScriptFile];
        \\    fn ready(self) {
        \\        const ale = self.stock.get("ale", 0.0);
        \\        told = f"{self.opens.?.resource_path} {self.moods} {self.spots.len} {self.worth[.gold]} {ale} {self.keys.len}";
        \\    }
        \\}
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const level =
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-0000000000c1", "name": "chest", "Script": { "source": "res://chest.flux" },
        \\    "exports": { "opens": "res://door.flux", "moods": ["gold", "tin"], "spots": [[1, 2, 3]],
        \\                 "worth": { "gold": 9, "tin": 1 }, "stock": { "ale": 2.5 }, "keys": ["res://door.flux", "res://door.flux"] } }
        \\] }
    ;
    _ = try scene.read(app, level, .{});
    _ = try app.step();
    const file = app.findScript("res://chest.flux").?;
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("res://door.flux [Metal.gold, Metal.tin] 1 9 2.5 2", globalText(app, file, "told"));

    // An editor is told what each holds: the list's items, the map's keys
    // and values, and which of the engine's types a file is.
    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const listed = try app.exportedFields(app.find("chest").?, arena.allocator());
    try testing.expectEqual(script.runtime.Kind.host, listed[0].shape.kind);
    try testing.expect(listed[0].shape.host.?.same(@import("fluxion_reflect").typeOf(script.RefOf(.script))));
    try testing.expectEqual(script.runtime.Kind.enum_member, listed[1].element.kind);
    try testing.expectEqualStrings("gold", listed[1].element.members[1]);
    try testing.expectEqual(script.runtime.Kind.vec3, listed[2].element.kind);
    try testing.expectEqual(script.runtime.Kind.enum_member, listed[3].key.kind);
    try testing.expectEqual(script.runtime.Kind.float, listed[4].element.kind);
    try testing.expectEqual(script.runtime.Kind.host, listed[5].element.kind);

    // What a script holds is written as a scene says it.
    var doc: @import("fluxion_json").Document = try .init(testing.allocator);
    defer doc.deinit();
    const chest = app.scripts.?.instances.get(app.find("chest").?).?.value;
    const vm = app.scripts.?.vm;
    try testing.expectEqualStrings("res://door.flux", (try script.jsonOf(&doc, vm.getField(chest, "opens").?)).asString().?);
    const worth = try script.jsonOf(&doc, vm.getField(chest, "worth").?);
    try testing.expectEqual(@as(i64, 9), worth.get("gold").asInt(i64).?);
}

const guard_script =
    \\enum Mood { calm, angry }
    \\var seen_hp = 0;
    \\var angry = false;
    \\var steps = 0;
    \\var alpha = 0.0;
    \\var aimed = false;
    \\var motto = "";
    \\struct Guard {
    \\    /// What it takes.
    \\    @export @range(0, 100) var hp: int = 10;
    \\    @export var mood: Mood = .calm;
    \\    @export var path: [vec2];
    \\    @export var tint: color = color(1, 1, 1);
    \\    @export @entity var target: any = null;
    \\    @export @multiline var motto: string = "halt";
    \\    var hidden = 3;
    \\    fn ready(self) {
    \\        seen_hp = self.hp;
    \\        angry = self.mood == Mood.angry;
    \\        steps = self.path.len;
    \\        alpha = self.tint.a;
    \\        aimed = self.target != null;
    \\        motto = self.motto;
    \\    }
    \\}
;

test "a scene gives a script's @exports their values before its ready, and writes them back" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "guard.flux", .data = guard_script });
    const app = try scriptedAt(root);
    defer app.destroy();

    const level =
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-00000000000a", "name": "post" },
        \\  { "uuid": "00000000-0000-4000-8000-00000000000b", "name": "guard", "Script": { "source": "res://guard.flux" },
        \\    "exports": { "hp": 42, "mood": "angry", "path": [[0, 0], [16, 0]], "tint": "#ff000080",
        \\                 "target": "00000000-0000-4000-8000-00000000000a", "hidden": 9, "gone": 1 } }
        \\] }
    ;
    _ = try scene.read(app, level, .{});
    _ = try app.step();
    const file = app.findScript("res://guard.flux").?;
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 42), global(app, file, "seen_hp").asInt());
    try testing.expect(global(app, file, "angry").asBool());
    try testing.expectEqual(@as(i64, 2), global(app, file, "steps").asInt());
    try testing.expectApproxEqAbs(@as(f64, 0.5), global(app, file, "alpha").asFloat(), 0.01);
    try testing.expect(global(app, file, "aimed").asBool());
    // Not given, a field keeps its default.
    try testing.expectEqualStrings("halt", globalText(app, file, "motto"));

    // An editor lists what the struct exports, with what it says of each.
    const guard = app.find("guard").?;
    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const listed = try app.exportedFields(guard, arena.allocator());
    try testing.expectEqual(@as(usize, 6), listed.len);
    try testing.expectEqualStrings("What it takes.", listed[0].doc.?);
    try testing.expectEqual(@as(i64, 100), listed[0].annotation("range").?[1].int);

    const written = try scene.write(app, testing.allocator, .{});
    defer testing.allocator.free(written);
    try testing.expect(std.mem.find(u8, written, "\"exports\"") != null);
    try testing.expect(std.mem.find(u8, written, "\"hp\": 42") != null);
    try testing.expect(std.mem.find(u8, written, "\"mood\": \"angry\"") != null);
}

test "a list of entities an @export holds is given by their UUIDs, one the world has not got as null" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "screen.flux", .data =
        \\var first = "";
        \\var count = 0;
        \\var gone = false;
        \\var marked = 0;
        \\struct Screen {
        \\    @export var cameras: [Entity];
        \\    @export @entity var spares: [?Entity];
        \\    fn ready(self) {
        \\        count = self.cameras.len;
        \\        first = self.cameras[0].name();
        \\        gone = self.spares[1] == null;
        \\        marked = self.spares.len;
        \\    }
        \\}
    });
    const app = try scriptedAt(root);
    defer app.destroy();

    const level =
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-00000000000a", "name": "near" },
        \\  { "uuid": "00000000-0000-4000-8000-00000000000b", "name": "far" },
        \\  { "uuid": "00000000-0000-4000-8000-00000000000c", "name": "screen", "Script": { "source": "res://screen.flux" },
        \\    "exports": { "cameras": ["00000000-0000-4000-8000-00000000000a", "00000000-0000-4000-8000-00000000000b"],
        \\                 "spares": ["00000000-0000-4000-8000-00000000000b", "00000000-0000-4000-8000-0000000000ff"] } }
        \\] }
    ;
    _ = try scene.read(app, level, .{});
    _ = try app.step();
    const file = app.findScript("res://screen.flux").?;
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 2), global(app, file, "count").asInt());
    try testing.expectEqualStrings("near", globalText(app, file, "first"));
    try testing.expectEqual(@as(i64, 2), global(app, file, "marked").asInt());
    try testing.expect(global(app, file, "gone").asBool());
}

test "a list an @export holds takes every kind of value a single one does" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    var pixels: [4 * 4]u8 = @splat(255);
    var name: [256]u8 = undefined;
    try @import("fluxion_image").png.writeFile(testing.allocator, testing.io, try std.mem.print(&name, "{s}/pic.png", .{root}), .{ .width = 2, .height = 2, .pixels = &pixels, .row_pitch = 8 }, .{});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "every.flux", .data =
        \\enum Metal { tin, gold }
        \\var told = "";
        \\struct Every {
        \\    @export var whole: [int];
        \\    @export var number: [float];
        \\    @export var flag: [bool];
        \\    @export var text: [string];
        \\    @export var plane: [vec2];
        \\    @export var space: [vec3];
        \\    @export var tint: [color];
        \\    @export var turn: [quat];
        \\    @export var metal: [Metal];
        \\    @export var picture: [Texture];
        \\    @export var thing: [Entity];
        \\    @export var maybe: [?int];
        \\    @export var anything: [any];
        \\    @export @entity var marked: [any];
        \\    @export var single: quat = quat();
        \\    fn ready(self) {
        \\        told = str(self.whole[0]) + " " + str(self.number[0]) + " " + str(self.flag[0]) + " " + self.text[0]
        \\            + " " + str(self.plane[0].y) + " " + str(self.space[0].z) + " " + str(self.tint[0].a) + " " + str(self.turn[0].w)
        \\            + " " + str(self.metal[0] == Metal.gold) + " " + str(self.picture.len == 1) + " " + self.thing[0].name()
        \\            + " " + str(self.maybe[0] == null) + " " + self.anything[0] + " " + self.marked[0].name() + " " + str(self.single.w);
        \\    }
        \\}
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const level =
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-00000000000a", "name": "post" },
        \\  { "name": "all", "Script": { "source": "res://every.flux" }, "exports": {
        \\    "whole": [7], "number": [1.5], "flag": [true], "text": ["hi"], "plane": [[1, 2]], "space": [[1, 2, 3]],
        \\    "tint": ["#ff000080"], "turn": [[0, 0, 0, 1]], "metal": ["gold"], "picture": ["res://pic.png"],
        \\    "thing": ["00000000-0000-4000-8000-00000000000a"], "maybe": [null], "anything": ["word"],
        \\    "marked": ["00000000-0000-4000-8000-00000000000a"], "single": [0, 0, 0, 1] } }
        \\] }
    ;
    _ = try scene.read(app, level, .{});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const file = app.findScript("res://every.flux").?;
    try testing.expectEqualStrings("7 1.5 true hi 2.0 3.0 0.501960813999176 1.0 true true post true word post 1.0", globalText(app, file, "told"));
}

test "a list an @export holds may hold lists, maps and structs, as deep as they go, and a struct alone; a data file writes them back" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "deep.flux", .data =
        \\var told = "";
        \\struct Item {
        \\    @export var name: string = "none";
        \\    @export var hp: int = 3;
        \\    @export var spot: vec3 = vec3(0, 0, 0);
        \\    @export var kids: [Item];
        \\    @export @entity var owner: any = null;
        \\}
        \\struct Deep {
        \\    @export var rows: [[int]];
        \\    @export var items: [Item];
        \\    @export var one: ?Item = null;
        \\    @export var maybe: [?Item];
        \\    @export var named: [string: [Item]];
        \\    @export var maps: [[string: int]];
        \\    fn ready(self) {
        \\        told = str(self.rows[1][0]) + " " + self.items[0].name + " " + str(self.items[0].hp) + " " + str(self.items[1].hp)
        \\            + " " + self.items[0].kids[0].name + " " + str(self.items[0].spot.z) + " " + self.items[0].owner.name()
        \\            + " " + self.one.?.name + " " + str(self.maybe[0] == null) + " " + str(self.maybe[1].?.hp)
        \\            + " " + self.named["a"][0].name + " " + str(self.maps[0]["x"]);
        \\    }
        \\}
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const level =
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-00000000000a", "name": "post" },
        \\  { "name": "deep", "Script": { "source": "res://deep.flux" }, "exports": {
        \\    "rows": [[1, 2], [7]],
        \\    "items": [ { "name": "sword", "hp": 9, "spot": [1, 2, 5], "kids": [ { "name": "hilt" } ], "owner": "00000000-0000-4000-8000-00000000000a" }, {} ],
        \\    "one": { "name": "alone" },
        \\    "maybe": [null, { "hp": 4 }],
        \\    "named": { "a": [ { "name": "in a map" } ] },
        \\    "maps": [ { "x": 6 } ] } }
        \\] }
    ;
    _ = try scene.read(app, level, .{});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const file = app.findScript("res://deep.flux").?;
    try testing.expectEqualStrings("7 sword 9 3 hilt 5.0 post alone true 4 in a map 6", globalText(app, file, "told"));

    // What an editor is told of them: how deep, and what a struct holds.
    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const listed = try app.exportedFields(app.find("deep").?, arena.allocator());
    try testing.expectEqual(script.runtime.Kind.list, listed[0].element.kind);
    try testing.expectEqual(script.runtime.Kind.int, listed[0].element.element.?.kind);
    try testing.expectEqualStrings("Item", listed[1].element.name);
    try testing.expectEqualStrings("hp", listed[1].element.fields[1].name);
    try testing.expectEqual(@as(i64, 3), listed[1].element.fields[1].default.asInt(i64).?);
    // A struct holding a list of itself ends where an editor stops being told.
    try testing.expectEqual(script.runtime.Kind.instance, listed[1].element.fields[3].element.kind);

    // A struct as a file writes it: its @exports, by name.
    var doc: @import("fluxion_json").Document = try .init(testing.allocator);
    defer doc.deinit();
    const deep = app.scripts.?.instanceOf(app.find("deep").?).?;
    const items = try script.jsonOf(&doc, app.scripts.?.vm.getField(deep, "items").?);
    try testing.expectEqualStrings("sword", items.get(0).get("name").asString().?);
    try testing.expectEqualStrings("hilt", items.get(0).get("kids").get(0).get("name").asString().?);
    try testing.expectEqual(@as(usize, 2), (try script.jsonOf(&doc, app.scripts.?.vm.getField(deep, "rows").?)).get(0).len());
}

test "a default a script's field has is what a scene would write of it" {
    var doc: @import("fluxion_json").Document = try .init(testing.allocator);
    defer doc.deinit();
    const app = try scripted(.{});
    defer app.destroy();
    const vm = app.scripts.?.vm;
    try testing.expectEqual(@as(i64, 3), (try script.jsonOf(&doc, .int(3))).asInt(i64).?);
    const pair = try script.jsonOf(&doc, .vec2(1, 2));
    try testing.expectEqual(@as(f64, 2), pair.get(1).asFloat(f64).?);
    const red = try vm.newColor(.{ 1, 0, 0, 1 });
    try testing.expectEqualStrings("#ff0000", (try script.jsonOf(&doc, red)).asString().?);
}

fn keyed(key: @import("fluxion_platform").Key, action: @import("fluxion_platform").Action) @import("fluxion_platform").Event {
    return .{ .key = .{ .window = .none, .key = key, .virtual = key, .scancode = @fromBackingInt(0), .action = action, .mods = .{} } };
}

test "a script names the pointer's shapes and a controller's buttons and axes as the engine does: CursorShape, GamepadButton, GamepadAxis" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("names.flux",
        \\var shapes = 0;
        \\var shape = "";
        \\var button = "";
        \\var axis = "";
        \\var mode = "";
        \\struct Names {
        \\    fn ready(self) {
        \\        const all = CursorShape.members();
        \\        shapes = all.len;
        \\        app.setDefaultCursorShape(all[2]);
        \\        shape = app.defaultCursorShape().name();
        \\        button = (GamepadButton.from_int(7) orelse GamepadButton.a).name();
        \\        axis = GamepadAxis.left_trigger.name();
        \\        const hidden: Cursor = .hidden;
        \\        mode = hidden.name();
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const platform = @import("fluxion_platform");
    try testing.expectEqual(@as(i64, std.enums.values(platform.CursorShape).len), global(app, file, "shapes").asInt());
    try testing.expectEqualStrings("crosshair", globalText(app, file, "shape"));
    try testing.expectEqualStrings("start", globalText(app, file, "button"));
    try testing.expectEqualStrings("left_trigger", globalText(app, file, "axis"));
    try testing.expectEqualStrings("hidden", globalText(app, file, "mode"));
}

test "a script makes an action of its own, binds a key to it from an event, lists the actions, and takes the key and the action off again" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("maker.flux",
        \\var made = false;
        \\var again = "";
        \\var listed = false;
        \\var fired = 0;
        \\var unbound = false;
        \\var gone = false;
        \\struct Maker {
        \\    fn ready(self) {
        \\        app.addAction("fire", 0.3) catch return;
        \\        made = app.hasAction("fire");
        \\        app.addAction("fire") catch |e| { again = e.name; };
        \\        listed = app.actionNames().contains("fire");
        \\    }
        \\    fn input(self, event: InputEvent) {
        \\        if (event.isActionPressed("fire")) fired += 1;
        \\        if (!(event is KeyEvent) or !event.pressed) return;
        \\        if (event.key == .f and fired == 0) app.bindAction("fire", event);
        \\        if (event.key == .f and fired == 2) {
        \\            unbound = app.unbindAction("fire", event);
        \\            gone = app.removeAction("fire") and !app.hasAction("fire") and !app.actionNames().contains("fire");
        \\        }
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expect(global(app, file, "made").asBool());
    try testing.expectEqualStrings("ActionExists", globalText(app, file, "again"));
    try testing.expect(global(app, file, "listed").asBool());

    // F, the first time, is bound to fire; each press after fires it.
    for (0..3) |_| {
        app.input.apply(keyed(.f, .press));
        _ = try app.step();
        app.input.apply(keyed(.f, .release));
        _ = try app.step();
    }
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 2), global(app, file, "fired").asInt());
    try testing.expect(global(app, file, "unbound").asBool());
    try testing.expect(global(app, file, "gone").asBool());
}

test "a script hears the player's input, takes it from the scripts after it, and rebinds an action from it" {
    const app = try scripted(.{});
    defer app.destroy();
    try app.input.actions.add(testing.allocator, .{ .name = "jump", .bindings = &.{.keyOf(.space)} });
    const first = try app.addScript("first.flux",
        \\var jumps = 0;
        \\var named = "";
        \\var released = 0;
        \\struct First {
        \\    fn input(self, event) {
        \\        if (event.isActionPressed("jump")) {
        \\            jumps += 1;
        \\            named = event.describe();
        \\            app.setInputAsHandled();
        \\        }
        \\        if (event.isActionReleased("jump")) released += 1;
        \\        if (event is KeyEvent and event.key == .j and event.pressed and !app.actionDown("jump")) {
        \\            _ = app.clearAction("jump");
        \\            app.bindAction("jump", event);
        \\        }
        \\    }
        \\}
    );
    const second = try app.addScript("second.flux",
        \\var heard = 0;
        \\var unheard = 0;
        \\struct Second {
        \\    fn input(self, event: InputEvent) {
        \\        if (event is KeyEvent) heard += 1;
        \\    }
        \\    fn unhandled_input(self, event: any) {
        \\        if (event is MouseButtonEvent and event.pressed and event.button == .left and !event.mods.shift) unheard += 1;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(first)});
    _ = try app.world.spawnWith(.{Script.of(second)});
    _ = try app.step();

    // Taken by the first, the press never reaches the second.
    app.input.apply(keyed(.space, .press));
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, first, "jumps").asInt());
    try testing.expectEqualStrings("Space", globalText(app, first, "named"));
    try testing.expectEqual(@as(i64, 0), global(app, second, "heard").asInt());

    // The release is nobody's to take, and a click nothing drew is left over.
    app.input.apply(keyed(.space, .release));
    app.input.apply(.{ .mouse_button = .{ .window = .none, .button = .left, .action = .press, .mods = .{}, .x = 10, .y = 10 } });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, first, "released").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, second, "heard").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, second, "unheard").asInt());

    // J, pressed, is jump now, and Space is not.
    app.input.apply(keyed(.j, .press));
    _ = try app.step();
    app.input.apply(keyed(.j, .release));
    app.input.apply(keyed(.space, .press));
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, first, "jumps").asInt());
    app.input.apply(keyed(.space, .release));
    app.input.apply(keyed(.j, .press));
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, first, "jumps").asInt());
    try testing.expect(app.input.actions.get("jump").?.bindings[0].eql(.keyOf(.j)));
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script hears a controller's buttons and its sticks as they move, and a key asked by name" {
    const platform = @import("fluxion_platform");
    // Read between frames, as `Window.pump` reads it at a frame's start.
    var slots: [@import("../input/input.zig").max_pads]platform.Gamepad = @splat(.{});
    slots[0].connected = true;
    const app = try scripted(.{});
    defer app.destroy();
    try app.input.actions.add(testing.allocator, .{ .name = "left", .bindings = &.{.padAxisOf(.left_x, .negative)} });
    const player = try app.addScript("player.flux",
        \\var pressed = 0;
        \\var moves = 0;
        \\var last = 0.0;
        \\var lefts = 0;
        \\var escapes = 0;
        \\struct Player {
        \\    fn input(self, event: InputEvent) {
        \\        if (event is PadButtonEvent and event.pressed and event.button == .a) pressed += 1;
        \\        if (event is PadAxisEvent and event.axis == .left_x and event.pad == 0) {
        \\            moves += 1;
        \\            last = event.value;
        \\        }
        \\        if (event.isAction("left")) lefts += 1;
        \\        if (event.isKeyPressed(Key.escape)) escapes += 1;
        \\        if (event.isKeyReleased(Key.escape)) escapes += 10;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(player)});
    _ = try app.step();

    slots[0].state.buttons[@backingInt(platform.GamepadButton.a)] = true;
    slots[0].state.axes[@backingInt(platform.GamepadAxis.left_x)] = -0.75;
    app.input.readPads(&slots);
    _ = try app.step();
    // Held still: no news.
    app.input.readPads(&slots);
    _ = try app.step();
    slots[0].state.axes[@backingInt(platform.GamepadAxis.left_x)] = 0.25;
    app.input.readPads(&slots);
    app.input.apply(keyed(.escape, .press));
    _ = try app.step();
    app.input.apply(keyed(.escape, .release));
    _ = try app.step();

    try testing.expectEqual(@as(i64, 1), global(app, player, "pressed").asInt());
    try testing.expectEqual(@as(i64, 2), global(app, player, "moves").asInt());
    try testing.expectApproxEqAbs(@as(f64, 0.25), global(app, player, "last").asFloat(), 1e-6);
    try testing.expectEqual(@as(i64, 1), global(app, player, "lefts").asInt());
    try testing.expectEqual(@as(i64, 11), global(app, player, "escapes").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script hears every finger, and asks the frame's fingers where they are" {
    const app = try scripted(.{});
    defer app.destroy();
    const hand = try app.addScript("hand.flux",
        \\var touched = 0;
        \\var lifted = 0;
        \\var moved = 0;
        \\var most = 0;
        \\var second_x = 0;
        \\struct Hand {
        \\    fn input(self, event: InputEvent) {
        \\        if (event is TouchEvent) {
        \\            if (event.pressed) {
        \\                touched += 1;
        \\            } else {
        \\                lifted += 1;
        \\            }
        \\            if (app.fingersDown() > most) most = app.fingersDown();
        \\            if (app.touchCount() > 1) second_x = int(app.touchAt(1).?.position.x);
        \\        }
        \\        if (event is TouchMotionEvent) moved += int(event.relative.x);
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(hand)});
    _ = try app.step();

    app.input.apply(fingered(1, .down, 10, 20));
    app.input.apply(fingered(2, .down, 300, 40));
    _ = try app.step();
    app.input.apply(fingered(2, .move, 310, 40));
    app.input.apply(fingered(2, .move, 315, 40));
    _ = try app.step();
    app.input.apply(fingered(1, .up, 10, 20));
    app.input.apply(fingered(2, .up, 315, 40));
    _ = try app.step();

    try testing.expectEqual(@as(i64, 2), global(app, hand, "touched").asInt());
    try testing.expectEqual(@as(i64, 2), global(app, hand, "lifted").asInt());
    try testing.expectEqual(@as(i64, 15), global(app, hand, "moved").asInt());
    try testing.expectEqual(@as(i64, 2), global(app, hand, "most").asInt());
    try testing.expectEqual(@as(i64, 315), global(app, hand, "second_x").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script hears a tap, a double tap, a swipe and a pinch, and asks what two fingers did" {
    const app = try scripted(.{});
    defer app.destroy();
    const hand = try app.addScript("gestures.flux",
        \\var taps = 0;
        \\var doubled = false;
        \\var swiped = "";
        \\var zoom = 1.0;
        \\var spread = 1.0;
        \\struct Gestures {
        \\    fn input(self, event: InputEvent) {
        \\        if (event is TapEvent) {
        \\            taps += 1;
        \\            if (event.count == 2) doubled = true;
        \\        }
        \\        if (event is SwipeEvent and event.direction == .left) swiped = "left";
        \\        if (event is PinchEvent) zoom = zoom * event.factor;
        \\    }
        \\    fn update(self, dt: float) {
        \\        const two = app.twoFingers();
        \\        if (two.active) spread = two.scale;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(hand)});
    _ = try app.step();

    const frames = [_][]const @import("fluxion_platform").Event{
        &.{fingered(1, .down, 100, 100)},
        &.{fingered(1, .up, 100, 100)},
        &.{fingered(2, .down, 102, 100)},
        &.{fingered(2, .up, 102, 100)},
        &.{fingered(3, .down, 600, 100)},
        &.{fingered(3, .move, 400, 100)},
        &.{fingered(3, .move, 200, 100)},
        &.{fingered(3, .up, 100, 100)},
        &.{ fingered(4, .down, 100, 300), fingered(5, .down, 200, 300) },
        &.{ fingered(4, .move, 50, 300), fingered(5, .move, 250, 300) },
    };
    for (frames) |happened| {
        for (happened) |event| app.input.apply(event);
        _ = try app.step();
    }

    try testing.expectEqual(@as(i64, 2), global(app, hand, "taps").asInt());
    try testing.expect(global(app, hand, "doubled").asBool());
    try testing.expectEqualStrings("left", globalText(app, hand, "swiped"));
    try testing.expectApproxEqAbs(@as(f64, 2), global(app, hand, "zoom").asFloat(), 0.0001);
    try testing.expectApproxEqAbs(@as(f64, 2), global(app, hand, "spread").asFloat(), 0.0001);
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

fn fingered(finger: u32, phase: @import("fluxion_platform").event.TouchPhase, x: f64, y: f64) @import("fluxion_platform").Event {
    return .{ .touch = .{ .window = .none, .finger = finger, .phase = phase, .x = x, .y = y } };
}

test "a data file is its struct, made anew from Flux with the file's values" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "line.flux", .data =
        \\enum Mood { calm, angry }
        \\struct Line {
        \\    @export var speaker: string = "";
        \\    @export var text: string = "";
        \\    @export var mood: Mood = .calm;
        \\    @export var times: int = 1;
        \\    fn angry(self) bool { return self.mood == Mood.angry; }
        \\}
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "intro.data", .data =
        \\{ "fluxion_data": 1, "script": "res://line.flux", "struct": "Line",
        \\  "values": { "speaker": "Guard", "text": "Halt!", "mood": "angry", "gone": 3 } }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "broken.data", .data =
        \\{ "fluxion_data": 1, "script": "res://line.flux", "struct": "Nope" }
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    const reader = try app.addScript("reader.flux",
        \\var said = "";
        \\var angry = false;
        \\var times = 0;
        \\var apart = false;
        \\var refused: any = null;
        \\struct Reader {
        \\    fn ready(self) {
        \\        const line = app.readData("res://intro.data") catch return;
        \\        said = line.speaker + ": " + line.text;
        \\        angry = line.angry();
        \\        times = line.times;
        \\        line.text = "changed";
        \\        const again = app.readData("res://intro.data") catch return;
        \\        apart = again.text == "Halt!";
        \\        refused = app.readData("res://broken.data") catch |e| e.name;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(reader)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("Guard: Halt!", globalText(app, reader, "said"));
    try testing.expect(global(app, reader, "angry").asBool());
    // Not given, a field keeps its default; each read is a struct of its own.
    try testing.expectEqual(@as(i64, 1), global(app, reader, "times").asInt());
    try testing.expect(global(app, reader, "apart").asBool());
    try testing.expectEqualStrings("NoSuchStruct", globalText(app, reader, "refused"));
    try testing.expectEqualStrings("res://intro.data", app.dataSource(app.findData("res://intro.data").?).?);
}

test "a script gives the pointer a picture and a default shape" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    var name: [160]u8 = undefined;
    const pixels = @as([(8 * 8) * 4]u8, @bitCast(@as([8 * 8][4]u8, @splat(.{ 0, 0, 255, 255 }))));
    try @import("fluxion_image").png.writeFile(testing.allocator, testing.io, try std.mem.print(&name, "{s}/hand.png", .{root}), .{ .width = 8, .height = 8, .pixels = &pixels, .row_pitch = 32 }, .{});
    const app = try scriptedAt(root);
    defer app.destroy();
    const file = try app.addScript("pointer.flux",
        \\var crosshair = false;
        \\struct Pointer {
        \\    fn ready(self) {
        \\        app.setDefaultCursorShape(.crosshair);
        \\        crosshair = app.defaultCursorShape() == .crosshair;
        \\        app.setCustomCursor("res://hand.png", .pointing_hand, vec2(2, 1)) catch return;
        \\        app.setCustomCursor("res://hand.png") catch return;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(global(app, file, "crosshair").asBool());
    const hand = app.cursors.custom[@backingInt(App.CursorShape.pointing_hand)].?;
    try testing.expectEqual(@as(u32, 2), hand.hot_x);
    try testing.expect(app.cursors.custom[@backingInt(App.CursorShape.arrow)] != null);
}

test "a script keeps its saves in the player's files: added to, copied, told of, sealed, and as settings and data" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "save.flux", .data =
        \\struct Save {
        \\    @export var name: string = "";
        \\    @export var gold: int = 0;
        \\    @export var at: vec2 = vec2(0, 0);
        \\    @export var tint: color = color(1, 1, 1);
        \\    var scratch: int = 7;
        \\}
    });
    const app = try scriptedAt(root);
    defer app.destroy();
    app.project.user_root = try std.Io.Dir.path.join(testing.allocator, &.{ root, "saves" });
    app.secret_cost = .cheapest;
    const file = try app.addScript("keeper.flux",
        \\const saves = @import("res://save.flux");
        \\var log = "";
        \\var folder = false;
        \\var size = 0;
        \\var recent = false;
        \\var hash = "";
        \\var paths = "";
        \\var names = "";
        \\var copied = "";
        \\var taken: any = null;
        \\var secret = "";
        \\var wrong = "";
        \\var packed = "";
        \\var volume = 0.0;
        \\var window = vec2(0, 0);
        \\var shade = "";
        \\var fresh = 0.0;
        \\var sections = 0;
        \\var kept = "";
        \\var refused = "";
        \\var local = "";
        \\struct Keeper {
        \\    fn ready(self) {
        \\        files.appendText("user://logs/run.txt", "one\n") catch return;
        \\        files.appendText("user://logs/run.txt", "two\n") catch return;
        \\        log = files.readText("user://logs/run.txt") catch "";
        \\        folder = files.isDir("user://logs") and !files.isDir("user://logs/run.txt");
        \\        size = files.size("user://logs/run.txt") catch -1;
        \\        const written = files.modifiedTime("user://logs/run.txt") catch return;
        \\        recent = written.year >= 2026;
        \\        hash = files.sha256("user://logs/run.txt") catch "";
        \\
        \\        const slot = files.join("user://saves", files.validName("Anna: the <best>") + ".json");
        \\        paths = slot + "|" + files.dirName(slot) + "|" + files.fileName(slot) + "|" + files.stem(slot) + "|" + files.extension(slot);
        \\        names = str(files.isValidName("one.json")) + str(files.isValidName("con.txt")) + str(files.isValidName("a/b")) + files.validName("nul");
        \\
        \\        files.writeText(slot, "{}") catch return;
        \\        files.copy(slot, "user://backup/slot.json") catch return;
        \\        copied = files.copy(slot, "user://backup/slot.json") catch |e| e.name;
        \\        files.copy(slot, "user://backup/slot.json", true) catch return;
        \\        files.move("user://backup/slot.json", "user://backup/old.json") catch return;
        \\        taken = files.list("user://backup") catch [];
        \\
        \\        files.writeSecret("user://progress.sav", "gold 9", "pass") catch return;
        \\        secret = files.readSecret("user://progress.sav", "pass") catch "";
        \\        wrong = files.readSecret("user://progress.sav", "other") catch |e| e.name;
        \\        files.writeCompressed("user://big.gz", "abc") catch return;
        \\        packed = files.readCompressed("user://big.gz") catch "";
        \\
        \\        const settings = files.config("user://settings.cfg") catch return;
        \\        fresh = settings.get("audio", "music", 0.8);
        \\        settings.set("audio", "music", 0.25);
        \\        settings.set("display", "window", vec2(1280, 720));
        \\        settings.set("display", "tint", color(1, 0, 0));
        \\        settings.save() catch return;
        \\        const again = files.config("user://settings.cfg") catch return;
        \\        volume = again.get("audio", "music", 1.0);
        \\        window = again.get("display", "window", vec2(0, 0));
        \\        const tint = again.get("display", "tint", color(0, 0, 0));
        \\        shade = str(tint.r) + " " + str(tint.g);
        \\        sections = again.sections().len;
        \\
        \\        var save = saves.Save{};
        \\        save.name = "Anna";
        \\        save.gold = 120;
        \\        save.at = vec2(3, 4);
        \\        save.scratch = 99;
        \\        files.writeData(save, "user://slot.data") catch |e| { kept = "write " + e.name; return; };
        \\        const back = files.readData("user://slot.data") catch |e| { kept = "read " + e.name; return; };
        \\        kept = back.name + " " + str(back.gold) + " " + str(back.at.x) + " " + str(back.scratch);
        \\        save.gold = 5;
        \\        files.writeData(save, "user://slot.data") catch return;
        \\        const later = app.readData("user://slot.data") catch return;
        \\        kept = kept + " " + str(later.gold);
        \\
        \\        refused = files.writeData(save, "res://slot.data") catch |e| e.name;
        \\        local = files.localPath(files.globalPath("user://slot.data"));
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();

    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("one\ntwo\n", globalText(app, file, "log"));
    try testing.expect(global(app, file, "folder").asBool());
    try testing.expectEqual(@as(i64, 8), global(app, file, "size").asInt());
    try testing.expect(global(app, file, "recent").asBool());
    try testing.expectEqualStrings("c3f9c8c283a2b1f2f1896f27a01cbe3cddc0c9d93f752e4639035a0f5b36f6e8", globalText(app, file, "hash"));
    try testing.expectEqualStrings("user://saves/Anna_ the _best_.json|user://saves|Anna_ the _best_.json|Anna_ the _best_|json", globalText(app, file, "paths"));
    try testing.expectEqualStrings("truefalsefalse_nul", globalText(app, file, "names"));
    try testing.expectEqualStrings("PathAlreadyExists", globalText(app, file, "copied"));
    try testing.expectEqualStrings("gold 9", globalText(app, file, "secret"));
    try testing.expectEqualStrings("CannotOpen", globalText(app, file, "wrong"));
    try testing.expectEqualStrings("abc", globalText(app, file, "packed"));
    try testing.expectEqual(@as(f64, 0.8), global(app, file, "fresh").asFloat());
    try testing.expectEqual(@as(f64, 0.25), global(app, file, "volume").asFloat());
    try testing.expectEqual(@as(f32, 1280), global(app, file, "window").asVec2()[0]);
    try testing.expectEqualStrings("1.0 0.0", globalText(app, file, "shade"));
    try testing.expectEqual(@as(i64, 2), global(app, file, "sections").asInt());
    try testing.expectEqualStrings("Anna 120 3.0 7 5", globalText(app, file, "kept"));
    try testing.expectEqualStrings("NotAllowed", globalText(app, file, "refused"));
    try testing.expectEqualStrings("user://slot.data", globalText(app, file, "local"));

    const taken = global(app, file, "taken").as(flux.object.List).items.items;
    try testing.expectEqual(@as(usize, 1), taken.len);
    try testing.expectEqualStrings("old.json", taken[0].as(flux.object.String).bytes());

    // The data file names its script and the struct by the file's name.
    const data = try app.readText(testing.allocator, "user://slot.data");
    defer testing.allocator.free(data);
    try testing.expect(std.mem.find(u8, data, "\"script\": \"res://save.flux\"") != null);
    try testing.expect(std.mem.find(u8, data, "scratch") == null);
}

test "a script makes, changes and saves a picture, and draws it as a texture" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    const app = try scriptedAt(root);
    defer app.destroy();
    app.project.user_root = try std.Io.Dir.path.join(testing.allocator, &.{ root, "saves" });
    const file = try app.addScript("painter.flux",
        \\var white = 0.0;
        \\var part = 0;
        \\var grown = 0;
        \\var saved = false;
        \\var refused = "";
        \\var named = "";
        \\var drawn = "";
        \\struct Painter {
        \\    fn ready(self) {
        \\        const picture = images.new(4, 3, color(0, 0, 0, 1));
        \\        picture.setPixel(1, 2, color(1, 1, 1));
        \\        white = picture.getPixel(1, 2).r;
        \\        const corner = picture.region(0, 1, 2, 5);
        \\        part = corner.width() * 10 + corner.height();
        \\        picture.blend(corner, 2, 0);
        \\        picture.resize(8, 6, false);
        \\        grown = picture.width();
        \\        picture.savePng("user://picture.png") catch return;
        \\        const again = images.read("user://picture.png") catch return;
        \\        saved = again.width() == 8 and again.getPixel(3, 5).g == 1.0;
        \\        refused = picture.savePng("res://picture.png") catch |e| e.name;
        \\        const made = images.toTexture(picture) catch return;
        \\        named = f"{made.resource_path} {made.width()}x{made.height()}";
        \\        const sprite = self.entity.add(Sprite);
        \\        sprite.texture = made;
        \\        drawn = sprite.texture.?.resource_path;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();

    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(f64, 1), global(app, file, "white").asFloat());
    try testing.expectEqual(@as(i64, 22), global(app, file, "part").asInt());
    try testing.expectEqual(@as(i64, 8), global(app, file, "grown").asInt());
    try testing.expect(global(app, file, "saved").asBool());
    try testing.expectEqualStrings("NotAllowed", globalText(app, file, "refused"));
    try testing.expectEqualStrings("image://1 8x6", globalText(app, file, "named"));
    try testing.expectEqualStrings("image://1", globalText(app, file, "drawn"));

    // A pixel outside the picture is a mistake: it stops the script.
    const outside = try app.addScript("outside.flux",
        \\struct Outside {
        \\    fn ready(self) {
        \\        images.new(1, 1).setPixel(9, 9, color(1, 1, 1));
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(outside)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.scripts.?.failures);
}

test "a script asks the player for a file of theirs, hears the files let go over the window, and reads them" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.createDirPath(testing.io, "elsewhere");
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "elsewhere/note.txt", .data = "hello" });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "elsewhere/other.txt", .data = "dropped" });
    // The player's files are outside the project.
    const project = try std.Io.Dir.path.join(testing.allocator, &.{ root, "game" });
    defer testing.allocator.free(project);
    try tmp.dir.createDirPath(testing.io, "game");
    const note = try std.Io.Dir.cwd().realPathFileAlloc(testing.io, try std.mem.print(&buffer, ".zig-cache/tmp/{s}/elsewhere/note.txt", .{tmp.sub_path}), testing.allocator);
    defer testing.allocator.free(note);
    var other_buffer: [128]u8 = undefined;
    const other = try std.Io.Dir.cwd().realPathFileAlloc(testing.io, try std.mem.print(&other_buffer, ".zig-cache/tmp/{s}/elsewhere/other.txt", .{tmp.sub_path}), testing.allocator);
    defer testing.allocator.free(other);
    // Spelt with forward slashes, so the script can write it in a string.
    std.mem.replaceScalar(u8, note, '\\', '/');
    std.mem.replaceScalar(u8, other, '\\', '/');

    const app = try scriptedAt(project);
    defer app.destroy();
    const source = try testing.allocator.print(\\var before = "";
        \\var chosen = 0;
        \\var text = "";
        \\var heard = "";
        \\struct Picker {{
        \\    fn ready(self) {{
        \\        before = files.readText("{s}") catch |e| e.name;
        \\        files.dropped().connect(fn(paths: any) {{ heard = files.readText(paths[0]) catch |e| e.name; }});
        \\        const asked = files.choose("A note", ["txt", ".md"]) catch return;
        \\        const paths = await asked;
        \\        chosen = paths.len;
        \\        text = files.readText(paths[0]) catch |e| e.name;
        \\    }}
        \\}}
    , .{note});
    defer testing.allocator.free(source);
    const file = try app.addScript("picker.flux", source);
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("NotAllowed", globalText(app, file, "before"));
    try testing.expectEqual(@as(usize, 1), app.scripts.?.dialogs.items.len);

    // Answered, the script goes on, and reads what was chosen.
    app.input.answerDialog(.{ .id = app.scripts.?.dialogs.items[0].id, .paths = &.{note} });
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, file, "chosen").asInt());
    try testing.expectEqualStrings("hello", globalText(app, file, "text"));
    try testing.expectEqual(@as(usize, 0), app.scripts.?.dialogs.items.len);

    // A file let go over the window is heard, and read.
    app.input.dropFiles(.{ .paths = &.{other}, .x = 0, .y = 0 });
    _ = try app.step();
    try testing.expectEqualStrings("dropped", globalText(app, file, "heard"));
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script moves a property with a tween" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("mover.flux",
        \\struct Mover {
        \\    fn ready(self) {
        \\        const t = self.entity.tween();
        \\        t.tweenProperty(self.entity, "Transform2D.x", 10.0, 0.5);
        \\        t.tweenProperty(self.entity, "Transform2D.x,y", vec2(20, 30), 0.5);
        \\    }
        \\}
    );
    const mover = try app.world.spawnWith(.{ Transform2D.at(0, 0), Script.of(file) });
    for (0..8) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(f32, 20), app.world.get(mover, Transform2D).?.x);
    try testing.expectEqual(@as(f32, 30), app.world.get(mover, Transform2D).?.y);
}

test "a script moves and turns a 3D transform: fields, degrees, quats, the world's place, and tweens" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("drone.flux",
        \\const math = @import("math");
        \\var degrees = vec3(0, 0, 0);
        \\var ahead = vec3(0, 0, 0);
        \\var placed = vec3(0, 0, 0);
        \\var turn = 0.0;
        \\struct Drone {
        \\    fn ready(self) {
        \\        const t = self.entity.get(Transform3D);
        \\        t.position = vec3(1, 2, 3);
        \\        t.position.x += 1;
        \\        t.rotation_degrees = vec3(0, 90, 0);
        \\        degrees = t.rotation_degrees;
        \\        ahead = t.forward();
        \\        t.rotation = t.rotation * quat(vec3(0, 1, 0), math.pi / 2);
        \\        turn = t.rotation.angle();
        \\        const child = self.entity.spawnChild();
        \\        child.add(Transform3D).position = vec3(0, 0, -1);
        \\        placed = child.globalPosition3D() orelse vec3(0, 0, 0);
        \\        self.entity.lookAt3D(vec3(2, 2, -10));
        \\        const tw = self.entity.tween();
        \\        tw.tweenProperty(self.entity, "Transform3D.scale", vec3(2, 2, 2), 0.5);
        \\        tw.tweenProperty(self.entity, "Transform3D.rotation", quat(), 0.5);
        \\    }
        \\}
    );
    const drone = try app.world.spawnWith(.{ components.Transform3D{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);

    const near = std.testing.expectApproxEqAbs;
    const degrees = global(app, file, "degrees").asVec3();
    try near(@as(f32, 90), degrees[1], 1e-3);
    // Yawed a quarter turn left, it faces -x.
    try near(@as(f32, -1), global(app, file, "ahead").asVec3()[0], 1e-5);
    try near(@as(f32, std.math.pi), @as(f32, @floatCast(global(app, file, "turn").asFloat())), 1e-4);
    // Turned half round, the child's -z offset is +z of the drone.
    const placed = global(app, file, "placed").asVec3();
    try near(@as(f32, 2), placed[0], 1e-5);
    try near(@as(f32, 4), placed[2], 1e-5);
    // Then it looked down -z, and the tweens grew it and turned it back.
    for (0..8) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const held = app.world.get(drone, components.Transform3D).?;
    try near(@as(f32, 2), held.scale.y, 1e-5);
    try near(@as(f32, 1), @abs(held.rotation.w), 1e-4);
}

test "a script draws when its entity is first drawn and when it asks again, points and all" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("gauge.flux",
        \\var drawn = 0;
        \\var full = 0.25;
        \\struct Gauge {
        \\    fn draw(self) {
        \\        drawn += 1;
        \\        self.entity.drawRect(vec2(0, 0), vec2(100, 8), color("gray"));
        \\        self.entity.drawRect(vec2(0, 0), vec2(100 * full, 8), color("red"));
        \\        self.entity.drawPolygon([vec2(0, 10), vec2(10, 10), vec2(5, 16)], color("white"));
        \\        self.entity.drawArc(vec2(0, 0), 20, 0.0, math.pi, color("white"), 2);
        \\        self.entity.drawText("HP", vec2(0, -20));
        \\    }
        \\    fn update(self, delta: float) {
        \\        // Filled up once it has been drawn half empty.
        \\        if (drawn == 1 and full < 1.0) {
        \\            full = 1.0;
        \\            self.entity.queueRedraw();
        \\        }
        \\    }
        \\}
        \\const math = @import("math");
    );
    const gauge = try app.world.spawnWith(.{ Transform2D.at(0, 0), Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    // Drawn once as it began, and again when it asked - on an emptied
    // picture, so the second has five shapes, not ten.
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqual(@as(i64, 2), global(app, file, "drawn").asInt());
    const picture = app.drawings.get(gauge).?;
    try testing.expectEqual(@as(usize, 5), picture.shapes.items.len);
    try testing.expectEqual(@as(f32, 100), picture.shapes.items[1].rect.size.x);
    try testing.expectEqual(@as(usize, 3), picture.corners.items.len);
    try testing.expect(app.world.has(gauge, @import("../render/drawing.zig").Drawing2D));
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script's tween moves by a value, starts from one, waits, counts along and calls back" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("mover.flux",
        \\var counted = -1.0;
        \\var called = 0;
        \\struct Mover {
        \\    fn ready(self) {
        \\        const t = self.entity.tween();
        \\        t.tweenProperty(self.entity, "Transform2D.x", 40.0, 0.5);
        \\        t.tweenRelative();
        \\        t.tweenProperty(self.entity, "Transform2D.y", 100.0, 0.5);
        \\        t.tweenFrom(60.0);
        \\        t.tweenDelay(0.25);
        \\        t.tweenMethod(self.count, 0.0, 10.0, 0.5);
        \\        t.tweenCallback(self.done);
        \\    }
        \\    fn count(self, value: float) {
        \\        counted = value;
        \\    }
        \\    fn done(self) {
        \\        called += 1;
        \\    }
        \\}
    );
    const mover = try app.world.spawnWith(.{ Transform2D.at(10, 0), Script.of(file) });
    // A quarter of a second a frame: the first step's half.
    _ = try app.step();
    try testing.expectEqual(@as(f32, 30), app.world.get(mover, Transform2D).?.x);
    // Forty on from where it was, then the wait before the second.
    for (0..2) |_| _ = try app.step();
    try testing.expectEqual(@as(f32, 50), app.world.get(mover, Transform2D).?.x);
    try testing.expectEqual(@as(f32, 60), app.world.get(mover, Transform2D).?.y);
    for (0..2) |_| _ = try app.step();
    try testing.expectEqual(@as(f32, 100), app.world.get(mover, Transform2D).?.y);
    // Counted along, then called back once.
    _ = try app.step();
    try testing.expectEqual(@as(f64, 5), global(app, file, "counted").asFloat());
    for (0..3) |_| _ = try app.step();
    try testing.expectEqual(@as(f64, 10), global(app, file, "counted").asFloat());
    try testing.expectEqual(@as(i64, 1), global(app, file, "called").asInt());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script asks the tree, a group, how things show, the time, the keys, the mouse and the system" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("asker.flux",
        \\var kids = 0;
        \\var place = 0;
        \\var enemies = 0;
        \\var shown = true;
        \\var moved = vec2(0, 0);
        \\var grown = vec2(0, 0);
        \\var scale = 0.0;
        \\var known_os = false;
        \\var pads = -1;
        \\var inside = false;
        \\var held = 0;
        \\struct Asker {
        \\    fn ready(self) {
        \\        const a = self.entity.spawnChild();
        \\        const b = self.entity.spawnChild();
        \\        kids = self.entity.children().len;
        \\        b.setSiblingIndex(0);
        \\        place = a.siblingIndex() orelse 9;
        \\        a.addToGroup("enemies");
        \\        b.addToGroup("enemies");
        \\        b.despawn();
        \\        enemies = app.groupMembers("enemies").len;
        \\        self.entity.setVisible(false);
        \\        shown = a.isVisibleInTree();
        \\        const t = self.entity.get(Transform2D);
        \\        t.position += vec2(3, 4);
        \\        t.scale = vec2(2, 2);
        \\        moved = t.position;
        \\        grown = vec2(t.scale_x, t.scale_y);
        \\        app.setTimeScale(0.5);
        \\        scale = app.timeScale();
        \\        known_os = app.osName() != .other;
        \\        const slots: [int] = app.connectedPads();
        \\        pads = slots.len;
        \\    }
        \\    fn update(self, delta: float) {
        \\        if (app.mouseButtonDown(.left) and !app.keyJustReleased(.space)) held += 1;
        \\        if (app.padButtonDown(.a) or app.padAxis(.left_x) != 0.0 or app.padConnected()) held += 100;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{ Transform2D.at(0, 0), Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(i64, 2), global(app, file, "kids").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "place").asInt());
    try testing.expectEqual(@as(i64, 1), global(app, file, "enemies").asInt());
    try testing.expect(!global(app, file, "shown").asBool());
    try testing.expectEqual([2]f32{ 3, 4 }, global(app, file, "moved").asVec2());
    try testing.expectEqual([2]f32{ 2, 2 }, global(app, file, "grown").asVec2());
    try testing.expectEqual(@as(f64, 0.5), global(app, file, "scale").asFloat());
    try testing.expectEqual(@as(f32, 0.5), app.time.scale);
    try testing.expect(global(app, file, "known_os").asBool());
    try testing.expectEqual(@as(i64, 0), global(app, file, "pads").asInt());

    // A press between frames is this frame's edge until the next begins.
    app.input.apply(keyed(.space, .press));
    app.input.apply(.{ .mouse_button = .{ .window = .none, .button = .left, .action = .press, .mods = .{}, .x = 10, .y = 10 } });
    try testing.expect(app.keyJustPressed(.space) and app.mouseButtonJustPressed(.left));
    _ = try app.step();
    try testing.expectEqual(@as(i64, 1), global(app, file, "held").asInt());
    try testing.expectEqual(@as(u64, 2), app.frameCount());
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
}

test "a script asks after the window and the clipboard, and changes them: with no window, the clipboard is the program's own" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("desk.flux",
        \\var mode = "";
        \\var wide = 0;
        \\var screens = -1;
        \\var pointer = "";
        \\var had = true;
        \\var has = false;
        \\var pasted = "";
        \\struct Desk {
        \\    fn ready(self) {
        \\        had = app.hasClipboardText();
        \\        app.setWindowTitle("Notes - 3 notes") catch {};
        \\        app.setWindowMode(.maximized) catch {};
        \\        app.setCursor(.confined) catch {};
        \\        app.setWindowSize(640, 360) catch {};
        \\        mode = app.windowMode().name();
        \\        wide = app.windowSize().x;
        \\        screens = app.screenCount();
        \\        pointer = app.cursor().name();
        \\        app.setClipboardText("a note, copied") catch {};
        \\        has = app.hasClipboardText();
        \\        pasted = app.clipboardText() catch "";
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    // No window: its mode, screens and pointer are what one would start as,
    // and a size asked for is what the app draws into at once.
    try testing.expectEqualStrings("windowed", globalText(app, file, "mode"));
    try testing.expectEqual(@as(i64, 640), global(app, file, "wide").asInt());
    try testing.expectEqual(@as(i64, 0), global(app, file, "screens").asInt());
    try testing.expectEqualStrings("normal", globalText(app, file, "pointer"));
    try testing.expect(!global(app, file, "had").asBool());
    try testing.expect(global(app, file, "has").asBool());
    try testing.expectEqualStrings("a note, copied", globalText(app, file, "pasted"));
}

test "a script names the keys of the digits as Zig does, .@\"1\"" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("digits.flux",
        \\var speed = 1.0;
        \\struct Digits {
        \\    fn update(self, dt: float) {
        \\        if (app.keyDown(.@"1")) speed = 0.25;
        \\        if (app.keyDown(.@"3")) speed = 2.0;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{Script.of(file)});
    _ = try app.step();
    app.input.apply(keyed(.@"3", .press));
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(f64, 2.0), global(app, file, "speed").asFloat());
}

test "a script casts a ray, reads a RayCast2D, kicks a body and asks an area what is in it" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("eye.flux",
        \\var looked = false;
        \\var passed_the_area = false;
        \\var seen = false;
        \\var speed = 0.0;
        \\var inside = -1;
        \\var asked = false;
        \\struct Eye {
        \\    fn ready(self) {
        \\        app.find("ball").?.applyImpulse(vec2(50000, 0));
        \\    }
        \\    fn update(self, delta: float) {
        \\        // The physics has seen the world once its first step is done.
        \\        if (!asked) {
        \\            asked = true;
        \\            const hit = app.castRay(vec2(0, 0), vec2(300, 0));
        \\            looked = hit != null and hit.?.collider == app.find("wall");
        \\            const through = app.castRay(vec2(0, 0), vec2(300, 0), 0xFFFFFFFF, true);
        \\            passed_the_area = through != null and through.?.collider == app.find("zone");
        \\        }
        \\        const ray = self.entity.get(RayCast2D);
        \\        seen = ray.colliding and ray.collider == app.find("wall") and ray.point.x < 101.0;
        \\        speed = app.find("ball").?.get(RigidBody2D).linear_velocity.x;
        \\        inside = app.overlappingBodies(app.find("zone").?).len;
        \\    }
        \\}
    );
    const wall = try app.world.spawnWith(.{ Transform2D.at(105, 0), Collider2D.rectangle(5, 50) });
    try app.setName(wall, "wall");
    const zone = try app.world.spawnWith(.{ Transform2D.at(50, 0), Collider2D.rectangle(5, 5), components.Area2D{} });
    try app.setName(zone, "zone");
    const ball = try app.world.spawnWith(.{ Transform2D.at(0, 300), components.RigidBody2D{ .gravity_scale = 0 }, Collider2D.rectangle(5, 5) });
    try app.setName(ball, "ball");
    _ = try app.world.spawnWith(.{ Transform2D.at(0, 0), components.RayCast2D{ .target = .init(300, 0) }, Script.of(file) });
    for (0..3) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    // The first thing on the line is the wall; the area in front of it only
    // for a ray that asks for areas.
    try testing.expect(global(app, file, "looked").asBool());
    try testing.expect(global(app, file, "passed_the_area").asBool());
    try testing.expect(global(app, file, "seen").asBool());
    // Kicked from `ready`, before the physics had seen it.
    try testing.expect(global(app, file, "speed").asFloat() > 100);
    try testing.expect(app.world.get(ball, Transform2D).?.x > 100);
    try testing.expectEqual(@as(i64, 0), global(app, file, "inside").asInt());
}

test "every call a script can make takes arguments and gives back a result a script can pass" {
    const app = try scripted(.{});
    defer app.destroy();
    const Check = struct {
        /// A script passes each argument, and takes each result, in 64
        /// bytes; a pointer or a slice is its own.
        fn fits(t: *const reflect.Type) bool {
            return t.kind == .pointer or t.kind == .slice or t.size <= 64;
        }

        fn methods(t: *const reflect.Type) !void {
            for (t.methods.slice()) |m| {
                const f = m.type.info.function;
                var ok = fits(f.return_type);
                for (f.params.slice()) |p| ok = ok and fits(p.type);
                if (!ok) {
                    std.debug.print("{s}.{s} takes or gives back more than a script can pass\n", .{ t.name.slice(), m.name.slice() });
                    return error.TooLargeForAScript;
                }
            }
        }
    };
    inline for (.{ App, script.FileAccess, script.TimeAccess, script.ImagesAccess, script.ImageRef, script.ConfigRef, script.FramesRef, script.ClockRef, script.EntityRef }) |T| {
        try Check.methods(reflect.typeOf(T));
    }
    for (app.scene_components.entries.items) |entry| try Check.methods(entry.type);
}

test "every call a script can make names what it takes" {
    const app = try scripted(.{});
    defer app.destroy();
    const gpa = testing.allocator;
    const Walk = struct {
        seen: std.ArrayList(*const reflect.Type) = .empty,

        /// A type a script reaches, through what it is wrapped in: a
        /// pointer, an optional, an error union. `App` and the handles are
        /// opaque to reflection, and have methods all the same.
        fn reach(self: *@This(), t: *const reflect.Type) !void {
            switch (t.kind) {
                .pointer => return self.reach(t.info.pointer.child),
                .optional => return self.reach(t.info.optional.child),
                .error_union => return self.reach(t.info.error_union.payload),
                else => {},
            }
            if (t.methods.slice().len == 0) return;
            for (self.seen.items) |held| if (held.same(t)) return;
            try self.seen.append(testing.allocator, t);
        }
    };
    var walk: Walk = .{};
    defer walk.seen.deinit(gpa);
    inline for (.{ App, script.FileAccess, script.TimeAccess, script.ImagesAccess, script.ImageRef, script.ConfigRef, script.FramesRef, script.ClockRef, script.EntityRef, @import("../input/input_event.zig").InputEvent }) |T| {
        try walk.reach(reflect.typeOf(T));
    }
    for (app.scene_components.entries.items) |entry| try walk.reach(entry.type);

    var unnamed: std.ArrayList(u8) = .empty;
    defer unnamed.deinit(gpa);
    var i: usize = 0;
    while (i < walk.seen.items.len) : (i += 1) {
        const t = walk.seen.items[i];
        if (t.kind == .@"struct" or t.kind == .@"union") for (t.fields()) |f| try walk.reach(f.type);
        for (t.methods.slice()) |m| {
            const f = m.type.info.function;
            const all = if (m.takesSelf(t)) f.params.slice()[1..] else f.params.slice();
            try walk.reach(f.return_type);
            var visible: usize = 0;
            for (all) |p| {
                try walk.reach(p.type);
                if (!p.type.is(*flux.Vm)) visible += 1;
            }
            if (visible == 0) continue;
            // Every parameter a script gives has a name of its own: `arg1`
            // says nothing of what goes there.
            const named = if (m.paramNames()) |names| named: {
                if (names.len != all.len and names.len != visible) break :named false;
                for (names) |name| if (name.len == 0) break :named false;
                break :named true;
            } else false;
            if (!named) try unnamed.print(gpa, "{s}.{s}\n", .{ t.name.slice(), m.name.slice() });
        }
    }
    // The walk reached what a script starts from, not only the components.
    for ([_][]const u8{ "App", "Entity", "Files", "Time" }) |name| {
        for (walk.seen.items) |t| {
            if (std.mem.eql(u8, t.name.slice(), name)) break;
        } else {
            std.debug.print("the walk never reached {s}\n", .{name});
            return error.NotReached;
        }
    }
    if (unnamed.items.len > 0) {
        std.debug.print("these do not name what they take:\n{s}", .{unnamed.items});
        return error.UnnamedParameters;
    }
}

test "the project says how strict the compiler is with an error nothing handles: a warning unless it asks for strict" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    const source =
        \\struct Reader {
        \\    fn ready(self) {
        \\        print(int("x") + 1);
        \\    }
        \\}
    ;
    {
        const a = try flux.service.Analysis.init(testing.allocator, "reader.flux", source, app.scriptSetup());
        defer a.deinit();
        try testing.expectEqual(@as(u32, 0), a.diagnostics.errors);
        try testing.expectEqual(@as(u32, 1), a.diagnostics.warnings);
    }
    app.project.settings = .{ .scripting = .{ .unhandled_errors = .strict } };
    defer app.project.settings = null;
    {
        const a = try flux.service.Analysis.init(testing.allocator, "reader.flux", source, app.scriptSetup());
        defer a.deinit();
        try testing.expectEqual(@as(u32, 1), a.diagnostics.errors);
    }
}

test "a script draws debug shapes in the 3D world and the 2D one, for a frame or as long as it says" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("marks.flux",
        \\struct Marks {
        \\    fn ready(self) {
        \\        app.debugLine3D(vec3(0, 0, 0), vec3(1, 0, 0));
        \\        app.debugArrow3D(vec3(0, 0, 0), vec3(0, 2, 0), color(1, 0, 0), 0.5);
        \\        app.debugSphere3D(vec3(0, 1, 0), 0.5, color("royalblue"));
        \\        app.debugBox3D(vec3(0, 0, 0), vec3(2, 1, 2));
        \\        app.debugPoint3D(vec3(3, 0, 0));
        \\        app.debugText3D(vec3(0, 2, 0), "here");
        \\        self.entity.debugAxes3D(2.0);
        \\        app.debugLine(vec2(0, 0), vec2(10, 10), color(0, 1, 0));
        \\        app.debugCircle(vec2(5, 5), 3.0);
        \\        app.debugRect(vec2(0, 0), vec2(4, 4));
        \\        app.debugArrow(vec2(0, 0), vec2(0, 8));
        \\        app.debugText(vec2(0, 0), "there");
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{ components.Transform3D{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expect(!app.debug_3d_frame.isEmpty());
    try testing.expect(!app.debug_frame.isEmpty());
    // The arrow lasts half a second; the rest, the frame.
    app.debug_3d_frame.advance(0.1);
    try testing.expect(!app.debug_3d_frame.isEmpty());
    app.debug_3d_frame.advance(0.5);
    try testing.expect(app.debug_3d_frame.isEmpty());
}

test "a script switches an entity and a component on and off through their enabled" {
    const app = try scripted(.{});
    defer app.destroy();
    const file = try app.addScript("switcher.flux",
        \\var counted_on = false;
        \\var was_active = true;
        \\
        \\struct Switcher {
        \\    fn update(self, dt: float) {
        \\        const lamp = app.find("Lamp").?;
        \\        counted_on = lamp.get(Counter).enabled;
        \\        lamp.get(Counter).enabled = false;
        \\        lamp.enabled = false;
        \\        was_active = lamp.isActive();
        \\    }
        \\}
    );
    const lamp = try app.world.spawnWith(.{Counter{ .value = 4 }});
    try app.setName(lamp, "Lamp");
    _ = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.step();
    try testing.expect(global(app, file, "counted_on").asBool());
    try testing.expect(!global(app, file, "was_active").asBool());
    try testing.expect(app.world.isDisabled(lamp, Counter));
    try testing.expectEqual(@as(i64, 4), app.world.getEvenDisabled(lamp, Counter).?.value);
    try testing.expect(!app.isEnabled(lamp));
}


test "a script puts a camera's picture on its mesh's material, an own copy of it, which shows it live" {
    const app = try scripted(.{});
    defer app.destroy();
    const Material3D = @import("../render/render3d_components.zig").Material3D;
    const camera = try app.world.spawnWith(.{ components.Transform2D{}, components.Camera2D{}, components.RenderView{ .width = 16, .height = 16 } });
    try app.setName(camera, "SecurityCamera");
    const shared = try app.addMaterial("res://screen.mat3d", .{ .roughness = 0.25 });
    const monitor = try app.world.spawnWith(.{Material3D{ .material = shared }});
    try app.setName(monitor, "Monitor");
    const other = try app.world.spawnWith(.{Material3D{ .material = shared }});
    const file = try app.addScript("monitor.flux",
        \\var rough = 0.0;
        \\struct Monitor {
        \\    fn ready(self) {
        \\        const screen = app.find("Monitor").?.get(Material3D);
        \\        rough = screen.roughness;
        \\        screen.emission_texture = app.viewTexture(app.find("SecurityCamera").?);
        \\        screen.emission = color(1, 1, 1, 1);
        \\        screen.emission_energy = 2.0;
        \\    }
        \\}
    );
    _ = try app.world.spawnWith(.{ Counter{}, Script.of(file) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectApproxEqAbs(@as(f64, 0.25), global(app, file, "rough").asFloat(), 1e-6);
    const own = app.world.get(monitor, Material3D).?.material;
    try testing.expect(!std.meta.eql(own, shared));
    const look = app.materials.get(own).?;
    try testing.expect(std.meta.eql(look.emission_texture, try app.viewTexture(camera)));
    try testing.expectEqual(@as(f32, 2), look.emission_energy);
    try testing.expectEqual(@as(f32, 0.25), look.roughness);
    // The other mesh drawn with the shared one is as it was.
    try testing.expect(std.meta.eql(app.world.get(other, Material3D).?.material, shared));
    try testing.expect(app.materials.get(shared).?.emission_texture.isNone());
}
