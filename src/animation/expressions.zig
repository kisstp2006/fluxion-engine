// SPDX-License-Identifier: MIT OR Apache-2.0

//! Expressions: the faces an avatar makes - happy, a blink, a mouth open on
//! "aa" - each a weight from nought to one, by the names VRM gives them, so
//! that a game asks any avatar for `blink` alike. An avatar may make faces
//! of its own besides, each by its name.
//!
//! ```zig
//! _ = app.setExpression(avatar, "happy", 1);
//! _ = app.setExpression(avatar, "blink", 0.5);
//! ```
//!
//! A VRM's expressions come with it. The root of its scene has an
//! `Expressions3D` that names the model, and the app keeps what each of
//! the model's expressions moves - its `Set`, the morphs by the paths of
//! the entities that draw them - under the model's path. Each frame, after
//! the game's systems, `update` draws every `Expressions3D`'s weights into
//! the `MorphWeights3D`s of the entities its expressions move. The morphs
//! an expression moves are its own then - a weight a game or an animation
//! gives one of them itself is drawn over - and those none moves are left
//! as they are.
//!
//! How the weights add up is VRM's. A binary expression is made all the way
//! at a weight over a half, and not at all below. One that overrides the
//! blinks, the looks or the mouth takes them down while it is made: all the
//! way, while it is made at all, for `block`; by its weight for `blend`.
//! Each morph is drawn the sum of what each expression made moves it, as
//! far as each says - no further than all the way.
//!
//! Each preset's weight is a field of its own, which an animation keys as
//! any number: `"Expressions3D.happy"`. The avatar's own are in `custom`,
//! in the order the avatar gives them.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");

const App = @import("../App.zig");
const attr = @import("../reflect/attr.zig");
const fixed_text = @import("../reflect/fixed_text.zig");
const vrm = @import("../assets/vrm.zig");
const MorphWeights3D = @import("../render/morph.zig").MorphWeights3D;

/// How many of its own expressions an avatar's `Expressions3D` has room
/// for: one past them is not made.
pub const max_custom = 64;

/// Every expression a `Set` may have: the presets and the avatar's own.
pub const max_expressions = std.enums.values(vrm.Preset).len + max_custom;

/// How long the path of the model an `Expressions3D` names may be.
pub const path_len = 256;

const weight_range = attr.Range{ .min = 0, .max = 1 };

