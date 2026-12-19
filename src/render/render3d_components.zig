// SPDX-License-Identifier: MIT OR Apache-2.0

//! The components the 3D layer draws from: `MeshInstance3D` and what gives
//! it a mesh and a material - `PrimitiveMesh3D`, `Material3D`, and
//! `Material3DData`, what a material is - the `Camera3D`
//! it is seen through, the lights it is lit by - `DirectionalLight3D`,
//! `PointLight3D`, `SpotLight3D` - and the `Environment` round it all: the
//! light from everywhere, fog, and how the light is turned into a picture -
//! and `LightmapGI`, the light from everywhere baked. Each but the
//! environment and the lightmap is beside a `Transform3D`, which says where
//! it is. See `render/renderer3d.zig`.
//!
//! ```zig
//! const red = try app.addMaterial("red", .{ .albedo_color = .hex(0xCC3333) });
//! _ = try app.world.spawnWith(.{
//!     fx.Transform3D.at(0, 0.5, 0),
//!     fx.MeshInstance3D{},
//!     fx.PrimitiveMesh3D{ .shape = .box },
//!     fx.Material3D{ .material = red },
//! });
//! var eye: fx.Transform3D = .at(0, 2, 5);
//! eye.lookAt(.zero, .unit_y);
//! _ = try app.world.spawnWith(.{ eye, fx.Camera3D{} });
//! ```

const std = @import("std");
const shading_kinds = @import("shading.zig");
const toon_shading = @import("shading/toon.zig");
const openpbr_shading = @import("shading/openpbr.zig");

const math = @import("fluxion_math");

const assets = @import("../assets/assets.zig");
const attr = @import("../reflect/attr.zig");
const Color = @import("../math/color.zig").Color;
const mesh = @import("mesh.zig");
const LightmapHandle = @import("lightmaps.zig").LightmapHandle;
const MaterialHandle = @import("materials.zig").MaterialHandle;
const shaders = @import("shaders.zig");
const Entity = @import("fluxion_ecs").Entity;
const Region = @import("render_components.zig").Region;

/// A mesh drawn where its `Transform3D` is: the one `mesh` names, or the
/// shape a `PrimitiveMesh3D` beside it says. How each of its surfaces looks
/// is, first found: the material of a `Material3D` beside it, the surface's
/// own material, or plain white and lit. `Appearance.visible` hides it and
/// `Appearance.modulate` tints it, as everything drawn.
pub const MeshInstance3D = extern struct {
    /// A `.mesh` file, a model's mesh, or a mesh made in code:
    /// `App.addMesh`. A `PrimitiveMesh3D` beside it is drawn in its place.
    mesh: mesh.MeshHandle = .none,
    /// The render layers it is on: a camera whose `cull_mask` has none of
    /// them does not see it.
    layers: u32 = 1,
    /// Whether it casts a shadow where a light that casts them reaches it.
    cast_shadow: bool = true,
    /// How it takes part in the light a `LightmapGI` bakes.
    gi_mode: GiMode = .static,
    /// For a mesh with a skin: the entity whose `Skeleton3D` bends it. It is
    /// drawn in that entity's space, as its bones are now - its own
    /// `Transform3D` is not used. None draws it as it was made.
    skeleton: Entity = .none,
    /// How far from the camera it is drawn, in metres, to its nearest side:
    /// past it, neither it nor its shadow is. Nought draws it however far.
    visibility_range: f32 = 0,
    /// How soon a dense mesh's coarser levels are drawn, times the project's
    /// `lod_threshold`: two as soon again, nought always the whole mesh.
    lod_bias: f32 = 1,
    /// How many times the lightmap's texels a unit it is baked with: more
    /// for a thing whose small shadows matter, less for a large plain one.
    lightmap_scale: f32 = 1,

    pub const reflect_name = "MeshInstance3D";
    pub const reflect_fields = .{
        .mesh = .{attr.Doc{ .text = "The mesh drawn; a PrimitiveMesh3D beside it is drawn instead" }},
        .layers = .{ attr.Layers{ .names = .render_3d }, attr.Doc{ .text = "The render layers it is on" } },
        .cast_shadow = .{attr.Doc{ .text = "Whether it throws a shadow" }},
        .gi_mode = .{ attr.Group{ .name = "Global illumination" }, attr.Doc{ .text = "How it takes part in baked light: held in the lightmap and bouncing light, lit by the probes as it moves, or neither" } },
        .skeleton = .{ attr.Group{ .name = "Skeleton" }, attr.Doc{ .text = "The entity whose Skeleton3D bends its skin; it is drawn in that entity's space" } },
        .visibility_range = .{ attr.Group{ .name = "Visibility" }, attr.Range{ .min = 0, .max = 100_000 }, attr.Unit{ .text = "m" }, attr.Doc{ .text = "How far from the camera it is drawn, to its nearest side; nought for however far" } },
        .lod_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How soon its coarser levels are drawn, times the project's lod_threshold; nought for the whole mesh always" } },
        .lightmap_scale = .{ attr.Group{ .name = "Global illumination" }, attr.Range{ .min = 0.0625, .max = 16 }, attr.Doc{ .text = "How many times the lightmap's texels a unit this mesh is baked with: more for a thing whose small shadows matter, less for a large plain one" } },
    };
};

/// The mesh of the `MeshInstance3D` beside it brought in as the camera comes
/// near, and let go as it leaves: a level too big to keep whole, cut into
/// small models. Its `source` is one of them, by its path under the project
/// - text, not a `MeshHandle`, so that naming it reads nothing. A collider
/// is not streamed: what a level is walked on stays in the scene, and
/// nothing falls through what is not drawn yet. See `assets/streaming.zig`.
pub const StreamMesh3D = extern struct {
    /// How far the model reaches from where it is, in metres: taken off its
    /// distance to the camera, so a wide one comes in by its nearest side.
    bounds_radius: f32 = 0,
    /// How near the camera, in metres, it is read and drawn.
    load_distance: f32 = 85,
    /// How far from the camera, in metres, it is let go, a while after it
    /// was last that near. Further than `load_distance`, so a camera on the
    /// line between them does not read it again and again.
    unload_distance: f32 = 115,

    pub const reflect_name = "StreamMesh3D";
    pub const reflect_attributes = .{attr.Text{ .name = "source", .doc = "The model file its meshes are streamed in from, by its path." }};
    pub const reflect_fields = .{
        .bounds_radius = .{ attr.Range{ .min = 0, .max = 100_000 }, attr.Unit{ .text = "m" }, attr.Doc{ .text = "How far the model reaches from where it is; taken off its distance to the camera" } },
        .load_distance = .{ attr.Range{ .min = 0, .max = 100_000 }, attr.Unit{ .text = "m" }, attr.Doc{ .text = "How near the camera it is read and drawn" } },
        .unload_distance = .{ attr.Range{ .min = 0, .max = 100_000 }, attr.Unit{ .text = "m" }, attr.Doc{ .text = "How far from the camera it is let go, a while after it was last that near; further than load_distance" } },
    };
};

/// How a mesh takes part in the light a `LightmapGI` bakes.
pub const GiMode = enum(u8) {
    /// For what never moves: the light on it is held in the lightmap, and it
    /// stands in the way of light and bounces it. Its mesh needs lightmap
    /// UVs; one without is lit by the probes.
    static,
    /// For what moves: lit by the probes round it, and left out of the bake.
    dynamic,
    /// Left out of the bake, and lit as it would be without one.
    off,
};

/// What of a light a `LightmapGI` bakes.
pub const LightBake = enum(u8) {
    /// None of it: it lights only as it is drawn.
    none,
    /// Its light bounced off what it lights; it lights directly as it is
    /// drawn.
    indirect,
    /// All of it: on the still meshes from the lightmap, on those that move
    /// from the probes, and not drawn once there is a lightmap.
    all,
    /// A sun's light drawn as it falls, and its shadow baked - a game's
    /// "stationary" sun: the still meshes take it from the lightmap, what
    /// moves from the probes, and its live shadow is cast by what moves
    /// alone, which costs a frame little. Baked as `indirect`; the first sun
    /// only, and only where the lightmap holds its shadow - elsewhere it is
    /// drawn as `indirect`.
    shadows,
};

/// A mesh made from a few numbers, drawn by the `MeshInstance3D` beside it:
/// a box, a ball, a floor, a tube, a capsule. Its mesh is made once for its
/// numbers and shared by every shape that has them.
pub const PrimitiveMesh3D = extern struct {
    /// What it is: a box, a sphere, a plane, a cylinder or a capsule, sized by
    /// the fields it has.
    shape: Shape = .box,
    /// A box's width, height and depth; a plane's width and depth on `x`
    /// and `z`.
    size: math.Vec3 = .one,
    /// A sphere's, a cylinder's and a capsule's.
    radius: f32 = 0.5,
    /// A cylinder's and a capsule's, from end to end.
    height: f32 = 2,
    /// How many cuts from top to bottom: a sphere's and a capsule's.
    rings: u32 = 16,
    /// How many cuts round.
    segments: u32 = 32,

    pub const Shape = mesh.Primitive.Shape;

    pub const reflect_name = "PrimitiveMesh3D";
    pub const reflect_fields = .{
        .size = .{attr.Doc{ .text = "A box's width, height and depth; a plane's width and depth" }},
        .radius = .{ attr.Range{ .min = 0, .max = 1000 }, attr.Doc{ .text = "A sphere's, a cylinder's and a capsule's" } },
        .height = .{ attr.Range{ .min = 0, .max = 1000 }, attr.Doc{ .text = "A cylinder's and a capsule's, end to end" } },
        .rings = .{ attr.Range{ .min = mesh.min_rings, .max = mesh.max_rings, .step = 1 }, attr.Doc{ .text = "Cuts from top to bottom: a sphere's and a capsule's" } },
        .segments = .{ attr.Range{ .min = mesh.min_segments, .max = mesh.max_segments, .step = 1 }, attr.Doc{ .text = "Cuts round" } },
    };

    /// What makes its mesh.
    pub fn primitive(self: PrimitiveMesh3D) mesh.Primitive {
        return .{ .shape = self.shape, .size = self.size, .radius = self.radius, .height = self.height, .rings = self.rings, .segments = self.segments };
    }

    pub fn of(shape: Shape) PrimitiveMesh3D {
        return .{ .shape = shape };
    }
};

