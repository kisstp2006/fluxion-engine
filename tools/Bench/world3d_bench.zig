// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the C# 3D world bench (tools/Bench/Fluxion.World3D.Bench) measures of
//! 3D physics and navigation, done by this engine on the same scene: frames
//! of boxes falling into a pile, rays cast down onto it, a level of pillars
//! baked into a navigation mesh, ways found across it, and frames of agents
//! following their ways and keeping out of each other's. Each case is the best
//! of several runs.
//!
//! zig build bench-3d -Doptimize=ReleaseFast

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Entity = fx.Entity;
const Vec3 = fx.math.Vec3;
const Transform3D = fx.Transform3D;
const RigidBody3D = fx.RigidBody3D;
const Collider3D = fx.Collider3D;
const NavigationRegion3D = fx.NavigationRegion3D;
const NavigationAgent3D = fx.NavigationAgent3D;
const Parent = fx.Parent;

const step_seconds: f32 = 1.0 / 60.0;
const runs = 3;
const box_side = 8;
const box_count = box_side * box_side * box_side;
const box_half: f32 = 0.25;
const box_spacing: f32 = 0.6;
const falling_warm_up = 60;
const falling_frames = 240;
const settling_frames = 300;
const ray_side = 100;
const ray_count = ray_side * ray_side;
const level_half: f32 = 20;
const pillar_side = 8;
const pillar_spacing: f32 = 4;
const bakes = 5;
const path_count = 1_000;
const agent_side = 8;
const agent_count = agent_side * agent_side;
const agent_speed: f32 = 3;
const agent_warm_up = 60;
const agent_frames = 600;

fn since(io: std.Io, began: std.Io.Timestamp) f64 {
    return @floatFromInt(began.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds);
}

fn headlessApp(gpa: std.mem.Allocator, io: std.Io) !*App {
    const app = try App.create(gpa, .{ .headless = true, .io = io, .frame_time = step_seconds });
    app.time.source = .{ .fixed = step_seconds };
    return app;
}

/// A floor forty across, and boxes eight by eight by eight above it.
fn pile(app: *App) !void {
    _ = try app.world.spawnWith(.{ Transform3D.at(0, -0.5, 0), Collider3D.box(.init(level_half, 0.5, level_half)) });
    const start = -box_spacing * (box_side - 1) / 2.0;
    for (0..box_side) |y| for (0..box_side) |z| for (0..box_side) |x| {
        const at = Vec3.init(start + box_spacing * @as(f32, @floatFromInt(x)), 1 + box_spacing * @as(f32, @floatFromInt(y)), start + box_spacing * @as(f32, @floatFromInt(z)));
        _ = try app.world.spawnWith(.{ Transform3D.at(at.x, at.y, at.z), RigidBody3D{}, Collider3D.box(.init(box_half, box_half, box_half)) });
    };
}

/// A region with the floor and eight by eight pillars hanging from it.
fn level(app: *App) !Entity {
    const region = try app.world.spawnWith(.{ Transform3D{}, NavigationRegion3D{} });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, -0.5, 0), Collider3D.box(.init(level_half, 0.5, level_half)), Parent.of(region) });
    for (0..pillar_side) |z| for (0..pillar_side) |x| {
        const px = pillarAt(x);
        const pz = pillarAt(z);
        _ = try app.world.spawnWith(.{ Transform3D.at(px, 1.5, pz), Collider3D.box(.init(0.5, 1.5, 0.5)), Parent.of(region) });
    };
    return region;
}

fn pillarAt(index: usize) f32 {
    return -14 + pillar_spacing * @as(f32, @floatFromInt(index));
}

/// The ends of the way asked for the `index`th time: across the level, from a
/// different place along its sides each time.
fn wayEnds(index: usize) [2]Vec3 {
    const along = @as(f32, @floatFromInt(index % 37)) / 36 * 32 - 16;
    return .{ .init(-18, 0, along), .init(18, 0, -along * 0.5) };
}

