// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the 3D layer leaves out beyond what the camera's frustum does: a
//! tree of the still meshes' boxes, tested against a frustum a branch at a
//! time (`Tree`); a mesh too small on the screen to be worth its draw
//! (`Settings.small_pixels`); a mesh hidden behind the near walls - drawn
//! into a small depth picture on the CPU (`Occlusion`) - and still meshes
//! of one material merged into fewer draws (`Settings.merge`).
//!
//! The renderer keeps a mesh in the tree once it has stood still a few
//! frames: its place and box are kept with it, so a frame neither works
//! them out again nor looks at it at all where its branch is off the
//! camera. What moves is gathered as before, every frame.

const std = @import("std");
const builtin = @import("builtin");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const math = @import("fluxion_math");
const mesh = @import("mesh.zig");
const ecs = @import("fluxion_ecs");
const hierarchy = @import("../scene/hierarchy.zig");
const components = @import("../scene/components.zig");
const Transform3D = components.Transform3D;
const MeshInstance3D = components.MeshInstance3D;
const Aabb = math.Aabb;
const Vec3 = math.Vec3;
const Mat4 = math.Mat4;

/// Which of them is on, and how small is too small.
pub const Settings = struct {
    /// The still meshes kept in a tree of boxes, a branch outside the
    /// frustum left out whole: see `Tree`.
    tree: bool = true,
    /// A mesh whose box covers fewer pixels a side than this on the screen
    /// is not drawn, nor its shadow; nought draws everything however small.
    small_pixels: f32 = 0,
    /// A mesh hidden behind the near walls is not drawn: see `Occlusion`.
    occlusion: bool = true,
    /// Still meshes of one material merged into fewer draws.
    merge: bool = false,
};

// -------------------------------------------------------------------------
// The tree
// -------------------------------------------------------------------------

/// Boxes, each with a number of the caller's, in a tree of boxes round
/// them: what meets a frustum or a box found a branch at a time. Built
/// whole from what it holds (`build`), as the still meshes change seldom.
pub const Tree = struct {
    nodes: std.ArrayList(Node) = .empty,
    /// The leaves' boxes and numbers, in the order the nodes take them.
    boxes: std.ArrayList(Aabb) = .empty,
    items: std.ArrayList(u32) = .empty,

    /// A branch, or a run of leaves.
    const Node = struct {
        box: Aabb,
        /// A branch's two halves are `first` and `first + 1`; a leaf's run
        /// is `count` leaves from `first`.
        first: u32,
        count: u32,
    };

    /// How many leaves a node holds before it is split.
    const leaf_size = 8;

    pub fn deinit(self: *Tree, gpa: Allocator) void {
        self.nodes.deinit(gpa);
        self.boxes.deinit(gpa);
        self.items.deinit(gpa);
        self.* = undefined;
    }

    pub fn len(self: *const Tree) usize {
        return self.items.items.len;
    }

    /// The tree of `boxes`, each with its number in `items`, made again.
    pub fn build(self: *Tree, gpa: Allocator, boxes: []const Aabb, items: []const u32) Allocator.Error!void {
        std.debug.assert(boxes.len == items.len);
        self.nodes.clearRetainingCapacity();
        try self.boxes.resize(gpa, boxes.len);
        try self.items.resize(gpa, items.len);
        @memcpy(self.boxes.items, boxes);
        @memcpy(self.items.items, items);
        if (boxes.len == 0) return;
        try self.nodes.ensureTotalCapacity(gpa, 2 * (boxes.len / leaf_size + 1));
        try self.nodes.append(gpa, .{ .box = .empty, .first = 0, .count = @intCast(boxes.len) });
        try self.split(gpa, 0);
    }

    /// Node `at` given its box, and split along its longest side at the
    /// middle of its leaves' middles, until a few are left.
    fn split(self: *Tree, gpa: Allocator, at: u32) Allocator.Error!void {
        const node = self.nodes.items[at];
        const first = node.first;
        const count = node.count;
        var box: Aabb = .empty;
        var middles: Aabb = .empty;
        for (self.boxes.items[first..][0..count]) |b| {
            box = box.unionWith(b);
            middles = middles.expand(b.center());
        }
        self.nodes.items[at].box = box;
        if (count <= leaf_size) return;
        const size = middles.max.sub(middles.min);
        const axis: usize = if (size.x >= size.y and size.x >= size.z) 0 else if (size.y >= size.z) 1 else 2;
        // The leaves ordered along it, halved by count: never an empty half.
        const Order = struct {
            axis: usize,
            fn lessThan(ctx: @This(), a: Pair, b: Pair) bool {
                return a.box.center().array()[ctx.axis] < b.box.center().array()[ctx.axis];
            }
        };
        const pairs = try gpa.alloc(Pair, count);
        defer gpa.free(pairs);
        for (pairs, self.boxes.items[first..][0..count], self.items.items[first..][0..count]) |*p, b, n| p.* = .{ .box = b, .item = n };
        std.sort.heap(Pair, pairs, Order{ .axis = axis }, Order.lessThan);
        for (pairs, self.boxes.items[first..][0..count], self.items.items[first..][0..count]) |p, *b, *n| {
            b.* = p.box;
            n.* = p.item;
        }
        const half = count / 2;
        const children: u32 = @intCast(self.nodes.items.len);
        try self.nodes.append(gpa, .{ .box = .empty, .first = first, .count = half });
        try self.nodes.append(gpa, .{ .box = .empty, .first = first + half, .count = count - half });
        self.nodes.items[at] = .{ .box = box, .first = children, .count = 0 };
        try self.split(gpa, children);
        try self.split(gpa, children + 1);
    }

    const Pair = struct { box: Aabb, item: u32 };

    /// Each number whose box `frustum` may see, given to `found`: a branch
    /// wholly outside is passed over, one wholly inside given whole without
    /// a test of its leaves.
    pub fn inFrustum(self: *const Tree, frustum: math.Frustum, context: anytype, comptime found: fn (@TypeOf(context), u32) anyerror!void) anyerror!void {
        return self.search(frustum, null, context, found);
    }

    /// What a sun's view searches for as well as its frustum: a box whose
    /// shadow falls in what the camera sees - see `shadowMisses`.
    pub const Shadowed = struct { seen: math.Frustum, shine: Vec3 };

    /// `inFrustum`, and with `shadowed`, only what casts a shadow where the
    /// camera sees: a branch whose shadow misses it passed over whole.
    pub fn search(self: *const Tree, frustum: math.Frustum, shadowed: ?Shadowed, context: anytype, comptime found: fn (@TypeOf(context), u32) anyerror!void) anyerror!void {
        if (self.nodes.items.len == 0) return;
        try self.visit(0, frustum, shadowed, context, found);
    }

    fn visit(self: *const Tree, at: u32, frustum: math.Frustum, shadowed: ?Shadowed, context: anytype, comptime found: fn (@TypeOf(context), u32) anyerror!void) anyerror!void {
        const node = self.nodes.items[at];
        if (shadowed) |held| if (shadowMisses(held.seen, node.box, held.shine)) return;
        const whole = switch (frustum.testAabb(node.box)) {
            .outside => return,
            .inside => true,
            .intersecting => false,
        };
        if (node.count > 0) {
            for (self.boxes.items[node.first..][0..node.count], self.items.items[node.first..][0..node.count]) |b, n| {
                if (!whole and frustum.testAabb(b) == .outside) continue;
                if (shadowed) |held| if (shadowMisses(held.seen, b, held.shine)) continue;
                try found(context, n);
            }
            return;
        }
        // Inside whole, the frustum is not asked again below it.
        const below = if (whole) everything else frustum;
        try self.visit(node.first, below, shadowed, context, found);
        try self.visit(node.first + 1, below, shadowed, context, found);
    }

    /// A frustum everything is inside: no side, as each is nought apart.
    const everything: math.Frustum = .{ .planes = @splat(.{ .normal = .zero, .d = 1 }) };
};

