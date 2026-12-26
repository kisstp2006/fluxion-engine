// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer2D;

/// <summary>Reads the files of 2D materials (<see cref="Material2D"/>) on a loading thread, with the pictures and the shader they name. A picture or a
/// shader that cannot be had is said in the log and left out.</summary>
internal sealed class Material2DLoader(Graphics2D library, GameFiles files) : ResourceLoader<Material2D, Material2DLoader.Decoded>
{
    private const string ShaderKey = "shader";

    /// <param name="Pictures">Those of its shader's own that could be read, by the shader's names for them.</param>
    /// <param name="Shader">The path of its shader; null for none.</param>
    internal sealed record Decoded(Material2D Material, Dictionary<string, (AssetId Asset, PictureFile File)> Pictures, string? Shader);

    public override IReadOnlyList<string> Endings => [Material2D.Extension];

    public override bool Reloads(string part) => part.Length == 0;

    public override IReadOnlyList<string> MadeOf(Material2D resource) => resource.MadeOf;

    protected override Decoded Decode(byte[] bytes, string path)
    {
        var material = new Material2D { Name = Path.GetFileNameWithoutExtension(path) };
        using var chain = AssetFile.Open(files, path, bytes, Material2D.Fields);
        var named = new NamedShader();
        AssetFile.ReadInto(material, chain, Material2D.Fields, named);
        var madeOf = new List<string>(chain.MadeOf);
        var pictures = new Dictionary<string, (AssetId, PictureFile)>(StringComparer.Ordinal);
        foreach (var (name, asset) in material.PictureFiles)
        {
            if (asset.Length == 0) continue;
            try
            {
                if (!files.Assets.TryParse(asset, out var id) && !files.Assets.TryFindId(asset, out id)) throw new FileNotFoundException($"no file has the id {asset}");
                pictures[name] = (id, PictureFile.Read(files, asset));
            }
            catch (Exception failed) when (failed is IOException or Fluxion.Image.ImageException or UnauthorizedAccessException or Fluxion.Vfs.VfsException)
            {
                Log.Warning($"{path}: its {Material2D.ShaderValuesKey}/{name}, {asset}, is left out: {failed.Message}");
                madeOf.Add(asset);
            }
        }
        var shader = named.Shader.Length == 0 ? null : files.Assets.PathOf(named.Shader) ?? named.Shader;
        if (shader is not null && !files.Exists(shader))
        {
            Log.Warning($"{path}: its {ShaderKey}, {shader}, is left out: it is not there");
            madeOf.Add(named.Shader);
            shader = null;
        }
        material.MadeOf = madeOf;
        return new(material, pictures, shader);
    }

    protected override Material2D Create(Decoded decoded, string path)
    {
        var material = decoded.Material;
        foreach (var (name, (asset, file)) in decoded.Pictures) material.ShaderPictures[name] = library.Textures.Load(asset, file);
        material.HeldPictures = [.. material.ShaderPictures.Values];
        return material.Assets.While(library.Resources, () =>
        {
            if (decoded.Shader is { } shader) material.Shader = library.Resources.Load<Shader2D>(shader);
            return material;
        });
    }

    /// <summary>The material that was there takes over what the file says now: scripts have it by itself.</summary>
    public override Material2D Exchange(Material2D made, Material2D before)
    {
        before.Become(made);
        (before.Assets, made.Assets) = (made.Assets, before.Assets);
        (before.HeldPictures, made.HeldPictures) = (made.HeldPictures, before.HeldPictures);
        before.MadeOf = made.MadeOf;
        return before;
    }

    public override void Release(Material2D resource)
    {
        foreach (var picture in resource.HeldPictures) library.Textures.Release(picture);
        resource.Assets.LetGo();
    }

    /// <summary>Finds the shader the files name: the nearest file's.</summary>
    private sealed class NamedShader : AssetFieldsReader
    {
        public string Shader { get; private set; } = "";
        protected override void Find<T>(string path, string asset, Action<Handle<T>> give) => Shader = asset;
    }
}