/// The material a mesh beside it is drawn with, every surface of it: a
/// `.mat3d` file, or one made in code - `App.addMaterial`. It holds nothing
/// else of how the mesh looks; the material does, and what changes it
/// changes every mesh drawn with it. With none, each surface is drawn with
/// its own material, and plain without one.
///
/// The numbers of a material's shader are the material's, and an entity can
/// give its own in their place - `App.setShaderParam` - written in a scene
/// as `params` beside `material`.
pub const Material3D = extern struct {
    material: MaterialHandle = .none,

    /// The numbers this entity gives the shader, kept by the app.
    pub const scene_beside = [_]@import("../scene/scene.zig").Beside{shaders.scene_params};

    pub const reflect_name = "Material3D";
    pub const reflect_fields = .{
        .material = .{attr.Doc{ .text = "The material every surface of the mesh is drawn with: a .mat3d file" }},
    };
};

/// How a mesh looks: its colour and its picture, the light it gives off,
/// lit or not, see-through or not, and which of its sides are drawn - what
/// a `.mat3d` file holds, and what a `Material3D` or a mesh's surface
/// names. See `render/materials.zig`.
///
/// Light falls on it as on a real surface: how much of it is metal, and how
/// rough it is, say how sharp what it reflects is and of what colour.
/// Colours are written as a picture shows them, and lit as light adds up.
pub const Material3DData = extern struct {
    /// What the surface does with the light that falls on it: see
    /// `render/shading.zig`.
    shading: shading_kinds.Shading = .pbr,
    /// Multiplied into the picture; its alpha is how see-through it is,
    /// with `transparency` on.
    albedo_color: Color = .white,
    /// Laid over the mesh by its corners' places on a picture. None is white.
    albedo_texture: assets.TextureHandle = .none,
    /// The colours the mesh's corners hold - a model's painted shading -
    /// multiplied in too.
    vertex_color: bool = false,
    /// How much of it is metal: nought for wood, stone, plastic and skin,
    /// one for metal, which reflects in its own colour.
    metallic: f32 = 0,
    /// How rough it is: nought is a mirror, one is chalk.
    roughness: f32 = 1,
    /// Times `metallic` in its blue and `roughness` in its green, as a glTF
    /// model's are.
    metallic_roughness_texture: assets.TextureHandle = .none,
    /// How much light the surface mirrors where it is not metal, as
    /// Blender's Principled BSDF says it: 0.5 is what its `ior` gives, 0 is
    /// none - a matte stain - and 1 twice that.
    specular: f32 = 0.5,
    /// A clear coat of varnish over it, mirroring on its own: nought for
    /// none, one for a coat as glossy as varnish is.
    clearcoat: f32 = 0,
    /// How rough its coat is: nought is a mirror, one is chalk.
    clearcoat_roughness: f32 = 0.05,
    /// How far its gloss is drawn out along its grain, as a brushed metal's
    /// is: nought for none, up to one along its mesh's tangents, down to minus
    /// one across them.
    anisotropy: f32 = 0,
    /// How far its grain is turned from its mesh's tangents, in radians.
    anisotropy_rotation: f32 = 0,
    /// What the surface is made of, by how it bends light: 1.5 for most
    /// plastic and glass, 1.33 water, 1.45 a painted wall, 2.4 a diamond.
    /// With `specular`, how much light it mirrors face on.
    ior: f32 = 1.5,
    /// Which way its surface faces at each point, against the mesh's own: a
    /// normal map, blue straight out, as a model's are drawn.
    normal_texture: assets.TextureHandle = .none,
    /// How strongly the normal map tilts the surface: nought is flat.
    normal_scale: f32 = 1,
    /// How much of the light from everywhere reaches each point, in its red:
    /// the creases a model's maker darkened.
    occlusion_texture: assets.TextureHandle = .none,
    occlusion_strength: f32 = 1,
    /// How many times the pictures are laid across the mesh, and how far
    /// they are moved, in pictures.
    uv_scale: math.Vec2 = .one,
    uv_offset: math.Vec2 = .zero,
    /// How its pictures are read: smoothly, through their smaller levels
    /// and sharp at a slant; texel by texel, for pixel art; or as each
    /// picture says it is sampled.
    texture_filter: TextureFilter = .linear,
    /// Light it gives off whatever lights it, times `emission_energy`, and
    /// times `emission_texture` where it has one: a screen, a lamp's bulb.
    emission: Color = .black,
    emission_energy: f32 = 1,
    emission_texture: assets.TextureHandle = .none,
    /// How `emission_texture` and `emission` make the light given off: the
    /// one times the other, or the two added - the colour glowing where
    /// the picture is dark too.
    emission_mode: EmissionMode = .multiply,
    transparency: Transparency = .disabled,
    /// Under this alpha nothing is drawn, with `transparency` at `scissor`.
    alpha_scissor_threshold: f32 = 0.5,
    cull: Cull = .back,
    /// Drawn as its colour, with no light: a sign that glows, a sky.
    unshaded: bool = false,
    /// What a toon material has of its own.
    toon: toon_shading.Numbers = .{},
    /// What an OpenPBR material has of its own.
    openpbr: openpbr_shading.Numbers = .{},
    /// A `.shader3d` file that says what the surface is, from what this
    /// says it is; none draws it as this says. Its numbers are the mesh's
    /// entity's, as a 2D material's are: see `App.setShaderParam`.
    shader: shaders.ShaderHandle = .none,

    /// Its shader's numbers, kept with it, written under `params`.
    pub const scene_beside = [_]@import("../scene/scene.zig").Beside{shaders.scene_params};

    pub const TextureFilter = enum(u8) {
        /// Smooth, through the picture's smaller levels, and sharp seen at
        /// a slant: what a surface in the distance wants.
        linear,
        /// Each texel a square: pixel art.
        nearest,
        /// As the picture itself is sampled: the project's
        /// `default_texture_filter`, or what the scene says of the file.
        texture,
    };

    pub const Transparency = enum(u8) {
        /// Solid, drawn front to back.
        disabled,
        /// Laid over what is behind it by its alpha, drawn back to front
        /// after everything solid.
        alpha,
        /// Solid where its alpha reaches `alpha_scissor_threshold`, and not
        /// there at all elsewhere: leaves, a fence.
        scissor,
    };

    /// Which side of its triangles is left out: the back, which a closed
    /// mesh never shows; the front, to see into a room from outside; or
    /// neither, for a leaf, a sheet of paper.
    pub const Cull = enum(u8) { back, front, disabled };

    pub const EmissionMode = enum(u8) { multiply, add };

    pub const reflect_name = "Material3DData";
    pub const reflect_fields = .{
        .shading = .{attr.Doc{ .text = "What the surface does with the light that falls on it" }},
        .toon = .{ attr.ShownWhen{ .field = "shading", .is = "toon" }, attr.Doc{ .text = "What a toon material has of its own" } },
        .openpbr = .{ attr.ShownWhen{ .field = "shading", .is = "openpbr" }, attr.Label{ .text = "OpenPBR" }, attr.Doc{ .text = "What an OpenPBR material has of its own, by the specification's names" } },
        .albedo_color = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Base color" },attr.Doc{ .text = "Multiplied into the picture; the alpha shows with transparency on" }},
        .albedo_texture = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Base color picture" },attr.Doc{ .text = "The picture laid over the mesh; none is white" }},
        .vertex_color = .{attr.Doc{ .text = "The colours the mesh's corners hold, multiplied in" }},
        .metallic = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Base metalness" }, attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" }, attr.Group{ .name = "Metal and roughness" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of it is metal: nought for wood, stone and plastic, one for metal" } },
        .roughness = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Specular roughness" }, attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How rough it is: nought is a mirror, one is chalk" } },
        .specular = .{ attr.ShownWhen{ .field = "shading", .is = "pbr" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much light it mirrors where it is not metal: 0.5 as its IOR gives, 0 none" } },
        .clearcoat = .{ attr.ShownWhen{ .field = "shading", .is = "pbr" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "A clear coat of varnish over it, mirroring on its own: nought for none" } },
        .clearcoat_roughness = .{ attr.ShownWhen{ .field = "shading", .is = "pbr" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How rough its coat is: nought is a mirror, one is chalk" } },
        .anisotropy = .{ attr.ShownWhen{ .field = "shading", .is = "pbr" }, attr.Range{ .min = -1, .max = 1 }, attr.Doc{ .text = "How far its gloss is drawn out along its grain, as a brushed metal's is: nought for none" } },
        .anisotropy_rotation = .{ attr.ShownWhen{ .field = "shading", .is = "pbr" }, attr.Angle{}, attr.Doc{ .text = "How far its grain is turned from its mesh's tangents" } },
        .ior = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Specular IOR" }, attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" }, attr.Range{ .min = 1, .max = 3 }, attr.Doc{ .text = "How it bends light: 1.5 plastic and glass, 1.33 water, 1.45 paint" } },
        .metallic_roughness_texture = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Metalness and roughness picture" }, attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" },attr.Doc{ .text = "Times metallic in its blue and roughness in its green" }},
        .normal_texture = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Geometry normal" }, attr.Group{ .name = "Normal map" }, attr.Doc{ .text = "Which way the surface faces at each point: a normal map" } },
        .normal_scale = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How strongly the normal map tilts the surface" } },
        .occlusion_texture = .{ attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" }, attr.Group{ .name = "Occlusion" }, attr.Doc{ .text = "How much of the light from everywhere reaches each point, in its red" } },
        .occlusion_strength = .{ attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "openpbr" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much the occlusion picture darkens" } },
        .emission = .{ attr.LabelWhen{ .field = "shading", .is = "openpbr", .text = "Emission color" }, attr.Group{ .name = "Light it gives off" }, attr.Doc{ .text = "Light it gives off whatever lights it" } },
        .emission_energy = .{ attr.ShownWhen{ .field = "shading", .is = "pbr", .also = "toon" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright the light it gives off is" } },
        .emission_texture = .{attr.Doc{ .text = "Where on the mesh it gives off light, times the emission" }},
        .emission_mode = .{attr.Doc{ .text = "The picture times the emission colour, or the two added: the colour glowing where the picture is dark too" }},
        .alpha_scissor_threshold = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "Under this alpha nothing is drawn, with transparency at scissor" } },
        .uv_scale = .{ attr.Group{ .name = "Where the pictures lie" }, attr.Doc{ .text = "How many times the pictures are laid across" } },
        .uv_offset = .{attr.Doc{ .text = "How far the pictures are moved, in pictures" }},
        .texture_filter = .{attr.Doc{ .text = "How the pictures are read: smooth and sharp at a slant, texel by texel for pixel art, or as each picture says" }},
        .transparency = .{ attr.Group{ .name = "Drawing" }, attr.Doc{ .text = "Whether it is laid over what is behind it by its alpha, or cut where that is low" } },
        .cull = .{attr.Doc{ .text = "Which side of its triangles is not drawn" }},
        .unshaded = .{attr.Doc{ .text = "Drawn as its colour, with no light" }},
        .shader = .{ attr.Group{ .name = "Shader" }, attr.Doc{ .text = "A .shader3d file that says what the surface is; none draws it as these fields say" } },
    };

    pub fn colored(color: Color) Material3DData {
        return .{ .albedo_color = color };
    }
};