/// How far an avatar makes each of its expressions: see the module.
pub const Expressions3D = extern struct {
    /// The model whose expressions these are, by its path.
    avatar: [path_len]u8 = @splat(0),
    happy: f32 = 0,
    angry: f32 = 0,
    sad: f32 = 0,
    relaxed: f32 = 0,
    surprised: f32 = 0,
    aa: f32 = 0,
    ih: f32 = 0,
    ou: f32 = 0,
    ee: f32 = 0,
    oh: f32 = 0,
    blink: f32 = 0,
    blink_left: f32 = 0,
    blink_right: f32 = 0,
    look_up: f32 = 0,
    look_down: f32 = 0,
    look_left: f32 = 0,
    look_right: f32 = 0,
    neutral: f32 = 0,
    /// The avatar's own expressions' weights, in the order it gives them.
    custom: [max_custom]f32 = @splat(0),

    pub const reflect_name = "Expressions3D";
    pub const reflect_fields = .{
        .avatar = .{attr.Doc{ .text = "The model whose expressions these are, by its path: a VRM's own" }},
        .happy = .{ weight_range, attr.Doc{ .text = "How happy it looks, from 0 to 1" } },
        .angry = .{ weight_range, attr.Doc{ .text = "How angry it looks, from 0 to 1" } },
        .sad = .{ weight_range, attr.Doc{ .text = "How sad it looks, from 0 to 1" } },
        .relaxed = .{ weight_range, attr.Doc{ .text = "How relaxed it looks, from 0 to 1" } },
        .surprised = .{ weight_range, attr.Doc{ .text = "How surprised it looks, from 0 to 1" } },
        .aa = .{ weight_range, attr.Doc{ .text = "How far its mouth is open on \"aa\", from 0 to 1" } },
        .ih = .{ weight_range, attr.Doc{ .text = "How far its mouth is open on \"ih\", from 0 to 1" } },
        .ou = .{ weight_range, attr.Doc{ .text = "How far its mouth is open on \"ou\", from 0 to 1" } },
        .ee = .{ weight_range, attr.Doc{ .text = "How far its mouth is open on \"ee\", from 0 to 1" } },
        .oh = .{ weight_range, attr.Doc{ .text = "How far its mouth is open on \"oh\", from 0 to 1" } },
        .blink = .{ weight_range, attr.Doc{ .text = "How far both its eyes are shut, from 0 to 1" } },
        .blink_left = .{ weight_range, attr.Doc{ .text = "How far its left eye is shut, from 0 to 1" } },
        .blink_right = .{ weight_range, attr.Doc{ .text = "How far its right eye is shut, from 0 to 1" } },
        .look_up = .{ weight_range, attr.Doc{ .text = "How far it looks up, for an avatar whose eyes are drawn so, from 0 to 1" } },
        .look_down = .{ weight_range, attr.Doc{ .text = "How far it looks down, for an avatar whose eyes are drawn so, from 0 to 1" } },
        .look_left = .{ weight_range, attr.Doc{ .text = "How far it looks left, for an avatar whose eyes are drawn so, from 0 to 1" } },
        .look_right = .{ weight_range, attr.Doc{ .text = "How far it looks right, for an avatar whose eyes are drawn so, from 0 to 1" } },
        .neutral = .{ weight_range, attr.Doc{ .text = "How far it looks as it does at rest, from 0 to 1" } },
        .custom = .{attr.Doc{ .text = "The weight of each of the avatar's own expressions, in its order, from 0 to 1" }},
    };

    /// One for the model at `source`, every weight nought.
    pub fn of(source: []const u8) Expressions3D {
        var out: Expressions3D = .{};
        fixed_text.set(&out.avatar, source);
        return out;
    }

    /// The model whose expressions these are, by its path.
    pub fn avatarPath(self: *const Expressions3D) []const u8 {
        return fixed_text.get(&self.avatar);
    }

    /// Where the weight of `set`'s expression `at` is kept: its preset's
    /// field, or its place among `custom`; null for one past them.
    pub fn weightOf(self: *Expressions3D, set: *const Set, at: usize) ?*f32 {
        if (set.expressions[at].preset) |preset| return switch (preset) {
            inline else => |tag| &@field(self, @tagName(tag)),
        };
        const own = at - set.presets;
        return if (own < max_custom) &self.custom[own] else null;
    }

    /// The weight of `set`'s expression `at`: nought for one past them.
    pub fn weightAt(self: *const Expressions3D, set: *const Set, at: usize) f32 {
        const held = @constCast(self).weightOf(set, at) orelse return 0;
        return held.*;
    }
};

comptime {
    // Each preset's weight is the field of its name.
    for (std.enums.values(vrm.Preset)) |preset| std.debug.assert(@hasField(Expressions3D, @tagName(preset)));
}

/// A morph an expression moves: target `index` of the mesh of the entity
/// at `path` from the avatar's root - "" for the root - as far as `weight`
/// when the expression is made all the way.
pub const MorphTarget = struct {
    path: []const u8,
    index: u16,
    weight: f32,
};

/// One of a model's expressions, as its scene's entities have it.
pub const Expression = struct {
    /// The preset's name as VRM 1.0 spells it - `blinkLeft` - or its own.
    name: []const u8,
    preset: ?vrm.Preset = null,
    binary: bool = false,
    override_blink: vrm.Override = .none,
    override_look_at: vrm.Override = .none,
    override_mouth: vrm.Override = .none,
    morphs: []const MorphTarget = &.{},
    /// What it does to its materials, by their places among the model's.
    colors: []const vrm.ColorBind = &.{},
    textures: []const vrm.TextureBind = &.{},
};

