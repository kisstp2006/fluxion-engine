// SPDX-License-Identifier: MIT OR Apache-2.0

//! Meshes: the triangles a `MeshInstance3D` draws, kept by the app under a
//! `MeshHandle` - made in code, read from a `.mesh` file, or worked out from
//! a `PrimitiveMesh3D`'s numbers.
//!
//! ```zig
//! const crate = try fx.mesh.box(gpa, .init(1, 1, 1));
//! const handle = try app.addMesh("crate", crate); // the app's from here
//! _ = try app.world.spawnWith(.{ fx.Transform3D.at(0, 0.5, 0), fx.MeshInstance3D{ .mesh = handle } });
//! try app.saveMesh(handle, "res://models/crate.mesh");
//! ```
//!
//! A triangle's corners go counter-clockwise seen from the side it faces:
//! the side a `Material3D`'s `cull` keeps. A mesh is one or more surfaces -
//! runs of its triangles - each drawn with a material of its own: a model's
//! mesh has one for each material it was made with. A `.mesh` file is the
//! vertices, the indices and the surfaces as they are held, little-endian,
//! and each surface's material by its path - see `write`.
//!
//! **A mesh a skeleton bends** has a `skin`: each vertex's bones - up to
//! four of the skin's, by their place in its list - and how much each moves
//! it. Its bones' boxes, `bone_bounds`, are what the box of the mesh bent is
//! made from. See `Skeleton3D`.
//!
//! **A mesh with morphs** - a face's smile, a blink - has each as a `Morph`:
//! how far each vertex it moves is moved, and its normal turned, at a weight
//! of one. What weights an instance is drawn at is its `MorphWeights3D`'s,
//! the vertices blended on the processor by `blendMorphs`. Its box is grown
//! by as far as they all reach together.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;
const bone_sets = @import("bone_sets.zig");

const id = @import("fluxion_id");
const math = @import("fluxion_math");
const rhi = @import("fluxion_rhi");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const file_table = @import("../assets/file_table.zig");
const lightmap_uv = @import("lightmap_uv.zig");
const MaterialHandle = @import("materials.zig").MaterialHandle;

const log = std.log.scoped(.fluxion_engine);

const Vec3 = math.Vec3;
const Vec2 = math.Vec2;
const Aabb = math.Aabb;

/// What a mesh's file ends in.
pub const extension = ".mesh";

/// A mesh, the way a `TextureHandle` is a picture.
pub const MeshHandle = file_table.Handle("MeshHandle");

/// One corner of a triangle: where it is, which way its surface faces,
/// where on a picture it is, the colour it holds - white for most, a
/// model's painted shading for some - which way its pictures' `u` runs
/// across the surface, for a normal map: `w` is one, or minus one where `v`
/// runs the other way round - and where on a lightmap it is: `uv2`, where
/// no two triangles of the mesh overlap. See `lightmap_uv`.
pub const Vertex = extern struct {
    position: [3]f32,
    normal: [3]f32,
    uv: [2]f32 = .{ 0, 0 },
    color: [4]u8 = .{ 255, 255, 255, 255 },
    tangent: [4]f32 = no_tangent,
    uv2: [2]f32 = .{ 0, 0 },
};

/// Where a vertex of a mesh a skeleton bends hangs from: up to four bones,
/// by their place in the skin's list of bones, and how much each moves it -
/// the four summing to one. On the device each is a `GpuSkinVertex`.
pub const SkinVertex = extern struct {
    joints: [4]u16 = .{ 0, 0, 0, 0 },
    weights: [4]f32 = .{ 1, 0, 0, 0 },

    /// The weights made to sum to one: all on the first bone where they sum
    /// to nothing.
    pub fn normalized(self: SkinVertex) SkinVertex {
        var out = self;
        const sum = self.weights[0] + self.weights[1] + self.weights[2] + self.weights[3];
        if (sum <= 1e-6) {
            out.weights = .{ 1, 0, 0, 0 };
        } else for (&out.weights) |*w| {
            w.* /= sum;
        }
        return out;
    }
};

/// What `SKIN_JOINTS` and `SKIN_WEIGHTS` are in the 3D shader, in a buffer
/// of their own beside the vertices: a vertex's bones by their place among
/// the bones its draw is bent by - its surface's `BoneSet`, or the skin's
/// first `max_draw_bones` for a mesh without sets - in a byte each. See
/// `bone_sets.localJoints`.
pub const GpuSkinVertex = extern struct {
    joints: [4]u8 = .{ 0, 0, 0, 0 },
    weights: [4]f32 = .{ 1, 0, 0, 0 },
};

/// The most bones a skin may have: a vertex names its bones in two bytes
/// each.
pub const max_bones = 1 << 16;

/// The most bones one draw is bent by: the 3D shader's block of bones holds
/// so many, and the device names each in a byte. A mesh whose vertices name
/// more is drawn in pieces, each with a `BoneSet`: see `bone_sets.zig`.
pub const max_draw_bones = 256;

/// A surface's `bone_set` where the mesh has none: its vertices name the
/// skin's bones as they are, all of them before `max_draw_bones`.
pub const no_bone_set = std.math.maxInt(u32);

/// Some of a skin's bones, at most `max_draw_bones`, that the surfaces of a
/// mesh that has it are drawn with: by their place in the skin's list of
/// bones, in the order a vertex of the set names them on the device.
pub const BoneSet = struct {
    bones: []u16,

    pub fn deinit(self: BoneSet, gpa: Allocator) void {
        gpa.free(self.bones);
    }
};

/// Copies of `sets`, the caller's.
pub fn copyBoneSets(gpa: Allocator, sets: []const BoneSet) Allocator.Error![]BoneSet {
    const out = try gpa.alloc(BoneSet, sets.len);
    var made: usize = 0;
    errdefer {
        for (out[0..made]) |set| set.deinit(gpa);
        gpa.free(out);
    }
    for (sets, out) |set, *copy| {
        copy.* = .{ .bones = try gpa.dupe(u16, set.bones) };
        made += 1;
    }
    return out;
}

/// The most morphs a mesh may have: what a `MorphWeights3D` has a weight
/// for each of.
pub const max_morphs = 128;

/// How far a morph moves one vertex at a weight of one: its place, and its
/// normal - added, the sum made one long again.
pub const MorphDelta = extern struct {
    vertex: u32,
    position: [3]f32,
    normal: [3]f32 = .{ 0, 0, 0 },
};

/// One shape a mesh can take a share of - a smile, a blink - by name: the
/// vertices it moves, each once, and how far. A vertex it does not name
/// stays put.
pub const Morph = struct {
    name: []const u8,
    deltas: []MorphDelta,

    pub fn deinit(self: Morph, gpa: Allocator) void {
        gpa.free(self.name);
        gpa.free(self.deltas);
    }
};

/// The box of how far `morphs` can move a vertex together, each at a weight
/// of one: what a mesh's box is grown by.
pub fn morphReach(morphs: []const Morph) Aabb {
    var low: [3]f32 = .{ 0, 0, 0 };
    var high: [3]f32 = .{ 0, 0, 0 };
    for (morphs) |morph| {
        var least: [3]f32 = .{ 0, 0, 0 };
        var most: [3]f32 = .{ 0, 0, 0 };
        for (morph.deltas) |delta| for (0..3) |c| {
            least[c] = @min(least[c], delta.position[c]);
            most[c] = @max(most[c], delta.position[c]);
        };
        for (0..3) |c| {
            low[c] += least[c];
            high[c] += most[c];
        }
    }
    return .init(.fromArray(low), .fromArray(high));
}

/// What a vertex's tangent is until one is worked out.
pub const no_tangent: [4]f32 = .{ 1, 0, 0, 1 };

/// Each vertex's tangent worked out from its triangles' positions and
/// pictures' coordinates: what a normal map is read against. Where the
/// coordinates say nothing - none, or all one point - any way square to the
/// normal.
pub fn computeTangents(vertices: []Vertex, indices: []const u32) void {
    computeTangentsFrom(vertices, indices, 0);
}

/// `computeTangents` for the vertices from `base` on, which `indices` -
/// into the whole of `vertices` - name: one part of a mesh being built.
pub fn computeTangentsFrom(vertices: []Vertex, indices: []const u32, base: usize) void {
    for (vertices[base..]) |*v| {
        v.tangent = .{ 0, 0, 0, 0 };
    }
    // Each triangle's `u` and `v` directions, added to its corners'.
    var at: usize = 0;
    while (at + 3 <= indices.len) : (at += 3) {
        const corners = [3]u32{ indices[at], indices[at + 1], indices[at + 2] };
        const p0 = Vec3.fromArray(vertices[corners[0]].position);
        const p1 = Vec3.fromArray(vertices[corners[1]].position);
        const p2 = Vec3.fromArray(vertices[corners[2]].position);
        const uv0 = vertices[corners[0]].uv;
        const uv1 = vertices[corners[1]].uv;
        const uv2 = vertices[corners[2]].uv;
        const e1 = p1.sub(p0);
        const e2 = p2.sub(p0);
        const du1 = uv1[0] - uv0[0];
        const dv1 = uv1[1] - uv0[1];
        const du2 = uv2[0] - uv0[0];
        const dv2 = uv2[1] - uv0[1];
        const area = du1 * dv2 - du2 * dv1;
        if (@abs(area) < 1e-12) continue;
        const r = 1 / area;
        const u_way = e1.scale(dv2).sub(e2.scale(dv1)).scale(r);
        const v_way = e2.scale(du1).sub(e1.scale(du2)).scale(r);
        for (corners) |c| {
            const t = &vertices[c].tangent;
            t[0] += u_way.x;
            t[1] += u_way.y;
            t[2] += u_way.z;
            // The handedness, summed as a vote: `w` keeps it until the end.
            const n = Vec3.fromArray(vertices[c].normal);
            t[3] += if (n.cross(u_way).dot(v_way) < 0) -1 else 1;
        }
    }
    for (vertices[base..]) |*v| {
        const n = Vec3.fromArray(v.normal);
        const summed: Vec3 = .init(v.tangent[0], v.tangent[1], v.tangent[2]);
        // Square to the normal, as a normal map reads it.
        const square = summed.sub(n.scale(n.dot(summed)));
        const way = square.tryNorm() orelse anySquareTo(n);
        v.tangent = .{ way.x, way.y, way.z, if (v.tangent[3] < 0) -1 else 1 };
    }
}

/// A way square to `n`, for a vertex whose pictures say nothing of one.
fn anySquareTo(n: Vec3) Vec3 {
    const other: Vec3 = if (@abs(n.x) < 0.9) .unit_x else .unit_y;
    return other.sub(n.scale(n.dot(other))).tryNorm() orelse .unit_x;
}

/// Whether every vertex still has the tangent it started with: one nothing
/// has worked out.
fn tangentsUnset(vertices: []const Vertex) bool {
    for (vertices) |v| if (!std.meta.eql(v.tangent, no_tangent)) return false;
    return true;
}

/// A run of a mesh's indices, drawn with a material of its own.
pub const Surface = struct {
    first_index: u32,
    index_count: u32,
    /// None draws it plain, unless what draws the mesh says otherwise.
    material: MaterialHandle = .none,
    /// Which of the mesh's `bone_sets` its vertices are bent by, or
    /// `no_bone_set`. A coarser level's surface is drawn with the set of
    /// the mesh's surface at the same place.
    bone_set: u32 = no_bone_set,
};

/// The most coarser levels a mesh has: see `lods.zig`.
pub const max_lods = 6;

/// A coarser level of a mesh, drawn in its place when it is far off: its
/// own triangles over the mesh's vertices, in surfaces as the mesh's are.
pub const Lod = struct {
    indices: []u32,
    surfaces: []Surface,
    /// How far its corners are from the whole mesh's surface at most, in
    /// the mesh's own units: what its level is chosen by.
    distance: f32,

    pub fn deinit(self: *Lod, gpa: Allocator) void {
        gpa.free(self.indices);
        gpa.free(self.surfaces);
        self.* = undefined;
    }
};

