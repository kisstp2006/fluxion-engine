// SPDX-License-Identifier: MIT OR Apache-2.0

//! What a shadow has to get right, set out where it can be measured: a box
//! standing on the floor, a can-sized cylinder, a thin pole, a ball, a box
//! turned on its corner, a row of small boxes on the edge between two faces
//! of a point light's cube, a thin plate held up aslant, and a box going
//! round - under one light that casts a shadow, seen from one place.
//!
//! ```bash
//! zig build example-shadows -- --frames 120 --capture point.png
//! FLUXION_SHADOW_LIGHT=spot zig build example-shadows -- --frames 120 --capture spot.png
//! FLUXION_SHADOW_LIGHT=sun FLUXION_SHADOW_FILTER=hard zig build example-shadows -- --backend vulkan
//! ```
//!
//! `FLUXION_SHADOW_LIGHT` is `point` (the default), `spot`, `sun` or `all`.
//! `FLUXION_SHADOW_FILTER` is `hard`, `soft_low`, `soft_medium` (the
//! default) or `soft_high`; `FLUXION_SHADOW_ATLAS` the atlas's side, 1024
//! to 8192; `FLUXION_SHADOW_BIAS` and `FLUXION_SHADOW_NORMAL_BIAS` the
//! light's own, in its shadow's texels; `FLUXION_SHADOW_MOVE` sets the
//! lamp moving too.
//!
//! While it runs, F1 steps through the 3D layer's debug views - the parts
//! of the light, the shadows' atlas, what each surface is - F2 turns the
//! shadows off and on, F3 lights it by each light alone in turn, and F4
//! turns the light from everywhere off and on. See `render/debug3d.zig`.
//!
//! At the end it prints where on the picture the floor is beside the
//! standing box's foot, a centimetre at a time away from it on the side its
//! shadow falls: a tool reads the picture there to see whether the shadow
//! starts where the box stands, or a gap of light comes first.
//! `FLUXION_SHADOW_VIEW=top` looks straight down on that box, so all of
//! its foot is in sight.

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Transform3D = fx.Transform3D;
const Vec3 = fx.math.Vec3;

fn env(name: [*:0]const u8) ?[]const u8 {
    const said = std.c.getenv(name) orelse return null;
    return std.mem.span(said);
}

fn number(name: [*:0]const u8, default: f32) f32 {
    const said = env(name) orelse return default;
    return std.fmt.parseFloat(f32, said) catch default;
}

const Light = enum { point, spot, sun, all };

fn light() Light {
    return std.meta.stringToEnum(Light, env("FLUXION_SHADOW_LIGHT") orelse "point") orelse .point;
}

/// Goes round the middle at `speed`, `radius` out.
const Round = extern struct { speed: f32 = 0.6, radius: f32 = 1.6, height: f32 = 0.2, angle: f32 = 0 };

/// The camera, for the end's report.
var camera: fx.Entity = .none;

/// The lamp, for going round.
var lamp: fx.Entity = .none;

/// Where the point light hangs, and the spot light and the sun shine from.
const point_at: Vec3 = .init(0, 2.5, 0.5);

fn shape(app: *App, at: Transform3D, made: fx.PrimitiveMesh3D, look: fx.MaterialHandle) !fx.Entity {
    return app.world.spawnWith(.{ at, fx.MeshInstance3D{}, made, fx.Material3D{ .material = look } });
}

