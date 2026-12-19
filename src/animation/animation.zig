// SPDX-License-Identifier: MIT OR Apache-2.0

//! Animations: named sets of tracks kept in a `.anim` file - an animation
//! library - which an `AnimationPlayer` plays on its entity and the ones
//! under it.
//!
//! ```json
//! { "fluxion_animation": 1,
//!   "animations": [
//!     { "name": "open", "length": 0.3,
//!       "tracks": [
//!         { "target": "Panel", "property": "Appearance.modulate.a",
//!           "keys": [ { "time": 0, "value": 0 }, { "time": 0.3, "value": 1, "ease": "quad_out" } ] },
//!         { "target": "Panel", "property": "Control.offset_left,offset_top",
//!           "keys": [ { "time": 0, "value": [-400, 0] }, { "time": 0.3, "value": [0, 0] } ] } ] } ] }
//! ```
//!
//! ```zig
//! const menu = try app.loadAnimations("res://ui/menu.anim");
//! const ui = try app.world.spawnWith(.{ fx.AnimationPlayer{ .library = menu } });
//! app.world.get(ui, fx.AnimationPlayer).?.play("open", -1);
//! ```
//!
//! **An animation** has a length in seconds and loops or not - round again,
//! or back and forth. **A track** moves one property - see `property.zig` -
//! of one entity: the player's own with an empty `target`, or one under it by
//! name or by path, `Panel/Title`. It goes from key to key, each key saying
//! the curve it is got to by, or with `"update": "discrete"` jumps to each
//! key's value as it comes. A key's value is a number, `[x, y]`, `[x, y, z]`,
//! a colour as `[r, g, b, a]` or `"#rrggbbaa"`, a rotation as
//! `{ "x", "y", "z", "w" }`, or true or false. **A bone's track** names a
//! bone of the target's `Skeleton3D` - `"bone": "Hips"` - and its
//! `"property"` is `position`, `rotation` or `scale`: see
//! `render/skeleton.zig`. **A morph's track** names a morph of the mesh its
//! target draws - `"morph": "Blink"`, `"property": "weight"` - and keys how
//! far it is drawn, in the target's `MorphWeights3D`, which it must have:
//! see `render/morph.zig`. **A person's track** names one of a person's
//! bones by VRM's name - `"humanoid": "leftUpperArm"`, its `"property"`
//! `rotation`, or `position` for the hips - in a person's own space, and so
//! plays on any avatar whose root its target is: see `humanoid.zig`. **An
//! expression's track** names one of an avatar's expressions - `"expression":
//! "blinkLeft"`, or one of its own, `"property": "weight"` - and keys its
//! weight in its root's `Expressions3D`, from nought to one, whichever place
//! that avatar keeps it in. A model's animations are a library of their own,
//! `res://robot.glb#animations`, which the model's root plays; a `.vrma`'s
//! are a person's, for any avatar.
//!
//! **The player** is data, as an `AudioPlayer` is: `play`, `stop`, `seek`
//! and `queue` ask the engine's pass, once a frame before the `.update`
//! systems while its entity runs, and `current`, `playing` and `position`
//! say what it found. **A change of animation fades** over `play`'s `blend`
//! seconds - its `default_blend` where it does not say: what it played goes
//! on as the new one comes in, each bone and each property between the two,
//! a bone one of them does not move between its rest and the other's. `animation_started` and `animation_finished` say so
//! with the animation's name. A frame with no time moves nothing: an editor
//! poses a scene with `pose` instead.
//!
//! ```json
//! "blend_spaces": [ { "name": "move", "axes": 2, "points": [
//!   { "animation": "idle", "at": [0, 0] }, { "animation": "walk", "at": [0, 1.5] },
//!   { "animation": "strafe_left", "at": [-1.5, 0] }, { "animation": "run", "at": [0, 4] } ] } ],
//! "masks": [ { "name": "upper_body", "humanoid": ["spine"] } ]
//! ```
//!
//! **A blend space** of a library plays its animations together - played as
//! any animation is, by its name - each as far as how near the player's
//! `blend_x`, and `blend_y` for one of two axes, are to its point: between
//! the two nearest along one axis; across two by each point's gradient band,
//! which is exact at each point and smooth between however they lie. Its
//! animations go in step - each as far through as the others, so feet fall
//! together - taking as long as their lengths, each as far as it is played;
//! it loops unless it says otherwise. A bone only some of them move is
//! between its rest and what they say.
//!
//! **A layer** is a player whose `over` names another: its tracks are bound
//! from that player's entity, and what it plays is put on what that one
//! poses, as far as its `weight` - over it, or with `"mode": "additive"`
//! added to it, as far as each thing it moves is from its rest. Layers over
//! one player are put on it the lowest `order` first. **A mask** of its
//! library, which its `mask` names, keeps a layer to some of what it moves:
//! a person's bones, by VRM's names; bones of a skeleton, `{ "target":
//! "Rig", "bone": "Spine" }`; and entities by their paths, their properties,
//! morphs and an avatar's expressions - each with all below it, unless it
//! says `"below": false`. A layer shows while it plays, and is gone once it
//! stops or finishes; one that starts with a blend comes in over that long,
//! and a change from what it showed fades between the two. A player is
//! posed with its layers each frame one of them moves, where each is - its
//! own where it stopped, if it stopped.

const std = @import("std");
const Allocator = std.mem.Allocator;
const testing = std.testing;

const ecs = @import("fluxion_ecs");
const id = @import("fluxion_id");
const json = @import("fluxion_json");
const math = @import("fluxion_math");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const attr = @import("../reflect/attr.zig");
const file_table = @import("../assets/file_table.zig");
const Property = @import("../reflect/property.zig").Property;
const MorphWeights3D = @import("../render/morph.zig").MorphWeights3D;
const Value = @import("../reflect/property.zig").Value;
const Color = @import("../math/color.zig").Color;
const fixed_text = @import("../reflect/fixed_text.zig");
const vrm = @import("../assets/vrm.zig");
const Transform3D = @import("../scene/transform3d.zig").Transform3D;
const avatars = @import("avatars.zig");
const expressions = @import("expressions.zig");
const humanoid = @import("humanoid.zig");

const Entity = ecs.Entity;
const log = std.log.scoped(.fluxion_engine);

/// An animation library read: see `Libraries`.
pub const AnimationLibraryHandle = file_table.Handle("AnimationLibraryHandle");

pub const extension = ".anim";
pub const header = "fluxion_animation";
pub const version = 1;

pub const Loop = enum { none, repeat, ping_pong };
/// How a track's values change between its keys: smoothly, or each held until
/// the next.
pub const Update = enum { continuous, discrete };

/// Two keys closer together than this are at one time.
pub const same_time = 0.0005;

pub const Key = struct {
    time: f32,
    value: Value,
    /// How the track gets to this key from the one before it.
    ease: math.ease.Kind = .linear,

    fn timeOrder(time: f32, key: Key) std.math.Order {
        return std.math.order(time, key.time);
    }
};

/// What a bone's track moves of it.
pub const BoneChannel = enum { position, rotation, scale };

pub const Track = struct {
    /// The entity it moves, from the player's: empty for its own, a name, or
    /// a path, `Panel/Title`.
    target: []u8,
    /// A component's property, `Transform3D.position`; or for a bone's
    /// track, what it moves of it: `position`, `rotation` or `scale`.
    property: []u8,
    /// For a track of a skeleton's bone: the bone's name. Empty for a
    /// component's property.
    bone: []u8 = &.{},
    /// For a track of a morph of the target's mesh: the morph's name, its
    /// `property` `weight`. Empty for any other.
    morph: []u8 = &.{},
    /// For a track of one of a person's bones, of the avatar whose root is
    /// the target: the bone by VRM's name, `leftUpperArm`, its `property`
    /// `rotation` - or `position` for the hips - in a person's own space:
    /// see `humanoid.zig`. Empty for any other.
    humanoid: []u8 = &.{},
    /// For a track of an expression of the avatar whose root is the target:
    /// its name - a preset's as VRM spells it, `blinkLeft`, or one of its
    /// own - its `property` `weight`. Empty for any other.
    expression: []u8 = &.{},
    update: Update = .continuous,
    /// In the order of their times.
    keys: std.ArrayList(Key) = .empty,

    /// What the track says at `time`: the first key's value before it, the
    /// last's after it, and between two, the way to the later one - or with
    /// `discrete`, the earlier one's. Null with no keys. The two keys are
    /// found by halving: a track of a thousand keys costs ten looks.
    pub fn sample(self: *const Track, time: f32) ?Value {
        const keys = self.keys.items;
        if (keys.len == 0) return null;
        if (time <= keys[0].time) return keys[0].value;
        const after = std.sort.upperBound(Key, keys, time, Key.timeOrder);
        if (after >= keys.len) return keys[keys.len - 1].value;
        const before = keys[after - 1];
        const key = keys[after];
        if (self.update == .discrete) return before.value;
        const span = key.time - before.time;
        const t: f32 = if (span > 0) (time - before.time) / span else 1;
        return before.value.lerp(key.value, key.ease.apply(t));
    }

    /// The keys a straight way between their neighbours gives to within
    /// `tolerance` left out, and one key left of a track that never moves: what
    /// a sampled track - a key a frame, from a model's file - is thinned to, for
    /// someone to edit. Keys between are left out only of a track that goes
    /// straight from key to key; one that never moves is one key however it goes.
    pub fn thin(self: *Track, tolerance: f32) void {
        const keys = self.keys.items;
        if (keys.len < 2) return;
        const still = for (keys[1..]) |key| {
            if (keys[0].value.apart(key.value) > tolerance) break false;
        } else true;
        if (still) {
            self.keys.items.len = 1;
            return;
        }
        if (self.update != .continuous) return;
        for (keys) |key| if (key.ease != .linear) return;
        var kept: usize = 1;
        var anchor: usize = 0;
        var at: usize = 2;
        while (at < keys.len) : (at += 1) {
            // Whether everything since the anchor lies on the way to this one.
            const straight = for (keys[anchor + 1..at]) |between| {
                const t = (between.time - keys[anchor].time) / (keys[at].time - keys[anchor].time);
                if (keys[anchor].value.lerp(keys[at].value, t).apart(between.value) > tolerance) break false;
            } else true;
            if (straight) continue;
            anchor = at - 1;
            keys[kept] = keys[anchor];
            kept += 1;
        }
        const last = keys[keys.len - 1];
        keys[kept] = last;
        kept += 1;
        self.keys.items.len = kept;
        if (kept == 2 and keys[0].value.apart(last.value) <= tolerance) self.keys.items.len = 1;
    }

    /// Put `key` in its place among the others, or in place of the one
    /// already at its time, which keeps its time. Where it went.
    pub fn setKey(self: *Track, gpa: Allocator, key: Key) Allocator.Error!usize {
        for (self.keys.items, 0..) |*held, at| {
            if (@abs(held.time - key.time) < same_time) {
                held.* = .{ .time = held.time, .value = key.value, .ease = key.ease };
                return at;
            }
            if (held.time > key.time) {
                try self.keys.insert(gpa, at, key);
                return at;
            }
        }
        try self.keys.append(gpa, key);
        return self.keys.items.len - 1;
    }

    /// The key at `time`, if there is one.
    pub fn keyAt(self: *const Track, time: f32) ?usize {
        for (self.keys.items, 0..) |held, at| {
            if (@abs(held.time - time) < same_time) return at;
        }
        return null;
    }

    /// Keep the keys in the order of their times: after a key has moved.
    pub fn sortKeys(self: *Track) void {
        std.sort.insertion(Key, self.keys.items, {}, struct {
            fn earlier(_: void, a: Key, b: Key) bool {
                return a.time < b.time;
            }
        }.earlier);
    }

    fn deinit(self: *Track, gpa: Allocator) void {
        gpa.free(self.target);
        gpa.free(self.property);
        gpa.free(self.bone);
        gpa.free(self.morph);
        gpa.free(self.humanoid);
        gpa.free(self.expression);
        self.keys.deinit(gpa);
    }
};

