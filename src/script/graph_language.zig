// SPDX-License-Identifier: BSD-3-Clause

//! Scripts drawn as graphs of nodes - fluxion-graph's `.fxgraph` - as a
//! language of the Flux VM's: each made Flux as it is read, and run as Flux
//! written by hand is. `App.useScripts` adds it to `languages`.
//!
//! What a graph cannot be made into - a pin given nothing, a run going round
//! in a ring - is said in the log at its node, and the file does not read;
//! what the Flux it is made into does not compile is said as Flux's is.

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
    const made = try fluxion_graph.compile.compile(arena.allocator(), &graph.file, .{ .path = path });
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

test "a graph runs on the Flux VM as Flux does: it calls a Flux file's function, a Flux file imports it, and one that cannot be made Flux does not read" {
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

    // Flux takes the graph's struct as its own.
    const reader = try app.loadScript("res://reader.flux");
    _ = try scripts.vm.callName(scripts.moduleOf(reader).?, "read", &.{instance});
    try testing.expectEqual(@as(f64, 2), scripts.vm.get(scripts.moduleOf(reader).?, "speed").?.asFloat());

    try testing.expectError(error.GraphHasProblems, app.loadScript("res://broken.fxgraph"));
}
