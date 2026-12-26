// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;

namespace Fluxion.Core.Assets;

/// <summary>A JSON file that says only what differs from another, its <c>base</c>, which may go on from another in turn: they are read
/// one over the other, the furthest first. A base that cannot be read is said in the log and passed over, and what is nearer counts.
/// <code>
/// // Rusty.mat3d goes on from Crate.mat3d
/// { "base": "uid://…", "roughness": 0.9 }
/// </code></summary>
public sealed class JsonWithBases : IDisposable
{
    /// <summary>The file one goes on from, by its <c>uid://</c>.</summary>
    public const string BaseKey = "base";
    /// <summary>How many files one may go on from, one after another.</summary>
    public const int MostBases = 8;

    private readonly List<(string Path, JsonDocument Json)> _files = [];

    /// <summary>The first file, then its base, and on to the furthest.</summary>
    public IReadOnlyList<(string Path, JsonDocument Json)> Files => _files;

    /// <summary>What the furthest goes on from where that is an asset of another kind, as a material from a model's: whoever reads
    /// the files knows what to make of it.</summary>
    public string? Further { get; private set; }

    /// <summary>What a file is read as that goes on from others.</summary>
    /// <param name="IsOne">Whether a base at this path is a file of the same kind; it ends the row otherwise.</param>
    /// <param name="Misfit">What keeps a base from being read here, or null.</param>
    public readonly record struct Kind(Func<string, bool> IsOne, Func<JsonElement, string?> Misfit);

    /// <param name="bytes">The first file's.</param>
    /// <param name="quiet">Says nothing in the log, for who only asks which files there are.</param>
    public static JsonWithBases Read(GameFiles files, string path, byte[] bytes, Kind kind, bool quiet = false)
    {
        ArgumentNullException.ThrowIfNull(files);
        var read = new JsonWithBases();
        while (Open(bytes, path, quiet) is { } json)
        {
            if (read._files.Count > 0 && kind.Misfit(json.RootElement) is { } misfit)
            {
                if (!quiet) Log.Warning($"{read._files[^1].Path}: its base {path} {misfit}, and is passed over");
                json.Dispose();
                break;
            }
            read._files.Add((path, json));
            if (!json.RootElement.TryGetProperty(BaseKey, out var given) || given.ValueKind == JsonValueKind.Null || given.ValueKind == JsonValueKind.String && given.GetString() is "") break;
            var from = given.ValueKind == JsonValueKind.String ? files.Assets.PathOf(given.GetString()!) : null;
            if (from is not null && !kind.IsOne(from))
            {
                read.Further = from;
                break;
            }
            var problem = from is null ? "is no asset of the project"
                : read._files.Any(file => file.Path == from) ? $"goes round in a circle, {read.WayTo(from)}"
                : read._files.Count > MostBases ? $"is one more than the {MostBases} a file may go on from"
                : !files.TryReadBytes(from, out bytes) ? "is not there" : null;
            if (problem is not null)
            {
                if (!quiet) Log.Warning($"{path}: its base {from ?? given.GetRawText()} {problem}, and is passed over");
                break;
            }
            path = from!;
        }
        return read;
    }

    /// <summary>Reads a whole file as JSON; null, and said in the log, where it is no JSON object.</summary>
    internal static JsonDocument? Open(byte[] bytes, string path, bool quiet)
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

    /// <summary>From one file of the row round to itself: <c>Rusty.mat3d -> Crate.mat3d -> Rusty.mat3d</c>.</summary>
    private string WayTo(string path) => string.Join(" -> ", _files.SkipWhile(file => file.Path != path).Select(file => file.Path).Append(path).Select(Path.GetFileName));

    public void Dispose()
    {
        foreach (var (_, json) in _files) json.Dispose();
    }
}
