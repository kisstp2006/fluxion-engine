// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.MaterialGraphs;
using Fluxion.SceneText;

namespace Fluxion.Renderer3D;

/// <summary>What a picture of a MaterialX document is read as: a colour, through sRGB's curve; numbers, kept as they
/// are; or a normal map's directions, kept as they are.</summary>
public enum PictureUse : byte
{
    Colour,
    Data,
    Normal,
}

/// <summary>How far a MaterialX document could be read.</summary>
public enum MaterialXStatus : byte
{
    /// <summary>One material or more were read from it.</summary>
    Read,
    /// <summary>It is not MaterialX's XML, or it could not be had at all.</summary>
    BadDocument,
    /// <summary>It is MaterialX, but has no surface of a kind read here.</summary>
    NoMaterial,
}

/// <summary>A material of a MaterialX document, and what of the document could not be read into it, each said in a sentence.</summary>
/// <param name="Shader">What is worked out in the document's graph, where something is; <see cref="MaterialX.Load"/> has the material wear it. What
/// it is given stands in the material.</param>
public sealed record MaterialXSurface(Material Material, IReadOnlyList<string> Notes, SurfaceShader3D? Shader = null)
{
    /// <summary>The name its <c>surfacematerial</c> gives it, or its shader's where the document names no material.</summary>
    public string Name => Material.Name;
}

/// <summary>What a MaterialX document came to: its materials in its order, and what of the document as a whole could
/// not be read, each said in a sentence.</summary>
public sealed class MaterialXDocument
{
    internal MaterialXDocument(MaterialXStatus status, IReadOnlyList<MaterialXSurface> surfaces, IReadOnlyList<string> notes) =>
        (Status, Surfaces, Notes) = (status, surfaces, notes);

    public MaterialXStatus Status { get; }
    public IReadOnlyList<MaterialXSurface> Surfaces { get; }
    public IReadOnlyList<string> Notes { get; }

    /// <summary>The material named <paramref name="name"/> exactly, or the first where no name is given; none where the
    /// document has no such material.</summary>
    public MaterialXSurface? Find(string? name)
    {
        foreach (var surface in Surfaces)
            if (name is null || surface.Name == name) return surface;
        return null;
    }

    /// <summary>The material a path names after its <c>#</c>, as <c>res://paint.mtlx#Red</c> names Red, or the first
    /// where it names none.</summary>
    public MaterialXSurface? MaterialOf(string path) => Find(MaterialX.NameOf(path));
}

/// <summary>MaterialX documents (<c>.mtlx</c>): what other programs give a material as, and what the engine's own materials of nodes are kept in. Each
/// <c>surfacematerial</c> in a document is one, found as <c>paint.mtlx#Name</c>, and the first as <c>paint.mtlx</c>. An <c>open_pbr_surface</c> is read
/// as it is; a <c>standard_surface</c> by MaterialX's own translation of it to OpenPBR; a <c>gltf_pbr</c> and a <c>UsdPreviewSurface</c> input by input;
/// and the engine's own <c>toon_surface</c> and <c>surface_unlit</c> by the keys that a <c>.mat3d</c> has for them.
/// <para>What comes to a number, a picture, a channel of one or a number times one is the material's as if it were written by hand. What is worked out of
/// other nodes is written as a surface shader (<see cref="GraphWriter"/>). An input that a shader cannot say keeps its default, which is told in a note by its
/// name, and so is a picture where there is no place for one. Nothing in a document throws.</para>
/// <para>A picture's path is resolved against the document's folder under the <c>fileprefix</c> said over it, and given to the caller to load with the use it
/// has, so the caller decides how pictures are kept; <see cref="Load"/> reads them from disk beside the document.</para></summary>
public static class MaterialX
{
    public const string Extension = ".mtlx";
    private const char NameMark = '#';
    /// <summary>What a document's shader is called where it is no file of a project.</summary>
    private const string TextName = "the document";

