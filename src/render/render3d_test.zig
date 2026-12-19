// SPDX-License-Identifier: MIT OR Apache-2.0

//! The 3D layer through a whole app, headless: what a camera sees drawn,
//! what it does not left out, meshes of one kind drawn together, a render
//! view's own camera, meshes made in code and by their numbers, what casts
//! a shadow, and the components through a scene.

const std = @import("std");
const testing = std.testing;

const App = @import("../App.zig");
const components = @import("../scene/components.zig");
const Appearance = @import("../scene/inherited.zig").Appearance;
const mesh = @import("mesh.zig");
const scene = @import("../scene/scene.zig");

const Transform3D = components.Transform3D;
const MeshInstance3D = components.MeshInstance3D;
const PrimitiveMesh3D = components.PrimitiveMesh3D;
const Material3D = components.Material3D;
const Camera3D = components.Camera3D;
const DirectionalLight3D = components.DirectionalLight3D;
const AreaLight3D = components.AreaLight3D;
const PointLight3D = components.PointLight3D;
const SpotLight3D = components.SpotLight3D;
const Environment = components.Environment;
const Sky3D = components.Sky3D;
const RenderView = components.RenderView;
const renderer3d = @import("renderer3d.zig");
const debug3d = @import("debug3d.zig");
const helpers = @import("../test_helpers.zig");
const Assets = @import("../assets/assets.zig");
const image = @import("fluxion_image");

fn headless() !*App {
    return App.create(testing.allocator, .{ .headless = true, .width = 64, .height = 64, .io = testing.io });
}

/// A camera at `z` five, looking at the origin.
fn looking(app: *App) !@import("fluxion_ecs").Entity {
    var eye: Transform3D = .at(0, 0, 5);
    eye.lookAt(.zero, .unit_y);
    return app.world.spawnWith(.{ eye, Camera3D{} });
}

fn boxAt(app: *App, x: f32, y: f32, z: f32) !@import("fluxion_ecs").Entity {
    return app.world.spawnWith(.{ Transform3D.at(x, y, z), MeshInstance3D{}, PrimitiveMesh3D{} });
}

test "a script turns a material's glow down and its colour by name, as a sign is lit" {
    const app = try headless();
    defer app.destroy();
    const sign = try app.addMaterial("sign.mat3d", .{ .emission = .white, .emission_energy = 2 });
    try app.setMaterialNumber("sign.mat3d", "emission_energy", 0);
    try testing.expectEqual(@as(f32, 0), app.materialOf(sign).?.emission_energy);
    var path: []const u8 = "sign.mat3d";
    var field: []const u8 = "emission_energy";
    var value: f32 = 3.5;
    try app.callNamed("setMaterialNumber", &.{ .of(&path), .of(&field), .of(&value) }, null);
    var read: f32 = 0;
    try app.callNamed("materialNumber", &.{ .of(&path), .of(&field) }, .of(&read));
    try testing.expectEqual(@as(f32, 3.5), read);
    try app.setMaterialColor("sign.mat3d", "emission", .{ .r = 1, .g = 0.5, .b = 0, .a = 1 });
    try testing.expectEqual(@as(f32, 0.5), app.materialOf(sign).?.emission.g);
    try testing.expectError(error.NoSuchNumber, app.setMaterialNumber("sign.mat3d", "albedo_color", 1));
    try testing.expectError(error.NoSuchColor, app.setMaterialColor("sign.mat3d", "roughness", .white));
}

test "the boxes a camera sees are drawn together, and one behind it is left out" {
    const app = try headless();
    defer app.destroy();
    // Nothing 3D, no camera: the 3D layer draws nothing.
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.drawn);

    const camera = try looking(app);
    _ = try boxAt(app, 1, 0, 0);
    _ = try boxAt(app, -1, 0, 0);
    _ = try boxAt(app, 0, 0, 20);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 3), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.culled);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.draw_calls);

    // Another shape, both sides drawn, and see-through: a draw each.
    const ball = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), MeshInstance3D{}, PrimitiveMesh3D{ .shape = .sphere } });
    const sheet = try app.addMaterial("sheet", .{ .cull = .disabled });
    const glass = try app.addMaterial("glass", .{ .transparency = .alpha, .albedo_color = .{ .r = 1, .g = 1, .b = 1, .a = 0.5 } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, -1, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = sheet } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 1), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = glass } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 6), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 4), app.renderer3d.draw_calls);

    // Hidden, or on a layer the camera does not see: not drawn.
    try app.world.add(ball, Appearance{ .visible = false });
    app.world.get(camera, Camera3D).?.cull_mask = 0b1;
    app.world.get(try boxAt(app, 0, 0, 0), MeshInstance3D).?.layers = 0b10;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 5), app.renderer3d.drawn);
}

test "particles mixed by alpha take the light where it is, unless unshaded; what adds gives its own" {
    const app = try headless();
    defer app.destroy();
    const Particles3D = components.Particles3D;
    _ = try looking(app);
    const burst: Particles3D = .{ .amount = 4, .explosiveness = 1, .lifetime = 5, .gravity = .zero };
    const dust = burst;
    var flame = burst;
    flame.unshaded = true;
    var sparks = burst;
    sparks.blend = .additive;
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 1), dust });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), flame });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, -1), sparks });
    app.time.source = .{ .fixed = 1.0 / 60.0 };
    _ = try app.step();
    const flat = &app.renderer3d.billboards.?;
    // The shader that lights them is made, and only for them.
    try testing.expect(flat.lit_module != null);
    var lit: u32 = 0;
    for (flat.batches.items) |batch| {
        if (batch.way.lit) lit += 1;
    }
    try testing.expectEqual(@as(usize, 3), flat.batches.items.len);
    try testing.expectEqual(@as(u32, 1), lit);
}

test "the 3D passes are made the first time anything 3D is drawn, and a debug view's variant only once one is on" {
    const app = try headless();
    defer app.destroy();
    try testing.expect(app.renderer3d.plains[0] == null);
    // A mesh with no camera to see it: nothing 3D drawn, nothing compiled.
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expect(app.renderer3d.plains[0] == null);
    try testing.expect(app.renderer3d.post == null);
    try testing.expect(app.renderer3d.reflections == null);

    _ = try looking(app);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expect(app.renderer3d.post != null);
    try testing.expect(app.renderer3d.sky_draw != null);
    try testing.expect(app.renderer3d.reflections != null);
    try testing.expect(app.renderer3d.plains[0].?.shown == null);

    // A debug view the shader draws: with the variant made for it.
    app.renderer3d.debug.view = .direct_light;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expect(app.renderer3d.plains[0].?.shown != null);
}

test "a mesh past its visibility range is not drawn, and every draw of a frame is counted together" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    // The camera is at z five: one box two metres off, one twenty.
    const near = try boxAt(app, 0, 0, 3);
    const far = try boxAt(app, 0, 0, -15);
    app.world.get(near, MeshInstance3D).?.visibility_range = 10;
    app.world.get(far, MeshInstance3D).?.visibility_range = 10;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.culled);
    // A box is twelve triangles; the frame's totals hold the draw's.
    try testing.expectEqual(@as(u64, 12), app.renderer3d.last_frame.triangles);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.last_frame.meshes);
    // Nought draws it however far.
    app.world.get(far, MeshInstance3D).?.visibility_range = 0;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);
}

test "a dense mesh far off is drawn at a coarser level, near it whole, and with no bias always whole" {
    // A picture as large as a screen's: on a small one a level is chosen
    // by what so few pixels show.
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 1920, .height = 1080, .io = testing.io });
    defer app.destroy();
    _ = try looking(app);
    var dense = try mesh.sphere(testing.allocator, 1, 64, 96);
    dense.lods = try @import("lods.zig").make(testing.allocator, dense.vertices, dense.indices, dense.surfaces, &.{});
    try testing.expect(dense.lods.len >= 2);
    const whole: u64 = dense.indices.len / 3;
    const handle = try app.addMesh("dense", dense);
    // Near - a metre from the camera - whole.
    const ball = try app.world.spawnWith(.{ Transform3D.at(0, 0, 3), MeshInstance3D{ .mesh = handle } });
    _ = try app.step();
    try testing.expectEqual(whole, app.renderer3d.last_frame.triangles);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.lod_levels[0]);
    // Far off: a coarser level, fewer triangles.
    app.world.get(ball, Transform3D).?.position.z = -300;
    _ = try app.step();
    try testing.expect(app.renderer3d.last_frame.triangles * 2 < whole);
    try testing.expectEqual(@as(u32, 0), app.renderer3d.lod_levels[0]);
    // With no bias, whole however far.
    app.world.get(ball, MeshInstance3D).?.lod_bias = 0;
    _ = try app.step();
    try testing.expectEqual(whole, app.renderer3d.last_frame.triangles);
}

test "the project's 3D scale draws the 3D world smaller than the picture it goes into, and stretches it to fill it" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var root_buffer: [128]u8 = undefined;
    const root = try std.mem.print(&root_buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    const Project = @import("../project/Project.zig");
    try Project.writeSettings(testing.allocator, testing.io, root, .{ .application = .{ .name = "Scaled" }, .rendering = .{ .scale_3d = 0.5 } });
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 64, .height = 64, .io = testing.io, .root = root });
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    const targets = app.renderer3d.post.?.targets.items;
    try testing.expectEqual(@as(usize, 1), targets.len);
    try testing.expectEqual(@as(u32, 32), targets[0].width);
    try testing.expectEqual(@as(u32, 32), targets[0].height);
    // Its depth is not the picture's size: nothing is tested against it.
    try testing.expect(app.renderer3d.last_depth == null);
}

test "a game changes the 3D world's scale, smoothing and shadows while it runs, over what the project says, from the next frame" {
    const Project = @import("../project/Project.zig");
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    var sun: Transform3D = .at(0, 10, 0);
    sun.lookAt(.init(1, 0, 0.5), .unit_y);
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true, .shadow_cascades = .two } });
    _ = try app.step();
    // The project's own - here a project with no file, so the defaults.
    const project: Project.Rendering = .{};
    try testing.expectEqual(project.msaa_3d, app.msaa3d());
    try testing.expectEqual(project.shadow_filter, app.shadowFilter());
    try testing.expectEqual(project.lod_threshold, app.lodThreshold());
    try testing.expectEqual(@as(f32, 1), app.scale3d());
    const limit = app.device.caps().limits.max_texture_2d;
    try testing.expectEqual(@min(project.shadow_atlas_size.pixels(), limit), app.renderer3d.atlas_size);
    try testing.expectEqual(@as(u32, 64), app.renderer3d.post.?.targets.items[0].width);

    app.setScale3d(0.5);
    app.setMsaa3d(.x4);
    app.setScreenSpaceAa(.fxaa);
    app.setShadowAtlasSize(.x1024);
    app.setShadowFilter(.hard);
    app.setLodThreshold(4);
    _ = try app.step();
    try testing.expectEqual(Project.Rendering.Msaa.x4, app.msaa3d());
    try testing.expectEqual(Project.Rendering.ScreenSpaceAa.fxaa, app.screenSpaceAa());
    try testing.expectEqual(Project.Rendering.ShadowAtlasSize.x1024, app.shadowAtlasSize());
    try testing.expectEqual(Project.Rendering.ShadowFilter.hard, app.shadowFilter());
    try testing.expectEqual(@as(f32, 4), app.lodThreshold());
    // The frame after is drawn with them: as many samples as the device
    // has of the four, the shadows' picture made again at its new side, and
    // a picture half as wide among those drawn into.
    try testing.expectEqual(app.renderer3d.post.?.samplesFor(4), app.renderer3d.samples);
    try testing.expectEqual(@min(@as(u32, 1024), limit), app.renderer3d.atlas_size);
    var half = false;
    for (app.renderer3d.post.?.targets.items) |target| half = half or target.width == 32;
    try testing.expect(half);
    // A scale out of reach is brought back into it, and nothing of the
    // project's is changed: its file would say what it said.
    app.setScale3d(9);
    try testing.expectEqual(@as(f32, 2), app.scale3d());
    app.setLodThreshold(-1);
    try testing.expectEqual(@as(f32, 0), app.lodThreshold());
    try testing.expect(app.project.settings == null);
}

