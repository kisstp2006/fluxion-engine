// SPDX-License-Identifier: MIT OR Apache-2.0

//! A model file is a scene: `app.loadScene("res://models/robot.glb")` - or
//! `app.instantiate` with it, or a scene that has one as an instance - gives
//! the tree its nodes make, each a `Transform3D` with a `MeshInstance3D`, a
//! `Camera3D`, a `DirectionalLight3D`, a `PointLight3D` or a `SpotLight3D`
//! as the node has, under a root named after the file.
//!
//! ```zig
//! const robot = try app.loadScene("res://models/robot.glb");
//! const one = try app.instantiate(robot, level);
//! ```
//!
//! What it is made of is kept under its name with what it is after a `#`:
//! `res://models/robot.glb#mesh/0`, `#material/2`, `#image/1`,
//! `#skeleton/0`, `#animations`. A scene or a script can name one of those
//! as any file - the model is read first.
//!
//! **A skin** is a `Skeleton` - its bones are not entities - on the entity
//! of the node its top bones hang from (the model's root where they hang
//! from none), as a `Skeleton3D`; the node whose mesh it bends gets a
//! `MeshInstance3D` whose `skeleton` names that entity - and whose `gi_mode`,
//! as that of every mesh a bone carries, is dynamic: it moves, so the
//! probes light it and no lightmap is baked with it in the pose it had.
//! What hangs from a
//! bone in the file is put under an entity named after the bone, with a
//! `BoneAttachment3D`, under the skeleton's entity.
//!
//! **Its animations** are one library, `#animations`, which an
//! `AnimationPlayer` on the model's root plays: a bone's channel a track of
//! the bone on its skeleton's entity, any other node's a track of its
//! entity's `Transform3D`. A cubic spline is turned into straight keys,
//! thirty a second; a step's track jumps from key to key. A bone hung from
//! its parent bone through nodes that are not bones - folded into its place
//! at rest - is baked with them: its place through them at each of their
//! keys and its, and thirty times a second between. One whose name
//! ends in `loop` goes round and round, and with `"loop_animations": true`
//! in the `.import` file every one does.
//!
//! **A person.** A VRM is an avatar, and so is a model whose import names
//! which of its nodes is which of a person's bones - `"humanoid": "mixamo"`
//! for a Mixamo rig's, by their names, or `"listed"` with `humanoid_bones`:
//! its root gets an `Avatar3D`, and an animation of a person plays on it.
//! With `"humanoid_animations": true`, its own animations are read as a
//! person's: each of its person's bones keyed in a person's space, to play
//! on any avatar; what moves anything else is kept as it is. A `.vrma`'s
//! always are, and are nothing else.
//!
//! - **glTF 2.0** - `.glb`, or `.gltf` with its files beside it - is read
//!   as it is: see `assets/gltf.zig`.
//! - **VRM** - `.vrm`, 0.x or 1.0 - is a `.glb`, read as one; what makes
//!   it an avatar is read from it by `assets/vrm.zig`.
//! - **VRM animation** - `.vrma` - is a `.glb` too, whose animations are a
//!   person's, to play on any avatar: see `assets/vrma.zig` and
//!   `animation/humanoid.zig`.
//! - **FBX and Blender files** are turned into glTF by an editor, with the
//!   Blender it finds on the machine, into the project's
//!   `.fluxion/imported/` folder; a game reads that. One no editor has
//!   turned is `error.NotImported`.
//! - **`<file>.import`** beside the model says how it is brought in:
//!   `{ "scale": 0.01 }` for a model made in centimetres, and
//!   `"lightmap_uvs": true` for one a lightmap lights that brings no second
//!   coordinates of its own: they are worked out as it is read. A VRM's
//!   says what was accepted of its licence, in `vrm`: an editor asks before
//!   it reads one, and a game reads it either way.
//!
//! A model read in the background (`App.loadInBackground`) has its meshes
//! made and its pictures decoded on the loading threads, each on its own;
//! see `assets/background_load.zig`.

const std = @import("std");

/// Whether this engine was built with the 3D world: see `-D3d`.
const has_3d = @import("engine_options").has_3d;
const testing = std.testing;
const Allocator = std.mem.Allocator;

const json = @import("fluxion_json");
const math = @import("fluxion_math");
const Uuid = @import("fluxion_id").Uuid;

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const attr = @import("../reflect/attr.zig");
const file_table = @import("file_table.zig");
const gltf = @import("gltf.zig");
const vrm = @import("vrm.zig");
const vrma = @import("vrma.zig");
const vrm_meta = @import("vrm_meta.zig");
const vrm_materials = @import("vrm_materials.zig");
const mesh = @import("../render/mesh.zig");
const lods = @import("../render/lods.zig");
const SceneHandle = @import("scene_table.zig").SceneHandle;
const MaterialHandle = @import("../render/materials.zig").MaterialHandle;
const shading_kinds = @import("../render/shading.zig");
const Material3D = @import("../render/render3d_components.zig").Material3DData;
const TextureHandle = @import("assets.zig").TextureHandle;
const Chain = @import("assets.zig").Chain;
const assets_module = @import("assets.zig");
const texture_cache = @import("texture_cache.zig");
const skeleton_table = @import("../render/skeleton.zig");
const animation = @import("../animation/animation.zig");
const expressions = @import("../animation/expressions.zig");
const avatars = @import("../animation/avatars.zig");
const springs = @import("../animation/springs.zig");
const humanoid = @import("../animation/humanoid.zig");
const Value = @import("../reflect/property.zig").Value;

const log = std.log.scoped(.fluxion_engine);

/// The endings of the files a model is read from.
pub const extensions = [_][]const u8{ ".glb", ".gltf", ".vrm", ".vrma", ".fbx", ".blend" };

/// What a file of a model's import settings ends in, beside the model.
pub const import_extension = Project.import_extension;

/// Where an editor puts the glTF it made of an FBX or a Blender file: the
/// model's own path under it, with `.glb` after.
pub const imported_folder = "res://.fluxion/imported/";

/// Whether the file at `path` is a model.
pub fn isModel(path: []const u8) bool {
    const ending = std.Io.Dir.path.extension(path);
    for (extensions) |known| if (std.ascii.eqlIgnoreCase(ending, known)) return true;
    return false;
}

/// Whether a model is one an editor turns into glTF first.
pub fn isConverted(path: []const u8) bool {
    const ending = std.Io.Dir.path.extension(path);
    return std.ascii.eqlIgnoreCase(ending, ".fbx") or std.ascii.eqlIgnoreCase(ending, ".blend");
}

/// Levels made on another thread's allocator, copied into `gpa`.
fn copyLevels(gpa: Allocator, levels: []const mesh.Lod) Allocator.Error![]mesh.Lod {
    const out = try gpa.alloc(mesh.Lod, levels.len);
    var made: usize = 0;
    errdefer {
        for (out[0..made]) |*level| level.deinit(gpa);
        gpa.free(out);
    }
    for (levels, out) |level, *copy| {
        const indices = try gpa.dupe(u32, level.indices);
        errdefer gpa.free(indices);
        copy.* = .{ .indices = indices, .surfaces = try gpa.dupe(mesh.Surface, level.surfaces), .distance = level.distance };
        made += 1;
    }
    return out;
}

fn copyMorphs(gpa: Allocator, morphs: []const mesh.Morph) Allocator.Error![]mesh.Morph {
    const out = try gpa.alloc(mesh.Morph, morphs.len);
    var made: usize = 0;
    errdefer {
        for (out[0..made]) |morph| morph.deinit(gpa);
        gpa.free(out);
    }
    for (morphs, out) |morph, *copy| {
        const name = try gpa.dupe(u8, morph.name);
        errdefer gpa.free(name);
        copy.* = .{ .name = name, .deltas = try gpa.dupe(mesh.MorphDelta, morph.deltas) };
        made += 1;
    }
    return out;
}

/// Where an editor keeps the levels of detail it made of a model's meshes:
/// `res://.fluxion/imported/<model>.lods`. See `render/lods.zig`. The
/// caller's.
pub fn lodsPath(gpa: Allocator, source: []const u8) Allocator.Error![]u8 {
    const inside = if (std.mem.startsWith(u8, source, Project.scheme)) source[Project.scheme.len..] else source;
    return std.mem.concat(gpa, u8, &.{ imported_folder, inside, ".lods" });
}

/// The file of a model's levels of detail, read; empty where there is
/// none. The caller's.
pub fn lodFileOf(gpa: Allocator, files: Project.Files, source: []const u8) Allocator.Error![]u8 {
    const path = try lodsPath(gpa, source);
    defer gpa.free(path);
    return files.read(gpa, path, .limited(file_table.file_limit)) catch |err| switch (err) {
        error.OutOfMemory => error.OutOfMemory,
        else => gpa.alloc(u8, 0),
    };
}

/// The model a part's name is of - `res://robot.glb` of
/// `res://robot.glb#mesh/0` - or null for a name that is not a part's.
pub fn baseOf(path: []const u8) ?[]const u8 {
    const hash = std.mem.findScalar(u8, path, '#') orelse return null;
    const base = path[0..hash];
    return if (isModel(base)) base else null;
}

/// The glTF an editor made of the converted model at `source` - a
/// `res://` path - the caller's.
pub fn importedPath(gpa: Allocator, source: []const u8) Allocator.Error![]u8 {
    const inside = if (std.mem.startsWith(u8, source, Project.scheme)) source[Project.scheme.len..] else source;
    return std.mem.concat(gpa, u8, &.{ imported_folder, inside, ".glb" });
}

/// What the file a model's glTF is read from is: the model's own, or what
/// an editor made of it. The caller's.
pub fn readablePath(gpa: Allocator, source: []const u8) Allocator.Error![]u8 {
    return if (isConverted(source)) importedPath(gpa, source) else gpa.dupe(u8, source);
}

/// The names of the materials of the model at `source` - what an import's
/// `materials` puts a file in place of - read from its document, or from
/// the glTF an editor made of it. Empty where it does not read. The
/// caller's, freed with `gltf.freeNames`.
pub fn materialNamesOf(gpa: Allocator, files: Project.Files, source: []const u8) Allocator.Error![][]u8 {
    const path = try readablePath(gpa, source);
    defer gpa.free(path);
    const bytes = files.read(gpa, path, .limited(file_table.file_limit)) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => return gpa.alloc([]u8, 0),
    };
    defer gpa.free(bytes);
    return gltf.materialNames(gpa, bytes) catch |err| switch (err) {
        error.OutOfMemory => error.OutOfMemory,
        else => gpa.alloc([]u8, 0),
    };
}

