// SPDX-License-Identifier: MIT OR Apache-2.0

//! VRM - a person's avatar in a `.vrm`, which is a `.glb` - read from what
//! `gltf.zig` keeps of the file's extensions into one `Avatar`, the same
//! for VRM 0.x and 1.0 and shaped as 1.0 says it: who made it and what
//! they allow (`Meta`), which of its nodes are its bones as a person has
//! them (`Humanoid`), the faces it makes (`Expression`), how its eyes
//! follow what it looks at (`LookAt`), which of its meshes are drawn from
//! its own eyes (`MeshAnnotation`), and what of it swings as it moves
//! (`Spring`, from `VRMC_springBone`). A 0.x's are turned into 1.0's here,
//! so nothing after has to know which it was: its permissions into 1.0's,
//! its licence's name into what the licence allows, its thumbs' bones one
//! further in, its blend shape groups into expressions - a mesh's morph
//! bound on each node that draws the mesh, weights of a hundred made
//! weights of one, a material named made the material at its index - its
//! look's curves into straight lines, its first person's meshes into the
//! nodes that draw them, and its secondary animation's bone groups into
//! springs - each bone a group names, and every bone under it, swinging to
//! its first child or to a point past its end.
//!
//! What is read is copied into the avatar's own arena: it outlives the
//! model it was read from. Plain data, read on any thread.
//!
//! What does not hold - a node two bones name, a node past the model's, a
//! bone not under the one it hangs from, one VRM asks for and the file has
//! not, a meta without what 1.0 asks it for - is said in `Avatar.notes`,
//! and the avatar is read all the same: it is a model either way.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const json = @import("fluxion_json");

const gltf = @import("gltf.zig");
const vrm_materials = @import("vrm_materials.zig");

/// Which VRM a file is.
pub const Version = enum {
    /// `extensions.VRM`: the first, from Unity, with permissions of its own.
    vrm0,
    /// `extensions.VRMC_vrm`.
    vrm1,

    /// As VRM names it: "0.x" or "1.0".
    pub fn name(self: Version) []const u8 {
        return switch (self) {
            .vrm0 => "0.x",
            .vrm1 => "1.0",
        };
    }
};

/// What a file says of one of its permissions.
pub fn Said(comptime T: type) type {
    return union(enum) {
        /// One of the spec's values - or, where the file says nothing, the
        /// spec's own default.
        is: T,
        /// Something the spec does not have, as the file spells it: it
        /// allows nothing.
        unknown: []const u8,
        /// Nothing at all: VRM 0.x has no such permission.
        unsaid,

        /// What it is, as a word: the spec's value by the engine's name
        /// for it - `personal_profit`, `true` - what the file spelled for
        /// one unknown, and "" for one unsaid.
        pub fn text(self: *const @This()) []const u8 {
            return switch (self.*) {
                .is => |held| if (T == bool) (if (held) "true" else "false") else @tagName(held),
                .unknown => |given| given,
                .unsaid => "",
            };
        }

        /// Whether it is `value`: never for one unknown or unsaid.
        pub fn eql(self: @This(), value: T) bool {
            return switch (self) {
                .is => |held| held == value,
                else => false,
            };
        }
    };
}

/// Who may be the avatar.
pub const AvatarPermission = enum { only_author, only_separately_licensed_person, everyone };

/// Who may use it to make money.
pub const CommercialUsage = enum { personal_non_profit, personal_profit, corporation };

/// Whether its author has to be named where it is used.
pub const CreditNotation = enum { required, unnecessary };

/// Whether it may be changed, and what is changed handed on.
pub const Modification = enum { prohibited, allow_modification, allow_modification_redistribution };

/// Who made the avatar and what they allow, as VRM 1.0 says it. Each
/// permission the file leaves out is the spec's default, which allows the
/// least.
pub const Meta = struct {
    /// 0.x's `title`.
    name: []const u8 = "",
    version: []const u8 = "",
    /// 0.x's one `author`, as the only one.
    authors: []const []const u8 = &.{},
    copyright: []const u8 = "",
    contact: []const u8 = "",
    /// 0.x's one `reference`, as the only one.
    references: []const []const u8 = &.{},
    third_party_licenses: []const u8 = "",
    /// Its picture, as an index into `gltf.Model.images`: 0.x names a
    /// texture, whose picture this is.
    thumbnail: ?u32 = null,
    /// Where its licence is: 1.0's, which it has to give. A 0.x's licence
    /// is by its name, in `license_name`.
    license_url: []const u8 = "",
    /// 0.x's `licenseName` as the file spells it - `CC_BY_NC`, `Other` -
    /// whose permissions are read into the ones below; "" for 1.0.
    license_name: []const u8 = "",
    other_license_url: []const u8 = "",
    /// 0.x's `otherPermissionUrl`: more of what it allows, on a page of
    /// its own.
    other_permission_url: []const u8 = "",
    avatar_permission: Said(AvatarPermission) = .{ .is = .only_author },
    allow_excessively_violent_usage: Said(bool) = .{ .is = false },
    allow_excessively_sexual_usage: Said(bool) = .{ .is = false },
    commercial_usage: Said(CommercialUsage) = .{ .is = .personal_non_profit },
    allow_political_or_religious_usage: Said(bool) = .{ .is = false },
    allow_antisocial_or_hate_usage: Said(bool) = .{ .is = false },
    credit_notation: Said(CreditNotation) = .{ .is = .required },
    allow_redistribution: Said(bool) = .{ .is = false },
    modification: Said(Modification) = .{ .is = .prohibited },

    /// Its permissions, by their fields.
    const permissions = .{ "avatar_permission", "allow_excessively_violent_usage", "allow_excessively_sexual_usage", "commercial_usage", "allow_political_or_religious_usage", "allow_antisocial_or_hate_usage", "credit_notation", "allow_redistribution", "modification" };

    /// The permission whose field is called `name` - `commercial_usage` -
    /// as a word: see `Said.text`. Null for no permission of that name.
    pub fn permission(self: *const Meta, name: []const u8) ?[]const u8 {
        inline for (permissions) |field| {
            if (std.mem.eql(u8, field, name)) return @field(self, field).text();
        }
        return null;
    }

    /// The same, its words copied with `a`: kept once what it was read
    /// with is gone.
    pub fn dupe(self: *const Meta, a: Allocator) Allocator.Error!Meta {
        var out = self.*;
        inline for (.{ "name", "version", "copyright", "contact", "third_party_licenses", "license_url", "license_name", "other_license_url", "other_permission_url" }) |field| {
            @field(out, field) = try a.dupe(u8, @field(self, field));
        }
        inline for (.{ "authors", "references" }) |field| {
            const all = try a.alloc([]const u8, @field(self, field).len);
            for (all, @field(self, field)) |*to, from| to.* = try a.dupe(u8, from);
            @field(out, field) = all;
        }
        inline for (permissions) |field| {
            switch (@field(self, field)) {
                .unknown => |text| @field(out, field) = .{ .unknown = try a.dupe(u8, text) },
                .is, .unsaid => {},
            }
        }
        return out;
    }
};

/// A person's bones, by VRM 1.0's names: `spelling` gives the spec's.
pub const HumanBone = enum {
    hips,
    spine,
    chest,
    upper_chest,
    neck,
    head,
    left_eye,
    right_eye,
    jaw,
    left_upper_leg,
    left_lower_leg,
    left_foot,
    left_toes,
    right_upper_leg,
    right_lower_leg,
    right_foot,
    right_toes,
    left_shoulder,
    left_upper_arm,
    left_lower_arm,
    left_hand,
    right_shoulder,
    right_upper_arm,
    right_lower_arm,
    right_hand,
    left_thumb_metacarpal,
    left_thumb_proximal,
    left_thumb_distal,
    left_index_proximal,
    left_index_intermediate,
    left_index_distal,
    left_middle_proximal,
    left_middle_intermediate,
    left_middle_distal,
    left_ring_proximal,
    left_ring_intermediate,
    left_ring_distal,
    left_little_proximal,
    left_little_intermediate,
    left_little_distal,
    right_thumb_metacarpal,
    right_thumb_proximal,
    right_thumb_distal,
    right_index_proximal,
    right_index_intermediate,
    right_index_distal,
    right_middle_proximal,
    right_middle_intermediate,
    right_middle_distal,
    right_ring_proximal,
    right_ring_intermediate,
    right_ring_distal,
    right_little_proximal,
    right_little_intermediate,
    right_little_distal,

    /// The bone it hangs from as VRM lays a person out: null for the hips.
    /// An avatar without that one hangs it from the next one up it has.
    pub fn parent(self: HumanBone) ?HumanBone {
        return switch (self) {
            .hips => null,
            .spine, .left_upper_leg, .right_upper_leg => .hips,
            .chest => .spine,
            .upper_chest => .chest,
            .neck, .left_shoulder, .right_shoulder => .upper_chest,
            .head => .neck,
            .left_eye, .right_eye, .jaw => .head,
            .left_lower_leg => .left_upper_leg,
            .left_foot => .left_lower_leg,
            .left_toes => .left_foot,
            .right_lower_leg => .right_upper_leg,
            .right_foot => .right_lower_leg,
            .right_toes => .right_foot,
            .left_upper_arm => .left_shoulder,
            .left_lower_arm => .left_upper_arm,
            .left_hand => .left_lower_arm,
            .right_upper_arm => .right_shoulder,
            .right_lower_arm => .right_upper_arm,
            .right_hand => .right_lower_arm,
            .left_thumb_metacarpal, .left_index_proximal, .left_middle_proximal, .left_ring_proximal, .left_little_proximal => .left_hand,
            .right_thumb_metacarpal, .right_index_proximal, .right_middle_proximal, .right_ring_proximal, .right_little_proximal => .right_hand,
            .left_thumb_proximal => .left_thumb_metacarpal,
            .left_thumb_distal => .left_thumb_proximal,
            .left_index_intermediate => .left_index_proximal,
            .left_index_distal => .left_index_intermediate,
            .left_middle_intermediate => .left_middle_proximal,
            .left_middle_distal => .left_middle_intermediate,
            .left_ring_intermediate => .left_ring_proximal,
            .left_ring_distal => .left_ring_intermediate,
            .left_little_intermediate => .left_little_proximal,
            .left_little_distal => .left_little_intermediate,
            .right_thumb_proximal => .right_thumb_metacarpal,
            .right_thumb_distal => .right_thumb_proximal,
            .right_index_intermediate => .right_index_proximal,
            .right_index_distal => .right_index_intermediate,
            .right_middle_intermediate => .right_middle_proximal,
            .right_middle_distal => .right_middle_intermediate,
            .right_ring_intermediate => .right_ring_proximal,
            .right_ring_distal => .right_ring_intermediate,
            .right_little_intermediate => .right_little_proximal,
            .right_little_distal => .right_little_intermediate,
        };
    }

    /// Whether an avatar of `version` has to have it: 0.x asks for the
    /// chest and the neck as well.
    pub fn required(self: HumanBone, version: Version) bool {
        return switch (self) {
            .hips, .spine, .head => true,
            .left_upper_leg, .left_lower_leg, .left_foot, .right_upper_leg, .right_lower_leg, .right_foot => true,
            .left_upper_arm, .left_lower_arm, .left_hand, .right_upper_arm, .right_lower_arm, .right_hand => true,
            .chest, .neck => version == .vrm0,
            else => false,
        };
    }
};

/// Which of the model's nodes is which of a person's bones.
pub const Humanoid = struct {
    nodes: std.EnumArray(HumanBone, ?u32) = .initFill(null),

    /// The node that is `bone`, as an index into `gltf.Model.nodes`; null
    /// for one the avatar does not have.
    pub fn node(self: Humanoid, bone: HumanBone) ?u32 {
        return self.nodes.get(bone);
    }
};

/// One of the faces VRM names, which every avatar may make: a game asks
/// any avatar for `blink` alike.
pub const Preset = enum {
    happy,
    angry,
    sad,
    relaxed,
    surprised,
    aa,
    ih,
    ou,
    ee,
    oh,
    blink,
    blink_left,
    blink_right,
    look_up,
    look_down,
    look_left,
    look_right,
    neutral,

    /// The presets a blink overridden takes down, a look, and a mouth.
    pub const blinks = [_]Preset{ .blink, .blink_left, .blink_right };
    pub const looks = [_]Preset{ .look_up, .look_down, .look_left, .look_right };
    pub const mouths = [_]Preset{ .aa, .ih, .ou, .ee, .oh };
};

/// What an expression does to the blinks, the looks or the mouth while it
/// is made: nothing; stops them while its weight is over nought; or takes
/// them down by its weight.
pub const Override = enum { none, block, blend };

/// A morph an expression moves: target `index` of the mesh of node `node`,
/// as far as `weight` - nought to one - when the expression is made all
/// the way.
pub const MorphBind = struct {
    node: u32,
    index: u32,
    weight: f32,
};

/// Which colour of a material an expression changes.
pub const ColorKind = enum { color, emission_color, shade_color, matcap_color, rim_color, outline_color };

/// A material's colour an expression takes to `value`, linear - a 0.x's
/// made so from the screen's - when it is made all the way.
pub const ColorBind = struct {
    material: u32,
    kind: ColorKind,
    value: [4]f32,
};

/// How far an expression moves and sizes a material's pictures when it is
/// made all the way.
pub const TextureBind = struct {
    material: u32,
    scale: [2]f32 = .{ 1, 1 },
    offset: [2]f32 = .{ 0, 0 },
};

