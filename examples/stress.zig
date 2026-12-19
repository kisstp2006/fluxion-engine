// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the 3D layer leaves out, under load: a building of rooms - a grid
//! of them, their walls with doorways - each full of things big and small,
//! some of them turning, walked through by a camera along the same way
//! every run, a sun casting shadows over it all.
//!
//! ```bash
//! zig build example-stress -- --frames 600 --stats stress.json --vsync disabled
//! FLUXION_STRESS_HEADLESS=1 zig build example-stress -- --frames 600 --stats stress.json
//! FLUXION_STRESS_ROOMS=16 FLUXION_STRESS_CULL=none zig build example-stress -- --frames 600 --stats none.json
//! ```
//!
//! `FLUXION_STRESS_ROOMS` - twelve by default - is how many rooms a side;
//! each holds a floor, walls, forty boxes, five tall shelves, a dense ball
//! and a hundred little things - each a mesh of its own with
//! `FLUXION_STRESS_UNIQUE`, which instancing cannot join and merging can. `FLUXION_STRESS_CULL` names what of the
//! renderer's leaving out is on - `all` (the default), `none`, or any of
//! `tree`, `small`, `occlusion` and `merge` joined by commas - so one run
//! can be measured against another. `FLUXION_STRESS_HEADLESS` draws with no
//! window and no GPU: what the CPU spends, alone. At the end it says what a
//! frame cost and what was drawn.

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Transform3D = fx.Transform3D;
const Color = fx.Color;
const Vec3 = fx.math.Vec3;

/// A room's side, its walls' height and thickness, and its doorway's width.
const room: f32 = 8.0;
const wall_height: f32 = 3.0;
const wall_thick: f32 = 0.2;
const doorway: f32 = 1.4;

/// Turns about its own up, at `speed`.
const Spin = extern struct { speed: f32 = 1 };

/// The camera's walk: how far along its way it is.
const Walk = extern struct { frames: u32 = 0 };

fn rooms() u32 {
    const said = std.c.getenv("FLUXION_STRESS_ROOMS") orelse return 12;
    return std.fmt.parseInt(u32, std.mem.span(said), 10) catch 12;
}

fn env(name: [*:0]const u8) ?[]const u8 {
    const said = std.c.getenv(name) orelse return null;
    return std.mem.span(said);
}

/// What a frame's draws drew together.
const Totals = @FieldType(@FieldType(App, "renderer3d"), "last_frame");

/// What the frames' draws took, part by part, summed - and what they left
/// out, and how - to be told at the end.
var parts_ns: [Totals.parts]u64 = @splat(0);
var measured: u64 = 0;
var left_small: u64 = 0;
var left_hidden: u64 = 0;
var occluders: u64 = 0;
var batches: u64 = 0;
var merged: u64 = 0;

fn measure(app: *App) !void {
    const drew = app.renderer3d.last_frame;
    if (drew.meshes == 0) return;
    for (&parts_ns, drew.parts_ns) |*sum, ns| sum.* += ns;
    measured += 1;
    const r = &app.renderer3d;
    left_small += r.left_small;
    left_hidden += r.left_hidden;
    occluders += r.occluders_drawn;
    batches += r.batches_drawn;
    merged += r.merged_drawn;
}

/// The same numbers every run.
var random: std.Random.DefaultPrng = .init(0x5713E55);

fn between(low: f32, high: f32) f32 {
    return low + random.random().float(f32) * (high - low);
}

fn box(app: *App, at: Vec3, size: Vec3, look: fx.MaterialHandle) !fx.Entity {
    return app.world.spawnWith(.{
        Transform3D{ .position = at, .scale = size },
        fx.MeshInstance3D{},
        fx.PrimitiveMesh3D{ .shape = .box, .size = .one },
        fx.Material3D{ .material = look },
    });
}

