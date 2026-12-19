// SPDX-License-Identifier: MIT OR Apache-2.0

//! glTF 2.0 - a `.glb`, or a `.gltf` with the files it names beside it -
//! read into plain data, made on whichever thread reads it: its meshes,
//! its materials, the pictures they name, and the tree of its nodes with
//! their cameras and lights. What the engine makes of it is
//! `assets/models.zig`'s.
//!
//! Reading is in pieces so a load can share them out: `parse` reads the
//! document and its buffers, then each mesh is built (`buildMesh`) and each
//! picture decoded (`decodeImage`) on its own, in any order, on any thread.
//! `read` does it all at once.
//!
//! What is read: triangles, strips and fans with their positions, normals
//! (worked out, flat, where there are none), first picture coordinates and
//! colours; the metallic-roughness material's base colour and picture,
//! emission and its strength, its alpha mode and whether both its sides
//! show, and the unlit extension; a picture's coordinates moved and scaled
//! by the texture-transform extension; PNG and JPEG pictures, in the file
//! or beside it; nodes' places, turns and sizes, given apart or as a
//! matrix - a `/` in a node's name made `_`, since a path of names is cut
//! at it; perspective and orthographic cameras; the punctual lights;
//! skins - the nodes that are a skeleton's bones, each one's inverse bind
//! matrix, and each vertex's four bones and weights - and animations, each
//! channel a node's place, turn or size, stepped, straight or along a cubic
//! spline. An accessor is read where it lies, or made whole first where it
//! is sparse - some of its items given apart, over its buffer view's or
//! noughts - or has no buffer view at all. Morph targets: each a mesh's
//! `mesh.Morph`, of the vertices it moves and how far their places and
//! normals go, named as the mesh's `extras.targetNames` says, with the
//! weights its `weights` gives it; and an animation's channel of their
//! weights, a channel for each. What is left out - lines, points, a morph
//! target's tangents, a picture of another format, a skin of more than
//! `mesh.max_bones` bones, morphs past `mesh.max_morphs` - is said in
//! `Model.notes`.
//!
//! What the file says of the model, its nodes, meshes and materials in their
//! `extensions` and `extras` is kept as it is there, as JSON - what is read
//! of it above and what is not: what a format built on glTF adds is read
//! from there.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const json = @import("fluxion_json");
const image = @import("fluxion_image");
const math = @import("fluxion_math");

const Color = @import("../math/color.zig").Color;
const mesh = @import("../render/mesh.zig");
const lightmap_uv = @import("../render/lightmap_uv.zig");
const lods = @import("../render/lods.zig");
const bone_sets = @import("../render/bone_sets.zig");
const Material3D = @import("../render/render3d_components.zig").Material3DData;
const TextureHandle = @import("assets.zig").TextureHandle;

const Vec3 = math.Vec3;

pub const Error = error{
    /// Not glTF 2.0: a broken container, a document that does not read, a
    /// number that points past what it names.
    BadModel,
    /// glTF of a version other than 2, or one that needs an extension that
    /// is not read.
    UnsupportedModel,
} || Allocator.Error;

/// Reads a file a `.gltf` names - a buffer, a picture - by the `uri` it
/// gives, relative to the `.gltf`.
pub const Fetch = struct {
    context: *anyopaque,
    read: *const fn (context: *anyopaque, gpa: Allocator, uri: []const u8) anyerror![]u8,
};

/// Where a material's picture comes from.
pub const TextureRef = struct {
    image: u32,
    nearest: bool = false,
};

pub const Material = struct {
    name: []const u8,
    /// What the material is, but its pictures, which are the rest.
    look: Material3D,
    albedo: ?TextureRef = null,
    emission: ?TextureRef = null,
    metallic_roughness: ?TextureRef = null,
    normal: ?TextureRef = null,
    occlusion: ?TextureRef = null,
    /// The rest of what its extensions name: where a shading has a place for it.
    coat_weight: ?TextureRef = null,
    coat_roughness: ?TextureRef = null,
    coat_normal: ?TextureRef = null,
    anisotropy: ?TextureRef = null,
    sheen_color: ?TextureRef = null,
    sheen_roughness: ?TextureRef = null,
    transmission: ?TextureRef = null,
    film_weight: ?TextureRef = null,
    film_thickness: ?TextureRef = null,
    specular_weight: ?TextureRef = null,
    specular_color: ?TextureRef = null,
    /// Its `extensions` and `extras` as the file has them: see `Model`.
    extensions: json.Value = .null,
    extras: json.Value = .null,

    /// Every picture it names, for what goes through them all.
    pub fn pictures(self: Material) [16]?TextureRef {
        return .{
            self.albedo,          self.emission,       self.metallic_roughness, self.normal,          self.occlusion,
            self.coat_weight,     self.coat_roughness, self.coat_normal,        self.anisotropy,      self.sheen_color,
            self.sheen_roughness, self.transmission,   self.film_weight,        self.film_thickness,  self.specular_weight,
            self.specular_color,
        };
    }

    /// Its pictures into `look`, each image's handle being `handles`' at its
    /// number: what glTF keeps in which channel is what it says, the coat's
    /// weight in red and its roughness in green, the anisotropy's strength in
    /// blue under its way.
    pub fn layPictures(self: Material, look: *Material3D, handles: []const TextureHandle) void {
        if (self.albedo) |ref| {
            look.albedo_texture = handles[ref.image];
            if (ref.nearest) look.texture_filter = .nearest;
        }
        if (self.emission) |ref| look.emission_texture = handles[ref.image];
        if (self.metallic_roughness) |ref| look.metallic_roughness_texture = handles[ref.image];
        if (self.normal) |ref| look.normal_texture = handles[ref.image];
        if (self.occlusion) |ref| look.occlusion_texture = handles[ref.image];
        const open = &look.openpbr;
        if (self.coat_weight) |ref| open.coat_weight_map = .{ .texture = handles[ref.image], .channel = .red };
        if (self.coat_roughness) |ref| open.coat_roughness_map = .{ .texture = handles[ref.image], .channel = .green };
        if (self.coat_normal) |ref| open.geometry_coat_normal_map = handles[ref.image];
        if (self.anisotropy) |ref| {
            open.geometry_tangent_map = handles[ref.image];
            open.specular_roughness_anisotropy_map = .{ .texture = handles[ref.image], .channel = .blue };
        }
        if (self.sheen_color) |ref| open.fuzz_color_map = handles[ref.image];
        if (self.sheen_roughness) |ref| open.fuzz_roughness_map = .{ .texture = handles[ref.image], .channel = .alpha };
        if (self.transmission) |ref| open.transmission_weight_map = .{ .texture = handles[ref.image], .channel = .red };
        if (self.film_weight) |ref| open.thin_film_weight_map = .{ .texture = handles[ref.image], .channel = .red };
        if (self.film_thickness) |ref| open.thin_film_thickness_map = .{ .texture = handles[ref.image], .channel = .green };
        if (self.specular_weight) |ref| open.specular_weight_map = .{ .texture = handles[ref.image], .channel = .alpha };
        if (self.specular_color) |ref| open.specular_color_map = handles[ref.image];
    }
};

pub const Image = struct {
    name: []const u8,
    /// As stored: a PNG or a JPEG in a glTF; in an FBX or a Blender file, a TGA
    /// or a BMP as often.
    bytes: []const u8 = &.{},
    /// Once `decodeImage` has: four bytes a pixel, top row first.
    width: u32 = 0,
    height: u32 = 0,
    pixels: []u8 = &.{},
    decoded: bool = false,
};

pub const SurfaceData = struct {
    first_index: u32,
    index_count: u32,
    material: ?u32,
};

pub const MeshData = struct {
    name: []const u8,
    /// Once `buildMesh` has: the gpa's, given away with `take`.
    vertices: []mesh.Vertex = &.{},
    indices: []u32 = &.{},
    surfaces: []mesh.Surface = &.{},
    /// Each surface's material, by the document's index.
    materials: []?u32 = &.{},
    /// Its `Mesh.uv2_texels`: what its own second coordinates are laid out
    /// for, or what `lightmap_uv.unwrap` made; nought for none.
    uv2_texels: u32 = 0,
    /// Its coarser levels: see `render/lods.zig`. Their surfaces' materials
    /// are the mesh's own surfaces', in order.
    lods: []mesh.Lod = &.{},
    /// Each vertex's bones, for a mesh a skin bends; empty for one that is
    /// not. See `mesh.SkinVertex`.
    skin: []mesh.SkinVertex = &.{},
    /// The sets of bones its surfaces are drawn with, for one whose
    /// vertices name more than a draw is bent by; empty for any other. See
    /// `render/bone_sets.zig`.
    bone_sets: []mesh.BoneSet = &.{},
    /// Its morphs, once built: the gpa's, given away with `take`. See
    /// `mesh.Morph`.
    morphs: []mesh.Morph = &.{},
    /// Each morph's name - its `extras.targetNames`', or `Morph <n>` - and
    /// the weight the file draws it at: in the arena, as many as its morphs
    /// before it is built.
    morph_names: []const []const u8 = &.{},
    weights: []const f32 = &.{},
    built: bool = false,
    /// Its `extensions` and `extras` as the file has them: see `Model`.
    extensions: json.Value = .null,
    extras: json.Value = .null,

    /// The vertices, indices, surfaces, skin, levels, morphs and bone sets,
    /// which are the caller's from here.
    pub fn take(self: *MeshData) struct { []mesh.Vertex, []u32, []mesh.Surface, []mesh.SkinVertex, []mesh.Lod, []mesh.Morph, []mesh.BoneSet } {
        defer {
            self.vertices = &.{};
            self.indices = &.{};
            self.surfaces = &.{};
            self.skin = &.{};
            self.lods = &.{};
            self.morphs = &.{};
            self.bone_sets = &.{};
        }
        return .{ self.vertices, self.indices, self.surfaces, self.skin, self.lods, self.morphs, self.bone_sets };
    }
};

pub const Camera = struct {
    orthogonal: bool = false,
    /// Radians, bottom to top.
    fov: f32 = std.math.degreesToRadians(60.0),
    /// World units, bottom to top.
    size: f32 = 2,
    near: f32 = 0.05,
    far: f32 = 4000,
};

pub const Light = struct {
    kind: Kind,
    color: Color = .white,
    intensity: f32 = 1,
    /// Nought for none.
    range: f32 = 0,
    inner_cone: f32 = 0,
    outer_cone: f32 = std.math.pi / 4.0,

    pub const Kind = enum { directional, point, spot };
};

/// `name` with each `/` made `_`: an entity's name is one step of a path,
/// and a path is cut at `/`. A model's node named after a file -
/// `agents/models/ctm_sas/ctm_sas.vmdl_c` - is still one entity, and the
/// tracks of the bones under it still find them.
fn pathSafe(a: Allocator, name: []const u8) Allocator.Error![]const u8 {
    if (std.mem.findScalar(u8, name, '/') == null) return name;
    const out = try a.dupe(u8, name);
    std.mem.replaceScalar(u8, out, '/', '_');
    return out;
}

pub const Node = struct {
    name: []const u8,
    transform: math.Transform = .{},
    mesh: ?u32 = null,
    /// The skin its mesh is bent by, if it is.
    skin: ?u32 = null,
    camera: ?u32 = null,
    light: ?u32 = null,
    children: []const u32 = &.{},
    /// The weights its mesh's morphs are drawn at, where it gives its own
    /// in place of the mesh's: see `MeshData.weights`.
    weights: []const f32 = &.{},
    /// Its `extensions` and `extras` as the file has them: see `Model`.
    extensions: json.Value = .null,
    extras: json.Value = .null,
};

/// A skeleton: the nodes that are its bones, in the order a vertex of a
/// mesh it bends names them, and each one's inverse bind matrix - what takes
/// a vertex from where the mesh was made to the bone's own space.
pub const Skin = struct {
    name: []const u8,
    joints: []const u32,
    inverse_binds: []const math.Mat4,
};

/// One node's place, turn or size over time.
pub const Channel = struct {
    node: u32,
    path: Path,
    interpolation: Interpolation,
    /// Seconds, rising.
    times: []const f32,
    /// Each key's numbers: three for a place or a size, four for a turn -
    /// x, y, z, w - and one for a morph's weight. On a cubic spline, three
    /// of those a key: the tangent in, the value, the tangent out.
    values: []const f32,
    /// For a morph's weight: which of the node's mesh's morphs.
    morph: u32 = 0,

    pub const Path = enum { translation, rotation, scale, weights };
    pub const Interpolation = enum { linear, step, cubic };

    /// How many numbers one value is.
    pub fn width(self: Channel) usize {
        return switch (self.path) {
            .rotation => 4,
            .weights => 1,
            else => 3,
        };
    }
};

pub const Animation = struct {
    name: []const u8,
    channels: []const Channel,
    /// Its last key's time, in seconds.
    length: f32,
};

