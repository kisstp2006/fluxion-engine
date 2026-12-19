// SPDX-License-Identifier: MIT OR Apache-2.0

//! A 2D world on a mesh: everything under a `World2D` - sprites, words,
//! lights, controls - is drawn into a picture of its own, not on the screen,
//! and that picture is the mesh's light. A tablet in the player's hands, a
//! terminal on a wall. Its controls answer the pointer through the mesh, with
//! no script: where the ray from the camera through the pointer meets it is
//! a point on the picture, by the mesh's UVs.
//!
//! **Which world.** An entity is in the world of the nearest `World2D` above
//! it, itself too, or the main one for none, and a 2D draw sees one world: a
//! `View`'s `world`. What draws the 2D layer asks a `Filter` made for the
//! draw, which finds out once whether there is any world but the main one,
//! and when there is not, asks nothing more.
//!
//! **A surface for each.** Each `World2D` keeps a picture, a layout and an
//! interface of its own, and a material made from the one its `Material3D`
//! names with the picture as its glow. It is the engine's while it runs and
//! never written anywhere: the entity's own `Material3D` stays as the scene
//! says.
//!
//! What is in it shares the game's physics, sounds and scripts, as a
//! `World3D`'s does.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");
const rhi = @import("fluxion_rhi");
const ui = @import("fluxion_ui");

const App = @import("../App.zig");
const Assets = @import("../assets/assets.zig");
const Interface = @import("../ui/interface.zig");
const hierarchy = @import("../scene/hierarchy.zig");
const components = @import("../scene/components.zig");
const MaterialHandle = @import("materials.zig").MaterialHandle;
const View = @import("view.zig").View;
const World2D = components.World2D;
const Camera2D = components.Camera2D;
const Transform2D = components.Transform2D;
const Material3D = @import("render3d_components.zig").Material3D;
const Material3DData = @import("render3d_components.zig").Material3DData;
const MeshInstance3D = @import("render3d_components.zig").MeshInstance3D;

const Entity = ecs.Entity;
const log = std.log.scoped(.fluxion_engine);

/// The `World2D` `entity` is in, or `.none` for the main world.
pub fn worldOf(world: *ecs.World, entity: Entity) Entity {
    var at = entity;
    var depth: usize = 0;
    while (!at.isNone() and depth < 1024) : (depth += 1) {
        if (world.has(at, World2D)) return at;
        at = hierarchy.parentOf(world, at);
    }
    return .none;
}

/// Whether any `World2D` is on.
pub fn anyWorld(world: *ecs.World) bool {
    return (ecs.Query(.{World2D}).count(world) catch return false) > 0;
}

/// What one draw sees.
pub const Filter = struct {
    /// Whether to ask at all: false where there is one world.
    asks: bool,
    world: Entity,

    pub fn of(world: *ecs.World, seen: Entity) Filter {
        return .{ .asks = anyWorld(world), .world = seen };
    }

    /// Whether `entity` is in the world the draw sees.
    pub fn admits(self: Filter, world: *ecs.World, entity: Entity) bool {
        if (!self.asks) return true;
        return worldOf(world, entity).eql(self.world);
    }
};

/// A world's picture and what lays it out and draws it.
pub const Surface = struct {
    layout: ui.Ui,
    interface: Interface = .{},
    picture: Assets.TextureHandle,
    material: MaterialHandle = .none,
    /// The pictures and the boxes its controls left for materials: the
    /// control tree's while it lays it out and draws it.
    textures: std.ArrayList(rhi.Texture) = .empty,
    customs: std.ArrayList(@import("../ui/control_tree.zig").Custom) = .empty,
    /// Laid out since it was last drawn.
    laid: bool = false,
    /// The left button went down on it and is not up yet, and where the
    /// pointer last was on it: a drag off its edge keeps its place.
    pressing: bool = false,
    was_down: bool = false,
    last: [2]f32 = .{ -1, -1 },
};

pub const Worlds = struct {
    surfaces: std.array_hash_map.Auto(Entity, *Surface) = .empty,

    pub fn deinit(self: *Worlds, gpa: Allocator) void {
        for (self.surfaces.values()) |surface| free(gpa, surface);
        self.surfaces.deinit(gpa);
        self.* = .{};
    }

    /// The material `entity` is drawn with for showing its world, where it
    /// has one.
    pub fn materialOn(self: *const Worlds, entity: Entity) ?MaterialHandle {
        if (self.surfaces.count() == 0) return null;
        const surface = self.surfaces.get(entity) orelse return null;
        return if (surface.material.isNone()) null else surface.material;
    }

    /// The layout `entity`'s world is laid out in.
    pub fn layoutOf(self: *Worlds, entity: Entity) ?*ui.Ui {
        const surface = self.surfaces.get(entity) orelse return null;
        return &surface.layout;
    }

    pub fn clear(self: *Worlds, app: *App) void {
        for (self.surfaces.values()) |surface| letGo(app, surface);
        self.surfaces.clearRetainingCapacity();
    }

    /// Let go of the surfaces of worlds that are gone, or are worlds no more.
    pub fn forgetDead(self: *Worlds, app: *App) void {
        var at = self.surfaces.count();
        while (at > 0) {
            at -= 1;
            const entity = self.surfaces.keys()[at];
            if (app.world.isAlive(entity) and app.world.has(entity, World2D)) continue;
            letGo(app, self.surfaces.values()[at]);
            self.surfaces.swapRemoveAt(at);
        }
    }
};

