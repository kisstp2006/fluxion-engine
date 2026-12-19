// SPDX-License-Identifier: MIT OR Apache-2.0

//! Entities and components switched off: there, and doing nothing.
//!
//! An entity switched off is not drawn, does not collide, plays nothing and
//! runs no script, and neither does anything that hangs from it - while all
//! of it stays as it was, to be read, edited and switched on again. A
//! component switched off is as if it were not on its entity: a light that
//! does not shine, a collider nothing touches.
//!
//! Both are `fluxion-ecs`'s own: an entity switched off carries an
//! `ecs.Inactive`, which every query passes over, and a component switched
//! off is held under its disabled twin, which nothing asking for the
//! component finds. So a system needs to do nothing to leave them alone.
//! What one that keeps something per entity - a body, a voice, an instance
//! of a script - has to do is let it go where the entity is no longer
//! active: `World.isActive`, `World.getActive`.
//!
//! What hangs from an entity switched off is switched off with it, without
//! being switched off itself: its own `enabled` is still what it was, and
//! it comes back on with its ancestor - unless it was switched off itself
//! too. That is the `ecs.Inactive.itself` of each, and `settle` keeps the
//! rest in step with it: when an entity is switched, when one is given
//! another parent, and once a frame for what was spawned under one
//! switched off.
//!
//! A scene writes `"enabled": false` on what was switched off itself, and
//! on each component switched off, and reads it back so.

const std = @import("std");
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const App = @import("../App.zig");

const Entity = ecs.Entity;
const Inactive = ecs.Inactive;

/// Switch an entity on or off itself: see the module comment. What hangs
/// from it follows at once.
pub fn setEnabled(app: *App, entity: Entity, on: bool) (ecs.World.Error || error{NoSuchEntity})!void {
    const world = &app.world;
    if (!world.isAlive(entity)) return error.NoSuchEntity;
    if (on) {
        const held = world.getConst(entity, Inactive) orelse return;
        if (!held.itself) return;
        // Still off for its ancestor's sake, where that is off.
        if (world.has(app.parentOf(entity), Inactive)) {
            try world.add(entity, Inactive{ .itself = false });
        } else {
            try world.remove(entity, Inactive);
        }
    } else {
        try world.add(entity, Inactive{ .itself = true });
    }
    try settle(app);
}

/// `setEnabled`, leaving what hangs from it as it is until the next
/// `settle`: for a reader that settles once, the whole scene read.
pub fn setOwn(app: *App, entity: Entity, on: bool) ecs.World.Error!void {
    const world = &app.world;
    if (on) {
        const held = world.getConst(entity, Inactive) orelse return;
        if (held.itself) try world.remove(entity, Inactive);
    } else {
        world.add(entity, Inactive{ .itself = true }) catch |err| switch (err) {
            error.NoSuchEntity => return,
            else => |other| return other,
        };
    }
}

/// Whether an entity is switched on itself, whatever its ancestors are.
/// False for one that is not alive.
pub fn isEnabled(app: *const App, entity: Entity) bool {
    if (!app.world.isAlive(entity)) return false;
    const held = app.world.getConst(entity, Inactive) orelse return true;
    return !held.itself;
}

/// Bring what hangs from what is switched off in step with it: switched off
/// under one switched off, and on again where nothing above it is - each
/// one's own switch left as it was. What is in step already costs nothing
/// but finding it: a world with nothing switched off is not walked at all.
pub fn settle(app: *App) Allocator.Error!void {
    const world = &app.world;
    const id = world.findId(Inactive) orelse return;
    const gpa = app.gpa;

    // Each entity that is off, and whether by itself.
    var off: std.AutoArrayHashMapUnmanaged(Entity, bool) = .empty;
    defer off.deinit(gpa);
    for (world.archetypeSlice()) |*archetype| {
        if (archetype.len() == 0 or !archetype.signature().contains(id)) continue;
        const column = archetype.columnOf(id).?;
        for (archetype.entities.items, 0..) |entity, row| {
            const held: *const Inactive = @ptrCast(@alignCast(column.at(row)));
            try off.put(gpa, entity, held.itself);
        }
    }
    if (off.count() == 0) return;

    // What ought to be off: what is off itself, and everything under it.
    var wanted: std.AutoHashMapUnmanaged(Entity, void) = .empty;
    defer wanted.deinit(gpa);
    var walk: std.ArrayList(Entity) = .empty;
    defer walk.deinit(gpa);
    for (off.keys(), off.values()) |entity, itself| {
        if (itself) try walk.append(gpa, entity);
    }
    while (walk.pop()) |entity| {
        const seen = try wanted.getOrPut(gpa, entity);
        if (seen.found_existing) continue;
        try walk.appendSlice(gpa, app.children(entity));
    }

    // Found first and moved after: a move changes the world the children
    // were read from.
    var on_again: std.ArrayList(Entity) = .empty;
    defer on_again.deinit(gpa);
    for (off.keys(), off.values()) |entity, itself| {
        if (!itself and !wanted.contains(entity)) try on_again.append(gpa, entity);
    }
    var off_now: std.ArrayList(Entity) = .empty;
    defer off_now.deinit(gpa);
    var it = wanted.keyIterator();
    while (it.next()) |entity| {
        if (!off.contains(entity.*)) try off_now.append(gpa, entity.*);
    }
    for (on_again.items) |entity| world.remove(entity, Inactive) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        error.TooManyComponents => unreachable,
    };
    for (off_now.items) |entity| world.add(entity, Inactive{ .itself = false }) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        error.TooManyComponents, error.NoSuchEntity => unreachable,
    };
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

