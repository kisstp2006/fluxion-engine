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
//! | `material_fields` | Its own numbers in the `Material` block, each a `vec4`, as `Look.more` holds them. |
//! | `outline_vertex` | For one that can be outlined: what moves the vertices of its line, and `outlineColor` in `around`. |

const log = @import("std").log.scoped(.fluxion_engine);

const Material3DData = @import("render3d_components.zig").Material3DData;
const Look = @import("shader3d.zig").Look;
const TextureHandle = @import("../assets/assets.zig").TextureHandle;

pub const Shading = enum(u8) {
    /// Metal and roughness: see `shading/pbr.zig`.
    pbr,
    /// A drawn look: see `shading/toon.zig`.
    toon,
};

/// What a model's import makes its materials: as the project says, or one by
/// name. A shading added above is added here: see the check under it.
pub const ImportShading = enum {
    project,
    pbr,
    toon,

    /// The shading it says, `default` the project's.
    pub fn of(self: ImportShading, default: Shading) Shading {
        return switch (self) {
            .project => default,
            inline else => |named| @field(Shading, @tagName(named)),
        };
    }
};

comptime {
    for (@import("std").enums.values(Shading)) |one| {
        if (!@hasField(ImportShading, @tagName(one))) @compileError("ImportShading has no " ++ @tagName(one));
    }
}

/// How many there are.
pub const count = @import("std").enums.values(Shading).len;

pub const Parts = struct {
    material_fields: []const u8 = "",
    gloss: []const u8,
    rect_lamp: []const u8,
    around: []const u8,
    outline_vertex: []const u8 = "",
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
    /// A model's material, read as metal and roughness, made this shading: and
    /// what of it this cannot show, in words for whoever imported it - or null.
    adopt: *const fn (look: *Material3DData) ?[]const u8,
    /// Its five pictures: what its shader reads as the colour, the light given
    /// off, the surface, the normal map and the occlusion.
    pictures: *const fn (look: Material3DData) [5]TextureHandle,
    /// Whether a line is drawn round it.
    outlined: *const fn (look: Material3DData) bool = neverOutlined,
};

fn neverOutlined(_: Material3DData) bool {
    return false;
}

/// A model's material made `which` shading, what it cannot show said under the
/// model's name: what any model's import does with what it read.
pub fn adopted(look: Material3DData, which: Shading, model_name: []const u8, material_name: []const u8) Material3DData {
    var out = look;
    out.shading = which;
    if (modelOf(which).adopt(&out)) |lost| log.warn("{s}: the material {s} as {s}: {s}", .{ model_name, material_name, modelOf(which).label, lost });
    return out;
}

/// The shading `which` is.
pub fn modelOf(which: Shading) *const Model {
    return switch (which) {
        .pbr => &@import("shading/pbr.zig").model,
        .toon => &@import("shading/toon.zig").model,
    };
}

test "a model's material becomes the shading asked for, and what that cannot show is known" {
    const testing = @import("std").testing;
    const metal: Material3DData = .{ .metallic = 1, .roughness = 0.2 };
    const as_toon = adopted(metal, .toon, "robot.glb", "Steel");
    try testing.expectEqual(Shading.toon, as_toon.shading);
    var again = as_toon;
    try testing.expect(modelOf(.toon).adopt(&again) != null);
    var plaster: Material3DData = .{};
    try testing.expect(modelOf(.toon).adopt(&plaster) == null);
    try testing.expectEqual(Shading.pbr, adopted(metal, .pbr, "robot.glb", "Steel").shading);
    try testing.expectEqual(Shading.toon, ImportShading.project.of(.toon));
    try testing.expectEqual(Shading.pbr, ImportShading.pbr.of(.toon));
}