test "with the depth drawn first, every solid surface's depth is drawn before its light, and a see-through one's is not" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var root_buffer: [128]u8 = undefined;
    const root = try std.mem.print(&root_buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    const Project = @import("../project/Project.zig");
    try Project.writeSettings(testing.allocator, testing.io, root, .{ .application = .{ .name = "Depth" }, .rendering = .{ .depth_prepass = true } });
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 64, .height = 64, .io = testing.io, .root = root });
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, -1, 0, 0);
    _ = try boxAt(app, 1, 0, 0);
    const glass = try app.addMaterial("glass", .{ .transparency = .alpha, .albedo_color = .rgba(1, 1, 1, 0.5) });
    const pane = try boxAt(app, 0, 0, 1);
    try app.world.add(pane, Material3D{ .material = glass });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 3), app.renderer3d.drawn);
    var solid: usize = 0;
    for (app.renderer3d.items.items) |item| {
        try testing.expectEqual(!item.transparent, item.depth_first);
        solid += @intFromBool(item.depth_first);
    }
    try testing.expectEqual(@as(usize, 2), solid);
}

test "a mesh made in code is drawn by its handle, and nothing once it is let go" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    const made = try app.addMesh("crate", try mesh.box(testing.allocator, .init(1, 1, 1)));
    try testing.expectEqual(made, app.findMesh("crate").?);
    try testing.expectEqual(@as(usize, 12), app.meshOf(made).?.triangleCount());
    _ = try app.world.spawnWith(.{ Transform3D{}, MeshInstance3D{ .mesh = made } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);

    app.unloadMesh(made);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.drawn);
}

test "a render view beside a 3D camera draws the 3D world into its picture" {
    const app = try headless();
    defer app.destroy();
    var eye: Transform3D = .at(0, 0, 5);
    eye.lookAt(.zero, .unit_y);
    const monitor = try app.world.spawnWith(.{ eye, Camera3D{}, RenderView{ .width = 32, .height = 24 } });
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    // The screen has no camera of its own: the view's is not the screen's.
    try testing.expect(app.currentCamera3D() == null);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expect(app.views.textureOf(monitor) != null);
}

test "a render view that keeps some of its last picture draws into a second one, and keeps showing its first" {
    const app = try headless();
    defer app.destroy();
    var eye: Transform3D = .at(0, 0, 5);
    eye.lookAt(.zero, .unit_y);
    const plain = try app.world.spawnWith(.{ eye, Camera3D{}, RenderView{ .width = 32, .height = 24 } });
    const smeared = try app.world.spawnWith(.{ eye, Camera3D{}, RenderView{ .width = 32, .height = 24, .persistence = 0.3 } });
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expect(app.views.textureOf(plain) != null);
    try testing.expect(app.views.fresh.get(plain) == null);
    const fresh = app.views.fresh.get(smeared).?;
    const shown = app.views.textureOf(smeared).?;
    try testing.expect(!std.meta.eql(fresh, shown));
    _ = try app.step();
    try testing.expect(std.meta.eql(shown, app.views.textureOf(smeared).?));

    // A view gone takes both with it.
    try app.despawnTree(smeared);
    _ = try app.step();
    try testing.expect(app.views.fresh.get(smeared) == null);
}

test "the lamps the camera sees are kept, nearest first, and a mesh is lit by those that reach it" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), PointLight3D{ .range = 5 } });
    // Too short to reach the box, but seen.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 3, 0), SpotLight3D{ .range = 2 } });
    // Hidden, dark, and behind the camera: none kept.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), PointLight3D{}, Appearance{ .visible = false } });
    _ = try app.world.spawnWith(.{ Transform3D.at(1, 0, 0), PointLight3D{ .energy = 0 } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 50), PointLight3D{ .range = 1 } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 2), app.renderer3d.lamps_kept);
    try testing.expectEqual([4]f32{ 0, -1, -1, -1 }, app.renderer3d.gathered.items[0].lights[0]);
    try testing.expectEqual([4]f32{ -1, -1, -1, -1 }, app.renderer3d.gathered.items[0].lights[1]);
}

test "a lamp that falls off with the distance says so to the shader, with its gloss" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), PointLight3D{ .range = 5, .falloff = .distance, .attenuation = 0, .specular = 0.25 } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.lamps_kept);
    const lamp = app.renderer3d.lamps.items[0];
    try testing.expectEqual(@as(f32, 1), lamp.falloff);
    try testing.expectEqual(@as(f32, 0.25), lamp.specular);
    // No power of the distance: kept as none, where one fading toward its
    // range by none would be made a little.
    try testing.expectEqual(@as(f32, 0), lamp.attenuation);
    // Counted from no nearer than its edge, as the lightmapper counts it.
    try testing.expectEqual(@as(f32, 0.05), lamp.near);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 1, 1), PointLight3D{ .range = 5, .falloff = .distance, .size = 0.5 } });
    _ = try app.step();
    var widest: f32 = 0;
    for (app.renderer3d.lamps.items) |held| widest = @max(widest, held.near);
    try testing.expectEqual(@as(f32, 0.25), widest);
}

test "an area light is its rectangle as its scale makes it, each point of it a share of its energy, and shines on one side of it" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    var placed: Transform3D = .at(0, 3, 0);
    placed.scale = .init(2, 1, 1);
    placed.lookAt(.zero, .unit_z);
    _ = try app.world.spawnWith(.{ placed, AreaLight3D{ .width = 1, .height = 0.5, .energy = 4, .range = 8, .specular = 0.25, .volumetric = 2, .shadow = true } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.lamps_kept);
    const lamp = app.renderer3d.lamps.items[0];
    try testing.expectEqual(@as(f32, 1), lamp.half_size[0]);
    try testing.expectEqual(@as(f32, 0.25), lamp.half_size[1]);
    // From afar a point of this energy: spread over a rectangle of one square
    // unit, by pi, as its light is counted over the sky.
    try testing.expectApproxEqAbs(@as(f32, 4 * std.math.pi), lamp.color[0], 0.001);
    // It has no cone, and falls by itself.
    try testing.expectEqual(@as(f32, -2), lamp.edge);
    try testing.expectEqual(@as(f32, 0), lamp.falloff);
    try testing.expectEqual(@as(f32, 0.25), lamp.specular);
    try testing.expect(lamp.air > 0);
    try testing.expectApproxEqAbs(@as(f32, -1), lamp.aim.y, 0.001);
    try testing.expectEqual(@as(f32, 1), lamp.shadow.?.size);
    // Its shadow sees the sides of a cube, and that over it none of what is
    // drawn, as nothing there is lit.
    const up_side = app.renderer3d.plan.views.items[2].seen;
    try testing.expectEqual(@as(usize, 6), app.renderer3d.plan.views.items.len);
    try testing.expect(!up_side);
}

test "a light that casts a shadow draws what it sees into the atlas: a spot one view, a point light six, a sun its cascades" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    // Under the spot light, but casting none, and laid over what is behind
    // it: neither is drawn into its view.
    _ = try app.world.spawnWith(.{ Transform3D.at(0.6, 0.5, 0), MeshInstance3D{ .cast_shadow = false }, PrimitiveMesh3D{} });
    const glass = try app.addMaterial("glass", .{ .transparency = .alpha });
    _ = try app.world.spawnWith(.{ Transform3D.at(-0.6, 0.5, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = glass } });
    // A light with none of its own takes no view.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 2, 2), PointLight3D{ .range = 6 } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.shadow_views);
    try testing.expect(app.renderer3d.atlas == null);

    var above: Transform3D = .at(0, 4, 0);
    above.lookAt(.zero, .unit_z);
    _ = try app.world.spawnWith(.{ above, SpotLight3D{ .range = 10, .shadow = true } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_views);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_casters);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_draws);
    try testing.expect(app.renderer3d.atlas != null);
    // Of the frame's two lamps, the block gives one a view.
    var shadowed: usize = 0;
    for (app.renderer3d.plan.block.lamps[0..2]) |lamp| {
        if (lamp[0] >= 0) shadowed += 1;
    }
    try testing.expectEqual(@as(usize, 1), shadowed);

    _ = try app.world.spawnWith(.{ Transform3D.at(3, 0.5, 0), PointLight3D{ .range = 5, .shadow = true } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1 + 6), app.renderer3d.shadow_views);

    var sun: Transform3D = .at(0, 10, 0);
    sun.lookAt(.init(1, 0, 0.5), .unit_y);
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true, .shadow_cascades = .two } });
    // Hidden, it casts nothing.
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true }, Appearance{ .visible = false } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 2 + 1 + 6), app.renderer3d.shadow_views);
    try testing.expectEqual(@as(f32, 2), app.renderer3d.plan.block.suns[0][1]);

    // A few frames with no light that casts one, and the atlas is let go.
    var it = try @import("fluxion_ecs").Query(.{SpotLight3D}).over(&app.world);
    while (it.next()) |chunk| for (chunk.slice(SpotLight3D)) |*light| {
        light.shadow = false;
    };
    var point = try @import("fluxion_ecs").Query(.{PointLight3D}).over(&app.world);
    while (point.next()) |chunk| for (chunk.slice(PointLight3D)) |*light| {
        light.shadow = false;
    };
    var suns = try @import("fluxion_ecs").Query(.{DirectionalLight3D}).over(&app.world);
    while (suns.next()) |chunk| for (chunk.slice(DirectionalLight3D)) |*light| {
        light.shadow = false;
    };
    for (0..5) |_| _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.shadow_views);
    try testing.expect(app.renderer3d.atlas == null);
}

test "a shadow is drawn again only where its light or what casts it changed" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    const box = try boxAt(app, 0, 0, 0);
    var above: Transform3D = .at(0, 4, 0);
    above.lookAt(.zero, .unit_z);
    const spot = try app.world.spawnWith(.{ above, SpotLight3D{ .range = 10, .shadow = true } });
    // Far from the box: its six views see nothing of it.
    _ = try app.world.spawnWith(.{ Transform3D.at(2.5, 0, 0), PointLight3D{ .range = 1.5, .shadow = true } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1 + 6), app.renderer3d.shadow_views);
    try testing.expectEqual(@as(u32, 1 + 6), app.renderer3d.shadow_views_drawn);

    // Nothing moved: nothing drawn.
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1 + 6), app.renderer3d.shadow_views);
    try testing.expectEqual(@as(u32, 0), app.renderer3d.shadow_views_drawn);

    // The box moves: the spot light's view is drawn again, the point light's not.
    app.world.get(box, Transform3D).?.position.x = 0.2;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_views_drawn);

    // The spot light turns: its view again.
    app.world.get(spot, SpotLight3D).?.angle = 0.6;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_views_drawn);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.shadow_views_drawn);
}

test "the first visible environment is the one drawn with" {
    const app = try headless();
    defer app.destroy();
    try testing.expect(renderer3d.environmentOf(app) == null);
    _ = try app.world.spawnWith(.{ Environment{ .tonemap = .filmic }, Appearance{ .visible = false } });
    _ = try app.world.spawnWith(.{Environment{ .tonemap = .aces, .fog = true }});
    try testing.expectEqual(Environment.Tonemap.aces, renderer3d.environmentOf(app).?.tonemap);
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    // Smoothed as the project says; a headless one says nothing.
    try testing.expectEqual(@as(u32, 1), app.renderer3d.samples);
}