pub const Model = struct {
    /// What `parse` read: the document's names and buffers.
    arena: std.heap.ArenaAllocator,
    /// What the pieces made, which any thread may ask of: the meshes and the
    /// pictures. Freed with the model unless it was taken.
    gpa: Allocator,
    meshes: []MeshData = &.{},
    materials: []Material = &.{},
    images: []Image = &.{},
    nodes: []Node = &.{},
    /// The nodes the shown scene starts from.
    roots: []const u32 = &.{},
    cameras: []Camera = &.{},
    lights: []Light = &.{},
    skins: []Skin = &.{},
    animations: []Animation = &.{},
    /// What was left out, in words: one line each.
    notes: std.ArrayList([]const u8) = .empty,
    /// What the file says of the whole model in its `extensions` - each by
    /// its name, those read and those not - and in its `extras`, as JSON:
    /// `.null` where it says nothing. Its nodes, meshes and materials keep
    /// theirs the same way. In the arena, read by any thread.
    extensions: json.Value = .null,
    extras: json.Value = .null,
    /// Kept for `buildMesh`: the document and its buffers.
    doc: Doc = .{},
    buffers: [][]const u8 = &.{},
    /// Each accessor not read where it lies - one that is sparse, or has no
    /// buffer view - made whole, its items one after another; null for the
    /// rest. By the document's index, in the arena.
    filled: []const ?[]const u8 = &.{},
    /// Whether `buildMesh` works out lightmap UVs for a mesh that brings
    /// none, with `lightmap_uv.unwrap`.
    unwrap_lightmap: bool = false,
    /// A file of the model's meshes' levels of detail, as an editor made it:
    /// see `render/lods.zig`. The gpa's, freed with the model.
    lod_file: []const u8 = &.{},
    /// Whether `buildMesh` makes the levels of a mesh the file has none for.
    make_lods: bool = true,
    /// Whether `buildMesh` made the levels of some mesh, the file having
    /// none for it - none at all, or one of another version or of the mesh
    /// as it was: the file to be written again, so the next read finds them.
    /// Set from whichever loading thread builds the mesh.
    lods_made: std.atomic.Value(bool) = .init(false),

    pub fn deinit(self: *Model) void {
        for (self.meshes) |*held| {
            self.gpa.free(held.vertices);
            self.gpa.free(held.indices);
            self.gpa.free(held.surfaces);
            self.gpa.free(held.materials);
            self.gpa.free(held.skin);
            for (held.bone_sets) |set| set.deinit(self.gpa);
            self.gpa.free(held.bone_sets);
            for (held.lods) |*level| level.deinit(self.gpa);
            self.gpa.free(held.lods);
            for (held.morphs) |morph| morph.deinit(self.gpa);
            self.gpa.free(held.morphs);
        }
        self.gpa.free(self.lod_file);
        for (self.images) |held| self.gpa.free(held.pixels);
        self.arena.deinit();
        self.* = undefined;
    }

    fn note(self: *Model, comptime fmt: []const u8, args: anytype) Allocator.Error!void {
        try self.notes.append(self.arena.allocator(), try self.arena.allocator().print(fmt, args));
    }

    /// The triangles of every mesh, built.
    pub fn triangleCount(self: *const Model) usize {
        var count: usize = 0;
        for (self.meshes) |held| count += held.indices.len / 3;
        return count;
    }
};

/// Everything at once: `parse`, then `finish`.
pub fn read(gpa: Allocator, bytes: []const u8, fetch: ?Fetch) Error!Model {
    var model = try parse(gpa, bytes, fetch);
    errdefer model.deinit();
    try finish(&model);
    return model;
}

/// Every mesh built and every picture decoded.
pub fn finish(model: *Model) Error!void {
    for (0..model.meshes.len) |at| try buildMesh(model, at);
    for (0..model.images.len) |at| try decodeImage(model, at);
}

/// How many texels across a mesh's own second coordinates are taken to be
/// laid out for: what the file does not say.
pub const brought_uv2_texels = 64;

// -------------------------------------------------------------------------
// The document
// -------------------------------------------------------------------------

const Doc = struct {
    asset: struct { version: []const u8 = "" } = .{},
    extensionsRequired: []const []const u8 = &.{},
    scene: ?u32 = null,
    scenes: []const struct { nodes: []const u32 = &.{} } = &.{},
    nodes: []const NodeDoc = &.{},
    meshes: []const MeshDoc = &.{},
    accessors: []const AccessorDoc = &.{},
    bufferViews: []const BufferViewDoc = &.{},
    buffers: []const struct { uri: ?[]const u8 = null, byteLength: u64 = 0 } = &.{},
    materials: []const MaterialDoc = &.{},
    textures: []const struct { source: ?u32 = null, sampler: ?u32 = null } = &.{},
    images: []const struct { uri: ?[]const u8 = null, bufferView: ?u32 = null, mimeType: []const u8 = "", name: []const u8 = "" } = &.{},
    samplers: []const struct { magFilter: ?u32 = null } = &.{},
    cameras: []const CameraDoc = &.{},
    skins: []const SkinDoc = &.{},
    animations: []const AnimationDoc = &.{},
    extensions: json.Value = .null,
    extras: json.Value = .null,
};

/// What is read of the model's own `extensions`.
const RootExtensions = struct {
    KHR_lights_punctual: ?struct { lights: []const LightDoc = &.{} } = null,
};

const SkinDoc = struct {
    name: []const u8 = "",
    inverseBindMatrices: ?u32 = null,
    joints: []const u32 = &.{},
};

const AnimationDoc = struct {
    name: []const u8 = "",
    channels: []const struct {
        sampler: u32,
        target: struct { node: ?u32 = null, path: []const u8 = "" },
    } = &.{},
    samplers: []const struct {
        input: u32,
        output: u32,
        interpolation: []const u8 = "LINEAR",
    } = &.{},
};

const NodeDoc = struct {
    name: []const u8 = "",
    children: []const u32 = &.{},
    mesh: ?u32 = null,
    skin: ?u32 = null,
    camera: ?u32 = null,
    matrix: ?[16]f32 = null,
    translation: ?[3]f32 = null,
    rotation: ?[4]f32 = null,
    scale: ?[3]f32 = null,
    weights: []const f32 = &.{},
    extensions: json.Value = .null,
    extras: json.Value = .null,
};

/// What is read of a node's `extensions`.
const NodeExtensions = struct {
    KHR_lights_punctual: ?struct { light: u32 } = null,
};

const MeshDoc = struct {
    name: []const u8 = "",
    primitives: []const PrimitiveDoc = &.{},
    weights: []const f32 = &.{},
    extensions: json.Value = .null,
    extras: json.Value = .null,
};

const PrimitiveDoc = struct {
    attributes: struct {
        POSITION: ?u32 = null,
        NORMAL: ?u32 = null,
        TEXCOORD_0: ?u32 = null,
        TEXCOORD_1: ?u32 = null,
        COLOR_0: ?u32 = null,
        TANGENT: ?u32 = null,
        JOINTS_0: ?u32 = null,
        WEIGHTS_0: ?u32 = null,
    } = .{},
    indices: ?u32 = null,
    material: ?u32 = null,
    mode: u32 = 4,
    targets: []const json.Value = &.{},
    extras: json.Value = .null,
};

const AccessorDoc = struct {
    bufferView: ?u32 = null,
    byteOffset: u64 = 0,
    componentType: u32 = 0,
    normalized: bool = false,
    count: u32 = 0,
    type: []const u8 = "SCALAR",
    sparse: ?SparseDoc = null,
};

/// Items of an accessor given apart, in place of its buffer view's - or of
/// noughts, where it has none: which, and what they are, each packed in a
/// buffer view of its own.
const SparseDoc = struct {
    count: u32,
    indices: struct { bufferView: u32, byteOffset: u64 = 0, componentType: u32 },
    values: struct { bufferView: u32, byteOffset: u64 = 0 },
};

const BufferViewDoc = struct {
    buffer: u32 = 0,
    byteOffset: u64 = 0,
    byteLength: u64 = 0,
    byteStride: ?u32 = null,
};

const TextureInfo = struct {
    index: u32,
    texCoord: u32 = 0,
    extensions: struct {
        KHR_texture_transform: ?struct { offset: [2]f32 = .{ 0, 0 }, scale: [2]f32 = .{ 1, 1 } } = null,
    } = .{},
};

const MaterialDoc = struct {
    name: []const u8 = "",
    pbrMetallicRoughness: struct {
        baseColorFactor: [4]f32 = .{ 1, 1, 1, 1 },
        baseColorTexture: ?TextureInfo = null,
        metallicFactor: f32 = 1,
        roughnessFactor: f32 = 1,
        metallicRoughnessTexture: ?TextureInfo = null,
    } = .{},
    normalTexture: ?struct { index: u32, texCoord: u32 = 0, scale: f32 = 1 } = null,
    occlusionTexture: ?struct { index: u32, texCoord: u32 = 0, strength: f32 = 1 } = null,
    emissiveFactor: [3]f32 = .{ 0, 0, 0 },
    emissiveTexture: ?TextureInfo = null,
    alphaMode: []const u8 = "OPAQUE",
    alphaCutoff: f32 = 0.5,
    doubleSided: bool = false,
    extensions: json.Value = .null,
    extras: json.Value = .null,
};

/// What is read of a material's `extensions`.
const MaterialExtensions = struct {
    KHR_materials_emissive_strength: ?struct { emissiveStrength: f32 = 1 } = null,
    KHR_materials_unlit: ?json.Value = null,
    KHR_materials_ior: ?struct { ior: f32 = 1.5 } = null,
    KHR_materials_specular: ?struct { specularFactor: f32 = 1, specularColorFactor: [3]f32 = .{ 1, 1, 1 }, specularTexture: ?json.Value = null, specularColorTexture: ?json.Value = null } = null,
    KHR_materials_clearcoat: ?struct {
        clearcoatFactor: f32 = 0,
        clearcoatTexture: ?json.Value = null,
        clearcoatRoughnessFactor: f32 = 0,
        clearcoatRoughnessTexture: ?json.Value = null,
        clearcoatNormalTexture: ?json.Value = null,
    } = null,
    KHR_materials_anisotropy: ?struct {
        anisotropyStrength: f32 = 0,
        anisotropyRotation: f32 = 0,
        anisotropyTexture: ?json.Value = null,
    } = null,
    KHR_materials_sheen: ?struct {
        sheenColorFactor: [3]f32 = .{ 0, 0, 0 },
        sheenColorTexture: ?json.Value = null,
        sheenRoughnessFactor: f32 = 0,
        sheenRoughnessTexture: ?json.Value = null,
    } = null,
    KHR_materials_transmission: ?struct {
        transmissionFactor: f32 = 0,
        transmissionTexture: ?json.Value = null,
    } = null,
    KHR_materials_volume: ?struct {
        thicknessFactor: f32 = 0,
        thicknessTexture: ?json.Value = null,
        attenuationDistance: ?f32 = null,
        attenuationColor: [3]f32 = .{ 1, 1, 1 },
    } = null,
    KHR_materials_iridescence: ?struct {
        iridescenceFactor: f32 = 0,
        iridescenceTexture: ?json.Value = null,
        iridescenceIor: f32 = 1.3,
        iridescenceThicknessMaximum: f32 = 400,
        iridescenceThicknessTexture: ?json.Value = null,
    } = null,
    KHR_materials_dispersion: ?struct { dispersion: f32 = 0 } = null,
};

const CameraDoc = struct {
    type: []const u8 = "perspective",
    perspective: ?struct { yfov: f32 = 1, znear: f32 = 0.05, zfar: ?f32 = null } = null,
    orthographic: ?struct { ymag: f32 = 1, znear: f32 = 0.05, zfar: f32 = 4000 } = null,
};

const LightDoc = struct {
    type: []const u8 = "point",
    color: [3]f32 = .{ 1, 1, 1 },
    intensity: f32 = 1,
    range: ?f32 = null,
    spot: ?struct { innerConeAngle: f32 = 0, outerConeAngle: f32 = std.math.pi / 4.0 } = null,
};

/// The extensions a file may need and still be read. VRM's - an avatar's
/// bones, faces, springs, constraints and toon materials, of its 0.x and
/// its 1.0 - read as glTF with them kept as JSON, for what reads VRM.
const understood = [_][]const u8{ "KHR_texture_transform", "KHR_materials_emissive_strength", "KHR_materials_unlit", "KHR_materials_ior", "KHR_materials_specular", "KHR_materials_clearcoat", "KHR_materials_anisotropy", "KHR_materials_sheen", "KHR_materials_transmission", "KHR_materials_volume", "KHR_materials_iridescence", "KHR_materials_dispersion", "KHR_lights_punctual", "KHR_mesh_quantization", "VRM", "VRMC_vrm", "VRMC_springBone", "VRMC_node_constraint", "VRMC_materials_mtoon" };

/// A `.glb`'s two parts: the document, and the binary buffer if it has one.
fn split(bytes: []const u8) Error!struct { text: []const u8, bin: ?[]const u8 } {
    if (bytes.len < 4 or !std.mem.eql(u8, bytes[0..4], "glTF")) return .{ .text = bytes, .bin = null };
    if (bytes.len < 20) return error.BadModel;
    if (std.mem.readInt(u32, bytes[4..8], .little) != 2) return error.UnsupportedModel;
    const total = @min(std.mem.readInt(u32, bytes[8..12], .little), bytes.len);
    var at: usize = 12;
    var text: ?[]const u8 = null;
    var bin: ?[]const u8 = null;
    while (at + 8 <= total) {
        const length = std.mem.readInt(u32, bytes[at..][0..4], .little);
        const kind = std.mem.readInt(u32, bytes[at + 4 ..][0..4], .little);
        at += 8;
        if (at + length > total) return error.BadModel;
        const chunk = bytes[at .. at + length];
        if (kind == 0x4E4F534A and text == null) text = chunk;
        if (kind == 0x004E4942 and bin == null) bin = chunk;
        at += length;
    }
    return .{ .text = text orelse return error.BadModel, .bin = bin };
}

/// The names of a glTF's materials, in their order - empty for one with
/// none, "" for one not named - read from the document alone: no buffer
/// or picture is touched. The caller's, freed with `freeNames`.
pub fn materialNames(gpa: Allocator, bytes: []const u8) Error![][]u8 {
    const text = (try split(bytes)).text;
    const Document = struct {
        materials: []const struct { name: []const u8 = "" } = &.{},
    };
    const parsed = std.json.parseFromSlice(Document, gpa, text, .{ .ignore_unknown_fields = true, .allocate = .alloc_if_needed }) catch |err| return switch (err) {
        error.OutOfMemory => error.OutOfMemory,
        else => error.BadModel,
    };
    defer parsed.deinit();
    const out = try gpa.alloc([]u8, parsed.value.materials.len);
    var made: usize = 0;
    errdefer freeNames(gpa, out[0..made]);
    for (parsed.value.materials, out) |material, *name| {
        name.* = try gpa.dupe(u8, material.name);
        made += 1;
    }
    return out;
}

