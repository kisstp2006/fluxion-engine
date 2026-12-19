// SPDX-License-Identifier: MIT OR Apache-2.0

//! Avatars: a model that is a person, as one - which of its bones is which
//! of a person's, and where it looks.
//!
//! ```zig
//! if (app.humanBone(avatar, .head)) |head| app.setBoneRotation(head.entity, head.bone.?, turn);
//! app.world.get(avatar, fx.LookAt3D).?.* = .{ .mode = .camera };
//! ```
//!
//! A VRM's root has an `Avatar3D` that names its model, and the app keeps
//! the model's `Rig` under the model's path: for each of a person's bones,
//! the entity it is found by from the root - a bone of the `Skeleton3D` on
//! that entity, or the entity itself - and how its eyes turn.
//! `App.humanBone` finds one.
//!
//! **Its look.** A `LookAt3D` beside it says what it looks at: nothing; the
//! way its `yaw` and `pitch` say, which an animation keys; an entity; or the
//! camera the screen is seen through. Each frame, after the game's systems
//! and before its expressions are drawn, `update` works out how far to its
//! left and how far up what it looks at is - from its eyes, a little above
//! its head bone as its VRM says, against the way it faces with its head
//! turned as it is now - and has its eyes follow as far as its VRM's maps
//! say: by turning its eye bones from where they are at rest, or by making
//! its `look*` expressions. Its eyes are its look's then: a turn an
//! animation gives them is drawn over. Its `eye_range` follows what it
//! looks at by its own angle instead, for a VRM whose maps hardly move its
//! eyes. Set to look at nothing, its eyes go back to rest once, and are
//! then left as an animation or a script turns them.
//!
//! **What it says of itself.** The rig keeps its VRM's meta - its name,
//! its authors, its licence and what that allows - which `App.avatarMeta`
//! gives a game to show or to keep to.
//!
//! **What swings on it.** The rig keeps its spring bones too, which a
//! `SpringBones3D` beside its `Avatar3D` swings: see `springs.zig`.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");
const Quat = math.Quat;
const Vec3 = math.Vec3;

const App = @import("../App.zig");
const attr = @import("../reflect/attr.zig");
const fixed_text = @import("../reflect/fixed_text.zig");
const vrm = @import("../assets/vrm.zig");
const expressions = @import("expressions.zig");
const springs = @import("springs.zig");
const humanoid = @import("humanoid.zig");
const Transform3D = @import("../scene/transform3d.zig").Transform3D;

pub const HumanBone = vrm.HumanBone;
pub const Meta = vrm.Meta;

/// How long the path of the model an `Avatar3D` names may be.
pub const path_len = expressions.path_len;

/// Which model's person the entity it is on is the root of: see the
/// module.
pub const Avatar3D = extern struct {
    /// The model, by its path.
    avatar: [path_len]u8 = @splat(0),

    pub const reflect_name = "Avatar3D";
    pub const reflect_fields = .{
        .avatar = .{attr.Doc{ .text = "The model whose person this is, by its path: a VRM's own" }},
    };

    /// One for the model at `source`.
    pub fn of(source: []const u8) Avatar3D {
        var out: Avatar3D = .{};
        fixed_text.set(&out.avatar, source);
        return out;
    }

    /// The model, by its path.
    pub fn avatarPath(self: *const Avatar3D) []const u8 {
        return fixed_text.get(&self.avatar);
    }
};

/// What an avatar looks at.
pub const LookMode = enum(u8) {
    /// Nothing: its eyes go back to rest once, and are then left as an
    /// animation or a script turns them.
    none,
    /// The way its `LookAt3D`'s `yaw` and `pitch` say.
    angles,
    /// The entity its `LookAt3D`'s `target` names.
    entity,
    /// The camera the screen is seen through in 3D.
    camera,
};