test "screen effects draw the geometry pass first, and the screen's occlusion only for the world" {
    const app = try headless();
    defer app.destroy();
    // Temporal antialiasing - the default - draws it for itself.
    app.setScreenSpaceAa(.disabled);
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expect(!app.renderer3d.geometry_drawn);
    _ = try app.world.spawnWith(.{Environment{ .ssao = true, .ssao_light_affect = 0.4, .ssr = true, .sun_shafts = true }});
    _ = try app.step();
    try testing.expect(app.renderer3d.geometry_drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.geometry_draws);
    try testing.expect(app.renderer3d.screen_ao != null);
    try testing.expectEqual(@as(f32, 1), app.renderer3d.frame_data.ao_strength);
    // And on the lights' own light, as much as it says.
    try testing.expectEqual(@as(f32, 0.4), app.renderer3d.frame_data.ao_light);
}

test "a sky is drawn behind the world, and a hidden one is not" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    try testing.expect(!app.renderer3d.sky_drawn);
    const sky = try app.world.spawnWith(.{Sky3D{ .cloud_quality = .low }});
    _ = try app.step();
    try testing.expect(app.renderer3d.sky_drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try app.world.add(sky, Appearance{ .visible = false });
    _ = try app.step();
    try testing.expect(!app.renderer3d.sky_drawn);
}

test "a material's file that names no shading is PBR, and PBR is not written" {
    const app = try headless();
    defer app.destroy();
    const materials = @import("materials.zig");
    var old = try materials.read(app, "{ \"roughness\": 0.25 }", null);
    defer @import("shaders.zig").freeParams(app.gpa, &old.params);
    try testing.expectEqual(@import("shading.zig").Shading.pbr, old.material.shading);
    const text = try materials.write(app, testing.allocator, old.material, &.{});
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "shading") == null);
    try testing.expect(std.mem.find(u8, text, "roughness") != null);
}

test "a toon material draws with a shader of its own, its numbers in its block, and its line in the light's pass alone" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    const toon = try app.addMaterial("toon", .{ .shading = .toon, .toon = .{ .bands = 3, .outline = true, .outline_width = 4 } });
    const ball = try boxAt(app, 0, 0, 0);
    try app.world.add(ball, Material3D{ .material = toon });
    _ = try app.step();
    const renderer = &app.renderer3d;
    try testing.expect(renderer.plains[@intFromEnum(@import("shading.zig").Shading.toon)] != null);
    // The surface and its line.
    try testing.expectEqual(@as(usize, 2), renderer.items.items.len);
    var lines: usize = 0;
    for (renderer.items.items) |item| {
        try testing.expectEqual(@import("shading.zig").Program.toon, item.compiled.shading);
        if (item.outline) lines += 1;
    }
    try testing.expectEqual(@as(usize, 1), lines);
    const look = renderer.looks.items[renderer.items.items[0].look];
    try testing.expectEqual(@as(f32, 3), look.more[0][0]);
    try testing.expectEqual(@as(f32, 4), look.more[4][3]);
    // Nothing of it mirrors.
    try testing.expectEqual(@as(f32, 1), look.surface[1]);
    try testing.expectEqual(@as(f32, 0), look.facing[2]);

    // Saved and read, as its file says.
    const materials = @import("materials.zig");
    const text = try materials.write(app, testing.allocator, app.materialOf(toon).?.*, &.{});
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "\"shading\": \"toon\"") != null);
    var back = try materials.read(app, text, null);
    defer @import("shaders.zig").freeParams(app.gpa, &back.params);
    try testing.expectEqual(@as(f32, 3), back.material.toon.bands);
    try testing.expect(back.material.toon.outline);
}

test "a material naming a 3D shader draws with it, given its numbers by the material and by the mesh's entity" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    const waves = try app.addShader("waves.shader3d",
        \\uniform Look : 3 {
        \\    float speed = 1.0;
        \\}
        \\fragment {
        \\    EMISSION = vec3(sin(TIME * speed));
        \\}
    );
    try testing.expect(app.shaderOf(waves).?.is3D());
    try testing.expect(app.shaders.compiledOf(waves) == null);
    const surface = try app.addMaterial("waves", .{ .shader = waves });
    const one = try app.world.spawnWith(.{ Transform3D.at(-1, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = surface } });
    const two = try app.world.spawnWith(.{ Transform3D.at(1, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = surface } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);
    try testing.expect(app.renderer3d.items.items[0].compiled == app.shaders.compiled3DOf(waves).?);
    // The same numbers: one set, one draw.
    try testing.expectEqual(@as(usize, 1), app.renderer3d.param_sets.items.len);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.draw_calls);

    // The material's numbers are both meshes'; an entity's own, its alone.
    try app.setMaterialParam(surface, "speed", &.{3});
    var buffer: [16]f32 = undefined;
    try testing.expectEqualSlices(f32, &.{3}, app.shaderParamOrDefault(two, "speed", &buffer).?);
    try app.setShaderParam(one, "speed", &.{2});
    try testing.expectEqualSlices(f32, &.{2}, app.shaderParamOrDefault(one, "speed", &buffer).?);
    try testing.expectEqualSlices(f32, &.{3}, app.shaderParamOrDefault(two, "speed", &buffer).?);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 2), app.renderer3d.param_sets.items.len);
    try testing.expectEqual(@as(u32, 2), app.renderer3d.draw_calls);

    // One that does not compile draws as the engine's own.
    const broken = try app.addShader("broken.shader3d", "fragment { ALBEDO = 1; }");
    try testing.expect(!app.shaderOf(broken).?.works());
    app.world.get(one, Material3D).?.material = try app.addMaterial("broken", .{ .shader = broken });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);
    // The items are sorted by where their shaders are in memory, so either
    // one may come first.
    const items = app.renderer3d.items.items;
    const plain = &app.renderer3d.plains[0].?;
    const first_plain = items[0].compiled == plain;
    try testing.expect(items[if (first_plain) 0 else 1].compiled == plain);
    try testing.expect(items[if (first_plain) 1 else 0].compiled == app.shaders.compiled3DOf(waves).?);
}

test "a camera's ray and a point on the screen go through the game's pixels" {
    const app = try headless();
    defer app.destroy();
    const camera = try looking(app);
    _ = try app.step();
    try testing.expect(app.currentCamera3D().?.eql(camera));
    const middle: @import("fluxion_math").Vec2 = .init(32, 32);
    try testing.expect(app.projectRayNormal(camera, middle).?.approxEql(.init(0, 0, -1)));
    const seen = app.unprojectPosition(camera, .zero).?;
    try testing.expectApproxEqAbs(@as(f32, 32), seen.x, 1e-3);
    try testing.expect(app.isPositionBehind(camera, .init(0, 0, 9)));
    try testing.expect(app.projectPosition(camera, middle, 5).?.approxEql(.zero));
}

test "the 3D components keep what they hold through a scene round trip" {
    const source = try headless();
    defer source.destroy();
    var eye: Transform3D = .at(0, 2, 5);
    eye.lookAt(.zero, .unit_y);
    const camera = try source.world.spawnWith(.{ eye, Camera3D{ .fov = 1, .projection = .orthogonal, .current = true, .cull_mask = 0b101 } });
    try source.setName(camera, "eye");
    const pill = try source.world.spawnWith(.{
        Transform3D.at(1, 0, 0),
        MeshInstance3D{ .layers = 0b100, .cast_shadow = false },
        PrimitiveMesh3D{ .shape = .capsule, .radius = 0.25, .height = 1.5, .segments = 12 },
        Material3D{ .material = try source.addMaterial("blue", .{ .albedo_color = .hex(0x336699), .cull = .front }) },
    });
    try source.setName(pill, "pill");
    const sun = try source.world.spawnWith(.{ Transform3D{}, DirectionalLight3D{ .energy = 2 } });
    try source.setName(sun, "sun");
    const lamp = try source.world.spawnWith(.{ Transform3D{}, PointLight3D{ .range = 3, .attenuation = 2, .distance_fade = true, .distance_fade_begin = 8, .distance_fade_length = 4 } });
    try source.setName(lamp, "lamp");
    const spot = try source.world.spawnWith(.{ Transform3D{}, SpotLight3D{ .angle = 0.5, .angle_attenuation = 3, .distance_fade = true, .distance_fade_begin = 12, .distance_fade_length = 6 } });
    try source.setName(spot, "spot");
    const around = try source.world.spawnWith(.{Environment{ .background = .color, .tonemap = .aces, .fog = true, .fog_height = 2, .glow = true, .glow_threshold = 0.7 }});
    try source.setName(around, "around");
    const shiny = try source.world.spawnWith(.{ Transform3D{}, MeshInstance3D{}, Material3D{ .material = try source.addMaterial("shiny", .{ .metallic = 1, .roughness = 0.2 }) } });
    try source.setName(shiny, "shiny");
    try source.setShaderParam(shiny, "speed", &.{ 1, 2 });

    const text = try scene.write(source, testing.allocator, .{});
    defer testing.allocator.free(text);
    const copy = try headless();
    defer copy.destroy();
    // Made in code, as in the first: a scene names a material by its name.
    const blue = try copy.addMaterial("blue", .{});
    const shiny_material = try copy.addMaterial("shiny", .{});
    _ = try scene.read(copy, text, .{});

    const seen = copy.world.get(copy.find("eye").?, Camera3D).?;
    try testing.expectEqual(source.world.get(camera, Camera3D).?.*, seen.*);
    const back = copy.find("pill").?;
    try testing.expectEqual(source.world.get(pill, MeshInstance3D).?.*, copy.world.get(back, MeshInstance3D).?.*);
    try testing.expectEqual(source.world.get(pill, PrimitiveMesh3D).?.*, copy.world.get(back, PrimitiveMesh3D).?.*);
    try testing.expect(copy.world.get(back, Material3D).?.material.eql(blue));
    try testing.expectEqual(@as(f32, 2), copy.world.get(copy.find("sun").?, DirectionalLight3D).?.energy);
    try testing.expectEqual(source.world.get(lamp, PointLight3D).?.*, copy.world.get(copy.find("lamp").?, PointLight3D).?.*);
    try testing.expectEqual(source.world.get(spot, SpotLight3D).?.*, copy.world.get(copy.find("spot").?, SpotLight3D).?.*);
    try testing.expectEqual(source.world.get(around, Environment).?.*, copy.world.get(copy.find("around").?, Environment).?.*);
    const shiny_back = copy.find("shiny").?;
    try testing.expect(copy.world.get(shiny_back, Material3D).?.material.eql(shiny_material));
    try testing.expectEqualSlices(f32, &.{ 1, 2 }, copy.shader_params.get(shiny_back, "speed").?);
}

/// What an editor's inspector does each frame: the brick's picture in the
/// interface, by the texture it has as the frame is laid out.
const Thumbnail = struct {
    var brick: ?@import("../assets/assets.zig").TextureHandle = null;
    var slot: [1]@import("fluxion_rhi").Texture = undefined;

    fn declare(app: *App) anyerror!void {
        const held = app.assets.get(brick orelse return) orelse return;
        slot[0] = held.gpu;
        app.interface.textures = &slot;
        app.ui.empty(.{ .width = .fixed(16), .height = .fixed(16), .image = .{ .texture = 0 } });
    }
};