/// Triangles: every three indices one, each naming a vertex, in surfaces.
pub const Mesh = struct {
    vertices: []Vertex,
    indices: []u32,
    /// At least one, together every index once, in order.
    surfaces: []Surface,
    /// The box the vertices are in.
    bounds: Aabb,
    /// How many texels across its lightmap UVs have to be at least for the
    /// gaps between their charts to be `lightmap_uv.gap_texels`; nought for
    /// a mesh with none, which a lightmap does not light. A shape made from
    /// numbers has them; a model's mesh brings its own, or gets them from
    /// `lightmap_uv.unwrap`.
    uv2_texels: u32 = 0,
    /// For a mesh a skeleton bends: each vertex's bones, one for each of
    /// `vertices`. Empty for one that stays as it is.
    skin: []SkinVertex = &.{},
    /// For one whose vertices name more bones than a draw is bent by: the
    /// sets of them its surfaces are drawn with, each surface's its
    /// `bone_set`. Empty for any other. See `bone_sets.zig`.
    bone_sets: []BoneSet = &.{},
    /// Each of the skin's bones' boxes: the vertices it moves, in that
    /// bone's own space at rest - its inverse bind matrix times the vertex.
    /// Each moved as its bone is, together they are the box of the mesh bent.
    /// Empty where there is no skin; a bone that moves nothing has an empty
    /// box. See `boneBounds`.
    bone_bounds: []Aabb = &.{},
    /// Its coarser levels, each with fewer triangles than the one before;
    /// none for most. See `lods.zig`.
    lods: []Lod = &.{},
    /// The shapes it can take a share of, at most `max_morphs`; none for
    /// most. Its levels, should it have any, are drawn as it is at rest.
    morphs: []Morph = &.{},

    /// A mesh of one surface, of copies of `vertices` and `indices`, their
    /// tangents worked out where none was given. `error.BadMesh` for an
    /// index past the vertices, or a count of indices that is not whole
    /// triangles.
    pub fn init(gpa: Allocator, vertices: []const Vertex, indices: []const u32) (Allocator.Error || error{BadMesh})!Mesh {
        try check(vertices.len, indices);
        const own_vertices = try gpa.dupe(Vertex, vertices);
        errdefer gpa.free(own_vertices);
        if (tangentsUnset(own_vertices)) computeTangents(own_vertices, indices);
        const own_indices = try gpa.dupe(u32, indices);
        errdefer gpa.free(own_indices);
        return .{ .vertices = own_vertices, .indices = own_indices, .surfaces = try whole(gpa, indices.len), .bounds = boundsOf(vertices) };
    }

    /// A mesh of what `vertices`, `indices` and `surfaces` hold, which are
    /// its once it is made, and still the caller's when it is not.
    /// `error.BadMesh` as `init` says, or for surfaces that are not every
    /// index once, in order.
    pub fn adopt(vertices: []Vertex, indices: []u32, surfaces: []Surface) error{BadMesh}!Mesh {
        try check(vertices.len, indices);
        var at: u32 = 0;
        for (surfaces) |surface| {
            if (surface.first_index != at or surface.index_count % 3 != 0) return error.BadMesh;
            at += surface.index_count;
        }
        if (at != indices.len or surfaces.len == 0) return error.BadMesh;
        return .{ .vertices = vertices, .indices = indices, .surfaces = surfaces, .bounds = boundsOf(vertices) };
    }

    pub fn deinit(self: *Mesh, gpa: Allocator) void {
        gpa.free(self.vertices);
        gpa.free(self.indices);
        gpa.free(self.surfaces);
        gpa.free(self.skin);
        for (self.bone_sets) |set| set.deinit(gpa);
        gpa.free(self.bone_sets);
        gpa.free(self.bone_bounds);
        for (self.lods) |*level| level.deinit(gpa);
        gpa.free(self.lods);
        for (self.morphs) |morph| morph.deinit(gpa);
        gpa.free(self.morphs);
        self.* = undefined;
    }

    /// Its box, and each of its bones', grown by as far as its morphs reach
    /// together: what it can be drawn within, whatever their weights up to
    /// one. Once its morphs and bones' boxes are set.
    pub fn growForMorphs(self: *Mesh) void {
        if (self.morphs.len == 0) return;
        const reach = morphReach(self.morphs);
        self.bounds = .init(self.bounds.min.add(reach.min), self.bounds.max.add(reach.max));
        // A bone's box is in its own space, turned from the mesh's: grown
        // every way by the furthest.
        const far = @max(@max(@abs(reach.min.x), @abs(reach.min.y), @abs(reach.min.z)), @max(@abs(reach.max.x), @abs(reach.max.y), @abs(reach.max.z)));
        const all_ways: Vec3 = .init(far, far, far);
        for (self.bone_bounds) |*held| {
            if (held.isEmpty()) continue;
            held.* = .init(held.min.sub(all_ways), held.max.add(all_ways));
        }
    }

    /// Its index among its morphs of the one called `name`, or null.
    pub fn morphIndex(self: Mesh, name: []const u8) ?usize {
        for (self.morphs, 0..) |morph, at| if (std.mem.eql(u8, morph.name, name)) return at;
        return null;
    }

    /// Its vertices as its morphs make them at `weights` - each by its place
    /// among them, nought past them - into `out`, as many as its vertices:
    /// each moved by every morph's delta for it times that morph's weight,
    /// its normal made one long again. Its tangents stay as they are.
    pub fn blendMorphs(self: Mesh, weights: []const f32, out: []Vertex) void {
        @memcpy(out, self.vertices);
        for (self.morphs, 0..) |morph, at| {
            const weight = if (at < weights.len) weights[at] else 0;
            if (weight == 0) continue;
            for (morph.deltas) |delta| {
                const v = &out[delta.vertex];
                for (0..3) |c| {
                    v.position[c] += delta.position[c] * weight;
                    v.normal[c] += delta.normal[c] * weight;
                }
            }
        }
        for (self.morphs, 0..) |morph, at| {
            if (at >= weights.len or weights[at] == 0) continue;
            for (morph.deltas) |delta| {
                const v = &out[delta.vertex];
                if (Vec3.fromArray(v.normal).tryNorm()) |turned| v.normal = turned.array();
            }
        }
    }

    /// The box of the mesh as its bones are now, in the space the bones are
    /// in: each bone's box moved to where that bone is now - `bones`, each
    /// one's place in that space - together. Its own box where it has no
    /// skin.
    pub fn bentBounds(self: Mesh, bones: []const math.Mat4) Aabb {
        if (self.bone_bounds.len == 0) return self.bounds;
        var out: Aabb = .empty;
        for (self.bone_bounds, 0..) |held, bone| {
            if (bone >= bones.len or held.isEmpty()) continue;
            out = out.unionWith(held.transformed(bones[bone]));
        }
        return if (out.isEmpty()) self.bounds else out;
    }

    pub fn triangleCount(self: Mesh) usize {
        return self.indices.len / 3;
    }

    /// The nearest triangle `ray` meets from the side it faces - either, for
    /// `two_sided` - in the mesh's own space, how far along the ray, and
    /// where on its pictures: what a press on a screen in the world is on.
    pub fn hitOn(self: Mesh, ray: math.Ray, two_sided: bool) ?struct { t: f32, uv: [2]f32 } {
        if (ray.intersectAabb(self.bounds) == null) return null;
        var nearest: ?f32 = null;
        var uv: [2]f32 = .{ 0, 0 };
        var at: usize = 0;
        while (at + 3 <= self.indices.len) : (at += 3) {
            const a = self.vertices[self.indices[at]];
            const b = self.vertices[self.indices[at + 1]];
            const c = self.vertices[self.indices[at + 2]];
            const hit = ray.intersectTriangle(.fromArray(a.position), .fromArray(b.position), .fromArray(c.position)) orelse continue;
            if (!two_sided and !hit.front_facing) continue;
            if (nearest) |best| if (best <= hit.t) continue;
            nearest = hit.t;
            const w = 1 - hit.u - hit.v;
            uv = .{ a.uv[0] * w + b.uv[0] * hit.u + c.uv[0] * hit.v, a.uv[1] * w + b.uv[1] * hit.u + c.uv[1] * hit.v };
        }
        return .{ .t = nearest orelse return null, .uv = uv };
    }

    /// The nearest triangle `ray` meets, in the mesh's own space, and how
    /// far along the ray it is: what a click picks.
    pub fn intersectRay(self: Mesh, ray: math.Ray) ?f32 {
        if (ray.intersectAabb(self.bounds) == null) return null;
        var nearest: ?f32 = null;
        var at: usize = 0;
        while (at + 3 <= self.indices.len) : (at += 3) {
            const a = Vec3.fromArray(self.vertices[self.indices[at]].position);
            const b = Vec3.fromArray(self.vertices[self.indices[at + 1]].position);
            const c = Vec3.fromArray(self.vertices[self.indices[at + 2]].position);
            const hit = ray.intersectTriangle(a, b, c) orelse continue;
            if (nearest == null or hit.t < nearest.?) nearest = hit.t;
        }
        return nearest;
    }
};

/// One surface of every index.
fn whole(gpa: Allocator, count: usize) Allocator.Error![]Surface {
    const out = try gpa.alloc(Surface, 1);
    out[0] = .{ .first_index = 0, .index_count = @intCast(count) };
    return out;
}

fn check(vertex_count: usize, indices: []const u32) error{BadMesh}!void {
    if (indices.len % 3 != 0) return error.BadMesh;
    for (indices) |index| if (index >= vertex_count) return error.BadMesh;
}

/// Each bone's box, as `Mesh.bone_bounds` keeps them: every vertex a bone
/// moves at all, taken into that bone's space at rest by its inverse bind
/// matrix. As many as `inverse_binds`; the caller's.
pub fn boneBounds(gpa: Allocator, vertices: []const Vertex, skin: []const SkinVertex, inverse_binds: []const math.Mat4) Allocator.Error![]Aabb {
    const out = try gpa.alloc(Aabb, inverse_binds.len);
    @memset(out, Aabb.empty);
    for (vertices, skin) |v, bones| {
        for (bones.joints, bones.weights) |joint, weight| {
            if (weight <= 0 or joint >= inverse_binds.len) continue;
            out[joint] = out[joint].expand(inverse_binds[joint].mulPoint(.fromArray(v.position)));
        }
    }
    return out;
}

fn boundsOf(vertices: []const Vertex) Aabb {
    if (vertices.len == 0) return .init(.zero, .zero);
    var out: Aabb = .empty;
    for (vertices) |v| out = out.expand(.fromArray(v.position));
    return out;
}

// -------------------------------------------------------------------------
// Shapes made from numbers
// -------------------------------------------------------------------------