/// How a model is brought in, as `<model>.import` says.
pub const ImportSettings = struct {
    /// What its size is multiplied by: 0.01 for one made in centimetres.
    scale: f32 = 1,
    /// Whether its meshes that bring no lightmap UVs get them worked out,
    /// for a lightmap to light them.
    lightmap_uvs: bool = false,
    /// Whether every one of its animations goes round and round, not only
    /// one whose name ends in `loop`.
    loop_animations: bool = false,
    /// Whether its pictures are kept on the graphics card as BC's compressed
    /// blocks - a quarter or an eighth of the memory - as the project says,
    /// always, or never.
    texture_compression: TextureCompression = .project,
    /// The longest side its pictures are kept at on the graphics card,
    /// halved until they fit: nought for the project's.
    texture_max_size: u32 = 0,
    /// What its materials do with light: as the project's `default_shading`
    /// says, or one by name. An avatar's MToon materials are toon ones
    /// unless one is named: by any other, the glTF material the file gives
    /// in each one's place is drawn. What the shading cannot show of a
    /// material is said as it is read.
    shading: shading_kinds.ImportShading = .project,
    /// Materials of its own drawn with a material file in their place, by
    /// name: `[{ "name": "Rust", "material": "res://materials/rust.mat3d" }]`.
    /// One that does not read is said, and its own is drawn.
    materials: []const MaterialFile = &.{},
    /// Pictures of its own drawn from a picture file in their place, by
    /// name - an unnamed one is `Image <n>`, its place among them: `[{
    /// "name": "Rust_BaseColor", "texture": "res://models/rust.png" }]`.
    /// What `extract.textures` writes. One that does not read is said, and
    /// its own is drawn.
    textures: []const TextureFile = &.{},
    /// The `.anim` its root plays in place of its own animations: what
    /// `model_extract.animations` writes, to edit. Empty for its own. One that
    /// is not there is said, and its own are played.
    animations: []const u8 = "",
    /// What a person accepted of a VRM avatar's licence before it came into
    /// the project, as an editor asks it: null for a model that is not one,
    /// or one not accepted yet - which an editor does not read.
    vrm: ?VrmLicence = null,
    /// The render layers, 1 to 32, an avatar's meshes are drawn on as its
    /// VRM says who sees each: `first_person_layer` for one seen only from
    /// its own eyes, `third_person_layer` for one seen only from elsewhere -
    /// a first person camera's `cull_mask` leaves out the second, and any
    /// other camera's the first. The first person camera keeps the second
    /// in its `shadow_layers`, so the whole body's shadow falls, head and
    /// all, though the camera does not see it. One it calls `auto`, or says nothing of, is
    /// seen whole from elsewhere and, from its own eyes, as a copy of it
    /// without what hangs from its head. Nought for either draws every mesh
    /// whole, on its own layers, for every camera.
    first_person_layer: u32 = 0,
    third_person_layer: u32 = 0,
    /// Which of its nodes is which of a person's bones, for a model that is
    /// no VRM - a VRM says so itself: none; those of a Mixamo rig, by their
    /// names; or those `humanoid_bones` lists. One that has them is an
    /// avatar, as a VRM is, and an animation of a person plays on it: see
    /// `animation/humanoid.zig`. Its rest is taken to be a T-pose, facing +Z.
    humanoid: Humanoid = .none,
    /// For `humanoid` `listed`: each bone, by VRM's name, and its node's,
    /// `[{ "bone": "leftUpperArm", "node": "Arm.L" }]`. A bone or a node not
    /// found is said, and passed over.
    humanoid_bones: []const HumanoidBone = &.{},
    /// Whether its animations are a person's: each of its person's bones -
    /// a VRM's, or those `humanoid` names - keyed in a person's space, to
    /// play on any avatar, as a `.vrma`'s always are. What moves anything
    /// else is kept as it is.
    humanoid_animations: bool = false,

    // The files put in place are named in the file, not changed in an
    // inspector; what was accepted is an editor's to write.
    pub const reflect_fields = .{
        .materials = .{attr.Hidden{}},
        .textures = .{attr.Hidden{}},
        .animations = .{attr.Hidden{}},
        .vrm = .{attr.Hidden{}},
        .humanoid = .{attr.Doc{ .text = "Which of its nodes is which of a person's bones, for a model that is no VRM: none, a Mixamo rig's by their names, or as humanoid_bones lists" }},
        .humanoid_bones = .{attr.Hidden{}},
        .humanoid_animations = .{attr.Doc{ .text = "Its animations are a person's: each of its person's bones kept so, to play on any avatar" }},
    };

    pub const Humanoid = enum { none, mixamo, listed };

    pub const HumanoidBone = struct {
        /// The bone, by VRM's name: `leftUpperArm`.
        bone: []const u8,
        /// The node that is it, by its name.
        node: []const u8,
    };

    /// The bones `humanoid_bones` lists put in place of what it listed: the
    /// settings' own copies, freed with `gpa` as the rest are.
    pub fn setHumanoidBones(self: *ImportSettings, gpa: Allocator, bones: []const HumanoidBone) Allocator.Error!void {
        const out = try gpa.alloc(HumanoidBone, bones.len);
        var made: usize = 0;
        errdefer {
            for (out[0..made]) |entry| {
                gpa.free(entry.bone);
                gpa.free(entry.node);
            }
            gpa.free(out);
        }
        for (bones, out) |given, *copy| {
            const bone = try gpa.dupe(u8, given.bone);
            errdefer gpa.free(bone);
            copy.* = .{ .bone = bone, .node = try gpa.dupe(u8, given.node) };
            made += 1;
        }
        freeHumanoidBones(gpa, self.humanoid_bones);
        self.humanoid_bones = out;
    }

    fn freeHumanoidBones(gpa: Allocator, bones: []const HumanoidBone) void {
        for (bones) |entry| {
            gpa.free(entry.bone);
            gpa.free(entry.node);
        }
        gpa.free(bones);
    }

    /// What was accepted of a VRM's licence, and what an export credits the
    /// avatar with: see `assets/vrm_meta.zig`.
    pub const VrmLicence = struct {
        /// The meta accepted, by `vrm_meta.hash`: a file whose meta says
        /// anything else is asked about again.
        meta_hash: []const u8 = "",
        /// When, in UTC: `2026-12-04T10:31:00Z`.
        at: []const u8 = "",
        /// What it keeps from being done, each as `vrm_meta.Restriction.code`
        /// writes it: `allow_redistribution:false`.
        restrictions: []const []const u8 = &.{},
        /// The avatar's name and authors, and where its licence is - or a
        /// 0.x licence's name: what it is credited with.
        name: []const u8 = "",
        authors: []const []const u8 = &.{},
        license: []const u8 = "",
        /// Whether its authors are to be named where it is used.
        credit: bool = true,

        /// Whether it keeps `field` from being done: `"allow_redistribution"`.
        pub fn restricts(self: VrmLicence, field: []const u8) bool {
            for (self.restrictions) |code| {
                if (std.mem.startsWith(u8, code, field) and code.len > field.len and code[field.len] == ':') return true;
            }
            return false;
        }

        /// A copy, each string `gpa`'s.
        pub fn dupe(self: VrmLicence, gpa: Allocator) Allocator.Error!VrmLicence {
            var out: VrmLicence = .{ .credit = self.credit };
            errdefer out.deinit(gpa);
            out.meta_hash = try gpa.dupe(u8, self.meta_hash);
            out.at = try gpa.dupe(u8, self.at);
            out.name = try gpa.dupe(u8, self.name);
            out.license = try gpa.dupe(u8, self.license);
            out.restrictions = try dupeAll(gpa, self.restrictions);
            out.authors = try dupeAll(gpa, self.authors);
            return out;
        }

        fn dupeAll(gpa: Allocator, list: []const []const u8) Allocator.Error![]const []const u8 {
            const out = try gpa.alloc([]const u8, list.len);
            var made: usize = 0;
            errdefer {
                for (out[0..made]) |held| gpa.free(held);
                gpa.free(out);
            }
            for (list, out) |held, *copy| {
                copy.* = try gpa.dupe(u8, held);
                made += 1;
            }
            return out;
        }

        /// Lets go of what `dupe` made.
        pub fn deinit(self: VrmLicence, gpa: Allocator) void {
            for ([_][]const u8{ self.meta_hash, self.at, self.name, self.license }) |held| gpa.free(held);
            for ([_][]const []const u8{ self.restrictions, self.authors }) |list| {
                for (list) |held| gpa.free(held);
                gpa.free(list);
            }
        }
    };

    /// The layers an avatar is seen on from its own eyes and from
    /// elsewhere, each a `layers` bit: null where they are not both set, or
    /// one is past 32.
    pub fn personLayers(self: ImportSettings) ?PersonLayers {
        const first = self.first_person_layer;
        const third = self.third_person_layer;
        if (first == 0 or third == 0 or first > 32 or third > 32) return null;
        return .{ .first = @as(u32, 1) << @intCast(first - 1), .third = @as(u32, 1) << @intCast(third - 1) };
    }

    pub const PersonLayers = struct { first: u32, third: u32 };

    /// Whether the VRM licence accepted is that of the meta whose
    /// `vrm_meta.hash` is `meta_hash`.
    pub fn acceptsVrm(self: ImportSettings, meta_hash: []const u8) bool {
        const held = self.vrm orelse return false;
        return held.meta_hash.len > 0 and std.mem.eql(u8, held.meta_hash, meta_hash);
    }

    /// What was accepted of a VRM's licence put in place of what was: the
    /// settings' own copy, freed with `gpa` as the rest are.
    pub fn setVrm(self: *ImportSettings, gpa: Allocator, licence: ?VrmLicence) Allocator.Error!void {
        const copy = if (licence) |given| try given.dupe(gpa) else null;
        if (self.vrm) |held| held.deinit(gpa);
        self.vrm = copy;
    }

    pub const TextureCompression = enum { project, compressed, uncompressed };

    /// What `texture_compression` says, as a texture's own say: null for the
    /// project's.
    pub fn compressOf(self: ImportSettings) ?bool {
        return switch (self.texture_compression) {
            .project => null,
            .compressed => true,
            .uncompressed => false,
        };
    }

    pub const MaterialFile = struct {
        /// The material's name in the model.
        name: []const u8,
        /// The `.mat3d` drawn in its place.
        material: []const u8,
    };

    pub const TextureFile = struct {
        /// The picture's name in the model, as `gltf.Image.name` says it.
        name: []const u8,
        /// The picture file drawn in its place.
        texture: []const u8,
    };

    /// The material file `material` put in place of the model's material
    /// `name` - or none put there, for null: the settings' own copies,
    /// freed with `gpa` as the rest are.
    pub fn setMaterialFor(self: *ImportSettings, gpa: Allocator, name: []const u8, material: ?[]const u8) Allocator.Error!void {
        return setFileFor(MaterialFile, "material", gpa, &self.materials, name, material);
    }

    /// The material file in place of the model's material `name`, if any.
    pub fn materialFor(self: ImportSettings, name: []const u8) ?[]const u8 {
        return fileFor(MaterialFile, "material", self.materials, name);
    }

    /// The picture file `texture` put in place of the model's picture
    /// `name`, or none for null: as `setMaterialFor`.
    pub fn setTextureFor(self: *ImportSettings, gpa: Allocator, name: []const u8, texture: ?[]const u8) Allocator.Error!void {
        return setFileFor(TextureFile, "texture", gpa, &self.textures, name, texture);
    }

    /// The picture file in place of the model's picture `name`, if any.
    pub fn textureFor(self: ImportSettings, name: []const u8) ?[]const u8 {
        return fileFor(TextureFile, "texture", self.textures, name);
    }

    fn fileFor(comptime Entry: type, comptime field: []const u8, list: []const Entry, name: []const u8) ?[]const u8 {
        for (list) |entry| if (std.mem.eql(u8, entry.name, name)) return @field(entry, field);
        return null;
    }

    /// One of a list of files put in place of the model's own, by name:
    /// its file changed, added, or - for null - taken out.
    fn setFileFor(comptime Entry: type, comptime field: []const u8, gpa: Allocator, list: *[]const Entry, name: []const u8, file: ?[]const u8) Allocator.Error!void {
        for (list.*, 0..) |entry, at| {
            if (!std.mem.eql(u8, entry.name, name)) continue;
            if (file) |given| {
                const copy = try gpa.dupe(u8, given);
                gpa.free(@field(entry, field));
                @field(@constCast(list.*)[at], field) = copy;
            } else {
                const kept = try gpa.alloc(Entry, list.len - 1);
                @memcpy(kept[0..at], list.*[0..at]);
                @memcpy(kept[at..], list.*[at + 1 ..]);
                gpa.free(entry.name);
                gpa.free(@field(entry, field));
                gpa.free(list.*);
                list.* = kept;
            }
            return;
        }
        const given = file orelse return;
        const grown = try gpa.alloc(Entry, list.len + 1);
        errdefer gpa.free(grown);
        const own_name = try gpa.dupe(u8, name);
        errdefer gpa.free(own_name);
        var added: Entry = undefined;
        added.name = own_name;
        @field(added, field) = try gpa.dupe(u8, given);
        @memcpy(grown[0..list.len], list.*);
        grown[list.len] = added;
        gpa.free(list.*);
        list.* = grown;
    }

    /// The library put in place of the model's own: the settings' own copy.
    pub fn setAnimations(self: *ImportSettings, gpa: Allocator, path: []const u8) Allocator.Error!void {
        const copy = try gpa.dupe(u8, path);
        if (self.animations.len > 0) gpa.free(self.animations);
        self.animations = copy;
    }

    pub fn deinit(self: ImportSettings, gpa: Allocator) void {
        if (self.vrm) |held| held.deinit(gpa);
        if (self.animations.len > 0) gpa.free(self.animations);
        for (self.materials) |entry| {
            gpa.free(entry.name);
            gpa.free(entry.material);
        }
        gpa.free(self.materials);
        for (self.textures) |entry| {
            gpa.free(entry.name);
            gpa.free(entry.texture);
        }
        gpa.free(self.textures);
        freeHumanoidBones(gpa, self.humanoid_bones);
    }
};

/// What accepting the licence of an avatar of `meta` at `at` - a time in
/// UTC - keeps: the caller's, to `deinit` with `gpa`.
pub fn vrmLicenceOf(gpa: Allocator, meta: vrm.Meta, at: []const u8) Allocator.Error!ImportSettings.VrmLicence {
    var restricted: [vrm_meta.most]vrm_meta.Restriction = undefined;
    const found = vrm_meta.restrictions(meta, &restricted);
    var codes: [vrm_meta.most][]const u8 = undefined;
    var code_buffers: [vrm_meta.most][160]u8 = undefined;
    for (found, codes[0..found.len], code_buffers[0..found.len]) |restriction, *code, *buffer| code.* = restriction.code(buffer);
    const hashed = vrm_meta.hash(meta);
    const given: ImportSettings.VrmLicence = .{
        .meta_hash = &hashed,
        .at = at,
        .restrictions = codes[0..found.len],
        .name = meta.name,
        .authors = meta.authors,
        .license = if (meta.license_url.len > 0) meta.license_url else meta.license_name,
        .credit = !meta.credit_notation.eql(.unnecessary),
    };
    return given.dupe(gpa);
}

/// A model's import settings, or what they start as when it has none or
/// they do not read: the caller's, to `deinit` with `gpa`.
pub fn settingsOf(gpa: Allocator, files: Project.Files, file: []const u8) Allocator.Error!ImportSettings {
    const path = try std.mem.concat(gpa, u8, &.{ file, import_extension });
    defer gpa.free(path);
    const bytes = files.read(gpa, path, .limited(64 * 1024)) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => return .{},
    };
    defer gpa.free(bytes);
    const parsed = json.parseAs(ImportSettings, gpa, bytes, .{ .syntax = .json5 }) catch |err| {
        if (err == error.OutOfMemory) return error.OutOfMemory;
        log.warn("{s} does not read, and the model is brought in as it is: {t}", .{ path, err });
        return .{};
    };
    defer parsed.deinit();
    var out = parsed.value;
    // Its own copy of the names: what was read goes with `parsed`.
    out.materials = &.{};
    out.textures = &.{};
    out.animations = "";
    out.vrm = null;
    out.humanoid_bones = &.{};
    errdefer out.deinit(gpa);
    try out.setHumanoidBones(gpa, parsed.value.humanoid_bones);
    if (parsed.value.vrm) |held| out.vrm = try held.dupe(gpa);
    if (parsed.value.animations.len > 0) {
        if (files.read(gpa, parsed.value.animations, .limited(file_table.file_limit))) |found| {
            gpa.free(found);
            out.animations = try gpa.dupe(u8, parsed.value.animations);
        } else |err| switch (err) {
            error.OutOfMemory => return error.OutOfMemory,
            else => log.warn("{s}: its animations {s} are not there, and its own are played", .{ file, parsed.value.animations }),
        }
    }
    for (parsed.value.materials) |entry| try out.setMaterialFor(gpa, entry.name, entry.material);
    for (parsed.value.textures) |entry| try out.setTextureFor(gpa, entry.name, entry.texture);
    return out;
}

/// Reads the files a `.gltf` names, beside it.
pub const Beside = struct {
    files: Project.Files,
    /// The folder of the file the model was read from, as `files` reads it.
    folder: []const u8,

    pub fn fetch(self: *Beside) gltf.Fetch {
        return .{ .context = self, .read = read };
    }

    fn read(context: *anyopaque, gpa: Allocator, uri: []const u8) anyerror![]u8 {
        const self: *Beside = @ptrCast(@alignCast(context));
        const path = try std.mem.concat(gpa, u8, &.{ self.folder, "/", uri });
        defer gpa.free(path);
        return self.files.read(gpa, path, .limited(file_table.file_limit));
    }
};

/// The folder part of a path, slashes either way.
pub fn folderOf(path: []const u8) []const u8 {
    const at = std.mem.findLastAny(u8, path, "/\\") orelse return ".";
    return path[0..at];
}