/// Lets go of what `materialNames` gave.
pub fn freeNames(gpa: Allocator, names: []const []u8) void {
    for (names) |name| gpa.free(name);
    gpa.free(names);
}

test "a model's material names are read from its document alone, in order" {
    const names = try materialNames(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "materials": [{ "name": "Rust" }, {}, { "name": "Glass", "pbrMetallicRoughness": {} }] }
    );
    defer freeNames(testing.allocator, names);
    try testing.expectEqual(@as(usize, 3), names.len);
    try testing.expectEqualStrings("Rust", names[0]);
    try testing.expectEqualStrings("", names[1]);
    try testing.expectEqualStrings("Glass", names[2]);
    try testing.expectError(error.BadModel, materialNames(testing.allocator, "not a model"));
}

/// The document and its buffers read; every mesh and picture named but
/// not yet made.
/// What is read of `bytes` by `buildMesh` and `decodeImage` - a GLB's
/// binary part - is read where it is: `bytes` outlives the model's pieces.
pub fn parse(gpa: Allocator, bytes: []const u8, fetch: ?Fetch) Error!Model {
    var model: Model = .{ .arena = .init(gpa), .gpa = gpa };
    errdefer model.deinit();
    const a = model.arena.allocator();
    const parts = try split(bytes);
    const parsed = json.parseAs(Doc, a, parts.text, .{}) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => return error.BadModel,
    };
    const doc = parsed.value;
    model.doc = doc;
    model.extensions = doc.extensions;
    model.extras = doc.extras;
    if (!std.mem.startsWith(u8, doc.asset.version, "2")) return error.UnsupportedModel;
    for (doc.extensionsRequired) |needed| {
        for (understood) |known| {
            if (std.mem.eql(u8, needed, known)) break;
        } else return error.UnsupportedModel;
    }

    // The buffers: the binary part, a data URI, or a file beside it.
    const buffers = try a.alloc([]const u8, doc.buffers.len);
    for (doc.buffers, buffers, 0..) |given, *out, at| {
        out.* = if (given.uri) |uri|
            fromUri(a, uri, fetch) catch |err| switch (err) {
                error.OutOfMemory => return error.OutOfMemory,
                else => return error.BadModel,
            }
        else if (at == 0) parts.bin orelse return error.BadModel else return error.BadModel;
        if (out.len < given.byteLength) return error.BadModel;
    }
    model.buffers = buffers;
    try fillAccessors(&model);

    // The pictures, as stored.
    model.images = try a.alloc(Image, doc.images.len);
    for (doc.images, model.images, 0..) |given, *out, at| {
        out.* = .{ .name = if (given.name.len > 0) given.name else try a.print("Image {d}", .{at}) };
        if (given.bufferView) |view| {
            out.bytes = try viewBytes(&model, view);
        } else if (given.uri) |uri| {
            out.bytes = fromUri(a, uri, fetch) catch |err| blk: {
                if (err == error.OutOfMemory) return error.OutOfMemory;
                try model.note("the picture {s} did not read: {t}", .{ uri, err });
                break :blk &.{};
            };
        }
    }

    // The materials, their pictures by index.
    model.materials = try a.alloc(Material, doc.materials.len);
    for (doc.materials, model.materials, 0..) |given, *out, at| {
        const extended = try extensionsAs(MaterialExtensions, a, given.extensions);
        out.* = .{
            .name = if (given.name.len > 0) given.name else try a.print("Material {d}", .{at}),
            .look = try materialOf(&model, given, extended),
            .extensions = given.extensions,
            .extras = given.extras,
        };
        if (given.pbrMetallicRoughness.baseColorTexture) |info| out.albedo = textureRef(&model, info);
        if (given.emissiveTexture) |info| out.emission = textureRef(&model, info);
        if (given.pbrMetallicRoughness.metallicRoughnessTexture) |info| out.metallic_roughness = textureRef(&model, info);
        if (given.normalTexture) |info| out.normal = textureRef(&model, .{ .index = info.index, .texCoord = info.texCoord });
        if (given.occlusionTexture) |info| out.occlusion = textureRef(&model, .{ .index = info.index, .texCoord = info.texCoord });
        if (extended.KHR_materials_clearcoat) |coat| {
            out.coat_weight = extensionRef(&model, coat.clearcoatTexture);
            out.coat_roughness = extensionRef(&model, coat.clearcoatRoughnessTexture);
            out.coat_normal = extensionRef(&model, coat.clearcoatNormalTexture);
        }
        if (extended.KHR_materials_anisotropy) |grain| out.anisotropy = extensionRef(&model, grain.anisotropyTexture);
        if (extended.KHR_materials_sheen) |sheen| {
            out.sheen_color = extensionRef(&model, sheen.sheenColorTexture);
            out.sheen_roughness = extensionRef(&model, sheen.sheenRoughnessTexture);
        }
        if (extended.KHR_materials_transmission) |light| out.transmission = extensionRef(&model, light.transmissionTexture);
        if (extended.KHR_materials_iridescence) |film| {
            out.film_weight = extensionRef(&model, film.iridescenceTexture);
            out.film_thickness = extensionRef(&model, film.iridescenceThicknessTexture);
        }
        if (extended.KHR_materials_specular) |held| {
            out.specular_weight = extensionRef(&model, held.specularTexture);
            out.specular_color = extensionRef(&model, held.specularColorTexture);
        }
    }

    model.meshes = try a.alloc(MeshData, doc.meshes.len);
    for (doc.meshes, model.meshes, 0..) |given, *out, at| {
        out.* = .{
            .name = if (given.name.len > 0) given.name else try a.print("Mesh {d}", .{at}),
            .extensions = given.extensions,
            .extras = given.extras,
        };
        // Its morphs: as many as its first part has targets, which each of
        // its parts must have as many of.
        const all = if (given.primitives.len > 0) given.primitives[0].targets.len else 0;
        const count = @min(all, mesh.max_morphs);
        if (count == 0) continue;
        if (all > count) try model.note("the mesh {s} has {d} morph targets, past the {d} a mesh may have", .{ out.name, all, mesh.max_morphs });
        for (given.primitives) |part| if (part.targets.len != all) return error.BadModel;
        const said = if (given.extras.get("targetNames") != .null) given.extras.get("targetNames") else given.primitives[0].extras.get("targetNames");
        const names = try a.alloc([]const u8, count);
        const weights = try a.alloc(f32, count);
        for (names, weights, 0..) |*name, *weight, t| {
            name.* = said.get(t).asString() orelse try a.print("Morph {d}", .{t});
            weight.* = if (t < given.weights.len) given.weights[t] else 0;
        }
        out.morph_names = names;
        out.weights = weights;
    }

    model.cameras = try a.alloc(Camera, doc.cameras.len);
    for (doc.cameras, model.cameras) |given, *out| {
        out.* = .{};
        if (std.mem.eql(u8, given.type, "orthographic")) {
            const ortho = given.orthographic orelse continue;
            out.* = .{ .orthogonal = true, .size = 2 * ortho.ymag, .near = ortho.znear, .far = ortho.zfar };
        } else if (given.perspective) |persp| {
            out.* = .{ .fov = persp.yfov, .near = persp.znear, .far = persp.zfar orelse 4000 };
        }
    }

    const root_extended = try extensionsAs(RootExtensions, a, doc.extensions);
    const light_docs: []const LightDoc = if (root_extended.KHR_lights_punctual) |held| held.lights else &.{};
    model.lights = try a.alloc(Light, light_docs.len);
    for (light_docs, model.lights) |given, *out| {
        const kind: Light.Kind = if (std.mem.eql(u8, given.type, "directional")) .directional else if (std.mem.eql(u8, given.type, "spot")) .spot else .point;
        out.* = .{ .kind = kind, .color = Color.fromLinear(given.color[0], given.color[1], given.color[2], 1), .intensity = given.intensity, .range = given.range orelse 0 };
        if (given.spot) |cone| {
            out.inner_cone = cone.innerConeAngle;
            out.outer_cone = cone.outerConeAngle;
        }
    }

    model.nodes = try a.alloc(Node, doc.nodes.len);
    for (doc.nodes, model.nodes, 0..) |given, *out, at| {
        for (given.children) |child| if (child >= doc.nodes.len) return error.BadModel;
        if (given.mesh) |held| if (held >= doc.meshes.len) return error.BadModel;
        if (given.camera) |held| if (held >= doc.cameras.len) return error.BadModel;
        out.* = .{
            .name = if (given.name.len > 0) try pathSafe(a, given.name) else try a.print("Node {d}", .{at}),
            .transform = transformOf(given),
            .mesh = given.mesh,
            .skin = if (given.skin) |held| if (held < doc.skins.len) held else null else null,
            .camera = given.camera,
            .children = given.children,
            .weights = given.weights,
            .extensions = given.extensions,
            .extras = given.extras,
        };
        const extended = try extensionsAs(NodeExtensions, a, given.extensions);
        if (extended.KHR_lights_punctual) |held| {
            if (held.light >= light_docs.len) return error.BadModel;
            out.light = held.light;
        }
    }

    try readSkins(&model);
    try readAnimations(&model);

    // The scene shown: the one it names, the first, or every node no other
    // has as a child.
    if (doc.scenes.len > 0) {
        const shown = doc.scene orelse 0;
        if (shown >= doc.scenes.len) return error.BadModel;
        model.roots = doc.scenes[shown].nodes;
        for (model.roots) |root| if (root >= doc.nodes.len) return error.BadModel;
    } else {
        var held = try a.alloc(bool, doc.nodes.len);
        @memset(held, false);
        for (doc.nodes) |node| for (node.children) |child| {
            held[child] = true;
        };
        var roots: std.ArrayList(u32) = .empty;
        for (held, 0..) |is_child, at| if (!is_child) try roots.append(a, @intCast(at));
        model.roots = roots.items;
    }
    return model;
}

/// Each skin's bones and inverse bind matrices. One of more bones than a
/// vertex can name is left out, and its meshes drawn as they are.
fn readSkins(model: *Model) Error!void {
    const doc = model.doc;
    const a = model.arena.allocator();
    model.skins = try a.alloc(Skin, doc.skins.len);
    for (doc.skins, model.skins, 0..) |given, *out, at| {
        for (given.joints) |joint| if (joint >= doc.nodes.len) return error.BadModel;
        const name = if (given.name.len > 0) given.name else try a.print("Skin {d}", .{at});
        if (given.joints.len > mesh.max_bones) {
            try model.note("the skin {s} has {d} bones, more than {d}: its meshes are drawn as they were made", .{ name, given.joints.len, mesh.max_bones });
            out.* = .{ .name = name, .joints = &.{}, .inverse_binds = &.{} };
            continue;
        }
        const binds = try a.alloc(math.Mat4, given.joints.len);
        @memset(binds, math.Mat4.identity);
        if (given.inverseBindMatrices) |accessor| {
            const view = try viewOf(model, accessor, "inverse bind matrices");
            if (view.components != 16 or view.count < given.joints.len) return error.BadModel;
            for (binds, 0..) |*bind, i| {
                var numbers: [16]f32 = undefined;
                for (&numbers, 0..) |*number, c| number.* = view.float(i, c);
                bind.* = .fromArray(numbers);
            }
        }
        out.* = .{ .name = name, .joints = given.joints, .inverse_binds = binds };
    }
}

/// Each animation's channels: its nodes' places, turns and sizes, keyed.
/// Its meshes' morphs' weights too: a channel for each morph. A channel
/// that names no node is left out, and the weights of a node whose mesh has
/// no morphs are left out and said so.
fn readAnimations(model: *Model) Error!void {
    const doc = model.doc;
    const a = model.arena.allocator();
    var animations: std.ArrayList(Animation) = .empty;
    var weights_noted = false;
    for (doc.animations, 0..) |given, at| {
        var channels: std.ArrayList(Channel) = .empty;
        var length: f32 = 0;
        for (given.channels) |channel| {
            const node = channel.target.node orelse continue;
            if (node >= doc.nodes.len or channel.sampler >= given.samplers.len) return error.BadModel;
            const path: Channel.Path = if (std.mem.eql(u8, channel.target.path, "translation"))
                .translation
            else if (std.mem.eql(u8, channel.target.path, "rotation"))
                .rotation
            else if (std.mem.eql(u8, channel.target.path, "scale"))
                .scale
            else if (std.mem.eql(u8, channel.target.path, "weights"))
                .weights
            else
                continue;
            const sampler = given.samplers[channel.sampler];
            const interpolation: Channel.Interpolation = if (std.mem.eql(u8, sampler.interpolation, "STEP"))
                .step
            else if (std.mem.eql(u8, sampler.interpolation, "CUBICSPLINE"))
                .cubic
            else
                .linear;
            const input = try viewOf(model, sampler.input, "key times");
            const output = try viewOf(model, sampler.output, "key values");
            const per_key: usize = if (interpolation == .cubic) 3 else 1;
            if (path == .weights) {
                // Each key's weights one after another, as many as the
                // mesh's first part has targets: a channel for each morph.
                const mesh_at = doc.nodes[node].mesh orelse continue;
                if (mesh_at >= model.meshes.len) return error.BadModel;
                const count = model.meshes[mesh_at].morph_names.len;
                if (count == 0) {
                    if (!weights_noted) try model.note("the weights of the morphs of a mesh with none are animated", .{});
                    weights_noted = true;
                    continue;
                }
                const all = doc.meshes[mesh_at].primitives[0].targets.len;
                if (input.components != 1 or output.components != 1 or output.count < input.count * per_key * all) return error.BadModel;
                const times = try a.alloc(f32, input.count);
                for (times, 0..) |*time, i| time.* = input.float(i, 0);
                if (times.len > 0) length = @max(length, times[times.len - 1]);
                for (0..count) |morph| {
                    const values = try a.alloc(f32, input.count * per_key);
                    for (values, 0..) |*value, i| value.* = output.float(i * all + morph, 0);
                    try channels.append(a, .{ .node = node, .path = .weights, .morph = @intCast(morph), .interpolation = interpolation, .times = times, .values = values });
                }
                continue;
            }
            const width: usize = if (path == .rotation) 4 else 3;
            if (input.components != 1 or output.components != width or output.count < input.count * per_key) return error.BadModel;
            const times = try a.alloc(f32, input.count);
            for (times, 0..) |*time, i| time.* = input.float(i, 0);
            const values = try a.alloc(f32, input.count * per_key * width);
            for (0..input.count * per_key) |i| for (0..width) |c| {
                values[i * width + c] = output.float(i, c);
            };
            if (times.len > 0) length = @max(length, times[times.len - 1]);
            try channels.append(a, .{ .node = node, .path = path, .interpolation = interpolation, .times = times, .values = values });
        }
        const name = if (given.name.len > 0) given.name else try a.print("Animation {d}", .{at});
        try animations.append(a, .{ .name = name, .channels = channels.items, .length = length });
    }
    model.animations = animations.items;
}