/// A mesh being put together: vertices and triangles added, then kept.
/// Each vertex is on a chart of the lightmap UVs, at a place on it in the
/// world's units: a side of a box, a tube unrolled.
const Builder = struct {
    gpa: Allocator,
    vertices: std.ArrayList(Vertex) = .empty,
    indices: std.ArrayList(u32) = .empty,
    chart_of: std.ArrayList(u32) = .empty,
    flat: std.ArrayList(Vec2) = .empty,
    charts: u32 = 0,

    fn deinit(self: *Builder) void {
        self.vertices.deinit(self.gpa);
        self.indices.deinit(self.gpa);
        self.chart_of.deinit(self.gpa);
        self.flat.deinit(self.gpa);
    }

    /// A chart of the lightmap UVs, for the vertices added next.
    fn chart(self: *Builder) void {
        self.charts += 1;
    }

    /// A vertex on the chart begun last, at `flat` on it.
    fn vertex(self: *Builder, position: Vec3, normal: Vec3, uv: Vec2, flat: Vec2) Allocator.Error!u32 {
        const at: u32 = @intCast(self.vertices.items.len);
        try self.vertices.append(self.gpa, .{ .position = position.array(), .normal = normal.array(), .uv = .{ uv.x, uv.y } });
        try self.chart_of.append(self.gpa, self.charts - 1);
        try self.flat.append(self.gpa, flat);
        return at;
    }

    fn triangle(self: *Builder, a: u32, b: u32, c: u32) Allocator.Error!void {
        try self.indices.appendSlice(self.gpa, &.{ a, b, c });
    }

    /// Rows of `columns + 1` vertices each, one after another from `first`,
    /// joined into a band of triangles: each row above the next, going
    /// right as its columns go. The first row's pole and the last's are
    /// left out where they are one point.
    fn band(self: *Builder, first: u32, rows: u32, columns: u32, top_is_pole: bool, bottom_is_pole: bool) Allocator.Error!void {
        var row: u32 = 0;
        while (row + 1 < rows) : (row += 1) {
            for (0..columns) |c| {
                const a = first + row * (columns + 1) + @as(u32, @intCast(c));
                const b = a + columns + 1;
                if (!(bottom_is_pole and row + 2 == rows)) try self.triangle(a, b, b + 1);
                if (!(top_is_pole and row == 0)) try self.triangle(a, b + 1, a + 1);
            }
        }
    }

    fn finish(self: *Builder) Allocator.Error!Mesh {
        const texels = try lightmap_uv.layOut(self.gpa, self.flat.items, self.chart_of.items, self.charts);
        for (self.vertices.items, self.flat.items) |*v, p| v.uv2 = p.array();
        const vertices = try self.vertices.toOwnedSlice(self.gpa);
        errdefer self.gpa.free(vertices);
        const indices = try self.indices.toOwnedSlice(self.gpa);
        errdefer self.gpa.free(indices);
        computeTangents(vertices, indices);
        return .{
            .vertices = vertices,
            .indices = indices,
            .surfaces = try whole(self.gpa, indices.len),
            .bounds = boundsOf(vertices),
            .uv2_texels = texels,
        };
    }
};

/// A box `size` across, around its middle: four corners of its own on each
/// side, each side's picture the whole of it.
pub fn box(gpa: Allocator, size: Vec3) Allocator.Error!Mesh {
    var b: Builder = .{ .gpa = gpa };
    defer b.deinit();
    const half = abs(size).scale(0.5);
    // Each side's way out, and its right and its up seen from outside.
    const sides = [_][3]Vec3{
        .{ .unit_x, .init(0, 0, -1), .unit_y },
        .{ .init(-1, 0, 0), .unit_z, .unit_y },
        .{ .unit_y, .unit_x, .init(0, 0, -1) },
        .{ .init(0, -1, 0), .unit_x, .unit_z },
        .{ .unit_z, .unit_x, .unit_y },
        .{ .init(0, 0, -1), .init(-1, 0, 0), .unit_y },
    };
    for (sides) |side| try face(&b, side[0], side[1], side[2], along(side[0], half), along(side[1], half), along(side[2], half));
    return b.finish();
}

/// A flat square facing up, `size` across on `x` and deep on `z`: a floor.
pub fn plane(gpa: Allocator, size: Vec2) Allocator.Error!Mesh {
    var b: Builder = .{ .gpa = gpa };
    defer b.deinit();
    try face(&b, .unit_y, .unit_x, .init(0, 0, -1), 0, @abs(size.x) / 2, @abs(size.y) / 2);
    return b.finish();
}

/// One side of a box, a chart of its own: `out` from the middle by
/// `depth`, `width` either way along `right` and `height` along `up`.
fn face(b: *Builder, out: Vec3, right: Vec3, up: Vec3, depth: f32, width: f32, height: f32) Allocator.Error!void {
    const middle = out.scale(depth);
    const corners = [_][2]f32{ .{ -1, -1 }, .{ 1, -1 }, .{ 1, 1 }, .{ -1, 1 } };
    var at: [4]u32 = undefined;
    b.chart();
    for (corners, &at) |corner, *index| {
        const position = middle.add(right.scale(corner[0] * width)).add(up.scale(corner[1] * height));
        index.* = try b.vertex(position, out, .init((corner[0] + 1) / 2, (1 - corner[1]) / 2), .init(corner[0] * width, corner[1] * height));
    }
    try b.triangle(at[0], at[1], at[2]);
    try b.triangle(at[0], at[2], at[3]);
}

fn abs(v: Vec3) Vec3 {
    return .init(@abs(v.x), @abs(v.y), @abs(v.z));
}

/// How far `half` reaches along an axis.
fn along(axis: Vec3, half: Vec3) f32 {
    return @abs(axis.x) * half.x + @abs(axis.y) * half.y + @abs(axis.z) * half.z;
}

/// The least and most a shape is cut into, round and from top to bottom.
pub const min_segments = 3;
pub const max_segments = 256;
pub const min_rings = 2;
pub const max_rings = 256;

/// Where a point at `phi` down from the top and `theta` round is, on a
/// sphere of one: the way out from its middle.
fn onSphere(phi: f32, theta: f32) Vec3 {
    const ring = @sin(phi);
    return .init(ring * @sin(theta), @cos(phi), ring * @cos(theta));
}

/// A ball of `radius` round its middle, cut into `segments` round and
/// `rings` from pole to pole.
pub fn sphere(gpa: Allocator, radius: f32, rings: u32, segments: u32) Allocator.Error!Mesh {
    var b: Builder = .{ .gpa = gpa };
    defer b.deinit();
    const r = @abs(radius);
    const down = std.math.clamp(rings, min_rings, max_rings);
    const round = std.math.clamp(segments, min_segments, max_segments);
    // One chart: unrolled round its middle, from pole to pole.
    b.chart();
    for (0..down + 1) |row| {
        const v = @as(f32, @floatFromInt(row)) / @as(f32, @floatFromInt(down));
        for (0..round + 1) |column| {
            const u = @as(f32, @floatFromInt(column)) / @as(f32, @floatFromInt(round));
            const normal = onSphere(v * std.math.pi, u * std.math.tau);
            _ = try b.vertex(normal.scale(r), normal, .init(u, v), .init(u * std.math.tau * r, -v * std.math.pi * r));
        }
    }
    try b.band(0, down + 1, round, true, true);
    return b.finish();
}

/// An upright tube `height` tall with flat ends, `radius` round.
pub fn cylinder(gpa: Allocator, radius: f32, height: f32, segments: u32) Allocator.Error!Mesh {
    var b: Builder = .{ .gpa = gpa };
    defer b.deinit();
    const r = @abs(radius);
    const half = @abs(height) / 2;
    const round = std.math.clamp(segments, min_segments, max_segments);
    // The tube unrolled is one chart, each end another.
    b.chart();
    for ([_]f32{ half, -half }, 0..) |y, row| {
        for (0..round + 1) |column| {
            const u = @as(f32, @floatFromInt(column)) / @as(f32, @floatFromInt(round));
            const out = onSphere(std.math.pi / 2.0, u * std.math.tau);
            _ = try b.vertex(.init(out.x * r, y, out.z * r), out, .init(u, @floatFromInt(row)), .init(u * std.math.tau * r, y));
        }
    }
    try b.band(0, 2, round, false, false);
    try cap(&b, r, half, round, true);
    try cap(&b, r, -half, round, false);
    return b.finish();
}

/// A flat round end at `y`, facing up or down.
fn cap(b: *Builder, radius: f32, y: f32, round: u32, up: bool) Allocator.Error!void {
    const normal: Vec3 = if (up) .unit_y else .init(0, -1, 0);
    b.chart();
    const middle = try b.vertex(.init(0, y, 0), normal, .init(0.5, 0.5), .zero);
    const first: u32 = @intCast(b.vertices.items.len);
    for (0..round + 1) |column| {
        const u = @as(f32, @floatFromInt(column)) / @as(f32, @floatFromInt(round));
        const out = onSphere(std.math.pi / 2.0, u * std.math.tau);
        const flat: Vec2 = .init(out.x * radius, if (up) out.z * radius else -out.z * radius);
        _ = try b.vertex(.init(out.x * radius, y, out.z * radius), normal, .init(0.5 + out.x / 2, 0.5 + if (up) out.z / 2 else -out.z / 2), flat);
    }
    for (0..round) |column| {
        const at = first + @as(u32, @intCast(column));
        if (up) try b.triangle(middle, at, at + 1) else try b.triangle(middle, at + 1, at);
    }
}

/// An upright tube with round ends, `height` tall from end to end - which
/// is at least the two ends - and `radius` round: what a character stands
/// as.
pub fn capsule(gpa: Allocator, radius: f32, height: f32, rings: u32, segments: u32) Allocator.Error!Mesh {
    var b: Builder = .{ .gpa = gpa };
    defer b.deinit();
    const r = @abs(radius);
    const tube = @max(@abs(height) - 2 * r, 0) / 2;
    const total = 2 * (tube + r);
    const half_rings = @max(std.math.clamp(rings, min_rings, max_rings) / 2, 1);
    const round = std.math.clamp(segments, min_segments, max_segments);
    // The top half's rows down to its middle, then the bottom half's from
    // its middle: the tube is between the two middles. One chart, unrolled
    // round, and down as far as the way over it is long.
    b.chart();
    for (0..2) |half| {
        const lift: f32 = if (half == 0) tube else -tube;
        for (0..half_rings + 1) |row| {
            const phi = (@as(f32, @floatFromInt(half)) + @as(f32, @floatFromInt(row)) / @as(f32, @floatFromInt(half_rings))) * std.math.pi / 2.0;
            const over = phi * r + if (half == 0) 0 else 2 * tube;
            for (0..round + 1) |column| {
                const u = @as(f32, @floatFromInt(column)) / @as(f32, @floatFromInt(round));
                const normal = onSphere(phi, u * std.math.tau);
                const position = normal.scale(r).add(.init(0, lift, 0));
                _ = try b.vertex(position, normal, .init(u, if (total > 0) (total / 2 - position.y) / total else 0), .init(u * std.math.tau * r, -over));
            }
        }
    }
    try b.band(0, 2 * (half_rings + 1), round, true, true);
    return b.finish();
}

// -------------------------------------------------------------------------
// The file
// -------------------------------------------------------------------------

/// What a `.mesh` file starts with, its version in the last two letters.
/// A file of an earlier version - eight numbers a vertex and one surface,
/// no tangents, no lightmap UVs, no skin, no coarser levels, no materials,
/// no morphs, or a skin of bones in a byte each and no sets of them - is
/// still read, its tangents worked out and the rest none.
pub const magic = "FXMESH09";
const magic_v8 = "FXMESH08";
const magic_v7 = "FXMESH07";
const magic_v6 = "FXMESH06";
const magic_v5 = "FXMESH05";
const magic_v1 = "FXMESH01";
const magic_v2 = "FXMESH02";
const magic_v3 = "FXMESH03";
const magic_v4 = "FXMESH04";

const header_size = magic.len + 20 + 24;
const header_size_v4 = magic.len + 16 + 24;
const header_size_v3 = magic.len + 12 + 24;
const header_size_v1 = magic.len + 8 + 24;
const vertex_size_v2 = 8 * 4 + 4;
const vertex_size_v3 = vertex_size_v2 + 4 * 4;
const vertex_size = vertex_size_v3 + 2 * 4;
const skin_vertex_size_v8 = 4 + 4 * 4;
const skin_vertex_size = 4 * 2 + 4 * 4;
const bone_bounds_size = 6 * 4;
const morph_delta_size = 4 + 6 * 4;