/// What the 3D layer is seen through: from its `Transform3D`, looking down
/// its `-z` with `+y` up. Of the cameras that draw no picture of their own,
/// the one that is `current` is looked through - or, with none, any.
pub const Camera3D = extern struct {
    /// `perspective`, far things smaller; or `orthogonal`, every distance the
    /// same size.
    projection: Projection = .perspective,
    /// From the bottom of the picture to the top, in radians: a perspective
    /// camera's.
    fov: f32 = std.math.degreesToRadians(75.0),
    /// From the bottom of the picture to the top, in world units: an
    /// orthogonal camera's.
    size: f32 = 1,
    /// Nothing nearer than `near` nor further than `far` is drawn. The
    /// further the near one is, the less two faces close together fight.
    near: f32 = 0.05,
    far: f32 = 4000,
    /// The one looked through. `App.makeCurrent3D` makes it so and the rest
    /// not.
    current: bool = false,
    /// The render layers it sees.
    cull_mask: u32 = 0xFFFF_FFFF,
    /// Render layers it does not see whose meshes still throw their
    /// shadows into its picture: a first-person camera's own body, on a
    /// layer its `cull_mask` leaves out so the camera inside the head does
    /// not see it, still casts its whole shadow. Only what `cull_mask` sees
    /// casts one where this is nought.
    shadow_layers: u32 = 0,
    /// The render layers it draws over everything else, after the rest and
    /// with a depth of their own: a first-person weapon, which then never
    /// sinks into a wall it is held against. What is on them - a mesh's own
    /// `layers`, or an `Appearance`'s `render_layers` over it - casts no
    /// shadow into the world.
    front_layers: u32 = 0,
    /// How far toward a light, in metres, what is on the front layers looks
    /// for its shadow: what is nearer it than this throws none on it. The
    /// body that holds a first-person weapon - a shadow of its own, around
    /// the camera - then does not darken the hands; a wall or a roof still
    /// does.
    front_shadow_reach: f32 = 0,
    /// The field of view what is on the front layers is drawn with, from
    /// the bottom of the picture to the top; nought for the camera's own.
    /// A first-person weapon is drawn narrower than the world, as games
    /// draw it: the arms holding it are seen no further back than the hands.
    front_fov: f32 = 0,

    /// How a camera sees: with what is further smaller, or everything its
    /// size.
    pub const Projection = enum(u8) {
        /// Further is smaller.
        perspective,
        /// Everything its size whatever how far: a plan, a map.
        orthogonal,
    };

    pub const reflect_name = "Camera3D";
    pub const reflect_fields = .{
        .fov = .{ attr.Angle{}, attr.Range{ .min = std.math.degreesToRadians(1.0), .max = std.math.degreesToRadians(179.0) }, attr.Doc{ .text = "From the bottom of the picture to the top: a perspective camera's" } },
        .size = .{ attr.Range{ .min = 0.001, .max = 10000 }, attr.Doc{ .text = "From the bottom of the picture to the top, in units: an orthogonal camera's" } },
        .near = .{ attr.Range{ .min = 0.001, .max = 10000 }, attr.Doc{ .text = "Nothing nearer is drawn" } },
        .far = .{ attr.Range{ .min = 0.01, .max = 1_000_000 }, attr.Doc{ .text = "Nothing further is drawn" } },
        .current = .{attr.Doc{ .text = "The one the screen is seen through" }},
        .cull_mask = .{ attr.Layers{ .names = .render_3d }, attr.Doc{ .text = "The render layers it sees" } },
        .shadow_layers = .{ attr.Layers{ .names = .render_3d }, attr.Doc{ .text = "Render layers it does not see whose shadows it still shows: a first-person body left out of the cull mask" } },
        .front_layers = .{ attr.Layers{ .names = .render_3d }, attr.Doc{ .text = "The render layers it draws over everything else, with a depth of their own: a first-person weapon" } },
        .front_shadow_reach = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0, .max = 10 }, attr.Doc{ .text = "How far toward a light what is on the front layers looks for its shadow: nothing nearer it - the body holding a first-person weapon - shadows it" } },
        .front_fov = .{ attr.Angle{}, attr.Range{ .min = 0, .max = std.math.degreesToRadians(179.0) }, attr.Doc{ .text = "The field of view what is on the front layers is drawn with; nought for the camera's own" } },
    };
};