/// A model read on any thread: what is left is for the game's own.
pub const Prepared = struct {
    model: gltf.Model,
    settings: ImportSettings,
    /// By picture, what a loading thread found kept of its chain, never
    /// decoding it, and what its chain is kept under: see
    /// `texture_cache.zig`. Empty until `holdChains`.
    chains: []?Chain = &.{},
    chain_keys: []?u64 = &.{},
    /// A synchronous parse borrows a GLB's binary data until adoption is
    /// done. A background parse borrows Load.bytes instead and leaves this
    /// empty: there is exactly one owner in either path.
    bytes: []u8 = &.{},
    /// Where `takeStep` is in making the model the app's, when it is made a
    /// piece at a time: the stage, the next item of it, and what the pictures
    /// and materials made so far are - kept in the app's allocator.
    take_stage: u8 = 0,
    take_at: usize = 0,
    take_gpa: ?Allocator = null,
    take_pictures: []TextureHandle = &.{},
    take_materials: []MaterialHandle = &.{},
    /// What its MToon materials made so far lost, said once for them all.
    take_mtoon: MToonLost = .{},
    /// Whether it is an avatar with expressions, kept as the app's: its
    /// scene's root has an `Expressions3D`.
    expressions: bool = false,
    /// Whether it is an avatar, its person kept as the app's: its scene's
    /// root has an `Avatar3D` and a `LookAt3D`.
    avatar: bool = false,
    /// Whether that avatar has spring bones: its scene's root has a
    /// `SpringBones3D` too.
    springs: bool = false,
    /// For an avatar whose import sets the layers it is seen on from its own
    /// eyes and from elsewhere: who sees each node's mesh - empty for any
    /// other model - and, for each mesh, whether a copy of it without what
    /// hangs from its head was made for its own eyes.
    seen: []Seen = &.{},
    headless: []bool = &.{},

    /// Room for `chains` and `chain_keys`, each empty.
    pub fn holdChains(self: *Prepared) Allocator.Error!void {
        if (self.chains.len > 0) return;
        const gpa = self.model.gpa;
        const count = self.model.images.len;
        const chains = try gpa.alloc(?Chain, count);
        errdefer gpa.free(chains);
        const keys = try gpa.alloc(?u64, count);
        @memset(chains, null);
        @memset(keys, null);
        self.chains = chains;
        self.chain_keys = keys;
    }

    /// Look for picture `at`'s chain where it is kept, by its bytes as the
    /// model holds them and what its import makes of them, never decoding
    /// it: true where it is found, into `chains`. Its key is kept either
    /// way, for the chain made of it to be kept under. One a file of the
    /// import's is drawn in place of, or one with nothing in it, is not
    /// looked for. `holdChains` first.
    pub fn findKeptChain(self: *Prepared, at: usize, cache: ?texture_cache.Cache, recipes: assets_module.RecipeBase) bool {
        const held = cache orelse return false;
        const picture = &self.model.images[at];
        if (self.settings.textureFor(picture.name) != null or picture.bytes.len == 0) return false;
        const key = texture_cache.Cache.keyOf(picture.bytes, recipes.recipeFor(pictureWant(&self.model, self.settings, at)));
        self.chain_keys[at] = key;
        self.chains[at] = held.load(self.model.gpa, key) orelse return false;
        return true;
    }

    /// Who sees each of an avatar's meshes, as its import says, and room
    /// to say which got a copy for its own eyes: see `seen`. Once its import
    /// settings are read.
    pub fn holdSeen(self: *Prepared) !void {
        if (self.seen.len > 0) return;
        const gpa = self.model.gpa;
        const seen = try seenOf(gpa, &self.model, self.settings);
        errdefer gpa.free(seen);
        const headless = try gpa.alloc(bool, if (seen.len > 0) self.model.meshes.len else 0);
        @memset(headless, false);
        self.seen = seen;
        self.headless = headless;
    }

    pub fn deinit(self: *Prepared) void {
        if (self.take_gpa) |held| {
            held.free(self.take_pictures);
            held.free(self.take_materials);
        }
        const gpa = self.model.gpa;
        for (self.chains) |*held| if (held.*) |*chain| chain.deinit(gpa);
        gpa.free(self.chains);
        gpa.free(self.chain_keys);
        gpa.free(self.seen);
        gpa.free(self.headless);
        self.settings.deinit(gpa);
        self.model.deinit();
        gpa.free(self.bytes);
    }
};

/// Read and make all of the model at `file` - the system's path, or a
/// pack's - on this thread: the model `source` names, whose kept levels of
/// detail it takes, and whose missing ones it makes - all of them, with
/// none for `source`.
pub fn prepare(gpa: Allocator, files: Project.Files, file: []const u8, source: ?[]const u8) !Prepared {
    return prepareWithImages(gpa, files, file, source, true);
}

fn prepareWithImages(gpa: Allocator, files: Project.Files, file: []const u8, source: ?[]const u8, decode_images: bool) !Prepared {
    if (!has_3d) return error.No3DWorld;
    const bytes = try files.read(gpa, file, .limited(file_table.file_limit));
    errdefer gpa.free(bytes);
    var beside: Beside = .{ .files = files, .folder = folderOf(file) };
    const settings = try settingsOf(gpa, files, source orelse file);
    errdefer settings.deinit(gpa);
    var model = try parse(gpa, bytes, beside.fetch());
    errdefer model.deinit();
    model.unwrap_lightmap = settings.lightmap_uvs;
    if (source) |named| model.lod_file = try lodFileOf(gpa, files, named);
    for (0..model.meshes.len) |at| try gltf.buildMesh(&model, at);
    if (decode_images) for (0..model.images.len) |at| try gltf.decodeImage(&model, at);
    var prepared: Prepared = .{ .model = model, .settings = settings, .bytes = bytes };
    try prepared.holdSeen();
    return prepared;
}

/// Who sees an avatar's node's mesh, as its import draws it.
const Seen = enum(u8) {
    /// Every camera, on the mesh's own layers.
    all,
    /// Its own eyes only.
    first,
    /// Every other camera only.
    third,
    /// Every other camera whole, and its own eyes without what hangs from
    /// its head.
    split,
};

/// Who sees each node's mesh of the avatar `model` is, where `settings`
/// set the layers it is seen on from its own eyes and from elsewhere, as
/// its VRM says - a mesh no bones bend seen only from elsewhere where it
/// hangs from the head, for one it calls `auto` - or empty for any other
/// model. The caller's.
fn seenOf(gpa: Allocator, model: *const gltf.Model, settings: ImportSettings) ![]Seen {
    if (settings.personLayers() == null) return &.{};
    var avatar = (try vrm.read(gpa, model)) orelse return &.{};
    defer avatar.deinit();
    const parents = try parentsOf(gpa, model);
    defer gpa.free(parents);
    const head = avatar.humanoid.node(.head);
    const out = try gpa.alloc(Seen, model.nodes.len);
    for (model.nodes, out, 0..) |node, *seen, index| {
        const at: u32 = @intCast(index);
        seen.* = switch (avatar.firstPersonOf(at)) {
            .both => .all,
            .first_person_only => .first,
            .third_person_only => .third,
            .auto => auto: {
                const top = head orelse break :auto .all;
                if (node.mesh == null) break :auto .all;
                if (node.skin) |skin| if (model.skins[skin].joints.len > 0) break :auto .split;
                break :auto if (at == top or vrm.isUnder(parents, at, top)) .third else .all;
            },
        };
    }
    return out;
}

/// Whether a node that draws mesh `at` is seen whole from elsewhere and
/// headless from the avatar's own eyes.
fn drawnSplit(prepared: *const Prepared, at: usize) bool {
    if (prepared.seen.len == 0) return false;
    for (prepared.model.nodes, prepared.seen) |node, seen| {
        if (seen == .split and node.mesh != null and node.mesh.? == at) return true;
    }
    return false;
}

/// A copy of `whole`, mesh `at` of `model`, without its triangles that hang
/// from the avatar's head or anything under it - one whose any corner a bone
/// there moves at all - for its own eyes: null where nothing is left of it,
/// or no head is known. Its surfaces left with nothing are let go of; it has
/// no coarser levels. The caller's.
fn withoutHead(gpa: Allocator, model: *const gltf.Model, whole: *const mesh.Mesh, at: usize) !?mesh.Mesh {
    const skin = skinOf(model, at) orelse return null;
    if (whole.skin.len != whole.vertices.len) return null;
    var avatar = (try vrm.read(gpa, model)) orelse return null;
    defer avatar.deinit();
    const head = avatar.humanoid.node(.head) orelse return null;
    const parents = try parentsOf(gpa, model);
    defer gpa.free(parents);
    const of_head = try gpa.alloc(bool, skin.joints.len);
    defer gpa.free(of_head);
    for (skin.joints, of_head) |joint, *held| {
        held.* = joint == head or vrm.isUnder(parents, joint, head);
    }
    var indices: std.ArrayList(u32) = .empty;
    defer indices.deinit(gpa);
    var surfaces: std.ArrayList(mesh.Surface) = .empty;
    defer surfaces.deinit(gpa);
    for (whole.surfaces) |surface| {
        const first: u32 = @intCast(indices.items.len);
        var corner = surface.first_index;
        while (corner + 3 <= surface.first_index + surface.index_count) : (corner += 3) {
            const triangle = whole.indices[corner..][0..3];
            if (hangsFrom(whole.skin, of_head, triangle)) continue;
            try indices.appendSlice(gpa, triangle);
        }
        const count: u32 = @as(u32, @intCast(indices.items.len)) - first;
        if (count > 0) try surfaces.append(gpa, .{ .first_index = first, .index_count = count, .material = surface.material, .bone_set = surface.bone_set });
    }
    if (surfaces.items.len == 0) return null;
    const vertices = try gpa.dupe(mesh.Vertex, whole.vertices);
    errdefer gpa.free(vertices);
    const own_skin = try gpa.dupe(mesh.SkinVertex, whole.skin);
    errdefer gpa.free(own_skin);
    const bone_bounds = try gpa.dupe(math.Aabb, whole.bone_bounds);
    errdefer gpa.free(bone_bounds);
    const sets = try mesh.copyBoneSets(gpa, whole.bone_sets);
    errdefer {
        for (sets) |set| set.deinit(gpa);
        gpa.free(sets);
    }
    const morphs = try copyMorphs(gpa, whole.morphs);
    errdefer {
        for (morphs) |morph| morph.deinit(gpa);
        gpa.free(morphs);
    }
    const own_indices = try indices.toOwnedSlice(gpa);
    errdefer gpa.free(own_indices);
    const own_surfaces = try surfaces.toOwnedSlice(gpa);
    errdefer gpa.free(own_surfaces);
    var made = try mesh.Mesh.adopt(vertices, own_indices, own_surfaces);
    made.skin = own_skin;
    made.bone_bounds = bone_bounds;
    made.bone_sets = sets;
    made.morphs = morphs;
    made.uv2_texels = whole.uv2_texels;
    // As far as the whole's reaches: it is never bigger.
    made.bounds = whole.bounds;
    return made;
}

/// Whether a bone `of_head` says is the head's, or under it, moves any of
/// `triangle`'s corners at all.
fn hangsFrom(skin: []const mesh.SkinVertex, of_head: []const bool, triangle: *const [3]u32) bool {
    for (triangle) |corner| {
        const held = skin[corner];
        for (held.joints, held.weights) |joint, weight| if (weight > 0 and joint < of_head.len and of_head[joint]) return true;
    }
    return false;
}

/// `model`'s levels of detail, every mesh's - each built - written to the
/// file of them for `source`: whole, or not at all, as an editor and a game
/// may both read it.
fn keepLodFile(gpa: Allocator, files: Project.Files, source: []const u8, model: *const gltf.Model) !void {
    const entries = try gpa.alloc(lods.Entry, model.meshes.len);
    defer gpa.free(entries);
    for (model.meshes, entries) |*held, *entry| {
        if (!held.built) return;
        entry.* = .{ .hash = lods.hashOf(held.vertices, held.indices), .levels = held.lods };
    }
    const bytes = try lods.write(gpa, entries);
    defer gpa.free(bytes);
    const path = try lodsPath(gpa, source);
    defer gpa.free(path);
    const file = try Project.underRoot(gpa, files.root, path);
    defer gpa.free(file);
    var suffix: u64 = undefined;
    files.io.random(std.mem.asBytes(&suffix));
    const temp = try gpa.print("{s}.{x}.tmp", .{ file, suffix });
    defer gpa.free(temp);
    const dir = std.Io.Dir.cwd();
    if (std.Io.Dir.path.dirname(file)) |folder| try dir.createDirPath(files.io, folder);
    defer dir.deleteFile(files.io, temp) catch {};
    try dir.writeFile(files.io, .{ .sub_path = temp, .data = bytes });
    try dir.rename(temp, dir, file, files.io);
}

/// Make the levels of detail of the model at `source` afresh and keep them
/// in its file of them - `lodsPath` - for a game to read rather than make:
/// what an editor does as it brings a model in, on a thread of its own if
/// it likes - it asks nothing of an app. How many of its meshes have
/// levels. A model with none has a file too, that says so: a game reads it
/// rather than try to make them.
pub fn makeLodFile(gpa: Allocator, files: Project.Files, source: []const u8) !usize {
    if (!has_3d) return error.No3DWorld;
    const io = files.io;
    const readable = try readablePath(gpa, source);
    defer gpa.free(readable);
    var prepared = try prepare(gpa, files, readable, null);
    defer prepared.deinit();
    const entries = try gpa.alloc(lods.Entry, prepared.model.meshes.len);
    defer gpa.free(entries);
    var with: usize = 0;
    for (prepared.model.meshes, entries, 0..) |*held, *entry, at| {
        if (!held.built) try gltf.buildMesh(&prepared.model, at);
        entry.* = .{ .hash = lods.hashOf(held.vertices, held.indices), .levels = held.lods };
        if (held.lods.len > 0) with += 1;
    }
    const path = try lodsPath(gpa, source);
    defer gpa.free(path);
    const os_path = try Project.underRoot(gpa, files.root, path);
    defer gpa.free(os_path);
    const bytes = try lods.write(gpa, entries);
    defer gpa.free(bytes);
    if (std.Io.Dir.path.dirname(os_path)) |folder| try std.Io.Dir.cwd().createDirPath(io, folder);
    try std.Io.Dir.cwd().writeFile(io, .{ .sub_path = os_path, .data = bytes });
    return with;
}

/// Read the model at `path` now, on this thread, and keep what it made: its
/// scene's handle. One read before is found.
pub fn load(app: *App, path: []const u8) !SceneHandle {
    if (!has_3d) return error.No3DWorld;
    if (app.scenes.find(path)) |known| return known;
    const source = try app.project.canonical(app.gpa, path);
    defer app.gpa.free(source);
    if (app.scenes.find(source)) |known| return known;
    var prepared = try prepareAt(app, source);
    defer prepared.deinit();
    return take(app, source, &prepared);
}

/// Read a model's file again, and make its meshes, materials, pictures and
/// scene anew under the same names: what draws them draws the new ones.
pub fn reload(app: *App, source: []const u8) !void {
    var prepared = try prepareAt(app, source);
    defer prepared.deinit();
    _ = try take(app, source, &prepared);
}