/// A mesh as a `.mesh` file's bytes, owned by the caller: `magic`, the
/// counts of vertices, of indices and of surfaces, its `uv2_texels` and
/// how many bones its skin has - nought for none - as `u32`s, the bounds'
/// least and most corners as six `f32`s, then each vertex's eight `f32`s,
/// four bytes of colour, its tangent's four `f32`s and its lightmap UV's
/// two; with a skin, each vertex's four bones as `u16`s and four weights as
/// `f32`s; each index as a `u32`, each surface's first index, count and
/// bone set - `no_bone_set` for none - as three `u32`s, and with a skin
/// each bone's box as six `f32`s; then how
/// many coarser levels it has, and for each its distance as an `f32`, how
/// many surfaces and each one's first index and count, how many indices
/// and the indices; each surface's material's path, as its length in bytes
/// and its bytes - none, nought long, for a surface with no material of a
/// file; last, how many morphs it has, and for each its name as its length
/// and its bytes, how many vertices it moves, and for each the vertex's
/// index and its place's and normal's deltas as six `f32`s; and how many
/// bone sets it has, and for each how many bones and each bone as a `u32`.
/// Little-endian throughout. See `writeNamed`.
pub fn write(gpa: Allocator, mesh: Mesh) Allocator.Error![]u8 {
    return writeNamed(gpa, mesh, &.{});
}

/// `write`, with the path of each surface's material - `res://` - which
/// `readNamed` gives back and what reads the file draws it with. A surface
/// past `materials` has none.
pub fn writeNamed(gpa: Allocator, mesh: Mesh, materials: []const []const u8) Allocator.Error![]u8 {
    const bones: u32 = if (mesh.skin.len > 0) @intCast(mesh.bone_bounds.len) else 0;
    const skinned = mesh.skin.len > 0;
    const size = header_size + mesh.vertices.len * vertex_size + (if (skinned) mesh.vertices.len * skin_vertex_size else 0) + mesh.indices.len * 4 + mesh.surfaces.len * 12 + @as(usize, bones) * bone_bounds_size;
    var out: std.ArrayList(u8) = try .initCapacity(gpa, size);
    errdefer out.deinit(gpa);
    out.appendSliceAssumeCapacity(magic);
    appendInt(&out, @intCast(mesh.vertices.len));
    appendInt(&out, @intCast(mesh.indices.len));
    appendInt(&out, @intCast(mesh.surfaces.len));
    appendInt(&out, mesh.uv2_texels);
    // A skin with no bones' boxes is written with one bone, so that a
    // reader knows it has a skin.
    appendInt(&out, if (skinned) @max(bones, 1) else 0);
    for (mesh.bounds.min.array() ++ mesh.bounds.max.array()) |number| appendInt(&out, @bitCast(number));
    for (mesh.vertices) |v| {
        for (v.position ++ v.normal ++ v.uv) |number| appendInt(&out, @bitCast(number));
        out.appendSliceAssumeCapacity(&v.color);
        for (v.tangent ++ v.uv2) |number| appendInt(&out, @bitCast(number));
    }
    if (skinned) for (mesh.skin) |bones_of| {
        for (bones_of.joints) |joint| {
            var two: [2]u8 = undefined;
            std.mem.writeInt(u16, &two, joint, .little);
            out.appendSliceAssumeCapacity(&two);
        }
        for (bones_of.weights) |number| appendInt(&out, @bitCast(number));
    };
    for (mesh.indices) |index| appendInt(&out, index);
    for (mesh.surfaces) |surface| {
        appendInt(&out, surface.first_index);
        appendInt(&out, surface.index_count);
        appendInt(&out, surface.bone_set);
    }
    if (skinned) {
        if (bones == 0) {
            for (Aabb.empty.min.array() ++ Aabb.empty.max.array()) |number| appendInt(&out, @bitCast(number));
        } else for (mesh.bone_bounds) |held| {
            for (held.min.array() ++ held.max.array()) |number| appendInt(&out, @bitCast(number));
        }
    }
    var lod_size: usize = 4;
    for (mesh.lods) |level| lod_size += 12 + level.surfaces.len * 8 + level.indices.len * 4;
    try out.ensureUnusedCapacity(gpa, lod_size);
    appendInt(&out, @intCast(mesh.lods.len));
    for (mesh.lods) |level| {
        appendInt(&out, @bitCast(level.distance));
        appendInt(&out, @intCast(level.surfaces.len));
        for (level.surfaces) |surface| {
            appendInt(&out, surface.first_index);
            appendInt(&out, surface.index_count);
        }
        appendInt(&out, @intCast(level.indices.len));
        for (level.indices) |index| appendInt(&out, index);
    }
    for (0..mesh.surfaces.len) |i| {
        const name = if (i < materials.len) materials[i] else "";
        try out.ensureUnusedCapacity(gpa, 4 + name.len);
        appendInt(&out, @intCast(name.len));
        out.appendSliceAssumeCapacity(name);
    }
    try out.ensureUnusedCapacity(gpa, 4);
    appendInt(&out, @intCast(mesh.morphs.len));
    for (mesh.morphs) |morph| {
        try out.ensureUnusedCapacity(gpa, 8 + morph.name.len + morph.deltas.len * morph_delta_size);
        appendInt(&out, @intCast(morph.name.len));
        out.appendSliceAssumeCapacity(morph.name);
        appendInt(&out, @intCast(morph.deltas.len));
        for (morph.deltas) |delta| {
            appendInt(&out, delta.vertex);
            for (delta.position ++ delta.normal) |number| appendInt(&out, @bitCast(number));
        }
    }
    try out.ensureUnusedCapacity(gpa, 4);
    appendInt(&out, @intCast(mesh.bone_sets.len));
    for (mesh.bone_sets) |set| {
        try out.ensureUnusedCapacity(gpa, 4 + set.bones.len * 4);
        appendInt(&out, @intCast(set.bones.len));
        for (set.bones) |bone| appendInt(&out, bone);
    }
    return out.toOwnedSlice(gpa);
}

fn appendInt(out: *std.ArrayList(u8), value: u32) void {
    var bytes: [4]u8 = undefined;
    std.mem.writeInt(u32, &bytes, value, .little);
    out.appendSliceAssumeCapacity(&bytes);
}

/// A `.mesh` file's bytes as a mesh, the caller's. `error.BadMesh` for one
/// that is not one, is cut short, names a vertex it does not have, or has
/// surfaces that are not its indices. Its surfaces have no material: see
/// `readNamed`.
pub fn read(gpa: Allocator, bytes: []const u8) (Allocator.Error || error{BadMesh})!Mesh {
    const named = try readNamed(gpa, bytes);
    named.freeMaterials(gpa);
    return named.mesh;
}

/// A mesh read with its surfaces' materials' paths.
pub const Named = struct {
    mesh: Mesh,
    /// One a surface: its material's path, or nought long for none.
    materials: [][]u8,

    pub fn freeMaterials(self: Named, gpa: Allocator) void {
        for (self.materials) |name| gpa.free(name);
        gpa.free(self.materials);
    }
};

/// `read`, and each surface's material's path as the file names it: the
/// caller's, both.
pub fn readNamed(gpa: Allocator, bytes: []const u8) (Allocator.Error || error{BadMesh})!Named {
    if (bytes.len < magic.len) return error.BadMesh;
    const first = std.mem.eql(u8, bytes[0..magic.len], magic_v1);
    const second = std.mem.eql(u8, bytes[0..magic.len], magic_v2);
    const third = std.mem.eql(u8, bytes[0..magic.len], magic_v3);
    const fourth = std.mem.eql(u8, bytes[0..magic.len], magic_v4);
    const fifth = std.mem.eql(u8, bytes[0..magic.len], magic_v5);
    const sixth = std.mem.eql(u8, bytes[0..magic.len], magic_v6);
    const ninth = std.mem.eql(u8, bytes[0..magic.len], magic);
    const eighth = ninth or std.mem.eql(u8, bytes[0..magic.len], magic_v8);
    const seventh = eighth or std.mem.eql(u8, bytes[0..magic.len], magic_v7);
    if (!first and !second and !third and !fourth and !fifth and !sixth and !seventh) return error.BadMesh;
    const levelled = sixth or seventh;
    const header: u64 = if (first) header_size_v1 else if (second or third) header_size_v3 else if (fourth) header_size_v4 else header_size;
    if (bytes.len < header) return error.BadMesh;
    var at: usize = magic.len;
    const vertex_count = takeInt(bytes, &at);
    const index_count = takeInt(bytes, &at);
    const surface_count: u32 = if (first) 1 else takeInt(bytes, &at);
    const uv2_texels: u32 = if (first or second or third) 0 else takeInt(bytes, &at);
    const bone_count: u32 = if (first or second or third or fourth) 0 else takeInt(bytes, &at);
    if (bone_count > max_bones) return error.BadMesh;
    const each: u64 = if (first) 8 * 4 else if (second) vertex_size_v2 else if (third) vertex_size_v3 else vertex_size;
    const surfaces_size: u64 = if (first) 0 else @as(u64, surface_count) * @as(u64, if (ninth) 12 else 8);
    const each_skin: u64 = if (ninth) skin_vertex_size else skin_vertex_size_v8;
    const skin_size: u64 = if (bone_count > 0) @as(u64, vertex_count) * each_skin + @as(u64, bone_count) * bone_bounds_size else 0;
    const before_levels = header + @as(u64, vertex_count) * each + @as(u64, index_count) * 4 + surfaces_size + skin_size;
    if (if (levelled) bytes.len < before_levels + 4 else bytes.len != before_levels) return error.BadMesh;
    at += 24;
    const vertices = try gpa.alloc(Vertex, vertex_count);
    errdefer gpa.free(vertices);
    for (vertices) |*v| {
        var numbers: [8]f32 = undefined;
        for (&numbers) |*number| number.* = @bitCast(takeInt(bytes, &at));
        v.* = .{ .position = numbers[0..3].*, .normal = numbers[3..6].*, .uv = numbers[6..8].* };
        if (!first) {
            v.color = bytes[at..][0..4].*;
            at += 4;
        }
        if (!first and !second) for (&v.tangent) |*number| {
            number.* = @bitCast(takeInt(bytes, &at));
        };
        if (!first and !second and !third) for (&v.uv2) |*number| {
            number.* = @bitCast(takeInt(bytes, &at));
        };
    }
    const skin = try gpa.alloc(SkinVertex, if (bone_count > 0) vertex_count else 0);
    errdefer gpa.free(skin);
    for (skin) |*bones| {
        for (&bones.joints) |*joint| {
            if (ninth) {
                joint.* = std.mem.readInt(u16, bytes[at..][0..2], .little);
                at += 2;
            } else {
                joint.* = bytes[at];
                at += 1;
            }
        }
        for (&bones.weights) |*number| number.* = @bitCast(takeInt(bytes, &at));
        for (bones.joints) |joint| if (joint >= bone_count) return error.BadMesh;
    }
    const indices = try gpa.alloc(u32, index_count);
    errdefer gpa.free(indices);
    for (indices) |*index| index.* = takeInt(bytes, &at);
    const surfaces = if (first) try whole(gpa, index_count) else try gpa.alloc(Surface, surface_count);
    errdefer gpa.free(surfaces);
    if (!first) for (surfaces) |*surface| {
        surface.* = .{ .first_index = takeInt(bytes, &at), .index_count = takeInt(bytes, &at) };
        if (ninth) surface.bone_set = takeInt(bytes, &at);
    };
    const bone_bounds = try gpa.alloc(Aabb, bone_count);
    errdefer gpa.free(bone_bounds);
    for (bone_bounds) |*held| {
        var numbers: [6]f32 = undefined;
        for (&numbers) |*number| number.* = @bitCast(takeInt(bytes, &at));
        held.* = .init(.fromArray(numbers[0..3].*), .fromArray(numbers[3..6].*));
    }
    if (first or second) computeTangents(vertices, indices);
    // Worked out again rather than trusted: a file edited by hand keeps
    // its picking and its culling right.
    const lods = if (levelled) try readLevels(gpa, bytes, &at, vertex_count, surface_count) else try gpa.alloc(Lod, 0);
    errdefer {
        for (lods) |*level| level.deinit(gpa);
        gpa.free(lods);
    }
    const materials = try gpa.alloc([]u8, surfaces.len);
    var named: usize = 0;
    errdefer {
        for (materials[0..named]) |name| gpa.free(name);
        gpa.free(materials);
    }
    for (materials) |*name| {
        if (!seventh) {
            name.* = &.{};
        } else {
            if (bytes.len - at < 4) return error.BadMesh;
            const length = takeInt(bytes, &at);
            if (bytes.len - at < length) return error.BadMesh;
            name.* = try gpa.dupe(u8, bytes[at..][0..length]);
            at += length;
        }
        named += 1;
    }
    const morphs = if (eighth) try readMorphs(gpa, bytes, &at, vertex_count) else try gpa.alloc(Morph, 0);
    errdefer {
        for (morphs) |morph| morph.deinit(gpa);
        gpa.free(morphs);
    }
    const sets = if (ninth) try readBoneSets(gpa, bytes, &at, bone_count) else try gpa.alloc(BoneSet, 0);
    errdefer {
        for (sets) |set| set.deinit(gpa);
        gpa.free(sets);
    }
    if (at != bytes.len) return error.BadMesh;
    // Every surface of a mesh with sets has one of them; none of one
    // without, whose bones are all a draw's.
    for (surfaces) |surface| {
        if (sets.len == 0 and surface.bone_set != no_bone_set) return error.BadMesh;
        if (sets.len > 0 and surface.bone_set >= sets.len) return error.BadMesh;
    }
    var out = try Mesh.adopt(vertices, indices, surfaces);
    out.uv2_texels = uv2_texels;
    out.skin = skin;
    out.bone_sets = sets;
    out.bone_bounds = bone_bounds;
    out.lods = lods;
    out.morphs = morphs;
    out.growForMorphs();
    return .{ .mesh = out, .materials = materials };
}

