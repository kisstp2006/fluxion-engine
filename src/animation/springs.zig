// SPDX-License-Identifier: MIT OR Apache-2.0

//! Spring bones: hair, a skirt, a tail - what hangs from an avatar and
//! swings as it moves, settling back the way it hangs at rest.
//!
//! ```zig
//! app.world.get(avatar, fx.SpringBones3D).?.wind = .init(2, 0, 0);
//! app.resetSpringBones(avatar); // after putting it somewhere else
//! ```
//!
//! An avatar's VRM says what swings: chains of joints, each turned so that
//! what it points at - its tail, the next joint or a point past the last -
//! is where the chain swings it, and the colliders on its body that keep
//! them out. The app keeps them with its rig, by its model's path; a
//! `SpringBones3D` beside its `Avatar3D` swings them.
//!
//! **Each frame**, after its look and before its expressions, each tail is
//! moved on in steps of a sixtieth of a second - no more than four a frame,
//! what it falls behind by past that let go of: by what it carried on with
//! from the step before, less its drag; by its stiffness back toward where
//! it hangs at rest from its joint as its parent is now; by gravity and the
//! wind; then kept at its length from its joint and out of the colliders,
//! each grown by the tail's own radius. Its joint is turned from rest to
//! point at it, a parent's before its children's. The joints are drawn
//! pointing between their tails' last two steps, so a screen faster than
//! the steps sees them swing smoothly.
//!
//! **What it swings with.** A spring's center is what its tails move with:
//! a tail is kept in its center's space, so an avatar walking - its root
//! its center - swings only as it moves against its root. With no center,
//! the world's.
//!
//! **While its time stands still** - its time scale nought, or an editor's
//! game time stopped - what swings is held as it is, carried along as its
//! root is moved, and swings on from there once its time goes on.
//!
//! **Back at rest.** The first frame a `SpringBones3D` swings, its joints
//! are put at rest and their tails where they hang. So they are again after
//! `App.resetSpringBones`, after the root moved further in one frame than
//! its `reset_distance` - put somewhere else - and after it, or its entity,
//! was switched off: off, they are left as an animation turns them.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");
const debugdraw = @import("fluxion_debugdraw");
const Quat = math.Quat;
const Vec3 = math.Vec3;
const Transform = math.Transform;

const App = @import("../App.zig");
const attr = @import("../reflect/attr.zig");
const avatars = @import("avatars.zig");
const skeleton = @import("../render/skeleton.zig");
const Transform3D = @import("../scene/transform3d.zig").Transform3D;

/// A joint a spring turns.
pub const Joint = struct {
    place: avatars.Place,
    /// Where its tail is, in its own space at rest.
    tail: Vec3,
    /// How it is turned from its parent at rest: an entity's. A bone's is
    /// its skeleton's.
    rest: Quat = .identity,
    /// How big its tail is, against the colliders.
    hit_radius: f32 = 0,
    /// How hard its tail is pulled back to where it hangs at rest.
    stiffness: f32 = 1,
    /// How hard gravity pulls its tail, along `gravity_dir`.
    gravity_power: f32 = 0,
    gravity_dir: Vec3 = .init(0, -1, 0),
    /// How much of what its tail carried on with is lost each step: none
    /// to all of it.
    drag: f32 = 0.5,
};

/// What keeps a spring's tails out: a ball, or a capsule between two.
pub const Collider = struct {
    place: avatars.Place,
    /// Its middle - a capsule's one end - in its place's space.
    offset: Vec3 = .zero,
    radius: f32 = 0,
    /// A capsule's other end, in its place's space: null for a ball.
    tail: ?Vec3 = null,
};

/// A chain of joints that swings as one.
pub const Spring = struct {
    name: []const u8 = "",
    /// Its joints, each before those it carries.
    joints: []const Joint = &.{},
    /// Which of the rig's colliders keep its tails out.
    colliders: []const u32 = &.{},
    /// What its tails move with: null for the world.
    center: ?avatars.Place = null,
};

