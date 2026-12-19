// SPDX-License-Identifier: MIT OR Apache-2.0

//! An avatar's own materials - VRM's MToon - read from what `gltf.zig`
//! keeps of a model's JSON into one `MToon`, as 1.0 says it: a 1.0's from
//! each material's `VRMC_materials_mtoon`, a 0.x's from its root's
//! `VRM.materialProperties`, turned into 1.0's as 1.0's readers turn it -
//! its colours into linear light, its shade's shift and toony into 1.0's,
//! its light from everywhere's intensity into how even it is, its outline
//! from centimetres. Plain data, read on any thread.
//!
//! The shadings there are draw it two ways. The toon draws it as near as it
//! comes - `MToon.toon` - with what it has of MToon's: a colour, a shade
//! that tints the light from everywhere, one edge between the two as soft
//! as MToon's, a rim and an outline. Any other draws the glTF material the
//! file gives in its place, as it draws any model's. What either way does
//! not show is a `Lost`, in words by `Lost.words`.
//!
//! A 0.x keeps its pictures in its own properties: `layOldPictures` lays
//! them on its glTF materials where those name none, as the model is read,
//! so its normal maps are read as normals.

const std = @import("std");
const testing = std.testing;

const json = @import("fluxion_json");

const Color = @import("../math/color.zig").Color;
const Material3D = @import("../render/render3d_components.zig").Material3DData;
const gltf = @import("gltf.zig");

/// How an outline's width is measured: in metres of the world, or as a
/// share of the screen's height.
pub const OutlineWidth = enum { none, world, screen };

/// What a 0.x says in its properties of what a 1.0 keeps in its glTF
/// material: a 0.x's MToon reads these, not the glTF material's.
pub const Old = struct {
    /// The light it gives off, linear.
    emission: [3]f32 = .{ 0, 0, 0 },
    normal_scale: f32 = 1,
    transparency: Material3D.Transparency = .disabled,
    cutoff: f32 = 0.5,
    double_sided: bool = false,
    uv_scale: [2]f32 = .{ 1, 1 },
    uv_offset: [2]f32 = .{ 0, 0 },
};