fn prepareAt(app: *App, source: []const u8) !Prepared {
    const readable = try readablePath(app.gpa, source);
    defer app.gpa.free(readable);
    const file = if (app.project.pack != null and Project.isProjectPath(readable))
        try app.gpa.dupe(u8, readable)
    else
        try app.project.osPath(app.gpa, readable);
    defer app.gpa.free(file);
    // A synchronous load can give each picture straight to the device. Do
    // not expand every compressed picture into RAM before giving it any.
    return prepareWithImages(app.gpa, app.project.files(), file, source, false) catch |err| switch (err) {
        error.FileNotFound => if (isConverted(source)) error.NotImported else err,
        else => err,
    };
}

/// How long `takeStep` may go on in one call: a loading screen's few
/// milliseconds of a frame.
pub const Budget = struct {
    io: std.Io,
    began: std.Io.Timestamp,
    ns: i96,

    /// A budget of `milliseconds`, starting now.
    pub fn start(io: std.Io, milliseconds: f32) Budget {
        const ns: i96 = @intFromFloat(@max(milliseconds, 0.0) * 1_000_000.0);
        return .{ .io = io, .began = std.Io.Timestamp.now(io, .awake), .ns = ns };
    }

    pub fn spent(self: Budget) bool {
        return self.began.durationTo(std.Io.Timestamp.now(self.io, .awake)).nanoseconds >= self.ns;
    }
};

/// Make what a prepared model holds the app's, all at once: see `takeStep`.
pub fn take(app: *App, source: []const u8, prepared: *Prepared) !SceneHandle {
    return (try takeStep(app, source, prepared, null)).?;
}

/// Make what a prepared model holds the app's - its pictures textures, its
/// materials and meshes kept under their names - and keep the scene of its
/// nodes under `source`: what `instantiate` takes.
/// A piece of it at a time: the pictures, the materials and the meshes each
/// one after another, stopping between two when `budget` is spent - after at
/// least one, so it always goes on. Null while there is more to take, the
/// scene's handle once all is. Call it again, as long as it answers null.
pub fn takeStep(app: *App, source: []const u8, prepared: *Prepared, budget: ?Budget) !?SceneHandle {
    if (!has_3d) return error.No3DWorld;
    const gpa = app.gpa;
    const model = &prepared.model;
    var done_any = false;
    if (prepared.take_stage == 0) {
        for (model.notes.items) |note| log.warn("{s}: {s}", .{ source, note });
    // Levels made, where the model's file of them had none - or held them
    // as another version made them: kept in it again, read on this thread
    // or a loading one, so that the next read, the editor's or a game's,
    // takes them rather than makes them.
    if (model.lods_made.load(.monotonic) and app.project.pack == null) keepLodFile(gpa, app.project.files(), source, model) catch |err| {
        log.warn("{s}: its levels of detail were made but not kept: {t}", .{ source, err });
    };
        prepared.take_gpa = gpa;
        prepared.take_pictures = try gpa.alloc(TextureHandle, model.images.len);
        @memset(prepared.take_pictures, .none);
        prepared.take_materials = try gpa.alloc(MaterialHandle, model.materials.len);
        @memset(prepared.take_materials, .none);
        prepared.take_stage = 1;
        prepared.take_at = 0;
    }

    // The pictures, filtered as the first texture that uses each says.
    const nearest = try gpa.alloc(bool, model.images.len);
    defer gpa.free(nearest);
    @memset(nearest, false);
    // And kept as normal maps where a material's normals come from them.
    const normal = try gpa.alloc(bool, model.images.len);
    defer gpa.free(normal);
    @memset(normal, false);
    for (model.materials) |material| {
        for (material.pictures()) |held| if (held) |ref| {
            nearest[ref.image] = ref.nearest;
        };
        if (material.normal) |ref| normal[ref.image] = true;
    }
    const pictures = prepared.take_pictures;
    if (prepared.take_stage == 1) {
    while (prepared.take_at < model.images.len) : (prepared.take_at += 1) {
        if (done_any) if (budget) |held| if (held.spent()) return null;
        done_any = true;
        const at = prepared.take_at;
        const picture = &model.images[at];
        const out = &pictures[at];
        out.* = .none;
        // Drawn from a picture file in its place where the import says so:
        // its own is not made at all.
        if (prepared.settings.textureFor(picture.name)) |file| {
            if (textureFile(app, file, prepared.settings, normal[at], nearest[at])) |held| {
                out.* = held;
                if (picture.decoded) model.gpa.free(picture.pixels);
                picture.pixels = &.{};
                picture.decoded = false;
                continue;
            } else |err| log.warn("{s}: the picture {s} for {s} was not read, and its own is drawn: {t}", .{ source, file, picture.name, err });
        }
        var name: [512]u8 = undefined;
        const named = try std.mem.print(&name, "{s}#image/{d}", .{ source, at });
        const want = pictureWant(model, prepared.settings, at);
        // Where no loading thread looked for its chain, looked for here.
        if (prepared.chains.len == 0) try prepared.holdChains();
        if (prepared.chains[at] == null and prepared.chain_keys[at] == null and app.assets.findTexture(named) == null)
            _ = prepared.findKeptChain(at, app.assets.texture_cache, app.assets.recipeBase());
        // Its chain as it was found kept: never decoded.
        if (at < prepared.chains.len and app.assets.findTexture(named) == null) if (prepared.chains[at]) |*chain| {
            defer {
                chain.deinit(model.gpa);
                prepared.chains[at] = null;
            }
            out.* = try app.assets.adoptChain(named, chain, .{
                .filter = if (nearest[at]) .nearest else .linear,
                .wrap = .repeat,
                .mips = true,
                .role = want.role,
                .compress = want.compress,
                .max_size = want.max_size,
            });
            continue;
        };
        try gltf.decodeImage(model, at);
        if (!picture.decoded) {
            if (picture.bytes.len > 0) log.warn("{s}: the picture {s} is of no kind the engine reads, and is left out", .{ source, picture.name });
            continue;
        }
        if (app.assets.findTexture(named)) |held| {
            // As the model's import settings say now.
            if (app.assets.get(held)) |texture| {
                texture.role = if (normal[at]) .normal else .color;
                texture.compress = prepared.settings.compressOf();
                texture.max_size = if (prepared.settings.texture_max_size == 0) null else prepared.settings.texture_max_size;
            }
            try app.assets.setTexturePixels(held, picture.width, picture.height, picture.pixels);
            out.* = held;
        } else {
            out.* = try app.assets.adoptTexture(named, picture.width, picture.height, picture.pixels, .{
                .filter = if (nearest[at]) .nearest else .linear,
                .wrap = .repeat,
                .mips = true,
                .role = want.role,
                .compress = want.compress,
                .max_size = want.max_size,
                // Kept under its file's bytes where a loading thread
                // worked that out: found without decoding the next time.
                .cache_key = if (at < prepared.chain_keys.len) prepared.chain_keys[at] else null,
            });
        }
        // The RHI has copied the pixels before it returns. Background
        // preparation owns them with its allocator, not necessarily gpa.
        model.gpa.free(picture.pixels);
        picture.pixels = &.{};
        picture.decoded = false;
    }
    prepared.take_stage = 2;
    prepared.take_at = 0;
    }

    const materials = prepared.take_materials;
    if (prepared.take_stage == 2) {
    while (prepared.take_at < model.materials.len) : (prepared.take_at += 1) {
        if (done_any) if (budget) |held| if (held.spent()) return null;
        done_any = true;
        const at = prepared.take_at;
        const material = model.materials[at];
        const out = &materials[at];
        var look = lookOf(model, at, prepared.settings.shading, app.defaultShading(), source, &prepared.take_mtoon);
        material.layPictures(&look, pictures);
        var name: [512]u8 = undefined;
        out.* = try app.materials.add(gpa, try std.mem.print(&name, "{s}#material/{d}", .{ source, at }), look);
        // Drawn with a material file in its place where the import says so.
        if (prepared.settings.materialFor(material.name)) |file| {
            out.* = materialFile(app, file) catch |err| own: {
                log.warn("{s}: the material {s} for {s} was not read, and its own is drawn: {t}", .{ source, file, material.name, err });
                break :own out.*;
            };
        }
    }
    prepared.take_mtoon.say(source);
    prepared.take_stage = 3;
    prepared.take_at = 0;
    }

    // Made on a loading thread, the meshes' memory is that thread's
    // allocator's: copied into the app's, which lets them go.
    const same = model.gpa.ptr == gpa.ptr and model.gpa.vtable == gpa.vtable;
    if (prepared.take_stage == 3) {
    while (prepared.take_at < model.meshes.len) : (prepared.take_at += 1) {
        if (done_any) if (budget) |stop| if (stop.spent()) return null;
        done_any = true;
        const at = prepared.take_at;
        const held = &model.meshes[at];
        if (!held.built) try gltf.buildMesh(model, at);
        const vertices, const indices, const surfaces, const skin, const levels, const morphs, const sets = if (same) held.take() else .{
            try gpa.dupe(mesh.Vertex, held.vertices),
            try gpa.dupe(u32, held.indices),
            try gpa.dupe(mesh.Surface, held.surfaces),
            try gpa.dupe(mesh.SkinVertex, held.skin),
            try copyLevels(gpa, held.lods),
            try copyMorphs(gpa, held.morphs),
            try mesh.copyBoneSets(gpa, held.bone_sets),
        };
        for (surfaces, held.materials, 0..) |*surface, material, which| {
            surface.material = if (material) |m| materials[m] else .none;
            for (levels) |level| level.surfaces[which].material = surface.material;
        }
        var made = mesh.Mesh.adopt(vertices, indices, surfaces) catch |err| {
            gpa.free(vertices);
            gpa.free(indices);
            gpa.free(surfaces);
            gpa.free(skin);
            for (levels) |*level| level.deinit(gpa);
            gpa.free(levels);
            for (morphs) |morph| morph.deinit(gpa);
            gpa.free(morphs);
            for (sets) |set| set.deinit(gpa);
            gpa.free(sets);
            return err;
        };
        made.lods = levels;
        made.morphs = morphs;
        made.uv2_texels = held.uv2_texels;
        // Bent by the skin of the first node that draws it with one, its
        // bones' boxes in that skin's bones' spaces; drawn as it was made
        // where no node does.
        if (skinOf(model, at)) |bending| {
            made.skin = skin;
            made.bone_sets = sets;
            made.bone_bounds = mesh.boneBounds(gpa, vertices, skin, bending.inverse_binds) catch |err| {
                made.deinit(gpa);
                return err;
            };
        } else {
            gpa.free(skin);
            for (sets) |set| set.deinit(gpa);
            gpa.free(sets);
            for (made.surfaces) |*surface| surface.bone_set = mesh.no_bone_set;
        }
        // Its box, and its bones', as far as its morphs reach.
        made.growForMorphs();
        // An avatar's own eyes see it without what hangs from its head,
        // where a node that draws it says so.
        var headless: ?mesh.Mesh = null;
        if (drawnSplit(prepared, at)) headless = withoutHead(gpa, model, &made, at) catch |err| {
            made.deinit(gpa);
            return err;
        };
        errdefer if (headless) |*copy| copy.deinit(gpa);
        var name: [512]u8 = undefined;
        _ = try app.meshes.add(gpa, &app.device, try std.mem.print(&name, "{s}#mesh/{d}", .{ source, at }), made);
        if (headless) |copy| {
            _ = try app.meshes.add(gpa, &app.device, try std.mem.print(&name, "{s}#mesh/{d}/first_person", .{ source, at }), copy);
            headless = null;
            prepared.headless[at] = true;
        }
    }
    prepared.take_stage = 4;
    prepared.take_at = 0;
    }

    // Each skin a skeleton of its bones, in its order.
    const parents = try parentsOf(gpa, model);
    defer gpa.free(parents);
    for (model.skins, 0..) |skin, at| {
        if (skin.joints.len == 0) continue;
        var made = try skeletonOf(gpa, model, parents, skin);
        errdefer made.deinit(gpa);
        var name: [512]u8 = undefined;
        _ = try app.skeletons.add(gpa, try std.mem.print(&name, "{s}#skeleton/{d}", .{ source, at }), made);
    }

    // An avatar's expressions: what each moves, by the entities of its
    // scene, for the `Expressions3D` on its root.
    if (try expressionSetOf(gpa, prepared, parents, source)) |made| {
        var set = made;
        app.expression_sets.put(gpa, source, set) catch |err| {
            set.deinit();
            return err;
        };
        prepared.expressions = true;
    } else app.expression_sets.remove(gpa, source);

    // An avatar's person - its bones by a person's names, and how it looks
    // - for the `Avatar3D` on its root.
    var avatar = try vrm.read(gpa, model);
    defer if (avatar) |*held| held.deinit();
    const person = personOf(model, prepared.settings, if (avatar) |*held| held else null, source);
    if (person) |found| {
        var rig = try rigOf(gpa, model, parents, found, if (avatar) |*held| held else null, source);
        prepared.springs = rig.springs.len > 0;
        app.avatar_rigs.put(gpa, source, rig) catch |err| {
            rig.deinit();
            return err;
        };
        prepared.avatar = true;
    } else app.avatar_rigs.remove(gpa, source);

    // Its animations, one library: what its root's player plays - a
    // person's, for a `.vrma` or where its import says so.
    if (model.animations.len > 0) {
        var made: animation.Library = .{ .source = &.{}, .on_disc = false };
        defer made.deinitContent(gpa);
        var mapping = try vrma.read(gpa, model);
        defer if (mapping) |*held| held.deinit();
        if (mapping) |held| for (held.notes.items) |note| log.warn("{s}: {s}", .{ source, note });
        const as_person: ?AsPerson = if (mapping) |*held|
            .{ .person = .{ .nodes = held.humanoid.nodes }, .vrma = held }
        else if (prepared.settings.humanoid_animations) if (person) |found| .{ .person = found } else none: {
            log.warn("{s}: its import says its animations are a person's, and it is no person: they are read as they are", .{source});
            break :none null;
        } else null;
        try animationsOf(gpa, model, parents, prepared.settings, as_person, &made);
        var name: [512]u8 = undefined;
        _ = try app.animation_libraries.adopt(gpa, try std.mem.print(&name, "{s}#animations", .{source}), &made.animations);
    }

    const text = try sceneText(gpa, source, prepared);
    defer gpa.free(text);
    const handle = try app.scenes.add(gpa, source, text);
    return handle;
}