fn transformOf(given: NodeDoc) math.Transform {
    if (given.matrix) |m| return .fromMat4(.fromArray(m));
    var out: math.Transform = .{};
    if (given.translation) |t| out.translation = .init(t[0], t[1], t[2]);
    if (given.rotation) |r| out.rotation = (math.Quat{ .x = r[0], .y = r[1], .z = r[2], .w = r[3] }).norm();
    if (given.scale) |s| out.scale = .init(s[0], s[1], s[2]);
    return out;
}

/// The picture an extension names, as `{"index": n}`: its value is read as it is
/// given, an extension's being left as JSON for those it does not know.
fn extensionRef(model: *Model, given: ?json.Value) ?TextureRef {
    const value = given orelse return null;
    const index = value.get("index").asInt(u32) orelse return null;
    return textureRef(model, .{ .index = index });
}

/// The picture the model's texture `at` shows, as an index into
/// `Model.images`; null for a texture past them, or one that names none.
pub fn imageOf(model: *const Model, at: u32) ?u32 {
    if (at >= model.doc.textures.len) return null;
    const source = model.doc.textures[at].source orelse return null;
    return if (source < model.images.len) source else null;
}

/// Where the model's texture `at` comes from, filtered as its sampler
/// says; null for a texture past them, or one that names no picture.
pub fn textureAt(model: *const Model, at: u32) ?TextureRef {
    return textureRef(model, .{ .index = at });
}

fn textureRef(model: *const Model, info: TextureInfo) ?TextureRef {
    const doc = model.doc;
    if (info.index >= doc.textures.len) return null;
    const texture = doc.textures[info.index];
    const source = texture.source orelse return null;
    if (source >= model.images.len) return null;
    var nearest = false;
    if (texture.sampler) |at| if (at < doc.samplers.len) {
        nearest = (doc.samplers[at].magFilter orelse 9729) == 9728;
    };
    return .{ .image = source, .nearest = nearest };
}

fn materialOf(model: *Model, given: MaterialDoc, extended: MaterialExtensions) Allocator.Error!Material3D {
    const pbr = given.pbrMetallicRoughness;
    const base = pbr.baseColorFactor;
    var look: Material3D = .{
        .albedo_color = Color.fromLinear(base[0], base[1], base[2], base[3]),
        // A glTF material is always tinted by its corners' colours, which
        // are white where a mesh gives none.
        .vertex_color = true,
        .emission = Color.fromLinear(given.emissiveFactor[0], given.emissiveFactor[1], given.emissiveFactor[2], 1),
        .metallic = pbr.metallicFactor,
        .roughness = pbr.roughnessFactor,
        .cull = if (given.doubleSided) .disabled else .back,
        .unshaded = extended.KHR_materials_unlit != null,
    };
    if (given.normalTexture) |info| look.normal_scale = info.scale;
    if (given.occlusionTexture) |info| look.occlusion_strength = info.strength;
    if (extended.KHR_materials_emissive_strength) |strength| look.emission_energy = strength.emissiveStrength;
    if (extended.KHR_materials_ior) |held| look.ior = held.ior;
    // How much it mirrors: glTF's factor of one is what its IOR gives, which
    // is a `specular` of 0.5. A colour is taken by how bright it is.
    if (extended.KHR_materials_specular) |held| {
        const c = held.specularColorFactor;
        look.specular = 0.5 * held.specularFactor * (0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]);
    }
    if (extended.KHR_materials_clearcoat) |coat| {
        look.clearcoat = coat.clearcoatFactor;
        look.clearcoat_roughness = coat.clearcoatRoughnessFactor;
    }
    if (extended.KHR_materials_anisotropy) |grain| {
        look.anisotropy = grain.anisotropyStrength;
        look.anisotropy_rotation = grain.anisotropyRotation;
    }
    // What metal and roughness have no place for: kept for a shading that does,
    // and said by one that does not as it takes the material.
    if (extended.KHR_materials_sheen) |sheen| {
        const c = sheen.sheenColorFactor;
        look.openpbr.fuzz_weight = if (c[0] + c[1] + c[2] > 0) 1 else 0;
        look.openpbr.fuzz_color = Color.fromLinear(c[0], c[1], c[2], 1);
        look.openpbr.fuzz_roughness = sheen.sheenRoughnessFactor;
    }
    if (extended.KHR_materials_transmission) |light| {
        look.openpbr.transmission_weight = light.transmissionFactor;
        // With no volume over it, glTF's is a thin sheet.
        look.openpbr.geometry_thin_walled = true;
    }
    if (extended.KHR_materials_volume) |volume| {
        if (volume.thicknessFactor > 0) look.openpbr.geometry_thin_walled = false;
        if (volume.attenuationDistance) |distance| look.openpbr.transmission_depth = distance;
        const c = volume.attenuationColor;
        look.openpbr.transmission_color = Color.fromLinear(c[0], c[1], c[2], 1);
    }
    if (extended.KHR_materials_iridescence) |film| {
        look.openpbr.thin_film_weight = film.iridescenceFactor;
        look.openpbr.thin_film_ior = film.iridescenceIor;
        // In nanometres there; its picture goes up from nought to it, not from its least.
        look.openpbr.thin_film_thickness = film.iridescenceThicknessMaximum / 1000;
    }
    if (extended.KHR_materials_dispersion) |colours| if (colours.dispersion > 0) {
        // glTF's is 20 over the Abbe number.
        look.openpbr.transmission_dispersion_scale = 1;
        look.openpbr.transmission_dispersion_abbe_number = 20 / colours.dispersion;
    };
    if (std.mem.eql(u8, given.alphaMode, "BLEND")) {
        look.transparency = .alpha;
    } else if (std.mem.eql(u8, given.alphaMode, "MASK")) {
        look.transparency = .scissor;
        look.alpha_scissor_threshold = given.alphaCutoff;
    }
    if (pbr.baseColorTexture) |info| {
        if (info.texCoord != 0) try model.note("the material {s} lays its picture by its second coordinates, which are not read", .{given.name});
        if (info.extensions.KHR_texture_transform) |moved| {
            look.uv_scale = .init(moved.scale[0], moved.scale[1]);
            look.uv_offset = .init(moved.offset[0], moved.offset[1]);
        }
    }
    return look;
}

/// A buffer view's bytes.
fn viewBytes(model: *const Model, at: u32) Error![]const u8 {
    const doc = model.doc;
    if (at >= doc.bufferViews.len) return error.BadModel;
    const view = doc.bufferViews[at];
    if (view.buffer >= model.buffers.len) return error.BadModel;
    const buffer = model.buffers[view.buffer];
    if (view.byteOffset + view.byteLength > buffer.len) return error.BadModel;
    return buffer[@intCast(view.byteOffset)..][0..@intCast(view.byteLength)];
}

/// What an object's `extensions` say of those read here, as `T`: a field
/// each, null where the file gives none. The rest stay in the JSON.
fn extensionsAs(comptime T: type, a: Allocator, value: json.Value) Error!T {
    if (value == .null) return .{};
    const parsed = value.parseAs(T, a, .{}) catch |err| return switch (err) {
        error.OutOfMemory => error.OutOfMemory,
        else => error.BadModel,
    };
    return parsed.value;
}

/// The most bytes an accessor made whole may take: past it, a mistake
/// rather than a model.
const filled_limit = 256 * 1024 * 1024;

/// Each accessor that is not read where it lies made whole, into
/// `Model.filled`: its items from its buffer view, or noughts where it has
/// none, with those its `sparse` gives put over them by their indices.
/// Done once, here, so reading an accessor after takes nothing. One of a
/// kind not read here is left as it is, to be refused only where it is read.
fn fillAccessors(model: *Model) Error!void {
    const a = model.arena.allocator();
    const accessors = model.doc.accessors;
    const filled = try a.alloc(?[]const u8, accessors.len);
    @memset(filled, null);
    for (accessors, filled) |accessor, *out| {
        if (accessor.sparse == null and accessor.bufferView != null) continue;
        const item = itemSize(accessor) catch continue;
        const total = std.math.mul(usize, accessor.count, item) catch return error.BadModel;
        if (total > filled_limit) return error.BadModel;
        const bytes = try a.alloc(u8, total);
        @memset(bytes, 0);
        if (accessor.bufferView != null) {
            const base = try laidOut(model, accessor);
            for (0..accessor.count) |i| @memcpy(bytes[i * item ..][0..item], base.bytes[i * base.stride ..][0..item]);
        }
        if (accessor.sparse) |sparse| {
            const index_kind = sparse.indices.componentType;
            if (index_kind != 5121 and index_kind != 5123 and index_kind != 5125) return error.BadModel;
            const index_size = View.componentSize(index_kind).?;
            const index_bytes = try tightBytes(model, sparse.indices.bufferView, sparse.indices.byteOffset, sparse.count, index_size);
            const values = try tightBytes(model, sparse.values.bufferView, sparse.values.byteOffset, sparse.count, item);
            const indices: View = .{ .bytes = index_bytes, .count = sparse.count, .components = 1, .component = index_kind, .normalized = false, .stride = index_size };
            for (0..sparse.count) |k| {
                const at = indices.index(k);
                if (at >= accessor.count) return error.BadModel;
                @memcpy(bytes[at * item ..][0..item], values[k * item ..][0..item]);
            }
        }
        out.* = bytes;
    }
    model.filled = filled;
}

/// `count` items of `size` bytes each, one after another from `offset` into
/// the buffer view `at`: how a sparse accessor's indices and values lie.
fn tightBytes(model: *const Model, at: u32, offset: u64, count: u32, size: usize) Error![]const u8 {
    const bytes = try viewBytes(model, at);
    if (offset > bytes.len) return error.BadModel;
    const start: usize = @intCast(offset);
    const length = std.math.mul(usize, count, size) catch return error.BadModel;
    if (length > bytes.len - start) return error.BadModel;
    return bytes[start..][0..length];
}

/// A data URI's bytes, or the file it names beside the model's.
fn fromUri(a: Allocator, uri: []const u8, fetch: ?Fetch) ![]const u8 {
    if (std.mem.startsWith(u8, uri, "data:")) {
        const comma = std.mem.findScalar(u8, uri, ',') orelse return error.BadModel;
        if (!std.mem.endsWith(u8, uri[0..comma], ";base64")) return error.BadModel;
        const coded = uri[comma + 1 ..];
        const decoder = std.base64.standard.Decoder;
        const size = decoder.calcSizeForSlice(coded) catch return error.BadModel;
        const out = try a.alloc(u8, size);
        decoder.decode(out, coded) catch return error.BadModel;
        return out;
    }
    const reader = fetch orelse return error.BadModel;
    const named = try percentDecoded(a, uri);
    return reader.read(reader.context, a, named);
}

/// `%20` and the like, as a URI spells them, made what they are.
fn percentDecoded(a: Allocator, uri: []const u8) Allocator.Error![]const u8 {
    if (std.mem.findScalar(u8, uri, '%') == null) return uri;
    var out: std.ArrayList(u8) = .empty;
    var at: usize = 0;
    while (at < uri.len) : (at += 1) {
        if (uri[at] == '%' and at + 2 < uri.len) {
            if (std.fmt.parseInt(u8, uri[at + 1 .. at + 3], 16)) |byte| {
                try out.append(a, byte);
                at += 2;
                continue;
            } else |_| {}
        }
        try out.append(a, uri[at]);
    }
    return out.items;
}

// -------------------------------------------------------------------------
// The pieces
// -------------------------------------------------------------------------

/// The picture at `at` decoded into four bytes a pixel. One of no kind
/// `fluxion_image` reads is left out, and said in `notes` - on the thread that reads
/// the notes once every piece is done.
pub fn decodeImage(model: *Model, at: usize) Error!void {
    const held = &model.images[at];
    if (held.decoded or held.bytes.len == 0) return;
    const picture = image.decode(model.gpa, held.bytes) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => return,
    };
    held.width = picture.width;
    held.height = picture.height;
    held.pixels = picture.pixels;
    held.decoded = true;
}

