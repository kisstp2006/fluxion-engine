// SPDX-License-Identifier: BSD-3-Clause

//! A runtime besides the Flux VM, through a whole app: its language's files
//! are its own to read, the entities whose `Script` holds one of them are
//! its own to step, and what an entity's script declares - its signals, its
//! methods, its fields - is asked of it, with Flux's scripts beside it left
//! as they were.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const App = @import("../App.zig");
const ecs = @import("fluxion_ecs");
const reflect = @import("fluxion_reflect");
const script = @import("script.zig");
const signals = @import("../core/signals.zig");
const property = @import("../reflect/property.zig");
const AssetKind = @import("../assets/asset_kind.zig").AssetKind;

const runtime = script.runtime;
const Entity = ecs.Entity;

/// A runtime of a test's own: it reads nothing, keeps the names it is
/// given, and counts what it is called for.
const Probe = struct {
    names: [4][]const u8 = undefined,
    count: u32 = 0,
    updates: u32 = 0,
    ends: u32 = 0,
    called: ?[]const u8 = null,
    destroyed: bool = false,

    fn of(context: *anyopaque) *Probe {
        return @ptrCast(@alignCast(context));
    }
    fn load(context: *anyopaque, path: []const u8) anyerror!runtime.Local {
        const self = of(context);
        if (find(context, path)) |known| return known;
        self.names[self.count] = path;
        self.count += 1;
        return .{ .index = self.count - 1, .generation = 1 };
    }
    fn add(context: *anyopaque, name: []const u8, _: []const u8) anyerror!runtime.Local {
        return load(context, name);
    }
    fn reload(_: *anyopaque, _: runtime.Local) anyerror!bool {
        return true;
    }
    fn setText(_: *anyopaque, _: runtime.Local, _: []const u8) anyerror!void {}
    fn find(context: *anyopaque, source: []const u8) ?runtime.Local {
        const self = of(context);
        for (self.names[0..self.count], 0..) |name, at| {
            if (std.mem.eql(u8, name, source)) return .{ .index = @intCast(at), .generation = 1 };
        }
        return null;
    }
    fn sourceOf(context: *anyopaque, file: runtime.Local) ?[]const u8 {
        const self = of(context);
        return if (file.index < self.count) self.names[file.index] else null;
    }
    fn readAgainUnder(_: *anyopaque, _: []const u8) Allocator.Error!void {}
    fn pass(context: *anyopaque, moment: runtime.Moment) Allocator.Error!void {
        const self = of(context);
        switch (moment) {
            .update => self.updates += 1,
            .end_of_frame => self.ends += 1,
            else => {},
        }
    }
    fn clear(_: *anyopaque) void {}
    fn destroy(context: *anyopaque) void {
        of(context).destroyed = true;
    }
    fn signalsOf(_: *anyopaque, _: Entity, found: []signals.Info) []signals.Info {
        found[0] = .{ .component = script.component_name, .name = "rang", .args = reflect.typeOf(script.ScriptArguments), .arity = 0 };
        return found[0..1];
    }
    fn methodsOf(_: *anyopaque, _: Entity, found: []signals.MethodInfo) []signals.MethodInfo {
        found[0] = .{ .component = script.component_name, .name = "ring", .params = &.{}, .arity = 0 };
        return found[0..1];
    }
    fn hasMethod(_: *anyopaque, _: Entity, name: []const u8) bool {
        return std.mem.eql(u8, name, "ring");
    }
    fn callMethod(context: *anyopaque, _: Entity, name: []const u8, _: []const reflect.Value) anyerror!void {
        of(context).called = name;
    }
    fn bridge(_: *anyopaque, _: Entity, _: []const u8, _: []const u8, _: []const reflect.Value) anyerror!void {}
    fn exportedFields(_: *anyopaque, _: Entity, arena: Allocator) Allocator.Error![]script.ScriptField {
        const fields = try arena.alloc(script.ScriptField, 1);
        fields[0] = .{ .name = "loudness", .shape = .{ .kind = .float }, .default = .{ .float = 0.5 } };
        return fields;
    }
    fn structFields(context: *anyopaque, _: runtime.Local, _: []const u8, arena: Allocator) Allocator.Error![]script.ScriptField {
        return exportedFields(context, .none, arena);
    }
    fn hold(_: *anyopaque, _: script.Callable) anyerror!void {}
    fn release(_: *anyopaque, _: script.Callable) void {}
    fn callNow(_: *anyopaque, _: script.Callable, _: ?property.Value) void {}

    const calls: runtime.Calls = .{
        .load = load,
        .add = add,
        .reload = reload,
        .setText = setText,
        .find = find,
        .sourceOf = sourceOf,
        .readAgainUnder = readAgainUnder,
        .pass = pass,
        .clear = clear,
        .destroy = destroy,
        .signals = signalsOf,
        .methods = methodsOf,
        .hasMethod = hasMethod,
        .callMethod = callMethod,
        .bridge = bridge,
        .exportedFields = exportedFields,
        .structFields = structFields,
        .hold = hold,
        .release = release,
        .callNow = callNow,
    };
};

