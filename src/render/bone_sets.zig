// SPDX-License-Identifier: MIT OR Apache-2.0

//! A skin of more bones than one draw is bent by: its mesh's surfaces drawn
//! in pieces, each with a set of at most `mesh.max_draw_bones` of the
//! skin's bones.
//!
//! The 3D shader bends a vertex by four bones, each named in a byte, from a
//! block of `mesh.max_draw_bones` bones: one draw names no more. A skin may
//! have up to `mesh.max_bones`. A mesh whose vertices name bones past the
//! first `max_draw_bones` is split as it is made, by `split`:
//!
//! - Each triangle goes in a set that has all its corners' bones: the set
//!   the triangle before it went in, where they fit; else the first set
//!   with room for them; else a new set.
//! - A surface becomes one surface for each set its triangles are in, in
//!   the order they were first used, each drawn with its set's bones.
//! - A vertex used by triangles of two sets becomes two vertices, one in
//!   each, so every vertex is in exactly one set. On the device it names
//!   its bones by their place in that set; see `localJoints`.
//!
//! A coarser level of such a mesh is made after the split, with each
//! vertex's piece telling its set (see `pieceOf`), so no triangle of a
//! level joins two sets. A level's surface is drawn with the bones of the
//! mesh's surface at the same place.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const mesh = @import("mesh.zig");
const Vertex = mesh.Vertex;
const SkinVertex = mesh.SkinVertex;
const Surface = mesh.Surface;
const BoneSet = mesh.BoneSet;
const MorphDelta = mesh.MorphDelta;

const max_draw_bones = mesh.max_draw_bones;
const no_set = mesh.no_bone_set;

/// Whether a mesh bent as `skin` says has to be split: whether any vertex
/// names, with a weight, a bone at or past `max_draw_bones`.
pub fn needed(skin: []const SkinVertex) bool {
    for (skin) |held| for (held.joints, held.weights) |joint, weight| {
        if (weight > 0 and joint >= max_draw_bones) return true;
    };
    return false;
}

/// What `split` made of a mesh.
pub const Split = struct {
    /// The mesh's surfaces now: each a run of one set's triangles, its
    /// `bone_set` that set.
    surfaces: []Surface,
    /// For each of `surfaces`, which of the surfaces given it is part of.
    origins: []u32,
    /// The sets, each its bones in the order their places are.
    sets: []BoneSet,
    /// For each vertex added past the ones given, which one it copies.
    copies: []u32,

    pub fn deinit(self: *Split, gpa: Allocator) void {
        gpa.free(self.surfaces);
        gpa.free(self.origins);
        for (self.sets) |set| set.deinit(gpa);
        gpa.free(self.sets);
        gpa.free(self.copies);
        self.* = undefined;
    }

    /// The sets, given away: `deinit` then frees none of them.
    pub fn takeSets(self: *Split) []BoneSet {
        defer self.sets = &.{};
        return self.sets;
    }

    /// The surfaces, given away.
    pub fn takeSurfaces(self: *Split) []Surface {
        defer self.surfaces = &.{};
        return self.surfaces;
    }
};

/// A set as it is filled: its bones, and where each is in it.
const Filling = struct {
    bones: std.ArrayList(u16) = .empty,
    places: std.AutoHashMapUnmanaged(u16, u8) = .empty,

    fn deinit(self: *Filling, gpa: Allocator) void {
        self.bones.deinit(gpa);
        self.places.deinit(gpa);
    }

    /// Whether `wanted` fit in it beside the bones it has.
    fn fits(self: *const Filling, wanted: []const u16) bool {
        var more: usize = 0;
        for (wanted) |bone| {
            if (!self.places.contains(bone)) more += 1;
        }
        return self.bones.items.len + more <= max_draw_bones;
    }

    fn add(self: *Filling, gpa: Allocator, wanted: []const u16) Allocator.Error!void {
        for (wanted) |bone| {
            const found = try self.places.getOrPut(gpa, bone);
            if (found.found_existing) continue;
            found.value_ptr.* = @intCast(self.bones.items.len);
            try self.bones.append(gpa, bone);
        }
    }
};