/// A `.mesh` file's coarser levels, from `at` to its end: none past
/// `max_lods`, every surface a run of its level's indices, and every index
/// a vertex.
fn readLevels(gpa: Allocator, bytes: []const u8, at: *usize, vertex_count: u32, surface_count: u32) (Allocator.Error || error{BadMesh})![]Lod {
    if (bytes.len - at.* < 4) return error.BadMesh;
    const count = takeInt(bytes, at);
    if (count > max_lods) return error.BadMesh;
    const lods = try gpa.alloc(Lod, count);
    var made: usize = 0;
    errdefer {
        for (lods[0..made]) |*level| level.deinit(gpa);
        gpa.free(lods);
    }
    for (lods) |*level| {
        if (bytes.len - at.* < 8) return error.BadMesh;
        const distance: f32 = @bitCast(takeInt(bytes, at));
        const surfaces = takeInt(bytes, at);
        if (surfaces != surface_count or bytes.len - at.* < @as(u64, surfaces) * 8 + 4) return error.BadMesh;
        const level_surfaces = try gpa.alloc(Surface, surfaces);
        errdefer gpa.free(level_surfaces);
        for (level_surfaces) |*surface| surface.* = .{ .first_index = takeInt(bytes, at), .index_count = takeInt(bytes, at) };
        const index_count = takeInt(bytes, at);
        if (index_count % 3 != 0 or bytes.len - at.* < @as(u64, index_count) * 4) return error.BadMesh;
        const level_indices = try gpa.alloc(u32, index_count);
        errdefer gpa.free(level_indices);
        for (level_indices) |*index| {
            index.* = takeInt(bytes, at);
            if (index.* >= vertex_count) return error.BadMesh;
        }
        for (level_surfaces) |surface| {
            if (@as(u64, surface.first_index) + surface.index_count > index_count) return error.BadMesh;
        }
        level.* = .{ .indices = level_indices, .surfaces = level_surfaces, .distance = distance };
        made += 1;
    }
    return lods;
}

/// A `.mesh` file's morphs, from `at`: none past `max_morphs`, and every
/// vertex one it has.
fn readMorphs(gpa: Allocator, bytes: []const u8, at: *usize, vertex_count: u32) (Allocator.Error || error{BadMesh})![]Morph {
    if (bytes.len - at.* < 4) return error.BadMesh;
    const count = takeInt(bytes, at);
    if (count > max_morphs) return error.BadMesh;
    const morphs = try gpa.alloc(Morph, count);
    var made: usize = 0;
    errdefer {
        for (morphs[0..made]) |morph| morph.deinit(gpa);
        gpa.free(morphs);
    }
    for (morphs) |*morph| {
        if (bytes.len - at.* < 4) return error.BadMesh;
        const length = takeInt(bytes, at);
        if (bytes.len - at.* < @as(u64, length) + 4) return error.BadMesh;
        const name = try gpa.dupe(u8, bytes[at.*..][0..length]);
        errdefer gpa.free(name);
        at.* += length;
        const moved = takeInt(bytes, at);
        if (bytes.len - at.* < @as(u64, moved) * morph_delta_size) return error.BadMesh;
        const deltas = try gpa.alloc(MorphDelta, moved);
        errdefer gpa.free(deltas);
        for (deltas) |*delta| {
            delta.vertex = takeInt(bytes, at);
            if (delta.vertex >= vertex_count) return error.BadMesh;
            var numbers: [6]f32 = undefined;
            for (&numbers) |*number| number.* = @bitCast(takeInt(bytes, at));
            delta.position = numbers[0..3].*;
            delta.normal = numbers[3..6].*;
        }
        morph.* = .{ .name = name, .deltas = deltas };
        made += 1;
    }
    return morphs;
}

/// A `.mesh` file's bone sets, from `at`: each of at most `max_draw_bones`
/// bones, each a bone the skin has.
fn readBoneSets(gpa: Allocator, bytes: []const u8, at: *usize, bone_count: u32) (Allocator.Error || error{BadMesh})![]BoneSet {
    if (bytes.len - at.* < 4) return error.BadMesh;
    const count = takeInt(bytes, at);
    if (count > 0 and bone_count == 0) return error.BadMesh;
    if (bytes.len - at.* < @as(u64, count) * 4) return error.BadMesh;
    const sets = try gpa.alloc(BoneSet, count);
    var made: usize = 0;
    errdefer {
        for (sets[0..made]) |set| set.deinit(gpa);
        gpa.free(sets);
    }
    for (sets) |*set| {
        if (bytes.len - at.* < 4) return error.BadMesh;
        const bones = takeInt(bytes, at);
        if (bones > max_draw_bones or bytes.len - at.* < @as(u64, bones) * 4) return error.BadMesh;
        const own = try gpa.alloc(u16, bones);
        errdefer gpa.free(own);
        for (own) |*bone| {
            const read_bone = takeInt(bytes, at);
            if (read_bone >= bone_count) return error.BadMesh;
            bone.* = @intCast(read_bone);
        }
        set.* = .{ .bones = own };
        made += 1;
    }
    return sets;
}

fn takeInt(bytes: []const u8, at: *usize) u32 {
    defer at.* += 4;
    return std.mem.readInt(u32, bytes[at.*..][0..4], .little);
}

// -------------------------------------------------------------------------
// The app's meshes
// -------------------------------------------------------------------------

/// A mesh on the device: what a draw binds.
pub const Gpu = struct {
    vertices: rhi.Buffer,
    indices: rhi.Buffer,
    index_count: u32,
    /// Each vertex's bones, for a mesh a skeleton bends, as
    /// `GpuSkinVertex`es: the 3D shader's third buffer. None for one that
    /// is not bent.
    skin: rhi.Buffer = .none,
    /// Each coarser level's indices; none past its last.
    lods: [max_lods]rhi.Buffer = @splat(.none),

    fn of(gpa: Allocator, device: *rhi.Device, mesh: Mesh, label: []const u8) (Allocator.Error || rhi.Error)!Gpu {
        // An empty mesh still has buffers, of one vertex and one triangle
        // that names it, so nothing that draws it needs to ask.
        const no_vertex = [1]Vertex{.{ .position = .{ 0, 0, 0 }, .normal = .{ 0, 1, 0 } }};
        const no_index = [3]u32{ 0, 0, 0 };
        const vertices: []const Vertex = if (mesh.vertices.len > 0) mesh.vertices else &no_vertex;
        const indices: []const u32 = if (mesh.indices.len > 0) mesh.indices else &no_index;
        const vertex_buffer = try device.createBuffer(.{
            .kind = .vertex,
            .size = @intCast(vertices.len * @sizeOf(Vertex)),
            .data = std.mem.sliceAsBytes(vertices),
            .label = label,
        });
        errdefer device.destroyBuffer(vertex_buffer);
        const index_buffer = try device.createBuffer(.{
            .kind = .index,
            .size = @intCast(indices.len * 4),
            .data = std.mem.sliceAsBytes(indices),
            .label = label,
        });
        errdefer device.destroyBuffer(index_buffer);
        const skin_buffer: rhi.Buffer = if (mesh.skin.len > 0 and mesh.vertices.len > 0) skin: {
            const bones = try gpa.alloc(GpuSkinVertex, mesh.skin.len);
            defer gpa.free(bones);
            try bone_sets.localJoints(gpa, mesh.skin, mesh.indices, mesh.surfaces, mesh.bone_sets, bones);
            break :skin try device.createBuffer(.{
                .kind = .vertex,
                .size = @intCast(bones.len * @sizeOf(GpuSkinVertex)),
                .data = std.mem.sliceAsBytes(bones),
                .label = label,
            });
        } else .none;
        errdefer if (!skin_buffer.isNone()) device.destroyBuffer(skin_buffer);
        var out: Gpu = .{ .vertices = vertex_buffer, .indices = index_buffer, .index_count = @intCast(mesh.indices.len), .skin = skin_buffer };
        errdefer for (out.lods) |held| if (!held.isNone()) device.destroyBuffer(held);
        if (mesh.vertices.len > 0) for (mesh.lods[0..@min(mesh.lods.len, max_lods)], 0..) |level, at| {
            if (level.indices.len == 0) break;
            out.lods[at] = try device.createBuffer(.{
                .kind = .index,
                .size = @intCast(level.indices.len * 4),
                .data = std.mem.sliceAsBytes(level.indices),
                .label = label,
            });
        };
        return out;
    }

    pub fn deinit(self: Gpu, device: *rhi.Device) void {
        device.destroyBuffer(self.vertices);
        device.destroyBuffer(self.indices);
        if (!self.skin.isNone()) device.destroyBuffer(self.skin);
        for (self.lods) |held| if (!held.isNone()) device.destroyBuffer(held);
    }
};

/// A mesh the app keeps, and its buffers once it has been drawn.
pub const Kept = struct {
    mesh: Mesh,
    gpu: ?Gpu = null,
    /// When it was last drawn, by `Meshes.clock`: a primitive's that has not
    /// been for a while is let go.
    used: u64 = 0,
    /// Which making of a mesh this is: a number of its own each time a mesh
    /// is kept, read again or made again - `Meshes.stamp` - so what is made
    /// from one, a collider, is made again with it.
    stamp: u64 = 0,
    /// Whether its vertices and indices were let go once its buffers were
    /// made: see `releaseGeometry`.
    released: bool = false,

    pub fn deinit(self: *Kept, gpa: Allocator, device: *rhi.Device) void {
        if (self.gpu) |gpu| gpu.deinit(device);
        self.mesh.deinit(gpa);
    }

    /// Its buffers, made the first time they are asked for.
    pub fn uploaded(self: *Kept, gpa: Allocator, device: *rhi.Device) (Allocator.Error || rhi.Error)!Gpu {
        if (self.gpu) |gpu| return gpu;
        self.gpu = try .of(gpa, device, self.mesh, "mesh");
        return self.gpu.?;
    }

    /// Its vertices and indices, and its levels', let go once they are in
    /// its buffers: for a mesh that is only drawn - a streamed package -
    /// not to be held twice. Its box, surfaces, skin and levels' surfaces
    /// stay, which is all drawing reads; what reads its triangles - a ray,
    /// a mesh collider, a navigation bake, a lightmap - finds none. Nothing
    /// before its buffers are made, nor for a mesh with morphs, whose
    /// vertices they are moved from each time their weights change.
    pub fn releaseGeometry(self: *Kept, gpa: Allocator) void {
        if (self.gpu == null or self.released or self.mesh.morphs.len > 0) return;
        gpa.free(self.mesh.vertices);
        self.mesh.vertices = &.{};
        gpa.free(self.mesh.indices);
        self.mesh.indices = &.{};
        for (self.mesh.lods) |*level| {
            gpa.free(level.indices);
            level.indices = &.{};
        }
        self.released = true;
    }
};

