// SPDX-License-Identifier: BSD-3-Clause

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

/// What a material has of its own in this shading, by the specification's names.
pub const Numbers = extern struct {
    base_weight: f32 = 1,
    base_diffuse_roughness: f32 = 0,
    specular_weight: f32 = 1,
    specular_color: Color = .white,
    specular_roughness_anisotropy: f32 = 0,
    transmission_weight: f32 = 0,
    transmission_color: Color = .white,
    transmission_depth: f32 = 0,
    transmission_scatter: Color = .black,
    transmission_scatter_anisotropy: f32 = 0,
    transmission_dispersion_scale: f32 = 0,
    transmission_dispersion_abbe_number: f32 = 20,
    subsurface_weight: f32 = 0,
    subsurface_color: Color = .{ .r = 0.8, .g = 0.8, .b = 0.8, .a = 1 },
    subsurface_radius: f32 = 1,
    subsurface_radius_scale: Color = .{ .r = 1, .g = 0.5, .b = 0.25, .a = 1 },
    subsurface_scatter_anisotropy: f32 = 0,
    coat_weight: f32 = 0,
    coat_color: Color = .white,
    coat_roughness: f32 = 0,
    coat_roughness_anisotropy: f32 = 0,
    coat_ior: f32 = 1.6,
    coat_darkening: f32 = 1,
    fuzz_weight: f32 = 0,
    fuzz_color: Color = .white,
    fuzz_roughness: f32 = 0.5,
    thin_film_weight: f32 = 0,
    thin_film_thickness: f32 = 0.5,
    thin_film_ior: f32 = 1.4,
    /// How bright the light it gives off is, in nits. The specification starts it
    /// at nought; here the emission colour starts black, which is no light as well,
    /// and this at what one of the engine's units is, so a colour alone shines.
    emission_luminance: f32 = nits_per_unit,
    /// A picture that says how much of what is where across the surface: the
    /// coat's weight in its red, the coat's roughness in its green, the fuzz's
    /// weight in its blue. It takes the occlusion picture's place. The alpha of
    /// the surface picture is the transmission's weight, as much as this.
    mask_texture: assets.TextureHandle = .none,
    geometry_thin_walled: bool = false,
    /// How far the way of the mesh's tangents is turned, as a tangent map would.
    geometry_tangent_rotation: f32 = 0,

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
        .mask_texture = .{ attr.Group{ .name = "Pictures" }, attr.Doc{ .text = "How much of what is where: the coat's weight in its red, the coat's roughness in its green, the fuzz's weight in its blue. It takes the occlusion picture's place, and the alpha of the metalness and roughness picture is the transmission's weight" } },
        .geometry_thin_walled = .{ attr.Group{ .name = "Geometry" }, attr.Doc{ .text = "Whether it is a sheet with no inside: both sides look alike, and what it lets through does not bend" } },
        .geometry_tangent_rotation = .{ attr.Angle{}, attr.Doc{ .text = "How far the way anisotropy goes is turned from the mesh's tangents" } },
    };
};

pub const model: shading.Model = .{
    .label = "OpenPBR",
    .parts = .{
        .material_fields = material_fields,
        .gloss = gloss_part,
        .rect_lamp = rect_lamp_part,
        .around = around_part,
    },
    .fill = fill,
    .scatters = scatters,
    .glow = glow,
    .adopt = adopt,
    .pictures = pictures,
    .transmits = transmits,
};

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
/// side of one as it was.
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
    const metal = clamp01(look.metallic);
    const rough = clamp01(look.roughness);
    out.surface[0] = metal;
    out.surface[1] = rough;
    const f0 = dielectricF0(look);
    out.facing[2] = f0;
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
    // The roughness estimate darkening reads (`dielectric_roughness_estimate`).
    const rough_estimate = std.math.lerp(std.math.lerp(1, rough, clamp01(f0)), rough, metal);
    out.more[0] = .{ tint[0], tint[1], tint[2], @max(open.specular_weight, 0) };
    out.more[1] = .{ clamp01(open.base_diffuse_roughness), clamp01(open.specular_roughness_anisotropy), open.geometry_tangent_rotation, if (open.geometry_thin_walled) 1 else 0 };
    out.more[2] = .{ coat[0], coat[1], coat[2], coat_weight };
    out.more[3] = .{ clamp01(open.coat_roughness), clamp01(open.coat_roughness_anisotropy), coat_r * coat_r, coat_ior };
    out.more[4] = .{ clamp01(open.coat_darkening), coatInternalReflection(coat_ior), rough_estimate, modulatedIorRatio(look) };
    out.more[5] = .{ fuzz[0], fuzz[1], fuzz[2], clamp01(open.fuzz_weight) };
    out.more[6] = .{ std.math.clamp(open.fuzz_roughness, 0.01, 1), clamp01(open.thin_film_weight), @max(open.thin_film_thickness, 0) * 1000, @max(open.thin_film_ior, 1) };
    out.more[7] = .{ through[0], through[1], through[2], clamp01(open.transmission_weight) };
    out.more[8] = .{ @max(open.transmission_depth, 0), clamp01(open.transmission_dispersion_scale), @max(open.transmission_dispersion_abbe_number, 1), std.math.clamp(open.transmission_scatter_anisotropy, -1, 1) };
    out.more[9] = .{ scatter[0], scatter[1], scatter[2], if (transmits(look)) 1 else 0 };
    // What it reads where the occlusion picture is, then, is what is behind it;
    // or its mask, where it has one.
    if (transmits(look) or !open.mask_texture.isNone()) out.surface[3] = 0;
    out.more[12] = .{ if (!open.mask_texture.isNone() and !transmits(look)) 1 else 0, 0, 0, 0 };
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
    return .{ look.albedo_texture, look.emission_texture, look.metallic_roughness_texture, look.normal_texture, if (transmits(look)) .none else if (!look.openpbr.mask_texture.isNone()) look.openpbr.mask_texture else look.occlusion_texture };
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
    \\    vec4 OPBR_LAYERS;
    \\