pub const Animation = struct {
    name: []u8,
    /// Seconds.
    length: f32 = 1,
    loop: Loop = .none,
    tracks: std.ArrayList(Track) = .empty,

    fn deinit(self: *Animation, gpa: Allocator) void {
        gpa.free(self.name);
        for (self.tracks.items) |*track| track.deinit(gpa);
        self.tracks.deinit(gpa);
    }

    /// The same animation in `gpa`'s memory: what a library read on a
    /// loading thread is made of once it is the game's.
    fn copy(self: *const Animation, gpa: Allocator) Allocator.Error!Animation {
        // Every field copied: one added is copied too.
        comptime std.debug.assert(@typeInfo(Animation).@"struct".field_names.len == 4 and @typeInfo(Track).@"struct".field_names.len == 8);
        var out: Animation = .{ .name = try gpa.dupe(u8, self.name), .length = self.length, .loop = self.loop };
        errdefer out.deinit(gpa);
        try out.tracks.ensureTotalCapacity(gpa, self.tracks.items.len);
        for (self.tracks.items) |*track| {
            var made: Track = .{ .target = try gpa.dupe(u8, track.target), .property = &.{}, .update = track.update };
            errdefer made.deinit(gpa);
            made.property = try gpa.dupe(u8, track.property);
            made.bone = try gpa.dupe(u8, track.bone);
            made.morph = try gpa.dupe(u8, track.morph);
            made.humanoid = try gpa.dupe(u8, track.humanoid);
            made.expression = try gpa.dupe(u8, track.expression);
            try made.keys.appendSlice(gpa, track.keys.items);
            out.tracks.appendAssumeCapacity(made);
        }
        return out;
    }

    /// The track of `target`'s `property`, if there is one.
    pub fn trackOf(self: *Animation, target: []const u8, property: []const u8) ?*Track {
        return self.boneTrackOf(target, "", property);
    }

    /// The track of `bone` of `target`'s skeleton - its `position`,
    /// `rotation` or `scale` - if there is one; with no bone, `trackOf`.
    pub fn boneTrackOf(self: *Animation, target: []const u8, bone: []const u8, property: []const u8) ?*Track {
        for (self.tracks.items) |*track| {
            if (track.morph.len > 0 or track.humanoid.len > 0 or track.expression.len > 0) continue;
            if (std.mem.eql(u8, track.target, target) and std.mem.eql(u8, track.bone, bone) and std.mem.eql(u8, track.property, property)) return track;
        }
        return null;
    }

    /// The track of the weight of the morph called `morph` of `target`'s
    /// mesh, if there is one.
    pub fn morphTrackOf(self: *Animation, target: []const u8, morph: []const u8) ?*Track {
        for (self.tracks.items) |*track| {
            if (std.mem.eql(u8, track.target, target) and std.mem.eql(u8, track.morph, morph)) return track;
        }
        return null;
    }

    /// The track of the weight of the morph called `morph` of `target`'s
    /// mesh, made with no keys if there is none yet.
    pub fn ensureMorphTrack(self: *Animation, gpa: Allocator, target: []const u8, morph: []const u8) Allocator.Error!*Track {
        if (self.morphTrackOf(target, morph)) |found| return found;
        var made: Track = .{ .target = try gpa.dupe(u8, target), .property = &.{} };
        errdefer made.deinit(gpa);
        made.property = try gpa.dupe(u8, "weight");
        made.morph = try gpa.dupe(u8, morph);
        try self.tracks.append(gpa, made);
        return &self.tracks.items[self.tracks.items.len - 1];
    }

    /// The track of `bone` of `target`'s skeleton, made with no keys if
    /// there is none yet.
    pub fn ensureBoneTrack(self: *Animation, gpa: Allocator, target: []const u8, bone: []const u8, property: []const u8) Allocator.Error!*Track {
        if (self.boneTrackOf(target, bone, property)) |found| return found;
        var made: Track = .{ .target = try gpa.dupe(u8, target), .property = &.{} };
        errdefer made.deinit(gpa);
        made.property = try gpa.dupe(u8, property);
        made.bone = try gpa.dupe(u8, bone);
        try self.tracks.append(gpa, made);
        return &self.tracks.items[self.tracks.items.len - 1];
    }

    /// The track of one of a person's bones - by VRM's name, `leftUpperArm`
    /// - of the avatar whose root is `target`: its `rotation`, or the hips'
    /// `position`. Null if there is none.
    pub fn humanoidTrackOf(self: *Animation, target: []const u8, bone: []const u8, property: []const u8) ?*Track {
        for (self.tracks.items) |*track| {
            if (std.mem.eql(u8, track.target, target) and std.mem.eql(u8, track.humanoid, bone) and std.mem.eql(u8, track.property, property)) return track;
        }
        return null;
    }

    /// The track of a person's bone, as `humanoidTrackOf` finds it, made
    /// with no keys if there is none yet.
    pub fn ensureHumanoidTrack(self: *Animation, gpa: Allocator, target: []const u8, bone: []const u8, property: []const u8) Allocator.Error!*Track {
        if (self.humanoidTrackOf(target, bone, property)) |found| return found;
        var made: Track = .{ .target = try gpa.dupe(u8, target), .property = &.{} };
        errdefer made.deinit(gpa);
        made.property = try gpa.dupe(u8, property);
        made.humanoid = try gpa.dupe(u8, bone);
        try self.tracks.append(gpa, made);
        return &self.tracks.items[self.tracks.items.len - 1];
    }

    /// The track of the weight of the expression called `expression` of the
    /// avatar whose root is `target`, if there is one.
    pub fn expressionTrackOf(self: *Animation, target: []const u8, expression: []const u8) ?*Track {
        for (self.tracks.items) |*track| {
            if (std.mem.eql(u8, track.target, target) and std.mem.eql(u8, track.expression, expression)) return track;
        }
        return null;
    }

    /// The track of an expression's weight, as `expressionTrackOf` finds it,
    /// made with no keys if there is none yet.
    pub fn ensureExpressionTrack(self: *Animation, gpa: Allocator, target: []const u8, expression: []const u8) Allocator.Error!*Track {
        if (self.expressionTrackOf(target, expression)) |found| return found;
        var made: Track = .{ .target = try gpa.dupe(u8, target), .property = &.{} };
        errdefer made.deinit(gpa);
        made.property = try gpa.dupe(u8, "weight");
        made.expression = try gpa.dupe(u8, expression);
        try self.tracks.append(gpa, made);
        return &self.tracks.items[self.tracks.items.len - 1];
    }

    /// The track of `target`'s `property`, made with no keys if there is
    /// none yet.
    pub fn ensureTrack(self: *Animation, gpa: Allocator, target: []const u8, property: []const u8) Allocator.Error!*Track {
        return self.ensureBoneTrack(gpa, target, "", property);
    }

    pub fn removeTrack(self: *Animation, gpa: Allocator, at: usize) void {
        var gone = self.tracks.orderedRemove(at);
        gone.deinit(gpa);
    }
};

/// One of a blend space's animations, and where it is played all the way.
pub const BlendPoint = struct {
    /// An animation of the space's library, by its name.
    animation: []u8,
    /// Where it is: along the space's one axis, or across its two.
    at: [2]f32 = .{ 0, 0 },
};

/// Animations of a library played together, each as far as how near a
/// player's blend is to its point: see the module.
pub const BlendSpace = struct {
    name: []u8,
    /// Along one axis - `x` - or across two.
    axes: u8 = 1,
    loop: Loop = .repeat,
    points: std.ArrayList(BlendPoint) = .empty,

    fn deinit(self: *BlendSpace, gpa: Allocator) void {
        gpa.free(self.name);
        for (self.points.items) |point| gpa.free(point.animation);
        self.points.deinit(gpa);
    }

    fn copy(self: *const BlendSpace, gpa: Allocator) Allocator.Error!BlendSpace {
        comptime std.debug.assert(@typeInfo(BlendSpace).@"struct".field_names.len == 4);
        var out: BlendSpace = .{ .name = try gpa.dupe(u8, self.name), .axes = self.axes, .loop = self.loop };
        errdefer out.deinit(gpa);
        try out.points.ensureTotalCapacity(gpa, self.points.items.len);
        for (self.points.items) |point| out.points.appendAssumeCapacity(.{ .animation = try gpa.dupe(u8, point.animation), .at = point.at });
        return out;
    }

    /// How far each of its points is played - in `weights`, one each of the
    /// first as many as it has, all of them one together - where the blend
    /// is `at`: between the two
    /// nearest along one axis, as far as it is near each; across two, by
    /// each point's band toward every other - see `bandWeights`. Past the
    /// last, the last all the way. Nothing for a space with no points.
    pub fn weightsAt(self: *const BlendSpace, at: [2]f32, weights: []f32) void {
        std.debug.assert(weights.len <= self.points.items.len);
        @memset(weights, 0);
        const points = self.points.items[0..weights.len];
        if (points.len == 0) return;
        if (self.axes >= 2) return bandWeights(points, at, weights);
        // The nearest below and above, along the axis.
        var below: ?usize = null;
        var above: ?usize = null;
        for (points, 0..) |point, i| {
            if (point.at[0] <= at[0] and (below == null or point.at[0] > points[below.?].at[0])) below = i;
            if (point.at[0] >= at[0] and (above == null or point.at[0] < points[above.?].at[0])) above = i;
        }
        const low = below orelse return {
            weights[above.?] = 1;
        };
        const high = above orelse return {
            weights[low] = 1;
        };
        const span = points[high].at[0] - points[low].at[0];
        if (low == high or !(span > 0)) {
            weights[low] = 1;
            return;
        }
        const t = (at[0] - points[low].at[0]) / span;
        weights[low] = 1 - t;
        weights[high] += t;
    }
};

/// Gradient band weights: each point's, the least over every other point of
/// how far short of it the blend is on the way from this one to it - one at
/// its own point, nought at or past any other's - all of them then made one
/// together. Exact at each point, and smooth between however they lie.
fn bandWeights(points: []const BlendPoint, at: [2]f32, weights: []f32) void {
    var total: f32 = 0;
    for (points, weights, 0..) |from, *weight, i| {
        var least: f32 = 1;
        for (points, 0..) |to, j| {
            if (i == j) continue;
            const way = [2]f32{ to.at[0] - from.at[0], to.at[1] - from.at[1] };
            const length = way[0] * way[0] + way[1] * way[1];
            if (!(length > 0)) continue;
            const gone = ((at[0] - from.at[0]) * way[0] + (at[1] - from.at[1]) * way[1]) / length;
            least = @min(least, std.math.clamp(1 - gone, 0, 1));
        }
        weight.* = least;
        total += least;
    }
    if (total > 0) {
        for (weights) |*weight| weight.* /= total;
        return;
    }
    // Nowhere near any: the nearest all the way.
    var nearest: usize = 0;
    var best = std.math.inf(f32);
    for (points, 0..) |point, i| {
        const dx = point.at[0] - at[0];
        const dy = point.at[1] - at[1];
        if (dx * dx + dy * dy < best) {
            best = dx * dx + dy * dy;
            nearest = i;
        }
    }
    weights[nearest] = 1;
}

/// A bone of a skeleton a mask names: the entity whose `Skeleton3D` has it,
/// by its path from the player's, and the bone's name.
pub const MaskBone = struct {
    target: []u8,
    bone: []u8,
};

/// What a layer moves of what its player poses, by name: a person's bones,
/// a skeleton's bones, and entities - their properties, morphs and an
/// avatar's expressions - each with all below it, or alone.
pub const Mask = struct {
    name: []u8,
    /// A person's bones, by VRM's name, of the avatar the player poses.
    humanoid: std.ArrayList([]u8) = .empty,
    bones: std.ArrayList(MaskBone) = .empty,
    /// Entities, by their paths from the player's: empty for its own.
    targets: std.ArrayList([]u8) = .empty,
    /// Whether all that hangs below each is in it too: a bone's bones, and
    /// an entity's entities and their bones.
    below: bool = true,

    fn deinit(self: *Mask, gpa: Allocator) void {
        gpa.free(self.name);
        for (self.humanoid.items) |held| gpa.free(held);
        self.humanoid.deinit(gpa);
        for (self.bones.items) |held| {
            gpa.free(held.target);
            gpa.free(held.bone);
        }
        self.bones.deinit(gpa);
        for (self.targets.items) |held| gpa.free(held);
        self.targets.deinit(gpa);
    }

    fn copy(self: *const Mask, gpa: Allocator) Allocator.Error!Mask {
        comptime std.debug.assert(@typeInfo(Mask).@"struct".field_names.len == 5);
        var out: Mask = .{ .name = try gpa.dupe(u8, self.name), .below = self.below };
        errdefer out.deinit(gpa);
        for (self.humanoid.items) |held| try appendCopy(gpa, &out.humanoid, held);
        for (self.targets.items) |held| try appendCopy(gpa, &out.targets, held);
        for (self.bones.items) |held| {
            const target = try gpa.dupe(u8, held.target);
            errdefer gpa.free(target);
            const bone = try gpa.dupe(u8, held.bone);
            errdefer gpa.free(bone);
            try out.bones.append(gpa, .{ .target = target, .bone = bone });
        }
        return out;
    }
};

fn appendCopy(gpa: Allocator, list: *std.ArrayList([]u8), text: []const u8) Allocator.Error!void {
    const held = try gpa.dupe(u8, text);
    errdefer gpa.free(held);
    try list.append(gpa, held);
}