/// A model's expressions: its presets first, in `vrm.Preset`'s order, then
/// its own - no more than `max_custom` of them. All in its arena.
pub const Set = struct {
    arena: std.heap.ArenaAllocator,
    expressions: []const Expression = &.{},
    /// How many of `expressions` are presets: the first.
    presets: usize = 0,
    /// Each expression's name, in `expressions`' order.
    names: []const []const u8 = &.{},

    pub fn init(gpa: Allocator) Set {
        return .{ .arena = .init(gpa) };
    }

    pub fn deinit(self: *Set) void {
        self.arena.deinit();
    }

    /// Where the expression called `name` is: a preset by VRM 1.0's
    /// spelling - `blinkLeft` - or by its field's - `blink_left`.
    pub fn find(self: *const Set, name: []const u8) ?usize {
        for (self.expressions, 0..) |held, at| {
            if (std.mem.eql(u8, held.name, name)) return at;
            const preset = held.preset orelse continue;
            if (std.mem.eql(u8, @tagName(preset), name)) return at;
        }
        return null;
    }

    /// The field of an `Expressions3D` expression `at` is kept in, as a
    /// path an animation or an editor names it by - `happy`, `custom[2]` -
    /// put in `buffer`; null for one past them.
    pub fn fieldPath(self: *const Set, at: usize, buffer: []u8) ?[]const u8 {
        if (self.expressions[at].preset) |preset| return @tagName(preset);
        const own = at - self.presets;
        if (own >= max_custom) return null;
        return std.fmt.bufPrint(buffer, "custom[{d}]", .{own}) catch null;
    }
};

/// Each model's expressions, by the model's path: the app's.
pub const Sets = struct {
    map: std.StringHashMapUnmanaged(Set) = .empty,

    pub fn deinit(self: *Sets, gpa: Allocator) void {
        var it = self.map.iterator();
        while (it.next()) |entry| {
            gpa.free(entry.key_ptr.*);
            entry.value_ptr.deinit();
        }
        self.map.deinit(gpa);
        self.* = .{};
    }

    /// Keep `set` as the model at `source`'s: the table's from here, unless
    /// this fails. One kept before for it is let go of.
    pub fn put(self: *Sets, gpa: Allocator, source: []const u8, set: Set) Allocator.Error!void {
        const entry = try self.map.getOrPut(gpa, source);
        if (entry.found_existing) {
            entry.value_ptr.deinit();
        } else {
            entry.key_ptr.* = gpa.dupe(u8, source) catch |err| {
                self.map.removeByPtr(entry.key_ptr);
                return err;
            };
        }
        entry.value_ptr.* = set;
    }

    /// The expressions of the model at `source`.
    pub fn get(self: *const Sets, source: []const u8) ?*const Set {
        return self.map.getPtr(source);
    }

    /// Let go of the model at `source`'s, if they are kept.
    pub fn remove(self: *Sets, gpa: Allocator, source: []const u8) void {
        const entry = self.map.fetchRemove(source) orelse return;
        gpa.free(entry.key);
        var set = entry.value;
        set.deinit();
    }
};

/// How far each of `set`'s first `made.len` expressions is made as
/// `weights` asks, VRM's way - its overrides taken in - into `made`.
pub fn madeOf(set: *const Set, weights: *const Expressions3D, made: []f32) void {
    const expressions = set.expressions[0..made.len];
    var blink: f32 = 1;
    var look: f32 = 1;
    var mouth: f32 = 1;
    for (expressions, made, 0..) |expression, *out, at| {
        const given = std.math.clamp(weights.weightAt(set, at), 0, 1);
        out.* = if (!expression.binary) given else if (given > 0.5) 1 else 0;
        blink -= overridden(expression.override_blink, out.*);
        look -= overridden(expression.override_look_at, out.*);
        mouth -= overridden(expression.override_mouth, out.*);
    }
    blink = @max(blink, 0);
    look = @max(look, 0);
    mouth = @max(mouth, 0);
    for (expressions, made) |expression, *out| {
        const preset = expression.preset orelse continue;
        if (has(&vrm.Preset.blinks, preset)) out.* *= blink;
        if (has(&vrm.Preset.looks, preset)) out.* *= look;
        if (has(&vrm.Preset.mouths, preset)) out.* *= mouth;
        // A binary one taken down at all is not made.
        if (expression.binary and out.* < 1) out.* = 0;
    }
}

/// How far an expression made `made` takes down what it overrides.
fn overridden(how: vrm.Override, made: f32) f32 {
    return switch (how) {
        .none => 0,
        .block => if (made > 0) 1 else 0,
        .blend => made,
    };
}

fn has(presets: []const vrm.Preset, preset: vrm.Preset) bool {
    return std.mem.findScalar(vrm.Preset, presets, preset) != null;
}

