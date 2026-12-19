// SPDX-License-Identifier: MIT OR Apache-2.0

//! Fog in a box: each `FogVolume` the camera sees some of - the eight
//! nearest it - in one uniform block, and what the surfaces' shader does
//! with them: the way from the camera to each pixel of a surface is cut to
//! the box, walked in eight steps, and the fog met on the way - thinner at
//! the box's soft edges, in clumps where it has noise, drifting with its
//! wind - hides the surface behind it, and gives back the light that
//! reaches it in its colour.
//!
//! **Light, not paint.** A volume's `color` is how much of each colour of
//! the light reaching it the fog throws back - its albedo - not a colour it
//! shows on its own: lit by the light from everywhere (the environment's
//! ambient light), and where it scatters by the suns and the lamps, it is
//! never brighter than the light that is there. Black smoke only hides; in
//! a dark room, fog is dark, and what is behind it stays as dark as it was.
//! What it gives off of its own is its `emission`: a glowing gas.
//!
//! Only a surface is seen through it: where nothing is behind the fog, the
//! empty background shows as it is. A room, a corridor, a hollow - what has
//! walls or a floor behind it - is where a fog volume goes.
//!
//! **Lit fog.** A volume that scatters (`FogVolume.scattering`) is lit by
//! the suns where their shadows let them reach it, a step at a time, and
//! more brightly looking toward the sun, as dust throws light on: the
//! shafts under a skylight, through a window. Walked a step about every
//! half a metre, at the same places along the way for every pixel, each
//! reading the sun's shadow over a disc as wide as the step is long: so a
//! shaft's edge is a smooth fall of light, with neither grain nor bands.
//! Where the frames are gathered (temporal antialiasing), a quarter of the
//! steps at most, each pixel's walk starting a different part of a step
//! along each frame: the frames gathered make the steps between, at a
//! quarter of the cost - a surface's shader walks once for every pixel it
//! covers, and far more often where its triangles are small. What includes `shader_part` gives
//! `fogSunlight` first: `sunlit_part`, where the shadows are, or
//! `unlit_part`.

const std = @import("std");
const testing = std.testing;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");

const App = @import("../App.zig");
const Color = @import("../math/color.zig").Color;
const hierarchy = @import("../scene/hierarchy.zig");
const Transform3D = @import("../scene/transform3d.zig").Transform3D;
const FogVolume = @import("render3d_components.zig").FogVolume;
const View3D = @import("view3d.zig").View3D;
const worlds3d = @import("worlds3d.zig");

/// The most a frame holds.
pub const most = 8;
/// The uniform block's slot, in the surfaces' shader and the billboards'.
pub const slot = 7;
/// Seven `vec4`s a volume.
const rows = 7;

/// The volumes, as the shader's `FogVolumes` block says: each its world to
/// its own space - its box from minus one to one - as three rows, the light
/// it gives back of the light from everywhere and gives off, and its
/// density; its knobs; its noise's drift and how much it scatters; and its
/// colour, which the suns' and the lamps' light it scatters takes. And how
/// many there are.
pub const Block = extern struct {
    volumes: [most * rows][4]f32 = @splat(@splat(0)),
    count: [4]f32 = @splat(0),
};