/// Whether the shadow `box` casts in light going along `shine` falls
/// nowhere in `frustum`: the box swept on that way without end is outside
/// one of its sides - the box outside it, and the light going no nearer it.
/// What a sun's view leaves out of what casts into it.
pub fn shadowMisses(frustum: math.Frustum, box: Aabb, shine: Vec3) bool {
    const centre = box.center();
    const extent = box.extents();
    for (frustum.planes) |side| {
        const reach = extent.dot(side.normal.abs());
        if (side.distance(centre) < -reach and side.normal.dot(shine) <= 0) return true;
    }
    return false;
}

// -------------------------------------------------------------------------
// The still meshes
// -------------------------------------------------------------------------

/// Every mesh the renderer has met, kept by its entity: whether it has
/// stood still - its own place, its instance's settings and every place
/// above it as they were - and, once it has for `settle` frames, its place
/// and box kept and its entry in `tree`, which is made again as entries
/// come and go.
pub const Still = struct {
    entries: std.ArrayList(Entry) = .empty,
    /// Each entity's entry by its index, or `none`.
    slots: std.ArrayList(u32) = .empty,
    free: std.ArrayList(u32) = .empty,
    /// Each ancestor's own place as last seen, by its index, and whether it
    /// or one above it moved this frame.
    ancestors: std.ArrayList(Ancestor) = .empty,
    tree: Tree = .{},
    /// This frame's number.
    stamp: u32 = 0,
    /// Entries in the tree that no longer stand still or are gone, and
    /// still ones waiting to go in: the tree is made again for them.
    stale: u32 = 0,
    waiting: u32 = 0,
    since_built: u32 = 0,
    boxes: std.ArrayList(Aabb) = .empty,
    numbers: std.ArrayList(u32) = .empty,
    /// The next entry `recheck_frames` looks at.
    recheck_at: u32 = 0,

    pub const none = std.math.maxInt(u32);
    /// Frames still before a mesh goes into the tree: past any fixed
    /// step's interpolation of where it stopped.
    pub const settle = 4;
    /// Frames between two makings of the tree at most while some wait.
    pub const rebuild_every = 30;
    /// Frames over which every entry in the tree is looked at once again,
    /// a few a frame, for a mesh changed under it.
    pub const recheck_frames = 64;

    pub const Entry = struct {
        entity: ecs.Entity,
        local: Transform3D,
        instance: MeshInstance3D,
        parent: ecs.Entity,
        model: Mat4 = .identity,
        bounds: Aabb = .empty,
        /// The mesh's own box `bounds` was worked out of: when the mesh
        /// changes under it, it is worked out again.
        mesh_bounds: Aabb = .empty,
        /// Frames it has stood still.
        still: u32 = 0,
        in_tree: bool = false,
        alive: bool = true,
        /// The frame it was last found, and last gathered.
        seen: u32 = 0,
        gathered: u32 = 0,
        /// The renderer's batch it is merged into, or `none`: see
        /// `merge3d`.
        batch: u32 = none,
        /// Whether it is big and solid enough to hide what is behind it:
        /// worked out the first time it is asked.
        occluder: enum(u8) { unknown, yes, no } = .unknown,
    };

    const Ancestor = struct {
        entity: ecs.Entity = .none,
        local: Transform3D = .{},
        checked: u32 = 0,
        moved: bool = true,
    };

    pub fn deinit(self: *Still, gpa: Allocator) void {
        self.entries.deinit(gpa);
        self.slots.deinit(gpa);
        self.free.deinit(gpa);
        self.ancestors.deinit(gpa);
        self.tree.deinit(gpa);
        self.boxes.deinit(gpa);
        self.numbers.deinit(gpa);
        self.* = undefined;
    }

    pub fn begin(self: *Still) void {
        self.stamp +%= 1;
        if (self.stamp == 0) self.stamp = 1;
        self.since_built +|= 1;
    }

    /// Whether `entity`, with `local` and `instance` as they are now, is in
    /// the tree and stands still there: then the tree gathers it. Its entry
    /// made, or told it moved, as it is.
    pub fn sync(self: *Still, gpa: Allocator, world: *ecs.World, entity: ecs.Entity, local: Transform3D, instance: MeshInstance3D, bends: bool) Allocator.Error!bool {
        const at = try self.entryOf(gpa, entity, local, instance, world);
        const entry = &self.entries.items[at];
        entry.seen = self.stamp;
        const parent = hierarchy.parentOf(world, entity);
        const stood = !bends and std.meta.eql(entry.local, local) and std.meta.eql(entry.instance, instance) and
            entry.parent.eql(parent) and !(try self.movedAbove(gpa, world, parent));
        if (!stood) {
            entry.local = local;
            entry.instance = instance;
            entry.parent = parent;
            if (entry.in_tree) {
                entry.in_tree = false;
                self.stale += 1;
            } else if (entry.still >= settle) self.waiting -|= 1;
            entry.still = 0;
            entry.occluder = .unknown;
            return false;
        }
        if (entry.still < settle) {
            entry.still += 1;
            if (entry.still == settle) self.waiting += 1;
        }
        return entry.in_tree;
    }

    fn entryOf(self: *Still, gpa: Allocator, entity: ecs.Entity, local: Transform3D, instance: MeshInstance3D, world: *ecs.World) Allocator.Error!u32 {
        if (entity.index < self.slots.items.len) {
            const at = self.slots.items[entity.index];
            if (at != none and self.entries.items[at].entity.eql(entity)) return at;
        } else try self.slots.appendNTimes(gpa, none, entity.index + 1 - self.slots.items.len);
        const fresh: Entry = .{ .entity = entity, .local = local, .instance = instance, .parent = hierarchy.parentOf(world, entity) };
        const at: u32 = if (self.free.pop()) |reused| reused else @intCast(self.entries.items.len);
        if (at == self.entries.items.len) try self.entries.append(gpa, fresh) else self.entries.items[at] = fresh;
        self.slots.items[entity.index] = at;
        return at;
    }

    /// Whether `entity` - an ancestor - or one above it was put elsewhere
    /// this frame: once worked out for each, however many hang from it.
    fn movedAbove(self: *Still, gpa: Allocator, world: *ecs.World, entity: ecs.Entity) Allocator.Error!bool {
        if (entity.isNone()) return false;
        const local = world.get(entity, Transform3D) orelse return false;
        if (entity.index >= self.ancestors.items.len) try self.ancestors.appendNTimes(gpa, .{}, entity.index + 1 - self.ancestors.items.len);
        const slot = &self.ancestors.items[entity.index];
        if (slot.checked == self.stamp and slot.entity.eql(entity)) return slot.moved;
        const own = !(slot.entity.eql(entity) and std.meta.eql(slot.local, local.*));
        slot.* = .{ .entity = entity, .local = local.*, .checked = self.stamp, .moved = own };
        const parent = hierarchy.parentOf(world, entity);
        const above = if (parent.eql(entity)) false else try self.movedAbove(gpa, world, parent);
        self.ancestors.items[entity.index].moved = own or above;
        return own or above;
    }

    /// How many entries the tree holds that still stand there.
    pub fn held(self: *const Still) usize {
        return self.tree.len() -| self.stale;
    }

    /// `entry` taken out of the tree - as though it moved - to go back in
    /// when the tree is made again, its place worked out afresh.
    pub fn leave(self: *Still, entry: *Entry) void {
        if (!entry.in_tree) return;
        entry.in_tree = false;
        entry.occluder = .unknown;
        self.stale += 1;
        self.waiting += 1;
    }

    /// The entries not found this frame let go of.
    pub fn sweep(self: *Still, gpa: Allocator) Allocator.Error!void {
        for (self.entries.items, 0..) |*entry, at| {
            if (!entry.alive or entry.seen == self.stamp) continue;
            entry.alive = false;
            if (entry.in_tree) self.stale += 1 else if (entry.still >= settle) self.waiting -|= 1;
            entry.in_tree = false;
            if (entry.entity.index < self.slots.items.len and self.slots.items[entry.entity.index] == at) self.slots.items[entry.entity.index] = none;
            try self.free.append(gpa, @intCast(at));
        }
    }

    /// Whether the tree should be made again now: some wait for it, or many
    /// in it are stale.
    pub fn wantsBuild(self: *const Still) bool {
        if (self.waiting == 0 and self.stale == 0) return false;
        return self.since_built >= rebuild_every or self.stale * 10 > self.tree.len() + 10;
    }

    /// The tree made again of every entry that stands still: `place` gives
    /// each newly in its place and box, or false where it cannot go in.
    pub fn build(self: *Still, gpa: Allocator, context: anytype, comptime place: fn (@TypeOf(context), *Entry) anyerror!bool) anyerror!void {
        self.boxes.clearRetainingCapacity();
        self.numbers.clearRetainingCapacity();
        var refused: u32 = 0;
        for (self.entries.items, 0..) |*entry, at| {
            if (!entry.alive or entry.still < settle) continue;
            if (!entry.in_tree) {
                if (!try place(context, entry)) {
                    refused += 1;
                    continue;
                }
                entry.in_tree = true;
            }
            try self.boxes.append(gpa, entry.bounds);
            try self.numbers.append(gpa, @intCast(at));
        }
        try self.tree.build(gpa, self.boxes.items, self.numbers.items);
        self.stale = 0;
        // Those that could not go in yet are tried at the next making.
        self.waiting = refused;
        self.since_built = 0;
    }
};

