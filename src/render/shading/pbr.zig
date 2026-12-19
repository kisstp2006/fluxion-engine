// SPDX-License-Identifier: MIT OR Apache-2.0

//! The shading a material has unless it says otherwise: metal and roughness,
//! as glTF's and Blender's Principled BSDF are. Lambert for what it scatters,
//! GGX with Schlick-GGX masking for what it mirrors, with the light its one
//! bounce loses given back, a clear coat over it and a grain along it. See
//! `shading.zig` for what a shading is.

const std = @import("std");
const testing = std.testing;

const Material3DData = @import("../render3d_components.zig").Material3DData;
const Look = @import("../shader3d.zig").Look;
const shading = @import("../shading.zig");

pub const model: shading.Model = .{
    .label = "PBR",
    .parts = .{ .gloss = gloss_part, .rect_lamp = rect_lamp_part, .around = around_part },
    .fill = fill,
    .scatters = scatters,
    .adopt = adopt,
    .pictures = pictures,
    .program = struct {
        fn of(_: Material3DData) shading.Program {
            return .pbr;
        }
    }.of,
};

fn pictures(look: Material3DData) [5]@import("../../assets/assets.zig").TextureHandle {
    return .{ look.albedo_texture, look.emission_texture, look.metallic_roughness_texture, look.normal_texture, look.occlusion_texture };
}

/// What a model's material is already, but for what only OpenPBR has a place
/// for.
fn adopt(look: *Material3DData) ?[]const u8 {
    return if (shading.hasMoreThanMetalAndRoughness(look.*)) "its sheen, transmission and thin film do not show" else null;
}

/// Metallic and roughness, how much it mirrors, its coat and its grain.
fn fill(look: Material3DData, out: *Look) void {
    out.surface[0] = std.math.clamp(look.metallic, 0, 1);
    out.surface[1] = std.math.clamp(look.roughness, 0, 1);
    out.facing[2] = dielectricF0(look);
    out.coat = .{ std.math.clamp(look.clearcoat, 0, 1), std.math.clamp(look.clearcoat_roughness, 0, 1), std.math.clamp(look.anisotropy, -0.95, 0.95), look.anisotropy_rotation };
}

/// What is not metal scatters.
fn scatters(look: Material3DData) f32 {
    return 1 - std.math.clamp(look.metallic, 0, 1);
}

/// How much light a surface that is not metal mirrors face on: Fresnel's
/// for its IOR, times twice its `specular` - Blender's Principled BSDF's
/// "Specular IOR Level", 0.5 giving the IOR's own.
pub fn dielectricF0(look: Material3DData) f32 {
    const ior = @max(look.ior, 1);
    const r = (ior - 1) / (ior + 1);
    return std.math.clamp(r * r * 2 * @max(look.specular, 0), 0, 1);
}

const gloss_head =
    \\// The light that leaves a surface toward the eye, of one that comes
    \\// from `l`, a unit of it: what it scatters, and what it reflects.
    \\
;

pub const env_brdf_part =
    \\// Karis's fit, for phones, of the split sum's second half: what of the
    \\// light round it a surface of `roughness` reflects seen at `nv`, as a
    \\// scale of its colour at a glance and what is added to it.
    \\vec2 envBrdf(float roughness, float nv) {
    \\    vec4 r = vec4(-1.0, -0.0275, -0.572, 0.022) * roughness + vec4(1.0, 0.0425, 1.04, -0.04);
    \\    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    \\    return vec2(-1.04, 1.04) * a004 + vec2(r.z, r.w);
    \\}
    \\
;

const shine_part =
    \\vec3 shine(vec3 n, vec3 v, vec3 l, vec3 albedo, float metallic, float roughness, vec4 tangent, float curve) {
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, 1.0, 0.0, tangent, curve);
    \\}
    \\
;