test "a picture the interface shows is given its chain of levels between frames, not between the layout and the draw" {
    var files: helpers.Files = try .init();
    defer files.tmp.cleanup();
    var path: [192]u8 = undefined;
    var pixels: [8 * 8 * 4]u8 = @splat(200);
    try image.png.writeFile(testing.allocator, testing.io, try std.mem.print(&path, "{s}/art/brick.png", .{try files.at()}), .{ .width = 8, .height = 8, .pixels = &pixels, .row_pitch = 8 * 4 }, .{});
    const app = try files.app();
    defer app.destroy();

    // An interface with a font, so it is drawn.
    app.interface.font = app.assets.loadSystemFont(.{ .atlas = 256 }) catch return error.SkipZigTest;
    const brick = try app.assets.loadTexture("res://art/brick.png", .{});
    Thumbnail.brick = brick;
    defer Thumbnail.brick = null;
    try app.addSystem(.ui, "thumbnail", Thumbnail.declare);
    const surface = try app.addMaterial("brick", .{ .albedo_texture = brick });
    _ = try looking(app);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = surface } });
    // The texture it was laid out with is not let go of before it is drawn:
    // the frame its levels come is drawn whole.
    const before = app.assets.get(brick).?.gpu;
    var frames: usize = 0;
    while (frames < 5000 and !app.assets.get(brick).?.mips) : (frames += 1) {
        _ = try app.step();
        if (app.assets.mipsPending() > 0) try testing.io.sleep(.fromMilliseconds(1), .awake);
    }
    try testing.expect(app.assets.get(brick).?.mips);
    try testing.expectError(error.InvalidHandle, app.device.textureInfo(before));
    _ = try app.step();
}

test "a surface's pictures are given a chain of levels, a few frames after the one that drew them" {
    var files: helpers.Files = try .init();
    defer files.tmp.cleanup();
    var path: [192]u8 = undefined;
    var pixels: [8 * 8 * 4]u8 = @splat(200);
    try image.png.writeFile(testing.allocator, testing.io, try std.mem.print(&path, "{s}/art/brick.png", .{try files.at()}), .{ .width = 8, .height = 8, .pixels = &pixels, .row_pitch = 8 * 4 }, .{});
    const app = try files.app();
    defer app.destroy();

    const brick = try app.assets.loadTexture("res://art/brick.png", .{});
    const loose = try app.assets.textureFromPixels(4, 4, pixels[0 .. 4 * 4 * 4], .{});
    try testing.expect(!app.assets.get(brick).?.mips);
    const surface = try app.addMaterial("brick", .{ .albedo_texture = brick, .emission_texture = loose });
    _ = try looking(app);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = surface } });
    // Drawn, and asked for; read again off the game's thread, and made in a
    // frame once it is ready - no frame waits for the file.
    _ = try app.step();
    var frames: usize = 0;
    while (frames < 5000 and !app.assets.get(brick).?.mips) : (frames += 1) {
        _ = try app.step();
        if (app.assets.mipsPending() > 0) try testing.io.sleep(.fromMilliseconds(1), .awake);
    }
    try testing.expectEqual(@as(usize, 0), app.assets.mipsPending());
    const held = app.assets.get(brick).?;
    try testing.expect(held.mips);
    try testing.expectEqual(@as(u32, 4), (try app.device.textureInfo(held.gpu)).mip_levels);
    // One made from pixels in memory has no file to make it from, and keeps its one level.
    try testing.expect(!app.assets.get(loose).?.mips);
    try testing.expectEqual(@as(u32, 1), (try app.device.textureInfo(app.assets.get(loose).?.gpu)).mip_levels);

    // New pixels, of another size, keep a chain.
    var bigger: [16 * 16 * 4]u8 = @splat(9);
    try app.assets.setTexturePixels(brick, 16, 16, &bigger);
    try testing.expectEqual(@as(u32, 5), (try app.device.textureInfo(app.assets.get(brick).?.gpu)).mip_levels);
}

test "a mesh a skeleton bends is drawn in the skeleton's space with its bones, and culled where they are" {
    const app = try headless();
    defer app.destroy();
    const skeleton_table = @import("skeleton.zig");
    const math = @import("fluxion_math");
    // Two bones, the second one up; a box whose top hangs from the second.
    const binds = [_]math.Mat4{ .identity, .fromTranslation(.init(0, -0.5, 0)) };
    var bones = [_]skeleton_table.Bone{
        .{ .name = "Low" },
        .{ .name = "High", .parent = 0, .rest = .{ .translation = .init(0, 0.5, 0) }, .inverse_bind = binds[1] },
    };
    const skeleton = try app.addSkeleton("bones", try skeleton_table.Skeleton.init(app.gpa, &bones));
    var bent = try mesh.box(app.gpa, .init(1, 1, 1));
    bent.skin = try app.gpa.alloc(mesh.SkinVertex, bent.vertices.len);
    for (bent.vertices, bent.skin) |v, *on| on.* = .{ .joints = .{ if (v.position[1] > 0) 1 else 0, 0, 0, 0 } };
    bent.bone_bounds = try mesh.boneBounds(app.gpa, bent.vertices, bent.skin, &binds);
    const handle = try app.addMesh("bent", bent);

    _ = try looking(app);
    const body = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Skeleton3D{ .skeleton = skeleton } });
    // Its own place is not where it is drawn: the skeleton's is.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 50), MeshInstance3D{ .mesh = handle, .skeleton = body } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expectEqual(@as(usize, 1), app.renderer3d.skins.items.len);
    const item = app.renderer3d.items.items[0];
    try testing.expect(item.compiled.skin);
    try testing.expectEqual(@as(u32, 0), item.skin);
    // The second bone at rest: its place times its inverse bind is nothing moved.
    try testing.expectEqual([4]f32{ 0, 1, 0, 0 }, app.renderer3d.skins.items[0].bones[3 * 1 + 1]);

    // The top lifted: the bones are written anew, and the box goes with them.
    app.setBonePosition(body, 1, .init(0, 2.5, 0));
    _ = try app.step();
    try testing.expectEqual([4]f32{ 0, 1, 0, 2 }, app.renderer3d.skins.items[0].bones[3 * 1 + 1]);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    // Both bones behind the camera: the mesh is left out, wherever its own place says.
    app.setBonePosition(body, 0, .init(0, 0, 40));
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.culled);
}

test "a mesh bent by more bones than a draw takes is drawn in pieces, each with its set of them" {
    const app = try headless();
    defer app.destroy();
    const skeleton_table = @import("skeleton.zig");
    const bone_sets = @import("bone_sets.zig");
    const math = @import("fluxion_math");
    // 300 bones in a row, each the one before's child, nothing moved at rest.
    const count = 300;
    var bones: [count]skeleton_table.Bone = undefined;
    var names: [count][8]u8 = undefined;
    for (&bones, &names, 0..) |*bone, *name, at| {
        bone.* = .{ .name = try std.fmt.bufPrint(name, "B{d}", .{at}), .parent = if (at == 0) null else @intCast(at - 1) };
    }
    const skeleton = try app.addSkeleton("long", try skeleton_table.Skeleton.init(app.gpa, &bones));
    // A box: its bottom on bone 0, its top on bone 299.
    var cube = try mesh.box(app.gpa, .init(1, 1, 1));
    defer cube.deinit(app.gpa);
    var vertices: std.ArrayList(mesh.Vertex) = .empty;
    try vertices.appendSlice(app.gpa, cube.vertices);
    var skin: std.ArrayList(mesh.SkinVertex) = .empty;
    for (cube.vertices) |v| try skin.append(app.gpa, .{ .joints = .{ if (v.position[1] > 0) count - 1 else 0, 0, 0, 0 } });
    const indices = try app.gpa.dupe(u32, cube.indices);
    var pieces = try bone_sets.split(app.gpa, &vertices, &skin, indices, cube.surfaces);
    defer pieces.deinit(app.gpa);
    var bent = try mesh.Mesh.adopt(try vertices.toOwnedSlice(app.gpa), indices, pieces.takeSurfaces());
    bent.skin = try skin.toOwnedSlice(app.gpa);
    bent.bone_sets = pieces.takeSets();
    const binds: [count]math.Mat4 = @splat(.identity);
    bent.bone_bounds = try mesh.boneBounds(app.gpa, bent.vertices, bent.skin, &binds);
    // Bones 0 and 299 fit one set: no piece is needed past it.
    try testing.expectEqual(@as(usize, 1), bent.bone_sets.len);
    try testing.expectEqualSlices(u16, &.{ 0, count - 1 }, bent.bone_sets[0].bones);
    const handle = try app.addMesh("long bent", bent);

    _ = try looking(app);
    const body = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Skeleton3D{ .skeleton = skeleton } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), MeshInstance3D{ .mesh = handle, .skeleton = body } });
    // The last bone lifted two: the set's second bone is it.
    app.setBonePosition(body, count - 1, .init(0, 2, 0));
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expectEqual(@as(usize, 1), app.renderer3d.skins.items.len);
    try testing.expect(app.renderer3d.items.items[0].compiled.skin);
    try testing.expectEqual([4]f32{ 0, 1, 0, 2 }, app.renderer3d.skins.items[0].bones[3 * 1 + 1]);
    try testing.expectEqual([4]f32{ 0, 1, 0, 0 }, app.renderer3d.skins.items[0].bones[3 * 0 + 1]);
}

test "a mesh's morphs at their weights are drawn from a buffer of the entity's own, moved again only when they change" {
    const app = try headless();
    defer app.destroy();
    // A box whose one morph lifts its top two units.
    var shaped = try mesh.box(app.gpa, .init(1, 1, 1));
    var deltas: std.ArrayList(mesh.MorphDelta) = .empty;
    for (shaped.vertices, 0..) |v, at| if (v.position[1] > 0) try deltas.append(app.gpa, .{ .vertex = @intCast(at), .position = .{ 0, 2, 0 } });
    shaped.morphs = try app.gpa.alloc(mesh.Morph, 1);
    shaped.morphs[0] = .{ .name = try app.gpa.dupe(u8, "Lift"), .deltas = try deltas.toOwnedSlice(app.gpa) };
    shaped.growForMorphs();
    const handle = try app.addMesh("lifted", shaped);
    try testing.expectApproxEqAbs(@as(f32, 2.5), app.meshOf(handle).?.bounds.max.y, 1e-5);

    _ = try looking(app);
    const box = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), MeshInstance3D{ .mesh = handle } });
    // With no weights, drawn as it was made.
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expectEqual(@as(u64, 0), app.renderer3d.items.items[0].morph);
    try testing.expectEqual(@as(usize, 0), app.renderer3d.morphed.count());

    // Half way: its top half a unit up, drawn from a buffer of its own.
    try testing.expect(app.setMorphWeight(box, "Lift", 0.5));
    try testing.expect(!app.setMorphWeight(box, "Frown", 1));
    _ = try app.step();
    const morphed = app.renderer3d.morphed.get(box).?;
    try testing.expectEqual(@as(u64, 1), morphed.revision);
    try testing.expect(std.meta.eql(app.renderer3d.items.items[0].gpu.vertices, morphed.buffer));
    try testing.expectEqual(@as(u64, 1), app.renderer3d.items.items[0].morph);
    for (app.meshOf(handle).?.vertices, morphed.vertices) |rest, moved| {
        try testing.expectApproxEqAbs(rest.position[1] + @as(f32, if (rest.position[1] > 0) 1 else 0), moved.position[1], 1e-5);
    }
    // The same weights: not moved again; others, moved again.
    _ = try app.step();
    try testing.expectEqual(@as(u64, 1), app.renderer3d.morphed.get(box).?.revision);
    try testing.expect(app.setMorphWeight(box, "Lift", 1));
    _ = try app.step();
    try testing.expectEqual(@as(u64, 2), app.renderer3d.morphed.get(box).?.revision);
    try testing.expectEqual(@as(f32, 1), app.morphWeight(box, "Lift"));

    // Back to nought: drawn as it was made, its buffer let go of a few
    // frames on.
    _ = app.setMorphWeight(box, "Lift", 0);
    _ = try app.step();
    try testing.expectEqual(@as(u64, 0), app.renderer3d.items.items[0].morph);
    for (0..70) |_| _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.renderer3d.morphed.count());
}

