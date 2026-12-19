// SPDX-License-Identifier: MIT OR Apache-2.0

//! The kinds of file a game is made of, in one list: what each is called,
//! which files are of it, and the handle a component holds one by.
//!
//! ```zig
//! const kind = AssetKind.ofPath("res://ui/game.theme").?; // .theme
//! const Handle = AssetKind.Handle(.texture);               // TextureHandle
//! const source = app.assetSource(sprite.texture);          // "res://art/hero.png"
//! ```
//!
//! A scene writes a handle as the file it was read from and reads it back
//! by the same list, a project setting names a file of a kind with
//! `attr.ProjectFile`, and an editor draws a field for every handle in it -
//! so a new kind is an entry here, its handle's three calls in
//! `App.assetSource`, `App.loadAsset` and `App.findAsset`, and nothing else.

const std = @import("std");
const testing = std.testing;

const Assets = @import("assets.zig");
const data = @import("data_files.zig");
const audio = @import("../audio/audio.zig");
const animation = @import("../animation/animation.zig");
const sprite_frames = @import("../animation/sprite_frames.zig");
const scenes = @import("scene_table.zig");
const script = @import("../script/script.zig");
const shaders = @import("../render/shaders.zig");
const mesh = @import("../render/mesh.zig");
const materials = @import("../render/materials.zig");
const materialx = @import("../render/materialx.zig");
const lightmaps = @import("../render/lightmaps.zig");
const navmeshes = @import("../navigation/navmeshes.zig");
const skeletons = @import("../render/skeleton.zig");
const models = @import("models.zig");
const theme = @import("../ui/theme.zig");
const tileset = @import("../tiles/tileset.zig");

