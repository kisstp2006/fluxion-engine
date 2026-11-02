// SPDX-License-Identifier: BSD-3-Clause

//! What a surface does with the light that falls on it: its shading, which a
//! material chooses in its `shading`. Each is a module under `shading/` and a
//! name here, and nothing else in the engine knows them apart: the shader of a
//! surface is the engine's part with that shading's own parts in it, compiled
//! apart, so what one costs another does not pay.
//!
//! A shading's parts are shader functions the rest of the engine calls:
//!
//! | Part | What it defines |
//! | --- | --- |
//! | `gloss` | `shine` and `shineGlossed`: what a unit of light from one way gives the eye. Before the lamps. |
//! | `rect_lamp` | `rectLamp`: an `AreaLight3D`'s light on a surface. It may use `rectSeen` and `rectLobe`. |
//! | `around` | `mirroredOf` and `scattersOf`: what it does with the light from everywhere. |

const Material3DData = @import("render3d_components.zig").Material3DData;
const Look = @import("shader3d.zig").Look;

pub const Shading = enum(u8) {
    /// Metal and roughness: see `shading/pbr.zig`.
    pbr,
};

/// How many there are.
pub const count = @import("std").enums.values(Shading).len;

pub const Parts = struct {
    gloss: []const u8,
    rect_lamp: []const u8,
    around: []const u8,
};

pub const Model = struct {
    /// What an editor calls it.
    label: []const u8,
    parts: Parts,
    /// Its own numbers among what the shader is given: what the engine fills
    /// itself is there already.
    fill: *const fn (look: Material3DData, out: *Look) void,
    /// How much of its colour it scatters, for what a bake bounces.
    scatters: *const fn (look: Material3DData) f32,
};

/// The shading `which` is.
pub fn modelOf(which: Shading) *const Model {
    return switch (which) {
        .pbr => &@import("shading/pbr.zig").model,
    };
}