/// Where the avatar whose root it is on looks: see the module.
pub const LookAt3D = extern struct {
    mode: LookMode = .none,
    /// What it looks at, for `.entity`.
    target: ecs.Entity = .none,
    /// How far to its left what it looks at is, in degrees - to its right
    /// below nought - from the way it faces: what `.angles` looks by, and
    /// what an entity or the camera is worked out to be each frame.
    yaw: f32 = 0,
    /// How far up, in degrees: down below nought.
    pitch: f32 = 0,
    /// How far its eyes follow what it looks at, in degrees each way: one
    /// to one up to this far - its look expressions all the way here - in
    /// place of its VRM's maps; nought for the maps.
    eye_range: f32 = 0,
    /// Whether its look turned its eyes, to be put back at rest once it
    /// looks at nothing: the engine's.
    turned: bool = false,

    pub const reflect_name = "LookAt3D";
    pub const reflect_fields = .{
        .mode = .{attr.Doc{ .text = "What it looks at: nothing, the way its yaw and pitch say, the target, or the camera" }},
        .target = .{attr.Doc{ .text = "The entity it looks at, when it looks at one" }},
        .yaw = .{ attr.Range{ .min = -180, .max = 180 }, attr.Doc{ .text = "How far to its left it looks, in degrees: to its right below 0" } },
        .pitch = .{ attr.Range{ .min = -90, .max = 90 }, attr.Doc{ .text = "How far up it looks, in degrees: down below 0" } },
        .eye_range = .{ attr.Range{ .min = 0, .max = 90 }, attr.Doc{ .text = "How far its eyes follow what it looks at, in degrees, one to one: 0 for as far as its VRM's maps say" } },
        .turned = .{ attr.Hidden{}, attr.Unsaved{} },
    };

    /// The maps its eyes follow by: `rig`'s, or its `eye_range`'s.
    pub fn mapsOf(self: *const LookAt3D, rig: *const Rig) vrm.LookAt {
        var out = rig.look_at;
        if (!(self.eye_range > 0)) return out;
        const range: vrm.RangeMap = .{ .input_max = self.eye_range, .output_scale = switch (out.kind) {
            .bone => self.eye_range,
            .expression => 1,
        } };
        inline for (.{ "horizontal_inner", "horizontal_outer", "vertical_down", "vertical_up" }) |map| @field(out, map) = range;
        return out;
    }
};

/// Where one of a person's bones is from the avatar's root: the entity at
/// `path` - "" for the root - and its `Skeleton3D`'s bone called `bone`, or
/// the entity itself where `bone` is "".
pub const Place = struct {
    path: []const u8,
    bone: []const u8 = "",
};

/// An eye its look turns: where it is, and how it and what it turns from -
/// its parent bone, or its entity's parent - are turned at rest, in the
/// model's space.
pub const Eye = struct {
    place: Place,
    rest: Quat,
    parent_rest: Quat,
};

/// How one of a person's bones is turned at rest, and how what it turns
/// from is - its parent bone, or its entity's parent - in its model's
/// space: what a person's animation turns it from. See `humanoid.zig`.
pub const Rest = struct {
    turn: Quat = .identity,
    parent_turn: Quat = .identity,
};

/// A model's person: its bones, and how it looks. All in its arena.
pub const Rig = struct {
    arena: std.heap.ArenaAllocator,
    bones: std.EnumArray(HumanBone, ?Place) = .initFill(null),
    /// How each of its bones is turned at rest: see `Rest`. Nothing turned
    /// for one it has not.
    rests: std.EnumArray(HumanBone, Rest) = .initFill(.{}),
    /// Where its hips are at rest, in its model's space: how high a
    /// person's animation's hips are put, as far up as these are.
    hips_rest: Vec3 = .init(0, 1, 0),
    /// Where what its hips hang from is at rest, in its model's space -
    /// their parent bone, their skeleton's entity, or their entity's parent:
    /// where a person's animation's place for them is brought into.
    hips_parent: math.Transform = .identity,
    look_at: vrm.LookAt = .{},
    /// The turn from facing +Z to the way it faces, in its model's space.
    facing: Quat = .identity,
    /// How its head is turned at rest, in its model's space.
    head_rest: Quat = .identity,
    left_eye: ?Eye = null,
    right_eye: ?Eye = null,
    /// What its VRM says of it, its words in `arena`.
    meta: vrm.Meta = .{},
    /// What swings on it, each spring before those it carries, and what
    /// keeps them out: see `springs.zig`.
    springs: []const springs.Spring = &.{},
    colliders: []const springs.Collider = &.{},

    pub fn init(gpa: Allocator) Rig {
        return .{ .arena = .init(gpa) };
    }

    pub fn deinit(self: *Rig) void {
        self.arena.deinit();
    }
};