fn spawn(app: *App) !void {
    const floor = try app.addMaterial("floor", .{ .albedo_color = .hex(0x9A9A9A), .roughness = 0.9 });
    const white = try app.addMaterial("white", .{ .albedo_color = .hex(0xE8E8E8), .roughness = 0.6 });
    const red = try app.addMaterial("red", .{ .albedo_color = .hex(0xC84040), .roughness = 0.5 });
    const green = try app.addMaterial("green", .{ .albedo_color = .hex(0x40A050), .roughness = 0.4 });
    const both = try app.addMaterial("plate", .{ .albedo_color = .hex(0x4070C8), .cull = .disabled });

    // The floor: its top at nought.
    _ = try shape(app, .at(0, -0.1, 0), .{ .size = .init(30, 0.2, 30) }, floor);
    // A box standing on it: its shadow must start at its foot.
    _ = try shape(app, .at(1.0, 0.25, 0), .{ .size = .splat(0.5) }, white);
    // A can, twelve centimetres high, on the floor.
    _ = try shape(app, .at(-0.5, 0.06, 0.3), .{ .shape = .cylinder, .radius = 0.033, .height = 0.12 }, green);
    // A pole two centimetres thick.
    _ = try shape(app, .at(-1.2, 0.75, -0.6), .{ .shape = .cylinder, .radius = 0.01, .height = 1.5 }, white);
    // A ball resting on the floor.
    _ = try shape(app, .at(0.2, 0.3, -1.2), .{ .shape = .sphere, .radius = 0.3 }, red);
    // A box turned on the floor, and one stood on its corner.
    var turned: Transform3D = .at(-1.4, 0.2, 0.9);
    turned.rotateY(std.math.pi / 4.0);
    _ = try shape(app, turned, .{ .size = .splat(0.4) }, white);
    var corner: Transform3D = .at(-0.2, 0.9, 1.4);
    corner.rotateX(0.6);
    corner.rotateZ(0.6);
    _ = try shape(app, corner, .{ .size = .splat(0.3) }, red);
    // Small boxes along the edge between the point light's face looking
    // down and the one looking along x: half on each side.
    for (0..7) |k| {
        const x = 2.1 + @as(f32, @floatFromInt(k)) * 0.12;
        _ = try shape(app, .at(x, 0.04, 0.5), .{ .size = .splat(0.08) }, white);
    }
    // A thin plate held up aslant, drawn on both sides: its shadow, and
    // none of its own on itself.
    var plate: Transform3D = .at(0.6, 0.6, 1.2);
    plate.rotateX(0.5);
    _ = try shape(app, plate, .{ .size = .init(0.6, 0.01, 0.6) }, both);
    // A box going round: its shadow follows it.
    _ = try app.world.spawnWith(.{ Transform3D.at(1.6, 0.2, 0), fx.MeshInstance3D{}, fx.PrimitiveMesh3D{ .size = .splat(0.25) }, fx.Material3D{ .material = red }, Round{} });

    const which = light();
    const bias = number("FLUXION_SHADOW_BIAS", 1);
    const normal_bias = number("FLUXION_SHADOW_NORMAL_BIAS", 1.5);
    if (which == .point or which == .all) {
        lamp = try app.world.spawnWith(.{ Transform3D{ .position = point_at }, fx.PointLight3D{ .energy = 3, .range = 8, .shadow = true, .shadow_bias = bias, .shadow_normal_bias = normal_bias, .bake = .none } });
    }
    if (which == .point or which == .all) lights[0] = lamp;
    if (which == .spot or which == .all) {
        var aim: Transform3D = .at(-1.5, 3.5, 2.5);
        aim.lookAt(.init(0.3, 0, 0), .unit_y);
        const spot = try app.world.spawnWith(.{ aim, fx.SpotLight3D{ .energy = 4, .range = 9, .angle = std.math.degreesToRadians(40.0), .shadow = true, .shadow_bias = bias, .shadow_normal_bias = normal_bias, .bake = .none } });
        if (lamp.isNone()) lamp = spot;
        lights[1] = spot;
    }
    if (which == .sun or which == .all) {
        var sun: Transform3D = .{};
        sun.lookAt(.init(-0.5, -1, -0.35), .unit_y);
        lights[2] = try app.world.spawnWith(.{ sun, fx.DirectionalLight3D{ .energy = if (which == .all) 0.5 else 1.5, .shadow = true, .shadow_bias = bias, .shadow_normal_bias = normal_bias } });
    }
    _ = try app.world.spawnWith(.{fx.Environment{ .ambient_color = .hex(0x404850), .ambient_energy = 0.25 }});
    // From the side, as a game sees it - or with `FLUXION_SHADOW_VIEW=top`
    // straight down on the standing box, every foot of it in sight.
    const top = std.mem.eql(u8, env("FLUXION_SHADOW_VIEW") orelse "", "top");
    // `FLUXION_SHADOW_TOP_AT=x,z,size` looks down elsewhere, that many
    // metres across.
    var over: [3]f32 = .{ 1.0, 0, 1.5 };
    if (env("FLUXION_SHADOW_TOP_AT")) |said| {
        var parts = std.mem.splitScalar(u8, said, ',');
        for (&over) |*v| v.* = std.fmt.parseFloat(f32, parts.next() orelse break) catch v.*;
    }
    var eye: Transform3D = if (top) .at(over[0], 3.0, over[1] + 0.001) else .at(0.3, 2.2, 4.5);
    eye.lookAt(if (top) .init(over[0], 0, over[1]) else .init(0.4, 0, 0), if (top) .init(0, 0, -1) else .unit_y);
    // Straight down it sees as a plan does, so the box's sides hide none
    // of the floor at its foot.
    camera = try app.world.spawnWith(.{ eye, fx.Camera3D{ .projection = if (top) .orthogonal else .perspective, .size = over[2], .fov = std.math.degreesToRadians(60.0), .current = true, .near = 0.05, .far = 60 } });
}

