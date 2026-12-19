// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the 3D layer can show of itself while a game runs, to find which
//! of its steps makes what is on the picture: a view in place of the
//! picture - one part of the light, what a surface is, or a picture a step
//! drew on the way - each of the screen's effects and the lights' shadows
//! turned off, and the light of one light alone.
//!
//! ```bash
//! game --debug-view shadow_atlas
//! game --debug-view direct_light --effects-off ssao,glow
//! ```
//!
//! and the same from code or a script: `App.setDebugView3D`,
//! `App.setEffect3D` and `App.isolateLight3D`. None of it is saved.
//!
//! **A view of the light** is the surface's shader answering with that part
//! alone: what the lights give it directly, the light from everywhere, how
//! much of its lights' shadows lets their light through, the way it faces,
//! its colour, the screen's occlusion on it, the baked light, or all of the
//! light on it as though it were white. **A view of a picture** is the
//! picture drawn over the frame: the shadows' atlas - every light's tiles,
//! a point light's six faces among them - the screen's occlusion as it is
//! worked out and once smoothed, and the geometry pass's facings and
//! distances. A picture the frame has not drawn - the occlusion with SSAO
//! off - shows the frame as it is.

const std = @import("std");
const fx_meta = @import("../fx_meta.zig");
const testing = std.testing;

/// What is shown in place of the picture.
pub const View = enum(u8) {
    none,
    /// The lights' own light, with their shadows: no light from everywhere.
    direct_light,
    /// The light from everywhere - lightmap, probes, environment - and what
    /// smooth surfaces mirror of it: no lights.
    indirect_light,
    /// How much of their light each light's shadow lets through, the least
    /// of them: white lit, black in shadow.
    shadow_visibility,
    /// The way each surface faces, as colour: x red, y green, z blue.
    normals,
    /// Each surface's own colour, unlit.
    albedo,
    /// How much of the light from everywhere the screen's occlusion leaves.
    screen_occlusion,
    /// The light baked into the lightmap and the probes, on a white surface.
    baked_light,
    /// All the light on each surface, as though every surface were white.
    lighting,
    /// The shadows' atlas, nearest dark: every view of every light.
    shadow_atlas,
    /// The screen's occlusion as worked out, and once smoothed.
    raw_occlusion,
    smoothed_occlusion,
    /// The geometry pass's picture: the way each pixel faces, and how far.
    geometry_normals,
    geometry_depth,
    /// How far each pixel moved on the screen since last frame: grey for
    /// none, red and green for across and down.
    motion_vectors,

    /// What the surfaces' shader is told: nought for a view it does not
    /// draw.
    pub fn inShader(self: View) f32 {
        return switch (self) {
            .direct_light => 1,
            .indirect_light => 2,
            .shadow_visibility => 3,
            .normals => 4,
            .albedo => 5,
            .screen_occlusion => 6,
            .baked_light => 7,
            .lighting => 8,
            else => 0,
        };
    }

    /// Which of the frame's pictures is drawn over it, or null for a view
    /// that is not one.
    pub fn picture(self: View) ?Picture {
        return switch (self) {
            .shadow_atlas => .shadow_atlas,
            .raw_occlusion => .raw_occlusion,
            .smoothed_occlusion => .smoothed_occlusion,
            .geometry_normals => .geometry_normals,
            .geometry_depth => .geometry_depth,
            .motion_vectors => .motion,
            else => null,
        };
    }

    /// The next view, round to none: what a key steps through.
    pub fn next(self: View) View {
        const at = @backingInt(self) + 1;
        return if (at >= fx_meta.enumFields(@typeInfo(View).@"enum").len) .none else @fromBackingInt(at);
    }
};

/// A picture a step of the frame drew, and how it is shown.
pub const Picture = enum(u8) {
    shadow_atlas,
    raw_occlusion,
    smoothed_occlusion,
    geometry_normals,
    geometry_depth,
    motion,

    /// What the showing pass is told to do with what it reads: a depth, a
    /// single number, a facing, a distance, or a move on the screen.
    pub fn mode(self: Picture) f32 {
        return switch (self) {
            .shadow_atlas => 1,
            .raw_occlusion, .smoothed_occlusion => 2,
            .geometry_normals => 3,
            .geometry_depth => 4,
            .motion => 5,
        };
    }
};

/// What can be turned off, each on until it is.
pub const Effect = enum(u8) {
    /// Every light's live shadow.
    shadows,
    ssao,
    ssr,
    glow,
    fog,
    /// The environment's tone curve: the light as it is, cut at white.
    tonemap,
    /// The sun's shafts, its rays through the air, and its lens flare.
    sun_effects,
    /// The light from everywhere: lightmap, probes and the environment's.
    indirect_light,
    /// Temporal antialiasing, where the project asks for it: each frame as
    /// it is drawn, unjittered.
    taa,
};

/// Which effects are on: all of them, until one is turned off.
pub const Effects = std.EnumSet(Effect);

/// What is shown, what is off, and which light alone is drawn.
pub const Debug = struct {
    view: View = .none,
    on: Effects = .full,
    /// The one light whose light is drawn - its entity's number - or
    /// nought for all of them.
    light: u64 = 0,

    /// Whether anything differs from the frame as the game made it.
    pub fn active(self: Debug) bool {
        return self.view != .none or self.on.count() != Effects.full.count() or self.light != 0;
    }

    pub fn has(self: Debug, effect: Effect) bool {
        return self.on.contains(effect);
    }
};

/// The effects a list of names - `ssao,glow` - turns off: a name that is
/// none of them is an error.
pub fn parseOff(list: []const u8) error{UnknownEffect}!Effects {
    var on: Effects = .full;
    var names = std.mem.tokenizeAny(u8, list, ", ");
    while (names.next()) |name| {
        const effect = std.meta.stringToEnum(Effect, name) orelse return error.UnknownEffect;
        on.remove(effect);
    }
    return on;
}

test "a view is drawn by the shader or shown as a picture, and steps round to none" {
    try testing.expectEqual(@as(f32, 1), View.direct_light.inShader());
    try testing.expectEqual(@as(f32, 0), View.shadow_atlas.inShader());
    try testing.expectEqual(Picture.shadow_atlas, View.shadow_atlas.picture().?);
    try testing.expect(View.normals.picture() == null);
    try testing.expectEqual(View.direct_light, View.none.next());
    try testing.expectEqual(View.motion_vectors, View.geometry_depth.next());
    try testing.expectEqual(View.none, View.motion_vectors.next());
    // Every view the shader draws has a number of its own.
    var seen: [16]bool = @splat(false);
    inline for (fx_meta.enumFields(@typeInfo(View).@"enum")) |field| {
        const code = @as(View, @fromBackingInt(field.value)).inShader();
        if (code > 0) {
            const at: usize = @intFromFloat(code);
            try testing.expect(!seen[at]);
            seen[at] = true;
        }
    }
}

test "effects are turned off by name, and a name that is none is refused" {
    const on = try parseOff("ssao, glow");
    try testing.expect(!on.contains(.ssao) and !on.contains(.glow) and on.contains(.shadows));
    try testing.expectError(error.UnknownEffect, parseOff("ssao,bloom"));
    var debug: Debug = .{};
    try testing.expect(!debug.active());
    debug.on = on;
    try testing.expect(debug.active());
}