/// Light from far away, all one way - the sun: along its `Transform3D`'s
/// `-z`. The first four found light the world.
///
/// With `shadow`, what it lights casts a shadow, up to `shadow_max_distance`
/// from the camera, fading out before it. The view is cut into
/// `shadow_cascades`, nearest smallest, so near shadows stay sharp.
pub const DirectionalLight3D = extern struct {
    color: Color = .white,
    /// How bright: one is the colour as it is.
    energy: f32 = 1,
    /// What of its light a `LightmapGI` bakes.
    bake: LightBake = .indirect,
    shadow: bool = false,
    shadow_bias: f32 = 1,
    shadow_normal_bias: f32 = 1.5,
    shadow_blur: f32 = 1,
    shadow_cascades: ShadowCascades = .four,
    shadow_max_distance: f32 = 100,
    /// How wide it looks across, in radians: a wider one's shadows soften
    /// the further they fall from what casts them. The sun is about half a
    /// degree; nought is a point.
    angular_size: f32 = 0,

    /// How much dust in the air it shows, a beam you can see with no fog
    /// volume: nought for none, and more the thicker. It darkens nothing
    /// behind it, as a fog volume does. See `render/froxel_fog.zig`.
    volumetric: f32 = 0,

    /// How many pictures the sun's shadow is split into, nearer to further:
    /// more is sharper near the camera, and costs more.
    pub const ShadowCascades = enum(u8) {
        one,
        two,
        four,

        pub fn count(self: ShadowCascades) u32 {
            return switch (self) {
                .one => 1,
                .two => 2,
                .four => 4,
            };
        }
    };

    pub const reflect_name = "DirectionalLight3D";
    pub const reflect_fields = .{
        .color = .{attr.Doc{ .text = "The light's colour" }},
        .energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright: one is the colour as it is" } },
        .bake = .{attr.Doc{ .text = bake_doc }},
        .shadow = .{ attr.Group{ .name = "Shadow" }, attr.Doc{ .text = "Whether what it lights casts a shadow" } },
        .shadow_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far the point a shadow is looked up for is moved toward the light, in the shadow's texels: more keeps a surface from shadowing itself, and moves the shadow off what casts it" } },
        .shadow_normal_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far it is moved out along its surface, in the shadow's texels: what keeps a slope from shadowing itself" } },
        .shadow_blur = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How soft the shadow's edge is: one is the project's shadow filter as it is, nought a hard edge" } },
        .shadow_cascades = .{attr.Doc{ .text = "How many pieces the view is cut into for its shadow, nearest smallest: more keeps near shadows sharper" }},
        .shadow_max_distance = .{ attr.Range{ .min = 0.1, .max = 100_000 }, attr.Doc{ .text = "How far from the camera there are shadows: they fade out before it" } },
        .angular_size = .{ attr.Angle{}, attr.Range{ .min = 0, .max = std.math.degreesToRadians(10.0) }, attr.Doc{ .text = "How wide it looks across: a wider one's shadows soften the further they fall from what casts them" } },
        .volumetric = .{ attr.Group{ .name = "Volumetric" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much dust in the air it shows, a beam you can see with no fog volume: nought for none, more the thicker" } },
    };
};

/// How a point or spot light's light falls off.
pub const Falloff = enum(u8) {
    /// To nothing at its range, along `attenuation`'s curve: one evenly; and
    /// toward the edge of a spot light's cone along `angle_attenuation`'s.
    range,
    /// With the distance to the power `attenuation` - one is a light that
    /// halves at twice the distance, two one that falls as light does in
    /// the world - counted from no nearer than its edge, half its `size`,
    /// and cut off smoothly toward its range; toward the edge of a spot light's cone, a rim that
    /// `angle_attenuation` narrows.
    distance,
};

/// Light from a point, every way: a bulb, a candle. It reaches `range` from
/// where its `Transform3D` is, and fades on the way. A mesh is lit by the
/// eight of these and of `SpotLight3D` nearest it that reach it. With a
/// `cookie` - a panorama, all the way round it - its light takes the
/// picture's colours: the middle of the picture along its `-z`, the top
/// toward its `+y`.
pub const PointLight3D = extern struct {
    color: Color = .white,
    /// How bright: one is the colour as it is, next to it.
    energy: f32 = 1,
    /// What of its light a `LightmapGI` bakes.
    bake: LightBake = .indirect,
    /// How far it reaches, in units: nothing further is lit by it.
    range: f32 = 5,
    /// How it fades toward `range`: one evenly, more sooner, less later -
    /// or, with `falloff` `.distance`, the power of the distance it falls
    /// with.
    attenuation: f32 = 1,
    /// How its light falls off: see `Falloff`.
    falloff: Falloff = .range,
    /// How much of its light a surface gives back as a gloss: one as the
    /// surface's roughness and metal say, nought none, more brighter.
    specular: f32 = 1,
    /// Whether it fades out as the camera moves away from it.
    distance_fade: bool = false,
    /// How far from the camera it starts to fade.
    distance_fade_begin: f32 = 40,
    /// How much further it takes to disappear.
    distance_fade_length: f32 = 10,
    /// Whether what it lights casts a shadow.
    shadow: bool = false,
    shadow_bias: f32 = 1,
    shadow_normal_bias: f32 = 1.5,
    shadow_blur: f32 = 1,
    /// How big it is, in units: a bigger one's shadows soften the further
    /// they fall from what casts them. Nought is a point.
    size: f32 = 0,
    cookie: assets.TextureHandle = .none,

    /// How much dust in the air it shows, a beam you can see with no fog
    /// volume: nought for none, and more the thicker. It darkens nothing
    /// behind it, as a fog volume does. See `render/froxel_fog.zig`.
    volumetric: f32 = 0,

    pub const reflect_name = "PointLight3D";
    pub const reflect_fields = .{
        .color = .{attr.Doc{ .text = "The light's colour" }},
        .energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright: one is the colour as it is, next to it" } },
        .bake = .{attr.Doc{ .text = bake_doc }},
        .range = .{ attr.Range{ .min = 0.01, .max = 4096 }, attr.Doc{ .text = "How far it reaches: nothing further is lit by it" } },
        .attenuation = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How it fades toward its range: one evenly, more sooner, less later; with distance falloff, the power of the distance it falls with: two as light falls in the world" } },
        .falloff = .{attr.Doc{ .text = "Range fades smoothly to nothing at its range; distance falls with the distance, as light does, cut off smoothly at its range" }},
        .specular = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much of its light a surface gives back as a gloss: one as the surface says, nought none" } },
        .distance_fade = .{ attr.Group{ .name = "Distance fade" }, attr.Doc{ .text = "Whether it fades out as the camera moves away from it" } },
        .distance_fade_begin = .{ attr.Range{ .min = 0, .max = 1_000_000 }, attr.Doc{ .text = "How far from the camera it starts to fade" } },
        .distance_fade_length = .{ attr.Range{ .min = 0.01, .max = 1_000_000 }, attr.Doc{ .text = "How much further it takes to disappear" } },
        .shadow = .{ attr.Group{ .name = "Shadow" }, attr.Doc{ .text = "Whether what it lights casts a shadow" } },
        .shadow_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far the point a shadow is looked up for is moved toward the light, in the shadow's texels: more keeps a surface from shadowing itself, and moves the shadow off what casts it" } },
        .shadow_normal_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far it is moved out along its surface, in the shadow's texels: what keeps a slope from shadowing itself" } },
        .shadow_blur = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How soft the shadow's edge is: one is the project's shadow filter as it is, nought a hard edge" } },
        .size = .{ attr.Range{ .min = 0, .max = 100 }, attr.Doc{ .text = "How big it is: a bigger one's shadows soften the further they fall from what casts them" } },
        .cookie = .{ attr.Group{ .name = "Cookie" }, attr.Doc{ .text = "A panorama it shines through, all the way round: its middle along the light's way, its top toward its up" } },
        .volumetric = .{ attr.Group{ .name = "Volumetric" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much dust in the air it shows, a beam you can see with no fog volume: nought for none, more the thicker" } },
    };
};

/// Light from a point, in a cone: a torch, a stage light. It shines along
/// its `Transform3D`'s `-z`, `angle` either side of it, and reaches `range`.
/// With a `cookie`, it shines through that picture: its light takes the
/// picture's colours across the cone, the picture's top toward its `+y`.
pub const SpotLight3D = extern struct {
    color: Color = .white,
    energy: f32 = 1,
    /// What of its light a `LightmapGI` bakes.
    bake: LightBake = .indirect,
    range: f32 = 5,
    attenuation: f32 = 1,
    /// How its light falls off, with distance and toward the edge of its
    /// cone: see `Falloff`.
    falloff: Falloff = .range,
    specular: f32 = 1,
    /// From the middle of the cone to its edge, in radians.
    angle: f32 = std.math.degreesToRadians(45.0),
    /// How it fades toward the edge of the cone: one evenly, more sooner -
    /// or, with `falloff` `.distance`, the power of how far from the edge.
    angle_attenuation: f32 = 1,
    distance_fade: bool = false,
    distance_fade_begin: f32 = 40,
    distance_fade_length: f32 = 10,
    shadow: bool = false,
    shadow_bias: f32 = 1,
    shadow_normal_bias: f32 = 1.5,
    shadow_blur: f32 = 1,
    size: f32 = 0,
    cookie: assets.TextureHandle = .none,

    /// How much dust in the air it shows, a beam you can see with no fog
    /// volume: nought for none, and more the thicker. It darkens nothing
    /// behind it, as a fog volume does. See `render/froxel_fog.zig`.
    volumetric: f32 = 0,

    pub const reflect_name = "SpotLight3D";
    pub const reflect_fields = .{
        .color = .{attr.Doc{ .text = "The light's colour" }},
        .energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright: one is the colour as it is, next to it" } },
        .bake = .{attr.Doc{ .text = bake_doc }},
        .range = .{ attr.Range{ .min = 0.01, .max = 4096 }, attr.Doc{ .text = "How far it reaches: nothing further is lit by it" } },
        .attenuation = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How it fades toward its range: one evenly, more sooner, less later; with distance falloff, the power of the distance it falls with: two as light falls in the world" } },
        .falloff = .{attr.Doc{ .text = "Range fades smoothly to nothing at its range; distance falls with the distance, as light does, cut off smoothly at its range" }},
        .specular = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much of its light a surface gives back as a gloss: one as the surface says, nought none" } },
        .angle = .{ attr.Angle{}, attr.Range{ .min = std.math.degreesToRadians(0.1), .max = std.math.degreesToRadians(89.9) }, attr.Doc{ .text = "From the middle of the cone to its edge" } },
        .angle_attenuation = .{ attr.Range{ .min = 0.01, .max = 16 }, attr.Doc{ .text = "How it fades toward the edge of the cone: one evenly, more sooner; with distance falloff, how narrow its soft rim is" } },
        .distance_fade = .{ attr.Group{ .name = "Distance fade" }, attr.Doc{ .text = "Whether it fades out as the camera moves away from it" } },
        .distance_fade_begin = .{ attr.Range{ .min = 0, .max = 1_000_000 }, attr.Doc{ .text = "How far from the camera it starts to fade" } },
        .distance_fade_length = .{ attr.Range{ .min = 0.01, .max = 1_000_000 }, attr.Doc{ .text = "How much further it takes to disappear" } },
        .shadow = .{ attr.Group{ .name = "Shadow" }, attr.Doc{ .text = "Whether what it lights casts a shadow" } },
        .shadow_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far the point a shadow is looked up for is moved toward the light, in the shadow's texels: more keeps a surface from shadowing itself, and moves the shadow off what casts it" } },
        .shadow_normal_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far it is moved out along its surface, in the shadow's texels: what keeps a slope from shadowing itself" } },
        .shadow_blur = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How soft the shadow's edge is: one is the project's shadow filter as it is, nought a hard edge" } },
        .size = .{ attr.Range{ .min = 0, .max = 100 }, attr.Doc{ .text = "How big it is: a bigger one's shadows soften the further they fall from what casts them" } },
        .cookie = .{ attr.Group{ .name = "Cookie" }, attr.Doc{ .text = "A picture it shines through: its light takes the picture's colours across its cone, the top toward its up" } },
        .volumetric = .{ attr.Group{ .name = "Volumetric" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much dust in the air it shows, a beam you can see with no fog volume: nought for none, more the thicker" } },
    };
};

/// Light from a rectangle, on one side of it: a ceiling panel, a window, a
/// screen. It faces along its `Transform3D`'s `-z`, `width` across its `+x`
/// and `height` up its `+y`, its scale counted in, and is what a surface sees
/// of it: every point of it lights what is in front of it, a gloss mirrors
/// the whole of it, and its shadows soften across each side by as much as
/// that side is long. It falls with the distance as light does, by itself.
/// With a `cookie`, the rectangle shows that picture, its top toward its
/// `+y`.
pub const AreaLight3D = extern struct {
    color: Color = .white,
    /// How bright: as a point light falling with the distance is of this
    /// energy, from afar, straight in front of it. A bigger rectangle of the
    /// same energy gives the same light, from more of it.
    energy: f32 = 1,
    /// What of its light a `LightmapGI` bakes.
    bake: LightBake = .indirect,
    /// How wide it is along its `+x`, in units.
    width: f32 = 1,
    /// How high it is along its `+y`, in units.
    height: f32 = 1,
    /// How far from its middle it reaches, in units: nothing further is lit
    /// by it, and it is cut off smoothly on the way.
    range: f32 = 10,
    /// How much of its light a surface gives back as a gloss: one as the
    /// surface's roughness and metal say, nought none, more brighter.
    specular: f32 = 1,
    distance_fade: bool = false,
    distance_fade_begin: f32 = 40,
    distance_fade_length: f32 = 10,
    shadow: bool = false,
    shadow_bias: f32 = 1,
    shadow_normal_bias: f32 = 1.5,
    shadow_blur: f32 = 1,
    cookie: assets.TextureHandle = .none,
    /// How much dust in the air it shows, a beam you can see with no fog
    /// volume: nought for none, and more the thicker. It darkens nothing
    /// behind it, as a fog volume does. See `render/froxel_fog.zig`.
    volumetric: f32 = 0,

    /// Half of it across and half of it up, in units, as its `scale` makes it.
    pub fn halves(self: AreaLight3D, scale: math.Vec3) [2]f32 {
        return .{ @max(self.width * @abs(scale.x), 0.01) * 0.5, @max(self.height * @abs(scale.y), 0.01) * 0.5 };
    }

    pub const reflect_name = "AreaLight3D";
    pub const reflect_fields = .{
        .color = .{attr.Doc{ .text = "The light's colour" }},
        .energy = .{ attr.Range{ .min = 0, .max = 1000 }, attr.Doc{ .text = "How bright: as a point light falling with the distance is of this energy, from afar, straight in front of it; a bigger rectangle of the same energy gives the same light, from more of it" } },
        .bake = .{attr.Doc{ .text = bake_doc }},
        .width = .{ attr.Range{ .min = 0.01, .max = 1000 }, attr.Doc{ .text = "How wide it is along its +x, in units" } },
        .height = .{ attr.Range{ .min = 0.01, .max = 1000 }, attr.Doc{ .text = "How high it is along its +y, in units" } },
        .range = .{ attr.Range{ .min = 0.01, .max = 4096 }, attr.Doc{ .text = "How far from its middle it reaches: nothing further is lit by it, and it is cut off smoothly on the way" } },
        .specular = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much of its light a surface gives back as a gloss: one as the surface says, nought none" } },
        .distance_fade = .{ attr.Group{ .name = "Distance fade" }, attr.Doc{ .text = "Whether it fades out as the camera moves away from it" } },
        .distance_fade_begin = .{ attr.Range{ .min = 0, .max = 1_000_000 }, attr.Doc{ .text = "How far from the camera it starts to fade" } },
        .distance_fade_length = .{ attr.Range{ .min = 0.01, .max = 1_000_000 }, attr.Doc{ .text = "How much further it takes to disappear" } },
        .shadow = .{ attr.Group{ .name = "Shadow" }, attr.Doc{ .text = "Whether what it lights casts a shadow: soft across each side of it by as much as that side is long" } },
        .shadow_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far the point a shadow is looked up for is moved toward the light, in the shadow's texels: more keeps a surface from shadowing itself, and moves the shadow off what casts it" } },
        .shadow_normal_bias = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How far it is moved out along its surface, in the shadow's texels: what keeps a slope from shadowing itself" } },
        .shadow_blur = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How soft the shadow's edge is: one is the project's shadow filter as it is, nought a hard edge" } },
        .cookie = .{ attr.Group{ .name = "Cookie" }, attr.Doc{ .text = "A picture the rectangle shows: its light takes the picture's colours across it, the top toward its up" } },
        .volumetric = .{ attr.Group{ .name = "Volumetric" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How much dust in the air it shows, a beam you can see with no fog volume: nought for none, more the thicker" } },
    };
};

const bake_doc = "What of its light a LightmapGI bakes: none, its light bounced, all of it - then it is not drawn over the lightmap - or, for the first sun, its shadow: the still meshes' from the lightmap, what moves from the probes, its live shadow cast by what moves alone";

/// The light from everywhere, baked once and read back: on the meshes that
/// never move (`MeshInstance3D.gi_mode` static), the light that falls on
/// them - the sky's, the environment's ambient light, and every light's
/// bounced off what it lights - held in a lightmap, a picture of their
/// lightmap UVs; on those that move, the light at a grid of probes round
/// them. Baked by an editor, or by `App.bakeLightmap`, into `data`; the
/// first one found with its data is the world's. With none, the world is
/// lit by the environment's ambient light.
pub const LightmapGI = extern struct {
    /// What was baked: a `.lightmap`.
    data: LightmapHandle = .none,
    /// What its light is multiplied by.
    energy: f32 = 1,
    /// How many texels a unit of surface has, across.
    texels_per_unit: f32 = 8,
    /// The most texels the lightmap is across.
    max_size: MaxSize = .x2048,
    /// How many times light bounces.
    bounces: u32 = 3,
    /// How many rays each texel sends: more is less grainy, and slower.
    quality: Quality = .medium,
    /// Whether what is baked is smoothed where few rays leave it grainy.
    denoise: bool = true,
    /// How far apart the probes are, in units.
    probe_spacing: f32 = 2,

    /// The most pixels a side a picture is kept at: larger ones are made
    /// smaller as they are read.
    pub const MaxSize = enum(u8) {
        x512,
        x1024,
        x2048,
        x4096,
        x8192,

        pub fn texels(self: MaxSize) u32 {
            return @as(u32, 512) << @intCast(@backingInt(self));
        }
    };

    pub const Quality = enum(u8) {
        low,
        medium,
        high,
        ultra,

        /// How many rays a texel sends for the light bounced to it.
        pub fn rays(self: Quality) u32 {
            const step: u5 = @intCast(@backingInt(self));
            return @as(u32, 16) << (2 * step);
        }
    };

    pub const reflect_name = "LightmapGI";
    pub const reflect_fields = .{
        .data = .{attr.Doc{ .text = "What was baked: a .lightmap" }},
        .energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "What the baked light is multiplied by" } },
        .texels_per_unit = .{ attr.Group{ .name = "Bake" }, attr.Range{ .min = 0.25, .max = 256 }, attr.Doc{ .text = "How many texels a unit of surface has, across" } },
        .max_size = .{attr.Doc{ .text = "The most texels the lightmap is across" }},
        .bounces = .{ attr.Range{ .min = 1, .max = 8 }, attr.Doc{ .text = "How many times light bounces" } },
        .quality = .{attr.Doc{ .text = "How many rays each texel sends: more is less grainy, and slower" }},
        .denoise = .{attr.Doc{ .text = "Whether what is baked is smoothed where few rays leave it grainy" }},
        .probe_spacing = .{ attr.Range{ .min = 0.25, .max = 64 }, attr.Doc{ .text = "How far apart the probes that light what moves are" } },
    };
};

/// The light from everywhere at every pixel inside a box of the world,
/// beside a `Transform3D`: a grid of probes over the box, each holding how
/// lit a surface facing any way is there, eight read round each pixel -
/// only those that see it, so a room takes none of the street's light
/// through its wall. Baked with the world's `LightmapGI`; `realtime` it is
/// lit again every frame from what its probes' rays met at the bake, as
/// the lights are now - a lamp put out, a sun dimmed - bouncing frame
/// after frame. Its box is along the world's axes. See
/// `render/probe_volumes.zig`.
pub const ProbeVolume3D = extern struct {
    /// Half its box's size along the world's axes, in metres, before its
    /// transform's scale.
    extents: math.Vec3 = .init(8, 3, 8),
    /// How far apart its probes are, in metres.
    spacing: f32 = 1.5,
    /// How many rays each probe sends at the bake: more see smaller things
    /// and leak less, for a longer bake, a larger lightmap file and, realtime,
    /// a dearer relight each frame. Baked again to change.
    quality: Quality = .medium,
    /// Its light as baked, or lit again as the game goes.
    mode: Mode = .baked,
    /// What its light is multiplied by.
    intensity: f32 = 1,
    /// Realtime: how much of the last frame's light each frame keeps - more
    /// is smoother, and slower to follow a light switched.
    hysteresis: f32 = 0.85,
    /// Realtime: whether light bounces on from what it lit, frame after frame.
    bounce: bool = true,

    pub const Quality = enum(u8) {
        low,
        medium,
        high,

        /// How many rays a probe sends.
        pub fn rays(self: Quality) u32 {
            return switch (self) {
                .low => 32,
                .medium => 64,
                .high => 128,
            };
        }
    };

    pub const Mode = enum(u8) {
        /// Its light as the bake found it: what moves and what has no
        /// lightmap UVs read it; the lightmap is read where there is one.
        baked,
        /// Lit again every frame, as the lights are now: everything inside
        /// reads it, the still meshes too, over the lightmap.
        realtime,
    };

    pub const reflect_name = "ProbeVolume3D";
    pub const reflect_fields = .{
        .extents = .{ attr.Unit{ .text = "m" }, attr.Doc{ .text = "Half its box's size along the world's axes" } },
        .spacing = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0.25, .max = 16 }, attr.Doc{ .text = "How far apart its probes are" } },
        .quality = .{attr.Doc{ .text = "How many rays each probe sends at the bake - 32, 64 or 128: more see smaller things and leak less, for a longer bake and a dearer realtime relight. Baked again to change" }},
        .mode = .{attr.Doc{ .text = "Its light as baked, or lit again every frame as the lights are now" }},
        .intensity = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "What its light is multiplied by" } },
        .hysteresis = .{ attr.Group{ .name = "Realtime" }, attr.Range{ .min = 0, .max = 0.99 }, attr.Doc{ .text = "How much of the last frame's light each frame keeps: smoother, slower" } },
        .bounce = .{attr.Doc{ .text = "Whether light bounces on from what it lit, frame after frame" }},
    };
};

/// What smooth surfaces reflect, in a box of the world beside a
/// `Transform3D`: the world seen all round from its middle, laid onto every
/// surface inside - a room's walls in its polished floor, the street in a
/// car's paint. Captured once the world is there, or over and over; read
/// by each surface it holds, rougher ones seeing it blurred, and bent to its
/// box so a room's reflections stand where its walls are. Its box is along
/// the world's axes, whatever its turn. See `render/reflection_probes.zig`.
pub const ReflectionProbe3D = extern struct {
    /// Half its box's size along the world's axes, in metres, before its
    /// transform's scale: the surfaces inside take its reflections.
    extents: math.Vec3 = .init(5, 3, 5),
    /// Where it sees the world from, from its middle: a point clear of
    /// anything, at a person's eye in a room.
    capture_offset: math.Vec3 = .zero,
    /// Whether a reflected ray is followed to its box's side and looked up
    /// from where it saw: right for a room, whose walls are its box.
    box_projection: bool = true,
    /// How far in from its sides its reflections fade in, in metres: a
    /// probe's reflections blend into the next one's where boxes overlap.
    blend_distance: f32 = 1,
    /// What its reflections are multiplied by.
    intensity: f32 = 1,
    /// Where boxes overlap, the higher is taken first; the smaller box of
    /// two the same.
    priority: i32 = 0,
    /// When it is captured.
    update: Update = .once,
    /// Whether the lights' live shadows are drawn into what it captures: off
    /// is quicker, and right where the lightmap holds the shadows.
    shadows: bool = true,
    /// The render layers it sees.
    cull_mask: u32 = 1,
    /// The nearest and furthest it sees, in metres.
    near: f32 = 0.1,
    far: f32 = 300,

    pub const Update = enum(u8) {
        /// Once the world is in, and when `App.captureReflectionProbes`
        /// asks: light that does not change.
        once,
        /// Over and over, a face a frame between the realtime probes.
        realtime,
    };

    pub const reflect_name = "ReflectionProbe3D";
    pub const reflect_fields = .{
        .extents = .{ attr.Unit{ .text = "m" }, attr.Doc{ .text = "Half its box's size along the world's axes: the surfaces inside take its reflections" } },
        .capture_offset = .{ attr.Unit{ .text = "m" }, attr.Doc{ .text = "Where it sees the world from, from its middle: a point clear of anything" } },
        .box_projection = .{attr.Doc{ .text = "Whether reflections are bent to its box, so a room's stand where its walls are" }},
        .blend_distance = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0, .max = 50 }, attr.Doc{ .text = "How far in from its sides its reflections fade in" } },
        .intensity = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "What its reflections are multiplied by" } },
        .priority = .{attr.Doc{ .text = "Where boxes overlap, the higher is taken first" }},
        .update = .{attr.Doc{ .text = "Once, when the world is in, or over and over, a face a frame" }},
        .shadows = .{attr.Doc{ .text = "Whether the lights' live shadows are drawn into what it captures" }},
        .cull_mask = .{attr.Doc{ .text = "The render layers it sees" }},
        .near = .{ attr.Group{ .name = "Capture" }, attr.Unit{ .text = "m" }, attr.Range{ .min = 0.01, .max = 10 }, attr.Doc{ .text = "The nearest it sees" } },
        .far = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 1, .max = 10000 }, attr.Doc{ .text = "The furthest it sees" } },
    };
};

