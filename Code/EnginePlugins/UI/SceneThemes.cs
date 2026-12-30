// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.RendererCore.UI;
using UiColor = Fluxion.RendererCore.UI.Color;

namespace Fluxion.Plugins.UI;

/// <summary>Reads version 1 scene themes and resolves their defaults and type variations.</summary>
internal sealed class SceneThemes(GameFiles files, string projectTheme)
{
    internal record struct Style(UiColor? Text = null, ushort? Size = null, string? Font = null, UiColor? Background = null,
        UiColor? BorderColor = null, ushort? Border = null, Corners? Corners = null, Padding? Padding = null,
        string? Texture = null, UiColor? Tint = null, Vector4? Slices = null, Padding? PatchMargin = null)
    {
        public void Add(Style over) => this = new(over.Text ?? Text, over.Size ?? Size, over.Font ?? Font,
            over.Background ?? Background, over.BorderColor ?? BorderColor, over.Border ?? Border,
            over.Corners ?? Corners, over.Padding ?? Padding, over.Texture ?? Texture,
            over.Tint ?? Tint, over.Slices ?? Slices, over.PatchMargin ?? PatchMargin);
    }

    private sealed record Theme(string? Base, Style Default, Dictionary<string, Variant> Types);
    private sealed record Variant(string? Base, Style Default, Dictionary<string, Style> States);

