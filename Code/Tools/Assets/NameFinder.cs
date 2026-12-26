// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Generators;
using Fluxion.Id;

namespace Fluxion.Assets;

/// <summary>How a text names an asset.</summary>
public enum UseKind
{
    /// <summary>By its id, <c>uid://…</c>.</summary>
    Link,
    /// <summary>By its place, <c>res://…</c>, which a move breaks.</summary>
    Path,
    /// <summary>In code, <c>GameAssets.Art.Hero</c>, which a move breaks too.</summary>
    Code,
    /// <summary>From the folder of the file that names it, as a <c>.gltf</c> its pictures: <c>textures/wood.png</c>. A move of either
    /// breaks it.</summary>
    Beside,
    /// <summary>By its id, as what an entity of a scene is an instance of: <c>"instance": "uid://…"</c>.</summary>
    Instance,
}

/// <summary>An asset's name as a text has it.</summary>
/// <param name="Id">Where it is named by that (<see cref="IsById"/>).</param>
/// <param name="Text">The path from the project's root, also of what is named from another folder, or the name in <c>GameAssets</c> with all that follows it.</param>
internal readonly record struct AssetName(UseKind Kind, AssetId Id, string Text)
{
    public bool IsById => HasId(Kind);
    public static bool HasId(UseKind kind) => kind is UseKind.Link or UseKind.Instance;

    /// <summary>As a person knows it.</summary>
    public override string ToString() => Kind switch
    {
        UseKind.Link or UseKind.Instance => Id.ToString(),
        UseKind.Path or UseKind.Beside => NameFinder.PathScheme + Text,
        _ => GameAssetNames.ClassName + "." + Text,
    };
}

/// <param name="Start">Of the id, of the path behind <c>res://</c>, or of the name behind <c>GameAssets</c>, in bytes.</param>
internal readonly record struct FoundName(AssetName Name, int Start, int Length)
{
    /// <summary>What a MaterialX document says once for many names, and stands before this one.</summary>
    public string Prefix { get; init; } = "";
}

/// <summary>Finds the names of assets in the bytes of any text, whatever kind of file it is and whether or not it is
/// whole.</summary>
internal static class NameFinder
{
    public const string PathScheme = "res://";
    /// <summary>No name is longer than this many bytes.</summary>
    public const int Longest = 4096;
    private const int UuidLength = 36;

    /// <summary>Adds the names that begin from <paramref name="from"/> to before <paramref name="until"/>. What stands around
    /// that is looked at too.</summary>
    /// <param name="path">Of the file, in the project.</param>
    public static void Find(ReadOnlySpan<byte> text, int from, int until, string path, List<FoundName> found)
    {
        FindAddresses(text, from, until, found);
        BesideNames.Find(text, from, until, path, found);
        if (FileReading.IsCode(path)) FindCode(text, from, until, found);
    }

    private static void FindAddresses(ReadOnlySpan<byte> text, int from, int until, List<FoundName> found)
    {
        const int WordLength = 3;
        for (var at = from; at < text.Length;)
        {
            var next = text[at..].IndexOf("://"u8);
            if (next < 0) return;
            var mark = at + next;
            var word = mark - WordLength;
            var start = mark + WordLength;
            at = start;
            if (word < from) continue;
            if (word >= until) return;
            if (text[word..mark].SequenceEqual("uid"u8))
            {
                if (text.Length - start >= UuidLength && Guid.TryParseExact(Encoding.Latin1.GetString(text.Slice(start, UuidLength)), "D", out var uuid) && uuid != default)
                    found.Add(new(new(IsInstance(text[..word]) ? UseKind.Instance : UseKind.Link, new AssetId(Uuid.FromGuid(uuid)), ""), start, UuidLength));
            }
            else if (text[word..mark].SequenceEqual("res"u8) && PathAt(text, word, start) is { Length: > 0 } path)
                found.Add(new(new(UseKind.Path, default, path.Text), start, path.Length));
        }
    }