/// Every `Expressions3D`'s weights drawn into the morphs its expressions
/// move: see the module. One that names a model with no expressions kept
/// moves nothing.
pub fn update(app: *App) !void {
    var it = try ecs.Query(.{Expressions3D}).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(Expressions3D), chunk.entities) |*weights, entity| {
            const set = app.expression_sets.get(weights.avatarPath()) orelse continue;
            apply(app, entity, set, weights);
        }
    }
}

/// `set`'s expressions, as `weights` makes them, drawn into the morphs of
/// the entities under `root` they move.
pub fn apply(app: *App, root: ecs.Entity, set: *const Set, weights: *const Expressions3D) void {
    var made_buffer: [max_expressions]f32 = undefined;
    const made = made_buffer[0..@min(set.expressions.len, max_expressions)];
    madeOf(set, weights, made);
    // Each morph an expression moves from nought, then moved by each as far
    // as it is made.
    for (set.expressions[0..made.len]) |expression| {
        for (expression.morphs) |bind| {
            const target = morphsAt(app, root, bind.path) orelse continue;
            target.weights[bind.index] = 0;
        }
    }
    for (set.expressions[0..made.len], made) |expression, out| {
        if (out == 0) continue;
        for (expression.morphs) |bind| {
            const target = morphsAt(app, root, bind.path) orelse continue;
            target.weights[bind.index] = @min(target.weights[bind.index] + out * bind.weight, 1);
        }
    }
}

/// The morphs' weights of the entity at `path` from `root`.
fn morphsAt(app: *App, root: ecs.Entity, path: []const u8) ?*MorphWeights3D {
    const entity = if (path.len == 0) root else app.findPath(root, path) orelse return null;
    return app.world.get(entity, MorphWeights3D);
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// A set of a happy that blocks the blinks and blends the mouth, an aa, a
/// binary blink, and a wink of the avatar's own.
fn testSet() Set {
    const expressions = struct {
        const list = [_]Expression{
            .{ .name = "happy", .preset = .happy, .override_blink = .block, .override_mouth = .blend },
            .{ .name = "aa", .preset = .aa },
            .{ .name = "blink", .preset = .blink, .binary = true },
            .{ .name = "Wink" },
        };
    };
    return .{ .arena = .init(testing.allocator), .expressions = &expressions.list, .presets = 3 };
}

test "an expression's weight is its preset's field, or its place among the avatar's own" {
    var set = testSet();
    defer set.deinit();
    var weights: Expressions3D = .of("res://people/doll.vrm");
    try testing.expectEqualStrings("res://people/doll.vrm", weights.avatarPath());
    weights.weightOf(&set, 0).?.* = 0.25;
    weights.weightOf(&set, 3).?.* = 0.75;
    try testing.expectEqual(@as(f32, 0.25), weights.happy);
    try testing.expectEqual(@as(f32, 0.75), weights.custom[0]);
    try testing.expectEqual(@as(?usize, 2), set.find("blink"));
    try testing.expectEqual(@as(?usize, 3), set.find("Wink"));
    try testing.expectEqual(@as(?usize, null), set.find("wink"));
    var buffer: [32]u8 = undefined;
    try testing.expectEqualStrings("happy", set.fieldPath(0, &buffer).?);
    try testing.expectEqualStrings("custom[0]", set.fieldPath(3, &buffer).?);
}

test "a binary expression is made all the way past a half, and an override takes down what it overrides" {
    var set = testSet();
    defer set.deinit();
    var made: [4]f32 = undefined;

    // Nothing overridden: each as its weight, the binary at one or nought.
    var weights: Expressions3D = .{ .aa = 0.5, .blink = 0.6 };
    weights.custom[0] = 2;
    madeOf(&set, &weights, &made);
    try testing.expectEqualSlices(f32, &.{ 0, 0.5, 1, 1 }, &made);
    weights.blink = 0.5;
    madeOf(&set, &weights, &made);
    try testing.expectEqual(@as(f32, 0), made[2]);

    // A little happy blocks the blink all the way, and takes the mouth
    // down by as much as it is made.
    weights = .{ .happy = 0.25, .aa = 1, .blink = 1 };
    madeOf(&set, &weights, &made);
    try testing.expectEqualSlices(f32, &.{ 0.25, 0.75, 0, 0 }, &made);
}