// -------------------------------------------------------------------------
// Occlusion
// -------------------------------------------------------------------------

/// A small picture of how far the near walls are, drawn on the CPU from a
/// few big still meshes, and a box tested against it: hidden where every
/// texel its corners cover holds something nearer than its nearest point.
///
/// Only a texel a triangle covers whole is drawn, at the furthest of its
/// corners' depths, so the picture is never nearer than the walls are: a
/// thing seen past a wall's edge, or through a gap between two triangles,
/// is never taken for hidden. Depth is the distance along the camera's
/// forward way.
pub const Occlusion = struct {
    width: u32 = 0,
    height: u32 = 0,
    depth: []f32 = &.{},
    view_projection: Mat4 = .identity,
    eye: Vec3 = .zero,
    forward: Vec3 = .zero,
    /// What was drawn into it this frame: nothing tests hidden on an empty one.
    drawn: u32 = 0,
    /// The depth a triangle's plane has at the corners of a row of texels,
    /// the row's top and its bottom, turn about: kept here, not made for
    /// each triangle, which a safe build fills first, and swapped, not
    /// copied, from one row to the next.
    rows: [2][row_len]f32 = undefined,
    /// Where each vertex of the mesh being drawn is on the picture, worked
    /// out once for the mesh rather than once for each triangle it is in.
    screen: [most_vertices]?[3]f32 = undefined,
    /// With `queueing` on, what `drawMesh` places is kept here, its
    /// triangles on the picture, and drawn by `finish` in bands of rows
    /// side by side. A texel ends as the nearest of what covers it whatever
    /// order they come in, so the picture is the one drawing them as they
    /// come gives, bit for bit.
    queueing: bool = false,
    queued: std.ArrayList([3][3]f32) = .empty,
    gpa: ?Allocator = null,
    /// Each band's rows of plane depths, one band to a thread.
    band_rows: [most_bands][2][row_len]f32 = undefined,

    pub const side_width = 128;
    pub const side_height = 72;
    /// A row of plane depths, and two vectors' width more: `planeRow` works
    /// whole vectors past the triangle's last corner, so that the last
    /// vector of texels of a row reads corners worked out, not left over.
    const row_len = side_width + 1 + 2 * lanes;
    /// How many texels are worked at once: what one AVX register holds,
    /// two SSE ones, as the compiler finds.
    const lanes = 8;
    const Lane = @Vector(lanes, f32);
    /// The most vertices a mesh has to have them placed once each; one with
    /// more places them triangle by triangle.
    pub const most_vertices = 4096;
    /// The most bands of rows `finish` draws at once, and the fewest
    /// triangles worth sharing out.
    const most_bands = 8;
    const fewest_to_share = 256;

    pub fn deinit(self: *Occlusion, gpa: Allocator) void {
        self.queued.deinit(gpa);
        gpa.free(self.depth);
        self.* = undefined;
    }

    /// Ready for a frame seen through `view_projection` from `eye`, looking
    /// along `forward`: nothing drawn, everything far.
    pub fn begin(self: *Occlusion, gpa: Allocator, view_projection: Mat4, eye: Vec3, forward: Vec3) Allocator.Error!void {
        if (self.depth.len != side_width * side_height) {
            gpa.free(self.depth);
            self.depth = try gpa.alloc(f32, side_width * side_height);
            self.width = side_width;
            self.height = side_height;
        }
        @memset(self.depth, std.math.inf(f32));
        self.queued.clearRetainingCapacity();
        self.gpa = gpa;
        self.view_projection = view_projection;
        self.eye = eye;
        self.forward = forward;
        self.drawn = 0;
    }

    /// Where `p` is on the picture, in texels, and how far along the
    /// camera's way: null behind the camera's near side.
    fn onScreen(self: *const Occlusion, p: Vec3) ?[3]f32 {
        const clip = apply(self.view_projection, p);
        if (clip[3] <= 0.05) return null;
        const x = (clip[0] / clip[3] * 0.5 + 0.5) * @as(f32, @floatFromInt(self.width));
        const y = (0.5 - clip[1] / clip[3] * 0.5) * @as(f32, @floatFromInt(self.height));
        return .{ x, y, p.sub(self.eye).dot(self.forward) };
    }

    /// The triangles `indices` makes of `vertices` - anything with a
    /// `position` - placed by `model`: those that show the camera their
    /// front, wound the way round the GPU draws on a mesh's front side
    /// alone - by where they are on the picture, as it does, so a mirrored
    /// place shows the other side.
    pub fn drawMesh(self: *Occlusion, vertices: anytype, indices: []const u32, model: Mat4) void {
        if (vertices.len <= most_vertices) {
            for (vertices, 0..) |vertex, i| {
                const v = vertex.position;
                const world = apply(model, .init(v[0], v[1], v[2]));
                self.screen[i] = self.onScreen(.init(world[0], world[1], world[2]));
            }
            var at: usize = 0;
            while (at + 2 < indices.len) : (at += 3) {
                const a = self.screen[indices[at]] orelse continue;
                const b = self.screen[indices[at + 1]] orelse continue;
                const c = self.screen[indices[at + 2]] orelse continue;
                self.take(.{ a, b, c });
            }
            self.drawn += 1;
            return;
        }
        var at: usize = 0;
        while (at + 2 < indices.len) : (at += 3) {
            var points: [3][3]f32 = undefined;
            var ok = true;
            for (0..3) |k| {
                const v = vertices[indices[at + k]].position;
                const world = apply(model, .init(v[0], v[1], v[2]));
                points[k] = self.onScreen(.init(world[0], world[1], world[2])) orelse {
                    ok = false;
                    break;
                };
            }
            if (ok) self.take(points);
        }
        self.drawn += 1;
    }

    /// A triangle on the picture: kept for `finish` while queueing, drawn
    /// now otherwise - or where there is no room to keep it, which draws
    /// the same picture.
    fn take(self: *Occlusion, t: [3][3]f32) void {
        if (self.queueing) if (self.gpa) |gpa| {
            if (self.queued.append(gpa, t)) return else |_| {}
        };
        self.drawTriangle(t);
    }

    /// Draw what was queued since `begin`: the picture's rows in bands, one
    /// to each of `io`'s threads, each band every triangle's part of it.
    /// On one thread without `io`, or for a few triangles.
    pub fn finish(self: *Occlusion, io: ?std.Io) void {
        defer self.queued.clearRetainingCapacity();
        const triangles = self.queued.items;
        if (triangles.len == 0) return;
        const bands: usize = if (builtin.single_threaded or io == null or triangles.len < fewest_to_share) 1 else @min(cpuCount(), most_bands, self.height);
        if (bands <= 1) {
            for (triangles) |t| self.drawTriangle(t);
            return;
        }
        const on = io.?;
        var group: std.Io.Group = .init;
        for (0..bands) |band| {
            const from = self.height * band / bands;
            const to = self.height * (band + 1) / bands;
            group.async(on, drawBand, .{ self, triangles, @as(usize, from), @as(usize, to), &self.band_rows[band] });
        }
        // Every band is drawn when this returns, cancelled or not.
        group.await(on) catch {};
    }

    fn drawBand(self: *Occlusion, triangles: []const [3][3]f32, from: usize, to: usize, rows: *[2][row_len]f32) void {
        for (triangles) |t| self.drawTriangleRows(t, from, to, rows);
    }

    fn cpuCount() usize {
        const held = struct {
            var count: usize = 0;
        };
        if (held.count == 0) held.count = std.Thread.getCpuCount() catch 1;
        return held.count;
    }

    /// One triangle on the picture, where it shows its front - wound round
    /// against the clock as the GPU sees it, which on the picture, whose
    /// rows go down, is a negative area: each texel whose middle it covers,
    /// at the furthest its plane is over the texel, where nothing nearer
    /// was. Two triangles sharing an edge both cover the texels on it, so a
    /// mesh's own seams leave no gaps; `hides` tests a texel more round
    /// each box for what a triangle's edge covers of a texel but not whole.
    fn drawTriangle(self: *Occlusion, t: [3][3]f32) void {
        self.drawTriangleRows(t, 0, self.height, &self.rows);
    }

    /// `drawTriangle`, onto the picture's rows `from` up to `to` alone, its
    /// rows of plane depths worked in `rows`: what one band of `finish` is.
    fn drawTriangleRows(self: *Occlusion, t: [3][3]f32, from: usize, to: usize, rows: *[2][row_len]f32) void {
        const area = (t[1][0] - t[0][0]) * (t[2][1] - t[0][1]) - (t[2][0] - t[0][0]) * (t[1][1] - t[0][1]);
        if (area > -1e-6) return;
        const w: f32 = @floatFromInt(self.width);
        const h: f32 = @floatFromInt(self.height);
        const x0: usize = @intFromFloat(@max(@floor(@min(t[0][0], t[1][0], t[2][0])), 0));
        const x1: usize = @intFromFloat(@max(@min(@ceil(@max(t[0][0], t[1][0], t[2][0])), w), 0));
        const y0: usize = @max(@as(usize, @intFromFloat(@max(@floor(@min(t[0][1], t[1][1], t[2][1])), 0))), from);
        const y1: usize = @min(@as(usize, @intFromFloat(@max(@min(@ceil(@max(t[0][1], t[1][1], t[2][1])), h), 0))), to);
        if (x0 >= x1 or y0 >= y1) return;
        const inverse = 1 / -area;
        // The plane's depth at each corner of a row of texels: the row's
        // top and its bottom.
        var above: *[row_len]f32 = &rows[0];
        var below: *[row_len]f32 = &rows[1];
        planeRow(t, inverse, y0, x0, x1, above);
        // Eight texels at a time, each worked out exactly as one alone is -
        // the same products and sums in the same order - so the picture is
        // the one texel-by-texel drawing gives. The last vector of a row
        // leaves out the texels past it; only at the picture's right edge,
        // where a vector would leave the row, are they taken one by one.
        const step: Lane = std.simd.iota(f32, lanes);
        var y = y0;
        while (y < y1) : (y += 1) {
            planeRow(t, inverse, y + 1, x0, x1, below);
            const row = self.depth[y * self.width ..][0..self.width];
            const py = @as(f32, @floatFromInt(y)) + 0.5;
            var x = x0;
            while (x < x1 and x + lanes <= self.width) : (x += lanes) {
                const px = @as(Lane, @splat(@as(f32, @floatFromInt(x)))) + step + @as(Lane, @splat(0.5));
                const past = step >= @as(Lane, @splat(@as(f32, @floatFromInt(x1 - x))));
                const out = past | (edgeLanes(t[1], t[2], px, py) > @as(Lane, @splat(0))) |
                    (edgeLanes(t[2], t[0], px, py) > @as(Lane, @splat(0))) |
                    (edgeLanes(t[0], t[1], px, py) > @as(Lane, @splat(0)));
                if (@reduce(.And, out)) continue;
                const k = x - x0;
                const a0: Lane = above[k..][0..lanes].*;
                const a1: Lane = above[k + 1 ..][0..lanes].*;
                const b0: Lane = below[k..][0..lanes].*;
                const b1: Lane = below[k + 1 ..][0..lanes].*;
                const furthest = @max(@max(a0, a1), @max(b0, b1));
                const now: Lane = row[x..][0..lanes].*;
                const nearer = (furthest < now) & !out;
                row[x..][0..lanes].* = @select(f32, nearer, furthest, now);
            }
            while (x < x1) : (x += 1) {
                const px = @as(f32, @floatFromInt(x)) + 0.5;
                if (edge(t[1], t[2], px, py) > 0 or edge(t[2], t[0], px, py) > 0 or edge(t[0], t[1], px, py) > 0) continue;
                const k = x - x0;
                const furthest = @max(@max(above[k], above[k + 1]), @max(below[k], below[k + 1]));
                if (furthest < row[x]) row[x] = furthest;
            }
            std.mem.swap(*[row_len]f32, &above, &below);
        }
    }

    /// The depth triangle `t`'s plane has at each texel corner of row `y`
    /// from column `x0` to `x1`, and on in whole vectors to a vector past
    /// `x1`: what the last vector of texels reads.
    fn planeRow(t: [3][3]f32, inverse: f32, y: usize, x0: usize, x1: usize, out: *[row_len]f32) void {
        const py: f32 = @floatFromInt(y);
        const step: Lane = std.simd.iota(f32, lanes);
        const z0: Lane = @splat(t[0][2]);
        const z1: Lane = @splat(t[1][2]);
        const z2: Lane = @splat(t[2][2]);
        const by: Lane = @splat(inverse);
        var at: usize = 0;
        while (at <= x1 - x0 + lanes - 1) : (at += lanes) {
            const px = @as(Lane, @splat(@as(f32, @floatFromInt(x0 + at)))) + step;
            const b0 = -edgeLanes(t[1], t[2], px, py);
            const b1 = -edgeLanes(t[2], t[0], px, py);
            const b2 = -edgeLanes(t[0], t[1], px, py);
            out[at..][0..lanes].* = (b0 * z0 + b1 * z1 + b2 * z2) * by;
        }
    }

    /// `m` times the point `p`, its fourth number one.
    fn apply(m: Mat4, p: Vec3) [4]f32 {
        const c = m.cols;
        return .{
            c[0].x * p.x + c[1].x * p.y + c[2].x * p.z + c[3].x,
            c[0].y * p.x + c[1].y * p.y + c[2].y * p.z + c[3].y,
            c[0].z * p.x + c[1].z * p.y + c[2].z * p.z + c[3].z,
            c[0].w * p.x + c[1].w * p.y + c[2].w * p.z + c[3].w,
        };
    }

    fn edge(a: [3]f32, b: [3]f32, px: f32, py: f32) f32 {
        return (b[0] - a[0]) * (py - a[1]) - (b[1] - a[1]) * (px - a[0]);
    }

    /// `edge` at eight points of one row, each lane as `edge` gives it.
    fn edgeLanes(a: [3]f32, b: [3]f32, px: Lane, py: f32) Lane {
        const across: Lane = @splat((b[0] - a[0]) * (py - a[1]));
        return across - @as(Lane, @splat(b[1] - a[1])) * (px - @as(Lane, @splat(a[0])));
    }

    /// Whether everything of `box` is behind what was drawn: false for one
    /// reaching behind the camera, or onto a texel nothing covers.
    pub fn hides(self: *const Occlusion, box: Aabb) bool {
        if (self.drawn == 0) return false;
        var x0: f32 = std.math.inf(f32);
        var y0: f32 = std.math.inf(f32);
        var x1: f32 = -std.math.inf(f32);
        var y1: f32 = -std.math.inf(f32);
        var nearest: f32 = std.math.inf(f32);
        for (box.corners()) |c| {
            const p = self.onScreen(c) orelse return false;
            x0 = @min(x0, p[0]);
            y0 = @min(y0, p[1]);
            x1 = @max(x1, p[0]);
            y1 = @max(y1, p[1]);
            nearest = @min(nearest, p[2]);
        }
        const w: f32 = @floatFromInt(self.width);
        const h: f32 = @floatFromInt(self.height);
        // Off the picture is not hidden: it is the frustum's to leave out.
        if (x0 < 0 or y0 < 0 or x1 > w or y1 > h) return false;
        // A texel more round it: what a triangle's edge covers of a texel
        // is counted whole.
        const left: usize = @intFromFloat(@max(@floor(x0) - 1, 0));
        const right: usize = @intFromFloat(@min(@ceil(x1) + 1, w));
        const top: usize = @intFromFloat(@max(@floor(y0) - 1, 0));
        const bottom: usize = @intFromFloat(@min(@ceil(y1) + 1, h));
        var y = top;
        while (y < @max(bottom, top + 1)) : (y += 1) {
            var x = left;
            while (x < @max(right, left + 1)) : (x += 1) {
                if (self.depth[y * self.width + x] >= nearest) return false;
            }
        }
        return true;
    }
};

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn lookingDownZ() struct { view_projection: Mat4, frustum: math.Frustum } {
    const projection = math.perspective(.{ .fov_y = std.math.degreesToRadians(60.0), .aspect = 16.0 / 9.0, .near = 0.1, .far = 100, .clip = .gl });
    const view = math.lookAt(.zero, .init(0, 0, -1), .unit_y, .right);
    const vp = projection.mul(view);
    return .{ .view_projection = vp, .frustum = .fromViewProjection(vp, .gl) };
}