/// What a player plays by a name: an animation of its library, or a blend
/// space of them.
pub const Playable = union(enum) {
    animation: *const Animation,
    space: *const BlendSpace,

    /// What `library` has called `name`: an animation before a space.
    pub fn of(library: *const Library, name: []const u8) ?Playable {
        if (library.find(name)) |found| return .{ .animation = found };
        if (library.findSpace(name)) |found| return .{ .space = found };
        return null;
    }

    /// How long it lasts in its player's time: an animation's seconds; a
    /// blend space goes from nought to one, all its animations in step.
    pub fn length(self: Playable) f32 {
        return switch (self) {
            .animation => |held| held.length,
            .space => 1,
        };
    }

    pub fn loop(self: Playable) Loop {
        return switch (self) {
            .animation => |held| held.loop,
            .space => |held| held.loop,
        };
    }

    /// How many seconds it lasts, where a blend space is blended `at`: its
    /// animations' lengths, each as far as it is played.
    pub fn seconds(self: Playable, library: *const Library, at: [2]f32) f32 {
        const space = switch (self) {
            .animation => |held| return held.length,
            .space => |held| held,
        };
        var weights: [max_points]f32 = undefined;
        const count = @min(space.points.items.len, max_points);
        space.weightsAt(at, weights[0..count]);
        var out: f32 = 0;
        for (space.points.items[0..count], weights[0..count]) |point, weight| {
            const played = library.find(point.animation) orelse continue;
            out += played.length * weight;
        }
        return out;
    }

    /// How fast a player's time goes through it, as its seconds go: one for
    /// an animation, and for a blend space one over how long it lasts.
    fn rate(self: Playable, library: *const Library, at: [2]f32) f32 {
        if (self == .animation) return 1;
        const lasts = self.seconds(library, at);
        return if (lasts > 0) 1 / lasts else 0;
    }
};

/// The most points a blend space plays from: those after are passed over.
pub const max_points = 32;

/// A `.anim` file, as read.
pub const Library = struct {
    source: []u8,
    on_disc: bool,
    animations: std.ArrayList(Animation) = .empty,
    blend_spaces: std.ArrayList(BlendSpace) = .empty,
    masks: std.ArrayList(Mask) = .empty,
    /// Moved on by every change, so a player playing it binds its tracks
    /// again.
    revision: u32 = 0,

    pub fn find(self: *const Library, name: []const u8) ?*const Animation {
        for (self.animations.items) |*held| {
            if (std.mem.eql(u8, held.name, name)) return held;
        }
        return null;
    }

    pub fn findSpace(self: *const Library, name: []const u8) ?*const BlendSpace {
        for (self.blend_spaces.items) |*held| {
            if (std.mem.eql(u8, held.name, name)) return held;
        }
        return null;
    }

    pub fn findMask(self: *const Library, name: []const u8) ?*const Mask {
        for (self.masks.items) |*held| {
            if (std.mem.eql(u8, held.name, name)) return held;
        }
        return null;
    }

    /// A change is done: players bind the tracks again.
    pub fn touched(self: *Library) void {
        self.revision +%= 1;
    }

    /// Its place among the animations.
    pub fn indexOf(self: *const Library, name: []const u8) ?usize {
        for (self.animations.items, 0..) |held, at| {
            if (std.mem.eql(u8, held.name, name)) return at;
        }
        return null;
    }

    /// A new animation with no tracks, after the others. The caller gives it
    /// a name none of them has.
    pub fn addAnimation(self: *Library, gpa: Allocator, name: []const u8) Allocator.Error!*Animation {
        const made: Animation = .{ .name = try gpa.dupe(u8, name) };
        self.animations.append(gpa, made) catch |err| {
            gpa.free(made.name);
            return err;
        };
        return &self.animations.items[self.animations.items.len - 1];
    }

    pub fn removeAnimation(self: *Library, gpa: Allocator, at: usize) void {
        var gone = self.animations.orderedRemove(at);
        gone.deinit(gpa);
    }

    pub fn renameAnimation(self: *Library, gpa: Allocator, at: usize, name: []const u8) Allocator.Error!void {
        const held = &self.animations.items[at];
        const copy = try gpa.dupe(u8, name);
        gpa.free(held.name);
        held.name = copy;
    }

    /// Its animations let go of: what a library made in code and never
    /// kept does.
    pub fn deinitContent(self: *Library, gpa: Allocator) void {
        for (self.animations.items) |*held| held.deinit(gpa);
        self.animations.deinit(gpa);
        for (self.blend_spaces.items) |*held| held.deinit(gpa);
        self.blend_spaces.deinit(gpa);
        for (self.masks.items) |*held| held.deinit(gpa);
        self.masks.deinit(gpa);
    }
};

const Table = id.handle.Table(Library);

fn toId(handle: AnimationLibraryHandle) Table.Handle {
    return .{ .index = handle.index, .generation = handle.generation };
}

fn fromId(handle: Table.Handle) AnimationLibraryHandle {
    return .{ .index = handle.index, .generation = handle.generation };
}

// -------------------------------------------------------------------------
// Reading and writing
// -------------------------------------------------------------------------

pub const ReadError = error{ NotAnimations, NewerVersion, Malformed } || json.Error;

/// The animations `text` says, into `into`. What makes no sense in it is
/// said in the log and left out.
pub fn read(gpa: Allocator, into: *Library, text: []const u8) ReadError!void {
    var doc = try json.parse(gpa, text, .{});
    defer doc.deinit();
    const root = doc.root;
    if (root.asObject() == null or !root.has(header)) return error.NotAnimations;
    if ((root.get(header).asInt(i64) orelse return error.Malformed) > version) return error.NewerVersion;
    for (root.get("animations").items()) |given| {
        const name = given.get("name").asString() orelse continue;
        var made: Animation = .{ .name = try gpa.dupe(u8, name) };
        errdefer made.deinit(gpa);
        made.length = @floatCast(@max(given.get("length").asFloat(f64) orelse 1, 0));
        if (given.get("loop").asString()) |text_loop| made.loop = std.meta.stringToEnum(Loop, text_loop) orelse .none;
        for (given.get("tracks").items()) |track_json| {
            const prop = track_json.get("property").asString() orelse continue;
            var track: Track = .{
                .target = try gpa.dupe(u8, track_json.get("target").asString() orelse ""),
                .property = &.{},
            };
            errdefer track.deinit(gpa);
            track.property = try gpa.dupe(u8, prop);
            track.bone = try gpa.dupe(u8, track_json.get("bone").asString() orelse "");
            track.morph = try gpa.dupe(u8, track_json.get("morph").asString() orelse "");
            track.humanoid = try gpa.dupe(u8, track_json.get("humanoid").asString() orelse "");
            track.expression = try gpa.dupe(u8, track_json.get("expression").asString() orelse "");
            if (track_json.get("update").asString()) |text_update| track.update = std.meta.stringToEnum(Update, text_update) orelse .continuous;
            for (track_json.get("keys").items()) |key_json| {
                const value = valueOf(key_json.get("value")) orelse {
                    log.warn("{s}: a key of {s}'s {s} has no value that moves", .{ into.source, made.name, prop });
                    continue;
                };
                var key: Key = .{ .time = @floatCast(key_json.get("time").asFloat(f64) orelse 0), .value = value };
                if (key_json.get("ease").asString()) |text_ease| key.ease = std.meta.stringToEnum(math.ease.Kind, text_ease) orelse .linear;
                try track.keys.append(gpa, key);
            }
            track.sortKeys();
            try made.tracks.append(gpa, track);
        }
        try into.animations.append(gpa, made);
    }
    for (root.get("blend_spaces").items()) |given| {
        const name = given.get("name").asString() orelse continue;
        var made: BlendSpace = .{ .name = try gpa.dupe(u8, name) };
        errdefer made.deinit(gpa);
        made.axes = if ((given.get("axes").asInt(i64) orelse 1) >= 2) 2 else 1;
        if (given.get("loop").asString()) |text_loop| made.loop = std.meta.stringToEnum(Loop, text_loop) orelse .repeat;
        for (given.get("points").items()) |point_json| {
            const played = point_json.get("animation").asString() orelse continue;
            const at = point_json.get("at");
            var point: BlendPoint = .{ .animation = &.{} };
            if (at.asFloat(f64)) |x| point.at[0] = @floatCast(x) else for (at.items()[0..@min(2, at.items().len)], 0..) |number, i| {
                point.at[i] = @floatCast(number.asFloat(f64) orelse 0);
            }
            point.animation = try gpa.dupe(u8, played);
            made.points.append(gpa, point) catch |err| {
                gpa.free(point.animation);
                return err;
            };
        }
        if (made.points.items.len > max_points) log.warn("{s}: the blend space {s} has {d} points, and the first {d} are played", .{ into.source, made.name, made.points.items.len, max_points });
        try into.blend_spaces.append(gpa, made);
    }
    for (root.get("masks").items()) |given| {
        const name = given.get("name").asString() orelse continue;
        var made: Mask = .{ .name = try gpa.dupe(u8, name) };
        errdefer made.deinit(gpa);
        made.below = given.get("below").asBool() orelse true;
        for (given.get("humanoid").items()) |bone| try appendCopy(gpa, &made.humanoid, bone.asString() orelse continue);
        for (given.get("targets").items()) |target| try appendCopy(gpa, &made.targets, target.asString() orelse continue);
        for (given.get("bones").items()) |bone_json| {
            const bone = bone_json.get("bone").asString() orelse continue;
            const target = try gpa.dupe(u8, bone_json.get("target").asString() orelse "");
            errdefer gpa.free(target);
            const held = try gpa.dupe(u8, bone);
            errdefer gpa.free(held);
            try made.bones.append(gpa, .{ .target = target, .bone = held });
        }
        try into.masks.append(gpa, made);
    }
}

/// A key's value as a file writes it. A string is a colour when it reads
/// as one, `"#ff8800"`, and a name otherwise; two numbers are a `Vec2`,
/// three a `Vec3`, four a colour, and `{"x", "y", "z", "w"}` a rotation.
pub fn valueOf(given: json.Value) ?Value {
    switch (given) {
        .int => |n| return .{ .number = @floatFromInt(n) },
        .float => |f| return .{ .number = f },
        .bool => |b| return .{ .flag = b },
        .string => |text| {
            const c = Color.parse(text) orelse return .nameOf(text);
            return .{ .color = .{ c.r, c.g, c.b, c.a } };
        },
        .array => {
            const items = given.items();
            var numbers: [4]f32 = undefined;
            if (items.len < 2 or items.len > 4) return null;
            for (items, 0..) |item, at| numbers[at] = @floatCast(item.asFloat(f64) orelse return null);
            if (items.len == 2) return .{ .vec2 = .{ numbers[0], numbers[1] } };
            if (items.len == 3) return .{ .vec3 = .{ numbers[0], numbers[1], numbers[2] } };
            return .{ .color = numbers };
        },
        .object => {
            var xyzw: [4]f32 = undefined;
            for (&xyzw, [_][]const u8{ "x", "y", "z", "w" }) |*into, name| into.* = @floatCast(given.get(name).asFloat(f64) orelse return null);
            return .{ .quat = xyzw };
        },
        else => return null,
    }
}

fn writeValue(w: *json.Writer, value: Value) json.Writer.Error!void {
    switch (value) {
        .number => |n| try w.write(n),
        .flag => |on| try w.write(on),
        .vec2 => |xy| try w.write(xy),
        .vec3 => |xyz| try w.write(xyz),
        .quat => |q| {
            try w.beginObject();
            try w.field("x", q[0]);
            try w.field("y", q[1]);
            try w.field("z", q[2]);
            try w.field("w", q[3]);
            try w.endObject();
        },
        .color => |rgba| try w.write(rgba),
        .name => try w.write(value.text()),
    }
}

const write_options: json.WriteOptions = .{ .indent = 2 };

/// A library as its file's text, the caller's.
pub fn textOfLibrary(gpa: Allocator, library: *const Library) ![]u8 {
    return json.stringify(gpa, Document{ .library = library }, write_options);
}

