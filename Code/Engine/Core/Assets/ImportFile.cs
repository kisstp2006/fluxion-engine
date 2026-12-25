// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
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
    public const string BaseKey = "base";
    /// <summary>The kind of files a preset is for.</summary>
    public const string ForKey = "for";
    /// <summary>How many presets a file may go on from, one after another.</summary>
    public const int MostBases = 8;

    /// <summary>The settings of the asset at <paramref name="asset"/>, <c>res://</c> or <c>uid://</c>: the class's own values, over
    /// them its bases', the furthest first, and over those its own file's.</summary>
    public static T Read<T>(GameFiles files, string asset) where T : class, new() => (T)Read(files, asset, DescriptorOf(typeof(T)));

    public static object Read(GameFiles files, string asset, ImportSettingsDescriptor settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var read = settings.Create();
        var chain = Chain(files, asset, settings.Kind);
        for (var at = chain.Count - 1; at >= 0; at--)
            using (chain[at].Json) settings.Read(read, chain[at].Json.RootElement, chain[at].Path);
        return read;
    }

    /// <summary>The files that say how the asset is brought in, its own first, then the presets it goes on from: those to look at
    /// again when one of them changes.</summary>
    public static IReadOnlyList<string> FilesOf(GameFiles files, string asset)
    {
        var chain = Chain(files, asset, kind: null, quiet: true);
        foreach (var (_, json) in chain) json.Dispose();
        return [.. chain.Select(file => file.Path)];
    }

    /// <summary>Says in the log what is wrong with one of these files as such, where it is there and cannot be read.</summary>
    internal static void Check(GameFiles files, string path)
    {
        if (files.TryReadBytes(path, out var bytes)) Open(bytes, path, quiet: false)?.Dispose();
    }

    /// <summary>Settings from the text of one file, with no base: for a file that is not in a project.
    /// <paramref name="name"/> is what a warning calls it.</summary>
    public static T Parse<T>(ReadOnlySpan<byte> json, string name = "import settings") where T : class, new()
    {
        var settings = new T();
        if (Open(json.ToArray(), name, quiet: false) is not { } document) return settings;
        using (document) DescriptorOf(typeof(T)).Read(settings, document.RootElement, name);
        return settings;
    }

    private static ImportSettingsDescriptor DescriptorOf(Type type) =>
        ImportSettingsCatalog.Find(type) ?? throw new ArgumentException($"{type.Name} is no import settings: it has no [ImportSettings]");

    private static List<(string Path, JsonDocument Json)> Chain(GameFiles files, string asset, string? kind, bool quiet = false)
    {
        var chain = new List<(string Path, JsonDocument Json)>();
        var path = (files.Assets.PathOf(asset) ?? asset) + Extension;
        if (!files.TryReadBytes(path, out var bytes)) return chain;
        while (Open(bytes, path, quiet) is { } json)
        {
            var isPreset = chain.Count > 0;
            var isFor = isPreset && json.RootElement.TryGetProperty(ForKey, out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
            if (isFor is not null && kind is not null && isFor != kind)
            {
                Log.Warning($"{chain[^1].Path}: its base {path} is for a {isFor} and not for a {kind}, and is passed over");
                json.Dispose();
                break;
            }
            chain.Add((path, json));
            if (!json.RootElement.TryGetProperty(BaseKey, out var given) || given.ValueKind == JsonValueKind.String && given.GetString() is "") break;
            var from = given.ValueKind == JsonValueKind.String ? files.Assets.PathOf(given.GetString()!) : null;
            var problem = from is null ? "is no asset of the project"
                : chain.Any(file => file.Path == from) ? "goes on from this file itself, in a circle"
                : chain.Count > MostBases ? $"is one more than the {MostBases} a file may go on from"
                : !files.TryReadBytes(from, out bytes) ? "is not there" : null;
            if (problem is not null)
            {
                if (!quiet) Log.Warning($"{path}: its base {from ?? given.GetRawText()} {problem}, and is passed over");
                break;
            }
            path = from!;
        }
        return chain;
    }

    private static JsonDocument? Open(byte[] bytes, string path, bool quiet)
    {
        try
        {
            var text = bytes.AsMemory();
            // A byte order mark, as some editors write.
            if (text.Span.StartsWith("\uFEFF"u8)) text = text["\uFEFF"u8.Length..];
            var json = JsonDocument.Parse(text, HandWrittenJson.Document);
            if (json.RootElement.ValueKind == JsonValueKind.Object) return json;
            json.Dispose();
            if (!quiet) Log.Warning($"{path}: it is no JSON object, and is passed over");
        }
        catch (JsonException wrong)
        {
            if (!quiet) Log.Warning($"{path}: {wrong.Message} It is passed over");
        }
        return null;
    }
}