/// The suns' light a scattering volume gives off, for a shader that has
/// their shadows: the `Frame` block's `SUN_DIRECTIONS` and `SUN_COLORS`, and
/// the `Shadows` block with its map. Before `shader_part`.
pub const sunlit_part =
    \\// How lit `q`, in the air, is by sun `which`, on the whole within `reach`
    \\// metres of it: the nearest of its cascades that holds it, read at six
    \\// points over a disc as wide as a step is long, each through its four
    \\// texels - so one step's reading runs into the next's, with no bands.
    \\float fogSunShadow(int which, vec3 q, float reach) {
    \\    vec4 s = SUN_SHADOWS[which];
    \\    if (s.x < 0.0) {
    \\        return 1.0;
    \\    }
    \\    int first = int(s.x + 0.5);
    \\    int count = int(s.y + 0.5);
    \\    float lit = 1.0;
    \\    int found = 0;
    \\    [[dont_unroll]] for (int c = 0; c < 4; c += 1) {
    \\        if (found == 0 && c < count) {
    \\            vec4 at = SHADOW_MATRICES[first + c] * vec4(q, 1.0);
    \\            vec3 here = at.xyz / at.w;
    \\            vec4 rect = SHADOW_RECTS[first + c];
    \\            if (here.x > rect.x && here.y > rect.y && here.x < rect.z && here.y < rect.w && here.z < 1.0) {
    \\                float texels = clamp(reach / max(SHADOW_VIEWS[first + c].z, 0.000001), 1.5, 16.0);
    \\                float sum = 0.0;
    \\                [[dont_unroll]] for (int i = 0; i < 6; i += 1) {
    \\                    vec2 off = spiral(i, 6) * (texels * SHADOW_ATLAS.x);
    \\                    sum = sum + sample_compare(SHADOW_MAP, clamp(here.xy + off, rect.xy, rect.zw), here.z);
    \\                }
    \\                lit = sum / 6.0;
    \\                found = 1;
    \\            }
    \\        }
    \\    }
    \\    return lit;
    \\}
    \\
    \\// The suns' light reaching `q` in the air, on the whole within `reach`
    \\// metres, seen along `dir`: each sun's colour where its shadow lets it
    \\// in, more of it looking toward the sun, as dust throws most light on
    \\// forward.
    \\vec3 fogSunlight(vec3 q, vec3 dir, float reach) {
    \\    vec3 light = vec3(0.0);
    \\    [[dont_unroll]] for (int s = 0; s < 4; s += 1) {
    \\        vec3 c = SUN_COLORS[s].rgb;
    \\        if (c.r + c.g + c.b > 0.0) {
    \\            float facing = dot(dir, SUN_DIRECTIONS[s].xyz);
    \\            float phase = 0.8775 / pow(1.1225 - 0.7 * facing, 1.5);
    \\            light = light + c * (phase * fogSunShadow(s, q, reach));
    \\        }
    \\    }
    \\    return light;
    \\}
    \\
;

