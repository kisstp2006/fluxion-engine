// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Rhi;
using Fluxion.Gui;
using static Fluxion.Gui.GuiColor;

namespace Fluxion.ProjectWizard;

using Gui = Fluxion.Gui.Gui;

internal sealed class WizardArt(GraphicsDevice? graphics) : IDisposable
{
    internal static readonly Vector4 Text = FromBytes(232, 237, 247);
    internal static readonly Vector4 Muted = FromBytes(155, 169, 191);
    internal static readonly Vector4 Error = FromBytes(255, 157, 145);
    internal static readonly Vector4 Accent = FromBytes(108, 225, 199);

    internal static void Style()
    {
        var style = Gui.GetStyle();
        style.WindowPadding = new(0, 0);
        style.WindowBorderSize = style.WindowRounding = 0;
        style.FramePadding = new(12, 9);
        style.FrameRounding = 6;
        style.ItemInnerSpacing = new(9, 6);
        var colors = style.Colors;
        colors[(int)GuiCol.Text] = Text;
        colors[(int)GuiCol.WindowBg] = FromBytes(16, 20, 29);
        colors[(int)GuiCol.FrameBg] = FromBytes(32, 40, 55);
        colors[(int)GuiCol.FrameBgHovered] = FromBytes(42, 52, 70);
        colors[(int)GuiCol.FrameBgActive] = FromBytes(47, 59, 78);
        colors[(int)GuiCol.Button] = FromBytes(44, 55, 74);
        colors[(int)GuiCol.ButtonHovered] = FromBytes(58, 72, 94);
        colors[(int)GuiCol.ButtonActive] = FromBytes(36, 44, 58);
        colors[(int)GuiCol.Separator] = FromBytes(44, 53, 70);
        colors[(int)GuiCol.CheckMark] = colors[(int)GuiCol.NavCursor] = Accent;
    }

    private readonly Dictionary<string, (Texture Texture, Vector2 Size)> _textures = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string LogoPath = Path.Combine(AppContext.BaseDirectory, "Artwork", "logo.png");

    internal void Logo()
    {
        var left = Gui.GetCursorScreenPos();
        if (!DrawImage(LogoPath, left + new Vector2(76, 0), new(168, 56)))
            Gui.GetWindowDrawList().AddText(left - new Vector2(0, 8), Pack(Text), "Fluxion Engine");
    }

    private bool DrawImage(string path, Vector2 center, Vector2 bounds)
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

    internal bool Card(ProjectCatalog catalog, ProjectStarter starter, bool selected, float width)
    {
        var origin = Gui.GetCursorScreenPos();
        var size = new Vector2(width, 136);
        var pressed = Gui.InvisibleButton("##starter-" + starter.Id, size, GuiButtonFlags.AllowWhenBlockedByActiveItem);
        var hover = Gui.IsItemHovered();
        var draw = Gui.GetWindowDrawList();
        var color = selected ? Pack(Accent) : hover ? Pack(Muted) : Pack(55, 65, 84);
        draw.AddRectFilled(origin, origin + size, selected ? Pack(24, 48, 53) : hover ? Pack(37, 46, 61) : Pack(26, 32, 45), 10);
        draw.AddRect(origin, origin + size, color, 10, thickness: selected ? 2 : 1);
        var radio = origin + new Vector2(width - 20, 20);
        draw.AddCircle(radio, 7, color, thickness: 1.5f);
        if (selected) draw.AddCircleFilled(radio, 4, color);
        DrawImage(Path.Combine(catalog.ArtworkFolder, starter.Id + ".png"), origin + new Vector2(width / 2, 41), new(68));
        draw.AddText(origin + new Vector2(16, 81), selected ? Pack(Accent) : Pack(Text), starter.Name);
        draw.AddText(null, 14, origin + new Vector2(16, 105), Pack(Muted), starter.Description, width - 28);
        return pressed;
    }

    public void Dispose()
    {
        foreach (var art in _textures.Values)
            if (!art.Texture.IsNone) graphics!.Device.Destroy(art.Texture);
        _textures.Clear();
    }
}
