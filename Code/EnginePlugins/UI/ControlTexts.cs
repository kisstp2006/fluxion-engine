// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Scenes;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.UI;

/// <summary>Text associated with scene controls. UTF-8 is prepared only when the text changes.</summary>
public sealed class ControlTexts : WorldModule
{
    internal enum Member { Text, Placeholder, Tooltip, Variation, TabTitle, Theme, Font, BoldFont, Texture, Icon, Action }
    private sealed record Entry(string Value, byte[] Utf8);
    private readonly Dictionary<(EntityId, Member), Entry> _values = [];
    private readonly List<(EntityId, Member)> _gone = [];

    protected override void Initialize() { }

    internal string Get(EntityId entity, Member member) =>
        _values.TryGetValue((entity, member), out var entry) ? entry.Value : "";

    internal ReadOnlySpan<byte> Bytes(EntityId entity, Member member = Member.Text) =>
        _values.TryGetValue((entity, member), out var entry) ? entry.Utf8 : ReadOnlySpan<byte>.Empty;

    internal void Set(EntityId entity, Member member, string text)
    {
        if (_values.TryGetValue((entity, member), out var entry) && entry.Value == text) return;
        _values[(entity, member)] = new(text, Encoding.UTF8.GetBytes(text));
    }

    internal void Sweep()
    {
        _gone.Clear();
        foreach (var key in _values.Keys)
            if (!World.Entities.IsAlive(key.Item1)) _gone.Add(key);
        foreach (var key in _gone) _values.Remove(key);
    }

#pragma warning disable CA2255 // Scene metadata is registered as soon as the UI assembly loads.
    [ModuleInitializer]
    internal static void Register()
    {
        Register<Control>(("tooltip_text", Member.Tooltip), ("type_variation", Member.Variation), ("tab_title", Member.TabTitle), ("theme", Member.Theme));
        Register<Label>(("text", Member.Text));
        Register<Button>(("text", Member.Text), ("icon", Member.Icon));
        Register<CheckBox>(("text", Member.Text));
        Register<RichText>(("text", Member.Text), ("bold_font", Member.BoldFont));
        Register<TouchButton>(("action", Member.Action));
        Register<ThemeOverride>(("font", Member.Font));
        Register<TextureRect>(("texture", Member.Texture));
        Register<NinePatchRect>(("texture", Member.Texture));
        Register<LineEdit>(("text", Member.Text), ("placeholder_text", Member.Placeholder));
    }

#pragma warning restore CA2255

    private static void Register<T>(params (string Name, Member Member)[] fields) where T : unmanaged
    {
        bool Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json)
        {
            foreach (var (name, member) in fields)
            {
                if (!json.ValueTextEquals(name)) continue;
                json.Read();
                reader.World.ModuleOrAdd<ControlTexts>().Set(entity, member, reader.Text(ref json, name));
                return true;
            }
            return false;
        }

        void Write(SceneWriter writer, EntityId entity)
        {
            if (!writer.World.TryGetModule<ControlTexts>(out var text)) return;
            foreach (var (name, member) in fields)
                if (text._values.TryGetValue((entity, member), out var entry)) writer.Json.WriteString(name, entry.Value);
        }

        SceneComponentMembers<T>.Register(Read, Write);
    }
}

/// <summary>Typed methods shared by C# gameplay and the scripting host.</summary>
public static class ControlExtensions
{
    [ScriptApi]
    public static string UiText(this Entity entity) => entity.World.ModuleOrAdd<ControlTexts>().Get(entity.Id, ControlTexts.Member.Text);

    [ScriptApi]
    public static void SetUiText(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Text, text ?? "");

    [ScriptApi]
    public static void SetUiPlaceholder(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Placeholder, text ?? "");

    [ScriptApi]
    public static void SetUiTooltip(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Tooltip, text ?? "");

    [ScriptApi]
    public static void SetUiTexture(this Entity entity, string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Texture, path ?? "");

    [ScriptApi]
    public static void SetTouchAction(this Entity entity, string name) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Action, name ?? "");

    [ScriptApi]
    public static void RevealUiText(this Entity entity) => entity.World.ModuleOrAdd<Interface>().Controls?.RevealText(entity);

    [ScriptApi]
    public static void SetUiButtonIcon(this Entity entity, string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Icon, path ?? "");

    [ScriptApi]
    public static void SetUiVisible(this Entity entity, bool visible) => entity.Get<Control>().Value.Visible = visible;

    [ScriptApi]
    public static bool UiHasFocus(this Entity entity) =>
        entity.World.TryGetModule<Interface>(out var layer) && layer.Service?.LayoutOf(entity) is { } ui && ui.IsFocused(ControlTree.Id(entity, stackalloc byte[ControlTree.IdLength]));

    [ScriptApi]
    public static void FocusUi(this Entity entity)
    {
        if (entity.World.TryGetModule<Interface>(out var layer)) layer.Service?.LayoutOf(entity)?.SetFocus(ControlTree.Id(entity, stackalloc byte[ControlTree.IdLength]));
    }

    /// <summary>Where a control was drawn last: x, y, width and height in the pixels <see cref="Fluxion.Core.Input.Mouse.Position"/>
    /// is in. False when it is not shown.</summary>
    public static bool TryGetUiRect(this Entity entity, out Vector4 rectangle)
    {
        if (entity.World.TryGetModule<Interface>(out var layer) && layer.Service?.LayoutOf(entity) is { } ui && ui.BoxOf(ControlTree.Id(entity, stackalloc byte[ControlTree.IdLength]), out var box))
        {
            rectangle = new(box.X, box.Y, box.Width, box.Height);
            return true;
        }

        rectangle = default;
        return false;
    }
}

[Message]
public readonly record struct UiPressed;

[Message]
public readonly record struct UiButtonDown;

[Message]
public readonly record struct UiButtonUp;

[Message]
public readonly record struct UiToggled(bool Checked);

[Message]
public readonly record struct UiValueChanged(float Value);

[Message]
public readonly record struct UiTextChanged;

[Message]
public readonly record struct UiTextSubmitted;

[Message]
public readonly record struct UiPointerEntered;

[Message]
public readonly record struct UiPointerExited;

[Message]
public readonly record struct UiFocusEntered;

[Message]
public readonly record struct UiFocusExited;

[Message]
public readonly record struct UiPopupClosed;

[Message]
public readonly record struct UiTabChanged(int Index);