test "a skeleton that shows its bones draws a line from each to its parent and a dot at each" {
    const app = try headless();
    defer app.destroy();
    const skeleton_table = @import("skeleton.zig");
    var bones = [_]skeleton_table.Bone{
        .{ .name = "Low" },
        .{ .name = "High", .parent = 0, .rest = .{ .translation = .init(0, 0.5, 0) } },
    };
    const skeleton = try app.addSkeleton("bones", try skeleton_table.Skeleton.init(app.gpa, &bones));
    const body = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Skeleton3D{ .skeleton = skeleton } });
    _ = try app.step();
    app.debug_3d_frame.clear();
    try skeleton_table.drawBones(app);
    try testing.expect(app.debug_3d_frame.isEmpty());
    app.world.get(body, components.Skeleton3D).?.show_bones = true;
    try skeleton_table.drawBones(app);
    // One line, two dots.
    try testing.expectEqual(@as(usize, 3), app.debug_3d_frame.lines.items.len);
}

test "a surface's pictures are read as its material says: smoothly, texel by texel, or as the picture is sampled" {
    const app = try headless();
    defer app.destroy();
    const pixels: [16]u8 = @splat(255);
    const picture = try app.assets.adoptTexture("check", 2, 2, &pixels, .{ .filter = .nearest, .mips = true });
    const material = try app.addMaterial("checked", .{ .albedo_texture = picture });
    _ = try looking(app);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = material } });

    // Smooth by default, whatever the picture says of itself.
    _ = try app.step();
    try testing.expect(app.renderer3d.items.items[0].sampler.eql(app.assets.mipSamplerFor(.linear, .repeat)));
    app.materialOf(material).?.texture_filter = .nearest;
    _ = try app.step();
    try testing.expect(app.renderer3d.items.items[0].sampler.eql(app.assets.mipSamplerFor(.nearest, .repeat)));
    app.materialOf(material).?.texture_filter = .texture;
    _ = try app.step();
    try testing.expect(app.renderer3d.items.items[0].sampler.eql(app.assets.mipSamplerFor(.nearest, .repeat)));
}

test "a World3D is a world of its own: seen by a camera in it, lit by its own lights, and by no other camera" {
    const app = try headless();
    defer app.destroy();
    const World3D = components.World3D;
    const Parent = components.Parent;
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 2, 0), PointLight3D{} });
    // The arcade's world: two boxes, a lamp and a camera drawing a picture.
    const arcade = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), World3D{} });
    _ = try app.world.spawnWith(.{ Transform3D.at(0.5, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Parent.of(arcade) });
    _ = try app.world.spawnWith(.{ Transform3D.at(-0.5, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{}, Parent.of(arcade) });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 2, 1), PointLight3D{}, Parent.of(arcade) });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 2, -1), PointLight3D{}, Parent.of(arcade) });
    var eye: Transform3D = .at(0, 0, 5);
    eye.lookAt(.zero, .unit_y);
    const screen_in_game = try app.world.spawnWith(.{ eye, Camera3D{ .current = true }, RenderView{ .width = 16, .height = 16 }, Parent.of(arcade) });

    // The render view draws first, then the screen: the last draw is the
    // screen's, which sees the main world alone.
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.lamps_kept);
    try testing.expect(app.views.textureOf(screen_in_game) != null);
    // A current camera in the arcade is not the screen's.
    try testing.expect(!app.currentCamera3D().?.eql(screen_in_game));

    // Its own view sees its own world.
    var through = app.cameraView3D(screen_in_game).?;
    through.world = arcade;
    const texture = try app.device.createTexture(.{ .width = 16, .height = 16, .usage = .{ .sampled = true, .render_target = true }, .label = "test" });
    defer app.device.destroyTexture(texture);
    try app.renderer3d.draw(app, .{ .texture = texture }, 16, 16, through, .black, .{});
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);
    try testing.expectEqual(@as(u32, 2), app.renderer3d.lamps_kept);

    // An editor sees them all; turned off, the arcade is the main world's.
    try app.drawWorld3D(texture, through, .{});
    try testing.expectEqual(@as(u32, 3), app.renderer3d.drawn);
    try app.world.setEnabled(arcade, World3D, false);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 3), app.renderer3d.drawn);
}

test "fog volumes in sight are worked out in froxels a camera in perspective reads, and walked per pixel through an orthographic one" {
    const app = try headless();
    defer app.destroy();
    const FogVolume = components.FogVolume;
    const eye = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    const r = &app.renderer3d;
    // No fog: no grid, and the surfaces read the volume of none.
    try testing.expect(!r.froxel_on and r.froxel == null);
    if (r.froxels == null) return;

    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 2), FogVolume{ .scattering = 1 } });
    _ = try app.step();
    try testing.expect(r.froxel_on and r.froxel != null);
    try testing.expectEqual(@as(f32, 1), r.frame_data.fog_grid[0]);
    try testing.expectEqual(@as(f32, @import("froxel_fog.zig").slices), r.frame_data.fog_grid[3]);
    // The view keeps its grid among what it gathers - its light, this
    // frame's and last's, and the integrated one - beside its colour's.
    const froxel_fog = @import("froxel_fog.zig");
    const kept = &app.smoothing.histories.kept;
    var light: ?@TypeOf(kept.values()[0]) = null;
    for (kept.keys(), kept.values()) |key, held| if (key.slot == froxel_fog.light_history) {
        light = held;
    };
    const cells = froxel_fog.FroxelFog.cellsFor(64, 64);
    try testing.expectEqual(cells[0], light.?.width);
    try testing.expectEqual(@as(u32, froxel_fog.slices), light.?.depth);
    // Read last frame's next frame: the two swap.
    _ = try app.step();
    for (kept.keys(), kept.values()) |key, held| if (key.slot == froxel_fog.light_history) {
        try testing.expect(held.next != light.?.next);
    };

    // A second view drawn in the same frame - a tool's, at a size of its
    // own - keeps a grid of its own, and the first view's is left as it is.
    const other = try app.device.createTexture(.{ .width = 32, .height = 24, .usage = .{ .sampled = true, .render_target = true } });
    defer app.device.destroyTexture(other);
    const first = blk: {
        for (kept.keys(), kept.values()) |key, held| if (key.slot == froxel_fog.light_history) break :blk held;
        unreachable;
    };
    // Looking down -z from in front, as the camera does.
    const view: @import("view3d.zig").View3D = .{ .width = 32, .height = 24, .position = .init(0, 0, 5) };
    try app.drawWorld3D(other, view, .{});
    var grids: usize = 0;
    for (kept.keys(), kept.values()) |key, held| if (key.slot == froxel_fog.light_history) {
        grids += 1;
        if (held.width == first.width) try testing.expect(held.next == first.next);
    };
    try testing.expectEqual(@as(usize, 2), grids);

    app.world.get(eye, Camera3D).?.projection = .orthogonal;
    _ = try app.step();
    try testing.expect(!r.froxel_on and r.froxel == null);
    try testing.expectEqual(@as(f32, 0), r.frame_data.fog_grid[0]);
}

test "a light with volumetric has the grid worked out for it with no fog volume, and it hides nothing behind it; with none there is no grid" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    const lamp = try app.world.spawnWith(.{ Transform3D.at(0, 2, 0), components.PointLight3D{ .range = 8 } });
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expect(!r.froxel_on);
    if (r.froxels == null) return;

    app.world.get(lamp, components.PointLight3D).?.volumetric = 2;
    _ = try app.step();
    try testing.expect(r.froxel_on and r.froxel != null);
    try testing.expectEqual(@as(u32, 0), r.fog_volumes_kept);

    // Off again, and a sun in its place.
    app.world.get(lamp, components.PointLight3D).?.volumetric = 0;
    _ = try app.step();
    try testing.expect(!r.froxel_on);
    _ = try app.world.spawnWith(.{ Transform3D{}, components.DirectionalLight3D{ .volumetric = 1 } });
    _ = try app.step();
    try testing.expect(r.froxel_on);
    try testing.expect(r.frame_data.sun_directions[0][3] > 0);
}

test "the fog volumes a camera sees are kept, nearest first, eight at most, and those of another world are not" {
    const app = try headless();
    defer app.destroy();
    const FogVolume = components.FogVolume;
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    for (0..10) |i| _ = try app.world.spawnWith(.{ Transform3D.at(@floatFromInt(i), 0, 0), FogVolume{} });
    // Behind the camera, and with no density: not walked through.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 40), FogVolume{} });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, -2), FogVolume{ .density = 0 } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 8), app.renderer3d.fog_volumes_kept);

    // Moved into a world of their own: the camera sees none.
    const arcade = try app.world.spawnWith(.{ Transform3D{}, components.World3D{} });
    var fogs: std.ArrayList(@import("fluxion_ecs").Entity) = .empty;
    defer fogs.deinit(testing.allocator);
    var it = try @import("fluxion_ecs").Query(.{FogVolume}).over(&app.world);
    while (it.next()) |chunk| try fogs.appendSlice(testing.allocator, chunk.entities);
    for (fogs.items) |fog| try app.setParent(fog, arcade, false);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.fog_volumes_kept);
}

test "what is on a camera's front layers is drawn last, over the world, and casts no shadow" {
    const app = try headless();
    defer app.destroy();
    const eye = try looking(app);
    app.world.get(eye, Camera3D).?.front_layers = 2;
    // A wall, and a weapon behind it - in it, as one held against a wall is.
    _ = try boxAt(app, 0, 0, 1);
    const weapon = try boxAt(app, 0, 0, -1);
    try app.world.add(weapon, Appearance{ .render_layers = 2 });
    _ = try app.world.spawnWith(.{ Transform3D{}, components.DirectionalLight3D{ .shadow = true } });
    _ = try app.step();
    const items = app.renderer3d.items.items;
    try testing.expectEqual(@as(usize, 2), items.len);
    try testing.expect(!items[0].front and items[1].front);
    for (app.renderer3d.casters.items) |caster| try testing.expect(!caster.item.front);
    // Drawn from a frame of its own, which reads no occlusion from the
    // screen - the world's behind it - and its shadows looked for nearer
    // the light: the body holding it shadows it no more.
    try testing.expect(std.meta.eql(app.renderer3d.frame_in_use, app.renderer3d.front_frame));
    try testing.expectEqual(@as(f32, 1), app.renderer3d.front_data.front_layer);
    try testing.expectEqual(@as(f32, 0), app.renderer3d.front_data.shadow_reach);
    app.world.get(eye, Camera3D).?.front_shadow_reach = 0.8;
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0.8), app.renderer3d.front_data.shadow_reach);
    // A field of view of its own: a narrower one makes the same point
    // further from the middle of the picture.
    try testing.expect(std.meta.eql(app.renderer3d.front_data.view_projection, app.renderer3d.frame_data.view_projection));
    app.world.get(eye, Camera3D).?.front_fov = std.math.degreesToRadians(40.0);
    _ = try app.step();
    try testing.expect(app.renderer3d.front_data.view_projection.cols[0].x > app.renderer3d.frame_data.view_projection.cols[0].x);

    // A picture on the weapon - the screen of a bomb in hand - is drawn with
    // it, over the world; one in the world is not.
    const screen = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0.6), components.Sprite3D{ .texture = app.assets.white } });
    try app.world.add(screen, components.Parent.of(weapon));
    _ = try app.world.spawnWith(.{ Transform3D.at(0.5, 0, 0), components.Sprite3D{ .texture = app.assets.white } });
    _ = try app.step();
    const flat = &app.renderer3d.billboards.?;
    try testing.expectEqual(@as(usize, 2), flat.batches.items.len);
    try testing.expectEqual(@as(usize, 1), flat.front_from);
    try testing.expect(!flat.batches.items[0].front and flat.batches.items[1].front);
}

