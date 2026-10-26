// SPDX-License-Identifier: BSD-3-Clause

//! Scripts drawn as graphs of nodes - fluxion-graph's `.fxgraph` - as a
//! language of the Flux VM's: each made Flux as it is read, and run as Flux
//! written by hand is. `App.useScripts` adds it to `languages`.
//!
//! What a graph cannot be made into - a pin given nothing, a run going round
//! in a ring - is said in the log at its node, and the file is kept as one
//! that does not compile is; what the Flux it is made into does not compile
//! is said as Flux's is.
//!
//! A program that watches its game's graphs run - an editor's Play - sets
//! `trail` before `App.useScripts`: each graph is then made with a call
//! before each node that runs, and what ran is kept there till it is taken.

const std = @import("std");
const Allocator = std.mem.Allocator;
const fluxion_graph = @import("fluxion_graph");

const languages = @import("languages.zig");

const log = std.log.scoped(.fluxion_engine);

pub const language: languages.Language = .{
    .id = "graph",
    .label = "Visual script",
    .extensions = &.{fluxion_graph.extension},
    .runtime = languages.flux.runtime,
    .translate = translate,
};

/// What ran of the graphs, while it is set: the program's, from before the
/// scripts are made until after they are gone.
pub var trail: ?*Trail = null;

/// The call a graph is made with before each node that runs, while `trail`
/// is set.
pub const trace_call = "__graph_ran";

pub const Trail = struct {
    gpa: Allocator,
    /// The graphs made, by the number their calls give: each one's path.
    files: std.ArrayList([]const u8) = .empty,
    /// The nodes that ran since what ran was last taken, each once.
    ran: std.AutoArrayHashMapUnmanaged(Ran, void) = .empty,

    pub const Ran = struct {
        /// Its graph's place in `files`.
        file: u32,
        /// Its function's place in the graph's.
        function: u32,
        node: u32,
    };

    pub fn init(gpa: Allocator) Trail {
        return .{ .gpa = gpa };
    }

    pub fn deinit(self: *Trail) void {
        for (self.files.items) |path| self.gpa.free(path);
        self.files.deinit(self.gpa);
        self.ran.deinit(self.gpa);
    }

    /// The number of the graph at `path`: the one it had, if it was made
    /// before.
    fn fileOf(self: *Trail, path: []const u8) Allocator.Error!u32 {
        for (self.files.items, 0..) |known, i| if (std.mem.eql(u8, known, path)) return @intCast(i);
        try self.files.append(self.gpa, try self.gpa.dupe(u8, path));
        return @intCast(self.files.items.len - 1);
    }
};

/// What a graph's trace call does: the node kept as one that ran.
pub fn ran(file: i64, function: i64, node: i64) void {
    const t = trail orelse return;
    t.ran.put(t.gpa, .{ .file = @intCast(file), .function = @intCast(function), .node = @intCast(node) }, {}) catch {};
}

/// The language added to the table, once.
pub fn add() void {
    if (languages.named(language.id) != null) return;
    languages.add(language) catch |err| log.warn("graphs cannot be scripts: {t}", .{err});
}

fn translate(gpa: Allocator, path: []const u8, bytes: []const u8) anyerror![]u8 {
    var graph = fluxion_graph.Graph.read(gpa, bytes, null) catch |err| {
        log.warn("{s} does not read as a graph: {t}", .{ path, err });
        return err;
    };
    defer graph.deinit();
    var arena: std.heap.ArenaAllocator = .init(gpa);
    defer arena.deinit();
    const trace: ?fluxion_graph.compile.Options.Trace = if (trail) |t| .{ .call = trace_call, .file = try t.fileOf(path) } else null;
    const made = try fluxion_graph.compile.compile(arena.allocator(), &graph.file, .{ .path = path, .trace = trace });
    for (made.problems) |problem| {
        const function = if (problem.function) |at| graph.file.functions.items[at].name else "the struct";
        log.warn("{s}: {s}, node {d}: {s}", .{ path, function, problem.node, problem.message });
    }
    if (made.problems.len > 0) return error.GraphHasProblems;
    return gpa.dupe(u8, made.text);
}

const testing = std.testing;
const App = @import("../App.zig");
const script = @import("script.zig");