;

const gloss_part =
    \\// What its mask's picture and the alpha of its surface's make of its numbers at
    \\// this pixel: its coat, the coat's roughness, its fuzz, and what it lets through.
    \\float opbrCoat(vec4 layers) {
    \\    return OPBR_COAT.w * mix(1.0, layers.x, OPBR_LAYERS.x);
    \\}
    \\
    \\float opbrCoatRough(vec4 layers) {
    \\    return OPBR_COAT_GLOSS.x * mix(1.0, layers.y, OPBR_LAYERS.x);
    \\}
    \\
    \\float opbrFuzzWeight(vec4 layers) {
    \\    return OPBR_FUZZ.w * mix(1.0, layers.z, OPBR_LAYERS.x);
    \\}
    \\
    \\float opbrTransmit(vec4 layers) {
    \\    return OPBR_TRANSMIT.w * layers.w;
    \\}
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
    \\// The base's roughness, as much as a rough coat over it spreads it: the
    \\// specification's coat roughening.
    \\float opbrRoughened(float r, vec4 layers) {
    \\    float rr = r * r;
    \\    float cc = opbrCoatRough(layers) * opbrCoatRough(layers);
    \\    float through = sqrt(sqrt(min(1.0, rr * rr + 2.0 * cc * cc)));
    \\    return mix(r, through, opbrCoat(layers));
    \\}
    \\
    \\// The two widths of a lobe of roughness `r`: what stays `alpha` squared on
    \\// the mean (the specification's `alpha_t`, `alpha_b`).
    \\vec2 opbrAlphas(float r, float anisotropy) {
    \\    float a = max(r, 0.045);
    \\    a = a * a;
    \\    float long_way = a * sqrt(2.0 / (1.0 + (1.0 - anisotropy) * (1.0 - anisotropy)));
    \\    return vec2(long_way, (1.0 - anisotropy) * long_way);
    \\}
    \\
    \\// GGX of those widths, along the mesh's tangents turned as it says.
    \\float opbrGgx(vec3 n, vec3 h, vec2 alphas, vec4 tangent) {
    \\    float n_h = max(dot(n, h), 0.0);
    \\    if (alphas.x - alphas.y > 0.00001 && dot(tangent.xyz, tangent.xyz) > 0.001) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        vec3 b = cross(n, t) * tangent.w;
    \\        vec3 along = t * cos(OPBR_BASE.z) + b * sin(OPBR_BASE.z);
    \\        vec3 across = b * cos(OPBR_BASE.z) - t * sin(OPBR_BASE.z);
    \\        float t_h = dot(along, h) / alphas.x;
    \\        float b_h = dot(across, h) / alphas.y;
    \\        float q = t_h * t_h + b_h * b_h + n_h * n_h;
    \\        return 1.0 / (PI * alphas.x * alphas.y * q * q);
    \\    }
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
    \\vec3 opbrMetal(vec3 color, float mu) {
    \\    vec3 tint = OPBR_SPECULAR.rgb;
    \\    float mu_bar = 1.0 / 7.0;
    \\    vec3 at_bar = color + (vec3(1.0) - color) * opbrPow5(1.0 - mu_bar);
    \\    vec3 schlick = color + (vec3(1.0) - color) * opbrPow5(1.0 - mu);
    \\    float over = 1.0 - mu;
    \\    float bar_over = 1.0 - mu_bar;
    \\    vec3 f82 = schlick - (at_bar - tint * at_bar) * (mu * over * over * over * over * over * over / (mu_bar * bar_over * bar_over * bar_over * bar_over * bar_over * bar_over));
    \\    return max(f82, vec3(0.0)) * OPBR_SPECULAR.w;
    \\}
    \\
    \\// What the whole lobe of the metal gives back seen `n_v` from straight on: its
    \\// colour's and its edge's shares, the edge bent as F82 bends it there.
    \\vec3 opbrMetalWhole(vec3 color, float n_v, vec2 ab) {
    \\    vec3 schlick = color + (vec3(1.0) - color) * opbrPow5(1.0 - n_v);
    \\    vec3 ratio = opbrMetal(color, n_v) / max(schlick, vec3(0.0001));
    \\    return (color * ab.x + vec3(ab.y)) * ratio;
    \\}
    \\
    \\vec3 opbrFilmSensitivity(float opd, vec3 shift) {
    \\    float phase = 2.0 * PI * opd * 0.000000001;
    \\    vec3 val = vec3(0.00000000000054856, 0.00000000000044201, 0.00000000000052481);
    \\    vec3 pos = vec3(1681000.0, 1795300.0, 2208400.0);
    \\    vec3 spread = vec3(4327800000.0, 9304600000.0, 6612100000.0);
    \\    vec3 xyz = val * sqrt(spread * (2.0 * PI)) * cos(pos * phase + shift) * exp(-spread * (phase * phase));
    \\    xyz.x = xyz.x + 0.000000000000097470 * sqrt(2.0 * PI * 4528200000.0) * cos(2239900.0 * phase + shift.x) * exp(-4528200000.0 * phase * phase);
    \\    xyz = xyz / 0.00000010685;
    \\    return vec3(3.2404542 * xyz.x - 1.5371385 * xyz.y - 0.4985314 * xyz.z, -0.9692660 * xyz.x + 1.8760108 * xyz.y + 0.0415560 * xyz.z, 0.0556434 * xyz.x - 0.2040259 * xyz.y + 1.0572252 * xyz.z);
    \\}
    \\
    \\// What the surface mirrors at `mu`, with a film of `OPBR_FUZZ_FILM` over what
    \\// mirrors `f0` face on: Belcour and Barla's two-beam sum, over the colours.
    \\vec3 opbrFilm(float mu, vec3 f0) {
    \\    float thick = OPBR_FUZZ_FILM.z;
    \\    float film = mix(1.0, OPBR_FUZZ_FILM.w, smoothstep(0.0, 30.0, thick));
    \\    float sin2 = (1.0 - mu * mu) / (film * film);
    \\    if (sin2 >= 1.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float cos2 = sqrt(1.0 - sin2);
    \\    float r0 = (film - 1.0) / (film + 1.0);
    \\    r0 = r0 * r0;
    \\    float r12 = r0 + (1.0 - r0) * opbrPow5(1.0 - mu);
    \\    float t121 = 1.0 - r12;
    \\    float phi12 = film < 1.0 ? PI : 0.0;
    \\    vec3 root = sqrt(clamp(f0, vec3(0.0), vec3(0.9999)));
    \\    vec3 base_ior = (vec3(1.0) + root) / max(vec3(1.0) - root, vec3(0.0001));
    \\    vec3 r1 = (base_ior - vec3(film)) / (base_ior + vec3(film));
    \\    r1 = r1 * r1;
    \\    vec3 r23 = r1 + (vec3(1.0) - r1) * opbrPow5(1.0 - cos2);
    \\    vec3 phi23 = vec3(base_ior.x < film ? PI : 0.0, base_ior.y < film ? PI : 0.0, base_ior.z < film ? PI : 0.0);
    \\    float opd = 2.0 * film * thick * cos2;
    \\    vec3 phi = vec3(PI - phi12) + phi23;
    \\    vec3 r123 = clamp(r23 * r12, vec3(0.00001), vec3(0.9999));
    \\    vec3 root123 = sqrt(r123);
    \\    vec3 rs = r23 * (t121 * t121) / (vec3(1.0) - r123);
    \\    vec3 sum = vec3(r12) + rs;
    \\    vec3 term = rs - vec3(t121);
    \\    term = term * root123;
    \\    sum = sum + term * opbrFilmSensitivity(opd, phi) * 2.0;
    \\    term = term * root123;
    \\    sum = sum + term * opbrFilmSensitivity(2.0 * opd, phi * 2.0) * 2.0;
    \\    return max(sum, vec3(0.0));
    \\}
    \\
    \\// What a whole lobe with a film gives back: between what the film mirrors from
    \\// here, for a smooth one, and a rough one's average, as MaterialX has it, the
    \\// average sooner: measured, a lobe's slants take the film's edge away quickly.
    \\vec3 opbrFilmWhole(float n_v, vec3 f0, vec2 ab, float alpha) {
    \\    return mix(opbrFilm(n_v, f0), opbrFilm(1.0, f0) * ab.x + vec3(ab.y), sqrt(sqrt(alpha)));
    \\}
    \\
    \\float opbrFujiiAlbedo(float mu, float r) {
    \\    float a = 1.0 / (1.0 + 0.28779 * r);
    \\    float si = sqrt(max(1.0 - mu * mu, 0.0));
    \\    float g = si * (acos(clamp(mu, -1.0, 1.0)) - si * mu) + 2.0 * (si / max(mu, 0.0001) * (1.0 - si * si * si) - si) / 3.0;
    \\    return a + r * a * g / PI;
    \\}
    \\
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
    \\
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
    \\
    \\// What the dielectric base scatters: its colour, as much subsurface as it
    \\// has, a subsurface read as diffuse off the surface.
    \\vec3 opbrScatterColor(vec3 albedo) {
    \\    return mix(albedo, OPBR_SUB.rgb, OPBR_SUB.w);
    \\}
    \\
    \\// Light scattered under the surface comes out further round it than it fell:
    \\// Burley's profile summed round the surface's curve at `facing` of it, each
    \\// colour by its reach, as MaterialX draws it. On a thin sheet, light from behind
    \\// it is let through as well. `facing` runs from minus one to one.
    \\vec3 opbrSubsurface(float facing, float curve) {
    \\    float theta = acos(clamp(facing, -1.0, 1.0));
    \\    float radius = 1.0 / max(curve, 0.01);
    \\    float forward = max(1.0 - OPBR_SUB_RADIUS.w, 0.05);
    \\    vec3 shape = forward / max(OPBR_SUB_RADIUS.rgb, vec3(0.1));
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
    \\    if (OPBR_BASE.w > 0.5) {
    \\        lit = lit * 0.5 + vec3(0.5 * max(-facing, 0.0));
    \\    }
    \\    return lit;
    \\}
    \\
    \\// How much of the fuzz's hairs throw back, seen at `mu`: Zeltner's fit.
    \\float opbrFuzzAlbedo(float x, float y) {
    \\    float s = y * (0.0206607 + 1.58491 * y) / (0.0379424 + y * (1.32227 + y));
    \\    float m = y * (-0.193854 + y * (-1.14885 + y * (1.7932 - 0.95943 * y * y))) / (0.046391 + y);
    \\    float o = y * (0.000654023 + (-0.0207818 + 0.119681 * y) * y) / (1.26264 + y * (-1.92021 + y));
    \\    float t = (x - m) / s;
    \\    return exp(-0.5 * t * t) / (s * 2.50662827) + o;
    \\}
    \\
    \\float opbrFuzzA(float x, float y) {
    \\    return (2.58126 * x + 0.813703 * y) * y / (1.0 + 0.310327 * x * x + 2.60994 * x * y);
    \\}
    \\
    \\float opbrFuzzB(float x, float y) {
    \\    return sqrt(1.0 - x) * (y - 1.0) * y * y * y / (0.0000254053 + 1.71228 * x - 1.71506 * x * y + 1.34174 * y * y);
    \\}
    \\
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
    \\
    \\// What the coat does to what is under it, seen at `n_v`, lit at `n_l`: as its
    \\// coverage says, what it lets through at those slants, what it mirrors away,
    \\// and what bounces inside it (the specification's `coat_darkening`).
    \\vec3 opbrUnderCoat(vec3 albedo, float metallic, float n_v, float n_l, vec4 layers) {
    \\    float weight = opbrCoat(layers);
    \\    if (weight <= 0.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float ior = OPBR_COAT_GLOSS.w;
    \\    float in_v = sqrt(max(1.0 - (1.0 - n_v * n_v) / (ior * ior), 0.01));
    \\    float in_l = sqrt(max(1.0 - (1.0 - n_l * n_l) / (ior * ior), 0.01));
    \\    vec3 through = pow(max(OPBR_COAT.rgb, vec3(0.0001)), vec3(0.5 * (1.0 / in_v + 1.0 / in_l)));
    \\    float rough = opbrCoatRough(layers);
    \\    vec2 alphas = opbrAlphas(rough, OPBR_COAT_GLOSS.y);
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\    float at_view = opbrFresnel(n_v, ior);
    \\    float mirrored = (OPBR_COAT_GLOSS.z * ab.x + ab.y) * opbrKept(ab, vec3(at_view)).x;
    \\    float k = mix(at_view, OPBR_COAT_DARK.y, OPBR_COAT_DARK.z);
    \\    vec3 e = mix(opbrScatterColor(albedo), albedo * OPBR_SPECULAR.w, metallic);
    \\    vec3 dark = vec3(1.0 - k) / max(vec3(1.0) - e * k, vec3(0.0001));
    \\    dark = mix(vec3(1.0), dark, weight * OPBR_COAT_DARK.x);
    \\    return mix(vec3(1.0), through, weight) * (1.0 - weight * clamp(mirrored, 0.0, 1.0)) * dark;
    \\}
    \\
    \\// `shine` with what its light is: `l` the way it comes for what scatters and
    \\// `shines` for what mirrors, a wide lamp's nearest point to the mirrored ray;
    \\// `gloss` a lamp's `specular`; and `wide` more spread, as a wide lamp's has.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent, float curve, vec4 layers) {
    \\    float facing = dot(n, l);
    \\    float n_l = max(facing, 0.0);
    \\    float signed_gloss = dot(n, shines);
    \\    if (n_l <= 0.0 && signed_gloss <= 0.0 && OPBR_SUB.w <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    float g_l = max(signed_gloss, 0.0001);
    \\    vec3 h = normalize(v + shines);
    \\    float n_v = max(dot(n, v), 0.0001);
    \\    float h_v = clamp(dot(h, v), 0.0, 1.0);
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec2 alphas = min(opbrAlphas(rough, OPBR_BASE.y) + vec2(wide), vec2(1.0));
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    float shape = signed_gloss > 0.0 ? opbrGgx(n, h, alphas, tangent) * opbrVisible(n_v, g_l, mean) * (PI * gloss * g_l) : 0.0;
    \\    float f0 = FACING.z;
    \\    float eta = OPBR_COAT_DARK.w;
    \\    vec3 dielectric = vec3(opbrFresnel(h_v, eta));
    \\    vec3 metal = opbrMetal(albedo, h_v);
    \\    vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\    vec3 whole = vec3(opbrDielectricWhole(f0, ab));
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        float film = OPBR_FUZZ_FILM.y;
    \\        dielectric = mix(dielectric, opbrFilm(h_v, vec3(f0)), film);
    \\        metal = mix(metal, opbrFilm(h_v, albedo) * OPBR_SPECULAR.w, film);
    \\        whole = mix(whole, opbrFilmWhole(n_v, vec3(f0), ab, mean), film);
    \\    }
    \\    vec3 kept_dielectric = opbrKept(ab, dielectric);
    \\    float not_mirrored = max(1.0 - dot(whole * kept_dielectric, vec3(1.0 / 3.0)), 0.0);
    \\    vec3 scattered = opbrDiffuse(albedo, n_v, n_l, dot(l, v), OPBR_BASE.x) * n_l;
    \\    if (OPBR_SUB.w > 0.0) {
    \\        scattered = mix(scattered, OPBR_SUB.rgb * opbrSubsurface(facing, curve), OPBR_SUB.w);
    \\    }
    \\    scattered = scattered * (not_mirrored * (1.0 - opbrTransmit(layers)));
    \\    vec3 under = mix(OPBR_SPECULAR.rgb * dielectric * kept_dielectric * shape + scattered, metal * opbrKept(ab, metal) * shape, metallic);
    \\    vec3 out_light = under * opbrUnderCoat(albedo, metallic, n_v, n_l, layers);
    \\    float coat_weight = opbrCoat(layers);
    \\    if (coat_weight > 0.0 && signed_gloss > 0.0) {
    \\        vec2 coat_alphas = min(opbrAlphas(opbrCoatRough(layers), OPBR_COAT_GLOSS.y) + vec2(wide), vec2(1.0));
    \\        float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\        float coat_f = opbrFresnel(h_v, OPBR_COAT_GLOSS.w);
    \\        vec3 coat_kept = opbrKept(opbrLobeAlbedo(n_v, coat_mean), vec3(coat_f));
    \\        out_light = out_light + coat_kept * (coat_weight * coat_f * opbrGgx(n, h, coat_alphas, tangent) * opbrVisible(n_v, g_l, coat_mean) * (PI * gloss * g_l));
    \\    }
    \\    float fuzz_weight = opbrFuzzWeight(layers);
    \\    if (fuzz_weight > 0.0) {
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, OPBR_FUZZ_FILM.x), 0.0, 1.0);
    \\        out_light = out_light * (1.0 - fuzz_weight * fuzz_albedo) + OPBR_FUZZ.rgb * (fuzz_weight * fuzz_albedo * opbrFuzzLobe(n, v, l, n_v, OPBR_FUZZ_FILM.x) * PI);
    \\    }
    \\    return out_light;
    \\}
    \\
    \\vec3 shine(vec3 n, vec3 v, vec3 l, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve, vec4 layers) {
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, 1.0, 0.0, tangent, curve, layers);
    \\}
    \\
    \\