/// That the avatar whose root it is on swings its spring bones: see the
/// module.
pub const SpringBones3D = extern struct {
    /// How fast they swing against the game's time: nought holds them
    /// where they are.
    time_scale: f32 = 1,
    /// A push on every tail in the world, the way gravity pulls: its length
    /// how hard.
    wind: Vec3 = .zero,
    /// How far its root may move in one frame before they are put back at
    /// rest, as it is when put somewhere else: nought for never.
    reset_distance: f32 = 1,

    pub const reflect_name = "SpringBones3D";
    pub const reflect_fields = .{
        .time_scale = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How fast they swing against the game's time: 0 holds them where they are" } },
        .wind = .{attr.Doc{ .text = "A push on what swings, in the world, the way gravity pulls: its length how hard" }},
        .reset_distance = .{ attr.Range{ .min = 0, .max = 100 }, attr.Doc{ .text = "How far its root may move in one frame before they are put back at rest, in metres: 0 for never" } },
    };
};

/// How long one step is, in seconds.
pub const step_seconds: f32 = 1.0 / 60.0;
/// The most steps one frame takes: what it falls behind by past them is
/// let go of.
pub const max_steps = 4;

/// Where a joint, a collider or a center is found from its avatar's root:
/// a bone of `entity`'s `Skeleton3D`, or `entity` itself.
const Found = struct {
    entity: ecs.Entity = .none,
    bone: ?u16 = null,
};

/// A collider where it is this frame, in the world.
const Placed = struct {
    a: Vec3,
    b: Vec3,
    radius: f32,
};

/// What one avatar's springs keep from frame to frame.
pub const State = struct {
    /// The springs of the rig it was made for: a rig made again - its model
    /// read again - is swung from rest.
    made_for: [*]const Spring,
    /// Where each joint is found, each spring's in turn.
    joints: []Found,
    /// Where each of the rig's colliders is found.
    colliders: []Found,
    /// Where each spring's center is found: none for the world.
    centers: []Found,
    /// Each joint's tail at the last step and the one before, in its
    /// spring's center's space.
    now: []Vec3,
    before: []Vec3,
    /// Each collider this frame.
    placed: []Placed,
    /// Each spring's center this frame.
    center_at: []Transform,
    /// The time not stepped yet.
    left: f32 = 0,
    /// Where its root was the frame before.
    root_was: ?Transform = null,
    /// Its joints to be put at rest, and their tails where they hang.
    fresh: bool = true,

    fn init(gpa: Allocator, rig: *const avatars.Rig) Allocator.Error!State {
        const count = jointsOf(rig);
        var out: State = .{
            .made_for = rig.springs.ptr,
            .joints = &.{},
            .colliders = &.{},
            .centers = &.{},
            .now = &.{},
            .before = &.{},
            .placed = &.{},
            .center_at = &.{},
        };
        errdefer out.deinit(gpa);
        out.joints = try gpa.alloc(Found, count);
        out.now = try gpa.alloc(Vec3, count);
        out.before = try gpa.alloc(Vec3, count);
        out.colliders = try gpa.alloc(Found, rig.colliders.len);
        out.placed = try gpa.alloc(Placed, rig.colliders.len);
        out.centers = try gpa.alloc(Found, rig.springs.len);
        out.center_at = try gpa.alloc(Transform, rig.springs.len);
        @memset(out.joints, .{});
        @memset(out.colliders, .{});
        @memset(out.centers, .{});
        @memset(out.now, .zero);
        @memset(out.before, .zero);
        return out;
    }

    fn deinit(self: *State, gpa: Allocator) void {
        gpa.free(self.joints);
        gpa.free(self.colliders);
        gpa.free(self.centers);
        gpa.free(self.now);
        gpa.free(self.before);
        gpa.free(self.placed);
        gpa.free(self.center_at);
    }

    /// Whether it was made for `rig`: what it keeps is as many as `rig`
    /// has.
    fn fits(self: *const State, rig: *const avatars.Rig) bool {
        return self.made_for == rig.springs.ptr and self.centers.len == rig.springs.len and
            self.colliders.len == rig.colliders.len and self.joints.len == jointsOf(rig);
    }

    /// Where each of `rig`'s joints, colliders and centers is found, found
    /// again.
    fn find(self: *State, app: *App, root: ecs.Entity, rig: *const avatars.Rig) void {
        var at: usize = 0;
        for (rig.springs, self.centers) |spring, *center| {
            center.* = if (spring.center) |place| findOf(app, root, place) else .{};
            for (spring.joints) |joint| {
                self.joints[at] = findOf(app, root, joint.place);
                at += 1;
            }
        }
        for (rig.colliders, self.colliders) |collider, *found| found.* = findOf(app, root, collider.place);
    }

    /// Whether everything found is still there.
    fn stillThere(self: *const State, app: *App) bool {
        inline for (.{ "joints", "colliders", "centers" }) |field| {
            for (@field(self, field)) |found| {
                if (!found.entity.isNone() and !app.world.isAlive(found.entity)) return false;
            }
        }
        return true;
    }
};

