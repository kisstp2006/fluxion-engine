// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Text;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.RendererCore.UI;

namespace Fluxion.Plugins.UI;

internal sealed partial class ControlTree
{
    private readonly Dictionary<EntityId, Reveal> _reveals = [];
    private readonly record struct Reveal(int Count, float Time);
    private readonly Dictionary<EntityId, int> _tabCounts = [];

    private void ApplyInput(Ui ui, Entity entity, ReadOnlySpan<byte> id, bool clicked, bool held, bool wasHeld, bool focused)
    {
        if (entity.TryGet<Button>(out var button) && !button.Value.Disabled)
        {
            if (held && !wasHeld) entity.Send(new Button.Down());
            if (!held && wasHeld) entity.Send(new Button.Up());
            if (clicked)
            {
                if (button.Value.ToggleMode)
                {
                    var pressed = button.Value.Checked = !button.Value.Checked;
                    entity.Send(new Button.Toggled(pressed));
                }
                entity.Send(new Button.Pressed());
            }
        }
        else if (clicked && entity.TryGet<CheckBox>(out var check) && !check.Value.Disabled)
        {
            var isChecked = check.Value.Checked = !check.Value.Checked;
            entity.Send(new Button.Toggled(isChecked));
        }

        if (entity.TryGet<Slider>(out var slider) && !slider.Value.Disabled)
        {
            var value = slider.Value;
            var span = value.Max - value.Min;
            var next = value.Value;
            if (held && ui.BoxOf(id, out var box) && span > 0)
            {
                var pointer = ui.PointerState().Position;
                var fraction = value.Vertical ? (box.Y + box.Height - pointer.Y) / Math.Max(box.Height, 1)
                    : (pointer.X - box.X) / Math.Max(box.Width, 1);
                next = value.Min + span * Math.Clamp(fraction, 0, 1);
            }
            if (focused && ui.Stepped() is var step && step != Way.NoWay && span > 0)
            {
                var by = value.Step > 0 ? value.Step : span / 100;
                if (step == (value.Vertical ? Way.Up : Way.RightWay)) next += by;
                if (step == (value.Vertical ? Way.Down : Way.LeftWay)) next -= by;
            }
            if (next != value.Value && span > 0)
            {
                if (value.Step > 0) next = value.Min + MathF.Round((next - value.Min) / value.Step) * value.Step;
                next = Math.Clamp(next, value.Min, value.Max);
                if (next != value.Value)
                {
                    slider.Value.Value = next;
                    entity.Send(new Slider.ValueChanged(next));
                }
            }
        }

        if (entity.TryGet<LineEdit>(out var edit) && !edit.Value.Disabled)
        {
            if (ui.TextChanged(id) && ui.TextValueOf(id, out var text))
            {
                _text.Set(entity.Id, ControlTexts.Member.Text, text.ToString());
                entity.Send(new LineEdit.TextChanged());
            }
            if (ui.TextSubmitted(id)) entity.Send(new LineEdit.Submitted());
        }

        if (KindOf(entity) is { TakesInput: true } kind && !kind.Disabled(entity))
        {
            var pointer = ui.BoxOf(id, out var place) && place is { Width: > 0, Height: > 0 }
                ? (ui.PointerState().Position - new Vector2(place.X, place.Y)) / new Vector2(place.Width, place.Height) : default;
            kind.HearOn(new ControlInput(ui, entity, clicked, held, wasHeld, focused, pointer));
        }

        if (entity.TryGet<TabContainer>(out var tabs) && _tabCounts.TryGetValue(entity.Id, out var count))
        {
            Span<byte> tabId = stackalloc byte[TabIdLength];
            for (var index = 0; index < count; index++)
            {
                if (!ui.IsElementReleased(TabId(entity, index, tabId)) || tabs.Value.Current == index) continue;
                tabs.Value.Current = (ushort)index;
                entity.Send(new TabContainer.TabChanged(index));
                break;
            }
        }
    }

    private unsafe void DrawField(Ui ui, in Declaration declaration, in LineEdit edit, Entity entity, ReadOnlySpan<byte> id, TextStyle style)
    {
        var hint = _text.Bytes(entity.Id, ControlTexts.Member.Placeholder);
        fixed (byte* bytes = hint)
        {
            ui.TextInput(declaration, new Field
            {
                Placeholder = new Str(bytes, (nuint)hint.Length), MaxLength = edit.MaxLength,
                Multiline = edit.Multiline, Password = edit.Password, DragSelect = true,
                FontSize = style.FontSize, TextColor = style.Color,
            });
        }
        var text = _text.Bytes(entity.Id);
        if (!ui.TextValueOf(id, out var existing) || !existing.Span.SequenceEqual(text)) ui.SetTextValue(id, text);
    }

