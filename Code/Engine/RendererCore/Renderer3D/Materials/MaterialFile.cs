// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>A material in a file of its own, <c>.mat3d</c>: JSON whose pictures and shader are named by their ids, read
/// on any thread with its pictures, and shared by every mesh, scene and model's <c>.import</c> that names it.
/// <code>
/// { "base": "uid://…", "shading": "toon", "albedo_color": [0.96, 0.82, 0.74], "albedo_texture": "uid://…",
///   "emission": [1, 0.6, 0.2], "emission_luminance": 300, "transparency": "scissor", "cull": "disabled", "uv_scale": [2, 2],
///   "toon": { "part": "face", "shade_color": [0.78, 0.5, 0.48], "outline_width_mode": "world", "outline_width": 0.002 },
///   "openpbr": { "coat_weight": 1, "coat_weight_texture": { "picture": "uid://…", "channel": "alpha" } },
///   "shader": "uid://…", "shader_values": { "glow": 40, "tint": [1, 0.9, 0.8, 1], "scratches": "uid://…" } }
/// </code>
/// There is a key for each field of <see cref="Material"/>, <see cref="ToonSurface"/> and <see cref="OpenPbrSurface"/>. Colours are linear,
/// <c>[r, g, b, a]</c> or <c>{ "r": …, "g": …, "b": …, "a": … }</c>. What a file leaves out is as its <c>base</c> has it, another material's
/// file, a MaterialX document's or a model's (<c>uid://…#material/2</c>), and as the class has it where none says; <c>null</c> takes a picture of
/// the base away. A value that cannot be is said in the log, and costs no other.</summary>
public sealed class MaterialFile
{
    public const string Extension = ".mat3d";

    private readonly Material _material;
    private readonly List<Action<ResourceManager>> _assets = [];
    private readonly List<string> _madeOf = [];

    private MaterialFile(string name) => _material = new Material { Name = name };

    /// <summary>The other files it is made of, by their paths, and those it names that are not there, by their ids: it is another once one
    /// of them changes.</summary>
    internal IReadOnlyList<string> MadeOf => _madeOf;

    /// <summary>Whether a mesh drawn with it needs its tangents.</summary>
    internal bool NeedsTangents => _material.NeedsTangents;

    /// <summary>The material, its pictures and its shader kept in <paramref name="resources"/>: on the game's thread.</summary>
    public Material Make(ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        _material.MadeOf = _madeOf;
        return _material.Assets.While(resources, () =>
        {
            foreach (var give in _assets) give(resources);
            return _material;
        });
    }

    /// <summary>The file of a material that was made in code, its pictures by what <paramref name="names"/> calls them. What it gives a shader of its
    /// own is not in it.</summary>
    public static byte[] Written(Material material, AssetNames names) => Material.Fields.ChangesOf(material, names, ShadingKey);

    /// <summary>What the material at a path is called: by its file, or by its own name inside one.</summary>
    private static string NameOf(string path) =>
        path.IndexOf(AssetDatabase.PartSeparator) is >= 0 and var mark ? path[(mark + 1)..] : Path.GetFileNameWithoutExtension(path);

    /// <summary>The material of the file at <paramref name="path"/> and those it goes on from. A picture or a shader that cannot be had is said in
    /// the log and left out.</summary>
    internal static MaterialFile Read(ReadOnlySpan<byte> json, string path, MaterialFiles files)
    {
        var file = new MaterialFile(NameOf(path));
        using var chain = AssetFile.Open(files.Files, path, json.ToArray(), Material.Fields);
        var named = new NamedAssets(file._material);
        AssetFile.ReadInto(file._material, chain, Material.Fields, named);
        file._madeOf.AddRange(chain.MadeOf);
        // An older file has OpenPBR's layers alone, and is drawn by it.
        if (file._material.Shading == Shading3D.Standard && chain.Says(OpenPbrKey) && !chain.Says(ShadingKey)) file._material.Shading = Shading3D.Openpbr;
        var shader = named.Found.TryGetValue(ShaderKey, out var surface) ? surface.Asset : "";
        foreach (var (key, (from, asset, give)) in named.Found) file.Take(key, from, asset, give, files, shader);
        return file;
    }

    private const string ShadingKey = "shading", UnlitKey = "unshaded", OpenPbrKey = "openpbr", ShaderKey = "shader", OwnPictures = Material.ShaderValuesKey + "/";

    /// <summary>What a picture of the material is for: as the key says, or of one of its shader's own as that reads it.</summary>
    internal static PictureUse UseOf(string key, ShaderFile? shader)
    {
        if (!key.StartsWith(OwnPictures, StringComparison.Ordinal)) return Material.Fields.Find(key)?.Hints.Get<UsedAsAttribute>()?.Use ?? PictureUse.Colour;
        return shader?.IndexOfPicture(key[OwnPictures.Length..]) is >= 0 and var index ? shader.Pictures[index].Reading switch
        {
            ShaderPictureReading.Numbers => PictureUse.Data,
            ShaderPictureReading.Normal => PictureUse.Normal,
            _ => PictureUse.Colour,
        } : PictureUse.Colour;
    }

