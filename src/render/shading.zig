// SPDX-License-Identifier: MIT OR Apache-2.0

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
    /// OpenPBR Surface, for real time: see `shading/openpbr.zig`.
    openpbr,
};

/// What a model's import makes its materials: as the project says, or one by
/// name. A shading added above is added here: see the check under it.
pub const ImportShading = enum {
    project,
    pbr,
    toon,
    openpbr,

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

/// What a surface is drawn by: a shading, or a shorter way of drawing some of what
/// its materials are. Never in a file: a material says its shading.
pub const Program = enum(u8) {
    pbr,
    toon,
    openpbr,
    openpbr_lean,
};

pub const program_count = @import("std").enums.values(Program).len;

/// What goes into a program's shader.
pub fn partsOf(comptime which: Program) Parts {
    return switch (which) {
        .pbr, .toon, .openpbr => modelOf(@field(Shading, @tagName(which))).parts,
        .openpbr_lean => @import("shading/openpbr.zig").lean_parts,
    };
}

/// A program's name, for what is said of it.
pub fn labelOf(which: Program) []const u8 {
    return switch (which) {
        .pbr, .openpbr_lean => modelOf(if (which == .pbr) .pbr else .openpbr).label,
        .toon => modelOf(.toon).label,
        .openpbr => modelOf(.openpbr).label,
    };
}

/// The most pictures a material reads past its five.
pub const most_layers = 26;

/// The pictures a material reads past its five, each once however many of its
/// numbers it holds: the layers of what its shader reads, `MATERIAL_MAPS`.
pub const Layered = struct {
    pictures: [most_layers]TextureHandle = undefined,
    count: u32 = 0,

    /// Which layer `picture` is, one being made for it if it is new.
    pub fn layerOf(self: *Layered, picture: TextureHandle) u32 {
        for (self.pictures[0..self.count], 0..) |one, layer| {
            if (one.eql(picture)) return @intCast(layer);
        }
        self.pictures[self.count] = picture;
        self.count += 1;
        return self.count - 1;
    }
};

/// How many there are.
pub const count = @import("std").enums.values(Shading).len;

pub const Parts = struct {
    /// Worked out once a pixel, in the stage, before anything lights it: what
    /// a shading keeps in `private` values. It gives what the colour, the
    /// roughness, the metalness and the alpha are times. And `viewOf`, once the
    /// normal is known, what every light would otherwise work out for itself.
    pixel: []const u8 = no_pixel,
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
    /// How strong the light it gives off is, for what a bake takes of it.
    glow: *const fn (look: Material3DData) f32 = commonGlow,
    /// A model's material, read as metal and roughness, made this shading: and
    /// what of it this cannot show, in words for whoever imported it - or null.
    adopt: *const fn (look: *Material3DData) ?[]const u8,
    /// Its five pictures: what its shader reads as the colour, the light given
    /// off, the surface, the normal map and the occlusion.
    pictures: *const fn (look: Material3DData) [5]TextureHandle,
    /// What draws this material.
    program: *const fn (look: Material3DData) Program,
    /// The pictures it reads past those five.
    layered: *const fn (look: Material3DData, out: *Layered) void = noneLayered,
    /// Whether a line is drawn round it.
    outlined: *const fn (look: Material3DData) bool = neverOutlined,
    /// Whether it lets light through: it is drawn after what is solid, and reads
    /// what was drawn before it in place of its occlusion picture.
    transmits: *const fn (look: Material3DData) bool = neverOutlined,
};

fn commonGlow(look: Material3DData) f32 {
    return @max(look.emission_energy, 0);
}

/// `y` of its side is never set: the layers are read, as far as anything that
/// binds them can tell, and they are never read.
const no_pixel =
    \\vec4 pixelOf(vec2 uv, vec2 uv_across, vec2 uv_down, float bias, vec3 p, vec3 normal, vec4 tangent, float roughness, float metallic) {
    \\    return MATERIAL_MAPS_SIDE.y > 0.5 ? sample_level(MATERIAL_MAPS, vec3(uv, 0.0), 0.0) : vec4(1.0);
    \\}
    \\
    \\void viewOf(vec3 n, vec3 v, float roughness, float metallic) {
    \\}
    \\
    \\
;

fn noneLayered(_: Material3DData, _: *Layered) void {}

fn neverOutlined(_: Material3DData) bool {
    return false;
}

/// Whether a model's material has what only OpenPBR has a place for.
pub fn hasMoreThanMetalAndRoughness(look: Material3DData) bool {
    const open = look.openpbr;
    return open.fuzz_weight > 0 or open.transmission_weight > 0 or open.thin_film_weight > 0;
}

/// A material of the shading it was asked to be: what it was made of goes to
/// where that shading keeps it the first time, and a shading's numbers someone
/// set are left as they are. For an editor's choice.
pub fn chosen(look: *Material3DData) void {
    if (look.shading == .openpbr and @import("std").meta.eql(look.openpbr, @as(@TypeOf(look.openpbr), .{}))) {
        _ = modelOf(.openpbr).adopt(look);
    }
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
        .openpbr => &@import("shading/openpbr.zig").model,
    };
}