/// An accessor, as its bytes and how to read them.
const View = struct {
    bytes: []const u8,
    count: u32,
    components: u32,
    component: u32,
    normalized: bool,
    stride: usize,

    fn componentSize(kind: u32) ?usize {
        return switch (kind) {
            5120, 5121 => 1,
            5122, 5123 => 2,
            5125, 5126 => 4,
            else => null,
        };
    }

    /// Item `i`'s component `c`, as a number: a normalized integer made
    /// nought to one (or minus one to one).
    fn float(self: View, i: usize, c: usize) f32 {
        const size = componentSize(self.component).?;
        const at = self.bytes[i * self.stride + c * size ..];
        return switch (self.component) {
            5126 => @bitCast(std.mem.readInt(u32, at[0..4], .little)),
            5121 => blk: {
                const v: f32 = @floatFromInt(at[0]);
                break :blk if (self.normalized) v / 255 else v;
            },
            5120 => blk: {
                const v: f32 = @floatFromInt(@as(i8, @bitCast(at[0])));
                break :blk if (self.normalized) @max(v / 127, -1) else v;
            },
            5123 => blk: {
                const v: f32 = @floatFromInt(std.mem.readInt(u16, at[0..2], .little));
                break :blk if (self.normalized) v / 65535 else v;
            },
            5122 => blk: {
                const v: f32 = @floatFromInt(std.mem.readInt(i16, at[0..2], .little));
                break :blk if (self.normalized) @max(v / 32767, -1) else v;
            },
            5125 => @floatFromInt(std.mem.readInt(u32, at[0..4], .little)),
            else => 0,
        };
    }

    fn index(self: View, i: usize) u32 {
        return self.whole(i, 0);
    }

    /// Item `i`'s component `c`, as a whole number: what a vertex's bones
    /// are named by.
    fn whole(self: View, i: usize, c: usize) u32 {
        const at = self.bytes[i * self.stride + c * (componentSize(self.component) orelse 1) ..];
        return switch (self.component) {
            5121 => at[0],
            5123 => std.mem.readInt(u16, at[0..2], .little),
            5125 => std.mem.readInt(u32, at[0..4], .little),
            else => 0,
        };
    }
};

/// The accessor at `at`: where it lies, or as `fillAccessors` made it whole.
/// Takes nothing, so any thread reads one.
fn viewOf(model: *const Model, at: u32, comptime what: []const u8) Error!View {
    const doc = model.doc;
    if (at >= doc.accessors.len) return error.BadModel;
    const accessor = doc.accessors[at];
    _ = what;
    if (at < model.filled.len) if (model.filled[at]) |bytes| {
        return .{ .bytes = bytes, .count = accessor.count, .components = try componentsOf(accessor), .component = accessor.componentType, .normalized = accessor.normalized, .stride = try itemSize(accessor) };
    };
    return laidOut(model, accessor);
}

/// How many numbers an item of the accessor is.
fn componentsOf(accessor: AccessorDoc) Error!u32 {
    const kind = accessor.type;
    return if (std.mem.eql(u8, kind, "SCALAR")) 1 else if (std.mem.eql(u8, kind, "VEC2")) 2 else if (std.mem.eql(u8, kind, "VEC3")) 3 else if (std.mem.eql(u8, kind, "VEC4")) 4 else if (std.mem.eql(u8, kind, "MAT4")) 16 else error.BadModel;
}

/// An item's bytes, its numbers one after another.
fn itemSize(accessor: AccessorDoc) Error!usize {
    const size = View.componentSize(accessor.componentType) orelse return error.BadModel;
    return (try componentsOf(accessor)) * size;
}

/// An accessor as it lies in its buffer view, its sparse items aside.
fn laidOut(model: *const Model, accessor: AccessorDoc) Error!View {
    const components = try componentsOf(accessor);
    const size = View.componentSize(accessor.componentType) orelse return error.BadModel;
    const view_index = accessor.bufferView orelse return error.BadModel;
    const bytes = try viewBytes(model, view_index);
    const stride: usize = model.doc.bufferViews[view_index].byteStride orelse components * size;
    if (accessor.count == 0) return .{ .bytes = &.{}, .count = 0, .components = components, .component = accessor.componentType, .normalized = accessor.normalized, .stride = stride };
    if (accessor.byteOffset > bytes.len) return error.BadModel;
    const start: usize = @intCast(accessor.byteOffset);
    const needed = start + (accessor.count - 1) * stride + components * size;
    if (needed > bytes.len) return error.BadModel;
    return .{ .bytes = bytes[start..], .count = accessor.count, .components = components, .component = accessor.componentType, .normalized = accessor.normalized, .stride = stride };
}

/// The mesh at `at` built: each primitive's vertices and triangles
/// appended, a surface each.
pub fn buildMesh(model: *Model, at: usize) Error!void {
    const held = &model.meshes[at];
    if (held.built) return;
    const gpa = model.gpa;
    const given = model.doc.meshes[at];
    var vertices: std.ArrayList(mesh.Vertex) = .empty;
    defer vertices.deinit(gpa);
    var indices: std.ArrayList(u32) = .empty;
    defer indices.deinit(gpa);
    var surfaces: std.ArrayList(mesh.Surface) = .empty;
    defer surfaces.deinit(gpa);
    var materials: std.ArrayList(?u32) = .empty;
    defer materials.deinit(gpa);
    // Whether every part brings its lightmap UVs: one that does not leaves
    // the rest's on top of its own.
    var all_second = true;
    // Bent by a skin where any part names its bones: each vertex's bones
    // beside it, on the first bone where a part names none.
    var skin: std.ArrayList(mesh.SkinVertex) = .empty;
    defer skin.deinit(gpa);
    const skinned = for (given.primitives) |primitive| {
        if (primitive.attributes.JOINTS_0 != null and primitive.attributes.WEIGHTS_0 != null) break true;
    } else false;
    var far_bone = false;
    // Each morph's moved vertices, as each part gives them.
    const morphed = held.morph_names.len > 0;
    const moves = try gpa.alloc(std.ArrayList(mesh.MorphDelta), held.morph_names.len);
    for (moves) |*list| list.* = .empty;
    defer {
        for (moves) |*list| list.deinit(gpa);
        gpa.free(moves);
    }
    var flat_morphs = false;
    var morph_tangents = false;

    for (given.primitives) |primitive| {
        if (primitive.mode < 4 or primitive.mode > 6) continue;
        const position_at = primitive.attributes.POSITION orelse continue;
        const positions = try viewOf(model, position_at, "positions");
        if (positions.components != 3) return error.BadModel;
        const base: u32 = @intCast(vertices.items.len);
        const normals: ?View = if (primitive.attributes.NORMAL) |n| try viewOf(model, n, "normals") else null;
        const uvs: ?View = if (primitive.attributes.TEXCOORD_0) |n| try viewOf(model, n, "coordinates") else null;
        const second_uvs: ?View = if (primitive.attributes.TEXCOORD_1) |n| try viewOf(model, n, "second coordinates") else null;
        const colors: ?View = if (primitive.attributes.COLOR_0) |n| try viewOf(model, n, "colours") else null;
        const tangents: ?View = if (primitive.attributes.TANGENT) |n| try viewOf(model, n, "tangents") else null;
        const joints: ?View = if (primitive.attributes.JOINTS_0) |n| try viewOf(model, n, "bones") else null;
        const weights: ?View = if (primitive.attributes.WEIGHTS_0) |n| try viewOf(model, n, "weights") else null;
        if (skinned) try skin.ensureUnusedCapacity(gpa, positions.count);
        try vertices.ensureUnusedCapacity(gpa, positions.count);
        for (0..positions.count) |i| {
            var v: mesh.Vertex = .{ .position = .{ positions.float(i, 0), positions.float(i, 1), positions.float(i, 2) }, .normal = .{ 0, 1, 0 } };
            if (normals) |n| if (i < n.count) {
                v.normal = .{ n.float(i, 0), n.float(i, 1), n.float(i, 2) };
            };
            if (uvs) |n| if (i < n.count) {
                v.uv = .{ n.float(i, 0), n.float(i, 1) };
            };
            if (second_uvs) |n| if (i < n.count) {
                v.uv2 = .{ n.float(i, 0), n.float(i, 1) };
            };
            if (colors) |n| if (i < n.count) {
                const linear = [4]f32{
                    n.float(i, 0),
                    if (n.components > 1) n.float(i, 1) else 1,
                    if (n.components > 2) n.float(i, 2) else 1,
                    if (n.components > 3) n.float(i, 3) else 1,
                };
                const encoded = Color.fromLinear(linear[0], linear[1], linear[2], linear[3]);
                for (encoded.array(), 0..) |value, c| v.color[c] = @intFromFloat(std.math.clamp(value, 0, 1) * 255 + 0.5);
            };
            if (tangents) |n| if (i < n.count and n.components == 4) {
                v.tangent = .{ n.float(i, 0), n.float(i, 1), n.float(i, 2), if (n.float(i, 3) < 0) -1 else 1 };
            };
            vertices.appendAssumeCapacity(v);
            if (skinned) {
                var bones: mesh.SkinVertex = .{};
                if (joints != null and weights != null and i < joints.?.count and i < weights.?.count) {
                    for (0..4) |c| {
                        const joint = if (c < joints.?.components) joints.?.whole(i, c) else 0;
                        const weight = if (c < weights.?.components) weights.?.float(i, c) else 0;
                        if (joint >= mesh.max_bones) {
                            far_bone = true;
                            bones.joints[c] = 0;
                            bones.weights[c] = 0;
                        } else {
                            bones.joints[c] = @intCast(joint);
                            bones.weights[c] = weight;
                        }
                    }
                }
                skin.appendAssumeCapacity(bones.normalized());
            }
        }

        // How far each target moves the part's vertices: those it moves at
        // all. A part with no normals has its corners made apart below, and
        // its morphs left out.
        if (morphed and normals == null) flat_morphs = true;
        if (morphed and normals != null) for (moves, 0..) |*list, t| {
            const target = primitive.targets[t];
            if (target.get("TANGENT") != .null) morph_tangents = true;
            const places: ?View = if (target.get("POSITION").asInt(u32)) |n| try viewOf(model, n, "morph places") else null;
            const turns: ?View = if (target.get("NORMAL").asInt(u32)) |n| try viewOf(model, n, "morph normals") else null;
            if (places) |n| if (n.components != 3) return error.BadModel;
            if (turns) |n| if (n.components != 3) return error.BadModel;
            for (0..positions.count) |i| {
                var delta: mesh.MorphDelta = .{ .vertex = base + @as(u32, @intCast(i)), .position = .{ 0, 0, 0 } };
                if (places) |n| if (i < n.count) {
                    delta.position = .{ n.float(i, 0), n.float(i, 1), n.float(i, 2) };
                };
                if (turns) |n| if (i < n.count) {
                    delta.normal = .{ n.float(i, 0), n.float(i, 1), n.float(i, 2) };
                };
                const moved = for (delta.position ++ delta.normal) |value| {
                    if (@abs(value) > 1e-7) break true;
                } else false;
                if (moved) try list.append(gpa, delta);
            }
        };

        // The corners, as triangles.
        var corners: std.ArrayList(u32) = .empty;
        defer corners.deinit(gpa);
        if (primitive.indices) |n| {
            const view = try viewOf(model, n, "indices");
            try corners.ensureUnusedCapacity(gpa, view.count);
            for (0..view.count) |i| corners.appendAssumeCapacity(view.index(i));
        } else {
            try corners.ensureUnusedCapacity(gpa, positions.count);
            for (0..positions.count) |i| corners.appendAssumeCapacity(@intCast(i));
        }
        const first: u32 = @intCast(indices.items.len);
        switch (primitive.mode) {
            4 => {
                const whole = corners.items.len - corners.items.len % 3;
                for (corners.items[0..whole]) |c| try indices.append(gpa, c + base);
            },
            5 => if (corners.items.len >= 3) for (0..corners.items.len - 2) |i| {
                const a = corners.items[i];
                const b = corners.items[i + 1];
                const c = corners.items[i + 2];
                if (i % 2 == 0) try indices.appendSlice(gpa, &.{ a + base, b + base, c + base }) else try indices.appendSlice(gpa, &.{ b + base, a + base, c + base });
            },
            6 => if (corners.items.len >= 3) for (1..corners.items.len - 1) |i| {
                try indices.appendSlice(gpa, &.{ corners.items[0] + base, corners.items[i] + base, corners.items[i + 1] + base });
            },
            else => unreachable,
        }
        for (indices.items[first..]) |index| if (index >= vertices.items.len) return error.BadModel;
        if (normals == null) try flatten(gpa, &vertices, &indices, if (skinned) &skin else null, base, first);
        // Worked out where the file gives none, or the corners were made
        // apart and lost what it gave.
        if (tangents == null or normals == null) mesh.computeTangentsFrom(vertices.items, indices.items[first..], base);
        const count: u32 = @intCast(indices.items.len - first);
        if (count == 0) continue;
        if (second_uvs == null) all_second = false;
        try surfaces.append(gpa, .{ .first_index = first, .index_count = count });
        try materials.append(gpa, if (primitive.material) |m| if (m < model.materials.len) m else null else null);
    }
    if (surfaces.items.len == 0) try surfaces.append(gpa, .{ .first_index = 0, .index_count = 0 });
    if (surfaces.items.len == 1 and materials.items.len == 0) try materials.append(gpa, null);
    // Bent by more bones than one draw is: its surfaces split into pieces,
    // each drawn with a set of them, and a vertex two sets share copied
    // with its morphs. See `render/bone_sets.zig`.
    var sets: []mesh.BoneSet = &.{};
    errdefer {
        for (sets) |set| set.deinit(gpa);
        gpa.free(sets);
    }
    if (skinned and bone_sets.needed(skin.items)) {
        const given_vertices: u32 = @intCast(vertices.items.len);
        var pieces = try bone_sets.split(gpa, &vertices, &skin, indices.items, surfaces.items);
        defer pieces.deinit(gpa);
        for (moves) |*list| try bone_sets.copyDeltas(gpa, list, pieces.copies, given_vertices);
        const split_materials = try gpa.alloc(?u32, pieces.origins.len);
        defer gpa.free(split_materials);
        for (pieces.origins, split_materials) |origin, *material| material.* = materials.items[origin];
        materials.clearRetainingCapacity();
        try materials.appendSlice(gpa, split_materials);
        surfaces.clearRetainingCapacity();
        try surfaces.appendSlice(gpa, pieces.surfaces);
        sets = pieces.takeSets();
    }
    const own_vertices = try vertices.toOwnedSlice(gpa);
    const own_indices = indices.toOwnedSlice(gpa) catch |err| {
        gpa.free(own_vertices);
        return err;
    };
    var built = mesh.Mesh.adopt(own_vertices, own_indices, surfaces.items) catch {
        gpa.free(own_vertices);
        gpa.free(own_indices);
        return error.BadModel;
    };
    errdefer {
        gpa.free(built.vertices);
        gpa.free(built.indices);
    }
    if (far_bone) try model.note("the mesh {s} names a bone past the {d} a skin may have", .{ held.name, mesh.max_bones });
    if (flat_morphs) try model.note("the mesh {s} has a part with morphs but no normals: its morphs are left out", .{held.name});
    if (morph_tangents) try model.note("the mesh {s}'s morph targets move its tangents, which are left out", .{held.name});
    if (all_second and own_indices.len > 0) {
        built.uv2_texels = brought_uv2_texels;
    } else if (model.unwrap_lightmap and !skinned and !morphed) {
        // A mesh a skeleton bends is lit from the probes, never a lightmap:
        // and unwrapping would part vertices from their bones, as it would
        // from their morphs.
        try lightmap_uv.unwrap(gpa, &built);
    }
    // Its levels: kept in the model's file of them for this very mesh, or
    // made now. One a skeleton bends is made of pieces, each vertex its
    // heaviest bone's: no level joins two, though parts on their own bones lie
    // against each other at rest - what bones take apart stays apart.
    // One with morphs has none: a level made at rest would join what a
    // morph takes apart, the lips of a mouth it opens.
    const parts: []const u32 = if (skinned and !morphed) try piecesOf(gpa, skin.items, built.indices, surfaces.items, sets.len > 0) else &.{};
    defer gpa.free(parts);
    const levels = if (morphed) try gpa.alloc(mesh.Lod, 0) else (try lods.read(gpa, model.lod_file, at, lods.hashOf(built.vertices, built.indices), surfaces.items, built.vertices.len)) orelse
        if (model.make_lods) made: {
            model.lods_made.store(true, .monotonic);
            break :made try lods.make(gpa, built.vertices, built.indices, surfaces.items, parts);
        } else try gpa.alloc(mesh.Lod, 0);
    errdefer {
        for (levels) |*level| level.deinit(gpa);
        gpa.free(levels);
    }
    const morphs = try gpa.alloc(mesh.Morph, if (flat_morphs) 0 else moves.len);
    var made_morphs: usize = 0;
    errdefer {
        for (morphs[0..made_morphs]) |morph| morph.deinit(gpa);
        gpa.free(morphs);
    }
    for (morphs, moves[0..morphs.len], held.morph_names[0..morphs.len]) |*morph, *list, name| {
        const own_name = try gpa.dupe(u8, name);
        errdefer gpa.free(own_name);
        morph.* = .{ .name = own_name, .deltas = try list.toOwnedSlice(gpa) };
        made_morphs += 1;
    }
    held.skin = try skin.toOwnedSlice(gpa);
    held.bone_sets = sets;
    sets = &.{};
    held.surfaces = try surfaces.toOwnedSlice(gpa);
    held.materials = try materials.toOwnedSlice(gpa);
    held.vertices = built.vertices;
    held.indices = built.indices;
    held.uv2_texels = built.uv2_texels;
    held.lods = levels;
    held.morphs = morphs;
    held.built = true;
}