/// What an avatar's expressions move, by the entities of its scene: see
/// `animation/expressions.zig`. Null for a model that is no avatar, or has
/// no expressions. A morph a bind names that the node does not draw is
/// said, and passed over. One of a mesh its own eyes see a copy of is the
/// copy's too.
fn expressionSetOf(gpa: Allocator, prepared: *const Prepared, parents: []const ?u32, source: []const u8) !?expressions.Set {
    const model = &prepared.model;
    var avatar = (try vrm.read(gpa, model)) orelse return null;
    defer avatar.deinit();
    if (avatar.expressions.len == 0) return null;
    var set: expressions.Set = .init(gpa);
    errdefer set.deinit();
    const a = set.arena.allocator();
    var out: std.ArrayList(expressions.Expression) = .empty;
    var path: std.ArrayList(u8) = .empty;
    defer path.deinit(gpa);
    // Its presets come first.
    for (avatar.expressions) |given| {
        if (given.preset != null) {
            set.presets += 1;
        } else if (out.items.len - set.presets >= expressions.max_custom) {
            log.warn("{s}: the expression {s} is past the {d} of its own an avatar may have: it is not made", .{ source, given.name, expressions.max_custom });
            continue;
        }
        var morphs: std.ArrayList(expressions.MorphTarget) = .empty;
        for (given.morphs) |bind| {
            const node = model.nodes[bind.node];
            const count = if (node.mesh) |drawn| @min(model.meshes[drawn].morph_names.len, mesh.max_morphs) else 0;
            if (bind.index >= count) {
                log.warn("{s}: the expression {s} moves the morph {d} of the node {s}, which has {d}", .{ source, given.name, bind.index, node.name, count });
                continue;
            }
            try entityPath(gpa, model, parents, bind.node, &path);
            try morphs.append(a, .{ .path = try a.dupe(u8, path.items), .index = @intCast(bind.index), .weight = bind.weight });
            if (prepared.seen.len > 0 and prepared.seen[bind.node] == .split and prepared.headless[node.mesh.?]) {
                try path.print(gpa, "/{s}{s}", .{ node.name, first_person_suffix });
                try morphs.append(a, .{ .path = try a.dupe(u8, path.items), .index = @intCast(bind.index), .weight = bind.weight });
            }
        }
        try out.append(a, .{
            .name = try a.dupe(u8, given.name),
            .preset = given.preset,
            .binary = given.binary,
            .override_blink = given.override_blink,
            .override_look_at = given.override_look_at,
            .override_mouth = given.override_mouth,
            .morphs = morphs.items,
            .colors = try a.dupe(vrm.ColorBind, given.colors),
            .textures = try a.dupe(vrm.TextureBind, given.textures),
        });
    }
    set.expressions = out.items;
    const names = try a.alloc([]const u8, out.items.len);
    for (names, out.items) |*name, held| name.* = held.name;
    set.names = names;
    return set;
}

/// Which of a model's nodes is which of a person's bones, and the turn from
/// facing +Z to the way it faces: what its rig is made by, and its
/// animations are read as a person's by.
const Person = struct {
    nodes: std.EnumArray(vrm.HumanBone, ?u32) = .initFill(null),
    facing: math.Quat = .identity,
};

/// The person `model` is: its VRM's - `avatar` - or, for a model that is
/// none, the bones its import names. Null for one that is no person, or
/// whose import names no hips: what is not found is said.
fn personOf(model: *const gltf.Model, settings: ImportSettings, avatar: ?*const vrm.Avatar, source: []const u8) ?Person {
    if (avatar) |held| return .{
        .nodes = held.humanoid.nodes,
        .facing = if (held.front()[2] < 0) .fromAxisAngle(.unit_y, std.math.pi) else .identity,
    };
    var person: Person = .{};
    switch (settings.humanoid) {
        .none => return null,
        .mixamo => for (model.nodes, 0..) |node, at| {
            const bone = mixamoBone(node.name) orelse continue;
            if (person.nodes.get(bone) == null) person.nodes.set(bone, @intCast(at));
        },
        .listed => for (settings.humanoid_bones) |entry| {
            const bone = vrm.humanBoneNamed(entry.bone) orelse {
                log.warn("{s}: its import names the bone {s}, which is none of a person's: it is passed over", .{ source, entry.bone });
                continue;
            };
            const node = nodeNamed(model, entry.node) orelse {
                log.warn("{s}: its import names the node {s} as its {s}, and it has none of that name", .{ source, entry.node, entry.bone });
                continue;
            };
            person.nodes.set(bone, node);
        },
    }
    if (person.nodes.get(.hips) == null) {
        log.warn("{s}: its import names its person's bones, and none of them its hips: it is no avatar", .{source});
        return null;
    }
    return person;
}

/// The first of `model`'s nodes called `name`.
fn nodeNamed(model: *const gltf.Model, name: []const u8) ?u32 {
    for (model.nodes, 0..) |node, at| if (std.mem.eql(u8, node.name, name)) return @intCast(at);
    return null;
}

/// The person's bone a Mixamo rig's node called `name` is - `mixamorig:LeftArm`,
/// as Blender may write it too, `mixamorig_LeftArm` - if it is one.
fn mixamoBone(name: []const u8) ?vrm.HumanBone {
    const own = if (std.mem.findScalarLast(u8, name, ':')) |at|
        name[at + 1 ..]
    else if (std.mem.startsWith(u8, name, "mixamorig")) if (std.mem.findScalar(u8, name, '_')) |at| name[at + 1 ..] else name else name;
    for (mixamo_bones) |pair| if (std.mem.eql(u8, pair[0], own)) return pair[1];
    return null;
}

const mixamo_bones = [_]struct { []const u8, vrm.HumanBone }{
    .{ "Hips", .hips },                         .{ "Spine", .spine },                          .{ "Spine1", .chest },
    .{ "Spine2", .upper_chest },                .{ "Neck", .neck },                            .{ "Head", .head },
    .{ "LeftShoulder", .left_shoulder },        .{ "LeftArm", .left_upper_arm },               .{ "LeftForeArm", .left_lower_arm },
    .{ "LeftHand", .left_hand },                .{ "RightShoulder", .right_shoulder },         .{ "RightArm", .right_upper_arm },
    .{ "RightForeArm", .right_lower_arm },      .{ "RightHand", .right_hand },                 .{ "LeftUpLeg", .left_upper_leg },
    .{ "LeftLeg", .left_lower_leg },            .{ "LeftFoot", .left_foot },                   .{ "LeftToeBase", .left_toes },
    .{ "RightUpLeg", .right_upper_leg },        .{ "RightLeg", .right_lower_leg },             .{ "RightFoot", .right_foot },
    .{ "RightToeBase", .right_toes },           .{ "LeftHandThumb1", .left_thumb_metacarpal }, .{ "LeftHandThumb2", .left_thumb_proximal },
    .{ "LeftHandThumb3", .left_thumb_distal },  .{ "LeftHandIndex1", .left_index_proximal },   .{ "LeftHandIndex2", .left_index_intermediate },
    .{ "LeftHandIndex3", .left_index_distal },  .{ "LeftHandMiddle1", .left_middle_proximal }, .{ "LeftHandMiddle2", .left_middle_intermediate },
    .{ "LeftHandMiddle3", .left_middle_distal }, .{ "LeftHandRing1", .left_ring_proximal },    .{ "LeftHandRing2", .left_ring_intermediate },
    .{ "LeftHandRing3", .left_ring_distal },    .{ "LeftHandPinky1", .left_little_proximal },  .{ "LeftHandPinky2", .left_little_intermediate },
    .{ "LeftHandPinky3", .left_little_distal }, .{ "RightHandThumb1", .right_thumb_metacarpal }, .{ "RightHandThumb2", .right_thumb_proximal },
    .{ "RightHandThumb3", .right_thumb_distal }, .{ "RightHandIndex1", .right_index_proximal }, .{ "RightHandIndex2", .right_index_intermediate },
    .{ "RightHandIndex3", .right_index_distal }, .{ "RightHandMiddle1", .right_middle_proximal }, .{ "RightHandMiddle2", .right_middle_intermediate },
    .{ "RightHandMiddle3", .right_middle_distal }, .{ "RightHandRing1", .right_ring_proximal }, .{ "RightHandRing2", .right_ring_intermediate },
    .{ "RightHandRing3", .right_ring_distal },  .{ "RightHandPinky1", .right_little_proximal }, .{ "RightHandPinky2", .right_little_intermediate },
    .{ "RightHandPinky3", .right_little_distal },
};

/// What an avatar is as a person - each of its bones by the entities of its
/// scene, how each is turned at rest, and how it looks - for the `Avatar3D`
/// on its root: null for a model that is no person. `avatar` is its VRM, if
/// it is one: what it says of how it looks, of itself and of what swings on
/// it. A bone that is a node folded into the place of a bone below it is
/// said: turning it turns nothing.
fn rigOf(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, person: Person, avatar: ?*const vrm.Avatar, source: []const u8) !avatars.Rig {
    var rig: avatars.Rig = .init(gpa);
    errdefer rig.deinit();
    const a = rig.arena.allocator();
    var path: std.ArrayList(u8) = .empty;
    defer path.deinit(gpa);
    const turns = try restTurns(gpa, model, parents);
    defer gpa.free(turns);
    for (std.enums.values(vrm.HumanBone)) |bone| {
        const node = person.nodes.get(bone) orelse continue;
        rig.bones.set(bone, try placeOf(gpa, a, model, parents, node, &path));
        rig.rests.set(bone, .{
            .turn = turns[node],
            .parent_turn = if (poseParent(model, parents, node)) |above| turns[above] else .identity,
        });
        if (boneSkin(model, node) == null) if (foldedInto(model, parents, node)) |below| {
            log.warn("{s}: the bone {s} is the node {s}, which is folded into the place of the bone {s} below it: turning it turns nothing", .{ source, vrm.spelling(bone), model.nodes[node].name, model.nodes[below].name });
        };
    }
    rig.facing = person.facing;
    if (person.nodes.get(.hips)) |hips| {
        rig.hips_rest = math.Transform.fromMat4(placeFrom(model, parents, null, hips)).translation;
        if (poseParent(model, parents, hips)) |above| rig.hips_parent = .fromMat4(placeFrom(model, parents, null, above));
    }
    if (avatar) |held| {
        rig.look_at = held.look_at;
        rig.meta = try held.meta.dupe(a);
        try springsOf(gpa, a, model, parents, held, &rig);
    }
    if (person.nodes.get(.head)) |head| rig.head_rest = turns[head];
    const eyes = [_]struct { vrm.HumanBone, *?avatars.Eye }{ .{ .left_eye, &rig.left_eye }, .{ .right_eye, &rig.right_eye } };
    for (eyes) |pair| {
        if (person.nodes.get(pair[0]) == null) continue;
        const rest = rig.rests.get(pair[0]);
        pair[1].* = .{ .place = rig.bones.get(pair[0]).?, .rest = rest.turn, .parent_rest = rest.parent_turn };
    }
    return rig;
}

/// What swings on an avatar, by the entities of its scene, into `rig`: its
/// colliders, and its springs - each before those it carries, by how deep
/// its first joint is - each joint's tail in the joint's own space at rest.
fn springsOf(gpa: Allocator, a: Allocator, model: *const gltf.Model, parents: []const ?u32, avatar: *const vrm.Avatar, rig: *avatars.Rig) !void {
    var path: std.ArrayList(u8) = .empty;
    defer path.deinit(gpa);
    const colliders = try a.alloc(springs.Collider, avatar.colliders.len);
    for (colliders, avatar.colliders) |*out, given| {
        const place = try placeOf(gpa, a, model, parents, given.node, &path);
        out.* = switch (given.shape) {
            .sphere => |ball| .{ .place = place, .offset = .fromArray(ball.offset), .radius = ball.radius },
            .capsule => |capsule| .{ .place = place, .offset = .fromArray(capsule.offset), .radius = capsule.radius, .tail = .fromArray(capsule.tail) },
        };
    }
    rig.colliders = colliders;

    const depths = try gpa.alloc(usize, avatar.springs.len);
    defer gpa.free(depths);
    const order = try gpa.alloc(u32, avatar.springs.len);
    defer gpa.free(order);
    for (avatar.springs, depths, order, 0..) |spring, *depth, *at, index| {
        depth.* = if (spring.joints.len > 0) depthOf(parents, spring.joints[0].node) else 0;
        at.* = @intCast(index);
    }
    std.sort.insertion(u32, order, depths, struct {
        fn less(by: []const usize, x: u32, y: u32) bool {
            return by[x] < by[y];
        }
    }.less);

    var out: std.ArrayList(springs.Spring) = .empty;
    for (order) |at| {
        const given = avatar.springs[at];
        if (given.joints.len == 0) continue;
        const joints = try a.alloc(springs.Joint, given.joints.len);
        for (joints, given.joints) |*joint, held| joint.* = .{
            .place = try placeOf(gpa, a, model, parents, held.node, &path),
            .tail = tailOf(model, parents, held),
            .rest = model.nodes[held.node].transform.rotation,
            .hit_radius = held.hit_radius,
            .stiffness = held.stiffness,
            .gravity_power = held.gravity_power,
            .gravity_dir = .fromArray(held.gravity_dir),
            .drag = held.drag_force,
        };
        var names: std.ArrayList(u32) = .empty;
        for (given.collider_groups) |group| try names.appendSlice(a, avatar.collider_groups[group].colliders);
        try out.append(a, .{
            .name = try a.dupe(u8, given.name),
            .joints = joints,
            .colliders = names.items,
            .center = if (given.center) |center| try placeOf(gpa, a, model, parents, center, &path) else null,
        });
    }
    rig.springs = out.items;
}

/// How many nodes `node` hangs under.
fn depthOf(parents: []const ?u32, node: u32) usize {
    var depth: usize = 0;
    var up = parents[node];
    // No deeper than the nodes are many, should a broken file go round.
    while (up) |above| : (up = parents[above]) {
        depth += 1;
        if (depth > parents.len) break;
    }
    return depth;
}

/// Where `joint`'s tail is in its own space at rest: its tail node, or -
/// for a 0.x bone with nothing under it - a little past its end, on from
/// its parent the way it hangs.
fn tailOf(model: *const gltf.Model, parents: []const ?u32, joint: vrm.SpringJoint) math.Vec3 {
    const own = math.Transform.fromMat4(placeFrom(model, parents, null, joint.node));
    if (joint.tail) |tail| return own.applyInverse(math.Transform.fromMat4(placeFrom(model, parents, null, tail)).translation);
    const from = if (parents[joint.node]) |parent| math.Transform.fromMat4(placeFrom(model, parents, null, parent)).translation else math.Vec3.zero;
    const way = own.translation.sub(from).tryNorm() orelse math.Vec3.unit_y;
    return own.applyInverse(own.translation.add(way.scale(vrm.end_tail_length)));
}