/// A face the avatar makes: one of VRM's presets, or one of its own by
/// its name; what it moves, by its weight from nought to one.
pub const Expression = struct {
    /// The preset's name as 1.0 spells it - `blinkLeft` - or its own.
    name: []const u8,
    preset: ?Preset = null,
    /// Made all the way at a weight over a half, and not at all below.
    binary: bool = false,
    override_blink: Override = .none,
    override_look_at: Override = .none,
    override_mouth: Override = .none,
    morphs: []const MorphBind = &.{},
    colors: []const ColorBind = &.{},
    textures: []const TextureBind = &.{},
};

/// How an avatar's eyes follow what it looks at: by turning its eye bones,
/// or by making its `look*` expressions.
pub const LookAtKind = enum { bone, expression };

/// How far an avatar's eyes go for how far off what it looks at is, one
/// way: as far as `output_scale` - degrees an eye bone turns, or an
/// expression's weight - for `input_max` degrees off and more, and that
/// share of it for less.
pub const RangeMap = struct {
    input_max: f32 = 90,
    output_scale: f32 = 10,

    /// How far the eyes go for what is `degrees` off, nought or more.
    pub fn map(self: RangeMap, degrees: f32) f32 {
        return self.output_scale * std.math.clamp(degrees / self.input_max, 0, 1);
    }
};

/// How an avatar looks at things. Its eyes are `offset` from its head bone,
/// in the model's space as the avatar stands at rest - turned with the head
/// as it turns - and how far off something is is the turn from the way the
/// avatar faces to it from there: to its left and up are more than nought.
/// Each eye goes outward - the left eye to the left - by `horizontal_outer`,
/// inward by `horizontal_inner`, down and up by `vertical_down` and
/// `vertical_up`.
pub const LookAt = struct {
    kind: LookAtKind = .bone,
    offset: [3]f32 = .{ 0, 0.06, 0 },
    horizontal_inner: RangeMap = .{},
    horizontal_outer: RangeMap = .{},
    vertical_down: RangeMap = .{},
    vertical_up: RangeMap = .{},
};

/// Who sees a mesh of an avatar: from its own eyes, from anywhere else, or
/// both. `auto` is both, but for what of it hangs from the head, which its
/// own eyes do not see.
pub const FirstPersonKind = enum { auto, both, third_person_only, first_person_only };

/// What the avatar says of who sees the mesh of node `node`.
pub const MeshAnnotation = struct {
    node: u32,
    kind: FirstPersonKind,
};

/// A node of a spring that swings, and how: it turns so that its tail
/// trails behind as it moves, springs back to how it hangs at rest, and
/// falls.
pub const SpringJoint = struct {
    node: u32,
    /// The node its tail is at - the next joint of its chain, or a 0.x's
    /// first child - or null for a point a little past it, along the way
    /// from its parent to it: the end of a 0.x's chain.
    tail: ?u32 = null,
    /// How far from its tail a collider keeps, in metres.
    hit_radius: f32 = 0,
    /// How hard it springs back to how it hangs at rest.
    stiffness: f32 = 1,
    /// How hard it falls, along `gravity_dir`.
    gravity_power: f32 = 0,
    /// Which way it falls, in the world.
    gravity_dir: [3]f32 = .{ 0, -1, 0 },
    /// How much of its swing it loses each step: nought to one.
    drag_force: f32 = 0.5,
};

/// A collider's shape in its node's space: a ball, or one drawn out from
/// `offset` to `tail`.
pub const ColliderShape = union(enum) {
    sphere: struct { offset: [3]f32 = .{ 0, 0, 0 }, radius: f32 = 0 },
    capsule: struct { offset: [3]f32 = .{ 0, 0, 0 }, radius: f32 = 0, tail: [3]f32 = .{ 0, 0, 0 } },
};

/// What a spring's tails are kept out of, on node `node`.
pub const SpringCollider = struct {
    node: u32,
    shape: ColliderShape,
};

/// Colliders a spring names together, by their places in `Avatar.colliders`.
pub const ColliderGroup = struct {
    name: []const u8 = "",
    colliders: []const u32 = &.{},
};

/// What swings together: a chain of joints - hair, a skirt's hem - that
/// collider groups keep out of what they wrap, worked out in the space of
/// its `center`, which carries it without swinging it.
pub const Spring = struct {
    name: []const u8 = "",
    /// The joints that swing, each before those that hang from it. A 1.0
    /// chain's last joint is its last tail, and swings not.
    joints: []const SpringJoint = &.{},
    /// By their places in `Avatar.collider_groups`.
    collider_groups: []const u32 = &.{},
    /// The node whose space it is worked out in: none for the world's.
    center: ?u32 = null,
};

/// How far past a 0.x chain's last bone its tail is, in metres: as UniVRM
/// has it.
pub const end_tail_length: f32 = 0.07;

/// A VRM's avatar, 0.x or 1.0, as 1.0 says it. `deinit` lets go of it all.
pub const Avatar = struct {
    arena: std.heap.ArenaAllocator,
    version: Version,
    /// The spec version the file says it follows: "1.0", or 0.x's "0.0".
    spec_version: []const u8 = "",
    /// What wrote it: 0.x's `exporterVersion`; "" for 1.0, which says none.
    exporter: []const u8 = "",
    meta: Meta = .{},
    humanoid: Humanoid = .{},
    /// Its presets first, in `Preset`'s order, then its own.
    expressions: []const Expression = &.{},
    look_at: LookAt = .{},
    /// What it says of who sees its meshes, by the nodes that draw them:
    /// each node once.
    first_person: []const MeshAnnotation = &.{},
    /// What swings: no node in two.
    springs: []const Spring = &.{},
    colliders: []const SpringCollider = &.{},
    collider_groups: []const ColliderGroup = &.{},
    /// What does not hold, in words: one line each.
    notes: std.ArrayList([]const u8) = .empty,

    pub fn deinit(self: *Avatar) void {
        self.arena.deinit();
    }

    /// Which way the avatar faces in its model's space: +Z for a 1.0, -Z
    /// for a 0.x.
    pub fn front(self: Avatar) [3]f32 {
        return switch (self.version) {
            .vrm1 => .{ 0, 0, 1 },
            .vrm0 => .{ 0, 0, -1 },
        };
    }

    /// Who sees the mesh of node `node`: as the avatar says, and `auto` for
    /// one it says nothing of.
    pub fn firstPersonOf(self: Avatar, node: u32) FirstPersonKind {
        for (self.first_person) |held| if (held.node == node) return held.kind;
        return .auto;
    }
};

/// The name the spec spells `value` by: `leftUpperArm` for
/// `.left_upper_arm`, `personalNonProfit` for `.personal_non_profit`.
pub fn spelling(value: anytype) []const u8 {
    switch (value) {
        inline else => |tag| return comptime camel(@tagName(tag)),
    }
}

/// `left_upper_arm` as `leftUpperArm`.
fn camel(comptime snake: []const u8) []const u8 {
    return comptime blk: {
        @setEvalBranchQuota(10_000);
        var out: []const u8 = "";
        var upper = false;
        for (snake) |c| {
            if (c == '_') {
                upper = true;
            } else {
                out = out ++ [_]u8{if (upper) std.ascii.toUpper(c) else c};
                upper = false;
            }
        }
        break :blk out;
    };
}

/// The member of `E` the spec spells `text`, or null for none.
fn spelled(comptime E: type, text: []const u8) ?E {
    const names = comptime blk: {
        @setEvalBranchQuota(100_000);
        const fields = @typeInfo(E).@"enum".field_names;
        var out: [fields.len][]const u8 = undefined;
        for (fields, &out) |field, *spelt| spelt.* = camel(field);
        const made = out;
        break :blk made;
    };
    for (names, std.enums.values(E)) |known, value| {
        if (std.mem.eql(u8, text, known)) return value;
    }
    return null;
}

/// The person's bone called `name`: as the spec spells it, `leftUpperArm`,
/// or as `HumanBone` does, `left_upper_arm`. Null for none.
pub fn humanBoneNamed(name: []const u8) ?HumanBone {
    return spelled(HumanBone, name) orelse std.meta.stringToEnum(HumanBone, name);
}

/// The preset called `name`, as the spec spells it or as `Preset` does.
pub fn presetNamed(name: []const u8) ?Preset {
    return spelled(Preset, name) orelse std.meta.stringToEnum(Preset, name);
}

/// The avatar `model` is, or null for a glTF that is not VRM - one whose
/// `extensions` have neither `VRMC_vrm` nor `VRM`; one with both is 1.0.
pub fn read(gpa: Allocator, model: *const gltf.Model) Allocator.Error!?Avatar {
    const one = model.extensions.get("VRMC_vrm");
    const zero = model.extensions.get("VRM");
    if (one == .null and zero == .null) return null;
    var avatar: Avatar = .{ .arena = .init(gpa), .version = if (one != .null) .vrm1 else .vrm0 };
    errdefer avatar.deinit();
    var reading: Reading = .{ .a = avatar.arena.allocator(), .gpa = gpa, .model = model, .avatar = &avatar };
    switch (avatar.version) {
        .vrm1 => {
            avatar.spec_version = try reading.string(one.get("specVersion"));
            try reading.metaOne(one.get("meta"));
            try reading.bonesOne(one.get("humanoid").get("humanBones"));
            try reading.expressionsOne(one.get("expressions"));
            try reading.lookAtOne(one.get("lookAt"));
            try reading.firstPersonOne(one.get("firstPerson"));
            try reading.springsOne(model.extensions.get("VRMC_springBone"));
        },
        .vrm0 => {
            avatar.spec_version = try reading.string(zero.get("specVersion"));
            avatar.exporter = try reading.string(zero.get("exporterVersion"));
            try reading.metaZero(zero.get("meta"));
            try reading.bonesZero(zero.get("humanoid").get("humanBones"));
            try reading.expressionsZero(zero.get("blendShapeMaster").get("blendShapeGroups"));
            try reading.firstPersonZero(zero.get("firstPerson"));
            try reading.springsZero(zero.get("secondaryAnimation"));
        },
    }
    try reading.checkBones();
    return avatar;
}

/// The avatar of a `.vrm`'s bytes, read from its document alone - nothing
/// of its meshes or pictures is made - or null for a glTF that is not VRM.
pub fn fromBytes(gpa: Allocator, bytes: []const u8) gltf.Error!?Avatar {
    var model = try gltf.parse(gpa, bytes, null);
    defer model.deinit();
    return read(gpa, &model);
}

/// A 0.x value's spelling, and what it is in 1.0.
fn Pair(comptime T: type) type {
    return struct { []const u8, T };
}