/// The bones a triangle's corners name with a weight, each once: at most
/// twelve, in `out`.
fn bonesOf(skin: []const SkinVertex, triangle: []const u32, out: *[12]u16) []const u16 {
    var count: usize = 0;
    for (triangle) |corner| {
        const held = skin[corner];
        for (held.joints, held.weights) |joint, weight| {
            if (weight <= 0) continue;
            if (std.mem.findScalar(u16, out[0..count], joint) != null) continue;
            out[count] = joint;
            count += 1;
        }
    }
    return out[0..count];
}

/// Splits the mesh of `vertices`, `skin`, `indices` and `surfaces` into
/// sets of bones, as the file's top says. The copies of vertices it makes
/// are added to `vertices` and `skin`; `indices` are rewritten in place,
/// as many as before, each surface's triangles grouped by set. `surfaces`
/// stay the caller's. Every surface has a set afterwards, even where the
/// mesh did not need splitting.
pub fn split(
    gpa: Allocator,
    vertices: *std.ArrayList(Vertex),
    skin: *std.ArrayList(SkinVertex),
    indices: []u32,
    surfaces: []const Surface,
) Allocator.Error!Split {
    std.debug.assert(vertices.items.len == skin.items.len);
    const given_vertices = vertices.items.len;
    const triangles = indices.len / 3;

    var fillings: std.ArrayList(Filling) = .empty;
    defer {
        for (fillings.items) |*filling| filling.deinit(gpa);
        fillings.deinit(gpa);
    }

    // Each triangle's set.
    const set_of = try gpa.alloc(u32, triangles);
    defer gpa.free(set_of);
    for (surfaces) |surface| {
        var current: ?u32 = null;
        var corner = surface.first_index;
        while (corner + 3 <= surface.first_index + surface.index_count) : (corner += 3) {
            var held: [12]u16 = undefined;
            const wanted = bonesOf(skin.items, indices[corner..][0..3], &held);
            const chosen: u32 = chosen: {
                if (current) |at| if (fillings.items[at].fits(wanted)) break :chosen at;
                for (fillings.items, 0..) |*filling, at| {
                    if (filling.fits(wanted)) break :chosen @intCast(at);
                }
                try fillings.append(gpa, .{});
                break :chosen @intCast(fillings.items.len - 1);
            };
            try fillings.items[chosen].add(gpa, wanted);
            set_of[corner / 3] = chosen;
            current = chosen;
        }
    }
    // A mesh of no triangles still has one set, so every surface has one.
    if (fillings.items.len == 0) try fillings.append(gpa, .{});

    // Each vertex in one set: the first that uses it keeps it, any other
    // gets a copy of its own.
    const owner = try gpa.alloc(u32, given_vertices);
    defer gpa.free(owner);
    @memset(owner, no_set);
    var copy_in: std.AutoHashMapUnmanaged(u64, u32) = .empty;
    defer copy_in.deinit(gpa);
    var copies: std.ArrayList(u32) = .empty;
    errdefer copies.deinit(gpa);
    for (0..triangles) |t| {
        const set = set_of[t];
        for (indices[t * 3 ..][0..3]) |*corner| {
            const v = corner.*;
            if (owner[v] == no_set) owner[v] = set;
            if (owner[v] == set) continue;
            const found = try copy_in.getOrPut(gpa, @as(u64, v) << 32 | set);
            if (!found.found_existing) {
                found.value_ptr.* = @intCast(vertices.items.len);
                try vertices.append(gpa, vertices.items[v]);
                try skin.append(gpa, skin.items[v]);
                try copies.append(gpa, v);
            }
            corner.* = found.value_ptr.*;
        }
    }

    // Each surface's triangles grouped by set, in the order the sets were
    // first used: one surface each.
    const grouped = try gpa.alloc(u32, indices.len);
    defer gpa.free(grouped);
    var out_surfaces: std.ArrayList(Surface) = .empty;
    errdefer out_surfaces.deinit(gpa);
    var origins: std.ArrayList(u32) = .empty;
    errdefer origins.deinit(gpa);
    var order: std.ArrayList(u32) = .empty;
    defer order.deinit(gpa);
    var written: u32 = 0;
    for (surfaces, 0..) |surface, surface_at| {
        order.clearRetainingCapacity();
        const first_triangle = surface.first_index / 3;
        const end_triangle = first_triangle + surface.index_count / 3;
        for (first_triangle..end_triangle) |t| {
            if (std.mem.findScalar(u32, order.items, set_of[t]) == null) try order.append(gpa, set_of[t]);
        }
        if (order.items.len == 0) {
            // An empty surface stays, drawn with the first set.
            try out_surfaces.append(gpa, .{ .first_index = written, .index_count = 0, .material = surface.material, .bone_set = 0 });
            try origins.append(gpa, @intCast(surface_at));
            continue;
        }
        for (order.items) |set| {
            const first = written;
            for (first_triangle..end_triangle) |t| {
                if (set_of[t] != set) continue;
                @memcpy(grouped[written..][0..3], indices[t * 3 ..][0..3]);
                written += 3;
            }
            try out_surfaces.append(gpa, .{ .first_index = first, .index_count = written - first, .material = surface.material, .bone_set = set });
            try origins.append(gpa, @intCast(surface_at));
        }
    }
    // Indices of no surface stay where they are, past the rest.
    @memcpy(grouped[written..], indices[written..]);
    @memcpy(indices, grouped);

    const sets = try gpa.alloc(BoneSet, fillings.items.len);
    var made: usize = 0;
    errdefer {
        for (sets[0..made]) |set| set.deinit(gpa);
        gpa.free(sets);
    }
    for (fillings.items, sets) |*filling, *set| {
        set.* = .{ .bones = try filling.bones.toOwnedSlice(gpa) };
        made += 1;
    }
    const own_surfaces = try out_surfaces.toOwnedSlice(gpa);
    errdefer gpa.free(own_surfaces);
    const own_origins = try origins.toOwnedSlice(gpa);
    errdefer gpa.free(own_origins);
    return .{ .surfaces = own_surfaces, .origins = own_origins, .sets = sets, .copies = try copies.toOwnedSlice(gpa) };
}