/// Each vertex's piece, for the levels of a mesh a skeleton bends: the bone
/// that moves it most, and for a mesh split into sets of bones, its set -
/// no level joins two sets either.
fn piecesOf(gpa: Allocator, skin: []const mesh.SkinVertex, indices: []const u32, surfaces: []const mesh.Surface, in_sets: bool) Allocator.Error![]u32 {
    const set_of: []const u32 = if (in_sets) try bone_sets.setsOfVertices(gpa, skin.len, indices, surfaces) else &.{};
    defer gpa.free(set_of);
    const out = try gpa.alloc(u32, skin.len);
    for (skin, out, 0..) |held, *piece, v| {
        var most: usize = 0;
        for (held.weights, 0..) |weight, at| {
            if (weight > held.weights[most]) most = at;
        }
        piece.* = bone_sets.pieceOf(if (in_sets) set_of[v] else mesh.no_bone_set, held.joints[most]);
    }
    return out;
}

/// A primitive with no normals made flat, as glTF says it is: each of its
/// triangles' corners a vertex of its own, facing the triangle's way.
fn flatten(gpa: Allocator, vertices: *std.ArrayList(mesh.Vertex), indices: *std.ArrayList(u32), skin: ?*std.ArrayList(mesh.SkinVertex), base: u32, first: u32) Allocator.Error!void {
    const corners = try gpa.dupe(u32, indices.items[first..]);
    defer gpa.free(corners);
    const shared = try gpa.dupe(mesh.Vertex, vertices.items[base..]);
    defer gpa.free(shared);
    const shared_bones = if (skin) |held| try gpa.dupe(mesh.SkinVertex, held.items[base..]) else &.{};
    defer gpa.free(shared_bones);
    vertices.shrinkRetainingCapacity(base);
    indices.shrinkRetainingCapacity(first);
    if (skin) |held| held.shrinkRetainingCapacity(base);
    var at: usize = 0;
    while (at + 3 <= corners.len) : (at += 3) {
        var three: [3]mesh.Vertex = .{ shared[corners[at] - base], shared[corners[at + 1] - base], shared[corners[at + 2] - base] };
        const a = Vec3.fromArray(three[0].position);
        const b = Vec3.fromArray(three[1].position);
        const c = Vec3.fromArray(three[2].position);
        const facing = (b.sub(a).cross(c.sub(a))).tryNorm() orelse Vec3.unit_y;
        for (&three) |*v| v.normal = facing.array();
        const start: u32 = @intCast(vertices.items.len);
        try vertices.appendSlice(gpa, &three);
        try indices.appendSlice(gpa, &.{ start, start + 1, start + 2 });
        if (skin) |held| for (corners[at..][0..3]) |corner| try held.append(gpa, shared_bones[corner - base]);
    }
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

/// A triangle facing `+z`, in a `.gltf` whose buffer is a data URI: its
/// positions, then its indices.
fn triangleGltf(gpa: Allocator, extra_nodes: []const u8) ![]u8 {
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    const indices = [_]u16{ 0, 1, 2, 0 };
    var raw: [@sizeOf(@TypeOf(positions)) + @sizeOf(@TypeOf(indices))]u8 = undefined;
    @memcpy(raw[0..36], std.mem.asBytes(&positions));
    @memcpy(raw[36..], std.mem.asBytes(&indices));
    var coded: [std.base64.standard.Encoder.calcSize(raw.len)]u8 = undefined;
    _ = std.base64.standard.Encoder.encode(&coded, &raw);
    return gpa.print(\\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [{{ "name": "Holder", "translation": [1, 2, 3], "children": [1] }}, {{ "name": "Tri", "mesh": 0, "scale": [2, 2, 2] }}{s}],
        \\  "meshes": [{{ "name": "Triangle", "primitives": [{{ "attributes": {{ "POSITION": 0 }}, "indices": 1, "material": 0 }}] }}],
        \\  "materials": [{{ "name": "Red", "pbrMetallicRoughness": {{ "baseColorFactor": [0.5, 0, 0, 1] }}, "alphaMode": "MASK", "alphaCutoff": 0.25, "doubleSided": true }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 1, "componentType": 5123, "count": 3, "type": "SCALAR" }}
        \\  ],
        \\  "bufferViews": [{{ "buffer": 0, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 36, "byteLength": 6 }}],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}],
        \\  "cameras": [{{ "type": "perspective", "perspective": {{ "yfov": 0.8, "znear": 0.1 }} }}],
        \\  "extensions": {{ "KHR_lights_punctual": {{ "lights": [{{ "type": "directional", "color": [1, 0.5, 0.5], "intensity": 3 }}] }} }}
        \\}}
    , .{ extra_nodes, raw.len, coded });
}

test "a .gltf's triangle, its material, its nodes, a camera and a light are read" {
    const text = try triangleGltf(testing.allocator, ", { \"name\": \"models/eye.vmdl\", \"camera\": 0 }, { \"name\": \"Sun\", \"extensions\": { \"KHR_lights_punctual\": { \"light\": 0 } } }");
    defer testing.allocator.free(text);
    var model = try read(testing.allocator, text, null);
    defer model.deinit();
    try testing.expectEqual(@as(usize, 1), model.meshes.len);
    const tri = model.meshes[0];
    try testing.expectEqual(@as(usize, 3), tri.indices.len);
    // No normals given: worked out flat, facing +z; no pictures' places
    // either, so a tangent any way square to it.
    try testing.expectEqual([3]f32{ 0, 0, 1 }, tri.vertices[0].normal);
    try testing.expectEqual(@as(f32, 0), tri.vertices[0].tangent[2]);
    try testing.expectEqual(@as(f32, 1), @abs(tri.vertices[0].tangent[0]) + @abs(tri.vertices[0].tangent[1]));
    try testing.expectEqual(@as(?u32, 0), tri.materials[0]);

    const red = model.materials[0];
    try testing.expectApproxEqAbs(@as(f32, 0.735357), red.look.albedo_color.r, 0.00001);
    try testing.expectEqual(Material3D.Transparency.scissor, red.look.transparency);
    try testing.expectEqual(@as(f32, 0.25), red.look.alpha_scissor_threshold);
    try testing.expectEqual(Material3D.Cull.disabled, red.look.cull);

    try testing.expectEqualSlices(u32, &.{0}, model.roots);
    try testing.expectEqualStrings("Holder", model.nodes[0].name);
    try testing.expectEqualStrings("models_eye.vmdl", model.nodes[2].name);
    try testing.expect(model.nodes[0].transform.translation.approxEql(.init(1, 2, 3)));
    try testing.expectEqual(@as(?u32, 0), model.nodes[1].mesh);
    try testing.expectEqual(@as(?u32, 0), model.nodes[2].camera);
    try testing.expectApproxEqAbs(@as(f32, 0.8), model.cameras[0].fov, 1e-6);
    try testing.expectEqual(Light.Kind.directional, model.lights[model.nodes[3].light.?].kind);
    try testing.expectEqual(@as(f32, 3), model.lights[0].intensity);
    try testing.expectApproxEqAbs(@as(f32, 0.735357), model.lights[0].color.g, 0.00001);
}

test "a material's IOR and how much it mirrors are read" {
    const text =
        \\{ "asset": { "version": "2.0" }, "extensionsUsed": ["KHR_materials_ior", "KHR_materials_specular"],
        \\  "materials": [{ "name": "Stain", "extensions": { "KHR_materials_ior": { "ior": 1.45 }, "KHR_materials_specular": { "specularFactor": 0 } } },
        \\    { "name": "Screen", "extensions": { "KHR_materials_specular": { "specularColorFactor": [2, 2, 2] } } }] }
    ;
    var model = try read(testing.allocator, text, null);
    defer model.deinit();
    try testing.expectEqual(@as(f32, 1.45), model.materials[0].look.ior);
    try testing.expectEqual(@as(f32, 0), model.materials[0].look.specular);
    try testing.expectApproxEqAbs(@as(f32, 1), model.materials[1].look.specular, 1e-4);
    try testing.expect(model.notes.items.len == 0);
}

test "a material's clear coat and grain are read, and their pictures with them, with nothing to say of them" {
    var model = try read(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_materials_clearcoat", "KHR_materials_anisotropy"],
        \\  "materials": [{ "name": "Lacquer", "extensions": { "KHR_materials_clearcoat": { "clearcoatFactor": 0.75, "clearcoatRoughnessFactor": 0.25 } } },
        \\    { "name": "Brushed", "extensions": { "KHR_materials_anisotropy": { "anisotropyStrength": 0.5, "anisotropyRotation": 1.5 } } }] }
    , null);
    defer model.deinit();
    try testing.expectEqual(@as(f32, 0.75), model.materials[0].look.clearcoat);
    try testing.expectEqual(@as(f32, 0.25), model.materials[0].look.clearcoat_roughness);
    try testing.expectEqual(@as(f32, 0.5), model.materials[1].look.anisotropy);
    try testing.expectEqual(@as(f32, 1.5), model.materials[1].look.anisotropy_rotation);
    try testing.expect(model.notes.items.len == 0);

    var pictured = try read(testing.allocator,
        \\{ "asset": { "version": "2.0" },
        \\  "materials": [{ "name": "Lacquer", "extensions": { "KHR_materials_clearcoat": { "clearcoatFactor": 1, "clearcoatTexture": { "index": 0 } } } }] }
    , null);
    defer pictured.deinit();
    try testing.expectEqual(@as(usize, 0), pictured.notes.items.len);
}

test "what metal and roughness have no place for is read for a shading that does" {
    var model = try read(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "extensionsRequired": ["KHR_materials_sheen", "KHR_materials_transmission", "KHR_materials_volume", "KHR_materials_iridescence", "KHR_materials_dispersion"],
        \\  "materials": [{ "name": "Velvet", "extensions": { "KHR_materials_sheen": { "sheenColorFactor": [1, 0, 0], "sheenRoughnessFactor": 0.25 } } },
        \\    { "name": "Glass", "extensions": { "KHR_materials_transmission": { "transmissionFactor": 0.75 }, "KHR_materials_volume": { "thicknessFactor": 1, "attenuationDistance": 2 }, "KHR_materials_dispersion": { "dispersion": 2 } } },
        \\    { "name": "Sheet", "extensions": { "KHR_materials_transmission": { "transmissionFactor": 1 } } },
        \\    { "name": "Oil", "extensions": { "KHR_materials_iridescence": { "iridescenceFactor": 0.5, "iridescenceIor": 1.5, "iridescenceThicknessMaximum": 300 } } }] }
    , null);
    defer model.deinit();
    try testing.expectEqual(@as(f32, 1), model.materials[0].look.openpbr.fuzz_weight);
    try testing.expectEqual(@as(f32, 0.25), model.materials[0].look.openpbr.fuzz_roughness);
    try testing.expectEqual(@as(f32, 0.75), model.materials[1].look.openpbr.transmission_weight);
    try testing.expectEqual(@as(f32, 2), model.materials[1].look.openpbr.transmission_depth);
    try testing.expect(!model.materials[1].look.openpbr.geometry_thin_walled);
    try testing.expectEqual(@as(f32, 10), model.materials[1].look.openpbr.transmission_dispersion_abbe_number);
    try testing.expect(model.materials[2].look.openpbr.geometry_thin_walled);
    try testing.expectEqual(@as(f32, 0.5), model.materials[3].look.openpbr.thin_film_weight);
    try testing.expectApproxEqAbs(@as(f32, 0.3), model.materials[3].look.openpbr.thin_film_thickness, 1e-5);
}