/// One `read`: where what is read goes.
const Reading = struct {
    /// The avatar's arena.
    a: Allocator,
    gpa: Allocator,
    model: *const gltf.Model,
    avatar: *Avatar,

    fn note(self: *Reading, comptime format: []const u8, args: anytype) Allocator.Error!void {
        try self.avatar.notes.append(self.a, try self.a.print(format, args));
    }

    /// A string, copied; "" for anything else.
    fn string(self: *Reading, value: json.Value) Allocator.Error![]const u8 {
        return self.a.dupe(u8, value.asString() orelse "");
    }

    /// An array's strings, copied; what is not one is passed over.
    fn strings(self: *Reading, value: json.Value) Allocator.Error![]const []const u8 {
        var out: std.ArrayList([]const u8) = .empty;
        for (value.items()) |item| if (item.asString()) |text| try out.append(self.a, try self.a.dupe(u8, text));
        return out.items;
    }

    /// What the file says, as it says it: a string as it is, anything
    /// else as JSON.
    fn said(self: *Reading, value: json.Value) Allocator.Error![]const u8 {
        return if (value.asString()) |text| self.a.dupe(u8, text) else self.a.print("{f}", .{value});
    }

    /// A 1.0 permission that is true or false.
    fn flag(self: *Reading, value: json.Value, default: bool) Allocator.Error!Said(bool) {
        return switch (value) {
            .null => .{ .is = default },
            .bool => |held| .{ .is = held },
            else => .{ .unknown = try self.said(value) },
        };
    }

    /// A 1.0 permission that is one of `E`'s, by the spec's spelling.
    fn choice(self: *Reading, comptime E: type, value: json.Value, default: E) Allocator.Error!Said(E) {
        if (value == .null) return .{ .is = default };
        if (value.asString()) |text| if (spelled(E, text)) |held| return .{ .is = held };
        return .{ .unknown = try self.said(value) };
    }

    /// A 0.x permission, by its own spellings: `table` pairs each with
    /// what it is in 1.0.
    fn picked(self: *Reading, comptime T: type, value: json.Value, default: T, table: []const Pair(T)) Allocator.Error!Said(T) {
        if (value == .null) return .{ .is = default };
        if (value.asString()) |text| for (table) |pair| {
            if (std.mem.eql(u8, text, pair[0])) return .{ .is = pair[1] };
        };
        return .{ .unknown = try self.said(value) };
    }

    fn metaOne(self: *Reading, given: json.Value) Allocator.Error!void {
        const meta = &self.avatar.meta;
        meta.* = .{
            .name = try self.string(given.get("name")),
            .version = try self.string(given.get("version")),
            .authors = try self.strings(given.get("authors")),
            .copyright = try self.string(given.get("copyrightInformation")),
            .contact = try self.string(given.get("contactInformation")),
            .references = try self.strings(given.get("references")),
            .third_party_licenses = try self.string(given.get("thirdPartyLicenses")),
            .license_url = try self.string(given.get("licenseUrl")),
            .other_license_url = try self.string(given.get("otherLicenseUrl")),
            .avatar_permission = try self.choice(AvatarPermission, given.get("avatarPermission"), .only_author),
            .allow_excessively_violent_usage = try self.flag(given.get("allowExcessivelyViolentUsage"), false),
            .allow_excessively_sexual_usage = try self.flag(given.get("allowExcessivelySexualUsage"), false),
            .commercial_usage = try self.choice(CommercialUsage, given.get("commercialUsage"), .personal_non_profit),
            .allow_political_or_religious_usage = try self.flag(given.get("allowPoliticalOrReligiousUsage"), false),
            .allow_antisocial_or_hate_usage = try self.flag(given.get("allowAntisocialOrHateUsage"), false),
            .credit_notation = try self.choice(CreditNotation, given.get("creditNotation"), .required),
            .allow_redistribution = try self.flag(given.get("allowRedistribution"), false),
            .modification = try self.choice(Modification, given.get("modification"), .prohibited),
        };
        const thumbnail = given.get("thumbnailImage");
        if (thumbnail != .null) {
            if (thumbnail.asInt(u32)) |at| if (at < self.model.images.len) {
                meta.thumbnail = at;
            };
            if (meta.thumbnail == null) try self.note("the avatar's picture is {f}, which is no picture of the model's", .{thumbnail});
        }
        if (meta.name.len == 0) try self.note("the avatar's meta gives no name, which VRM 1.0 asks for", .{});
        if (meta.authors.len == 0) try self.note("the avatar's meta names no author, which VRM 1.0 asks for", .{});
        if (meta.license_url.len == 0) try self.note("the avatar's meta gives no licence, which VRM 1.0 asks for", .{});
    }

    fn metaZero(self: *Reading, given: json.Value) Allocator.Error!void {
        const meta = &self.avatar.meta;
        const author = try self.string(given.get("author"));
        const reference = try self.string(given.get("reference"));
        const allow = [_]Pair(bool){ .{ "Disallow", false }, .{ "Allow", true } };
        meta.* = .{
            .name = try self.string(given.get("title")),
            .version = try self.string(given.get("version")),
            .authors = if (author.len > 0) try self.a.dupe([]const u8, &.{author}) else &.{},
            .contact = try self.string(given.get("contactInformation")),
            .references = if (reference.len > 0) try self.a.dupe([]const u8, &.{reference}) else &.{},
            .other_license_url = try self.string(given.get("otherLicenseUrl")),
            .other_permission_url = try self.string(given.get("otherPermissionUrl")),
            .avatar_permission = try self.picked(AvatarPermission, given.get("allowedUserName"), .only_author, &.{
                .{ "OnlyAuthor", .only_author },
                .{ "ExplicitlyLicensedPerson", .only_separately_licensed_person },
                .{ "Everyone", .everyone },
            }),
            .allow_excessively_violent_usage = try self.picked(bool, given.get("violentUssageName"), false, &allow),
            .allow_excessively_sexual_usage = try self.picked(bool, given.get("sexualUssageName"), false, &allow),
            // Making money with it, as 0.x allows it, is by a person: what
            // a company may do it does not say.
            .commercial_usage = try self.picked(CommercialUsage, given.get("commercialUssageName"), .personal_non_profit, &.{
                .{ "Disallow", .personal_non_profit },
                .{ "Allow", .personal_profit },
            }),
            .allow_political_or_religious_usage = .unsaid,
            .allow_antisocial_or_hate_usage = .unsaid,
        };
        const texture = given.get("texture");
        if (texture.asInt(i64)) |at| if (at >= 0) {
            meta.thumbnail = gltf.imageOf(self.model, std.math.cast(u32, at) orelse std.math.maxInt(u32));
            if (meta.thumbnail == null) try self.note("the avatar's picture is the texture {d}, which shows no picture of the model's", .{at});
        };
        try self.licenceZero(given.get("licenseName"));
    }

    /// What 0.x's licence, by its name, allows. A Creative Commons one may
    /// be handed on - changed or not, as it says - and named for what may
    /// not be done with it: its author, unless it is CC0; money, where it
    /// is NC, whatever `commercialUssageName` says. Another's is at
    /// `otherLicenseUrl`, so what it allows is not known here.
    fn licenceZero(self: *Reading, given: json.Value) Allocator.Error!void {
        const meta = &self.avatar.meta;
        if (given == .null) return;
        const text = given.asString() orelse {
            const what = try self.said(given);
            meta.allow_redistribution = .{ .unknown = what };
            meta.modification = .{ .unknown = what };
            return;
        };
        meta.license_name = try self.a.dupe(u8, text);
        if (std.mem.eql(u8, text, "Redistribution_Prohibited")) return;
        const Licence = struct { []const u8, CreditNotation, bool, bool };
        // Its name, its credit, whether it may be changed, whether it is
        // not for money.
        const creative_commons = [_]Licence{
            .{ "CC0", .unnecessary, true, false },
            .{ "CC_BY", .required, true, false },
            .{ "CC_BY_NC", .required, true, true },
            .{ "CC_BY_SA", .required, true, false },
            .{ "CC_BY_NC_SA", .required, true, true },
            .{ "CC_BY_ND", .required, false, false },
            .{ "CC_BY_NC_ND", .required, false, true },
        };
        for (creative_commons) |licence| if (std.mem.eql(u8, text, licence[0])) {
            meta.credit_notation = .{ .is = licence[1] };
            meta.allow_redistribution = .{ .is = true };
            meta.modification = .{ .is = if (licence[2]) .allow_modification_redistribution else .prohibited };
            if (licence[3] and meta.commercial_usage.eql(.personal_profit)) meta.commercial_usage = .{ .is = .personal_non_profit };
            return;
        };
        meta.allow_redistribution = .{ .unknown = meta.license_name };
        meta.modification = .{ .unknown = meta.license_name };
    }

    fn bonesOne(self: *Reading, given: json.Value) Allocator.Error!void {
        for (given.keys(), given.values()) |name, value| {
            const bone = spelled(HumanBone, name) orelse {
                try self.note("{s} is not a bone VRM 1.0 has: it is passed over", .{name});
                continue;
            };
            try self.place(bone, name, value.get("node"));
        }
    }

    fn bonesZero(self: *Reading, given: json.Value) Allocator.Error!void {
        for (given.items()) |value| {
            const name = value.get("bone").asString() orelse {
                try self.note("a bone is {f}, which names none: it is passed over", .{value});
                continue;
            };
            const bone = boneZero(name) orelse {
                try self.note("{s} is not a bone VRM 0.x has: it is passed over", .{name});
                continue;
            };
            try self.place(bone, name, value.get("node"));
        }
    }

    /// `bone` is `given`, a node - where it is one of the model's, and no
    /// other bone is it already.
    fn place(self: *Reading, bone: HumanBone, name: []const u8, given: json.Value) Allocator.Error!void {
        const humanoid = &self.avatar.humanoid;
        const at = given.asInt(u32) orelse return self.note("the bone {s} is {f}, which is no node", .{ name, given });
        if (at >= self.model.nodes.len) return self.note("the bone {s} is the node {d}, and the model has {d}", .{ name, at, self.model.nodes.len });
        if (humanoid.node(bone) != null) return self.note("the bone {s} is given twice: the first is kept", .{name});
        for (std.enums.values(HumanBone)) |other| if (humanoid.node(other) == at) {
            return self.note("the node {d} is {s} and {s}: it is kept as {s}", .{ at, spelling(other), name, spelling(other) });
        };
        humanoid.nodes.set(bone, at);
    }

    /// 1.0's expressions: its presets, by their names, then its own.
    fn expressionsOne(self: *Reading, given: json.Value) Allocator.Error!void {
        var out: std.ArrayList(Expression) = .empty;
        const presets = given.get("preset");
        for (presets.keys(), presets.values()) |name, value| {
            const preset = spelled(Preset, name) orelse {
                try self.note("{s} is not an expression VRM 1.0 has: it is passed over", .{name});
                continue;
            };
            try out.append(self.a, try self.expressionOne(value, name, preset));
        }
        std.mem.sort(Expression, out.items, {}, presetsFirst);
        const custom = given.get("custom");
        for (custom.keys(), custom.values()) |name, value| {
            if (spelled(Preset, name) != null or findExpression(out.items, name) != null) {
                try self.note("the expression {s} is given twice: the first is kept", .{name});
                continue;
            }
            try out.append(self.a, try self.expressionOne(value, name, null));
        }
        self.avatar.expressions = out.items;
    }

    fn expressionOne(self: *Reading, given: json.Value, name: []const u8, preset: ?Preset) Allocator.Error!Expression {
        var morphs: std.ArrayList(MorphBind) = .empty;
        for (given.get("morphTargetBinds").items()) |bind| {
            const node = try self.nodeOf(name, bind.get("node")) orelse continue;
            const index = bind.get("index").asInt(u32) orelse {
                try self.note("the expression {s} binds a morph that is {f}, which is none", .{ name, bind.get("index") });
                continue;
            };
            try morphs.append(self.a, .{ .node = node, .index = index, .weight = std.math.clamp(bind.get("weight").asFloat(f32) orelse 0, 0, 1) });
        }
        var colors: std.ArrayList(ColorBind) = .empty;
        for (given.get("materialColorBinds").items()) |bind| {
            const material = try self.materialOf(name, bind.get("material")) orelse continue;
            const kind = if (bind.get("type").asString()) |text| spelled(ColorKind, text) else null;
            if (kind == null) {
                try self.note("the expression {s} changes a colour that is {f}, which VRM 1.0 has not", .{ name, bind.get("type") });
                continue;
            }
            try colors.append(self.a, .{ .material = material, .kind = kind.?, .value = four(bind.get("targetValue"), .{ 0, 0, 0, 1 }) });
        }
        var textures: std.ArrayList(TextureBind) = .empty;
        for (given.get("textureTransformBinds").items()) |bind| {
            const material = try self.materialOf(name, bind.get("material")) orelse continue;
            const scale = four(bind.get("scale"), .{ 1, 1, 0, 0 });
            const offset = four(bind.get("offset"), .{ 0, 0, 0, 0 });
            try textures.append(self.a, .{ .material = material, .scale = .{ scale[0], scale[1] }, .offset = .{ offset[0], offset[1] } });
        }
        return .{
            .name = try self.a.dupe(u8, name),
            .preset = preset,
            .binary = given.get("isBinary").asBool() orelse false,
            .override_blink = overrideOf(given.get("overrideBlink")),
            .override_look_at = overrideOf(given.get("overrideLookAt")),
            .override_mouth = overrideOf(given.get("overrideMouth")),
            .morphs = morphs.items,
            .colors = colors.items,
            .textures = textures.items,
        };
    }

    /// 0.x's blend shape groups as 1.0's expressions: a preset by its 0.x
    /// name, one of its own - `unknown` - by the group's.
    fn expressionsZero(self: *Reading, given: json.Value) Allocator.Error!void {
        var out: std.ArrayList(Expression) = .empty;
        for (given.items()) |group| {
            const preset_name = group.get("presetName").asString() orelse "unknown";
            const preset = presetZero(preset_name);
            const own = group.get("name").asString() orelse "";
            if (preset == null and !std.ascii.eqlIgnoreCase(preset_name, "unknown")) try self.note("{s} is not a blend shape VRM 0.x has: it is the avatar's own", .{preset_name});
            const name = if (preset) |held| spelling(held) else own;
            if (name.len == 0) {
                try self.note("a blend shape group has no name: it is passed over", .{});
                continue;
            }
            if (findExpression(out.items, name) != null) {
                try self.note("the expression {s} is given twice: the first is kept", .{name});
                continue;
            }
            var morphs: std.ArrayList(MorphBind) = .empty;
            for (group.get("binds").items()) |bind| {
                const mesh = bind.get("mesh").asInt(u32) orelse continue;
                const index = bind.get("index").asInt(u32) orelse continue;
                if (mesh >= self.model.meshes.len) {
                    try self.note("the expression {s} binds a morph of the mesh {d}, and the model has {d}", .{ name, mesh, self.model.meshes.len });
                    continue;
                }
                // A weight out of a hundred, on each node that draws the mesh.
                const weight = std.math.clamp((bind.get("weight").asFloat(f32) orelse 0) / 100, 0, 1);
                for (self.model.nodes, 0..) |node, at| if (node.mesh == mesh) {
                    try morphs.append(self.a, .{ .node = @intCast(at), .index = index, .weight = weight });
                };
            }
            var colors: std.ArrayList(ColorBind) = .empty;
            var textures: std.ArrayList(TextureBind) = .empty;
            for (group.get("materialValues").items()) |value| {
                const material_name = value.get("materialName").asString() orelse continue;
                const material = materialNamed(self.model, material_name) orelse {
                    try self.note("the expression {s} changes the material {s}, which the model has not", .{ name, material_name });
                    continue;
                };
                const property = value.get("propertyName").asString() orelse continue;
                const target = four(value.get("targetValue"), .{ 0, 0, 0, 1 });
                if (std.mem.eql(u8, property, "_MainTex_ST")) {
                    // Unity's picture starts at its bottom, glTF's at its top.
                    try textures.append(self.a, .{ .material = material, .scale = .{ target[0], target[1] }, .offset = .{ target[2], 1 - target[1] - target[3] } });
                    continue;
                }
                const kind = colorZero(property) orelse {
                    try self.note("the expression {s} changes {s}, which VRM 1.0 has not: it is passed over", .{ name, property });
                    continue;
                };
                // 0.x's colours are as the screen shows them; 1.0's are linear.
                const decode = vrm_materials.decode;
                try colors.append(self.a, .{ .material = material, .kind = kind, .value = .{ decode(target[0]), decode(target[1]), decode(target[2]), target[3] } });
            }
            try out.append(self.a, .{
                .name = try self.a.dupe(u8, name),
                .preset = preset,
                .binary = group.get("isBinary").asBool() orelse false,
                .morphs = morphs.items,
                .colors = colors.items,
                .textures = textures.items,
            });
        }
        std.mem.sort(Expression, out.items, {}, presetsFirst);
        self.avatar.expressions = out.items;
    }

    /// 1.0's look: how it looks, where its eyes are, and its maps - an
    /// expression's going as far as a weight of one where it says nothing,
    /// a bone's ten degrees.
    fn lookAtOne(self: *Reading, given: json.Value) Allocator.Error!void {
        const look = &self.avatar.look_at;
        if (given.get("type").asString()) |text| look.kind = spelled(LookAtKind, text) orelse kind: {
            try self.note("the avatar looks by {s}, which VRM 1.0 has not: it looks by its eye bones", .{text});
            break :kind .bone;
        };
        const offset = given.get("offsetFromHeadBone");
        if (offset != .null) {
            const held = four(offset, .{ look.offset[0], look.offset[1], look.offset[2], 0 });
            look.offset = .{ held[0], held[1], held[2] };
        }
        const scale: f32 = if (look.kind == .expression) 1 else 10;
        look.horizontal_inner = try self.rangeOne(given.get("rangeMapHorizontalInner"), "horizontal inner", scale);
        look.horizontal_outer = try self.rangeOne(given.get("rangeMapHorizontalOuter"), "horizontal outer", scale);
        look.vertical_down = try self.rangeOne(given.get("rangeMapVerticalDown"), "vertical down", scale);
        look.vertical_up = try self.rangeOne(given.get("rangeMapVerticalUp"), "vertical up", scale);
    }

    fn rangeOne(self: *Reading, given: json.Value, name: []const u8, scale: f32) Allocator.Error!RangeMap {
        return self.range(.{
            .input_max = given.get("inputMaxValue").asFloat(f32) orelse 90,
            .output_scale = given.get("outputScale").asFloat(f32) orelse scale,
        }, name, scale);
    }

    /// `map`, where it holds: one that ends at too few degrees, or at none,
    /// ends at ninety, and one that goes nowhere a number says goes as far
    /// as `scale`.
    fn range(self: *Reading, map: RangeMap, name: []const u8, scale: f32) Allocator.Error!RangeMap {
        var out = map;
        if (!std.math.isFinite(out.input_max) or out.input_max < 0.001) {
            try self.note("the look's {s} map ends at {d} degrees: it ends at 90", .{ name, out.input_max });
            out.input_max = 90;
        }
        if (!std.math.isFinite(out.output_scale)) {
            try self.note("the look's {s} map goes as far as {d}: it goes as far as {d}", .{ name, out.output_scale, scale });
            out.output_scale = scale;
        }
        return out;
    }

    /// 1.0's first person: who sees each node's mesh.
    fn firstPersonOne(self: *Reading, given: json.Value) Allocator.Error!void {
        var out: std.ArrayList(MeshAnnotation) = .empty;
        for (given.get("meshAnnotations").items()) |annotation| {
            const node = annotation.get("node").asInt(u32) orelse {
                try self.note("a first person's mesh is {f}, which names no node: it is passed over", .{annotation});
                continue;
            };
            if (node >= self.model.nodes.len) {
                try self.note("a first person's mesh is the node {d}, and the model has {d}", .{ node, self.model.nodes.len });
                continue;
            }
            const text = annotation.get("type").asString() orelse "";
            const kind = spelled(FirstPersonKind, text) orelse kind: {
                try self.note("the node {d} is seen as {s}, which VRM 1.0 has not: it is seen as auto", .{ node, text });
                break :kind .auto;
            };
            try self.annotate(&out, node, kind);
        }
        self.avatar.first_person = out.items;
    }

    /// 0.x's first person, which has its look in it: its maps' curves as
    /// straight lines - `xRange` degrees to `yRange` - its eyes' offset
    /// from Unity's space into the model's, and who sees a mesh on each
    /// node that draws it.
    fn firstPersonZero(self: *Reading, given: json.Value) Allocator.Error!void {
        const look = &self.avatar.look_at;
        if (given.get("lookAtTypeName").asString()) |text| {
            if (std.mem.eql(u8, text, "BlendShape")) {
                look.kind = .expression;
            } else if (!std.mem.eql(u8, text, "Bone")) {
                try self.note("the avatar looks by {s}, which VRM 0.x has not: it looks by its eye bones", .{text});
            }
        }
        const offset = given.get("firstPersonBoneOffset");
        if (offset != .null) {
            // Unity's forward is the model's back.
            const x = offset.get("x").asFloat(f32) orelse 0;
            const y = offset.get("y").asFloat(f32) orelse 0;
            const z = offset.get("z").asFloat(f32) orelse 0;
            look.offset = .{ x, y, -z };
        }
        if (given.get("firstPersonBone").asInt(u32)) |bone| if (self.avatar.humanoid.node(.head)) |head| if (bone != head) {
            try self.note("the first person's bone is the node {d}, not the head: the head is taken", .{bone});
        };
        const scale: f32 = if (look.kind == .expression) 1 else 10;
        look.horizontal_inner = try self.curveZero(given.get("lookAtHorizontalInner"), "horizontal inner", scale);
        look.horizontal_outer = try self.curveZero(given.get("lookAtHorizontalOuter"), "horizontal outer", scale);
        look.vertical_down = try self.curveZero(given.get("lookAtVerticalDown"), "vertical down", scale);
        look.vertical_up = try self.curveZero(given.get("lookAtVerticalUp"), "vertical up", scale);

        var out: std.ArrayList(MeshAnnotation) = .empty;
        for (given.get("meshAnnotations").items()) |annotation| {
            const mesh = annotation.get("mesh").asInt(u32) orelse {
                try self.note("a first person's mesh is {f}, which names none: it is passed over", .{annotation});
                continue;
            };
            if (mesh >= self.model.meshes.len) {
                try self.note("a first person's mesh is the mesh {d}, and the model has {d}", .{ mesh, self.model.meshes.len });
                continue;
            }
            const text = annotation.get("firstPersonFlag").asString() orelse "Auto";
            const kind = flagZero(text) orelse kind: {
                try self.note("the mesh {d} is seen as {s}, which VRM 0.x has not: it is seen as auto", .{ mesh, text });
                break :kind .auto;
            };
            for (self.model.nodes, 0..) |node, at| if (node.mesh == mesh) try self.annotate(&out, @intCast(at), kind);
        }
        self.avatar.first_person = out.items;
    }

    /// A 0.x map: a Unity curve from nought to one - drawn as the straight
    /// line it nearly always is, and said where it is not - times its
    /// ranges.
    fn curveZero(self: *Reading, given: json.Value, name: []const u8, scale: f32) Allocator.Error!RangeMap {
        const curve = given.get("curve");
        if (curve != .null and !straight(curve)) try self.note("the look's {s} map is a curve: it is drawn as a straight line", .{name});
        return self.range(.{
            .input_max = given.get("xRange").asFloat(f32) orelse 90,
            .output_scale = given.get("yRange").asFloat(f32) orelse scale,
        }, name, scale);
    }

    /// Who sees node `node`'s mesh, unless the avatar said so already.
    fn annotate(self: *Reading, out: *std.ArrayList(MeshAnnotation), node: u32, kind: FirstPersonKind) Allocator.Error!void {
        for (out.items) |held| if (held.node == node) return self.note("who sees the mesh of the node {d} is given twice: the first is kept", .{node});
        try out.append(self.a, .{ .node = node, .kind = kind });
    }

    /// The node an expression's bind names, where it is one of the model's.
    fn nodeOf(self: *Reading, name: []const u8, given: json.Value) Allocator.Error!?u32 {
        const at = given.asInt(u32) orelse {
            try self.note("the expression {s} binds a node that is {f}, which is none", .{ name, given });
            return null;
        };
        if (at >= self.model.nodes.len) {
            try self.note("the expression {s} binds the node {d}, and the model has {d}", .{ name, at, self.model.nodes.len });
            return null;
        }
        return at;
    }

    /// The material an expression's bind names, where it is one of the
    /// model's.
    fn materialOf(self: *Reading, name: []const u8, given: json.Value) Allocator.Error!?u32 {
        const at = given.asInt(u32) orelse {
            try self.note("the expression {s} changes a material that is {f}, which is none", .{ name, given });
            return null;
        };
        if (at >= self.model.materials.len) {
            try self.note("the expression {s} changes the material {d}, and the model has {d}", .{ name, at, self.model.materials.len });
            return null;
        }
        return at;
    }

    /// The node a spring's `what` names, where it is one of the model's.
    fn springNode(self: *Reading, what: []const u8, given: json.Value) Allocator.Error!?u32 {
        const at = given.asInt(u32) orelse {
            try self.note("{s} is the node {f}, which is none", .{ what, given });
            return null;
        };
        if (at >= self.model.nodes.len) {
            try self.note("{s} is the node {d}, and the model has {d}", .{ what, at, self.model.nodes.len });
            return null;
        }
        return at;
    }

    /// A number of a spring's, `default` where the file gives none, or one
    /// that is no number.
    fn number(given: json.Value, default: f32) f32 {
        const held = given.asFloat(f32) orelse return default;
        return if (std.math.isFinite(held)) held else default;
    }

    /// 1.0's spring bones: its colliders, the groups that name them, and
    /// its springs, each joint swinging to the next.
    fn springsOne(self: *Reading, given: json.Value) Allocator.Error!void {
        if (given == .null) return;
        // Where each of the file's colliders is among those kept.
        const kept_at = try self.gpa.alloc(?u32, given.get("colliders").items().len);
        defer self.gpa.free(kept_at);
        var colliders: std.ArrayList(SpringCollider) = .empty;
        for (given.get("colliders").items(), kept_at, 0..) |collider, *at, index| {
            at.* = null;
            var name: [32]u8 = undefined;
            const what = std.mem.print(&name, "the collider {d}", .{index}) catch "a collider";
            const node = try self.springNode(what, collider.get("node")) orelse continue;
            const shape = collider.get("shape");
            const made: ColliderShape = if (shape.get("sphere") != .null) .{ .sphere = .{
                .offset = three(shape.get("sphere").get("offset"), .{ 0, 0, 0 }),
                .radius = @max(0, number(shape.get("sphere").get("radius"), 0)),
            } } else if (shape.get("capsule") != .null) .{ .capsule = .{
                .offset = three(shape.get("capsule").get("offset"), .{ 0, 0, 0 }),
                .radius = @max(0, number(shape.get("capsule").get("radius"), 0)),
                .tail = three(shape.get("capsule").get("tail"), .{ 0, 0, 0 }),
            } } else {
                try self.note("{s} is neither a sphere nor a capsule: it is passed over", .{what});
                continue;
            };
            at.* = @intCast(colliders.items.len);
            try colliders.append(self.a, .{ .node = node, .shape = made });
        }
        self.avatar.colliders = colliders.items;

        var groups: std.ArrayList(ColliderGroup) = .empty;
        for (given.get("colliderGroups").items()) |group| {
            var named: std.ArrayList(u32) = .empty;
            const name = try self.string(group.get("name"));
            for (group.get("colliders").items()) |item| {
                const index = item.asInt(u32) orelse std.math.maxInt(u32);
                const at = if (index < kept_at.len) kept_at[index] else null;
                if (at) |held| try named.append(self.a, held) else try self.note("the collider group {s} names the collider {f}, which is none", .{ name, item });
            }
            try groups.append(self.a, .{ .name = name, .colliders = named.items });
        }
        self.avatar.collider_groups = groups.items;

        const swung = try self.gpa.alloc(bool, self.model.nodes.len);
        defer self.gpa.free(swung);
        @memset(swung, false);
        var springs: std.ArrayList(Spring) = .empty;
        for (given.get("springs").items()) |spring| {
            const name = try self.string(spring.get("name"));
            var nodes: std.ArrayList(u32) = .empty;
            defer nodes.deinit(self.gpa);
            var settings: std.ArrayList(json.Value) = .empty;
            defer settings.deinit(self.gpa);
            for (spring.get("joints").items()) |joint| {
                var buffer: [96]u8 = undefined;
                const what = std.mem.print(&buffer, "a joint of the spring {s}", .{name}) catch "a joint";
                const node = try self.springNode(what, joint.get("node")) orelse continue;
                try nodes.append(self.gpa, node);
                try settings.append(self.gpa, joint);
            }
            var joints: std.ArrayList(SpringJoint) = .empty;
            // Each joint swings to the next: the last is the chain's tail.
            if (nodes.items.len > 1) for (nodes.items[0 .. nodes.items.len - 1], settings.items[0 .. nodes.items.len - 1], nodes.items[1..]) |node, joint, tail| {
                if (swung[node]) {
                    try self.note("the node {d} swings in the spring {s} and in one before it: the first keeps it", .{ node, name });
                    continue;
                }
                swung[node] = true;
                try joints.append(self.a, jointOf(node, tail, joint));
            };
            if (joints.items.len == 0) try self.note("the spring {s} has no joint to swing: it is passed over", .{name});
            try springs.append(self.a, .{
                .name = name,
                .joints = joints.items,
                .collider_groups = try self.groupsOf(name, spring.get("colliderGroups")),
                .center = if (spring.get("center") == .null) null else try self.springNode("the center of a spring", spring.get("center")),
            });
        }
        self.avatar.springs = springs.items;
    }

    /// A 1.0 joint's settings, as the spec has them where it gives none.
    fn jointOf(node: u32, tail: ?u32, given: json.Value) SpringJoint {
        const dir = three(given.get("gravityDir"), .{ 0, -1, 0 });
        return .{
            .node = node,
            .tail = tail,
            .hit_radius = @max(0, number(given.get("hitRadius"), 0)),
            .stiffness = @max(0, number(given.get("stiffness"), 1)),
            .gravity_power = @max(0, number(given.get("gravityPower"), 0)),
            .gravity_dir = dir,
            .drag_force = std.math.clamp(number(given.get("dragForce"), 0.5), 0, 1),
        };
    }

    /// The collider groups a spring names, where they are the avatar's.
    fn groupsOf(self: *Reading, name: []const u8, given: json.Value) Allocator.Error![]const u32 {
        var out: std.ArrayList(u32) = .empty;
        for (given.items()) |item| {
            const at = item.asInt(u32) orelse std.math.maxInt(u32);
            if (at < self.avatar.collider_groups.len) try out.append(self.a, at) else try self.note("the spring {s} names the collider group {f}, which is none", .{ name, item });
        }
        return out.items;
    }

    /// 0.x's secondary animation: each collider group a node's balls, each
    /// bone group's bones and every bone under them a spring's joints.
    fn springsZero(self: *Reading, given: json.Value) Allocator.Error!void {
        if (given == .null) return;
        var colliders: std.ArrayList(SpringCollider) = .empty;
        var groups: std.ArrayList(ColliderGroup) = .empty;
        for (given.get("colliderGroups").items(), 0..) |group, index| {
            var buffer: [48]u8 = undefined;
            const what = std.mem.print(&buffer, "the collider group {d}", .{index}) catch "a collider group";
            const node = try self.springNode(what, group.get("node"));
            var named: std.ArrayList(u32) = .empty;
            if (node) |held| for (group.get("colliders").items()) |ball| {
                try named.append(self.a, @intCast(colliders.items.len));
                try colliders.append(self.a, .{ .node = held, .shape = .{ .sphere = .{
                    .offset = xyzZero(ball.get("offset"), .{ 0, 0, 0 }),
                    .radius = @max(0, number(ball.get("radius"), 0)),
                } } });
            };
            try groups.append(self.a, .{ .colliders = named.items });
        }
        self.avatar.colliders = colliders.items;
        self.avatar.collider_groups = groups.items;

        const swung = try self.gpa.alloc(bool, self.model.nodes.len);
        defer self.gpa.free(swung);
        @memset(swung, false);
        var springs: std.ArrayList(Spring) = .empty;
        for (given.get("boneGroups").items()) |group| {
            const name = try self.string(group.get("comment"));
            // The file spells it so.
            const settings: SpringJoint = .{
                .node = 0,
                .hit_radius = @max(0, number(group.get("hitRadius"), 0.02)),
                .stiffness = @max(0, number(group.get("stiffiness"), 1)),
                .gravity_power = @max(0, number(group.get("gravityPower"), 0)),
                .gravity_dir = xyzZero(group.get("gravityDir"), .{ 0, -1, 0 }),
                .drag_force = std.math.clamp(number(group.get("dragForce"), 0.4), 0, 1),
            };
            const center_at = group.get("center").asInt(i64) orelse -1;
            const center: ?u32 = if (center_at < 0) null else try self.springNode("the center of a bone group", group.get("center"));
            const collider_groups = try self.groupsOf(name, group.get("colliderGroups"));
            for (group.get("bones").items()) |bone| {
                const root = try self.springNode("a bone of a bone group", bone) orelse continue;
                var joints: std.ArrayList(SpringJoint) = .empty;
                try self.chainZero(root, settings, swung, &joints, name);
                try springs.append(self.a, .{ .name = name, .joints = joints.items, .collider_groups = collider_groups, .center = center });
            }
        }
        self.avatar.springs = springs.items;
    }

    /// `node` and every node under it as joints, each before its children:
    /// each swinging to its first child, or past its end for one with none.
    fn chainZero(self: *Reading, node: u32, settings: SpringJoint, swung: []bool, out: *std.ArrayList(SpringJoint), name: []const u8) Allocator.Error!void {
        var stack: std.ArrayList(u32) = .empty;
        defer stack.deinit(self.gpa);
        try stack.append(self.gpa, node);
        while (stack.pop()) |at| {
            if (swung[at]) {
                try self.note("the node {d} swings in the bone group {s} and in one before it: the first keeps it", .{ at, name });
                continue;
            }
            swung[at] = true;
            const children = self.model.nodes[at].children;
            var joint = settings;
            joint.node = at;
            joint.tail = if (children.len > 0 and children[0] < self.model.nodes.len) children[0] else null;
            try out.append(self.a, joint);
            // The first child next, the others after it.
            var i = children.len;
            while (i > 0) {
                i -= 1;
                if (children[i] < self.model.nodes.len) try stack.append(self.gpa, children[i]);
            }
        }
    }

    /// Each bone VRM asks for there, and each under the one it hangs from.
    fn checkBones(self: *Reading) Allocator.Error!void {
        const humanoid = self.avatar.humanoid;
        const version = self.avatar.version;
        const parents = try parentsOf(self.gpa, self.model);
        defer self.gpa.free(parents);
        for (std.enums.values(HumanBone)) |bone| {
            const at = humanoid.node(bone) orelse {
                if (bone.required(version)) try self.note("the avatar has no {s}, which VRM {s} asks for", .{ spelling(bone), version.name() });
                continue;
            };
            var up = bone.parent();
            while (up) |held| : (up = held.parent()) {
                const above = humanoid.node(held) orelse continue;
                if (!isUnder(parents, at, above)) try self.note("the bone {s} is not under {s}, which it hangs from", .{ spelling(bone), spelling(held) });
                break;
            }
        }
    }
};