/// A material's MToon, as 1.0 says it, its colours in linear light. Each
/// is 1.0's own default where the file gives none.
pub const MToon = struct {
    /// Its colour and alpha: a 1.0's is its glTF material's.
    base: [4]f32 = .{ 1, 1, 1, 1 },
    /// Its colour where it is turned from the light, and whether a picture
    /// is laid over that.
    shade: [3]f32 = .{ 1, 1, 1 },
    shade_picture: bool = false,
    /// How far along the light its shade begins, a picture adding to it,
    /// and how hard the edge is: nought soft over all of it, one a step.
    shift: f32 = 0,
    shift_picture: bool = false,
    toony: f32 = 0.9,
    /// How evenly it takes the light from everywhere: one the same from
    /// every way.
    gi_equalization: f32 = 0.9,
    /// What a picture of a lit sphere adds, by the way it faces.
    matcap: [3]f32 = .{ 1, 1, 1 },
    matcap_picture: bool = false,
    /// The light along its edges: its colour, how close to the edge, how
    /// far in it lifts, how much of it is the light's, and a picture over it.
    rim_color: [3]f32 = .{ 0, 0, 0 },
    rim_power: f32 = 5,
    rim_lift: f32 = 0,
    rim_mix: f32 = 1,
    rim_picture: bool = false,
    outline: OutlineWidth = .none,
    /// In metres, or a share of the screen's height, as `outline` says.
    outline_width: f32 = 0,
    outline_picture: bool = false,
    outline_color: [3]f32 = .{ 0, 0, 0 },
    /// How much of its outline's colour is the light's.
    outline_mix: f32 = 1,
    /// How fast its pictures move across it, and turn.
    uv_scroll: [2]f32 = .{ 0, 0 },
    uv_rotation: f32 = 0,
    /// Whether, seen through, it writes its depth all the same.
    z_write: bool = false,
    /// How many places before or after the rest its see-through layers are
    /// drawn: -9 to 9.
    queue_offset: i32 = 0,
    /// A 0.x's own, which 1.0 has no place for: how much of a shadow falls
    /// on it, how much of a light's colour it drops.
    receive_shadow: f32 = 1,
    light_attenuation: f32 = 0,
    /// A 0.x's: what 1.0 keeps in the glTF material. Null for a 1.0's.
    old: ?Old = null,

    /// It drawn by the toon, `look` - its glTF material, its pictures laid
    /// or to be - as near as the toon comes: its colour and pictures as they
    /// are, its shade a tint of the light from everywhere, one edge half-way
    /// along the light as soft as its own, its rim and its outline. An
    /// outline in metres is as wide as it is where a metre fills the
    /// screen's height. Nothing of it is metal.
    pub fn toon(self: MToon, look: Material3D) Material3D {
        var out = look;
        if (self.old) |old| {
            out.albedo_color = Color.fromLinear(self.base[0], self.base[1], self.base[2], self.base[3]);
            const glow = glowOf(old.emission);
            out.emission = glow.color;
            out.emission_energy = glow.energy;
            out.normal_scale = old.normal_scale;
            out.transparency = old.transparency;
            out.alpha_scissor_threshold = old.cutoff;
            out.cull = if (old.double_sided) .disabled else .back;
            out.uv_scale = .init(old.uv_scale[0], old.uv_scale[1]);
            out.uv_offset = .init(old.uv_offset[0], old.uv_offset[1]);
        }
        out.shading = .toon;
        out.unshaded = false;
        out.metallic = 0;
        out.roughness = 1;
        // Its unlit side is its colour times the tint: its shade, where the
        // pictures under both are one.
        var tint: [3]f32 = undefined;
        for (&tint, self.shade, self.base[0..3]) |*held, shade, base| held.* = if (base > 0.0001) shade / base else 1;
        const rim = maxOf(self.rim_color);
        const rim_color: [3]f32 = if (rim > 0) .{ self.rim_color[0] / rim, self.rim_color[1] / rim, self.rim_color[2] / rim } else .{ 1, 1, 1 };
        out.toon = .{
            .bands = 1,
            // MToon's edge goes over `2 - 2 * toony` of the light, the toon's
            // over twice its softness.
            .band_softness = std.math.clamp(1 - self.toony, 0, 0.5),
            .shadow_tint = Color.fromLinear(tint[0], tint[1], tint[2], 1),
            .highlight = 0,
            .rim = rim,
            .rim_width = rimWidth(self.rim_power, self.rim_lift),
            .rim_color = Color.fromLinear(rim_color[0], rim_color[1], rim_color[2], 1),
            .outline = self.outline != .none and self.outline_width > 0,
            // In pixels of a picture 1080 high.
            .outline_width = self.outline_width * 1080,
            .outline_color = Color.fromLinear(self.outline_color[0], self.outline_color[1], self.outline_color[2], 1),
        };
        return out;
    }

    /// What the toon does not show of it.
    pub fn lostAsToon(self: MToon) Lost {
        const outlined = self.outline != .none and self.outline_width > 0;
        return .{
            .shade_lamps = true,
            .shade_picture = self.shade_picture,
            // The toon's edge is half-way along the light; MToon's is where
            // the light is minus its shift.
            .shift = @abs(self.shift + 0.5) > 0.05 or self.shift_picture,
            .gi_equalization = self.gi_equalization > 0,
            .matcap = self.hasMatcap(),
            .rim_detail = maxOf(self.rim_color) > 0 and (self.rim_picture or self.rim_mix < 1),
            .outline_metres = outlined and self.outline == .world,
            .outline_picture = outlined and self.outline_picture,
            .outline_lit = outlined and self.outline_mix > 0,
            .uv_animation = self.moves(),
            .z_write = self.z_write,
            .queue = self.queue_offset != 0,
            .old_light = self.receive_shadow != 1 or self.light_attenuation != 0,
        };
    }

    /// What the glTF material the file gives in its place does not show
    /// of it.
    pub fn lostAsFallback(self: MToon) Lost {
        return .{
            .toon_shading = true,
            .matcap = self.hasMatcap(),
            .rim = maxOf(self.rim_color) > 0,
            .outline = self.outline != .none and self.outline_width > 0,
            .uv_animation = self.moves(),
            .z_write = self.z_write,
            .queue = self.queue_offset != 0,
        };
    }

    fn hasMatcap(self: MToon) bool {
        return self.matcap_picture and maxOf(self.matcap) > 0;
    }

    fn moves(self: MToon) bool {
        return self.uv_scroll[0] != 0 or self.uv_scroll[1] != 0 or self.uv_rotation != 0;
    }
};