test "what is a shadow only casts one and is not seen, and what has none is seen and casts none, with all under it" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    // A player's own body, which the camera inside it must not see; and a
    // body under one whose shadows are off.
    const body = try boxAt(app, 1, 0, 0);
    try app.world.add(body, Appearance{ .shadows = .only });
    const holder = try app.world.spawnWith(.{ Transform3D{}, Appearance{ .shadows = .none } });
    const held = try boxAt(app, -1, 0, 0);
    try app.world.add(held, components.Parent.of(holder));
    _ = try app.world.spawnWith(.{ Transform3D{}, components.DirectionalLight3D{ .shadow = true } });
    _ = try app.step();
    // Seen: the first box and the held one. Casting: the first box and
    // the body.
    try testing.expectEqual(@as(usize, 2), app.renderer3d.items.items.len);
    try testing.expectEqual(@as(usize, 2), app.renderer3d.casters.items.len);
}

test "a layer a camera does not see still throws its shadow into it where its shadow layers say" {
    const app = try headless();
    defer app.destroy();
    const eye = try looking(app);
    // A first-person camera: it sees layer 1, the world, and not layer 2,
    // the body it is inside of.
    app.world.get(eye, Camera3D).?.cull_mask = 0b01;
    _ = try boxAt(app, 0, 0, 0);
    const body = try boxAt(app, 1, 0, 0);
    app.world.get(body, MeshInstance3D).?.layers = 0b10;
    _ = try app.world.spawnWith(.{ Transform3D{}, components.DirectionalLight3D{ .shadow = true } });
    _ = try app.step();
    // The body neither seen nor casting.
    try testing.expectEqual(@as(usize, 1), app.renderer3d.items.items.len);
    try testing.expectEqual(@as(usize, 1), app.renderer3d.casters.items.len);
    // Its shadow kept: still not seen, but casting.
    app.world.get(eye, Camera3D).?.shadow_layers = 0b10;
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.renderer3d.items.items.len);
    try testing.expectEqual(@as(usize, 2), app.renderer3d.casters.items.len);
    // A mesh whose own shadow is off still casts none.
    app.world.get(body, MeshInstance3D).?.cast_shadow = false;
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), app.renderer3d.casters.items.len);
}

test "the decals a camera sees are kept, nearest first, and one whose time is up is despawned" {
    const app = try headless();
    defer app.destroy();
    const Decal = components.Decal;
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    for (0..60) |i| _ = try app.world.spawnWith(.{ Transform3D.at(@as(f32, @floatFromInt(i % 10)) * 0.1, 0, 0.5), Decal{ .size = .init(0.2, 0.2, 0.2) } });
    // Behind the camera, and with nothing of it showing: not laid on.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 40), Decal{} });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0.5), Decal{ .color = .{ .r = 1, .g = 1, .b = 1, .a = 0 } } });
    _ = try app.step();
    try testing.expectEqual(@as(usize, 48), app.renderer3d.decals_kept.items.len);

    // A hole that lasts a little: older each frame, gone when its time is up.
    app.time.source = .{ .fixed = 1.0 / 60.0 };
    const hole = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0.5), Decal{ .lifetime = 0.05, .fade = 0.05 } });
    _ = try app.step();
    try testing.expect(app.world.get(hole, Decal).?.age > 0);
    for (0..4) |_| _ = try app.step();
    try testing.expect(!app.world.isAlive(hole));
}

test "sprites, labels and particles are drawn as quads in the 3D pass, those of another world and those behind the camera left out" {
    var threaded: std.Io.Threaded = .init(testing.allocator, .{});
    defer threaded.deinit();
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 64, .height = 64, .io = threaded.io() });
    defer app.destroy();
    const Sprite3D = components.Sprite3D;
    const Label3D = components.Label3D;
    const Particles3D = components.Particles3D;
    _ = try looking(app);
    // A sign: its picture, and two words over it - in a font of its own
    // atlas, which they fill and which is made room in.
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), Sprite3D{ .texture = app.assets.white, .pixel_size = 1 } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, -40), Sprite3D{ .texture = app.assets.white } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 9), Sprite3D{ .texture = app.assets.white } });
    const loaded = app.assets.loadFont(Assets.systemFontPath(), .{ .atlas = 64 });
    const sign = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), Label3D{ .billboard = .enabled, .size = 48 } });
    try app.setText(sign, Label3D, "text", "Exit");
    // A burst of eight sparks.
    const sparks = try app.world.spawnWith(.{ Transform3D.at(0, -1, 0), Particles3D{ .amount = 8, .explosiveness = 1, .one_shot = true, .lifetime = 0.5, .gravity = .zero, .blend = .additive } });

    app.time.source = .{ .fixed = 1.0 / 60.0 };
    _ = try app.step();
    const flat = &app.renderer3d.billboards.?;
    const letters: u32 = if (loaded) |_| 4 else |_| 0;
    // The sign's picture, its letters and the sparks; the far one is there,
    // the one behind the camera is not.
    try testing.expectEqual(@as(u32, 2 + letters + 8), flat.quads);
    try testing.expectEqual(@as(usize, 8), app.particleCount(sparks));

    // A burst over, `finished` said and the sparks gone.
    for (0..40) |_| _ = try app.step();
    try testing.expect(!app.world.get(sparks, Particles3D).?.emitting);
    try testing.expectEqual(@as(u32, 2 + letters), flat.quads);
    try app.restartParticles(sparks);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 8), app.particleCount(sparks));
    try app.emitParticles(sparks, 5);
    try testing.expectEqual(@as(usize, 13), app.particleCount(sparks));

    // In a world of their own, the screen's camera sees none of them.
    const arcade = try app.world.spawnWith(.{ Transform3D{}, components.World3D{} });
    var flats: std.ArrayList(@import("fluxion_ecs").Entity) = .empty;
    defer flats.deinit(testing.allocator);
    inline for (.{ Sprite3D, Label3D, Particles3D }) |C| {
        var it = try @import("fluxion_ecs").Query(.{C}).over(&app.world);
        while (it.next()) |chunk| try flats.appendSlice(testing.allocator, chunk.entities);
    }
    for (flats.items) |entity| try app.setParent(entity, arcade, true);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), flat.quads);
}

test "surfaces drawn one after another bind only what changes: the frame, lights, shadows and fog once a pass" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, -1, 0, 0);
    _ = try app.world.spawnWith(.{ Transform3D.at(1, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{ .shape = .sphere } });
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), MeshInstance3D{}, PrimitiveMesh3D{ .shape = .cylinder } });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 3), app.renderer3d.draw_calls);
    // Two of the three draws, in the depth pass and in the light pass, take
    // the shared bindings and the same white pictures as the one before.
    try testing.expect(app.renderer3d.bindings_skipped >= 2 * 2 * 8);
}

test "a solid surface's depth is drawn by the engine's solid caster, reading no picture; one its alpha cuts keeps its own" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, -1, 0, 0);
    const leaf = try app.materials.add(app.gpa, "leaf", .{ .transparency = .scissor });
    _ = try app.world.spawnWith(.{ Transform3D.at(1, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{ .shape = .sphere }, Material3D{ .material = leaf } });
    _ = try app.step();
    const plain = &app.renderer3d.plains[0].?;
    try testing.expect(plain.solid != null);
    try testing.expect(plain.casterFor(true) == &plain.solid.?);
    var solid: usize = 0;
    var cut: usize = 0;
    for (app.renderer3d.items.items) |item| {
        if (item.solid) solid += 1 else cut += 1;
    }
    try testing.expectEqual(@as(usize, 1), solid);
    try testing.expectEqual(@as(usize, 1), cut);
}

test "a label's letters are where its pivot puts them, however its lines are aligned" {
    var threaded: std.Io.Threaded = .init(testing.allocator, .{});
    defer threaded.deinit();
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 64, .height = 64, .io = threaded.io() });
    defer app.destroy();
    _ = try looking(app);
    _ = app.assets.loadFont(Assets.systemFontPath(), .{ .atlas = 512 }) catch return error.SkipZigTest;
    const sign = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Label3D{ .size = 48, .pixel_size = 0.01 } });
    try app.setText(sign, components.Label3D, "text", "7355608");
    inline for (.{ .center, .left, .right }) |alignment| {
        app.world.get(sign, components.Label3D).?.alignment = alignment;
        _ = try app.step();
        // Pivoted at their middle, the letters reach as far either way.
        var low: f32 = std.math.inf(f32);
        var high: f32 = -std.math.inf(f32);
        for (app.renderer3d.billboards.?.vertices.items) |vertex| {
            low = @min(low, vertex.position[0]);
            high = @max(high, vertex.position[0]);
        }
        try testing.expect(high - low > 0.5);
        try testing.expectApproxEqAbs(-low, high, 0.15);
    }
}

const fmath = @import("fluxion_math");

test "a reflection probe is given a place as it comes, read once it is captured, and let go of as it goes" {
    const app = try headless();
    defer app.destroy();
    const probe = try app.world.spawnWith(.{ Transform3D.at(0, 1, 0), components.ReflectionProbe3D{} });
    // Made the first time anything 3D is drawn; here, before that.
    try app.renderer3d.prepare(app.gpa);
    const reflections = &app.renderer3d.reflections.?;
    const everywhere: fmath.Frustum = .fromViewProjection(fmath.Mat4.identity, .gl);
    try reflections.show(app, .zero, everywhere, null);
    try testing.expectEqual(@as(f32, 0), reflections.shown.info[0]);
    // Its six faces, a whole probe a frame.
    try reflections.capture(app);
    try testing.expectEqual(@as(usize, 1), reflections.slots.items.len);
    try testing.expect(reflections.slots.items[0].ready);
    try reflections.show(app, .zero, everywhere, null);
    try testing.expectEqual(@as(f32, 1), reflections.shown.info[0]);
    try testing.expectEqual(@as(f32, 128), reflections.shown.probes[3][3]);
    // A settings menu's sharper reflections: captured again, at the new size.
    app.setReflectionProbeSize(.x256);
    try testing.expectEqual(@import("../project/Project.zig").Rendering.ReflectionProbeSize.x256, app.reflectionProbeSize());
    try reflections.capture(app);
    try testing.expectEqual(@as(u32, 256), reflections.side);
    try testing.expect(reflections.slots.items[0].ready);
    try reflections.show(app, .zero, everywhere, null);
    try testing.expectEqual(@as(f32, 256), reflections.shown.probes[3][3]);
    app.world.despawn(probe);
    try reflections.capture(app);
    try testing.expectEqual(@as(usize, 0), reflections.slots.items.len);
    try reflections.show(app, .zero, everywhere, null);
    try testing.expectEqual(@as(f32, 0), reflections.shown.info[0]);
}

test "the targets made again - as a full card has them made - leave the next draw's shadows nothing gone to read" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.world.spawnWith(.{ Transform3D.at(1, 2, 2), PointLight3D{ .shadow = true, .range = 10 } });
    _ = try app.world.spawnWith(.{Environment{ .ssao = true }});
    _ = try app.step();
    try testing.expect(app.renderer3d.screen_ao != null);
    // The occlusion picture went with the targets: the shadows drawn first
    // in the next frame bind the frame's pictures, and must not bind it.
    app.renderer3d.remakeTargets(app.gpa);
    _ = try app.step();
    _ = try app.step();
    try testing.expect(app.renderer3d.screen_ao != null);
}

/// Frames enough for the meshes that stand still to go into their tree.
fn settle(app: *App) !void {
    for (0..40) |_| _ = try app.step();
}

