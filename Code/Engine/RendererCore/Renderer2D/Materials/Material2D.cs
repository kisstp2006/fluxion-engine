// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer2D;

/// <summary>How a material lays what it is worn by over what is there.</summary>
public enum MaterialBlend2D : byte
{
    /// <summary>As the sprite itself says, and by its alpha where it is no sprite.</summary>
    Own,
    Alpha,
    Additive,
    Subtractive,
    Multiply,
}

/// <summary>How a sprite, a text or a map of tiles is drawn beside what it says itself: by a shader of the game's, tinted, or laid over what is there
/// in another way. It has no picture of its own, as that is the sprite's. In a file of its own, <c>.mat2d</c>, shared by all that name it:
/// <code>
/// { "base": "uid://…", "shader": "uid://…", "shader_values": { "wave": 0.02, "noise": "uid://…" },
///   "tint": [1, 0.8, 0.8, 1], "blend": "additive", "texture_filter": "nearest" }
/// </code>
/// What a file leaves out is as its <c>base</c> has it, another material's file, and as here where none says. One with neither a shader nor a filter
/// costs nothing more than what it is worn by. What a script changes is seen in the next frame.</summary>
[AssetFields("material2d", Extension)]
public sealed class Material2D : FlatMaterial
{
    public const string Extension = ".mat2d";
    private const string LookSection = "Look";

    internal static AssetFieldsDescriptor Fields { get; } = AssetFieldsCatalog.Find(typeof(Material2D))!;

    /// <summary>What the thing's own colour is times.</summary>
    [Category(LookSection)] public Color Tint { get; set; } = Color.White;
    /// <summary>How it goes over what is there.</summary>
    [Category(LookSection)] public MaterialBlend2D Blend { get; set; }
    /// <summary>How its pictures are read between their texels, where that is not as each picture's own file says.</summary>
    [Category(LookSection)] public PictureFilter TextureFilter { get; set; }
    /// <summary>What draws it in place of the engine's own shader.</summary>
    [Category(ShaderSection)] public Handle<Shader2D> Shader { get; set; }
}

internal sealed class Material2DLoader(GameFiles files, ResourceManager resources, Func<Textures2D> texturesOf)
    : FlatMaterialLoader<Material2D, Shader2D>(files, resources, texturesOf, Material2D.Fields)
{
    public override IReadOnlyList<string> Endings => [Material2D.Extension, Graph2D.Extension];
    protected override void Wear(Material2D material, Handle<Shader2D> shader) => material.Shader = shader;
}