test "a tree gives what a frustum sees, a branch at a time, and the same as testing every box" {
    var boxes: std.ArrayList(Aabb) = .empty;
    defer boxes.deinit(testing.allocator);
    var items: std.ArrayList(u32) = .empty;
    defer items.deinit(testing.allocator);
    var n: u32 = 0;
    for (0..40) |x| for (0..40) |z| {
        const at: Vec3 = .init(@as(f32, @floatFromInt(x)) * 3 - 60, 0, -@as(f32, @floatFromInt(z)) * 3 + 20);
        try boxes.append(testing.allocator, .fromCenterExtents(at, .splat(0.5)));
        try items.append(testing.allocator, n);
        n += 1;
    };
    var tree: Tree = .{};
    defer tree.deinit(testing.allocator);
    try tree.build(testing.allocator, boxes.items, items.items);
    const seen = lookingDownZ();
    var found = std.AutoHashMap(u32, void).init(testing.allocator);
    defer found.deinit();
    try tree.inFrustum(seen.frustum, &found, struct {
        fn f(set: *std.AutoHashMap(u32, void), item: u32) anyerror!void {
            try set.put(item, {});
        }
    }.f);
    var expected: usize = 0;
    for (boxes.items, items.items) |b, i| {
        const in = seen.frustum.testAabb(b) != .outside;
        if (in) expected += 1;
        try testing.expectEqual(in, found.contains(i));
    }
    try testing.expectEqual(expected, found.count());
    try testing.expect(expected > 0 and expected < boxes.items.len);
}