/// What the app keeps of each model of a kind, by the model's path: each a
/// `T` that `deinit` lets go of.
pub fn ByModel(comptime T: type) type {
    return struct {
        map: std.StringHashMapUnmanaged(T) = .empty,

        const Self = @This();

        pub fn deinit(self: *Self, gpa: Allocator) void {
            var it = self.map.iterator();
            while (it.next()) |entry| {
                gpa.free(entry.key_ptr.*);
                entry.value_ptr.deinit();
            }
            self.map.deinit(gpa);
            self.* = .{};
        }

        /// Keep `value` as the model at `source`'s: the table's from here,
        /// unless this fails. One kept before for it is let go of.
        pub fn put(self: *Self, gpa: Allocator, source: []const u8, value: T) Allocator.Error!void {
            const entry = try self.map.getOrPut(gpa, source);
            if (entry.found_existing) {
                entry.value_ptr.deinit();
            } else {
                entry.key_ptr.* = gpa.dupe(u8, source) catch |err| {
                    self.map.removeByPtr(entry.key_ptr);
                    return err;
                };
            }
            entry.value_ptr.* = value;
        }

        /// What is kept of the model at `source`.
        pub fn get(self: *const Self, source: []const u8) ?*const T {
            return self.map.getPtr(source);
        }

        /// Let go of what is kept of the model at `source`, if anything is.
        pub fn remove(self: *Self, gpa: Allocator, source: []const u8) void {
            const entry = self.map.fetchRemove(source) orelse return;
            gpa.free(entry.key);
            var held = entry.value;
            held.deinit();
        }
    };
}

/// Each model's person, by the model's path: the app's.
pub const Rigs = ByModel(Rig);

/// One of a person's bones, found: a bone of `entity`'s `Skeleton3D`, or
/// `entity` itself where `bone` is null.
pub const BoneAt = struct {
    entity: ecs.Entity,
    bone: ?u32 = null,
};

/// The person the avatar whose root is `root` is: null for an entity with
/// no `Avatar3D`, or one whose model has none kept.
pub fn rigOf(app: *App, root: ecs.Entity) ?*const Rig {
    const avatar = app.world.get(root, Avatar3D) orelse return null;
    return app.avatar_rigs.get(avatar.avatarPath());
}

/// Where the avatar whose root is `root` has `bone`: null for one it has
/// not, or that is not where its model put it.
pub fn humanBone(app: *App, root: ecs.Entity, bone: HumanBone) ?BoneAt {
    const rig = rigOf(app, root) orelse return null;
    return find(app, root, rig.bones.get(bone) orelse return null);
}

fn find(app: *App, root: ecs.Entity, place: Place) ?BoneAt {
    const entity = if (place.path.len == 0) root else app.findPath(root, place.path) orelse return null;
    if (place.bone.len == 0) return .{ .entity = entity };
    const at = app.findBone(entity, place.bone);
    return if (at >= 0) .{ .entity = entity, .bone = @intCast(at) } else null;
}

/// What the avatar whose root is `root` says of itself: see `vrm.Meta`.
/// Null for an entity with no `Avatar3D`, or one whose model has no person
/// kept.
pub fn metaOf(app: *App, root: ecs.Entity) ?*const vrm.Meta {
    const rig = rigOf(app, root) orelse return null;
    return &rig.meta;
}

/// Where a bone found under `root` is now, in `root`'s space.
pub fn placeIn(app: *App, root: ecs.Entity, at: BoneAt) ?math.Transform {
    const base = (app.worldTransform3D(root) orelse return null).pose();
    const placed = (app.worldTransform3D(at.entity) orelse return null).pose().relativeTo(base);
    const bone = at.bone orelse return placed;
    return placed.mul(app.boneGlobalPose(at.entity, bone) orelse return null);
}

