// SPDX-License-Identifier: MIT OR Apache-2.0

//! A VRM animation - a `.vrma` - is a glTF whose `VRMC_vrm_animation`
//! extension says which of its nodes stand for a person's bones, which for
//! an avatar's expressions, and which for where it looks: what
//! `assets/models.zig` reads its animations by, as a person's, to play on
//! any avatar.
//!
//! ```zig
//! const dance = try app.loadAnimations("res://motions/dance.vrma#animations");
//! app.world.get(avatar, fx.AnimationPlayer).?.* = .{ .library = dance };
//! ```
//!
//! **Its bones** stand in a T-pose facing +Z at rest, however each is
//! turned; each one's turn is read into a person's space, and the hips'
//! place too, over how high they stand: see `animation/humanoid.zig`. No
//! other bone's place, and no bone's size, is read.
//!
//! **An expression's** weight is how far its node is moved along x, from
//! nought to one. **Where it looks** is the way its look node's own turn
//! turns +Z: as far to the left and as far up, which an avatar's `LookAt3D`
//! looks by when it looks by its angles.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const json = @import("fluxion_json");

const gltf = @import("gltf.zig");
const vrm = @import("vrm.zig");

/// The name the extension is kept under.
pub const extension_name = "VRMC_vrm_animation";

/// An expression's node: the expression by its name - a preset's as VRM
/// spells it, `blinkLeft`, or the file's own - and the node that stands for
/// it.
pub const ExpressionNode = struct {
    name: []const u8,
    node: u32,
};

/// What a `.vrma`'s nodes stand for. `deinit` lets go of it all.
pub const Mapping = struct {
    arena: std.heap.ArenaAllocator,
    /// The spec version the file says it follows: "1.0".
    spec_version: []const u8 = "",
    /// Which node is which of a person's bones.
    humanoid: vrm.Humanoid = .{},
    expressions: []const ExpressionNode = &.{},
    /// The node whose turn says where the eyes look, if any.
    look_at: ?u32 = null,
    /// Where the eyes are from the head, in the head's space at rest.
    offset_from_head: [3]f32 = .{ 0, 0, 0 },
    /// What does not hold, in words: one line each.
    notes: std.ArrayList([]const u8) = .empty,

    pub fn deinit(self: *Mapping) void {
        self.arena.deinit();
    }

    /// The person's bone node `node` stands for, if it stands for one.
    pub fn boneOf(self: *const Mapping, node: u32) ?vrm.HumanBone {
        for (std.enums.values(vrm.HumanBone)) |bone| {
            if (self.humanoid.node(bone) == node) return bone;
        }
        return null;
    }

    /// The expression node `node` stands for, by its name, if it stands for
    /// one.
    pub fn expressionOf(self: *const Mapping, node: u32) ?[]const u8 {
        for (self.expressions) |held| if (held.node == node) return held.name;
        return null;
    }
};

/// What `model`'s nodes stand for, or null for a glTF that is no VRM
/// animation - one whose `extensions` have no `VRMC_vrm_animation`. What
/// does not hold is passed over, and said in `notes`.
pub fn read(gpa: Allocator, model: *const gltf.Model) Allocator.Error!?Mapping {
    const given = model.extensions.get(extension_name);
    if (given == .null) return null;
    var out: Mapping = .{ .arena = .init(gpa) };
    errdefer out.deinit();
    var reading: Reading = .{ .a = out.arena.allocator(), .model = model, .mapping = &out };
    out.spec_version = try reading.a.dupe(u8, given.get("specVersion").asString() orelse "");
    if (!std.mem.eql(u8, out.spec_version, "1.0")) try reading.note("it says it follows the spec {s}: it is read as 1.0", .{if (out.spec_version.len > 0) out.spec_version else "of no version"});
    try reading.bones(given.get("humanoid").get("humanBones"));
    try reading.expressions(given.get("expressions"));
    const look_at = given.get("lookAt");
    if (look_at.has("node")) out.look_at = try reading.nodeOf("the look", look_at);
    const offset = look_at.get("offsetFromHeadBone").items();
    if (offset.len == 3) for (&out.offset_from_head, offset) |*into, value| {
        into.* = value.asFloat(f32) orelse 0;
    };
    return out;
}

