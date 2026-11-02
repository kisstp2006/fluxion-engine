// SPDX-License-Identifier: BSD-3-Clause

//! What a mesh is drawn with: a surface a `.shader3d` file says, lit by the
//! engine.
//!
//! ```
//! uniform Look : 3 {
//!     float speed = 0.5;
//!     vec4 glow = vec4(1.0, 0.4, 0.1, 1.0);
//! }
//!
//! fragment {
//!     float wave = sin(WORLD_POSITION.y * 4.0 - TIME * speed) * 0.5 + 0.5;
//!     ALBEDO = ALBEDO * (0.5 + 0.5 * wave);
//!     EMISSION = glow.rgb * wave;
//!     ROUGHNESS = 0.3;
//! }
//! ```
//!
//! The file is fluxion-shader's language: its fragment stage, functions,
//! constants, and one uniform block of its own at slot 3, whose fields - and
//! their first values - are what a material gives it in its file's
//! `params`, and an entity drawn with the material may give in their place,
//! as a 2D material's entity does. The fragment stage does not write `target`: it says
//! what the surface is, and the engine lights it. Each of these starts as
//! the material says - its colours, numbers and pictures - and is what the
//! stage leaves it as:
//!
//! | Name | What it is |
//! | --- | --- |
//! | `ALBEDO` | `vec3`: its colour, as light adds up - a picture's colours made linear. |
//! | `ALPHA` | `float`: how solid it is, where the material is see-through or cut. |
//! | `METALLIC` | `float`: nought to one. |
//! | `ROUGHNESS` | `float`: nought, a mirror, to one. |
//! | `EMISSION` | `vec3`: the light it gives off, brighter than white where it is. |
//! | `NORMAL_MAP` | `vec3`: which way the surface faces, as a normal map's colour is: blue straight out. |
//! | `AO` | `float`: how much of the light from everywhere reaches it. |
//!
//! And what it reads:
//!
//! | Name | What it is |
//! | --- | --- |
//! | `UV` | Where on its pictures the pixel is, the material's scale and offset counted. |
//! | `COLOR` | The mesh's corners' colours where the material counts them, and the tint it inherits. |
//! | `WORLD_POSITION`, `WORLD_NORMAL` | Where the pixel is, and which way the mesh faces there. |
//! | `CAMERA_POSITION` | Where it is seen from. |
//! | `TIME` | Seconds since the game started, as the interface's clock. |
//! | `ALBEDO_TEXTURE`, `EMISSION_TEXTURE`, `SURFACE_TEXTURE`, `NORMAL_TEXTURE`, `OCCLUSION_TEXTURE` | The material's pictures; white, or flat, for none. |
//!
//! The engine's part goes after the file, and what it does at the start and
//! the end of the fragment stage is written on the lines of its braces, so a
//! line a message names is the file's own. The engine's own shader is this
//! with a fragment stage that changes nothing.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const math = @import("fluxion_math");
const rhi = @import("fluxion_rhi");
const shader = @import("fluxion_shader");

const material = @import("material.zig");
const mesh = @import("mesh.zig");
const shadows3d = @import("shadows3d.zig");
const area_lobes = @import("area_lobes.zig");
const fog_volumes = @import("fog_volumes.zig");
const sky = @import("sky.zig");
const decals = @import("decals.zig");
const smooth_parts = @import("fluxion_smooth").parts;
const shadow_moments = @import("shadow_moments.zig");
const froxel_fog = @import("froxel_fog.zig");
const Material3DData = @import("render3d_components.zig").Material3DData;

const log = std.log.scoped(.fluxion_engine);

/// What a 3D shader's file ends in.
pub const extension = ".shader3d";

/// The file's own numbers are the block at this slot.
pub const params_slot = 3;
/// Every shadow's numbers, `shadows3d.Shadows`, are the block at this slot,
/// and the atlas is read at these two: compared with, and as it is.
pub const shadows_slot = 4;
pub const shadow_map_slot = 5;
pub const shadow_depth_slot = 6;
/// How many textures a 3D shader reads: the material's five, the shadow
/// atlas twice, the lights' cookies, the lightmap, the sky's noise, the
/// screen's occlusion, the lightmap's baked shadow of the sun, the
/// reflection probes' atlas, the probe volume's light and distances, and
/// the fog in froxels (`froxel_fog.slot`).
pub const texture_count = 16;
pub const cookie_slot = 7;
/// How many texels across a light's cookie is in the atlas.
pub const cookie_tile = 256;
/// The light from everywhere baked for a frame: the lightmap at this slot,
/// and the probes' samples, `Probes`, the block at this one.
pub const lightmap_slot = 8;
pub const probes_slot = 5;
/// The sky's noise, which the clouds' shadow is read from: `render/sky.zig`.
pub const sky_noise_slot = 9;
/// How much of the light from everywhere reaches each pixel of the screen,
/// worked out from the geometry pass: `render/post3d.zig`'s occlusion.
pub const screen_ao_slot = 10;
/// How much of the first sun's light reaches each texel of the lightmap,
/// baked: `render/lightmaps.zig`.
pub const lightmap_sun_slot = 11;
/// What smooth surfaces reflect: the reflection probes' numbers are the
/// block at this slot, their atlas the texture at this one. See
/// `render/reflection_probes.zig`.
pub const reflections_slot = 9;
pub const reflection_atlas_slot = 12;
/// The light from everywhere of a probe volume: its numbers the block at
/// this slot, its light and its distances the textures at these. See
/// `render/probe_volumes.zig`.
pub const volume_slot = 10;
pub const volume_light_slot = 13;
pub const volume_depth_slot = 14;
/// For a mesh a skeleton bends: its bones, `Skin`, are the block at this
/// slot, and each vertex's bones and weights are a third vertex buffer.
pub const skin_slot = 6;
/// The bones as they were last frame, for the motion pass's skinned
/// variant: as `skin_slot`'s.
pub const previous_skin_slot = 11;

/// What a skinned mesh is bent by, as the shader's `Skin` block says: each
/// bone's place now times its inverse bind matrix, as the first three rows
/// of that matrix - three `vec4`s a bone, `mesh.max_bones` of them.
pub const Skin = extern struct {
    bones: [mesh.max_bones * 3][4]f32,
};

/// The most probe samples a frame holds: one each for the meshes that move
/// through a lightmap's probes, nearest the camera first.
pub const most_probe_samples = 256;

/// The most suns a frame is lit by.
pub const most_suns = 4;
/// The most lamps - point and spot lights - a frame holds, and the most
/// one mesh is lit by.
pub const most_lamps = 64;
pub const lamps_per_mesh = 8;

/// What every draw of a frame tells the shader, as its `Frame` block says.
pub const Frame = extern struct {
    view_projection: math.Mat4,
    camera_position: [4]f32,
    /// The way the camera looks, and one in `w` for an orthographic one:
    /// then every pixel is seen from that way.
    camera_forward: [4]f32,
    /// Toward each sun; nought for none.
    sun_directions: [most_suns][4]f32,
    /// Each sun's colour times its energy.
    sun_colors: [most_suns][4]f32,
    ambient: [4]f32,
    /// The fog's colour, and in `w` how thick it is everywhere.
    fog_color: [4]f32,
    /// The height under which it thickens, how much thicker a unit lower,
    /// and one where there is fog.
    fog_height: [4]f32,
    /// The picture's width and height, in pixels.
    screen: [4]f32,
    time: f32,
    /// How far toward a light a shadow is looked for from: nought, or the
    /// camera's `front_shadow_reach` for what is drawn on its front layers.
    shadow_reach: f32 = 0,
    /// One for what is drawn on the camera's front layers: the screen's
    /// occlusion is the world's behind it, and not read.
    front_layer: f32 = 0,
    /// How much the screen's occlusion darkens the light from everywhere:
    /// nought for none.
    ao_strength: f32 = 0,
    /// The sky's clouds, as `sky.cloudsOf` says them: nought for none.
    clouds: [4]f32 = @splat(0),
    cloud_shape: [4]f32 = @splat(0),
    /// How much of the screen's occlusion darkens the lights' own light.
    ao_light: f32 = 0,
    /// What the surfaces show in place of their light: see
    /// `render/debug3d.zig`. Nought for their light.
    debug_view: f32 = 0,
    /// The light from everywhere times this: nought where a debug view
    /// turned it off.
    indirect: f32 = 1,
    ao_light_pad: f32 = 0,
    /// Last frame's view and projection, its jitter left out: what a point
    /// is taken back through to where it was drawn then. See
    /// `render/smoothing.zig`.
    previous_view_projection: math.Mat4 = .identity,
    /// Where this frame's picture is moved within its pixels, on the screen
    /// from minus one to one in `x` and `y`, and in pixels in `z` and `w`:
    /// nought, unmoved. See `Smoothing.jitter`.
    jitter: [4]f32 = @splat(0),
    /// One in `x` where the frame is gathered over frames - temporal
    /// antialiasing - and the frame's number in `y`, from nought to 4095:
    /// what turns a soft shadow's readings at each pixel, a little
    /// differently each frame. In `z`, how many levels finer a surface's
    /// pictures are read than its pixels choose: below nought where the
    /// world is drawn smaller than the picture and gathered up to it.
    noise: [4]f32 = @splat(0),
    /// One in `x` where the fog volumes are read from the froxels - see
    /// `render/froxel_fog.zig` - where the grid begins, the log of where
    /// it ends over that, and its slices.
    fog_grid: [4]f32 = @splat(0),
};

/// What a material tells the shader, per draw, as its `Material` block says.
pub const Look = extern struct {
    /// Linear, as light adds up.
    albedo_color: [4]f32,
    /// Its energy counted in.
    emission_color: [4]f32,
    /// The pictures' scale, then their offset.
    uv_place: [4]f32,
    /// Metallic, roughness, the normal map's strength and the occlusion's.
    surface: [4]f32,
    /// One where it is unshaded, one where its corners' colours count, the
    /// alpha under which nothing is drawn, and one where its normal map is
    /// read.
    feel: [4]f32,
    /// One where its back is lit as a side of its own: a material that
    /// does not cull its back; one where it is laid over what is behind
    /// it by its alpha - a solid one covers what it is drawn over whatever
    /// its picture's alpha: a world drawn over a skybox; and how much light
    /// it mirrors face on where it is not metal.
    facing: [4]f32,
    /// How strong its clear coat is, and how rough; how far its gloss is
    /// drawn out along its grain, and how far that grain is turned.
    coat: [4]f32,
};

/// Every lamp of a frame, as the `Lights` block says.
pub const Lights = extern struct {
    /// Where each is, and its range.
    places: [most_lamps][4]f32,
    /// Its colour times its energy, and how it fades with distance.
    colors: [most_lamps][4]f32,
    /// The way it shines, and the cosine of the edge of its cone; -2 for a
    /// point light.
    aims: [most_lamps][4]f32,
    /// How its light fades toward the edge of its cone.
    cones: [most_lamps][4]f32,
    /// A spot light's up - its cookie's top - and how wide its cone is: the
    /// tangent of half of it.
    ups: [most_lamps][4]f32,
    /// Where its cookie is in the cookie atlas: across and down from where,
    /// and how far for the whole picture; nought across for none.
    cookies: [most_lamps][4]f32,
    /// How much of its light the air throws back a metre, in its first
    /// number: `volumetric`, for the froxels; then how wide it is: a ball's
    /// radius and nought, or a rectangle's half across and half up.
    air: [most_lamps][4]f32,
    /// How the gloss sees a rectangle: see `area_lobes.zig`.
    lobes: [area_lobes.side * area_lobes.side][4]f32,
};

/// One mesh drawn: read by the shader per instance.
pub const Instance = extern struct {
    /// Its own space to the world's, column by column. The shader turns its
    /// normals by the inverse of this turned over, worked out from it.
    model: [4][4]f32,
    /// What it inherits, linear.
    tint: [4]f32,
    /// The lamps it is lit by, by their place in `Lights`; -1 for none.
    lights: [2][4]f32,
    /// Where its light from everywhere comes from: with `x` above nought,
    /// the lightmap, at its lightmap UVs times `x` and `y` and moved by `z`
    /// and `w`; with `x` below nought, probe sample `-x - 1` of `Probes`;
    /// with nought, the environment's ambient light.
    gi: [4]f32 = @splat(0),
};

/// The probes' light for the meshes that move through them, as the
/// `Probes` block says: three numbers a colour, how bright a surface facing
/// each way is, `c0 + c1 x + c2 y + c3 z` of the way it faces.
pub const Probes = extern struct {
    /// Each sample's red, green and blue, one after another.
    samples: [most_probe_samples * 3][4]f32,
    /// What everything baked is multiplied by, in `x`; in `y`, whether the
    /// lightmap holds the first sun's shadow; in `z`, whether that shadow is
    /// the bake's alone, what moves taking it from the probes.
    energy: [4]f32,
};

/// The fields of the `Shadows` block, `shadows3d.Shadows`: what a pass
/// that reads the shadows' atlas declares, at a slot of its own.
pub const shadows_fields =
    \\    mat4 SHADOW_MATRICES[128];
    \\    vec4 SHADOW_RECTS[128];
    \\    vec4 SHADOW_VIEWS[128];
    \\    vec4 LAMP_SHADOWS[64];
    \\    vec4 LAMP_SOFTNESS[64];
    \\    vec4 SUN_SHADOWS[4];
    \\    vec4 SUN_SPLITS[4];
    \\    vec4 SUN_SOFTNESS[4];
    \\    vec4 SHADOW_ATLAS;
    \\
;

/// The `Frame` block, as the engine writes it (`Frame`): what every 3D pass of a frame reads of the camera, the suns and the frame.
pub const frame_block =
    \\uniform Frame : 0 {
    \\    mat4 VIEW_PROJECTION;
    \\    // Where it is seen from.
    \\    vec4 CAMERA_POSITION;
    \\    vec4 CAMERA_FORWARD;
    \\    vec4 SUN_DIRECTIONS[4];
    \\    vec4 SUN_COLORS[4];
    \\    vec4 AMBIENT;
    \\    vec4 FOG_COLOR;
    \\    vec4 FOG_HEIGHT;
    \\    vec4 SCREEN;
    \\    // Seconds since the game started.
    \\    float TIME;
    \\    // How far toward a light a shadow is looked for from, in metres.
    \\    float SHADOW_REACH;
    \\    // One on the camera's front layers.
    \\    float FRONT_LAYER;
    \\    // How much the screen's occlusion darkens the light from everywhere.
    \\    float AO_STRENGTH;
    \\    // The sky's clouds: their coverage, thickness and heights; their
    \\    // size, where the wind has taken them, and how dark their shadow is.
    \\    vec4 CLOUDS;
    \\    vec4 CLOUD_SHAPE;
    \\    // How much of the screen's occlusion darkens the lights' own light.
    \\    float AO_LIGHT;
    \\    float DEBUG_VIEW;
    \\    float INDIRECT;
    \\    // Last frame's view and projection, without its jitter; this frame's
    \\    // jitter, on the screen from minus one to one, and in pixels.
    \\    mat4 PREVIOUS_VIEW_PROJECTION;
    \\    vec4 JITTER;
    \\    // One in `x` where the frame is gathered over frames; the frame's
    \\    // number in `y`; in `z`, the bias of the surface's pictures' level.
    \\    vec4 NOISE;
    \\    // One in `x` where the fog volumes are read from the froxels; where
    \\    // they begin, the log of where they end over that, and their slices.
    \\    vec4 FOG_GRID;
    \\}
    \\
;

/// The `Lights` block: every lamp kept for the frame.
pub const lights_block =
    \\uniform Lights : 2 {
    \\    vec4 LIGHT_PLACES[64];
    \\    vec4 LIGHT_COLORS[64];
    \\    vec4 LIGHT_AIMS[64];
    \\    vec4 LIGHT_CONES[64];
    \\    vec4 LIGHT_UPS[64];
    \\    vec4 LIGHT_COOKIES[64];
    \\    vec4 LIGHT_AIR[64];
    \\
++ std.fmt.comptimePrint("    vec4 LIGHT_LOBES[{d}];\n", .{area_lobes.side * area_lobes.side}) ++
    \\}
    \\
;

/// `toLinear`: a picture's colour as light adds up.
pub const color_part =
    \\// A picture's colour, as light adds up.
    \\vec3 toLinear(vec3 c) {
    \\    vec3 x = max(c, vec3(0.0));
    \\    vec3 low = x / 12.92;
    \\    vec3 high = pow((x + vec3(0.055)) / 1.055, vec3(2.4));
    \\    return mix(low, high, step(vec3(0.04045), x));
    \\}
    \\
;

/// Points spread evenly over a disc, the same for every pixel or turned:
/// what a soft shadow is read at.
pub const spiral_part =
    \\// The `i`th of `count` points spread evenly over a disc one across: the
    \\// same places for every pixel, so a soft edge is smooth, not grainy.
    \\vec2 spiral(int i, int count) {
    \\    return spiralTurned(i, count, 0.0);
    \\}
    \\
    \\// The same, turned `turn` of the way round.
    \\vec2 spiralTurned(int i, int count, float turn) {
    \\    float r = sqrt((float(i) + 0.5) / float(count));
    \\    float a = float(i) * 2.39996323 + turn * 6.2831853;
    \\    return vec2(cos(a), sin(a)) * r;
    \\}
    \\