    private PictureUse UseOf(string key, string shader, MaterialFiles files)
    {
        if (shader.Length == 0 || !key.StartsWith(OwnPictures, StringComparison.Ordinal)) return UseOf(key, null);
        // Another reading of it in the shader makes another picture of it.
        if (AssetDatabase.FileOf(files.Files.Assets.PathOf(shader) ?? shader) is var ofShader && !_madeOf.Contains(ofShader)) _madeOf.Add(ofShader);
        try
        {
            return UseOf(key, files.Shaders.Read(shader).File);
        }
        catch (Exception problem) when (problem is IOException or Fluxion.Vfs.VfsException)
        {
            // Said of the shader itself.
            return PictureUse.Colour;
        }
    }

    /// <summary>Reads an asset the files name, to be given to the material when it is made.</summary>
    /// <param name="ofShader">The surface shader the files name; empty for none.</param>
    private void Take(string key, string from, string asset, Delegate give, MaterialFiles files, string ofShader)
    {
        var path = files.Files.Assets.PathOf(asset) ?? asset;
        try
        {
            switch (give)
            {
                case Action<Handle<Picture>> picture when asset.Length == 0: _assets.Add(_ => picture(default)); break;
                case Action<Handle<SurfaceShader3D>> shader when asset.Length == 0: _assets.Add(_ => shader(default)); break;
                case Action<Handle<Picture>> picture:
                    var (use, filter) = (UseOf(key, ofShader, files), _material.TextureFilter);
                    var read = files.Pictures.Read(path, use, filter);
                    _assets.Add(resources => picture(resources.Add(PictureFiles.NameOf(path, use, filter), read)));
                    break;
                case Action<Handle<SurfaceShader3D>> shader:
                    var text = files.Shaders.Read(path);
                    _assets.Add(resources => shader(resources.Load<SurfaceShader3D>(path, text)));
                    break;
            }
        }
        catch (Exception problem) when (problem is IOException or Fluxion.Image.ImageException or Fluxion.Vfs.VfsException)
        {
            Log.Warning($"{from}: '{path}' for {key} could not be loaded and is ignored: {problem.Message}");
            _madeOf.Add(asset);
        }
    }

    /// <summary>Gathers the assets a material's files name: the nearest file's for each key.</summary>
    private sealed class NamedAssets(Material material) : AssetFieldsReader
    {
        public readonly Dictionary<string, (string File, string Asset, Delegate Give)> Found = new(StringComparer.Ordinal);
        protected override void Find<T>(string path, string asset, Action<Handle<T>> give) => Found[path] = (File, asset, give);

        public override void Unknown(string path, System.Text.Json.JsonElement value)
        {
            if (path != UnlitKey) base.Unknown(path, value);
            // What files said before there was a word for it among the shadings.
            else if (value.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False) material.Unlit = value.GetBoolean();
            else PassedOver(path, value);
        }
    }
}

/// <summary>Reads the project's materials for the 3D renderer, on any thread, with the pictures and the shaders they name: each of those is
/// read once, however many materials name it.</summary>
public sealed class MaterialFiles(GameFiles files, PictureFiles pictures)
{
    internal GameFiles Files => files;
    public PictureFiles Pictures => pictures;
    public SurfaceShaderFiles Shaders { get; } = new(files);

    /// <summary>The material at <paramref name="path"/>: a <c>.mat3d</c> file's, or one inside another, a MaterialX document's or a model's. Throws
    /// for one that is not there.</summary>
    public MaterialFile Read(string path) => Read(files.ReadBytes(AssetFile.PathAs(files, path, Material.Fields)), files.Assets.PathOf(path) ?? path);

    /// <param name="json">The file's own bytes; those of what it goes on from are read.</param>
    public MaterialFile Read(ReadOnlySpan<byte> json, string path) => MaterialFile.Read(json, path, this);
}

/// <summary>Reads the material files a scene, a script or a model's import names.</summary>
internal sealed class MaterialLoader(MaterialFiles materials, ResourceManager resources) : ResourceLoader<Material, MaterialFile>
{
    public override IReadOnlyList<string> Endings => [MaterialFile.Extension, MaterialX.Extension];

    /// <summary>A material by its name in a document too; a model's own, <c>material/2</c>, is made with the model.</summary>
    public override bool Reloads(string part) => !part.Contains('/');

    public override string FileOf(string name) => InnerFiles.PathAs(name, Material.Fields.Endings) ?? name;

    public override IReadOnlyList<string> MadeOf(Material resource) => resource.MadeOf;

    protected override MaterialFile Decode(byte[] bytes, string path) => materials.Read(bytes, path);

    protected override Material Create(MaterialFile decoded, string path) => decoded.Make(resources);

    /// <summary>The material that was there takes over what the file says now: the renderers have it by its place, and scripts by itself.</summary>
    public override Material Exchange(Material made, Material before)
    {
        before.Become(made);
        (before.Assets, made.Assets) = (made.Assets, before.Assets);
        before.MadeOf = made.MadeOf;
        return before;
    }

    public override void Release(Material resource) => resource.Assets.LetGo();
}