/// How each node is turned at rest in its model's space: its parents' turns
/// and its own. The caller's.
fn restTurns(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32) ![]math.Quat {
    const out = try gpa.alloc(math.Quat, model.nodes.len);
    for (out, 0..) |*turn, at| {
        var held = model.nodes[at].transform.rotation;
        var up = parents[at];
        var steps: usize = 0;
        // No higher than the nodes are many, should a broken file go round.
        while (up) |node| : (up = parents[node]) {
            steps += 1;
            if (steps > model.nodes.len) break;
            held = model.nodes[node].transform.rotation.mul(held);
        }
        turn.* = held.norm();
    }
    return out;
}

/// Where node `node` is found from the model's root as a person's bone: a
/// bone by its skeleton's entity and its name, any other node by its entity.
fn placeOf(gpa: Allocator, a: Allocator, model: *const gltf.Model, parents: []const ?u32, node: u32, path: *std.ArrayList(u8)) !avatars.Place {
    if (boneSkin(model, node)) |skin| {
        try entityPath(gpa, model, parents, skeletonNode(model.skins[skin], parents), path);
        return .{ .path = try a.dupe(u8, path.items), .bone = try a.dupe(u8, model.nodes[node].name) };
    }
    try entityPath(gpa, model, parents, node, path);
    return .{ .path = try a.dupe(u8, path.items) };
}

/// Which node the pose of node `node` is from: its parent bone, or its
/// skeleton's node at the top, for a bone, as `skeletonOf` folds the nodes
/// between; its parent for any other.
fn poseParent(model: *const gltf.Model, parents: []const ?u32, node: u32) ?u32 {
    const skin = model.skins[boneSkin(model, node) orelse return parents[node]];
    const owner = skeletonNode(skin, parents);
    var up = parents[node];
    while (up) |above| : (up = parents[above]) {
        if (jointIndex(skin, above) != null) return above;
        if (owner != null and above == owner.?) return above;
    }
    return owner;
}

/// The bone node `node` - no bone itself - is folded into the place of:
/// one it is between and the bone or skeleton above, which turning it does
/// not move. Null for one no bone hangs from so.
fn foldedInto(model: *const gltf.Model, parents: []const ?u32, node: u32) ?u32 {
    for (model.skins) |skin| {
        const owner = skeletonNode(skin, parents);
        for (skin.joints) |joint| {
            var up = parents[joint];
            while (up) |above| : (up = parents[above]) {
                if (jointIndex(skin, above) != null) break;
                if (owner != null and above == owner.?) break;
                if (above == node) return joint;
            }
        }
    }
    return null;
}

/// What a node's entity is called that draws the copy of its mesh an
/// avatar's own eyes see: its name and this.
const first_person_suffix = " (first person)";

/// A model's file read as glTF, what an avatar's VRM 0.x keeps of its
/// materials' pictures in its own properties laid on them: what each read of
/// a model for its materials and pictures goes through.
pub fn parse(gpa: Allocator, bytes: []const u8, fetch: ?gltf.Fetch) gltf.Error!gltf.Model {
    var model = try gltf.parse(gpa, bytes, fetch);
    vrm_materials.layOldPictures(&model);
    return model;
}

/// Material `at` of `model` as its import makes it, its pictures still to
/// lay: as `shading` says - `default` the project's - takes it, and an
/// avatar's MToon as `vrm_materials` draws it, by the toon unless another is
/// named. What an MToon loses is added to `mtoon`, to be said for them all.
pub fn lookOf(model: *const gltf.Model, at: usize, shading: shading_kinds.ImportShading, default: shading_kinds.Shading, source: []const u8, mtoon: *MToonLost) Material3D {
    const material = model.materials[at];
    if (vrm_materials.of(model, at)) |held| {
        const which = shading.of(.toon);
        mtoon.count += 1;
        mtoon.shading = which;
        if (which == .toon) {
            mtoon.lost = mtoon.lost.with(held.lostAsToon());
            return held.toon(material.look);
        }
        mtoon.lost = mtoon.lost.with(held.lostAsFallback());
        return shading_kinds.adopted(material.look, which, source, material.name);
    }
    return shading_kinds.adopted(material.look, shading.of(default), source, material.name);
}

/// What a model's MToon materials lost as they were made: said once for all
/// of them, not for each.
pub const MToonLost = struct {
    count: u32 = 0,
    shading: shading_kinds.Shading = .toon,
    lost: vrm_materials.Lost = .{},

    pub fn say(self: MToonLost, source: []const u8) void {
        if (self.count == 0 or self.lost.isEmpty()) return;
        var buffer: [1024]u8 = undefined;
        const words = self.lost.words(&buffer);
        if (self.shading == .toon) {
            log.warn("{s}: its {d} MToon materials as Toon, as near as it comes; not shown: {s}", .{ source, self.count, words });
        } else {
            log.warn("{s}: its {d} MToon materials as {s}, by the glTF material each gives in its place; not shown: {s}", .{ source, self.count, shading_kinds.modelOf(self.shading).label, words });
        }
    }
};

/// A material file read for a model: its errors named rather than worked
/// out, since reading one can read a model, and a model's are worked out
/// from this.
/// Whether picture `at` is the normal map of one of the model's materials:
/// its numbers read as they are, not as colour.
pub fn isNormalMap(model: *const gltf.Model, at: usize) bool {
    for (model.materials) |material| if (material.normal) |ref| if (ref.image == at) return true;
    return false;
}

/// What picture `at` of `model` wants of its chain, as the model's import
/// says: what its chain is made to, and kept under.
pub fn pictureWant(model: *const gltf.Model, settings: ImportSettings, at: usize) @import("assets.zig").Want {
    return .{
        .mips = true,
        .role = if (isNormalMap(model, at)) .normal else .color,
        .compress = settings.compressOf(),
        .max_size = if (settings.texture_max_size == 0) null else settings.texture_max_size,
    };
}

fn materialFile(app: *App, file: []const u8) anyerror!MaterialHandle {
    return app.loadMaterial(file);
}

/// A picture file in place of one of the model's own, read as the model's
/// would be: a normal map's numbers as they are, the rest as colour.
fn textureFile(app: *App, file: []const u8, settings: ImportSettings, normal: bool, nearest: bool) anyerror!TextureHandle {
    if (app.assets.findTexture(file)) |held| return held;
    return app.assets.loadTexture(file, .{
        .filter = if (nearest) .nearest else .linear,
        .wrap = .repeat,
        .mips = true,
        .role = if (normal) .normal else .color,
        .compress = settings.compressOf(),
        .max_size = if (settings.texture_max_size == 0) null else settings.texture_max_size,
    });
}

/// Write `settings` as the import beside the model `source`: what an editor
/// changes, and what an extraction adds its files to. What is null is left
/// out: a model that is no VRM says nothing of one.
pub fn writeSettings(gpa: Allocator, files: Project.Files, source: []const u8, settings: ImportSettings) !void {
    const text = try json.stringify(gpa, settings, .{ .indent = 2, .skip_nulls = true });
    defer gpa.free(text);
    const path = try std.mem.concat(gpa, u8, &.{ source, import_extension });
    defer gpa.free(path);
    const os_path = try Project.underRoot(gpa, files.root, path);
    defer gpa.free(os_path);
    try std.Io.Dir.cwd().writeFile(files.io, .{ .sub_path = os_path, .data = text });
}

/// Each node's parent, the first that lists it; none for a root.
fn parentsOf(gpa: Allocator, model: *const gltf.Model) Allocator.Error![]?u32 {
    const out = try gpa.alloc(?u32, model.nodes.len);
    @memset(out, null);
    for (model.nodes, 0..) |node, at| for (node.children) |child| {
        if (out[child] == null) out[child] = @intCast(at);
    };
    return out;
}

/// The place of `node` in `skin`'s bones, if it is one.
fn jointIndex(skin: gltf.Skin, node: u32) ?u16 {
    for (skin.joints, 0..) |joint, at| if (joint == node) return @intCast(at);
    return null;
}

/// The node `skin`'s skeleton is on: the one its first top bone hangs from,
/// or none - the model's root - where it hangs from none.
fn skeletonNode(skin: gltf.Skin, parents: []const ?u32) ?u32 {
    for (skin.joints) |joint| {
        var up = parents[joint];
        var top = true;
        while (up) |node| : (up = parents[node]) {
            if (jointIndex(skin, node) != null) {
                top = false;
                break;
            }
        }
        if (top) return parents[joint];
    }
    return null;
}

/// Where `node` is from `from` - one of its ancestors, or the scene's root
/// for none - each node's own place, turn and size on the way down.
fn placeFrom(model: *const gltf.Model, parents: []const ?u32, from: ?u32, node: u32) math.Mat4 {
    var out = model.nodes[node].transform.toMat4();
    var up = parents[node];
    while (up) |at| : (up = parents[at]) {
        if (from != null and at == from.?) break;
        out = model.nodes[at].transform.toMat4().mul(out);
    }
    return out;
}

/// `skin`'s bones as a skeleton: each one's parent the nearest bone above it,
/// and its place at rest from there - from the skeleton's node for a bone at
/// the top.
fn skeletonOf(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, skin: gltf.Skin) !skeleton_table.Skeleton {
    const owner = skeletonNode(skin, parents);
    const bones = try gpa.alloc(skeleton_table.Bone, skin.joints.len);
    defer gpa.free(bones);
    for (skin.joints, bones, 0..) |joint, *bone, at| {
        var parent: ?u16 = null;
        var from: ?u32 = owner;
        var up = parents[joint];
        while (up) |node| : (up = parents[node]) {
            if (jointIndex(skin, node)) |found| {
                parent = found;
                from = node;
                break;
            }
            if (owner != null and node == owner.?) break;
        }
        // A node between two bones, or between the skeleton and its top
        // bone, is folded into the bone's place.
        const local = if (parent == null and owner == null) placeFrom(model, parents, null, joint) else placeFrom(model, parents, from, joint);
        bone.* = .{
            .name = model.nodes[joint].name,
            .parent = parent,
            .rest = .fromMat4(local),
            .inverse_bind = skin.inverse_binds[at],
        };
    }
    return skeleton_table.Skeleton.init(gpa, bones);
}

/// How a file's animations are read as a person's: see
/// `animation/humanoid.zig`.
const AsPerson = struct {
    person: Person,
    /// A `.vrma`'s: which of its nodes stand for its expressions and where
    /// it looks. Nothing else of it is read.
    vrma: ?*const vrma.Mapping = null,
};

/// The model's animations into `into`, each channel a track: of a bone on
/// its skeleton's entity, or of a node's entity's `Transform3D` - or, read
/// as a person's, of a person's bone, an expression or where it looks.
fn animationsOf(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, settings: ImportSettings, as_person: ?AsPerson, into: *animation.Library) !void {
    var path: std.ArrayList(u8) = .empty;
    defer path.deinit(gpa);
    var between: std.ArrayList(u32) = .empty;
    defer between.deinit(gpa);
    const turns: []math.Quat = if (as_person != null) try restTurns(gpa, model, parents) else &.{};
    defer gpa.free(turns);
    for (model.animations, 0..) |given, at| {
        // Cut to what a player holds, and made unlike the others.
        var name_buffer: [animation.name_len]u8 = undefined;
        var name = cutTo(given.name, animation.name_len);
        if (into.find(name) != null) name = std.mem.print(&name_buffer, "{s} {d}", .{ cutTo(given.name, animation.name_len - 8), at }) catch name;
        const made = try into.addAnimation(gpa, name);
        made.length = given.length;
        const looped = settings.loop_animations or std.ascii.endsWithIgnoreCase(name, "loop");
        made.loop = if (looped) .repeat else .none;
        for (given.channels) |channel| {
            if (as_person) |reading| {
                if (try personTrack(gpa, model, parents, reading, turns, made, channel)) continue;
                // A `.vrma` moves nothing else.
                if (reading.vrma != null) continue;
            }
            if (channel.path == .weights) {
                // A morph's weight, of the mesh the node's entity draws.
                if (boneSkin(model, channel.node) != null) continue;
                const mesh_at = model.nodes[channel.node].mesh orelse continue;
                const names = model.meshes[mesh_at].morph_names;
                if (channel.morph >= names.len) continue;
                try entityPath(gpa, model, parents, channel.node, &path);
                const track = try made.ensureMorphTrack(gpa, path.items, names[channel.morph]);
                track.update = if (channel.interpolation == .step) .discrete else .continuous;
                track.keys.clearRetainingCapacity();
                try keysOf(gpa, channel, &track.keys);
                continue;
            }
            const track = if (boneSkin(model, channel.node)) |skin| bone: {
                // A bone under nodes that are not bones is baked, below,
                // with theirs.
                if (try betweenBones(gpa, model, parents, skin, channel.node, &between) > 0) continue;
                try entityPath(gpa, model, parents, skeletonNode(model.skins[skin], parents), &path);
                break :bone try made.ensureBoneTrack(gpa, path.items, model.nodes[channel.node].name, @tagName(boneChannel(channel.path)));
            } else node: {
                try entityPath(gpa, model, parents, channel.node, &path);
                break :node try made.ensureTrack(gpa, path.items, switch (channel.path) {
                    .translation => "Transform3D.position",
                    .rotation => "Transform3D.rotation",
                    .scale => "Transform3D.scale",
                    .weights => unreachable,
                });
            };
            track.update = if (channel.interpolation == .step) .discrete else .continuous;
            track.keys.clearRetainingCapacity();
            try keysOf(gpa, channel, &track.keys);
        }
        // Each bone hung from its parent bone through nodes that are not
        // bones, that it or they move: its place from its parent each time
        // they and it are, through them.
        if (as_person) |reading| if (reading.vrma != null) continue;
        for (model.skins, 0..) |skin, skin_at| for (skin.joints) |joint| {
            if (boneSkin(model, joint).? != skin_at) continue;
            if (as_person) |reading| if (boneOfPerson(reading.person, joint) != null) continue;
            if (try betweenBones(gpa, model, parents, @intCast(skin_at), joint, &between) == 0) continue;
            if (!movesAny(given, joint, between.items)) continue;
            try entityPath(gpa, model, parents, skeletonNode(skin, parents), &path);
            try bakeBone(gpa, made, path.items, model, given, joint, between.items);
        };
    }
}