/// Each avatar's springs as they swing, by its root: the app's, beside the
/// world.
pub const States = struct {
    of_entity: std.array_hash_map.Auto(ecs.Entity, State) = .empty,

    pub fn deinit(self: *States, gpa: Allocator) void {
        for (self.of_entity.values()) |*state| state.deinit(gpa);
        self.of_entity.deinit(gpa);
    }

    pub fn clear(self: *States, app: *App) void {
        for (self.of_entity.values()) |*state| state.deinit(app.gpa);
        self.of_entity.clearRetainingCapacity();
    }

    /// What the dead, and those that no longer swing - their
    /// `SpringBones3D` gone or switched off, or their entity switched off -
    /// kept let go of: from rest when they swing again.
    pub fn forgetDead(self: *States, app: *App) void {
        var at = self.of_entity.count();
        while (at > 0) {
            at -= 1;
            const entity = self.of_entity.keys()[at];
            if (app.world.isAlive(entity) and app.world.getActive(entity, SpringBones3D) != null) continue;
            self.of_entity.values()[at].deinit(app.gpa);
            self.of_entity.swapRemoveAt(at);
        }
    }

    /// `root`'s springs put back at rest the next time they swing.
    pub fn reset(self: *States, root: ecs.Entity) void {
        if (self.of_entity.getPtr(root)) |state| state.fresh = true;
    }

    /// Every avatar's springs put back at rest the next time they swing:
    /// an editor's, when it stops showing them swing.
    pub fn resetAll(self: *States) void {
        for (self.of_entity.values()) |*state| state.fresh = true;
    }

    /// `root`'s, made for `rig` - made again, from rest, for another.
    fn of(self: *States, gpa: Allocator, root: ecs.Entity, rig: *const avatars.Rig) Allocator.Error!*State {
        const entry = try self.of_entity.getOrPut(gpa, root);
        if (entry.found_existing) {
            if (entry.value_ptr.fits(rig)) return entry.value_ptr;
            entry.value_ptr.deinit(gpa);
        }
        entry.value_ptr.* = State.init(gpa, rig) catch |err| {
            self.of_entity.swapRemoveAt(entry.index);
            return err;
        };
        return entry.value_ptr;
    }
};

/// Every `SpringBones3D` beside an `Avatar3D` swung `delta` seconds on, by
/// its own time scale: the frame's, after the avatars look - an editor's
/// own to show them swinging while the game's time stands still. One whose
/// model has no springs does nothing.
pub fn update(app: *App, delta: f32) !void {
    var it = try ecs.Query(.{ avatars.Avatar3D, SpringBones3D }).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(avatars.Avatar3D), chunk.slice(SpringBones3D), chunk.entities) |*avatar, *bones, root| {
            const rig = app.avatar_rigs.get(avatar.avatarPath()) orelse continue;
            if (rig.springs.len == 0) continue;
            try swing(app, root, rig, bones.*, delta);
        }
    }
}

fn swing(app: *App, root: ecs.Entity, rig: *const avatars.Rig, bones: SpringBones3D, delta: f32) !void {
    const state = try app.spring_states.of(app.gpa, root, rig);
    const placed = (app.worldTransform3D(root) orelse return).pose();
    const scaled = delta * bones.time_scale;
    const going = std.math.isFinite(scaled) and scaled > 0;
    // Put somewhere else as its time goes on: from rest there.
    if (going) if (state.root_was) |was| if (bones.reset_distance > 0 and placed.translation.dist(was.translation) > bones.reset_distance) {
        state.fresh = true;
    };
    if (state.fresh or !state.stillThere(app)) state.find(app, root, rig);
    // Its time standing still, carried as its root moved.
    if (!going and !state.fresh) if (state.root_was) |was| carry(app, state, rig, was, placed);
    state.root_was = placed;
    placeAll(app, state, rig);
    if (state.fresh) {
        atRest(app, state, rig);
        state.fresh = false;
        state.left = 0;
        return;
    }
    if (going) state.left += scaled;
    var steps: usize = 0;
    while (state.left >= step_seconds and steps < max_steps) : (steps += 1) {
        state.left -= step_seconds;
        stepAll(app, state, rig, bones.wind, step_seconds);
    }
    state.left = @min(state.left, step_seconds);
    // Between the last two steps, as far as the time not stepped yet.
    aimAll(app, state, rig, state.left / step_seconds);
}

