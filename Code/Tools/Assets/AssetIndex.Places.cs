// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Id;

namespace Fluxion.Assets;

public sealed partial class AssetIndex
{
    private const int LongestLine = 200;

    /// <summary>Where a file names an asset, read from it as it is now. Empty where the file cannot be read.</summary>
    public IReadOnlyList<UsePlace> PlacesIn(string user, AssetId used)
    {
        var (path, places) = (Inside(user), new List<UsePlace>());
        foreach (var file in (string[])[path, path + FileReading.ImportExtension])
        {
            if (TryReadText(file) is not { } text) continue;
            var found = new List<FoundName>();
            NameFinder.Find(text, 0, text.Length, FileReading.IsCode(file), found);
            lock (_guard) found.RemoveAll(name => name.Name.Kind == UseKind.Link ? name.Name.Id != used : Meant(name.Name)?.AssetId != used);
            if (found.Count == 0) continue;
            var entities = EntitiesOf(text);
            var lines = new LineCounter(text);
            foreach (var name in found.OrderBy(name => name.Start))
            {
                var (line, start, end) = lines.At(name.Start);
                var entity = entities.Find(entity => entity.Start <= name.Start && name.Start < entity.End);
                places.Add(new(file, line, Encoding.UTF8.GetCharCount(text.AsSpan(start..name.Start)) + 1, LineText(text.AsSpan(start..end), name.Start - start), name.Name.Kind, entity.Uuid, entity.Name));
            }
        }
        return places;
    }

    /// <summary>A text as it is on the disk; null for one that is none, is not there or is held.</summary>
    internal byte[]? TryReadText(string path)
    {
        var whole = WholePath(path);
        if (!File.Exists(whole)) return null;
        try
        {
            using var stream = FileReading.Open(whole);
            var text = new byte[stream.Length];
            var length = stream.ReadAtLeast(text, text.Length, throwOnEndOfStream: false);
            return length == text.Length ? text : text[..length];
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A line for a person to read: of one that is a whole file, what stands around the name.</summary>
    internal static string LineText(ReadOnlySpan<byte> line, int place)
    {
        if (line.Length > LongestLine)
        {
            var start = Math.Clamp(place - LongestLine / 2, 0, line.Length - LongestLine);
            line = line.Slice(start, LongestLine);
        }
        return Encoding.UTF8.GetString(line).Trim().Trim('\uFEFF', '\uFFFD');
    }

    /// <summary>The entities of a scene and where each stands in its text; none for other files, and those before the fault
    /// for a broken one.</summary>
    private static List<(int Start, int End, Guid? Uuid, string? Name)> EntitiesOf(byte[] text)
    {
        var entities = new List<(int, int, Guid?, string?)>();
        var mark = text.AsSpan().StartsWith("\uFEFF"u8) ? "\uFEFF"u8.Length : 0;
        var json = new Utf8JsonReader(text.AsSpan(mark), new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        try
        {
            if (!json.Read() || json.TokenType != JsonTokenType.StartObject) return entities;
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                var isEntities = json.ValueTextEquals("entities"u8);
                json.Read();
                if (!isEntities || json.TokenType != JsonTokenType.StartArray)
                {
                    json.Skip();
                    continue;
                }
                while (json.Read() && json.TokenType == JsonTokenType.StartObject)
                {
                    var (start, uuid, name) = ((int)json.TokenStartIndex, (Guid?)null, (string?)null);
                    while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
                    {
                        var (isUuid, isName) = (json.ValueTextEquals("uuid"u8), json.ValueTextEquals("name"u8));
                        json.Read();
                        if (json.TokenType != JsonTokenType.String) json.Skip();
                        else if (isUuid && Guid.TryParse(json.GetString(), out var read)) uuid = read;
                        else if (isName) name = json.GetString();
                    }
                    entities.Add((start + mark, (int)json.BytesConsumed + mark, uuid, name));
                }
            }
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException) { }
        return entities;
    }

    /// <summary>Counts the lines of a text for places that come one after the other.</summary>
    private ref struct LineCounter(ReadOnlySpan<byte> text)
    {
        private readonly ReadOnlySpan<byte> _text = text;
        private int _line = 1, _start;

        /// <summary>The number of the line a place is in, and where it starts and ends.</summary>
        public (int Line, int Start, int End) At(int place)
        {
            for (int next; (next = _text[_start..place].IndexOf((byte)'\n')) >= 0; _line++) _start += next + 1;
            var length = _text[place..].IndexOfAny((byte)'\r', (byte)'\n');
            return (_line, _start, length < 0 ? _text.Length : place + length);
        }
    }
}