/// How much of a lamp's light reaches a point in the air, for a shader with
/// the `Shadows` block and its map, `spiral` and `lampView`: what the
/// froxels' fog and a lit particle both ask.
pub const lamp_shadow_part =
    \\// How much of lamp `at`'s light reaches `q` past its shadow: four readings
    \\// over a disc as wide as `reach` metres, each through its four texels. A
    \\// rectangle's middle sees only a part of what hides it, so its shadow in the
    \\// air spreads across each of its sides by how far what casts it is from `q`,
    \\// as on a surface: what casts it found at a few places, `turn` of a round
    \\// turned about, which the frames gather.
    \\float fogLampShadow(int at, vec3 q, vec3 l, float reach, float turn) {
    \\    vec4 s = LAMP_SHADOWS[at];
    \\    if (s.x < 0.0) {
    \\        return 1.0;
    \\    }
    \\    int view = lampView(at, l);
    \\    vec4 seen = SHADOW_MATRICES[view] * vec4(q, 1.0);
    \\    vec3 here = seen.xyz / seen.w;
    \\    vec4 rect = SHADOW_RECTS[view];
    \\    vec4 info = SHADOW_VIEWS[view];
    \\    vec4 sized = LIGHT_AIR[at];
    \\    if (sized.z > 0.0) {
    \\        mat4 m = SHADOW_MATRICES[view];
    \\        vec3 up = LIGHT_UPS[at].xyz;
    \\        vec4 a = m * vec4(q + cross(LIGHT_AIMS[at].xyz, up) * sized.y, 1.0);
    \\        vec4 b = m * vec4(q + up * sized.z, 1.0);
    \\        float least = seen.w * 0.25;
    \\        vec2 across = a.xy / max(a.w, least) - here.xy;
    \\        vec2 along = b.xy / max(b.w, least) - here.xy;
    \\        float blockers = 0.0;
    \\        float found = 0.0;
    \\        for (int i = 0; i < 4; i = i + 1) {
    \\            vec2 r = spiralTurned(i, 4, turn);
    \\            float depth = sample_level(SHADOW_DEPTH, clamp(here.xy + across * r.x + along * r.y, rect.xy, rect.zw), 0.0).r;
    \\            if (depth < here.z) {
    \\                blockers = blockers + depth;
    \\                found = found + 1.0;
    \\            }
    \\        }
    \\        if (found < 0.5) {
    \\            return 1.0;
    \\        }
    \\        float mean_depth = blockers / found;
    \\        float caster = info.x * info.y / max(info.y - mean_depth * (info.y - info.x), 0.000001);
    \\        float receiver = info.x * info.y / max(info.y - here.z * (info.y - info.x), 0.000001);
    \\        float spread = clamp((receiver - caster) / max(caster, 0.0001), 0.0, 1.0);
    \\        float sum_lit = 0.0;
    \\        for (int i = 0; i < 4; i = i + 1) {
    \\            vec2 r = spiralTurned(i, 4, turn + 0.5);
    \\            sum_lit = sum_lit + sample_compare(SHADOW_MAP, clamp(here.xy + (across * r.x + along * r.y) * spread, rect.xy, rect.zw), here.z);
    \\        }
    \\        return sum_lit * 0.25;
    \\    }
    \\    float texels = clamp(reach / max(info.z * seen.w, 0.000001), 1.0, 8.0);
    \\    float sum = 0.0;
    \\    for (int i = 0; i < 4; i = i + 1) {
    \\        vec2 off = spiral(i, 4) * (texels * SHADOW_ATLAS.x);
    \\        sum = sum + sample_compare(SHADOW_MAP, clamp(here.xy + off, rect.xy, rect.zw), here.z);
    \\    }
    \\    return sum * 0.25;
    \\}
    \\
;

/// Where every pixel's walk reads the middle of its steps, the frames not
/// being gathered. Before `shader_part`.
pub const still_part =
    \\float fogShift(vec3 p) {
    \\    return -1.0;
    \\}
    \\
;

/// For a shader with no shadows - a billboard's, the backdrop's: fog that
/// scatters is lit by nothing there, and every pixel walks the same.
/// Before `shader_part`.
pub const unlit_part =
    \\vec3 fogSunlight(vec3 q, vec3 dir, float reach) {
    \\    return vec3(0.0);
    \\}
    \\
++ still_part;

/// For the surfaces' shader, after `sunlit_part`: where the frames are
/// gathered, each pixel's walk reads a different part of its steps each
/// frame, by the frame's noise (`shadowTurn`). Before `shader_part`.
pub const shifted_part =
    \\// Where along its step a pixel's walk reads, nought to one, moved on
    \\// each frame where the frames are gathered; less than nought where they
    \\// are not and every pixel reads the middle.
    \\float fogShift(vec3 p) {
    \\    return NOISE.x > 0.5 ? shadowTurn(p, 3.0) : -1.0;
    \\}
    \\
;