/// What of an MToon a shading does not show.
pub const Lost = packed struct(u16) {
    /// All of its toon look: the glTF material in its place drawn instead.
    toon_shading: bool = false,
    /// Its shaded side lit by lamps: the toon's takes only the light from
    /// everywhere.
    shade_lamps: bool = false,
    shade_picture: bool = false,
    shift: bool = false,
    gi_equalization: bool = false,
    matcap: bool = false,
    rim: bool = false,
    /// Its rim's picture, and its rim's colour as it is, not the light's.
    rim_detail: bool = false,
    outline: bool = false,
    /// Its outline's width in metres: drawn in pixels.
    outline_metres: bool = false,
    outline_picture: bool = false,
    outline_lit: bool = false,
    uv_animation: bool = false,
    z_write: bool = false,
    queue: bool = false,
    /// A 0.x's own shadow rate and light colour attenuation.
    old_light: bool = false,

    /// What either says.
    pub fn with(self: Lost, other: Lost) Lost {
        return @bitCast(@as(u16, @bitCast(self)) | @as(u16, @bitCast(other)));
    }

    pub fn isEmpty(self: Lost) bool {
        return @as(u16, @bitCast(self)) == 0;
    }

    /// What it says, in words, into `buffer`: "matcaps, rims". Cut short
    /// where `buffer` ends.
    pub fn words(self: Lost, buffer: []u8) []const u8 {
        var writer: std.Io.Writer = .fixed(buffer);
        var first = true;
        inline for (@typeInfo(Lost).@"struct".field_names, 0..) |name, at| if (@field(self, name)) {
            if (!first) writer.writeAll(", ") catch break;
            writer.writeAll(lost_words[at]) catch break;
            first = false;
        };
        return writer.buffered();
    }
};

/// `Lost`'s fields in words, in their order.
const lost_words = [_][]const u8{
    "the toon look",
    "lamps' light on the shaded side",
    "shade pictures",
    "where the shade begins",
    "how evenly the light from everywhere falls",
    "matcaps",
    "rims",
    "rim pictures and unlit rims",
    "outlines",
    "outline widths in metres (drawn as where a metre fills the screen)",
    "outline width pictures",
    "lit outlines",
    "moving pictures",
    "depth written through transparency",
    "the order of see-through layers",
    "shadow rate and light colour attenuation",
};

comptime {
    if (lost_words.len != @typeInfo(Lost).@"struct".field_names.len) @compileError("each of Lost's fields has its words");
}

/// Material `at` of `model`'s MToon, or null for one with none: a 1.0's
/// from its own extension; a 0.x's from the root's properties at its place
/// among them, as 0.x writers keep them, where their shader is MToon - an
/// unlit one is the glTF material in its place.
pub fn of(model: *const gltf.Model, at: usize) ?MToon {
    if (at >= model.materials.len) return null;
    const one = model.materials[at].extensions.get("VRMC_materials_mtoon");
    if (one != .null) {
        var out = oneOf(one);
        if (at < model.doc.materials.len) out.base = model.doc.materials[at].pbrMetallicRoughness.baseColorFactor;
        return out;
    }
    const all = oldProperties(model);
    const given = all.get(at);
    if (!isOldMToon(given)) return null;
    return oldOf(all, given);
}

/// Lay on each of a 0.x's MToon materials in `model` the pictures its
/// properties name - its colour's, its normal map, its glow's - where its
/// glTF material names none. Before its pictures are read, so its normal
/// maps are read as normals.
pub fn layOldPictures(model: *gltf.Model) void {
    const all = oldProperties(model);
    if (all == .null) return;
    for (model.materials, 0..) |*material, at| {
        if (material.extensions.get("VRMC_materials_mtoon") != .null) continue;
        const given = all.get(at);
        if (!isOldMToon(given)) continue;
        const pictures = given.get("textureProperties");
        if (material.albedo == null) material.albedo = refOf(model, pictures.get("_MainTex"));
        if (material.normal == null) material.normal = refOf(model, pictures.get("_BumpMap"));
        if (material.emission == null) material.emission = refOf(model, pictures.get("_EmissionMap"));
    }
}

fn refOf(model: *const gltf.Model, value: json.Value) ?gltf.TextureRef {
    return gltf.textureAt(model, value.asInt(u32) orelse return null);
}

fn oldProperties(model: *const gltf.Model) json.Value {
    return model.extensions.get("VRM").get("materialProperties");
}