/// Presets in `Preset`'s order first, as they were otherwise.
fn presetsFirst(_: void, a: Expression, b: Expression) bool {
    const at_a: usize = if (a.preset) |held| @intFromEnum(held) else std.math.maxInt(usize);
    const at_b: usize = if (b.preset) |held| @intFromEnum(held) else std.math.maxInt(usize);
    return at_a < at_b;
}

/// The expression called `name` among `expressions`.
pub fn findExpression(expressions: []const Expression, name: []const u8) ?usize {
    for (expressions, 0..) |held, at| if (std.mem.eql(u8, held.name, name)) return at;
    return null;
}

fn overrideOf(given: json.Value) Override {
    const text = given.asString() orelse return .none;
    return std.meta.stringToEnum(Override, text) orelse .none;
}

/// Up to three numbers of an array, the rest `default`'s.
fn three(given: json.Value, default: [3]f32) [3]f32 {
    const held = four(given, .{ default[0], default[1], default[2], 0 });
    return .{ held[0], held[1], held[2] };
}

/// A 0.x vector - `{ "x", "y", "z" }`, in Unity's space - in the model's:
/// its z turned round, as the model's front is Unity's back.
fn xyzZero(given: json.Value, default: [3]f32) [3]f32 {
    if (given == .null) return default;
    return .{
        given.get("x").asFloat(f32) orelse default[0],
        given.get("y").asFloat(f32) orelse default[1],
        -(given.get("z").asFloat(f32) orelse -default[2]),
    };
}