    /// <summary>Whether what stands before a name in JSON says that something is an instance of it.</summary>
    private static bool IsInstance(ReadOnlySpan<byte> before)
    {
        if (!before.EndsWith("\""u8)) return false;
        before = before[..^1].TrimEnd(" \t\r\n"u8);
        return before.EndsWith(":"u8) && before[..^1].TrimEnd(" \t\r\n"u8).EndsWith("\"instance\""u8);
    }

    /// <summary>A path goes to the quote that belongs to the one before it. Without quotes it ends at the first space.</summary>
    private static (string Text, int Length) PathAt(ReadOnlySpan<byte> text, int word, int start)
    {
        var before = word > 0 ? text[word - 1] : (byte)' ';
        var isQuoted = before is (byte)'"' or (byte)'\'' or (byte)'`' or (byte)'>';
        var end = start;
        StringBuilder? built = null;
        var copied = start;
        while (end < text.Length && end - start < Longest)
        {
            var letter = text[end];
            // None of these is in a file's name; what is behind '#' is a part of the file.
            if (letter < ' ' || letter is (byte)'"' or (byte)'<' or (byte)'>' or (byte)'|' or (byte)'*' or (byte)'?' or (byte)'#') break;
            if (isQuoted ? letter == before : letter is (byte)' ' or (byte)'\'' or (byte)'`' or (byte)')' or (byte)',' or (byte)';') break;
            if (letter != '\\')
            {
                end++;
                continue;
            }
            if (Escaped(text[end..]) is not { Length: > 0 } escaped) break;
            (built ??= new()).Append(Encoding.UTF8.GetString(text[copied..end])).Append(escaped.Letter);
            copied = end += escaped.Length;
        }
        if (!isQuoted)
            while (end > copied && text[end - 1] is (byte)'.' or (byte)':') end--;
        var rest = Encoding.UTF8.GetString(text[copied..end]);
        return (built is null ? rest : built.Append(rest).ToString(), end - start);
    }

    /// <summary>A letter written as JSON may: <c>\u00e9</c> or <c>\/</c>.</summary>
    private static (char Letter, int Length) Escaped(ReadOnlySpan<byte> text)
    {
        const int CodeStart = 2, CodeEnd = 6;
        if (text.Length < CodeStart) return default;
        if (text[1] == '/') return ('/', CodeStart);
        if (text[1] != 'u' || text.Length < CodeEnd) return default;
        return ushort.TryParse(text[CodeStart..CodeEnd], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var code) && code >= ' ' ? ((char)code, CodeEnd) : default;
    }

    private static void FindCode(ReadOnlySpan<byte> text, int from, int until, List<FoundName> found)
    {
        var word = "GameAssets"u8;
        for (var at = from; at < text.Length;)
        {
            var next = text[at..].IndexOf(word);
            if (next < 0 || at + next >= until) return;
            var start = at + next;
            at = start + word.Length;
            if (start > 0 && IsLetter(text[start - 1])) continue;
            var (first, end, names) = (0, at, (StringBuilder?)null);
            while (true)
            {
                var name = SkipSpace(text, end);
                if (name >= text.Length || text[name] != '.') break;
                name = SkipSpace(text, name + 1);
                var after = name;
                while (after < text.Length && IsLetter(text[after])) after++;
                if (after == name || after - start > Longest) break;
                if (names is null) (first, names) = (name, new());
                else names.Append('.');
                names.Append(Encoding.UTF8.GetString(text[name..after]));
                end = after;
            }
            if (names is not null) found.Add(new(new(UseKind.Code, default, names.ToString()), first, end - first));
        }
    }

    internal static int SkipSpace(ReadOnlySpan<byte> text, int at)
    {
        while (at < text.Length && text[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') at++;
        return at;
    }

    /// <summary>Of a name in code; what is not ASCII is taken for a letter.</summary>
    internal static bool IsLetter(byte letter) => char.IsAsciiLetterOrDigit((char)letter) || letter is (byte)'_' or >= 0x80;
}