fn isOldMToon(given: json.Value) bool {
    const shader = given.get("shader").asString() orelse return false;
    return std.mem.eql(u8, shader, "VRM/MToon");
}

fn oneOf(given: json.Value) MToon {
    const defaults: MToon = .{};
    return .{
        .shade = triple(given.get("shadeColorFactor"), defaults.shade),
        .shade_picture = hasPicture(given.get("shadeMultiplyTexture")),
        .shift = number(given.get("shadingShiftFactor"), defaults.shift),
        .shift_picture = hasPicture(given.get("shadingShiftTexture")),
        .toony = number(given.get("shadingToonyFactor"), defaults.toony),
        .gi_equalization = number(given.get("giEqualizationFactor"), defaults.gi_equalization),
        .matcap = triple(given.get("matcapFactor"), defaults.matcap),
        .matcap_picture = hasPicture(given.get("matcapTexture")),
        .rim_color = triple(given.get("parametricRimColorFactor"), defaults.rim_color),
        .rim_power = number(given.get("parametricRimFresnelPowerFactor"), defaults.rim_power),
        .rim_lift = number(given.get("parametricRimLiftFactor"), defaults.rim_lift),
        .rim_mix = number(given.get("rimLightingMixFactor"), defaults.rim_mix),
        .rim_picture = hasPicture(given.get("rimMultiplyTexture")),
        .outline = outlineOf(given.get("outlineWidthMode").asString() orelse ""),
        .outline_width = number(given.get("outlineWidthFactor"), defaults.outline_width),
        .outline_picture = hasPicture(given.get("outlineWidthMultiplyTexture")),
        .outline_color = triple(given.get("outlineColorFactor"), defaults.outline_color),
        .outline_mix = number(given.get("outlineLightingMixFactor"), defaults.outline_mix),
        .uv_scroll = .{ number(given.get("uvAnimationScrollXSpeedFactor"), 0), number(given.get("uvAnimationScrollYSpeedFactor"), 0) },
        .uv_rotation = number(given.get("uvAnimationRotationSpeedFactor"), 0),
        .z_write = given.get("transparentWithZWrite").asBool() orelse false,
        .queue_offset = std.math.clamp(given.get("renderQueueOffsetNumber").asInt(i32) orelse 0, -9, 9),
    };
}

fn outlineOf(mode: []const u8) OutlineWidth {
    if (std.mem.eql(u8, mode, "worldCoordinates")) return .world;
    if (std.mem.eql(u8, mode, "screenCoordinates")) return .screen;
    return .none;
}