fn free(gpa: Allocator, surface: *Surface) void {
    surface.layout.deinit();
    surface.interface.deinit();
    surface.textures.deinit(gpa);
    surface.customs.deinit(gpa);
    gpa.destroy(surface);
}

fn letGo(app: *App, surface: *Surface) void {
    app.assets.unload(surface.picture);
    if (!surface.material.isNone()) app.unloadMaterial(surface.material);
    free(app.gpa, surface);
}

/// `entity`'s surface, at the size it says now.
fn surfaceOf(app: *App, entity: Entity, held: World2D) !*Surface {
    const filter: rhi.Filter = if (held.filter == .linear) .linear else .nearest;
    if (app.worlds2d.surfaces.get(entity)) |surface| {
        try app.assets.resizeRenderTexture(surface.picture, held.width, held.height, filter, held.clear_color.array());
        return surface;
    }
    const picture = try app.assets.addRenderTexture(held.width, held.height, filter, held.clear_color.array(), app.drawnUpsideDown(), "2D world");
    errdefer app.assets.unload(picture);
    const surface = try app.gpa.create(Surface);
    errdefer app.gpa.destroy(surface);
    surface.* = .{ .layout = .init(app.gpa), .picture = picture };
    surface.interface.scale = 1;
    try app.worlds2d.surfaces.put(app.gpa, entity, surface);
    return surface;
}

/// The picture a `World2D` draws, as a texture: to show it on something else
/// from code, as `App.viewTexture` does.
pub fn pictureOf(app: *App, entity: Entity) !Assets.TextureHandle {
    const held = app.world.get(entity, World2D) orelse return error.NotAView;
    return (try surfaceOf(app, entity, held.*)).picture;
}

/// The material the mesh beside a world is drawn with: the one its
/// `Material3D` names, as it is now, with the picture as all the light it
/// gives off. None for a world with no mesh beside it.
fn showOnMesh(app: *App, entity: Entity, held: World2D, surface: *Surface) !void {
    if (!app.world.has(entity, MeshInstance3D)) return;
    const named: MaterialHandle = if (app.world.get(entity, Material3D)) |own| own.material else .none;
    // With none named, a screen and nothing else: it mirrors no lamp, so what
    // it shows is the colour it is. A material named says how it shines.
    var look: Material3DData = if (app.materials.get(named)) |base| base.* else .{ .specular = 0, .roughness = 1 };
    look.emission_texture = surface.picture;
    look.emission = .white;
    look.emission_energy = held.energy;
    look.emission_mode = .multiply;
    look.albedo_color = .black;
    look.albedo_texture = .none;
    if (app.materials.get(surface.material)) |kept| {
        kept.* = look;
        return;
    }
    var name: [64]u8 = undefined;
    surface.material = try app.addMaterial(std.mem.print(&name, "#world-2d-{d}-{d}", .{ entity.index, entity.generation }) catch "#world-2d", look);
}

/// What a world is seen through: a `Camera2D` in it, the one with the highest
/// `priority`, or with none its origin at the picture's top left and a unit
/// to the pixel.
pub fn viewOf(app: *App, entity: Entity, held: World2D) View {
    const width: f32 = @floatFromInt(@max(held.width, 1));
    const height: f32 = @floatFromInt(@max(held.height, 1));
    var view: View = .screen(width, height);
    var priority: ?i32 = null;
    var it = ecs.Query(.{ Transform2D, Camera2D }).over(&app.world) catch return view;
    while (it.next()) |chunk| {
        for (chunk.slice(Camera2D), chunk.entities) |camera, seen| {
            if (!camera.active or app.world.has(seen, components.RenderView)) continue;
            if (priority) |best| if (camera.priority <= best) continue;
            if (!worldOf(&app.world, seen).eql(entity)) continue;
            const placed = app.drawnTransform(seen) orelse continue;
            view = .through(camera, placed, width, height);
            priority = camera.priority;
        }
    }
    view.world = entity;
    return view;
}

/// Where the ray through the pointer meets a world's mesh, if it does.
const Met = struct { t: f32, at: [2]f32 };

