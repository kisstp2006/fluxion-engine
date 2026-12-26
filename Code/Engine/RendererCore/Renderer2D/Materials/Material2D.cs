// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;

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
public sealed class Material2D : IReadsOwnKeys
{
    public const string Extension = ".mat2d";
    /// <summary>What a file calls what it gives its shader.</summary>
    internal const string ShaderValuesKey = "shader_values";
    private const string LookSection = "Look", ShaderSection = "Shader";

    internal static AssetFieldsDescriptor Fields { get; } = AssetFieldsCatalog.Find(typeof(Material2D))!;

    [NotInFiles] public string Name { get; init; } = "material";

    /// <summary>What the thing's own colour is times.</summary>
    [Category(LookSection)] public Color Tint { get; set; } = Color.White;
    /// <summary>How it goes over what is there.</summary>
    [Category(LookSection)] public MaterialBlend2D Blend { get; set; }
    /// <summary>How its pictures are read between their texels, where that is not as each picture's own file says.</summary>
    [Category(LookSection)] public PictureFilter TextureFilter { get; set; }
    /// <summary>What draws it in place of the engine's own shader.</summary>
    [Category(ShaderSection)] public Handle<Shader2D> Shader { get; set; }

    /// <summary>The shader's own numbers this material gives, by name, over the shader's defaults: a number in x, a vector in as many as it has.</summary>
    [NotInFiles] public Dictionary<string, Vector4> ShaderValues { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The shader's own pictures this material gives, by name; the rest are as the shader says they stand without one.</summary>
    [NotInFiles] public Dictionary<string, TextureId> ShaderPictures { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The names of the files its pictures are in, by the shader's names for them, while it is read; empty for none.</summary>
    internal Dictionary<string, string> PictureFiles { get; } = new(StringComparer.Ordinal);
    /// <summary>What is held for it, where it was read from a file, and the other files it is made of.</summary>
    internal HeldResources Assets { get; set; } = new();
    internal IReadOnlyList<TextureId> HeldPictures { get; set; } = [];
    internal IReadOnlyList<string> MadeOf { get; set; } = [];

    static IReadOnlyList<AssetField> IReadsOwnKeys.OwnFields =>
        [new(ShaderValuesKey, nameof(ShaderValues), typeof(Dictionary<string, Vector4>),
            new FieldHints("What it gives its shader, by the names the shader has: numbers, and pictures by their ids.", new CategoryAttribute(ShaderSection)))];

    bool IReadsOwnKeys.TryRead(string key, JsonElement value, string path, AssetFieldsReader reader)
    {
        if (key != ShaderValuesKey) return false;
        if (value.ValueKind != JsonValueKind.Object)
        {
            reader.PassedOver(path, value);
            return true;
        }
        foreach (var given in value.EnumerateObject())
            switch (given.Value.ValueKind)
            {
                // None is as the shader has it, whatever a base says.
                case JsonValueKind.Null: (_, PictureFiles[given.Name]) = (ShaderValues.Remove(given.Name), ""); break;
                case JsonValueKind.String: PictureFiles[given.Name] = given.Value.GetString()!; break;
                default:
                    if (SettingsValues.TryReadAny(given.Value, out var numbers)) ShaderValues[given.Name] = numbers;
                    else reader.PassedOver($"{path}/{given.Name}", given.Value);
                    break;
            }
        return true;
    }

    void IReadsOwnKeys.CopyOwn(object from)
    {
        var other = (Material2D)from;
        ShaderValues.Clear();
        foreach (var (name, value) in other.ShaderValues) ShaderValues[name] = value;
        ShaderPictures.Clear();
        foreach (var (name, picture) in other.ShaderPictures) ShaderPictures[name] = picture;
    }

    /// <summary>Takes over all that <paramref name="other"/> says.</summary>
    internal void Become(Material2D other) => Fields.Copy(other, this);
}
