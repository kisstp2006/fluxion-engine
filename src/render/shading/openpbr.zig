// SPDX-License-Identifier: MIT OR Apache-2.0

//! OpenPBR Surface (specification 1.1.1) for drawing in real time. The slabs are
//! layered as the specification says, by albedo scaling:
//!
//!     surface  = layer(coated base, fuzz, fuzz_weight)
//!     coated   = layer(substrate, coat, coat_weight)
//!     substrate = mix(dielectric, metal, base_metalness)
//!     dielectric = mix(opaque, translucent, transmission_weight)
//!     opaque   = mix(glossy-diffuse, subsurface, subsurface_weight)
//!
//! Diffuse is EON (Portsmouth, Kutz, Hill 2024), metal F82-tint (Kutz 2021), the
//! gloss and the coat GGX, the fuzz Zeltner, Burley and Chiang's LTC (2022), the
//! thin film Belcour and Barla's (2017) folded into the Fresnel factors. Coat
//! darkening and roughening are the specification's own recommendations.
//!
//! Measured against MaterialX's `open_pbr_surface`, the specification's reference
//! graph, whose formulas for what a whole lobe gives back and for subsurface
//! scattering these are. What cannot be drawn as it is in real time: transmission
//! reads the picture as drawn so far, so one such surface does not show through
//! another and depth is what the material says, not the mesh's. The specification
//! allows such approximations.
//!
//! The base colour, its opacity, the metalness, the specular roughness and IOR,
//! the normal map and the emission colour are the material's common fields, shown
//! under the specification's names. See `shading.zig` for what a shading is.

const std = @import("std");

const assets = @import("../../assets/assets.zig");
const attr = @import("../../reflect/attr.zig");
const Color = @import("../../math/color.zig").Color;
const Material3DData = @import("../render3d_components.zig").Material3DData;
const Look = @import("../shader3d.zig").Look;
const shading = @import("../shading.zig");
const toLinear = @import("../renderer3d.zig").linear;

/// Which of a picture's channels a number reads.
pub const Channel = enum(u32) { red, green, blue, alpha };

/// A picture that a number is times, across the surface.
pub const Map = extern struct {
    texture: assets.TextureHandle = .none,
    channel: Channel = .red,

    pub const reflect_name = "OpenPbrMap";
    pub const reflect_fields = .{
        .texture = .{attr.Doc{ .text = "The picture" }},
        .channel = .{attr.Doc{ .text = "Which of its channels" }},
    };
};