pub fn main(init: std.process.Init) !void {
    const gpa = std.heap.smp_allocator;
    const io = init.io;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    // Boxes falling into a pile, and rays cast down onto it.
    var best_falling: f64 = std.math.floatMax(f64);
    var best_ray: f64 = std.math.floatMax(f64);
    var hits: usize = 0;
    for (0..runs) |_| {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        try pile(app);
        for (0..falling_warm_up) |_| _ = try app.step();
        var began = std.Io.Timestamp.now(io, .awake);
        for (0..falling_frames) |_| _ = try app.step();
        best_falling = @min(best_falling, since(io, began) / falling_frames);
        for (0..settling_frames) |_| _ = try app.step();
        hits = 0;
        began = std.Io.Timestamp.now(io, .awake);
        for (0..ray_side) |z| for (0..ray_side) |x| {
            const rx = @as(f32, @floatFromInt(x)) / ray_side * 6 - 3;
            const rz = @as(f32, @floatFromInt(z)) / ray_side * 6 - 3;
            if (app.castRay3D(.init(rx, 20, rz), .init(rx, -5, rz), 0xffff_ffff, false) != null) hits += 1;
        };
        best_ray = @min(best_ray, since(io, began) / ray_count);
    }
    try out.print("a frame of {d} boxes falling into a pile:  {d:10.1} ns\n", .{ box_count, best_falling });
    try out.print("a ray cast down onto the pile:             {d:10.1} ns  ({d} hit)\n", .{ best_ray, hits });

    // The level baked, ways across it, and agents walking them.
    var best_bake: f64 = std.math.floatMax(f64);
    var best_path: f64 = std.math.floatMax(f64);
    var best_agents: f64 = std.math.floatMax(f64);
    var corners: usize = 0;
    for (0..runs) |_| {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        const region = try level(app);
        _ = try app.step();
        for (0..bakes) |_| {
            const began = std.Io.Timestamp.now(io, .awake);
            try app.bakeNavigationMesh(region, null);
            best_bake = @min(best_bake, since(io, began));
        }
        corners = 0;
        var began = std.Io.Timestamp.now(io, .awake);
        for (0..path_count) |index| {
            const ends = wayEnds(index);
            corners += (try app.navigationPath(ends[0], ends[1])).len;
        }
        best_path = @min(best_path, since(io, began) / path_count);

        var agents: [agent_count]Entity = undefined;
        for (&agents, 0..) |*agent, index| {
            const x = pillarAt(index % agent_side) + pillar_spacing / 2 - 0.5;
            const z = pillarAt(index / agent_side) + pillar_spacing / 2 - 0.5;
            agent.* = try app.world.spawnWith(.{
                Transform3D.at(x, 0, z),
                NavigationAgent3D{ .target_position = .init(-x, 0, -z), .avoidance_enabled = true, .radius = 0.4, .max_speed = agent_speed },
            });
        }
        for (0..agent_warm_up) |_| try walk(app, &agents);
        began = std.Io.Timestamp.now(io, .awake);
        for (0..agent_frames) |_| try walk(app, &agents);
        best_agents = @min(best_agents, since(io, began) / agent_frames);
    }
    try out.print("the level of {d} pillars baked:            {d:10.1} ns\n", .{ pillar_side * pillar_side, best_bake });
    try out.print("a way across it:                           {d:10.1} ns  ({d} corners)\n", .{ best_path, corners });
    try out.print("a frame of {d} agents walking, avoiding:    {d:10.1} ns\n", .{ agent_count, best_agents });
}

/// Each agent heads for the next corner of its way at walking pace, turning
/// back where it finished, and the frame is stepped.
fn walk(app: *App, agents: []const Entity) !void {
    for (agents) |agent| {
        const placed = app.world.get(agent, Transform3D).?;
        if (app.isNavigationFinished(agent)) {
            const wanted = app.world.get(agent, NavigationAgent3D).?;
            wanted.target_position = .init(-wanted.target_position.x, 0, -wanted.target_position.z);
        }
        const next = try app.nextPathPosition(agent);
        var toward = next.sub(placed.position);
        toward.y = 0;
        const length = toward.len();
        const velocity = if (length > 1e-4) toward.scale(agent_speed / length) else Vec3.zero;
        try app.setAgentVelocity(agent, velocity);
        placed.position = placed.position.add(velocity.scale(step_seconds));
    }
    _ = try app.step();
}