test "still meshes found in their tree are drawn as those gathered one by one, and one that moves or goes as it does" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    var boxes: [100]@import("fluxion_ecs").Entity = undefined;
    for (0..10) |x| for (0..10) |z| {
        boxes[x * 10 + z] = try boxAt(app, @as(f32, @floatFromInt(x)) * 4 - 18, 0, @as(f32, @floatFromInt(z)) * 4 - 30);
    };
    // One by one, the way it always was.
    app.renderer3d.culling_override = .{ .tree = false, .occlusion = false };
    _ = try app.step();
    const drawn = app.renderer3d.drawn;
    const culled = app.renderer3d.culled;
    try testing.expect(drawn > 0 and culled > 0);

    app.renderer3d.culling_override = .{ .tree = true, .occlusion = false };
    try settle(app);
    try testing.expectEqual(@as(usize, 100), app.renderer3d.statics.held());
    try testing.expectEqual(drawn, app.renderer3d.drawn);
    try testing.expectEqual(culled, app.renderer3d.culled);

    // One behind the camera brought in front of it: drawn that frame.
    const behind = try boxAt(app, 0, 0, 20);
    try settle(app);
    try testing.expectEqual(drawn, app.renderer3d.drawn);
    app.world.get(behind, Transform3D).?.position = .init(0, 0, 2);
    _ = try app.step();
    try testing.expectEqual(drawn + 1, app.renderer3d.drawn);
    // One the camera sees gone: not drawn that frame.
    app.world.despawn(behind);
    _ = try app.step();
    try testing.expectEqual(drawn, app.renderer3d.drawn);
    // One hidden while it stands in the tree: not drawn either.
    var hidden: ?@import("fluxion_ecs").Entity = null;
    for (boxes) |box| {
        const at = app.world.get(box, Transform3D).?.position;
        if (@abs(at.x) < 3 and at.z < 0 and at.z > -10) hidden = box;
    }
    try app.world.add(hidden.?, Appearance{ .visible = false });
    _ = try app.step();
    try testing.expectEqual(drawn - 1, app.renderer3d.drawn);
}

test "a wall near the camera hides what is behind it from the draw, not what is beside it, and not once it is hidden itself" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    app.renderer3d.culling_override = .{ .tree = true, .occlusion = true };
    const wall = try app.world.spawnWith(.{ Transform3D{ .scale = .init(6, 4, 0.2) }, MeshInstance3D{}, PrimitiveMesh3D{} });
    _ = try boxAt(app, 0, 0, -5);
    _ = try boxAt(app, 7, 0, -5);
    try settle(app);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.occluders_drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.left_hidden);
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);

    try app.world.add(wall, Appearance{ .visible = false });
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.left_hidden);
    try testing.expectEqual(@as(u32, 2), app.renderer3d.drawn);
}

test "a wall drawn on both its sides hides what is behind it as one drawn on its front does, one drawn on its back alone does not" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    app.renderer3d.culling_override = .{ .tree = true, .occlusion = true };
    const both = try app.addMaterial("both.mat3d", .{ .cull = .disabled });
    const wall = try app.world.spawnWith(.{ Transform3D{ .scale = .init(6, 4, 0.2) }, MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = both } });
    _ = try boxAt(app, 0, 0, -5);
    try settle(app);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.occluders_drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.left_hidden);

    const back = try app.addMaterial("back.mat3d", .{ .cull = .front });
    try app.despawnTree(wall);
    _ = try app.world.spawnWith(.{ Transform3D{ .scale = .init(6, 4, 0.2) }, MeshInstance3D{}, PrimitiveMesh3D{}, Material3D{ .material = back } });
    try settle(app);
    try testing.expectEqual(@as(u32, 0), app.renderer3d.left_hidden);
}

test "still meshes of one material near each other are merged into one draw, and drawn one by one again while one moves" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    app.renderer3d.culling_override = .{ .tree = true, .occlusion = false, .merge = true };
    var first: @import("fluxion_ecs").Entity = undefined;
    // Each a mesh of its own: instancing cannot join them. All in one of
    // the cells they are merged by.
    for (0..4) |k| {
        const s = 0.3 + @as(f32, @floatFromInt(k)) * 0.1;
        const box = try app.world.spawnWith(.{ Transform3D.at(@as(f32, @floatFromInt(k)) * 0.8 + 0.3, 0, 0), MeshInstance3D{}, PrimitiveMesh3D{ .size = .splat(s) } });
        if (k == 0) first = box;
    }
    _ = try app.step();
    try testing.expectEqual(@as(u32, 4), app.renderer3d.draw_calls);
    try settle(app);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.batches_drawn);
    try testing.expectEqual(@as(u32, 4), app.renderer3d.merged_drawn);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.draw_calls);
    try testing.expectEqual(@as(u64, 4 * 12), app.renderer3d.last_frame.triangles);

    app.world.get(first, Transform3D).?.position.y = 0.5;
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), app.renderer3d.batches_drawn);
    try testing.expectEqual(@as(u32, 4), app.renderer3d.drawn);
    // Still again, merged again where it now stands.
    try settle(app);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.batches_drawn);
    try testing.expectEqual(@as(u32, 4), app.renderer3d.merged_drawn);
}

test "a debug view tells the shader what to show, an effect turned off is off, and one light is lit alone" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.world.spawnWith(.{Environment{ .ssao = true }});
    const left = try app.world.spawnWith(.{ Transform3D.at(-1, 1, 1), PointLight3D{ .range = 6 } });
    _ = try app.world.spawnWith(.{ Transform3D.at(1, 1, 1), PointLight3D{ .range = 6 } });
    var above: Transform3D = .at(0, 4, 0);
    above.lookAt(.zero, .unit_z);
    _ = try app.world.spawnWith(.{ above, SpotLight3D{ .range = 10, .shadow = true } });
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), app.renderer3d.frame_data.debug_view);
    try testing.expectEqual(@as(f32, 1), app.renderer3d.frame_data.indirect);
    try testing.expect(app.renderer3d.screen_ao != null);
    try testing.expectEqual(@as(u32, 3), app.renderer3d.lamps_kept);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_views);

    app.setDebugView3D(.normals);
    _ = try app.step();
    try testing.expectEqual(@as(f32, 4), app.renderer3d.frame_data.debug_view);
    try testing.expectEqual(debug3d.View.normals, app.debugView3D());

    app.setEffect3D(.ssao, false);
    app.setEffect3D(.shadows, false);
    app.setEffect3D(.indirect_light, false);
    _ = try app.step();
    try testing.expect(app.renderer3d.screen_ao == null);
    try testing.expectEqual(@as(u32, 0), app.renderer3d.shadow_views);
    try testing.expectEqual(@as(f32, 0), app.renderer3d.frame_data.indirect);
    try testing.expect(!app.effect3D(.ssao));

    app.isolateLight3D(left);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.lamps_kept);
    app.isolateLight3D(.none);
    app.setEffect3D(.shadows, true);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 3), app.renderer3d.lamps_kept);
    try testing.expectEqual(@as(u32, 1), app.renderer3d.shadow_views);
}

test "the command line asks for a debug view and turns effects off" {
    const flags = try App.parseFlags(App.Flags, &.{ "game", "--debug-view", "shadow_atlas", "--effects-off", "ssao,glow", "--gpu-debug", "on" });
    const options = flags.apply(.{});
    try testing.expect(options.gpu_debug);
    try testing.expectError(error.InvalidValue, App.parseFlags(App.Flags, &.{ "game", "--gpu-debug", "maybe" }));
    try testing.expectEqual(debug3d.View.shadow_atlas, options.debug_3d.view);
    try testing.expect(!options.debug_3d.on.contains(.ssao) and !options.debug_3d.on.contains(.glow) and options.debug_3d.on.contains(.shadows));
}

/// The interface told of a texture already let go of: a mistake a frame
/// can be asked to draw.
const Gone = struct {
    var slot: [1]@import("fluxion_rhi").Texture = undefined;

    fn declare(app: *App) anyerror!void {
        app.interface.textures = &slot;
        app.ui.empty(.{ .width = .fixed(16), .height = .fixed(16), .image = .{ .texture = 0 } });
    }
};

test "a frame the graphics device refuses is said and passed over, and the program goes on" {
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io });
    defer app.destroy();
    app.interface.font = app.assets.loadSystemFont(.{ .atlas = 256 }) catch return error.SkipZigTest;
    var pixels: [4 * 4 * 4]u8 = @splat(255);
    const picture = try app.assets.textureFromPixels(4, 4, &pixels, .{});
    Gone.slot[0] = app.assets.get(picture).?.gpu;
    app.device.destroyTexture(Gone.slot[0]);
    try app.addSystem(.ui, "gone", Gone.declare);
    try app.startup();
    _ = try app.step();
    _ = try app.step();
    try testing.expect(std.mem.indexOf(u8, app.device.diagnostics(), "not alive") != null);
}

test "with motion asked for, the motion pass draws what moved since last frame and not what stood still, and every pixel's move is made" {
    const app = try headless();
    defer app.destroy();
    // Asked for by the debug view alone, not by temporal antialiasing.
    app.setScreenSpaceAa(.disabled);
    const eye = try looking(app);
    _ = try boxAt(app, -1, 0, 0);
    const mover = try boxAt(app, 1, 0, 0);
    app.renderer3d.debug.view = .motion_vectors;
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expect(r.geometry_drawn and r.motion_drawn and r.motion != null);
    // Nothing was anywhere before: nothing moved.
    try testing.expectEqual(@as(u32, 0), r.motion_draws);
    for (r.items.items) |item| try testing.expect(!r.movedOf(item));

    app.world.get(mover, Transform3D).?.position = .init(1.5, 0, 0);
    _ = try app.step();
    var moved: usize = 0;
    for (r.items.items) |item| moved += @intFromBool(r.movedOf(item));
    try testing.expectEqual(@as(usize, 1), moved);
    try testing.expect(r.motion_draws > 0);

    // Standing still again: drawn as the camera's move alone.
    _ = try app.step();
    try testing.expectEqual(@as(u32, 0), r.motion_draws);
    const still = r.previous_view_projection;
    // The camera moved: last frame's view is the one it was drawn with.
    app.world.get(eye, Transform3D).?.position = .init(0, 1, 5);
    _ = try app.step();
    try testing.expect(r.previous_view_projection.eql(still));
    try testing.expect(!r.frame_data.view_projection.eql(still));
    try testing.expect(r.frame_data.previous_view_projection.eql(still));

    // No motion asked for: no motion pass.
    r.debug.view = .none;
    _ = try app.step();
    try testing.expect(!r.motion_drawn and r.motion == null);
}

test "with temporal antialiasing asked for, each frame is drawn a different part of a pixel aside, its motion drawn without it, its soft shadows turned at each pixel, and gathered into the view's pictures" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    app.setScreenSpaceAa(.taa);
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expect(r.taa and r.geometry_drawn and r.motion_drawn);
    try testing.expectEqual(@as(usize, 1), app.smoothing.histories.kept.count());
    const first_jitter = r.jitter;
    try testing.expect(first_jitter[0] != 0 or first_jitter[1] != 0);
    // Within a pixel: on the screen, two over the picture's pixels a side.
    try testing.expect(@abs(first_jitter[2]) <= 0.5 and @abs(first_jitter[3]) <= 0.5);
    try testing.expectApproxEqAbs(first_jitter[2] * 2 / 64, first_jitter[0], 1e-6);
    // Soft shadows turned at each pixel, moved on with the frame.
    try testing.expectEqual(@as(f32, 1), r.frame_data.noise[0]);
    const first_noise = r.frame_data.noise[1];
    const pair = app.smoothing.histories.kept.values()[0];

    _ = try app.step();
    // The camera stood still: last frame's view is this frame's, without
    // the jitter this frame is drawn with - which is another.
    try testing.expect(!std.meta.eql(first_jitter, r.jitter));
    try testing.expect(!r.frame_data.view_projection.eql(r.frame_data.previous_view_projection));
    try testing.expect(app.smoothing.jitter.apply(r.previous_view_projection, app.smoothing.tracker.frame, 64, 64).eql(r.frame_data.view_projection));
    try testing.expectEqual(r.jitter, r.frame_data.jitter);
    try testing.expect(r.frame_data.noise[1] != first_noise);
    // Its pictures swapped: last frame's drawn into is read.
    try testing.expect(app.smoothing.histories.kept.values()[0].next != pair.next);

    // Turned off to look: drawn as it is, unmoved.
    r.debug.on.remove(.taa);
    _ = try app.step();
    try testing.expect(!r.taa and !r.motion_drawn);
    try testing.expectEqual(@as([4]f32, @splat(0)), r.frame_data.jitter);
    try testing.expectEqual(@as([4]f32, @splat(0)), r.frame_data.noise);
}

