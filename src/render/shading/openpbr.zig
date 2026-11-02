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
//! What cannot be drawn as it is in real time: transmission reads the picture
//! as drawn so far, so one such surface does not show through another and depth
//! is what the material says, not the mesh's; subsurface scattering wraps each
//! colour's light by how much the surface curves within its radius. The
//! specification allows such approximations.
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
const pbr = @import("pbr.zig");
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
        .gloss = pbr.env_brdf_part ++ pbr.mirror_part ++ gloss_part,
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
    out.more[4] = .{ clamp01(open.coat_darkening), coatInternalReflection(coat_ior), rough_estimate, baseIorRatio(look) };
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
    \\// Masking and the shape's fall-off, as the fitted table's lobe has it.
    \\float opbrVisible(float n_v, float g_l, float r) {
    \\    float rough = max(r, 0.045);
    \\    float k = (rough + 1.0) * (rough + 1.0) / 8.0;
    \\    return (1.0 / (n_v * (1.0 - k) + k)) * (1.0 / (g_l * (1.0 - k) + k)) * 0.25;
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
    \\// What the dielectric base scatters: its colour, as much subsurface as it
    \\// has, a subsurface read as diffuse off the surface.
    \\vec3 opbrScatterColor(vec3 albedo) {
    \\    return mix(albedo, OPBR_SUB.rgb, OPBR_SUB.w);
    \\}
    \\
    \\// Light scattered under the surface comes out further round it than it fell,
    \\// the more the surface curves within its radius: each colour's cosine wrapped
    \\// by that (as a pre-integrated skin's is), and on a thin sheet light from
    \\// behind it let through as well. `facing` runs from minus one to one.
    \\vec3 opbrSubsurface(float facing, float curve) {
    \\    vec3 wrap = clamp(OPBR_SUB_RADIUS.rgb * curve * (1.0 + 0.5 * OPBR_SUB_RADIUS.w), vec3(0.0), vec3(1.0));
    \\    vec3 turned = clamp((vec3(facing) + wrap) / (vec3(1.0) + wrap), vec3(0.0), vec3(1.0));
    \\    vec3 lit = turned * turned * (vec3(1.0) + wrap) / (vec3(1.0) + wrap * 0.5);
    \\    if (OPBR_BASE.w > 0.5) {
    \\        float through = 0.5 * max(-facing, 0.0) * (1.0 - 0.5 * OPBR_SUB_RADIUS.w);
    \\        lit = lit * 0.5 * (1.0 + 0.5 * OPBR_SUB_RADIUS.w) + vec3(through);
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
    \\    vec2 ab = envBrdf(opbrCoatRough(layers), n_v);
    \\    float mirrored = OPBR_COAT_GLOSS.z * ab.x + ab.y;
    \\    float at_view = OPBR_COAT_GLOSS.z + (1.0 - OPBR_COAT_GLOSS.z) * opbrPow5(1.0 - n_v);
    \\    float k = mix(at_view, OPBR_COAT_DARK.y, OPBR_COAT_DARK.z);
    \\    vec3 e = mix(opbrScatterColor(albedo), albedo, metallic);
    \\    vec3 dark = vec3(1.0 - k) / max(vec3(1.0) - e * k, vec3(0.0001));
    \\    dark = mix(vec3(1.0), dark, weight * OPBR_COAT_DARK.x);
    \\    return mix(vec3(1.0), through * (1.0 - mirrored), weight) * dark;
    \\}
    \\
    \\// `shine` with what its light is: `l` the way it comes for what scatters and
    \\// `shines` for what mirrors, a wide lamp's nearest point to the mirrored ray;
    \\// `gloss` a lamp's `specular`; and `wide` more spread, as a wide lamp's has.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent, float curve, vec4 layers) {
    \\    float facing = dot(n, l);
    \\    float n_l = max(facing, 0.0);
    \\    float g_l = max(dot(n, shines), 0.0);
    \\    if (n_l <= 0.0 && g_l <= 0.0 && OPBR_SUB.w <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    g_l = max(g_l, 0.0001);
    \\    vec3 h = normalize(v + shines);
    \\    float n_v = max(dot(n, v), 0.0001);
    \\    float h_v = clamp(dot(h, v), 0.0, 1.0);
    \\    float over_edge = opbrPow5(1.0 - h_v);
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec2 alphas = opbrAlphas(rough, OPBR_BASE.y);
    \\    alphas = min(alphas + vec2(wide), vec2(1.0));
    \\    float shape = dot(n, shines) > 0.0 ? opbrGgx(n, h, alphas, tangent) * opbrVisible(n_v, g_l, rough) * (PI * gloss * g_l) : 0.0;
    \\    float f0 = FACING.z;
    \\    vec3 dielectric = OPBR_SPECULAR.rgb * (f0 + (1.0 - f0) * over_edge);
    \\    vec3 metal = opbrMetal(albedo, h_v);
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        dielectric = mix(dielectric, OPBR_SPECULAR.rgb * opbrFilm(h_v, vec3(f0)), OPBR_FUZZ_FILM.y);
    \\        metal = mix(metal, opbrFilm(h_v, albedo) * OPBR_SPECULAR.w, OPBR_FUZZ_FILM.y);
    \\    }
    \\    // What its one bounce loses, as a rough surface's comes out in its colour.
    \\    vec2 ab = envBrdf(rough, n_v);
    \\    float kept = 1.0 / max(ab.x + ab.y, 0.05) - 1.0;
    \\    dielectric = dielectric * (1.0 + f0 * kept);
    \\    metal = metal * (vec3(1.0) + albedo * kept);
    \\    float mirrored = f0 * ab.x + ab.y;
    \\    vec3 scattered = opbrDiffuse(albedo, n_v, n_l, dot(l, v), OPBR_BASE.x) * n_l;
    \\    if (OPBR_SUB.w > 0.0) {
    \\        scattered = mix(scattered, OPBR_SUB.rgb * opbrSubsurface(facing, curve), OPBR_SUB.w);
    \\    }
    \\    scattered = scattered * ((1.0 - mirrored) * (1.0 - opbrTransmit(layers)));
    \\    vec3 under = mix(dielectric * shape + scattered, metal * shape, metallic);
    \\    vec3 out_light = under * opbrUnderCoat(albedo, metallic, n_v, n_l, layers);
    \\    if (opbrCoat(layers) > 0.0 && dot(n, shines) > 0.0) {
    \\        vec2 coat_alphas = opbrAlphas(opbrCoatRough(layers), OPBR_COAT_GLOSS.y);
    \\        coat_alphas = min(coat_alphas + vec2(wide), vec2(1.0));
    \\        float coat_f = OPBR_COAT_GLOSS.z + (1.0 - OPBR_COAT_GLOSS.z) * over_edge;
    \\        out_light = out_light + vec3(opbrCoat(layers) * coat_f * opbrGgx(n, h, coat_alphas, tangent) * opbrVisible(n_v, g_l, opbrCoatRough(layers)) * (PI * gloss * g_l));
    \\    }
    \\    if (opbrFuzzWeight(layers) > 0.0) {
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, OPBR_FUZZ_FILM.x), 0.0, 1.0);
    \\        out_light = out_light * (1.0 - opbrFuzzWeight(layers) * fuzz_albedo) + OPBR_FUZZ.rgb * (opbrFuzzWeight(layers) * fuzz_albedo * opbrFuzzLobe(n, v, l, n_v, OPBR_FUZZ_FILM.x) * PI);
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
    \\    float f0 = FACING.z;
    \\    vec2 ab = envBrdf(rough, n_v);
    \\    float mirrored = f0 * ab.x + ab.y;
    \\    float over_view = opbrPow5(1.0 - n_v);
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
    \\    float flat_diffuse = OPBR_BASE.x > 0.0 ? opbrFujiiAlbedo(n_v, OPBR_BASE.x) : 1.0;
    \\    vec3 diffuse_light = albedo * (seen * flat_diffuse);
    \\    if (OPBR_SUB.w > 0.0) {
    \\        vec3 way_to = rectFlow(to, across, along);
    \\        float strength = length(way_to);
    \\        diffuse_light = mix(diffuse_light, OPBR_SUB.rgb * opbrSubsurface(dot(n, way_to) / max(strength, 0.000001), curve) * strength, OPBR_SUB.w);
    \\    }
    \\    vec3 scattered = diffuse_light * rectPicture(at, nearest, 3.0) * ((1.0 - mirrored) * (1.0 - opbrTransmit(layers)));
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
    \\    if (OPBR_BASE.y > 0.0 && dot(tangent.xyz, tangent.xyz) > 0.001) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        vec3 b = cross(n, t) * tangent.w;
    \\        vec3 grain = t * cos(OPBR_BASE.z) + b * sin(OPBR_BASE.z);
    \\        vec2 g = normalize(vec2(dot(lobe_x, grain), dot(lobe_y, grain)));
    \\        vec2 widths = opbrAlphas(rough, OPBR_BASE.y) / max(max(rough, 0.045) * max(rough, 0.045), 0.00001);
    \\        float by_grain = 1.0 / max(widths.x, 0.01) - 1.0;
    \\        float by_against = 1.0 / max(widths.y, 0.01) - 1.0;
    \\        vec3 along_grain = lobe_x * g.x + lobe_y * g.y;
    \\        vec3 against_grain = lobe_y * g.x - lobe_x * g.y;
    \\        lobe_x = lobe_x + along_grain * (g.x * by_grain) - against_grain * (g.y * by_against);
    \\        lobe_y = lobe_y + along_grain * (g.y * by_grain) + against_grain * (g.x * by_against);
    \\    }
    \\    float mirror_seen = rectSeen(c0, c1, c2, c3, lobe_x, lobe_y, lobe_z);
    \\    // What the whole lobe gives back seen from here, as PBR's: Fresnel's factor
    \\    // at the eye's slant alone would be near one at every rough edge. The metal's
    \\    // tint is on its edge, as much of it as comes from there.
    \\    vec3 dielectric = OPBR_SPECULAR.rgb * mirrorOf(rough, n_v, vec3(f0));
    \\    float at_edge = ab.y / max(ab.x + ab.y, 0.0001);
    \\    vec3 metal = mirrorOf(rough, n_v, albedo) * mix(vec3(1.0), OPBR_SPECULAR.rgb, at_edge) * OPBR_SPECULAR.w;
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        float whole = ab.x + ab.y;
    \\        dielectric = mix(dielectric, OPBR_SPECULAR.rgb * opbrFilm(n_v, vec3(f0)) * whole, OPBR_FUZZ_FILM.y);
    \\        metal = mix(metal, opbrFilm(n_v, albedo) * (OPBR_SPECULAR.w * whole), OPBR_FUZZ_FILM.y);
    \\    }
    \\    vec3 shone = picture * (gloss * mirror_seen);
    \\    vec3 under = mix(dielectric * shone + scattered, metal * shone, metallic);
    \\    // Lit from as far round as its flow says, for how the coat bends it.
    \\    vec3 flow = rectFlow(to, across, along);
    \\    float n_l = clamp(dot(n, flow) / max(length(flow), 0.000001), 0.0, 1.0);
    \\    vec3 out_light = under * opbrUnderCoat(albedo, metallic, n_v, n_l, layers);
    \\    if (opbrCoat(layers) > 0.0) {
    \\        vec4 coat = rectLobe(opbrCoatRough(layers), n_v);
    \\        vec2 coat_ab = envBrdf(opbrCoatRough(layers), n_v);
    \\        float coat_f = OPBR_COAT_GLOSS.z * coat_ab.x + coat_ab.y;
    \\        out_light = out_light + picture * (opbrCoat(layers) * coat_f * gloss * rectSeen(c0, c1, c2, c3, x * coat.x + n * coat.y, y * coat.z, x * coat.w + n));
    \\    }
    \\    if (opbrFuzzWeight(layers) > 0.0) {
    \\        float fuzz_rough = OPBR_FUZZ_FILM.x;
    \\        float fuzz_albedo = clamp(opbrFuzzAlbedo(n_v, fuzz_rough), 0.0, 1.0);
    \\        float a_inv = opbrFuzzA(n_v, fuzz_rough);
    \\        float b_inv = opbrFuzzB(n_v, fuzz_rough);
    \\        float fuzz_seen = rectSeen(c0, c1, c2, c3, x * a_inv + n * b_inv, y * a_inv, n);
    \\        out_light = out_light * (1.0 - opbrFuzzWeight(layers) * fuzz_albedo) + OPBR_FUZZ.rgb * rectPicture(at, nearest, 3.0) * (opbrFuzzWeight(layers) * fuzz_albedo * fuzz_seen);
    \\    }
    \\    return LIGHT_COLORS[at].rgb * out_light * rectFade(d, place.w);
    \\}
    \\