/// A library as its file, for `json.save` and `json.stringify`.
const Document = struct {
    library: *const Library,

    pub fn toJson(self: Document, w: *json.Writer) json.Writer.Error!void {
        try w.beginObject();
        try w.field(header, @as(u32, version));
        try w.key("animations");
        try w.beginArray();
        for (self.library.animations.items) |*held| {
            try w.beginObject();
            try w.field("name", held.name);
            try w.field("length", held.length);
            if (held.loop != .none) try w.field("loop", @tagName(held.loop));
            try w.key("tracks");
            try w.beginArray();
            for (held.tracks.items) |*track| {
                try w.beginObject();
                try w.field("target", track.target);
                if (track.bone.len > 0) try w.field("bone", track.bone);
                if (track.morph.len > 0) try w.field("morph", track.morph);
                if (track.humanoid.len > 0) try w.field("humanoid", track.humanoid);
                if (track.expression.len > 0) try w.field("expression", track.expression);
                try w.field("property", track.property);
                if (track.update != .continuous) try w.field("update", @tagName(track.update));
                try w.key("keys");
                try w.beginArray();
                for (track.keys.items) |key| {
                    try w.beginObject();
                    try w.field("time", key.time);
                    try w.key("value");
                    try writeValue(w, key.value);
                    if (key.ease != .linear) try w.field("ease", @tagName(key.ease));
                    try w.endObject();
                }
                try w.endArray();
                try w.endObject();
            }
            try w.endArray();
            try w.endObject();
        }
        try w.endArray();
        if (self.library.blend_spaces.items.len > 0) {
            try w.key("blend_spaces");
            try w.beginArray();
            for (self.library.blend_spaces.items) |*held| {
                try w.beginObject();
                try w.field("name", held.name);
                if (held.axes >= 2) try w.field("axes", @as(u32, 2));
                if (held.loop != .repeat) try w.field("loop", @tagName(held.loop));
                try w.key("points");
                try w.beginArray();
                for (held.points.items) |point| {
                    try w.beginObject();
                    try w.field("animation", point.animation);
                    if (held.axes >= 2) try w.field("at", point.at) else try w.field("at", point.at[0]);
                    try w.endObject();
                }
                try w.endArray();
                try w.endObject();
            }
            try w.endArray();
        }
        if (self.library.masks.items.len > 0) {
            try w.key("masks");
            try w.beginArray();
            for (self.library.masks.items) |*held| {
                try w.beginObject();
                try w.field("name", held.name);
                if (held.humanoid.items.len > 0) try w.field("humanoid", held.humanoid.items);
                if (held.bones.items.len > 0) {
                    try w.key("bones");
                    try w.beginArray();
                    for (held.bones.items) |bone| {
                        try w.beginObject();
                        try w.field("target", bone.target);
                        try w.field("bone", bone.bone);
                        try w.endObject();
                    }
                    try w.endArray();
                }
                if (held.targets.items.len > 0) try w.field("targets", held.targets.items);
                if (!held.below) try w.field("below", false);
                try w.endObject();
            }
            try w.endArray();
        }
        try w.endObject();
    }
};

// -------------------------------------------------------------------------
// The table
// -------------------------------------------------------------------------

/// Every animation library read, and the handles they are found by.
pub const Libraries = struct {
    table: Table = .empty,
    /// What `namesOf` hands out.
    names: std.ArrayList([]const u8) = .empty,

    pub fn deinit(self: *Libraries, gpa: Allocator) void {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            entry.value.deinitContent(gpa);
            gpa.free(entry.value.source);
        }
        self.table.deinit(gpa);
        self.names.deinit(gpa);
    }

    /// The animation called `name` of an `AnimationPlayer`'s library, or
    /// null for none: a player with no library read, or none of that name.
    pub fn ofPlayer(self: *Libraries, world: *ecs.World, player: Entity, name: []const u8) ?*const Animation {
        const held = world.get(player, AnimationPlayer) orelse return null;
        const library = self.get(held.library) orelse return null;
        return library.find(name);
    }

    /// What an `AnimationPlayer` plays by `name`: an animation or a blend
    /// space of its library. Null for a player with no library read, or none
    /// of that name.
    pub fn playableOf(self: *Libraries, world: *ecs.World, player: Entity, name: []const u8) ?Playable {
        const held = world.get(player, AnimationPlayer) orelse return null;
        const library = self.get(held.library) orelse return null;
        return Playable.of(library, name);
    }

    /// The animations an `AnimationPlayer`'s library holds, in its order,
    /// then its blend spaces: a list good until the next such question.
    pub fn namesOf(self: *Libraries, gpa: Allocator, world: *ecs.World, player: Entity) Allocator.Error![]const []const u8 {
        self.names.clearRetainingCapacity();
        const held = world.get(player, AnimationPlayer) orelse return self.names.items;
        const library = self.get(held.library) orelse return self.names.items;
        for (library.animations.items) |*animation| try self.names.append(gpa, animation.name);
        for (library.blend_spaces.items) |*space| try self.names.append(gpa, space.name);
        return self.names.items;
    }

    /// Read a `.anim` file, or find the one read from there already. One
    /// that reads and makes no sense is kept empty, and why is said.
    pub fn load(self: *Libraries, app: *App, path: []const u8) !AnimationLibraryHandle {
        if (self.find(path)) |known| return known;
        const source = try app.project.canonical(app.gpa, path);
        defer app.gpa.free(source);
        if (self.find(source)) |known| return known;
        const text = try app.project.readFileAlloc(app.gpa, source, .limited(file_table.file_limit));
        defer app.gpa.free(text);
        if (Project.isProjectPath(source)) {
            _ = app.project.uidOf(source) catch |err|
                log.warn("the {s} file beside {s} does not read: {t}", .{ Project.uid_extension, source, err });
        }
        return self.keep(app.gpa, source, text, true);
    }

    /// A library a loading thread read from the file at `source` - in the
    /// memory of its own allocator - kept as `load` keeps one, copied into
    /// `gpa`'s. Nothing for a file read already.
    pub fn adoptRead(self: *Libraries, gpa: Allocator, source: []const u8, given: *const Library) !void {
        if (self.find(source) != null) return;
        const name = try gpa.dupe(u8, source);
        errdefer gpa.free(name);
        var made: Library = .{ .source = name, .on_disc = true };
        errdefer made.deinitContent(gpa);
        try made.animations.ensureTotalCapacity(gpa, given.animations.items.len);
        for (given.animations.items) |*held| made.animations.appendAssumeCapacity(try held.copy(gpa));
        try made.blend_spaces.ensureTotalCapacity(gpa, given.blend_spaces.items.len);
        for (given.blend_spaces.items) |*held| made.blend_spaces.appendAssumeCapacity(try held.copy(gpa));
        try made.masks.ensureTotalCapacity(gpa, given.masks.items.len);
        for (given.masks.items) |*held| made.masks.appendAssumeCapacity(try held.copy(gpa));
        _ = try self.table.add(gpa, made);
    }

    /// A library from text rather than a file: a test's, or a tool's. A
    /// name given before gets the new text.
    pub fn add(self: *Libraries, gpa: Allocator, name: []const u8, text: []const u8) !AnimationLibraryHandle {
        if (self.find(name)) |known| {
            try self.readAgain(gpa, known, text);
            return known;
        }
        return self.keep(gpa, name, text, false);
    }

    /// Animations made in code - a model's - kept under `name`, taken from
    /// `animations`, which is left empty: a name given before gets them,
    /// and what plays it binds its tracks again.
    pub fn adopt(self: *Libraries, gpa: Allocator, name: []const u8, animations: *std.ArrayList(Animation)) !AnimationLibraryHandle {
        if (self.find(name)) |known| {
            const held = self.table.get(toId(known)).?;
            held.deinitContent(gpa);
            held.blend_spaces = .empty;
            held.masks = .empty;
            held.animations = animations.*;
            animations.* = .empty;
            held.touched();
            return known;
        }
        const source = try gpa.dupe(u8, name);
        errdefer gpa.free(source);
        const handle = fromId(try self.table.add(gpa, .{ .source = source, .on_disc = false, .animations = animations.* }));
        animations.* = .empty;
        return handle;
    }

    fn keep(self: *Libraries, gpa: Allocator, source: []const u8, text: []const u8, on_disc: bool) !AnimationLibraryHandle {
        const name = try gpa.dupe(u8, source);
        errdefer gpa.free(name);
        var made: Library = .{ .source = name, .on_disc = on_disc };
        read(gpa, &made, text) catch |err| switch (err) {
            error.OutOfMemory => return error.OutOfMemory,
            else => log.warn("{s} does not read as animations: {t}", .{ source, err }),
        };
        errdefer made.deinitContent(gpa);
        return fromId(try self.table.add(gpa, made));
    }

    /// New text for a library: an editor's, as it undoes. Text that does not
    /// read leaves what it said before.
    pub fn setText(self: *Libraries, app: *App, handle: AnimationLibraryHandle, text: []const u8) !void {
        return self.readAgain(app.gpa, handle, text);
    }

    fn readAgain(self: *Libraries, gpa: Allocator, handle: AnimationLibraryHandle, text: []const u8) !void {
        const held = self.table.get(toId(handle)) orelse return error.NoSuchAnimations;
        var fresh: Library = .{ .source = held.source, .on_disc = held.on_disc, .revision = held.revision +% 1 };
        read(gpa, &fresh, text) catch |err| {
            fresh.deinitContent(gpa);
            return switch (err) {
                error.OutOfMemory => error.OutOfMemory,
                else => log.warn("{s} does not read as animations: {t}", .{ held.source, err }),
            };
        };
        held.deinitContent(gpa);
        held.* = fresh;
    }

    /// Read a library's file again. Says whether there was a file to read.
    pub fn reload(self: *Libraries, app: *App, handle: AnimationLibraryHandle) !bool {
        const held = self.table.get(toId(handle)) orelse return false;
        if (!held.on_disc) return false;
        const text = try app.project.readFileAlloc(app.gpa, held.source, .limited(file_table.file_limit));
        defer app.gpa.free(text);
        try self.setText(app, handle, text);
        return true;
    }

    pub fn find(self: *Libraries, source: []const u8) ?AnimationLibraryHandle {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            if (std.mem.eql(u8, entry.value.source, source)) return fromId(entry.handle);
        }
        return null;
    }

    pub fn get(self: *Libraries, handle: AnimationLibraryHandle) ?*const Library {
        return self.table.get(toId(handle));
    }

    /// A library to change, for an editor, which calls `Library.touched`
    /// when it is done.
    pub fn edit(self: *Libraries, handle: AnimationLibraryHandle) ?*Library {
        return self.table.get(toId(handle));
    }

    /// The library as its file would be, into fresh memory: what an editor
    /// saves and keeps to undo by. The caller frees it. The app is not
    /// needed - nothing in a library names another file - but every table of
    /// a kind of file an editor opens is asked the same way.
    pub fn textOf(self: *Libraries, _: *App, gpa: Allocator, handle: AnimationLibraryHandle) ![]u8 {
        const held = self.table.get(toId(handle)) orelse return error.NoSuchAnimations;
        return json.stringify(gpa, Document{ .library = held }, write_options);
    }

    /// Write a library back to its file, and give it a UUID if it has none.
    pub fn save(self: *Libraries, app: *App, handle: AnimationLibraryHandle) !void {
        const io = app.io orelse return error.NoIo;
        const held = self.table.get(toId(handle)) orelse return error.NoSuchAnimations;
        if (!held.on_disc) return error.NotAFile;
        const file = try app.project.osPath(app.gpa, held.source);
        defer app.gpa.free(file);
        try json.save(io, file, Document{ .library = held }, write_options);
        if (Project.isProjectPath(held.source)) _ = try app.project.ensureUid(held.source);
    }

    pub fn sourceOf(self: *Libraries, handle: AnimationLibraryHandle) ?[]const u8 {
        const held = self.table.get(toId(handle)) orelse return null;
        return held.source;
    }

    pub fn renamed(self: *Libraries, gpa: Allocator, old: []const u8, new: []const u8) Allocator.Error!void {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            if (!entry.value.on_disc) continue;
            const rest = Project.under(entry.value.source, old) orelse continue;
            const moved = try std.mem.concat(gpa, u8, &.{ new, rest });
            gpa.free(entry.value.source);
            entry.value.source = moved;
        }
    }
};

// -------------------------------------------------------------------------
// The player
// -------------------------------------------------------------------------

/// How long an animation's name may be, in a player: a model's are often
/// long, `Armature|Walk.Cycle`.
pub const name_len = Value.name_len;

/// How a layer is put on what is under it: over it, as far as its weight;
/// or added to it, as far as each thing it moves is from its rest - from
/// nought, a property's - times its weight.
pub const LayerMode = enum(u8) { override, additive };