    /// <summary>What a document is made into, and the words of a surface shader for what its nodes are given.</summary>
    public static GraphTarget Target { get; } = new(Extension, SurfaceShader3D.Kind, MaterialFile.Extension)
    {
        // MaterialX counts a picture's height from its foot, and the engine from its top.
        InPixels = new Dictionary<GivenValue, string>
        {
            [GivenValue.Place] = Place, [GivenValue.Position] = "WORLD_POSITION", [GivenValue.Normal] = "WORLD_NORMAL", [GivenValue.Tangent] = "WORLD_TANGENT", [GivenValue.Bitangent] = "-WORLD_BITANGENT",
            [GivenValue.View] = "normalize(WORLD_POSITION - CAMERA_POSITION)", [GivenValue.Time] = "TIME",
        },
        InCorners = new Dictionary<GivenValue, string> { [GivenValue.Place] = Place, [GivenValue.Position] = "WORLD_POSITION", [GivenValue.Normal] = "NORMAL", [GivenValue.Time] = "TIME" },
    };

    private const string Place = "vec2(UV.x, 1.0 - UV.y)";

    /// <summary>The file of a path that may name one of its materials after a <c>#</c>.</summary>
    public static string FileOf(string path)
    {
        var mark = path.IndexOf(NameMark);
        return mark < 0 ? path : path[..mark];
    }

    /// <summary>The material a path names after a <c>#</c>; none where it names none.</summary>
    public static string? NameOf(string path)
    {
        var mark = path.IndexOf(NameMark);
        return mark < 0 ? null : path[(mark + 1)..];
    }

    /// <summary>Whether a path is of a MaterialX document, whatever the case of its extension.</summary>
    public static bool IsFile(string path) => FileOf(path).EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder a document's pictures are named from: the one its file is in.</summary>
    public static string FolderOf(string file) => DocumentPaths.FolderOf(FileOf(file));