/// `channel` as a person's track, where it moves one of `reading`'s person's
/// bones - its turn, or the hips' place - or a `.vrma`'s expression or look,
/// into `made`: whether it moves one. Anything else it moves of them - a
/// bone's size, or another's place - is passed over.
fn personTrack(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, reading: AsPerson, turns: []const math.Quat, made: *animation.Animation, channel: gltf.Channel) !bool {
    const node = channel.node;
    if (boneOfPerson(reading.person, node)) |bone| {
        const property = switch (channel.path) {
            .rotation => "rotation",
            .translation => if (bone == .hips) "position" else return true,
            .scale, .weights => return true,
        };
        const track = try made.ensureHumanoidTrack(gpa, "", vrm.spelling(bone), property);
        try fillKeys(gpa, channel, track);
        const facing = reading.person.facing;
        if (channel.path == .rotation) {
            const parent_rest = if (parents[node]) |above| turns[above] else math.Quat.identity;
            for (track.keys.items) |*key| {
                const local = turnOf(key.value);
                key.value = turnValue(humanoid.turnFromFile(parent_rest, turns[node], facing, local));
            }
        } else {
            const parent: math.Transform = if (parents[node]) |above| .fromMat4(placeFrom(model, parents, null, above)) else .identity;
            const at_rest = math.Transform.fromMat4(placeFrom(model, parents, null, node)).translation;
            for (track.keys.items) |*key| {
                const local: math.Vec3 = .fromArray(key.value.vec3);
                key.value = .{ .vec3 = humanoid.placeFromFile(parent, at_rest, facing, local).array() };
            }
        }
        return true;
    }
    const mapping = reading.vrma orelse return false;
    if (mapping.expressionOf(node)) |name| {
        // Its weight is how far its node is moved along x.
        if (channel.path != .translation) return true;
        const track = try made.ensureExpressionTrack(gpa, "", name);
        try fillKeys(gpa, channel, track);
        for (track.keys.items) |*key| {
            const moved = key.value.vec3[0];
            key.value = .{ .number = std.math.clamp(moved, 0, 1) };
        }
        return true;
    }
    if (mapping.look_at == node) {
        // Where it looks is the way its node's own turn turns +Z.
        if (channel.path != .rotation) return true;
        _ = try made.ensureTrack(gpa, "", "LookAt3D.yaw");
        _ = try made.ensureTrack(gpa, "", "LookAt3D.pitch");
        const yaw = made.trackOf("", "LookAt3D.yaw").?;
        const pitch = made.trackOf("", "LookAt3D.pitch").?;
        try fillKeys(gpa, channel, yaw);
        try fillKeys(gpa, channel, pitch);
        for (yaw.keys.items, pitch.keys.items) |*left, *up| {
            const way = turnOf(left.value).rotate(.unit_z);
            const degrees = 180.0 / std.math.pi;
            left.value = .{ .number = std.math.atan2(way.x, way.z) * degrees };
            up.value = .{ .number = std.math.atan2(way.y, @sqrt(way.x * way.x + way.z * way.z)) * degrees };
        }
        return true;
    }
    return false;
}

/// The person's bone node `node` is, if it is one.
fn boneOfPerson(person: Person, node: u32) ?vrm.HumanBone {
    for (std.enums.values(vrm.HumanBone)) |bone| if (person.nodes.get(bone) == node) return bone;
    return null;
}

/// `track` keyed as `channel` is, in place of what it held.
fn fillKeys(gpa: Allocator, channel: gltf.Channel, track: *animation.Track) !void {
    track.update = if (channel.interpolation == .step) .discrete else .continuous;
    track.keys.clearRetainingCapacity();
    try keysOf(gpa, channel, &track.keys);
}

fn turnOf(value: Value) math.Quat {
    return .{ .x = value.quat[0], .y = value.quat[1], .z = value.quat[2], .w = value.quat[3] };
}

fn turnValue(turn: math.Quat) Value {
    return .{ .quat = .{ turn.x, turn.y, turn.z, turn.w } };
}

/// The nodes between `joint` and the bone - or the skeleton's node - its
/// place is from, into `into`, the one nearest the top first: what is
/// folded into its place. How many.
fn betweenBones(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, skin_at: u32, joint: u32, into: *std.ArrayList(u32)) !usize {
    into.clearRetainingCapacity();
    const skin = model.skins[skin_at];
    const owner = skeletonNode(skin, parents);
    var up = parents[joint];
    while (up) |node| : (up = parents[node]) {
        if (jointIndex(skin, node) != null) break;
        if (owner != null and node == owner.?) break;
        // No deeper than the nodes are many, should a broken file go round.
        if (into.items.len > model.nodes.len) break;
        try into.append(gpa, node);
    }
    std.mem.reverse(u32, into.items);
    return into.items.len;
}

/// Whether `given` moves `joint` or one of `nodes`.
fn movesAny(given: gltf.Animation, joint: u32, nodes: []const u32) bool {
    for (given.channels) |channel| {
        if (channel.path == .weights) continue;
        if (channel.node == joint) return true;
        for (nodes) |node| if (channel.node == node) return true;
    }
    return false;
}

/// `joint`'s place from its parent bone through `nodes` each time `given`
/// moves it or them, and thirty times a second between, as three tracks
/// of the bone.
fn bakeBone(gpa: Allocator, made: *animation.Animation, target: []const u8, model: *const gltf.Model, given: gltf.Animation, joint: u32, nodes: []const u32) !void {
    var times: std.ArrayList(f32) = .empty;
    defer times.deinit(gpa);
    for (given.channels) |channel| {
        if (channel.path == .weights) continue;
        const moved = channel.node == joint or for (nodes) |node| {
            if (channel.node == node) break true;
        } else false;
        if (moved) try times.appendSlice(gpa, channel.times);
    }
    if (times.items.len == 0) return;
    std.sort.heap(f32, times.items, {}, std.sort.asc(f32));
    const first = times.items[0];
    const last = times.items[times.items.len - 1];
    const steps: usize = @intFromFloat(@ceil((last - first) * 30));
    for (1..steps) |step| try times.append(gpa, first + (last - first) * @as(f32, @floatFromInt(step)) / @as(f32, @floatFromInt(steps)));
    std.sort.heap(f32, times.items, {}, std.sort.asc(f32));

    const name = model.nodes[joint].name;
    // All three made before any is held: making one may move the others.
    for ([_][]const u8{ "position", "rotation", "scale" }) |channel| _ = try made.ensureBoneTrack(gpa, target, name, channel);
    const position = made.boneTrackOf(target, name, "position").?;
    position.keys.clearRetainingCapacity();
    const rotation = made.boneTrackOf(target, name, "rotation").?;
    rotation.keys.clearRetainingCapacity();
    const scale = made.boneTrackOf(target, name, "scale").?;
    scale.keys.clearRetainingCapacity();
    var previous: ?f32 = null;
    for (times.items) |time| {
        if (previous) |was| if (time - was < animation.same_time) continue;
        previous = time;
        var place = math.Mat4.identity;
        for (nodes) |node| place = place.mul(nodeAt(model, given, node, time).toMat4());
        const placed = math.Transform.fromMat4(place.mul(nodeAt(model, given, joint, time).toMat4()));
        try position.keys.append(gpa, .{ .time = time, .value = .{ .vec3 = placed.translation.array() } });
        try rotation.keys.append(gpa, .{ .time = time, .value = .{ .quat = .{ placed.rotation.x, placed.rotation.y, placed.rotation.z, placed.rotation.w } } });
        try scale.keys.append(gpa, .{ .time = time, .value = .{ .vec3 = placed.scale.array() } });
    }
}

/// `node`'s place, turn and size `time` seconds into `given`: its own where
/// no channel moves them.
fn nodeAt(model: *const gltf.Model, given: gltf.Animation, node: u32, time: f32) math.Transform {
    var out = model.nodes[node].transform;
    for (given.channels) |channel| {
        if (channel.node != node) continue;
        const value = sampleChannel(channel, time);
        switch (channel.path) {
            .translation => out.translation = .init(value[0], value[1], value[2]),
            .rotation => out.rotation = (math.Quat{ .x = value[0], .y = value[1], .z = value[2], .w = value[3] }).norm(),
            .scale => out.scale = .init(value[0], value[1], value[2]),
            .weights => {},
        }
    }
    return out;
}

/// What a channel says `time` seconds in, as glTF says it is read: held
/// before its first key and after its last, and between two the way its
/// interpolation goes.
fn sampleChannel(channel: gltf.Channel, time: f32) [4]f32 {
    const width = channel.width();
    const times = channel.times;
    const per_key: usize = if (channel.interpolation == .cubic) 3 else 1;
    // Where a key's value is among the numbers: after its tangent in, on a
    // cubic spline.
    const value_at = if (channel.interpolation == .cubic) width else 0;
    var out: [4]f32 = .{ 0, 0, 0, 1 };
    if (times.len == 0) return out;
    const OrderOf = struct {
        fn order(at: f32, key: f32) std.math.Order {
            return std.math.order(at, key);
        }
    };
    const after = std.sort.upperBound(f32, times, time, OrderOf.order);
    if (after == 0 or after >= times.len) {
        const key = if (after == 0) 0 else times.len - 1;
        @memcpy(out[0..width], channel.values[key * per_key * width + value_at ..][0..width]);
        return out;
    }
    const before = after - 1;
    const here = channel.values[before * per_key * width ..][0 .. per_key * width];
    const next = channel.values[after * per_key * width ..][0 .. per_key * width];
    const span = times[after] - times[before];
    const t: f32 = if (span > 0) (time - times[before]) / span else 1;
    switch (channel.interpolation) {
        .step => @memcpy(out[0..width], here[0..width]),
        .linear => if (channel.path == .rotation) {
            const from: math.Quat = .{ .x = here[0], .y = here[1], .z = here[2], .w = here[3] };
            const to: math.Quat = .{ .x = next[0], .y = next[1], .z = next[2], .w = next[3] };
            const turn = math.Quat.slerp(from.norm(), to.norm(), t);
            out = .{ turn.x, turn.y, turn.z, turn.w };
        } else {
            for (0..width) |c| out[c] = here[c] + (next[c] - here[c]) * t;
        },
        .cubic => {
            const t2 = t * t;
            const t3 = t2 * t;
            for (0..width) |c| {
                out[c] = (2 * t3 - 3 * t2 + 1) * here[width + c] + span * (t3 - 2 * t2 + t) * here[2 * width + c] +
                    (-2 * t3 + 3 * t2) * next[width + c] + span * (t3 - t2) * next[c];
            }
            if (channel.path == .rotation) {
                const turn = (math.Quat{ .x = out[0], .y = out[1], .z = out[2], .w = out[3] }).norm();
                out = .{ turn.x, turn.y, turn.z, turn.w };
            }
        },
    }
    return out;
}

/// A name no longer than `limit` - what a player holds - cut where a
/// letter starts.
fn cutTo(name: []const u8, limit: usize) []const u8 {
    if (name.len <= limit) return name;
    var end: usize = limit;
    while (end > 0 and name[end] & 0xc0 == 0x80) end -= 1;
    return name[0..end];
}

fn boneChannel(path: gltf.Channel.Path) animation.BoneChannel {
    return switch (path) {
        .translation => .position,
        .rotation => .rotation,
        .scale => .scale,
        .weights => unreachable,
    };
}

/// A channel's keys: its own, or along a cubic spline thirty a second.
fn keysOf(gpa: Allocator, channel: gltf.Channel, into: *std.ArrayList(animation.Key)) !void {
    const width = channel.width();
    const times = channel.times;
    if (channel.interpolation != .cubic) {
        for (times, 0..) |time, at| try into.append(gpa, .{ .time = time, .value = valueOf(channel.path, channel.values[at * width ..][0..width]) });
        return;
    }
    // Three values a key: the tangent in, the value, the tangent out.
    const per_key = width * 3;
    for (times, 0..) |time, at| {
        const here = channel.values[at * per_key ..][0..per_key];
        try into.append(gpa, .{ .time = time, .value = valueOf(channel.path, here[width..][0..width]) });
        if (at + 1 == times.len) break;
        const next = channel.values[(at + 1) * per_key ..][0..per_key];
        const span = times[at + 1] - time;
        const steps: usize = @intFromFloat(@max(1, @ceil(span * 30)));
        for (1..steps) |step| {
            const s = @as(f32, @floatFromInt(step)) / @as(f32, @floatFromInt(steps));
            const s2 = s * s;
            const s3 = s2 * s;
            var out: [4]f32 = undefined;
            for (0..width) |c| {
                out[c] = (2 * s3 - 3 * s2 + 1) * here[width + c] + span * (s3 - 2 * s2 + s) * here[2 * width + c] +
                    (-2 * s3 + 3 * s2) * next[width + c] + span * (s3 - s2) * next[c];
            }
            try into.append(gpa, .{ .time = time + span * s, .value = valueOf(channel.path, out[0..width]) });
        }
    }
}

fn valueOf(path: gltf.Channel.Path, numbers: []const f32) Value {
    if (path == .weights) return .{ .number = numbers[0] };
    if (path != .rotation) return .{ .vec3 = numbers[0..3].* };
    const turn = (math.Quat{ .x = numbers[0], .y = numbers[1], .z = numbers[2], .w = numbers[3] }).norm();
    return .{ .quat = .{ turn.x, turn.y, turn.z, turn.w } };
}

/// The path from the model's root a track names `node`'s entity by - empty
/// for the root - as the scene puts it: what hangs from a bone hangs from
/// an entity named after it, under its skeleton's.
fn entityPath(gpa: Allocator, model: *const gltf.Model, parents: []const ?u32, node: ?u32, into: *std.ArrayList(u8)) !void {
    into.clearRetainingCapacity();
    var names: std.ArrayList([]const u8) = .empty;
    defer names.deinit(gpa);
    var at = node;
    // No deeper than the nodes are many, should a broken file go round.
    while (at) |here| {
        if (names.items.len > model.nodes.len) break;
        try names.append(gpa, model.nodes[here].name);
        at = if (boneSkin(model, here)) |skin| skeletonNode(model.skins[skin], parents) else parents[here];
    }
    var i = names.items.len;
    while (i > 0) {
        i -= 1;
        try into.appendSlice(gpa, names.items[i]);
        if (i > 0) try into.append(gpa, '/');
    }
}

/// The first skin that has `node` as a bone.
fn boneSkin(model: *const gltf.Model, node: u32) ?u32 {
    for (model.skins, 0..) |skin, at| {
        if (jointIndex(skin, node) != null) return @intCast(at);
    }
    return null;
}

