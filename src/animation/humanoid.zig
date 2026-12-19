// SPDX-License-Identifier: MIT OR Apache-2.0

//! A person's animation, played on any avatar: humanoid retargeting.
//!
//! ```json
//! { "target": "", "humanoid": "leftUpperArm", "property": "rotation",
//!   "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.38, "w": 0.92 } } ] }
//! ```
//!
//! A track that names a person's bone by VRM's name - `"humanoid":
//! "leftUpperArm"` - keys it in **a person's own space**, as VRM lays one
//! out: standing in a T-pose facing +Z, up +Y, its left +X, and every bone
//! turned nought at rest. Its `rotation` is how far the bone is turned from
//! rest, against how far its parent bone is turned from theirs - the hips'
//! against the avatar's root. The hips' `position` is where they are in the
//! avatar's space, over how high they stand at rest: up one for standing.
//! So an animation made on one person plays on every other, whatever turns
//! its bones are made with, however tall it is: on the avatar whose root
//! the track's `target` names - the player's own with none - a VRM, or a
//! model whose import names its bones (see `assets/models.zig`).
//!
//! **Onto an avatar.** A bone turned `q` from rest in the person's space is
//! turned `P⁻¹ · F q F⁻¹ · R` from what it turns from, where `R` is how it is
//! turned at rest in its model's space, `P` how what it turns from is, and
//! `F` the turn to the way the avatar faces: half a turn for a VRM 0.x,
//! which faces -Z. Its hips are put at `H⁻¹ · F (p h)`, where `p` is their
//! place, `h` how high they are at rest, and `H` where what they hang from
//! is at rest.
//!
//! **From a file.** A bone of a file whose rest is a T-pose, turned `l` from
//! its parent node, is turned `F⁻¹ (P l R⁻¹) F` in the person's space, `P`,
//! `R` and `F` as above but the file's own; its hips' place is where they
//! are in the file's space - turned back to face +Z - over how high they
//! are at rest there. A `.vrma` is read so (see `assets/vrma.zig`), and a
//! model whose import says `"humanoid_animations": true`.
//!
//! A bone the avatar has not is passed over, and how far it turns is lost:
//! one under it turns from its own parent as though that one were at rest.
//! A bone between two of a person's that is neither stays as it is at rest.

const std = @import("std");
const testing = std.testing;

const math = @import("fluxion_math");
const Quat = math.Quat;
const Vec3 = math.Vec3;

const avatars = @import("avatars.zig");
const HumanBone = avatars.HumanBone;

/// What a track of a person's bone moves of it: its turn, or - the hips'
/// alone - its place.
pub const Channel = enum { rotation, position };

/// How a person's animation is put on one of an avatar's bones: see the
/// module.
pub const Fit = union(Channel) {
    rotation: Turn,
    position: Place,
};

/// A bone's turn: how it is turned at rest, how what it turns from is, both
/// in its model's space, and the turn to the way the avatar faces.
pub const Turn = struct {
    rest: Quat = .identity,
    parent_rest: Quat = .identity,
    facing: Quat = .identity,

    /// The bone's turn from what it turns from, for one turned `turn` from
    /// rest in the person's space.
    pub fn onto(self: Turn, turn: Quat) Quat {
        const in_model = self.facing.mul(turn).mul(self.facing.conj());
        return self.parent_rest.conj().mul(in_model).mul(self.rest).norm();
    }
};

/// The hips' place: where what they hang from is at rest, how high they are
/// at rest, both in the model's space, and the turn to the way the avatar
/// faces.
pub const Place = struct {
    parent: math.Transform = .identity,
    /// Where the hips are at rest.
    at_rest: Vec3 = .init(0, 1, 0),
    facing: Quat = .identity,

    /// The hips' place from what they hang from, for `place` in the person's
    /// space.
    pub fn onto(self: Place, place: Vec3) Vec3 {
        return self.parent.applyInverse(self.facing.rotate(place.scale(heightOf(self.at_rest))));
    }

    /// Where the hips are at rest, in the person's space.
    pub fn rest(self: Place) Vec3 {
        return self.facing.unrotate(self.at_rest).scale(1 / heightOf(self.at_rest));
    }
};

/// How high hips at `at_rest` stand: their height, or one for hips at the
/// floor or below it, whose place is kept as it is.
pub fn heightOf(at_rest: Vec3) f32 {
    return if (at_rest.y > 0.01) at_rest.y else 1;
}

/// How `bone` of the avatar `rig` is a person's is fitted for `channel`:
/// null for one it has not, or a place of any bone but its hips.
pub fn fitOf(rig: *const avatars.Rig, bone: HumanBone, channel: Channel) ?Fit {
    if (rig.bones.get(bone) == null) return null;
    return switch (channel) {
        .rotation => .{ .rotation = .{
            .rest = rig.rests.get(bone).turn,
            .parent_rest = rig.rests.get(bone).parent_turn,
            .facing = rig.facing,
        } },
        .position => if (bone == .hips) .{ .position = .{
            .parent = rig.hips_parent,
            .at_rest = rig.hips_rest,
            .facing = rig.facing,
        } } else null,
    };
}

/// A file's bone turned `local` from its parent node as a turn in the
/// person's space, where - in the file's space - it is turned `rest` at
/// rest, its parent node `parent_rest`, and the file faces `facing`.
pub fn turnFromFile(parent_rest: Quat, rest: Quat, facing: Quat, local: Quat) Quat {
    const in_model = parent_rest.mul(local).mul(rest.conj());
    return facing.conj().mul(in_model).mul(facing).norm();
}

