// SPDX-License-Identifier: MIT OR Apache-2.0

//! What reading a model costs this engine, and what it reads of it, to hold
//! beside fluxion-import's bench: each file read - its document, its meshes
//! built, its avatar - the best of several runs, then its pictures decoded,
//! and with `--summary <dir>` what it read written out, a fact a line, as
//! fluxion-import writes its own, to be set side by side.
//!
//! zig build bench-import -Doptimize=ReleaseFast -- [--summary <dir>] <model>...

const std = @import("std");
const fx = @import("fluxion_engine");

const gltf = fx.gltf;
const vrm = fx.vrm;

const runs = 5;

fn since(io: std.Io, began: std.Io.Timestamp) f64 {
    return @floatFromInt(began.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds);
}

/// The model read as the engine reads it to show it: its meshes built
/// without levels of detail, which fluxion-import makes apart.
fn readModel(gpa: std.mem.Allocator, bytes: []const u8) !gltf.Model {
    var model = try gltf.parse(gpa, bytes, null);
    errdefer model.deinit();
    model.make_lods = false;
    for (0..model.meshes.len) |at| try gltf.buildMesh(&model, at);
    return model;
}

/// The nodes a channel of `given` moves, counted once each.
fn movedNodes(gpa: std.mem.Allocator, given: gltf.Animation) !usize {
    var seen: std.AutoHashMapUnmanaged(u32, void) = .empty;
    defer seen.deinit(gpa);
    for (given.channels) |channel| try seen.put(gpa, channel.node, {});
    return seen.count();
}

fn writeSummary(gpa: std.mem.Allocator, w: *std.Io.Writer, model: *const gltf.Model, avatar: ?*const vrm.Avatar) !void {
    try w.print("nodes {d}\n", .{model.nodes.len});
    for (model.meshes, 0..) |held, at| {
        try w.print("mesh {d} {s} triangles {d} vertices {d} surfaces {d} morphs {d}\n", .{ at, held.name, held.indices.len / 3, held.vertices.len, held.surfaces.len, held.morph_names.len });
        for (held.morph_names, 0..) |name, morph| try w.print("morph {d} {d} {s}\n", .{ at, morph, name });
    }
    for (model.materials, 0..) |held, at| try w.print("material {d} {s}\n", .{ at, held.name });
    for (model.skins, 0..) |held, at| {
        try w.print("skin {d} joints {d}\n", .{ at, held.joints.len });
        for (held.joints, 0..) |joint, index| try w.print("joint {d} {d} {s}\n", .{ at, index, model.nodes[joint].name });
    }
    for (model.animations, 0..) |held, at| try w.print("animation {d} {s} nodes {d}\n", .{ at, held.name, try movedNodes(gpa, held) });
    const person = avatar orelse return;
    for (std.enums.values(vrm.HumanBone)) |bone| {
        const node = person.humanoid.node(bone) orelse continue;
        try w.print("human {s} {s}\n", .{ vrm.spelling(bone), model.nodes[node].name });
    }
    for (person.expressions, 0..) |held, at| try w.print("expression {d} {s}\n", .{ at, held.name });
    try w.print("springs {d}\n", .{person.springs.len});
}

pub fn main(init: std.process.Init) !u8 {
    const gpa = std.heap.smp_allocator;
    const io = init.io;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    const args = try init.minimal.args.toSlice(init.arena.allocator());
    var summary_dir: ?[]const u8 = null;
    var files: std.ArrayList([]const u8) = .empty;
    defer files.deinit(gpa);
    var at: usize = 1;
    while (at < args.len) : (at += 1) {
        if (std.mem.eql(u8, args[at], "--summary") and at + 1 < args.len) {
            at += 1;
            summary_dir = args[at];
        } else try files.append(gpa, args[at]);
    }
    if (files.items.len == 0) {
        try out.print("usage: import-bench [--summary <dir>] <model>...\n", .{});
        return 2;
    }

    try out.print("{s:<40} {s:>12} {s:>12}\n", .{ "model (Zig engine)", "read ms", "pictures ms" });
    for (files.items) |path| {
        const bytes = try std.Io.Dir.cwd().readFileAlloc(io, path, gpa, .limited(1 << 30));
        defer gpa.free(bytes);
        var best_read: f64 = std.math.floatMax(f64);
        var best_pictures: f64 = std.math.floatMax(f64);
        for (0..runs) |_| {
            var began = std.Io.Timestamp.now(io, .awake);
            var model = try readModel(gpa, bytes);
            defer model.deinit();
            var avatar = try vrm.read(gpa, &model);
            defer if (avatar) |*held| held.deinit();
            best_read = @min(best_read, since(io, began));
            began = std.Io.Timestamp.now(io, .awake);
            for (0..model.images.len) |image| gltf.decodeImage(&model, image) catch {};
            best_pictures = @min(best_pictures, since(io, began));
        }
        try out.print("{s:<40} {d:>12.3} {d:>12.3}\n", .{ std.fs.path.basename(path), best_read / 1e6, best_pictures / 1e6 });

        const dir = summary_dir orelse continue;
        var model = try readModel(gpa, bytes);
        defer model.deinit();
        var avatar = try vrm.read(gpa, &model);
        defer if (avatar) |*held| held.deinit();
        var text: std.Io.Writer.Allocating = .init(gpa);
        defer text.deinit();
        try writeSummary(gpa, &text.writer, &model, if (avatar) |*held| held else null);
        var name_buffer: [1024]u8 = undefined;
        const name = try std.fmt.bufPrint(&name_buffer, "{s}/{s}.zig.txt", .{ dir, std.fs.path.basename(path) });
        try std.Io.Dir.cwd().writeFile(io, .{ .sub_path = name, .data = text.written() });
    }
    return 0;
}