const Reading = struct {
    a: Allocator,
    model: *const gltf.Model,
    mapping: *Mapping,

    fn note(self: *Reading, comptime format: []const u8, args: anytype) Allocator.Error!void {
        try self.mapping.notes.append(self.a, try self.a.print(format, args));
    }

    /// The node `given`'s `node` names for `what`, where it is one of the
    /// model's.
    fn nodeOf(self: *Reading, what: []const u8, given: json.Value) Allocator.Error!?u32 {
        const at = given.get("node").asInt(u32) orelse {
            try self.note("{s} is the node {f}, which is none", .{ what, given.get("node") });
            return null;
        };
        if (at >= self.model.nodes.len) {
            try self.note("{s} is the node {d}, and the file has {d}", .{ what, at, self.model.nodes.len });
            return null;
        }
        return at;
    }

    fn bones(self: *Reading, given: json.Value) Allocator.Error!void {
        const humanoid = &self.mapping.humanoid;
        for (given.keys(), given.values()) |name, value| {
            const bone = vrm.humanBoneNamed(name) orelse {
                try self.note("{s} is not a bone VRM 1.0 has: it is passed over", .{name});
                continue;
            };
            if (bone == .left_eye or bone == .right_eye) {
                try self.note("the bone {s} is moved by where it looks, not by its own: it is passed over", .{name});
                continue;
            }
            const at = try self.nodeOf(name, value) orelse continue;
            if (humanoid.node(bone) != null) {
                try self.note("the bone {s} is given twice: the first is kept", .{name});
                continue;
            }
            if (self.mapping.boneOf(at)) |other| {
                try self.note("the node {d} is {s} and {s}: it is kept as {s}", .{ at, vrm.spelling(other), name, vrm.spelling(other) });
                continue;
            }
            humanoid.nodes.set(bone, at);
        }
    }

    fn expressions(self: *Reading, given: json.Value) Allocator.Error!void {
        var out: std.ArrayList(ExpressionNode) = .empty;
        const presets = given.get("preset");
        for (presets.keys(), presets.values()) |name, value| {
            const preset = vrm.presetNamed(name) orelse {
                try self.note("{s} is not an expression VRM 1.0 has: it is passed over", .{name});
                continue;
            };
            if (std.mem.findScalar(vrm.Preset, &vrm.Preset.looks, preset) != null) {
                try self.note("the expression {s} is made by where it looks: it is passed over", .{name});
                continue;
            }
            try self.expression(&out, vrm.spelling(preset), value);
        }
        const custom = given.get("custom");
        for (custom.keys(), custom.values()) |name, value| {
            if (vrm.presetNamed(name) != null) {
                try self.note("the expression {s} of its own is called as a preset is: it is passed over", .{name});
                continue;
            }
            try self.expression(&out, try self.a.dupe(u8, name), value);
        }
        self.mapping.expressions = out.items;
    }

    fn expression(self: *Reading, out: *std.ArrayList(ExpressionNode), name: []const u8, given: json.Value) Allocator.Error!void {
        const at = try self.nodeOf(name, given) orelse return;
        for (out.items) |held| if (std.mem.eql(u8, held.name, name)) return self.note("the expression {s} is given twice: the first is kept", .{name});
        try out.append(self.a, .{ .name = name, .node = at });
    }
};

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn mappingOf(text: []const u8) !?Mapping {
    var model = try gltf.parse(testing.allocator, text, null);
    defer model.deinit();
    return read(testing.allocator, &model);
}

fn hasNote(mapping: Mapping, part: []const u8) bool {
    for (mapping.notes.items) |line| if (std.mem.find(u8, line, part) != null) return true;
    return false;
}

test "a glTF with no VRM animation in its extensions is none" {
    try testing.expect(try mappingOf("{ \"asset\": { \"version\": \"2.0\" } }") == null);
}

test "a VRM animation's nodes stand for bones, expressions and where it looks, and what does not hold is said" {
    var mapping = (try mappingOf(
        \\{ "asset": { "version": "2.0" }, "nodes": [ { "name": "Hips", "children": [1] }, { "name": "Spine" },
        \\  { "name": "Happy" }, { "name": "Own" }, { "name": "Look" } ],
        \\  "extensions": { "VRMC_vrm_animation": { "specVersion": "1.0",
        \\    "humanoid": { "humanBones": { "hips": { "node": 0 }, "spine": { "node": 1 }, "leftEye": { "node": 4 },
        \\      "tail": { "node": 2 }, "chest": { "node": 9 } } },
        \\    "expressions": { "preset": { "happy": { "node": 2 }, "lookUp": { "node": 3 } },
        \\      "custom": { "wink": { "node": 3 }, "blink": { "node": 3 } } },
        \\    "lookAt": { "node": 4, "offsetFromHeadBone": [0, 0.06, 0] } } } }
    )).?;
    defer mapping.deinit();
    try testing.expectEqual(@as(?u32, 0), mapping.humanoid.node(.hips));
    try testing.expectEqual(@as(?u32, 1), mapping.humanoid.node(.spine));
    try testing.expectEqual(vrm.HumanBone.spine, mapping.boneOf(1).?);
    try testing.expect(mapping.humanoid.node(.left_eye) == null);
    try testing.expect(mapping.humanoid.node(.chest) == null);
    try testing.expectEqual(@as(usize, 2), mapping.expressions.len);
    try testing.expectEqualStrings("happy", mapping.expressionOf(2).?);
    try testing.expectEqualStrings("wink", mapping.expressionOf(3).?);
    try testing.expectEqual(@as(?u32, 4), mapping.look_at);
    try testing.expectEqual(@as(f32, 0.06), mapping.offset_from_head[1]);
    try testing.expect(hasNote(mapping, "tail"));
    try testing.expect(hasNote(mapping, "leftEye"));
    try testing.expect(hasNote(mapping, "lookUp"));
    try testing.expect(hasNote(mapping, "blink"));
    try testing.expect(hasNote(mapping, "the node 9"));
}
