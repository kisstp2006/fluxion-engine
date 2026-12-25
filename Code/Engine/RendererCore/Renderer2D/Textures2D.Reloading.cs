// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Image;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>A picture's file as it is read on any thread: its texels, and how it is brought in.</summary>
internal sealed record PictureFile(string Path, DecodedImage Picture, PictureImport Import)
{
    public static PictureFile Read(GameFiles files, string path) =>
        new(files.Assets.PathOf(path) ?? path, PictureFormats.Read(files, path), ImportFile.Read<PictureImport>(files, path));
}

// Pictures whose files changed, read again and exchanged under the ids they have.
public sealed partial class Textures2D : IReloader
{
    /// <summary>How much of a picture goes to the graphics card in a frame: about a millisecond's worth. With more, the
    /// frame could come to wait for the card.</summary>
    private const int BytesAFrame = 4 << 20;
    private int _reloads;

    IEnumerable<string> IReloader.Files
    {
        get
        {
            for (var index = 0; index < _count; index++)
                if (FileOf(index) is { } file) yield return file;
        }
    }

    /// <summary>The file a texture is of, wherever it is by now.</summary>
    private string? FileOf(int index)
    {
        ref readonly var entry = ref _entries[index];
        return !entry.Live ? null : entry.Asset.IsNone ? entry.File : _files.Assets.PathOf(entry.Asset) ?? entry.File;
    }

    ReloadWork? IReloader.Reload(string path)
    {
        for (var index = 0; index < _count; index++)
            if (FileOf(index) == path) return new ReloadedPicture(this, path, ++_reloads);
        return null;
    }

    /// <summary>A picture read again. Its texels go into a new texture a bit each frame, and then all that show it show that:
    /// what is loaded again and again is one after another.</summary>
    private sealed class ReloadedPicture(Textures2D textures, string path, int number) : ReloadWork
    {
        private PictureFile? _file;
        private Texture _made;
        private uint _rowsWritten;
        /// <summary>The first of the textures not looked at yet.</summary>
        private int _next = 1;

        public override void Read() => _file = PictureFile.Read(textures._files, path);

        public override bool Take(long until)
        {
            var (_, picture, import) = _file!;
            var (width, height) = ((uint)picture.Width, (uint)picture.Height);
            for (; _next < textures._count; _next++)
            {
                if (textures.FileOf(_next) != path || textures._entries[_next].Reload >= number) continue;
                if (textures._device is { } device && !Fill(device, picture, until)) return false;
                var held = textures._entries[_next].Held;
                if (textures._device is not null)
                {
                    textures._device.Destroy(held.Gpu);
                    held.Gpu = _made;
                    _made = default;
                }
                held.IsOther = false;
                for (var index = 1; index < textures._count; index++)
                {
                    ref var entry = ref textures._entries[index];
                    if (!entry.Live || entry.Held != held) continue;
                    (entry.UsualFilter, entry.UsualWrap) = textures.UsualOf(import);
                    (entry.Filter, entry.Wrap) = (entry.AskedFilter ?? entry.UsualFilter, entry.AskedWrap ?? entry.UsualWrap);
                    entry.Sampler = textures.SamplerFor(entry.Filter, entry.Wrap);
                    (entry.Width, entry.Height, entry.Solid, entry.Reload) = (width, height, null, number);
                }
                textures.Join(held);
            }
            LetGo();
            return true;
        }

        /// <summary>Some more rows into the new texture; true once it has them all.</summary>
        private bool Fill(Device device, DecodedImage picture, long until)
        {
            var (width, height) = ((uint)picture.Width, (uint)picture.Height);
            if (_made.IsNone)
            {
                _made = device.CreateTexture(DescOf(width, height), label: CardLabel + path);
                _rowsWritten = 0;
                // Room for a large one takes its own time.
                if (Stopwatch.GetTimestamp() >= until) return false;
            }
            var rowBytes = (int)width * BytesPerPixel;
            var rows = Math.Min((uint)Math.Max(BytesAFrame / rowBytes, 1), height - _rowsWritten);
            device.WriteTexture(_made, picture.Pixels.AsSpan((int)_rowsWritten * rowBytes, (int)rows * rowBytes), new TextureRegion(0, 0, _rowsWritten, 0, width, rows, 1));
            _rowsWritten += rows;
            return _rowsWritten == height;
        }

        public override void LetGo()
        {
            if (!_made.IsNone) textures._device?.Destroy(_made);
            (_made, _file) = (default, null);
        }
    }
}