;

/// Where a lamp's light reaches and which of its shadow's views looks at a
/// point: what the surfaces' `lamp` and the froxels' fog both ask. Wants
/// `toLinear`, the `Lights` and `Shadows` blocks and `COOKIE_ATLAS`.
/// How a rectangle is seen from a point: what `lamp_part` and the probe
/// volumes' relighting both read.
pub const rect_part =
    \\// What an edge of a polygon, from `a` to `b` round the sphere, adds to what
    \\// the polygon gives a surface: Hill and Heitz's fit to its arc over its sine,
    \\// over two pi, as a sum over a whole hemisphere is one.
    \\vec3 edgeFlow(vec3 a, vec3 b) {
    \\    float x = dot(a, b);
    \\    float y = abs(x);
    \\    float top = 0.8543985 + (0.4965155 + 0.0145206 * y) * y;
    \\    float under = 3.4175940 + (4.1616724 + y) * y;
    \\    float v = top / under;
    \\    float part = x > 0.0 ? v : 0.5 / sqrt(max(1.0 - x * x, 0.0000001)) - v;
    \\    return cross(a, b) * part;
    \\}
    \\
    \\// How a rectangle lights what is here, `to` its middle and half of it
    \\// `across` and `along`: a way pointing at the light it gives, whose length
    \\// is the share of a whole sky of it a surface facing that way gets. Far from
    \\// it, what a disc of its area gives, which is as near and takes no sum.
    \\vec3 rectFlow(vec3 to, vec3 across, vec3 along) {
    \\    float far = dot(to, to);
    \\    if (far > 16.0 * (dot(across, across) + dot(along, along))) {
    \\        vec3 facing = cross(across, along) * 1.27323954;
    \\        return to * (abs(dot(to, facing)) / (far * (far + length(facing))));
    \\    }
    \\    vec3 a = normalize(to - across - along);
    \\    vec3 b = normalize(to + across - along);
    \\    vec3 c = normalize(to + across + along);
    \\    vec3 d = normalize(to - across + along);
    \\    return edgeFlow(a, b) + edgeFlow(b, c) + edgeFlow(c, d) + edgeFlow(d, a);
    \\}
    \\
;

pub const lamp_part = rect_part ++ std.fmt.comptimePrint("const float RECT_PICTURE = {d}.0;\n\n", .{cookie_tile}) ++
    \\// Which of lamp `at`'s shadow views looks at a point `l` from the lamp's
    \\// way: a spot light's one, the side of a point light's cube it is on.
    \\int lampView(int at, vec3 l) {
    \\    vec4 s = LAMP_SHADOWS[at];
    \\    int view = int(s.x + 0.5);
    \\    if (s.y > 1.5) {
    \\        vec3 a = abs(l);
    \\        if (a.x >= a.y && a.x >= a.z) {
    \\            if (l.x > 0.0) {
    \\                view = view + 1;
    \\            }
    \\        } else {
    \\            if (a.y >= a.z) {
    \\                view = view + 2;
    \\                if (l.y > 0.0) {
    \\                    view = view + 1;
    \\                }
    \\            } else {
    \\                view = view + 4;
    \\                if (l.z > 0.0) {
    \\                    view = view + 1;
    \\                }
    \\            }
    \\        }
    \\    }
    \\    return view;
    \\}
    \\
    \\// What a rectangle's light is at its point `at` half-way across and up, from
    \\// minus one to one, by its cookie: blurred by `level`, of `RECT_PICTURE`
    \\// texels across.
    \\vec3 rectPicture(int at, vec2 on, float level) {
    \\    vec4 cookie = LIGHT_COOKIES[at];
    \\    if (cookie.z <= 0.0) {
    \\        return vec3(1.0);
    \\    }
    \\    float edge = 0.5 * exp2(level) / RECT_PICTURE;
    \\    vec2 uv = clamp(vec2(0.5 + 0.5 * on.x, 0.5 - 0.5 * on.y), vec2(edge), vec2(1.0 - edge));
    \\    return toLinear(sample_level(COOKIE_ATLAS, cookie.xy + uv * cookie.zw, level).rgb);
    \\}
    \\
    \\// How much of a rectangle's light is left `d` from it: it falls with the
    \\// distance by itself, and is cut off smoothly toward its range.
    \\float rectFade(float d, float range) {
    \\    float near = d / range;
    \\    near = near * near;
    \\    near = max(1.0 - near * near, 0.0);
    \\    return near * near;
    \\}
    \\
    \\// A rectangle's light arriving at `p`: what the rectangle gives it, whichever
    \\// way a surface there faces - nothing behind it.
    \\vec4 rectArriving(int at, vec3 p, vec3 to, float d) {
    \\    vec3 aim = LIGHT_AIMS[at].xyz;
    \\    if (dot(to, aim) >= 0.0) {
    \\        return vec4(0.0);
    \\    }
    \\    vec4 sized = LIGHT_AIR[at];
    \\    vec3 up = LIGHT_UPS[at].xyz;
    \\    vec3 right = cross(aim, up);
    \\    vec3 off = p - LIGHT_PLACES[at].xyz;
    \\    vec2 nearest = clamp(vec2(dot(off, right) / sized.y, dot(off, up) / sized.z), vec2(-1.0), vec2(1.0));
    \\    float flow = length(rectFlow(to, right * sized.y, up * sized.z));
    \\    return vec4(LIGHT_COLORS[at].rgb * rectPicture(at, nearest, 3.0) * (flow * rectFade(d, LIGHT_PLACES[at].w)), d);
    \\}
    \\
    \\// Lamp `at`'s light arriving at `p`, before a surface takes any or a
    \\// shadow stops it: its colour as far as it reaches, its cone lets it
    \\// and its cookie colours it, and in `w` how far away the lamp is. None
    \\// beyond its range.
    \\vec4 lampArriving(int at, vec3 p) {
    \\    vec4 place = LIGHT_PLACES[at];
    \\    vec3 to = place.xyz - p;
    \\    float d = length(to);
    \\    if (d >= place.w) {
    \\        return vec4(0.0);
    \\    }
    \\    if (LIGHT_AIR[at].z > 0.0) {
    \\        return rectArriving(at, p, to, d);
    \\    }
    \\    vec3 l = to / max(d, 0.0001);
    \\    vec4 color = LIGHT_COLORS[at];
    \\    vec4 cone = LIGHT_CONES[at];
    \\    float fade = 0.0;
    \\    if (cone.y > 0.5) {
    \\        // With the distance, cut off smoothly toward the range, and
    \\        // counted from no nearer than its edge: `cone.w`.
    \\        float near = d / place.w;
    \\        near = near * near;
    \\        near = max(1.0 - near * near, 0.0);
    \\        fade = near * near * pow(max(d, cone.w), -color.w);
    \\    } else {
    \\        fade = pow(max(1.0 - d / place.w, 0.0), color.w);
    \\    }
    \\    vec4 aim = LIGHT_AIMS[at];
    \\    if (aim.w > -1.5) {
    \\        if (cone.y > 0.5) {
    \\            float rim = max((1.0 - max(dot(-l, aim.xyz), aim.w)) / max(1.0 - aim.w, 0.0001), 0.0001);
    \\            fade = fade * (1.0 - pow(rim, cone.x));
    \\        } else {
    \\            float t = clamp((dot(-l, aim.xyz) - aim.w) / max(1.0 - aim.w, 0.0001), 0.0, 1.0);
    \\            fade = fade * pow(t, cone.x);
    \\        }
    \\    }
    \\    vec4 cookie = LIGHT_COOKIES[at];
    \\    if (cookie.z > 0.0) {
    \\        // Where in its picture `p` is, the top toward its up: across the
    \\        // cone for a spot light, all the way round for a point light.
    \\        vec4 up = LIGHT_UPS[at];
    \\        vec3 off = p - place.xyz;
    \\        vec3 right = cross(aim.xyz, up.xyz);
    \\        vec2 uv = vec2(0.5);
    \\        if (aim.w > -1.5) {
    \\            float along = max(dot(off, aim.xyz), 0.0001) * up.w;
    \\            uv = vec2(0.5 + 0.5 * dot(off, right) / along, 0.5 - 0.5 * dot(off, up.xyz) / along);
    \\        } else {
    \\            uv = vec2(0.5 + atan2(dot(-l, right), dot(-l, aim.xyz)) / 6.2831853, acos(clamp(dot(-l, up.xyz), -1.0, 1.0)) / 3.14159265);
    \\        }
    \\        uv = clamp(uv, vec2(0.002), vec2(0.998));
    \\        color = vec4(color.rgb * toLinear(sample_level(COOKIE_ATLAS, cookie.xy + uv * cookie.zw, 0.0).rgb), color.w);
    \\    }
    \\    return vec4(color.rgb * fade, d);
    \\}
    \\
;

const engine_part = engine_head ++ sky.cloud_part ++ fog_volumes.sunlit_part ++ fog_volumes.shifted_part ++ fog_volumes.shader_part ++ froxel_fog.shader_part ++ decals.shader_part ++ engine_tail;

const engine_head =
    \\// The engine's part: what a 3D shader's file reads, and the vertex stage.
    \\
    \\attribute vec3 VERTEX_POSITION : 0;
    \\attribute vec3 VERTEX_NORMAL : 1;
    \\attribute vec2 VERTEX_UV : 2;
    \\attribute vec4 VERTEX_COLOR : 3;
    \\attribute vec4 VERTEX_TANGENT : 4;
    \\attribute vec2 VERTEX_UV2 : 5;
    \\attribute vec4 MODEL_0 : 6;
    \\attribute vec4 MODEL_1 : 7;
    \\attribute vec4 MODEL_2 : 8;
    \\attribute vec4 MODEL_3 : 9;
    \\attribute vec4 TINT : 10;
    \\attribute vec4 LIGHTS_0 : 11;
    \\attribute vec4 LIGHTS_1 : 12;
    \\attribute vec4 GI : 13;
    \\
    \\// Where the pixel is, in the world.
    \\varying vec3 WORLD_POSITION;
    \\// Which way the mesh faces there, in the world.
    \\varying vec3 WORLD_NORMAL;
    \\varying vec4 WORLD_TANGENT;
    \\// Where on its pictures the pixel is.
    \\varying vec2 UV;
    \\// The mesh's corners' colours, where its material counts them, times its tint.
    \\varying vec4 COLOR;
    \\varying vec4 LIGHT_LIST_0;
    \\varying vec4 LIGHT_LIST_1;
    \\// Where on the lightmap, or which probe sample, and which of the two.
    \\varying vec4 GI_AT;
    \\
++ frame_block ++
    \\uniform Material : 1 {
    \\    vec4 ALBEDO_COLOR;
    \\    vec4 EMISSION_COLOR;
    \\    vec4 UV_PLACE;
    \\    vec4 SURFACE;
    \\    vec4 FEEL;
    \\    vec4 FACING;
    \\    vec4 COAT;
    \\}
    \\
++ lights_block ++
    \\uniform Shadows : 4 {
++ shadows_fields ++
    \\}
    \\
    \\uniform Probes : 5 {
    \\    vec4 PROBE_SAMPLES[768];
    \\    vec4 GI_ENERGY;
    \\}
    \\
    \\// The material's picture.
    \\texture2d ALBEDO_TEXTURE : 0;
    \\// The light the material gives off, as a picture.
    \\texture2d EMISSION_TEXTURE : 1;
    \\// How metal the material is in its blue, how rough in its green.
    \\texture2d SURFACE_TEXTURE : 2;
    \\// Which way the material faces, as a normal map: blue straight out.
    \\texture2d NORMAL_TEXTURE : 3;
    \\// How much light from everywhere reaches the material, in its red.
    \\texture2d OCCLUSION_TEXTURE : 4;
    \\// Every shadow's depth, compared with.
    \\texture2d_shadow SHADOW_MAP : 5;
    \\// The same, read as it is: how near its light what casts a shadow is.
    \\texture2d SHADOW_DEPTH : 6;
    \\// The lights' cookies.
    \\texture2d COOKIE_ATLAS : 7;
    \\// The light from everywhere, baked.
    \\texture2d LIGHTMAP : 8;
    \\// The sky's noise: where its clouds are.
    \\texture2d SKY_NOISE : 9;
    \\// How much of the light from everywhere reaches each pixel.
    \\texture2d SCREEN_AO : 10;
    \\// How much of the first sun's light reaches the lightmap's texels, baked.
    \\texture2d LIGHTMAP_SUN : 11;
    \\// The reflection probes round what is drawn: how many, one over their
    \\// atlas's width and height, and whether its rows are stored bottom
    \\// first, as drawn into on such a device; four `vec4`s each - the low
    \\// corner of its box and how far in it fades, the high corner and its
    \\// strength, where it saw from and whether it bends reflections to its
    \\// box, and where its block is in the atlas, how lit it was where it
    \\// saw from and its sharpest square's side.
    \\uniform Reflections : 9 {
    \\    vec4 REFLECTION_INFO;
    \\    vec4 REFLECTION_PROBES[32];
    \\}
    \\texture2d REFLECTION_ATLAS : 12;
    \\// The probe volume the surfaces are in: where its first probe is and
    \\// how far apart they are; how many each way and whether one is read;
    \\// its strength, whether it is read over the lightmap - realtime - and
    \\// one over its pictures' widths; one over their heights.
    \\uniform Volume : 10 {
    \\    vec4 VOLUME_ORIGIN;
    \\    vec4 VOLUME_COUNTS;
    \\    vec4 VOLUME_KNOBS;
    \\    vec4 VOLUME_SIZES;
    \\}
    \\texture2d VOLUME_LIGHT : 13;
    \\texture2d VOLUME_DEPTH : 14;
    \\
    \\const float PI = 3.14159265;
    \\