    private unsafe void DrawContent(Ui ui, Entity entity, TextStyle style, float seconds, bool button, bool check, bool ticked, Slider? slider, string theme, byte state)
    {
        if (entity.TryGet<ProgressBar>(out var progress))
        {
            DrawBar(ui, progress.Value.Min, progress.Value.Max, progress.Value.Value, false, progress.Value.ShowPercentage, style,
                PartStyle(entity, theme, "ProgressBarFill", state));
        }
        else if (slider is { } value)
        {
            DrawBar(ui, value.Min, value.Max, value.Value, value.Vertical, false, style, PartStyle(entity, theme, "SliderFill", state));
        }
        else if (entity.TryGet<RichText>(out var rich))
        {
            var text = _text.Bytes(entity.Id);
            var count = rich.Value.VisibleCharacters;
            if (_reveals.TryGetValue(entity.Id, out var reveal))
            {
                var elapsed = reveal.Time + seconds;
                count = Math.Min(reveal.Count, (int)Math.Max(0, elapsed * rich.Value.RevealSpeed));
                rich.Value.VisibleCharacters = count;
                if (count < reveal.Count) _reveals[entity.Id] = reveal with { Time = elapsed };
                else _reveals.Remove(entity.Id);
            }
            var bold = _text.Get(entity.Id, ControlTexts.Member.BoldFont);
            var options = new Rich { Limited = count >= 0, Visible = (nuint)Math.Max(count, 0) };
            if (bold.Length != 0 && _assets is not null)
            {
                options.BoldFont = _assets.LoadFont(bold);
                options.HasBoldFont = true;
            }
            _assets?.BindPictures(ref options);
            ui.RichText(text, style, options);
        }
        else if (button || check || entity.Has<Label>() || entity.Has<LineEdit>())
        {
            if (button && _assets?.LoadPicture(_text.Get(entity.Id, ControlTexts.Member.Icon)) is { } icon)
            {
                var image = MakeImage(icon, Fluxion.Renderer2D.Region.Full, Fluxion.Core.Graphics.Color.White);
                var edge = (float)style.FontSize;
                var ratio = (float)icon.Width / icon.Height;
                ui.Empty(new Declaration { Width = Sizing.Fixed(edge * ratio), Height = Sizing.Fixed(edge), Image = &image });
            }
            if (check) DrawCheckMark(ui, style, ticked, PartStyle(entity, theme, "CheckBox", state));
            var text = _text.Bytes(entity.Id);
            // An empty label still contributes a line to the container's layout.
            if (!text.IsEmpty || entity.Has<Label>()) ui.Text(text, style);
        }
    }