/// A box - or a ball - of fog in the 3D world, beside a `Transform3D`: mist
/// in a room, smoke down a corridor, haze over water. What is seen through
/// it fades into its colour, more the more of it is in the way; its edges
/// are soft, and with noise it hangs in clumps that drift with its wind.
/// One that scatters is lit by the suns where they reach it: light shafts.
/// Only a surface is seen through it - the empty background is not - and
/// the eight nearest the camera are drawn. See `render/fog_volumes.zig`.
pub const FogVolume = extern struct {
    /// Its whole size along its own axes, in metres, before its transform's
    /// scale.
    size: math.Vec3 = .init(4, 2, 4),
    /// A box, or a ball inside that box.
    shape: Shape = .box,
    /// How thick it is: how much of what is behind it a metre of it hides.
    density: f32 = 0.5,
    /// How much of each colour of the light reaching it the fog throws back:
    /// lit by the light from everywhere, and the suns' and lamps' where it
    /// scatters, it is never brighter than the light that is there. Black
    /// smoke only hides what is behind it.
    color: Color = .{ .r = 0.75, .g = 0.78, .b = 0.82, .a = 1 },
    /// The light it gives off of its own, lit or not: a glowing gas. Black
    /// for none.
    emission: Color = .black,
    /// How far in from its sides it thickens to the whole of it, as a part of
    /// its half size: nought for a hard edge.
    edge_fade: f32 = 0.25,
    /// How big its clumps are, in metres; nought for none.
    noise_scale: f32 = 1.5,
    /// How much it thins between its clumps: nought for even fog, one for
    /// clumps with gaps between them.
    noise_strength: f32 = 0,
    /// Which way its clumps drift, and how fast, in metres a second.
    wind: math.Vec3 = .zero,
    /// How much of the suns' and the lamps' light it throws back, in its
    /// colour, where their shadows let them reach it - the shafts under a
    /// skylight, dust in a beam through a window, a lamp's glow in mist -
    /// brighter looking toward the light. Nought, only the light from
    /// everywhere lights it.
    scattering: f32 = 1,

    pub const Shape = enum(u8) { box, ellipsoid };

    pub const reflect_name = "FogVolume";
    pub const reflect_fields = .{
        .size = .{attr.Unit{ .text = "m" }},
        .density = .{attr.Range{ .min = 0, .max = 16 }},
        .edge_fade = .{attr.Range{ .min = 0, .max = 1 }},
        .noise_scale = .{ attr.Group{ .name = "Noise" }, attr.Unit{ .text = "m" }, attr.Range{ .min = 0, .max = 100 } },
        .noise_strength = .{attr.Range{ .min = 0, .max = 1 }},
        .wind = .{attr.Unit{ .text = "m/s" }},
        .color = .{attr.Doc{ .text = "How much of each colour of the light reaching it the fog throws back: never brighter than the light there, and black smoke only hides" }},
        .emission = .{ attr.Group{ .name = "Light" }, attr.Doc{ .text = "The light it gives off of its own, lit or not: a glowing gas. Black for none" } },
        .scattering = .{ attr.Range{ .min = 0, .max = 8 }, attr.Doc{ .text = "How much of the suns' and lamps' light it throws back, in its colour, where they reach it: shafts through windows" } },
    };
};

