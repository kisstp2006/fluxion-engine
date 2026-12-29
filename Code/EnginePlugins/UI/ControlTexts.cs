// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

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

    /// <summary>What it is for those who show it: a text, or the file that its text names.</summary>
    private static Type TypeOf(Member member) => member switch
    {
        Member.Theme => typeof(Handle<SceneThemes>),
        Member.Font or Member.BoldFont => typeof(FontId),
        Member.Texture or Member.Icon => typeof(TextureId),
        _ => typeof(string),
    };

#pragma warning restore CA2255

    private static void Register<T>(params (string Name, Member Member)[] fields) where T : unmanaged
    {
        bool Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json)
        {
            foreach (var (name, member) in fields)
            {
                if (!json.ValueTextEquals(name)) continue;
                json.Read();
                reader.World.ModuleOrAdd<ControlTexts>().Set(entity, member, json.TokenType == JsonTokenType.Null ? "" : reader.Text(ref json, name));
                return true;
            }
            return false;
        }

        void Write(SceneWriter writer, EntityId entity)
        {
            writer.World.TryGetModule<ControlTexts>(out var texts);
            foreach (var (name, member) in fields)
                if (texts?._values.TryGetValue((entity, member), out var entry) == true) writer.Json.WriteString(name, entry.Value);
                else if (writer.WritesAll) writer.Json.WriteString(name, "");
        }

        void Forget(GameWorld world, EntityId entity)
        {
            if (!world.TryGetModule<ControlTexts>(out var texts)) return;
            foreach (var (_, member) in fields) texts._values.Remove((entity, member));
        }

        SceneComponentMembers<T>.Register(Read, Write, Forget, [.. fields.Select(static field => new SceneField(field.Name, field.Member.ToString(), TypeOf(field.Member), FieldHints.None))]);
    }
}

/// <summary>Typed methods shared by C# gameplay and the scripting host.</summary>
public static class ControlExtensions
{
    [ScriptApi, GraphNode("Text it shows", "Interface", Icon = "documentWords", Words = "get label button written typed")]
    public static string UiText(this Entity entity) => entity.World.ModuleOrAdd<ControlTexts>().Get(entity.Id, ControlTexts.Member.Text);

    [ScriptApi, GraphNode("Show a text", "Interface", Icon = "documentWords", Words = "set label button score write print", IsCommon = true)]
    public static void SetUiText(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Text, text ?? "");

    [ScriptApi, GraphNode("Show a text while nothing is typed", "Interface", Icon = "documentWords", Words = "placeholder hint field")]
    public static void SetUiPlaceholder(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Placeholder, text ?? "");

    [ScriptApi, GraphNode("Show a text under the mouse", "Interface", Icon = "speechBubble", Words = "tooltip hint hover")]
    public static void SetUiTooltip(this Entity entity, string text) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Tooltip, text ?? "");

    [ScriptApi, GraphNode("Show a picture", "Interface", Icon = "picture", Words = "texture image icon")]
    public static void SetUiTexture(this Entity entity, [AssetFilter(".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi")] string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Texture, path ?? "");

    /// <summary>The font of a control's words, which its <see cref="ThemeOverride.OverrideFont"/> has count.</summary>
    [ScriptApi, GraphNode("Give it a font", "Interface", Icon = "documentWords", Words = "typeface letters")]
    public static void SetUiFont(this Entity entity, [AssetFilter(".ttf", ".otf")] string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Font, path ?? "");

    /// <summary>The theme of a control and of what is in it, over the project's.</summary>
    [ScriptApi, GraphNode("Give it a theme", "Interface", Icon = "pen", Words = "look style colours")]
    public static void SetUiTheme(this Entity entity, string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Theme, path ?? "");

    [ScriptApi, GraphNode("Which action a touch button holds", "Interface", Icon = "hand", Words = "input press")]
    public static void SetTouchAction(this Entity entity, string name) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Action, name ?? "");

    [ScriptApi, GraphNode("Show the end of what is typed", "Interface", Icon = "documentWords", Words = "reveal scroll caret")]
    public static void RevealUiText(this Entity entity) => entity.World.ModuleOrAdd<Interface>().Controls?.RevealText(entity);

    [ScriptApi, GraphNode("Give a button an icon", "Interface", Icon = "picture", Words = "image")]
    public static void SetUiButtonIcon(this Entity entity, [AssetFilter(".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi")] string path) =>
        entity.World.ModuleOrAdd<ControlTexts>().Set(entity.Id, ControlTexts.Member.Icon, path ?? "");

    [ScriptApi, GraphNode("Show or hide", "Interface", Icon = "eye", Words = "visible open close menu panel", IsCommon = true)]
    public static void SetUiVisible(this Entity entity, bool visible) => entity.Get<Control>().Value.Visible = visible;

    [ScriptApi, GraphNode("Is it chosen for the keys", "Interface", Icon = "keyboard", Words = "focus selected")]
    public static bool UiHasFocus(this Entity entity) =>
        entity.World.TryGetModule<Interface>(out var layer) && layer.Service?.LayoutOf(entity) is { } ui && ui.IsFocused(ControlTree.Id(entity, stackalloc byte[ControlTree.IdLength]));

    [ScriptApi, GraphNode("Choose it for the keys", "Interface", Icon = "keyboard", Words = "focus select first menu")]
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