/// Every mesh read or made, under its handle, and the meshes primitives'
/// numbers came to.
pub const Meshes = struct {
    table: Inner = .empty,
    primitives: std.AutoHashMapUnmanaged(PrimitiveKey, Kept) = .empty,
    /// Counts up each frame drawn: see `Kept.used`.
    clock: u64 = 0,
    /// The last `Kept.stamp` given.
    stamps: u64 = 0,
    /// Whether a mesh kept is put in its buffers at once, not by the first
    /// draw of it: set while a loading screen takes a load, so the first
    /// frame of what it opens does not make them all.
    eager_upload: bool = false,

    const Inner = id.handle.Table(Entry);

    const Entry = struct {
        /// The path or name it was read by: `res://` for a file of the project's.
        source: []u8,
        on_disc: bool,
        kept: Kept,
    };

    /// How many frames a primitive's mesh is kept after it was last drawn.
    pub const primitive_frames = 120;

    /// A `Kept.stamp` no mesh has had.
    pub fn stamp(self: *Meshes) u64 {
        self.stamps += 1;
        return self.stamps;
    }

    fn toId(handle: MeshHandle) Inner.Handle {
        return .{ .index = handle.index, .generation = handle.generation };
    }

    fn fromId(handle: Inner.Handle) MeshHandle {
        return .{ .index = handle.index, .generation = handle.generation };
    }

    pub fn deinit(self: *Meshes, gpa: Allocator, device: *rhi.Device) void {
        var it = self.table.iterator();
        while (it.next()) |entry| free(gpa, device, entry.value);
        self.table.deinit(gpa);
        var shapes = self.primitives.valueIterator();
        while (shapes.next()) |kept| kept.deinit(gpa, device);
        self.primitives.deinit(gpa);
        self.* = .{};
    }

    fn free(gpa: Allocator, device: *rhi.Device, entry: *Entry) void {
        gpa.free(entry.source);
        entry.kept.deinit(gpa, device);
    }

    /// Keep `mesh`, which is the table's from here, under `name`: a name
    /// given before gets the new mesh, and keeps its handle.
    pub fn add(self: *Meshes, gpa: Allocator, device: *rhi.Device, name: []const u8, mesh: Mesh) Allocator.Error!MeshHandle {
        return self.keep(gpa, device, name, mesh, false);
    }

    fn keep(self: *Meshes, gpa: Allocator, device: *rhi.Device, name: []const u8, mesh: Mesh, on_disc: bool) Allocator.Error!MeshHandle {
        if (self.find(name)) |known| {
            const held = self.table.get(toId(known)).?;
            held.kept.deinit(gpa, device);
            held.kept = .{ .mesh = mesh, .stamp = self.stamp() };
            held.on_disc = on_disc;
            return known;
        }
        const source = try gpa.dupe(u8, name);
        errdefer gpa.free(source);
        const handle = fromId(try self.table.add(gpa, .{ .source = source, .on_disc = on_disc, .kept = .{ .mesh = mesh, .stamp = self.stamp() } }));
        // A mesh that does not reach its buffers now is tried again by the draw.
        if (self.eager_upload) if (self.table.get(toId(handle))) |held| {
            _ = held.kept.uploaded(gpa, device) catch {};
        };
        return handle;
    }

    /// The mesh in the `.mesh` file at `path`, read now unless it was read
    /// before.
    pub fn load(self: *Meshes, app: *App, path: []const u8) !MeshHandle {
        if (self.find(path)) |known| return known;
        const source = try app.project.canonical(app.gpa, path);
        defer app.gpa.free(source);
        if (self.find(source)) |known| return known;
        var mesh = try readFile(app, source);
        errdefer mesh.deinit(app.gpa);
        return self.keep(app.gpa, &app.device, source, mesh, true);
    }

    /// The mesh in the file at `source`, each surface with the material
    /// the file names read: one that does not read is said, and that
    /// surface has none.
    fn readFile(app: *App, source: []const u8) !Mesh {
        const bytes = try app.project.readFileAlloc(app.gpa, source, .limited(file_table.file_limit));
        defer app.gpa.free(bytes);
        const named = try readNamed(app.gpa, bytes);
        defer named.freeMaterials(app.gpa);
        for (named.mesh.surfaces, named.materials) |*surface, name| {
            if (name.len == 0) continue;
            surface.material = app.loadMaterial(name) catch |err| no: {
                log.warn("{s}: its material {s} was not read: {t}", .{ source, name, err });
                break :no .none;
            };
        }
        return named.mesh;
    }

    /// Read a mesh's file again. Says whether it had one.
    pub fn reload(self: *Meshes, app: *App, handle: MeshHandle) !bool {
        const held = self.table.get(toId(handle)) orelse return false;
        if (!held.on_disc) return false;
        const mesh = try readFile(app, held.source);
        held.kept.deinit(app.gpa, &app.device);
        held.kept = .{ .mesh = mesh, .stamp = self.stamp() };
        return true;
    }

    /// Let a mesh go. Its handle names nothing from here.
    pub fn unload(self: *Meshes, gpa: Allocator, device: *rhi.Device, handle: MeshHandle) void {
        const held = self.table.get(toId(handle)) orelse return;
        free(gpa, device, held);
        _ = self.table.remove(toId(handle));
    }

    pub fn find(self: *Meshes, source: []const u8) ?MeshHandle {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            if (std.mem.eql(u8, entry.value.source, source)) return fromId(entry.handle);
        }
        return null;
    }

    pub fn sourceOf(self: *Meshes, handle: MeshHandle) ?[]const u8 {
        const held = self.table.get(toId(handle)) orelse return null;
        return held.source;
    }

    pub fn get(self: *Meshes, handle: MeshHandle) ?*const Mesh {
        const held = self.table.get(toId(handle)) orelse return null;
        return &held.kept.mesh;
    }

    /// The mesh and its buffers, for a draw.
    pub fn keptOf(self: *Meshes, handle: MeshHandle) ?*Kept {
        const held = self.table.get(toId(handle)) orelse return null;
        return &held.kept;
    }

    /// The mesh a primitive's numbers come to, made the first time they
    /// are asked for.
    pub fn primitive(self: *Meshes, gpa: Allocator, shape: Primitive) Allocator.Error!*Kept {
        const key = shape.key();
        const found = try self.primitives.getOrPut(gpa, key);
        if (!found.found_existing) {
            const mesh = shape.build(gpa) catch |err| {
                self.primitives.removeByPtr(found.key_ptr);
                return err;
            };
            found.value_ptr.* = .{ .mesh = mesh, .stamp = self.stamp() };
        }
        return found.value_ptr;
    }

    /// One more frame: a primitive's mesh not drawn for `primitive_frames`
    /// is let go - one whose numbers a tween changes each frame would
    /// otherwise keep every size it passed through.
    pub fn tick(self: *Meshes, gpa: Allocator, device: *rhi.Device) void {
        self.clock += 1;
        if (self.clock % 30 != 0) return;
        var stale: std.ArrayList(PrimitiveKey) = .empty;
        defer stale.deinit(gpa);
        var it = self.primitives.iterator();
        while (it.next()) |entry| {
            if (entry.value_ptr.used + primitive_frames < self.clock) stale.append(gpa, entry.key_ptr.*) catch break;
        }
        for (stale.items) |key| {
            var gone = self.primitives.fetchRemove(key).?;
            gone.value.deinit(gpa, device);
        }
    }

    /// The file or folder at `old` is now at `new`.
    pub fn renamed(self: *Meshes, gpa: Allocator, old: []const u8, new: []const u8) Allocator.Error!void {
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

/// A shape made from numbers: what a `PrimitiveMesh3D` says.
pub const Primitive = struct {
    shape: Shape,
    size: Vec3 = .one,
    radius: f32 = 0.5,
    height: f32 = 2,
    rings: u32 = 16,
    segments: u32 = 32,

    pub const Shape = enum(u8) { box, sphere, plane, cylinder, capsule };

    pub fn build(self: Primitive, gpa: Allocator) Allocator.Error!Mesh {
        return switch (self.shape) {
            .box => box(gpa, self.size),
            .plane => plane(gpa, .init(self.size.x, self.size.z)),
            .sphere => sphere(gpa, self.radius, self.rings, self.segments),
            .cylinder => cylinder(gpa, self.radius, self.height, self.segments),
            .capsule => capsule(gpa, self.radius, self.height, self.rings, self.segments),
        };
    }

    /// The numbers that make its mesh, and only those: a sphere's size
    /// changes nothing of it.
    fn key(self: Primitive) PrimitiveKey {
        var out: PrimitiveKey = .{ .shape = self.shape };
        switch (self.shape) {
            .box => out.numbers = .{ @bitCast(self.size.x), @bitCast(self.size.y), @bitCast(self.size.z), 0, 0 },
            .plane => out.numbers = .{ @bitCast(self.size.x), @bitCast(self.size.z), 0, 0, 0 },
            .sphere => out.numbers = .{ @bitCast(self.radius), self.rings, self.segments, 0, 0 },
            .cylinder => out.numbers = .{ @bitCast(self.radius), @bitCast(self.height), self.segments, 0, 0 },
            .capsule => out.numbers = .{ @bitCast(self.radius), @bitCast(self.height), self.rings, self.segments, 0 },
        }
        return out;
    }
};

const PrimitiveKey = struct {
    shape: Primitive.Shape,
    numbers: [5]u32 = @splat(0),
};

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// Every triangle faces the way its corners' normals do: outward, on a
/// closed shape.
fn expectFacingOut(mesh: Mesh) !void {
    var at: usize = 0;
    while (at < mesh.indices.len) : (at += 3) {
        const v = [3]Vertex{ mesh.vertices[mesh.indices[at]], mesh.vertices[mesh.indices[at + 1]], mesh.vertices[mesh.indices[at + 2]] };
        const a = Vec3.fromArray(v[0].position);
        const b = Vec3.fromArray(v[1].position);
        const c = Vec3.fromArray(v[2].position);
        const facing = b.sub(a).cross(c.sub(a));
        const said = Vec3.fromArray(v[0].normal).add(.fromArray(v[1].normal)).add(.fromArray(v[2].normal));
        try testing.expect(facing.lenSq() > 0);
        try testing.expect(facing.dot(said) > 0);
    }
}

test "a box is six sides of four corners each, facing out, as big as it was asked" {
    var mesh = try box(testing.allocator, .init(2, 1, 4));
    defer mesh.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 24), mesh.vertices.len);
    try testing.expectEqual(@as(usize, 12), mesh.triangleCount());
    try testing.expect(mesh.bounds.approxEql(.init(.init(-1, -0.5, -2), .init(1, 0.5, 2))));
    try expectFacingOut(mesh);
}