/// A 0.x's MToon, `given` among `all` its file's, as 1.0 says it.
fn oldOf(all: json.Value, given: json.Value) MToon {
    const floats = given.get("floatProperties");
    const vectors = given.get("vectorProperties");
    const pictures = given.get("textureProperties");
    const keywords = given.get("keywordMap");
    var out: MToon = .{ .old = .{} };
    const old = &out.old.?;

    // Its colours were kept as the screen shows them; the alpha as it is.
    const color = quad(vectors.get("_Color"), .{ 1, 1, 1, 1 });
    out.base = .{ decode(color[0]), decode(color[1]), decode(color[2]), color[3] };
    out.shade = decoded(triple(vectors.get("_ShadeColor"), .{ 0.97, 0.81, 0.86 }));
    out.shade_picture = pictures.get("_ShadeTexture") != .null;

    // Its shift moved the edge and its toony hardened it, the two together.
    const shift = number(floats.get("_ShadeShift"), 0);
    const toony = number(floats.get("_ShadeToony"), 0.9);
    out.toony = std.math.lerp(toony, 1, 0.5 + 0.5 * shift);
    out.shift = -shift - (1 - out.toony);
    out.shift_picture = pictures.get("_ShadingGradeTexture") != .null;
    out.gi_equalization = std.math.clamp(1 - number(floats.get("_IndirectLightIntensity"), 0.1), 0, 1);

    out.matcap_picture = pictures.get("_SphereAdd") != .null;
    out.rim_color = decoded(triple(vectors.get("_RimColor"), .{ 0, 0, 0 }));
    out.rim_power = number(floats.get("_RimFresnelPower"), 1);
    out.rim_lift = number(floats.get("_RimLift"), 0);
    out.rim_mix = number(floats.get("_RimLightingMix"), 0);
    out.rim_picture = pictures.get("_RimTexture") != .null;

    out.outline = switch (floats.get("_OutlineWidthMode").asInt(u8) orelse 0) {
        1 => .world,
        2 => .screen,
        else => .none,
    };
    // In centimetres.
    out.outline_width = 0.01 * number(floats.get("_OutlineWidth"), 0);
    out.outline_picture = pictures.get("_OutlineWidthTexture") != .null;
    out.outline_color = decoded(triple(vectors.get("_OutlineColor"), .{ 0, 0, 0 }));
    // Lit only where its colour was mixed with the light's.
    out.outline_mix = if ((floats.get("_OutlineColorMode").asInt(u8) orelse 0) == 1) number(floats.get("_OutlineLightingMix"), 1) else 0;

    // Its pictures moved up the other way.
    out.uv_scroll = .{ number(floats.get("_UvAnimScrollX"), 0), -number(floats.get("_UvAnimScrollY"), 0) };
    out.uv_rotation = number(floats.get("_UvAnimRotation"), 0);

    const see_through = on(keywords, "_ALPHABLEND_ON");
    out.z_write = see_through and number(floats.get("_ZWrite"), 0) == 1;
    out.queue_offset = oldQueueOffset(all, given);
    out.receive_shadow = number(floats.get("_ReceiveShadowRate"), 1);
    out.light_attenuation = number(floats.get("_LightColorAttenuation"), 0);

    old.emission = decoded(triple(vectors.get("_EmissionColor"), .{ 0, 0, 0 }));
    old.normal_scale = number(floats.get("_BumpScale"), 1);
    old.transparency = if (see_through) .alpha else if (on(keywords, "_ALPHATEST_ON")) .scissor else .disabled;
    old.cutoff = number(floats.get("_Cutoff"), 0.5);
    // Unity's culling: off, front, back.
    old.double_sided = (floats.get("_CullMode").asInt(u8) orelse 2) == 0;
    // Unity's offset and scale, its pictures' rows from the bottom up.
    const laid = quad(vectors.get("_MainTex"), .{ 0, 0, 1, 1 });
    old.uv_scale = .{ laid[2], laid[3] };
    old.uv_offset = .{ laid[0], 1 - laid[3] - laid[1] };
    return out;
}

/// How a 0.x's see-through layers are drawn among themselves.
const QueueKind = enum { see_through, writes_depth };

fn queueKind(given: json.Value) ?QueueKind {
    if (!on(given.get("keywordMap"), "_ALPHABLEND_ON")) return null;
    return if (number(given.get("floatProperties").get("_ZWrite"), 0) == 1) .writes_depth else .see_through;
}

/// A 0.x's render queue as 1.0's offset: its place among the queues its
/// file's layers of its kind are drawn in, each once, counted to nought
/// from the last for one seen through, from nought for one that writes its
/// depth.
fn oldQueueOffset(all: json.Value, given: json.Value) i32 {
    const kind = queueKind(given) orelse return 0;
    const queue = given.get("renderQueue").asInt(i32) orelse return 0;
    var below: i32 = 0;
    var count: i32 = 0;
    const items = all.items();
    for (items, 0..) |other, at| {
        if (queueKind(other) != kind) continue;
        const held = other.get("renderQueue").asInt(i32) orelse continue;
        const seen = for (items[0..at]) |earlier| {
            if (queueKind(earlier) == kind and earlier.get("renderQueue").asInt(i32) == held) break true;
        } else false;
        if (seen) continue;
        count += 1;
        if (held < queue) below += 1;
    }
    return switch (kind) {
        .see_through => std.math.clamp(below - count + 1, -9, 0),
        .writes_depth => std.math.clamp(below, 0, 9),
    };
}

fn on(keywords: json.Value, name: []const u8) bool {
    return keywords.get(name).asBool() orelse false;
}

fn hasPicture(info: json.Value) bool {
    return info.get("index").asInt(u32) != null;
}

fn number(value: json.Value, default: f32) f32 {
    const held = value.asFloat(f32) orelse return default;
    return if (std.math.isFinite(held)) held else default;
}

fn triple(value: json.Value, default: [3]f32) [3]f32 {
    if (value.len() < 3) return default;
    return .{ number(value.get(0), default[0]), number(value.get(1), default[1]), number(value.get(2), default[2]) };
}

fn quad(value: json.Value, default: [4]f32) [4]f32 {
    if (value.len() < 4) return default;
    return .{ number(value.get(0), default[0]), number(value.get(1), default[1]), number(value.get(2), default[2]), number(value.get(3), default[3]) };
}