test "a language of a runtime of its own: its files, its entities and what they declare are that runtime's, and Flux's beside them are Flux's" {
    try script.languages.add(.{ .id = "probe", .label = "Probe", .extensions = &.{".probe"}, .runtime = "probe" });
    defer script.languages.remove("probe");
    try testing.expectEqual(AssetKind.script, AssetKind.ofPath("res://bell.probe").?);

    const app = try App.create(testing.allocator, .{ .headless = true });
    var probe: Probe = .{};
    {
        defer app.destroy();
        try app.useScripts(.{});
        const at = try app.addScriptRuntime(.{ .id = "probe", .context = &probe, .calls = &Probe.calls });
        try testing.expectError(error.RuntimeTaken, app.addScriptRuntime(.{ .id = "probe", .context = &probe, .calls = &Probe.calls }));

        // Each file to the runtime its language names.
        const bell = try app.loadScript("res://bell.probe");
        try testing.expectEqual(at, bell.runtime);
        try testing.expectEqualStrings("res://bell.probe", app.scriptSource(bell).?);
        try testing.expect(app.findScript("res://bell.probe").?.eql(bell));
        const door = try app.addScript("door.flux", "struct Door { fn update(self, dt: float) {} }");
        try testing.expectEqual(app.scripts.?.runtime, door.runtime);
        try testing.expect(!door.eql(bell));

        // Its entity is its own to step: Flux makes nothing of it.
        const ringing = try app.world.spawnWith(.{script.Script.of(bell)});
        const opening = try app.world.spawnWith(.{script.Script.of(door)});
        _ = try app.step();
        try testing.expectEqual(@as(u32, 1), probe.updates);
        try testing.expectEqual(@as(u32, 1), probe.ends);
        try testing.expect(app.scripts.?.instanceOf(ringing) == null);
        try testing.expect(app.scripts.?.instanceOf(opening) != null);
        try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);

        // What it declares is asked of it.
        var found: [8]signals.Info = undefined;
        const listed = app.signalsOf(ringing, &found);
        try testing.expectEqual(@as(usize, 1), listed.len);
        try testing.expectEqualStrings("rang", listed[0].name);
        try testing.expect(app.hasMethod(ringing, "ring"));
        try app.callMethodOn(ringing, "ring", &.{});
        try testing.expectEqualStrings("ring", probe.called.?);

        var arena: std.heap.ArenaAllocator = .init(testing.allocator);
        defer arena.deinit();
        const fields = try app.exportedFields(ringing, arena.allocator());
        try testing.expectEqualStrings("loudness", fields[0].name);
        try testing.expectEqual(@as(f64, 0.5), fields[0].default.float);
        try testing.expectEqual(@as(usize, 0), (try app.exportedFields(opening, arena.allocator())).len);
    }
    // The app lets go of it as it ends.
    try testing.expect(probe.destroyed);
}

/// A graph as a test writes one - a struct's name and a field of it - made
/// Flux.
fn graphToFlux(gpa: Allocator, _: []const u8, bytes: []const u8) anyerror![]u8 {
    var words = std.mem.tokenizeScalar(u8, std.mem.trim(u8, bytes, " \n"), ' ');
    const name = words.next() orelse return error.EmptyGraph;
    const field = words.next() orelse return error.EmptyGraph;
    return std.fmt.allocPrint(gpa, "struct {s} {{\n    @export var {s}: float = 2.0;\n    fn update(self, dt: float) {{ self.{s} += dt; }}\n}}\n", .{ name, field, field });
}

test "a language made Flux runs on the Flux VM: its file read, made Flux and compiled, its fields shown, and its compiled code read as it is" {
    try script.languages.add(.{ .id = "graph", .label = "Visual script", .extensions = &.{".fxgraph"}, .runtime = "flux", .translate = graphToFlux });
    defer script.languages.remove("graph");

    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [128]u8 = undefined;
    const root = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "door.fxgraph", .data = "Door speed\n" });

    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.useScripts(.{});
    const door = try app.loadScript("res://door.fxgraph");
    try testing.expectEqual(app.scripts.?.runtime, door.runtime);

    const entity = try app.world.spawnWith(.{script.Script.of(door)});
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    const instance = app.scripts.?.instanceOf(entity).?;
    try testing.expectEqual(@as(f64, 2.25), app.scripts.?.vm.getField(instance, "speed").?.asFloat());

    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const fields = try app.exportedFields(entity, arena.allocator());
    try testing.expectEqualStrings("speed", fields[0].name);

    // Shipped compiled, as an export compiles it, it is not made Flux again.
    const export_app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root });
    defer export_app.destroy();
    try export_app.useScripts(.{ .run = false });
    const compiled = try export_app.compiledScript(try export_app.loadScript("res://door.fxgraph"), testing.allocator, .{});
    defer testing.allocator.free(compiled);
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "shipped.fxgraph", .data = compiled });
    const read = try script.readSource(app, testing.allocator, "res://shipped.fxgraph");
    defer testing.allocator.free(read);
    try testing.expectEqualSlices(u8, compiled, read);
}
