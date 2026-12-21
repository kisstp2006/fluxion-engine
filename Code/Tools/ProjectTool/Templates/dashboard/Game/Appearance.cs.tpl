using System.Numerics;
using Fluxion.Gui;
using Im = Fluxion.Gui.Gui;
using static Fluxion.Gui.GuiColor;

namespace {{Namespace}};

internal static class Appearance
{
    internal static readonly uint Ink = Pack(28, 36, 61), Muted = Pack(93, 107, 136);
    internal static readonly uint Paper = Pack(255, 255, 255), Canvas = Pack(244, 246, 252);
    internal static readonly uint Accent = Pack(91, 73, 220), Line = Pack(225, 230, 241);
    internal static readonly uint Rail = Pack(25, 30, 55), Soft = Pack(235, 232, 255);

    internal static (uint Ink, uint Fill) Badge(Stage stage) => stage switch
    {
        Stage.Active => (Pack(76, 62, 201), Soft),
        Stage.Completed => (Pack(13, 118, 94), Pack(218, 247, 235)),
        _ => (Pack(151, 87, 21), Pack(255, 240, 212)),
    };

    internal static void Apply()
    {
        var style = Im.GetStyle();
        style.WindowPadding = Vector2.Zero;
        style.WindowBorderSize = style.WindowRounding = 0;
        style.FramePadding = new(14, 11);
        style.FrameRounding = 8;
        var colors = style.Colors;
        colors[(int)GuiCol.WindowBg] = Unpack(Canvas);
        colors[(int)GuiCol.Text] = Unpack(Ink);
        colors[(int)GuiCol.TextDisabled] = Unpack(Muted);
        colors[(int)GuiCol.FrameBg] = Unpack(Canvas);
        colors[(int)GuiCol.FrameBgHovered] = colors[(int)GuiCol.FrameBgActive] = Unpack(Soft);
        colors[(int)GuiCol.SliderGrab] = colors[(int)GuiCol.SliderGrabActive] = Unpack(Accent);
        colors[(int)GuiCol.Button] = Unpack(Accent);
        colors[(int)GuiCol.ButtonHovered] = FromBytes(109, 91, 237);
        colors[(int)GuiCol.ButtonActive] = FromBytes(72, 55, 190);
    }

    internal static void Rect(float x, float y, float width, float height, uint color, float radius = 0) =>
        Im.GetWindowDrawList().AddRectFilled(new(x, y), new(x + width, y + height), color, radius);

    internal static void Text(float x, float y, string value, uint color, GuiFont? font = null, float size = 16) =>
        Im.GetWindowDrawList().AddText(Im.GetFrameCount() > 1 ? font : null, size, new(x, y), color, value);

    internal static void Fit(float x, float y, float width, string text)
    {
        var length = text.Length;
        while (length > 0 && Im.CalcTextSize(text.AsSpan(0, length)).X > width - 18) length--;
        Text(x, y, length == text.Length ? text : text[..length] + "...", Ink);
    }

    internal static bool Action(float x, float y, float width, string label, bool primary = false)
    {
        Im.SetCursorPos(new(x, y));
        Im.PushStyleColor(GuiCol.Text, primary ? Paper : Ink);
        if (!primary)
        {
            Im.PushStyleColor(GuiCol.Button, Canvas);
            Im.PushStyleColor(GuiCol.ButtonHovered, Soft);
            Im.PushStyleColor(GuiCol.ButtonActive, Line);
        }
        var pressed = Im.Button(label, new(width, 38));
        Im.PopStyleColor(primary ? 1 : 4);
        return pressed;
    }
}