;

const rect_lamp_part =
    \\// One row of a lobe's transform, drawn out along a grain: `g` the grain in the
    \\// lobe's space, `by` how much along it and against it. `side` is what the row
    \\// takes of the two ways, the other row's `other` its partner.
    \\vec3 opbrDrawnX(vec3 x, vec3 y, vec2 g, vec2 by) {
    \\    return x + (x * g.x + y * g.y) * (g.x * by.x) - (y * g.x - x * g.y) * (g.y * by.y);
    \\}
    \\
    \\vec3 opbrDrawnY(vec3 x, vec3 y, vec2 g, vec2 by) {
    \\    return y + (x * g.x + y * g.y) * (g.y * by.x) + (y * g.x - x * g.y) * (g.x * by.y);
    \\}
    \\
    \\// A rectangle's light on a surface: each lobe sees it through its own table,
    \\// the diffuse as a Lambertian does, scaled by what its roughness leaves of it
    \\// seen from here, the fuzz through its own transform.
    \\vec3 rectLamp(int at, vec3 p, vec3 to, float d, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve, vec4 layers) {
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
    \\    float n_v = clamp(dot(n, v), 0.0001, 1.0);
    \\    vec3 flat_v = v - n * dot(n, v);
    \\    float flat_length = length(flat_v);
    \\    vec3 x = flat_length > 0.0001 ? flat_v / flat_length : normalize(cross(n, abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\    vec3 y = cross(n, x);
    \\    float gloss = LIGHT_CONES[at].z;
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec2 alphas = opbrAlphas(rough, OPBR_BASE.y);
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    vec2 ab = opbrLobeAlbedo(n_v, mean);
    \\    float f0 = FACING.z;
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
    \\    vec3 whole = vec3(opbrDielectricWhole(f0, ab));
    \\    vec3 metal = opbrMetalWhole(albedo, n_v, ab);
    \\    float at_view = opbrFresnel(n_v, OPBR_COAT_DARK.w);
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        whole = mix(whole, opbrFilmWhole(n_v, vec3(f0), ab, mean), OPBR_FUZZ_FILM.y);
    \\        metal = mix(metal, opbrFilmWhole(n_v, albedo, ab, mean) * OPBR_SPECULAR.w, OPBR_FUZZ_FILM.y);
    \\    }
    \\    vec3 dielectric = whole * opbrKept(ab, vec3(at_view));
    \\    metal = metal * opbrKept(ab, opbrMetal(albedo, n_v));
    \\    float not_mirrored = max(1.0 - dot(dielectric, vec3(1.0 / 3.0)), 0.0);
    \\    vec3 diffuse_light = opbrDiffuseWhole(albedo, n_v, OPBR_BASE.x) * seen;
    \\    if (OPBR_SUB.w > 0.0) {
    \\        vec3 way_to = rectFlow(to, across, along);
    \\        float strength = length(way_to);
    \\        diffuse_light = mix(diffuse_light, OPBR_SUB.rgb * opbrSubsurface(dot(n, way_to) / max(strength, 0.000001), curve) * strength, OPBR_SUB.w);
    \\    }
    \\    vec3 scattered = diffuse_light * rectPicture(at, nearest, 3.0) * (not_mirrored * (1.0 - opbrTransmit(layers)));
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
    \\    vec3 grain = vec3(0.0);
    \\    bool grained = dot(tangent.xyz, tangent.xyz) > 0.001;
    \\    if (grained) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        grain = t * cos(OPBR_BASE.z) + cross(n, t) * (tangent.w * sin(OPBR_BASE.z));
    \\    }
    \\    if (OPBR_BASE.y > 0.0 && grained) {
    \\        vec2 g = normalize(vec2(dot(lobe_x, grain), dot(lobe_y, grain)));
    \\        float a_mean = max(rough, 0.045) * max(rough, 0.045);
    \\        vec2 by = vec2(a_mean, a_mean) / max(alphas, vec2(0.0001)) - vec2(1.0);
    \\        vec3 drawn_x = opbrDrawnX(lobe_x, lobe_y, g, by);
    \\        lobe_y = opbrDrawnY(lobe_x, lobe_y, g, by);
    \\        lobe_x = drawn_x;
    \\    }
    \\    float mirror_seen = rectSeen(c0, c1, c2, c3, lobe_x, lobe_y, lobe_z);
    \\    vec3 shone = picture * (gloss * mirror_seen);
    \\    vec3 under = mix(OPBR_SPECULAR.rgb * dielectric * shone + scattered, metal * shone, metallic);
    \\    // Lit from as far round as its flow says, for how the coat bends it.
    \\    vec3 flow = rectFlow(to, across, along);
    \\    float n_l = clamp(dot(n, flow) / max(length(flow), 0.000001), 0.0, 1.0);
    \\    vec3 out_light = under * opbrUnderCoat(albedo, metallic, n_v, n_l, layers);
    \\    float coat_weight = opbrCoat(layers);
    \\    if (coat_weight > 0.0) {
    \\        float coat_rough = opbrCoatRough(layers);
    \\        vec2 coat_alphas = opbrAlphas(coat_rough, OPBR_COAT_GLOSS.y);
    \\        float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\        vec2 coat_ab = opbrLobeAlbedo(n_v, coat_mean);
    \\        float coat_whole = (OPBR_COAT_GLOSS.z * coat_ab.x + coat_ab.y) * opbrKept(coat_ab, vec3(opbrFresnel(n_v, OPBR_COAT_GLOSS.w))).x;
    \\        vec4 coat = rectLobe(coat_rough, n_v);
    \\        vec3 coat_x = x * coat.x + n * coat.y;
    \\        vec3 coat_y = y * coat.z;
    \\        if (OPBR_COAT_GLOSS.y > 0.0 && grained) {
    \\            vec2 g = normalize(vec2(dot(coat_x, grain), dot(coat_y, grain)));
    \\            float a_mean = max(coat_rough, 0.045) * max(coat_rough, 0.045);
    \\            vec2 by = vec2(a_mean, a_mean) / max(coat_alphas, vec2(0.0001)) - vec2(1.0);
    \\            vec3 drawn_x = opbrDrawnX(coat_x, coat_y, g, by);
    \\            coat_y = opbrDrawnY(coat_x, coat_y, g, by);
    \\            coat_x = drawn_x;
    \\        }
    \\        out_light = out_light + picture * (coat_weight * coat_whole * gloss * rectSeen(c0, c1, c2, c3, coat_x, coat_y, x * coat.w + n));
    \\    }
    \\    float fuzz_weight = opbrFuzzWeight(layers);
    \\    if (fuzz_weight > 0.0) {
    \\        float fuzz_rough = OPBR_FUZZ_FILM.x;
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, fuzz_rough), 0.0, 1.0);
    \\        float a_inv = opbrFuzzA(n_v, fuzz_rough);
    \\        float b_inv = opbrFuzzB(n_v, fuzz_rough);
    \\        float fuzz_seen = rectSeen(c0, c1, c2, c3, x * a_inv + n * b_inv, y * a_inv, n);
    \\        out_light = out_light * (1.0 - fuzz_weight * fuzz_albedo) + OPBR_FUZZ.rgb * rectPicture(at, nearest, 3.0) * (fuzz_weight * fuzz_albedo * fuzz_seen);
    \\    }
    \\    return LIGHT_COLORS[at].rgb * out_light * rectFade(d, place.w);
    \\}
    \\