fn spawn(app: *App) !void {
    const n = rooms();
    const unique = env("FLUXION_STRESS_UNIQUE") != null;
    const floor = try app.addMaterial("floor", .{ .albedo_color = .hex(0x6B6F75) });
    const wall = try app.addMaterial("wall", .{ .albedo_color = .hex(0xC9C2B5) });
    const crate = try app.addMaterial("crate", .{ .albedo_color = .hex(0x9C6B3E), .roughness = 0.8 });
    const shelf = try app.addMaterial("shelf", .{ .albedo_color = .hex(0x3E4A57), .metallic = 0.6, .roughness = 0.4 });
    const ball = try app.addMaterial("ball", .{ .albedo_color = .hex(0xD94F4F), .roughness = 0.3 });
    const bits = [_]fx.MaterialHandle{
        try app.addMaterial("bit 0", .{ .albedo_color = .hex(0xE0C341) }),
        try app.addMaterial("bit 1", .{ .albedo_color = .hex(0x41A0E0) }),
        try app.addMaterial("bit 2", .{ .albedo_color = .hex(0x6CC46C) }),
    };

    for (0..n) |rx| for (0..n) |rz| {
        const ox = @as(f32, @floatFromInt(rx)) * room;
        const oz = @as(f32, @floatFromInt(rz)) * room;
        _ = try box(app, .init(ox + room / 2, -0.1, oz + room / 2), .init(room, 0.2, room), floor);
        // Two halves of a wall a side, a doorway between them: the west and
        // the north side of each room, and the last row's outer ones.
        const half = (room - doorway) / 2;
        for ([_]bool{ true, false }) |along_x| {
            for (0..2) |k| {
                const offset = if (k == 0) half / 2 else room - half / 2;
                const at: Vec3 = if (along_x) .init(ox + offset, wall_height / 2, oz) else .init(ox, wall_height / 2, oz + offset);
                const size: Vec3 = if (along_x) .init(half, wall_height, wall_thick) else .init(wall_thick, wall_height, half);
                _ = try box(app, at, size, wall);
            }
        }
        // Forty crates, five shelves, a ball of many faces, and a hundred
        // little things on the floor and the shelves.
        for (0..40) |_| {
            const s = between(0.25, 0.6);
            _ = try box(app, .init(ox + between(0.6, room - 0.6), s / 2, oz + between(0.6, room - 0.6)), .splat(s), crate);
        }
        for (0..5) |k| {
            const x = ox + 0.6 + @as(f32, @floatFromInt(k)) * 1.6;
            _ = try box(app, .init(x, 1.0, oz + room - 0.5), .init(1.2, 2.0, 0.4), shelf);
        }
        _ = try app.world.spawnWith(.{
            Transform3D{ .position = .init(ox + room / 2, 0.8, oz + room / 2) },
            fx.MeshInstance3D{},
            fx.PrimitiveMesh3D{ .shape = .sphere, .radius = 0.6, .segments = 96, .rings = 48 },
            fx.Material3D{ .material = ball },
            Spin{ .speed = 0.5 },
        });
        for (0..100) |k| {
            const s = between(0.03, 0.08);
            const y = if (k % 2 == 0) s / 2 else between(0.3, 1.9);
            const at: Vec3 = .init(ox + between(0.3, room - 0.3), y, oz + between(0.3, room - 0.3));
            // Each a mesh of its own, as a level's many small things are:
            // its size made into the mesh, not a scale of the one box.
            if (unique) {
                _ = try app.world.spawnWith(.{
                    Transform3D{ .position = at },
                    fx.MeshInstance3D{},
                    fx.PrimitiveMesh3D{ .shape = .box, .size = .init(s, s * between(0.5, 1.5), s) },
                    fx.Material3D{ .material = bits[k % bits.len] },
                });
            } else _ = try box(app, at, .splat(s), bits[k % bits.len]);
        }
        // A lamp a room.
        _ = try app.world.spawnWith(.{ Transform3D{ .position = .init(ox + room / 2, wall_height - 0.3, oz + room / 2) }, fx.PointLight3D{ .energy = 1.5, .range = 6, .bake = .none } });
    };

    var sun: Transform3D = .{};
    sun.lookAt(.init(-0.4, -1, -0.6), .unit_y);
    _ = try app.world.spawnWith(.{ sun, fx.DirectionalLight3D{ .energy = 0.6, .shadow = true } });
    _ = try app.world.spawnWith(.{ fx.Environment{ .ambient_color = .hex(0x30343A), .ambient_energy = 1 } });
    _ = try app.world.spawnWith(.{ Transform3D.at(room / 2, 1.7, room / 2), fx.Camera3D{ .fov = std.math.degreesToRadians(70.0), .current = true, .far = 400 }, Walk{} });
}

fn spin(app: *App) !void {
    var it = try fx.ecs.Query(.{ Transform3D, Spin }).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(Transform3D), chunk.slice(Spin)) |*place, turn| place.rotateY(turn.speed * app.time.delta);
    }
}

