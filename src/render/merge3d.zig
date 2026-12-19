// SPDX-License-Identifier: MIT OR Apache-2.0

//! Still meshes of one material, near one another, made into one mesh: a
//! draw for the lot of them, where each would be a draw of its own - a
//! level's many small things, each its own mesh, that instancing cannot
//! join as they are not the same mesh.
//!
//! A `Batch` is the meshes of one cell of the world - `cell` metres a side
//! - that share a material and how they are drawn, each moved to where it
//! stands and put in one mesh. The renderer makes them of its still meshes
//! (`culling.Still`) whenever it makes their tree again, and draws a batch
//! in its members' place while every one of them stands there as it did:
//! when one moves, or is hidden, or its look changes, the batch is left
//! and its members drawn one by one until it is made again.
//!
//! Only a mesh of one surface, with no coarser levels and no skin, and with
//! a plain solid material is merged; and none the lightmap holds, as each
//! has its own place in it. Its light from everywhere is the probes' at the
//! middle of the batch, and its lamps the batch's - why a cell is small.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const math = @import("fluxion_math");
const mesh = @import("mesh.zig");
const MaterialHandle = @import("materials.zig").MaterialHandle;
const inherited = @import("../scene/inherited.zig");

const Aabb = math.Aabb;
const Vec3 = math.Vec3;
const Mat4 = math.Mat4;

/// A cell's side, in metres.
pub const cell = 6.0;
/// The most vertices a mesh has to be merged: past it, it is a draw worth
/// its own.
pub const most_vertices = 4096;

/// What a batch's members share: where they are, by cell, their material,
/// and every way they are drawn alike.
pub const Key = struct {
    cell: [3]i32,
    material: MaterialHandle,
    layers: u32,
    cast_shadow: bool,
    gi_mode: u8,
    render_layers: u32,
    shadows: u8,
    unshaded: bool,
};

/// The cell `box`'s middle is in.
pub fn cellOf(box: Aabb) [3]i32 {
    const middle = box.center();
    return .{
        @intFromFloat(@floor(middle.x / cell)),
        @intFromFloat(@floor(middle.y / cell)),
        @intFromFloat(@floor(middle.z / cell)),
    };
}

/// Whether an entity's looks, with everything above it counted, are those
/// its batch was made with: seen, untinted, and alike in the rest.
pub fn looksAlike(a: inherited.Resolved, b: inherited.Resolved) bool {
    return a.visible == b.visible and std.meta.eql(a.modulate, b.modulate) and a.render_layers == b.render_layers and a.unshaded == b.unshaded and a.shadows == b.shadows;
}

/// Meshes made one.
pub const Batch = struct {
    key: Key,
    /// The still meshes' entries in it, and a number for the list: a batch
    /// whose list is as it was is not made again.
    members: std.ArrayList(u32) = .empty,
    made_of: u64 = 0,
    /// The mesh they make, and its box.
    kept: ?mesh.Kept = null,
    bounds: Aabb = .empty,
    /// What its members look like, with everything above them counted:
    /// the first's when it was made.
    looks: inherited.Resolved = .{},
    /// Whether it is drawn in its members' place: none of them moved since
    /// it was made. And whether it is drawn in their place this frame -
    /// every one of them seen and looking as it was - and the frame it was
    /// gathered.
    live: bool = false,
    now: bool = false,
    gathered: u32 = 0,

    pub fn deinit(self: *Batch, gpa: Allocator, device: anytype) void {
        self.members.deinit(gpa);
        if (self.kept) |*held| held.deinit(gpa, device);
        self.* = undefined;
    }

    /// Its mesh let go of: what it draws is drawn by its members again.
    pub fn drop(self: *Batch, gpa: Allocator, device: anytype) void {
        if (self.kept) |*held| held.deinit(gpa, device);
        self.kept = null;
        self.live = false;
        self.made_of = 0;
    }
};

/// A number for a list of members.
pub fn fingerprint(members: []const u32) u64 {
    return std.hash.Wyhash.hash(members.len, std.mem.sliceAsBytes(members));
}

