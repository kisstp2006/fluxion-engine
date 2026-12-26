// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Image;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the project says of the pictures surfaces are drawn with, where a picture's own <c>.import</c> does not.</summary>
/// <param name="MaxSize">The longest side one is kept at; nought for as large as it is.</param>
/// <param name="InMemory">Whether its texels stay in the program's own memory beside the graphics card's.</param>
public readonly record struct PictureLimits(int MaxSize = 0, bool Uncompressed = false, bool InMemory = false)
{
    public static PictureLimits Of(RenderingSettings settings) => new(settings.TextureMaxSize, !settings.TextureCompression, settings.KeepPicturesInMemory);

    /// <summary>What a picture is kept at that says this of itself.</summary>
    public PictureLimits With(PictureCompression compression, int maxSize) =>
        new(maxSize > 0 ? maxSize : MaxSize, compression == PictureCompression.Project ? Uncompressed : compression == PictureCompression.Uncompressed, InMemory);
}

/// <summary>Reads the project's pictures (PNG, JPEG, TGA and every other there is a <see cref="PictureFormat"/> for) for the 3D renderer, on any
/// thread: decoded, their smaller levels made and compressed as an imported model's are, BC7 for colours and numbers,
/// BC5 for normal maps and BC6H for light past white (<see cref="PictureFormat.HoldsLight"/>, a <c>.hdr</c>), as each one's <c>.import</c> says (<see cref="PictureImport"/>) and the project where that does not, and
/// kept so on disk for the next run (<see cref="PictureCache"/>). One asked for by many at once - a hundred models of one
/// room - is read once and shared for as long as anything holds it.</summary>
public sealed class PictureFiles
{
    private readonly GameFiles _files;
    private readonly SharedReads<(string Path, PictureUse Use, PictureFilter Filter), Picture> _read;

    public PictureFiles(GameFiles files, PictureLimits limits = default)
    {
        (_files, Limits) = (files, limits);
        _read = new(asked => Kept(files.ReadBytes(asked.Path), asked.Path, asked.Use, asked.Filter));
    }

    /// <summary>What a picture read as something else than a colour is kept by, after its path.</summary>
    internal const char UseMark = '#';
    /// <summary>The texels a side of a compressed block, and the smallest side worth compressing.</summary>
    private const int BlockSide = 4, SmallestCompressed = 16;

    /// <summary>Whether the renderer has no table of pictures but an array of small ones: each picture is made ready for it too,
    /// and its file kept, from which another renderer's array would read it.</summary>
    internal bool ForArray { get; set; }
    /// <summary>How many texels across that array is by now (<see cref="SceneRenderer3D.PictureLayerSize"/>), asked on any thread.</summary>
    internal Func<int> LayerSide { get; set; } = static () => MaterialTable.DefaultLayerSide;


    /// <summary>What the project says of every picture.</summary>
    public PictureLimits Limits { get; }

    /// <summary>The picture at <paramref name="path"/> read as <paramref name="use"/> says; throws for a file that is not
    /// there or cannot be decoded. <paramref name="filter"/> is what the material says, which goes before the picture's own
    /// <c>.import</c>.</summary>
    public Picture Read(string path, PictureUse use, PictureFilter filter = PictureFilter.Project) => _read.Of((_files.Assets.PathOf(path) ?? path, use, filter));

    /// <summary>Forgets what was read of a file that changed: who asks next has it read again.</summary>
    internal void Forget(string path) => _read.Forget(asked => AssetDatabase.FileOf(asked.Path) == path);

    /// <summary>A picture from a file's bytes, as this or an earlier run made it.</summary>
    private Picture Kept(byte[] bytes, string name, PictureUse use, PictureFilter filter)
    {
        var import = ImportFile.Read<PictureImport>(_files, name);
        var sampling = SamplingOf(filter == PictureFilter.Project ? import.Filter : filter, import.Wrap);
        var asked = Limits.With(import.Compression, import.MaxSize);
        var side = LayerSide();
        var made = PictureCache.Of(bytes, MadeAs(name, bytes, use, asked), asked.InMemory, () => Made(bytes, name, use, sampling, asked));
        return new Picture(made.Width, made.Height, made.Format, made.Kept)
        {
            Name = name, Sampling = sampling, IsOfFile = true, Source = ForArray ? bytes : null,
            Layer = ForArray ? MaterialTable.LayerOf(bytes, name, isOfFile: true, side) : null,
        };
    }

    private static PictureSampling SamplingOf(PictureFilter filter, PictureWrap wrap) =>
        (filter == PictureFilter.Nearest ? PictureSampling.Nearest : PictureSampling.Smooth)
        | (wrap is PictureWrap.Clamp or PictureWrap.ClampU ? PictureSampling.ClampU : PictureSampling.Smooth)
        | (wrap is PictureWrap.Clamp or PictureWrap.ClampV ? PictureSampling.ClampV : PictureSampling.Smooth);

    /// <summary>The <c>.import</c> file of a picture that is read as <paramref name="sampling"/> says.</summary>
    public static byte[] ImportOf(PictureSampling sampling)
    {
        var (across, down) = (sampling.HasFlag(PictureSampling.ClampU), sampling.HasFlag(PictureSampling.ClampV));
        var wrap = across && down ? "clamp" : across ? "clamp_u" : down ? "clamp_v" : "repeat";
        return System.Text.Encoding.UTF8.GetBytes($$"""{ "filter": "{{(sampling.HasFlag(PictureSampling.Nearest) ? "nearest" : "linear")}}", "wrap": "{{wrap}}" }""");
    }