/// Frames gone, for the lamp's way.
var frames: u32 = 0;

/// The lights, for lighting it by each alone.
var lights: [3]fx.Entity = @splat(.none);
var isolated: usize = lights.len;

/// The debug keys: see the top.
fn keys(app: *App) !void {
    if (app.keyJustPressed(.f1)) {
        app.setDebugView3D(app.debugView3D().next());
        std.log.info("debug view: {t}", .{app.debugView3D()});
    }
    if (app.keyJustPressed(.f2)) app.setEffect3D(.shadows, !app.effect3D(.shadows));
    if (app.keyJustPressed(.f4)) app.setEffect3D(.indirect_light, !app.effect3D(.indirect_light));
    if (app.keyJustPressed(.f3)) {
        // The next light there is, and after the last, all of them.
        var next = isolated;
        while (true) {
            next = if (next >= lights.len) 0 else next + 1;
            if (next >= lights.len or !lights[next].isNone()) break;
        }
        isolated = next;
        app.isolateLight3D(if (next < lights.len) lights[next] else .none);
    }
}

/// One fixed step a frame, so a capture is the same every run.
fn move(app: *App) !void {
    frames += 1;
    var it = try fx.ecs.Query(.{ Transform3D, Round }).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(Transform3D), chunk.slice(Round)) |*place, *round| {
            round.angle += round.speed / 60.0;
            place.position = .init(@cos(round.angle) * round.radius, round.height, @sin(round.angle) * round.radius);
        }
    }
    if (env("FLUXION_SHADOW_MOVE") != null and !lamp.isNone()) {
        const place = app.world.get(lamp, Transform3D) orelse return;
        const t = @as(f32, @floatFromInt(frames)) / 60.0;
        place.position = point_at.add(.init(@sin(t) * 0.8, 0, @cos(t) * 0.4 - 0.4));
    }
}

pub fn main(init: std.process.Init) !void {
    const gpa = init.gpa;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), init.io, &buffer);
    const out = &stdout.interface;

    const flags = try App.parseFlags(App.Flags, try init.minimal.args.toSlice(init.arena.allocator()));
    const app = App.create(gpa, flags.apply(.{
        .title = "Shadows - Fluxion Engine",
        .width = 1280,
        .height = 720,
        .clear_color = .hex(0x101418),
        .io = init.io,
        .quit_key = .escape,
    })) catch |err| switch (err) {
        error.NoDisplay => {
            try out.print("no display, so nothing to show\n", .{});
            try out.flush();
            return;
        },
        else => return err,
    };
    defer app.destroy();
    if (env("FLUXION_SHADOW_FILTER")) |said| if (std.meta.stringToEnum(fx.Project.Rendering.ShadowFilter, said)) |filter| app.setShadowFilter(filter);
    if (env("FLUXION_SHADOW_ATLAS")) |said| {
        const side = std.fmt.parseInt(u32, said, 10) catch 4096;
        app.setShadowAtlasSize(switch (side) {
            1024 => .x1024,
            2048 => .x2048,
            8192 => .x8192,
            else => .x4096,
        });
    }
    try out.print("{f}, {s} light\n", .{ app.device.info(), @tagName(light()) });
    try out.flush();

    try app.registerComponents(.{Round});
    try app.addSystem(.startup, "spawn", spawn);
    try app.addSystem(.update, "move", move);
    try app.addSystem(.update, "keys", keys);
    app.run() catch |err| {
        if (app.schedule.failed) |failure| try out.print("{f}\n", .{failure});
        try out.flush();
        return err;
    };
    if (flags.capture) |path| try app.saveCapture(path);
    // The floor beside the standing box's foot, on the side its shadow
    // falls - away from the lamps, which shine from the left; toward the
    // left for the sun, which shines from the right - half a centimetre
    // out, then a centimetre at a time, in the picture's pixels.
    try out.print("foot", .{});
    const sun_only = light() == .sun;
    for (0..21) |cm| {
        const out_by = 0.005 + @as(f32, @floatFromInt(cm)) * 0.01;
        const at: Vec3 = if (sun_only) .init(0.75 - out_by, 0, -0.1) else .init(1.25 + out_by, 0, -0.125);
        if (app.unprojectPosition(camera, at)) |p| try out.print(" {d:.1},{d:.1}", .{ p.x, p.y });
    }
    try out.print("\n", .{});
    const drew = app.renderer3d.last_frame;
    try out.print("last frame: {d} meshes, {d} draw calls, {d} shadow views drawn\n", .{ drew.meshes, drew.draw_calls, drew.shadow_views_drawn });
    try out.flush();
}
