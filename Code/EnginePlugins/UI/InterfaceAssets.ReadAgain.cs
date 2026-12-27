// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Image;
using Fluxion.Rhi;
using Font = Fluxion.RendererCore.Fonts.Font;
using PictureFormats = Fluxion.Core.Graphics.PictureFormats;

namespace Fluxion.Plugins.UI;

// Fonts and pictures whose files changed, read again into the slots they have. Every frame is laid out anew, so that is all it takes.
internal sealed partial class InterfaceAssets : IReloader
{
    /// <summary>Faces another took the place of, which the batcher knows until it is told of the others.</summary>
    private readonly List<Font> _olderFaces = [];

    /// <summary>The <c>res://</c> file of a name a control or a theme gives, that may be an id.</summary>
    internal static string FileOf(GameFiles files, string name) => files.Assets.PathOf(name) ?? name;

    IEnumerable<string> IReloader.Files => _fonts.Keys.Concat(_pictures.Keys).Select(name => FileOf(Files, name));

    ReloadWork? IReloader.Reload(string path)
    {
        if (_fonts.Keys.Any(name => FileOf(Files, name) == path)) return new ReloadedFont(this, path);
        return _pictures.Keys.Any(name => FileOf(Files, name) == path) ? new ReloadedPicture(this, path) : null;
    }

    private sealed class ReloadedFont(InterfaceAssets assets, string path) : ReloadWork
    {
        private byte[] _file = [];
        private Font? _made;

        public override void Read()
        {
            _file = assets.Files.ReadBytes(path);
            _made = new Font(_file);
        }

        public override bool Take(long until)
        {
            foreach (var (name, slot) in assets._fonts.ToArray())
            {
                if (FileOf(assets.Files, name) != path) continue;
                // One that could not be read before is asked for again.
                if (slot == 0 && name != assets._firstName) assets._fonts.Remove(name);
                else
                {
                    assets._olderFaces.Add(assets._faces[slot]);
                    assets._faces[slot] = _made ?? new Font(_file);
                    _made = null;
                }
            }
            assets._fontCount = -1;
            LetGo();
            return true;
        }

        public override void LetGo() => _made?.Dispose();
    }

    private sealed class ReloadedPicture(InterfaceAssets assets, string path) : ReloadWork
    {
        private DecodedImage? _image;

        public override void Read() => _image = PictureFormats.Read(assets.Files, path);

        public override bool Take(long until)
        {
            foreach (var (name, picture) in assets._pictures.ToArray())
            {
                if (FileOf(assets.Files, name) != path) continue;
                if (picture is not { } held)
                {
                    assets._pictures.Remove(name);
                    continue;
                }
                var (width, height) = ((uint)_image!.Width, (uint)_image.Height);
                assets._device!.Destroy(new Texture(assets._textures[(int)held.Slot]));
                assets._textures[(int)held.Slot] = assets.MakeTexture(width, height, _image.Pixels, path).Bits;
                assets._pictures[name] = held with { Width = width, Height = height };
            }
            assets._textureCount = -1;
            return true;
        }
    }
}