pub const AssetKind = enum {
    texture,
    font,
    scene,
    script,
    tileset,
    theme,
    data,
    audio,
    animation,
    frames,
    shader,
    mesh,
    material,
    lightmap,
    navmesh,
    skeleton,

    /// What a person calls one.
    pub fn label(self: AssetKind) []const u8 {
        return switch (self) {
            .texture => "texture",
            .font => "font",
            .scene => "scene",
            .script => "script",
            .tileset => "tile set",
            .theme => "theme",
            .data => "data file",
            .audio => "sound",
            .animation => "animation library",
            .frames => "sprite frames",
            .shader => "shader",
            .mesh => "mesh",
            .material => "material",
            .lightmap => "lightmap",
            .navmesh => "navigation mesh",
            .skeleton => "skeleton",
        };
    }

    /// What one is, for a field that asks for one.
    pub fn about(self: AssetKind) []const u8 {
        return switch (self) {
            .texture => "A picture: PNG, JPEG, TGA, BMP, QOI or Radiance HDR",
            .font => "A TrueType font",
            .scene => "A scene, or a model: glTF, VRM, FBX or a Blender file",
            .script => "A script",
            .tileset => "A tile set",
            .theme => "A theme",
            .data => "Values for a Flux struct",
            .audio => "A WAV, Ogg Vorbis or MP3 file",
            .animation => "Animations an AnimationPlayer plays",
            .frames => "Animations of pictures an AnimatedSprite2D plays",
            .shader => "What a Material or a 3D material draws with",
            .mesh => "Triangles a MeshInstance3D draws",
            .material => "How a 3D mesh looks",
            .lightmap => "The light from everywhere a LightmapGI baked",
            .navmesh => "Where agents walk, as a NavigationRegion3D baked it",
            .skeleton => "The bones a Skeleton3D bends its meshes with",
        };
    }

    /// A path one might have.
    pub fn example(self: AssetKind) []const u8 {
        return switch (self) {
            .texture => "res://art/hero.png",
            .font => "res://fonts/body.ttf",
            .scene => "res://levels/main.json",
            .script => "res://scripts/door.flux",
            .tileset => "res://tiles/terrain.tileset",
            .theme => "res://ui/game.theme",
            .data => "res://dialogue/intro.data",
            .audio => "res://sounds/door.ogg",
            .animation => "res://ui/menu.anim",
            .frames => "res://art/hero.frames",
            .shader => "res://shaders/crt.shader",
            .mesh => "res://models/crate.mesh",
            .material => "res://materials/brick.mat3d",
            .lightmap => "res://scenes/office.lightmap",
            .navmesh => "res://scenes/office.navmesh",
            .skeleton => "res://models/robot.skeleton",
        };
    }

    /// The endings of its files, the usual one first.
    pub fn extensions(self: AssetKind) []const []const u8 {
        return switch (self) {
            .texture => &.{ ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi", ".hdr" },
            .font => &.{ ".ttf", ".otf", ".ttc" },
            .scene => &(.{ ".json", ".scene", ".cbor" } ++ models.extensions),
            // Every language's: see `script.languages`.
            .script => script.languages.extensions(),
            .tileset => &.{".tileset"},
            .theme => &.{".theme"},
            .data => &.{data.extension},
            .audio => &audio.extensions,
            .animation => &.{animation.extension},
            .frames => &.{sprite_frames.extension},
            .shader => &.{ shaders.extension, shaders.extension_3d },
            .mesh => &.{mesh.extension},
            .material => &.{ materials.extension, materialx.extension },
            .lightmap => &.{lightmaps.extension},
            .navmesh => &.{navmeshes.extension},
            .skeleton => &.{skeletons.extension},
        };
    }

    /// The kind a file's ending says it is, or null for none of them. A
    /// `.json` is a scene only when it says so inside, which its name cannot
    /// tell: it is left for the caller to look into.
    pub fn ofPath(path: []const u8) ?AssetKind {
        const ending = std.Io.Dir.path.extension(path);
        if (std.ascii.eqlIgnoreCase(ending, ".json")) return null;
        for (std.enums.values(AssetKind)) |kind| {
            for (kind.extensions()) |known| {
                if (std.ascii.eqlIgnoreCase(ending, known)) return kind;
            }
        }
        return null;
    }

    /// The handle a component holds one by.
    pub fn Handle(comptime self: AssetKind) type {
        return switch (self) {
            .texture => Assets.TextureHandle,
            .font => Assets.FontHandle,
            .scene => scenes.SceneHandle,
            .script => script.ScriptHandle,
            .tileset => tileset.TileSetHandle,
            .theme => theme.ThemeHandle,
            .data => data.DataHandle,
            .audio => audio.AudioClipHandle,
            .animation => animation.AnimationLibraryHandle,
            .frames => sprite_frames.SpriteFramesHandle,
            .shader => shaders.ShaderHandle,
            .mesh => mesh.MeshHandle,
            .material => materials.MaterialHandle,
            .lightmap => lightmaps.LightmapHandle,
            .navmesh => navmeshes.NavMeshHandle,
            .skeleton => skeletons.SkeletonHandle,
        };
    }

    /// The kind a handle type holds, or null for a type that is not one.
    pub fn of(comptime T: type) ?AssetKind {
        inline for (handled) |kind| {
            if (T == kind.Handle()) return kind;
        }
        return null;
    }

    /// Every kind a component can hold a file of: the ones with a handle.
    pub const handled = [_]AssetKind{ .texture, .font, .scene, .script, .tileset, .theme, .data, .audio, .animation, .frames, .shader, .mesh, .material, .lightmap, .navmesh, .skeleton };
};

test "a file's kind is its ending's, whatever its case, and a scene's JSON is not said by its name" {
    try testing.expectEqual(AssetKind.texture, AssetKind.ofPath("res://art/Hero.PNG").?);
    try testing.expectEqual(AssetKind.tileset, AssetKind.ofPath("res://tiles/terrain" ++ tileset.extension).?);
    try testing.expectEqual(AssetKind.theme, AssetKind.ofPath("game" ++ theme.extension).?);
    try testing.expectEqual(AssetKind.scene, AssetKind.ofPath("res://levels/one.cbor").?);
    try testing.expectEqual(AssetKind.data, AssetKind.ofPath("res://dialogue/intro.data").?);
    try testing.expectEqual(AssetKind.audio, AssetKind.ofPath("res://music/theme.MP3").?);
    try testing.expect(AssetKind.ofPath("res://levels/one.json") == null);
    try testing.expect(AssetKind.ofPath("notes.md") == null);
}

test "each handle names its kind, and each kind its handle" {
    inline for (AssetKind.handled) |kind| {
        try testing.expectEqual(kind, AssetKind.of(kind.Handle()).?);
    }
    try testing.expect(AssetKind.of(u32) == null);
}