test "a material's metal, roughness, normal map and occlusion are read, each picture by its index" {
    var model = try read(testing.allocator,
        \\{ "asset": { "version": "2.0" },
        \\  "materials": [{ "name": "Brass",
        \\    "pbrMetallicRoughness": { "metallicFactor": 0.75, "roughnessFactor": 0.25, "metallicRoughnessTexture": { "index": 0 } },
        \\    "normalTexture": { "index": 1, "scale": 0.5 },
        \\    "occlusionTexture": { "index": 2, "strength": 0.8 } },
        \\    { "name": "Plain" }],
        \\  "textures": [{ "source": 0 }, { "source": 1 }, { "source": 2 }],
        \\  "images": [{ "uri": "surface.png" }, { "uri": "normal.png" }, { "uri": "occlusion.png" }] }
    , null);
    defer model.deinit();
    const brass = model.materials[0];
    try testing.expectEqual(@as(f32, 0.75), brass.look.metallic);
    try testing.expectEqual(@as(f32, 0.25), brass.look.roughness);
    try testing.expectEqual(@as(f32, 0.5), brass.look.normal_scale);
    try testing.expectEqual(@as(f32, 0.8), brass.look.occlusion_strength);
    try testing.expectEqual(@as(u32, 0), brass.metallic_roughness.?.image);
    try testing.expectEqual(@as(u32, 1), brass.normal.?.image);
    try testing.expectEqual(@as(u32, 2), brass.occlusion.?.image);
    // glTF's own first values: all metal, all rough.
    const plain = model.materials[1];
    try testing.expectEqual(@as(f32, 1), plain.look.metallic);
    try testing.expectEqual(@as(f32, 1), plain.look.roughness);
    try testing.expect(plain.normal == null);
}

test "a .glb's document and binary part are read, and a strip and a fan become triangles" {
    // Four corners of a square, as a strip and as a fan.
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 1, 0 };
    const document =
        \\{"asset":{"version":"2.0"},"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":0},"mode":5},{"attributes":{"POSITION":0,"NORMAL":0},"mode":6}]}],
        \\"accessors":[{"bufferView":0,"componentType":5126,"count":4,"type":"VEC3"}],"bufferViews":[{"buffer":0,"byteLength":48}],"buffers":[{"byteLength":48}],"nodes":[{"mesh":0}]}
    ;
    const padded_text = (document.len + 3) / 4 * 4;
    var glb: std.ArrayList(u8) = .empty;
    defer glb.deinit(testing.allocator);
    const total: u32 = @intCast(12 + 8 + padded_text + 8 + 48);
    try glb.appendSlice(testing.allocator, "glTF");
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&@as(u32, 2)));
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&total));
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&@as(u32, @intCast(padded_text))));
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&@as(u32, 0x4E4F534A)));
    try glb.appendSlice(testing.allocator, document);
    try glb.appendNTimes(testing.allocator, ' ', padded_text - document.len);
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&@as(u32, 48)));
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&@as(u32, 0x004E4942)));
    try glb.appendSlice(testing.allocator, std.mem.asBytes(&positions));

    var model = try read(testing.allocator, glb.items, null);
    defer model.deinit();
    const square = model.meshes[0];
    // Two triangles each, two surfaces, with no scene: the node is a root.
    try testing.expectEqual(@as(usize, 12), square.indices.len);
    try testing.expectEqual(@as(usize, 2), square.surfaces.len);
    try testing.expectEqual(@as(u32, 6), square.surfaces[1].first_index);
    try testing.expectEqualSlices(u32, &.{0}, model.roots);
    // Each triangle of the strip turns the same way.
    for (0..2) |t| {
        const v = square.vertices;
        const i = square.indices[t * 3 ..][0..3];
        const a = Vec3.fromArray(v[i[0]].position);
        const b = Vec3.fromArray(v[i[1]].position);
        const c = Vec3.fromArray(v[i[2]].position);
        try testing.expect(b.sub(a).cross(c.sub(a)).z > 0);
    }
}

/// Two bones up the y axis bending a square, and an animation of them: a
/// turn, straight; a place, stepped; a size, along a cubic spline. Its
/// weights are normalized shorts, and its skin's inverse bind matrices a
/// MAT4 accessor.
pub fn skinnedGltf(gpa: Allocator) ![]u8 {
    var raw: std.ArrayList(u8) = .empty;
    defer raw.deinit(gpa);
    const positions = [_]f32{ -0.5, 0, 0, 0.5, 0, 0, 0.5, 2, 0, -0.5, 2, 0 };
    const joints = [_]u8{ 0, 1, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
    const weights = [_]u16{ 65535, 0, 0, 0, 65535, 0, 0, 0, 32767, 32768, 0, 0, 0, 0, 0, 0 };
    const indices = [_]u16{ 0, 1, 2, 0, 2, 3 };
    // Column-major: the first bone at the origin, the second one up.
    const binds = [_]f32{ 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -1, 0, 1 };
    const times = [_]f32{ 0, 1 };
    const half = std.math.sqrt1_2;
    const turns = [_]f32{ 0, 0, 0, 1, 0, 0, half, half };
    const places = [_]f32{ 0, 0, 0, 0, 3, 0 };
    // In-tangent, value, out-tangent, for each of the two keys.
    const sizes = [_]f32{ 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 2, 2, 2, 0, 0, 0 };
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&positions)); // 0, 48
    try raw.appendSlice(gpa, &joints); // 48, 16
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&weights)); // 64, 32
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&indices)); // 96, 12
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&binds)); // 108, 128
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&times)); // 236, 8
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&turns)); // 244, 32
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&places)); // 276, 24
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&sizes)); // 300, 72
    const coded = try gpa.alloc(u8, std.base64.standard.Encoder.calcSize(raw.items.len));
    defer gpa.free(coded);
    _ = std.base64.standard.Encoder.encode(coded, raw.items);
    return gpa.print(\\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "extensionsRequired": ["KHR_mesh_quantization"],
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [
        \\    {{ "name": "Armature", "children": [1, 3] }},
        \\    {{ "name": "Lower", "children": [2] }},
        \\    {{ "name": "Upper", "translation": [0, 1, 0] }},
        \\    {{ "name": "Body", "mesh": 0, "skin": 0 }}
        \\  ],
        \\  "meshes": [{{ "name": "Square", "primitives": [{{ "attributes": {{ "POSITION": 0, "JOINTS_0": 1, "WEIGHTS_0": 2 }}, "indices": 3 }}] }}],
        \\  "skins": [{{ "name": "Bones", "inverseBindMatrices": 4, "joints": [1, 2] }}],
        \\  "animations": [{{ "name": "Bend",
        \\    "channels": [
        \\      {{ "sampler": 0, "target": {{ "node": 2, "path": "rotation" }} }},
        \\      {{ "sampler": 1, "target": {{ "node": 1, "path": "translation" }} }},
        \\      {{ "sampler": 2, "target": {{ "node": 2, "path": "scale" }} }},
        \\      {{ "sampler": 0, "target": {{ "node": 3, "path": "weights" }} }}
        \\    ],
        \\    "samplers": [
        \\      {{ "input": 5, "output": 6 }},
        \\      {{ "input": 5, "output": 7, "interpolation": "STEP" }},
        \\      {{ "input": 5, "output": 8, "interpolation": "CUBICSPLINE" }}
        \\    ] }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 4, "type": "VEC3" }},
        \\    {{ "bufferView": 1, "componentType": 5121, "count": 4, "type": "VEC4" }},
        \\    {{ "bufferView": 2, "componentType": 5123, "normalized": true, "count": 4, "type": "VEC4" }},
        \\    {{ "bufferView": 3, "componentType": 5123, "count": 6, "type": "SCALAR" }},
        \\    {{ "bufferView": 4, "componentType": 5126, "count": 2, "type": "MAT4" }},
        \\    {{ "bufferView": 5, "componentType": 5126, "count": 2, "type": "SCALAR" }},
        \\    {{ "bufferView": 6, "componentType": 5126, "count": 2, "type": "VEC4" }},
        \\    {{ "bufferView": 7, "componentType": 5126, "count": 2, "type": "VEC3" }},
        \\    {{ "bufferView": 8, "componentType": 5126, "count": 6, "type": "VEC3" }}
        \\  ],
        \\  "bufferViews": [
        \\    {{ "buffer": 0, "byteOffset": 0, "byteLength": 48 }}, {{ "buffer": 0, "byteOffset": 48, "byteLength": 16 }},
        \\    {{ "buffer": 0, "byteOffset": 64, "byteLength": 32 }}, {{ "buffer": 0, "byteOffset": 96, "byteLength": 12 }},
        \\    {{ "buffer": 0, "byteOffset": 108, "byteLength": 128 }}, {{ "buffer": 0, "byteOffset": 236, "byteLength": 8 }},
        \\    {{ "buffer": 0, "byteOffset": 244, "byteLength": 32 }}, {{ "buffer": 0, "byteOffset": 276, "byteLength": 24 }},
        \\    {{ "buffer": 0, "byteOffset": 300, "byteLength": 72 }}
        \\  ],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}]
        \\}}
    , .{ raw.items.len, coded });
}

test "a skin's bones, its vertices' weights and an animation's channels are read" {
    const text = try skinnedGltf(testing.allocator);
    defer testing.allocator.free(text);
    var model = try read(testing.allocator, text, null);
    defer model.deinit();

    try testing.expectEqual(@as(usize, 1), model.skins.len);
    const bones = model.skins[0];
    try testing.expectEqualStrings("Bones", bones.name);
    try testing.expectEqualSlices(u32, &.{ 1, 2 }, bones.joints);
    try testing.expect(bones.inverse_binds[1].translation().approxEql(.init(0, -1, 0)));
    try testing.expectEqual(@as(?u32, 0), model.nodes[3].skin);

    // Each vertex's bones, the weights made to sum to one - with no normals,
    // each triangle's corners made apart, and their bones with them.
    const square = model.meshes[0];
    try testing.expectEqual(@as(usize, 6), square.skin.len);
    try testing.expectEqual([4]u16{ 0, 1, 0, 0 }, square.skin[0].joints);
    try testing.expectEqual(@as(f32, 1), square.skin[0].weights[0]);
    try testing.expectApproxEqAbs(@as(f32, 0.5), square.skin[2].weights[0], 0.001);
    try testing.expectApproxEqAbs(@as(f32, 1), square.skin[2].weights[0] + square.skin[2].weights[1], 0.0001);
    try testing.expectEqual(square.skin[2], square.skin[4]);
    // A vertex with no weight hangs from its first bone.
    try testing.expectEqual([4]f32{ 1, 0, 0, 0 }, square.skin[5].weights);

    // Three channels; the weights of a mesh with no morphs are left out,
    // and said so.
    const bend = model.animations[0];
    try testing.expectEqualStrings("Bend", bend.name);
    try testing.expectEqual(@as(f32, 1), bend.length);
    try testing.expectEqual(@as(usize, 3), bend.channels.len);
    try testing.expectEqual(Channel.Path.rotation, bend.channels[0].path);
    try testing.expectEqual(Channel.Interpolation.linear, bend.channels[0].interpolation);
    try testing.expectEqual(@as(usize, 8), bend.channels[0].values.len);
    try testing.expectEqual(Channel.Interpolation.step, bend.channels[1].interpolation);
    try testing.expectEqual(@as(u32, 1), bend.channels[1].node);
    try testing.expectEqual(Channel.Interpolation.cubic, bend.channels[2].interpolation);
    try testing.expectEqual(@as(usize, 18), bend.channels[2].values.len);
    try testing.expectEqual(@as(usize, 1), model.notes.items.len);
}