test "with temporal antialiasing and the world drawn smaller than the picture, it gathers at the picture's size over a longer cycle; drawn larger, at its own" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    app.setScreenSpaceAa(.taa);
    const r = &app.renderer3d;
    const Gathered = struct {
        fn size(a: *App) [2]u32 {
            for (a.smoothing.histories.kept.keys(), a.smoothing.histories.kept.values()) |key, held| if (key.slot == 0) return .{ held.width, held.height };
            return .{ 0, 0 };
        }
    };

    app.setScale3d(0.5);
    _ = try app.step();
    _ = try app.step();
    try testing.expect(r.taa and r.motion_drawn);
    try testing.expectEqual([2]u32{ 64, 64 }, Gathered.size(app));
    // A cycle of eight times the ratio squared, the jitter in the drawn
    // pixels - thirty-two a side.
    try testing.expectEqual(@as(u32, 32), r.jitter_cycle.length);
    try testing.expect(@abs(r.jitter[2]) <= 0.5 and @abs(r.jitter[3]) <= 0.5);
    try testing.expectApproxEqAbs(r.jitter[2] * 2 / 32, r.jitter[0], 1e-6);
    // The surfaces' pictures read a level finer, for the picture's detail.
    try testing.expectEqual(@as(f32, -1), r.frame_data.noise[2]);

    app.setScale3d(1);
    _ = try app.step();
    try testing.expectEqual([2]u32{ 64, 64 }, Gathered.size(app));
    try testing.expectEqual(@as(f32, 0), r.frame_data.noise[2]);
    try testing.expectEqual(app.smoothing.jitter.length, r.jitter_cycle.length);

    app.setScale3d(2);
    _ = try app.step();
    try testing.expectEqual([2]u32{ 128, 128 }, Gathered.size(app));
    try testing.expectEqual(app.smoothing.jitter.length, r.jitter_cycle.length);
}

test "a view an editor stops drawing for a while - its panel hidden - is drawn again from fresh pictures, none of those let go of read" {
    const app = try headless();
    defer app.destroy();
    _ = try boxAt(app, 0, 0, 0);
    var sun: Transform3D = .at(0, 10, 0);
    sun.lookAt(.init(1, 0, 0.5), .unit_y);
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true } });
    _ = try app.world.spawnWith(.{Environment{ .ssao = true, .god_rays = true, .sun_shafts = true }});
    _ = try app.world.spawnWith(.{components.Sky3D{}});
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.FogVolume{ .scattering = 1 } });
    app.setScreenSpaceAa(.taa);
    var eye: Transform3D = .at(0, 1, 5);
    eye.lookAt(.zero, .unit_y);
    const view: @import("view3d.zig").View3D = .{ .position = eye.position, .rotation = eye.rotation.quat(), .width = 32, .height = 32 };
    const texture = try app.device.createTexture(.{ .width = 32, .height = 32, .usage = .{ .sampled = true, .render_target = true }, .label = "scene panel" });
    defer app.device.destroyTexture(texture);

    for (0..3) |_| {
        try app.drawWorld3D(texture, view, .{ .preview = true, .antialias = true });
        _ = try app.step();
    }
    // Hidden: the frames go on without it, and what it gathered is let go of.
    for (0..8) |_| _ = try app.step();
    for (0..3) |_| {
        try app.drawWorld3D(texture, view, .{ .preview = true, .antialias = true });
        _ = try app.step();
    }
    try testing.expect(app.renderer3d.taa);
}

test "with moment shadow maps asked for, the shadows are read from a picture of their moments half the atlas's size, written as tiles are drawn, and let go of when not" {
    const app = try headless();
    defer app.destroy();
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    var sun: Transform3D = .at(0, 10, 0);
    sun.lookAt(.init(1, 0, 0.5), .unit_y);
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true, .shadow_cascades = .two } });
    app.setShadowFilter(.moments);
    _ = try app.step();
    const r = &app.renderer3d;
    if (!@import("shadow_moments.zig").supported(&app.device)) {
        // Smoothed as the highest of the others instead.
        try testing.expect(!r.moments_read and r.moments == null);
        try testing.expectEqual(@as(f32, 0), r.plan.block.atlas[3]);
        return;
    }
    try testing.expect(r.moments_read and r.shadow_views > 0);
    try testing.expectEqual(@as(f32, 1), r.plan.block.atlas[3]);
    try testing.expectEqual(r.atlas_size / 2, r.moments.?.size);
    const made = r.moments.?.texture.?;
    _ = try app.step();
    // Kept from frame to frame.
    try testing.expect(r.moments.?.texture.?.eql(made));

    app.setShadowFilter(.soft_medium);
    _ = try app.step();
    try testing.expect(!r.moments_read and r.moments == null);
    try testing.expectEqual(@as(f32, 0), r.plan.block.atlas[3]);
}

test "with temporal antialiasing the screen's effects and the sky gather over frames, each in its view's own pictures; without it, none does" {
    const app = try headless();
    defer app.destroy();
    const post3d = @import("post3d.zig");
    const sky = @import("sky.zig");
    _ = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    var sun: Transform3D = .at(0, 10, 0);
    sun.lookAt(.init(1, 0, 0.5), .unit_y);
    _ = try app.world.spawnWith(.{ sun, DirectionalLight3D{ .shadow = true } });
    _ = try app.world.spawnWith(.{Environment{ .ssao = true, .god_rays = true, .sun_shafts = true }});
    _ = try app.world.spawnWith(.{components.Sky3D{}});
    const kept = &app.smoothing.histories.kept;
    const Slot = struct {
        fn has(map: anytype, slot: u32) bool {
            for (map.keys()) |key| if (key.slot == slot) return true;
            return false;
        }
    };

    app.setScreenSpaceAa(.disabled);
    _ = try app.step();
    for ([_]u32{ post3d.occlusion_history, post3d.air_history }) |slot| try testing.expect(!Slot.has(kept, slot));
    // The sky's picture is its view's either way.
    try testing.expect(Slot.has(kept, sky.history_slot));

    app.setScreenSpaceAa(.taa);
    _ = try app.step();
    _ = try app.step();
    try testing.expect(app.renderer3d.taa and app.renderer3d.screen_ao != null);
    for ([_]u32{ post3d.occlusion_history, post3d.air_history, sky.history_slot }) |slot| try testing.expect(Slot.has(kept, slot));
    // The frame's number moves the effects' noise on.
    try testing.expectEqual(@as(f32, 1), app.renderer3d.post.?.camera.frame[0]);
}

test "temporal antialiasing is not drawn through an orthographic camera, nor without the project asking" {
    const app = try headless();
    defer app.destroy();
    app.setScreenSpaceAa(.disabled);
    var eye: Transform3D = .at(0, 0, 5);
    eye.lookAt(.zero, .unit_y);
    _ = try app.world.spawnWith(.{ eye, Camera3D{ .projection = .orthogonal } });
    _ = try boxAt(app, 0, 0, 0);
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expect(!r.taa and !r.motion_drawn);
    app.setScreenSpaceAa(.taa);
    _ = try app.step();
    try testing.expect(!r.taa and !r.motion_drawn);
    try testing.expectEqual(@as(usize, 0), app.smoothing.histories.kept.count());
}

test "a bent mesh's bones last frame go with it into the motion pass, one frame behind its bones now" {
    const app = try headless();
    defer app.destroy();
    const skeleton_table = @import("skeleton.zig");
    const math = @import("fluxion_math");
    const binds = [_]math.Mat4{ .identity, .fromTranslation(.init(0, -0.5, 0)) };
    var bones = [_]skeleton_table.Bone{
        .{ .name = "Low" },
        .{ .name = "High", .parent = 0, .rest = .{ .translation = .init(0, 0.5, 0) }, .inverse_bind = binds[1] },
    };
    const skeleton = try app.addSkeleton("bones", try skeleton_table.Skeleton.init(app.gpa, &bones));
    var bent = try mesh.box(app.gpa, .init(1, 1, 1));
    bent.skin = try app.gpa.alloc(mesh.SkinVertex, bent.vertices.len);
    for (bent.vertices, bent.skin) |v, *on| on.* = .{ .joints = .{ if (v.position[1] > 0) 1 else 0, 0, 0, 0 } };
    bent.bone_bounds = try mesh.boneBounds(app.gpa, bent.vertices, bent.skin, &binds);
    const handle = try app.addMesh("bent", bent);
    _ = try looking(app);
    const body = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Skeleton3D{ .skeleton = skeleton } });
    _ = try app.world.spawnWith(.{ Transform3D{}, MeshInstance3D{ .mesh = handle, .skeleton = body } });
    app.renderer3d.debug.view = .motion_vectors;
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expectEqual(@as(usize, 1), r.previous_skins.items.len);
    try testing.expectEqual(r.skins.items[0].bones[4], r.previous_skins.items[0].bones[4]);
    // Bent, it is drawn in the motion pass whether its place moved or not.
    try testing.expect(r.motion_draws > 0);

    app.setBonePosition(body, 1, .init(0, 2.5, 0));
    _ = try app.step();
    try testing.expectEqual([4]f32{ 0, 1, 0, 2 }, r.skins.items[0].bones[4]);
    try testing.expectEqual([4]f32{ 0, 1, 0, 0 }, r.previous_skins.items[0].bones[4]);
    _ = try app.step();
    try testing.expectEqual(r.skins.items[0].bones[4], r.previous_skins.items[0].bones[4]);
}

test "where the camera's front layers drew over the geometry pass's depth, the motion pass draws with a depth of its own" {
    const app = try headless();
    defer app.destroy();
    const eye = try looking(app);
    app.world.get(eye, Camera3D).?.front_layers = 2;
    _ = try boxAt(app, 0, 0, 0);
    const weapon = try boxAt(app, 0, 0, 3);
    try app.world.add(weapon, Appearance{ .render_layers = 2 });
    app.renderer3d.debug.view = .motion_vectors;
    _ = try app.step();
    const r = &app.renderer3d;
    try testing.expect(r.geometry_fronted and r.motion_drawn);
    // Everything solid is drawn there, so that what is in front hides it.
    try testing.expect(r.motion_draws >= 2);
}

test "a picture of the frame taken after it was drawn is the camera's view still: told the same last frame, not a view of its own" {
    const app = try headless();
    defer app.destroy();
    const eye = try looking(app);
    _ = try boxAt(app, 0, 0, 0);
    app.renderer3d.debug.view = .motion_vectors;
    _ = try app.step();
    app.world.get(eye, Transform3D).?.position = .init(0.5, 0, 5);
    _ = try app.step();
    const r = &app.renderer3d;
    const told = r.previous_view_projection;
    try testing.expect(!told.eql(r.frame_data.view_projection));
    const pixels = try app.capture(testing.allocator, 64, 64);
    defer testing.allocator.free(pixels);
    try testing.expect(r.previous_view_projection.eql(told));
}