/// The skin the first node that draws mesh `at` bends it with, if one does
/// and it has bones.
fn skinOf(model: *const gltf.Model, at: usize) ?gltf.Skin {
    for (model.nodes) |node| {
        const drawn = node.mesh orelse continue;
        if (drawn != at) continue;
        const skin = model.skins[node.skin orelse continue];
        if (skin.joints.len > 0) return skin;
    }
    return null;
}

/// What every UUID of a model's scene is made from, with the model's path
/// and the node's place: the same each time it is read, so what an instance
/// of it changes stays with the node it changed.
const namespace: Uuid = .parseComptime("6f1d0c52-8a4e-4b3a-9d2e-3c7b9a6e5f10");

fn uuidOf(source: []const u8, node: ?usize) [36]u8 {
    var name: [600]u8 = undefined;
    const text = if (node) |at|
        std.mem.print(&name, "{s}#node/{d}", .{ source, at }) catch source
    else
        std.mem.print(&name, "{s}#root", .{source}) catch source;
    return Uuid.fromName(namespace, text).toString();
}

/// The scene a model's nodes make, as a scene file says it.
fn sceneText(gpa: Allocator, source: []const u8, prepared: *const Prepared) ![]u8 {
    return json.stringify(gpa, ModelScene{ .source = source, .prepared = prepared }, .{ .indent = 2 });
}

const ModelScene = struct {
    source: []const u8,
    prepared: *const Prepared,

    pub fn toJson(self: ModelScene, w: *json.Writer) json.Writer.Error!void {
        const model = &self.prepared.model;
        const stem = std.Io.Dir.path.stem(if (std.mem.findScalarLast(u8, self.source, '/')) |at| self.source[at + 1 ..] else self.source);
        const root = uuidOf(self.source, null);
        try w.beginObject();
        try w.field("fluxion_scene", @as(u32, 3));
        try w.key("entities");
        try w.beginArray();
        try w.beginObject();
        try w.field("uuid", @as([]const u8, &root));
        try w.field("name", stem);
        const scale = self.prepared.settings.scale;
        try w.key("Transform3D");
        try w.beginObject();
        if (scale != 1) try vector(w, "scale", .{ scale, scale, scale });
        try w.endObject();
        // A skeleton on the root, for a skin whose top bones hang from no
        // node.
        const parents = parentsOf(std.heap.page_allocator, model) catch return error.WriteFailed;
        defer std.heap.page_allocator.free(parents);
        if (self.skinOn(null, parents)) |skin| {
            try w.key("Skeleton3D");
            try w.beginObject();
            try self.skeletonField(w, skin);
            try w.endObject();
        }
        // Its animations, for the root to play.
        if (model.animations.len > 0) {
            var name: [512]u8 = undefined;
            try w.key("AnimationPlayer");
            try w.beginObject();
            const animations = self.prepared.settings.animations;
            try w.field("library", if (animations.len > 0) animations else std.mem.print(&name, "{s}#animations", .{self.source}) catch "");
            try w.endObject();
        }
        // An avatar's expressions, by its model's path.
        if (self.prepared.expressions) {
            try w.key("Expressions3D");
            try w.beginObject();
            try w.field("avatar", self.source);
            try w.endObject();
        }
        // An avatar's person, by its model's path, where it looks, and that
        // what hangs from it swings.
        if (self.prepared.avatar) {
            try w.key("Avatar3D");
            try w.beginObject();
            try w.field("avatar", self.source);
            try w.endObject();
            try w.key("LookAt3D");
            try w.beginObject();
            try w.endObject();
            if (self.prepared.springs) {
                try w.key("SpringBones3D");
                try w.beginObject();
                try w.endObject();
            }
        }
        try w.endObject();
        // Each node once, under the node that has it - the first that does,
        // where a broken file has two - from the shown scene's roots down.
        const placed = std.heap.page_allocator.alloc(bool, model.nodes.len) catch return error.WriteFailed;
        defer std.heap.page_allocator.free(placed);
        @memset(placed, false);
        const scene: Scene = .{ .placed = placed, .parents = parents };
        for (model.roots) |at| try self.node(w, at, &root, scene);
        try w.endArray();
        try w.endObject();
    }

    /// What the walk down the nodes keeps.
    const Scene = struct {
        placed: []bool,
        parents: []const ?u32,
    };

    /// The first skin with bones whose skeleton is on `node` - the root for
    /// none.
    fn skinOn(self: ModelScene, owner: ?u32, parents: []const ?u32) ?u32 {
        for (self.prepared.model.skins, 0..) |skin, at| {
            if (skin.joints.len == 0) continue;
            const on = skeletonNode(skin, parents);
            if (on == owner) return @intCast(at);
        }
        return null;
    }

    fn skinOfBone(self: ModelScene, at_node: u32) ?u32 {
        return boneSkin(&self.prepared.model, at_node);
    }

    fn skeletonField(self: ModelScene, w: *json.Writer, skin: u32) json.Writer.Error!void {
        var name: [512]u8 = undefined;
        try w.field("skeleton", std.mem.print(&name, "{s}#skeleton/{d}", .{ self.source, skin }) catch "");
    }

    /// The UUID of the entity skin `skin`'s skeleton is on.
    fn skeletonEntity(self: ModelScene, skin: u32, parents: []const ?u32) [36]u8 {
        const on = skeletonNode(self.prepared.model.skins[skin], parents);
        return uuidOf(self.source, if (on) |node_at| node_at else null);
    }

    /// A bone: no entity of its own. What hangs from it in the file hangs
    /// from an entity named after it, with a `BoneAttachment3D`, under its
    /// skeleton's; its bones below are walked the same way.
    fn bone(self: ModelScene, w: *json.Writer, at: u32, scene: Scene) json.Writer.Error!void {
        if (scene.placed[at]) return;
        scene.placed[at] = true;
        const model = &self.prepared.model;
        const held = model.nodes[at];
        const skin = self.skinOfBone(at).?;
        const skeleton = self.skeletonEntity(skin, scene.parents);
        var attachment: ?[36]u8 = null;
        for (held.children) |child| {
            if (self.skinOfBone(child) != null) {
                try self.bone(w, child, scene);
                continue;
            }
            if (attachment == null) {
                var name: [600]u8 = undefined;
                const uuid = Uuid.fromName(namespace, std.mem.print(&name, "{s}#bone/{d}", .{ self.source, at }) catch self.source).toString();
                attachment = uuid;
                try w.beginObject();
                try w.field("uuid", @as([]const u8, &uuid));
                try w.field("parent", @as([]const u8, &skeleton));
                try w.field("name", held.name);
                try w.key("Transform3D");
                try w.beginObject();
                try w.endObject();
                try w.key("BoneAttachment3D");
                try w.beginObject();
                try w.field("bone", held.name);
                try w.endObject();
                try w.endObject();
            }
            try self.node(w, child, &attachment.?, scene);
        }
    }

    /// Whether a bone is above node `at`: it moves with the bone.
    fn hangsFromBone(self: ModelScene, at: u32, parents: []const ?u32) bool {
        var above = parents[at];
        while (above) |held| : (above = parents[held]) {
            if (self.skinOfBone(held) != null) return true;
        }
        return false;
    }

    fn node(self: ModelScene, w: *json.Writer, at: u32, parent: []const u8, scene: Scene) json.Writer.Error!void {
        if (self.skinOfBone(at) != null) return self.bone(w, at, scene);
        if (scene.placed[at]) return;
        scene.placed[at] = true;
        const model = &self.prepared.model;
        const held = model.nodes[at];
        const uuid = uuidOf(self.source, at);
        try w.beginObject();
        try w.field("uuid", @as([]const u8, &uuid));
        try w.field("parent", parent);
        try w.field("name", held.name);
        const t = held.transform;
        try w.key("Transform3D");
        try w.beginObject();
        try vector(w, "position", t.translation.array());
        try w.key("rotation");
        try w.beginObject();
        try w.field("x", t.rotation.x);
        try w.field("y", t.rotation.y);
        try w.field("z", t.rotation.z);
        try w.field("w", t.rotation.w);
        try w.endObject();
        try vector(w, "scale", t.scale.array());
        try w.endObject();
        if (held.mesh) |m| {
            var name: [512]u8 = undefined;
            try w.key("MeshInstance3D");
            try w.beginObject();
            try w.field("mesh", std.mem.print(&name, "{s}#mesh/{d}", .{ self.source, m }) catch "");
            var moves = self.hangsFromBone(at, scene.parents);
            if (held.skin) |skin| if (model.skins[skin].joints.len > 0) {
                const skeleton = self.skeletonEntity(skin, scene.parents);
                try w.field("skeleton", @as([]const u8, &skeleton));
                moves = true;
            };
            // A mesh its bones bend, or one a bone carries, moves: lit by
            // the probes, never baked into a lightmap in the pose it had -
            // and so does one its morphs move.
            if (model.meshes[m].morph_names.len > 0) moves = true;
            if (moves) try w.field("gi_mode", @as([]const u8, "dynamic"));
            if (self.layersOf(at)) |layers| try w.field("layers", layers);
            try w.endObject();
            // Its morphs, at the weights the node gives, or else its mesh.
            if (model.meshes[m].morph_names.len > 0) {
                const count = model.meshes[m].morph_names.len;
                const weights = if (held.weights.len > 0) held.weights[0..@min(held.weights.len, count)] else model.meshes[m].weights;
                var end = weights.len;
                while (end > 0 and weights[end - 1] == 0) end -= 1;
                try w.key("MorphWeights3D");
                try w.beginObject();
                if (end > 0) {
                    try w.key("weights");
                    try w.beginArray();
                    for (weights[0..end]) |weight| try w.writeFloat(weight);
                    try w.endArray();
                }
                try w.endObject();
            }
        }
        if (self.skinOn(at, scene.parents)) |skin| {
            try w.key("Skeleton3D");
            try w.beginObject();
            try self.skeletonField(w, skin);
            try w.endObject();
        }
        if (held.camera) |c| {
            const camera = model.cameras[c];
            try w.key("Camera3D");
            try w.beginObject();
            if (camera.orthogonal) {
                try w.field("projection", "orthogonal");
                try w.field("size", camera.size);
            } else try w.field("fov", camera.fov);
            try w.field("near", camera.near);
            try w.field("far", camera.far);
            try w.endObject();
        }
        if (held.light) |l| {
            const light = model.lights[l];
            try w.key(switch (light.kind) {
                .directional => "DirectionalLight3D",
                .point => "PointLight3D",
                .spot => "SpotLight3D",
            });
            try w.beginObject();
            try w.key("color");
            try w.beginObject();
            try w.field("r", light.color.r);
            try w.field("g", light.color.g);
            try w.field("b", light.color.b);
            try w.field("a", @as(f32, 1));
            try w.endObject();
            if (light.kind == .directional) {
                try w.field("energy", @min(light.intensity, 16));
            } else {
                // A point's candela spread over the sphere round it: what
                // a light of energy one is, next to it.
                try w.field("energy", @min(light.intensity / (4 * std.math.pi), 16));
                // glTF's endless reach, where it gives none, is far enough
                // for a room.
                try w.field("range", if (light.range > 0) light.range else 10);
            }
            if (light.kind == .spot) try w.field("angle", light.outer_cone);
            try w.endObject();
        }
        try w.endObject();
        if (held.mesh) |m| if (self.prepared.seen.len > 0 and self.prepared.seen[at] == .split and self.prepared.headless[m]) {
            try self.firstPersonCopy(w, at, m, &uuid, scene);
        };
        for (held.children) |child| try self.node(w, child, &uuid, scene);
    }

    /// The layers node `at`'s mesh is drawn on, for an avatar whose import
    /// sets those it is seen on from its own eyes and from elsewhere: null
    /// for the mesh's own.
    fn layersOf(self: ModelScene, at: u32) ?u32 {
        if (self.prepared.seen.len == 0) return null;
        const layers = self.prepared.settings.personLayers() orelse return null;
        return switch (self.prepared.seen[at]) {
            .all => null,
            .first => layers.first,
            .third, .split => layers.third,
        };
    }

    /// The copy of node `at`'s mesh `m` the avatar's own eyes see, without
    /// what hangs from its head: an entity of its own under the node's, bent
    /// by the same skeleton, on the first person layer, its morphs drawn as
    /// the node's are.
    fn firstPersonCopy(self: ModelScene, w: *json.Writer, at: u32, m: u32, parent: []const u8, scene: Scene) json.Writer.Error!void {
        const model = &self.prepared.model;
        const held = model.nodes[at];
        var buffer: [600]u8 = undefined;
        const uuid = Uuid.fromName(namespace, std.mem.print(&buffer, "{s}#node/{d}/first_person", .{ self.source, at }) catch self.source).toString();
        try w.beginObject();
        try w.field("uuid", @as([]const u8, &uuid));
        try w.field("parent", parent);
        try w.field("name", std.mem.print(&buffer, "{s}{s}", .{ held.name, first_person_suffix }) catch held.name);
        try w.key("Transform3D");
        try w.beginObject();
        try w.endObject();
        try w.key("MeshInstance3D");
        try w.beginObject();
        try w.field("mesh", std.mem.print(&buffer, "{s}#mesh/{d}/first_person", .{ self.source, m }) catch "");
        const skeleton = self.skeletonEntity(held.skin.?, scene.parents);
        try w.field("skeleton", @as([]const u8, &skeleton));
        try w.field("gi_mode", @as([]const u8, "dynamic"));
        try w.field("layers", self.prepared.settings.personLayers().?.first);
        try w.endObject();
        if (model.meshes[m].morph_names.len > 0) {
            try w.key("MorphWeights3D");
            try w.beginObject();
            try w.endObject();
        }
        try w.endObject();
    }

    fn vector(w: *json.Writer, name: []const u8, v: [3]f32) json.Writer.Error!void {
        try w.key(name);
        try w.beginObject();
        try w.field("x", v[0]);
        try w.field("y", v[1]);
        try w.field("z", v[2]);
        try w.endObject();
    }
};

test "a part's name is of its model, and a converted model is read from what was made of it" {
    try testing.expectEqualStrings("res://m/robot.glb", baseOf("res://m/robot.glb#mesh/2").?);
    try testing.expect(baseOf("res://art/hero.png") == null);
    try testing.expect(baseOf("res://notes#1.txt") == null);
    try testing.expect(isModel("res://m/ROBOT.GLB"));
    try testing.expect(isModel("res://people/doll.vrm"));
    try testing.expect(!isConverted("res://people/doll.vrm"));
    try testing.expect(isConverted("res://m/house.blend"));
    const made = try readablePath(testing.allocator, "res://m/house.fbx");
    defer testing.allocator.free(made);
    try testing.expectEqualStrings("res://.fluxion/imported/m/house.fbx.glb", made);
}