/// Each tail carried as the root moved from `was` to `now`, as if it hung
/// from the root as it is: what swings held as it is while its time stands
/// still. Before `placeAll`: each center where it was is the last frame's.
fn carry(app: *App, state: *State, rig: *const avatars.Rig, was: Transform, now: Transform) void {
    if (std.meta.eql(was, now)) return;
    var at: usize = 0;
    for (rig.springs, state.centers, state.center_at) |spring, found, last| {
        const center: Transform = if (found.entity.isNone()) .identity else worldOf(app, found) orelse .identity;
        for (spring.joints) |_| {
            defer at += 1;
            for ([_]*Vec3{ &state.now[at], &state.before[at] }) |tail| {
                tail.* = center.applyInverse(now.apply(was.applyInverse(last.apply(tail.*))));
            }
        }
    }
}

/// Each collider and each center where it is this frame.
fn placeAll(app: *App, state: *State, rig: *const avatars.Rig) void {
    for (rig.colliders, state.colliders, state.placed) |collider, found, *placed| {
        const world = worldOf(app, found) orelse {
            placed.* = .{ .a = .zero, .b = .zero, .radius = 0 };
            continue;
        };
        const a = world.apply(collider.offset);
        placed.* = .{
            .a = a,
            .b = if (collider.tail) |tail| world.apply(tail) else a,
            .radius = collider.radius * sizeOf(world),
        };
    }
    for (state.centers, state.center_at) |found, *center| {
        center.* = if (found.entity.isNone()) .identity else worldOf(app, found) orelse .identity;
    }
}

/// Each joint at rest, its tail where it hangs: a parent's first, so each
/// child hangs from its parent at rest.
fn atRest(app: *App, state: *State, rig: *const avatars.Rig) void {
    var at: usize = 0;
    for (rig.springs, state.center_at) |spring, center| {
        for (spring.joints) |joint| {
            defer at += 1;
            const found = state.joints[at];
            var local = localOf(app, found) orelse continue;
            local.rotation = restOf(app, found, joint) orelse continue;
            setLocal(app, found, local.rotation);
            const parent = parentWorldOf(app, found) orelse continue;
            const tail = center.applyInverse(parent.mul(local).apply(joint.tail));
            state.now[at] = tail;
            state.before[at] = tail;
        }
    }
}

/// One step of every joint's tail, and the joint turned to it.
fn stepAll(app: *App, state: *State, rig: *const avatars.Rig, wind: Vec3, dt: f32) void {
    var at: usize = 0;
    for (rig.springs, state.center_at) |spring, center| {
        for (spring.joints) |joint| {
            defer at += 1;
            const found = state.joints[at];
            const hung = hangOf(app, found, joint) orelse continue;
            const head = hung.world.translation;
            const length = hung.rest_tail.dist(head);
            if (!(length > 0)) continue;
            const now = center.apply(state.now[at]);
            const before = center.apply(state.before[at]);
            const next = stepped(.{
                .head = head,
                .rest_tail = hung.rest_tail,
                .now = now,
                .before = before,
                .joint = joint,
                .hit_radius = joint.hit_radius * sizeOf(hung.world),
                .wind = wind,
                .dt = dt,
            }, spring.colliders, state.placed);
            state.before[at] = state.now[at];
            state.now[at] = center.applyInverse(next);
            aim(app, found, joint, hung, next);
        }
    }
}

/// Every joint pointed at its tail `t` of the way from its step before to
/// its last.
fn aimAll(app: *App, state: *State, rig: *const avatars.Rig, t: f32) void {
    var at: usize = 0;
    for (rig.springs, state.center_at) |spring, center| {
        for (spring.joints) |joint| {
            defer at += 1;
            const found = state.joints[at];
            const hung = hangOf(app, found, joint) orelse continue;
            aim(app, found, joint, hung, center.apply(state.before[at].lerp(state.now[at], std.math.clamp(t, 0, 1))));
        }
    }
}

