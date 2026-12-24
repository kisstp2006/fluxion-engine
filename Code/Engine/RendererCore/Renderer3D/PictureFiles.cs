// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Image;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Reads the project's pictures (PNG, JPEG, TGA and the rest fluxion-image decodes) for the 3D renderer, on any
/// thread: decoded, their smaller levels made and compressed as an imported model's are, BC7 for colours and numbers and
/// BC5 for normal maps, and kept so on disk for the next run (<see cref="PictureCache"/>). One asked for by many at once - a hundred models of one room - is read once and shared for as
/// long as anything holds it.</summary>
public sealed class PictureFiles(GameFiles files)
{
    /// <summary>What a picture read as something else than a colour is kept by, after its path.</summary>
    private const char UseMark = '#';
    /// <summary>The texels a side of a compressed block, and the smallest side worth compressing.</summary>
    private const int BlockSide = 4, SmallestCompressed = 16;

    /// <summary>Whether the renderer has no table of pictures but an array of small ones: each picture is made ready for it too,
    /// and its file kept, from which another renderer's array would read it.</summary>
    internal bool ForArray { get; set; }

    private readonly ConcurrentDictionary<(string Path, PictureUse Use, PictureSampling Sampling), WeakReference<Lazy<Picture>>> _read = new();

    /// <summary>The picture at <paramref name="path"/> read as <paramref name="use"/> says; throws for a file that is not
    /// there or cannot be decoded.</summary>
    public Picture Read(string path, PictureUse use, PictureSampling sampling = PictureSampling.Smooth)
    {
        var key = (files.Assets.PathOf(path) ?? path, use, sampling);
        while (true)
        {
            var fresh = new Lazy<Picture>(() => Kept(files.ReadBytes(key.Item1), key.Item1, use, sampling));
            var held = _read.GetOrAdd(key, _ => new WeakReference<Lazy<Picture>>(fresh));
            if (held.TryGetTarget(out var reading) || _read.TryUpdate(key, new WeakReference<Lazy<Picture>>(reading = fresh), held))
            {
                // The picture itself keeps what read it, so that the next to ask finds both or neither.
                var picture = reading.Value;
                picture.Reading = reading;
                return picture;
            }
        }
    }

    /// <summary>A picture from a file's bytes, as this or an earlier run made it.</summary>
    private Picture Kept(byte[] bytes, string name, PictureUse use, PictureSampling sampling)
    {
        var made = PictureCache.Of(bytes, use.ToString(), () => Made(bytes, name, use, sampling));
        return new Picture(made.Width, made.Height, made.Format, made.Levels)
        {
            Name = name, Sampling = sampling, Source = ForArray ? bytes : null,
            Layer = ForArray ? PictureCache.Of(bytes, MaterialTable.LayerName, () => MaterialTable.LayerOf(bytes, name)).Levels : null,
        };
    }

    /// <summary>The name a picture is kept by in a resource manager: its path, and what else it is read as.</summary>
    public static string NameOf(string path, PictureUse use, PictureSampling sampling) =>
        use == PictureUse.Colour && sampling == PictureSampling.Smooth ? path : $"{path}{UseMark}{use}{(int)sampling}";

    /// <summary>A picture from a file's bytes.</summary>
    public static Picture Made(byte[] bytes, string name, PictureUse use, PictureSampling sampling = PictureSampling.Smooth)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var decoded = Image.Image.Decode(bytes);
        var plain = Picture.FromRgba(decoded.Width, decoded.Height, decoded.Pixels, sampling, linear: use != PictureUse.Colour);
        var (width, height) = (plain.Width, plain.Height);
        if (((width | height) & (BlockSide - 1)) != 0 || Math.Min(width, height) < SmallestCompressed)
            return new Picture(width, height, plain.Format, plain.Levels) { Name = name, Sampling = sampling };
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
    public override IReadOnlyList<string> Endings => PictureEndings.All;

    protected override Picture Decode(byte[] bytes, string path) => pictures.Read(path, PictureUse.Colour);

    protected override Picture Create(Picture decoded, string path) => decoded;

    public override void Release(Picture resource)
    {
        resource.OnLetGo();
        base.Release(resource);
    }
}
