// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;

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

/// <summary>A material of a MaterialX document, drawn by OpenPBR, and what of the document could not be read into it,
/// each said in a sentence.</summary>
public sealed record MaterialXSurface(Material Material, IReadOnlyList<string> Notes)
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

/// <summary>MaterialX documents (<c>.mtlx</c>) read as OpenPBR materials: what other programs give a material as. Each
/// <c>surfacematerial</c> in a document is one, found as <c>paint.mtlx#Name</c>, and the first as <c>paint.mtlx</c>. An
/// <c>open_pbr_surface</c> is read as it is; a <c>standard_surface</c> by MaterialX's own translation of it to
/// OpenPBR; a <c>gltf_pbr</c> and a <c>UsdPreviewSurface</c> input by input.
/// <para>A document is a graph and a material here is numbers times pictures, so what is read of a graph is what comes
/// to that: an image, a channel of it (<c>extract</c>, <c>separate</c>), a number times one (<c>multiply</c>), a normal
/// map, what only passes through (<c>dot</c>, <c>convert</c>, <c>constant</c>), and a nodegraph's output. Anything else
/// is said in a note, by name, and its input keeps its default. So is what has no place: a picture of an IOR, or a
/// colour picture stored linear, which is read as the sRGB every colour picture here is. Nothing in a document throws;
/// what is wrong with it is said in its notes.</para>
/// <para>A picture's path is resolved against the document's folder under the <c>fileprefix</c> said over it, and given
/// to the caller to load with the use it has, so the caller decides how pictures are kept; <see cref="Load"/> reads them
/// from disk beside the document.</para></summary>
public static class MaterialX
{
    public const string Extension = ".mtlx";
    private const char NameMark = '#';
    private const char Slash = '/';
    private const string SchemeMark = "://";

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
    public static string FolderOf(string file)
    {
        var slashed = FileOf(file).Replace('\\', Slash);
        var last = slashed.LastIndexOf(Slash);
        if (last < 0) return "";
        var scheme = slashed.IndexOf(SchemeMark, StringComparison.Ordinal);
        // The scheme's own slashes are kept: res://a.mtlx is in res://.
        return scheme >= 0 && last < scheme + SchemeMark.Length ? slashed[..(scheme + SchemeMark.Length)] : slashed[..last];
    }

    /// <summary>Every material of the document <paramref name="text"/>, whose file is in <paramref name="folder"/>:
    /// each surface a <c>surfacematerial</c> names, or, in a document that names none, each surface in it. Each picture
    /// is asked of <paramref name="pictures"/> by its resolved path and the use it has; one it gives no picture for is
    /// said in the material's notes.</summary>
    public static MaterialXDocument Read(string text, string folder, Func<string, PictureUse, Handle<Picture>> pictures)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(pictures);
        var notes = new List<string>();
        var root = MaterialXElement.Parse(text, notes);
        if (root is null) return new MaterialXDocument(MaterialXStatus.BadDocument, [], notes);
        if (root.Tag != MaterialXElement.RootTag)
        {
            notes.Add($"it is not a MaterialX document: its root is <{root.Tag}>");
            return new MaterialXDocument(MaterialXStatus.BadDocument, [], notes);
        }
        var surfaces = new List<MaterialXSurface>();
        foreach (var child in root.Children)
        {
            if (child.Tag != "surfacematerial" || child.Attribute("name") is not { } name) continue;
            if (child.Input("surfaceshader")?.Attribute("nodename") is not { } shaderName) continue;
            if (root.Named(shaderName) is not { } shader)
            {
                notes.Add($"the material {name}'s shader {shaderName} is not in the document");
                continue;
            }
            if (MaterialXSurfaces.Read(root, shader, name, folder, pictures) is { } surface) surfaces.Add(surface);
            else notes.Add($"the material {name} is a {shader.Tag}, which is not read");
        }
        if (surfaces.Count == 0)
            foreach (var child in root.Children)
                if (child.Attribute("name") is { } name && MaterialXSurfaces.Read(root, child, name, folder, pictures) is { } surface) surfaces.Add(surface);
        if (surfaces.Count > 0) return new MaterialXDocument(MaterialXStatus.Read, surfaces, notes);
        notes.Add("it has no surface of a kind read here");
        return new MaterialXDocument(MaterialXStatus.NoMaterial, [], notes);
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
        return Read(text, Path.GetDirectoryName(file) ?? "", (picture, use) =>
        {
            if (!kept.TryGetValue((picture, use), out var handle)) kept[(picture, use)] = handle = LoadPicture(picture, use, resources);
            return handle;
        });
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
