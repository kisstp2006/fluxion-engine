// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.Subtitles;

/// <summary>One line of a sound's words: what is said from <see cref="From"/> to <see cref="To"/>, in seconds into the
/// sound.</summary>
public sealed class SpokenLine(float from, float to, string text)
{
    public float From { get; } = from;
    public float To { get; } = to;
    public string Text { get; } = text;
    /// <summary>Who says it, or empty for nobody in particular.</summary>
    public string Speaker { get; init; } = "";
    /// <summary>Whether it is a sound rather than speech, <c>a door slams</c>: shown only to a player who asks for
    /// those.</summary>
    public bool IsSound { get; init; }
    /// <summary>What the text is called in the game's texts, for one in several languages; empty for none. What it finds goes in
    /// through <see cref="Subtitles.Translate"/>.</summary>
    public string Key { get; init; } = "";

    // As the interface takes text, made once.
    internal byte[] SpeakerBytes => field ??= Encoding.UTF8.GetBytes(Speaker);
    private (string Shown, byte[] Bytes) _shown = ("", []);

    internal byte[] BytesOf(string shown)
    {
        if (!ReferenceEquals(_shown.Shown, shown)) _shown = (shown, Encoding.UTF8.GetBytes(IsSound ? $"[{shown}]" : shown));
        return _shown.Bytes;
    }
}

/// <summary>The words of a sound, from the file beside it with the same name and the ending <c>.words</c>:
/// <c>guard.words</c> for <c>guard.ogg</c>.
/// <code>
/// {
///   "fluxion_words": 1,
///   "lines": [
///     { "from": 0.2, "to": 2.4, "speaker": "Guard", "text": "Who is there?" },
///     { "from": 3, "to": 3.8, "text": "a door slams", "sound": true }
///   ]
/// }
/// </code></summary>
public sealed class SoundWords
{
    /// <summary>What the file's name ends in.</summary>
    public const string Extension = ".words";
    private const string VersionField = "fluxion_words";
    private const int Version = 1;

    public SoundWords(IEnumerable<SpokenLine> lines) => Lines = [.. lines.OrderBy(line => line.From)];

    /// <summary>In the order they are said.</summary>
    public IReadOnlyList<SpokenLine> Lines { get; }

    /// <summary>The words in a file's bytes; <paramref name="path"/> is what a fault in them is told with.</summary>
    public static SoundWords Read(ReadOnlyMemory<byte> bytes, string path)
    {
        using var document = JsonDocument.Parse(bytes, HandWrittenJson.Document);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(VersionField, out var version) || !version.TryGetInt32(out var number))
            throw new InvalidDataException($"{path} is no words file: it has no \"{VersionField}\"");
        if (number > Version) throw new InvalidDataException($"{path} was written by a newer engine");
        if (!root.TryGetProperty("lines", out var written) || written.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"{path} has no \"lines\"");
        var lines = new List<SpokenLine>();
        foreach (var line in written.EnumerateArray())
        {
            string TextOf(string field) => line.TryGetProperty(field, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : "";
            float SecondsOf(string field) => line.TryGetProperty(field, out var time) && time.ValueKind == JsonValueKind.Number ? time.GetSingle() : float.NaN;
            var (from, to) = line.ValueKind == JsonValueKind.Object ? (SecondsOf("from"), SecondsOf("to")) : (float.NaN, float.NaN);
            if (!(from >= 0 && to > from)) throw new InvalidDataException($"{path}: line {lines.Count + 1} needs a \"from\" and a later \"to\", in seconds");
            lines.Add(new SpokenLine(from, to, TextOf("text"))
            {
                Speaker = TextOf("speaker"), Key = TextOf("key"),
                IsSound = line.TryGetProperty("sound", out var sound) && sound.ValueKind == JsonValueKind.True,
            });
        }
        return new SoundWords(lines);
    }
}

/// <summary>Reads words files.</summary>
internal sealed class SoundWordsLoader : ResourceLoader<SoundWords, SoundWords>
{
    public override IReadOnlyList<string> Endings => [SoundWords.Extension];
    public override bool Reloads(string part) => part.Length == 0;

    protected override SoundWords Decode(byte[] bytes, string path) => SoundWords.Read(bytes, path);

    protected override SoundWords Create(SoundWords decoded, string path) => decoded;
}