/// A file's hips at `local` from their parent node as a place in the
/// person's space, where - in the file's space - their parent node is at
/// `parent` at rest, they are at `at_rest`, and the file faces `facing`.
pub fn placeFromFile(parent: math.Transform, at_rest: Vec3, facing: Quat, local: Vec3) Vec3 {
    return facing.unrotate(parent.apply(local)).scale(1 / heightOf(at_rest));
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn expectTurn(want: Quat, got: Quat) !void {
    if (!want.sameRotation(got)) {
        std.debug.print("want {f}, got {f}\n", .{ want, got });
        return error.TestExpectedEqual;
    }
}

fn expectPlace(want: Vec3, got: Vec3) !void {
    if (want.sub(got).len() > 1e-4) {
        std.debug.print("want {f}, got {f}\n", .{ want, got });
        return error.TestExpectedEqual;
    }
}

test "a bone turned nought in the person's space is at its rest, whatever turns it is made with" {
    const parent_rest = Quat.fromAxisAngle(.unit_x, 0.9);
    const rest = parent_rest.mul(Quat.fromAxisAngle(.unit_z, -0.4));
    const turn: Turn = .{ .rest = rest, .parent_rest = parent_rest };
    try expectTurn(parent_rest.conj().mul(rest), turn.onto(.identity));
    // And a file's bone at its rest is turned nought.
    try expectTurn(.identity, turnFromFile(parent_rest, rest, .identity, parent_rest.conj().mul(rest)));
}

test "a turn made on one person turns another's bone as far from its rest, however their bones are made" {
    // The file's arm, under a chest turned about y, turned about x itself.
    const file_parent = Quat.fromAxisAngle(.unit_y, 0.5);
    const file_rest = file_parent.mul(Quat.fromAxisAngle(.unit_x, 1.2));
    // The avatar's, turned other ways at rest.
    const avatar_parent = Quat.fromAxisAngle(.unit_z, -0.7);
    const avatar_rest = avatar_parent.mul(Quat.fromAxisAngle(.unit_y, 2.0));
    const local = file_parent.conj().mul(file_rest).mul(Quat.fromAxisAngle(.unit_x, 0.3));

    const person = turnFromFile(file_parent, file_rest, .identity, local);
    const put = (Turn{ .rest = avatar_rest, .parent_rest = avatar_parent }).onto(person);
    // In each model's space, each bone is turned the same from its rest.
    const file_turned = file_parent.mul(local).mul(file_rest.conj());
    const avatar_turned = avatar_parent.mul(put).mul(avatar_rest.conj());
    try expectTurn(file_turned, avatar_turned);
}

test "an avatar facing -Z is turned to its own left and forward by a person's turns" {
    const back = Quat.fromAxisAngle(.unit_y, std.math.pi);
    const turn: Turn = .{ .facing = back };
    // A quarter about x tips the person's forward, +Z, down.
    const down = Quat.fromAxisAngle(.unit_x, std.math.pi / 2.0);
    try expectPlace(.init(0, -1, 0), down.rotate(.unit_z));
    // The avatar's forward, -Z, is tipped down as well.
    try expectPlace(.init(0, -1, 0), turn.onto(down).rotate(.init(0, 0, -1)));
    // And a file facing -Z gives the same turn in the person's space.
    try expectTurn(down, turnFromFile(.identity, .identity, back, turn.onto(down)));
}

test "the hips are put as high as the avatar stands, from what they hang from" {
    // A file whose hips stand 0.8 up under a root moved and turned.
    const file_parent: math.Transform = .{ .translation = .init(0, 0.1, 0), .rotation = .fromAxisAngle(.unit_y, 0.3) };
    const file_rest: Vec3 = .init(0, 0.8, 0);
    const local = file_parent.applyInverse(.init(0.4, 0.4, 0));
    const person = placeFromFile(file_parent, file_rest, .identity, local);
    try expectPlace(.init(0.5, 0.5, 0), person);

    // Onto an avatar whose hips stand at 1.6, under an armature scaled down.
    const place: Place = .{ .parent = .{ .scale = .init(0.01, 0.01, 0.01) }, .at_rest = .init(0, 1.6, 0) };
    try expectPlace(.init(80, 80, 0), place.onto(person));
    // At rest, it is where its hips are at rest.
    try expectPlace(.init(0, 160, 0), place.onto(place.rest()));
    // One facing -Z is put to its own left: the model's -X.
    const back: Place = .{ .at_rest = .init(0, 1.6, 0), .facing = .fromAxisAngle(.unit_y, std.math.pi) };
    try expectPlace(.init(-0.8, 0.8, 0), back.onto(person));
}

test "a bone's fit is its rig's, and only the hips have a place" {
    var rig: avatars.Rig = .init(testing.allocator);
    defer rig.deinit();
    try testing.expect(fitOf(&rig, .hips, .rotation) == null);
    rig.bones.set(.hips, .{ .path = "" });
    rig.bones.set(.spine, .{ .path = "" });
    rig.rests.set(.spine, .{ .turn = .fromAxisAngle(.unit_x, 1), .parent_turn = .identity });
    rig.hips_rest = .init(0, 0.9, 0);
    const spine = fitOf(&rig, .spine, .rotation).?;
    try expectTurn(.fromAxisAngle(.unit_x, 1), spine.rotation.onto(.identity));
    try testing.expect(fitOf(&rig, .spine, .position) == null);
    const hips = fitOf(&rig, .hips, .position).?;
    try expectPlace(.init(0, 0.9, 0), hips.position.onto(hips.position.rest()));
    // Hips at the floor are put where the animation says, as they are.
    rig.hips_rest = .zero;
    try expectPlace(.init(0, 0.5, 0), fitOf(&rig, .hips, .position).?.position.onto(.init(0, 0.5, 0)));
}
