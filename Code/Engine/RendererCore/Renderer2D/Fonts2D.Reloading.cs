// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using FontFile = Fluxion.RendererCore.Fonts.Font;

namespace Fluxion.Renderer2D;

// Fonts whose files changed, read again and exchanged under the ids they have.
public sealed partial class Fonts2D : IReloader
{
    /// <summary>The file a font is of, wherever it is by now; null for one given as bytes, and for the system's.</summary>
    private string? FileOf(int index) => _assets[index].IsNone ? _paths[index] : _files.Assets.PathOf(_assets[index]) ?? _paths[index];

    IEnumerable<string> IReloader.Files => Enumerable.Range(0, _faces.Count).Select(FileOf).OfType<string>();

    ReloadWork? IReloader.Reload(string path)
    {
        for (var index = 0; index < _faces.Count; index++)
            if (FileOf(index) == path) return new ReloadedFont(this, path);
        return null;
    }

    private sealed class ReloadedFont(Fonts2D fonts, string path) : ReloadWork
    {
        private byte[] _file = [];
        private FontFile? _made;

        public override void Read()
        {
            _file = fonts._files.ReadBytes(path);
            _made = new FontFile(_file);
        }

        public override bool Take(long until)
        {
            for (var index = 0; index < fonts._faces.Count; index++)
            {
                if (fonts.FileOf(index) != path) continue;
                fonts._faces[index]?.Dispose();
                fonts._faces[index] = new FontFace(fonts, _made ?? new FontFile(_file), fonts._device);
                _made = null;
            }
            // Letters that others lack may be of it.
            fonts._fallbackFiles = null;
            foreach (var face in fonts._faces) face?.ForgetLetters();
            return true;
        }

        public override void LetGo() => _made?.Dispose();
    }
}