/// What one step of a tail works from: all in the world.
pub const Step = struct {
    /// Its joint.
    head: Vec3,
    /// Where it hangs at rest from its joint as its parent is now.
    rest_tail: Vec3,
    /// Where it is, and where it was the step before.
    now: Vec3,
    before: Vec3,
    joint: Joint,
    /// Its own radius, as big as it is in the world.
    hit_radius: f32,
    wind: Vec3 = .zero,
    dt: f32,
};

/// Where a tail is after one step: see the module. Kept as far from its
/// joint as it hangs at rest, and out of each of `colliders` it names.
fn stepped(step: Step, names: []const u32, placed: []const Placed) Vec3 {
    const length = step.rest_tail.dist(step.head);
    const joint = step.joint;
    const carried = step.now.sub(step.before).scale(1 - joint.drag);
    const back = (step.rest_tail.sub(step.head).tryNorm() orelse Vec3.zero).scale(joint.stiffness * step.dt);
    const pulled = joint.gravity_dir.scale(joint.gravity_power * step.dt).add(step.wind.scale(step.dt));
    var next = keptAt(step.head, step.now.add(carried).add(back).add(pulled), length, step.rest_tail);
    for (names) |name| {
        if (name >= placed.len) continue;
        const collider = placed[name];
        if (pushedOut(next, collider, step.hit_radius)) |out| next = keptAt(step.head, out, length, step.rest_tail);
    }
    return next;
}

/// `point` as far from `head` as `length`, the way it is from it: where it
/// hangs at rest, for one on it.
fn keptAt(head: Vec3, point: Vec3, length: f32, rest_tail: Vec3) Vec3 {
    const way = point.sub(head).tryNorm() orelse return rest_tail;
    return head.add(way.scale(length));
}

/// `point` pushed to the edge of `collider` grown by `radius`, if it is
/// inside it: null if it is not.
fn pushedOut(point: Vec3, collider: Placed, radius: f32) ?Vec3 {
    const along = collider.b.sub(collider.a);
    const long = along.lenSq();
    const t = if (long > 0) std.math.clamp(point.sub(collider.a).dot(along) / long, 0, 1) else 0;
    const nearest = collider.a.add(along.scale(t));
    const reach = collider.radius + radius;
    const away = point.sub(nearest);
    const far = away.len();
    if (!(far < reach) or !(far > 0)) return null;
    return nearest.add(away.scale(reach / far));
}

/// How a joint hangs now: where it is with its own turn at rest under its
/// parent as it is now, and where its tail is then.
const Hung = struct {
    world: Transform,
    rest_tail: Vec3,
    /// Its place, size and turn at rest from its parent.
    local: Transform,
};

fn hangOf(app: *App, found: Found, joint: Joint) ?Hung {
    var local = localOf(app, found) orelse return null;
    local.rotation = restOf(app, found, joint) orelse return null;
    const world = (parentWorldOf(app, found) orelse return null).mul(local);
    return .{ .world = world, .rest_tail = world.apply(joint.tail), .local = local };
}

/// The joint turned from rest to point at `target`.
fn aim(app: *App, found: Found, joint: Joint, hung: Hung, target: Vec3) void {
    const from = joint.tail.tryNorm() orelse return;
    const to = hung.world.applyInverse(target).tryNorm() orelse return;
    setLocal(app, found, hung.local.rotation.mul(Quat.fromTo(from, to)).norm());
}

/// Where `found` is from its parent now.
fn localOf(app: *App, found: Found) ?Transform {
    if (found.entity.isNone()) return null;
    if (found.bone) |bone| {
        const pose = app.poses.of(app, found.entity) orelse return null;
        return if (bone < pose.locals.len) pose.locals[bone] else null;
    }
    const placed = app.world.get(found.entity, Transform3D) orelse return null;
    return placed.pose();
}

/// How `found` is turned from its parent at rest.
fn restOf(app: *App, found: Found, joint: Joint) ?Quat {
    const bone = found.bone orelse return joint.rest;
    const pose = app.poses.of(app, found.entity) orelse return null;
    const held = app.skeletons.get(pose.skeleton) orelse return null;
    return if (bone < held.bones.len) held.bones[bone].rest.rotation else null;
}