/// A triangle called `Face` with two morphs: `Smile` lifts its second
/// corner half a unit, and `Blink` pushes its third one forward and turns
/// its normal along x - the mesh's `extras.targetNames` naming them, its
/// `weights` a quarter and nought. An animation, `Talk`, takes their
/// weights from nought and nought to one and a half over a second.
pub fn morphedGltf(gpa: Allocator) ![]u8 {
    var raw: std.ArrayList(u8) = .empty;
    defer raw.deinit(gpa);
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    const normals = [_]f32{ 0, 0, 1, 0, 0, 1, 0, 0, 1 };
    const smile = [_]f32{ 0, 0, 0, 0, 0.5, 0, 0, 0, 0 };
    const blink = [_]f32{ 0, 0, 0, 0, 0, 0, 0, 0, 1 };
    const blink_normals = [_]f32{ 0, 0, 0, 0, 0, 0, 1, 0, 0 };
    const times = [_]f32{ 0, 1 };
    const weights = [_]f32{ 0, 0, 1, 0.5 };
    for ([_][]const f32{ &positions, &normals, &smile, &blink, &blink_normals, &times, &weights }) |part| try raw.appendSlice(gpa, std.mem.sliceAsBytes(part));
    const coded = try gpa.alloc(u8, std.base64.standard.Encoder.calcSize(raw.items.len));
    defer gpa.free(coded);
    _ = std.base64.standard.Encoder.encode(coded, raw.items);
    return gpa.print(\\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [{{ "name": "Face", "mesh": 0 }}],
        \\  "meshes": [{{ "name": "Face", "weights": [0.25, 0], "extras": {{ "targetNames": ["Smile", "Blink"] }},
        \\    "primitives": [{{ "attributes": {{ "POSITION": 0, "NORMAL": 1 }}, "targets": [{{ "POSITION": 2 }}, {{ "POSITION": 3, "NORMAL": 4 }}] }}] }}],
        \\  "animations": [{{ "name": "Talk",
        \\    "channels": [{{ "sampler": 0, "target": {{ "node": 0, "path": "weights" }} }}],
        \\    "samplers": [{{ "input": 5, "output": 6 }}] }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 2, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 3, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 4, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 5, "componentType": 5126, "count": 2, "type": "SCALAR" }},
        \\    {{ "bufferView": 6, "componentType": 5126, "count": 4, "type": "SCALAR" }}
        \\  ],
        \\  "bufferViews": [
        \\    {{ "buffer": 0, "byteOffset": 0, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 36, "byteLength": 36 }},
        \\    {{ "buffer": 0, "byteOffset": 72, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 108, "byteLength": 36 }},
        \\    {{ "buffer": 0, "byteOffset": 144, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 180, "byteLength": 8 }},
        \\    {{ "buffer": 0, "byteOffset": 188, "byteLength": 16 }}
        \\  ],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}]
        \\}}
    , .{ raw.items.len, coded });
}

test "a mesh's morph targets are its morphs, named and weighed as the file says, and an animation's weights a channel each" {
    const text = try morphedGltf(testing.allocator);
    defer testing.allocator.free(text);
    var model = try read(testing.allocator, text, null);
    defer model.deinit();
    try testing.expectEqual(@as(usize, 0), model.notes.items.len);

    const face = model.meshes[0];
    try testing.expectEqual(@as(usize, 2), face.morph_names.len);
    try testing.expectEqualStrings("Smile", face.morph_names[0]);
    try testing.expectEqualStrings("Blink", face.morph_names[1]);
    try testing.expectEqualSlices(f32, &.{ 0.25, 0 }, face.weights);
    // Each morph keeps only the vertices it moves; with morphs, no levels.
    try testing.expectEqual(@as(usize, 2), face.morphs.len);
    try testing.expectEqualStrings("Smile", face.morphs[0].name);
    try testing.expectEqual(@as(usize, 1), face.morphs[0].deltas.len);
    try testing.expectEqual(mesh.MorphDelta{ .vertex = 1, .position = .{ 0, 0.5, 0 } }, face.morphs[0].deltas[0]);
    try testing.expectEqual(mesh.MorphDelta{ .vertex = 2, .position = .{ 0, 0, 1 }, .normal = .{ 1, 0, 0 } }, face.morphs[1].deltas[0]);
    try testing.expectEqual(@as(usize, 0), face.lods.len);

    // A channel of weights is a channel for each morph, its keys' weights
    // taken apart.
    const talk = model.animations[0];
    try testing.expectEqual(@as(usize, 2), talk.channels.len);
    for (talk.channels, 0..) |channel, at| {
        try testing.expectEqual(Channel.Path.weights, channel.path);
        try testing.expectEqual(@as(u32, @intCast(at)), channel.morph);
        try testing.expectEqual(@as(usize, 1), channel.width());
    }
    try testing.expectEqualSlices(f32, &.{ 0, 1 }, talk.channels[0].values);
    try testing.expectEqualSlices(f32, &.{ 0, 0.5 }, talk.channels[1].values);

    // A part with fewer targets than the first is refused.
    const uneven = try std.mem.replaceOwned(u8, testing.allocator, text,
        \\"targets": [{ "POSITION": 2 }, { "POSITION": 3, "NORMAL": 4 }] }]
    ,
        \\"targets": [{ "POSITION": 2 }, { "POSITION": 3, "NORMAL": 4 }] }, { "attributes": { "POSITION": 0 }, "targets": [{ "POSITION": 2 }] }]
    );
    defer testing.allocator.free(uneven);
    try testing.expect(!std.mem.eql(u8, text, uneven));
    try testing.expectError(error.BadModel, read(testing.allocator, uneven, null));
}

test "what is not glTF 2.0 is refused, and a number past what it names too" {
    try testing.expectError(error.BadModel, read(testing.allocator, "not json", null));
    try testing.expectError(error.UnsupportedModel, read(testing.allocator, "{\"asset\":{\"version\":\"1.0\"}}", null));
    try testing.expectError(error.UnsupportedModel, read(testing.allocator, "{\"asset\":{\"version\":\"2.0\"},\"extensionsRequired\":[\"KHR_draco_mesh_compression\"]}", null));
    try testing.expectError(error.BadModel, read(testing.allocator, "{\"asset\":{\"version\":\"2.0\"},\"nodes\":[{\"mesh\":4}]}", null));
}

/// A triangle's corners, then a sparse accessor's one index - `index` - and
/// the place it gives, `(0, 5, 0)`, each in a buffer view of its own, with
/// the accessors `accessors` over them; the first is a mesh's positions.
fn sparseGltf(gpa: Allocator, index: u16, accessors: []const u8) ![]u8 {
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    const indices = [_]u16{ index, 0 };
    const values = [_]f32{ 0, 5, 0 };
    var raw: [36 + 4 + 12]u8 = undefined;
    @memcpy(raw[0..36], std.mem.asBytes(&positions));
    @memcpy(raw[36..40], std.mem.asBytes(&indices));
    @memcpy(raw[40..], std.mem.asBytes(&values));
    var coded: [std.base64.standard.Encoder.calcSize(raw.len)]u8 = undefined;
    _ = std.base64.standard.Encoder.encode(&coded, &raw);
    return gpa.print(\\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "meshes": [{{ "primitives": [{{ "attributes": {{ "POSITION": 0 }} }}] }}],
        \\  "accessors": [{s}],
        \\  "bufferViews": [{{ "buffer": 0, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 36, "byteLength": 2 }}, {{ "buffer": 0, "byteOffset": 40, "byteLength": 12 }}],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}]
        \\}}
    , .{ accessors, raw.len, coded });
}

const one_sparse = "\"sparse\": { \"count\": 1, \"indices\": { \"bufferView\": 1, \"componentType\": 5123 }, \"values\": { \"bufferView\": 2 } }";

const over_sparse = "{ \"bufferView\": 0, \"componentType\": 5126, \"count\": 3, \"type\": \"VEC3\", " ++ one_sparse ++ " }";

test "a sparse accessor is read over its buffer view's items or over noughts, and one with neither is noughts" {
    const text = try sparseGltf(testing.allocator, 2, over_sparse ++
        ", { \"componentType\": 5126, \"count\": 3, \"type\": \"VEC3\", " ++ one_sparse ++ " }" ++
        ", { \"componentType\": 5126, \"count\": 2, \"type\": \"VEC2\" }");
    defer testing.allocator.free(text);
    var model = try read(testing.allocator, text, null);
    defer model.deinit();

    // Over its buffer view: the third corner moved, the rest as they lie.
    const moved = try viewOf(&model, 0, "positions");
    try testing.expectEqual(@as(u32, 3), moved.count);
    try testing.expectEqual(@as(f32, 1), moved.float(1, 0));
    try testing.expectEqual(@as(f32, 5), moved.float(2, 1));
    try testing.expectEqual(@as(f32, 0), moved.float(2, 0));
    // The mesh built from it has the corner where the sparse items put it.
    for (model.meshes[0].vertices) |v| {
        if (v.position[1] == 5) break;
    } else return error.TestUnexpectedResult;

    // With no buffer view, noughts but for what it gives.
    const bare = try viewOf(&model, 1, "positions");
    try testing.expectEqual(@as(f32, 0), bare.float(1, 0));
    try testing.expectEqual(@as(f32, 5), bare.float(2, 1));
    const empty = try viewOf(&model, 2, "coordinates");
    try testing.expectEqual(@as(u32, 2), empty.components);
    try testing.expectEqual(@as(f32, 0), empty.float(1, 1));
}

test "a sparse accessor's index past its items, or indices of a kind it cannot have, or more than its views hold, are refused" {
    const past = try sparseGltf(testing.allocator, 3, over_sparse);
    defer testing.allocator.free(past);
    try testing.expectError(error.BadModel, parse(testing.allocator, past, null));

    const floats = try sparseGltf(testing.allocator, 0,
        \\{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "sparse": { "count": 1, "indices": { "bufferView": 1, "componentType": 5126 }, "values": { "bufferView": 2 } } }
    );
    defer testing.allocator.free(floats);
    try testing.expectError(error.BadModel, parse(testing.allocator, floats, null));

    const many = try sparseGltf(testing.allocator, 0,
        \\{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "sparse": { "count": 2, "indices": { "bufferView": 1, "componentType": 5121 }, "values": { "bufferView": 2 } } }
    );
    defer testing.allocator.free(many);
    try testing.expectError(error.BadModel, parse(testing.allocator, many, null));
}

test "what a file says in its extensions and extras is kept as JSON, and VRM's are no reason to refuse it" {
    var model = try parse(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "extensionsUsed": ["VRMC_vrm", "VRMC_node_constraint", "VRMC_materials_mtoon", "KHR_materials_unlit"],
        \\  "extensionsRequired": ["VRMC_vrm", "VRMC_springBone", "VRMC_node_constraint", "VRMC_materials_mtoon"],
        \\  "extensions": { "VRMC_vrm": { "specVersion": "1.0", "meta": { "name": "Doll", "licenseUrl": "https://vrm.dev/licenses/1.0/" } } },
        \\  "extras": { "made": "by hand" },
        \\  "nodes": [{ "name": "Head", "extensions": { "VRMC_node_constraint": { "specVersion": "1.0" } }, "extras": { "tag": 7 } }],
        \\  "meshes": [{ "name": "Face", "primitives": [], "extras": { "targetNames": ["Blink", "Joy"] } }],
        \\  "materials": [{ "name": "Skin", "extensions": { "KHR_materials_unlit": {}, "VRMC_materials_mtoon": { "specVersion": "1.0", "shadeColorFactor": [0.5, 0.25, 0.25] } }, "extras": { "queue": 2 } }] }
    , null);
    defer model.deinit();
    try testing.expectEqualStrings("https://vrm.dev/licenses/1.0/", model.extensions.get("VRMC_vrm").get("meta").get("licenseUrl").asString().?);
    try testing.expectEqualStrings("by hand", model.extras.get("made").asString().?);
    try testing.expectEqualStrings("1.0", model.nodes[0].extensions.get("VRMC_node_constraint").get("specVersion").asString().?);
    try testing.expectEqual(@as(?u32, 7), model.nodes[0].extras.get("tag").asInt(u32));
    try testing.expectEqual(@as(usize, 2), model.meshes[0].extras.get("targetNames").len());
    try testing.expectEqualStrings("Joy", model.meshes[0].extras.get("targetNames").get(1).asString().?);
    // What is read of a material's extensions still is, beside what is kept.
    const skin = model.materials[0];
    try testing.expect(skin.look.unshaded);
    try testing.expectEqual(@as(?f32, 0.25), skin.extensions.get("VRMC_materials_mtoon").get("shadeColorFactor").get(1).asFloat(f32));
    try testing.expectEqual(@as(?u32, 2), skin.extras.get("queue").asInt(u32));

    // VRM 0.x's one extension; and a file with none keeps none.
    var old = try parse(testing.allocator,
        \\{ "asset": { "version": "2.0" }, "extensionsRequired": ["VRM"], "extensions": { "VRM": { "exporterVersion": "UniVRM-0.99" } }, "nodes": [{ "name": "Hips" }] }
    , null);
    defer old.deinit();
    try testing.expectEqualStrings("UniVRM-0.99", old.extensions.get("VRM").get("exporterVersion").asString().?);
    try testing.expect(old.extras == .null);
    try testing.expect(old.nodes[0].extensions == .null);
}

test "a VRM file named by FLUXION_TEST_VRM reads whole as glTF, with what VRM adds kept" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, or the test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(filled_limit));
    defer testing.allocator.free(bytes);
    var model = try read(testing.allocator, bytes, null);
    defer model.deinit();
    try testing.expect(model.meshes.len > 0);
    const vrm = model.extensions.get("VRMC_vrm");
    if (vrm != .null) {
        try testing.expect(vrm.get("meta").get("licenseUrl").asString() != null);
    } else {
        try testing.expect(model.extensions.get("VRM").get("meta") != .null);
    }
}

test "a material's extensions' pictures go to the numbers they are of, in the channels glTF keeps them in" {
    const handles = [_]TextureHandle{ .{ .index = 1, .generation = 1 }, .{ .index = 2, .generation = 1 }, .{ .index = 3, .generation = 1 } };
    var look: Material3D = .{};
    const material: Material = .{
        .name = "painted",
        .look = .{},
        .coat_weight = .{ .image = 0 },
        .coat_roughness = .{ .image = 0 },
        .anisotropy = .{ .image = 1 },
        .sheen_roughness = .{ .image = 2 },
    };
    material.layPictures(&look, &handles);
    try testing.expect(look.openpbr.coat_weight_map.texture.eql(handles[0]));
    try testing.expectEqual(.red, look.openpbr.coat_weight_map.channel);
    try testing.expectEqual(.green, look.openpbr.coat_roughness_map.channel);
    try testing.expect(look.openpbr.geometry_tangent_map.eql(handles[1]));
    try testing.expectEqual(.blue, look.openpbr.specular_roughness_anisotropy_map.channel);
    try testing.expectEqual(.alpha, look.openpbr.fuzz_roughness_map.channel);
    try testing.expect(look.openpbr.transmission_weight_map.texture.isNone());
}