/// The volumes as a shader reads them: the block, and how thick the fog is
/// at a point - what the pixels' walk below and the froxels' fog both ask.
pub const density_part =
    \\uniform FogVolumes : 7 {
    \\    vec4 FOG_VOLUMES[56];
    \\    vec4 FOG_VOLUME_COUNT;
    \\}
    \\
    \\// A number from nought to one for a point of space.
    \\float fogHash(vec3 p) {
    \\    vec3 q = fract(p * 0.3183099 + vec3(0.71, 0.113, 0.419)) * 17.0;
    \\    return fract(q.x * q.y * q.z * (q.x + q.y + q.z));
    \\}
    \\
    \\// Smooth noise from nought to one: the corners round a point, blended.
    \\float fogNoise(vec3 p) {
    \\    vec3 i = floor(p);
    \\    vec3 f = fract(p);
    \\    vec3 u = f * f * (vec3(3.0) - 2.0 * f);
    \\    float a = mix(fogHash(i), fogHash(i + vec3(1.0, 0.0, 0.0)), u.x);
    \\    float b = mix(fogHash(i + vec3(0.0, 1.0, 0.0)), fogHash(i + vec3(1.0, 1.0, 0.0)), u.x);
    \\    float c = mix(fogHash(i + vec3(0.0, 0.0, 1.0)), fogHash(i + vec3(1.0, 0.0, 1.0)), u.x);
    \\    float d = mix(fogHash(i + vec3(0.0, 1.0, 1.0)), fogHash(i + vec3(1.0, 1.0, 1.0)), u.x);
    \\    return mix(mix(a, b, u.y), mix(c, d, u.y), u.z);
    \\}
    \\
    \\// How thick a volume is at `q`, in its own space from minus one to one:
    \\// whole inside, thinning to nothing over its soft edge (`knobs.x`); a box,
    \\// or a ball for `knobs.w`.
    \\float fogShape(vec3 q, vec4 knobs) {
    \\    float inside = knobs.w > 0.5 ? 1.0 - length(q) : 1.0 - max(abs(q.x), max(abs(q.y), abs(q.z)));
    \\    return clamp(inside / max(knobs.x, 0.0001), 0.0, 1.0);
    \\}
    \\
    \\// How thick volume `v` is at `at` in the world, times its density: how
    \\// much of the light a metre of it there takes.
    \\float fogThickAt(int v, vec3 at) {
    \\    int b = v * 7;
    \\    vec4 r0 = FOG_VOLUMES[b];
    \\    vec4 r1 = FOG_VOLUMES[b + 1];
    \\    vec4 r2 = FOG_VOLUMES[b + 2];
    \\    vec4 knobs = FOG_VOLUMES[b + 4];
    \\    vec3 q = vec3(dot(r0.xyz, at) + r0.w, dot(r1.xyz, at) + r1.w, dot(r2.xyz, at) + r2.w);
    \\    float thick = fogShape(q, knobs);
    \\    if (knobs.z > 0.0 && thick > 0.0) {
    \\        thick = thick * mix(1.0, fogNoise(at * knobs.y + FOG_VOLUMES[b + 5].xyz) * 2.0, knobs.z);
    \\    }
    \\    return thick * FOG_VOLUMES[b + 3].w;
    \\}
    \\
    \\// Every volume's fog at `at`: in `rgb` the light it gives back of the
    \\// light from everywhere and gives off, times how much it takes, in `a`
    \\// how much it takes a metre; and how much of each colour of the suns'
    \\// and lamps' light reaching it it scatters, the same way weighed, in the
    \\// second.
    \\vec4 fogAt(vec3 at) {
    \\    vec4 sum = vec4(0.0);
    \\    for (int v = 0; v < 8; v = v + 1) {
    \\        if (float(v) < FOG_VOLUME_COUNT.x) {
    \\            float taken = fogThickAt(v, at);
    \\            sum = sum + vec4(FOG_VOLUMES[v * 7 + 3].rgb, 1.0) * taken;
    \\        }
    \\    }
    \\    return sum;
    \\}
    \\
    \\vec3 fogScatterAt(vec3 at) {
    \\    vec3 sum = vec3(0.0);
    \\    for (int v = 0; v < 8; v = v + 1) {
    \\        if (float(v) < FOG_VOLUME_COUNT.x && FOG_VOLUMES[v * 7 + 5].w > 0.0) {
    \\            sum = sum + FOG_VOLUMES[v * 7 + 6].rgb * (fogThickAt(v, at) * FOG_VOLUMES[v * 7 + 5].w);
    \\        }
    \\    }
    \\    return sum;
    \\}
    \\