/// The deltas of a morph, with those of each vertex `copies` names - a
/// vertex `split` added at `first_copy` onwards - given to its copy too.
pub fn copyDeltas(gpa: Allocator, deltas: *std.ArrayList(MorphDelta), copies: []const u32, first_copy: u32) Allocator.Error!void {
    if (copies.len == 0 or deltas.items.len == 0) return;
    var of_vertex: std.AutoHashMapUnmanaged(u32, u32) = .empty;
    defer of_vertex.deinit(gpa);
    for (deltas.items, 0..) |delta, at| try of_vertex.put(gpa, delta.vertex, @intCast(at));
    for (copies, 0..) |original, at| {
        const found = of_vertex.get(original) orelse continue;
        var delta = deltas.items[found];
        delta.vertex = first_copy + @as(u32, @intCast(at));
        try deltas.append(gpa, delta);
    }
}

/// Each vertex's set, as the surfaces that use it say - `no_set` for one
/// none does - for a mesh `split` made; the caller's.
pub fn setsOfVertices(gpa: Allocator, vertex_count: usize, indices: []const u32, surfaces: []const Surface) Allocator.Error![]u32 {
    const out = try gpa.alloc(u32, vertex_count);
    @memset(out, no_set);
    for (surfaces) |surface| {
        for (indices[surface.first_index..][0..surface.index_count]) |v| out[v] = surface.bone_set;
    }
    return out;
}

/// What a vertex's piece is, for the coarser levels of a mesh a skeleton
/// bends: its set and the bone that moves it most, so no level joins two
/// sets, nor two bones' pieces.
pub fn pieceOf(set: u32, heaviest: u16) u32 {
    return (if (set == no_set) 0 else set + 1) << 16 | heaviest;
}