const testing = std.testing;
const components = @import("components.zig");

test "an entity switched off takes what hangs from it along, and each keeps its own switch" {
    const app = try App.create(testing.allocator, .{ .headless = true, .frames = 1 });
    defer app.destroy();

    const door = try app.world.spawnWith(.{components.Transform2D{}});
    const handle = try app.newEntity(door);
    const knob = try app.newEntity(handle);
    const other = try app.world.spawnWith(.{components.Transform2D{}});
    try testing.expectEqual(@as(usize, 2), try ecs.Query(.{components.Transform2D}).count(&app.world));

    try setEnabled(app, door, false);
    try testing.expect(!isEnabled(app, door));
    try testing.expect(isEnabled(app, handle));
    try testing.expect(!app.world.isActive(handle) and !app.world.isActive(knob));
    try testing.expect(app.world.isActive(other));
    try testing.expectEqual(@as(usize, 1), try ecs.Query(.{components.Transform2D}).count(&app.world));

    // Switched off itself too, it stays off when its ancestor comes back.
    try setEnabled(app, handle, false);
    try setEnabled(app, door, true);
    try testing.expect(app.world.isActive(door));
    try testing.expect(!app.world.isActive(handle) and !app.world.isActive(knob));
    try setEnabled(app, handle, true);
    try testing.expect(app.world.isActive(knob));

    // Spawned under one switched off, it is off once settled; moved out
    // from under it, it is on again.
    try setEnabled(app, door, false);
    const late = try app.world.spawn();
    try app.world.add(late, components.Parent.of(door));
    try settle(app);
    try testing.expect(!app.world.isActive(late) and isEnabled(app, late));
    try app.setParent(handle, .none, false);
    try testing.expect(app.world.isActive(handle) and app.world.isActive(knob));
}

test "a scene keeps what is switched off, itself and in its components, and reads what the old ones said" {
    const scene = @import("scene.zig");
    const lights = @import("../render/lights.zig");
    const physics = @import("../physics/physics_components.zig");
    const app = try App.create(testing.allocator, .{ .headless = true, .frames = 1 });
    defer app.destroy();

    const door = try app.world.spawnWith(.{ components.Transform2D{}, lights.PointLight2D{} });
    try app.setName(door, "Door");
    const knob = try app.newEntity(door);
    try app.setName(knob, "Knob");
    try app.world.add(knob, components.Transform2D{});
    try setEnabled(app, door, false);
    try app.setComponentEnabled(door, "PointLight2D", false);
    try testing.expect(!app.isComponentEnabled(door, "PointLight2D"));
    try testing.expectError(error.AlwaysOn, app.setComponentEnabled(door, "Transform2D", false));

    const saved = try scene.write(app, testing.allocator, .{});
    defer testing.allocator.free(saved);
    try testing.expect(std.mem.indexOf(u8, saved, "\"enabled\":false") != null or std.mem.indexOf(u8, saved, "\"enabled\": false") != null);
    app.clearWorld();
    _ = try scene.read(app, saved, .{});
    const read_door = app.find("Door").?;
    const read_knob = app.find("Knob").?;
    try testing.expect(!isEnabled(app, read_door));
    // What hangs from it is off with it, and on itself.
    try testing.expect(isEnabled(app, read_knob) and !app.isActive(read_knob));
    try testing.expect(!app.isComponentEnabled(read_door, "PointLight2D"));
    try testing.expect(app.world.getEvenDisabled(read_door, lights.PointLight2D) != null);

    // A collider from before every component could be switched off said
    // `disabled`; a light said `enabled` of its own.
    app.clearWorld();
    _ = try scene.read(app,
        \\{"fluxion_scene": 3, "entities": [
        \\  {"name": "Trapdoor", "Transform2D": {}, "Collider2D": {"disabled": true}},
        \\  {"name": "Lamp", "Transform2D": {}, "PointLight2D": {"enabled": false, "energy": 2}}
        \\]}
    , .{});
    const trapdoor = app.find("Trapdoor").?;
    try testing.expect(app.world.isDisabled(trapdoor, physics.Collider2D));
    const lamp = app.find("Lamp").?;
    try testing.expect(app.world.isDisabled(lamp, lights.PointLight2D));
    try testing.expectEqual(@as(f32, 2), app.world.getEvenDisabled(lamp, lights.PointLight2D).?.energy);
}