/// A channel as the screen shows it, as linear light.
pub fn decode(value: f32) f32 {
    const x = @max(value, 0);
    return if (x <= 0.04045) x / 12.92 else std.math.pow(f32, (x + 0.055) / 1.055, 2.4);
}

fn decoded(color: [3]f32) [3]f32 {
    return .{ decode(color[0]), decode(color[1]), decode(color[2]) };
}

fn maxOf(color: [3]f32) f32 {
    return @max(color[0], @max(color[1], color[2]));
}

/// A light it gives off, linear: brighter than white as its energy.
fn glowOf(linear: [3]f32) struct { color: Color, energy: f32 } {
    const most = maxOf(linear);
    if (most <= 1) return .{ .color = Color.fromLinear(linear[0], linear[1], linear[2], 1), .energy = 1 };
    return .{ .color = Color.fromLinear(linear[0] / most, linear[1] / most, linear[2] / most, 1), .energy = most };
}

/// How far in the toon's rim reaches for MToon's: where `(1 - n·v +
/// lift) ^ power` is half.
fn rimWidth(power: f32, lift: f32) f32 {
    if (power <= 0) return 1;
    return std.math.clamp(1 + lift - std.math.pow(f32, 0.5, 1 / power), 0, 1);
}

// --- tests -----------------------------------------------------------------

fn linearOf(c: Color) [3]f32 {
    return .{ decode(c.r), decode(c.g), decode(c.b) };
}

fn expectNear(expected: [3]f32, got: [3]f32) !void {
    for (expected, got) |want, have| try testing.expectApproxEqAbs(want, have, 0.002);
}

test "a VRM 1.0's MToon is read as its extension says, and the toon draws it as near as it comes" {
    var model = try gltf.parse(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "extensionsUsed": ["VRMC_materials_mtoon", "KHR_materials_unlit"],
        \\  "materials": [
        \\    { "name": "Skin", "pbrMetallicRoughness": { "baseColorFactor": [0.5, 0.5, 0.5, 1] }, "alphaMode": "MASK", "alphaCutoff": 0.25, "doubleSided": true,
        \\      "extensions": { "KHR_materials_unlit": {}, "VRMC_materials_mtoon": { "specVersion": "1.0",
        \\        "shadeColorFactor": [0.25, 0.25, 0.5], "shadingShiftFactor": -0.5, "shadingToonyFactor": 0.75, "giEqualizationFactor": 0,
        \\        "parametricRimColorFactor": [0, 0.5, 0], "parametricRimFresnelPowerFactor": 5, "parametricRimLiftFactor": 0, "rimLightingMixFactor": 1,
        \\        "outlineWidthMode": "screenCoordinates", "outlineWidthFactor": 0.002, "outlineColorFactor": [1, 0, 0], "outlineLightingMixFactor": 0 } } },
        \\    { "name": "Hair", "extensions": { "VRMC_materials_mtoon": { "specVersion": "1.0", "matcapTexture": { "index": 0 },
        \\        "outlineWidthMode": "worldCoordinates", "outlineWidthFactor": 0.001, "renderQueueOffsetNumber": -12, "uvAnimationScrollYSpeedFactor": 1 } } },
        \\    { "name": "Metal" }] }
    , null);
    defer model.deinit();

    const skin = of(&model, 0).?;
    try expectNear(.{ 0.25, 0.25, 0.5 }, skin.shade);
    try testing.expectEqual(@as(f32, 0.5), skin.base[0]);
    try testing.expectEqual(OutlineWidth.screen, skin.outline);
    try testing.expect(skin.old == null);
    const look = skin.toon(model.materials[0].look);
    try testing.expectEqual(@import("../render/shading.zig").Shading.toon, look.shading);
    // Its fallback is unlit; the toon is lit.
    try testing.expect(model.materials[0].look.unshaded);
    try testing.expect(!look.unshaded);
    try testing.expectEqual(@as(f32, 0), look.metallic);
    // What the glTF material says of how it is seen stays.
    try testing.expectEqual(Material3D.Transparency.scissor, look.transparency);
    try testing.expectEqual(@as(f32, 0.25), look.alpha_scissor_threshold);
    try testing.expectEqual(Material3D.Cull.disabled, look.cull);
    try testing.expectEqual(@as(f32, 1), look.toon.bands);
    try testing.expectApproxEqAbs(@as(f32, 0.25), look.toon.band_softness, 0.0001);
    // Its colour times the tint is its shade.
    try expectNear(.{ 0.5, 0.5, 1 }, linearOf(look.toon.shadow_tint));
    try testing.expectEqual(@as(f32, 0), look.toon.highlight);
    try testing.expectApproxEqAbs(@as(f32, 0.5), look.toon.rim, 0.0001);
    try expectNear(.{ 0, 1, 0 }, linearOf(look.toon.rim_color));
    try testing.expectApproxEqAbs(1 - std.math.pow(f32, 0.5, 0.2), look.toon.rim_width, 0.0001);
    try testing.expect(look.toon.outline);
    try testing.expectApproxEqAbs(@as(f32, 2.16), look.toon.outline_width, 0.0001);
    try expectNear(.{ 1, 0, 0 }, linearOf(look.toon.outline_color));
    // Its edge where the toon's is, and an unlit outline: only its shade's
    // lamps are lost.
    try testing.expectEqual(Lost{ .shade_lamps = true }, skin.lostAsToon());
    try testing.expectEqual(Lost{ .toon_shading = true, .rim = true, .outline = true }, skin.lostAsFallback());

    const hair = of(&model, 1).?;
    try testing.expectEqual(@as(i32, -9), hair.queue_offset);
    try testing.expectEqual(@as(f32, 0.9), hair.toony);
    const lost = hair.lostAsToon();
    try testing.expect(lost.matcap and lost.outline_metres and lost.outline_lit and lost.uv_animation and lost.queue and lost.shift and lost.gi_equalization);
    try testing.expect(!lost.rim_detail and !lost.shade_picture);
    try testing.expectApproxEqAbs(@as(f32, 1.08), hair.toon(model.materials[1].look).toon.outline_width, 0.0001);

    // A material with no MToon is none.
    try testing.expect(of(&model, 2) == null);
    try testing.expect(of(&model, 3) == null);
}

