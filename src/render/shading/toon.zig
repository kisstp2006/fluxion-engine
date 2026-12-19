// SPDX-License-Identifier: MIT OR Apache-2.0

//! A drawn look: light in flat steps, or as a picture says, a small hard
//! highlight, a rim of light on the edges it faces, and an outline. It takes the
//! same lights, shadows, fog and bakes as any surface, and mirrors nothing. See
//! `shading.zig` for what a shading is.

const std = @import("std");

const assets = @import("../../assets/assets.zig");
const attr = @import("../../reflect/attr.zig");
const Color = @import("../../math/color.zig").Color;
const Material3DData = @import("../render3d_components.zig").Material3DData;
const Look = @import("../shader3d.zig").Look;
const shading = @import("../shading.zig");
const toLinear = @import("../renderer3d.zig").linear;

/// A toon material's own numbers.
pub const Numbers = extern struct {
    /// How many steps of light it has: one is lit or unlit.
    bands: f32 = 2,
    /// How wide the edge between two steps is: nought is a hard one.
    band_softness: f32 = 0.02,
    /// A picture of what each amount of light looks like, from none on its left
    /// to all on its right, in place of the steps.
    ramp_texture: assets.TextureHandle = .none,
    /// What its unlit side is, of the light from everywhere: times its colour.
    shadow_tint: Color = .{ .r = 0.8, .g = 0.85, .b = 1, .a = 1 },
    /// How bright its highlight is.
    highlight: f32 = 0.5,
    /// How wide its highlight is.
    highlight_size: f32 = 0.15,
    /// How bright the edges it turns to the light are: nought for no rim.
    rim: f32 = 0,
    /// How far in its rim reaches, from nought to one.
    rim_width: f32 = 0.3,
    rim_color: Color = .white,
    /// Whether a line is drawn round it.
    outline: bool = false,
    /// How wide its line is, in pixels of a picture 1080 high.
    outline_width: f32 = 2,
    outline_color: Color = .black,

    pub const reflect_name = "ToonMaterial";
    pub const reflect_fields = .{
        .bands = .{ attr.Group{ .name = "Light" }, attr.Range{ .min = 1, .max = 8, .step = 1 }, attr.Doc{ .text = "How many steps of light it has: one is lit or unlit" } },
        .band_softness = .{ attr.Range{ .min = 0, .max = 0.5 }, attr.Doc{ .text = "How wide the edge between two steps is: nought is a hard one" } },
        .ramp_texture = .{attr.Doc{ .text = "A picture of what each amount of light looks like, from none on its left to all on its right, in place of the steps" }},
        .shadow_tint = .{attr.Doc{ .text = "What its unlit side is, of the light from everywhere: times its colour" }},
        .highlight = .{ attr.Group{ .name = "Highlight" }, attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How bright its highlight is" } },
        .highlight_size = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How wide its highlight is" } },
        .rim = .{ attr.Group{ .name = "Rim" }, attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How bright the edges it turns to the light are: nought for no rim" } },
        .rim_width = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How far in its rim reaches, from nought to one" } },
        .rim_color = .{attr.Doc{ .text = "The colour of its rim" }},
        .outline = .{ attr.Group{ .name = "Outline" }, attr.Doc{ .text = "Whether a line is drawn round it" } },
        .outline_width = .{ attr.Range{ .min = 0, .max = 32 }, attr.Doc{ .text = "How wide its line is, in pixels of a picture 1080 high" } },
        .outline_color = .{attr.Doc{ .text = "The colour of its line" }},
    };
};

pub const model: shading.Model = .{
    .label = "Toon",
    .parts = .{
        .material_fields = material_fields,
        .gloss = gloss_part,
        .rect_lamp = rect_lamp_part,
        .around = around_part,
        .outline_vertex = outline_vertex,
    },
    .fill = fill,
    .scatters = scatters,
    .adopt = adopt,
    .pictures = pictures,
    .program = struct {
        fn of(_: Material3DData) shading.Program {
            return .toon;
        }
    }.of,
    .outlined = outlined,
};

fn fill(look: Material3DData, out: *Look) void {
    const toon = look.toon;
    // Nothing of it mirrors: the screen's effects see chalk.
    out.surface[0] = 0;
    out.surface[1] = 1;
    // Its ramp is where the occlusion picture is, which it has none of.
    out.surface[3] = 0;
    const tint = toLinear(toon.shadow_tint);
    const rim = toLinear(toon.rim_color);
    const line = toLinear(toon.outline_color);
    out.more[0] = .{ @max(toon.bands, 1), @max(toon.band_softness, 0), @max(toon.highlight, 0), std.math.clamp(toon.highlight_size, 0, 1) };
    out.more[1] = .{ tint[0], tint[1], tint[2], if (toon.ramp_texture.isNone()) 0 else 1 };
    out.more[2] = .{ rim[0], rim[1], rim[2], @max(toon.rim, 0) };
    out.more[3] = .{ std.math.clamp(toon.rim_width, 0, 1), 0, 0, 0 };
    out.more[4] = .{ line[0], line[1], line[2], @max(toon.outline_width, 0) };
}

/// All of its colour: nothing of it is metal.
fn scatters(_: Material3DData) f32 {
    return 1;
}

/// A model's material keeps its colour, its normal map and what it gives off.
fn adopt(look: *Material3DData) ?[]const u8 {
    return if (look.metallic > 0 or look.clearcoat > 0 or look.anisotropy != 0 or shading.hasMoreThanMetalAndRoughness(look.*))
        "its metal, clear coat, grain, sheen, transmission and thin film do not show, and its colour, normal map and light it gives off do"
    else
        null;
}

fn pictures(look: Material3DData) [5]assets.TextureHandle {
    return .{ look.albedo_texture, look.emission_texture, .none, look.normal_texture, look.toon.ramp_texture };
}

fn outlined(look: Material3DData) bool {
    return look.toon.outline and look.toon.outline_width > 0;
}

const material_fields =
    \\    vec4 TOON_BANDS;
    \\    vec4 TOON_SHADOW;
    \\    vec4 TOON_RIM;
    \\    vec4 TOON_RIM_SHAPE;
    \\    vec4 TOON_OUTLINE;
    \\
;

const gloss_part =
    \\// How `x` of a light looks: by its picture, or in steps with a soft edge
    \\// half-way between two.
    \\vec3 toonLight(float x) {
    \\    if (TOON_SHADOW.w > 0.5) {
    \\        return toLinear(sample_level(OCCLUSION_TEXTURE, vec2(clamp(x, 0.01, 0.99), 0.5), 0.0).rgb);
    \\    }
    \\    float bands = max(TOON_BANDS.x, 1.0);
    \\    float at = x * bands;
    \\    float below = floor(at);
    \\    float soft = max(TOON_BANDS.y * bands, 0.0001);
    \\    return vec3(min((below + smoothstep(0.5 - soft, 0.5 + soft, at - below)) / bands, 1.0));
    \\}
    \\
    \\// `shine` with what its light is: as every shading's, though `wide` lamps
    \\// are one way here.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent, float curve) {
    \\    float n_l = dot(n, l);
    \\    if (n_l <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    float size = TOON_BANDS.w * TOON_BANDS.w;
    \\    float edge = 1.0 - size * 0.5;
    \\    float soft = max(TOON_BANDS.y * size, 0.0005);
    \\    float highlight = TOON_BANDS.z * gloss * smoothstep(edge - soft, edge + soft, max(dot(n, normalize(v + shines)), 0.0));
    \\    float width = 1.0 - TOON_RIM_SHAPE.x;
    \\    float rim = TOON_RIM.w * smoothstep(width - 0.02, width + 0.02, 1.0 - max(dot(n, v), 0.0)) * min(n_l * 4.0, 1.0);
    \\    return albedo * toonLight(n_l) + vec3(highlight) + TOON_RIM.rgb * rim;
    \\}
    \\
    \\vec3 shine(vec3 n, vec3 v, vec3 l, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve) {
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, 1.0, 0.0, tangent, curve);
    \\}
    \\
    \\
;

const rect_lamp_part =
    \\// A rectangle's light as a lamp's, from the way most of it comes.
    \\vec3 rectLamp(int at, vec3 p, vec3 to, float d, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve) {
    \\    vec4 arriving = rectArriving(at, p, to, d);
    \\    vec3 up = LIGHT_UPS[at].xyz;
    \\    vec4 sized = LIGHT_AIR[at];
    \\    vec3 flow = rectFlow(to, cross(LIGHT_AIMS[at].xyz, up) * sized.y, up * sized.z);
    \\    vec3 l = flow / max(length(flow), 0.000001);
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, LIGHT_CONES[at].z, 0.0, tangent, curve) * arriving.rgb;
    \\}
    \\
;

const around_part =
    \\// It mirrors nothing.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around, float curve, float m, vec3 albedo) {
    \\    return vec3(0.0);
    \\}
    \\
    \\// What the light from everywhere does to it is its unlit side.
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo, float curve) {
    \\    return albedo * TOON_SHADOW.rgb;
    \\}
    \\
    \\vec3 outlineColor() {
    \\    return TOON_OUTLINE.rgb;
    \\}
    \\
;

/// Moved out along its normal by as many pixels as it says, on the screen,
/// where the outline's turned round surface shows only outside what it is of.
const outline_vertex =
    \\    vec4 outward = VIEW_PROJECTION * vec4(WORLD_NORMAL, 0.0);
    \\    vec2 pixels = outward.xy * SCREEN.xy;
    \\    float long_way = length(pixels);
    \\    if (long_way > 0.000001) {
    \\        position.xy = position.xy + pixels / long_way * vec2(SCREEN.y / SCREEN.x, 1.0) * (TOON_OUTLINE.w / 540.0 * position.w);
    \\    }
    \\
;