    /// <summary>What decides, beside its file, how a picture is made: its use alone, as it always was, unless it is made smaller
    /// or not compressed, or its file is of a format that is not the engine's.</summary>
    private static string MadeAs(string name, byte[] bytes, PictureUse use, PictureLimits asked)
    {
        var madeAs = use.ToString();
        if (IsLight(name, bytes, use)) madeAs += " light";
        if (asked.Uncompressed) madeAs += " uncompressed";
        if (asked.MaxSize > 0 && PictureFormats.SizeOf(name, bytes) is var (width, height) && Math.Max(width, height) > asked.MaxSize) madeAs += $" at most {asked.MaxSize}";
        return madeAs + PictureFormats.MarkOf(name);
    }

    /// <summary>The name a picture is kept by in a resource manager: its path, and what else it is read as. One inside a file always says that,
    /// as the bare name is what the file's own importer keeps it by.</summary>
    public static string NameOf(string path, PictureUse use, PictureFilter filter = PictureFilter.Project) =>
        use == PictureUse.Colour && filter == PictureFilter.Project && !path.Contains(UseMark) ? path : $"{path}{UseMark}{use}{(int)filter}";

    /// <summary>A name's path, and what it says a picture is read as; false for a picture that was not read here, as one a model's importer
    /// made.</summary>
    internal static bool TryParse(string name, out string path, out PictureUse use, out PictureFilter filter)
    {
        (path, use, filter) = (name, PictureUse.Colour, PictureFilter.Project);
        var mark = name.LastIndexOf(UseMark);
        if (mark < 0) return true;
        path = name[..mark];
        var said = name.AsSpan(mark + 1);
        return said.Length > 1 && char.IsLetter(said[0]) && Enum.TryParse(said[..^1], out use) && Enum.TryParse(said[^1..], out filter);
    }

    /// <summary>Whether a colour is light past white; of numbers and normals there is none.</summary>
    private static bool IsLight(string name, byte[] bytes, PictureUse use) => use == PictureUse.Colour && PictureFormats.HoldsLight(name, bytes);

    private static Picture OfLight(byte[] bytes, string name, PictureSampling sampling, PictureLimits limits)
    {
        var decoded = PictureFormats.DecodeLight(name, bytes);
        var isWholeBlocks = ((decoded.Width | decoded.Height) & (BlockSide - 1)) == 0 && Math.Min(decoded.Width, decoded.Height) >= SmallestCompressed;
        var (width, height, format, levels) = LightPictures.Made(decoded, limits.MaxSize, !limits.Uncompressed && isWholeBlocks);
        return new Picture(width, height, format, levels) { Name = name, Sampling = sampling, Source = bytes };
    }

    /// <summary>A picture from a file's bytes.</summary>
    public static Picture Made(byte[] bytes, string name, PictureUse use, PictureSampling sampling = PictureSampling.Smooth, PictureLimits limits = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (IsLight(name, bytes, use)) return OfLight(bytes, name, sampling, limits);
        var decoded = PictureFormats.Decode(name, bytes);
        var plain = Picture.FromRgba(decoded.Width, decoded.Height, decoded.Pixels, sampling, linear: use != PictureUse.Colour).AtMost(limits.MaxSize);
        var (width, height) = (plain.Width, plain.Height);
        if (limits.Uncompressed || ((width | height) & (BlockSide - 1)) != 0 || Math.Min(width, height) < SmallestCompressed)
            return new Picture(width, height, plain.Format, plain.Kept) { Name = name, Sampling = sampling };
        var (blocks, format) = use switch
        {
            PictureUse.Colour => (TextureFormat.Bc7Srgb, Format.Bc7RgbaUnormSrgb),
            PictureUse.Normal => (TextureFormat.Bc5, Format.Bc5RgUnorm),
            _ => (TextureFormat.Bc7, Format.Bc7RgbaUnorm),
        };
        var levels = new byte[plain.Levels.Length][];
        Parallel.For(0, levels.Length, BackgroundWork.SharedAlike, level =>
        {
            var (across, down) = (Math.Max(width >> level, 1), Math.Max(height >> level, 1));
            levels[level] = new byte[ImportedModel.CompressedSize(blocks, across, down)];
            ImportedModel.Compress<byte>(blocks, plain.Levels[level], across, down, levels[level]);
        });
        return new Picture(width, height, format, levels) { Name = name, Sampling = sampling, Source = bytes };
    }
}

/// <summary>Reads a picture a scene or a script names by its id, as a colour.</summary>
internal sealed class PictureLoader(PictureFiles pictures) : ResourceLoader<Picture, Picture>
{
    public override IReadOnlyList<string> Endings => PictureFormats.Endings;

    public override bool Reloads(string part) => part.Length == 0 || PictureFiles.TryParse(PictureFiles.UseMark + part, out _, out _, out _);

    public override string FileOf(string name) => PictureFiles.TryParse(name, out var path, out _, out _) ? path : name;

    public override void Reloading(string path) => pictures.Forget(path);

    public override bool MakeReady(Picture made, Picture before, long until)
    {
        foreach (var table in before.Places.Tables)
            if (table is MaterialTable materials && !materials.MakeReady(made, until)) return false;
        return true;
    }

    protected override Picture Decode(byte[] bytes, string path)
    {
        return PictureFiles.TryParse(path, out var file, out var use, out var filter) ? pictures.Read(file, use, filter) : pictures.Read(path, PictureUse.Colour);
    }

    protected override Picture Create(Picture decoded, string path) => decoded;

    public override void Release(Picture resource)
    {
        resource.OnLetGo();
        base.Release(resource);
    }
}
