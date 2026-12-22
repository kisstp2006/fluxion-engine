// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Gui;
using static Fluxion.Gui.GuiColor;

namespace Fluxion.ProjectWizard;

using Gui = Fluxion.Gui.Gui;

internal enum Icon { None, Grid, Folder, Search, Check, Plus, Code, Engine }

internal enum ButtonKind { Plain, Primary, Quiet }

/// <summary>The wizard's colours, fonts and small widgets.</summary>
internal static class Look
{
    /// <summary>The rounding of large things, cards and boxes, and of the smallest, chips and ticks.</summary>
    internal const float CardRounding = 7, ChipRounding = 4;
    internal const float ButtonHeight = 34, LargeButtonHeight = 36, RowHeight = 32, ToggleHeight = 28, ChipHeight = 18;
    /// <summary>An icon's side, the room it takes before a word, and the room it takes in a field.</summary>
    private const float IconSide = 16, IconRoom = 24, FieldIconRoom = 32;
    private const float ScrollbarWidth = 10, FocusedLine = 1.5f, ChipPadding = 6;
    /// <summary>From a row's edge to its icon's middle and its word, and from its end to its chip.</summary>
    private const float RowIcon = 18, RowText = 36, RowEnd = 8;
    /// <summary>From a toggle's edge to its box and its word.</summary>
    private const float ToggleBox = 8, ToggleText = 34;
    private static readonly Vector2 FieldPadding = new(10, 8);
    internal static readonly uint Ground = Pack(12, 13, 15), Surface = Pack(19, 20, 23), Panel = Pack(26, 28, 33),
        Raised = Pack(36, 38, 45), Hover = Pack(46, 49, 57), Line = Pack(38, 40, 46), Edge = Pack(58, 61, 70),
        Text = Pack(240, 242, 245), Dim = Pack(152, 157, 167), Faint = Pack(116, 121, 131),
        Accent = Pack(50, 115, 235), AccentHover = Pack(74, 134, 245), AccentText = Pack(104, 156, 250),
        Selected = Pack(31, 55, 104), Good = Pack(61, 190, 100), Bad = Pack(240, 98, 112);

    internal const float Rounding = 5;
    // A click on another widget must also commit the text field being edited.
    private const GuiButtonFlags Click = GuiButtonFlags.AllowWhenBlockedByActiveItem;
    private const float Tiny = 11, Small = 12, Body = 14, Large = 16, Huge = 22;
    private static GuiFont? _regular, _strong, _title;

    internal static GuiFont? Strong => _strong;

    /// <summary>Adds the fonts on the first frame, which draws nothing: they are ready from the next one, and then this
    /// is true.</summary>
    internal static bool Begin()
    {
        if (_regular is not null) return true;
        var atlas = Gui.GetCurrentContext()!.FontAtlas;
        var fonts = Path.Combine(AppContext.BaseDirectory, "Fonts");
        var config = new GuiFontConfig { GlyphsOnDemand = true };
        _regular = atlas.AddFontFromFile(Path.Combine(fonts, "Inter-Regular.ttf"), Body, config);
        _strong = atlas.AddFontFromFile(Path.Combine(fonts, "Inter-SemiBold.ttf"), Body, config);
        _title = atlas.AddFontFromFile(Path.Combine(fonts, "Inter-SemiBold.ttf"), Huge, config);
        Gui.GetIO().FontDefault = _regular;
        Style();
        return false;
    }

    private static void Style()
    {
        var style = Gui.GetStyle();
        style.WindowPadding = Vector2.Zero;
        style.WindowBorderSize = style.WindowRounding = style.ChildBorderSize = 0;
        style.FramePadding = FieldPadding;
        style.FrameRounding = Rounding;
        style.FrameBorderSize = 1;
        style.ScrollbarSize = ScrollbarWidth;
        style.ScrollbarRounding = ScrollbarWidth / 2;
        void Set(GuiCol index, uint color) => style.Colors[(int)index] = Unpack(color);
        Set(GuiCol.Text, Text);
        Set(GuiCol.TextDisabled, Faint);
        Set(GuiCol.WindowBg, Ground);
        Set(GuiCol.ChildBg, 0);
        Set(GuiCol.PopupBg, Raised);
        Set(GuiCol.Border, Edge);
        Set(GuiCol.FrameBg, Ground);
        Set(GuiCol.FrameBgHovered, Ground);
        Set(GuiCol.FrameBgActive, Ground);
        Set(GuiCol.ScrollbarBg, 0);
        Set(GuiCol.ScrollbarGrab, Raised);
        Set(GuiCol.ScrollbarGrabHovered, Hover);
        Set(GuiCol.ScrollbarGrabActive, Edge);
        Set(GuiCol.TextSelectedBg, Selected);
        Set(GuiCol.NavCursor, Accent);
        Set(GuiCol.InputTextCursor, Text);
    }