test "a graph runs on the Flux VM as Flux does: it calls a Flux file's function, a Flux file imports it, and one that cannot be made Flux is kept as one that does not compile" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "tools.flux", .data = "fn step(a: float, b: float) float { return a + b; }\n" });
    // turned = tools.step(turned, speed), each frame.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.fxgraph", .data =
        \\{ "fluxion_graph": 1, "name": "Door",
        \\  "imports": [{ "name": "tools", "path": "tools.flux" }],
        \\  "variables": [
        \\    { "name": "speed", "type": "float", "default": 2.0, "exported": true },
        \\    { "name": "turned", "type": "float", "default": 0.0 } ],
        \\  "functions": [{ "name": "update", "kind": "event", "params": [{ "name": "dt", "type": "float" }],
        \\    "nodes": [
        \\      { "id": 1, "kind": "entry" },
        \\      { "id": 2, "kind": "var.set", "member": "turned" },
        \\      { "id": 3, "kind": "call", "call": { "on": "global", "of": "tools", "name": "step", "args": ["a", "b"], "gives": true, "action": false } },
        \\      { "id": 4, "kind": "var.get", "member": "turned" },
        \\      { "id": 5, "kind": "var.get", "member": "speed" } ],
        \\    "links": [
        \\      { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "run" } },
        \\      { "from": { "node": 3, "pin": "result" }, "to": { "node": 2, "pin": "value" } },
        \\      { "from": { "node": 4, "pin": "out" }, "to": { "node": 3, "pin": "a" } },
        \\      { "from": { "node": 5, "pin": "out" }, "to": { "node": 3, "pin": "b" } } ],
        \\    "next_id": 6 }] }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "reader.flux", .data =
        \\const door = @import("door.fxgraph");
        \\var speed = 0.0;
        \\fn read(d: door.Door) { speed = d.speed; }
        \\
    });
    // Its print is given nothing.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "broken.fxgraph", .data =
        \\{ "fluxion_graph": 1, "functions": [{ "name": "ready", "kind": "event",
        \\  "nodes": [{ "id": 1, "kind": "entry" }, { "id": 2, "kind": "flow.print" }],
        \\  "links": [{ "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "run" } }], "next_id": 3 }] }
    });

    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.useScripts(.{});
    const door = try app.loadScript("res://door.fxgraph");
    try testing.expectEqual(app.scripts.?.runtime, door.runtime);
    const entity = try app.world.spawnWith(.{script.Script.of(door)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const scripts = app.scripts.?;
    const instance = scripts.instanceOf(entity).?;
    try testing.expectEqual(@as(f64, 2), scripts.vm.getField(instance, "turned").?.asFloat());

    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const fields = try app.exportedFields(entity, arena.allocator());
    try testing.expectEqual(@as(usize, 1), fields.len);
    try testing.expectEqualStrings("speed", fields[0].name);

    // A Flux file imports a graph nothing has read yet: made Flux as it is
    // read for the import.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "lamp.fxgraph", .data =
        \\{ "fluxion_graph": 1, "name": "Lamp",
        \\  "variables": [{ "name": "bright", "type": "float", "default": 0.5 }],
        \\  "functions": [{ "name": "level", "kind": "function", "result": "float",
        \\    "nodes": [{ "id": 1, "kind": "entry" }, { "id": 2, "kind": "flow.return", "values": [{ "pin": "value", "value": 0.75 }] }],
        \\    "links": [{ "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "run" } }], "next_id": 3 }] }
    });
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "switch.flux", .data =
        \\const lamp = @import("lamp.fxgraph");
        \\fn level() float { return lamp.Lamp{}.level(); }
        \\
    });
    const switch_file = try app.loadScript("res://switch.flux");
    try testing.expectEqual(@as(f64, 0.75), (try scripts.vm.callName(scripts.moduleOf(switch_file).?, "level", &.{})).asFloat());

    // Flux takes the graph's struct as its own.
    const reader = try app.loadScript("res://reader.flux");
    _ = try scripts.vm.callName(scripts.moduleOf(reader).?, "read", &.{instance});
    try testing.expectEqual(@as(f64, 2), scripts.vm.get(scripts.moduleOf(reader).?, "speed").?.asFloat());

    // Kept as a file that does not compile is: the scene opens, and its
    // entity has no instance till a reload makes it Flux.
    const broken = try app.loadScript("res://broken.fxgraph");
    const holder = try app.world.spawnWith(.{script.Script.of(broken)});
    _ = try app.step();
    try testing.expect(scripts.instanceOf(holder) == null);
}

test "the nodes an editor offers come from what the engine gives scripts, and a graph made of them runs" {
    const app = try App.create(testing.allocator, .{ .headless = true, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.useScripts(.{});
    var arena_state: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();

    var components: std.ArrayList([]const u8) = .empty;
    for (app.scene_components.entries.items) |entry| try components.append(arena, entry.name);
    const found = try script.flux.service.catalog(testing.allocator, arena, app.scriptSetup());
    const nodes = try fluxion_graph.catalog.build(arena, found, null, .{ .components = components.items });
    try testing.expect(nodes.find("call:global:app.find") != null);
    const update = nodes.find("event:update").?;
    try testing.expectEqualStrings("float", update.event.?[0].type);

    // rotation = rotation + dt, from the catalog's nodes.
    var graph: fluxion_graph.Graph = try .init(testing.allocator);
    defer graph.deinit();
    const f = try graph.addFunction("update", .event);
    for (update.event.?) |p| try f.params.append(graph.allocator(), p);
    const set_entry = nodes.find("set:component:Transform2D.rotation").?;
    const get_entry = nodes.find("get:component:Transform2D.rotation").?;
    const set = try graph.addNode(f, set_entry.made.kind, .{ 0, 0 });
    f.node(set).?.call = set_entry.made.call;
    const get = try graph.addNode(f, get_entry.made.kind, .{ 0, 0 });
    f.node(get).?.call = get_entry.made.call;
    const sum = try graph.addNode(f, "math.add", .{ 0, 0 });
    try graph.connect(f, .{ .node = 1, .pin = "then" }, .{ .node = set, .pin = "run" });
    try graph.connect(f, .{ .node = sum, .pin = "out" }, .{ .node = set, .pin = "value" });
    try graph.connect(f, .{ .node = get, .pin = "out" }, .{ .node = sum, .pin = "a" });
    try graph.connect(f, .{ .node = 1, .pin = "dt" }, .{ .node = sum, .pin = "b" });
    try testing.expectEqual(@as(usize, 0), (try fluxion_graph.catalog.check(arena, &graph.file, &nodes)).len);

    const written = try graph.write(testing.allocator);
    defer testing.allocator.free(written);
    const spin = try app.addScript("spin.fxgraph", written);
    const Transform2D = @import("../scene/components.zig").Transform2D;
    const entity = try app.world.spawnWith(.{ Transform2D{}, script.Script.of(spin) });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqual(@as(f32, 0.25), app.world.getConst(entity, Transform2D).?.rotation);
}

test "with a trail set, the nodes of a graph that ran are kept, and the way not taken is not" {
    var trail_kept = Trail.init(testing.allocator);
    defer trail_kept.deinit();
    trail = &trail_kept;
    defer trail = null;

    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.useScripts(.{});
    // if (true) print("yes") else print("no")
    const lamp = try app.addScript("lamp.fxgraph",
        \\{ "fluxion_graph": 1, "functions": [{ "name": "update", "kind": "event", "params": [{ "name": "dt", "type": "float" }],
        \\  "nodes": [
        \\    { "id": 1, "kind": "entry" },
        \\    { "id": 2, "kind": "flow.branch", "values": [{ "pin": "condition", "value": true }] },
        \\    { "id": 3, "kind": "flow.print", "values": [{ "pin": "value", "value": "yes" }] },
        \\    { "id": 4, "kind": "flow.print", "values": [{ "pin": "value", "value": "no" }] } ],
        \\  "links": [
        \\    { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "run" } },
        \\    { "from": { "node": 2, "pin": "true" }, "to": { "node": 3, "pin": "run" } },
        \\    { "from": { "node": 2, "pin": "false" }, "to": { "node": 4, "pin": "run" } } ],
        \\  "next_id": 5 }] }
    );
    _ = try app.world.spawnWith(.{script.Script.of(lamp)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try testing.expectEqualStrings("lamp.fxgraph", trail_kept.files.items[0]);
    for ([_]u32{ 1, 2, 3 }) |node| try testing.expect(trail_kept.ran.contains(.{ .file = 0, .function = 0, .node = node }));
    try testing.expect(!trail_kept.ran.contains(.{ .file = 0, .function = 0, .node = 4 }));
}