test "a shadow falls in the frustum from in front, beside it towards it, and above it, not from behind or beside it away from it" {
    const seen = lookingDownZ();
    const down: Vec3 = .init(0, -1, 0);
    const small: Vec3 = .splat(0.5);
    // In it: always.
    try testing.expect(!shadowMisses(seen.frustum, .fromCenterExtents(.init(0, 0, -10), small), down));
    // Above it, the light going down: into it.
    try testing.expect(!shadowMisses(seen.frustum, .fromCenterExtents(.init(0, 50, -10), small), down));
    // Below it, the light going down: away from it.
    try testing.expect(shadowMisses(seen.frustum, .fromCenterExtents(.init(0, -50, -10), small), down));
    // Behind the camera, the light going down: never in front.
    try testing.expect(shadowMisses(seen.frustum, .fromCenterExtents(.init(0, 0, 10), small), down));
    // Behind the camera, the light going forward: in front of it in time.
    try testing.expect(!shadowMisses(seen.frustum, .fromCenterExtents(.init(0, 0, 10), small), .init(0, 0, -1)));
    // Off to the right, the light going further right: away.
    try testing.expect(shadowMisses(seen.frustum, .fromCenterExtents(.init(60, 0, -10), small), .init(1, 0, 0)));
}

/// The picture as one texel at a time draws it: what the eight-at-once
/// `drawTriangle` is held to, texel for texel and bit for bit.
const OneTexelAtATime = struct {
    depth: [Occlusion.side_width * Occlusion.side_height]f32 = @splat(std.math.inf(f32)),

    fn edge(a: [3]f32, b: [3]f32, px: f32, py: f32) f32 {
        return (b[0] - a[0]) * (py - a[1]) - (b[1] - a[1]) * (px - a[0]);
    }

    fn plane(t: [3][3]f32, inverse: f32, px: f32, py: f32) f32 {
        const b0 = -edge(t[1], t[2], px, py);
        const b1 = -edge(t[2], t[0], px, py);
        const b2 = -edge(t[0], t[1], px, py);
        return (b0 * t[0][2] + b1 * t[1][2] + b2 * t[2][2]) * inverse;
    }

    fn draw(self: *OneTexelAtATime, t: [3][3]f32) void {
        const area = (t[1][0] - t[0][0]) * (t[2][1] - t[0][1]) - (t[2][0] - t[0][0]) * (t[1][1] - t[0][1]);
        if (area > -1e-6) return;
        const w: f32 = Occlusion.side_width;
        const h: f32 = Occlusion.side_height;
        const x0: usize = @intFromFloat(@max(@floor(@min(t[0][0], t[1][0], t[2][0])), 0));
        const x1: usize = @intFromFloat(@max(@min(@ceil(@max(t[0][0], t[1][0], t[2][0])), w), 0));
        const y0: usize = @intFromFloat(@max(@floor(@min(t[0][1], t[1][1], t[2][1])), 0));
        const y1: usize = @intFromFloat(@max(@min(@ceil(@max(t[0][1], t[1][1], t[2][1])), h), 0));
        if (x0 >= x1 or y0 >= y1) return;
        const inverse = 1 / -area;
        for (y0..y1) |y| for (x0..x1) |x| {
            const px = @as(f32, @floatFromInt(x)) + 0.5;
            const py = @as(f32, @floatFromInt(y)) + 0.5;
            if (edge(t[1], t[2], px, py) > 0 or edge(t[2], t[0], px, py) > 0 or edge(t[0], t[1], px, py) > 0) continue;
            const fx: f32 = @floatFromInt(x);
            const fy: f32 = @floatFromInt(y);
            const furthest = @max(
                @max(plane(t, inverse, fx, fy), plane(t, inverse, fx + 1, fy)),
                @max(plane(t, inverse, fx, fy + 1), plane(t, inverse, fx + 1, fy + 1)),
            );
            const at = y * Occlusion.side_width + x;
            if (furthest < self.depth[at]) self.depth[at] = furthest;
        };
    }
};