/// `found` turned `rotation` from its parent.
fn setLocal(app: *App, found: Found, rotation: Quat) void {
    if (found.bone) |bone| {
        const pose = app.poses.of(app, found.entity) orelse return;
        if (bone >= pose.locals.len) return;
        pose.locals[bone].rotation = rotation;
        pose.moved();
        return;
    }
    const placed = app.world.get(found.entity, Transform3D) orelse return;
    placed.rotation = .of(rotation);
}

/// Where what `found` hangs from is in the world now: its parent bone, its
/// skeleton's entity, or its entity's parent.
fn parentWorldOf(app: *App, found: Found) ?Transform {
    if (found.bone) |bone| {
        const base = (app.worldTransform3D(found.entity) orelse return null).pose();
        const pose = app.poses.of(app, found.entity) orelse return null;
        const held = app.skeletons.get(pose.skeleton) orelse return null;
        if (bone >= held.bones.len) return null;
        return base.mul(inSkeleton(pose, held, held.bones[bone].parent));
    }
    const parent = app.parentOf(found.entity);
    if (parent.isNone()) return .identity;
    return (app.worldTransform3D(parent) orelse return null).pose();
}

/// Where `found` is in the world now.
fn worldOf(app: *App, found: Found) ?Transform {
    if (found.entity.isNone()) return null;
    const base = (app.worldTransform3D(found.entity) orelse return null).pose();
    const bone = found.bone orelse return base;
    const pose = app.poses.of(app, found.entity) orelse return null;
    const held = app.skeletons.get(pose.skeleton) orelse return null;
    if (bone >= held.bones.len) return null;
    return base.mul(inSkeleton(pose, held, bone));
}

/// Where `bone` is in its skeleton's space, from the bones' places as they
/// are now: identity for none.
fn inSkeleton(pose: *const skeleton.Pose, held: *const skeleton.Skeleton, bone: ?u16) Transform {
    var out: Transform = .identity;
    var at = bone;
    var steps: usize = 0;
    // No higher than the bones are many, should a broken skeleton go round.
    while (at) |here| : (at = held.bones[here].parent) {
        steps += 1;
        if (steps > held.bones.len or here >= pose.locals.len) break;
        out = pose.locals[here].mul(out);
    }
    return out;
}

/// How many times its own size a transform is: its largest scale.
fn sizeOf(placed: Transform) f32 {
    const s = placed.scale.abs();
    return @max(s.x, @max(s.y, s.z));
}

/// How many joints `rig`'s springs have.
fn jointsOf(rig: *const avatars.Rig) usize {
    var count: usize = 0;
    for (rig.springs) |spring| count += spring.joints.len;
    return count;
}

fn findOf(app: *App, root: ecs.Entity, place: avatars.Place) Found {
    const entity = if (place.path.len == 0) root else app.findPath(root, place.path) orelse return .{};
    if (place.bone.len == 0) return .{ .entity = entity };
    const bone = app.findBone(entity, place.bone);
    return if (bone >= 0) .{ .entity = entity, .bone = @intCast(bone) } else .{};
}

// -------------------------------------------------------------------------
// Drawing
// -------------------------------------------------------------------------

/// What a joint and its tail are drawn in.
pub const joint_color: debugdraw.Color = .hex(0xF2C14E);
/// What a collider is drawn in.
pub const collider_color: debugdraw.Color = .hex(0xD96BD9);

