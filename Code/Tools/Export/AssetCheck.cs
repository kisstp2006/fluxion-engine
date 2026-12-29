// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;

namespace Fluxion.Export;

/// <summary>Reads the game's files in the copy - scenes, materials, the project file, all that is JSON - and finds the
/// assets they name that the copy has not, and the paths that hold on this computer alone.</summary>
internal sealed class AssetCheck(string copy, string projectRoot)
{
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];
    /// <summary>How much of a file is looked at to tell whether it is JSON.</summary>
    private const int StartLength = 64;

    private readonly AssetDatabase _assets = new(copy);
    /// <summary>The project's folder as a file may have it.</summary>
    private readonly string[] _here = [projectRoot, projectRoot.Replace('\\', '/')];
    private readonly HashSet<NamedPlace> _missing = [], _onlyHere = [];

    public IReadOnlyList<NamedPlace> Missing => [.. _missing];
    public IReadOnlyList<NamedPlace> OnlyHere => [.. _onlyHere];

    /// <summary>Reads one file, by its path from the copy's folder.</summary>
    /// <param name="madeOf">The project's file that the copy's was made of, which names its assets where what was made no longer shows them.</param>
    public void Read(string file, string? madeOf = null)
    {
        var path = madeOf ?? Path.Combine(copy, file);
        if (!IsJson(path)) return;
        var text = File.ReadAllBytes(path).AsSpan();
        if (text.StartsWith(ByteOrderMark)) text = text[ByteOrderMark.Length..];
        var json = new Utf8JsonReader(text, HandWrittenJson.Reader);
        try
        {
            while (json.Read())
                if (json.TokenType is JsonTokenType.String or JsonTokenType.PropertyName) Look(file, json.GetString()!);
        }
        catch (Exception other) when (other is JsonException or InvalidOperationException)
        {
            // Something else that begins as JSON does, or that the game will say is broken as well here as there.
        }
    }

    private static bool IsJson(string path)
    {
        Span<byte> start = stackalloc byte[StartLength];
        using var file = File.OpenRead(path);
        start = start[..file.ReadAtLeast(start, StartLength, throwOnEndOfStream: false)];
        if (start.StartsWith(ByteOrderMark)) start = start[ByteOrderMark.Length..];
        start = start.TrimStart(" \t\r\n"u8);
        // A comment may come first.
        return start.StartsWith("{"u8) || start.StartsWith("["u8) || start.StartsWith("//"u8) || start.StartsWith("/*"u8);
    }

    private void Look(string file, string named)
    {
        if (!Has(named)) _missing.Add(new(file, named));
        if (Array.Exists(_here, here => named.Contains(here, StringComparison.OrdinalIgnoreCase))) _onlyHere.Add(new(file, named));
    }

    /// <summary>Whether the copy has what a text names, or the text names no asset.</summary>
    private bool Has(string named)
    {
        // What is made of a file, uid://…#mesh/0, is there when the file is.
        var asset = named.Split(AssetDatabase.PartSeparator)[0];
        if (asset.StartsWith(AssetId.Scheme, StringComparison.Ordinal)) return !AssetId.TryParse(asset, out var id) || id.IsNone || _assets.PathOf(id) is not null;
        if (!asset.StartsWith(GameFiles.ProjectScheme, StringComparison.Ordinal)) return true;
        var path = Path.Combine(copy, asset[GameFiles.ProjectScheme.Length..]);
        return File.Exists(path) || Directory.Exists(path);
    }
}