pub const mirror_part =
    \\// How much of the light it mirrors a surface really gives back, seen at
    \\// `nv`: the mirror's one bounce, and what its roughness keeps from it,
    \\// which is not lost but bounces on and comes out in its colour (Fdez-Agüera
    \\// 2019). Without it a rough metal goes dark, which no metal does.
    \\vec3 mirrorOf(float roughness, float nv, vec3 f0) {
    \\    vec2 ab = envBrdf(roughness, nv);
    \\    vec3 once = f0 * ab.x + vec3(ab.y);
    \\    float kept = max(1.0 - ab.x - ab.y, 0.0);
    \\    vec3 mean = f0 + (vec3(1.0) - f0) / 21.0;
    \\    return once + once * mean / (vec3(1.0) - mean * kept) * kept;
    \\}
    \\
;

const gloss_part = gloss_head ++ env_brdf_part ++ shine_part ++ mirror_part ++
    \\// `shine` with what its light is: `l` the way it comes for what it
    \\// scatters and `shines` for what it mirrors, a wide lamp's nearest point
    \\// to the mirrored ray; its gloss times `gloss`, a lamp's `specular`; and
    \\// `wide` more spread, which a wide lamp's gloss has, its peak as much lower.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent, float curve) {
    \\    float n_l = max(dot(n, l), 0.0);
    \\    float g_l = max(dot(n, shines), 0.0);
    \\    if (n_l <= 0.0 && g_l <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    vec3 h = normalize(v + shines);
    \\    float n_v = max(dot(n, v), 0.0001);
    \\    float n_h = max(dot(n, h), 0.0);
    \\    // Held to one: a lamp at the eye makes `h` the very `v`, and a dot a
    \\    // hair over one gives the Fresnel term below the power of a number
    \\    // under nought - no number at all, a white speck in rings round it.
    \\    float h_v = clamp(dot(h, v), 0.0, 1.0);
    \\    float rough = max(roughness, 0.045);
    \\    float a = rough * rough;
    \\    float a_wide = min(a + wide, 1.0);
    \\    float a2 = a_wide * a_wide;
    \\    float d = n_h * n_h * (a2 - 1.0) + 1.0;
    \\    float spread = a2 / (PI * d * d);
    \\    // Drawn out along the surface's grain, where it has one and its mesh says
    \\    // which way that is.
    \\    if (abs(COAT.z) > 0.001 && dot(tangent.xyz, tangent.xyz) > 0.001) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        vec3 b = cross(n, t) * tangent.w;
    \\        vec3 along = t * cos(COAT.w) + b * sin(COAT.w);
    \\        vec3 across = b * cos(COAT.w) - t * sin(COAT.w);
    \\        float a_t = max(a_wide * (1.0 + COAT.z), 0.002);
    \\        float a_b = max(a_wide * (1.0 - COAT.z), 0.002);
    \\        float t_h = dot(along, h) / a_t;
    \\        float b_h = dot(across, h) / a_b;
    \\        float q = t_h * t_h + b_h * b_h + n_h * n_h;
    \\        spread = 1.0 / (PI * a_t * a_b * q * q);
    \\    }
    \\    float k = (rough + 1.0) * (rough + 1.0) / 8.0;
    \\    float hidden = (n_v / (n_v * (1.0 - k) + k)) * (g_l / (g_l * (1.0 - k) + k));
    \\    vec3 f0 = mix(vec3(FACING.z), albedo, metallic);
    \\    vec3 fresnel = f0 + (vec3(1.0) - f0) * pow(1.0 - h_v, 5.0);
    \\    vec3 reflected = fresnel * (spread * hidden / (4.0 * n_v * g_l + 0.0001));
    \\    // What its one bounce loses, as `mirrorOf` says.
    \\    vec2 ab = envBrdf(roughness, n_v);
    \\    reflected = reflected * (vec3(1.0) + f0 * (1.0 / max(ab.x + ab.y, 0.05) - 1.0));
    \\    vec3 scattered = (vec3(1.0) - fresnel) * (1.0 - metallic) * albedo;
    \\    vec3 under = scattered * n_l + reflected * (PI * gloss * g_l);
    \\    if (COAT.x <= 0.0) {
    \\        return under;
    \\    }
    \\    // The clear coat over all of it: a mirror of its own, of varnish.
    \\    float coat_a = max(COAT.y, 0.045);
    \\    coat_a = min(coat_a * coat_a + wide, 1.0);
    \\    float coat_a2 = coat_a * coat_a;
    \\    float coat_d = n_h * n_h * (coat_a2 - 1.0) + 1.0;
    \\    float coat_f = (0.04 + 0.96 * pow(1.0 - h_v, 5.0)) * COAT.x;
    \\    float coat = coat_f * coat_a2 / (PI * coat_d * coat_d) * 0.25 / max(h_v * h_v, 0.01);
    \\    return under * (1.0 - coat_f) + vec3(coat * PI * gloss * g_l);
    \\}
    \\