fn pointerOn(app: *App, entity: Entity, held: World2D) ?Met {
    if (!held.interactive or app.input.pointer.locked or !app.input.pointer.inside) return null;
    if (!app.isVisibleInTree(entity)) return null;
    const instance = app.world.get(entity, MeshInstance3D) orelse return null;
    const kept = (app.meshDrawnBy(entity, instance.*) catch return null) orelse return null;
    const camera = app.currentCamera3D() orelse return null;
    const view = app.cameraView3D(camera) orelse return null;
    const placed = app.worldTransform3D(entity) orelse return null;
    const model = placed.matrix();
    const inverse = model.inverse() orelse return null;
    const ray = view.rayThrough(app.pointerOnScreen());
    const named: MaterialHandle = if (app.world.get(entity, Material3D)) |own| own.material else .none;
    const two_sided = if (app.materials.get(named)) |look| look.cull != .back else false;
    const local: math.Ray = .init(inverse.mulPoint(ray.origin), inverse.mulDir(ray.direction));
    const met = kept.mesh.hitOn(local, two_sided) orelse return null;
    const point = model.mulPoint(local.origin.add(local.direction.scale(met.t)));
    // A wall before it stops the pointer, as it hides what is behind.
    if (app.castRay3D(ray.origin, point, 0xFFFF_FFFF, false)) |before| {
        if (!before.collider.eql(entity) and before.fraction < 0.999) return null;
    }
    return .{ .t = point.sub(ray.origin).len(), .at = .{ met.uv[0] * @as(f32, @floatFromInt(held.width)), met.uv[1] * @as(f32, @floatFromInt(held.height)) } };
}

/// Lay out every world's controls: the game's frame, with their pointer.
/// Called by the control tree between its own roots and what it forgets, so
/// what the pointer left in a world is said as anywhere.
pub fn layoutAll(app: *App, dt: f32) !void {
    if (!anyWorld(&app.world)) return;
    // The one nearest the camera has the pointer.
    var nearest: ?struct { entity: Entity, met: Met } = null;
    if (!app.ui.wantsPointer()) {
        var it = try ecs.Query(.{World2D}).over(&app.world);
        while (it.next()) |chunk| {
            for (chunk.slice(World2D), chunk.entities) |held, entity| {
                if (!held.active) continue;
                const met = pointerOn(app, entity, held) orelse continue;
                if (nearest) |best| if (best.met.t <= met.t) continue;
                nearest = .{ .entity = entity, .met = met };
            }
        }
    }
    var it = try ecs.Query(.{World2D}).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(World2D), chunk.entities) |held, entity| {
            if (!held.active) continue;
            const surface = try surfaceOf(app, entity, held);
            const met: ?Met = if (nearest) |best| (if (best.entity.eql(entity)) best.met else null) else null;
            const down = app.input.buttonDown(.left);
            if (!down) surface.pressing = false else if (!surface.was_down and met != null) surface.pressing = true;
            surface.was_down = down;
            if (met) |on| surface.last = on.at;
            const touched = met != null or surface.pressing;
            const pointer: Interface.Pointer = if (touched)
                .{ .x = surface.last[0], .y = surface.last[1], .down = surface.pressing }
            else
                .{ .x = -1, .y = -1, .down = false };
            try surface.interface.feedAt(app.gpa, &surface.layout, &app.input, &app.clipboard, dt, pointer);
            try layOut(app, entity, held, surface, held.interactive);
        }
    }
}

fn layOut(app: *App, entity: Entity, held: World2D, surface: *Surface, interactive: bool) !void {
    const faces = app.interface.fillFaces(&app.assets);
    const layout = &surface.layout;
    if (!faces.isEmpty()) layout.setMeasurer(Interface.measurer(faces));
    const width: f32 = @floatFromInt(@max(held.width, 1));
    const height: f32 = @floatFromInt(@max(held.height, 1));
    surface.interface.scale = 1;
    layout.begin(surface.interface.surface(width, height));
    layout.open(.{ .width = .grow, .height = .grow });
    try app.control_tree.layOutWorld(app, layout, viewOf(app, entity, held), interactive, &surface.textures, &surface.customs);
    layout.close();
    surface.interface.commands = try layout.end();
    surface.interface.textures = surface.textures.items;
    surface.interface.custom = app.interface.custom;
    surface.laid = true;
}