/// Up to four numbers of an array, the rest `default`'s.
fn four(given: json.Value, default: [4]f32) [4]f32 {
    var out = default;
    for (given.items(), 0..) |item, at| {
        if (at >= 4) break;
        out[at] = item.asFloat(f32) orelse out[at];
    }
    return out;
}

/// 0.x's preset names, as 1.0's: `joy` is `happy`, `a` is `aa`.
fn presetZero(name: []const u8) ?Preset {
    const table = [_]struct { []const u8, Preset }{
        .{ "joy", .happy },        .{ "angry", .angry },          .{ "sorrow", .sad },        .{ "fun", .relaxed },
        .{ "a", .aa },             .{ "i", .ih },                 .{ "u", .ou },              .{ "e", .ee },
        .{ "o", .oh },             .{ "blink", .blink },          .{ "blink_l", .blink_left }, .{ "blink_r", .blink_right },
        .{ "lookup", .look_up },   .{ "lookdown", .look_down },   .{ "lookleft", .look_left }, .{ "lookright", .look_right },
        .{ "neutral", .neutral },
    };
    for (table) |pair| if (std.ascii.eqlIgnoreCase(name, pair[0])) return pair[1];
    return null;
}

/// Whether a 0.x map's curve - two keys of a time, a value and two slopes -
/// is the straight line from nought to one.
fn straight(curve: json.Value) bool {
    const line = [_]f32{ 0, 0, 0, 1, 1, 1, 1, 0 };
    const items = curve.items();
    if (items.len != line.len) return false;
    for (items, line) |item, want| {
        const held = item.asFloat(f32) orelse return false;
        if (@abs(held - want) > 1e-3) return false;
    }
    return true;
}

/// 0.x's name for who sees a mesh, as 1.0's.
fn flagZero(name: []const u8) ?FirstPersonKind {
    const table = [_]struct { []const u8, FirstPersonKind }{
        .{ "Auto", .auto },                         .{ "Both", .both },
        .{ "ThirdPersonOnly", .third_person_only }, .{ "FirstPersonOnly", .first_person_only },
    };
    for (table) |pair| if (std.mem.eql(u8, name, pair[0])) return pair[1];
    return null;
}

/// 0.x's material property for a colour, as 1.0's.
fn colorZero(property: []const u8) ?ColorKind {
    const table = [_]struct { []const u8, ColorKind }{
        .{ "_Color", .color },         .{ "_EmissionColor", .emission_color }, .{ "_ShadeColor", .shade_color },
        .{ "_RimColor", .rim_color },  .{ "_OutlineColor", .outline_color },
    };
    for (table) |pair| if (std.mem.eql(u8, property, pair[0])) return pair[1];
    return null;
}

/// The first of the model's materials called `name`, as the file names it.
fn materialNamed(model: *const gltf.Model, name: []const u8) ?u32 {
    for (model.doc.materials, 0..) |held, at| if (std.mem.eql(u8, held.name, name)) return @intCast(at);
    return null;
}

/// 0.x's name for a bone. Its thumb's three bones are one further out than
/// 1.0's: its first is 1.0's metacarpal.
fn boneZero(name: []const u8) ?HumanBone {
    const moved = [_]struct { []const u8, HumanBone }{
        .{ "leftThumbProximal", .left_thumb_metacarpal },
        .{ "leftThumbIntermediate", .left_thumb_proximal },
        .{ "rightThumbProximal", .right_thumb_metacarpal },
        .{ "rightThumbIntermediate", .right_thumb_proximal },
    };
    for (moved) |pair| if (std.mem.eql(u8, name, pair[0])) return pair[1];
    if (std.mem.endsWith(u8, name, "ThumbMetacarpal")) return null;
    return spelled(HumanBone, name);
}

/// Each node's parent, the first that lists it, as `models.zig` takes it;
/// null for a root. The caller's.
fn parentsOf(gpa: Allocator, model: *const gltf.Model) Allocator.Error![]?u32 {
    const parents = try gpa.alloc(?u32, model.nodes.len);
    @memset(parents, null);
    for (model.nodes, 0..) |node, at| {
        for (node.children) |child| if (child < parents.len and parents[child] == null) {
            parents[child] = @intCast(at);
        };
    }
    return parents;
}

/// Whether the node `at` is somewhere under `above`.
pub fn isUnder(parents: []const ?u32, at: u32, above: u32) bool {
    var up = parents[at];
    var steps: usize = 0;
    while (up) |held| : (steps += 1) {
        if (held == above) return true;
        // A loop of nodes is under nothing.
        if (steps > parents.len) return false;
        up = parents[held];
    }
    return false;
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// A person of twenty nodes: the bones VRM asks for, a neck and a chest,
/// and a left thumb of three.
const person_nodes =
    \\"nodes": [
    \\  { "name": "Hips", "children": [1, 11, 14] }, { "name": "Spine", "children": [2] }, { "name": "Chest", "children": [3, 5, 8] },
    \\  { "name": "Neck", "children": [4] }, { "name": "Head" },
    \\  { "name": "LeftUpperArm", "children": [6] }, { "name": "LeftLowerArm", "children": [7] }, { "name": "LeftHand", "children": [17] },
    \\  { "name": "RightUpperArm", "children": [9] }, { "name": "RightLowerArm", "children": [10] }, { "name": "RightHand" },
    \\  { "name": "LeftUpperLeg", "children": [12] }, { "name": "LeftLowerLeg", "children": [13] }, { "name": "LeftFoot" },
    \\  { "name": "RightUpperLeg", "children": [15] }, { "name": "RightLowerLeg", "children": [16] }, { "name": "RightFoot" },
    \\  { "name": "LeftThumb1", "children": [18] }, { "name": "LeftThumb2", "children": [19] }, { "name": "LeftThumb3" }
    \\]
;

/// The nodes of `person_nodes` as their bones, by 1.0's names but for the
/// thumb's.
const person_bones =
    \\"hips": { "node": 0 }, "spine": { "node": 1 }, "chest": { "node": 2 }, "neck": { "node": 3 }, "head": { "node": 4 },
    \\"leftUpperArm": { "node": 5 }, "leftLowerArm": { "node": 6 }, "leftHand": { "node": 7 },
    \\"rightUpperArm": { "node": 8 }, "rightLowerArm": { "node": 9 }, "rightHand": { "node": 10 },
    \\"leftUpperLeg": { "node": 11 }, "leftLowerLeg": { "node": 12 }, "leftFoot": { "node": 13 },
    \\"rightUpperLeg": { "node": 14 }, "rightLowerLeg": { "node": 15 }, "rightFoot": { "node": 16 }
;

/// The avatar of a glTF document.
fn avatarOf(text: []const u8) !?Avatar {
    var model = try gltf.parse(testing.allocator, text, null);
    defer model.deinit();
    return read(testing.allocator, &model);
}

fn hasNote(avatar: Avatar, part: []const u8) bool {
    for (avatar.notes.items) |line| if (std.mem.find(u8, line, part) != null) return true;
    return false;
}

test "a glTF with no VRM in its extensions is no avatar" {
    try testing.expect(try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, \"extensions\": { \"KHR_lights_punctual\": { \"lights\": [] } } }") == null);
    try testing.expect(try avatarOf("{ \"asset\": { \"version\": \"2.0\" } }") == null);
}