/// A picture laid onto whatever is inside a box in the 3D world, beside a
/// `Transform3D`: a bullet's hole in a wall, a scorch on a floor, a painted
/// line. It is shone along the box's own `-z`, its top the box's `y`, onto
/// every lit surface inside - bending over a corner as the surface does -
/// and replaces the surface's colour there by its picture's alpha. The
/// forty-eight nearest the camera are drawn, and sixteen different pictures
/// at once, the lights' cookies among them. With a `lifetime` it fades and
/// is despawned when its time is up. See `render/decals.zig`.
pub const Decal = extern struct {
    /// The picture laid on, by its alpha. None is a soft round dot of its
    /// colour.
    texture: assets.TextureHandle = .none,
    /// The box's whole size along its own axes, in metres, before its
    /// transform's scale: how wide and tall the picture is, and how deep
    /// into what it is laid on it reaches.
    size: math.Vec3 = .init(1, 1, 0.5),
    /// Multiplied into the picture; its alpha is how much of the surface
    /// it covers.
    color: Color = .white,
    /// How long it lasts, in seconds: nought for ever.
    lifetime: f32 = 0,
    /// Over how many of its last seconds it fades away.
    fade: f32 = 1,
    /// How long it has been there, in seconds: counted for one with a
    /// `lifetime`.
    age: f32 = 0,

    pub const reflect_name = "Decal";
    pub const reflect_fields = .{
        .texture = .{attr.Doc{ .text = "The picture laid on, by its alpha; none is a soft round dot" }},
        .size = .{ attr.Unit{ .text = "m" }, attr.Doc{ .text = "The box's width, height and depth: what is inside takes the picture" } },
        .color = .{attr.Doc{ .text = "Multiplied into the picture; its alpha is how much it covers" }},
        .lifetime = .{ attr.Group{ .name = "Lifetime" }, attr.Unit{ .text = "s" }, attr.Range{ .min = 0, .max = 3600 }, attr.Doc{ .text = "How long it lasts before it is despawned; nought for ever" } },
        .fade = .{ attr.Unit{ .text = "s" }, attr.Range{ .min = 0, .max = 60 }, attr.Doc{ .text = "Over how many of its last seconds it fades away" } },
        .age = .{ attr.Unit{ .text = "s" }, attr.Doc{ .text = "How long it has been there, counted for one with a lifetime" } },
    };
};

/// How a picture in the 3D world faces: turned as its entity is, always at
/// the camera, or at the camera turning only about its up - a tree, a lamp
/// post, what stands upright.
pub const Billboard = enum(u8) { disabled, enabled, y_only };

/// A picture in the 3D world, beside a `Transform3D`: a sign, a poster, a
/// flat tree, a glow. Its texels are `pixel_size` metres each; its pivot
/// sits on its transform. With a `ViewTexture` beside it, it shows what a
/// `RenderView` draws - a monitor showing a security camera's picture. It
/// is not lit, but it is in the fog; see-through, it is drawn with the
/// other see-through surfaces, the furthest first. See
/// `render/billboards.zig`.
pub const Sprite3D = extern struct {
    /// The picture it shows.
    texture: assets.TextureHandle = .none,
    /// A colour the picture is multiplied by.
    tint: Color = .white,
    /// Which part of the texture it shows, from nought to one each way.
    region: Region = .full,
    /// How many frames the region holds across, for a sheet of them.
    frames_across: u16 = 1,
    /// How many frames the region holds down.
    frames_down: u16 = 1,
    /// Which frame shows, counted across from the top left.
    frame: u32 = 0,
    /// How big one of its texels is in the world, in metres.
    pixel_size: f32 = 0.01,
    /// Which point of it sits on the transform across, from nought at its
    /// left to one at its right: its middle by default.
    pivot_x: f32 = 0.5,
    /// Which point of it sits on the transform down, from nought at its top
    /// to one at its bottom.
    pivot_y: f32 = 0.5,
    /// Mirrored left to right.
    flip_h: bool = false,
    /// Mirrored top to bottom.
    flip_v: bool = false,
    /// Whether it faces the camera, rather than the way it is turned.
    billboard: Billboard = .disabled,
    /// How it goes onto what is behind it: mixed by its alpha, added for a
    /// glow, taken away, or multiplied.
    blend: Blend = .alpha,
    /// Texels whose alpha is below this are not drawn at all, and the rest
    /// hide what is behind them as a solid surface does; nought draws every
    /// texel see-through.
    alpha_cut: f32 = 0,
    /// Both its sides shown; off, only its front, which its `+z` faces.
    double_sided: bool = true,
    /// Drawn over everything, whatever is in front of it.
    no_depth_test: bool = false,
    /// The render layers it is on: a camera whose `cull_mask` has none of
    /// them does not see it.
    layers: u32 = 1,

    pub const Blend = enum(u8) { alpha, additive, subtractive, multiply };

    pub const reflect_name = "Sprite3D";
    pub const reflect_fields = .{
        .frames_across = .{ attr.Group{ .name = "Frames" }, attr.Range{ .min = 1, .max = 256 } },
        .frames_down = .{attr.Range{ .min = 1, .max = 256 }},
        .pixel_size = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0.0001, .max = 128 } },
        .pivot_x = .{attr.Range{ .min = 0, .max = 1 }},
        .pivot_y = .{attr.Range{ .min = 0, .max = 1 }},
        .alpha_cut = .{ attr.Group{ .name = "Drawing" }, attr.Range{ .min = 0, .max = 1 } },
        .layers = .{attr.Layers{ .names = .render_3d }},
    };
};