    /// <summary>Every material of the document <paramref name="text"/>, whose file is in <paramref name="folder"/>:
    /// each surface a <c>surfacematerial</c> names, or, in a document that names none, each surface in it. Each picture
    /// is asked of <paramref name="pictures"/> by its resolved path and the use it has; one it gives no picture for is
    /// said in the material's notes.</summary>
    public static MaterialXDocument Read(string text, string folder, Func<string, PictureUse, Handle<Picture>> pictures)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(pictures);
        MaterialGraph graph;
        try
        {
            graph = MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes(text), TextName), Target);
        }
        catch (SceneTextException problem)
        {
            return new MaterialXDocument(MaterialXStatus.BadDocument, [], [problem.Message]);
        }
        if (graph.Root.Name != GraphWords.Document) return new MaterialXDocument(MaterialXStatus.BadDocument, [], [$"it is not a MaterialX document: its root is <{graph.Root.Name}>"]);
        var surfaces = new List<MaterialXSurface>();
        foreach (var material in graph.Materials)
        {
            if (material.Surface is not { Kind: not null }) continue;
            var written = GraphWriter.Write(graph, material, new() { Name = material.Name, Folder = folder, Find = static (_, path) => path.Length == 0 ? null : path });
            surfaces.Add(Made(graph, material, written, pictures));
        }
        string[] notes = [.. graph.Problems.Where(static problem => problem.Node is null || problem.Node.Element.Name == GraphWords.Material).Select(static problem => problem.ToString())];
        return new MaterialXDocument(surfaces.Count > 0 ? MaterialXStatus.Read : MaterialXStatus.NoMaterial, surfaces, notes);
    }

    /// <summary>The material that a graph was written as: what its surface says by the renderer's table, and over it what a material's file would
    /// say of the rest.</summary>
    internal static MaterialXSurface Made(MaterialGraph graph, GraphMaterial material, WrittenMaterial written, Func<string, PictureUse, Handle<Picture>> pictures)
    {
        var nodes = graph.NodesOf(material);
        List<string> notes = [.. graph.Problems.Where(problem => problem.Node is { } node && nodes.Contains(node)).Concat(written.Problems).Select(static problem => problem.ToString())];
        var made = MaterialXSurfaces.Read(material, written, pictures, notes);
        var shader = written.Shader is { } text ? SurfaceShader3D.Read(material.Name, text) : null;
        var said = new JsonObject();
        foreach (var (key, value) in written.Says) said[key] = value?.DeepClone();
        if (written.ShaderValues.Count > 0)
        {
            var values = new JsonObject();
            foreach (var (name, value) in written.ShaderValues) values[name] = value?.DeepClone();
            said[Material.ShaderValuesKey] = values;
        }
        if (said.Count > 0)
        {
            using var json = JsonDocument.Parse(said.ToJsonString());
            Material.Fields.Read(made, json.RootElement, new SaidPictures(shader, pictures, notes));
        }
        return new MaterialXSurface(made, notes, shader);
    }

    /// <summary>Finds the pictures that a graph says by the keys of a material's file.</summary>
    private sealed class SaidPictures(SurfaceShader3D? shader, Func<string, PictureUse, Handle<Picture>> pictures, List<string> notes) : AssetFieldsReader
    {
        protected override void Find<T>(string path, string asset, Action<Handle<T>> give)
        {
            if (give is not Action<Handle<Picture>> picture || asset.Length == 0) return;
            var found = pictures(asset, MaterialFile.UseOf(path, shader?.File));
            if (found.IsNone) notes.Add($"the picture {asset} is not there");
            else picture(found);
        }

        public override void PassedOver(string path, JsonElement value) => notes.Add($"{path} cannot be {value.GetRawText()}");
    }

    /// <summary>Every material of the document on disk at <paramref name="path"/> (what follows a <c>#</c> in it is left
    /// for <see cref="MaterialXDocument.MaterialOf"/>), its pictures read from disk beside it, decoded once each for each
    /// use, and kept in <paramref name="resources"/> by their full paths, as an imported model's are.</summary>
    public static MaterialXDocument Load(string path, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var file = Path.GetFullPath(FileOf(path));
        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return new MaterialXDocument(MaterialXStatus.BadDocument, [], [$"{file} could not be read: {problem.Message}"]);
        }
        var kept = new Dictionary<(string Path, PictureUse Use), Handle<Picture>>();
        var document = Read(text, Path.GetDirectoryName(file) ?? "", (picture, use) =>
        {
            if (!kept.TryGetValue((picture, use), out var handle)) kept[(picture, use)] = handle = LoadPicture(picture, use, resources);
            return handle;
        });
        foreach (var surface in document.Surfaces)
            if (surface.Shader is { } shader) surface.Material.Surface = resources.Add($"{file}{NameMark}{surface.Name}{SurfaceShader3D.Extension}", shader);
        return document;
    }

    /// <summary>A picture on disk decoded and kept, sRGB for a colour and linear for numbers and normals; none where it
    /// is not there or cannot be decoded.</summary>
    private static Handle<Picture> LoadPicture(string file, PictureUse use, ResourceManager resources)
    {
        byte[] bytes;
        Fluxion.Image.DecodedImage decoded;
        try
        {
            bytes = File.ReadAllBytes(file);
            decoded = PictureFormats.Decode(file, bytes);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or Fluxion.Image.ImageException)
        {
            return default;
        }
        var made = Picture.FromRgba(decoded.Width, decoded.Height, decoded.Pixels, PictureSampling.Smooth, linear: use != PictureUse.Colour);
        // The same file read as numbers is another picture than the one read as a colour.
        var name = use == PictureUse.Colour ? file : $"{file}{NameMark}{use}";
        return resources.Add(name, new Picture(made.Width, made.Height, made.Format, made.Kept) { Name = file, Source = bytes });
    }
}