/// What a material has of its own in this shading, by the specification's names.
/// Past those, the pictures each number is times: `_map`. Its IORs have none: they
/// are what a whole draw's Fresnel is worked out from.
pub const Numbers = extern struct {
    base_weight: f32 = 1,
    base_weight_map: Map = .{},
    base_diffuse_roughness: f32 = 0,
    base_diffuse_roughness_map: Map = .{},
    specular_weight: f32 = 1,
    specular_weight_map: Map = .{},
    specular_color: Color = .white,
    specular_color_map: assets.TextureHandle = .none,
    specular_roughness_anisotropy: f32 = 0,
    specular_roughness_anisotropy_map: Map = .{},
    transmission_weight: f32 = 0,
    transmission_weight_map: Map = .{},
    transmission_color: Color = .white,
    transmission_color_map: assets.TextureHandle = .none,
    transmission_depth: f32 = 0,
    transmission_scatter: Color = .black,
    transmission_scatter_anisotropy: f32 = 0,
    transmission_dispersion_scale: f32 = 0,
    transmission_dispersion_abbe_number: f32 = 20,
    subsurface_weight: f32 = 0,
    subsurface_weight_map: Map = .{},
    /// The specification's 0.8 is in linear light, as a colour here is not.
    subsurface_color: Color = .{ .r = 0.9063, .g = 0.9063, .b = 0.9063, .a = 1 },
    subsurface_color_map: assets.TextureHandle = .none,
    subsurface_radius: f32 = 1,
    subsurface_radius_map: Map = .{},
    /// So is its 1, 0.5, 0.25.
    subsurface_radius_scale: Color = .{ .r = 1, .g = 0.7354, .b = 0.5371, .a = 1 },
    subsurface_scatter_anisotropy: f32 = 0,
    coat_weight: f32 = 0,
    coat_weight_map: Map = .{},
    coat_color: Color = .white,
    coat_color_map: assets.TextureHandle = .none,
    coat_roughness: f32 = 0,
    coat_roughness_map: Map = .{},
    coat_roughness_anisotropy: f32 = 0,
    coat_roughness_anisotropy_map: Map = .{},
    coat_ior: f32 = 1.6,
    coat_darkening: f32 = 1,
    coat_darkening_map: Map = .{},
    fuzz_weight: f32 = 0,
    fuzz_weight_map: Map = .{},
    fuzz_color: Color = .white,
    fuzz_color_map: assets.TextureHandle = .none,
    fuzz_roughness: f32 = 0.5,
    fuzz_roughness_map: Map = .{},
    thin_film_weight: f32 = 0,
    thin_film_weight_map: Map = .{},
    thin_film_thickness: f32 = 0.5,
    thin_film_thickness_map: Map = .{},
    thin_film_ior: f32 = 1.4,
    /// How bright the light it gives off is, in nits. The specification starts it
    /// at nought; here the emission colour starts black, which is no light as well,
    /// and this at what one of the engine's units is, so a colour alone shines.
    emission_luminance: f32 = nits_per_unit,
    /// The base colour's opacity, past its alpha.
    geometry_opacity_map: Map = .{},
    /// The metalness and the specular roughness, read from a channel each: for
    /// files that keep them apart, as the surface picture does not.
    base_metalness_map: Map = .{},
    specular_roughness_map: Map = .{},
    geometry_thin_walled: bool = false,
    /// How far the way of the mesh's tangents is turned.
    geometry_tangent_rotation: f32 = 0,
    /// The coat's own normal map: without one it lies over the geometry, not over
    /// the base's normal map.
    geometry_coat_normal_map: assets.TextureHandle = .none,
    /// Which way across the surface anisotropy goes, in red and green as a normal
    /// map's are: one for its gloss, and one for its coat that else follows it.
    geometry_tangent_map: assets.TextureHandle = .none,
    geometry_coat_tangent_map: assets.TextureHandle = .none,

    pub const reflect_name = "OpenPbrMaterial";
    pub const reflect_fields = .{
        .base_weight = .{ attr.Group{ .name = "Base" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "Times the base colour: the albedo of the glossy-diffuse slab, and the metal's reflectivity" } },
        .base_diffuse_roughness = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How rough the diffuse is: nought is Lambertian, more flatter, as chalk and the moon are" } },
        .specular_weight = .{ attr.Group{ .name = "Specular" }, attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "Times what the dielectric's Fresnel gives by its IOR, and the metal's reflectivity" } },
        .specular_color = .{attr.Doc{ .text = "Tints what the dielectric mirrors as light first meets it, and the metal's edge" }},
        .specular_roughness_anisotropy = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much its gloss is drawn out along the tangents: nought is the same each way" } },
        .transmission_weight = .{ attr.Group{ .name = "Transmission" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the dielectric base lets light through it rather than scattering it" } },
        .transmission_color = .{attr.Doc{ .text = "The colour light takes going through: at transmission_depth when that is more than nought" }},
        .transmission_depth = .{ attr.Range{ .min = 0, .max = 10 }, attr.Doc{ .text = "How deep transmission_color is reached, in units: nought for a tint at the surface" } },
        .transmission_scatter = .{attr.Doc{ .text = "The colour of what scatters inside the medium, at transmission_depth" }},
        .transmission_scatter_anisotropy = .{ attr.Range{ .min = -1, .max = 1 }, attr.Doc{ .text = "Which way what scatters inside goes: forward over nought, back under it" } },
        .transmission_dispersion_scale = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much it splits light into colours going through" } },
        .transmission_dispersion_abbe_number = .{ attr.Range{ .min = 9, .max = 91 }, attr.Doc{ .text = "The medium's Abbe number: lower splits colours more" } },
        .subsurface_weight = .{ attr.Group{ .name = "Subsurface" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the dielectric base is light scattering under the surface: skin, wax" } },
        .subsurface_color = .{attr.Doc{ .text = "The colour of the surface as subsurface scattering makes it" }},
        .subsurface_radius = .{ attr.Range{ .min = 0, .max = 10 }, attr.Doc{ .text = "How far light scatters under the surface, in units" } },
        .subsurface_radius_scale = .{attr.Doc{ .text = "Times the radius for red, green and blue" }},
        .subsurface_scatter_anisotropy = .{ attr.Range{ .min = -1, .max = 1 }, attr.Doc{ .text = "Which way light scatters under the surface: forward over nought, back under it" } },
        .coat_weight = .{ attr.Group{ .name = "Coat" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the surface a clear coat covers" } },
        .coat_color = .{attr.Doc{ .text = "The coat's colour: the square of what passes through it straight on" }},
        .coat_roughness = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How rough its coat is" } },
        .coat_roughness_anisotropy = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much the coat's gloss is drawn out along the tangents" } },
        .coat_ior = .{ attr.Range{ .min = 1, .max = 3 }, attr.Doc{ .text = "How the coat bends light" } },
        .coat_darkening = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much light bouncing inside the coat darkens and saturates what is under it: one as it is physically, nought none" } },
        .fuzz_weight = .{ attr.Group{ .name = "Fuzz" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the surface a layer of fine hairs covers: cloth, peach skin" } },
        .fuzz_color = .{attr.Doc{ .text = "The colour of the light its hairs throw back" }},
        .fuzz_roughness = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How rough its hairs are: low for a sharp edge glow, high for a soft sheen" } },
        .thin_film_weight = .{ attr.Group{ .name = "Thin film" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the surface a thin film covers, which colours what it mirrors: oil, soap, tempered steel" } },
        .thin_film_thickness = .{ attr.Range{ .min = 0, .max = 1 }, attr.Unit{ .text = "µm" }, attr.Doc{ .text = "How thick the film is, in micrometres" } },
        .thin_film_ior = .{ attr.Range{ .min = 1, .max = 3 }, attr.Doc{ .text = "How the film bends light" } },
        .emission_luminance = .{ attr.Group{ .name = "Emission" }, attr.Range{ .min = 0, .max = 10000 }, attr.Unit{ .text = "nits" }, attr.Doc{ .text = "How bright the light it gives off is: 100 is one of the engine's units" } },
        .geometry_thin_walled = .{ attr.Group{ .name = "Geometry" }, attr.Doc{ .text = "Whether it is a sheet with no inside: both sides look alike, and what it lets through does not bend" } },
        .geometry_tangent_rotation = .{ attr.Angle{}, attr.Doc{ .text = "How far the way anisotropy goes is turned from the mesh's tangents" } },
        .geometry_coat_normal_map = .{attr.Doc{ .text = "The coat's own normal map: without one it lies over the geometry, not over the base's normal map" }},
        .geometry_tangent_map = .{attr.Doc{ .text = "Which way anisotropy goes across the surface, in red and green as a normal map's are" }},
        .geometry_coat_tangent_map = .{attr.Doc{ .text = "Which way the coat's anisotropy goes: without one, as the base's" }},
    };
};

pub const model: shading.Model = .{
    .label = "OpenPBR",
    .parts = partsFor(false),
    .program = program,
    .fill = fill,
    .scatters = scatters,
    .glow = glow,
    .adopt = adopt,
    .pictures = pictures,
    .layered = layered,
    .transmits = transmits,
};

/// A surface with nothing past a base and a gloss goes by a program of its own. What
/// is behind a condition costs a pixel as if it ran: the compilers flatten it, so
/// what a material does not use has to not be there. It draws the same.
pub const lean_parts: shading.Parts = partsFor(true);

fn partsFor(comptime lean: bool) shading.Parts {
    return .{
        .material_fields = material_fields,
        .gloss = kept(gloss_part, lean),
        .pixel = "",
        .rect_lamp = kept(rect_lamp_part, lean),
        .around = kept(around_part, lean),
    };
}

/// A part's text as one program has it: what is between `// #full` and `// #end`
/// for the whole shading alone, and between `// #lean` and `// #end` for the other.
fn kept(comptime text: []const u8, comptime lean: bool) []const u8 {
    comptime {
        @setEvalBranchQuota(4_000_000);
        var out: [text.len]u8 = undefined;
        var length: usize = 0;
        var keep = true;
        var at: usize = 0;
        while (at < text.len) {
            const end = (std.mem.findScalarPos(u8, text, at, '\n') orelse text.len - 1) + 1;
            const line = std.mem.trim(u8, text[at..end], " \n");
            if (std.mem.eql(u8, line, "// #full")) {
                keep = !lean;
            } else if (std.mem.eql(u8, line, "// #lean")) {
                keep = lean;
            } else if (std.mem.eql(u8, line, "// #end")) {
                keep = true;
            } else if (keep) {
                @memcpy(out[length..][0 .. end - at], text[at..end]);
                length += end - at;
            }
            at = end;
        }
        const final = out[0..length].*;
        return &final;
    }
}

/// What it is drawn by.
fn program(look: Material3DData) shading.Program {
    const open = look.openpbr;
    var layers: shading.Layered = .{};
    _ = mapsOf(open, &layers);
    const plain = layers.count == 0 and open.coat_weight <= 0 and open.fuzz_weight <= 0 and open.thin_film_weight <= 0 and
        open.subsurface_weight <= 0 and open.transmission_weight <= 0 and open.specular_roughness_anisotropy <= 0 and
        open.base_diffuse_roughness <= 0 and std.meta.eql(open.specular_color, Color.white);
    return if (plain) .openpbr_lean else .openpbr;
}

/// Whether light goes through it, read from what is behind: what is laid over
/// what is behind by its alpha has no use for that.
fn transmits(look: Material3DData) bool {
    return look.openpbr.transmission_weight > 0 and look.transparency == .disabled and look.metallic < 1;
}

/// What the specification's emission luminance is, of the engine's units: a
/// surface lit white under light of one gives back about one.
pub const nits_per_unit = 100;

/// The ratio of IORs at the base, under as much of the coat as there is:
/// `specular_ior_ratio`.
fn baseIorRatio(look: Material3DData) f32 {
    const open = look.openpbr;
    const ior = @max(look.ior, 0.01);
    return std.math.lerp(ior, ior / @max(open.coat_ior, 0.01), std.math.clamp(open.coat_weight, 0, 1));
}

/// What the dielectric mirrors face on: Fresnel's for its ratio, times its
/// weight and no more than all of it (`modulated_ior`).
pub fn dielectricF0(look: Material3DData) f32 {
    const eta = baseIorRatio(look);
    const r = (1 - eta) / (1 + eta);
    return std.math.clamp(r * r * @max(look.openpbr.specular_weight, 0), 0, 1);
}

/// The ratio of IORs that mirrors that much: `modulated_ior`'s `eta`, on the same
/// side of one as it was. For a surface that works out none of it at each pixel.
fn modulatedIorRatio(look: Material3DData) f32 {
    const root = @min(@sqrt(dielectricF0(look)), 0.999);
    const sign: f32 = if (baseIorRatio(look) < 1) -1 else 1;
    return (1 + sign * root) / (1 - sign * root);
}

/// How much of what leaves the base comes back from inside the coat, a rough
/// base's (`internal_diffuse_reflection_coefficient_for_rough_base`), by Kulla
/// and Conty's fit of the mean of Fresnel's factor.
fn coatInternalReflection(coat_ior: f32) f32 {
    const eta = @max(coat_ior, 1.0001);
    const mean = (eta - 1) / (4.08567 + 1.00071 * eta);
    return 1 - (1 - mean) / (eta * eta);
}

fn fill(look: Material3DData, out: *Look) void {
    const open = look.openpbr;
    const clamp01 = struct {
        fn of(x: f32) f32 {
            return std.math.clamp(x, 0, 1);
        }
    }.of;
    const weight = clamp01(open.base_weight);
    for (out.albedo_color[0..3]) |*c| c.* *= weight;
    out.surface[0] = clamp01(look.metallic);
    out.surface[1] = clamp01(look.roughness);
    out.facing[2] = dielectricF0(look);
    const tint = toLinear(open.specular_color);
    const coat = toLinear(open.coat_color);
    const fuzz = toLinear(open.fuzz_color);
    const through = toLinear(open.transmission_color);
    const scatter = toLinear(open.transmission_scatter);
    const sub = toLinear(open.subsurface_color);
    const scale = toLinear(open.subsurface_radius_scale);
    const coat_weight = clamp01(open.coat_weight);
    // How far the coat's roughness and its ratio go: worked out once, per draw.
    const coat_ior = @max(open.coat_ior, 1);
    const coat_r = (coat_ior - 1) / (coat_ior + 1);
    out.more[0] = .{ tint[0], tint[1], tint[2], @max(open.specular_weight, 0) };
    out.more[1] = .{ clamp01(open.base_diffuse_roughness), clamp01(open.specular_roughness_anisotropy), open.geometry_tangent_rotation, if (open.geometry_thin_walled) 1 else 0 };
    out.more[2] = .{ coat[0], coat[1], coat[2], coat_weight };
    out.more[3] = .{ clamp01(open.coat_roughness), clamp01(open.coat_roughness_anisotropy), coat_r * coat_r, coat_ior };
    out.more[4] = .{ clamp01(open.coat_darkening), coatInternalReflection(coat_ior), modulatedIorRatio(look), @max(look.ior, 0.01) };
    out.more[5] = .{ fuzz[0], fuzz[1], fuzz[2], clamp01(open.fuzz_weight) };
    out.more[6] = .{ std.math.clamp(open.fuzz_roughness, 0.01, 1), clamp01(open.thin_film_weight), @max(open.thin_film_thickness, 0) * 1000, @max(open.thin_film_ior, 1) };
    out.more[7] = .{ through[0], through[1], through[2], clamp01(open.transmission_weight) };
    out.more[8] = .{ @max(open.transmission_depth, 0), clamp01(open.transmission_dispersion_scale), @max(open.transmission_dispersion_abbe_number, 1), std.math.clamp(open.transmission_scatter_anisotropy, -1, 1) };
    out.more[9] = .{ scatter[0], scatter[1], scatter[2], if (transmits(look)) 1 else 0 };
    // What it reads where the occlusion picture is, then, is what is behind it.
    if (transmits(look)) out.surface[3] = 0;
    var unused: shading.Layered = .{};
    const maps = mapsOf(open, &unused);
    for (out.more[12..19], 0..) |*row, r| row.* = maps[r * 4..][0..4].*;
    out.more[10] = .{ sub[0], sub[1], sub[2], clamp01(open.subsurface_weight) };
    out.more[11] = .{ scale[0] * open.subsurface_radius, scale[1] * open.subsurface_radius, scale[2] * open.subsurface_radius, std.math.clamp(open.subsurface_scatter_anisotropy, -1, 1) };
    // What it gives off, through its coat straight on.
    const light = toLinear(look.emission);
    const energy = glow(look);
    for (out.emission_color[0..3], light[0..3], coat[0..3]) |*c, l, through_coat| c.* = l * energy * std.math.lerp(1, through_coat, coat_weight);
    if (look.emission_mode == .add and !look.emission_texture.isNone()) out.emission_color[3] = energy;
}

/// What is neither metal nor let through scatters, as much as its base says.
fn scatters(look: Material3DData) f32 {
    const open = look.openpbr;
    return std.math.clamp(open.base_weight, 0, 1) * (1 - std.math.clamp(look.metallic, 0, 1)) * (1 - std.math.clamp(open.transmission_weight, 0, 1));
}

fn glow(look: Material3DData) f32 {
    // Times the common number, which a script or a World2D sets while it runs.
    return @max(look.emission_energy, 0) * @max(look.openpbr.emission_luminance, 0) / nits_per_unit;
}

/// A material read as metal and roughness, and what its file said of the coat,
/// the fuzz and the rest kept: everything of it has a place here.
fn adopt(look: *Material3DData) ?[]const u8 {
    const open = &look.openpbr;
    if (look.clearcoat > 0) {
        open.coat_weight = look.clearcoat;
        open.coat_roughness = look.clearcoat_roughness;
        // glTF's coat is of a fixed IOR.
        open.coat_ior = 1.5;
    }
    if (look.anisotropy != 0) {
        open.specular_roughness_anisotropy = @abs(look.anisotropy);
        open.geometry_tangent_rotation = look.anisotropy_rotation + @as(f32, if (look.anisotropy < 0) std.math.pi / 2.0 else 0);
    }
    // Its `specular` moves only what is not metal, as an IOR does: OpenPBR's
    // weight would move the metal too.
    if (look.specular != 0.5) {
        const ior = @max(look.ior, 1);
        const r = (ior - 1) / (ior + 1);
        const root = @min(@sqrt(r * r * 2 * @max(look.specular, 0)), 0.999);
        look.ior = (1 + root) / (1 - root);
        look.specular = 0.5;
    }
    open.emission_luminance = look.emission_energy * nits_per_unit;
    look.emission_energy = 1;
    return null;
}

fn pictures(look: Material3DData) [5]assets.TextureHandle {
    return .{ look.albedo_texture, look.emission_texture, look.metallic_roughness_texture, look.normal_texture, if (transmits(look)) .none else look.occlusion_texture };
}

/// Each picture in the order of its shader's `OPBR_MAPS_A` to `_G`.
const map_fields = [_][]const u8{
    "coat_weight_map",            "coat_roughness_map",                "fuzz_weight_map",         "transmission_weight_map",
    "fuzz_roughness_map",         "thin_film_weight_map",              "thin_film_thickness_map", "coat_roughness_anisotropy_map",
    "base_diffuse_roughness_map", "specular_roughness_anisotropy_map", "specular_weight_map",     "coat_darkening_map",
    "subsurface_weight_map",      "subsurface_radius_map",             "base_weight_map",         "base_metalness_map",
    "specular_color_map",         "coat_color_map",                    "fuzz_color_map",          "subsurface_color_map",
    "transmission_color_map",     "geometry_coat_normal_map",          "geometry_tangent_map",    "geometry_coat_tangent_map",
    "specular_roughness_map",     "geometry_opacity_map",
};

/// What its shader is told of each picture: nothing where it has none, else its
/// layer times four and the channel. The layers are `out`'s.
fn mapsOf(open: Numbers, out: *shading.Layered) [(map_fields.len + 3) / 4 * 4]f32 {
    var said: [(map_fields.len + 3) / 4 * 4]f32 = @splat(-1);
    inline for (map_fields, 0..) |name, at| {
        const held = @field(open, name);
        if (@TypeOf(held) == Map) {
            if (!held.texture.isNone()) said[at] = @floatFromInt(out.layerOf(held.texture) * 4 + @intFromEnum(held.channel));
        } else if (!held.isNone()) said[at] = @floatFromInt(out.layerOf(held) * 4);
    }
    return said;
}

fn layered(look: Material3DData, out: *shading.Layered) void {
    _ = mapsOf(look.openpbr, out);
}

const material_fields =
    \\    vec4 OPBR_SPECULAR;
    \\    vec4 OPBR_BASE;
    \\    vec4 OPBR_COAT;
    \\    vec4 OPBR_COAT_GLOSS;
    \\    vec4 OPBR_COAT_DARK;
    \\    vec4 OPBR_FUZZ;
    \\    vec4 OPBR_FUZZ_FILM;
    \\    vec4 OPBR_TRANSMIT;
    \\    vec4 OPBR_TRANSMIT_MEDIUM;
    \\    vec4 OPBR_TRANSMIT_SCATTER;
    \\    vec4 OPBR_SUB;
    \\    vec4 OPBR_SUB_RADIUS;
    \\    vec4 OPBR_MAPS_A;
    \\    vec4 OPBR_MAPS_B;
    \\    vec4 OPBR_MAPS_C;
    \\    vec4 OPBR_MAPS_D;
    \\    vec4 OPBR_MAPS_E;
    \\    vec4 OPBR_MAPS_F;
    \\    vec4 OPBR_MAPS_G;
    \\
;

const gloss_part =
    \\// What the surface is at this pixel: its numbers times its pictures, worked out
    \\// once and read by everything that lights it. The numbers' own layout, with
    \\// `atBase.z` what it mirrors face on, and `atCoatDark.z` and `.w` the estimate
    \\// of its roughness and its ratio of IORs that mirrors that much.
    \\private vec4 atSpecular;
    \\private vec4 atBase;
    \\private vec4 atCoat;
    \\private vec4 atCoatGloss;
    \\private vec4 atCoatDark;
    \\private vec4 atFuzz;
    \\private vec4 atFuzzFilm;
    \\private vec4 atTransmit;
    \\private vec4 atSub;
    \\private vec4 atSubRadius;
    \\// The coat's normal, the geometry's unless a picture says otherwise; and the
    \\// two ways the lobes are drawn out along, turned, with their side in `w`.
    \\private vec3 atCoatNormal;
    \\private vec4 atAlong;
    \\private vec4 atCoatAlong;
    \\// What each picture made of the colour, roughness, metalness and alpha.
    \\private vec4 atPixelTimes;
    \\// What every light's lobe has alike, seen from here, worked out once (`viewOf`):
    \\// how far from straight on, the roughness under the coat, the lobe's mean width
    \\// and Fresnel's factor; its two widths and what the whole lobe gives back; what
    \\// the dielectric's whole lobe mirrors, how much more its bounces give per what
    \\// it mirrors, and what it leaves to scatter.
    \\private vec4 atLobe;
    \\private vec4 atLobeWhole;
    \\private vec3 atWhole;
    \\private float atKeptBy;
    \\private float atNotMirrored;
    \\
    \\// #full
    \\// A layer's texel: `at` is its layer times four, and a channel.
    \\vec4 opbrTexel(float at, vec2 uv, float level) {
    \\    return sample_level(MATERIAL_MAPS, vec3(uv, floor(at * 0.25)), level);
    \\}
    \\// #end
    \\
    \\// #full
    \\float opbrMapped(float at, vec2 uv, float level) {
    \\    if (at < 0.0) {
    \\        return 1.0;
    \\    }
    \\    vec4 texel = opbrTexel(at, uv, level);
    \\    float channel = at - 4.0 * floor(at * 0.25);
    \\    return channel < 0.5 ? texel.r : (channel < 1.5 ? texel.g : (channel < 2.5 ? texel.b : texel.a));
    \\}
    \\// #end
    \\
    \\// #full
    \\vec3 opbrMappedColor(float at, vec2 uv, float level) {
    \\    return at < 0.0 ? vec3(1.0) : toLinear(opbrTexel(at, uv, level).rgb);
    \\}
    \\// #end
    \\
    \\// #full
    \\// Which way a picture says, on the surface, from its red and green.
    \\vec2 opbrMappedWay(float at, vec2 uv, float level, vec2 otherwise) {
    \\    if (at < 0.0) {
    \\        return otherwise;
    \\    }
    \\    vec2 way = opbrTexel(at, uv, level).rg * 2.0 - vec2(1.0);
    \\    return dot(way, way) > 0.0001 ? normalize(way) : otherwise;
    \\}
    \\// #end
    \\
    \\// #full
    \\// The numbers of what has pictures, times them.
    \\void opbrMapsAt(vec2 uv, vec2 uv_across, vec2 uv_down, float bias) {
    \\    float level = 0.5 * log2(max(max(dot(uv_across, uv_across), dot(uv_down, uv_down)), 0.00000001)) + MATERIAL_MAPS_SIDE.x + bias;
    \\    atSpecular = vec4(atSpecular.rgb * opbrMappedColor(OPBR_MAPS_E.x, uv, level), atSpecular.w * opbrMapped(OPBR_MAPS_C.z, uv, level));
    \\    atCoat = vec4(atCoat.rgb * opbrMappedColor(OPBR_MAPS_E.y, uv, level), atCoat.w * opbrMapped(OPBR_MAPS_A.x, uv, level));
    \\    atCoatGloss.xy = atCoatGloss.xy * vec2(opbrMapped(OPBR_MAPS_A.y, uv, level), opbrMapped(OPBR_MAPS_B.w, uv, level));
    \\    atFuzz = vec4(atFuzz.rgb * opbrMappedColor(OPBR_MAPS_E.z, uv, level), atFuzz.w * opbrMapped(OPBR_MAPS_A.z, uv, level));
    \\    atFuzzFilm.xyz = vec3(max(atFuzzFilm.x * opbrMapped(OPBR_MAPS_B.x, uv, level), 0.01), atFuzzFilm.y * opbrMapped(OPBR_MAPS_B.y, uv, level), atFuzzFilm.z * opbrMapped(OPBR_MAPS_B.z, uv, level));
    \\    atTransmit = vec4(atTransmit.rgb * opbrMappedColor(OPBR_MAPS_F.x, uv, level), atTransmit.w * opbrMapped(OPBR_MAPS_A.w, uv, level));
    \\    atSub = vec4(atSub.rgb * opbrMappedColor(OPBR_MAPS_E.w, uv, level), atSub.w * opbrMapped(OPBR_MAPS_D.x, uv, level));
    \\    atSubRadius.rgb = atSubRadius.rgb * opbrMapped(OPBR_MAPS_D.y, uv, level);
    \\    atBase.xy = atBase.xy * vec2(opbrMapped(OPBR_MAPS_C.x, uv, level), opbrMapped(OPBR_MAPS_C.y, uv, level));
    \\    atCoatDark.x = atCoatDark.x * opbrMapped(OPBR_MAPS_C.w, uv, level);
    \\    atPixelTimes = vec4(opbrMapped(OPBR_MAPS_D.z, uv, level), opbrMapped(OPBR_MAPS_G.x, uv, level), opbrMapped(OPBR_MAPS_D.w, uv, level), opbrMapped(OPBR_MAPS_G.y, uv, level));
    \\}
    \\// #end
    \\
    \\// #full
    \\vec4 pixelOf(vec2 uv, vec2 uv_across, vec2 uv_down, float bias, vec3 p, vec3 normal, vec4 tangent, float roughness, float metallic) {
    \\    atSpecular = OPBR_SPECULAR;
    \\    atCoat = OPBR_COAT;
    \\    atCoatGloss = OPBR_COAT_GLOSS;
    \\    atFuzz = OPBR_FUZZ;
    \\    atFuzzFilm = OPBR_FUZZ_FILM;
    \\    atTransmit = OPBR_TRANSMIT;
    \\    atSub = OPBR_SUB;
    \\    atSubRadius = OPBR_SUB_RADIUS;
    \\    atBase = OPBR_BASE;
    \\    atCoatDark = OPBR_COAT_DARK;
    \\    atPixelTimes = vec4(1.0);
    \\    bool mapped = MATERIAL_MAPS_SIDE.z > 0.5;
    \\    if (mapped) {
    \\        opbrMapsAt(uv, uv_across, uv_down, bias);
    \\    }
    \\    if (atFuzzFilm.z <= 0.0) {
    \\        atFuzzFilm.y = 0.0;
    \\    }
    \\    // The dielectric's Fresnel, by its ratio of IORs under as much coat as there
    \\    // is, times its weight and no more than all of it (`modulated_ior`).
    \\    float ior = OPBR_COAT_DARK.w;
    \\    float ratio = mix(ior, ior / max(OPBR_COAT_GLOSS.w, 0.01), atCoat.w);
    \\    float reflects = (1.0 - ratio) / (1.0 + ratio);
    \\    float f0 = clamp(reflects * reflects * atSpecular.w, 0.0, 1.0);
    \\    float root = min(sqrt(f0), 0.999);
    \\    float side = ratio < 1.0 ? -1.0 : 1.0;
    \\    atBase.z = f0;
    \\    float rough = clamp(roughness * atPixelTimes.y, 0.0, 1.0);
    \\    atCoatDark.z = mix(mix(1.0, rough, f0), rough, clamp(metallic * atPixelTimes.z, 0.0, 1.0));
    \\    atCoatDark.w = (1.0 + side * root) / (1.0 - side * root);
    \\    // A coat is over the geometry, not over the base's normal map, unless it has
    \\    // a map of its own (`geometry_coat_normal`). None of this for what has neither
    \\    // a coat nor anisotropy.
    \\    atAlong = vec4(0.0);
    \\    atCoatAlong = vec4(0.0);
    \\    atCoatNormal = vec3(0.0, 0.0, 1.0);
    \\    bool grained = atBase.y > 0.0 || atCoatGloss.y > 0.0;
    \\    if (atCoat.w > 0.0 || grained) {
    \\        vec3 v = normalize(mix(CAMERA_POSITION.xyz - p, -CAMERA_FORWARD.xyz, CAMERA_FORWARD.w));
    \\        vec3 ng = normalize(normal);
    \\        if (FACING.x > 0.5 && dot(ng, v) < 0.0) {
    \\            ng = -ng;
    \\        }
    \\        atCoatNormal = ng;
    \\        if (dot(tangent.xyz, tangent.xyz) > 0.001) {
    \\            float level = mapped ? 0.5 * log2(max(max(dot(uv_across, uv_across), dot(uv_down, uv_down)), 0.00000001)) + MATERIAL_MAPS_SIDE.x + bias : 0.0;
    \\            vec3 t = normalize(tangent.xyz - ng * dot(ng, tangent.xyz));
    \\            vec3 b = cross(ng, t) * tangent.w;
    \\            if (OPBR_MAPS_F.y >= 0.0) {
    \\                vec2 tilt = opbrTexel(OPBR_MAPS_F.y, uv, level).rg * 2.0 - vec2(1.0);
    \\                atCoatNormal = normalize(t * tilt.x + b * tilt.y + ng * sqrt(max(1.0 - dot(tilt, tilt), 0.0)));
    \\            }
    \\            if (grained) {
    \\                float turned_c = cos(OPBR_BASE.z);
    \\                float turned_s = sin(OPBR_BASE.z);
    \\                vec2 way = opbrMappedWay(OPBR_MAPS_F.z, uv, level, vec2(1.0, 0.0));
    \\                atAlong = vec4(t * (way.x * turned_c - way.y * turned_s) + b * (way.y * turned_c + way.x * turned_s), tangent.w);
    \\                vec2 coat_way = opbrMappedWay(OPBR_MAPS_F.w, uv, level, way);
    \\                atCoatAlong = vec4(t * (coat_way.x * turned_c - coat_way.y * turned_s) + b * (coat_way.y * turned_c + coat_way.x * turned_s), tangent.w);
    \\            }
    \\        }
    \\    }
    \\    return atPixelTimes;
    \\}
    \\// #end
    \\
    \\// #lean
    \\// What a surface with none of the rest is at a pixel: the numbers worked out once
    \\// a draw. Its layers are read, as far as anything that binds them can tell.
    \\vec4 pixelOf(vec2 uv, vec2 uv_across, vec2 uv_down, float bias, vec3 p, vec3 normal, vec4 tangent, float roughness, float metallic) {
    \\    atSpecular = OPBR_SPECULAR;
    \\    atBase = vec4(0.0, 0.0, FACING.z, 0.0);
    \\    atCoatDark = vec4(0.0, 0.0, 0.0, OPBR_COAT_DARK.z);
    \\    return MATERIAL_MAPS_SIDE.y > 0.5 ? sample_level(MATERIAL_MAPS, vec3(uv, 0.0), 0.0) : vec4(1.0);
    \\}
    \\
    \\vec3 opbrDiffuse(vec3 color, float n_v, float n_l, float l_v, float r) {
    \\    return color;
    \\}
    \\
    \\vec3 opbrDiffuseWhole(vec3 color, float n_v, float r) {
    \\    return color;
    \\}
    \\// #end
    \\
    \\float opbrPow5(float x) {
    \\    float xx = x * x;
    \\    return xx * xx * x;
    \\}
    \\
    \\// Fresnel's factor of a dielectric of IOR ratio `eta`, as it is.
    \\float opbrFresnel(float c, float eta) {
    \\    float g2 = eta * eta + c * c - 1.0;
    \\    if (g2 < 0.0) {
    \\        return 1.0;
    \\    }
    \\    float g = sqrt(g2);
    \\    float a = (g - c) / (g + c);
    \\    float b = ((g + c) * c - 1.0) / ((g - c) * c + 1.0);
    \\    return 0.5 * a * a * (1.0 + b * b);
    \\}
    \\
    \\// What GGX of width `alpha` gives back of all light round it, seen `x` from
    \\// straight on: the scale of what it mirrors face on, and what is added to it at
    \\// its edge. MaterialX's rational fit to its Monte Carlo data.
    \\vec2 opbrLobeAlbedo(float x, float y) {
    \\    float x2 = x * x;
    \\    float y2 = y * y;
    \\    vec4 r = vec4(0.1003, 0.9345, 1.0, 1.0) +
    \\        vec4(-0.6303, -2.323, -1.765, 0.2281) * x +
    \\        vec4(9.748, 2.229, 8.263, 15.94) * y +
    \\        vec4(-2.038, -3.748, 11.53, -55.83) * (x * y) +
    \\        vec4(29.34, 1.424, 28.96, 13.08) * x2 +
    \\        vec4(-8.245, -0.7684, -7.507, 41.26) * y2 +
    \\        vec4(-26.44, 1.436, -36.11, 54.9) * (x2 * y) +
    \\        vec4(19.99, 0.2913, 15.86, 300.2) * (x * y2) +
    \\        vec4(-5.448, 0.6286, 33.37, -285.1) * (x2 * y2);
    \\    return clamp(vec2(r.x / r.z, r.y / r.w), vec2(0.0), vec2(1.0));
    \\}
    \\
    \\// What the whole lobe of a dielectric gives back: what mirrors nothing face on,
    \\// its weight at nought, mirrors nothing at its edge either.
    \\float opbrDielectricWhole(float f0, vec2 ab) {
    \\    return f0 * ab.x + ab.y * clamp(f0 * 50.0, 0.0, 1.0);
    \\}
    \\
    \\// What one bounce of it loses, given back as more bounces come out in `f`.
    \\vec3 opbrKept(vec2 ab, vec3 f) {
    \\    float one = max(ab.x + ab.y, 0.05);
    \\    return vec3(1.0) + f * ((1.0 - one) / one);
    \\}
    \\
    \\// #full
    \\// The base's roughness, as much as a rough coat over it spreads it: the
    \\// specification's coat roughening.
    \\float opbrRoughened(float r) {
    \\    if (atCoat.w <= 0.0) {
    \\        return r;
    \\    }
    \\    float rr = r * r;
    \\    float cc = atCoatGloss.x * atCoatGloss.x;
    \\    float through = sqrt(sqrt(min(1.0, rr * rr + 2.0 * cc * cc)));
    \\    return mix(r, through, atCoat.w);
    \\}
    \\// #end
    \\
    \\// #full
    \\// The two widths of a lobe of roughness `r`: what stays `alpha` squared on
    \\// the mean (the specification's `alpha_t`, `alpha_b`).
    \\vec2 opbrAlphas(float r, float anisotropy) {
    \\    float a = max(r, 0.045);
    \\    a = a * a;
    \\    if (anisotropy <= 0.0) {
    \\        return vec2(a);
    \\    }
    \\    float long_way = a * sqrt(2.0 / (1.0 + (1.0 - anisotropy) * (1.0 - anisotropy)));
    \\    return vec2(long_way, (1.0 - anisotropy) * long_way);
    \\}
    \\// #end
    \\
    \\// GGX of those widths, drawn out along `way`.
    \\float opbrGgx(vec3 n, vec3 h, vec2 alphas, vec4 way) {
    \\    float n_h = max(dot(n, h), 0.0);
    \\// #full
    \\    if (alphas.x - alphas.y > 0.00001 && dot(way.xyz, way.xyz) > 0.001) {
    \\        vec3 along = normalize(way.xyz - n * dot(n, way.xyz));
    \\        vec3 across = cross(n, along) * way.w;
    \\        float t_h = dot(along, h) / alphas.x;
    \\        float b_h = dot(across, h) / alphas.y;
    \\        float q = t_h * t_h + b_h * b_h + n_h * n_h;
    \\        return 1.0 / (PI * alphas.x * alphas.y * q * q);
    \\    }
    \\// #end
    \\    float a2 = alphas.x * alphas.y;
    \\    float d = n_h * n_h * (a2 - 1.0) + 1.0;
    \\    return a2 / (PI * d * d);
    \\}
    \\
    \\// Smith's height-correlated masking over the four of the microfacet formula,
    \\// of a lobe of mean width `alpha`.
    \\float opbrVisible(float n_v, float g_l, float alpha) {
    \\    float a2 = alpha * alpha;
    \\    float at_l = sqrt(a2 + (1.0 - a2) * g_l * g_l);
    \\    float at_v = sqrt(a2 + (1.0 - a2) * n_v * n_v);
    \\    return 0.5 / max(at_l * n_v + at_v * g_l, 0.0001);
    \\}
    \\
    \\// The metal's Fresnel: F82-tint (Kutz 2021), tinted at its edge by
    \\// `specular_color`, times `specular_weight`.
    \\vec3 opbrMetalAlone(vec3 color, float mu) {
    \\    vec3 tint = atSpecular.rgb;
    \\    vec3 schlick = color + (vec3(1.0) - color) * opbrPow5(1.0 - mu);
    \\// #full
    \\    // An edge that is white is what Schlick's gives: nothing to take from it.
    \\    if (tint.r + tint.g + tint.b >= 3.0) {
    \\        return schlick;
    \\    }
    \\    float mu_bar = 1.0 / 7.0;
    \\    vec3 at_bar = color + (vec3(1.0) - color) * opbrPow5(1.0 - mu_bar);
    \\    float over = 1.0 - mu;
    \\    float bar_over = 1.0 - mu_bar;
    \\    vec3 f82 = schlick - (at_bar - tint * at_bar) * (mu * over * over * over * over * over * over / (mu_bar * bar_over * bar_over * bar_over * bar_over * bar_over * bar_over));
    \\    return max(f82, vec3(0.0));
    \\// #end
    \\// #lean
    \\    return schlick;
    \\// #end
    \\}
    \\
    \\vec3 opbrMetal(vec3 color, float mu) {
    \\    return opbrMetalAlone(color, mu) * atSpecular.w;
    \\}
    \\
    \\// What the whole lobe of the metal gives back seen `n_v` from straight on: its
    \\// colour's and its edge's shares, the edge bent as F82 bends it there.
    \\vec3 opbrMetalWhole(vec3 color, float n_v, vec2 ab, vec3 at_view) {
    \\    vec3 schlick = color + (vec3(1.0) - color) * opbrPow5(1.0 - n_v);
    \\    return (color * ab.x + vec3(ab.y)) * (at_view / max(schlick, vec3(0.0001)));
    \\}
    \\
    \\// #full
    \\// Belcour and Barla's fit of what a film's path difference gives, in XYZ.
    \\vec3 opbrFilmSensitivity(float opd, vec3 shift) {
    \\    float phase = 2.0 * PI * opd * 0.000000001;
    \\    vec3 val = vec3(0.00000000000054856, 0.00000000000044201, 0.00000000000052481);
    \\    vec3 pos = vec3(1681000.0, 1795300.0, 2208400.0);
    \\    vec3 spread = vec3(4327800000.0, 9304600000.0, 6612100000.0);
    \\    vec3 xyz = val * sqrt(spread * (2.0 * PI)) * cos(pos * phase + shift) * exp(-spread * (phase * phase));
    \\    xyz.x = xyz.x + 0.000000000000097470 * sqrt(2.0 * PI * 4528200000.0) * cos(2239900.0 * phase + shift.x) * exp(-4528200000.0 * phase * phase);
    \\    return xyz / 0.00000010685;
    \\}
    \\// #end
    \\
    \\// #full
    \\// The sum of the beams of one polarization: `r12` what the film's face reflects,
    \\// `r23` what is under it, `phi` the turn they take between them, in XYZ.
    \\vec3 opbrFilmBeams(float r12, vec3 r23, vec3 phi, float opd) {
    \\    float t = 1.0 - r12;
    \\    vec3 between = sqrt(max(r23 * r12, vec3(0.0)));
    \\    vec3 kept = r23 * (t * t) / (vec3(1.0) - r23 * r12);
    \\    vec3 beam = (kept - vec3(t)) * between;
    \\    vec3 sum = vec3(r12) + kept + beam * opbrFilmSensitivity(opd, phi) * 2.0;
    \\    beam = beam * between;
    \\    return sum + beam * opbrFilmSensitivity(2.0 * opd, phi * 2.0) * 2.0;
    \\}
    \\// #end
    \\
    \\// #full
    \\// Fresnel's factor as it is, for each polarization.
    \\vec2 opbrFresnelPolarized(float c, float eta) {
    \\    float cc = clamp(c, 0.0, 1.0) * clamp(c, 0.0, 1.0);
    \\    float ss = 1.0 - cc;
    \\    float t0 = max(eta * eta - ss, 0.0);
    \\    float t1 = t0 + cc;
    \\    float t2 = 2.0 * sqrt(t0) * clamp(c, 0.0, 1.0);
    \\    float rs = (t1 - t2) / (t1 + t2);
    \\    float t3 = cc * t0 + ss * ss;
    \\    float t4 = t2 * ss;
    \\    return vec2(rs * (t3 - t4) / (t3 + t4), rs);
    \\}
    \\// #end
    \\
    \\// #full
    \\vec3 opbrFromXyz(vec3 xyz) {
    \\    return clamp(vec3(2.3706743 * xyz.x - 0.9000405 * xyz.y - 0.4706338 * xyz.z, -0.5138850 * xyz.x + 1.4253036 * xyz.y + 0.0885814 * xyz.z, 0.0052982 * xyz.x - 0.0146949 * xyz.y + 1.0093968 * xyz.z), vec3(0.0), vec3(1.0));
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the dielectric mirrors at `mu` under its film: the Airy sum as MaterialX
    \\// has it, by polarization.
    \\vec3 opbrFilmDielectric(float mu) {
    \\    float film = atFuzzFilm.w;
    \\    float eta = atCoatDark.w;
    \\    float cos_t2 = 1.0 - (1.0 - mu * mu) / (film * film);
    \\    if (cos_t2 <= 0.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float cos_t = sqrt(cos_t2);
    \\    vec2 r12 = opbrFresnelPolarized(mu, film);
    \\    vec2 r23 = opbrFresnelPolarized(cos_t, eta / film);
    \\    float first = mu < 1.0 / sqrt(1.0 + film * film) ? 0.0 : PI;
    \\    float under = eta * eta - film * film * (1.0 - cos_t2);
    \\    float phi_p = eta * eta * eta * eta * cos_t2 - film * film * max(under, 0.0) > 0.0 ? 0.0 : PI;
    \\    float phi_s = max(under, 0.0) - film * film * cos_t2 > 0.0 ? 0.0 : PI;
    \\    float opd = 2.0 * film * cos_t * atFuzzFilm.z;
    \\    return opbrFromXyz((opbrFilmBeams(r12.x, vec3(r23.x), vec3(phi_p + first), opd) + opbrFilmBeams(r12.y, vec3(r23.y), vec3(phi_s + PI), opd)) * 0.5);
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the metal mirrors at `mu` under its film, its colour's IOR being real as
    \\// MaterialX takes it, and half of its Fresnel for each polarization as it has it.
    \\vec3 opbrFilmMetal(float mu, vec3 color) {
    \\    float film = atFuzzFilm.w;
    \\    float cos_t2 = 1.0 - (1.0 - mu * mu) / (film * film);
    \\    if (cos_t2 <= 0.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float cos_t = sqrt(cos_t2);
    \\    vec2 r12 = opbrFresnelPolarized(mu, film);
    \\    vec3 r23 = opbrMetalAlone(color, cos_t) * 0.5;
    \\    vec3 root = sqrt(clamp(color, vec3(0.01), vec3(0.99)));
    \\    vec3 ior = (vec3(1.0) + root) / (vec3(1.0) - root);
    \\    vec3 phi = vec3(ior.x < film ? PI : 0.0, ior.y < film ? PI : 0.0, ior.z < film ? PI : 0.0);
    \\    float first = mu < 1.0 / sqrt(1.0 + film * film) ? 0.0 : PI;
    \\    float opd = 2.0 * film * cos_t * atFuzzFilm.z;
    \\    return opbrFromXyz((opbrFilmBeams(r12.x, r23, phi + vec3(first), opd) + opbrFilmBeams(r12.y, r23, phi + vec3(PI), opd)) * 0.5);
    \\}
    \\// #end
    \\
    \\// #full
    \\// What a whole lobe with a film gives back: between what the film mirrors from
    \\// here, for a smooth one, and a rough one's average, as MaterialX has it.
    \\vec3 opbrFilmDielectricWhole(float n_v, vec2 ab, float alpha) {
    \\    return mix(opbrFilmDielectric(n_v), opbrFilmDielectric(1.0) * ab.x + vec3(ab.y), sqrt(alpha));
    \\}
    \\// #end
    \\
    \\// #full
    \\vec3 opbrFilmMetalWhole(float n_v, vec3 color, vec2 ab, float alpha) {
    \\    return mix(opbrFilmMetal(n_v, color), opbrFilmMetal(1.0, color) * ab.x + vec3(ab.y), sqrt(alpha));
    \\}
    \\// #end
    \\
    \\// #full
    \\float opbrFujiiAlbedo(float mu, float r) {
    \\    float a = 1.0 / (1.0 + 0.28779 * r);
    \\    float si = sqrt(max(1.0 - mu * mu, 0.0));
    \\    float g = si * (acos(clamp(mu, -1.0, 1.0)) - si * mu) + 2.0 * (si / max(mu, 0.0001) * (1.0 - si * si * si) - si) / 3.0;
    \\    return a + r * a * g / PI;
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the diffuse gives back of `color`: EON's, over pi.
    \\vec3 opbrDiffuse(vec3 color, float n_v, float n_l, float l_v, float r) {
    \\    if (r <= 0.0) {
    \\        return color;
    \\    }
    \\    float s = l_v - n_l * n_v;
    \\    float over = s > 0.0 ? s / max(max(n_l, n_v), 0.0001) : s;
    \\    float a = 1.0 / (1.0 + 0.28779 * r);
    \\    vec3 single = color * (a * (1.0 + r * over));
    \\    float mean = a * (1.0 + 0.07250 * r);
    \\    vec3 many = color * color * mean / (vec3(1.0) - color * max(1.0 - mean, 0.0));
    \\    return single + many * (max(1.0 - opbrFujiiAlbedo(n_v, r), 0.0001) * max(1.0 - opbrFujiiAlbedo(n_l, r), 0.0001) / max(1.0 - mean, 0.0001));
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the diffuse gives back of all light round it, seen `n_v` from straight on.
    \\vec3 opbrDiffuseWhole(vec3 color, float n_v, float r) {
    \\    if (r <= 0.0) {
    \\        return color;
    \\    }
    \\    float a = 1.0 / (1.0 + 0.28779 * r);
    \\    float mean = a * (1.0 + 0.07250 * r);
    \\    vec3 many = color * color * mean / (vec3(1.0) - color * max(1.0 - mean, 0.0));
    \\    return mix(many, color, clamp(opbrFujiiAlbedo(n_v, r), 0.0, 1.0));
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the dielectric base scatters: its colour, as much subsurface as it
    \\// has, a subsurface read as diffuse off the surface.
    \\vec3 opbrScatterColor(vec3 albedo) {
    \\    return mix(albedo, atSub.rgb, atSub.w);
    \\}
    \\// #end
    \\
    \\// #full
    \\// Light scattered under the surface comes out further round it than it fell:
    \\// Burley's profile summed round the surface's curve at `facing` of it, each
    \\// colour by its reach, as MaterialX draws it. On a thin sheet, light from behind
    \\// it is let through as well. `facing` runs from minus one to one.
    \\vec3 opbrSubsurface(float facing, float curve) {
    \\    float theta = acos(clamp(facing, -1.0, 1.0));
    \\    float radius = 1.0 / max(curve, 0.01);
    \\    float forward = max(1.0 - atSubRadius.w, 0.05);
    \\    vec3 shape = forward / max(atSubRadius.rgb, vec3(0.1));
    \\    vec3 sum_lit = vec3(0.0);
    \\    vec3 sum_all = vec3(0.0);
    \\    for (int i = 0; i < 16; i = i + 1) {
    \\        float x = -PI + (float(i) + 0.5) * (PI / 8.0);
    \\        float dist = radius * abs(2.0 * sin(x * 0.5));
    \\        vec3 held = (exp(-shape * dist) + exp(-shape * dist / 3.0)) / max(dist, 0.0001);
    \\        sum_lit = sum_lit + held * max(cos(theta + x), 0.0);
    \\        sum_all = sum_all + held;
    \\    }
    \\    vec3 lit = sum_lit / max(sum_all, vec3(0.0001));
    \\    if (atBase.w > 0.5) {
    \\        lit = lit * 0.5 + vec3(0.5 * max(-facing, 0.0));
    \\    }
    \\    return lit;
    \\}
    \\// #end
    \\
    \\// #full
    \\// How much of the fuzz's hairs throw back, seen at `mu`: Zeltner's fit.
    \\float opbrFuzzAlbedo(float x, float y) {
    \\    float s = y * (0.0206607 + 1.58491 * y) / (0.0379424 + y * (1.32227 + y));
    \\    float m = y * (-0.193854 + y * (-1.14885 + y * (1.7932 - 0.95943 * y * y))) / (0.046391 + y);
    \\    float o = y * (0.000654023 + (-0.0207818 + 0.119681 * y) * y) / (1.26264 + y * (-1.92021 + y));
    \\    float t = (x - m) / s;
    \\    return exp(-0.5 * t * t) / (s * 2.50662827) + o;
    \\}
    \\// #end
    \\
    \\// #full
    \\float opbrFuzzA(float x, float y) {
    \\    return (2.58126 * x + 0.813703 * y) * y / (1.0 + 0.310327 * x * x + 2.60994 * x * y);
    \\}
    \\// #end
    \\
    \\// #full
    \\float opbrFuzzB(float x, float y) {
    \\    return sqrt(1.0 - x) * (y - 1.0) * y * y * y / (0.0000254053 + 1.71228 * x - 1.71506 * x * y + 1.34174 * y * y);
    \\}
    \\// #end
    \\
    \\// #full
    \\// The fuzz's lobe, its albedo left out: the LTC's, seen at `v`, from `l`.
    \\float opbrFuzzLobe(vec3 n, vec3 v, vec3 l, float n_v, float y) {
    \\    vec3 flat_v = v - n * dot(n, v);
    \\    float flat_length = length(flat_v);
    \\    vec3 x = flat_length > 0.0001 ? flat_v / flat_length : normalize(cross(n, abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\    vec3 b = cross(n, x);
    \\    float a_inv = opbrFuzzA(n_v, y);
    \\    float b_inv = opbrFuzzB(n_v, y);
    \\    float l_x = dot(l, x);
    \\    float l_z = dot(l, n);
    \\    vec3 wo = vec3(a_inv * l_x + b_inv * l_z, a_inv * dot(l, b), l_z);
    \\    float len2 = dot(wo, wo);
    \\    float over = a_inv / max(len2, 0.000001);
    \\    return max(wo.z, 0.0) / PI * over * over;
    \\}
    \\// #end
    \\
    \\// #full
    \\// What the coat does to what is under it, seen at `n_v`, lit at `n_l`: as its
    \\// coverage says, what it lets through at those slants, what it mirrors away,
    \\// and what bounces inside it (the specification's `coat_darkening`).
    \\vec3 opbrUnderCoat(vec3 albedo, float metallic, float n_v, float n_l) {
    \\    float weight = atCoat.w;
    \\    if (weight <= 0.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float ior = atCoatGloss.w;
    \\    float in_v = sqrt(max(1.0 - (1.0 - n_v * n_v) / (ior * ior), 0.01));
    \\    float in_l = sqrt(max(1.0 - (1.0 - n_l * n_l) / (ior * ior), 0.01));
    \\    vec3 through = pow(max(atCoat.rgb, vec3(0.0001)), vec3(0.5 * (1.0 / in_v + 1.0 / in_l)));
    \\    float rough = atCoatGloss.x;
    \\    vec2 alphas = opbrAlphas(rough, atCoatGloss.y);
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\    float at_view = opbrFresnel(n_v, ior);
    \\    float mirrored = (atCoatGloss.z * ab.x + ab.y) * opbrKept(ab, vec3(at_view)).x;
    \\    float k = mix(at_view, atCoatDark.y, atCoatDark.z);
    \\    vec3 e = mix(opbrScatterColor(albedo), albedo * atSpecular.w, metallic);
    \\    vec3 dark = vec3(1.0 - k) / max(vec3(1.0) - e * k, vec3(0.0001));
    \\    dark = mix(vec3(1.0), dark, weight * atCoatDark.x);
    \\    return mix(vec3(1.0), through, weight) * (1.0 - weight * clamp(mirrored, 0.0, 1.0)) * dark;
    \\}
    \\// #end
    \\
    \\// What every light has alike, seen along `n`, once a pixel.
    \\void viewOf(vec3 n, vec3 v, float roughness, float metallic) {
    \\    float n_v = clamp(dot(n, v), 0.0001, 1.0);
    \\// #full
    \\    float rough = opbrRoughened(roughness);
    \\    vec2 alphas = opbrAlphas(rough, atBase.y);
    \\    float mean = atBase.y > 0.0 ? sqrt(alphas.x * alphas.y) : alphas.x;
    \\// #end
    \\// #lean
    \\    float rough = roughness;
    \\    float mean = max(rough, 0.045) * max(rough, 0.045);
    \\    vec2 alphas = vec2(mean);
    \\// #end
    \\    vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\    float one = max(ab.x + ab.y, 0.05);
    \\    atKeptBy = (1.0 - one) / one;
    \\    atLobeWhole = vec4(alphas, ab);
    \\    atLobe = vec4(n_v, rough, mean, 0.0);
    \\    atWhole = vec3(0.0);
    \\    atNotMirrored = 0.0;
    \\    if (metallic < 1.0) {
    \\        atLobe.w = opbrFresnel(n_v, atCoatDark.w);
    \\        atWhole = vec3(opbrDielectricWhole(atBase.z, ab));
    \\// #full
    \\        if (atFuzzFilm.y > 0.0) {
    \\            atWhole = mix(atWhole, opbrFilmDielectricWhole(n_v, ab, mean), atFuzzFilm.y);
    \\        }
    \\// #end
    \\        atNotMirrored = max(1.0 - dot(atWhole, vec3(1.0 / 3.0)) * (1.0 + atLobe.w * atKeptBy), 0.0);
    \\    }
    \\}
    \\
    \\// `shine` with what its light is: `l` the way it comes for what scatters and
    \\// `shines` for what mirrors, a wide lamp's nearest point to the mirrored ray;
    \\// `gloss` a lamp's `specular`; and `wide` more spread, as a wide lamp's has.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent, float curve) {
    \\    float facing = dot(n, l);
    \\    float n_l = max(facing, 0.0);
    \\    float signed_gloss = dot(n, shines);
    \\// #full
    \\    vec3 coat_n = atCoatNormal;
    \\    float coat_signed = dot(coat_n, shines);
    \\    if (n_l <= 0.0 && signed_gloss <= 0.0 && atSub.w <= 0.0 && (atCoat.w <= 0.0 || coat_signed <= 0.0)) {
    \\        return vec3(0.0);
    \\    }
    \\// #end
    \\// #lean
    \\    if (n_l <= 0.0 && signed_gloss <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\// #end
    \\    float g_l = max(signed_gloss, 0.0001);
    \\    vec3 h = normalize(v + shines);
    \\    float n_v = atLobe.x;
    \\    float h_v = clamp(dot(h, v), 0.0, 1.0);
    \\    vec2 alphas = atLobeWhole.xy;
    \\    float mean = atLobe.z;
    \\    float kept_by = atKeptBy;
    \\    float not_mirrored = atNotMirrored;
    \\    // A wide lamp spreads its gloss: what every light has alike is not its.
    \\    if (wide > 0.0) {
    \\        alphas = min(alphas + vec2(wide), vec2(1.0));
    \\        mean = sqrt(alphas.x * alphas.y);
    \\        vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\        float one = max(ab.x + ab.y, 0.05);
    \\        kept_by = (1.0 - one) / one;
    \\    }
    \\    float shape = signed_gloss > 0.0 ? opbrGgx(n, h, alphas, atAlong) * opbrVisible(n_v, g_l, mean) * (PI * gloss * g_l) : 0.0;
    \\// #full
    \\    float film = atFuzzFilm.y;
    \\// #end
    \\    vec3 under = vec3(0.0);
    \\    if (metallic < 1.0) {
    \\        vec3 dielectric = vec3(opbrFresnel(h_v, atCoatDark.w));
    \\// #full
    \\        if (film > 0.0) {
    \\            dielectric = mix(dielectric, opbrFilmDielectric(h_v), film);
    \\        }
    \\// #end
    \\        vec3 scattered = opbrDiffuse(albedo, n_v, n_l, dot(l, v), atBase.x) * n_l;
    \\// #full
    \\        if (atSub.w > 0.0) {
    \\            scattered = mix(scattered, atSub.rgb * opbrSubsurface(facing, curve), atSub.w);
    \\        }
    \\        scattered = scattered * (1.0 - atTransmit.w);
    \\// #end
    \\        under = (atSpecular.rgb * dielectric * (vec3(1.0) + dielectric * kept_by) * shape + scattered * not_mirrored) * (1.0 - metallic);
    \\    }
    \\    if (metallic > 0.0) {
    \\        vec3 metal = opbrMetal(albedo, h_v);
    \\// #full
    \\        if (film > 0.0) {
    \\            metal = mix(metal, opbrFilmMetal(h_v, albedo) * atSpecular.w, film);
    \\        }
    \\// #end
    \\        under = under + metal * (vec3(1.0) + metal * kept_by) * (shape * metallic);
    \\    }
    \\    vec3 out_light = under;
    \\// #full
    \\    float coat_weight = atCoat.w;
    \\    if (coat_weight > 0.0) {
    \\        float coat_v = max(dot(coat_n, v), 0.0001);
    \\        out_light = under * opbrUnderCoat(albedo, metallic, coat_v, max(dot(coat_n, l), 0.0));
    \\        if (coat_signed > 0.0) {
    \\            float coat_g_l = max(coat_signed, 0.0001);
    \\            vec2 coat_alphas = min(opbrAlphas(atCoatGloss.x, atCoatGloss.y) + vec2(wide), vec2(1.0));
    \\            float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\            float coat_f = opbrFresnel(h_v, atCoatGloss.w);
    \\            vec3 coat_kept = opbrKept(opbrLobeAlbedo(coat_v, coat_mean), vec3(coat_f));
    \\            out_light = out_light + coat_kept * (coat_weight * coat_f * opbrGgx(coat_n, h, coat_alphas, atCoatAlong) * opbrVisible(coat_v, coat_g_l, coat_mean) * (PI * gloss * coat_g_l));
    \\        }
    \\    }
    \\    float fuzz_weight = atFuzz.w;
    \\    if (fuzz_weight > 0.0) {
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, atFuzzFilm.x), 0.0, 1.0);
    \\        out_light = out_light * (1.0 - fuzz_weight * fuzz_albedo) + atFuzz.rgb * (fuzz_weight * fuzz_albedo * opbrFuzzLobe(n, v, l, n_v, atFuzzFilm.x) * PI);
    \\    }
    \\// #end
    \\    return out_light;
    \\}
    \\
    \\vec3 shine(vec3 n, vec3 v, vec3 l, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve) {
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, 1.0, 0.0, tangent, curve);
    \\}
    \\
    \\
;

const rect_lamp_part =
    \\// #full
    \\// One row of a lobe's transform, drawn out along a grain: `g` the grain in the
    \\// lobe's space, `by` how much along it and against it. `side` is what the row
    \\// takes of the two ways, the other row's `other` its partner.
    \\vec3 opbrDrawnX(vec3 x, vec3 y, vec2 g, vec2 by) {
    \\    return x + (x * g.x + y * g.y) * (g.x * by.x) - (y * g.x - x * g.y) * (g.y * by.y);
    \\}
    \\// #end
    \\
    \\// #full
    \\vec3 opbrDrawnY(vec3 x, vec3 y, vec2 g, vec2 by) {
    \\    return y + (x * g.x + y * g.y) * (g.y * by.x) + (y * g.x - x * g.y) * (g.x * by.y);
    \\}
    \\// #end
    \\
    \\// A rectangle's light on a surface: each lobe sees it through its own table,
    \\// the diffuse as a Lambertian does, scaled by what its roughness leaves of it
    \\// seen from here, the fuzz through its own transform.
    \\vec3 rectLamp(int at, vec3 p, vec3 to, float d, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve) {
    \\    vec4 place = LIGHT_PLACES[at];
    \\    vec3 aim = LIGHT_AIMS[at].xyz;
    \\    vec4 sized = LIGHT_AIR[at];
    \\    vec3 up = LIGHT_UPS[at].xyz;
    \\    vec3 right = cross(aim, up);
    \\    vec3 across = right * sized.y;
    \\    vec3 along = up * sized.z;
    \\    vec3 c0 = to - across - along;
    \\    vec3 c1 = to + across - along;
    \\    vec3 c2 = to + across + along;
    \\    vec3 c3 = to - across + along;
    \\    float n_v = atLobe.x;
    \\    vec3 flat_v = v - n * dot(n, v);
    \\    float flat_length = length(flat_v);
    \\    vec3 x = flat_length > 0.0001 ? flat_v / flat_length : normalize(cross(n, abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\    vec3 y = cross(n, x);
    \\    float gloss = LIGHT_CONES[at].z;
    \\    float rough = atLobe.y;
    \\    vec2 alphas = atLobeWhole.xy;
    \\    float mean = atLobe.z;
    \\    vec2 ab = atLobeWhole.zw;
    \\    vec3 off = p - place.xyz;
    \\    vec2 nearest = clamp(vec2(dot(off, right) / sized.y, dot(off, up) / sized.z), vec2(-1.0), vec2(1.0));
    \\    float seen = 0.0;
    \\    if (metallic < 1.0) {
    \\        float far = dot(to, to) / (dot(across, across) + dot(along, along));
    \\        if (far > 16.0) {
    \\            seen = max(dot(n, rectFlow(to, across, along)), 0.0);
    \\        }
    \\        if (far < 36.0) {
    \\            seen = mix(rectSeen(c0, c1, c2, c3, x, y, n), seen, smoothstep(16.0, 36.0, far));
    \\        }
    \\    }
    \\    vec3 dielectric = atWhole * (1.0 + atLobe.w * atKeptBy);
    \\    vec3 metal = vec3(0.0);
    \\    if (metallic > 0.0) {
    \\        vec3 at_view = opbrMetal(albedo, n_v);
    \\        metal = opbrMetalWhole(albedo, n_v, ab, at_view);
    \\// #full
    \\        if (atFuzzFilm.y > 0.0) {
    \\            metal = mix(metal, opbrFilmMetalWhole(n_v, albedo, ab, mean) * atSpecular.w, atFuzzFilm.y);
    \\        }
    \\// #end
    \\        metal = metal * (vec3(1.0) + at_view * atKeptBy);
    \\    }
    \\    float not_mirrored = atNotMirrored;
    \\    vec3 diffuse_light = opbrDiffuseWhole(albedo, n_v, atBase.x) * seen;
    \\// #full
    \\    if (atSub.w > 0.0) {
    \\        vec3 way_to = rectFlow(to, across, along);
    \\        float strength = length(way_to);
    \\        diffuse_light = mix(diffuse_light, atSub.rgb * opbrSubsurface(dot(n, way_to) / max(strength, 0.000001), curve) * strength, atSub.w);
    \\    }
    \\    diffuse_light = diffuse_light * (1.0 - atTransmit.w);
    \\// #end
    \\    vec3 scattered = diffuse_light * rectPicture(at, nearest, 3.0) * not_mirrored;
    \\    vec3 mirrored_ray = reflect(-v, n);
    \\    float toward = dot(mirrored_ray, aim);
    \\    float along_ray = toward < -0.0001 ? dot(to, aim) / toward : 0.0;
    \\    vec3 hit = mirrored_ray * max(along_ray, 0.0) - to;
    \\    vec2 on_it = clamp(vec2(dot(hit, right) / sized.y, dot(hit, up) / sized.z), vec2(-1.0), vec2(1.0));
    \\    vec3 picture = rectPicture(at, on_it, 4.0 * sqrt(max(roughness, 0.0)));
    \\    vec4 m = rectLobe(rough, n_v);
    \\    vec3 lobe_x = x * m.x + n * m.y;
    \\    vec3 lobe_y = y * m.z;
    \\    vec3 lobe_z = x * m.w + n;
    \\// #full
    \\    bool grained = dot(atAlong.xyz, atAlong.xyz) > 0.001;
    \\    vec3 grain = grained ? normalize(atAlong.xyz - n * dot(n, atAlong.xyz)) : vec3(0.0);
    \\    if (atBase.y > 0.0 && grained) {
    \\        vec2 g = normalize(vec2(dot(lobe_x, grain), dot(lobe_y, grain)));
    \\        float a_mean = max(rough, 0.045) * max(rough, 0.045);
    \\        vec2 by = vec2(a_mean, a_mean) / max(alphas, vec2(0.0001)) - vec2(1.0);
    \\        vec3 drawn_x = opbrDrawnX(lobe_x, lobe_y, g, by);
    \\        lobe_y = opbrDrawnY(lobe_x, lobe_y, g, by);
    \\        lobe_x = drawn_x;
    \\    }
    \\// #end
    \\    float mirror_seen = rectSeen(c0, c1, c2, c3, lobe_x, lobe_y, lobe_z);
    \\    vec3 shone = picture * (gloss * mirror_seen);
    \\    vec3 under = mix(atSpecular.rgb * dielectric * shone + scattered, metal * shone, metallic);
    \\    vec3 out_light = under;
    \\// #full
    \\    float coat_weight = atCoat.w;
    \\    if (coat_weight > 0.0) {
    \\        vec3 coat_n = atCoatNormal;
    \\        float coat_v = clamp(dot(coat_n, v), 0.0001, 1.0);
    \\        vec3 flow = rectFlow(to, across, along);
    \\        float coat_l = clamp(dot(coat_n, flow) / max(length(flow), 0.000001), 0.0, 1.0);
    \\        out_light = under * opbrUnderCoat(albedo, metallic, coat_v, coat_l);
    \\        float coat_rough = atCoatGloss.x;
    \\        vec2 coat_alphas = opbrAlphas(coat_rough, atCoatGloss.y);
    \\        float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\        vec2 coat_ab = opbrLobeAlbedo(coat_v, coat_mean);
    \\        float coat_whole = (atCoatGloss.z * coat_ab.x + coat_ab.y) * opbrKept(coat_ab, vec3(opbrFresnel(coat_v, atCoatGloss.w))).x;
    \\        vec3 coat_flat = v - coat_n * dot(coat_n, v);
    \\        float coat_flat_length = length(coat_flat);
    \\        vec3 coat_side = coat_flat_length > 0.0001 ? coat_flat / coat_flat_length : normalize(cross(coat_n, abs(coat_n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\        vec3 coat_other = cross(coat_n, coat_side);
    \\        vec4 coat = rectLobe(coat_rough, coat_v);
    \\        vec3 coat_x = coat_side * coat.x + coat_n * coat.y;
    \\        vec3 coat_y = coat_other * coat.z;
    \\        if (atCoatGloss.y > 0.0 && dot(atCoatAlong.xyz, atCoatAlong.xyz) > 0.001) {
    \\            vec3 coat_grain = normalize(atCoatAlong.xyz - coat_n * dot(coat_n, atCoatAlong.xyz));
    \\            vec2 g = normalize(vec2(dot(coat_x, coat_grain), dot(coat_y, coat_grain)));
    \\            float a_mean = max(coat_rough, 0.045) * max(coat_rough, 0.045);
    \\            vec2 by = vec2(a_mean, a_mean) / max(coat_alphas, vec2(0.0001)) - vec2(1.0);
    \\            vec3 drawn_x = opbrDrawnX(coat_x, coat_y, g, by);
    \\            coat_y = opbrDrawnY(coat_x, coat_y, g, by);
    \\            coat_x = drawn_x;
    \\        }
    \\        out_light = out_light + picture * (coat_weight * coat_whole * gloss * rectSeen(c0, c1, c2, c3, coat_x, coat_y, coat_side * coat.w + coat_n));
    \\    }
    \\    float fuzz_weight = atFuzz.w;
    \\    if (fuzz_weight > 0.0) {
    \\        float fuzz_rough = atFuzzFilm.x;
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, fuzz_rough), 0.0, 1.0);
    \\        float a_inv = opbrFuzzA(n_v, fuzz_rough);
    \\        float b_inv = opbrFuzzB(n_v, fuzz_rough);
    \\        float fuzz_seen = rectSeen(c0, c1, c2, c3, x * a_inv + n * b_inv, y * a_inv, n);
    \\        out_light = out_light * (1.0 - fuzz_weight * fuzz_albedo) + atFuzz.rgb * rectPicture(at, nearest, 3.0) * (fuzz_weight * fuzz_albedo * fuzz_seen);
    \\    }
    \\// #end
    \\    return LIGHT_COLORS[at].rgb * out_light * rectFade(d, place.w);
    \\}
    \\
;

const around_part =
    \\// #full
    \\float opbrAroundFuzz(float n_v) {
    \\    float weight = atFuzz.w;
    \\    return weight > 0.0 ? weight * clamp(opbrFuzzAlbedo(n_v, atFuzzFilm.x), 0.0, 1.0) : 0.0;
    \\}
    \\// #end
    \\
    \\// #full
    \\// What is behind it, at `p`, read along a ray bent by `ior` going `depth` on.
    \\vec3 opbrSeenBehind(vec3 p, vec3 n, vec3 v, float ior, float depth, float level) {
    \\    float ratio = 1.0 / max(ior, 0.01);
    \\    float c = dot(n, v);
    \\    float k = 1.0 - ratio * ratio * (1.0 - c * c);
    \\    vec3 ray = k > 0.0 ? -v * ratio + n * (ratio * c - sqrt(k)) : -v;
    \\    vec4 onto = VIEW_PROJECTION * vec4(p + ray * depth, 1.0);
    \\    vec2 ndc = onto.xy / max(onto.w, 0.0001);
    \\    vec2 uv = clamp(vec2(ndc.x * 0.5 + 0.5, ndc.y * 0.5 * SCREEN.z + 0.5), vec2(0.002), vec2(0.998));
    \\    return sample_level(OCCLUSION_TEXTURE, uv, level).rgb;
    \\}
    \\// #end
    \\
    \\// #full
    \\// The light that comes through it: bent as its IOR says unless it is a thin
    \\// sheet, split by its Abbe number, blurred as much as it is rough, coloured by
    \\// the way through it, and what scatters in the medium added.
    \\vec3 opbrTransmitted(vec3 p, vec3 n, vec3 v, float roughness, vec3 around) {
    \\    float thin = atBase.w;
    \\    float depth = thin > 0.5 ? 0.0 : (OPBR_TRANSMIT_MEDIUM.x > 0.0 ? OPBR_TRANSMIT_MEDIUM.x : 0.25);
    \\    float ior = atCoatDark.w;
    \\    float level = 7.0 * sqrt(max(roughness, 0.0));
    \\    vec3 seen = vec3(0.0);
    \\    if (OPBR_TRANSMIT_MEDIUM.y > 0.0 && thin < 0.5) {
    \\        float spread = OPBR_TRANSMIT_MEDIUM.y * (ior - 1.0) / max(OPBR_TRANSMIT_MEDIUM.z, 1.0);
    \\        seen.r = opbrSeenBehind(p, n, v, ior - spread * 0.5, depth, level).r;
    \\        seen.g = opbrSeenBehind(p, n, v, ior, depth, level).g;
    \\        seen.b = opbrSeenBehind(p, n, v, ior + spread * 0.5, depth, level).b;
    \\    } else {
    \\        seen = opbrSeenBehind(p, n, v, thin > 0.5 ? 1.0 : ior, depth, level);
    \\    }
    \\    vec3 tint = atTransmit.rgb;
    \\    if (OPBR_TRANSMIT_MEDIUM.x > 0.0 && thin < 0.5) {
    \\        // Beer's law, along the slant of the ray through the depth it says.
    \\        float c = max(dot(n, v), 0.05);
    \\        tint = pow(max(tint, vec3(0.0001)), vec3(1.0 / sqrt(max(1.0 - (1.0 - c * c) / (ior * ior), 0.01))));
    \\    }
    \\    float forward = 1.0 + OPBR_TRANSMIT_MEDIUM.w * dot(n, v) * 0.5;
    \\    return seen * tint + OPBR_TRANSMIT_SCATTER.rgb * around * forward;
    \\}
    \\// #end
    \\
    \\// What a surface mirrors: the reflection probes' light round it where they
    \\// hold it, and the light from everywhere, `around`, where they do not. What it
    \\// lets through comes with it, being no colour of its own.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around, float curve, float m, vec3 albedo) {
    \\    float nv = atLobe.x;
    \\    float rough = atLobe.y;
    \\    float mean = atLobe.z;
    \\    vec2 ab = atLobeWhole.zw;
    \\    vec3 whole_dielectric = atWhole * (1.0 + atLobe.w * atKeptBy);
    \\    vec3 mirror = atSpecular.rgb * whole_dielectric * (1.0 - m);
    \\    if (m > 0.0) {
    \\        vec3 at_view = opbrMetal(albedo, nv);
    \\        vec3 metal = opbrMetalWhole(albedo, nv, ab, at_view);
    \\// #full
    \\        if (atFuzzFilm.y > 0.0) {
    \\            metal = mix(metal, opbrFilmMetalWhole(nv, albedo, ab, mean) * atSpecular.w, atFuzzFilm.y);
    \\        }
    \\// #end
    \\        mirror = mirror + metal * (vec3(1.0) + at_view * atKeptBy) * m;
    \\    }
    \\    vec3 mirrored = mirror * around;
    \\    vec3 r = reflect(-v, n);
    \\    float horizon = clamp(1.0 + dot(r, ng), 0.0, 1.0);
    \\    if (REFLECTION_INFO.x > 0.5) {
    \\        vec4 seen = probesReflect(p, r, rough, around);
    \\        if (seen.a > 0.0) {
    \\            mirrored = seen.rgb * mirror * (horizon * horizon) + mirrored * (1.0 - seen.a);
    \\        }
    \\    }
    \\// #full
    \\    if (OPBR_TRANSMIT_SCATTER.w > 0.5) {
    \\        mirrored = mirrored + opbrTransmitted(p, n, v, rough, around) * (atTransmit.w * (1.0 - m) * atNotMirrored);
    \\    }
    \\    float coat_weight = atCoat.w;
    \\    if (coat_weight > 0.0) {
    \\        vec3 coat_n = atCoatNormal;
    \\        float coat_v = max(dot(coat_n, v), 0.0001);
    \\        mirrored = mirrored * opbrUnderCoat(albedo, m, coat_v, coat_v);
    \\        float coat_rough = atCoatGloss.x;
    \\        vec2 coat_alphas = opbrAlphas(coat_rough, atCoatGloss.y);
    \\        float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\        vec2 coat_ab = opbrLobeAlbedo(coat_v, coat_mean);
    \\        vec3 coated = around;
    \\        vec3 coat_r = reflect(-v, coat_n);
    \\        float coat_horizon = clamp(1.0 + dot(coat_r, ng), 0.0, 1.0);
    \\        if (REFLECTION_INFO.x > 0.5) {
    \\            vec4 seen = probesReflect(p, coat_r, coat_rough, around);
    \\            coated = seen.rgb + around * (1.0 - seen.a);
    \\        }
    \\        float coat_whole = (atCoatGloss.z * coat_ab.x + coat_ab.y) * opbrKept(coat_ab, vec3(opbrFresnel(coat_v, atCoatGloss.w))).x;
    \\        mirrored = mirrored + coated * (coat_weight * coat_whole * coat_horizon * coat_horizon);
    \\    }
    \\    mirrored = mirrored * (1.0 - opbrAroundFuzz(nv));
    \\// #end
    \\    return mirrored;
    \\}
    \\
    \\// What of the light from everywhere it scatters: what it does not mirror nor
    \\// let through, under its coat and fuzz, and what the fuzz throws back.
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo, float curve) {
    \\    float nv = atLobe.x;
    \\// #full
    \\    vec3 base = mix(opbrDiffuseWhole(albedo, nv, atBase.x), atSub.rgb, atSub.w) * ((1.0 - m) * (1.0 - atTransmit.w) * atNotMirrored);
    \\    vec3 under = base;
    \\    if (atCoat.w > 0.0) {
    \\        float coat_v = max(dot(atCoatNormal, v), 0.0001);
    \\        under = base * opbrUnderCoat(albedo, m, coat_v, coat_v);
    \\    }
    \\    float fuzz = opbrAroundFuzz(nv);
    \\    return under * (1.0 - fuzz) + atFuzz.rgb * fuzz;
    \\// #end
    \\// #lean
    \\    return albedo * ((1.0 - m) * atNotMirrored);
    \\// #end
    \\}
    \\
;