test "a plane faces up, and a sphere, a cylinder and a capsule face out, as big as they were asked" {
    var floor = try plane(testing.allocator, .init(4, 2));
    defer floor.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 2), floor.triangleCount());
    try testing.expect(floor.bounds.approxEql(.init(.init(-2, 0, -1), .init(2, 0, 1))));
    try expectFacingOut(floor);

    var ball = try sphere(testing.allocator, 2, 8, 12);
    defer ball.deinit(testing.allocator);
    for (ball.vertices) |v| try testing.expectApproxEqAbs(@as(f32, 2), Vec3.fromArray(v.position).len(), 1e-4);
    // Two poles of one triangle per column, and two a column between.
    try testing.expectEqual(@as(usize, 12 * 2 + 12 * 6 * 2), ball.triangleCount());
    try expectFacingOut(ball);

    var tube = try cylinder(testing.allocator, 0.5, 3, 16);
    defer tube.deinit(testing.allocator);
    try testing.expect(tube.bounds.approxEql(.init(.init(-0.5, -1.5, -0.5), .init(0.5, 1.5, 0.5))));
    try expectFacingOut(tube);

    var pill = try capsule(testing.allocator, 0.5, 2, 8, 16);
    defer pill.deinit(testing.allocator);
    try testing.expect(pill.bounds.approxEql(.init(.init(-0.5, -1, -0.5), .init(0.5, 1, 0.5))));
    try expectFacingOut(pill);

    // Too few cuts are as few as make a shape.
    var least = try sphere(testing.allocator, 1, 0, 0);
    defer least.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, (min_rings + 1) * (min_segments + 1)), least.vertices.len);
}

test "a mesh's file reads back as it was written, and one that is not whole is refused" {
    var mesh = try box(testing.allocator, .init(1, 2, 3));
    defer mesh.deinit(testing.allocator);
    const bytes = try write(testing.allocator, mesh);
    defer testing.allocator.free(bytes);
    var back = try read(testing.allocator, bytes);
    defer back.deinit(testing.allocator);
    try testing.expectEqualSlices(u32, mesh.indices, back.indices);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(mesh.vertices), std.mem.sliceAsBytes(back.vertices));
    try testing.expect(mesh.bounds.approxEql(back.bounds));
    try testing.expectEqual(mesh.uv2_texels, back.uv2_texels);
    try testing.expectEqual(@as(usize, 1), back.surfaces.len);
    try testing.expectEqual(@as(u32, 36), back.surfaces[0].index_count);

    try testing.expectError(error.BadMesh, read(testing.allocator, bytes[0 .. bytes.len - 1]));
    try testing.expectError(error.BadMesh, read(testing.allocator, "FXMESH99"));
    // A surface that is not the indices: its count, before the count of
    // levels and its material's path, none.
    const broken = try testing.allocator.dupe(u8, bytes);
    defer testing.allocator.free(broken);
    std.mem.writeInt(u32, broken[broken.len - 12 ..][0..4], 99, .little);
    try testing.expectError(error.BadMesh, read(testing.allocator, broken));
}

test "a mesh's coarser levels go to its file and back, and a level naming no vertex is refused" {
    const gpa = testing.allocator;
    var made = try sphereOf(gpa);
    defer made.deinit(gpa);
    made.lods = try @import("lods.zig").make(gpa, made.vertices, made.indices, made.surfaces, &.{});
    try testing.expect(made.lods.len >= 2);
    const bytes = try write(gpa, made);
    defer gpa.free(bytes);
    var back = try read(gpa, bytes);
    defer back.deinit(gpa);
    try testing.expectEqual(made.lods.len, back.lods.len);
    for (made.lods, back.lods) |a, b| {
        try testing.expectEqualSlices(u32, a.indices, b.indices);
        try testing.expectEqual(a.distance, b.distance);
        try testing.expectEqual(a.surfaces[0].index_count, b.surfaces[0].index_count);
    }
    // The last level's last index - before its surface's material, none -
    // past the vertices.
    const broken = try gpa.dupe(u8, bytes);
    defer gpa.free(broken);
    std.mem.writeInt(u32, broken[broken.len - 8 ..][0..4], @intCast(made.vertices.len), .little);
    try testing.expectError(error.BadMesh, read(gpa, broken));
}

test "a mesh's surfaces' materials go to its file by their paths, and a name cut short is refused" {
    const gpa = testing.allocator;
    var made = try box(gpa, .init(1, 1, 1));
    defer made.deinit(gpa);
    // Two surfaces: half its triangles each.
    gpa.free(made.surfaces);
    made.surfaces = try gpa.dupe(Surface, &.{ .{ .first_index = 0, .index_count = 18 }, .{ .first_index = 18, .index_count = 18 } });
    const bytes = try writeNamed(gpa, made, &.{"res://materials/brick.mat3d"});
    defer gpa.free(bytes);
    const named = try readNamed(gpa, bytes);
    defer {
        named.freeMaterials(gpa);
        var back = named.mesh;
        back.deinit(gpa);
    }
    try testing.expectEqual(@as(usize, 2), named.materials.len);
    try testing.expectEqualStrings("res://materials/brick.mat3d", named.materials[0]);
    try testing.expectEqualStrings("", named.materials[1]);
    try testing.expectEqual(@as(u32, 18), named.mesh.surfaces[1].first_index);
    // The second's length cut in two.
    try testing.expectError(error.BadMesh, readNamed(gpa, bytes[0 .. bytes.len - 2]));
}

/// A ball dense enough to have levels.
fn sphereOf(gpa: Allocator) !Mesh {
    var primitive: Primitive = .{ .shape = .sphere, .radius = 1, .rings = 64, .segments = 96 };
    primitive.segments = @min(primitive.segments, max_segments);
    primitive.rings = @min(primitive.rings, max_rings);
    return primitive.build(gpa);
}

test "a mesh's file of the first version still reads, as one white surface" {
    // One triangle: eight numbers a vertex and no surfaces.
    var bytes: std.ArrayList(u8) = .empty;
    defer bytes.deinit(testing.allocator);
    try bytes.appendSlice(testing.allocator, "FXMESH01");
    const ints = [_]u32{ 3, 3 };
    for (ints) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    const numbers = [_]f32{ 0, 0, 0, 1, 1, 0 } ++ [_]f32{ 0, 0, 0, 0, 0, 1, 0, 0 } ++ [_]f32{ 1, 0, 0, 0, 0, 1, 1, 0 } ++ [_]f32{ 0, 1, 0, 0, 0, 1, 0, 1 };
    for (numbers) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    const indices = [_]u32{ 0, 1, 2 };
    for (indices) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    var mesh = try read(testing.allocator, bytes.items);
    defer mesh.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 3), mesh.vertices.len);
    try testing.expectEqual([4]u8{ 255, 255, 255, 255 }, mesh.vertices[1].color);
    try testing.expectEqual(@as(u32, 3), mesh.surfaces[0].index_count);
}

test "a mesh's file of the third version still reads, with no lightmap UVs" {
    var mesh = try box(testing.allocator, .init(1, 1, 1));
    defer mesh.deinit(testing.allocator);
    // The same file, but for the count of texels and each vertex's lightmap UV.
    var bytes: std.ArrayList(u8) = .empty;
    defer bytes.deinit(testing.allocator);
    try bytes.appendSlice(testing.allocator, "FXMESH03");
    for ([_]u32{ @intCast(mesh.vertices.len), @intCast(mesh.indices.len), 1 }) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    for (mesh.bounds.min.array() ++ mesh.bounds.max.array()) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    for (mesh.vertices) |v| {
        for (v.position ++ v.normal ++ v.uv) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
        try bytes.appendSlice(testing.allocator, &v.color);
        for (v.tangent) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    }
    for (mesh.indices) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    for ([_]u32{ 0, @intCast(mesh.indices.len) }) |n| try bytes.appendSlice(testing.allocator, std.mem.asBytes(&n));
    var back = try read(testing.allocator, bytes.items);
    defer back.deinit(testing.allocator);
    try testing.expectEqual(@as(u32, 0), back.uv2_texels);
    try testing.expectEqual([2]f32{ 0, 0 }, back.vertices[5].uv2);
    try testing.expectEqual(mesh.vertices[5].tangent, back.vertices[5].tangent);
}

test "a skinned mesh's bones go to its file and back, and its box follows them" {
    var mesh = try box(testing.allocator, .init(1, 1, 1));
    defer mesh.deinit(testing.allocator);
    // The bottom four corners on the first bone, the top on the second.
    mesh.skin = try testing.allocator.alloc(SkinVertex, mesh.vertices.len);
    for (mesh.vertices, mesh.skin) |v, *bones| bones.* = .{ .joints = .{ if (v.position[1] > 0) 1 else 0, 0, 0, 0 } };
    const binds = [_]math.Mat4{ .identity, .fromTranslation(.init(0, -0.5, 0)) };
    mesh.bone_bounds = try boneBounds(testing.allocator, mesh.vertices, mesh.skin, &binds);
    // The second bone's box is the top face, in its own space: at its height nought.
    try testing.expectApproxEqAbs(@as(f32, 0), mesh.bone_bounds[1].max.y, 1e-6);

    const bytes = try write(testing.allocator, mesh);
    defer testing.allocator.free(bytes);
    var back = try read(testing.allocator, bytes);
    defer back.deinit(testing.allocator);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(mesh.skin), std.mem.sliceAsBytes(back.skin));
    try testing.expectEqual(@as(usize, 2), back.bone_bounds.len);
    try testing.expect(back.bone_bounds[1].approxEql(mesh.bone_bounds[1]));

    // The second bone lifted two: the top goes with it, and the box with that.
    const lifted = [_]math.Mat4{ .identity, .fromTranslation(.init(0, 2.5, 0)) };
    const bent = back.bentBounds(&lifted);
    try testing.expectApproxEqAbs(@as(f32, 2.5), bent.max.y, 1e-5);
    try testing.expectApproxEqAbs(@as(f32, -0.5), bent.min.y, 1e-5);

    // A bone past what the file's skin has is refused.
    const broken = try testing.allocator.dupe(u8, bytes);
    defer testing.allocator.free(broken);
    const first_bones = header_size + mesh.vertices.len * vertex_size;
    broken[first_bones] = 7;
    try testing.expectError(error.BadMesh, read(testing.allocator, broken));
}

test "a skin of more bones than a draw takes goes to its file and back with its sets" {
    const gpa = testing.allocator;
    var cube = try box(gpa, .init(1, 1, 1));
    defer cube.deinit(gpa);
    // Each corner on a bone of its own, far past a draw's.
    var vertices: std.ArrayList(Vertex) = .empty;
    defer vertices.deinit(gpa);
    try vertices.appendSlice(gpa, cube.vertices);
    var skin: std.ArrayList(SkinVertex) = .empty;
    defer skin.deinit(gpa);
    for (0..vertices.items.len) |v| try skin.append(gpa, .{ .joints = .{ @intCast(300 + v * 40), 0, 0, 0 } });
    const indices = try gpa.dupe(u32, cube.indices);
    try testing.expect(bone_sets.needed(skin.items));
    var pieces = try bone_sets.split(gpa, &vertices, &skin, indices, cube.surfaces);
    defer pieces.deinit(gpa);
    var mesh = Mesh.adopt(try vertices.toOwnedSlice(gpa), indices, pieces.takeSurfaces()) catch unreachable;
    defer mesh.deinit(gpa);
    mesh.skin = try skin.toOwnedSlice(gpa);
    mesh.bone_sets = pieces.takeSets();
    const binds = try gpa.alloc(math.Mat4, 300 + mesh.vertices.len * 40);
    defer gpa.free(binds);
    @memset(binds, .identity);
    mesh.bone_bounds = try boneBounds(gpa, mesh.vertices, mesh.skin, binds);

    const bytes = try write(gpa, mesh);
    defer gpa.free(bytes);
    var back = try read(gpa, bytes);
    defer back.deinit(gpa);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(mesh.skin), std.mem.sliceAsBytes(back.skin));
    try testing.expectEqual(mesh.bone_sets.len, back.bone_sets.len);
    for (mesh.bone_sets, back.bone_sets) |set, read_set| try testing.expectEqualSlices(u16, set.bones, read_set.bones);
    for (mesh.surfaces, back.surfaces) |surface, read_surface| try testing.expectEqual(surface.bone_set, read_surface.bone_set);

    // A surface of a set the file does not have is refused.
    const broken = try gpa.dupe(u8, bytes);
    defer gpa.free(broken);
    const first_set = header_size + mesh.vertices.len * vertex_size + mesh.vertices.len * skin_vertex_size + mesh.indices.len * 4 + 8;
    std.mem.writeInt(u32, broken[first_set..][0..4], 99, .little);
    try testing.expectError(error.BadMesh, read(gpa, broken));
}