test "a VRM 1.0's meta and bones are read as the file says them, each permission and picture" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, \"images\": [{ \"uri\": \"face.png\" }], " ++ person_nodes ++
        \\, "extensions": { "VRMC_vrm": { "specVersion": "1.0",
        \\  "meta": { "name": "Doll", "version": "2", "authors": ["Ada", "Bo"], "copyrightInformation": "(c) Ada", "contactInformation": "ada@example.com",
        \\    "references": ["https://example.com/doll"], "thirdPartyLicenses": "fonts: OFL", "thumbnailImage": 0,
        \\    "licenseUrl": "https://vrm.dev/licenses/1.0/", "otherLicenseUrl": "https://example.com/more",
        \\    "avatarPermission": "onlySeparatelyLicensedPerson", "allowExcessivelyViolentUsage": true, "allowExcessivelySexualUsage": false,
        \\    "commercialUsage": "corporation", "allowPoliticalOrReligiousUsage": true, "allowAntisocialOrHateUsage": false,
        \\    "creditNotation": "unnecessary", "allowRedistribution": true, "modification": "allowModification" },
        \\  "humanoid": { "humanBones": {
    ++ person_bones ++
        \\, "leftThumbMetacarpal": { "node": 17 }, "leftThumbProximal": { "node": 18 }, "leftThumbDistal": { "node": 19 } } } } } }
    )).?;
    defer avatar.deinit();
    try testing.expectEqual(Version.vrm1, avatar.version);
    try testing.expectEqualStrings("1.0", avatar.spec_version);
    try testing.expectEqual(@as(usize, 0), avatar.notes.items.len);

    const meta = avatar.meta;
    try testing.expectEqualStrings("Doll", meta.name);
    try testing.expectEqualStrings("2", meta.version);
    try testing.expectEqual(@as(usize, 2), meta.authors.len);
    try testing.expectEqualStrings("Bo", meta.authors[1]);
    try testing.expectEqualStrings("(c) Ada", meta.copyright);
    try testing.expectEqualStrings("ada@example.com", meta.contact);
    try testing.expectEqualStrings("https://example.com/doll", meta.references[0]);
    try testing.expectEqualStrings("fonts: OFL", meta.third_party_licenses);
    try testing.expectEqual(@as(?u32, 0), meta.thumbnail);
    try testing.expectEqualStrings("https://vrm.dev/licenses/1.0/", meta.license_url);
    try testing.expectEqualStrings("https://example.com/more", meta.other_license_url);
    try testing.expect(meta.avatar_permission.eql(.only_separately_licensed_person));
    try testing.expect(meta.allow_excessively_violent_usage.eql(true));
    try testing.expect(meta.allow_excessively_sexual_usage.eql(false));
    try testing.expect(meta.commercial_usage.eql(.corporation));
    try testing.expect(meta.allow_political_or_religious_usage.eql(true));
    try testing.expect(meta.allow_antisocial_or_hate_usage.eql(false));
    try testing.expect(meta.credit_notation.eql(.unnecessary));
    try testing.expect(meta.allow_redistribution.eql(true));
    try testing.expect(meta.modification.eql(.allow_modification));

    const bones = avatar.humanoid;
    try testing.expectEqual(@as(?u32, 0), bones.node(.hips));
    try testing.expectEqual(@as(?u32, 5), bones.node(.left_upper_arm));
    try testing.expectEqual(@as(?u32, 17), bones.node(.left_thumb_metacarpal));
    try testing.expectEqual(@as(?u32, 19), bones.node(.left_thumb_distal));
    try testing.expect(bones.node(.upper_chest) == null);
    try testing.expect(bones.node(.jaw) == null);
    try testing.expectEqualStrings("leftThumbMetacarpal", spelling(HumanBone.left_thumb_metacarpal));
}

test "a VRM 1.0's meta that leaves its permissions out allows the least, and one it spells wrong allows nothing" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, " ++ person_nodes ++
        \\, "extensions": { "VRMC_vrm": { "specVersion": "1.0",
        \\  "meta": { "commercialUsage": "anyone", "allowRedistribution": "yes", "modification": 2, "thumbnailImage": 4 },
        \\  "humanoid": { "humanBones": {
    ++ person_bones ++
        \\ } } } } }
    )).?;
    defer avatar.deinit();
    const meta = avatar.meta;
    try testing.expect(meta.avatar_permission.eql(.only_author));
    try testing.expect(meta.allow_excessively_violent_usage.eql(false));
    try testing.expect(meta.allow_political_or_religious_usage.eql(false));
    try testing.expect(meta.credit_notation.eql(.required));
    try testing.expectEqualStrings("anyone", meta.commercial_usage.unknown);
    try testing.expect(!meta.commercial_usage.eql(.personal_non_profit));
    try testing.expectEqualStrings("yes", meta.allow_redistribution.unknown);
    try testing.expectEqualStrings("2", meta.modification.unknown);
    try testing.expect(meta.thumbnail == null);
    // What 1.0 asks a meta for, and a picture that is not there.
    try testing.expect(hasNote(avatar, "no name"));
    try testing.expect(hasNote(avatar, "no author"));
    try testing.expect(hasNote(avatar, "no licence"));
    try testing.expect(hasNote(avatar, "picture is 4"));
    try testing.expectEqual(@as(usize, 4), avatar.notes.items.len);

    // Copied, its words are its own: not the avatar's that is let go of.
    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const kept = try meta.dupe(arena.allocator());
    try testing.expect(kept.commercial_usage.unknown.ptr != meta.commercial_usage.unknown.ptr);
    try testing.expectEqualStrings("anyone", kept.commercial_usage.unknown);
    try testing.expectEqualStrings("2", kept.modification.unknown);
    try testing.expect(kept.credit_notation.eql(.required));
}

test "a VRM 0.x's meta is read as 1.0's, its licence's name as what the licence allows" {
    const Case = struct {
        licence: []const u8,
        commercial: []const u8 = "Allow",
        credit: CreditNotation,
        redistribution: ?bool,
        modification: ?Modification,
        commercial_usage: CommercialUsage,
    };
    const cases = [_]Case{
        .{ .licence = "Redistribution_Prohibited", .credit = .required, .redistribution = false, .modification = .prohibited, .commercial_usage = .personal_profit },
        .{ .licence = "CC0", .credit = .unnecessary, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_profit },
        .{ .licence = "CC_BY", .credit = .required, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_profit },
        .{ .licence = "CC_BY_NC", .credit = .required, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_non_profit },
        .{ .licence = "CC_BY_SA", .credit = .required, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_profit },
        .{ .licence = "CC_BY_NC_SA", .credit = .required, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_non_profit },
        .{ .licence = "CC_BY_ND", .credit = .required, .redistribution = true, .modification = .prohibited, .commercial_usage = .personal_profit },
        .{ .licence = "CC_BY_NC_ND", .credit = .required, .redistribution = true, .modification = .prohibited, .commercial_usage = .personal_non_profit },
        .{ .licence = "CC_BY", .commercial = "Disallow", .credit = .required, .redistribution = true, .modification = .allow_modification_redistribution, .commercial_usage = .personal_non_profit },
        // Another's licence is on a page of its own: what it allows is not known here.
        .{ .licence = "Other", .credit = .required, .redistribution = null, .modification = null, .commercial_usage = .personal_profit },
        .{ .licence = "MIT", .credit = .required, .redistribution = null, .modification = null, .commercial_usage = .personal_profit },
    };
    for (cases) |case| {
        const text = try std.fmt.allocPrint(testing.allocator, "{{ \"asset\": {{ \"version\": \"2.0\" }}, \"extensions\": {{ \"VRM\": {{ \"meta\": {{ \"licenseName\": \"{s}\", \"commercialUssageName\": \"{s}\" }} }} }} }}", .{ case.licence, case.commercial });
        defer testing.allocator.free(text);
        var avatar = (try avatarOf(text)).?;
        defer avatar.deinit();
        const meta = avatar.meta;
        errdefer std.debug.print("licence {s}, commercial {s}\n", .{ case.licence, case.commercial });
        try testing.expectEqualStrings(case.licence, meta.license_name);
        try testing.expect(meta.credit_notation.eql(case.credit));
        try testing.expect(meta.commercial_usage.eql(case.commercial_usage));
        if (case.redistribution) |held| try testing.expect(meta.allow_redistribution.eql(held)) else try testing.expectEqualStrings(case.licence, meta.allow_redistribution.unknown);
        if (case.modification) |held| try testing.expect(meta.modification.eql(held)) else try testing.expectEqualStrings(case.licence, meta.modification.unknown);
        // 0.x says nothing of these.
        try testing.expect(meta.allow_political_or_religious_usage == .unsaid);
        try testing.expect(meta.allow_antisocial_or_hate_usage == .unsaid);
    }
}

test "a VRM 0.x's names, people, picture and thumb are read as 1.0's" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, \"images\": [{ \"uri\": \"a.png\" }, { \"uri\": \"face.png\" }], \"textures\": [{ \"source\": 1 }], " ++ person_nodes ++
        \\, "extensions": { "VRM": { "specVersion": "0.0", "exporterVersion": "UniVRM-0.99",
        \\  "meta": { "title": "Doll", "version": "1", "author": "Ada", "contactInformation": "@ada", "reference": "Bo's", "texture": 0,
        \\    "allowedUserName": "Everyone", "violentUssageName": "Allow", "sexualUssageName": "Maybe", "commercialUssageName": "Allow",
        \\    "otherPermissionUrl": "https://example.com/terms", "licenseName": "CC_BY", "otherLicenseUrl": "" },
        \\  "humanoid": { "humanBones": [
        \\    { "bone": "hips", "node": 0 }, { "bone": "spine", "node": 1 }, { "bone": "chest", "node": 2 }, { "bone": "neck", "node": 3 }, { "bone": "head", "node": 4 },
        \\    { "bone": "leftUpperArm", "node": 5 }, { "bone": "leftLowerArm", "node": 6 }, { "bone": "leftHand", "node": 7 },
        \\    { "bone": "rightUpperArm", "node": 8 }, { "bone": "rightLowerArm", "node": 9 }, { "bone": "rightHand", "node": 10 },
        \\    { "bone": "leftUpperLeg", "node": 11 }, { "bone": "leftLowerLeg", "node": 12 }, { "bone": "leftFoot", "node": 13 },
        \\    { "bone": "rightUpperLeg", "node": 14 }, { "bone": "rightLowerLeg", "node": 15 }, { "bone": "rightFoot", "node": 16 },
        \\    { "bone": "leftThumbProximal", "node": 17, "useDefaultValues": true }, { "bone": "leftThumbIntermediate", "node": 18 }, { "bone": "leftThumbDistal", "node": 19 } ] } } } }
    )).?;
    defer avatar.deinit();
    try testing.expectEqual(Version.vrm0, avatar.version);
    try testing.expectEqualStrings("0.0", avatar.spec_version);
    try testing.expectEqualStrings("UniVRM-0.99", avatar.exporter);
    try testing.expectEqual(@as(usize, 0), avatar.notes.items.len);

    const meta = avatar.meta;
    try testing.expectEqualStrings("Doll", meta.name);
    try testing.expectEqualStrings("Ada", meta.authors[0]);
    try testing.expectEqualStrings("Bo's", meta.references[0]);
    try testing.expectEqualStrings("@ada", meta.contact);
    // Its texture, as the picture the texture shows.
    try testing.expectEqual(@as(?u32, 1), meta.thumbnail);
    try testing.expectEqualStrings("https://example.com/terms", meta.other_permission_url);
    try testing.expect(meta.avatar_permission.eql(.everyone));
    try testing.expect(meta.allow_excessively_violent_usage.eql(true));
    try testing.expectEqualStrings("Maybe", meta.allow_excessively_sexual_usage.unknown);
    try testing.expect(meta.commercial_usage.eql(.personal_profit));
    var arena: std.heap.ArenaAllocator = .init(testing.allocator);
    defer arena.deinit();
    const kept = try meta.dupe(arena.allocator());
    try testing.expect(kept.authors.ptr != meta.authors.ptr and kept.authors[0].ptr != meta.authors[0].ptr);
    try testing.expectEqualStrings("Ada", kept.authors[0]);
    try testing.expectEqualStrings("Bo's", kept.references[0]);
    try testing.expectEqualStrings("Doll", kept.name);
    try testing.expectEqualStrings("Maybe", kept.allow_excessively_sexual_usage.unknown);
    // As words: the value's name, what the file spelled, nothing unsaid.
    try testing.expectEqualStrings("personal_profit", meta.commercial_usage.text());
    try testing.expectEqualStrings("true", meta.allow_excessively_violent_usage.text());
    try testing.expectEqualStrings("Maybe", meta.allow_excessively_sexual_usage.text());
    try testing.expectEqualStrings("", meta.allow_political_or_religious_usage.text());
    try testing.expectEqualStrings("everyone", meta.permission("avatar_permission").?);
    try testing.expect(meta.permission("name") == null);

    // The thumb's first bone is 1.0's metacarpal.
    const bones = avatar.humanoid;
    try testing.expectEqual(@as(?u32, 17), bones.node(.left_thumb_metacarpal));
    try testing.expectEqual(@as(?u32, 18), bones.node(.left_thumb_proximal));
    try testing.expectEqual(@as(?u32, 19), bones.node(.left_thumb_distal));

    // A 0.x with nothing of its meta allows the least; one without a chest
    // or a neck lacks what 0.x, unlike 1.0, asks for.
    var bare = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, \"extensions\": { \"VRM\": { \"humanoid\": { \"humanBones\": [{ \"bone\": \"leftThumbMetacarpal\", \"node\": 0 }] } } } }")).?;
    defer bare.deinit();
    try testing.expect(bare.meta.avatar_permission.eql(.only_author));
    try testing.expect(bare.meta.allow_redistribution.eql(false));
    try testing.expect(bare.meta.modification.eql(.prohibited));
    try testing.expect(bare.meta.commercial_usage.eql(.personal_non_profit));
    try testing.expect(hasNote(bare, "leftThumbMetacarpal is not a bone VRM 0.x has"));
    try testing.expect(hasNote(bare, "no chest, which VRM 0.x asks for"));
    try testing.expect(hasNote(bare, "no neck, which VRM 0.x asks for"));
    try testing.expect(hasNote(bare, "no hips, which VRM 0.x asks for"));
}