test "eight texels at a time draw the picture one at a time does, bit for bit" {
    var occlusion: Occlusion = .{};
    defer occlusion.deinit(testing.allocator);
    try occlusion.begin(testing.allocator, .identity, .zero, .init(0, 0, -1));
    var one: OneTexelAtATime = .{};
    var random = std.Random.DefaultPrng.init(0x0cc1);
    const r = random.random();
    for (0..4000) |n| {
        // Mostly small, some across the whole picture and past its sides,
        // some long and thin: every way a triangle meets a row.
        const reach: f32 = switch (n % 4) {
            0 => 6,
            1 => 40,
            2 => 220,
            else => 90,
        };
        const cx = r.float(f32) * 160 - 16;
        const cy = r.float(f32) * 100 - 14;
        var t: [3][3]f32 = undefined;
        for (&t) |*corner| corner.* = .{ cx + (r.float(f32) - 0.5) * reach, cy + (r.float(f32) - 0.5) * reach * 0.6, 1 + r.float(f32) * 50 };
        occlusion.drawTriangle(t);
        one.draw(t);
    }
    try testing.expect(std.mem.eql(u8, std.mem.sliceAsBytes(occlusion.depth), std.mem.sliceAsBytes(&one.depth)));
    // And something was drawn, near and far.
    var covered: usize = 0;
    for (one.depth) |d| covered += @intFromBool(d != std.math.inf(f32));
    try testing.expect(covered > one.depth.len / 2);
}