/// One mesh of `parts`, each `vertices` and `indices` placed by `model`:
/// its normals and tangents turned as the place turns them.
pub fn merge(gpa: Allocator, parts: anytype, material: MaterialHandle) (Allocator.Error || error{BadMesh})!mesh.Mesh {
    var vertex_count: usize = 0;
    var index_count: usize = 0;
    for (parts) |part| {
        vertex_count += part.vertices.len;
        index_count += part.indices.len;
    }
    const vertices = try gpa.alloc(mesh.Vertex, vertex_count);
    errdefer gpa.free(vertices);
    const indices = try gpa.alloc(u32, index_count);
    errdefer gpa.free(indices);
    var v: usize = 0;
    var i: usize = 0;
    for (parts) |part| {
        const base: u32 = @intCast(v);
        for (part.indices) |index| {
            indices[i] = base + index;
            i += 1;
        }
        const turn = turnOf(part.model);
        for (part.vertices) |vertex| {
            var placed = vertex;
            placed.position = part.model.mulPoint(.init(vertex.position[0], vertex.position[1], vertex.position[2])).array();
            placed.normal = turn.normal.mulVec3(.init(vertex.normal[0], vertex.normal[1], vertex.normal[2])).norm().array();
            const along = turn.linear.mulVec3(.init(vertex.tangent[0], vertex.tangent[1], vertex.tangent[2])).norm();
            placed.tangent = .{ along.x, along.y, along.z, vertex.tangent[3] * turn.handed };
            vertices[v] = placed;
            v += 1;
        }
    }
    const surfaces = try gpa.alloc(mesh.Surface, 1);
    errdefer gpa.free(surfaces);
    surfaces[0] = .{ .first_index = 0, .index_count = @intCast(index_count), .material = material };
    return mesh.Mesh.adopt(vertices, indices, surfaces);
}

/// How a place turns directions: its own three axes, the inverse
/// transpose of them for a normal, and minus one for a mirrored place.
fn turnOf(model: Mat4) struct { linear: math.Mat3, normal: math.Mat3, handed: f32 } {
    const c = model.cols;
    const linear: math.Mat3 = .fromCols(c[0].xyz(), c[1].xyz(), c[2].xyz());
    const det = c[0].xyz().dot(c[1].xyz().cross(c[2].xyz()));
    return .{
        .linear = linear,
        .normal = model.normalMatrix() orelse linear,
        .handed = if (det < 0) -1 else 1,
    };
}

test "merged meshes are each where its place puts it, its indices after the ones before" {
    const gpa = testing.allocator;
    var one = try mesh.box(gpa, .one);
    defer one.deinit(gpa);
    const Part = struct { vertices: []const mesh.Vertex, indices: []const u32, model: Mat4 };
    const parts = [_]Part{
        .{ .vertices = one.vertices, .indices = one.indices, .model = .fromTrs(.init(10, 0, 0), .identity, .one) },
        .{ .vertices = one.vertices, .indices = one.indices, .model = .fromTrs(.init(0, 0, -4), .identity, .splat(2)) },
    };
    var made = try merge(gpa, &parts, .none);
    defer made.deinit(gpa);
    try testing.expectEqual(one.vertices.len * 2, made.vertices.len);
    try testing.expectEqual(one.indices.len * 2, made.indices.len);
    try testing.expectEqual(@as(u32, @intCast(one.vertices.len)) + one.indices[0], made.indices[one.indices.len]);
    try testing.expectApproxEqAbs(@as(f32, -1), made.bounds.min.x, 1e-5);
    try testing.expectApproxEqAbs(@as(f32, -5), made.bounds.min.z, 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 10.5), made.bounds.max.x, 1e-5);
    // Scaled up evenly, its normals still a unit long.
    const n = made.vertices[one.vertices.len].normal;
    try testing.expectApproxEqAbs(@as(f32, 1), Vec3.init(n[0], n[1], n[2]).len(), 1e-5);
}

test "a box's cell is the one its middle is in" {
    try testing.expectEqual([3]i32{ 0, 0, -1 }, cellOf(.fromCenterExtents(.init(1, 1, -1), .splat(3))));
    try testing.expectEqual([3]i32{ 1, -1, 0 }, cellOf(.fromCenterExtents(.init(7, -0.5, 5.9), .splat(0.1))));
}