test "a VRM 0.x's MToon properties are turned into 1.0's, its pictures laid where its glTF material has none" {
    var model = try gltf.parse(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "images": [{ "uri": "cloth.png" }, { "uri": "cloth_normal.png" }], "textures": [{ "source": 0 }, { "source": 1 }],
        \\  "materials": [
        \\    { "name": "Cloth", "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } }, "extensions": { "KHR_materials_unlit": {} } },
        \\    { "name": "Veil" }, { "name": "Lace" }, { "name": "Glass" }],
        \\  "extensions": { "VRM": { "materialProperties": [
        \\    { "name": "Cloth", "shader": "VRM/MToon", "renderQueue": 2000,
        \\      "floatProperties": { "_ShadeShift": 0.2, "_ShadeToony": 0.8, "_IndirectLightIntensity": 0.25, "_OutlineWidthMode": 1, "_OutlineWidth": 0.1,
        \\        "_OutlineColorMode": 1, "_OutlineLightingMix": 0.5, "_CullMode": 0, "_BumpScale": 0.5, "_UvAnimScrollY": 2, "_RimFresnelPower": 2 },
        \\      "vectorProperties": { "_Color": [0.5, 0.5, 0.5, 0.5], "_ShadeColor": [0.25, 0.25, 0.25, 1], "_MainTex": [0.25, 0, 2, 0.5], "_OutlineColor": [1, 1, 1, 1] },
        \\      "textureProperties": { "_MainTex": 1, "_BumpMap": 1, "_EmissionMap": 0, "_SphereAdd": 0 }, "keywordMap": { "_ALPHATEST_ON": true } },
        \\    { "name": "Veil", "shader": "VRM/MToon", "renderQueue": 3001, "keywordMap": { "_ALPHABLEND_ON": true } },
        \\    { "name": "Lace", "shader": "VRM/MToon", "renderQueue": 3000, "keywordMap": { "_ALPHABLEND_ON": true } },
        \\    { "name": "Glass", "shader": "VRM/UnlitTransparent", "renderQueue": 3002, "keywordMap": { "_ALPHABLEND_ON": true } }] } } }
    , null);
    defer model.deinit();
    layOldPictures(&model);

    const cloth = of(&model, 0).?;
    try expectNear(.{ decode(0.5), decode(0.5), decode(0.5) }, cloth.base[0..3].*);
    // Its alpha as it is.
    try testing.expectEqual(@as(f32, 0.5), cloth.base[3]);
    try expectNear(decoded(.{ 0.25, 0.25, 0.25 }), cloth.shade);
    // Toony moved towards one by its shift, and its shift past the edge's width.
    try testing.expectApproxEqAbs(@as(f32, 0.92), cloth.toony, 0.0001);
    try testing.expectApproxEqAbs(@as(f32, -0.28), cloth.shift, 0.0001);
    try testing.expectApproxEqAbs(@as(f32, 0.75), cloth.gi_equalization, 0.0001);
    try testing.expectEqual(OutlineWidth.world, cloth.outline);
    try testing.expectApproxEqAbs(@as(f32, 0.001), cloth.outline_width, 0.000001);
    try testing.expectEqual(@as(f32, 0.5), cloth.outline_mix);
    try testing.expectEqual(@as(f32, -2), cloth.uv_scroll[1]);
    try testing.expect(cloth.matcap_picture);
    try testing.expectEqual(@as(i32, 0), cloth.queue_offset);
    const old = cloth.old.?;
    try testing.expect(old.double_sided);
    try testing.expectEqual(Material3D.Transparency.scissor, old.transparency);
    try testing.expectEqual(@as(f32, 0.5), old.normal_scale);
    try testing.expectEqual([2]f32{ 2, 0.5 }, old.uv_scale);
    try testing.expectEqual([2]f32{ 0.25, 0.5 }, old.uv_offset);

    // What the toon draws is the 0.x's, not its glTF material's.
    const look = cloth.toon(model.materials[0].look);
    try testing.expect(!look.unshaded);
    try testing.expectEqual(Material3D.Cull.disabled, look.cull);
    try testing.expectEqual(Material3D.Transparency.scissor, look.transparency);
    try testing.expectApproxEqAbs(@as(f32, 0.5), look.albedo_color.a, 0.0001);
    try testing.expectEqual(@as(f32, 2), look.uv_scale.x);
    try testing.expectApproxEqAbs(@as(f32, 0.08), look.toon.band_softness, 0.0001);

    // Its own colour picture stays; its normal map and glow are its properties'.
    try testing.expectEqual(@as(u32, 0), model.materials[0].albedo.?.image);
    try testing.expectEqual(@as(u32, 1), model.materials[0].normal.?.image);
    try testing.expectEqual(@as(u32, 0), model.materials[0].emission.?.image);

    // Its see-through layers in their order, counted to nought from the
    // last - an unlit one among them too.
    try testing.expectEqual(@as(i32, -1), of(&model, 1).?.queue_offset);
    try testing.expectEqual(@as(i32, -2), of(&model, 2).?.queue_offset);
    // An unlit one is its glTF material.
    try testing.expect(of(&model, 3) == null);
}