/// Each vertex's bones as the device has them - by their place in its set,
/// or as the skin names them where the mesh has no sets - in `out`, one for
/// each of `skin`. A bone a vertex names that its set does not have, or past
/// `max_draw_bones` in a mesh without sets, moves it by nothing: its weight
/// is given to the others.
pub fn localJoints(
    gpa: Allocator,
    skin: []const SkinVertex,
    indices: []const u32,
    surfaces: []const Surface,
    sets: []const BoneSet,
    out: []mesh.GpuSkinVertex,
) Allocator.Error!void {
    std.debug.assert(out.len == skin.len);
    if (sets.len == 0) {
        for (skin, out) |held, *gpu| gpu.* = narrowed(held, null);
        return;
    }
    const set_of = try setsOfVertices(gpa, skin.len, indices, surfaces);
    defer gpa.free(set_of);
    var places: std.AutoHashMapUnmanaged(u16, u8) = .empty;
    defer places.deinit(gpa);
    var filled_for: u32 = no_set;
    // Vertices one set at a time, so each set's places are worked out once.
    const by_set = try gpa.alloc(u32, skin.len);
    defer gpa.free(by_set);
    for (by_set, 0..) |*v, at| v.* = @intCast(at);
    std.sort.pdq(u32, by_set, set_of, struct {
        fn lessThan(of: []const u32, a: u32, b: u32) bool {
            return of[a] < of[b];
        }
    }.lessThan);
    for (by_set) |v| {
        const set = set_of[v];
        if (set == no_set or set >= sets.len) {
            out[v] = .{ .joints = .{ 0, 0, 0, 0 }, .weights = .{ 1, 0, 0, 0 } };
            continue;
        }
        if (set != filled_for) {
            places.clearRetainingCapacity();
            for (sets[set].bones, 0..) |bone, at| try places.put(gpa, bone, @intCast(at));
            filled_for = set;
        }
        out[v] = narrowed(skin[v], &places);
    }
}