/// Draw what each world holds into its picture: before the screen, so what
/// shows it shows this frame's. In an editor, which runs no game's frame, its
/// controls are laid out here, answering nothing.
pub fn drawAll(app: *App) !void {
    if (!anyWorld(&app.world)) return;
    var it = try ecs.Query(.{World2D}).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(World2D), chunk.entities) |held, entity| {
            if (!held.active) continue;
            const surface = try surfaceOf(app, entity, held);
            try showOnMesh(app, entity, held, surface);
            if (!surface.laid) try layOut(app, entity, held, surface, false);
            surface.laid = false;
            const gpu = (app.assets.get(surface.picture) orelse continue).gpu;
            try app.sprites.draw(app.gpa, &app.world, &app.assets, &app.tile_sets, &app.snapshots, &app.inherited, .{ .texture = gpu }, viewOf(app, entity, held), held.clear_color, app.time.alpha());
            const width: f32 = @floatFromInt(@max(held.width, 1));
            const height: f32 = @floatFromInt(@max(held.height, 1));
            try app.control_tree.drawWorld(app, &surface.interface, &surface.customs, .{ .texture = gpu }, width, height);
        }
    }
}

test "an entity is in the world of the nearest World2D above it, and a draw sees one world" {
    const app = try App.create(testing.allocator, .{ .headless = true });
    defer app.destroy();
    const outside = try app.world.spawnWith(.{Transform2D{}});
    const tablet = try app.world.spawnWith(.{World2D{}});
    const label = try app.world.spawnWith(.{ Transform2D{}, components.Parent.of(tablet) });
    const deep = try app.world.spawnWith(.{ Transform2D{}, components.Parent.of(label) });
    try testing.expect(worldOf(&app.world, outside).isNone());
    try testing.expect(worldOf(&app.world, tablet).eql(tablet));
    try testing.expect(worldOf(&app.world, deep).eql(tablet));

    const main = Filter.of(&app.world, .none);
    try testing.expect(main.admits(&app.world, outside));
    try testing.expect(!main.admits(&app.world, deep));
    const on_it = Filter.of(&app.world, tablet);
    try testing.expect(on_it.admits(&app.world, deep));
    try testing.expect(!on_it.admits(&app.world, outside));
}

test "a mesh's World2D draws its own picture, its controls are out of the main layout, and a press through the mesh presses a button with no script" {
    const app = try App.create(testing.allocator, .{ .headless = true, .width = 320, .height = 240, .io = testing.io });
    defer app.destroy();
    _ = app.assets.loadSystemFont(.{ .atlas = 128 }) catch return error.SkipZigTest;
    try app.useControlNodes();
    const control = @import("../ui/control.zig");
    const r3d = @import("render3d_components.zig");
    const Transform3D = components.Transform3D;

    _ = try app.world.spawnWith(.{ Transform3D.at(0, 0, 3), r3d.Camera3D{} });
    // A plane facing the camera, its middle in the middle of the screen.
    const screen = try app.world.spawnWith(.{
        Transform3D{ .rotation = .of(math.Quat.fromEuler(std.math.pi / 2.0, 0, 0)) },
        r3d.PrimitiveMesh3D{ .shape = .plane, .size = .init(2, 1, 2) },
        r3d.MeshInstance3D{},
        World2D{ .width = 200, .height = 200 },
    });
    const button = try app.world.spawnWith(.{
        control.Control{ .width = .{ .mode = .grow }, .height = .{ .mode = .grow } },
        control.Button{},
        components.Parent.of(screen),
    });
    const beside = try app.world.spawnWith(.{ Transform2D{}, components.Parent.of(screen) });
    const Heard = struct {
        var count: u32 = 0;
        fn pressed(_: *App, _: struct {}) !void {
            count += 1;
        }
    };
    Heard.count = 0;
    try app.signal(button, control.Button, .pressed).connectFn(Heard.pressed, .{});

    for (0..2) |_| _ = try app.step();
    var id: [48]u8 = undefined;
    const name = control.idOf(&id, button);
    try testing.expect(app.ui.boxOf(name) == null);
    const surface = app.worlds2d.surfaces.get(screen).?;
    try testing.expectEqual(@as(f32, 200), surface.layout.boxOf(name).?.width);
    try testing.expect(app.worlds2d.materialOn(screen) != null);
    try testing.expect(worldOf(&app.world, beside).eql(screen));
    // The picture is a view's, as any texture: code may put it elsewhere.
    try testing.expect(std.meta.eql(try app.viewTexture(screen), surface.picture));

    // Pressed and let go in the middle of the window, through the mesh.
    app.input.apply(.{ .cursor = .{ .window = .none, .x = 160, .y = 120, .dx = 0, .dy = 0 } });
    _ = try app.step();
    try testing.expect(surface.last[0] > 90 and surface.last[0] < 110);
    app.input.apply(.{ .mouse_button = .{ .window = .none, .button = .left, .action = .press, .mods = .{}, .x = 160, .y = 120 } });
    _ = try app.step();
    app.input.apply(.{ .mouse_button = .{ .window = .none, .button = .left, .action = .release, .mods = .{}, .x = 160, .y = 120 } });
    _ = try app.step();
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), Heard.count);

    // Gone, its picture and material go with it.
    try app.despawnTree(screen);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.worlds2d.surfaces.count());
}
