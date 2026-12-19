// SPDX-License-Identifier: MIT OR Apache-2.0

//! Morphs: the shapes a mesh takes beside the one it was made in - a face's
//! smile, a blink, a mouth open on "aa" - each a weight away. A mesh's
//! morphs come with it from a model, each with its name: see `mesh.Morph`.
//! A `MorphWeights3D` beside a `MeshInstance3D` whose mesh has morphs says
//! how far each is drawn, by its place among them: nought draws the mesh as
//! it was made, one moves each vertex the morph moves all the way, and
//! between, part of the way - two morphs' moves added together.
//!
//! ```zig
//! const face = app.findPath(avatar, "Face").?;
//! _ = app.setMorphWeight(face, "Blink", 1);
//! ```
//!
//! An `AnimationPlayer`'s morph track names a morph of its target's mesh -
//! `"morph": "Blink"`, with `"property": "weight"` - and keys its weight. A
//! model's morphs come with a `MorphWeights3D` on each entity that draws
//! them, at the weights the file gives, and its animations' weights as
//! morph tracks.
//!
//! The renderer draws such a mesh at its weights: its vertices moved on the
//! CPU into a buffer the entity keeps while it is drawn, moved again only
//! when its weights change. Its box is grown by as far as its morphs reach
//! together, so nothing a morph moves is culled; it has no coarser levels,
//! and no lightmap - a morph would move what a level or a bake kept.

const std = @import("std");
const testing = std.testing;

const attr = @import("../reflect/attr.zig");
const mesh = @import("mesh.zig");

/// How far each morph of the mesh beside it is drawn: see the module.
pub const MorphWeights3D = extern struct {
    /// Each morph's weight, by its place among the mesh's morphs: nought
    /// for one not drawn, and for a place past them.
    weights: [mesh.max_morphs]f32 = @splat(0),

    pub const reflect_name = "MorphWeights3D";
    pub const reflect_fields = .{
        .weights = .{attr.Doc{ .text = "How far each of the mesh's morphs is drawn, by its place among them: 0 as the mesh was made, 1 all the way" }},
    };

    /// Whether the first `count` weights are all nought: the mesh drawn as
    /// it was made.
    pub fn still(self: *const MorphWeights3D, count: usize) bool {
        for (self.weights[0..@min(count, mesh.max_morphs)]) |weight| {
            if (weight != 0) return false;
        }
        return true;
    }
};

test "a mesh's morphs at nought are still, and one weight that is not moves it" {
    var weights: MorphWeights3D = .{};
    try testing.expect(weights.still(3));
    weights.weights[2] = 0.5;
    try testing.expect(!weights.still(3));
    try testing.expect(weights.still(2));
    try testing.expect(!weights.still(1000));
}