;

const around_part =
    \\float opbrAroundFuzz(float n_v, vec4 layers) {
    \\    float weight = opbrFuzzWeight(layers);
    \\    return weight > 0.0 ? weight * clamp(opbrFuzzAlbedo(n_v, OPBR_FUZZ_FILM.x), 0.0, 1.0) : 0.0;
    \\}
    \\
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
    \\
    \\// The light that comes through it: bent as its IOR says unless it is a thin
    \\// sheet, split by its Abbe number, blurred as much as it is rough, coloured by
    \\// the way through it, and what scatters in the medium added.
    \\vec3 opbrTransmitted(vec3 p, vec3 n, vec3 v, float roughness, vec3 around) {
    \\    float thin = OPBR_BASE.w;
    \\    float depth = thin > 0.5 ? 0.0 : (OPBR_TRANSMIT_MEDIUM.x > 0.0 ? OPBR_TRANSMIT_MEDIUM.x : 0.25);
    \\    float ior = OPBR_COAT_DARK.w;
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
    \\    vec3 tint = OPBR_TRANSMIT.rgb;
    \\    if (OPBR_TRANSMIT_MEDIUM.x > 0.0 && thin < 0.5) {
    \\        // Beer's law, along the slant of the ray through the depth it says.
    \\        float c = max(dot(n, v), 0.05);
    \\        tint = pow(max(tint, vec3(0.0001)), vec3(1.0 / sqrt(max(1.0 - (1.0 - c * c) / (ior * ior), 0.01))));
    \\    }
    \\    float forward = 1.0 + OPBR_TRANSMIT_MEDIUM.w * dot(n, v) * 0.5;
    \\    return seen * tint + OPBR_TRANSMIT_SCATTER.rgb * around * forward;
    \\}
    \\
    \\// What a surface mirrors: the reflection probes' light round it where they
    \\// hold it, and the light from everywhere, `around`, where they do not. What it
    \\// lets through comes with it, being no colour of its own.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around, float curve, vec4 layers, float m, vec3 albedo) {
    \\    float nv = max(dot(n, v), 0.0001);
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec2 alphas = opbrAlphas(rough, OPBR_BASE.y);
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    vec2 ab = opbrLobeAlbedo(nv, mean);
    \\    float at_view = opbrFresnel(nv, OPBR_COAT_DARK.w);
    \\    vec3 dielectric = vec3(opbrDielectricWhole(FACING.z, ab));
    \\    vec3 metal = opbrMetalWhole(albedo, nv, ab);
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        dielectric = mix(dielectric, opbrFilmWhole(nv, vec3(FACING.z), ab, mean), OPBR_FUZZ_FILM.y);
    \\        metal = mix(metal, opbrFilmWhole(nv, albedo, ab, mean) * OPBR_SPECULAR.w, OPBR_FUZZ_FILM.y);
    \\    }
    \\    vec3 whole_dielectric = dielectric * opbrKept(ab, vec3(at_view));
    \\    vec3 mirror = mix(OPBR_SPECULAR.rgb * whole_dielectric, metal * opbrKept(ab, opbrMetal(albedo, nv)), m);
    \\    vec3 mirrored = mirror * around;
    \\    vec3 r = reflect(-v, n);
    \\    float horizon = clamp(1.0 + dot(r, ng), 0.0, 1.0);
    \\    if (REFLECTION_INFO.x > 0.5) {
    \\        vec4 seen = probesReflect(p, r, rough, around);
    \\        if (seen.a > 0.0) {
    \\            mirrored = seen.rgb * mirror * (horizon * horizon) + mirrored * (1.0 - seen.a);
    \\        }
    \\    }
    \\    if (OPBR_TRANSMIT_SCATTER.w > 0.5) {
    \\        float not_mirrored = max(1.0 - dot(whole_dielectric, vec3(1.0 / 3.0)), 0.0);
    \\        mirrored = mirrored + opbrTransmitted(p, n, v, rough, around) * (opbrTransmit(layers) * (1.0 - m) * not_mirrored);
    \\    }
    \\    mirrored = mirrored * opbrUnderCoat(albedo, m, nv, nv, layers);
    \\    float coat_weight = opbrCoat(layers);
    \\    if (coat_weight > 0.0) {
    \\        float coat_rough = opbrCoatRough(layers);
    \\        vec2 coat_alphas = opbrAlphas(coat_rough, OPBR_COAT_GLOSS.y);
    \\        float coat_mean = sqrt(coat_alphas.x * coat_alphas.y);
    \\        vec2 coat_ab = opbrLobeAlbedo(nv, coat_mean);
    \\        vec3 coated = around;
    \\        if (REFLECTION_INFO.x > 0.5) {
    \\            vec4 seen = probesReflect(p, r, coat_rough, around);
    \\            coated = seen.rgb + around * (1.0 - seen.a);
    \\        }
    \\        float coat_whole = (OPBR_COAT_GLOSS.z * coat_ab.x + coat_ab.y) * opbrKept(coat_ab, vec3(opbrFresnel(nv, OPBR_COAT_GLOSS.w))).x;
    \\        mirrored = mirrored + coated * (coat_weight * coat_whole * horizon * horizon);
    \\    }
    \\    return mirrored * (1.0 - opbrAroundFuzz(nv, layers));
    \\}
    \\
    \\// What of the light from everywhere it scatters: what it does not mirror nor
    \\// let through, under its coat and fuzz, and what the fuzz throws back.
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo, float curve, vec4 layers) {
    \\    float nv = max(dot(n, v), 0.0001);
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec2 alphas = opbrAlphas(rough, OPBR_BASE.y);
    \\    float mean = sqrt(alphas.x * alphas.y);
    \\    vec2 ab = opbrLobeAlbedo(nv, mean);
    \\    vec3 whole = vec3(opbrDielectricWhole(FACING.z, ab));
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        whole = mix(whole, opbrFilmWhole(nv, vec3(FACING.z), ab, mean), OPBR_FUZZ_FILM.y);
    \\    }
    \\    float not_mirrored = max(1.0 - dot(whole * opbrKept(ab, vec3(opbrFresnel(nv, OPBR_COAT_DARK.w))), vec3(1.0 / 3.0)), 0.0);
    \\    vec3 base = mix(opbrDiffuseWhole(albedo, nv, OPBR_BASE.x), OPBR_SUB.rgb, OPBR_SUB.w) * ((1.0 - m) * (1.0 - opbrTransmit(layers)) * not_mirrored);
    \\    vec3 under = base * opbrUnderCoat(albedo, m, nv, nv, layers);
    \\    float fuzz = opbrAroundFuzz(nv, layers);
    \\    return under * (1.0 - fuzz) + OPBR_FUZZ.rgb * fuzz;
    \\}
    \\
;
