// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Assets;

/// <summary>How an asset is brought in: <c>hero.png.import</c> beside <c>hero.png</c>, in JSON, which may say what it goes on
/// from: a preset, an asset of its own that many files share, and that may go on from another.
/// <code>
/// // Settings/pixel art.preset
/// { "for": "picture", "filter": "nearest", "compression": "uncompressed" }
/// // Art/hero.png.import
/// { "base": "uid://…", "wrap": "repeat" }
/// </code>
/// Nothing in these files keeps an asset from loading: a value, a base or a whole file that cannot be read is said in the
/// log and passed over. A key no settings know is left to whoever wrote it. Any thread reads.</summary>
public static class ImportFile
{
    public const string Extension = ".import";
    public const string PresetExtension = ".preset";
    /// <summary>The preset a file goes on from, by its <c>uid://</c>.</summary>
    public const string BaseKey = JsonWithBases.BaseKey;
    /// <summary>The kind of files a preset is for.</summary>
    public const string ForKey = "for";
    /// <summary>How many presets a file may go on from, one after another.</summary>
    public const int MostBases = JsonWithBases.MostBases;

    /// <summary>The settings of the asset at <paramref name="asset"/>, <c>res://</c> or <c>uid://</c>: the class's own values, over
    /// them its bases', the furthest first, and over those its own file's.</summary>
    public static T Read<T>(GameFiles files, string asset) where T : class, new() => (T)Read(files, asset, DescriptorOf(typeof(T)));

    public static object Read(GameFiles files, string asset, ImportSettingsDescriptor settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var read = settings.Create();
        if (Open(files, asset, settings.Kind, quiet: false) is not { } said) return read;
        using (said)
            foreach (var (path, json) in said.Files.Reverse()) settings.Read(read, json.RootElement, path);
        return read;
    }

    /// <summary>The files that say how the asset is brought in, its own first, then the presets it goes on from: those to look at
    /// again when one of them changes.</summary>
    public static IReadOnlyList<string> FilesOf(GameFiles files, string asset)
    {
        using var said = Open(files, asset, kind: null, quiet: true);
        return said is null ? [] : [.. said.Files.Select(file => file.Path)];
    }

    /// <summary>Says in the log what is wrong with one of these files as such, where it is there and cannot be read.</summary>
    internal static void Check(GameFiles files, string path)
    {
        if (files.TryReadBytes(path, out var bytes)) JsonWithBases.Open(bytes, path, quiet: false)?.Dispose();
    }

    /// <summary>Settings from the text of one file, with no base: for a file that is not in a project.
    /// <paramref name="name"/> is what a warning calls it.</summary>
    public static T Parse<T>(ReadOnlySpan<byte> json, string name = "import settings") where T : class, new()
    {
        var settings = new T();
        if (JsonWithBases.Open(json.ToArray(), name, quiet: false) is not { } document) return settings;
        using (document) DescriptorOf(typeof(T)).Read(settings, document.RootElement, name);
        return settings;
    }

    private static ImportSettingsDescriptor DescriptorOf(Type type) =>
        ImportSettingsCatalog.Find(type) ?? throw new ArgumentException($"{type.Name} is no import settings: it has no [ImportSettings]");

    /// <param name="kind">What the presets are to be for; null for whatever they are.</param>
    /// <returns>Null for an asset that no file says anything of.</returns>
    private static JsonWithBases? Open(GameFiles files, string asset, string? kind, bool quiet)
    {
        ArgumentNullException.ThrowIfNull(files);
        var path = (files.Assets.PathOf(asset) ?? asset) + Extension;
        return files.TryReadBytes(path, out var bytes) ? JsonWithBases.Read(files, path, bytes, new(static path => path, MisfitFor), quiet) : null;

        string? MisfitFor(JsonElement preset) =>
            kind is not null && preset.TryGetProperty(ForKey, out var named) && named.ValueKind == JsonValueKind.String && named.GetString() is { } other && other != kind
                ? $"is a preset for '{other}' instead of '{kind}'" : null;
    }
}