;

/// The shader's part: the block, and what fogs a colour seen at a point.
/// Uses `CAMERA_POSITION` and `CAMERA_FORWARD` of the `Frame` block, and
/// `fogSunlight` and `fogShift` - `sunlit_part` and `shifted_part`, or
/// `unlit_part` - given before it.
pub const shader_part = density_part ++
    \\// A colour seen at `p`, behind the fog volumes on the way to it: each
    \\// walked from where the way enters it to where it leaves, a step's fog
    \\// hiding what is behind it and giving back the light from everywhere -
    \\// and, in one that scatters, the suns' light that reaches the step - in
    \\// its colour, and what it gives off.
    \\vec3 fogVolumes(vec3 color, vec3 p) {
    \\    vec3 eye = CAMERA_POSITION.xyz;
    \\    if (CAMERA_FORWARD.w > 0.5) {
    \\        eye = p - CAMERA_FORWARD.xyz * dot(p - CAMERA_POSITION.xyz, CAMERA_FORWARD.xyz);
    \\    }
    \\    float far = distance(eye, p);
    \\    vec3 result = color;
    \\    float shift = fogShift(p);
    \\    // A step every half a metre where every pixel walks the same; a
    \\    // quarter as many where the frames make the ones between.
    \\    float most = shift < 0.0 ? 64.0 : 16.0;
    \\    float along = shift < 0.0 ? 0.5 : shift;
    \\    for (int v = 0; v < 8; v = v + 1) {
    \\        if (float(v) < FOG_VOLUME_COUNT.x) {
    \\            int b = v * 7;
    \\            vec4 r0 = FOG_VOLUMES[b];
    \\            vec4 r1 = FOG_VOLUMES[b + 1];
    \\            vec4 r2 = FOG_VOLUMES[b + 2];
    \\            vec4 tint = FOG_VOLUMES[b + 3];
    \\            vec4 knobs = FOG_VOLUMES[b + 4];
    \\            vec4 drift = FOG_VOLUMES[b + 5];
    \\            vec3 albedo = FOG_VOLUMES[b + 6].rgb;
    \\            vec3 a = vec3(dot(r0.xyz, eye) + r0.w, dot(r1.xyz, eye) + r1.w, dot(r2.xyz, eye) + r2.w);
    \\            vec3 e = vec3(dot(r0.xyz, p) + r0.w, dot(r1.xyz, p) + r1.w, dot(r2.xyz, p) + r2.w);
    \\            vec3 d = e - a;
    \\            vec3 safe = mix(vec3(0.000001), d, step(vec3(0.000001), abs(d)));
    \\            vec3 t0 = (vec3(-1.0) - a) / safe;
    \\            vec3 t1 = (vec3(1.0) - a) / safe;
    \\            vec3 lo = min(t0, t1);
    \\            vec3 hi = max(t0, t1);
    \\            float enter = max(max(lo.x, max(lo.y, lo.z)), 0.0);
    \\            float leave = min(min(hi.x, min(hi.y, hi.z)), 1.0);
    \\            if (leave > enter) {
    \\                float scatter = drift.w;
    \\                // Lit fog a step every half a metre or so, so the light
    \\                // changes little from one to the next.
    \\                float span = (leave - enter) * far;
    \\                float steps = scatter > 0.0 ? clamp(ceil(span / 0.5), 8.0, most) : 8.0;
    \\                float seg = span / steps;
    \\                // The sun read over the disc a half-metre step would:
    \\                // the frames, not the disc, blur a longer one.
    \\                float reach = (shift < 0.0 ? seg : min(seg, 0.5)) * 0.6;
    \\                vec3 dir = normalize(p - eye);
    \\                float through = 1.0;
    \\                vec3 given = vec3(0.0);
    \\                [[dont_unroll]] for (int i = 0; i < 64; i = i + 1) {
    \\                    if (float(i) < steps) {
    \\                        float t = enter + (leave - enter) * (float(i) + along) / steps;
    \\                        vec3 at = eye + (p - eye) * t;
    \\                        float thick = fogShape(a + d * t, knobs);
    \\                        if (knobs.z > 0.0) {
    \\                            vec3 w = at * knobs.y + drift.xyz;
    \\                            thick = thick * mix(1.0, fogNoise(w) * 2.0, knobs.z);
    \\                        }
    \\                        float kept = exp(-thick * tint.w * seg);
    \\                        vec3 shine = tint.rgb;
    \\                        if (scatter > 0.0 && thick > 0.0) {
    \\                            shine = shine + fogSunlight(at, dir, reach) * (albedo * scatter);
    \\                        }
    \\                        given = given + shine * (through * (1.0 - kept));
    \\                        through = through * kept;
    \\                    }
    \\                }
    \\                result = result * through + given;
    \\            }
    \\        }
    \\    }
    \\    return result;
    \\}
    \\
