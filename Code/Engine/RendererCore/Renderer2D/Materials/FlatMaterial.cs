// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;

namespace Fluxion.Renderer2D;

/// <summary>What wears a flat shader (<see cref="FlatShader"/>) and gives it its values and its pictures: a material of the 2D world
/// (<see cref="Material2D"/>), or a pass over a camera's picture (<see cref="PicturePass"/>). In a file both stand under <c>shader_values</c>, by the
/// names the shader has for them.</summary>
public abstract class FlatMaterial : IReadsOwnKeys
{
    /// <summary>What a file calls what it gives its shader.</summary>
    internal const string ShaderValuesKey = "shader_values";
    private protected const string ShaderSection = "Shader";

    private protected FlatMaterial() { }

    public string Name { get; init; } = "material";

    /// <summary>The shader's own numbers this one gives, by name, over the shader's defaults: a number in x, a vector in as many as it has.</summary>
    public Dictionary<string, Vector4> ShaderValues { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The shader's own pictures this one gives, by name; the rest are as the shader says they stand without one.</summary>
    public Dictionary<string, TextureId> ShaderPictures { get; init; } = new(StringComparer.Ordinal);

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
        var other = (FlatMaterial)from;
        ShaderValues.Clear();
        foreach (var (name, value) in other.ShaderValues) ShaderValues[name] = value;
        ShaderPictures.Clear();
        foreach (var (name, picture) in other.ShaderPictures) ShaderPictures[name] = picture;
    }

    /// <summary>What it gives <paramref name="shader"/>, by the shader's own places: the values in its block, over the shader's defaults, and the
    /// pictures.</summary>
    internal void GiveTo(FlatShader shader, Span<byte> block, TextureId[] pictures)
    {
        shader.Defaults.CopyTo(block);
        foreach (var (name, value) in ShaderValues)
            if (shader.IndexOf(name) is >= 0 and var index) FlatShader.Put(block, shader.Values[index], value, shader.Values[index].Count);
        Array.Clear(pictures);
        foreach (var (name, picture) in ShaderPictures)
            if (shader.File.IndexOfPicture(name) is >= 0 and var index) pictures[index] = picture;
    }
}

/// <summary>Reads the files of what wears a flat shader, on a loading thread, with the pictures and the shader they name. A picture or a shader that
/// cannot be had is said in the log and left out.</summary>
/// <param name="texturesOf">Where the pictures are kept, asked for on the game's thread.</param>
internal abstract class FlatMaterialLoader<T, TShader>(GameFiles files, ResourceManager resources, Func<Textures2D> texturesOf, AssetFieldsDescriptor fields)
    : ResourceLoader<T, FlatMaterialLoader<T, TShader>.Decoded> where T : FlatMaterial, new() where TShader : FlatShader
{
    private const string ShaderKey = "shader";

    /// <param name="Pictures">Those of its shader's own that could be read, by the shader's names for them.</param>
    /// <param name="Shader">The path of its shader; null for none.</param>
    internal sealed record Decoded(T Material, Dictionary<string, (AssetId Asset, PictureFile File)> Pictures, string? Shader);

    public override bool Reloads(string part) => true;

    /// <summary>A graph is read as what it is made into.</summary>
    public override string FileOf(string name) => InnerFiles.PathAs(name, fields.Endings) ?? name;

    public override IReadOnlyList<string> MadeOf(T resource) => resource.MadeOf;

    protected abstract void Wear(T material, Handle<TShader> shader);

    protected override Decoded Decode(byte[] bytes, string path)
    {
        var material = new T { Name = Path.GetFileNameWithoutExtension(path) };
        using var chain = AssetFile.Open(files, path, bytes, fields);
        var named = new NamedShader();
        AssetFile.ReadInto(material, chain, fields, named);
        var madeOf = new List<string>(chain.MadeOf);
        var pictures = new Dictionary<string, (AssetId, PictureFile)>(StringComparer.Ordinal);
        foreach (var (name, asset) in material.PictureFiles)
        {
            if (asset.Length == 0) continue;
            try
            {
                if (!files.Assets.TryParse(asset, out var id) && !files.Assets.TryFindId(asset, out id)) throw new FileNotFoundException(files.Exists(asset) ? "it has no id yet, which it gets as soon as the project is opened in the editor" : $"no file is at {asset}, or has it as its id");
                pictures[name] = (id, PictureFile.Read(files, asset));
            }
            catch (Exception failed) when (failed is IOException or Fluxion.Image.ImageException or UnauthorizedAccessException or Fluxion.Vfs.VfsException)
            {
                Log.Warning($"{path}: '{asset}' for {FlatMaterial.ShaderValuesKey}/{name} could not be loaded and is ignored: {failed.Message}");
                madeOf.Add(asset);
            }
        }
        var shader = named.Shader.Length == 0 ? null : files.Assets.PathOf(named.Shader) ?? named.Shader;
        if (shader is not null && !files.Exists(AssetDatabase.FileOf(shader)))
        {
            Log.Warning($"{path}: Shader '{shader}' for {ShaderKey} does not exist and is ignored.");
            madeOf.Add(named.Shader);
            shader = null;
        }
        material.MadeOf = madeOf;
        return new(material, pictures, shader);
    }

    protected override T Create(Decoded decoded, string path)
    {
        var material = decoded.Material;
        foreach (var (name, (asset, file)) in decoded.Pictures) material.ShaderPictures[name] = texturesOf().Load(asset, file);
        material.HeldPictures = [.. material.ShaderPictures.Values];
        return material.Assets.While(resources, () =>
        {
            if (decoded.Shader is { } shader) Wear(material, resources.Load<TShader>(shader));
            return material;
        });
    }

    /// <summary>The one that was there takes over what the file says now: scripts have it by itself.</summary>
    public override T Exchange(T made, T before)
    {
        fields.Copy(made, before);
        (before.Assets, made.Assets) = (made.Assets, before.Assets);
        (before.HeldPictures, made.HeldPictures) = (made.HeldPictures, before.HeldPictures);
        before.MadeOf = made.MadeOf;
        return before;
    }

    public override void Release(T resource)
    {
        foreach (var picture in resource.HeldPictures) texturesOf().Release(picture);
        resource.Assets.LetGo();
    }

    /// <summary>Finds the shader the files name: the nearest file's.</summary>
    private sealed class NamedShader : AssetFieldsReader
    {
        public string Shader { get; private set; } = "";
        protected override void Find<TAsset>(string path, string asset, Action<Handle<TAsset>> give) => Shader = asset;
    }
}