/// Words in the 3D world, beside a `Transform3D`: a sign over a door, a
/// name over a head, a number on a wall. Laid out as a `Text2D`'s are - its
/// font, size, wrapping and outline - each of the font's pixels
/// `pixel_size` metres; its pivot sits on its transform. Its words are the
/// app's, as a label's are: see `component_texts.zig`. Not lit, but in the
/// fog. See `render/billboards.zig`.
pub const Label3D = extern struct {
    /// The font it is set in: the first one loaded for none.
    font: assets.FontHandle = .none,
    /// How big its letters are drawn into the font's atlas, in pixels: more
    /// is sharper close up.
    size: f32 = 32,
    /// How big one of those pixels is in the world, in metres.
    pixel_size: f32 = 0.005,
    /// The colour of the letters.
    color: Color = .white,
    /// How the lines line up with each other.
    alignment: Alignment = .center,
    /// Lines this many times the font's own height apart.
    line_spacing: f32 = 1,
    /// Lines broken between words to fit this many pixels; nought only
    /// where the words break.
    wrap_width: f32 = 0,
    /// How far an outline reaches out from the letters, in the same pixels;
    /// nought for none.
    outline_size: f32 = 0,
    /// The colour of the outline.
    outline_color: Color = .black,
    /// Whether `{color=red|...}`, `{b|...}` and the other tags are read.
    markup: bool = false,
    /// Which point of the words sits on the transform across, from nought
    /// at their left to one at their right: their middle by default.
    pivot_x: f32 = 0.5,
    /// Which point of the words sits on the transform down, from nought at
    /// their top to one at their bottom.
    pivot_y: f32 = 0.5,
    /// Whether it faces the camera, rather than the way it is turned.
    billboard: Billboard = .disabled,
    /// Both its sides shown; off, only its front, which its `+z` faces.
    double_sided: bool = true,
    /// Drawn over everything, whatever is in front of it.
    no_depth_test: bool = false,
    /// The render layers it is on: a camera whose `cull_mask` has none of
    /// them does not see it.
    layers: u32 = 1,

    pub const Alignment = enum(u8) { left, center, right };

    pub const reflect_name = "Label3D";
    pub const reflect_attributes = .{attr.Text{ .name = "text", .multiline = true, .doc = "The words it shows." }};
    pub const reflect_fields = .{
        .size = .{ attr.Unit{ .text = "px" }, attr.Range{ .min = 1, .max = 256 } },
        .pixel_size = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0.0001, .max = 16 } },
        .wrap_width = .{attr.Unit{ .text = "px" }},
        .outline_size = .{ attr.Group{ .name = "Outline" }, attr.Unit{ .text = "px" } },
        .pivot_x = .{ attr.Group{ .name = "Placing" }, attr.Range{ .min = 0, .max = 1 } },
        .pivot_y = .{attr.Range{ .min = 0, .max = 1 }},
        .layers = .{attr.Layers{ .names = .render_3d }},
    };
};

/// Everything under it is a 3D world of its own: a minigame on a screen in
/// the game, a room seen through a window that is somewhere else. Only a
/// `Camera3D` under it sees it - one with a `RenderView`, whose picture a
/// sprite or a control shows - and only its own lights, `Environment` and
/// fog light it; the screen's camera, and every camera outside it, does
/// not see it. Its physics, its sounds and its scripts are the game's, as
/// any entity's are.
pub const World3D = extern struct {

    pub const reflect_name = "World3D";
};

/// Beside a `World3D`: what is under it is the land round the level, made
/// small, and drawn behind the main world as if it were as large as it
/// stands for - a 3D skybox, as Counter-Strike's maps have. See
/// `render/skyboxes.zig`.
pub const SkyBox3D = extern struct {
    /// How many metres of the main world one of the skybox stands for.
    scale: f32 = 16,
    /// Where in the skybox, in its own space, the main world's origin is:
    /// where a camera at the main world's origin sees it from.
    origin: math.Vec3 = .zero,
    /// How near and how far the skybox's camera sees, in the skybox's own
    /// metres.
    near: f32 = 0.1,
    far: f32 = 2000,

    pub const reflect_name = "SkyBox3D";
    pub const reflect_fields = .{
        .scale = .{ attr.Range{ .min = 0.001, .max = 1000 }, attr.Doc{ .text = "How many metres of the main world one of the skybox stands for" } },
        .origin = .{ attr.Unit{ .text = "m" }, attr.Doc{ .text = "Where in the skybox the main world's origin is seen from" } },
        .near = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 0.0001, .max = 1000 }, attr.Doc{ .text = "How near the skybox's camera sees, in its own metres" } },
        .far = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 1, .max = 1000000 }, attr.Doc{ .text = "How far the skybox's camera sees, in its own metres" } },
    };
};

/// A sky worked out as it is drawn, behind the 3D world of its own: the air
/// lit by the world's first `DirectionalLight3D` - blue overhead, paler
/// toward the horizon, red as the sun sets - the sun's disc, and clouds of
/// volume, lit through by the sun, drifting on the wind and throwing their
/// shadows on the world below. The first one found is drawn, in place of
/// the `Environment`'s background, and sheds the light from everywhere. See
/// `render/sky.zig`.
pub const Sky3D = extern struct {
    /// How bright the air is: one is a clear day's.
    energy: f32 = 1,
    /// How much the air scatters blue: more is a deeper blue overhead and a
    /// redder sunset.
    rayleigh: f32 = 1,
    /// Dust and water in the air: more is paler, with a wider glow round the
    /// sun.
    haze: f32 = 1,
    /// What is seen under the horizon, lit by the sun and the sky.
    ground_color: Color = .{ .r = 0.42, .g = 0.38, .b = 0.33, .a = 1 },
    /// How wide the sun's disc looks across, in radians.
    sun_size: f32 = 0.02,
    /// How bright the disc is, against the light the sun gives.
    sun_brightness: f32 = 40,
    /// Redden the sun's light by the air it comes through when it is low,
    /// on the clouds and on the world. Off, the light keeps the colour it
    /// was given, and the air is lit as by a white sun as bright: a warm
    /// light set by hand leaves the sky blue.
    tint_sun: bool = true,
    /// The light from everywhere taken from the sky, times this, in place of
    /// the `Environment`'s; nought leaves the Environment's.
    ambient_energy: f32 = 1,
    /// A moon opposite the sun: once the sun has set, it lights the clouds
    /// and the world in its place, with a bluish light.
    moon: bool = true,
    /// How wide its disc looks across, in radians.
    moon_size: f32 = 0.03,
    /// How bright its light is, against a sun of one.
    moon_energy: f32 = 0.12,
    /// How bright the stars and the galaxy's band are at night; nought
    /// for none.
    stars: f32 = 1,
    /// The night sky's own glow, times `night_energy`.
    night_color: Color = .{ .r = 0.1, .g = 0.13, .b = 0.22, .a = 1 },
    night_energy: f32 = 1,
    clouds: bool = true,
    /// How much of the sky the clouds cover, nought to one.
    cloud_coverage: f32 = 0.45,
    /// How thick they are: more is darker underneath, and less is seen
    /// through.
    cloud_density: f32 = 1,
    /// The heights their layer is between, in metres.
    cloud_bottom: f32 = 1200,
    cloud_top: f32 = 2800,
    /// About how wide a large cloud is, in metres.
    cloud_size: f32 = 2500,
    /// How fast, in metres a second, and which way the wind takes them.
    wind_speed: f32 = 8,
    wind_direction: f32 = 0,
    /// How dark their shadows on the world are, nought to one.
    cloud_shadows: f32 = 0.8,
    /// How far clouds are seen, in metres.
    cloud_distance: f32 = 40000,
    /// How finely they are worked out: finer is smoother, and costs more.
    cloud_quality: CloudQuality = .medium,

    /// How finely the sky's clouds are drawn: finer costs more.
    pub const CloudQuality = enum(u8) {
        /// A third of the frame a side, 24 steps a ray.
        low,
        /// Half the frame a side, 40 steps.
        medium,
        /// Half the frame a side, 64 steps.
        high,
    };

    pub const reflect_name = "Sky3D";
    pub const reflect_fields = .{
        .energy = .{ attr.Group{ .name = "Air" }, attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright the air is: one is a clear day's" } },
        .rayleigh = .{ attr.Range{ .min = 0, .max = 8 }, attr.Doc{ .text = "How much the air scatters blue: more is a deeper blue and a redder sunset" } },
        .haze = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "Dust and water in the air: more is paler, with a wider glow round the sun" } },
        .ground_color = .{attr.Doc{ .text = "What is seen under the horizon, lit by the sun and the sky" }},
        .sun_size = .{ attr.Group{ .name = "Sun" }, attr.Angle{}, attr.Range{ .min = 0, .max = 0.5 }, attr.Doc{ .text = "How wide the sun's disc looks across" } },
        .sun_brightness = .{ attr.Range{ .min = 0, .max = 1000 }, attr.Doc{ .text = "How bright the disc is, against the light the sun gives" } },
        .tint_sun = .{attr.Doc{ .text = "Redden the sun's light by the air it comes through when it is low" }},
        .ambient_energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "The light from everywhere taken from the sky, times this; nought leaves the Environment's" } },
        .moon = .{ attr.Group{ .name = "Night" }, attr.Doc{ .text = "A moon opposite the sun, lighting the clouds and the world once the sun has set" } },
        .moon_size = .{ attr.Angle{}, attr.Range{ .min = 0, .max = 0.5 }, attr.Doc{ .text = "How wide the moon's disc looks across" } },
        .moon_energy = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How bright the moon's light is, against a sun of one" } },
        .stars = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright the stars and the galaxy's band are at night" } },
        .night_color = .{attr.Doc{ .text = "The night sky's own glow" }},
        .night_energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright the night sky's glow is" } },
        .clouds = .{ attr.Group{ .name = "Clouds" }, attr.Doc{ .text = "Clouds of volume, lit through by the sun, throwing shadows on the world" } },
        .cloud_coverage = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the sky the clouds cover" } },
        .cloud_density = .{ attr.Range{ .min = 0, .max = 8 }, attr.Doc{ .text = "How thick they are: more is darker underneath" } },
        .cloud_bottom = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = -10000, .max = 100000 }, attr.Doc{ .text = "The height their layer starts at" } },
        .cloud_top = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = -10000, .max = 100000 }, attr.Doc{ .text = "The height their layer ends at" } },
        .cloud_size = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 1, .max = 100000 }, attr.Doc{ .text = "About how wide a large cloud is" } },
        .wind_speed = .{ attr.Unit{ .text = "m/s" }, attr.Range{ .min = 0, .max = 200 }, attr.Doc{ .text = "How fast the wind takes them" } },
        .wind_direction = .{ attr.Angle{}, attr.Doc{ .text = "Which way the wind takes them, round the up axis from +x" } },
        .cloud_shadows = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How dark their shadows on the world are" } },
        .cloud_distance = .{ attr.Unit{ .text = "m" }, attr.Range{ .min = 100, .max = 1000000 }, attr.Doc{ .text = "How far clouds are seen" } },
        .cloud_quality = .{attr.Doc{ .text = "How finely they are worked out: finer is smoother, and costs more" }},
    };
};

