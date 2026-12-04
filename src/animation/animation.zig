// SPDX-License-Identifier: BSD-3-Clause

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
//! see `render/morph.zig`. A model's animations are a library of their own,
//! `res://robot.glb#animations`, which the model's root plays.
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
        comptime std.debug.assert(@typeInfo(Animation).@"struct".field_names.len == 4 and @typeInfo(Track).@"struct".field_names.len == 6);
        var out: Animation = .{ .name = try gpa.dupe(u8, self.name), .length = self.length, .loop = self.loop };
        errdefer out.deinit(gpa);
        try out.tracks.ensureTotalCapacity(gpa, self.tracks.items.len);
        for (self.tracks.items) |*track| {
            var made: Track = .{ .target = try gpa.dupe(u8, track.target), .property = &.{}, .update = track.update };
            errdefer made.deinit(gpa);
            made.property = try gpa.dupe(u8, track.property);
            made.bone = try gpa.dupe(u8, track.bone);
            made.morph = try gpa.dupe(u8, track.morph);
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
            if (track.morph.len == 0 and std.mem.eql(u8, track.target, target) and std.mem.eql(u8, track.bone, bone) and std.mem.eql(u8, track.property, property)) return track;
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

/// A `.anim` file, as read.
pub const Library = struct {
    source: []u8,
    on_disc: bool,
    animations: std.ArrayList(Animation) = .empty,
    /// Moved on by every change, so a player playing it binds its tracks
    /// again.
    revision: u32 = 0,

    pub fn find(self: *const Library, name: []const u8) ?*const Animation {
        for (self.animations.items) |*held| {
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

    /// The animations an `AnimationPlayer`'s library holds, in its order: a
    /// list good until the next such question.
    pub fn namesOf(self: *Libraries, gpa: Allocator, world: *ecs.World, player: Entity) Allocator.Error![]const []const u8 {
        self.names.clearRetainingCapacity();
        const held = world.get(player, AnimationPlayer) orelse return self.names.items;
        const library = self.get(held.library) orelse return self.names.items;
        for (library.animations.items) |*animation| try self.names.append(gpa, animation.name);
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
    };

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
/// bone of its skeleton, or a morph of its mesh, by its place among them.
const Bound = struct {
    track: usize,
    entity: Entity,
    moves: union(enum) {
        property: Property,
        bone: struct { index: u16, channel: BoneChannel },
        morph: u16,
    },

    /// `value` where the track puts it.
    fn put(self: Bound, app: *App, value: Value) void {
        switch (self.moves) {
            .property => |property| _ = property.write(app, self.entity, value),
            .morph => |at| {
                if (value != .number) return;
                const weights = app.world.get(self.entity, MorphWeights3D) orelse return;
                weights.weights[at] = @floatCast(value.number);
            },
            .bone => |bone| {
                const held_pose = app.poses.of(app, self.entity) orelse return;
                if (bone.index >= held_pose.locals.len) return;
                const local = &held_pose.locals[bone.index];
                switch (bone.channel) {
                    .position => if (value == .vec3) {
                        local.translation = .fromArray(value.vec3);
                    } else return,
                    .rotation => if (value == .quat) {
                        local.rotation = (math.Quat{ .x = value.quat[0], .y = value.quat[1], .z = value.quat[2], .w = value.quat[3] }).norm();
                    } else return,
                    .scale => if (value == .vec3) {
                        local.scale = .fromArray(value.vec3);
                    } else return,
                }
                held_pose.moved();
            },
        }
    }

    /// What the bone is at rest, for a track of a bone, and nought for a
    /// morph's; null for a property's.
    fn rest(self: Bound, app: *App) ?Value {
        const bone = switch (self.moves) {
            .bone => |held| held,
            .morph => return .{ .number = 0 },
            .property => return null,
        };
        const held_pose = app.poses.of(app, self.entity) orelse return null;
        const skeleton = app.skeletons.get(held_pose.skeleton) orelse return null;
        if (bone.index >= skeleton.bones.len) return null;
        const at_rest = skeleton.bones[bone.index].rest;
        return switch (bone.channel) {
            .position => .{ .vec3 = at_rest.translation.array() },
            .rotation => .{ .quat = .{ at_rest.rotation.x, at_rest.rotation.y, at_rest.rotation.z, at_rest.rotation.w } },
            .scale => .{ .vec3 = at_rest.scale.array() },
        };
    }

    /// What it moves, as one number: the entity and the track's property and
    /// bone, so that the same is found in two animations.
    fn key(self: Bound, animation: *const Animation) u64 {
        const track = animation.tracks.items[self.track];
        var hash: std.hash.Wyhash = .init(@bitCast(self.entity));
        hash.update(track.property);
        hash.update("\x00");
        hash.update(track.bone);
        hash.update("\x00");
        hash.update(track.morph);
        return hash.final();
    }
};

/// What each player's tracks are bound to, for the library's revision and
/// the animation it plays: `app.animation_players`.
pub const Players = struct {
    of_entity: std.array_hash_map.Auto(Entity, Binding) = .empty,
    /// The same, for what each player fades out of.
    fading: std.array_hash_map.Auto(Entity, Binding) = .empty,
    /// Signals to say after the pass.
    said: std.ArrayList(Said) = .empty,
    /// While a change fades: what the animation it fades out of says, by
    /// what it moves.
    faded: std.AutoHashMapUnmanaged(u64, Value) = .empty,

    const Said = struct { entity: Entity, started: bool, name: [name_len]u8 };

    pub const Binding = struct {
        library: AnimationLibraryHandle = .none,
        revision: u32 = 0,
        name: [name_len]u8 = @splat(0),
        tracks: std.ArrayList(Bound) = .empty,
    };

    pub fn deinit(self: *Players, gpa: Allocator) void {
        for ([_]*std.array_hash_map.Auto(Entity, Binding){ &self.of_entity, &self.fading }) |map| {
            for (map.values()) |*binding| binding.tracks.deinit(gpa);
            map.deinit(gpa);
        }
        self.said.deinit(gpa);
        self.faded.deinit(gpa);
    }

    pub fn clear(self: *Players, app: *App) void {
        for ([_]*std.array_hash_map.Auto(Entity, Binding){ &self.of_entity, &self.fading }) |map| {
            for (map.values()) |*binding| binding.tracks.deinit(app.gpa);
            map.clearRetainingCapacity();
        }
    }

    pub fn forgetDead(self: *Players, app: *App) void {
        for ([_]*std.array_hash_map.Auto(Entity, Binding){ &self.of_entity, &self.fading }) |map| {
            var at = map.count();
            while (at > 0) {
                at -= 1;
                if (app.world.isAlive(map.keys()[at])) continue;
                map.values()[at].tracks.deinit(app.gpa);
                map.swapRemoveAt(at);
            }
        }
    }
};

/// Move every player on by the frame's time, and pose what each plays: a
/// pass of `app/frame_steps.zig`.
pub fn update(app: *App) !void {
    const delta = app.time.delta;
    const players = &app.animation_players;
    players.said.clearRetainingCapacity();
    const flowing = delta > 0;

    var it = ecs.Query(.{AnimationPlayer}).over(&app.world) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        error.TooManyComponents => return,
    };
    while (it.next()) |chunk| {
        for (chunk.entities, chunk.slice(AnimationPlayer)) |e, *player| try advance(app, e, player, delta, flowing);
    }
    for (players.said.items) |said| {
        const name = fixed_text.get(&said.name);
        if (said.started) {
            try app.emit(said.entity, AnimationPlayer, .animation_started, .{ .name = name });
        } else try app.emit(said.entity, AnimationPlayer, .animation_finished, .{ .name = name });
    }
}

fn advance(app: *App, e: Entity, player: *AnimationPlayer, delta: f32, flowing: bool) !void {
    const players = &app.animation_players;
    switch (player.request) {
        .none => {},
        .stop => {
            player.request = .none;
            player.playing = false;
            player.position = 0;
            player.next = @splat(0);
            player.fade_length = 0;
        },
        // Nothing starts in a frame with no time.
        .play => if (flowing) {
            player.request = .none;
            const blend = if (player.blend >= 0) player.blend else player.default_blend;
            try start(app, e, player, fixed_text.get(&player.wanted), player.from, blend);
        },
        .seek => {
            player.request = .none;
            player.position = player.from;
            try poseOf(app, e, player);
        },
    }
    if (!player.started and flowing) {
        player.started = true;
        const name = fixed_text.get(&player.autoplay);
        if (name.len > 0 and !player.playing) try start(app, e, player, name, 0, 0);
    }
    if (!player.playing or player.paused or !app.timeMovesFor(e)) return;

    const library = app.animation_libraries.get(player.library) orelse return;
    const animation = library.find(player.currentName()) orelse {
        player.playing = false;
        return;
    };
    const direction: f32 = if (player.backwards) -1 else 1;
    player.position += delta * player.speed * direction;
    const length = animation.length;
    var ended = false;
    switch (animation.loop) {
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
        if (library.find(fixed_text.get(&player.fading))) |before| {
            player.fading_position += delta * player.speed * direction;
            player.fading_position = switch (before.loop) {
                .none => std.math.clamp(player.fading_position, 0, before.length),
                .repeat => if (before.length > 0) @mod(player.fading_position, before.length) else 0,
                .ping_pong => if (before.length > 0) @mod(player.fading_position, before.length * 2) else 0,
            };
        }
    }
    try poseOf(app, e, player);
    // Done fading once posed all the way to the new one.
    if (player.fade_length > 0 and player.fade >= player.fade_length) player.fade_length = 0;
    if (!ended) return;
    player.playing = false;
    try players.said.append(app.gpa, .{ .entity = e, .started = false, .name = player.current });
    const next = fixed_text.get(&player.next);
    if (next.len > 0) {
        var name: [name_len]u8 = player.next;
        player.next = @splat(0);
        try start(app, e, player, fixed_text.get(&name), 0, player.default_blend);
    }
}

fn start(app: *App, e: Entity, player: *AnimationPlayer, name: []const u8, from: f32, blend: f32) !void {
    const library = app.animation_libraries.get(player.library) orelse {
        player.playing = false;
        return;
    };
    const animation = library.find(name) orelse {
        log.warn("{f} has no animation called {s} to play", .{ e, name });
        player.playing = false;
        return;
    };
    // A change from another fades out of it, from where it was.
    const before = player.currentName();
    player.fade_length = 0;
    if (blend > 0 and before.len > 0 and !std.mem.eql(u8, before, name) and library.find(before) != null) {
        player.fading = player.current;
        player.fading_position = player.position;
        player.fade = 0;
        player.fade_length = blend;
    }
    fixed_text.set(&player.current, name);
    player.position = if (from == AnimationPlayer.from_the_end) animation.length else from;
    player.playing = true;
    try app.animation_players.said.append(app.gpa, .{ .entity = e, .started = true, .name = player.current });
    try poseOf(app, e, player);
}

/// The player's entities as its animation says they are where it is - and
/// while a change fades, between what the one before says and what this
/// one does.
fn poseOf(app: *App, e: Entity, player: *const AnimationPlayer) !void {
    const library = app.animation_libraries.get(player.library) orelse return;
    const animation = library.find(player.currentName()) orelse return;
    const binding = try bindingOf(app, &app.animation_players.of_entity, e, player.library, &player.current, library, animation);
    const time = timeIn(animation, player.position);
    const fading_name = fixed_text.get(&player.fading);
    const before = if (player.fade_length > 0) library.find(fading_name) else null;
    if (before == null) {
        for (binding.tracks.items) |bound| {
            const value = animation.tracks.items[bound.track].sample(time) orelse continue;
            bound.put(app, value);
        }
        return;
    }

    // What it fades out of, by what each track moves.
    const out = before.?;
    const faded = &app.animation_players.faded;
    faded.clearRetainingCapacity();
    const out_binding = try bindingOf(app, &app.animation_players.fading, e, player.library, &player.fading, library, out);
    const out_time = timeIn(out, player.fading_position);
    for (out_binding.tracks.items) |bound| {
        const value = out.tracks.items[bound.track].sample(out_time) orelse continue;
        try faded.put(app.gpa, bound.key(out), value);
    }
    const weight = std.math.clamp(player.fade / player.fade_length, 0, 1);
    // Each the new one moves, from what the old one says - from a bone's rest
    // where it says nothing of it.
    for (binding.tracks.items) |bound| {
        const value = animation.tracks.items[bound.track].sample(time) orelse continue;
        const was = if (faded.fetchRemove(bound.key(animation))) |held| held.value else bound.rest(app);
        bound.put(app, if (was) |from| from.lerp(value, weight) else value);
    }
    // And each only the old one moved: a bone toward its rest, a property
    // held as it was.
    for (out_binding.tracks.items) |bound| {
        const was = faded.get(bound.key(out)) orelse continue;
        const to = bound.rest(app) orelse was;
        bound.put(app, was.lerp(to, weight));
    }
}

/// Where in the animation `position` is: back and forth for one that goes
/// back and forth.
fn timeIn(animation: *const Animation, position: f32) f32 {
    if (animation.loop == .ping_pong and position > animation.length) return animation.length * 2 - position;
    return position;
}

/// A player's tracks of the animation called `name` bound to what they
/// move, in `map`, again after a change to the library or to the name, or
/// when an entity bound is gone.
fn bindingOf(app: *App, map: *std.array_hash_map.Auto(Entity, Players.Binding), e: Entity, handle: AnimationLibraryHandle, name: *const [name_len]u8, library: *const Library, animation: *const Animation) !*Players.Binding {
    const entry = try map.getOrPut(app.gpa, e);
    if (!entry.found_existing) entry.value_ptr.* = .{};
    const binding = entry.value_ptr;
    var fresh = !binding.library.eql(handle) or binding.revision != library.revision or !std.mem.eql(u8, &binding.name, name);
    if (!fresh) for (binding.tracks.items) |bound| {
        if (!app.world.isAlive(bound.entity)) fresh = true;
    };
    if (!fresh) return binding;
    binding.library = handle;
    binding.revision = library.revision;
    binding.name = name.*;
    binding.tracks.clearRetainingCapacity();
    try bindTracks(app, e, animation, &binding.tracks);
    return binding;
}

fn bindTracks(app: *App, root: Entity, animation: *const Animation, into: *std.ArrayList(Bound)) !void {
    for (animation.tracks.items, 0..) |*track, at| {
        const target = targetOf(app, root, track.target) orelse continue;
        if (track.morph.len > 0) {
            // A morph of the target's mesh, by its name.
            const index = app.findMorph(target, track.morph);
            if (index < 0) continue;
            try into.append(app.gpa, .{ .track = at, .entity = target, .moves = .{ .morph = @intCast(index) } });
            continue;
        }
        if (track.bone.len > 0) {
            // A bone of the target's skeleton, by its name.
            const channel = std.meta.stringToEnum(BoneChannel, track.property) orelse continue;
            const held_pose = app.poses.of(app, target) orelse continue;
            const skeleton = app.skeletons.get(held_pose.skeleton) orelse continue;
            const index = skeleton.find(track.bone) orelse continue;
            try into.append(app.gpa, .{ .track = at, .entity = target, .moves = .{ .bone = .{ .index = index, .channel = channel } } });
            continue;
        }
        const compiled = Property.compile(app, track.property) catch continue;
        try into.append(app.gpa, .{ .track = at, .entity = target, .moves = .{ .property = compiled } });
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
    for (bound.items) |held| {
        const value = animation.tracks.items[held.track].sample(time) orelse continue;
        held.put(app, value);
    }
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