test "what an MToon loses is said in words, in order, cut short where the room ends" {
    var buffer: [128]u8 = undefined;
    try testing.expectEqualStrings("matcaps, rims", (Lost{ .rim = true, .matcap = true }).words(&buffer));
    try testing.expectEqualStrings("", (Lost{}).words(&buffer));
    try testing.expect((Lost{}).isEmpty());
    try testing.expectEqual(Lost{ .rim = true, .queue = true }, (Lost{ .rim = true }).with(.{ .queue = true }));
    var small: [8]u8 = undefined;
    const cut = (Lost{ .rim = true, .matcap = true }).words(&small);
    try testing.expect(std.mem.startsWith(u8, cut, "matcaps") and cut.len <= small.len);
}

test "a VRM file named by FLUXION_TEST_VRM has an MToon on each material, which the toon draws lit" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, or the test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 30));
    defer testing.allocator.free(bytes);
    var model = try gltf.parse(testing.allocator, bytes, null);
    defer model.deinit();
    layOldPictures(&model);
    var lost: Lost = .{};
    var outlined: usize = 0;
    for (model.materials, 0..) |material, at| {
        const mtoon = of(&model, at) orelse return error.TestUnexpectedResult;
        const look = mtoon.toon(material.look);
        try testing.expect(!look.unshaded);
        try testing.expectEqual(@as(f32, 1), look.toon.bands);
        if (look.toon.outline) outlined += 1;
        lost = lost.with(mtoon.lostAsToon());
    }
    var buffer: [512]u8 = undefined;
    std.debug.print("{d} materials, {d} outlined; the toon does not show: {s}\n", .{ model.materials.len, outlined, lost.words(&buffer) });
    try testing.expect(model.materials.len > 0);
}