    private readonly Dictionary<string, Theme?> _themes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Path, string Kind, string Type, string State, bool Focused), Style> _styles = [];

    public static bool IsSceneTheme(ReadOnlySpan<byte> source)
    {
        try
        {
            var json = new Utf8JsonReader(source);
            while (json.Read())
                if (json.TokenType == JsonTokenType.PropertyName && json.CurrentDepth == 1 && json.ValueTextEquals("fluxion_theme"u8))
                    return true;
        }
        catch (JsonException) { }
        return false;
    }

    /// <summary>The files read so far, as they were named.</summary>
    public IEnumerable<string> Files => _themes.Keys;

    /// <summary>Has the theme of a file read again when it is next asked for, and what was worked out by it.</summary>
    public void Forget(string file)
    {
        foreach (var name in _themes.Keys)
            if (InterfaceAssets.FileOf(files, name) == file) _themes.Remove(name);
        _styles.Clear();
    }

    public bool ActiveFor(string path) => path.Length > 0 || projectTheme.Length > 0;

    public Style Resolve(string path, string kind, string variation, byte state, bool focused)
    {
        var name = variation.Length == 0 ? kind : variation;
        var stateName = state switch
        {
            State.Hover => "hover", State.Active or State.Selected => "pressed",
            State.Disabled => "disabled", _ => "normal",
        };
        var key = (path, kind, name, stateName, focused);
        if (_styles.TryGetValue(key, out var saved)) return saved;
        var style = new Style();
        ResolveTheme(projectTheme, kind, name, stateName, focused, ref style, 0);
        if (path.Length > 0 && path != projectTheme) ResolveTheme(path, kind, name, stateName, focused, ref style, 0);
        _styles[key] = style;
        return style;
    }

    private void ResolveTheme(string? path, string kind, string name, string state, bool focused, ref Style style, int depth)
    {
        if (depth >= 8 || string.IsNullOrEmpty(path) || Load(path) is not { } theme) return;
        ResolveTheme(theme.Base, kind, name, state, focused, ref style, depth + 1);
        style.Add(theme.Default);
        if (name != kind && (!theme.Types.TryGetValue(name, out var variant) || variant.Base is null))
            ResolveType(theme, kind, state, focused, ref style, 0);
        ResolveType(theme, name, state, focused, ref style, 0);
    }

    private static void ResolveType(Theme theme, string? name, string state, bool focused, ref Style style, int depth)
    {
        if (depth >= 8 || name is null || !theme.Types.TryGetValue(name, out var variant)) return;
        ResolveType(theme, variant.Base, state, focused, ref style, depth + 1);
        style.Add(variant.Default);
        if (variant.States.TryGetValue("normal", out var normal)) style.Add(normal);
        if (state != "normal" && variant.States.TryGetValue(state, out var changed)) style.Add(changed);
        if (focused && variant.States.TryGetValue("focus", out var active)) style.Add(active);
    }

    private Theme? Load(string path)
    {
        if (_themes.TryGetValue(path, out var known)) return known;
        Theme? theme = null;
        try
        {
            using var json = JsonDocument.Parse(files.ReadBytes(path), HandWrittenJson.Document);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("fluxion_theme", out var version) &&
                version.TryGetInt32(out var number) && number == 1)
            {
                var types = new Dictionary<string, Variant>(StringComparer.Ordinal);
                if (root.TryGetProperty("types", out var declared) && declared.ValueKind == JsonValueKind.Object)
                    foreach (var type in declared.EnumerateObject())
                    {
                        if (type.Value.ValueKind != JsonValueKind.Object) continue;
                        var states = new Dictionary<string, Style>(StringComparer.Ordinal);
                        if (type.Value.TryGetProperty("styles", out var list) && list.ValueKind == JsonValueKind.Object)
                            foreach (var state in list.EnumerateObject())
                                if (state.Value.ValueKind == JsonValueKind.Object)
                                    states[state.Name] = ReadStyle(state.Value);
                        types[type.Name] = new(Text(type.Value, "base_type"), ReadStyle(type.Value), states);
                    }
                theme = new(BasePath(path, Text(root, "base")), ReadStyle(root), types);
            }
        }
        catch (Exception problem) when (problem is JsonException or IOException)
        {
            Log.Warning($"UI theme '{path}' could not be loaded: {problem.Message}");
        }

        _themes[path] = theme;
        return theme;
    }

    private static Style ReadStyle(JsonElement source) => new(Color(source, "font_color"), Pixels(source, "font_size"),
        Text(source, "font"), Color(source, "background"), Color(source, "border_color"),
        Pixels(source, "border"), ReadCorners(source), ReadPadding(source, "padding"), Text(source, "texture"),
        Color(source, "tint"), ReadSlices(source), ReadPadding(source, "patch_margin"));

    private static string? BasePath(string path, string? inherited)
    {
        if (inherited is null || inherited.Contains("://", StringComparison.Ordinal) || Path.IsPathRooted(inherited)) return inherited;
        var directory = path.LastIndexOf('/');
        return directory < 0 ? inherited : path[..(directory + 1)] + inherited;
    }

    private static string? Text(JsonElement source, string key) =>
        source.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static UiColor? Color(JsonElement source, string key)
    {
        if (Text(source, key) is { } hex && hex.Length is 7 or 9 && hex[0] == '#' &&
            uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var value))
            return hex.Length == 7 ? Ui.Hex(value) : Ui.Hexa(value);
        return null;
    }

    private static ushort? Pixels(JsonElement source, string key) =>
        source.TryGetProperty(key, out var value) ? Pixel(value) : null;

    private static ushort? Pixel(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetUInt16(out var pixels) ? pixels : null;

    private static Corners? ReadCorners(JsonElement source) =>
        source.TryGetProperty("corners", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var radius)
            ? Corners.All(Math.Max(0, radius)) : null;

    private static Vector4? ReadSlices(JsonElement source)
    {
        if (!source.TryGetProperty("slices", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 4)
            return null;
        static float Fraction(JsonElement element) =>
            element.ValueKind == JsonValueKind.Number && element.TryGetSingle(out var part) ? Math.Clamp(part, 0, 1) : 0.25f;
        return new(Fraction(value[0]), Fraction(value[1]), Fraction(value[2]), Fraction(value[3]));
    }

    private static Padding? ReadPadding(JsonElement source, string member)
    {
        if (!source.TryGetProperty(member, out var value)) return null;
        if (Pixel(value) is { } all) return Padding.All(all);
        if (value.ValueKind != JsonValueKind.Array) return null;
        return value.GetArrayLength() switch
        {
            2 => Padding.Xy(Pixel(value[0]) ?? 0, Pixel(value[1]) ?? 0),
            4 => new Padding { Left = Pixel(value[0]) ?? 0, Top = Pixel(value[1]) ?? 0, Right = Pixel(value[2]) ?? 0, Bottom = Pixel(value[3]) ?? 0 },
            _ => null,
        };
    }
}