test "a skin of the eighth version, its bones in a byte each, still reads" {
    var mesh = try box(testing.allocator, .init(1, 1, 1));
    defer mesh.deinit(testing.allocator);
    mesh.skin = try testing.allocator.alloc(SkinVertex, mesh.vertices.len);
    for (mesh.skin, 0..) |*bones, v| bones.* = .{ .joints = .{ @intCast(v % 2), 0, 0, 0 } };
    const binds = [_]math.Mat4{ .identity, .identity };
    mesh.bone_bounds = try boneBounds(testing.allocator, mesh.vertices, mesh.skin, &binds);
    const bytes = try write(testing.allocator, mesh);
    defer testing.allocator.free(bytes);
    // The same as the eighth version wrote it: a byte a bone, two numbers
    // a surface, and no count of sets at the end.
    var old: std.ArrayList(u8) = .empty;
    defer old.deinit(testing.allocator);
    const skin_at = header_size + mesh.vertices.len * vertex_size;
    try old.appendSlice(testing.allocator, "FXMESH08");
    try old.appendSlice(testing.allocator, bytes[magic.len..skin_at]);
    for (0..mesh.vertices.len) |v| {
        const at = skin_at + v * skin_vertex_size;
        for (0..4) |c| try old.append(testing.allocator, bytes[at + c * 2]);
        try old.appendSlice(testing.allocator, bytes[at + 8 ..][0..16]);
    }
    const indices_at = skin_at + mesh.vertices.len * skin_vertex_size;
    const surfaces_at = indices_at + mesh.indices.len * 4;
    try old.appendSlice(testing.allocator, bytes[indices_at..surfaces_at]);
    for (0..mesh.surfaces.len) |i| try old.appendSlice(testing.allocator, bytes[surfaces_at + i * 12 ..][0..8]);
    try old.appendSlice(testing.allocator, bytes[surfaces_at + mesh.surfaces.len * 12 .. bytes.len - 4]);
    var back = try read(testing.allocator, old.items);
    defer back.deinit(testing.allocator);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(mesh.skin), std.mem.sliceAsBytes(back.skin));
    try testing.expectEqual(@as(usize, 0), back.bone_sets.len);
    try testing.expectEqual(no_bone_set, back.surfaces[0].bone_set);
}

test "a mesh's file of the fourth version still reads, with no skin" {
    var mesh = try box(testing.allocator, .init(1, 1, 1));
    defer mesh.deinit(testing.allocator);
    const bytes = try write(testing.allocator, mesh);
    defer testing.allocator.free(bytes);
    // The same, but for the count of bones, each surface's bone set, and
    // what comes after its surfaces.
    var old: std.ArrayList(u8) = .empty;
    defer old.deinit(testing.allocator);
    try old.appendSlice(testing.allocator, "FXMESH04");
    try old.appendSlice(testing.allocator, bytes[magic.len .. magic.len + 16]);
    const surfaces_at = header_size + mesh.vertices.len * vertex_size + mesh.indices.len * 4;
    try old.appendSlice(testing.allocator, bytes[magic.len + 20 .. surfaces_at]);
    for (0..mesh.surfaces.len) |i| try old.appendSlice(testing.allocator, bytes[surfaces_at + i * 12 ..][0..8]);
    var back = try read(testing.allocator, old.items);
    defer back.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 0), back.skin.len);
    try testing.expectEqualSlices(u32, mesh.indices, back.indices);
}

test "every shape made from numbers has lightmap UVs where no two triangles overlap" {
    for ([_]Primitive.Shape{ .box, .plane, .sphere, .cylinder, .capsule }) |shape| {
        var made = try (Primitive{ .shape = shape, .size = .init(1, 2, 3) }).build(testing.allocator);
        defer made.deinit(testing.allocator);
        try testing.expect(made.uv2_texels > 0);
        for (made.vertices) |v| {
            try testing.expect(v.uv2[0] >= 0 and v.uv2[0] <= 1 and v.uv2[1] >= 0 and v.uv2[1] <= 1);
        }
        try testing.expectEqual(@as(usize, 0), try lightmap_uv.overlaps(testing.allocator, made, made.uv2_texels * 2));
    }
}

test "a tangent runs along the pictures' first coordinate, square to the normal" {
    // u runs up the triangle, v to the left: the tangent is up, and the
    // bitangent the way the normal and the tangent say.
    var tri = [_]Vertex{
        .{ .position = .{ 0, 0, 0 }, .normal = .{ 0, 0, 1 }, .uv = .{ 0, 0 } },
        .{ .position = .{ 0, 1, 0 }, .normal = .{ 0, 0, 1 }, .uv = .{ 1, 0 } },
        .{ .position = .{ -1, 0, 0 }, .normal = .{ 0, 0, 1 }, .uv = .{ 0, 1 } },
    };
    computeTangents(&tri, &.{ 0, 1, 2 });
    for (tri) |v| try testing.expectEqual([4]f32{ 0, 1, 0, 1 }, v.tangent);
    // Mirrored pictures turn the bitangent round.
    tri[2].uv = .{ 0, -1 };
    computeTangents(&tri, &.{ 0, 1, 2 });
    try testing.expectEqual(@as(f32, -1), tri[0].tangent[3]);

    // Every shape's are whole, and square to its normals.
    for ([_]Primitive.Shape{ .box, .plane, .sphere, .cylinder, .capsule }) |shape| {
        var made = try (Primitive{ .shape = shape }).build(testing.allocator);
        defer made.deinit(testing.allocator);
        for (made.vertices) |v| {
            const t: Vec3 = .init(v.tangent[0], v.tangent[1], v.tangent[2]);
            const n: Vec3 = .init(v.normal[0], v.normal[1], v.normal[2]);
            try testing.expectApproxEqAbs(@as(f32, 1), t.len(), 1e-3);
            try testing.expectApproxEqAbs(@as(f32, 0), t.dot(n), 1e-3);
            try testing.expectEqual(@as(f32, 1), @abs(v.tangent[3]));
        }
    }
}

test "a ray meets a mesh's nearest triangle" {
    var mesh = try box(testing.allocator, .init(2, 2, 2));
    defer mesh.deinit(testing.allocator);
    const t = mesh.intersectRay(.init(.init(0, 0, 5), .init(0, 0, -1))).?;
    try testing.expectApproxEqAbs(@as(f32, 4), t, 1e-5);
    try testing.expect(mesh.intersectRay(.init(.init(3, 0, 5), .init(0, 0, -1))) == null);
}

test "a primitive's mesh is made once for its numbers, and let go once it is not drawn" {
    var meshes: Meshes = .{};
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    defer meshes.deinit(testing.allocator, &device);

    const ball: Primitive = .{ .shape = .sphere, .radius = 1 };
    const first = try meshes.primitive(testing.allocator, ball);
    var bigger = ball;
    bigger.size = .init(9, 9, 9);
    try testing.expectEqual(first, try meshes.primitive(testing.allocator, bigger));
    bigger.radius = 2;
    _ = try meshes.primitive(testing.allocator, bigger);
    try testing.expectEqual(@as(usize, 2), meshes.primitives.count());

    // One drawn each frame stays; the other goes.
    for (0..Meshes.primitive_frames + 60) |_| {
        (try meshes.primitive(testing.allocator, ball)).used = meshes.clock;
        meshes.tick(testing.allocator, &device);
    }
    try testing.expectEqual(@as(usize, 1), meshes.primitives.count());
}

test "every shape made from numbers has lightmap UVs, so a still one is baked into the lightmap" {
    inline for (.{ Primitive.Shape.box, .plane, .sphere, .cylinder, .capsule }) |shape| {
        var made = try (Primitive{ .shape = shape }).build(testing.allocator);
        defer made.deinit(testing.allocator);
        try testing.expect(made.uv2_texels > 0);
        // Every corner somewhere on its square.
        for (made.vertices) |v| try testing.expect(v.uv2[0] >= 0 and v.uv2[0] <= 1 and v.uv2[1] >= 0 and v.uv2[1] <= 1);
    }
}

test "a mesh's morphs move its vertices by their weights, grow its box, and go to its file and back" {
    var mesh = try box(testing.allocator, .init(1, 1, 1));
    defer mesh.deinit(testing.allocator);
    const top = for (mesh.vertices, 0..) |v, at| {
        if (v.position[1] > 0) break at;
    } else unreachable;
    const lift = try testing.allocator.alloc(MorphDelta, 1);
    lift[0] = .{ .vertex = @intCast(top), .position = .{ 0, 1, 0 }, .normal = .{ 1, 0, 0 } };
    const push = try testing.allocator.alloc(MorphDelta, 1);
    push[0] = .{ .vertex = @intCast(top), .position = .{ -0.5, 0, 0 } };
    mesh.morphs = try testing.allocator.alloc(Morph, 2);
    mesh.morphs[0] = .{ .name = try testing.allocator.dupe(u8, "Lift"), .deltas = lift };
    mesh.morphs[1] = .{ .name = try testing.allocator.dupe(u8, "Push"), .deltas = push };
    mesh.growForMorphs();
    // Grown up by one and to the left by a half, as both together reach.
    try testing.expectApproxEqAbs(@as(f32, 1.5), mesh.bounds.max.y, 1e-6);
    try testing.expectApproxEqAbs(@as(f32, -1), mesh.bounds.min.x, 1e-6);
    try testing.expectEqual(@as(?usize, 1), mesh.morphIndex("Push"));
    try testing.expectEqual(@as(?usize, null), mesh.morphIndex("Smile"));

    const out = try testing.allocator.alloc(Vertex, mesh.vertices.len);
    defer testing.allocator.free(out);
    mesh.blendMorphs(&.{ 0.5, 1 }, out);
    const rest = mesh.vertices[top];
    try testing.expectApproxEqAbs(rest.position[1] + 0.5, out[top].position[1], 1e-6);
    try testing.expectApproxEqAbs(rest.position[0] - 0.5, out[top].position[0], 1e-6);
    // Its normal turned half way to x, and one long.
    try testing.expectApproxEqAbs(@as(f32, 1), Vec3.fromArray(out[top].normal).len(), 1e-5);
    try testing.expect(out[top].normal[0] > 0);
    // What no morph moves, and every vertex at no weight, stays.
    try testing.expectEqual(mesh.vertices[(top + 1) % mesh.vertices.len].position, out[(top + 1) % mesh.vertices.len].position);
    mesh.blendMorphs(&.{}, out);
    try testing.expectEqual(rest.position, out[top].position);

    const bytes = try write(testing.allocator, mesh);
    defer testing.allocator.free(bytes);
    var back = try read(testing.allocator, bytes);
    defer back.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 2), back.morphs.len);
    try testing.expectEqualStrings("Push", back.morphs[1].name);
    try testing.expectEqualSlices(u8, std.mem.sliceAsBytes(lift), std.mem.sliceAsBytes(back.morphs[0].deltas));
    try testing.expect(back.bounds.approxEql(mesh.bounds));

    // A morph that moves a vertex past the mesh's is refused.
    const broken = try testing.allocator.dupe(u8, bytes);
    defer testing.allocator.free(broken);
    // Before its last two deltas, "Push" and its length, and the count
    // of bone sets at the end.
    const first_delta = bytes.len - 4 - 2 * morph_delta_size - 4 - "Push".len - 4;
    std.mem.writeInt(u32, broken[first_delta..][0..4], 999, .little);
    try testing.expectError(error.BadMesh, read(testing.allocator, broken));
}