;

const around_part =
    \\// What it does to the light from everywhere as the coat lets it through,
    \\// and what it throws back over it.
    \\vec3 opbrAroundUnder(vec3 albedo, float metallic, float n_v, vec4 layers) {
    \\    return opbrUnderCoat(albedo, metallic, n_v, n_v, layers);
    \\}
    \\
    \\float opbrAroundFuzz(float n_v, vec4 layers) {
    \\    return opbrFuzzWeight(layers) > 0.0 ? opbrFuzzWeight(layers) * clamp(opbrFuzzAlbedo(n_v, OPBR_FUZZ_FILM.x), 0.0, 1.0) : 0.0;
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
    \\// hold it, and the light from everywhere, `around`, where they do not.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around, float curve, vec4 layers) {
    \\    float nv = max(dot(n, v), 0.0);
    \\    float rough = opbrRoughened(roughness, layers);
    \\    vec3 mirror = mirrorOf(rough, nv, f0) * OPBR_SPECULAR.rgb;
    \\    if (OPBR_FUZZ_FILM.y > 0.0) {
    \\        mirror = mix(mirror, opbrFilm(max(nv, 0.0001), f0) * OPBR_SPECULAR.rgb, OPBR_FUZZ_FILM.y);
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
    \\    // Its metal is known by what `f0` holds beyond the dielectric's own.
    \\    float metal_like = clamp((max(max(f0.x, f0.y), f0.z) - FACING.z) / max(1.0 - FACING.z, 0.0001), 0.0, 1.0);
    \\    if (OPBR_TRANSMIT_SCATTER.w > 0.5) {
    \\        vec2 passed = envBrdf(rough, max(nv, 0.0001));
    \\        float not_mirrored = max(1.0 - FACING.z * passed.x - passed.y, 0.0);
    \\        mirrored = mirrored + opbrTransmitted(p, n, v, rough, around) * (opbrTransmit(layers) * (1.0 - metal_like) * not_mirrored);
    \\    }
    \\    mirrored = mirrored * opbrAroundUnder(f0, metal_like, max(nv, 0.0001), layers);
    \\    if (opbrCoat(layers) > 0.0) {
    \\        vec3 coated = around;
    \\        if (REFLECTION_INFO.x > 0.5) {
    \\            vec4 seen = probesReflect(p, r, opbrCoatRough(layers), around);
    \\            coated = seen.rgb + around * (1.0 - seen.a);
    \\        }
    \\        vec2 ab = envBrdf(opbrCoatRough(layers), nv);
    \\        mirrored = mirrored + coated * (opbrCoat(layers) * (OPBR_COAT_GLOSS.z * ab.x + ab.y) * horizon * horizon);
    \\    }
    \\    return mirrored * (1.0 - opbrAroundFuzz(max(nv, 0.0001), layers));
    \\}
    \\
    \\// What of the light from everywhere it scatters: what it does not mirror nor
    \\// let through, under its coat and fuzz, and what the fuzz throws back.
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo, float curve, vec4 layers) {
    \\    float nv = max(dot(n, v), 0.0001);
    \\    vec3 base = opbrScatterColor(albedo) * (1.0 - m) * (1.0 - opbrTransmit(layers));
    \\    if (OPBR_BASE.x > 0.0) {
    \\        base = base * opbrFujiiAlbedo(nv, OPBR_BASE.x);
    \\    }
    \\    vec3 under = base * (vec3(1.0) - mirrorOf(opbrRoughened(roughness, layers), nv, f0)) * opbrAroundUnder(albedo, m, nv, layers);
    \\    float fuzz = opbrAroundFuzz(nv, layers);
    \\    return under * (1.0 - fuzz) + OPBR_FUZZ.rgb * fuzz;
    \\}
    \\
;