test "OpenPBR takes all a model's material says, and PBR says what it cannot show" {
    const testing = @import("std").testing;
    var look: Material3DData = .{ .clearcoat = 0.5, .clearcoat_roughness = 0.25, .anisotropy = -0.5, .specular = 0.25, .emission_energy = 3 };
    look.openpbr.fuzz_weight = 1;
    const open = adopted(look, .openpbr, "robot.glb", "Cloth");
    try testing.expectEqual(@as(f32, 0.5), open.openpbr.coat_weight);
    try testing.expectEqual(@as(f32, 1.5), open.openpbr.coat_ior);
    try testing.expectEqual(@as(f32, 0.5), open.openpbr.specular_roughness_anisotropy);
    // A specular moves what is not metal: through its IOR, the weight being the
    // metal's too. It mirrors as much as it did.
    try testing.expectEqual(@as(f32, 1), open.openpbr.specular_weight);
    try testing.expectApproxEqAbs(@import("shading/pbr.zig").dielectricF0(look), @import("shading/pbr.zig").dielectricF0(open), 1e-5);
    try testing.expectEqual(@as(f32, 300), open.openpbr.emission_luminance);
    // As bright as it was, by the number a script may still set.
    try testing.expectEqual(@as(f32, 3), modelOf(.openpbr).glow(open));
    var running = open;
    running.emission_energy = 2;
    try testing.expectEqual(@as(f32, 6), modelOf(.openpbr).glow(running));
    try testing.expectEqual(@as(f32, 1), open.openpbr.fuzz_weight);
    var as_pbr = look;
    try testing.expect(modelOf(.pbr).adopt(&as_pbr) != null);

    // Chosen in an editor, it takes what it was made of once, and not what
    // someone set after that.
    var chosen_one: Material3DData = .{ .shading = .openpbr, .clearcoat = 0.5 };
    chosen(&chosen_one);
    try testing.expectEqual(@as(f32, 0.5), chosen_one.openpbr.coat_weight);
    chosen_one.openpbr.coat_weight = 0.25;
    chosen(&chosen_one);
    try testing.expectEqual(@as(f32, 0.25), chosen_one.openpbr.coat_weight);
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

test "a picture is one layer however many numbers read it, and a shading without any has none" {
    const testing = @import("std").testing;
    var layers: Layered = .{};
    const first: TextureHandle = .{ .index = 1, .generation = 1 };
    const second: TextureHandle = .{ .index = 2, .generation = 1 };
    try testing.expectEqual(@as(u32, 0), layers.layerOf(first));
    try testing.expectEqual(@as(u32, 1), layers.layerOf(second));
    try testing.expectEqual(@as(u32, 0), layers.layerOf(first));
    try testing.expectEqual(@as(u32, 2), layers.count);

    var look: Material3DData = .{ .shading = .openpbr };
    look.openpbr.coat_weight_map = .{ .texture = first };
    look.openpbr.coat_roughness_map = .{ .texture = first, .channel = .green };
    look.openpbr.fuzz_color_map = second;
    var open: Layered = .{};
    modelOf(.openpbr).layered(look, &open);
    try testing.expectEqual(@as(u32, 2), open.count);
    var plain: Layered = .{};
    modelOf(.pbr).layered(look, &plain);
    try testing.expectEqual(@as(u32, 0), plain.count);

    // What its shader is told: each number's layer times four, and its channel.
    var out: @import("shader3d.zig").Look = undefined;
    out = @import("std").mem.zeroes(@TypeOf(out));
    modelOf(.openpbr).fill(look, &out);
    try testing.expectEqual(@as(f32, 0), out.more[12][0]);
    try testing.expectEqual(@as(f32, 1), out.more[12][1]);
    try testing.expectEqual(@as(f32, -1), out.more[12][2]);
    try testing.expectEqual(@as(f32, 4), out.more[16][2]);
}

test "a material that uses nothing past a base and a gloss goes by the lean program, and one that does by the whole" {
    const testing = @import("std").testing;
    const open = modelOf(.openpbr);
    var look: Material3DData = .{ .shading = .openpbr, .metallic = 0.5, .roughness = 0.25 };
    try testing.expectEqual(Program.openpbr_lean, open.program(look));
    look.openpbr.coat_weight = 0.25;
    try testing.expectEqual(Program.openpbr, open.program(look));
    look.openpbr.coat_weight = 0;
    look.openpbr.specular_color = .{ .r = 1, .g = 0.5, .b = 0.5, .a = 1 };
    try testing.expectEqual(Program.openpbr, open.program(look));
    look.openpbr.specular_color = .white;
    look.openpbr.fuzz_color_map = .{ .index = 1, .generation = 1 };
    try testing.expectEqual(Program.openpbr, open.program(look));
    try testing.expectEqual(Program.pbr, modelOf(.pbr).program(.{}));
    try testing.expectEqual(Program.toon, modelOf(.toon).program(.{ .shading = .toon }));
    try testing.expectEqualStrings(open.label, labelOf(.openpbr_lean));
}