/// Plays the animations of a library on its entity and the ones under it.
/// See the top of this file.
pub const AnimationPlayer = extern struct {
    /// The animations it plays: an `.anim` library, or a model's `#animations`.
    library: AnimationLibraryHandle = .none,
    /// The animation it starts with the first time the game runs its entity;
    /// empty for none.
    autoplay: [name_len]u8 = @splat(0),
    /// Faster above 1, slower below.
    speed: f32 = 1,
    /// Held where it is while on.
    paused: bool = false,
    /// The animation it plays, or played last.
    current: [name_len]u8 = @splat(0),
    /// Whether it is playing now. Read-only.
    playing: bool = false,
    /// Seconds into `current`.
    position: f32 = 0,
    /// What `play`, `stop`, `seek` and `queue` asked the engine's pass for.
    request: Request = .none,
    wanted: [name_len]u8 = @splat(0),
    from: f32 = 0,
    /// Played after `current` finishes: `queue`.
    next: [name_len]u8 = @splat(0),
    /// Whether the pass has looked at it yet, and so at `autoplay`.
    started: bool = false,
    /// Played from its end toward its start: `playBackwards`.
    backwards: bool = false,
    /// How long a change from one animation to another takes, in seconds,
    /// where `play` does not say: what it played fades out as the new one
    /// fades in. Nought cuts straight to it.
    default_blend: f32 = 0,
    /// What `play` asked the fade to take; below nought, `default_blend`.
    blend: f32 = -1,
    /// While a change fades: what it played before, where in it it is, and
    /// how long the fade has gone and takes.
    fading: [name_len]u8 = @splat(0),
    fading_position: f32 = 0,
    fade: f32 = 0,
    fade_length: f32 = 0,
    /// Where in a blend space it plays: along its one axis, or across its
    /// two.
    blend_x: f32 = 0,
    blend_y: f32 = 0,
    /// The player this one plays over, as a layer of it - its tracks bound
    /// from that player's entity - or none for one that poses its own.
    over: Entity = .none,
    /// How far a layer shows over what is under it, from nought to one.
    weight: f32 = 1,
    /// Whether a layer is put over what is under it, or added to it.
    mode: LayerMode = .override,
    /// The mask of its library a layer moves only what is in; empty for
    /// all it moves.
    mask: [name_len]u8 = @splat(0),
    /// A layer's place among those over the same player: the lowest first,
    /// each over those before it.
    order: i32 = 0,
    /// Whether a layer showed at the last pass: what a change fades from.
    shown: bool = false,
    /// What it was last posed with - its blend, weight, mode, mask, what it
    /// plays over and its order - as one number: a change to any of them
    /// poses its group again, though nothing plays. Nought before its first
    /// pass.
    posed_look: u64 = 0,

    pub const Request = enum(u8) { none, play, stop, seek };

    pub const signals = .{
        // An animation began: from `play`, or the next of the queue.
        .animation_started = struct { name: []const u8 },
        // An animation that does not loop got to its end - its start,
        // played backwards - and stopped there.
        .animation_finished = struct { name: []const u8 },
    };

    pub const reflect_name = "AnimationPlayer";
    pub const reflect_fields = .{
        .autoplay = .{attr.Doc{ .text = "Starts by itself when the game first runs its entity; empty for none" }},
        .speed = .{attr.Doc{ .text = "Faster above 1, slower below" }},
        .paused = .{attr.Doc{ .text = "Held where it is" }},
        .current = .{attr.ReadOnly{}},
        .playing = .{attr.ReadOnly{}},
        .position = .{ attr.ReadOnly{}, attr.Unit{ .text = "s" } },
        .request = .{attr.Hidden{}},
        .wanted = .{attr.Hidden{}},
        .from = .{attr.Hidden{}},
        .next = .{attr.Hidden{}},
        .started = .{attr.Hidden{}},
        .backwards = .{attr.Hidden{}},
        .default_blend = .{ attr.Unit{ .text = "s" }, attr.Range{ .min = 0, .max = 10 }, attr.Doc{ .text = "How long a change of animation fades from one to the other where play does not say; nought cuts" } },
        .blend = .{attr.Hidden{}},
        .fading = .{attr.Hidden{}},
        .fading_position = .{attr.Hidden{}},
        .fade = .{attr.Hidden{}},
        .fade_length = .{attr.Hidden{}},
        .blend_x = .{attr.Doc{ .text = "Where in a blend space it plays, along its first axis" }},
        .blend_y = .{attr.Doc{ .text = "Where in a blend space of two axes it plays, along its second" }},
        .over = .{attr.Doc{ .text = "The player this one plays over, as a layer of it: none for one that poses its own entity" }},
        .weight = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How far a layer shows over what is under it" } },
        .mode = .{attr.Doc{ .text = "Whether a layer is put over what is under it, or added to it as far as it is from rest" }},
        .mask = .{attr.Doc{ .text = "The mask of its library a layer moves only what is in: empty for all it moves" }},
        .order = .{attr.Doc{ .text = "A layer's place among those over the same player: the lowest first" }},
        .shown = .{ attr.Hidden{}, attr.Unsaved{} },
        .posed_look = .{ attr.Hidden{}, attr.Unsaved{} },
    };
    pub const reflect_methods = .{
        .play = .{ attr.Params{ .names = &.{ "name", "blend" } }, attr.defaults(.{ "", @as(f32, -1) }) },
        .playBackwards = .{attr.Params{ .names = &.{"name"} }},
        .pause = .{},
        .stop = .{},
        .seek = .{attr.Params{ .names = &.{"position"} }},
        .queue = .{attr.Params{ .names = &.{"name"} }},
        .clearQueue = .{},
        .isPlaying = .{},
        .currentName = .{},
        .setBlend = .{ attr.Params{ .names = &.{ "x", "y" } }, attr.defaults(.{ @as(f32, 0), @as(f32, 0) }) },
        .setMask = .{attr.Params{ .names = &.{"name"} }},
        .maskName = .{},
    };

    /// Where in a blend space it plays: along its one axis, `x`, or across
    /// its two.
    pub fn setBlend(self: *AnimationPlayer, x: f32, y: f32) void {
        self.blend_x = x;
        self.blend_y = y;
    }

    /// The mask of its library a layer moves only what is in, by its name:
    /// empty for all it moves.
    pub fn setMask(self: *AnimationPlayer, name: []const u8) void {
        fixed_text.set(&self.mask, name);
    }

    /// The mask of its library a layer moves only what is in, by its name:
    /// empty for none.
    pub fn maskName(self: *const AnimationPlayer) []const u8 {
        return fixed_text.get(&self.mask);
    }

    /// Play `name` from its start, at the next pass, fading in over `blend`
    /// seconds from what it plays - `default_blend` where `blend` is below
    /// nought. With no name, what it played last goes on from where it was:
    /// after `pause`.
    pub fn play(self: *AnimationPlayer, name: []const u8, blend: f32) void {
        self.paused = false;
        self.blend = blend;
        if (name.len == 0) {
            if (self.playing or self.request == .play) return;
            self.request = .play;
            self.wanted = self.current;
            self.from = self.position;
            self.playing = true;
            return;
        }
        self.request = .play;
        fixed_text.set(&self.wanted, name);
        self.from = 0;
        self.backwards = false;
        self.playing = true;
    }

    /// Play `name` from its end toward its start, at the next pass.
    pub fn playBackwards(self: *AnimationPlayer, name: []const u8) void {
        self.play(name, -1);
        self.from = from_the_end;
        self.backwards = true;
    }

    /// Hold it where it is; `play()` goes on from there.
    pub fn pause(self: *AnimationPlayer) void {
        self.paused = true;
    }

    /// Whether it plays now: not stopped, finished or paused.
    pub fn isPlaying(self: *const AnimationPlayer) bool {
        return self.playing and !self.paused;
    }

    /// Forget what `queue` asked for.
    pub fn clearQueue(self: *AnimationPlayer) void {
        self.next = @splat(0);
    }

    /// Where `playBackwards` starts: the animation's end, known only once
    /// the pass finds the animation.
    const from_the_end: f32 = -1;

    /// Stop, back at the start, saying nothing.
    pub fn stop(self: *AnimationPlayer) void {
        self.request = .stop;
        self.playing = false;
    }

    /// To `to` seconds into what it plays, posed there at the next pass
    /// whether it plays or not.
    pub fn seek(self: *AnimationPlayer, to: f32) void {
        if (self.request == .play) {
            self.from = @max(to, 0);
            return;
        }
        self.request = .seek;
        self.from = @max(to, 0);
    }

    /// Play `name` once what it plays has finished - at once when it plays
    /// nothing - fading in over `default_blend`.
    pub fn queue(self: *AnimationPlayer, name: []const u8) void {
        if (!self.playing and self.request != .play) return self.play(name, -1);
        fixed_text.set(&self.next, name);
    }

    /// The animation it plays, or played last, by its name: empty for none.
    pub fn currentName(self: *const AnimationPlayer) []const u8 {
        return fixed_text.get(&self.current);
    }

    pub fn autoplayName(self: *const AnimationPlayer) []const u8 {
        return fixed_text.get(&self.autoplay);
    }

    pub fn setAutoplay(self: *AnimationPlayer, name: []const u8) void {
        fixed_text.set(&self.autoplay, name);
    }
};

/// A track bound to the entity and what it moves of it: a property, a
/// bone of its skeleton, a morph of its mesh, a person's bone by its
/// avatar's rig, or an avatar's expression - by its place among them.
const Bound = struct {
    track: usize,
    entity: Entity,
    moves: union(enum) {
        property: Property,
        bone: struct { index: u16, channel: BoneChannel },
        morph: u16,
        /// A person's bone: one of the bones of the skeleton on `entity`,
        /// or `entity` itself for none; fitted as its rig says.
        humanoid: struct { bone: ?u16, fit: humanoid.Fit },
        /// An expression of the avatar whose root `entity` is, by its place
        /// in its set.
        expression: u16,
    },

    /// What the track says `time` seconds into `animation`, as `local` makes
    /// it: null where it has no keys, or says what does not move it.
    fn sample(self: Bound, animation: *const Animation, time: f32) ?Value {
        return self.local(animation.tracks.items[self.track].sample(time) orelse return null);
    }

    /// What a track says, as what it moves takes it: a person's bone's turn
    /// or place from what it hangs from - see `humanoid.zig` - and anything
    /// else as it is. Null for a value that does not move it.
    fn local(self: Bound, value: Value) ?Value {
        const held = switch (self.moves) {
            .humanoid => |held| held,
            else => return value,
        };
        return switch (held.fit) {
            .rotation => |turn| if (value == .quat) quatValue(turn.onto(quatOf(value.quat))) else null,
            .position => |place| if (value == .vec3) .{ .vec3 = place.onto(.fromArray(value.vec3)).array() } else null,
        };
    }

    /// `value` - as `local` makes it - where the track puts it.
    fn put(self: Bound, app: *App, value: Value) void {
        switch (self.moves) {
            .property => |property| _ = property.write(app, self.entity, value),
            .morph => |at| {
                if (value != .number) return;
                const weights = app.world.get(self.entity, MorphWeights3D) orelse return;
                weights.weights[at] = @floatCast(value.number);
            },
            .bone => |bone| putBone(app, self.entity, bone.index, bone.channel, value),
            .humanoid => |held| {
                const channel = channelOf(held.fit);
                if (held.bone) |index| return putBone(app, self.entity, index, channel, value);
                const placed = app.world.get(self.entity, Transform3D) orelse return;
                switch (channel) {
                    .rotation => if (value == .quat) {
                        placed.rotation = .of(quatOf(value.quat).norm());
                    },
                    .position => if (value == .vec3) {
                        placed.position = .fromArray(value.vec3);
                    },
                    .scale => {},
                }
            },
            .expression => |at| {
                if (value != .number) return;
                const weights = app.world.get(self.entity, expressions.Expressions3D) orelse return;
                const set = app.expression_sets.get(weights.avatarPath()) orelse return;
                if (at >= set.expressions.len) return;
                const weight = weights.weightOf(set, at) orelse return;
                weight.* = std.math.clamp(@as(f32, @floatCast(value.number)), 0, 1);
            },
        }
    }

    /// What it is at rest, as `local` makes it: a bone's or a person's
    /// bone's rest, and nought for a morph's or an expression's weight; null
    /// for a property's.
    fn rest(self: Bound, app: *App) ?Value {
        switch (self.moves) {
            .property => return null,
            .morph, .expression => return .{ .number = 0 },
            .bone => |bone| return boneRest(app, self.entity, bone.index, bone.channel),
            .humanoid => |held| return self.local(switch (held.fit) {
                .rotation => quatValue(.identity),
                .position => |place| .{ .vec3 = place.rest().array() },
            }),
        }
    }

    /// What it moves, as one number - the entity, and its property, bone,
    /// morph or expression - so that the same is found in two animations,
    /// whichever kinds of track move it.
    fn key(self: Bound, animation: *const Animation) u64 {
        var hash: std.hash.Wyhash = .init(@bitCast(self.entity));
        switch (self.moves) {
            .property => {
                hash.update("property\x00");
                hash.update(animation.tracks.items[self.track].property);
            },
            .bone => |bone| hashBone(&hash, bone.index, bone.channel),
            .humanoid => |held| if (held.bone) |index| hashBone(&hash, index, channelOf(held.fit)) else {
                // Its entity's own place or turn, as a track of its property
                // moves it.
                hash.update("property\x00");
                hash.update(switch (held.fit) {
                    .rotation => "Transform3D.rotation",
                    .position => "Transform3D.position",
                });
            },
            .morph => |at| {
                hash.update("morph\x00");
                hash.update(std.mem.asBytes(&at));
            },
            .expression => |at| {
                hash.update("expression\x00");
                hash.update(std.mem.asBytes(&at));
            },
        }
        return hash.final();
    }
};

fn hashBone(hash: *std.hash.Wyhash, index: u16, channel: BoneChannel) void {
    hash.update("bone\x00");
    hash.update(std.mem.asBytes(&index));
    hash.update(@tagName(channel));
}

fn channelOf(fit: humanoid.Fit) BoneChannel {
    return switch (fit) {
        .rotation => .rotation,
        .position => .position,
    };
}

/// `value` put as bone `index`'s `channel`, of the pose of the skeleton on
/// `entity`.
fn putBone(app: *App, entity: Entity, index: u16, channel: BoneChannel, value: Value) void {
    const held_pose = app.poses.of(app, entity) orelse return;
    if (index >= held_pose.locals.len) return;
    const at = &held_pose.locals[index];
    switch (channel) {
        .position => if (value == .vec3) {
            at.translation = .fromArray(value.vec3);
        } else return,
        .rotation => if (value == .quat) {
            at.rotation = quatOf(value.quat).norm();
        } else return,
        .scale => if (value == .vec3) {
            at.scale = .fromArray(value.vec3);
        } else return,
    }
    held_pose.moved();
}