/// What surrounds the 3D world: the colour behind it, the light that comes
/// from everywhere, fog, glow round what is bright, and how the light
/// worked out is turned into a picture. The first one found is the world's;
/// with none, the project's clear colour is behind it, a little grey light
/// comes from everywhere, and light is shown as it is.
pub const Environment = extern struct {
    background: Background = .clear_color,
    background_color: Color = .{ .r = 0.3, .g = 0.3, .b = 0.3, .a = 1 },
    /// Light from everywhere, times `ambient_energy`: what a shadow is lit
    /// by.
    ambient_color: Color = .white,
    ambient_energy: f32 = 0.25,
    /// How light brighter than white is brought into the picture.
    tonemap: Tonemap = .linear,
    /// Every light times this before it is toned: more is brighter.
    exposure: f32 = 1,
    /// The brightness that comes out white, with Reinhard and filmic.
    white: f32 = 1,
    /// Fog, thicker the further, and below `fog_height` the deeper.
    fog: bool = false,
    fog_color: Color = .{ .r = 0.6, .g = 0.65, .b = 0.72, .a = 1 },
    /// How much of the way a unit of fog hides.
    fog_density: f32 = 0.02,
    /// Below this height the fog thickens, by `fog_height_density` a unit
    /// down; nought for none.
    fog_height: f32 = 0,
    fog_height_density: f32 = 0,
    /// Glow round what is brighter than `glow_threshold`, spread out and
    /// added back, `glow_intensity` of it: bloom.
    glow: bool = false,
    glow_threshold: f32 = 1,
    glow_intensity: f32 = 0.8,
    /// How far it spreads: one is the whole of it, less keeps it close.
    glow_spread: f32 = 1,
    /// Ambient occlusion from the screen: the light from everywhere kept
    /// out of corners, creases and the space under and between things, up
    /// to `ssao_radius` metres from what hides it.
    ssao: bool = false,
    ssao_radius: f32 = 0.6,
    ssao_intensity: f32 = 1,
    /// How much of it darkens the light from the lights too, not only the
    /// light from everywhere: nought is none, as a real corner is lit; more
    /// for a scene lit by its lamps alone, which has little else to darken.
    ssao_light_affect: f32 = 0,
    /// Reflections from the screen on smooth surfaces: what is on the
    /// screen seen in them, up to `ssr_distance` metres away.
    ssr: bool = false,
    ssr_intensity: f32 = 1,
    ssr_distance: f32 = 30,
    /// Rays of the sun through what stands before it.
    sun_shafts: bool = false,
    sun_shafts_intensity: f32 = 0.6,
    /// The first sun's light in the air, and the air's shadows: shafts of
    /// it through a window, a door or the gaps of a roof, seen from any
    /// side. `god_rays_density` is how thick the air is, a metre.
    god_rays: bool = false,
    god_rays_density: f32 = 0.015,
    god_rays_intensity: f32 = 1,
    /// The glare a camera's lens makes of the sun in view: a halo, a streak
    /// and ghosts across the picture.
    lens_flare: bool = false,
    lens_flare_intensity: f32 = 0.5,
    /// The picture graded after it is toned: how colourful, how
    /// contrasting, warmer or cooler, darker toward its corners, and
    /// sharper.
    saturation: f32 = 1,
    contrast: f32 = 1,
    temperature: f32 = 0,
    vignette: f32 = 0,
    sharpen: f32 = 0,
    /// A wide lens: the middle of the picture larger and its edges bent, the
    /// corners staying where they are. Nought is none; a pointer still points
    /// at what is drawn under it.
    lens_distortion: f32 = 0,
    /// The colours falling apart toward the picture's edges, as a cheap lens
    /// lets them.
    chromatic_aberration: f32 = 0,
    /// A film's grain over the finished picture, different each frame.
    film_grain: f32 = 0,
    /// What the dark and the bright of the toned picture are multiplied by:
    /// the colour of its shadows and of its lights. White changes nothing.
    shadow_tint: Color = .white,
    highlight_tint: Color = .white,

    /// What is behind everything: the project's clear colour, or one of the
    /// environment's own.
    pub const Background = enum(u8) {
        /// The project's clear colour.
        clear_color,
        /// `background_color`.
        color,
    };

    /// How light brighter than white is brought into what a screen shows.
    pub const Tonemap = enum(u8) {
        /// As it is, brighter than white cut off.
        linear,
        /// Bright light brought down gently, never quite white.
        reinhard,
        /// As film takes light: a soft toe and shoulder.
        filmic,
        /// The film industry's curve: rich and contrasting.
        aces,
        /// AgX, Blender's own: colours kept from clipping, a saturated light
        /// paling toward white as it brightens - what a scene lit in Blender
        /// was looked at through.
        agx,
    };

    pub const reflect_name = "Environment";
    pub const reflect_fields = .{
        .background = .{attr.Doc{ .text = "What is behind the 3D world: the project's clear colour, or the colour below" }},
        .background_color = .{attr.Doc{ .text = "Behind the 3D world, with the background at colour" }},
        .ambient_color = .{ attr.Group{ .name = "Ambient light" }, attr.Doc{ .text = "Light from everywhere: what a shadow is lit by" } },
        .ambient_energy = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "How bright the light from everywhere is" } },
        .tonemap = .{ attr.Group{ .name = "Tonemap" }, attr.Doc{ .text = "How light brighter than white is brought into the picture" } },
        .exposure = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "Every light times this before it is toned" } },
        .white = .{ attr.Range{ .min = 0.1, .max = 16 }, attr.Doc{ .text = "The brightness that comes out white, with Reinhard and filmic" } },
        .fog = .{ attr.Group{ .name = "Fog" }, attr.Doc{ .text = "Fog, thicker the further, and below its height the deeper" } },
        .fog_color = .{attr.Doc{ .text = "The fog's colour" }},
        .fog_density = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the way a unit of fog hides" } },
        .fog_height = .{attr.Doc{ .text = "Below this height the fog thickens" }},
        .fog_height_density = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How much thicker a unit further down: nought for no fog by height" } },
        .glow = .{ attr.Group{ .name = "Glow" }, attr.Doc{ .text = "Glow round what is brighter than the threshold" } },
        .glow_threshold = .{ attr.Range{ .min = 0, .max = 16 }, attr.Doc{ .text = "Light brighter than this glows" } },
        .glow_intensity = .{ attr.Range{ .min = 0, .max = 8 }, attr.Doc{ .text = "How much of the glow is added back" } },
        .glow_spread = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How far it spreads: one is the whole of it, less keeps it close" } },
        .ssao = .{ attr.Group{ .name = "Screen effects" }, attr.Label{ .text = "SSAO" }, attr.Doc{ .text = "Ambient occlusion from the screen: the light from everywhere kept out of corners and creases" } },
        .ssao_radius = .{ attr.Label{ .text = "SSAO radius" }, attr.Unit{ .text = "m" }, attr.Range{ .min = 0.05, .max = 8 }, attr.Doc{ .text = "How far from what hides it a surface is darkened" } },
        .ssao_intensity = .{ attr.Label{ .text = "SSAO intensity" }, attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How dark the occlusion is" } },
        .ssao_light_affect = .{ attr.Label{ .text = "SSAO light affect" }, attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much of the occlusion darkens the lights' own light too: nought for the light from everywhere alone, more for a scene lit by its lamps alone" } },
        .ssr = .{ attr.Label{ .text = "SSR" }, attr.Doc{ .text = "Reflections from the screen on smooth surfaces" } },
        .ssr_intensity = .{ attr.Label{ .text = "SSR intensity" }, attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How strong the reflections are" } },
        .ssr_distance = .{ attr.Label{ .text = "SSR distance" }, attr.Unit{ .text = "m" }, attr.Range{ .min = 1, .max = 500 }, attr.Doc{ .text = "How far a reflection is looked for" } },
        .sun_shafts = .{attr.Doc{ .text = "Rays of the sun through what stands before it" }},
        .sun_shafts_intensity = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How bright the sun's rays are" } },
        .god_rays = .{attr.Doc{ .text = "The sun's light in the air and the air's shadows: shafts of it through windows and doors" }},
        .god_rays_density = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How thick the air is, a metre: more is hazier" } },
        .god_rays_intensity = .{ attr.Range{ .min = 0, .max = 8 }, attr.Doc{ .text = "How bright the light in the air is" } },
        .lens_flare = .{attr.Doc{ .text = "The glare a lens makes of the sun in view: a halo, a streak and ghosts" }},
        .lens_flare_intensity = .{ attr.Range{ .min = 0, .max = 4 }, attr.Doc{ .text = "How strong the flare is" } },
        .saturation = .{ attr.Group{ .name = "Grading" }, attr.Range{ .min = 0, .max = 2 }, attr.Doc{ .text = "How colourful the picture is: one as it is, nought grey" } },
        .contrast = .{ attr.Range{ .min = 0.5, .max = 2 }, attr.Doc{ .text = "How far apart its darks and lights are: one as it is" } },
        .temperature = .{ attr.Range{ .min = -1, .max = 1 }, attr.Doc{ .text = "Warmer, above nought, or cooler, below" } },
        .vignette = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How much darker the picture is toward its corners" } },
        .sharpen = .{ attr.Range{ .min = 0, .max = 2 }, attr.Doc{ .text = "How much its edges are sharpened" } },
        .lens_distortion = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "A wide lens: the middle of the picture larger and its edges bent, the corners staying where they are. The editor's own view is not bent, and a pointer still points at what is drawn under it" } },
        .chromatic_aberration = .{ attr.Range{ .min = 0, .max = 0.1 }, attr.Doc{ .text = "How far the colours fall apart toward the picture's edges" } },
        .film_grain = .{ attr.Range{ .min = 0, .max = 1 }, attr.Doc{ .text = "How strong a film's grain is over the finished picture" } },
        .shadow_tint = .{attr.Doc{ .text = "What the dark of the toned picture is multiplied by: its shadows' colour. White changes nothing" }},
        .highlight_tint = .{attr.Doc{ .text = "What the bright of the toned picture is multiplied by: its lights' colour. White changes nothing" }},
    };
};