test "triangles queued and drawn in bands on the program's threads draw the picture drawing them one by one does" {
    var banded: Occlusion = .{};
    defer banded.deinit(testing.allocator);
    var one: Occlusion = .{};
    defer one.deinit(testing.allocator);
    try banded.begin(testing.allocator, .identity, .zero, .init(0, 0, -1));
    try one.begin(testing.allocator, .identity, .zero, .init(0, 0, -1));
    banded.queueing = true;
    var random = std.Random.DefaultPrng.init(0xba4d);
    const r = random.random();
    for (0..3000) |n| {
        const reach: f32 = if (n % 9 == 0) 160 else if (n % 3 == 0) 30 else 6;
        const cx = r.float(f32) * 150 - 10;
        const cy = r.float(f32) * 90 - 9;
        var t: [3][3]f32 = undefined;
        for (&t) |*c| c.* = .{ cx + (r.float(f32) - 0.5) * reach, cy + (r.float(f32) - 0.5) * reach * 0.6, 1 + r.float(f32) * 40 };
        banded.take(t);
        one.drawTriangle(t);
    }
    // Nothing drawn till it is finished.
    for (banded.depth) |d| try testing.expect(d == std.math.inf(f32));
    banded.finish(testing.io);
    try testing.expect(std.mem.eql(u8, std.mem.sliceAsBytes(banded.depth), std.mem.sliceAsBytes(one.depth)));
    try testing.expectEqual(@as(usize, 0), banded.queued.items.len);
}

