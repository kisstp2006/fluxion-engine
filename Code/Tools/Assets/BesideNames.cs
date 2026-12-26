// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Net;
using System.Security;
using System.Text;
using System.Text.Json;

namespace Fluxion.Assets;

/// <summary>The files a model or a MaterialX document names from its own folder: a <c>.gltf</c> its <c>scene.bin</c> and
/// <c>textures/wood.png</c>, a <c>.mtlx</c> and the other graphs of its form their pictures. They are read as the engine reads them.</summary>
internal static class BesideNames
{
    private const string Model = ".gltf";
    private static readonly string[] Documents = [".mtlx", ".graph2d", ".graphpass"];
    private const char Separator = '/';

    /// <summary>Whether a file is read as a whole, as what stands over a name in it may be far away.</summary>
    public static bool IsReadWhole(string path) => Array.Exists(Documents, ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>As <see cref="NameFinder.Find"/>, for a file at a path of the project.</summary>
    public static void Find(ReadOnlySpan<byte> text, int from, int until, string path, List<FoundName> found)
    {
        if (path.EndsWith(Model, StringComparison.OrdinalIgnoreCase)) FindInModel(text, from, until, FolderOf(path), found);
        else if (IsReadWhole(path)) FindInDocument(text, FolderOf(path), found);
    }

    /// <summary>What to write for a name so that it means the file <paramref name="target"/>; null where nobody can say.</summary>
    /// <param name="user">The file it is written in. Both are paths of the project.</param>
    public static string? Spell(string user, string target, string prefix)
    {
        if (!IsReadWhole(user)) return string.Join(Separator, Relative(FolderOf(user), target).Split(Separator).Select(Uri.EscapeDataString));
        // A prefix may end in the middle of a name, textures/wood_, and one that names no folder of the project is not understood.
        if (prefix.Length > 0 && !prefix.EndsWith(Separator)) return null;
        return Resolved(FolderOf(user), prefix) is { } folder ? SecurityElement.Escape(Relative(folder, target)) : null;
    }

    /// <summary>The way from a folder of the project to a file of it: <c>../wood.png</c>.</summary>
    public static string Relative(string folder, string target)
    {
        const string Root = @"P:\";
        return Path.GetRelativePath(Root + folder, Root + target).Replace(Path.DirectorySeparatorChar, Separator);
    }

    public static string FolderOf(string path) => path.LastIndexOf(Separator) is >= 0 and var end ? path[..end] : "";

    /// <summary>The names after each key <c>"uri"</c>.</summary>
    private static void FindInModel(ReadOnlySpan<byte> text, int from, int until, string folder, List<FoundName> found)
    {
        var key = "\"uri\""u8;
        for (var at = from; at < text.Length;)
        {
            var next = text[at..].IndexOf(key);
            if (next < 0 || at + next >= until) return;
            at = NameFinder.SkipSpace(text, at + next + key.Length);
            if (at == text.Length || text[at] != ':') continue;
            at = NameFinder.SkipSpace(text, at + 1);
            if (at == text.Length || text[at] != '"') continue;
            // What is longer than any name holds the file itself, data:….
            if (EndOfText(text[at..Math.Min(text.Length, at + NameFinder.Longest)]) is not (> 0 and var length)) continue;
            if (TextOf(text.Slice(at, length)) is { } written && Resolved(folder, Uri.UnescapeDataString(written), isByNameAlone: true) is { } path)
                found.Add(new(new(UseKind.Beside, default, path), at + 1, length - 2));
            at += length;
        }
    }

    /// <summary>How long a quoted text is, with its quotes; zero where it does not end.</summary>
    private static int EndOfText(ReadOnlySpan<byte> text)
    {
        for (var at = 1; at < text.Length; at++)
            if (text[at] == '\\') at++;
            else if (text[at] == '"') return at + 1;
        return 0;
    }

    private static string? TextOf(ReadOnlySpan<byte> quoted)
    {
        try
        {
            var json = new Utf8JsonReader(quoted);
            json.Read();
            return json.GetString();
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>The value of each element whose <c>type</c> is <c>filename</c>, behind the <c>fileprefix</c> said by it or over it.</summary>
    private static void FindInDocument(ReadOnlySpan<byte> text, string folder, List<FoundName> found)
    {
        var prefixes = new Stack<string>([""]);
        for (var at = 0; ;)
        {
            var next = text[at..].IndexOf((byte)'<');
            if (next < 0) return;
            at += next;
            if (text[at..].StartsWith("<!--"u8))
            {
                var length = text[at..].IndexOf("-->"u8);
                if (length < 0) return;
                at += length;
                continue;
            }
            at++;
            if (at < text.Length && text[at] is (byte)'?' or (byte)'!') continue;
            if (at < text.Length && text[at] == '/')
            {
                if (prefixes.Count > 1) prefixes.Pop();
                continue;
            }
            var (type, prefix, start, end) = ("", prefixes.Peek(), 0, 0);
            var isWhole = false;
            for (; at < text.Length && text[at] != '>'; at++)
            {
                isWhole = text[at] == '/';
                if (text[at] is not ((byte)'"' or (byte)'\'')) continue;
                var name = AttributeBefore(text, at);
                var length = text[(at + 1)..].IndexOf(text[at]);
                if (length < 0) return;
                var value = text.Slice(at + 1, length);
                if (name.SequenceEqual("type"u8)) type = Encoding.UTF8.GetString(value);
                else if (name.SequenceEqual("fileprefix"u8)) prefix = Read(value);
                else if (name.SequenceEqual("value"u8)) (start, end) = (at + 1, at + 1 + length);
                at += length + 1;
            }
            if (type == "filename" && end > start && end - start <= NameFinder.Longest && Resolved(folder, prefix + Read(text[start..end])) is { } path)
                found.Add(new(new(UseKind.Beside, default, path), start, end - start) { Prefix = prefix });
            if (!isWhole) prefixes.Push(prefix);
        }

        static string Read(ReadOnlySpan<byte> value) => WebUtility.HtmlDecode(Encoding.UTF8.GetString(value)).Replace('\\', Separator);
    }

    /// <summary>The name of the attribute whose value begins with the quote at a place.</summary>
    private static ReadOnlySpan<byte> AttributeBefore(ReadOnlySpan<byte> text, int quote)
    {
        var before = text[..quote].TrimEnd(" \t\r\n"u8);
        if (!before.EndsWith("="u8)) return default;
        before = before[..^1].TrimEnd(" \t\r\n"u8);
        var start = before.Length;
        while (start > 0 && NameFinder.IsLetter(before[start - 1])) start--;
        return before[start..];
    }

    /// <summary>The path in the project of what is named from a folder of it; null for what is outside or no file.</summary>
    /// <param name="isByNameAlone">A whole path, of the machine it was made on, is looked for by its name in the folder.</param>
    private static string? Resolved(string folder, string written, bool isByNameAlone = false)
    {
        if (isByNameAlone && Path.IsPathRooted(written)) written = Path.GetFileName(written);
        written = written.Replace('\\', Separator);
        // Of a drive, of an address, and data:… too.
        if (written.StartsWith(Separator) || written.Contains(':') || written.Contains('<')) return null;
        var parts = new List<string>(folder.Split(Separator, StringSplitOptions.RemoveEmptyEntries));
        foreach (var part in written.Split(Separator))
            if (part is "" or ".") continue;
            else if (part != "..") parts.Add(part);
            else if (parts.Count == 0) return null;
            else parts.RemoveAt(parts.Count - 1);
        return string.Join(Separator, parts);
    }
}