;

/// A volume the frame keeps, before the nearest are chosen.
const Kept = struct {
    rows: [rows][4]f32,
    distance: f32,

    fn nearer(_: void, a: Kept, b: Kept) bool {
        return a.distance < b.distance;
    }
};

/// The block for what `view` sees through `frustum`: the visible volumes
/// in `world` - the world a `World3D` makes, or the main one for none -
/// nearest the camera first, at most `most`. `seconds` drifts their noise.
pub fn gather(app: *App, view: View3D, frustum: math.Frustum, seconds: f32, worlds: worlds3d.Filter, ambient: [3]f32) !Block {
    var kept: [64]Kept = undefined;
    var count: usize = 0;
    var it = try ecs.Query(.{ Transform3D, FogVolume }).over(&app.world);
    while (it.next()) |chunk| {
        for (chunk.slice(Transform3D), chunk.slice(FogVolume), chunk.entities) |local, fog, entity| {
            if (!(fog.density > 0)) continue;
            if (!worlds.admits(app, entity)) continue;
            if (!app.inherited.of(app.gpa, &app.world, entity).visible) continue;
            const placed = hierarchy.resolve3D(&app.world, &app.snapshots3d, entity, local, app.time.alpha()) orelse continue;
            const half = fog.size.scale(0.5);
            if (!(half.x > 0 and half.y > 0 and half.z > 0)) continue;
            const model = placed.matrix().mul(.fromScale(half));
            const bounds = (math.Aabb{ .min = .splat(-1), .max = .splat(1) }).transformed(model);
            if (frustum.testAabb(bounds) == .outside) continue;
            const volume = rowsOf(fog, model, seconds, ambient) orelse continue;
            const distance = bounds.center().sub(view.position).len();
            if (count < kept.len) {
                kept[count] = .{ .rows = volume, .distance = distance };
                count += 1;
            }
        }
    }
    std.sort.heap(Kept, kept[0..count], {}, Kept.nearer);
    var block: Block = .{};
    const shown = @min(count, most);
    for (kept[0..shown], 0..) |volume, at| @memcpy(block.volumes[at * rows ..][0..rows], &volume.rows);
    block.count = .{ @floatFromInt(shown), 0, 0, 0 };
    return block;
}