/// Every `LookAt3D` beside an `Avatar3D` looked: see the module. One whose
/// model has no person kept, whose avatar has no head, or whose target is
/// not there, does nothing.
pub fn update(app: *App) !void {
    var it = try ecs.Query(.{ Avatar3D, LookAt3D }).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(Avatar3D), chunk.slice(LookAt3D), chunk.entities) |*avatar, *look, root| {
            const rig = app.avatar_rigs.get(avatar.avatarPath()) orelse continue;
            if (look.mode == .none) {
                // Its eyes back at rest, once: its look's no more.
                if (look.turned) lookWith(app, root, rig, rig.look_at, 0, 0);
                look.turned = false;
                continue;
            }
            if (!aim(app, root, rig, look)) continue;
            lookWith(app, root, rig, look.mapsOf(rig), look.yaw, look.pitch);
            look.turned = true;
        }
    }
}

/// `rig`'s avatar's eyes looking `yaw` to the left and `pitch` up, as far
/// as `maps` say: by its eye bones or its look expressions, as its VRM
/// looks.
fn lookWith(app: *App, root: ecs.Entity, rig: *const Rig, maps: vrm.LookAt, yaw: f32, pitch: f32) void {
    switch (maps.kind) {
        .bone => turnEyes(app, root, rig, maps, yaw, pitch),
        .expression => if (app.world.get(root, expressions.Expressions3D)) |weights| lookBy(maps, weights, yaw, pitch),
    }
}

/// `look`'s yaw and pitch, worked out for what it looks at: false where
/// there is nothing to look at, or no head to look from.
fn aim(app: *App, root: ecs.Entity, rig: *const Rig, look: *LookAt3D) bool {
    const target = switch (look.mode) {
        .none => return false,
        .angles => return true,
        .entity => app.globalPosition3D(look.target),
        .camera => if (app.currentCamera3D()) |camera| app.globalPosition3D(camera) else null,
    } orelse return false;
    const base = (app.worldTransform3D(root) orelse return false).pose();
    const head = find(app, root, rig.bones.get(.head) orelse return false) orelse return false;
    const angles = anglesTo(rig, placeIn(app, root, head) orelse return false, base.applyInverse(target));
    look.yaw = angles.yaw;
    look.pitch = angles.pitch;
    return true;
}

/// How far to the left and how far up, in degrees, `point` is from the
/// eyes of `rig`'s avatar whose head is placed `head` now - both in its
/// model's space - against the way it faces with its head turned so.
pub fn anglesTo(rig: *const Rig, head: math.Transform, point: Vec3) struct { yaw: f32, pitch: f32 } {
    // The head's turn since it was at rest, which its eyes turn with.
    const turned = head.rotation.mul(rig.head_rest.conj()).norm();
    const eyes = head.translation.add(turned.rotate(.fromArray(rig.look_at.offset)));
    // The way to it as the avatar faced at rest, turned to face +Z.
    const way = rig.facing.unrotate(turned.unrotate(point.sub(eyes)));
    const degrees = 180.0 / std.math.pi;
    return .{
        .yaw = std.math.atan2(way.x, way.z) * degrees,
        .pitch = std.math.atan2(way.y, @sqrt(way.x * way.x + way.z * way.z)) * degrees,
    };
}

/// The turn of an eye from rest that looks `yaw` degrees to the left and
/// `pitch` up, for one facing +Z: up first, then round.
pub fn eyeTurn(yaw: f32, pitch: f32) Quat {
    const radians = std.math.pi / 180.0;
    return Quat.fromAxisAngle(.unit_y, yaw * radians).mul(.fromAxisAngle(.unit_x, -pitch * radians));
}