/// Along the building's middle row, turning to look down the rooms on each
/// side and, every while, back along the whole of it: a frame's worth of
/// way each frame, so every run sees the same.
fn walk(app: *App) !void {
    var it = try fx.ecs.Query(.{ Transform3D, Walk }).over(&app.world);
    const span = @as(f32, @floatFromInt(rooms())) * room;
    while (it.next()) |chunk| {
        for (chunk.slice(Transform3D), chunk.slice(Walk)) |*place, *step| {
            step.frames += 1;
            const t = @as(f32, @floatFromInt(step.frames)) / 60.0;
            const x = @mod(t * 2.0, span - 2) + 1;
            // Down the middle of a row of rooms: through the doorways in
            // the middle of their walls.
            const row = @floor(@as(f32, @floatFromInt(rooms())) / 2) * room + room / 2;
            place.position = .init(x, 1.7, row);
            const turn = t * 0.6;
            place.lookAt(place.position.add(.init(@cos(turn), -0.05, @sin(turn))), .unit_y);
        }
    }
}

fn culling(app: *App) void {
    const said = env("FLUXION_STRESS_CULL") orelse "all";
    const all = std.mem.eql(u8, said, "all");
    const has = struct {
        fn f(list: []const u8, name: []const u8) bool {
            var parts = std.mem.splitScalar(u8, list, ',');
            while (parts.next()) |part| if (std.mem.eql(u8, std.mem.trim(u8, part, " "), name)) return true;
            return false;
        }
    }.f;
    app.renderer3d.culling_override = .{
        .tree = all or has(said, "tree"),
        .small_pixels = if (all or has(said, "small")) 2 else 0,
        .occlusion = all or has(said, "occlusion"),
        .merge = all or has(said, "merge"),
    };
}

pub fn main(init: std.process.Init) !void {
    const gpa = init.gpa;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), init.io, &buffer);
    const out = &stdout.interface;

    const flags = try App.parseFlags(App.Flags, try init.minimal.args.toSlice(init.arena.allocator()));
    var options = flags.apply(.{
        .title = "Stress - Fluxion Engine",
        .width = 1280,
        .height = 720,
        .clear_color = .hex(0x101418),
        .io = init.io,
        .quit_key = .escape,
    });
    if (env("FLUXION_STRESS_HEADLESS") != null) {
        options.headless = true;
        options.backend = .none;
    }
    const app = App.create(gpa, options) catch |err| switch (err) {
        error.NoDisplay => {
            try out.print("no display, so nothing to show\n", .{});
            try out.flush();
            return;
        },
        else => return err,
    };
    defer app.destroy();
    culling(app);
    try out.print("{f}, {d} rooms a side, culling {s}\n", .{ app.device.info(), rooms(), env("FLUXION_STRESS_CULL") orelse "all" });
    try out.flush();

    try app.registerComponents(.{ Spin, Walk });
    try app.addSystem(.startup, "spawn", spawn);
    try app.addSystem(.update, "spin", spin);
    try app.addSystem(.update, "walk", walk);
    try app.addSystem(.update, "measure", measure);
    app.run() catch |err| {
        if (app.schedule.failed) |failure| try out.print("{f}\n", .{failure});
        try out.flush();
        return err;
    };
    const drew = app.renderer3d.last_frame;
    try out.print("last frame: {d} meshes drawn, {d} draw calls, {d} triangles, {d} left out\n", .{ drew.meshes, drew.draw_calls, drew.triangles, drew.culled });
    if (measured > 0) {
        const n: f64 = @floatFromInt(measured);
        try out.print("a frame's draw, part by part:", .{});
        for (Totals.part_names, parts_ns) |name, ns| try out.print(" {s} {d:.2} ms", .{ name, @as(f64, @floatFromInt(ns)) / n / 1e6 });
        try out.print("\na frame left out {d:.0} too small and {d:.0} hidden, behind {d:.1} walls drawn; drew {d:.1} batches of {d:.0} meshes\n", .{
            @as(f64, @floatFromInt(left_small)) / n,
            @as(f64, @floatFromInt(left_hidden)) / n,
            @as(f64, @floatFromInt(occluders)) / n,
            @as(f64, @floatFromInt(batches)) / n,
            @as(f64, @floatFromInt(merged)) / n,
        });
    }
    if (flags.capture) |path| try app.saveCapture(path);
    try out.flush();
}