/// Bone `index`'s `channel` at rest, of the skeleton on `entity`.
fn boneRest(app: *App, entity: Entity, index: u16, channel: BoneChannel) ?Value {
    const held_pose = app.poses.of(app, entity) orelse return null;
    const skeleton = app.skeletons.get(held_pose.skeleton) orelse return null;
    if (index >= skeleton.bones.len) return null;
    const at_rest = skeleton.bones[index].rest;
    return switch (channel) {
        .position => .{ .vec3 = at_rest.translation.array() },
        .rotation => quatValue(at_rest.rotation),
        .scale => .{ .vec3 = at_rest.scale.array() },
    };
}

fn quatOf(xyzw: [4]f32) math.Quat {
    return .{ .x = xyzw[0], .y = xyzw[1], .z = xyzw[2], .w = xyzw[3] };
}

fn quatValue(turn: math.Quat) Value {
    return .{ .quat = .{ turn.x, turn.y, turn.z, turn.w } };
}

/// What the players' animations are bound to, and what they say before it
/// is put: `app.animation_players`.
pub const Players = struct {
    /// Each animation's tracks, bound for a root: by the root, the library
    /// and the animation's place in it.
    bindings: std.array_hash_map.Auto(BindingKey, Binding) = .empty,
    /// Each layer's mask, as found on what its player poses.
    masks: std.array_hash_map.Auto(Entity, Masked) = .empty,
    /// Signals to say after the pass.
    said: std.ArrayList(Said) = .empty,
    /// This pass's players, each with what it plays over and whether what it
    /// poses changed.
    turns: std.ArrayList(Turn) = .empty,
    /// What a group's animations say before it is put; a layer's; and what
    /// one of them fades out of.
    posed: Pose = .{},
    layer: Pose = .{},
    faded: Pose = .{},
    /// What each group - by its player's entity - put at its last pass:
    /// what it no longer moves goes back to its rest.
    worn: std.array_hash_map.Auto(Entity, Pose) = .empty,

    const Said = struct { entity: Entity, started: bool, name: [name_len]u8 };

    const Turn = struct {
        entity: Entity,
        /// The player whose group it is in: its own entity, or the one it
        /// plays over; none for a layer over nothing that poses.
        base: Entity,
        order: i32,
        moved: bool,
    };

    pub const BindingKey = struct { root: Entity, library: AnimationLibraryHandle, animation: u32 };

    pub const Binding = struct {
        revision: u32 = 0,
        tracks: std.ArrayList(Bound) = .empty,
    };

    pub fn deinit(self: *Players, gpa: Allocator) void {
        for (self.bindings.values()) |*binding| binding.tracks.deinit(gpa);
        self.bindings.deinit(gpa);
        for (self.masks.values()) |*held| held.deinit(gpa);
        self.masks.deinit(gpa);
        self.said.deinit(gpa);
        self.turns.deinit(gpa);
        self.posed.deinit(gpa);
        self.layer.deinit(gpa);
        self.faded.deinit(gpa);
        for (self.worn.values()) |*held| held.deinit(gpa);
        self.worn.deinit(gpa);
    }

    pub fn clear(self: *Players, app: *App) void {
        for (self.bindings.values()) |*binding| binding.tracks.deinit(app.gpa);
        self.bindings.clearRetainingCapacity();
        for (self.masks.values()) |*held| held.deinit(app.gpa);
        self.masks.clearRetainingCapacity();
        for (self.worn.values()) |*held| held.deinit(app.gpa);
        self.worn.clearRetainingCapacity();
    }

    pub fn forgetDead(self: *Players, app: *App) void {
        var at = self.bindings.count();
        while (at > 0) {
            at -= 1;
            if (app.world.isAlive(self.bindings.keys()[at].root)) continue;
            self.bindings.values()[at].tracks.deinit(app.gpa);
            self.bindings.swapRemoveAt(at);
        }
        at = self.masks.count();
        while (at > 0) {
            at -= 1;
            if (app.world.isAlive(self.masks.keys()[at])) continue;
            self.masks.values()[at].deinit(app.gpa);
            self.masks.swapRemoveAt(at);
        }
        at = self.worn.count();
        while (at > 0) {
            at -= 1;
            if (app.world.isAlive(self.worn.keys()[at])) continue;
            self.worn.values()[at].deinit(app.gpa);
            self.worn.swapRemoveAt(at);
        }
    }
};

/// What animations say of each thing they move, by `Bound.key`, before it
/// is put: each with how much of all that is said of it is said yet.
const Pose = struct {
    slots: std.array_hash_map.Auto(u64, Slot) = .empty,

    const Slot = struct { bound: Bound, value: Value, weight: f32 };

    fn deinit(self: *Pose, gpa: Allocator) void {
        self.slots.deinit(gpa);
    }

    fn clear(self: *Pose) void {
        self.slots.clearRetainingCapacity();
    }

    /// `value` said of what `bound` moves, as `weight` of all that is: each
    /// said of it as far as its weight.
    fn add(self: *Pose, gpa: Allocator, key: u64, bound: Bound, value: Value, weight: f32) !void {
        if (!(weight > 0)) return;
        const entry = try self.slots.getOrPut(gpa, key);
        if (!entry.found_existing) {
            entry.value_ptr.* = .{ .bound = bound, .value = value, .weight = weight };
            return;
        }
        const slot = entry.value_ptr;
        slot.weight += weight;
        slot.value = slot.value.lerp(value, weight / slot.weight);
    }

    /// Each said of with less than all the weight, from its rest the rest
    /// of the way: what only some of a blend's animations move. One with no
    /// rest - a property - is as they say.
    fn settle(self: *Pose, app: *App) void {
        for (self.slots.values()) |*slot| {
            if (slot.weight < 1 - 1e-4) if (slot.bound.rest(app)) |rest| {
                slot.value = rest.lerp(slot.value, slot.weight);
            };
            slot.weight = 1;
        }
    }

    /// Each where its track puts it.
    fn put(self: *const Pose, app: *App) void {
        for (self.slots.values()) |slot| slot.bound.put(app, slot.value);
    }
};

/// `into` faded in over `from` as far as `weight`: each both say between
/// the two; each only `into` says from its rest - a property at once; each
/// only `from` says toward its rest - a property held as it was. What
/// `from` holds is spent.
fn fadeOver(app: *App, into: *Pose, from: *Pose, weight: f32) !void {
    for (into.slots.keys(), into.slots.values()) |key, *slot| {
        const was = if (from.slots.fetchSwapRemove(key)) |held| held.value.value else slot.bound.rest(app);
        if (was) |value| slot.value = value.lerp(slot.value, weight);
    }
    for (from.slots.keys(), from.slots.values()) |key, slot| {
        const to = slot.bound.rest(app) orelse slot.value;
        try into.slots.put(app.gpa, key, .{ .bound = slot.bound, .value = slot.value.lerp(to, weight), .weight = 1 });
    }
    from.clear();
}

/// A layer's pose put on `under` as far as `weight` - only what `mask` has,
/// where there is one: over it, or added to it. What `under` says nothing
/// of is taken to be at rest.
fn layerOver(app: *App, under: *Pose, layer: *const Pose, weight: f32, mode: LayerMode, mask: ?*const Masked) !void {
    for (layer.slots.keys(), layer.slots.values()) |key, slot| {
        if (mask) |held| if (!held.has(app, slot.bound)) continue;
        const rest = slot.bound.rest(app);
        const entry = try under.slots.getOrPut(app.gpa, key);
        if (!entry.found_existing) entry.value_ptr.* = .{ .bound = slot.bound, .value = rest orelse slot.value, .weight = 1 };
        const below = entry.value_ptr;
        below.value = switch (mode) {
            .override => below.value.lerp(slot.value, weight),
            .additive => added(below.value, slot.value, rest, weight),
        };
    }
}

/// `base` with `layer` added as far as `weight`: as far as `layer` is from
/// `rest`, or from nought where there is none - a turn on top of `base`'s, a
/// number or a vector more. A flag or a name is put over it.
fn added(base: Value, layer: Value, rest: ?Value, weight: f32) Value {
    switch (layer) {
        .quat => |turn| {
            if (base != .quat) return base;
            const from: math.Quat = if (rest) |held| (if (held == .quat) quatOf(held.quat) else .identity) else .identity;
            const more = math.Quat.slerp(.identity, from.conj().mul(quatOf(turn)).norm(), weight);
            return quatValue(quatOf(base.quat).mul(more).norm());
        },
        .number => |number| {
            if (base != .number) return base;
            const from: f64 = if (rest) |held| (if (held == .number) held.number else 0) else 0;
            return .{ .number = base.number + (number - from) * weight };
        },
        inline .vec2, .vec3, .color => |numbers, tag| {
            if (base != tag) return base;
            var out = @field(base, @tagName(tag));
            const from = if (rest) |held| (if (held == tag) @field(held, @tagName(tag)) else @as(@TypeOf(numbers), @splat(0))) else @as(@TypeOf(numbers), @splat(0));
            for (&out, numbers, from) |*into, more, was| into.* += (more - was) * weight;
            return @unionInit(Value, @tagName(tag), out);
        },
        .flag, .name => return base.lerp(layer, weight),
    }
}

/// A bone a layer's mask has: of the skeleton on `entity`, by its place.
const MaskedBone = struct { entity: Entity, bone: u32 };

/// A layer's mask, as found on what its player poses: the bones it has, and
/// the entities.
const Masked = struct {
    library: AnimationLibraryHandle = .none,
    revision: u32 = 0,
    root: Entity = .none,
    name: [name_len]u8 = @splat(0),
    bones: std.ArrayList(MaskedBone) = .empty,
    entities: std.ArrayList(Entity) = .empty,
    below: bool = true,

    fn deinit(self: *Masked, gpa: Allocator) void {
        self.bones.deinit(gpa);
        self.entities.deinit(gpa);
    }

    /// Whether what `bound` moves is in it: its bone, or a bone it hangs
    /// from, where all below one is; or its entity, or one it is under.
    fn has(self: *const Masked, app: *App, bound: Bound) bool {
        const bone: ?u32 = switch (bound.moves) {
            .bone => |held| held.index,
            .humanoid => |held| if (held.bone) |index| index else null,
            else => null,
        };
        if (bone) |index| if (self.hasBone(app, bound.entity, index)) return true;
        return self.hasEntity(app, bound.entity);
    }

    fn hasBone(self: *const Masked, app: *App, entity: Entity, index: u32) bool {
        const held_pose = app.poses.of(app, entity);
        const skeleton = if (held_pose) |found| app.skeletons.get(found.skeleton) else null;
        var at: u32 = index;
        // No higher than the bones are many, should a broken skeleton go round.
        for (0..mesh_max_bones) |_| {
            for (self.bones.items) |held| if (held.entity.eql(entity) and held.bone == at) return true;
            if (!self.below) return false;
            const known = skeleton orelse return false;
            if (at >= known.bones.len) return false;
            at = known.bones[at].parent orelse return false;
        }
        return false;
    }

    fn hasEntity(self: *const Masked, app: *App, entity: Entity) bool {
        var at = entity;
        // No higher than so many, should a broken tree go round.
        for (0..4096) |_| {
            if (at.isNone()) return false;
            for (self.entities.items) |held| if (held.eql(at)) return true;
            if (!self.below or at.eql(self.root)) return false;
            at = app.parentOf(at);
        }
        return false;
    }
};

const mesh_max_bones = 1 << 16;

/// Move every player on by the frame's time, and pose what each poses - with
/// each layer over it: a pass of `app/frame_steps.zig`.
pub fn update(app: *App) !void {
    const delta = app.time.delta;
    const players = &app.animation_players;
    players.said.clearRetainingCapacity();
    players.turns.clearRetainingCapacity();
    const flowing = delta > 0;

    var it = ecs.Query(.{AnimationPlayer}).over(&app.world) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        error.TooManyComponents => return,
    };
    while (it.next()) |chunk| {
        for (chunk.entities, chunk.slice(AnimationPlayer)) |e, *player| {
            const moved = try advance(app, e, player, delta, flowing);
            try players.turns.append(app.gpa, .{ .entity = e, .base = baseOf(app, e, player), .order = player.order, .moved = moved });
        }
    }
    // Each group together: its player, then its layers in their order.
    std.sort.pdq(Players.Turn, players.turns.items, app, groupOrder);
    var first: usize = 0;
    while (first < players.turns.items.len) {
        const base = players.turns.items[first].base;
        var end = first + 1;
        while (end < players.turns.items.len and players.turns.items[end].base.eql(base)) end += 1;
        const group = players.turns.items[first..end];
        first = end;
        if (base.isNone()) continue;
        const moved = for (group) |turn| {
            if (turn.moved) break true;
        } else false;
        if (!moved or !group[0].entity.eql(base)) continue;
        try poseGroup(app, base, group[1..], true);
    }
    // A fade is done once it is posed all the way; what each was posed with
    // is kept.
    for (players.turns.items) |turn| {
        const player = app.world.get(turn.entity, AnimationPlayer) orelse continue;
        if (player.fade_length > 0 and player.fade >= player.fade_length) player.fade_length = 0;
        player.posed_look = lookOf(player);
    }
    for (players.said.items) |said| {
        const name = fixed_text.get(&said.name);
        if (said.started) {
            try app.emit(said.entity, AnimationPlayer, .animation_started, .{ .name = name });
        } else try app.emit(said.entity, AnimationPlayer, .animation_finished, .{ .name = name });
    }
}