;

const rect_lamp_part =
    \\// A rectangle's light on a surface: what it scatters by how the surface
    \\// sees the rectangle, what it mirrors by how its gloss sees it - the table's
    \\// transform (Heitz et al. 2016) - and as much as `shineGlossed` gives of
    \\// each. A grain draws the lobe out along it. The clear coat sees it through
    \\// a gloss of its own.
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
    \\    float n_v = clamp(dot(n, v), 0.0001, 1.0);
    \\    vec3 flat_v = v - n * dot(n, v);
    \\    float flat_length = length(flat_v);
    \\    vec3 x = flat_length > 0.0001 ? flat_v / flat_length : normalize(cross(n, abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\    vec3 y = cross(n, x);
    \\    float gloss = LIGHT_CONES[at].z;
    \\    vec3 f0 = mix(vec3(FACING.z), albedo, metallic);
    \\    vec2 ab = envBrdf(roughness, n_v);
    \\    vec3 once = f0 * ab.x + vec3(ab.y);
    \\    vec3 off = p - place.xyz;
    \\    vec2 nearest = clamp(vec2(dot(off, right) / sized.y, dot(off, up) / sized.z), vec2(-1.0), vec2(1.0));
    \\    // Far off it is small over the horizon, and how it lies across that hardly
    \\    // counts: what it gives whichever way a surface faces is enough, turned to
    \\    // from the whole sum over a stretch, so no ring shows where one ends.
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
    \\    vec3 scattered = max(vec3(1.0) - once, vec3(0.0)) * (1.0 - metallic) * albedo * rectPicture(at, nearest, 3.0) * seen;
    \\    // Where the mirrored ray meets it, for what colours what it mirrors.
    \\    vec3 mirrored_ray = reflect(-v, n);
    \\    float toward = dot(mirrored_ray, aim);
    \\    float along_ray = toward < -0.0001 ? dot(to, aim) / toward : 0.0;
    \\    vec3 hit = mirrored_ray * max(along_ray, 0.0) - to;
    \\    vec2 mirrored = clamp(vec2(dot(hit, right) / sized.y, dot(hit, up) / sized.z), vec2(-1.0), vec2(1.0));
    \\    vec3 picture = rectPicture(at, mirrored, 4.0 * sqrt(max(roughness, 0.0)));
    \\    vec4 m = rectLobe(roughness, n_v);
    \\    vec3 lobe_x = x * m.x + n * m.y;
    \\    vec3 lobe_y = y * m.z;
    \\    vec3 lobe_z = x * m.w + n;
    \\    // Drawn out along its grain, in the lobe's own space: where its peak, the
    \\    // way it mirrors, stays where it is.
    \\    if (abs(COAT.z) > 0.001 && dot(tangent.xyz, tangent.xyz) > 0.001) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        vec3 b = cross(n, t) * tangent.w;
    \\        vec3 grain = t * cos(COAT.w) + b * sin(COAT.w);
    \\        vec2 g = normalize(vec2(dot(lobe_x, grain), dot(lobe_y, grain)));
    \\        float by_grain = 1.0 / max(1.0 + COAT.z, 0.01) - 1.0;
    \\        float by_against = 1.0 / max(1.0 - COAT.z, 0.01) - 1.0;
    \\        vec3 along_grain = lobe_x * g.x + lobe_y * g.y;
    \\        vec3 against_grain = lobe_y * g.x - lobe_x * g.y;
    \\        lobe_x = lobe_x + along_grain * (g.x * by_grain) - against_grain * (g.y * by_against);
    \\        lobe_y = lobe_y + along_grain * (g.y * by_grain) + against_grain * (g.x * by_against);
    \\    }
    \\    vec3 under = scattered + mirrorOf(roughness, n_v, f0) * picture * (gloss * rectSeen(c0, c1, c2, c3, lobe_x, lobe_y, lobe_z));
    \\    if (COAT.x > 0.0) {
    \\        vec4 coat = rectLobe(COAT.y, n_v);
    \\        float coat_f = (0.04 + 0.96 * pow(1.0 - n_v, 5.0)) * COAT.x;
    \\        float coat_seen = rectSeen(c0, c1, c2, c3, x * coat.x + n * coat.y, y * coat.z, x * coat.w + n);
    \\        under = under * (1.0 - coat_f) + picture * (coat_f * gloss * coat_seen);
    \\    }
    \\    return LIGHT_COLORS[at].rgb * under * rectFade(d, place.w);
    \\}
    \\