/// One volume's rows of the block: its world to its own space, made
/// from `model`, its box's; null where that cannot be undone. `ambient` is
/// the light from everywhere, in linear colour: what the fog gives back of
/// it is worked out here, once a frame.
pub fn rowsOf(fog: FogVolume, model: math.Mat4, seconds: f32, ambient: [3]f32) ?[rows][4]f32 {
    const inverse = model.inverse() orelse return null;
    const albedo = linear(fog.color);
    const emission = linear(fog.emission);
    const scale = if (fog.noise_scale > 0) 1 / fog.noise_scale else 0;
    const strength = if (scale > 0) std.math.clamp(fog.noise_strength, 0, 1) else 0;
    const drift = fog.wind.scale(-seconds * scale);
    var own: [3]f32 = undefined;
    for (&own, albedo, emission, ambient) |*o, a, e, around| o.* = a * around + e;
    return .{
        inverse.row(0).array(),
        inverse.row(1).array(),
        inverse.row(2).array(),
        .{ own[0], own[1], own[2], @max(fog.density, 0) },
        .{ std.math.clamp(fog.edge_fade, 0, 1), scale, strength, if (fog.shape == .ellipsoid) 1 else 0 },
        .{ drift.x, drift.y, drift.z, @max(fog.scattering, 0) },
        .{ albedo[0], albedo[1], albedo[2], 0 },
    };
}

fn linear(c: Color) [3]f32 {
    return .{ toLinear(c.r), toLinear(c.g), toLinear(c.b) };
}

fn toLinear(v: f32) f32 {
    const x = @max(v, 0);
    return if (x <= 0.04045) x / 12.92 else std.math.pow(f32, (x + 0.055) / 1.055, 2.4);
}

test "a volume's rows take the world into its box, from minus one to one" {
    var placed: Transform3D = .at(10, 0, 0);
    placed.scale = .init(2, 1, 1);
    const fog: FogVolume = .{ .size = .init(4, 2, 6), .noise_scale = 2, .noise_strength = 0.5, .wind = .init(1, 0, 0) };
    const model = placed.matrix().mul(.fromScale(fog.size.scale(0.5)));
    const volume = rowsOf(fog, model, 3, @splat(0.2)).?;
    const corner: math.Vec3 = .init(14, 1, 3);
    for (volume[0..3], [_]f32{ 1, 1, 1 }) |row, want| {
        try testing.expectApproxEqAbs(want, row[0] * corner.x + row[1] * corner.y + row[2] * corner.z + row[3], 1e-5);
    }
    // Half the noise's size: a metre a second of wind is half a unit of it.
    try testing.expectApproxEqAbs(@as(f32, -1.5), volume[5][0], 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0.5), volume[4][1], 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0.5), volume[4][2], 1e-5);
    try testing.expectEqual(@as(f32, 1), volume[5][3]);
    var lit = fog;
    lit.scattering = 0.6;
    try testing.expectEqual(@as(f32, 0.6), rowsOf(lit, model, 3, @splat(0.2)).?[5][3]);
}

test "fog gives back the light that reaches it in its colour, and gives off only its emission" {
    const model: math.Mat4 = .identity;
    // Black smoke, lit or not, throws nothing back: it only hides.
    const smoke: FogVolume = .{ .color = .black, .scattering = 0.7 };
    const dark = rowsOf(smoke, model, 0, @splat(1)).?;
    try testing.expectEqual([3]f32{ 0, 0, 0 }, dark[3][0..3].*);
    try testing.expectEqual([3]f32{ 0, 0, 0 }, dark[6][0..3].*);
    // White mist in no light is as dark as the room; in some, it takes it.
    const mist: FogVolume = .{ .color = .white };
    try testing.expectEqual([3]f32{ 0, 0, 0 }, rowsOf(mist, model, 0, @splat(0)).?[3][0..3].*);
    try testing.expectApproxEqAbs(@as(f32, 0.3), rowsOf(mist, model, 0, @splat(0.3)).?[3][0], 1e-6);
    // A glowing gas gives off its emission whatever reaches it.
    const glow: FogVolume = .{ .color = .black, .emission = .white };
    try testing.expectApproxEqAbs(@as(f32, 1), rowsOf(glow, model, 0, @splat(0)).?[3][1], 1e-6);
}