    // Text

    internal static void Label(Vector2 at, string text, uint color, GuiFont? font = null, float size = Body, float wrap = 0) =>
        Gui.GetWindowDrawList().AddText(font ?? _regular, size, at, color, text, wrap);

    internal static void Title(Vector2 at, string text) => Label(at, text, Text, _title, Huge);
    internal static void Heading(Vector2 at, string text) => Label(at, text, Text, _strong, Large);
    internal static void Section(Vector2 at, string text) => Label(at, text.ToUpperInvariant(), AccentText, _strong, Tiny);
    internal static void Note(Vector2 at, string text, uint color, float wrap = 0) => Label(at, text, color, null, Small, wrap);

    internal static Vector2 Measure(string text, float size = Body, float wrap = 0, GuiFont? font = null) =>
        (font ?? _regular)!.CalcTextSizeA(size, float.MaxValue, wrap, text, out _);

    internal static float NoteHeight(string text, float wrap) => Measure(text, Small, wrap).Y;

    /// <summary>A path cut at its start, where it says least, to fit <paramref name="width"/>.</summary>
    internal static string Shorten(string path, float width, float size = Small)
    {
        if (Measure(path, size).X <= width) return path;
        int low = 0, high = path.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Measure("…" + path[middle..], size).X <= width) high = middle;
            else low = middle + 1;
        }
        return "…" + path[low..];
    }

    // Widgets

    internal static bool Hit(string id, Vector2 at, Vector2 size, out bool hovered)
    {
        Gui.SetCursorScreenPos(at);
        var pressed = Gui.InvisibleButton(id, size, Click);
        hovered = Gui.IsItemHovered();
        return pressed;
    }

    internal static bool Button(string text, Vector2 at, float width, ButtonKind kind = ButtonKind.Plain, Icon icon = Icon.None,
        bool enabled = true, float height = ButtonHeight)
    {
        var size = new Vector2(width, height);
        Gui.BeginDisabled(!enabled);
        var pressed = Hit("##button-" + text, at, size, out var hovered);
        Gui.EndDisabled();
        hovered &= enabled;
        var draw = Gui.GetWindowDrawList();
        var (fill, edge) = kind switch
        {
            ButtonKind.Primary => (hovered ? AccentHover : Accent, hovered ? AccentHover : Accent),
            ButtonKind.Quiet => (hovered ? Raised : 0u, 0u),
            _ => (hovered ? Hover : Raised, Edge),
        };
        if (!enabled) (fill, edge) = (Panel, Line);
        var color = enabled ? Text : Faint;
        draw.AddRectFilled(at, at + size, fill, Rounding);
        draw.AddRect(at, at + size, edge, Rounding);
        var font = kind == ButtonKind.Primary ? _strong : _regular;
        var text2 = Measure(text, Body, font: font);
        var mark = icon == Icon.None ? 0 : text.Length == 0 ? IconSide : IconRoom;
        var x = at.X + (width - text2.X - mark) / 2;
        if (icon != Icon.None) Draw(icon, new(x + IconSide / 2, at.Y + height / 2), color);
        Label(new(x + mark, at.Y + (height - text2.Y) / 2), text, color, font);
        return pressed && enabled;
    }

    internal static bool Field(string id, Vector2 at, float width, ref string value, string hint = "", bool wrong = false, Icon icon = Icon.None)
    {
        Gui.SetCursorScreenPos(at);
        Gui.SetNextItemWidth(width);
        Gui.PushStyleColor(GuiCol.Border, wrong ? Bad : Edge);
        if (icon != Icon.None) Gui.PushStyleVar(GuiStyleVar.FramePadding, FieldPadding with { X = FieldIconRoom });
        var changed = Gui.InputTextWithHint("##" + id, hint, ref value);
        if (icon != Icon.None) Gui.PopStyleVar();
        Gui.PopStyleColor();
        // An earlier widget must be able to take focus in one click on the next frame.
        Gui.SetItemAllowOverlap();
        var draw = Gui.GetWindowDrawList();
        if (Gui.IsItemActive()) draw.AddRect(at, at + new Vector2(width, Gui.GetFrameHeight()), wrong ? Bad : Accent, Rounding, thickness: FocusedLine);
        if (icon != Icon.None) Draw(icon, at + new Vector2((FieldIconRoom + 2) / 2, Gui.GetFrameHeight() / 2), Faint);
        return changed;
    }

    internal static bool NavigationRow(string text, int count, Icon icon, bool active, Vector2 at, float width)
    {
        var size = new Vector2(width, RowHeight);
        var pressed = Hit("##nav-" + text, at, size, out var hovered);
        if (active || hovered) Gui.GetWindowDrawList().AddRectFilled(at, at + size, active ? Selected : Raised, Rounding);
        var color = active || hovered ? Text : Dim;
        Draw(icon, at + new Vector2(RowIcon, RowHeight / 2), color);
        Label(at + new Vector2(RowText, (RowHeight - ChipHeight) / 2), text, color);
        Chip(at + new Vector2(width - RowEnd, (RowHeight - ChipHeight) / 2), count.ToString(), right: true);
        return pressed;
    }

    /// <summary>A small tag; gives its width. <paramref name="right"/> puts its right edge at the place given.</summary>
    internal static float Chip(Vector2 at, string text, bool right = false, uint? color = null)
    {
        var width = Measure(text, Tiny).X + 2 * ChipPadding;
        if (right) at.X -= width;
        Gui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(width, ChipHeight), Raised, ChipRounding);
        Label(at + new Vector2(ChipPadding, 2), text, color ?? Dim, null, Tiny);
        return width;
    }

    internal static bool Toggle(string id, string text, Vector2 at, float width, bool on, bool locked)
    {
        var pressed = Hit("##toggle-" + id, at, new(width, ToggleHeight), out var hovered);
        var draw = Gui.GetWindowDrawList();
        if (hovered) draw.AddRectFilled(at, at + new Vector2(width, ToggleHeight), Raised, Rounding);
        var box = at + new Vector2(ToggleBox, (ToggleHeight - IconSide) / 2);
        var end = box + new Vector2(IconSide);
        draw.AddRectFilled(box, end, on ? locked ? Selected : Accent : Ground, ChipRounding);
        if (!on) draw.AddRect(box, end, Edge, ChipRounding);
        else Draw(Icon.Check, (box + end) / 2, Text);
        Label(at + new Vector2(ToggleText, (ToggleHeight - ChipHeight) / 2), text, on ? Text : Dim);
        if (locked) Chip(at + new Vector2(width - RowEnd, (ToggleHeight - ChipHeight) / 2), "required", right: true);
        return pressed && !locked;
    }

    internal static void Rule(Vector2 at, float width) =>
        Gui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(width, 1), Line);

    /// <summary>An icon of 16 pixels around <paramref name="at"/>, drawn as lines so it is sharp at any scale.</summary>
    internal static void Draw(Icon icon, Vector2 at, uint color)
    {
        var draw = Gui.GetWindowDrawList();
        const float pen = 1.4f;
        void Path(ReadOnlySpan<Vector2> points, bool closed = false)
        {
            Span<Vector2> moved = stackalloc Vector2[points.Length];
            for (int i = 0; i < points.Length; i++) moved[i] = at + points[i];
            draw.AddPolyline(moved, color, closed ? GuiDrawFlags.Closed : GuiDrawFlags.None, pen);
        }
        switch (icon)
        {
            case Icon.Grid:
                foreach (var corner in (ReadOnlySpan<Vector2>)[new(-6, -6), new(1, -6), new(-6, 1), new(1, 1)])
                    draw.AddRect(at + corner, at + corner + new Vector2(5, 5), color, 1, thickness: pen);
                break;
            case Icon.Folder:
                Path([new(-7, 5), new(-7, -5), new(-2, -5), new(0, -3), new(7, -3), new(7, 5)], closed: true);
                break;
            case Icon.Search:
                draw.AddCircle(at - new Vector2(1.5f, 1.5f), 4.5f, color, thickness: pen);
                Path([new(2, 2), new(6, 6)]);
                break;
            case Icon.Check:
                Path([new(-4, 0), new(-1, 3), new(4, -3)]);
                break;
            case Icon.Plus:
                Path([new(-5, 0), new(5, 0)]);
                Path([new(0, -5), new(0, 5)]);
                break;
            case Icon.Code:
                Path([new(-3, -4), new(-7, 0), new(-3, 4)]);
                Path([new(3, -4), new(7, 0), new(3, 4)]);
                break;
            case Icon.Engine:
                Path([new(0, -7), new(6, -3.5f), new(6, 3.5f), new(0, 7), new(-6, 3.5f), new(-6, -3.5f)], closed: true);
                Path([new(-6, -3.5f), new(0, 0), new(6, -3.5f)]);
                Path([new(0, 0), new(0, 7)]);
                break;
        }
    }
}