;

const around_part =
    \\// What a surface mirrors: the reflection probes' light round it, where
    \\// they hold it - hidden below its own horizon - and the light from
    \\// everywhere, `around`, where they do not.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around, float curve, float m, vec3 albedo) {
    \\    float nv = max(dot(n, v), 0.0);
    \\    vec3 mirror = mirrorOf(roughness, nv, f0);
    \\    vec3 mirrored = mirror * around;
    \\    vec3 r = reflect(-v, n);
    \\    float horizon = clamp(1.0 + dot(r, ng), 0.0, 1.0);
    \\    if (REFLECTION_INFO.x > 0.5) {
    \\        vec4 seen = probesReflect(p, r, roughness, around);
    \\        if (seen.a > 0.0) {
    \\            mirrored = seen.rgb * mirror * (horizon * horizon) + mirrored * (1.0 - seen.a);
    \\        }
    \\    }
    \\    if (COAT.x > 0.0) {
    \\        vec3 coated = around;
    \\        if (REFLECTION_INFO.x > 0.5) {
    \\            vec4 seen = probesReflect(p, r, COAT.y, around);
    \\            coated = seen.rgb + around * (1.0 - seen.a);
    \\        }
    \\        float coat_f = (0.04 + 0.96 * pow(1.0 - nv, 5.0)) * COAT.x;
    \\        mirrored = mirrored * (1.0 - coat_f) + coated * (coat_f * horizon * horizon);
    \\    }
    \\    return mirrored;
    \\}
    \\
    \\// What of the light from everywhere it scatters: what it does not mirror.
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo, float curve) {
    \\    return albedo * (1.0 - m) * (vec3(1.0) - mirrorOf(roughness, max(dot(n, v), 0.0), f0));
    \\}
    \\
;

test "a material mirrors what its IOR says, scaled by its specular" {
    try testing.expectApproxEqAbs(@as(f32, 0.04), dielectricF0(.{}), 1e-4);
    try testing.expectApproxEqAbs(@as(f32, 0), dielectricF0(.{ .specular = 0 }), 1e-6);
    try testing.expectApproxEqAbs(@as(f32, 0.0337), dielectricF0(.{ .ior = 1.45 }), 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 0.08), dielectricF0(.{ .specular = 1 }), 1e-4);
}