/// Every swinging avatar's joints - a line from each to its tail, and its
/// tail's size - and its colliders drawn with `pen`, over everything: the
/// springs debug view, and what an editor draws in its 3D view.
pub fn draw(app: *App, pen: debugdraw.Pen) void {
    const over = pen.with(.{ .depth = .always });
    var it = ecs.Query(.{ avatars.Avatar3D, SpringBones3D }).over(&app.world) catch return;
    while (it.next()) |chunk| for (chunk.slice(avatars.Avatar3D), chunk.entities) |*avatar, root| {
        const rig = app.avatar_rigs.get(avatar.avatarPath()) orelse continue;
        const state = app.spring_states.of_entity.getPtr(root) orelse continue;
        if (!state.fits(rig)) continue;
        var at: usize = 0;
        for (rig.springs, state.center_at) |spring, center| {
            for (spring.joints) |joint| {
                defer at += 1;
                const found = state.joints[at];
                const world = worldOf(app, found) orelse continue;
                const tail = center.apply(state.now[at]);
                over.line(world.translation, tail, joint_color);
                const radius = joint.hit_radius * sizeOf(world);
                if (radius > 0) over.sphere(tail, radius, joint_color);
            }
        }
        for (state.placed) |collider| {
            if (!(collider.radius > 0)) continue;
            if (collider.a.dist(collider.b) > 0) over.capsule(collider.a, collider.b, collider.radius, collider_color) else over.sphere(collider.a, collider.radius, collider_color);
        }
    };
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn expectNear(want: Vec3, got: Vec3) !void {
    if (want.dist(got) < 1e-4) return;
    std.debug.print("want {any}, got {any}\n", .{ want, got });
    return error.TestExpectedApproxEqAbs;
}

test "a tail at rest with nothing on it stays where it hangs" {
    const step: Step = .{
        .head = .zero,
        .rest_tail = .init(0, -1, 0),
        .now = .init(0, -1, 0),
        .before = .init(0, -1, 0),
        .joint = .{ .place = .{ .path = "" }, .tail = .init(0, -1, 0) },
        .hit_radius = 0,
        .dt = step_seconds,
    };
    try expectNear(.init(0, -1, 0), stepped(step, &.{}, &.{}));
}

test "a tail carries on as it moved, less its drag, kept at its length" {
    var step: Step = .{
        .head = .zero,
        .rest_tail = .init(0, -1, 0),
        .now = .init(0, -1, 0),
        .before = .init(-0.1, -1, 0),
        .joint = .{ .place = .{ .path = "" }, .tail = .init(0, -1, 0), .stiffness = 0, .drag = 0 },
        .hit_radius = 0,
        .dt = step_seconds,
    };
    const next = stepped(step, &.{}, &.{});
    try testing.expectApproxEqAbs(@as(f32, 1), next.len(), 1e-5);
    try testing.expect(next.x > 0.09);
    // All its drag: it stays.
    step.joint.drag = 1;
    try expectNear(.init(0, -1, 0), stepped(step, &.{}, &.{}));
}

test "gravity and the wind pull a tail, and its stiffness pulls it back to where it hangs" {
    var step: Step = .{
        .head = .zero,
        .rest_tail = .init(0, 0, 1),
        .now = .init(0, 0, 1),
        .before = .init(0, 0, 1),
        .joint = .{ .place = .{ .path = "" }, .tail = .init(0, 0, 1), .stiffness = 0, .gravity_power = 6 },
        .hit_radius = 0,
        .dt = step_seconds,
    };
    try testing.expect(stepped(step, &.{}, &.{}).y < -0.05);
    step.joint.gravity_power = 0;
    step.wind = .init(6, 0, 0);
    try testing.expect(stepped(step, &.{}, &.{}).x > 0.05);
    // Off to one side, its stiffness brings it back.
    step.wind = .zero;
    step.now = Vec3.init(1, 0, 1).norm();
    step.before = step.now;
    step.joint.stiffness = 30;
    try testing.expect(stepped(step, &.{}, &.{}).x < step.now.x - 0.1);
}

test "a tail is pushed out of a ball and a capsule, each grown by its own radius" {
    const step: Step = .{
        .head = .zero,
        .rest_tail = .init(0, -1, 0),
        .now = .init(0, -1, 0),
        .before = .init(0, -1, 0),
        .joint = .{ .place = .{ .path = "" }, .tail = .init(0, -1, 0) },
        .hit_radius = 0.1,
        .dt = step_seconds,
    };
    const ball: Placed = .{ .a = .init(0.2, -1, 0), .b = .init(0.2, -1, 0), .radius = 0.2 };
    const pushed = stepped(step, &.{0}, &.{ball});
    // Out to the ball's edge and its own, still at its length.
    try testing.expectApproxEqAbs(@as(f32, 1), pushed.len(), 1e-4);
    try testing.expect(pushed.dist(ball.a) > 0.29);
    try testing.expect(pushed.x < 0);
    // Along a capsule's length, out from its middle; one it does not name
    // leaves it be.
    const capsule: Placed = .{ .a = .init(0.15, -2, 0), .b = .init(0.15, 0, 0), .radius = 0.1 };
    try testing.expect(stepped(step, &.{1}, &.{ ball, capsule }).x < -0.04);
    try expectNear(.init(0, -1, 0), stepped(step, &.{}, &.{ ball, capsule }));
}