/// A vertex's bones in bytes: by their place in a set's `places`, or as
/// they are where there is none.
fn narrowed(held: SkinVertex, places: ?*const std.AutoHashMapUnmanaged(u16, u8)) mesh.GpuSkinVertex {
    var out: mesh.GpuSkinVertex = .{ .joints = .{ 0, 0, 0, 0 }, .weights = held.weights };
    var kept: f32 = 0;
    for (held.joints, held.weights, 0..) |joint, weight, c| {
        const place: ?u8 = if (places) |known| known.get(joint) else if (joint < max_draw_bones) @intCast(joint) else null;
        if (place) |at| {
            out.joints[c] = at;
            kept += weight;
        } else {
            out.weights[c] = 0;
        }
    }
    if (kept <= 0) return .{ .joints = .{ 0, 0, 0, 0 }, .weights = .{ 1, 0, 0, 0 } };
    if (kept < 0.9999) for (&out.weights) |*w| {
        w.* /= kept;
    };
    return out;
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// A strip of `count` quads, quad `q` bent wholly by bone `bone_of(q)`.
fn strip(gpa: Allocator, count: u32, comptime bone_of: fn (u32) u16, vertices: *std.ArrayList(Vertex), skin: *std.ArrayList(SkinVertex), indices: *std.ArrayList(u32)) !void {
    for (0..count) |q| {
        const x: f32 = @floatFromInt(q);
        const base: u32 = @intCast(vertices.items.len);
        const bone = bone_of(@intCast(q));
        for ([_][2]f32{ .{ x, 0 }, .{ x + 1, 0 }, .{ x + 1, 1 }, .{ x, 1 } }) |p| {
            try vertices.append(gpa, .{ .position = .{ p[0], p[1], 0 }, .normal = .{ 0, 0, 1 } });
            try skin.append(gpa, .{ .joints = .{ bone, 0, 0, 0 }, .weights = .{ 1, 0, 0, 0 } });
        }
        try indices.appendSlice(gpa, &.{ base, base + 1, base + 2, base, base + 2, base + 3 });
    }
}

fn eachOwn(q: u32) u16 {
    return @intCast(q);
}

test "a mesh of no bones past a draw's needs no sets" {
    const skin = [_]SkinVertex{ .{ .joints = .{ 3, 255, 0, 0 }, .weights = .{ 0.5, 0.5, 0, 0 } }, .{ .joints = .{ 900, 0, 0, 0 }, .weights = .{ 0, 1, 0, 0 } } };
    try testing.expect(!needed(&skin));
    const past = [_]SkinVertex{.{ .joints = .{ 256, 0, 0, 0 }, .weights = .{ 1, 0, 0, 0 } }};
    try testing.expect(needed(&past));
}

test "a skin of more bones than a draw takes is split into sets of at most so many" {
    const gpa = testing.allocator;
    var vertices: std.ArrayList(Vertex) = .empty;
    defer vertices.deinit(gpa);
    var skin: std.ArrayList(SkinVertex) = .empty;
    defer skin.deinit(gpa);
    var indices: std.ArrayList(u32) = .empty;
    defer indices.deinit(gpa);
    // 600 quads, each on a bone of its own, sharing no vertices.
    try strip(gpa, 600, eachOwn, &vertices, &skin, &indices);
    const given = [_]Surface{.{ .first_index = 0, .index_count = @intCast(indices.items.len) }};
    try testing.expect(needed(skin.items));
    var made = try split(gpa, &vertices, &skin, indices.items, &given);
    defer made.deinit(gpa);
    try testing.expectEqual(@as(usize, 3), made.sets.len);
    for (made.sets) |set| try testing.expect(set.bones.len <= max_draw_bones);
    try testing.expectEqual(@as(usize, 3), made.surfaces.len);
    // Together still every index once, in order.
    var at: u32 = 0;
    for (made.surfaces, made.origins) |surface, origin| {
        try testing.expectEqual(at, surface.first_index);
        try testing.expectEqual(@as(u32, 0), origin);
        at += surface.index_count;
    }
    try testing.expectEqual(@as(u32, @intCast(indices.items.len)), at);
    // No vertex was shared, so none is copied.
    try testing.expectEqual(@as(usize, 0), made.copies.len);

    // On the device, each vertex names its bone by its place in its set,
    // and that place holds the bone.
    const gpu = try gpa.alloc(mesh.GpuSkinVertex, skin.items.len);
    defer gpa.free(gpu);
    try localJoints(gpa, skin.items, indices.items, made.surfaces, made.sets, gpu);
    for (made.surfaces) |surface| {
        const set = made.sets[surface.bone_set];
        for (indices.items[surface.first_index..][0..surface.index_count]) |v| {
            try testing.expectEqual(skin.items[v].joints[0], set.bones[gpu[v].joints[0]]);
            try testing.expectEqual(@as(f32, 1), gpu[v].weights[0]);
        }
    }
}

test "a vertex two sets share is copied, and the copy takes its morph" {
    const gpa = testing.allocator;
    var vertices: std.ArrayList(Vertex) = .empty;
    defer vertices.deinit(gpa);
    var skin: std.ArrayList(SkinVertex) = .empty;
    defer skin.deinit(gpa);
    var indices: std.ArrayList(u32) = .empty;
    defer indices.deinit(gpa);
    // 256 quads fill the first set, a bone each.
    try strip(gpa, 256, eachOwn, &vertices, &skin, &indices);
    // A triangle at vertex 0, its other corners on bones that do not fit
    // beside those: it goes in a set of its own, with a copy of vertex 0.
    const far: u32 = @intCast(vertices.items.len);
    for (0..2) |c| {
        try vertices.append(gpa, .{ .position = .{ @floatFromInt(c), 5, 0 }, .normal = .{ 0, 0, 1 } });
        try skin.append(gpa, .{ .joints = .{ @intCast(1000 + c), 0, 0, 0 }, .weights = .{ 1, 0, 0, 0 } });
    }
    try indices.appendSlice(gpa, &.{ 0, far, far + 1 });
    const given_count: u32 = @intCast(vertices.items.len);
    const given = [_]Surface{.{ .first_index = 0, .index_count = @intCast(indices.items.len) }};
    var made = try split(gpa, &vertices, &skin, indices.items, &given);
    defer made.deinit(gpa);
    try testing.expectEqual(@as(usize, 2), made.sets.len);
    try testing.expectEqualSlices(u32, &.{0}, made.copies);
    try testing.expectEqual(@as(usize, given_count + 1), vertices.items.len);
    try testing.expectEqualDeep(vertices.items[0], vertices.items[given_count]);
    try testing.expectEqualDeep(skin.items[0], skin.items[given_count]);
    // Each vertex is in one set.
    const set_of = try setsOfVertices(gpa, vertices.items.len, indices.items, made.surfaces);
    defer gpa.free(set_of);
    for (made.surfaces) |surface| {
        for (indices.items[surface.first_index..][0..surface.index_count]) |v| try testing.expectEqual(surface.bone_set, set_of[v]);
    }
    try testing.expectEqual(@as(u32, 1), set_of[given_count]);
    try testing.expectEqual(@as(u32, 0), set_of[0]);
    // A morph that moves vertex 0 moves its copy as far.
    var deltas: std.ArrayList(MorphDelta) = .empty;
    defer deltas.deinit(gpa);
    try deltas.append(gpa, .{ .vertex = 0, .position = .{ 2, 0, 0 } });
    try deltas.append(gpa, .{ .vertex = 5, .position = .{ 3, 0, 0 } });
    try copyDeltas(gpa, &deltas, made.copies, given_count);
    try testing.expectEqual(@as(usize, 3), deltas.items.len);
    try testing.expectEqual(given_count, deltas.items[2].vertex);
    try testing.expectEqual(@as(f32, 2), deltas.items[2].position[0]);
}

test "a triangle's bones go in one set, and a full one starts another" {
    const gpa = testing.allocator;
    var vertices: std.ArrayList(Vertex) = .empty;
    defer vertices.deinit(gpa);
    var skin: std.ArrayList(SkinVertex) = .empty;
    defer skin.deinit(gpa);
    var indices: std.ArrayList(u32) = .empty;
    defer indices.deinit(gpa);
    // Triangles of three corners, four bones each: twelve a triangle.
    var bone: u16 = 0;
    for (0..60) |t| {
        const base: u32 = @intCast(vertices.items.len);
        for (0..3) |c| {
            try vertices.append(gpa, .{ .position = .{ @floatFromInt(t), @floatFromInt(c), 0 }, .normal = .{ 0, 0, 1 } });
            try skin.append(gpa, .{ .joints = .{ bone, bone + 1, bone + 2, bone + 3 }, .weights = .{ 0.25, 0.25, 0.25, 0.25 } });
            bone += 4;
        }
        try indices.appendSlice(gpa, &.{ base, base + 1, base + 2 });
    }
    const given = [_]Surface{ .{ .first_index = 0, .index_count = 90 }, .{ .first_index = 90, .index_count = 90 } };
    var made = try split(gpa, &vertices, &skin, indices.items, &given);
    defer made.deinit(gpa);
    // 720 bones, 12 a triangle: 21 triangles fill a set of 252.
    try testing.expectEqual(@as(usize, 3), made.sets.len);
    try testing.expectEqual(@as(usize, 252), made.sets[0].bones.len);
    for (made.surfaces) |surface| {
        const set = made.sets[surface.bone_set];
        var t = surface.first_index;
        while (t < surface.first_index + surface.index_count) : (t += 3) {
            for (indices.items[t..][0..3]) |v| for (skin.items[v].joints) |joint| {
                try testing.expect(std.mem.findScalar(u16, set.bones, joint) != null);
            };
        }
    }
    // Each given surface's pieces come one after another, in its order.
    try testing.expectEqualSlices(u32, &.{ 0, 0, 1, 1 }, made.origins);
}