/// `rig`'s avatar's eye bones turned to look `yaw` to the left and `pitch`
/// up, as far as `look`'s maps say: each eye outward - the left to the left -
/// by its outer map, inward by its inner, down and up by those.
fn turnEyes(app: *App, root: ecs.Entity, rig: *const Rig, look: vrm.LookAt, yaw: f32, pitch: f32) void {
    const up = if (pitch >= 0) look.vertical_up.map(pitch) else -look.vertical_down.map(-pitch);
    if (rig.left_eye) |eye| {
        const round = if (yaw >= 0) look.horizontal_outer.map(yaw) else -look.horizontal_inner.map(-yaw);
        turnEye(app, root, rig, eye, eyeTurn(round, up));
    }
    if (rig.right_eye) |eye| {
        const round = if (yaw >= 0) look.horizontal_inner.map(yaw) else -look.horizontal_outer.map(-yaw);
        turnEye(app, root, rig, eye, eyeTurn(round, up));
    }
}

/// `eye` turned `turn` from where it is at rest, as `eyeTurn` gives it.
fn turnEye(app: *App, root: ecs.Entity, rig: *const Rig, eye: Eye, turn: Quat) void {
    const at = find(app, root, eye.place) orelse return;
    const local = restTurned(rig.facing, eye, turn);
    if (at.bone) |bone| return app.setBoneRotation(at.entity, bone, local);
    const placed = app.world.get(at.entity, Transform3D) orelse return;
    placed.rotation = .of(local);
}

/// How `eye` is turned from what it turns from, turned `turn` from rest -
/// in the model's space, from the way the avatar faces - on top of how it
/// is turned at rest.
pub fn restTurned(facing: Quat, eye: Eye, turn: Quat) Quat {
    return (humanoid.Turn{ .rest = eye.rest, .parent_rest = eye.parent_rest, .facing = facing }).onto(turn);
}

/// A look `yaw` to the left and `pitch` up made by `weights`' look
/// expressions, as far as `look`'s maps say - its outer map both ways
/// round: one way each, the other nought.
pub fn lookBy(look: vrm.LookAt, weights: *expressions.Expressions3D, yaw: f32, pitch: f32) void {
    weights.look_up = if (pitch > 0) weightOf(look.vertical_up.map(pitch)) else 0;
    weights.look_down = if (pitch < 0) weightOf(look.vertical_down.map(-pitch)) else 0;
    weights.look_left = if (yaw > 0) weightOf(look.horizontal_outer.map(yaw)) else 0;
    weights.look_right = if (yaw < 0) weightOf(look.horizontal_outer.map(-yaw)) else 0;
}

fn weightOf(value: f32) f32 {
    return std.math.clamp(value, 0, 1);
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn expectWay(want: Vec3, got: Vec3) !void {
    try testing.expect(want.sub(got).len() < 1e-4);
}

test "an eye's turn looks up first, then round, to the left above nought" {
    const half = std.math.sqrt1_2;
    try expectWay(.init(half, 0, half), eyeTurn(45, 0).rotate(.unit_z));
    try expectWay(.init(0, half, half), eyeTurn(0, 45).rotate(.unit_z));
    try expectWay(.init(-1, 0, 0), eyeTurn(-90, 0).rotate(.unit_z));
    // Up is kept as it is turned round.
    const both = eyeTurn(90, 30).rotate(.unit_z);
    try testing.expectApproxEqAbs(@as(f32, 0.5), both.y, 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0), both.z, 1e-5);
}