/// What `player` is posed with but where it is in what it plays, as one
/// number: never nought.
fn lookOf(player: *const AnimationPlayer) u64 {
    var hash: std.hash.Wyhash = .init(0);
    hash.update(std.mem.asBytes(&player.blend_x));
    hash.update(std.mem.asBytes(&player.blend_y));
    hash.update(std.mem.asBytes(&player.weight));
    hash.update(&.{@intFromEnum(player.mode)});
    hash.update(&player.mask);
    hash.update(std.mem.asBytes(&@as(u64, @bitCast(player.over))));
    hash.update(std.mem.asBytes(&player.order));
    return hash.final() | 1;
}

/// The player whose group `player` - on `e` - is in: its own, or the one it
/// plays over; none for a layer over what is no player, or is a layer.
fn baseOf(app: *App, e: Entity, player: *const AnimationPlayer) Entity {
    if (player.over.isNone() or player.over.eql(e)) return e;
    const under = app.world.get(player.over, AnimationPlayer) orelse return .none;
    if (!(under.over.isNone() or under.over.eql(player.over))) return .none;
    return player.over;
}

/// Each group's players together, its own player first, then its layers -
/// the lowest `order` first.
fn groupOrder(app: *App, a: Players.Turn, b: Players.Turn) bool {
    _ = app;
    const base_a: u64 = @bitCast(a.base);
    const base_b: u64 = @bitCast(b.base);
    if (base_a != base_b) return base_a < base_b;
    const own_a = a.entity.eql(a.base);
    const own_b = b.entity.eql(b.base);
    if (own_a != own_b) return own_a;
    if (a.order != b.order) return a.order < b.order;
    return @as(u64, @bitCast(a.entity)) < @as(u64, @bitCast(b.entity));
}

/// Move a player on by the frame's time: what it was asked, its autoplay,
/// where it is and how far its fade has gone. Whether what it poses
/// changed.
fn advance(app: *App, e: Entity, player: *AnimationPlayer, delta: f32, flowing: bool) !bool {
    const players = &app.animation_players;
    // Posed with another blend, weight or mask than at its last pass.
    var moved = player.posed_look != 0 and player.posed_look != lookOf(player);
    switch (player.request) {
        .none => {},
        .stop => {
            player.request = .none;
            player.playing = false;
            player.position = 0;
            player.next = @splat(0);
            player.fade_length = 0;
            // A layer stopped shows no more.
            moved = !player.over.isNone();
        },
        // Nothing starts in a frame with no time.
        .play => if (flowing) {
            player.request = .none;
            const blend = if (player.blend >= 0) player.blend else player.default_blend;
            try start(app, e, player, fixed_text.get(&player.wanted), player.from, blend);
            moved = true;
        },
        .seek => {
            player.request = .none;
            player.position = player.from;
            moved = true;
        },
    }
    if (!player.started and flowing) {
        player.started = true;
        const name = fixed_text.get(&player.autoplay);
        if (name.len > 0 and !player.playing) {
            try start(app, e, player, name, 0, 0);
            moved = true;
        }
    }
    if (!player.playing or player.paused or !app.timeMovesFor(e)) return moved;

    const library = app.animation_libraries.get(player.library) orelse return moved;
    const playing = Playable.of(library, player.currentName()) orelse {
        player.playing = false;
        return moved;
    };
    const blend: [2]f32 = .{ player.blend_x, player.blend_y };
    const direction: f32 = if (player.backwards) -1 else 1;
    player.position += delta * player.speed * direction * playing.rate(library, blend);
    const length = playing.length();
    var ended = false;
    switch (playing.loop()) {
        // Ended at the end it goes toward, or past either.
        .none => if (player.position >= length or player.position < 0 or (player.backwards and player.position <= 0)) {
            player.position = std.math.clamp(player.position, 0, length);
            ended = true;
        },
        .repeat => player.position = if (length > 0) @mod(player.position, length) else 0,
        .ping_pong => player.position = if (length > 0) @mod(player.position, length * 2) else 0,
    }
    // What it fades out of goes on as it was, until the fade is done.
    if (player.fade_length > 0) {
        player.fade += @abs(delta * player.speed);
        if (Playable.of(library, fixed_text.get(&player.fading))) |before| {
            player.fading_position += delta * player.speed * direction * before.rate(library, blend);
            const before_length = before.length();
            player.fading_position = switch (before.loop()) {
                .none => std.math.clamp(player.fading_position, 0, before_length),
                .repeat => if (before_length > 0) @mod(player.fading_position, before_length) else 0,
                .ping_pong => if (before_length > 0) @mod(player.fading_position, before_length * 2) else 0,
            };
        }
    }
    if (!ended) return true;
    player.playing = false;
    try players.said.append(app.gpa, .{ .entity = e, .started = false, .name = player.current });
    const next = fixed_text.get(&player.next);
    if (next.len > 0) {
        // Posed at its end, before what follows starts.
        const base = baseOf(app, e, player);
        if (base.eql(e)) {
            try poseGroup(app, e, &.{}, false);
        }
        var name: [name_len]u8 = player.next;
        player.next = @splat(0);
        try start(app, e, player, fixed_text.get(&name), 0, player.default_blend);
    }
    return true;
}

fn start(app: *App, e: Entity, player: *AnimationPlayer, name: []const u8, from: f32, blend: f32) !void {
    const library = app.animation_libraries.get(player.library) orelse {
        player.playing = false;
        return;
    };
    const playing = Playable.of(library, name) orelse {
        log.warn("{f} has no animation called {s} to play", .{ e, name });
        player.playing = false;
        return;
    };
    // A change from another fades out of it, from where it was - a layer's
    // only from one it showed, and in over what is under it from none.
    const before = player.currentName();
    const layer = !player.over.isNone();
    player.fade_length = 0;
    player.fading = @splat(0);
    if (blend > 0) {
        const shown = !layer or player.shown;
        if (shown and before.len > 0 and !std.mem.eql(u8, before, name) and Playable.of(library, before) != null) {
            player.fading = player.current;
            player.fading_position = player.position;
            player.fade = 0;
            player.fade_length = blend;
        } else if (layer and !player.shown) {
            player.fade = 0;
            player.fade_length = blend;
        }
    }
    fixed_text.set(&player.current, name);
    player.position = if (from == AnimationPlayer.from_the_end) playing.length() else from;
    player.playing = true;
    try app.animation_players.said.append(app.gpa, .{ .entity = e, .started = true, .name = player.current });
}

/// The player on `base` and each of `layers` over it posed: what it plays,
/// then each layer that plays put on that, the lowest first. Posing the
/// `whole` group, what it put at its last pass and puts no more - what a
/// layer stopped, or masked away, or an animation cut from moved - goes
/// back to its rest; a property is held as it was.
fn poseGroup(app: *App, base: Entity, layers: []const Players.Turn, whole: bool) !void {
    const players = &app.animation_players;
    const player = app.world.get(base, AnimationPlayer) orelse return;
    players.posed.clear();
    _ = try sampleInto(app, &players.posed, base, player);
    for (layers) |turn| {
        const layer = app.world.get(turn.entity, AnimationPlayer) orelse continue;
        layer.shown = false;
        if (!layer.playing) continue;
        var weight = std.math.clamp(layer.weight, 0, 1);
        // One coming in over what is under it, from none.
        if (layer.fade_length > 0 and fixed_text.get(&layer.fading).len == 0) weight *= std.math.clamp(layer.fade / layer.fade_length, 0, 1);
        players.layer.clear();
        if (!try sampleInto(app, &players.layer, base, layer)) continue;
        layer.shown = true;
        if (!(weight > 0)) continue;
        const mask = try maskOf(app, turn.entity, layer, base);
        try layerOver(app, &players.posed, &players.layer, weight, layer.mode, mask);
    }
    players.posed.put(app);
    if (!whole) return;
    const entry = try players.worn.getOrPut(app.gpa, base);
    if (!entry.found_existing) entry.value_ptr.* = .{};
    const worn = entry.value_ptr;
    for (worn.slots.keys(), worn.slots.values()) |key, slot| {
        if (players.posed.slots.contains(key) or !app.world.isAlive(slot.bound.entity)) continue;
        if (slot.bound.rest(app)) |rest| slot.bound.put(app, rest);
    }
    worn.clear();
    try worn.slots.ensureTotalCapacity(app.gpa, players.posed.slots.count());
    for (players.posed.slots.keys(), players.posed.slots.values()) |key, slot| worn.slots.putAssumeCapacity(key, slot);
}

/// What `player` plays where it is, into `out`, its tracks bound from
/// `root`: a blend space's animations each as far as its blend says, faded
/// in over what it played before while a change fades. False where it
/// plays nothing its library has.
fn sampleInto(app: *App, out: *Pose, root: Entity, player: *const AnimationPlayer) !bool {
    const library = app.animation_libraries.get(player.library) orelse return false;
    const now = Playable.of(library, player.currentName()) orelse return false;
    const blend: [2]f32 = .{ player.blend_x, player.blend_y };
    try playedInto(app, out, root, player.library, library, now, player.position, blend);
    if (player.fade_length <= 0) return true;
    const before = Playable.of(library, fixed_text.get(&player.fading)) orelse return true;
    const from = &app.animation_players.faded;
    from.clear();
    try playedInto(app, from, root, player.library, library, before, player.fading_position, blend);
    try fadeOver(app, out, from, std.math.clamp(player.fade / player.fade_length, 0, 1));
    return true;
}

/// What `playable` says `position` into it - in its player's time - into
/// `out`, its tracks bound from `root`.
fn playedInto(app: *App, out: *Pose, root: Entity, handle: AnimationLibraryHandle, library: *const Library, playable: Playable, position: f32, blend: [2]f32) !void {
    switch (playable) {
        .animation => |played| try animationInto(app, out, root, handle, library, played, timeIn(played.length, played.loop, position), 1),
        .space => |space| {
            // Each as far through as the others: their steps fall together.
            var weights: [max_points]f32 = undefined;
            const count = @min(space.points.items.len, max_points);
            space.weightsAt(blend, weights[0..count]);
            const through = timeIn(1, space.loop, position);
            for (space.points.items[0..count], weights[0..count]) |point, weight| {
                if (!(weight > 0)) continue;
                const played = library.find(point.animation) orelse continue;
                try animationInto(app, out, root, handle, library, played, through * played.length, weight);
            }
            out.settle(app);
        },
    }
}

/// What `played` says `time` seconds in, as `weight` of what is said, into
/// `out`.
fn animationInto(app: *App, out: *Pose, root: Entity, handle: AnimationLibraryHandle, library: *const Library, played: *const Animation, time: f32, weight: f32) !void {
    const binding = try bindingOf(app, root, handle, library, played);
    for (binding.tracks.items) |bound| try out.add(app.gpa, bound.key(played), bound, bound.sample(played, time) orelse continue, weight);
}

/// Where in something that lasts `length` `position` is: back and forth for
/// one that goes back and forth.
fn timeIn(length: f32, loop: Loop, position: f32) f32 {
    if (loop == .ping_pong and position > length) return length * 2 - position;
    return position;
}

/// `played`'s tracks bound from `root`, again after a change to its library
/// or when an entity bound is gone.
fn bindingOf(app: *App, root: Entity, handle: AnimationLibraryHandle, library: *const Library, played: *const Animation) !*Players.Binding {
    const place: u32 = @intCast((@intFromPtr(played) - @intFromPtr(library.animations.items.ptr)) / @sizeOf(Animation));
    const entry = try app.animation_players.bindings.getOrPut(app.gpa, .{ .root = root, .library = handle, .animation = place });
    if (!entry.found_existing) entry.value_ptr.* = .{};
    const binding = entry.value_ptr;
    var fresh = !entry.found_existing or binding.revision != library.revision;
    if (!fresh) for (binding.tracks.items) |bound| {
        if (!app.world.isAlive(bound.entity)) fresh = true;
    };
    if (!fresh) return binding;
    binding.revision = library.revision;
    binding.tracks.clearRetainingCapacity();
    try bindTracks(app, root, played, &binding.tracks);
    return binding;
}

