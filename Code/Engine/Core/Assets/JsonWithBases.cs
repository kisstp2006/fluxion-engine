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
    private readonly List<string> _madeOf = [];

    /// <summary>The first file, then its base, and on to the furthest.</summary>
    public IReadOnlyList<(string Path, JsonDocument Json)> Files => _files;

    /// <summary>What the furthest goes on from where that is an asset of another kind: whoever reads the files knows what to make of it.</summary>
    public string? Further { get; private set; }

    /// <summary>The files the first goes on from by their paths, and one that is not there by its id: what is made of the first is another
    /// once one of them changes.</summary>
    public IReadOnlyList<string> MadeOf => _madeOf;

    /// <summary>Whether one of the files has <paramref name="key"/>.</summary>
    public bool Says(string key) => _files.Exists(file => file.Json.RootElement.TryGetProperty(key, out _));

    /// <summary>What a file is read as that goes on from others.</summary>
    /// <param name="PathAs">Where the files have the bytes of a base as one of the same kind: at its path, or as <see cref="InnerFiles.PathAs"/>
    /// says; null for one of another kind, which ends the row.</param>
    /// <param name="Misfit">What keeps a base from being read here, or null.</param>
    /// <param name="IsNeeded">Whether there is nothing to go by without the first file, which then throws where it cannot be read.</param>
    public readonly record struct Kind(Func<string, string?> PathAs, Func<JsonElement, string?> Misfit, bool IsNeeded = false);

    /// <param name="bytes">The first file's.</param>
    /// <param name="quiet">Says nothing in the log, for who only asks which files there are.</param>
    public static JsonWithBases Read(GameFiles files, string path, byte[] bytes, Kind kind, bool quiet = false)
    {
        ArgumentNullException.ThrowIfNull(files);
        var read = new JsonWithBases();
        while (true)
        {
            if (Parse(bytes, out var wrong) is not { } json)
            {
                if (kind.IsNeeded && read._files.Count == 0) throw new InvalidDataException(wrong);
                if (!quiet) Log.Warning($"{path}: {wrong} The file is ignored.");
                break;
            }
            if (read._files.Count > 0 && kind.Misfit(json.RootElement) is { } misfit)
            {
                if (!quiet) Log.Warning($"{read._files[^1].Path}: Base '{path}' {misfit}. The base is ignored.");
                json.Dispose();
                break;
            }
            read._files.Add((path, json));
            read._madeOf.AddRange(files.MadeOfInside(path));
            if (!json.RootElement.TryGetProperty(BaseKey, out var given) || given.ValueKind == JsonValueKind.Null || given.ValueKind == JsonValueKind.String && given.GetString() is "") break;
            var named = given.ValueKind == JsonValueKind.String ? given.GetString()! : null;
            // By its path as well, as files said it before they said ids.
            var from = named is null ? null : files.Assets.PathOf(named) ?? (named.StartsWith(AssetDatabase.ProjectScheme, StringComparison.Ordinal) ? named : null);
            if (named is not null) read._madeOf.Add(from is null ? named : AssetDatabase.FileOf(from));
            var at = from is null ? null : kind.PathAs(from);
            if (from is not null && at is null)
            {
                read.Further = from;
                break;
            }
            var problem = from is null ? "is not an asset of the project"
                : read._files.Any(file => file.Path == from) ? $"refers back to itself ({read.WayTo(from)})"
                : read._files.Count > MostBases ? $"exceeds the limit of {MostBases} bases per file"
                : Fetch(files, at!, out bytes);
            if (problem is not null)
            {
                if (!quiet) Log.Warning($"{path}: Base '{from ?? given.GetRawText()}' {problem}. The base is ignored.");
                break;
            }
            path = from!;
        }
        return read;
    }

    /// <summary>What keeps a file from being read, or null.</summary>
    private static string? Fetch(GameFiles files, string path, out byte[] bytes)
    {
        try
        {
            return files.TryReadBytes(path, out bytes) ? null : "does not exist";
        }
        catch (IOException problem)
        {
            bytes = [];
            return $"could not be read ({problem.Message})";
        }
    }

    /// <summary>Reads a whole file as JSON; null, and said in the log, where it is no JSON object.</summary>
    internal static JsonDocument? Open(byte[] bytes, string path, bool quiet)
    {
        var json = Parse(bytes, out var wrong);
        if (json is null && !quiet) Log.Warning($"{path}: {wrong} The file is ignored.");
        return json;
    }

    private static JsonDocument? Parse(byte[] bytes, out string? wrong)
    {
        wrong = null;
        try
        {
            var text = bytes.AsMemory();
            // A byte order mark, as some editors write.
            if (text.Span.StartsWith("\uFEFF"u8)) text = text["\uFEFF"u8.Length..];
            var json = JsonDocument.Parse(text, HandWrittenJson.Document);
            if (json.RootElement.ValueKind == JsonValueKind.Object) return json;
            json.Dispose();
            wrong = "The content is not a JSON object.";
        }
        catch (JsonException mistake)
        {
            wrong = mistake.Message;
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