    private unsafe void DrawCheckMark(Ui ui, TextStyle style, bool ticked, SceneThemes.Style themed)
    {
        var side = Math.Max(12f, style.FontSize);
        ui.Open(new Declaration
        {
            Width = Sizing.Fixed(side), Height = Sizing.Fixed(side), Passthrough = true,
            Padding = Padding.All((ushort)MathF.Round(side / 6)),
            BackgroundColor = themed.Background ?? default, CornerRadius = Corners.All(3),
            Border = new Border { Width = Padding.All(1), Color = style.Color },
        });
        if (ticked && _assets?.CheckMark() is { } picture)
        {
            var image = MakeImage(picture, Fluxion.Renderer2D.Region.Full, Fluxion.Core.Graphics.Color.White);
            image.Tint = style.Color;
            ui.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Image = &image, Passthrough = true });
        }
        ui.Close();
    }

    private SceneThemes.Style PartStyle(Entity entity, string theme, string part, byte state, bool focused = false) =>
        _themes is not null && _themes.ActiveFor(theme) ? _themes.Resolve(theme, part,
            _text.Get(entity.Id, ControlTexts.Member.Variation), state, focused) : default;

    /// <summary>The background that the theme gives a part of a plugin's own kind of control; null for none.</summary>
    internal Fluxion.Core.Graphics.Color? PartColor(Entity entity, string theme, string part, byte state) =>
        PartStyle(entity, theme, part, state).Background is { } color ? new(color.R, color.G, color.B, color.A) : null;

    private unsafe void DrawBar(Ui ui, float min, float max, float value, bool vertical, bool caption, TextStyle style, SceneThemes.Style fill)
    {
        var fraction = max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
        var anchor = new Fractions { TargetY = vertical ? 1 : 0, ElementY = vertical ? 1 : 0 };
        var floating = new Floating { Fractions = &anchor };
        var declaration = new Declaration
        {
            Width = vertical ? Sizing.Grow() : Sizing.Percent(fraction),
            Height = vertical ? Sizing.Percent(fraction) : Sizing.Grow(),
            BackgroundColor = ui.Ink(Inks.Accent),
            Floating = &floating, Passthrough = true,
        };
        var fillText = style;
        ApplySceneTheme(fill, true, ref declaration, ref fillText);
        var image = default(Fluxion.RendererCore.UI.Image);
        var slice = default(NineSlice);
        ApplyThemePicture(fill, ref declaration, &image, &slice);
        ui.Empty(declaration);
        if (!caption) return;
        Span<byte> percentage = stackalloc byte[5];
        Utf8Formatter.TryFormat((int)MathF.Round(fraction * 100), percentage, out var written);
        percentage[written] = (byte)'%';
        var center = new Fractions { TargetX = 0.5f, TargetY = 0.5f, ElementX = 0.5f, ElementY = 0.5f };
        var captionPosition = new Floating { Fractions = &center, Clip = FloatClip.LikeChildren };
        ui.Open(new Declaration { Floating = &captionPosition, Passthrough = true });
        ui.Text(percentage[..(written + 1)], style);
        ui.Close();
    }

    private const int TabIdLength = IdLength + 7;

    private static ReadOnlySpan<byte> TabId(Entity entity, int index, Span<byte> storage)
    {
        var rootLength = Id(entity, storage).Length;
        storage[rootLength] = (byte)'/';
        Utf8Formatter.TryFormat(index, storage[(rootLength + 1)..], out var written);
        return storage[..(rootLength + 1 + written)];
    }

    private unsafe void DrawTabs(Ui ui, Entity entity, TabContainer tabs, int depth, float seconds, string theme)
    {
        Span<byte> buffer = stackalloc byte[TabIdLength];
        var active = Entity.None;
        var usable = AcceptsInput(entity);
        var index = 0;
        ui.Open(new Declaration { Width = Sizing.Grow(), Gap = tabs.Separation, Direction = Direction.LeftToRight });
        try
        {
            foreach (var child in entity.Children)
            {
                if (!child.IsActive || !child.Has<Control>() || index >= ushort.MaxValue) continue;
                var title = _text.Bytes(child.Id, ControlTexts.Member.TabTitle);
                if (title.IsEmpty) title = _text.Bytes(child.Id);
                // Object names are stable, and the declaration copies the span.
                if (title.IsEmpty && child.Name is { Length: > 0 } name) title = TabName(child.Id, name);
                DrawTab(ui, entity, TabId(entity, index, buffer), title, tabs.Current == index, usable, theme);
                if (tabs.Current == index || index == 0) active = child;
                index++;
            }
        }
        finally { ui.Close(); }
        _tabCounts[entity.Id] = index;
        if (!active.IsNone) DrawNode(ui, active, depth + 1, seconds, inheritedTheme: theme);
    }

    private unsafe void DrawTab(Ui ui, Entity entity, ReadOnlySpan<byte> id, ReadOnlySpan<byte> title, bool selected, bool usable, string theme)
    {
        var focused = ui.IsFocused(id);
        var state = Ui.StateOf(true, usable && ui.IsPointerOver(id), usable && ui.IsElementPressed(id), selected, false);
        var focus = new Fluxion.RendererCore.UI.Focus();
        var declaration = ui.Dress(new Declaration
        {
            Capture = usable, Passthrough = !usable, Focus = usable ? &focus : null, Padding = Padding.Xy(10, 6),
        }, Look.Tab, state);
        var text = new TextStyle { FontSize = 16, Color = ui.LookText(Look.Tab, state), Wrap = (byte)ControlWrap.None };
        var styled = PartStyle(entity, theme, selected ? "TabActive" : "Tab", state, focused);
        ApplySceneTheme(styled, true, ref declaration, ref text);
        text.FontSize = Math.Max(text.FontSize, LeastFontSize);
        var image = default(Fluxion.RendererCore.UI.Image);
        var slice = default(NineSlice);
        ApplyThemePicture(styled, ref declaration, &image, &slice);
        fixed (byte* bytes = id)
        {
            declaration.Id = new Str(bytes, (nuint)id.Length);
            ui.Open(declaration);
        }
        ui.Text(title, text);
        ui.Close();
    }

    private readonly Dictionary<EntityId, (string Name, byte[] Bytes)> _tabNames = [];

    private ReadOnlySpan<byte> TabName(EntityId id, string name)
    {
        if (!_tabNames.TryGetValue(id, out var entry) || entry.Name != name)
            _tabNames[id] = entry = (name, System.Text.Encoding.UTF8.GetBytes(name));
        return entry.Bytes;
    }

    internal void RevealText(Entity entity)
    {
        var text = _text.Get(entity.Id, ControlTexts.Member.Text);
        var count = 0;
        foreach (var rune in text.EnumerateRunes()) count++;
        entity.Get<RichText>().Value.VisibleCharacters = 0;
        _reveals[entity.Id] = new(count, 0);
    }
}