test "bones that do not hold are said, and the avatar is read all the same" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, " ++ person_nodes ++
        \\, "extensions": { "VRMC_vrm": { "specVersion": "1.0",
        \\  "meta": { "name": "Doll", "authors": ["Ada"], "licenseUrl": "https://vrm.dev/licenses/1.0/" },
        \\  "humanoid": { "humanBones": { "hips": { "node": 0 }, "spine": { "node": 2 }, "chest": { "node": 1 },
        \\    "head": { "node": 99 }, "neck": { "node": 0 }, "tail": { "node": 4 }, "jaw": { "node": "four" } } } } } }
    )).?;
    defer avatar.deinit();
    const bones = avatar.humanoid;
    try testing.expectEqual(@as(?u32, 0), bones.node(.hips));
    try testing.expectEqual(@as(?u32, 1), bones.node(.chest));
    try testing.expect(bones.node(.head) == null);
    try testing.expect(bones.node(.neck) == null);
    try testing.expect(hasNote(avatar, "the bone chest is not under spine"));
    try testing.expect(hasNote(avatar, "the bone head is the node 99, and the model has 20"));
    try testing.expect(hasNote(avatar, "the node 0 is hips and neck"));
    try testing.expect(hasNote(avatar, "tail is not a bone VRM 1.0 has"));
    try testing.expect(hasNote(avatar, "the bone jaw is \"four\", which is no node"));
    try testing.expect(hasNote(avatar, "the avatar has no head, which VRM 1.0 asks for"));
    try testing.expect(hasNote(avatar, "the avatar has no leftUpperLeg"));
    // 1.0 asks for no chest or neck.
    try testing.expect(!hasNote(avatar, "no neck"));
}

test "a VRM 1.0's expressions are read, its presets first and then its own, and binds that do not hold are said" {
    var avatar = (try avatarOf(
        \\{ "asset": { "version": "2.0" }, "materials": [{ "name": "Skin" }, { "name": "Eyes" }],
        \\  "meshes": [{ "primitives": [] }, { "primitives": [] }],
        \\  "nodes": [{ "name": "Body", "mesh": 0 }, { "name": "Face", "mesh": 1 }],
        \\  "extensions": { "VRMC_vrm": { "specVersion": "1.0", "expressions": {
        \\    "preset": {
        \\      "blinkLeft": { "isBinary": true, "morphTargetBinds": [{ "node": 1, "index": 2, "weight": 1 }] },
        \\      "happy": { "overrideBlink": "block", "overrideMouth": "blend",
        \\        "morphTargetBinds": [{ "node": 1, "index": 0, "weight": 0.5 }, { "node": 9, "index": 0, "weight": 1 }],
        \\        "materialColorBinds": [{ "material": 1, "type": "emissionColor", "targetValue": [1, 0.5, 0, 1] }, { "material": 0, "type": "glow", "targetValue": [1, 1, 1, 1] }],
        \\        "textureTransformBinds": [{ "material": 1, "scale": [0.5, 0.5], "offset": [0.25, 0] }, { "material": 7 }] },
        \\      "aa": { "morphTargetBinds": [{ "node": 1, "index": 1, "weight": 2 }] },
        \\      "wink": {} },
        \\    "custom": {
        \\      "Smirk": { "overrideLookAt": "blend", "morphTargetBinds": [{ "node": 0, "index": 3, "weight": 0.75 }] },
        \\      "aa": {} } } } } }
    )).?;
    defer avatar.deinit();
    const expressions = avatar.expressions;
    try testing.expectEqual(@as(usize, 4), expressions.len);
    // The presets in VRM's order, whatever the file's.
    try testing.expectEqualStrings("happy", expressions[0].name);
    try testing.expectEqualStrings("aa", expressions[1].name);
    try testing.expectEqualStrings("blinkLeft", expressions[2].name);
    try testing.expectEqualStrings("Smirk", expressions[3].name);
    try testing.expectEqual(@as(?Preset, .blink_left), expressions[2].preset);
    try testing.expectEqual(@as(?Preset, null), expressions[3].preset);
    try testing.expectEqual(@as(?usize, 3), findExpression(expressions, "Smirk"));

    const happy = expressions[0];
    try testing.expect(!happy.binary);
    try testing.expectEqual(Override.block, happy.override_blink);
    try testing.expectEqual(Override.none, happy.override_look_at);
    try testing.expectEqual(Override.blend, happy.override_mouth);
    try testing.expectEqual(@as(usize, 1), happy.morphs.len);
    try testing.expectEqual(MorphBind{ .node = 1, .index = 0, .weight = 0.5 }, happy.morphs[0]);
    try testing.expectEqual(@as(usize, 1), happy.colors.len);
    try testing.expectEqual(ColorBind{ .material = 1, .kind = .emission_color, .value = .{ 1, 0.5, 0, 1 } }, happy.colors[0]);
    try testing.expectEqual(@as(usize, 1), happy.textures.len);
    try testing.expectEqual(TextureBind{ .material = 1, .scale = .{ 0.5, 0.5 }, .offset = .{ 0.25, 0 } }, happy.textures[0]);

    // A weight is nought to one.
    try testing.expectEqual(@as(f32, 1), expressions[1].morphs[0].weight);
    try testing.expect(expressions[2].binary);
    try testing.expectEqual(Override.blend, expressions[3].override_look_at);

    try testing.expect(hasNote(avatar, "wink is not an expression VRM 1.0 has"));
    try testing.expect(hasNote(avatar, "the expression happy binds the node 9, and the model has 2"));
    try testing.expect(hasNote(avatar, "the expression happy changes a colour that is \"glow\""));
    try testing.expect(hasNote(avatar, "the expression happy changes the material 7, and the model has 2"));
    try testing.expect(hasNote(avatar, "the expression aa is given twice"));
}

test "a VRM 0.x's blend shapes are read as 1.0's expressions, each mesh's morph on each node that draws it" {
    var avatar = (try avatarOf(
        \\{ "asset": { "version": "2.0" }, "materials": [{ "name": "Skin" }, { "name": "Face_MToon" }],
        \\  "meshes": [{ "primitives": [] }, { "primitives": [] }],
        \\  "nodes": [{ "name": "Body", "mesh": 0 }, { "name": "Face", "mesh": 1 }, { "name": "Face too", "mesh": 1 }],
        \\  "extensions": { "VRM": { "specVersion": "0.0", "blendShapeMaster": { "blendShapeGroups": [
        \\    { "name": "Joy", "presetName": "joy", "binds": [{ "mesh": 1, "index": 4, "weight": 100 }] },
        \\    { "name": "A", "presetName": "a", "binds": [{ "mesh": 1, "index": 0, "weight": 50 }, { "mesh": 5, "index": 0, "weight": 100 }] },
        \\    { "name": "Blink_L", "presetName": "Blink_L", "isBinary": true, "binds": [{ "mesh": 0, "index": 1, "weight": 100 }] },
        \\    { "name": "Cheeks", "presetName": "unknown", "materialValues": [
        \\      { "materialName": "Face_MToon", "propertyName": "_Color", "targetValue": [1, 0.5, 0, 1] },
        \\      { "materialName": "Face_MToon", "propertyName": "_MainTex_ST", "targetValue": [0.5, 0.5, 0.25, 0.125] },
        \\      { "materialName": "Face_MToon", "propertyName": "_Glossiness", "targetValue": [1, 0, 0, 0] },
        \\      { "materialName": "Hair", "propertyName": "_Color", "targetValue": [1, 1, 1, 1] } ] },
        \\    { "name": "Neutral", "presetName": "neutral" },
        \\    { "name": "Cheeks", "presetName": "unknown" } ] } } } }
    )).?;
    defer avatar.deinit();
    const expressions = avatar.expressions;
    try testing.expectEqual(@as(usize, 5), expressions.len);
    // By 1.0's names: joy is happy, a is aa.
    for ([_][]const u8{ "happy", "aa", "blinkLeft", "neutral", "Cheeks" }, expressions) |name, held| try testing.expectEqualStrings(name, held.name);

    // A weight out of a hundred, on each node that draws the mesh.
    const happy = expressions[0];
    try testing.expectEqual(@as(?Preset, .happy), happy.preset);
    try testing.expectEqual(@as(usize, 2), happy.morphs.len);
    try testing.expectEqual(MorphBind{ .node = 1, .index = 4, .weight = 1 }, happy.morphs[0]);
    try testing.expectEqual(MorphBind{ .node = 2, .index = 4, .weight = 1 }, happy.morphs[1]);
    try testing.expectEqual(@as(f32, 0.5), expressions[1].morphs[0].weight);
    try testing.expect(expressions[2].binary);
    try testing.expectEqual(@as(usize, 0), expressions[3].morphs.len);

    // Its colour made linear; its picture's offset from Unity's bottom to
    // glTF's top.
    const cheeks = expressions[4];
    try testing.expectEqual(@as(?Preset, null), cheeks.preset);
    try testing.expectEqual(@as(usize, 1), cheeks.colors.len);
    try testing.expectEqual(@as(u32, 1), cheeks.colors[0].material);
    try testing.expectEqual(ColorKind.color, cheeks.colors[0].kind);
    try testing.expectApproxEqAbs(@as(f32, 1), cheeks.colors[0].value[0], 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0.214), cheeks.colors[0].value[1], 1e-3);
    try testing.expectEqual(@as(f32, 0), cheeks.colors[0].value[2]);
    try testing.expectEqual(TextureBind{ .material = 1, .scale = .{ 0.5, 0.5 }, .offset = .{ 0.25, 0.375 } }, cheeks.textures[0]);

    try testing.expect(hasNote(avatar, "the expression aa binds a morph of the mesh 5, and the model has 2"));
    try testing.expect(hasNote(avatar, "the expression Cheeks changes _Glossiness, which VRM 1.0 has not"));
    try testing.expect(hasNote(avatar, "the expression Cheeks changes the material Hair, which the model has not"));
    try testing.expect(hasNote(avatar, "the expression Cheeks is given twice"));
}

test "a VRM 1.0's look and first person are read, an expression's maps going as far as one where they say nothing" {
    var avatar = (try avatarOf(
        \\{ "asset": { "version": "2.0" }, "meshes": [{ "primitives": [] }, { "primitives": [] }],
        \\  "nodes": [{ "name": "Body", "mesh": 0 }, { "name": "Face", "mesh": 1 }, { "name": "Hair", "mesh": 1 }],
        \\  "extensions": { "VRMC_vrm": { "specVersion": "1.0",
        \\    "lookAt": { "type": "expression", "offsetFromHeadBone": [0, 0.07, 0.02],
        \\      "rangeMapHorizontalInner": { "inputMaxValue": 45, "outputScale": 0.5 },
        \\      "rangeMapHorizontalOuter": { "inputMaxValue": 0 },
        \\      "rangeMapVerticalUp": { "outputScale": 0.75 } },
        \\    "firstPerson": { "meshAnnotations": [
        \\      { "node": 0, "type": "both" }, { "node": 1, "type": "thirdPersonOnly" }, { "node": 9, "type": "both" },
        \\      { "node": 0, "type": "firstPersonOnly" }, { "node": 2, "type": "sometimes" } ] } } } }
    )).?;
    defer avatar.deinit();
    const look = avatar.look_at;
    try testing.expectEqual(LookAtKind.expression, look.kind);
    try testing.expectEqual([3]f32{ 0, 0.07, 0.02 }, look.offset);
    try testing.expectEqual(RangeMap{ .input_max = 45, .output_scale = 0.5 }, look.horizontal_inner);
    // One that ends at nought ends at ninety; one that says nothing goes
    // as far as a weight of one.
    try testing.expectEqual(RangeMap{ .input_max = 90, .output_scale = 1 }, look.horizontal_outer);
    try testing.expectEqual(RangeMap{ .input_max = 90, .output_scale = 1 }, look.vertical_down);
    try testing.expectEqual(RangeMap{ .input_max = 90, .output_scale = 0.75 }, look.vertical_up);
    // Half as far off goes half as far, and further than the end no further.
    try testing.expectApproxEqAbs(@as(f32, 0.25), look.horizontal_inner.map(22.5), 1e-6);
    try testing.expectEqual(@as(f32, 0.5), look.horizontal_inner.map(80));
    try testing.expectEqual([3]f32{ 0, 0, 1 }, avatar.front());

    try testing.expectEqual(@as(usize, 3), avatar.first_person.len);
    try testing.expectEqual(FirstPersonKind.both, avatar.firstPersonOf(0));
    try testing.expectEqual(FirstPersonKind.third_person_only, avatar.firstPersonOf(1));
    try testing.expectEqual(FirstPersonKind.auto, avatar.firstPersonOf(2));
    try testing.expect(hasNote(avatar, "the look's horizontal outer map ends at 0 degrees"));
    try testing.expect(hasNote(avatar, "a first person's mesh is the node 9, and the model has 3"));
    try testing.expect(hasNote(avatar, "who sees the mesh of the node 0 is given twice"));
    try testing.expect(hasNote(avatar, "the node 2 is seen as sometimes"));

    // One that says nothing of either looks by its bones, ten degrees at
    // most each way, from a little above its head.
    var plain = (try avatarOf(
        \\{ "asset": { "version": "2.0" }, "extensions": { "VRMC_vrm": { "specVersion": "1.0" } } }
    )).?;
    defer plain.deinit();
    try testing.expectEqual(LookAt{}, plain.look_at);
    try testing.expectEqual(@as(usize, 0), plain.first_person.len);
}