/// The mask a layer - on `e` - moves only what is in, found on what its
/// player poses from `root`: again after a change to its library, to its
/// mask's name or to its root. Null for a layer that names none; one its
/// library has not moves nothing, and is said.
fn maskOf(app: *App, e: Entity, layer: *const AnimationPlayer, root: Entity) !?*const Masked {
    const name = layer.maskName();
    if (name.len == 0) return null;
    const library = app.animation_libraries.get(layer.library) orelse return null;
    const entry = try app.animation_players.masks.getOrPut(app.gpa, e);
    if (!entry.found_existing) entry.value_ptr.* = .{};
    const held = entry.value_ptr;
    var fresh = !entry.found_existing or !held.library.eql(layer.library) or held.revision != library.revision or
        !held.root.eql(root) or !std.mem.eql(u8, &held.name, &layer.mask);
    if (!fresh) for (held.entities.items) |found| {
        if (!app.world.isAlive(found)) fresh = true;
    };
    if (!fresh) for (held.bones.items) |found| {
        if (!app.world.isAlive(found.entity)) fresh = true;
    };
    if (!fresh) return held;
    held.library = layer.library;
    held.revision = library.revision;
    held.root = root;
    held.name = layer.mask;
    held.bones.clearRetainingCapacity();
    held.entities.clearRetainingCapacity();
    const mask = library.findMask(name) orelse {
        log.warn("{f}: its library has no mask called {s}: the layer moves nothing", .{ e, name });
        held.below = false;
        return held;
    };
    held.below = mask.below;
    for (mask.humanoid.items) |bone_name| {
        const bone = vrm.humanBoneNamed(bone_name) orelse continue;
        const at = avatars.humanBone(app, root, bone) orelse continue;
        if (at.bone) |index| {
            try held.bones.append(app.gpa, .{ .entity = at.entity, .bone = index });
        } else try held.entities.append(app.gpa, at.entity);
    }
    for (mask.bones.items) |bone| {
        const entity = targetOf(app, root, bone.target) orelse continue;
        const index = app.findBone(entity, bone.bone);
        if (index < 0) continue;
        try held.bones.append(app.gpa, .{ .entity = entity, .bone = @intCast(index) });
    }
    for (mask.targets.items) |target| try held.entities.append(app.gpa, targetOf(app, root, target) orelse continue);
    return held;
}

fn bindTracks(app: *App, root: Entity, animation: *const Animation, into: *std.ArrayList(Bound)) !void {
    for (animation.tracks.items, 0..) |*track, at_track| {
        const target = targetOf(app, root, track.target) orelse continue;
        if (track.morph.len > 0) {
            // A morph of the target's mesh, by its name.
            const index = app.findMorph(target, track.morph);
            if (index < 0) continue;
            try into.append(app.gpa, .{ .track = at_track, .entity = target, .moves = .{ .morph = @intCast(index) } });
            continue;
        }
        if (track.humanoid.len > 0) {
            // A person's bone, by VRM's name, of the avatar whose root the
            // target is: fitted as its rig says.
            const bone = vrm.humanBoneNamed(track.humanoid) orelse continue;
            const channel = std.meta.stringToEnum(humanoid.Channel, track.property) orelse continue;
            const rig = avatars.rigOf(app, target) orelse continue;
            const fit = humanoid.fitOf(rig, bone, channel) orelse continue;
            const at = avatars.humanBone(app, target, bone) orelse continue;
            const index: ?u16 = if (at.bone) |held| std.math.cast(u16, held) orelse continue else null;
            try into.append(app.gpa, .{ .track = at_track, .entity = at.entity, .moves = .{ .humanoid = .{ .bone = index, .fit = fit } } });
            continue;
        }
        if (track.expression.len > 0) {
            // An expression of the avatar whose root the target is, by its
            // name: its place in the avatar's set.
            const weights = app.world.get(target, expressions.Expressions3D) orelse continue;
            const set = app.expression_sets.get(weights.avatarPath()) orelse continue;
            const index = set.find(track.expression) orelse continue;
            if (weights.weightOf(set, index) == null) continue;
            try into.append(app.gpa, .{ .track = at_track, .entity = target, .moves = .{ .expression = @intCast(index) } });
            continue;
        }
        if (track.bone.len > 0) {
            // A bone of the target's skeleton, by its name.
            const channel = std.meta.stringToEnum(BoneChannel, track.property) orelse continue;
            const held_pose = app.poses.of(app, target) orelse continue;
            const skeleton = app.skeletons.get(held_pose.skeleton) orelse continue;
            const index = skeleton.find(track.bone) orelse continue;
            try into.append(app.gpa, .{ .track = at_track, .entity = target, .moves = .{ .bone = .{ .index = index, .channel = channel } } });
            continue;
        }
        const compiled = Property.compile(app, track.property) catch continue;
        try into.append(app.gpa, .{ .track = at_track, .entity = target, .moves = .{ .property = compiled } });
    }
}

/// The entity a track's `target` names from `root`.
pub fn targetOf(app: *App, root: Entity, target: []const u8) ?Entity {
    if (target.len == 0 or std.mem.eql(u8, target, ".")) return root;
    return app.findPath(root, target);
}

/// The `target` a track of `root`'s player names `entity` by: empty for
/// `root` itself, and otherwise the names down from it, `Panel/Title`. Null
/// for an entity not under `root`, or under one with no name.
pub fn targetPath(app: *App, root: Entity, entity: Entity, buffer: []u8) ?[]const u8 {
    if (entity.eql(root)) return "";
    var names: [32][]const u8 = undefined;
    var count: usize = 0;
    var at = entity;
    while (!at.eql(root)) : (at = app.parentOf(at)) {
        if (at.isNone() or count == names.len) return null;
        names[count] = app.nameOf(at) orelse return null;
        count += 1;
    }
    var w: std.Io.Writer = .fixed(buffer);
    var i = count;
    while (i > 0) {
        i -= 1;
        w.writeAll(names[i]) catch return null;
        if (i > 0) w.writeByte('/') catch return null;
    }
    return w.buffered();
}

/// Pose `root` and what is under it as `animation` says they are `time`
/// seconds in, with no player: what an editor shows as it scrubs through
/// one. What a track cannot move is passed over.
pub fn pose(app: *App, root: Entity, animation: *const Animation, time: f32) !void {
    var bound: std.ArrayList(Bound) = .empty;
    defer bound.deinit(app.gpa);
    try bindTracks(app, root, animation, &bound);
    for (bound.items) |held| held.put(app, held.sample(animation, time) orelse continue);
}

test "a track goes between its keys by each key's curve, or jumps to them" {
    var track: Track = .{ .target = &.{}, .property = &.{} };
    defer track.keys.deinit(testing.allocator);
    try track.keys.appendSlice(testing.allocator, &.{
        .{ .time = 0, .value = .{ .number = 0 } },
        .{ .time = 1, .value = .{ .number = 10 } },
        .{ .time = 2, .value = .{ .number = 20 }, .ease = .quad_in },
    });
    try testing.expectEqual(@as(f64, 0), track.sample(-1).?.number);
    try testing.expectEqual(@as(f64, 5), track.sample(0.5).?.number);
    try testing.expectEqual(@as(f64, 12.5), track.sample(1.5).?.number);
    try testing.expectEqual(@as(f64, 20), track.sample(9).?.number);
    track.update = .discrete;
    try testing.expectEqual(@as(f64, 10), track.sample(1.9).?.number);
}

test "a library is read back as it was written" {
    const text =
        \\{ "fluxion_animation": 1, "animations": [
        \\  { "name": "open", "length": 0.5, "loop": "ping_pong", "tracks": [
        \\    { "target": "Panel", "property": "Appearance.modulate", "update": "discrete",
        \\      "keys": [ { "time": 0.5, "value": "#ff000080" }, { "time": 0, "value": [0, 1, 0, 1], "ease": "back_out" } ] },
        \\    { "target": "", "property": "Transform2D.x,y", "keys": [ { "time": 0, "value": [1, 2] }, { "time": 0.2, "value": true }, { "time": 0.3 } ] } ] } ] }
    ;
    var library: Library = .{ .source = @constCast("test.anim"), .on_disc = false };
    defer library.deinitContent(testing.allocator);
    try read(testing.allocator, &library, text);
    const open = library.find("open").?;
    try testing.expectEqual(Loop.ping_pong, open.loop);
    // Put in the order of their times.
    try testing.expectEqual(@as(f32, 0), open.tracks.items[0].keys.items[0].time);
    try testing.expectEqual(math.ease.Kind.back_out, open.tracks.items[0].keys.items[0].ease);
    try testing.expectApproxEqAbs(@as(f32, 0.5), open.tracks.items[0].keys.items[1].value.color[3], 0.01);
    // A key with no value is left out.
    try testing.expectEqual(@as(usize, 2), open.tracks.items[1].keys.items.len);

    const written = try json.stringify(testing.allocator, Document{ .library = &library }, write_options);
    defer testing.allocator.free(written);
    var back: Library = .{ .source = @constCast("back.anim"), .on_disc = false };
    defer back.deinitContent(testing.allocator);
    try read(testing.allocator, &back, written);
    const again = back.find("open").?;
    try testing.expectEqual(Update.discrete, again.tracks.items[0].update);
    try testing.expectEqual(@as(f32, 0.5), again.length);
    try testing.expectEqual(@as(f32, 2), again.tracks.items[1].keys.items[0].value.vec2[1]);
    try testing.expectError(error.NotAnimations, read(testing.allocator, &back, "{ \"fluxion_scene\": 3 }"));
}

test "a person's and an expression's tracks are read back as they were written" {
    const text =
        \\{ "fluxion_animation": 1, "animations": [ { "name": "wave", "length": 1, "tracks": [
        \\  { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] },
        \\  { "target": "Avatar", "expression": "blinkLeft", "property": "weight", "keys": [ { "time": 0, "value": 1 } ] } ] } ] }
    ;
    var library: Library = .{ .source = @constCast("wave.anim"), .on_disc = false };
    defer library.deinitContent(testing.allocator);
    try read(testing.allocator, &library, text);
    const written = try textOfLibrary(testing.allocator, &library);
    defer testing.allocator.free(written);
    var back: Library = .{ .source = @constCast("back.anim"), .on_disc = false };
    defer back.deinitContent(testing.allocator);
    try read(testing.allocator, &back, written);
    const wave = @constCast(back.find("wave").?);
    try testing.expect(wave.humanoidTrackOf("", "leftUpperArm", "rotation") != null);
    try testing.expect(wave.expressionTrackOf("Avatar", "blinkLeft") != null);
    // Neither is a track of the target's own property.
    try testing.expect(wave.trackOf("", "rotation") == null);
    try testing.expect(wave.trackOf("Avatar", "weight") == null);
    const copy = try wave.copy(testing.allocator);
    var held = copy;
    defer held.deinit(testing.allocator);
    try testing.expectEqualStrings("blinkLeft", held.tracks.items[1].expression);
}

test "a sampled track is thinned to the keys its way turns at, and one that never moves to one, stepped or not" {
    const gpa = testing.allocator;
    var track: Track = .{ .target = try gpa.dupe(u8, "A"), .property = try gpa.dupe(u8, "position") };
    defer track.deinit(gpa);
    // Straight up to one, straight down to nought: a key every tenth of a second.
    for (0..21) |i| {
        const time = @as(f32, @floatFromInt(i)) * 0.1;
        const y = if (time <= 1) time else 2 - time;
        try track.keys.append(gpa, .{ .time = time, .value = .{ .vec3 = .{ 0, y, 0 } } });
    }
    const before = track.sample(0.55).?.vec3[1];
    track.thin(0.001);
    try testing.expectEqual(@as(usize, 3), track.keys.items.len);
    try testing.expectApproxEqAbs(@as(f32, 1), track.keys.items[1].time, 0.001);
    try testing.expectApproxEqAbs(before, track.sample(0.55).?.vec3[1], 0.002);

    for (track.keys.items) |*key| key.value = .{ .vec3 = .{ 2, 2, 2 } };
    track.thin(0.001);
    try testing.expectEqual(@as(usize, 1), track.keys.items.len);

    // One that steps from key to key, and never moves, is one key too: a file's channel that holds still.
    try track.keys.append(gpa, .{ .time = 2, .value = .{ .vec3 = .{ 2, 2, 2 } } });
    track.update = .discrete;
    track.thin(0.001);
    try testing.expectEqual(@as(usize, 1), track.keys.items.len);
    // Stepping somewhere, it keeps its keys.
    try track.keys.append(gpa, .{ .time = 2, .value = .{ .vec3 = .{ 3, 2, 2 } } });
    track.thin(0.001);
    try testing.expectEqual(@as(usize, 2), track.keys.items.len);

    // A rotation written the other way round is the same rotation.
    const same: Value = .{ .quat = .{ 0, 0, 0, 1 } };
    try testing.expectEqual(@as(f32, 0), same.apart(.{ .quat = .{ 0, 0, 0, -1 } }));
    try testing.expect(std.math.isInf(same.apart(.{ .number = 1 })));
}