test "how far off a point is, from the eyes above the head, against the way the head faces now" {
    var rig: Rig = .init(testing.allocator);
    defer rig.deinit();
    rig.look_at.offset = .{ 0, 0.1, 0 };
    // At rest, the head is turned a quarter about x, as a bone made in
    // Blender is; the avatar faces +Z all the same.
    rig.head_rest = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    var head: math.Transform = .{ .translation = .init(0, 1.5, 0), .rotation = rig.head_rest };
    var angles = anglesTo(&rig, head, .init(1, 1.6, 1));
    try testing.expectApproxEqAbs(@as(f32, 45), angles.yaw, 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 0), angles.pitch, 1e-3);
    angles = anglesTo(&rig, head, .init(0, 2.6, 1));
    try testing.expectApproxEqAbs(@as(f32, 0), angles.yaw, 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 45), angles.pitch, 1e-3);

    // The head turned to its left: what is to its left is ahead.
    head.rotation = Quat.fromAxisAngle(.unit_y, std.math.pi / 2.0).mul(rig.head_rest);
    angles = anglesTo(&rig, head, .init(5, 1.6, 0));
    try testing.expectApproxEqAbs(@as(f32, 0), angles.yaw, 1e-3);

    // A 0.x avatar faces -Z: its left is -X.
    rig.facing = .fromAxisAngle(.unit_y, std.math.pi);
    head.rotation = rig.head_rest;
    angles = anglesTo(&rig, head, .init(-1, 1.6, -1));
    try testing.expectApproxEqAbs(@as(f32, 45), angles.yaw, 1e-3);
}

test "an eye is turned from where it is at rest, in the model's space, whatever its bones' own turns" {
    // An eye turned about z at rest, under a head turned about x.
    const parent: Quat = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    const own: Quat = .fromAxisAngle(.unit_z, 0.7);
    const eye: Eye = .{ .place = .{ .path = "" }, .parent_rest = parent, .rest = parent.mul(own) };
    const turn = eyeTurn(30, 10);
    const local = restTurned(.identity, eye, turn);
    // Under its head at rest, it is turned `turn` on top of its rest.
    const global = parent.mul(local);
    try testing.expect(global.mul(eye.rest.conj()).sameRotation(turn));
    // Nothing turned is its rest.
    try testing.expect(restTurned(.identity, eye, .identity).sameRotation(own));
    // A 0.x's, facing -Z: its left is the model's -X.
    const back: Quat = .fromAxisAngle(.unit_y, std.math.pi);
    const turned_back = parent.mul(restTurned(back, eye, eyeTurn(90, 0))).mul(eye.rest.conj());
    try expectWay(.init(-1, 0, 0), turned_back.rotate(.init(0, 0, -1)));
}

test "a look's eye range follows one to one so far, in place of its VRM's maps, and nought keeps the maps" {
    var rig: Rig = .init(testing.allocator);
    defer rig.deinit();
    rig.look_at.horizontal_outer = .{ .input_max = 90, .output_scale = 2 };
    var look: LookAt3D = .{};
    try testing.expectEqual(@as(f32, 1), look.mapsOf(&rig).horizontal_outer.map(45));
    look.eye_range = 20;
    const maps = look.mapsOf(&rig);
    try testing.expectEqual(@as(f32, 10), maps.horizontal_outer.map(10));
    try testing.expectEqual(@as(f32, 10), maps.horizontal_inner.map(10));
    try testing.expectEqual(@as(f32, 20), maps.vertical_down.map(45));
    // A look made by expressions makes them all the way there.
    rig.look_at.kind = .expression;
    try testing.expectEqual(@as(f32, 0.5), look.mapsOf(&rig).vertical_up.map(10));
}

test "a look made by expressions moves one of each pair, as far as its maps say, no further than all the way" {
    var weights: expressions.Expressions3D = .{};
    const look: vrm.LookAt = .{
        .kind = .expression,
        .horizontal_outer = .{ .input_max = 90, .output_scale = 1 },
        .vertical_up = .{ .input_max = 30, .output_scale = 2 },
        .vertical_down = .{ .input_max = 90, .output_scale = 1 },
    };
    weights.look_right = 1;
    lookBy(look, &weights, 45, 20);
    try testing.expectEqual(@as(f32, 0.5), weights.look_left);
    try testing.expectEqual(@as(f32, 0), weights.look_right);
    try testing.expectEqual(@as(f32, 1), weights.look_up);
    try testing.expectEqual(@as(f32, 0), weights.look_down);
    lookBy(look, &weights, -90, -45);
    try testing.expectEqual(@as(f32, 0), weights.look_left);
    try testing.expectEqual(@as(f32, 1), weights.look_right);
    try testing.expectEqual(@as(f32, 0), weights.look_up);
    try testing.expectEqual(@as(f32, 0.5), weights.look_down);
}
