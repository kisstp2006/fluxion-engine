// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Gui;
using Fluxion.Rhi;

namespace Fluxion.ProjectWizard;

using Gui = Fluxion.Gui.Gui;

/// <summary>The logo and the starters' previews, each read and put on the GPU when first drawn.</summary>
internal sealed class Pictures(GraphicsDevice? graphics) : IDisposable
{
    internal static readonly string Logo = Path.Combine(AppContext.BaseDirectory, "Artwork", "logo.png");
    private readonly Dictionary<string, (Texture Texture, Vector2 Size)> _textures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Draws a picture as large as fits, around <paramref name="center"/>; false when there is none to draw.</summary>
    internal bool Draw(string path, Vector2 center, Vector2 bounds)
    {
        if (graphics is null) return false;
        if (!_textures.TryGetValue(path, out var art))
        {
            try
            {
                var image = Image.Image.DecodeFile(path);
                art.Size = new(image.Width, image.Height);
                art.Texture = graphics.Device.CreateTexture(new TextureDesc
                {
                    Width = (uint)image.Width, Height = (uint)image.Height,
                    Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
                }, image.Pixels, Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or Image.ImageException)
            {
                // A missing or unreadable optional preview must not prevent project creation.
                art = default;
            }
            _textures[path] = art;
        }
        if (art.Texture.IsNone) return false;
        var scale = bounds / art.Size;
        var half = art.Size * (Math.Min(scale.X, scale.Y) / 2);
        Gui.GetWindowDrawList().AddImage(GuiRhiRenderer.TextureId(art.Texture), center - half, center + half);
        return true;
    }

    public void Dispose()
    {
        foreach (var art in _textures.Values)
            if (!art.Texture.IsNone) graphics!.Device.Destroy(art.Texture);
        _textures.Clear();
    }
}