test "a mesh's vertices placed once draw what they draw placed for each triangle" {
    const seen = lookingDownZ();
    var once: Occlusion = .{};
    defer once.deinit(testing.allocator);
    var each: Occlusion = .{};
    defer each.deinit(testing.allocator);
    try once.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    try each.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    // A bumpy grid of a wall, some of it behind the camera.
    const Vertex = struct { position: [3]f32 };
    var vertices: [21 * 21]Vertex = undefined;
    for (0..21) |j| for (0..21) |i| {
        const x = @as(f32, @floatFromInt(i)) - 10;
        const y = @as(f32, @floatFromInt(j)) - 10;
        vertices[j * 21 + i] = .{ .position = .{ x, y, -6 + @sin(x * 0.7) * @cos(y * 0.5) * 3 + @as(f32, if (i == 0) 9 else 0) } };
    };
    var indices: [20 * 20 * 6]u32 = undefined;
    var k: usize = 0;
    for (0..20) |j| for (0..20) |i| {
        const a: u32 = @intCast(j * 21 + i);
        for ([_]u32{ a, a + 21, a + 1, a + 1, a + 21, a + 22 }) |v| {
            indices[k] = v;
            k += 1;
        }
    };
    const model = Mat4.fromTrs(.init(0.5, -0.25, -2), .identity, .one);
    once.drawMesh(&vertices, &indices, model);
    // Triangle by triangle, as a mesh with too many vertices is.
    var at: usize = 0;
    while (at + 2 < indices.len) : (at += 3) {
        var points: [3][3]f32 = undefined;
        var ok = true;
        for (0..3) |c| {
            const v = vertices[indices[at + c]].position;
            const world = Occlusion.apply(model, .init(v[0], v[1], v[2]));
            points[c] = each.onScreen(.init(world[0], world[1], world[2])) orelse {
                ok = false;
                break;
            };
        }
        if (ok) each.drawTriangle(points);
    }
    try testing.expect(std.mem.eql(u8, std.mem.sliceAsBytes(once.depth), std.mem.sliceAsBytes(each.depth)));
    // Some of it drawn: the part in front of the camera, facing it.
    var covered: usize = 0;
    for (once.depth) |d| covered += @intFromBool(d != std.math.inf(f32));
    try testing.expect(covered > 20);
}

test "a wall hides what is behind it, not what is beside it or in front, and an empty picture hides nothing" {
    const seen = lookingDownZ();
    var occlusion: Occlusion = .{};
    defer occlusion.deinit(testing.allocator);
    try occlusion.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    const box: Aabb = .fromCenterExtents(.init(0, 0, -20), .splat(0.5));
    try testing.expect(!occlusion.hides(box));
    // A wall four wide, two high, ten ahead: two triangles.
    const Corner = struct { position: [3]f32 };
    const positions = [_]Corner{ .{ .position = .{ -2, -1, -10 } }, .{ .position = .{ 2, -1, -10 } }, .{ .position = .{ 2, 1, -10 } }, .{ .position = .{ -2, 1, -10 } } };
    occlusion.drawMesh(&positions, &.{ 0, 1, 2, 0, 2, 3 }, .identity);
    try testing.expect(occlusion.hides(box));
    // Beside it, past its edge: seen.
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(6, 0, -20), .splat(0.5))));
    // Half past its edge: seen.
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(4.2, 0, -20), .splat(0.5))));
    // In front of it: seen.
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(0, 0, -5), .splat(0.5))));
    // Reaching behind the camera: never hidden.
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(0, 0, 0), .splat(1))));
}

test "a wall seen from behind hides nothing, as it is drawn on its front side alone" {
    const seen = lookingDownZ();
    var occlusion: Occlusion = .{};
    defer occlusion.deinit(testing.allocator);
    try occlusion.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    const Corner = struct { position: [3]f32 };
    const positions = [_]Corner{ .{ .position = .{ -2, -1, -10 } }, .{ .position = .{ 2, -1, -10 } }, .{ .position = .{ 2, 1, -10 } }, .{ .position = .{ -2, 1, -10 } } };
    // Wound the other way round: its back to the camera.
    occlusion.drawMesh(&positions, &.{ 0, 2, 1, 0, 3, 2 }, .identity);
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(0, 0, -20), .splat(0.5))));
    // Mirrored, the other side is towards the camera: the GPU draws it.
    occlusion.drawMesh(&positions, &.{ 0, 2, 1, 0, 3, 2 }, Mat4.fromTrs(.zero, .identity, .init(-1, 1, 1)));
    try testing.expect(occlusion.hides(.fromCenterExtents(.init(0, 0, -20), .splat(0.5))));
}

test "a box hides what is behind it from outside, and nothing from inside it, as its own faces are drawn" {
    const seen = lookingDownZ();
    var occlusion: Occlusion = .{};
    defer occlusion.deinit(testing.allocator);
    var made = try mesh.box(testing.allocator, .splat(4));
    defer made.deinit(testing.allocator);
    const behind: Aabb = .fromCenterExtents(.init(0, 0, -20), .splat(0.5));
    try occlusion.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    occlusion.drawMesh(made.vertices, made.indices, .fromTrs(.init(0, 0, -10), .identity, .one));
    try testing.expect(occlusion.hides(behind));
    // The camera inside a room of it: every face's back is towards it.
    try occlusion.begin(testing.allocator, seen.view_projection, .zero, .init(0, 0, -1));
    occlusion.drawMesh(made.vertices, made.indices, .fromTrs(.zero, .identity, .splat(20)));
    try testing.expect(!occlusion.hides(.fromCenterExtents(.init(0, 0, -60), .splat(0.5))));
}