++ color_part ++
    \\// The light that leaves a surface toward the eye, of one that comes
    \\// from `l`, a unit of it: what it scatters, and what it reflects.
    \\// Karis's fit, for phones, of the split sum's second half: what of the
    \\// light round it a surface of `roughness` reflects seen at `nv`, as a
    \\// scale of its colour at a glance and what is added to it.
    \\vec2 envBrdf(float roughness, float nv) {
    \\    vec4 r = vec4(-1.0, -0.0275, -0.572, 0.022) * roughness + vec4(1.0, 0.0425, 1.04, -0.04);
    \\    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    \\    return vec2(-1.04, 1.04) * a004 + vec2(r.z, r.w);
    \\}
    \\
    \\vec3 shine(vec3 n, vec3 v, vec3 l, vec3 albedo, float metallic, float roughness, vec4 tangent) {
    \\    return shineGlossed(n, v, l, l, albedo, metallic, roughness, 1.0, 0.0, tangent);
    \\}
    \\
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
    \\// `shine` with what its light is: `l` the way it comes for what it
    \\// scatters and `shines` for what it mirrors, a wide lamp's nearest point
    \\// to the mirrored ray; its gloss times `gloss`, a lamp's `specular`; and
    \\// `wide` more spread, which a wide lamp's gloss has, its peak as much lower.
    \\vec3 shineGlossed(vec3 n, vec3 v, vec3 l, vec3 shines, vec3 albedo, float metallic, float roughness, float gloss, float wide, vec4 tangent) {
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
++ lamp_part ++ smooth_parts.noise ++
    \\// How far from its light a depth seen in a shadow view is: `info` is the
    \\// view's near, far, texel and whether it is seen in perspective.
    \\float shadowDistance(vec4 info, float depth) {
    \\    if (info.w > 0.5) {
    \\        return info.x * info.y / max(info.y - depth * (info.y - info.x), 0.000001);
    \\    }
    \\    return info.x + depth * (info.y - info.x);
    \\}
    \\
++ spiral_part ++
    \\// How far round a soft shadow's readings are turned at `p`, from nought
    \\// to one, `salt` telling one use from another. Where the frame is
    \\// gathered over frames, interleaved gradient noise at the pixel `p` is
    \\// seen at, moved on each frame: each pixel's readings unlike its
    \\// neighbours' and last frame's, so a few of them, gathered, are as
    \\// smooth as many. Otherwise nought: the same places for every pixel.
    \\float shadowTurn(vec3 p, float salt) {
    \\    if (NOISE.x < 0.5) {
    \\        return 0.0;
    \\    }
    \\    vec4 c = VIEW_PROJECTION * vec4(p, 1.0);
    \\    vec2 pixel = floor((c.xy / max(abs(c.w), 0.000001) * 0.5 + vec2(0.5)) * SCREEN.xy);
    \\    return smoothIgn(pixel + vec2(salt * 37.0, salt * 17.0), NOISE.y);
    \\}
    \\
++ shadow_moments.shader_part ++
    \\// How lit `p`, on a surface facing `ng`, is in shadow view `view` of a
    \\// light that is `l` from it: one where nothing nearer the light stands
    \\// between, nought where something does. `how` is the light's bias toward
    \\// it and along the surface, in texels, its blur in texels, and its size;
    \\// `axes` the ways a reading round the point goes, across and up: one and none
    \\// for a round light, as a rectangle's sides are seen for one.
    \\//
    \\// A reading beside the point is compared with the depth the surface
    \\// itself has there - its plane, followed across the shadow's picture -
    \\// not the point's own: so a surface leaning from the light does not
    \\// shadow itself however wide the filter, and the push that keeps it out
    \\// of its own shadow can be small, which is what lets no light in at the
    \\// foot of a wall.
    \\float shadowOf(int view, vec3 p, vec3 ng, vec3 l, vec4 how, vec4 axes) {
    \\    vec4 info = SHADOW_VIEWS[view];
    \\    mat4 m = SHADOW_MATRICES[view];
    \\    vec4 seen = m * vec4(p, 1.0);
    \\    float texel = info.z * mix(1.0, seen.w, info.w);
    \\    // Pushed off the surface, out of its own shadow: away from it on the
    \\    // side it faces - toward the light only for a surface of two sides,
    \\    // lit from behind. One of one side turned from the light is pushed
    \\    // further into its shadow, not through itself into the light. The
    \\    // push is as large as the light falls aslant: none where it falls
    \\    // straight on.
    \\    vec3 side = ng;
    \\    if (FACING.x > 0.5 && dot(ng, l) < 0.0) {
    \\        side = -ng;
    \\    }
    \\    float straight = clamp(dot(side, l), 0.0, 1.0);
    \\    float aslant = sqrt(1.0 - straight * straight);
    \\    vec3 from = p + side * (how.y * texel * aslant) + l * (how.x * texel + SHADOW_REACH);
    \\    vec4 at = m * vec4(from, 1.0);
    \\    vec3 here = at.xyz / at.w;
    \\    // How the surface's depth changes across the picture: its plane through
    \\    // the point, as the view's matrix sees it - for a sun's view worked out
    \\    // from the matrix, for a lamp's from two short steps along the surface
    \\    // seen through it, as a perspective keeps a plane a plane.
    \\    vec2 lean = vec2(0.0);
    \\    if (info.w > 0.5) {
    \\        vec3 t1 = normalize(cross(side, abs(side.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
    \\        vec3 t2 = cross(side, t1);
    \\        vec4 s1 = m * vec4(from + t1 * (texel * 4.0), 1.0);
    \\        vec4 s2 = m * vec4(from + t2 * (texel * 4.0), 1.0);
    \\        vec3 d1 = s1.xyz / s1.w - here;
    \\        vec3 d2 = s2.xyz / s2.w - here;
    \\        float det = d1.x * d2.y - d2.x * d1.y;
    \\        if (abs(det) > 0.0000000001) {
    \\            lean = vec2(d1.z * d2.y - d2.z * d1.y, d2.z * d1.x - d1.z * d2.x) / det;
    \\        }
    \\    }
    \\    if (info.w < 0.5) {
    \\        vec4 c0 = m * vec4(1.0, 0.0, 0.0, 0.0);
    \\        vec4 c1 = m * vec4(0.0, 1.0, 0.0, 0.0);
    \\        vec4 c2 = m * vec4(0.0, 0.0, 1.0, 0.0);
    \\        vec3 r0 = vec3(c0.x, c1.x, c2.x);
    \\        vec3 r1 = vec3(c0.y, c1.y, c2.y);
    \\        vec3 r2 = vec3(c0.z, c1.z, c2.z);
    \\        vec3 a = cross(r1, side);
    \\        vec3 b = cross(side, r0);
    \\        float det = dot(r0, a);
    \\        if (abs(det) > 0.0) {
    \\            lean = vec2(dot(r2, a), dot(r2, b)) / det;
    \\            // Not steeper than a surface nearly edge on to the light.
    \\            float most = 8.0 * length(r2) / max(length(r0), 0.0000001);
    \\            float steep = length(lean);
    \\            if (steep > most) {
    \\                lean = lean * (most / steep);
    \\            }
    \\        }
    \\    }
    \\    vec4 rect = SHADOW_RECTS[view];
    \\    float one = SHADOW_ATLAS.x;
    \\    float radius = how.z;
    \\    int taps = int(SHADOW_ATLAS.y + 0.5);
    \\    float turn = shadowTurn(p, 0.0);
    \\    // From the moments' picture, where the project keeps one.
    \\    if (SHADOW_ATLAS.w > 0.5) {
    \\        return momentShadow(here, rect, info, texel, radius, how.w, turn);
    \\    }
    \\    if (how.w > 0.0 && taps > 1) {
    \\        // What casts it, found: the shadow spreads with how far it falls.
    \\        float search = clamp(radius + how.w / texel, 2.0, 24.0);
    \\        float blockers = 0.0;
    \\        float found = 0.0;
    \\        for (int i = 0; i < taps; i = i + 1) {
    \\            vec2 ring = spiralTurned(i, taps, turn);
    \\            vec2 off = (axes.xy * ring.x + axes.zw * ring.y) * (search * one);
    \\            float depth = sample_level(SHADOW_DEPTH, clamp(here.xy + off, rect.xy, rect.zw), 0.0).r;
    \\            if (depth < here.z + dot(lean, off)) {
    \\                blockers = blockers + depth;
    \\                found = found + 1.0;
    \\            }
    \\        }
    \\        if (found < 0.5) {
    \\            return 1.0;
    \\        }
    \\        float caster = shadowDistance(info, blockers / found);
    \\        float receiver = shadowDistance(info, here.z);
    \\        float spread = how.w * max(receiver - caster, 0.0) / mix(1.0, caster, info.w);
    \\        radius = min(radius + spread / texel, 32.0);
    \\    }
    \\    // Sharp: as crisp as the shadow's texels, through a cubic B-spline over
    \\    // the four by four round the point - four readings, each through its
    \\    // four texels, placed and weighted as Sigg and Hadwiger's (GPU Gems 2,
    \\    // 20) - so however large a texel is on the screen its edge is a
    \\    // smooth line, with no steps and no squares.
    \\    if (taps <= 1 || radius <= 0.0) {
    \\        vec2 st = here.xy / one - vec2(0.5);
    \\        vec2 f = fract(st);
    \\        vec2 base = st - f;
    \\        vec2 g = vec2(1.0) - f;
    \\        vec2 w0 = g * g * g / 6.0;
    \\        vec2 w1 = (f * f * (f * 3.0 - vec2(6.0)) + vec2(4.0)) / 6.0;
    \\        vec2 w3 = f * f * f / 6.0;
    \\        vec2 w2 = vec2(1.0) - w0 - w1 - w3;
    \\        vec2 s0 = w0 + w1;
    \\        vec2 s1 = w2 + w3;
    \\        vec2 lo = (base + vec2(-0.5) + w1 / s0) * one;
    \\        vec2 hi = (base + vec2(1.5) + w3 / s1) * one;
    \\        vec2 a = vec2(lo.x, lo.y);
    \\        vec2 b = vec2(hi.x, lo.y);
    \\        vec2 c = vec2(lo.x, hi.y);
    \\        vec2 d = vec2(hi.x, hi.y);
    \\        float ra = sample_compare(SHADOW_MAP, clamp(a, rect.xy, rect.zw), here.z + dot(lean, a - here.xy));
    \\        float rb = sample_compare(SHADOW_MAP, clamp(b, rect.xy, rect.zw), here.z + dot(lean, b - here.xy));
    \\        float rc = sample_compare(SHADOW_MAP, clamp(c, rect.xy, rect.zw), here.z + dot(lean, c - here.xy));
    \\        float rd = sample_compare(SHADOW_MAP, clamp(d, rect.xy, rect.zw), here.z + dot(lean, d - here.xy));
    \\        return s0.y * (s0.x * ra + s1.x * rb) + s1.y * (s0.x * rc + s1.x * rd);
    \\    }
    \\    // As many readings as the edge is wide - each through its four texels -
    \\    // so however far it spreads it shows no bands. Turned at each pixel
    \\    // and gathered over frames, fewer: what one frame leaves as grain the
    \\    // gathering smooths.
    \\    float wide = radius * radius * 1.3;
    \\    float most = 64.0;
    \\    if (NOISE.x > 0.5) {
    \\        wide = radius * radius * 0.6;
    \\        most = 32.0;
    \\    }
    \\    int count = int(clamp(wide, float(taps), most));
    \\    float amount = 0.0;
    \\    [[dont_unroll]] for (int i = 0; i < 64; i = i + 1) {
    \\        if (i < count) {
    \\            vec2 ring = spiralTurned(i, count, turn);
    \\            vec2 off = (axes.xy * ring.x + axes.zw * ring.y) * (radius * one);
    \\            amount = amount + sample_compare(SHADOW_MAP, clamp(here.xy + off, rect.xy, rect.zw), here.z + dot(lean, off));
    \\        }
    \\    }
    \\    return amount / float(count);
    \\}
    \\
    \\// How lit `p` is by sun `which`: by the sharpest of its cascades whose
    \\// tile holds `p` with room for the filter round it - often a nearer one
    \\// than how far along the camera's view `p` is would pick - fading out
    \\// toward the end of its shadow.
    \\float sunShadow(int which, vec3 p, vec3 ng) {
    \\    vec4 s = SUN_SHADOWS[which];
    \\    if (s.x < 0.0) {
    \\        return 1.0;
    \\    }
    \\    vec4 soft = SUN_SOFTNESS[which];
    \\    float d = dot(p - CAMERA_POSITION.xyz, CAMERA_FORWARD.xyz);
    \\    if (d >= soft.w) {
    \\        return 1.0;
    \\    }
    \\    int first = int(s.x + 0.5);
    \\    int count = int(s.y + 0.5);
    \\    // The filter's reach, and the normal's push, kept inside the tile.
    \\    float margin = (soft.x + s.w + 4.0) * SHADOW_ATLAS.x;
    \\    int cascade = count;
    \\    float edge = 0.0;
    \\    for (int c = 0; c < count; c = c + 1) {
    \\        if (cascade == count) {
    \\            vec4 at = SHADOW_MATRICES[first + c] * vec4(p, 1.0);
    \\            vec4 rect = SHADOW_RECTS[first + c];
    \\            vec2 low = rect.xy + vec2(margin);
    \\            vec2 high = rect.zw - vec2(margin);
    \\            if (at.x > low.x && at.y > low.y && at.x < high.x && at.y < high.y && at.z < 1.0) {
    \\                cascade = c;
    \\                vec2 off = abs(at.xy - (low + high) * 0.5) / max((high - low) * 0.5, vec2(0.000001));
    \\                edge = max(off.x, off.y);
    \\            }
    \\        }
    \\    }
    \\    if (cascade >= count) {
    \\        return 1.0;
    \\    }
    \\    vec3 l = SUN_DIRECTIONS[which].xyz;
    \\    vec4 how = vec4(s.z, s.w, soft.x, soft.y);
    \\    // Toward the edge of a tile the next cascade is mixed in, so where
    \\    // one ends does not show: gathered over frames, by reading the one or
    \\    // the other at each pixel, the next the more often the nearer the
    \\    // edge - one reading, and no seam where the two disagree.
    \\    float toward = 0.0;
    \\    if (cascade + 1 < count && edge > 0.85) {
    \\        toward = (edge - 0.85) / 0.15;
    \\    }
    \\    if (NOISE.x > 0.5 && toward > 0.0) {
    \\        if (shadowTurn(p, 1.0) < toward) {
    \\            cascade = cascade + 1;
    \\        }
    \\        toward = 0.0;
    \\    }
    \\    float amount = shadowOf(first + cascade, p, ng, l, how, vec4(1.0, 0.0, 0.0, 1.0));
    \\    if (toward > 0.0) {
    \\        amount = mix(amount, shadowOf(first + cascade + 1, p, ng, l, how, vec4(1.0, 0.0, 0.0, 1.0)), toward);
    \\    }
    \\    return mix(amount, 1.0, smoothstep(soft.z, soft.w, d));
    \\}
    \\
    \\// How lit `p` is by lamp `at`, which is `l` from it: through the view
    \\// of it `p` is in - see `lampView`.
    \\float lampShadow(int at, vec3 p, vec3 ng, vec3 l) {
    \\    vec4 s = LAMP_SHADOWS[at];
    \\    if (s.x < 0.0) {
    \\        return 1.0;
    \\    }
    \\    vec4 soft = LAMP_SOFTNESS[at];
    \\    int view = lampView(at, l);
    \\    vec4 axes = vec4(1.0, 0.0, 0.0, 1.0);
    \\    vec4 sized = LIGHT_AIR[at];
    \\    if (sized.z > 0.0) {
    \\        // A rectangle's shadow spreads across each of its sides by as much as
    \\        // that side is seen across from here: how far its half moves in the
    \\        // shadow's picture, against a round light of its size.
    \\        mat4 m = SHADOW_MATRICES[view];
    \\        vec4 seen = m * vec4(p, 1.0);
    \\        vec3 up = LIGHT_UPS[at].xyz;
    \\        vec4 a = m * vec4(p + cross(LIGHT_AIMS[at].xyz, up) * sized.y, 1.0);
    \\        vec4 b = m * vec4(p + up * sized.z, 1.0);
    \\        float least = seen.w * 0.25;
    \\        float per = SHADOW_VIEWS[view].z * seen.w / max(SHADOW_ATLAS.x * soft.y, 0.000001);
    \\        axes = vec4((a.xy / max(a.w, least) - seen.xy / seen.w) * per, (b.xy / max(b.w, least) - seen.xy / seen.w) * per);
    \\    }
    \\    return shadowOf(view, p, ng, l, vec4(s.z, s.w, soft.x, soft.y), axes);
    \\}
    \\
    \\// One sun's light on a surface at `p`, which faces `ng` and is lit as
    \\// though it faced `n`.
    \\vec3 sun(int which, vec3 p, vec3 ng, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent) {
    \\    vec3 light = shine(n, v, SUN_DIRECTIONS[which].xyz, albedo, metallic, roughness, tangent) * SUN_COLORS[which].rgb;
    \\    if (light.r + light.g + light.b <= 0.0) {
    \\        return light;
    \\    }
    \\    return light * (sunShadow(which, p, ng) * cloudShadow(p, SUN_DIRECTIONS[which].xyz));
    \\}
    \\
++ std.fmt.comptimePrint("const float RECT_LOBES = {d}.0;\nconst float RECT_LEAST_ROUGH = {d};\n\n", .{ area_lobes.side, area_lobes.least_roughness }) ++
    \\// What the gloss of a surface so rough, seen `n_v` from straight on, makes of
    \\// the world: `(a 0 b) (0 c 0) (d 0 1)`, read between the cells of the table.
    \\vec4 rectLobe(float roughness, float n_v) {
    \\    float rough = max(roughness, RECT_LEAST_ROUGH);
    \\    vec2 place = vec2((rough - RECT_LEAST_ROUGH) / (1.0 - RECT_LEAST_ROUGH), sqrt(max(1.0 - n_v, 0.0))) * (RECT_LOBES - 1.0);
    \\    vec2 low = min(floor(place), vec2(RECT_LOBES - 2.0));
    \\    vec2 f = place - low;
    \\    int row = int(RECT_LOBES + 0.5);
    \\    int cell = int(low.x + 0.5) + int(low.y + 0.5) * row;
    \\    vec4 m = mix(mix(LIGHT_LOBES[cell], LIGHT_LOBES[cell + 1], f.x), mix(LIGHT_LOBES[cell + row], LIGHT_LOBES[cell + row + 1], f.x), f.y);
    \\    float alpha = rough * rough;
    \\    return vec4(m.x / alpha, m.y / alpha, m.z / alpha, m.w);
    \\}
    \\
    \\// Where the edge from `a`, over the horizon, to `b`, under it, crosses it.
    \\vec3 rectCut(vec3 a, vec3 b) {
    \\    return normalize(a * (-b.z) + b * a.z);
    \\}
    \\
    \\// What an edge gives that of it over the horizon, in a space whose `z` is up.
    \\float rectEdgeOver(vec3 a, vec3 b) {
    \\    if (a.z <= 0.0 && b.z <= 0.0) {
    \\        return 0.0;
    \\    }
    \\    if (a.z <= 0.0) {
    \\        return edgeFlow(rectCut(b, a), b).z;
    \\    }
    \\    if (b.z <= 0.0) {
    \\        return edgeFlow(a, rectCut(a, b)).z;
    \\    }
    \\    return edgeFlow(a, b).z;
    \\}
    \\
    \\// How a lobe in which up is `z` sees the rectangle with the corners `c0` to
    \\// `c3`, from here, through the rows `x`, `y` and `z`, as a share of all of it:
    \\// the edges over its horizon, and the arc of the horizon between where they
    \\// go under and where they come back. A flat shape crosses a plane through
    \\// the eye twice or not at all.
    \\float rectSeen(vec3 c0, vec3 c1, vec3 c2, vec3 c3, vec3 x, vec3 y, vec3 z) {
    \\    vec3 a = normalize(vec3(dot(c0, x), dot(c0, y), dot(c0, z)));
    \\    vec3 b = normalize(vec3(dot(c1, x), dot(c1, y), dot(c1, z)));
    \\    vec3 c = normalize(vec3(dot(c2, x), dot(c2, y), dot(c2, z)));
    \\    vec3 d = normalize(vec3(dot(c3, x), dot(c3, y), dot(c3, z)));
    \\    float sum = rectEdgeOver(a, b) + rectEdgeOver(b, c) + rectEdgeOver(c, d) + rectEdgeOver(d, a);
    \\    float highest = max(max(a.z, b.z), max(c.z, d.z));
    \\    float lowest = min(min(a.z, b.z), min(c.z, d.z));
    \\    if (highest > 0.0 && lowest <= 0.0) {
    \\        vec3 gone = vec3(1.0, 0.0, 0.0);
    \\        vec3 back = vec3(1.0, 0.0, 0.0);
    \\        if (a.z > 0.0 && b.z <= 0.0) { gone = rectCut(a, b); }
    \\        if (b.z > 0.0 && c.z <= 0.0) { gone = rectCut(b, c); }
    \\        if (c.z > 0.0 && d.z <= 0.0) { gone = rectCut(c, d); }
    \\        if (d.z > 0.0 && a.z <= 0.0) { gone = rectCut(d, a); }
    \\        if (b.z > 0.0 && a.z <= 0.0) { back = rectCut(b, a); }
    \\        if (c.z > 0.0 && b.z <= 0.0) { back = rectCut(c, b); }
    \\        if (d.z > 0.0 && c.z <= 0.0) { back = rectCut(d, c); }
    \\        if (a.z > 0.0 && d.z <= 0.0) { back = rectCut(a, d); }
    \\        sum = sum + edgeFlow(gone, back).z;
    \\    }
    \\    return max(sum, 0.0);
    \\}
    \\
    \\// A rectangle's light on a surface: what it scatters by how the surface
    \\// sees the rectangle, what it mirrors by how its gloss sees it - the table's
    \\// transform (Heitz et al. 2016) - and as much as `shineGlossed` gives of
    \\// each. A grain draws the lobe out along it. The clear coat sees it through
    \\// a gloss of its own.
    \\vec3 rectLamp(int at, vec3 p, vec3 to, float d, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent) {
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
    \\// One lamp's light on a surface at `p`: none for -1.
    \\vec3 lamp(float which, vec3 p, vec3 ng, vec3 n, vec3 v, vec3 albedo, float metallic, float roughness, vec4 tangent) {
    \\    if (which < 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    int at = int(which + 0.5);
    \\    if (LIGHT_AIR[at].z > 0.0) {
    \\        vec4 place = LIGHT_PLACES[at];
    \\        vec3 to = place.xyz - p;
    \\        float d = length(to);
    \\        if (d >= place.w || dot(to, LIGHT_AIMS[at].xyz) >= 0.0) {
    \\            return vec3(0.0);
    \\        }
    \\        // Its shadow first, unlike a point's: a rectangle takes far longer to
    \\        // see than a shadow to read, and most of those behind a wall are all
    \\        // in shadow.
    \\        float through = lampShadow(at, p, ng, to / max(d, 0.0001));
    \\        if (through <= 0.0) {
    \\            return vec3(0.0);
    \\        }
    \\        return rectLamp(at, p, to, d, n, v, albedo, metallic, roughness, tangent) * through;
    \\    }
    \\    vec4 arriving = lampArriving(at, p);
    \\    if (arriving.r + arriving.g + arriving.b <= 0.0) {
    \\        return vec3(0.0);
    \\    }
    \\    vec3 l = (LIGHT_PLACES[at].xyz - p) / max(arriving.w, 0.0001);
    \\    // A lamp with a size: what it mirrors comes from its point nearest the
    \\    // mirrored ray, and spreads the wider it looks from here.
    \\    vec3 shines = l;
    \\    float wide = 0.0;
    \\    float radius = LIGHT_AIR[at].y;
    \\    if (radius > 0.0) {
    \\        vec3 mirrored_ray = reflect(-v, n);
    \\        vec3 to = LIGHT_PLACES[at].xyz - p;
    \\        vec3 past = mirrored_ray * dot(to, mirrored_ray) - to;
    \\        vec3 to_shines = to + past * clamp(radius / max(length(past), 0.0001), 0.0, 1.0);
    \\        float away = max(length(to_shines), 0.0001);
    \\        shines = to_shines / away;
    \\        wide = radius / (2.0 * away);
    \\    }
    \\    vec3 light = shineGlossed(n, v, l, shines, albedo, metallic, roughness, LIGHT_CONES[at].z, wide, tangent) * arriving.rgb;
    \\    if (light.r + light.g + light.b <= 0.0) {
    \\        return light;
    \\    }
    \\    return light * lampShadow(at, p, ng, l);
    \\}
    \\
    \\// How lit a surface facing `n` is by light whose mean over every way is
    \\// `c.x` and which leans along `c.yzw`, as a probe holds it: the lean
    \\// read as a lobe that is never below nought - a light from one way
    \\// lights its side as that light does, and the far side not at all.
    \\float leaning(vec4 c, vec3 n) {
    \\    float mean = max(c.x, 0.0);
    \\    vec3 lean = c.yzw * 0.5;
    \\    float size = length(lean);
    \\    if (mean <= 0.0 || size <= mean * 0.0001) {
    \\        return mean;
    \\    }
    \\    float k = min(size / mean, 1.0);
    \\    float q = max(0.5 * (1.0 + dot(lean / size, n)), 0.0);
    \\    float p = 1.0 + 2.0 * k;
    \\    float a = (1.0 - k) / (1.0 + k);
    \\    return mean * (a + (1.0 - a) * (p + 1.0) * pow(q, p));
    \\}
    \\
    \\// How far probe `g` saw along `way`: the mean of the distance and of
    \\// its square, from its tile of the depth picture.
    \\vec2 volumeDepth(vec3 g, vec3 way) {
    \\    vec2 unfolded = octahedral(way) * 0.5 + vec2(0.5);
    \\    vec2 texel = vec2(g.x * 8.0, (g.y + g.z * VOLUME_COUNTS.y) * 8.0) + vec2(0.5) + unfolded * 7.0;
    \\    return sample_level(VOLUME_DEPTH, texel * vec2(VOLUME_KNOBS.w, VOLUME_SIZES.y), 0.0).xy;
    \\}
    \\
    \\// The volume's light at `p` on a surface facing `n`, seen from `v`:
    \\// the eight probes round it, each by how near it is, how much the
    \\// surface faces it and how likely nothing stands between - and in `a`
    \\// whether there was any.
    \\vec4 volumeLight(vec3 p, vec3 n, vec3 v) {
    \\    float spacing = VOLUME_ORIGIN.w;
    \\    vec3 biased = p + (n * 0.2 + v * 0.8) * (0.3 * spacing);
    \\    vec3 grid = (biased - VOLUME_ORIGIN.xyz) / spacing;
    \\    vec3 most = VOLUME_COUNTS.xyz - vec3(1.0);
    \\    // Outside its box - half a probe past the last - it has nothing.
    \\    vec3 out_low = vec3(-0.5) - grid;
    \\    vec3 out_high = grid - most - vec3(0.5);
    \\    if (max(max(out_low.x, out_low.y), out_low.z) > 0.0 || max(max(out_high.x, out_high.y), out_high.z) > 0.0) {
    \\        return vec4(0.0);
    \\    }
    \\    vec3 base = clamp(floor(grid), vec3(0.0), most);
    \\    vec3 f = clamp(grid - base, vec3(0.0), vec3(1.0));
    \\    vec3 sum = vec3(0.0);
    \\    float weight = 0.0;
    \\    for (int i = 0; i < 8; i = i + 1) {
    \\        vec3 corner = vec3(float(i - (i / 2) * 2), float((i / 2) - (i / 4) * 2), float(i / 4));
    \\        vec3 g = min(base + corner, most);
    \\        vec3 at = VOLUME_ORIGIN.xyz + g * spacing;
    \\        vec3 trilinear = mix(vec3(1.0) - f, f, corner);
    \\        float w = trilinear.x * trilinear.y * trilinear.z;
    \\        vec3 to = at - p;
    \\        float toward = dot(normalize(to), n);
    \\        w = w * ((toward + 1.0) * 0.5 * (toward + 1.0) * 0.5 + 0.2);
    \\        vec3 from_probe = biased - at;
    \\        float d = length(from_probe);
    \\        vec2 seen = volumeDepth(g, from_probe / max(d, 0.0001));
    \\        if (d > seen.x) {
    \\            float variance = abs(seen.x * seen.x - seen.y);
    \\            float apart = d - seen.x;
    \\            float chance = variance / (variance + apart * apart);
    \\            w = w * max(chance * chance * chance, 0.0);
    \\        }
    \\        vec2 texel = vec2(g.x * 3.0 + 0.5, g.y + g.z * VOLUME_COUNTS.y + 0.5);
    \\        vec4 red = sample_level(VOLUME_LIGHT, texel * vec2(VOLUME_KNOBS.z, VOLUME_SIZES.x), 0.0);
    \\        if (red.x >= 0.0 && w > 0.0) {
    \\            vec4 green = sample_level(VOLUME_LIGHT, (texel + vec2(1.0, 0.0)) * vec2(VOLUME_KNOBS.z, VOLUME_SIZES.x), 0.0);
    \\            vec4 blue = sample_level(VOLUME_LIGHT, (texel + vec2(2.0, 0.0)) * vec2(VOLUME_KNOBS.z, VOLUME_SIZES.x), 0.0);
    \\            sum = sum + vec3(leaning(red, n), leaning(green, n), leaning(blue, n)) * w;
    \\            weight = weight + w;
    \\        }
    \\    }
    \\    if (weight <= 0.0001) {
    \\        return vec4(0.0);
    \\    }
    \\    return vec4(sum / weight * VOLUME_KNOBS.x, 1.0);
    \\}
    \\
    \\// The light from everywhere on a surface at `p` facing `n`, seen from
    \\// `v`: a probe volume's where it is realtime, or where it holds it and
    \\// the surface has no lightmap; else baked into the lightmap, the
    \\// probes' round a mesh that moves, or the environment's.
    \\vec3 indirect(vec3 p, vec3 n, vec3 v, vec4 at) {
    \\    if (VOLUME_COUNTS.w > 0.5 && (VOLUME_KNOBS.y > 0.5 || at.w < 0.5 || at.w > 1.5)) {
    \\        vec4 held = volumeLight(p, n, v);
    \\        if (held.a > 0.5) {
    \\            return held.rgb;
    \\        }
    \\    }
    \\    if (at.w > 1.5) {
    \\        int i = int(at.z + 0.5) * 3;
    \\        vec3 c = vec3(leaning(PROBE_SAMPLES[i], n), leaning(PROBE_SAMPLES[i + 1], n), leaning(PROBE_SAMPLES[i + 2], n));
    \\        return c * GI_ENERGY.x;
    \\    }
    \\    if (at.w > 0.5) {
    \\        return sample_level(LIGHTMAP, at.xy, 0.0).rgb * GI_ENERGY.x;
    \\    }
    \\    return AMBIENT.rgb;
    \\}
    \\
;

const engine_tail =
    \\// How much of the light from everywhere reaches `p`, as the screen's
    \\// occlusion says where it is drawn.
    \\float screenAo(vec3 p) {
    \\    if (AO_STRENGTH <= 0.0 || FRONT_LAYER > 0.5) {
    \\        return 1.0;
    \\    }
    \\    vec4 onto = VIEW_PROJECTION * vec4(p, 1.0);
    \\    vec2 ndc = onto.xy / onto.w;
    \\    vec2 uv = vec2(ndc.x * 0.5 + 0.5, ndc.y * 0.5 * SCREEN.z + 0.5);
    \\    return mix(1.0, sample_level(SCREEN_AO, uv, 0.0).r, AO_STRENGTH);
    \\}
    \\
    \\// A unit vector in two numbers: folded onto an octahedron and flat.
    \\vec2 octahedral(vec3 n) {
    \\    vec2 p = n.xy / (abs(n.x) + abs(n.y) + abs(n.z));
    \\    if (n.z < 0.0) {
    \\        p = (vec2(1.0) - abs(vec2(p.y, p.x))) * vec2(p.x >= 0.0 ? 1.0 : -1.0, p.y >= 0.0 ? 1.0 : -1.0);
    \\    }
    \\    return p;
    \\}
    \\
    \\// Where square `level` of a reflection probe's block is, from its corner,
    \\// and how many texels across, its sharpest `s`: each rougher one half
    \\// the one before.
    \\vec3 probeSquareOf(float level, float s) {
    \\    if (level < 0.5) {
    \\        return vec3(0.0, 0.0, s);
    \\    }
    \\    if (level < 1.5) {
    \\        return vec3(s, 0.0, s * 0.5);
    \\    }
    \\    if (level < 2.5) {
    \\        return vec3(s, s * 0.5, s * 0.25);
    \\    }
    \\    if (level < 3.5) {
    \\        return vec3(s * 1.25, s * 0.5, s * 0.125);
    \\    }
    \\    return vec3(s * 1.375, s * 0.5, s * 0.0625);
    \\}
    \\
    \\// What a probe whose block is at `block` saw along `way`, in square `level`.
    \\vec3 probeSeen(vec4 block, vec3 way, float level) {
    \\    vec3 square = probeSquareOf(level, block.w);
    \\    vec2 unfolded = octahedral(way) * 0.5 + vec2(0.5);
    \\    vec2 texel = block.xy + square.xy + vec2(0.5) + unfolded * (square.z - 1.0);
    \\    if (REFLECTION_INFO.w > 0.5) {
    \\        texel.y = 1.0 / REFLECTION_INFO.z - block.y - square.y - square.z + 0.5 + unfolded.y * (square.z - 1.0);
    \\    }
    \\    return sample_level(REFLECTION_ATLAS, texel * REFLECTION_INFO.yz, 0.0).rgb;
    \\}
    \\
    \\// The light the reflection probes round `p` reflect along `r` off a
    \\// surface of `roughness`: their sum, each by how far inside its box `p`
    \\// is, until a whole one - and in `a` how much of a whole one it is. A
    \\// probe that knows how bright the light from everywhere was where it
    \\// saw from is darkened by how much darker `around` is here: the shade,
    \\// a corner, a room off a bright street.
    \\vec4 probesReflect(vec3 p, vec3 r, float roughness, vec3 around) {
    \\    float here = dot(around, vec3(0.2126, 0.7152, 0.0722));
    \\    vec3 sum = vec3(0.0);
    \\    float weight = 0.0;
    \\    float level = clamp(roughness, 0.0, 1.0) * 4.0;
    \\    float low = floor(level);
    \\    float high = min(low + 1.0, 4.0);
    \\    vec3 safe = vec3(abs(r.x) < 0.00001 ? 0.00001 : r.x, abs(r.y) < 0.00001 ? 0.00001 : r.y, abs(r.z) < 0.00001 ? 0.00001 : r.z);
    \\    for (int i = 0; i < 8; i = i + 1) {
    \\        if (float(i) < REFLECTION_INFO.x && weight < 0.999) {
    \\            vec4 corner_low = REFLECTION_PROBES[i * 4];
    \\            vec4 corner_high = REFLECTION_PROBES[i * 4 + 1];
    \\            vec4 seen_from = REFLECTION_PROBES[i * 4 + 2];
    \\            vec4 block = REFLECTION_PROBES[i * 4 + 3];
    \\            vec3 inside = min(p - corner_low.xyz, corner_high.xyz - p);
    \\            float edge = min(min(inside.x, inside.y), inside.z);
    \\            if (edge > 0.0) {
    \\                float w = min(edge / corner_low.w, 1.0) * (1.0 - weight);
    \\                vec3 way = r;
    \\                if (seen_from.w > 0.5) {
    \\                    vec3 leaves = max((corner_high.xyz - p) / safe, (corner_low.xyz - p) / safe);
    \\                    float t = min(min(leaves.x, leaves.y), leaves.z);
    \\                    way = p + r * t - seen_from.xyz;
    \\                }
    \\                vec3 seen = mix(probeSeen(block, way, low), probeSeen(block, way, high), level - low);
    \\                float normalized = block.z > 0.0001 ? clamp(here / (block.z * GI_ENERGY.x), 0.0, 1.5) : 1.0;
    \\                sum = sum + seen * (w * corner_high.w * normalized);
    \\                weight = weight + w;
    \\            }
    \\        }
    \\    }
    \\    return vec4(sum, weight);
    \\}
    \\
    \\// How far a point moved on the screen since last frame, from minus one to
    \\// one, the jitter left out - `now` where it was drawn this frame, through
    \\// the jittered projection, and `before` last frame, through one without
    \\// - and one in `w`: drawn. What the camera's front layers draw moves
    \\// with the camera: nought.
    \\vec4 motionOf(vec4 now, vec4 before) {
    \\    if (FRONT_LAYER > 0.5) {
    \\        return vec4(0.0, 0.0, 0.0, 1.0);
    \\    }
    \\    vec2 here = now.xy / max(now.w, 0.000001) - JITTER.xy;
    \\    vec2 then = before.xy / max(before.w, 0.000001);
    \\    return vec4(here - then, 0.0, 1.0);
    \\}
    \\
    \\// What the geometry pass keeps of a surface: which way it faces, how far
    \\// along the camera's view it is, and how smooth - negative for a metal,
    \\// and past two for one on the front layers.
    \\vec4 geometryOf(vec3 p, vec3 normal, float roughness, float metallic) {
    \\    vec3 n = normalize(normal);
    \\    if (FACING.x > 0.5 && dot(n, CAMERA_POSITION.xyz - p) < 0.0) {
    \\        n = -n;
    \\    }
    \\    float depth = max(dot(p - CAMERA_POSITION.xyz, CAMERA_FORWARD.xyz), 0.0001);
    \\    float smoothness = clamp(1.0 - roughness, 0.0, 1.0) * 0.98 + 0.01;
    \\    if (metallic > 0.5) {
    \\        smoothness = -smoothness;
    \\    }
    \\    if (FRONT_LAYER > 0.5) {
    \\        smoothness = 3.0;
    \\    }
    \\    return vec4(octahedral(n), depth, smoothness);
    \\}
    \\
    \\// How much of lamp `which`'s light its shadow lets through to `p`: one
    \\// for none, or where it does not reach.
    \\float lampVisibility(float which, vec3 p, vec3 ng) {
    \\    if (which < 0.0) {
    \\        return 1.0;
    \\    }
    \\    int at = int(which + 0.5);
    \\    vec4 place = LIGHT_PLACES[at];
    \\    vec3 to = place.xyz - p;
    \\    float d = length(to);
    \\    if (d >= place.w || d <= 0.0) {
    \\        return 1.0;
    \\    }
    \\    return lampShadow(at, p, ng, to / d);
    \\}
    \\
    \\// Which way a surface faces: its normal `ng` turned to the camera, for
    \\// one drawn from both sides, and bent by its normal map.
    \\vec3 facingOf(vec3 ng, vec3 v, vec3 normal_map, vec4 tangent) {
    \\    vec3 n = ng;
    \\    if (FACING.x > 0.5 && dot(n, v) < 0.0) {
    \\        n = -n;
    \\    }
    \\    if (FEEL.w > 0.5) {
    \\        vec3 t = normalize(tangent.xyz - n * dot(n, tangent.xyz));
    \\        vec3 b = cross(n, t) * tangent.w;
    \\        vec3 tilt = normal_map * 2.0 - vec3(1.0);
    \\        n = normalize(t * (tilt.x * SURFACE.z) + b * (tilt.y * SURFACE.z) + n * tilt.z);
    \\    }
    \\    return n;
    \\}
    \\
    \\// A still surface's own baked shadow of the first sun, where the
    \\// lightmap holds it: what stands between the two for good hides the
    \\// sun however coarse, far or biased the live shadow is there. Where the
    \\// sun's shadow is the bake's alone (`GI_ENERGY.z`), what moves takes it
    \\// from the probes round it: the sun's live shadow is then cast by what
    \\// moves alone.
    \\float bakedSun(vec4 gi_at) {
    \\    float baked_sun = 1.0;
    \\    if (GI_ENERGY.y > 0.5 && gi_at.w > 0.5 && gi_at.w < 1.5) {
    \\        baked_sun = sample_level(LIGHTMAP_SUN, gi_at.xy, 0.0).r;
    \\    }
    \\    if (GI_ENERGY.z > 0.5 && gi_at.w > 1.5) {
    \\        baked_sun = gi_at.x;
    \\    }
    \\    return baked_sun;
    \\}
    \\
    \\// Lamp `k` of the eight a surface is lit by, from its two lists of
    \\// four.
    \\float lampAt(vec4 lamps_0, vec4 lamps_1, int k) {
    \\    vec4 four = k < 4 ? lamps_0 : lamps_1;
    \\    int at = k < 4 ? k : k - 4;
    \\    if (at == 0) {
    \\        return four.x;
    \\    }
    \\    if (at == 1) {
    \\        return four.y;
    \\    }
    \\    if (at == 2) {
    \\        return four.z;
    \\    }
    \\    return four.w;
    \\}
    \\
    \\// The suns' light on a surface, the first's cut by its baked shadow,
    \\// and its eight lamps'. Each is a loop kept a loop: unrolled, a light
    \\// and its shadow written out twelve times over takes d3dcompiler
    \\// seconds to compile.
    \\vec3 direct(vec3 p, vec3 ng, vec3 n, vec3 v, vec3 albedo, float m, float roughness,
    \\        float baked_sun, vec4 lamps_0, vec4 lamps_1, vec4 tangent) {
    \\    vec3 light = vec3(0.0);
    \\    [[dont_unroll]] for (int s = 0; s < 4; s += 1) {
    \\        light = light + sun(s, p, ng, n, v, albedo, m, roughness, tangent) * (s == 0 ? baked_sun : 1.0);
    \\    }
    \\    [[dont_unroll]] for (int k = 0; k < 8; k += 1) {
    \\        light = light + lamp(lampAt(lamps_0, lamps_1, k), p, ng, n, v, albedo, m, roughness, tangent);
    \\    }
    \\    return light;
    \\}
    \\
    \\// What a surface mirrors: the reflection probes' light round it, where
    \\// they hold it - hidden below its own horizon - and the light from
    \\// everywhere, `around`, where they do not.
    \\vec3 mirroredOf(vec3 p, vec3 ng, vec3 n, vec3 v, float roughness, vec3 f0, vec3 around) {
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
    \\vec3 scattersOf(vec3 n, vec3 v, float roughness, vec3 f0, float m, vec3 albedo) {
    \\    return albedo * (1.0 - m) * (vec3(1.0) - mirrorOf(roughness, max(dot(n, v), 0.0), f0));
    \\}
    \\
    \\// A surface lit: by the suns, its lamps and the light from everywhere,
    \\// with what it gives off, in the fog and the fog volumes.
    \\vec3 lit(vec3 albedo, float metallic, float roughness, vec3 emission, vec3 normal_map, float ao,
    \\        vec3 p, vec3 normal, vec4 tangent, vec4 lamps_0, vec4 lamps_1, vec4 gi_at) {
    \\    vec3 v = normalize(mix(CAMERA_POSITION.xyz - p, -CAMERA_FORWARD.xyz, CAMERA_FORWARD.w));
    \\    vec3 ng = normalize(normal);
    \\    vec3 n = facingOf(ng, v, normal_map, tangent);
    \\    float m = clamp(metallic, 0.0, 1.0);
    \\    vec3 light = direct(p, ng, n, v, albedo, m, roughness, bakedSun(gi_at), lamps_0, lamps_1, tangent);
    \\    // The screen's occlusion: all of it on the light from everywhere, and
    \\    // `AO_LIGHT` of it on the lights' own.
    \\    float occluded = screenAo(p);
    \\    light = light * mix(1.0, occluded, AO_LIGHT);
    \\    vec3 f0 = mix(vec3(FACING.z), albedo, m);
    \\    vec3 around = indirect(p, n, v, gi_at) * INDIRECT;
    \\    vec3 mirrored = mirroredOf(p, ng, n, v, roughness, f0, around);
    \\    light = light + (scattersOf(n, v, roughness, f0, m, albedo) * around + mirrored) * (ao * occluded);
    \\    vec3 color = mix(light, albedo, FEEL.x) + emission;
    \\    float far = length(p - CAMERA_POSITION.xyz);
    \\    float thick = FOG_COLOR.w + max(FOG_HEIGHT.x - p.y, 0.0) * FOG_HEIGHT.y;
    \\    float fog = (1.0 - exp(-thick * far)) * FOG_HEIGHT.z;
    \\    vec3 hazed = mix(color, FOG_COLOR.rgb, clamp(fog, 0.0, 1.0));
    \\    // The fog volumes read from the froxels where the frame has them -
    \\    // not on the front layers, which see through a lens of their own.
    \\    if (FOG_GRID.x > 0.5 && FRONT_LAYER < 0.5) {
    \\        return clamp(froxelFog(hazed, p), vec3(0.0), vec3(1024.0));
    \\    }
    \\    return clamp(fogVolumes(hazed, p), vec3(0.0), vec3(1024.0));
    \\}
    \\
    \\// One part of a surface's light alone, in place of all of it: what the
    \\// debug variant draws, as `DEBUG_VIEW` says - one of
    \\// `debug3d.View.inShader`'s, never nought.
    \\vec3 litDebug(vec3 albedo, float metallic, float roughness, vec3 emission, vec3 normal_map, float ao,
    \\        vec3 p, vec3 normal, vec4 tangent, vec4 lamps_0, vec4 lamps_1, vec4 gi_at) {
    \\    vec3 v = normalize(mix(CAMERA_POSITION.xyz - p, -CAMERA_FORWARD.xyz, CAMERA_FORWARD.w));
    \\    vec3 ng = normalize(normal);
    \\    vec3 n = facingOf(ng, v, normal_map, tangent);
    \\    float m = clamp(metallic, 0.0, 1.0);
    \\    float baked_sun = bakedSun(gi_at);
    \\    float occluded = screenAo(p);
    \\    vec3 f0 = mix(vec3(FACING.z), albedo, m);
    \\    vec3 around = indirect(p, n, v, gi_at) * INDIRECT;
    \\    int shown = int(DEBUG_VIEW + 0.5);
    \\    if (shown == 1) {
    \\        return direct(p, ng, n, v, albedo, m, roughness, baked_sun, lamps_0, lamps_1, tangent) * mix(1.0, occluded, AO_LIGHT);
    \\    }
    \\    if (shown == 2) {
    \\        return (scattersOf(n, v, roughness, f0, m, albedo) * around + mirroredOf(p, ng, n, v, roughness, f0, around)) * (ao * occluded);
    \\    }
    \\    if (shown == 3) {
    \\        float seen = 1.0;
    \\        [[dont_unroll]] for (int s = 0; s < 4; s += 1) {
    \\            seen = min(seen, sunShadow(s, p, ng));
    \\        }
    \\        [[dont_unroll]] for (int k = 0; k < 8; k += 1) {
    \\            seen = min(seen, lampVisibility(lampAt(lamps_0, lamps_1, k), p, ng));
    \\        }
    \\        return vec3(seen);
    \\    }
    \\    if (shown == 4) {
    \\        return n * 0.5 + vec3(0.5);
    \\    }
    \\    if (shown == 5) {
    \\        return albedo;
    \\    }
    \\    if (shown == 6) {
    \\        return vec3(occluded);
    \\    }
    \\    if (shown == 7) {
    \\        return around;
    \\    }
    \\    // The light on it alone, as though it were white and not metal.
    \\    vec3 on = direct(p, ng, n, v, vec3(1.0), 0.0, roughness, baked_sun, lamps_0, lamps_1, tangent);
    \\    return on * mix(1.0, occluded, AO_LIGHT) + around * (ao * occluded);
    \\}
    \\
    \\vertex {
    \\    vec3 here = VERTEX_POSITION;
    \\    vec3 facing = VERTEX_NORMAL;
    \\    vec3 along = VERTEX_TANGENT.xyz;
    \\    // A mesh a skeleton bends is bent here.
    \\    vec4 world = MODEL_0 * here.x + MODEL_1 * here.y + MODEL_2 * here.z + MODEL_3;
    \\    WORLD_POSITION = world.xyz;
    \\    // The normal turned by the model's inverse turned over: its columns'
    \\    // crossings, which are that times how much it grows - one way, or
    \\    // the other where it is mirrored.
    \\    vec3 a = MODEL_0.xyz;
    \\    vec3 b = MODEL_1.xyz;
    \\    vec3 c = MODEL_2.xyz;
    \\    vec3 turned = cross(b, c) * facing.x + cross(c, a) * facing.y + cross(a, b) * facing.z;
    \\    WORLD_NORMAL = turned * sign(dot(a, cross(b, c)));
    \\    vec3 tangent = MODEL_0.xyz * along.x + MODEL_1.xyz * along.y + MODEL_2.xyz * along.z;
    \\    WORLD_TANGENT = vec4(tangent, VERTEX_TANGENT.w);
    \\    UV = VERTEX_UV * UV_PLACE.xy + UV_PLACE.zw;
    \\    COLOR = mix(vec4(1.0), vec4(toLinear(VERTEX_COLOR.rgb), VERTEX_COLOR.a), FEEL.y) * TINT;
    \\    LIGHT_LIST_0 = LIGHTS_0;
    \\    LIGHT_LIST_1 = LIGHTS_1;
    \\    GI_AT = vec4(0.0);
    \\    if (GI.x > 0.0) {
    \\        GI_AT = vec4(VERTEX_UV2 * GI.xy + GI.zw, 0.0, 1.0);
    \\    }
    \\    if (GI.x < 0.0) {
    \\        GI_AT = vec4(GI.y, 0.0, -GI.x - 1.0, 2.0);
    \\    }
    \\    position = VIEW_PROJECTION * world;
    \\}
    \\
;

/// What a skinned variant's engine part has after its attributes: each
/// vertex's bones and weights, and the bones.
const skin_head =
    \\attribute vec4 SKIN_JOINTS : 14;
    \\attribute vec4 SKIN_WEIGHTS : 15;
    \\
    \\// Each bone's place now times its inverse bind matrix: the first three
    \\// rows of it, three in a row a bone.
    \\uniform Skin : 6 {
    \\    vec4 BONES[768];
    \\}
    \\
;

/// Where a skinned variant's engine part says what is above.
/// What bends a vertex of a skinned mesh: the rows of its four bones'
/// matrices, weighted, times its place, its normal and its tangent.
const skin_bend =
    \\    vec4 bones = SKIN_JOINTS * 255.0 + vec4(0.5);
    \\    int b0 = int(bones.x) * 3;
    \\    int b1 = int(bones.y) * 3;
    \\    int b2 = int(bones.z) * 3;
    \\    int b3 = int(bones.w) * 3;
    \\    vec4 w = SKIN_WEIGHTS;
    \\    vec4 row0 = BONES[b0] * w.x + BONES[b1] * w.y + BONES[b2] * w.z + BONES[b3] * w.w;
    \\    vec4 row1 = BONES[b0 + 1] * w.x + BONES[b1 + 1] * w.y + BONES[b2 + 1] * w.z + BONES[b3 + 1] * w.w;
    \\    vec4 row2 = BONES[b0 + 2] * w.x + BONES[b1 + 2] * w.y + BONES[b2 + 2] * w.z + BONES[b3 + 2] * w.w;
    \\    vec4 corner = vec4(here, 1.0);
    \\    here = vec3(dot(row0, corner), dot(row1, corner), dot(row2, corner));
    \\    facing = vec3(dot(row0.xyz, facing), dot(row1.xyz, facing), dot(row2.xyz, facing));
    \\    along = vec3(dot(row0.xyz, along), dot(row1.xyz, along), dot(row2.xyz, along));
    \\
;

/// Where the vertex stage bends a skinned mesh.
const skin_bend_at = "    // A mesh a skeleton bends is bent here.\n";

/// What the motion variant's engine part has after its attributes: where
/// each vertex is drawn this frame and was last frame.
const motion_head =
    \\varying vec4 MOTION_NOW;
    \\varying vec4 MOTION_BEFORE;
    \\
;

/// A skinned motion variant's bones as they were last frame.
const motion_skin_head =
    \\// Each bone's place last frame times its inverse bind matrix, as `Skin`.
    \\uniform PreviousSkin : 11 {
    \\    vec4 PREVIOUS_BONES[768];
    \\}
    \\
;

/// Where the motion variant's vertex stage says where a vertex is drawn
/// this frame and was last frame: its instance's place then is in the
/// numbers of its lamps and its light from everywhere, which the motion
/// pass does not read, three rows of it.
const motion_vertex_start =
    \\    // Where it was last frame.
    \\    vec4 before_corner = vec4(VERTEX_POSITION, 1.0);
    \\
;

/// A skinned motion variant's vertex, bent by last frame's bones.
const motion_vertex_bend =
    \\    vec4 before0 = PREVIOUS_BONES[b0] * w.x + PREVIOUS_BONES[b1] * w.y + PREVIOUS_BONES[b2] * w.z + PREVIOUS_BONES[b3] * w.w;
    \\    vec4 before1 = PREVIOUS_BONES[b0 + 1] * w.x + PREVIOUS_BONES[b1 + 1] * w.y + PREVIOUS_BONES[b2 + 1] * w.z + PREVIOUS_BONES[b3 + 1] * w.w;
    \\    vec4 before2 = PREVIOUS_BONES[b0 + 2] * w.x + PREVIOUS_BONES[b1 + 2] * w.y + PREVIOUS_BONES[b2 + 2] * w.z + PREVIOUS_BONES[b3 + 2] * w.w;
    \\    before_corner = vec4(dot(before0, before_corner), dot(before1, before_corner), dot(before2, before_corner), 1.0);
    \\
;

const motion_vertex_end =
    \\    vec3 before_world = vec3(dot(LIGHTS_0, before_corner), dot(LIGHTS_1, before_corner), dot(GI, before_corner));
    \\    MOTION_NOW = VIEW_PROJECTION * world;
    \\    MOTION_BEFORE = PREVIOUS_VIEW_PROJECTION * vec4(before_world, 1.0);
    \\
;

/// Where the vertex stage ends.
const vertex_end_at = "    position = VIEW_PROJECTION * world;\n}\n";

/// The engine's part, for a skinned mesh or not, and for the motion pass
/// or not.
fn enginePart(skinned: bool, motion: bool) []const u8 {
    return switch (@as(u2, @intFromBool(skinned)) * 2 + @intFromBool(motion)) {
        0 => engine_part,
        1 => comptime spliced(false, true),
        2 => comptime spliced(true, false),
        3 => comptime spliced(true, true),
    };
}

fn spliced(comptime skinned: bool, comptime motion: bool) []const u8 {
    @setEvalBranchQuota(200_000);
    const attributes = "attribute vec4 GI : 13;\n";
    const head_at = std.mem.find(u8, engine_part, attributes).? + attributes.len;
    const bend_at = std.mem.find(u8, engine_part, skin_bend_at).? + skin_bend_at.len;
    const end_at = std.mem.find(u8, engine_part, vertex_end_at).?;
    const heads = (if (skinned) skin_head else "") ++ (if (motion) motion_head else "") ++ (if (skinned and motion) motion_skin_head else "");
    const bend = if (skinned) skin_bend else "";
    const tail = if (motion) motion_vertex_start ++ (if (skinned) motion_vertex_bend else "") ++ motion_vertex_end else "";
    return engine_part[0..head_at] ++ heads ++ engine_part[head_at..bend_at] ++ bend ++ engine_part[bend_at..end_at] ++ tail ++ engine_part[end_at..];
}

/// What the fragment stage starts with: the surface as the material says.
/// One line, written after the stage's `{`.
const prologue = " vec4 ALBEDO_TEXEL = sample_bias(ALBEDO_TEXTURE, vec2(UV.x, mix(UV.y, 1.0 - UV.y, fract(FACING.w * 0.5) * 2.0)), NOISE.z);" ++
    " vec4 SURFACE_TEXEL = sample_bias(SURFACE_TEXTURE, UV, NOISE.z);" ++
    " vec3 EMISSION_TEXEL = toLinear(sample_bias(EMISSION_TEXTURE, vec2(UV.x, mix(UV.y, 1.0 - UV.y, floor(FACING.w * 0.5))), NOISE.z).rgb);" ++
    " vec3 ALBEDO = toLinear(ALBEDO_TEXEL.rgb) * ALBEDO_COLOR.rgb * COLOR.rgb;" ++
    " float ALPHA = ALBEDO_TEXEL.a * ALBEDO_COLOR.a * COLOR.a;" ++
    " float METALLIC = SURFACE.x * SURFACE_TEXEL.b;" ++
    " float ROUGHNESS = SURFACE.y * SURFACE_TEXEL.g;" ++
    // The picture times the colour, or - its energy in `.w` - added to it.
    " vec3 EMISSION = mix(EMISSION_TEXEL * EMISSION_COLOR.rgb, EMISSION_COLOR.rgb + EMISSION_TEXEL * EMISSION_COLOR.w, step(0.000001, EMISSION_COLOR.w));" ++
    // A normal map's `z` from its `x` and `y`: the two a compressed one
    // keeps - BC5's - and the same as the third for one that keeps it.
    " vec2 prologue_normal = sample_bias(NORMAL_TEXTURE, UV, NOISE.z).rg * 2.0 - vec2(1.0);" ++
    " vec3 NORMAL_MAP = vec3(prologue_normal, sqrt(max(1.0 - dot(prologue_normal, prologue_normal), 0.0))) * 0.5 + vec3(0.5);" ++
    " float AO = mix(1.0, sample_bias(OCCLUSION_TEXTURE, UV, NOISE.z).r, SURFACE.w);";

pub const prologue_len: u32 = prologue.len;

/// What it ends with: the surface lit. One line, written before the
/// stage's `}`.
const epilogue = " if (ALPHA < FEEL.z) { discard; }" ++
    " target = vec4(lit(decals(ALBEDO, WORLD_POSITION, WORLD_NORMAL, ddx(WORLD_POSITION), ddy(WORLD_POSITION)), METALLIC, ROUGHNESS, EMISSION, NORMAL_MAP, AO, WORLD_POSITION, WORLD_NORMAL, WORLD_TANGENT, LIGHT_LIST_0, LIGHT_LIST_1, GI_AT), mix(1.0, ALPHA, FACING.y)); ";

pub const epilogue_len: u32 = epilogue.len;

/// What the debug variant's ends with: the part of the light a debug view
/// shows, in place of all of it.
const debug_epilogue = " if (ALPHA < FEEL.z) { discard; }" ++
    " target = vec4(litDebug(decals(ALBEDO, WORLD_POSITION, WORLD_NORMAL, ddx(WORLD_POSITION), ddy(WORLD_POSITION)), METALLIC, ROUGHNESS, EMISSION, NORMAL_MAP, AO, WORLD_POSITION, WORLD_NORMAL, WORLD_TANGENT, LIGHT_LIST_0, LIGHT_LIST_1, GI_AT), mix(1.0, ALPHA, FACING.y)); ";

/// What a shadow caster's ends with: only what its alpha leaves out. It is
/// compiled to give no colour at all.
const caster_epilogue = " if (ALPHA < FEEL.z) { discard; } ";

/// What the geometry pass's ends with: what its alpha leaves out, and of
/// the rest which way it faces, how far and how smooth.
const geometry_epilogue = " if (ALPHA < FEEL.z) { discard; } target = geometryOf(WORLD_POSITION, WORLD_NORMAL, ROUGHNESS, METALLIC); ";

/// What the motion pass's ends with: what its alpha leaves out, and of the
/// rest how far it moved on the screen.
const motion_epilogue = " if (ALPHA < FEEL.z) { discard; } target = motionOf(MOTION_NOW, MOTION_BEFORE); ";

/// What a `.shader3d` file is compiled as: the surface lit, or what casts
/// its shadow - the same surface, its depth alone.
///
/// `solid` is the engine's own shader's caster for a surface not cut by its
/// alpha: no picture is read and nothing is left out, so a GPU tests the
/// depth before running it and skips what is hidden, as it cannot where a
/// shader may `discard`.
///
/// `geometry` draws what the screen's effects read: which way a surface
/// faces, how far it is and how smooth, into `geometry_format`.
///
/// `debug` is the surface as a debug view shows it - one part of its light
/// alone: compiled only once one is on, so that `lit` carries none of them.
///
/// `motion` draws how far each pixel's surface moved on the screen since
/// last frame, into `motion_format`: its instance's place then is in the
/// last three of its instance's numbers, and a bent mesh's bones then in
/// `previous_skin_slot`.
pub const Variant = enum { lit, caster, solid, geometry, debug, motion };

/// What the geometry pass draws into.
pub const geometry_format: rhi.Format = .rgba16_float;

/// What the motion pass draws into: how far on the screen, and in `w`
/// whether it drew there.
pub const motion_format: rhi.Format = .rgba16_float;

/// What the solid caster ends with: the pictures it does not read.
const solid_unread = "\nvec4 solidUnread() { vec2 at = vec2(0.0, 0.0); return sample(ALBEDO_TEXTURE, at) + sample(EMISSION_TEXTURE, at) + sample(SURFACE_TEXTURE, at) + sample(NORMAL_TEXTURE, at) + sample(OCCLUSION_TEXTURE, at); }\n";

/// The engine's own: the surface as the material says.
pub const plain =
    \\fragment {
    \\}
;

/// What a new `.shader3d` file says.
pub const template =
    \\// A 3D shader: what the surface is. The engine lights it.
    \\// ALBEDO, ALPHA, METALLIC, ROUGHNESS, EMISSION, NORMAL_MAP and AO start
    \\// as the material says; UV, COLOR, WORLD_POSITION, WORLD_NORMAL,
    \\// CAMERA_POSITION and TIME are there to read.
    \\
    \\// What a material gives this shader: each field starts as it says here,
    \\// and the Inspector changes it for the material, or for one entity.
    \\uniform Look : 3 {
    \\    vec4 tint = vec4(1.0, 1.0, 1.0, 1.0);
    \\}
    \\
    \\fragment {
    \\    ALBEDO = ALBEDO * tint.rgb;
    \\}
    \\
;

/// A `.shader3d` file's text with the engine's put in it: what `compile`
/// compiles, and what an editor's analysis reads.
pub const Whole = struct {
    source: []u8,
    /// The line of the whole the engine's part starts on, from one.
    engine_line: usize,
    /// Where the file declares something that is the engine's, or has no
    /// fragment stage, if so.
    trespass: ?material.Whole.Trespass = null,
    /// Whether the file writes `NORMAL_MAP`: then it is read whatever the
    /// material's picture.
    writes_normal_map: bool = false,
    /// Where in the file's text the engine's start of the fragment stage
    /// is written - just after its `{` - and its end - just before its
    /// `}` - when it has one: `prologue_len` and `epilogue_len` bytes.
    open: ?u32 = null,
    close: u32 = 0,

    pub fn trespassMessage(self: Whole, gpa: Allocator, text: []const u8) Allocator.Error!?[]u8 {
        const where = self.trespass orelse return null;
        const at = lineAndColumn(text, where.offset);
        return try gpa.print("{d}:{d}: {s}: a 3D shader's fragment stage says what the surface is - ALBEDO, ALPHA and the rest - and the engine lights it", .{ at.line, at.column, where.what });
    }
};

/// The file's text, with what the engine does at the start and the end of
/// its fragment stage written on the lines of its braces, and the engine's
/// part after it. The caller owns `source`.
pub fn whole(gpa: Allocator, text: []const u8) Allocator.Error!Whole {
    return wholeAs(gpa, text, .lit);
}

/// `whole` for `variant`: a caster's stage ends by leaving out what its alpha
/// does, and writes nothing.
pub fn wholeAs(gpa: Allocator, text: []const u8, variant: Variant) Allocator.Error!Whole {
    return wholeOf(gpa, text, variant, false);
}

/// `wholeAs` for a mesh a skeleton bends, or not: a skinned one's engine
/// part reads each vertex's bones and the `Skin` block, and bends it.
pub fn wholeOf(gpa: Allocator, text: []const u8, variant: Variant, skinned: bool) Allocator.Error!Whole {
    var failure: shader.lex.Failure = undefined;
    const tokens = shader.lex.tokenize(gpa, text, &failure) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        // A file that does not even lex is left for the compiler to say so.
        else => &.{},
    };
    defer if (tokens.len != 0) gpa.free(tokens);

    var out: Whole = .{ .source = &.{}, .engine_line = 0 };
    var open: ?usize = null;
    var close: ?usize = null;
    var depth: usize = 0;
    var in_fragment = false;
    for (tokens, 0..) |token, at| switch (token.kind) {
        .kw_vertex, .kw_attribute, .kw_varying => if (out.trespass == null) {
            out.trespass = .{ .offset = token.offset, .what = token.kind.describe() };
        },
        .identifier => {
            if (std.mem.eql(u8, token.bytes, "target") and out.trespass == null)
                out.trespass = .{ .offset = token.offset, .what = "`target` is the engine's" };
            if (std.mem.eql(u8, token.bytes, "NORMAL_MAP")) out.writes_normal_map = true;
        },
        .kw_fragment => if (open == null) {
            if (at + 1 < tokens.len and tokens[at + 1].kind == .l_brace) {
                in_fragment = true;
            }
        },
        .l_brace => if (in_fragment) {
            if (depth == 0 and open == null) open = token.offset;
            depth += 1;
        },
        .r_brace => if (in_fragment and depth > 0) {
            depth -= 1;
            if (depth == 0) {
                close = token.offset;
                in_fragment = false;
            }
        },
        else => {},
    };
    if ((open == null or close == null) and tokens.len != 0 and out.trespass == null)
        out.trespass = .{ .offset = 0, .what = "there is no fragment stage" };

    var full: std.Io.Writer.Allocating = .init(gpa);
    errdefer full.deinit();
    const w = &full.writer;
    if (open != null and close != null) {
        const start = open.? + 1;
        const end = close.?;
        out.open = @intCast(start);
        out.close = @intCast(end);
        w.writeAll(text[0..start]) catch return error.OutOfMemory;
        if (variant != .solid) w.writeAll(prologue) catch return error.OutOfMemory;
        w.writeAll(text[start..end]) catch return error.OutOfMemory;
        w.writeAll(switch (variant) {
            .lit => epilogue,
            .caster => caster_epilogue,
            .solid => "",
            .geometry => geometry_epilogue,
            .debug => debug_epilogue,
            .motion => motion_epilogue,
        }) catch return error.OutOfMemory;
        w.writeAll(text[end..]) catch return error.OutOfMemory;
    } else w.writeAll(text) catch return error.OutOfMemory;
    w.writeAll("\n") catch return error.OutOfMemory;
    out.engine_line = std.mem.count(u8, full.written(), "\n") + 1;
    w.writeAll(enginePart(skinned, variant == .motion)) catch return error.OutOfMemory;
    // The material's pictures named, as every 3D shader's are, by a function
    // nothing calls: the solid caster reads none of them.
    if (variant == .solid) w.writeAll(solid_unread) catch return error.OutOfMemory;
    out.source = full.toOwnedSlice() catch return error.OutOfMemory;
    return out;
}

/// The line and column `offset` is on, from one.
fn lineAndColumn(text: []const u8, offset: u32) struct { line: usize, column: usize } {
    const at = @min(offset, text.len);
    const line = std.mem.count(u8, text[0..at], "\n") + 1;
    const start = if (std.mem.findScalarLast(u8, text[0..at], '\n')) |nl| nl + 1 else 0;
    return .{ .line = line, .column = at - start + 1 };
}

/// How a surface is drawn, past its pictures: which sides, and whether laid
/// over what is behind it. A surface cut by its alpha is solid: the shader
/// leaves out what is under the threshold.
pub const Way = struct {
    cull: Material3DData.Cull,
    blend: bool,

    pub const count = 6;

    pub fn index(self: Way) usize {
        return @as(usize, @backingInt(self.cull)) * 2 + @intFromBool(self.blend);
    }

    pub fn of(at: usize) Way {
        return .{ .cull = @fromBackingInt(@intCast(at / 2)), .blend = at % 2 == 1 };
    }
};

/// The sample counts a pipeline is made for: one, two, four and eight.
pub const sample_counts = 4;

/// A 3D shader, compiled.
pub const Compiled = struct {
    module: shader.Module,
    gpu: rhi.Shader,
    /// The file's own block, whose fields a material fills, and an entity
    /// over it.
    params: ?shader.Block = null,
    writes_normal_map: bool = false,
    /// By the count of samples it draws into - its power of two - and way:
    /// made the first time it is drawn so.
    pipelines: [sample_counts][Way.count]rhi.Pipeline = @splat(@splat(.none)),
    /// The same for a solid surface whose depth a pass before drew: tested
    /// against it as far as it and no further, and writing none.
    after_depth: [sample_counts][Way.count]rhi.Pipeline = @splat(@splat(.none)),
    /// Whether the device refused a pipeline of it: then what names it is
    /// drawn as though it named none.
    refused: bool = false,
    /// What casts its shadow: the same surface, drawn as depth alone.
    caster: Caster,
    /// The engine's own shader's caster for a surface its alpha does not
    /// cut: nothing read, nothing left out. Null for a file's own shader,
    /// whose stage may change the alpha, or where it did not compile.
    solid: ?Caster = null,
    /// Whether the file reads `TIME`: then what it casts may change while
    /// nothing moves, and a shadow it is in is drawn again every time.
    reads_time: bool = false,
    /// Whether it is the variant that bends a mesh a skeleton bends.
    skin: bool = false,
    /// What the geometry pass draws it with: compiled the first time it is
    /// drawn there, by the side culled.
    geometry: ?Caster = null,
    geometry_refused: bool = false,
    /// What the motion pass draws it with: compiled the first time it is
    /// drawn there, by the side culled.
    motion: ?Caster = null,
    motion_refused: bool = false,
    /// The surface as a debug view shows it (`Variant.debug`): compiled the
    /// first time it is drawn with one on, with pipelines of its own.
    shown: ?Shown = null,
    shown_refused: bool = false,
    /// That variant of it, compiled the first time a skinned mesh is drawn
    /// with it; see `skinnedOf`.
    skinned: ?*Compiled = null,
    skin_refused: bool = false,
    /// What it was compiled from, for that.
    gpa: Allocator,
    text: []u8 = &.{},
    label: []u8 = &.{},

    /// The caster variant, and its pipelines by the side culled.
    pub const Caster = struct {
        module: shader.Module,
        gpu: rhi.Shader,
        pipelines: [3]rhi.Pipeline = @splat(.none),
        /// Its depth drawn first into the picture's own depth, by samples
        /// and side culled.
        depth_first: [sample_counts][3]rhi.Pipeline = @splat(@splat(.none)),
        refused: bool = false,
    };

    /// The debug variant, and its pipelines as the lit one's are.
    pub const Shown = struct {
        module: shader.Module,
        gpu: rhi.Shader,
        pipelines: [sample_counts][Way.count]rhi.Pipeline = @splat(@splat(.none)),
        after_depth: [sample_counts][Way.count]rhi.Pipeline = @splat(@splat(.none)),
    };

    pub fn deinit(self: *Compiled, device: *rhi.Device) void {
        if (self.skinned) |held| {
            held.deinit(device);
            self.gpa.destroy(held);
        }
        self.gpa.free(self.text);
        self.gpa.free(self.label);
        for (self.pipelines) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
        for (self.after_depth) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
        for (self.caster.pipelines) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
        for (self.caster.depth_first) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
        if (self.solid) |*solid| {
            for (solid.pipelines) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
            for (solid.depth_first) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
            device.destroyShader(solid.gpu);
            solid.module.deinit();
        }
        for ([_]*?Caster{ &self.geometry, &self.motion }) |kept| if (kept.*) |*held| {
            for (held.pipelines) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
            device.destroyShader(held.gpu);
            held.module.deinit();
        };
        if (self.shown) |*held| {
            for (held.pipelines) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
            for (held.after_depth) |row| for (row) |pipeline| if (!pipeline.isNone()) device.destroyPipeline(pipeline);
            device.destroyShader(held.gpu);
            held.module.deinit();
        }
        device.destroyShader(self.gpu);
        device.destroyShader(self.caster.gpu);
        self.module.deinit();
        self.caster.module.deinit();
        self.* = undefined;
    }

    /// The variant that bends a mesh a skeleton bends: compiled the first
    /// time it is asked for, or null where it does not compile - such a
    /// mesh is then drawn as it was made.
    pub fn skinnedOf(self: *Compiled, device: *rhi.Device) ?*Compiled {
        if (self.skin) return self;
        if (self.skinned) |held| return held;
        if (self.skin_refused) return null;
        var problems: std.Io.Writer.Allocating = .init(self.gpa);
        defer problems.deinit();
        const made = self.gpa.create(Compiled) catch return null;
        made.* = compileWith(self.gpa, device, self.text, self.label, true, &problems.writer) catch {
            self.gpa.destroy(made);
            self.skin_refused = true;
            log.err("a 3D shader's skinned variant did not compile: {s}", .{problems.written()});
            return null;
        };
        self.skinned = made;
        return made;
    }

    /// The pipeline the geometry pass draws it with, into `geometry_format`
    /// and `depth_format`, one sample a pixel: its variant compiled the
    /// first time.
    pub fn geometryPipelineOf(self: *Compiled, device: *rhi.Device, depth_format: rhi.Format, cull: Material3DData.Cull) !rhi.Pipeline {
        if (self.geometry == null) {
            if (self.geometry_refused) return error.ShaderFailed;
            var problems: std.Io.Writer.Allocating = .init(self.gpa);
            defer problems.deinit();
            const made = compileAs(self.gpa, device, self.text, self.label, .geometry, self.skin, &problems.writer) catch |err| {
                self.geometry_refused = true;
                log.err("a 3D shader's geometry variant did not compile: {s}", .{problems.written()});
                return err;
            };
            self.geometry = .{ .module = made.module, .gpu = made.gpu };
        }
        const held = &self.geometry.?;
        const pipeline = &held.pipelines[@backingInt(cull)];
        if (!pipeline.isNone()) return pipeline.*;
        pipeline.* = makePipeline(device, &held.module, held.gpu, self.skin, .{
            .depth = .{ .test_enabled = true, .write = true, .compare = .less },
            .cull = cullOf(cull),
            .color_format = geometry_format,
            .depth_format = depth_format,
            .label = "3D geometry",
        }) catch |err| {
            self.geometry_refused = true;
            log.err("the graphics driver refused a 3D shader's geometry pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return pipeline.*;
    }

    /// The pipeline the motion pass draws it with, into `motion_format`, over
    /// the geometry pass's depth - tested against it, not written - one
    /// sample a pixel: its variant compiled the first time.
    pub fn motionPipelineOf(self: *Compiled, device: *rhi.Device, depth_format: rhi.Format, cull: Material3DData.Cull) !rhi.Pipeline {
        if (self.motion == null) {
            if (self.motion_refused) return error.ShaderFailed;
            var problems: std.Io.Writer.Allocating = .init(self.gpa);
            defer problems.deinit();
            const made = compileAs(self.gpa, device, self.text, self.label, .motion, self.skin, &problems.writer) catch |err| {
                self.motion_refused = true;
                log.err("a 3D shader's motion variant did not compile: {s}", .{problems.written()});
                return err;
            };
            self.motion = .{ .module = made.module, .gpu = made.gpu };
        }
        const held = &self.motion.?;
        const pipeline = &held.pipelines[@backingInt(cull)];
        if (!pipeline.isNone()) return pipeline.*;
        pipeline.* = makePipeline(device, &held.module, held.gpu, self.skin, .{
            .depth = .{ .test_enabled = true, .write = false, .compare = .less_equal },
            .cull = cullOf(cull),
            .color_format = motion_format,
            .depth_format = depth_format,
            .label = "3D motion",
        }) catch |err| {
            self.motion_refused = true;
            log.err("the graphics driver refused a 3D shader's motion pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return pipeline.*;
    }

    /// The pipeline it is drawn with into `color_format` and `depth_format`,
    /// with `samples` a pixel, `way`.
    pub fn pipelineOf(self: *Compiled, device: *rhi.Device, color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: Way) !rhi.Pipeline {
        const row = std.math.log2_int(u32, samples);
        const held = &self.pipelines[row][way.index()];
        if (!held.isNone()) return held.*;
        held.* = makePipeline(device, &self.module, self.gpu, self.skin, litWay(color_format, depth_format, samples, way, "3D")) catch |err| {
            self.refused = true;
            log.err("the graphics driver refused a 3D shader's pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return held.*;
    }

    /// `pipelineOf` for a solid surface whose depth `depthFirstPipelineOf`
    /// drew before: the depth test passes where it is that very depth, and
    /// writes none. A see-through one's is its own.
    pub fn afterDepthPipelineOf(self: *Compiled, device: *rhi.Device, color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: Way) !rhi.Pipeline {
        if (way.blend) return self.pipelineOf(device, color_format, depth_format, samples, way);
        const row = std.math.log2_int(u32, samples);
        const held = &self.after_depth[row][way.index()];
        if (!held.isNone()) return held.*;
        held.* = makePipeline(device, &self.module, self.gpu, self.skin, afterDepthWay(color_format, depth_format, samples, way, "3D after its depth")) catch |err| {
            log.err("the graphics driver refused a 3D shader's pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return held.*;
    }

    /// `pipelineOf`, or `afterDepthPipelineOf` with `after_depth`, for the
    /// surface as a debug view shows it: the debug variant, compiled the
    /// first time.
    pub fn shownPipelineOf(self: *Compiled, device: *rhi.Device, color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: Way, after_depth: bool) !rhi.Pipeline {
        if (self.shown == null) {
            if (self.shown_refused) return error.ShaderFailed;
            var problems: std.Io.Writer.Allocating = .init(self.gpa);
            defer problems.deinit();
            const made = compileAs(self.gpa, device, self.text, self.label, .debug, self.skin, &problems.writer) catch |err| {
                self.shown_refused = true;
                log.err("a 3D shader's debug variant did not compile: {s}", .{problems.written()});
                return err;
            };
            self.shown = .{ .module = made.module, .gpu = made.gpu };
        }
        const held = &self.shown.?;
        const after = after_depth and !way.blend;
        const row = std.math.log2_int(u32, samples);
        const pipeline = if (after) &held.after_depth[row][way.index()] else &held.pipelines[row][way.index()];
        if (!pipeline.isNone()) return pipeline.*;
        const described = if (after)
            afterDepthWay(color_format, depth_format, samples, way, "3D debug view after its depth")
        else
            litWay(color_format, depth_format, samples, way, "3D debug view");
        pipeline.* = makePipeline(device, &held.module, held.gpu, self.skin, described) catch |err| {
            self.shown_refused = true;
            log.err("the graphics driver refused a 3D shader's debug pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return pipeline.*;
    }

    /// The pipeline a solid surface's depth is drawn with before its light,
    /// into the picture's own depth: the caster's, with no push back.
    pub fn depthFirstPipelineOf(self: *Compiled, device: *rhi.Device, depth_format: rhi.Format, samples: u32, cull: Material3DData.Cull, solid: bool) !rhi.Pipeline {
        const caster = self.casterFor(solid);
        const row = std.math.log2_int(u32, samples);
        const held = &caster.depth_first[row][@backingInt(cull)];
        if (!held.isNone()) return held.*;
        held.* = makePipeline(device, &caster.module, caster.gpu, self.skin, .{
            .depth = .{ .test_enabled = true, .write = true, .compare = .less },
            .cull = cullOf(cull),
            .color_format = null,
            .depth_format = depth_format,
            .samples = samples,
            .label = "3D depth first",
        }) catch |err| {
            log.err("the graphics driver refused a 3D shader's depth pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return held.*;
    }

    /// The pipeline what it draws casts a shadow with, into a `depth_format`
    /// atlas: depth alone, pushed back by its slope, so a surface does not
    /// shadow itself.
    pub fn casterPipelineOf(self: *Compiled, device: *rhi.Device, depth_format: rhi.Format, cull: Material3DData.Cull, solid: bool) !rhi.Pipeline {
        const caster = self.casterFor(solid);
        const held = &caster.pipelines[@backingInt(cull)];
        if (!held.isNone()) return held.*;
        held.* = makePipeline(device, &caster.module, caster.gpu, self.skin, .{
            .depth = .{ .test_enabled = true, .write = true, .compare = .less, .slope_bias = caster_slope_bias },
            .cull = cullOf(cull),
            .color_format = null,
            .depth_format = depth_format,
            .label = "3D shadow",
        }) catch |err| {
            caster.refused = true;
            log.err("the graphics driver refused a 3D shader's shadow pipeline: {s}", .{device.diagnostics()});
            return err;
        };
        return held.*;
    }

    /// The caster a surface's depth is drawn with: the solid one for a
    /// surface its alpha does not cut, where there is one.
    pub fn casterFor(self: *Compiled, solid: bool) *Caster {
        if (solid) if (self.solid) |*held| return held;
        return &self.caster;
    }
};

/// How far what casts a shadow is pushed back, times its depth's slope.
pub const caster_slope_bias = 1.5;

/// What a 3D pipeline is drawn into, and how.
const PipelineWay = struct {
    blend: rhi.BlendState = .solid,
    depth: rhi.DepthState,
    cull: rhi.CullMode,
    color_format: ?rhi.Format,
    depth_format: rhi.Format,
    samples: u32 = 1,
    label: []const u8,
};

/// How a lit surface is drawn `way`: see-through ones tested against the
/// solid ones, writing no depth - one behind another still shows through.
fn litWay(color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: Way, label: []const u8) PipelineWay {
    const see_through = way.blend;
    return .{
        .blend = if (see_through) .alpha else .solid,
        .depth = .{ .test_enabled = true, .write = !see_through, .compare = .less },
        .cull = cullOf(way.cull),
        .color_format = color_format,
        .depth_format = depth_format,
        .samples = samples,
        .label = label,
    };
}

/// How a solid surface is lit after its depth was drawn: where it is that
/// very depth, writing none.
fn afterDepthWay(color_format: rhi.Format, depth_format: rhi.Format, samples: u32, way: Way, label: []const u8) PipelineWay {
    return .{
        .depth = .{ .test_enabled = true, .write = false, .compare = .less_equal },
        .cull = cullOf(way.cull),
        .color_format = color_format,
        .depth_format = depth_format,
        .samples = samples,
        .label = label,
    };
}

fn makePipeline(device: *rhi.Device, module: *shader.Module, gpu: rhi.Shader, skinned: bool, way: PipelineWay) !rhi.Pipeline {
    var attributes: [16]rhi.VertexAttribute = undefined;
    var strides: [3]u32 = @splat(0);
    for (module.attributes, 0..) |a, i| {
        const buffer = bufferOf(a.name);
        const format = vertexFormat(a.name, a.ty).?;
        attributes[i] = .{ .location = a.location, .format = format, .offset = strides[buffer], .buffer = buffer };
        strides[buffer] += format.size();
    }
    std.debug.assert(strides[0] == @sizeOf(mesh.Vertex));
    std.debug.assert(strides[1] == @sizeOf(Instance));
    std.debug.assert(strides[2] == if (skinned) @as(u32, @sizeOf(mesh.SkinVertex)) else 0);
    const buffers = [_]rhi.VertexBufferLayout{
        .{ .stride = strides[0] },
        .{ .stride = strides[1], .step = .instance },
        .{ .stride = strides[2] },
    };
    return device.createPipeline(.{
        .shader = gpu,
        .attributes = attributes[0..module.attributes.len],
        .buffers = buffers[0..if (skinned) 3 else 2],
        .topology = .triangles,
        .blend = way.blend,
        .depth = way.depth,
        .cull = way.cull,
        .front_face = .ccw,
        .color_format = way.color_format,
        .depth_format = way.depth_format,
        .samples = way.samples,
        .uniform_blocks = try blockNames(module),
        .textures = (try module.textureNames()).?,
        .label = way.label,
    });
}

/// Its blocks' names by slot: none at the file's own slot when it has no
/// block there, which the device binds nothing to.
fn blockNames(module: *shader.Module) ![]const [:0]const u8 {
    const arena = module.arena.allocator();
    const names = try arena.alloc([:0]const u8, @max(shadows_slot, probes_slot, skin_slot, previous_skin_slot, fog_volumes.slot, decals.slot, reflections_slot, volume_slot) + 1);
    @memset(names, "");
    for (module.blocks) |block| names[block.slot] = try arena.dupeSentinel(u8, block.name, 0);
    return names;
}

fn cullOf(cull: Material3DData.Cull) rhi.CullMode {
    return switch (cull) {
        .back => .back,
        .front => .front,
        .disabled => .none,
    };
}

/// Which attributes are the mesh's own, which its skin's - a third buffer -
/// and which per instance.
fn bufferOf(name: []const u8) u32 {
    if (std.mem.startsWith(u8, name, "VERTEX_")) return 0;
    if (std.mem.startsWith(u8, name, "SKIN_")) return 2;
    return 1;
}

/// What an attribute is read as: its type's floats, but a vertex's colour
/// and its bones, which are four bytes.
fn vertexFormat(name: []const u8, ty: shader.Type) ?rhi.VertexFormat {
    if (std.mem.eql(u8, name, "VERTEX_COLOR") or std.mem.eql(u8, name, "SKIN_JOINTS")) return .ubyte4_norm;
    return switch (ty) {
        .float => .float,
        .vec2 => .float2,
        .vec3 => .float3,
        .vec4 => .float4,
        else => null,
    };
}

/// Compile a `.shader3d` file's text - `plain` for the engine's own - with
/// the engine's part in it. What is wrong with it is written to
/// `problems`, at the file's own lines, and is `error.ShaderFailed`.
/// Its pipelines are made when it is first drawn.
pub fn compile(gpa: Allocator, device: *rhi.Device, text: []const u8, label: []const u8, problems: *std.Io.Writer) (error{ShaderFailed} || Allocator.Error || rhi.Error)!Compiled {
    return compileWith(gpa, device, text, label, false, problems);
}

/// `compile`, as the variant that bends a mesh a skeleton bends or not.
fn compileWith(gpa: Allocator, device: *rhi.Device, text: []const u8, label: []const u8, skinned: bool, problems: *std.Io.Writer) (error{ShaderFailed} || Allocator.Error || rhi.Error)!Compiled {
    var lit = try compileAs(gpa, device, text, label, .lit, skinned, problems);
    errdefer {
        device.destroyShader(lit.gpu);
        lit.module.deinit();
    }
    // The caster is the same file: what is wrong with it was said above.
    var caster = try compileAs(gpa, device, text, label, .caster, skinned, problems);
    errdefer {
        device.destroyShader(caster.gpu);
        caster.module.deinit();
    }
    // The engine's own reads nothing for a solid surface's depth. One that
    // does not compile leaves its depth to the caster.
    var solid: ?Compiled.Caster = null;
    if (std.mem.eql(u8, text, plain)) {
        var quiet: std.Io.Writer.Allocating = .init(gpa);
        defer quiet.deinit();
        if (compileAs(gpa, device, text, label, .solid, skinned, &quiet.writer)) |made| {
            solid = .{ .module = made.module, .gpu = made.gpu };
        } else |err| switch (err) {
            error.OutOfMemory => return error.OutOfMemory,
            else => log.warn("the engine's solid caster did not compile, and solid surfaces' depth reads their pictures: {s}", .{quiet.written()}),
        }
    }
    errdefer if (solid) |*held| {
        device.destroyShader(held.gpu);
        held.module.deinit();
    };
    const own_text = try gpa.dupe(u8, text);
    errdefer gpa.free(own_text);
    const own_label = try gpa.dupe(u8, label);
    return .{
        .module = lit.module,
        .gpu = lit.gpu,
        .params = lit.params,
        .writes_normal_map = lit.writes_normal_map,
        .caster = .{ .module = caster.module, .gpu = caster.gpu },
        .solid = solid,
        .reads_time = std.mem.find(u8, text, "TIME") != null,
        .skin = skinned,
        .gpa = gpa,
        .text = own_text,
        .label = own_label,
    };
}

const Variant3D = struct {
    module: shader.Module,
    gpu: rhi.Shader,
    params: ?shader.Block,
    writes_normal_map: bool,
};

fn compileAs(gpa: Allocator, device: *rhi.Device, text: []const u8, label: []const u8, variant: Variant, skinned: bool, problems: *std.Io.Writer) (error{ShaderFailed} || Allocator.Error || rhi.Error)!Variant3D {
    const built = try wholeOf(gpa, text, variant, skinned);
    defer gpa.free(built.source);
    if (try built.trespassMessage(gpa, text)) |message| {
        defer gpa.free(message);
        problems.print("{s}\n", .{message}) catch {};
        return error.ShaderFailed;
    }
    var said: std.Io.Writer.Allocating = .init(gpa);
    defer said.deinit();
    var module = shader.compileWith(gpa, built.source, &said.writer, .{ .depth_only = variant == .caster or variant == .solid }) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        error.CompileFailed => {
            material.tellOfLines(said.written(), built.engine_line, problems);
            return error.ShaderFailed;
        },
    };
    errdefer module.deinit();

    // One block of its own, at its slot, and no textures but the engine's.
    var params: ?shader.Block = null;
    for (module.blocks) |block| {
        if (block.slot < params_slot or block.slot == shadows_slot or block.slot == probes_slot or block.slot == fog_volumes.slot or block.slot == decals.slot or block.slot == reflections_slot or block.slot == volume_slot or (skinned and (block.slot == skin_slot or block.slot == previous_skin_slot))) continue;
        if (block.slot != params_slot or params != null) {
            problems.print("a 3D shader's own numbers are one uniform block, at slot {d}: `{s}` is at {d}\n", .{ params_slot, block.name, block.slot }) catch {};
            return error.ShaderFailed;
        }
        params = block;
    }
    if (module.textures.len != texture_count) {
        problems.writeAll("a 3D shader reads the material's pictures; textures of its own are not here yet\n") catch {};
        return error.ShaderFailed;
    }
    checkLayout(&module);
    if (skinned) std.debug.assert(module.block("Skin").?.size == @sizeOf(Skin));

    const gpu = device.createShader(.{
        .glsl = .{ .vertex = module.glsl.vertex, .fragment = module.glsl.fragment },
        .glsl_es = .{ .vertex = module.glsl_es.vertex, .fragment = module.glsl_es.fragment },
        .hlsl = .{ .vertex = module.hlsl.vertex, .fragment = module.hlsl.fragment },
        .spirv = .{ .vertex = module.spirv.vertex, .fragment = module.spirv.fragment },
        .label = label,
    }) catch |err| {
        problems.print("the graphics driver refused it: {s}\n", .{device.diagnostics()}) catch {};
        return err;
    };
    return .{ .module = module, .gpu = gpu, .params = params, .writes_normal_map = built.writes_normal_map };
}

/// The blocks are where the engine writes them.
fn checkLayout(module: *const shader.Module) void {
    const frame = module.block("Frame").?;
    inline for (.{
        .{ "VIEW_PROJECTION", "view_projection" }, .{ "CAMERA_POSITION", "camera_position" }, .{ "CAMERA_FORWARD", "camera_forward" },
        .{ "SUN_DIRECTIONS", "sun_directions" },   .{ "SUN_COLORS", "sun_colors" },           .{ "AMBIENT", "ambient" },
        .{ "FOG_COLOR", "fog_color" },             .{ "FOG_HEIGHT", "fog_height" },           .{ "SCREEN", "screen" },
        .{ "TIME", "time" },                       .{ "CLOUDS", "clouds" },                   .{ "CLOUD_SHAPE", "cloud_shape" },
        .{ "FRONT_LAYER", "front_layer" },         .{ "AO_STRENGTH", "ao_strength" },         .{ "AO_LIGHT", "ao_light" },         .{ "DEBUG_VIEW", "debug_view" },         .{ "INDIRECT", "indirect" },
        .{ "PREVIOUS_VIEW_PROJECTION", "previous_view_projection" }, .{ "JITTER", "jitter" }, .{ "NOISE", "noise" }, .{ "FOG_GRID", "fog_grid" },
    }) |pair| std.debug.assert(frame.offsetOf(pair[0]).? == @offsetOf(Frame, pair[1]));
    std.debug.assert(frame.size <= @sizeOf(Frame));
    const look = module.block("Material").?;
    inline for (.{
        .{ "ALBEDO_COLOR", "albedo_color" }, .{ "EMISSION_COLOR", "emission_color" }, .{ "UV_PLACE", "uv_place" },
        .{ "SURFACE", "surface" },           .{ "FEEL", "feel" },                     .{ "FACING", "facing" }, .{ "COAT", "coat" },
    }) |pair| std.debug.assert(look.offsetOf(pair[0]).? == @offsetOf(Look, pair[1]));
    std.debug.assert(look.size == @sizeOf(Look));
    const lights = module.block("Lights").?;
    inline for (.{ .{ "LIGHT_PLACES", "places" }, .{ "LIGHT_COLORS", "colors" }, .{ "LIGHT_AIMS", "aims" }, .{ "LIGHT_CONES", "cones" }, .{ "LIGHT_UPS", "ups" }, .{ "LIGHT_COOKIES", "cookies" }, .{ "LIGHT_AIR", "air" }, .{ "LIGHT_LOBES", "lobes" } }) |pair| {
        std.debug.assert(lights.offsetOf(pair[0]).? == @offsetOf(Lights, pair[1]));
    }
    std.debug.assert(lights.size == @sizeOf(Lights));
    const shadows = module.block("Shadows").?;
    inline for (.{
        .{ "SHADOW_MATRICES", "matrices" }, .{ "SHADOW_RECTS", "rects" },          .{ "SHADOW_VIEWS", "views" },
        .{ "LAMP_SHADOWS", "lamps" },       .{ "LAMP_SOFTNESS", "lamp_softness" }, .{ "SUN_SHADOWS", "suns" },
        .{ "SUN_SPLITS", "sun_splits" },    .{ "SUN_SOFTNESS", "sun_softness" },   .{ "SHADOW_ATLAS", "atlas" },
    }) |pair| std.debug.assert(shadows.offsetOf(pair[0]).? == @offsetOf(shadows3d.Shadows, pair[1]));
    std.debug.assert(shadows.size == @sizeOf(shadows3d.Shadows));
    std.debug.assert(module.textures[shadow_map_slot].shadow and !module.textures[shadow_depth_slot].shadow);
    const probes = module.block("Probes").?;
    std.debug.assert(probes.offsetOf("PROBE_SAMPLES").? == @offsetOf(Probes, "samples"));
    std.debug.assert(probes.offsetOf("GI_ENERGY").? == @offsetOf(Probes, "energy"));
    std.debug.assert(probes.size == @sizeOf(Probes));
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

test "the blocks and an instance are laid out as the shader reads them" {
    try testing.expectEqual(@as(usize, 464), @sizeOf(Frame));
    try testing.expectEqual(@as(usize, 112), @sizeOf(Look));
    try testing.expectEqual(@as(usize, 13568), @sizeOf(Lights));
    // Under the sixteen kilobytes every device binds a block of.
    try testing.expect(@sizeOf(shadows3d.Shadows) <= 16384);
    try testing.expectEqual(@as(usize, 128), @sizeOf(Instance));
    try testing.expectEqual(@as(usize, 60), @sizeOf(mesh.Vertex));
    try testing.expect(@sizeOf(Probes) <= 16384);
    // As many bones as a vertex names, and under the sixteen kilobytes too.
    try testing.expectEqual(@as(usize, 12288), @sizeOf(Skin));
    try testing.expectEqual(@as(usize, 20), @sizeOf(mesh.SkinVertex));
    for (0..Way.count) |at| try testing.expectEqual(at, Way.of(at).index());
}

test "the area lights' table turns a gloss the right way up" {
    for (area_lobes.table, 0..) |cell, at| {
        // Its determinant is above nought: a rectangle's corners stay in turn.
        try testing.expect(cell[0] > 0 and cell[2] > 0);
        try testing.expect(cell[0] > cell[1] * cell[3] * 0.001);
        // Seen from straight on, a gloss leans no way.
        if (at < area_lobes.side) {
            try testing.expectApproxEqAbs(cell[0], cell[2], 0.01);
            try testing.expectApproxEqAbs(@as(f32, 0), cell[1], 0.01);
            try testing.expectApproxEqAbs(@as(f32, 0), cell[3], 0.01);
        }
    }
}

test "a shader's skinned variant is compiled when first asked for, for every backend, and kept" {
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    var problems: std.Io.Writer.Allocating = .init(testing.allocator);
    defer problems.deinit();
    var own = try compile(testing.allocator, &device, plain, "plain", &problems.writer);
    defer own.deinit(&device);
    try testing.expect(own.skinned == null);

    const skinned = own.skinnedOf(&device).?;
    try testing.expect(skinned.skin);
    try testing.expectEqual(skinned, own.skinnedOf(&device).?);
    try testing.expectEqual(skinned, skinned.skinnedOf(&device).?);
    // Its bones at the last two places, and its block at its slot.
    var found: u32 = 0;
    for (skinned.module.attributes) |a| {
        if (std.mem.eql(u8, a.name, "SKIN_JOINTS")) found += @intFromBool(a.location == 14);
        if (std.mem.eql(u8, a.name, "SKIN_WEIGHTS")) found += @intFromBool(a.location == 15);
    }
    try testing.expectEqual(@as(u32, 2), found);
    try testing.expectEqual(@as(u32, skin_slot), skinned.module.block("Skin").?.slot);
    for ([_][]const u8{ skinned.module.glsl.vertex, skinned.module.glsl_es.vertex, skinned.module.hlsl.vertex }) |source| {
        try testing.expect(std.mem.find(u8, source, "BONES") != null);
    }
    try testing.expect(skinned.module.spirv.vertex.len > 0);
    try testing.expect(skinned.caster.module.block("Skin") != null);
    // Its pipelines take the third buffer; the plain ones do not.
    _ = try skinned.pipelineOf(&device, .rgba16_float, .depth32_float, 1, .{ .cull = .back, .blend = false });
    _ = try skinned.casterPipelineOf(&device, .depth32_float, .back, false);
    _ = try skinned.casterPipelineOf(&device, .depth32_float, .back, true);
    _ = try own.pipelineOf(&device, .rgba16_float, .depth32_float, 1, .{ .cull = .back, .blend = false });
}

test "the motion variant, plain and bent, compiles for every backend: where a vertex is now and was, by last frame's bones for a bent one" {
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    var problems: std.Io.Writer.Allocating = .init(testing.allocator);
    defer problems.deinit();
    var own = try compile(testing.allocator, &device, plain, "plain", &problems.writer);
    defer own.deinit(&device);
    try testing.expect(own.motion == null);
    _ = try own.motionPipelineOf(&device, .depth32_float, .back);
    const moving = own.motion.?;
    for ([_][]const u8{ moving.module.glsl.vertex, moving.module.glsl_es.vertex, moving.module.hlsl.vertex }) |source| {
        try testing.expect(std.mem.find(u8, source, "PREVIOUS_VIEW_PROJECTION") != null);
        try testing.expect(std.mem.find(u8, source, "PREVIOUS_BONES") == null);
    }
    try testing.expect(moving.module.spirv.vertex.len > 0);
    // The lit variant has none of it.
    try testing.expect(std.mem.find(u8, own.module.glsl.vertex, "MOTION_BEFORE") == null);

    const skinned = own.skinnedOf(&device).?;
    _ = try skinned.motionPipelineOf(&device, .depth32_float, .disabled);
    const bent = skinned.motion.?;
    try testing.expectEqual(@as(u32, previous_skin_slot), bent.module.block("PreviousSkin").?.slot);
    try testing.expectEqual(@as(u32, skin_slot), bent.module.block("Skin").?.slot);
    try testing.expect(std.mem.find(u8, bent.module.hlsl.vertex, "PREVIOUS_BONES") != null);
}

/// The stage's entry and what follows it: what it calls, not every
/// function the module has.
fn entryOf(source: []const u8) []const u8 {
    return source[std.mem.find(u8, source, " main(").?..];
}

test "the lit surface sums its lights in loops kept loops, and a debug view is a variant of its own, compiled when first drawn" {
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    var problems: std.Io.Writer.Allocating = .init(testing.allocator);
    defer problems.deinit();
    var own = try compile(testing.allocator, &device, plain, "plain", &problems.writer);
    defer own.deinit(&device);

    // Its suns and its lamps, each a loop d3dcompiler keeps a loop, and none
    // of the debug views.
    try testing.expect(std.mem.count(u8, own.module.hlsl.fragment, "[loop] for (") >= 2);
    try testing.expect(std.mem.find(u8, entryOf(own.module.hlsl.fragment), "litDebug(") == null);
    try testing.expect(std.mem.find(u8, entryOf(own.module.hlsl.fragment), "lit(") != null);
    try testing.expect(own.shown == null);

    // The first pipeline of a debug view compiles its variant - for every
    // backend - and every one after it is of the same.
    const way: Way = .{ .cull = .back, .blend = false };
    _ = try own.shownPipelineOf(&device, .rgba16_float, .depth32_float, 1, way, false);
    const shown = own.shown.?;
    try testing.expect(std.mem.find(u8, entryOf(shown.module.hlsl.fragment), "litDebug(") != null);
    try testing.expect(std.mem.find(u8, entryOf(shown.module.glsl.fragment), "litDebug(") != null);
    try testing.expect(shown.module.spirv.fragment.len > 0);
    _ = try own.shownPipelineOf(&device, .rgba16_float, .depth32_float, 1, way, true);
    _ = try own.shownPipelineOf(&device, .rgba16_float, .depth32_float, 1, .{ .cull = .back, .blend = true }, true);
    try testing.expectEqual(shown.gpu, own.shown.?.gpu);
}

test "the engine's own shader and a file's compile for every backend, with the file's own numbers" {
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    var problems: std.Io.Writer.Allocating = .init(testing.allocator);
    defer problems.deinit();

    var own = compile(testing.allocator, &device, plain, "plain", &problems.writer) catch |err| {
        std.debug.print("{s}\n", .{problems.written()});
        return err;
    };
    defer own.deinit(&device);
    try testing.expect(own.params == null);
    try testing.expect(!own.writes_normal_map);

    var waving = compile(testing.allocator, &device,
        \\uniform Look : 3 {
        \\    float speed = 0.5;
        \\}
        \\fragment {
        \\    ALBEDO = ALBEDO * (0.5 + 0.5 * sin(WORLD_POSITION.y - TIME * speed));
        \\    NORMAL_MAP = vec3(0.5, 0.5, 1.0);
        \\    ROUGHNESS = 0.2;
        \\}
    , "waving", &problems.writer) catch |err| {
        std.debug.print("{s}\n", .{problems.written()});
        return err;
    };
    defer waving.deinit(&device);
    try testing.expectEqualStrings("speed", waving.params.?.fields[0].name);
    try testing.expect(waving.writes_normal_map);

    var templated = try compile(testing.allocator, &device, template, "template", &problems.writer);
    defer templated.deinit(&device);
    try testing.expectEqualStrings("tint", templated.params.?.fields[0].name);
}

test "a mistake is at the file's own line, and what is the engine's is said to be" {
    var device = try rhi.Device.init(testing.allocator, .{ .backend = .none });
    defer device.deinit();
    var problems: std.Io.Writer.Allocating = .init(testing.allocator);
    defer problems.deinit();

    try testing.expectError(error.ShaderFailed, compile(testing.allocator, &device,
        \\fragment {
        \\    ALBEDO = 1.0 + vec2(1.0);
        \\}
    , "broken", &problems.writer));
    try testing.expect(std.mem.startsWith(u8, problems.written(), "2:"));

    problems.clearRetainingCapacity();
    try testing.expectError(error.ShaderFailed, compile(testing.allocator, &device,
        \\fragment {
        \\    target = vec4(1.0);
        \\}
    , "target", &problems.writer));
    try testing.expect(std.mem.find(u8, problems.written(), "2:5: `target` is the engine's") != null);

    problems.clearRetainingCapacity();
    try testing.expectError(error.ShaderFailed, compile(testing.allocator, &device,
        \\uniform Mine : 4 { float x = 1.0; }
        \\fragment {
        \\    ALBEDO = vec3(x);
        \\}
    , "slot", &problems.writer));

    problems.clearRetainingCapacity();
    try testing.expectError(error.ShaderFailed, compile(testing.allocator, &device, "const float X = 1.0;\n", "empty", &problems.writer));
    try testing.expect(std.mem.find(u8, problems.written(), "no fragment stage") != null);
}