test "a VRM 0.x's first person is read as 1.0's look and meshes, its offset turned out of Unity's space" {
    var avatar = (try avatarOf(
        \\{ "asset": { "version": "2.0" }, "meshes": [{ "primitives": [] }, { "primitives": [] }],
        \\  "nodes": [{ "name": "Body", "mesh": 0 }, { "name": "Face", "mesh": 1 }, { "name": "Face too", "mesh": 1 }, { "name": "Head" }],
        \\  "extensions": { "VRM": { "specVersion": "0.0",
        \\    "humanoid": { "humanBones": [{ "bone": "head", "node": 3 }] },
        \\    "firstPerson": { "firstPersonBone": 3, "firstPersonBoneOffset": { "x": 0.01, "y": 0.08, "z": 0.02 },
        \\      "lookAtTypeName": "Bone",
        \\      "lookAtHorizontalInner": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 8 },
        \\      "lookAtHorizontalOuter": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 12 },
        \\      "lookAtVerticalDown": { "curve": [0, 0, 0, 2, 1, 1, 0, 0], "xRange": 60, "yRange": 10 },
        \\      "lookAtVerticalUp": { "xRange": 90, "yRange": 10 },
        \\      "meshAnnotations": [{ "mesh": 0, "firstPersonFlag": "Both" }, { "mesh": 1, "firstPersonFlag": "ThirdPersonOnly" }, { "mesh": 4, "firstPersonFlag": "Auto" }] } } } }
    )).?;
    defer avatar.deinit();
    const look = avatar.look_at;
    try testing.expectEqual(LookAtKind.bone, look.kind);
    try testing.expectEqual([3]f32{ 0.01, 0.08, -0.02 }, look.offset);
    try testing.expectEqual(RangeMap{ .input_max = 90, .output_scale = 8 }, look.horizontal_inner);
    try testing.expectEqual(RangeMap{ .input_max = 90, .output_scale = 12 }, look.horizontal_outer);
    try testing.expectEqual(RangeMap{ .input_max = 60, .output_scale = 10 }, look.vertical_down);
    try testing.expectEqual([3]f32{ 0, 0, -1 }, avatar.front());
    // A mesh's on each node that draws it.
    try testing.expectEqual(FirstPersonKind.both, avatar.firstPersonOf(0));
    try testing.expectEqual(FirstPersonKind.third_person_only, avatar.firstPersonOf(1));
    try testing.expectEqual(FirstPersonKind.third_person_only, avatar.firstPersonOf(2));
    try testing.expect(hasNote(avatar, "the look's vertical down map is a curve"));
    try testing.expect(!hasNote(avatar, "horizontal inner map is a curve"));
    try testing.expect(hasNote(avatar, "a first person's mesh is the mesh 4, and the model has 2"));
    try testing.expect(!hasNote(avatar, "first person's bone"));
}

test "a VRM 1.0's springs are read: each joint swinging to the next, its colliders and their groups, and what does not hold said" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, " ++ person_nodes ++
        \\, "extensions": { "VRMC_vrm": { "specVersion": "1.0", "humanoid": { "humanBones": {
    ++ person_bones ++
        \\ } } },
        \\  "VRMC_springBone": { "specVersion": "1.0",
        \\    "colliders": [
        \\      { "node": 4, "shape": { "sphere": { "offset": [0, 0.1, 0], "radius": 0.2 } } },
        \\      { "node": 2, "shape": { "capsule": { "offset": [0, 0, 0], "radius": 0.1, "tail": [0, 0.3, 0] } } },
        \\      { "node": 99, "shape": { "sphere": { "radius": 1 } } },
        \\      { "node": 1, "shape": {} } ],
        \\    "colliderGroups": [{ "name": "Head", "colliders": [0] }, { "name": "Body", "colliders": [1, 2, 7] }],
        \\    "springs": [
        \\      { "name": "Arm", "center": 0, "colliderGroups": [0, 1, 5], "joints": [
        \\        { "node": 5, "hitRadius": 0.02, "stiffness": 0.5, "gravityPower": 1, "gravityDir": [1, 0, 0], "dragForce": 0.2 },
        \\        { "node": 6 }, { "node": 7 } ] },
        \\      { "name": "Hand", "joints": [{ "node": 7 }, { "node": 17 }, { "node": 18 }] },
        \\      { "name": "Again", "joints": [{ "node": 6 }, { "node": 7 }] },
        \\      { "name": "One", "joints": [{ "node": 10 }] } ] } } }
    )).?;
    defer avatar.deinit();

    try testing.expectEqual(@as(usize, 2), avatar.colliders.len);
    try testing.expectEqual(@as(u32, 4), avatar.colliders[0].node);
    try testing.expectEqual(@as(f32, 0.2), avatar.colliders[0].shape.sphere.radius);
    try testing.expectEqual([3]f32{ 0, 0.1, 0 }, avatar.colliders[0].shape.sphere.offset);
    try testing.expectEqual([3]f32{ 0, 0.3, 0 }, avatar.colliders[1].shape.capsule.tail);
    try testing.expectEqual(@as(usize, 2), avatar.collider_groups.len);
    try testing.expectEqualSlices(u32, &.{1}, avatar.collider_groups[1].colliders);
    try testing.expectEqualStrings("Body", avatar.collider_groups[1].name);

    try testing.expectEqual(@as(usize, 4), avatar.springs.len);
    const arm = avatar.springs[0];
    try testing.expectEqualStrings("Arm", arm.name);
    try testing.expectEqual(@as(?u32, 0), arm.center);
    try testing.expectEqualSlices(u32, &.{ 0, 1 }, arm.collider_groups);
    // Its last joint is its last tail.
    try testing.expectEqual(@as(usize, 2), arm.joints.len);
    try testing.expectEqual(SpringJoint{ .node = 5, .tail = 6, .hit_radius = 0.02, .stiffness = 0.5, .gravity_power = 1, .gravity_dir = .{ 1, 0, 0 }, .drag_force = 0.2 }, arm.joints[0]);
    // One that says nothing, as the spec has it.
    try testing.expectEqual(SpringJoint{ .node = 6, .tail = 7 }, arm.joints[1]);
    try testing.expectEqual(@as(?u32, null), avatar.springs[1].center);
    try testing.expectEqual(@as(usize, 2), avatar.springs[1].joints.len);
    try testing.expectEqual(@as(?u32, 17), avatar.springs[1].joints[0].tail);
    // A node swung twice is the first spring's.
    try testing.expectEqual(@as(usize, 0), avatar.springs[2].joints.len);
    try testing.expectEqual(@as(usize, 0), avatar.springs[3].joints.len);

    try testing.expect(hasNote(avatar, "the collider 2 is the node 99"));
    try testing.expect(hasNote(avatar, "the collider 3 is neither a sphere nor a capsule"));
    try testing.expect(hasNote(avatar, "the collider group Body names the collider 2, which is none"));
    try testing.expect(hasNote(avatar, "the collider group Body names the collider 7, which is none"));
    try testing.expect(hasNote(avatar, "the spring Arm names the collider group 5"));
    try testing.expect(hasNote(avatar, "the node 6 swings in the spring Again"));
    try testing.expect(hasNote(avatar, "the spring Again has no joint to swing"));
    try testing.expect(hasNote(avatar, "the spring One has no joint to swing"));
    // And the three of a meta it does not give.
    try testing.expectEqual(@as(usize, 11), avatar.notes.items.len);
}

test "a VRM 0.x's bone groups are springs: each bone it names and every one under it, swinging to its first child or past its end" {
    var avatar = (try avatarOf("{ \"asset\": { \"version\": \"2.0\" }, " ++ person_nodes ++
        \\, "extensions": { "VRM": { "specVersion": "0.0",
        \\  "humanoid": { "humanBones": [{ "bone": "hips", "node": 0 }] },
        \\  "secondaryAnimation": {
        \\    "boneGroups": [
        \\      { "comment": "Arms", "stiffiness": 0.7, "gravityPower": 0.5, "gravityDir": { "x": 0, "y": -1, "z": 1 }, "dragForce": 0.3,
        \\        "center": 0, "hitRadius": 0.05, "bones": [5], "colliderGroups": [0] },
        \\      { "comment": "Again", "center": -1, "bones": [6, 8] },
        \\      { "comment": "Body", "bones": [2] } ],
        \\    "colliderGroups": [{ "node": 4, "colliders": [
        \\      { "offset": { "x": 0.1, "y": 0.2, "z": 0.3 }, "radius": 0.15 }, { "offset": { "x": 0, "y": 0, "z": 0 }, "radius": 0.05 } ] }] } } } }
    )).?;
    defer avatar.deinit();

    // Two balls on the head, their offsets out of Unity's space.
    try testing.expectEqual(@as(usize, 2), avatar.colliders.len);
    try testing.expectEqual([3]f32{ 0.1, 0.2, -0.3 }, avatar.colliders[0].shape.sphere.offset);
    try testing.expectEqual(@as(f32, 0.15), avatar.colliders[0].shape.sphere.radius);
    try testing.expectEqualSlices(u32, &.{ 0, 1 }, avatar.collider_groups[0].colliders);

    // The arm and every bone under it, each to its first child, the last
    // thumb bone past its end.
    const arms = avatar.springs[0];
    try testing.expectEqualStrings("Arms", arms.name);
    try testing.expectEqual(@as(?u32, 0), arms.center);
    try testing.expectEqualSlices(u32, &.{0}, arms.collider_groups);
    try testing.expectEqual(@as(usize, 6), arms.joints.len);
    const nodes = [_]u32{ 5, 6, 7, 17, 18, 19 };
    const tails = [_]?u32{ 6, 7, 17, 18, 19, null };
    for (arms.joints, nodes, tails) |joint, node, tail| {
        try testing.expectEqual(node, joint.node);
        try testing.expectEqual(tail, joint.tail);
    }
    try testing.expectEqual(SpringJoint{ .node = 5, .tail = 6, .hit_radius = 0.05, .stiffness = 0.7, .gravity_power = 0.5, .gravity_dir = .{ 0, -1, -1 }, .drag_force = 0.3 }, arms.joints[0]);

    // A bone swung already is passed over; one that says nothing has 0.x's
    // defaults.
    try testing.expectEqual(@as(usize, 0), avatar.springs[1].joints.len);
    const right = avatar.springs[2];
    try testing.expectEqual(@as(?u32, null), right.center);
    try testing.expectEqual(SpringJoint{ .node = 8, .tail = 9, .hit_radius = 0.02, .drag_force = 0.4 }, right.joints[0]);
    try testing.expectEqual(@as(usize, 3), right.joints.len);
    // Under the chest, each child after the one before it: what swings
    // already is left to the group that swings it.
    const body = avatar.springs[3];
    try testing.expectEqual(@as(usize, 3), body.joints.len);
    try testing.expectEqual(@as(?u32, 3), body.joints[0].tail);
    try testing.expectEqual(@as(u32, 4), body.joints[2].node);
    try testing.expectEqual(@as(?u32, null), body.joints[2].tail);
    try testing.expect(hasNote(avatar, "the node 6 swings in the bone group Again"));
    try testing.expect(hasNote(avatar, "the node 5 swings in the bone group Body"));
    try testing.expect(hasNote(avatar, "the node 8 swings in the bone group Body"));
}

test "a VRM file named by FLUXION_TEST_VRM is an avatar with every bone VRM asks for, and nothing to say of it" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, which VRM's validator passes, or the
    // test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 30));
    defer testing.allocator.free(bytes);
    var avatar = (try fromBytes(testing.allocator, bytes)) orelse return error.TestUnexpectedResult;
    defer avatar.deinit();
    for (avatar.notes.items) |line| std.debug.print("{s}\n", .{line});
    try testing.expectEqual(@as(usize, 0), avatar.notes.items.len);
    for (std.enums.values(HumanBone)) |bone| {
        if (bone.required(avatar.version)) try testing.expect(avatar.humanoid.node(bone) != null);
    }
    try testing.expect(avatar.meta.name.len > 0);
    // What hangs from it swings, and its body keeps that out.
    try testing.expect(avatar.springs.len > 0);
    for (avatar.springs) |spring| try testing.expect(spring.joints.len > 0);
    try testing.expect(avatar.colliders.len > 0);
}
