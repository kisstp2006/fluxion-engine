// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the C# animation bench (tools/Bench/Fluxion.Animation.Bench)
//! measures, done by this engine on the same scene: frames of a thousand
//! characters, each a skeleton of 32 bones whose player plays a blend space
//! of two clips half way between them, with a layer over it playing a third
//! clip at half weight on the half of the bones its mask has, and every bone's
//! place in the skeleton worked out after, as drawing them would ask. The
//! best of several runs.
//!
//! zig build bench-animation -Doptimize=ReleaseFast

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Transform3D = fx.Transform3D;
const AnimationPlayer = fx.AnimationPlayer;
const Skeleton3D = fx.Skeleton3D;
const Parent = fx.Parent;
const Bone = fx.skeleton.Bone;
const Skeleton = fx.skeleton.Skeleton;

const step_seconds: f32 = 1.0 / 60.0;
const runs = 3;
const character_count = 1000;
const bone_count = 32;
const bone_length: f32 = 0.1;
const keys_per_second = 30;
const warm_up = 30;
const frames = 300;
const layer_weight: f32 = 0.5;
const blend: f32 = 0.5;

fn since(io: std.Io, began: std.Io.Timestamp) f64 {
    return @floatFromInt(began.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds);
}

fn headlessApp(gpa: std.mem.Allocator, io: std.Io) !*App {
    const app = try App.create(gpa, .{ .headless = true, .io = io, .frame_time = step_seconds });
    app.time.source = .{ .fixed = step_seconds };
    return app;
}

var names: [bone_count][8]u8 = undefined;

fn nameOf(bone: usize) []const u8 {
    return std.fmt.bufPrint(&names[bone], "B{d}", .{bone}) catch unreachable;
}

fn parentOf(bone: usize) ?u16 {
    return if (bone == 0) null else @intCast((bone - 1) / 2);
}

/// A turn of `angle` about `axis`, as x, y, z and w.
fn turnOf(axis: [3]f32, angle: f32) [4]f32 {
    const half = angle / 2;
    const s = @sin(half);
    return .{ axis[0] * s, axis[1] * s, axis[2] * s, @cos(half) };
}

/// The C# bench's clips: keyed thirty times a second on every bone.
fn clip(out: *std.Io.Writer, name: []const u8, length: f32, axis: [3]f32, swing: f32, bob: bool) !void {
    const keys: usize = @intFromFloat(@round(length * keys_per_second));
    try out.print("  {{ \"name\": \"{s}\", \"length\": {d}, \"loop\": \"repeat\", \"tracks\": [\n", .{ name, length });
    for (0..bone_count) |bone| {
        try out.print("    {{ \"target\": \"Rig\", \"bone\": \"{s}\", \"property\": \"rotation\", \"keys\": [", .{nameOf(bone)});
        for (0..keys + 1) |key| {
            const time = @as(f32, @floatFromInt(key)) / keys_per_second;
            const turn = turnOf(axis, swing * @sin(2 * std.math.pi * time / length + 0.1 * @as(f32, @floatFromInt(bone))));
            try out.print("{s}{{ \"time\": {d:.5}, \"value\": {{ \"x\": {d:.6}, \"y\": {d:.6}, \"z\": {d:.6}, \"w\": {d:.6} }} }}", .{
                if (key == 0) " " else ", ", time, turn[0], turn[1], turn[2], turn[3],
            });
        }
        try out.writeAll(" ] }");
        try out.writeAll(if (bone + 1 < bone_count or bob) ",\n" else "\n");
    }
    if (bob) {
        try out.writeAll("    { \"target\": \"Rig\", \"bone\": \"B0\", \"property\": \"position\", \"keys\": [");
        for (0..keys + 1) |key| {
            const time = @as(f32, @floatFromInt(key)) / keys_per_second;
            try out.print("{s}{{ \"time\": {d:.5}, \"value\": [0, {d:.6}, 0] }}", .{ if (key == 0) " " else ", ", time, bone_length + 0.05 * @sin(4 * std.math.pi * time / length) });
        }
        try out.writeAll(" ] }\n");
    }
    try out.writeAll("  ] }");
}

var text_buffer: [1 << 20]u8 = undefined;

fn libraryText() ![]const u8 {
    var out: std.Io.Writer = .fixed(&text_buffer);
    try out.writeAll("{ \"fluxion_animation\": 1, \"animations\": [\n");
    try clip(&out, "walk", 1, .{ 0, 0, 1 }, 0.3, true);
    try out.writeAll(",\n");
    try clip(&out, "run", 0.5, .{ 1, 0, 0 }, 0.5, true);
    try out.writeAll(",\n");
    try clip(&out, "wave", 1, .{ 0, 1, 0 }, 0.4, false);
    try out.writeAll(" ],\n \"blend_spaces\": [ { \"name\": \"move\", \"points\": [ { \"animation\": \"walk\", \"at\": 0 }, { \"animation\": \"run\", \"at\": 1 } ] } ],\n");
    try out.writeAll(" \"masks\": [ { \"name\": \"upper\", \"bones\": [ { \"target\": \"Rig\", \"bone\": \"B1\" } ] } ] }\n");
    return out.buffered();
}

pub fn main(init: std.process.Init) !void {
    const gpa = std.heap.smp_allocator;
    const io = init.io;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    const text = try libraryText();
    var bones: [bone_count]Bone = undefined;
    for (&bones, 0..) |*bone, at| bone.* = .{ .name = nameOf(at), .parent = parentOf(at), .rest = .{ .translation = .init(0, bone_length, 0) } };

    var best: f64 = std.math.floatMax(f64);
    var rigs: [character_count]fx.Entity = undefined;
    for (0..runs) |_| {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        const library = try app.addAnimations("bench.anim", text);
        const skeleton = try app.addSkeleton("bench", try Skeleton.init(app.gpa, &bones));
        for (0..character_count) |at| {
            const root = try app.world.spawnWith(.{ Transform3D.at(@floatFromInt(at % 32), 0, @floatFromInt(at / 32)), AnimationPlayer{ .library = library } });
            const rig = try app.world.spawnWith(.{ Transform3D{}, Parent.of(root), Skeleton3D{ .skeleton = skeleton } });
            try app.setName(rig, "Rig");
            rigs[at] = rig;
            const layer = try app.world.spawnWith(.{AnimationPlayer{ .library = library, .over = root }});
            const player = app.world.get(root, AnimationPlayer).?;
            player.setBlend(blend, 0);
            player.play("move", -1);
            player.seek(@mod(@as(f32, @floatFromInt(at)) * 0.37, 1));
            const over = app.world.get(layer, AnimationPlayer).?;
            over.setMask("upper");
            over.weight = layer_weight;
            over.play("wave", -1);
        }
        for (0..warm_up) |_| try frame(app, &rigs);
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..frames) |_| try frame(app, &rigs);
        best = @min(best, since(io, began) / frames);
    }
    try out.print("a frame of {d} characters, {d} bones each:  {d:12.1} ns\n", .{ character_count, bone_count, best });
    try out.print("a character a frame:                       {d:12.1} ns\n", .{best / character_count});
}

/// A step of the world, and every skeleton's bones placed, as drawing them asks.
fn frame(app: *App, rigs: []const fx.Entity) !void {
    _ = try app.step();
    for (rigs) |rig| _ = app.poses.globalsOf(app, rig);
}
