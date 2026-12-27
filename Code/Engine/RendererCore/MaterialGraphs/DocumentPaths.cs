// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>Where the pictures are that a document names beside itself.</summary>
public static class DocumentPaths
{
    private const string SchemeMark = "://";
    private const char Slash = '/', DriveMark = ':';
    /// <summary>A drive's letter and its colon.</summary>
    private const int DriveLength = 2;

    /// <summary>A path beside the document in <paramref name="folder"/>; null, with why, for a picture in tiles or one outside the document's project.</summary>
    public static string? Resolve(string folder, string given, out bool isInTiles)
    {
        var path = given.Replace('\\', Slash);
        isInTiles = path.Contains("<UDIM>", StringComparison.Ordinal) || path.Contains("<UVTILE>", StringComparison.Ordinal);
        if (isInTiles || path.Length == 0) return null;
        if (path[0] == Slash || path.Contains(SchemeMark, StringComparison.Ordinal) || path.Length >= DriveLength && path[DriveLength - 1] == DriveMark) return null;
        folder = folder.Replace('\\', Slash);
        var rootLength = RootLength(folder);
        var root = folder[..rootLength];
        if (root.EndsWith(DriveMark)) root += Slash;
        var parts = new List<string>(folder[rootLength..].Split(Slash, StringSplitOptions.RemoveEmptyEntries));
        foreach (var part in path.Split(Slash))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part != "..") parts.Add(part);
            else if (parts.Count == 0) return null;
            else parts.RemoveAt(parts.Count - 1);
        }
        return root + string.Join(Slash, parts);
    }

    /// <summary>The path that an element says, with what all paths within one of those above it begin with.</summary>
    public static string WithPrefix(MarkupElement? element, string path)
    {
        if (path.Length == 0) return path;
        for (var above = element; above is not null; above = above.Parent)
            if (above[GraphWords.Prefix] is { } prefix) return prefix + path;
        return path;
    }

    /// <summary>How a path is written where all begin with <paramref name="prefix"/>: without it, or so that it does not count.</summary>
    internal static (string Path, string? OwnPrefix) Under(string prefix, string path) =>
        path.Length == 0 ? ("", null) : path.StartsWith(prefix, StringComparison.Ordinal) ? (path[prefix.Length..], null) : (path, "");

    /// <summary>The folder a document's pictures are named from: the one its file is in.</summary>
    public static string FolderOf(string file)
    {
        var slashed = file.Replace('\\', Slash);
        var last = slashed.LastIndexOf(Slash);
        if (last < 0) return "";
        var scheme = slashed.IndexOf(SchemeMark, StringComparison.Ordinal);
        // The scheme's own slashes are kept: res://a.mtlx is in res://.
        return scheme >= 0 && last < scheme + SchemeMark.Length ? slashed[..(scheme + SchemeMark.Length)] : slashed[..last];
    }

    /// <summary>How a document in <paramref name="folder"/> names a file beside it: <c>../paint/red.png</c>.</summary>
    public static string Beside(string folder, string file)
    {
        var (from, to) = (folder.Split(Slash, StringSplitOptions.RemoveEmptyEntries), file.Split(Slash, StringSplitOptions.RemoveEmptyEntries));
        var same = 0;
        while (same < from.Length && same < to.Length - 1 && from[same] == to[same]) same++;
        return string.Concat(Enumerable.Repeat("../", from.Length - same)) + string.Join(Slash, to[same..]);
    }

    /// <summary>How much of a folder no path beside it can climb above: a scheme's <c>res://</c>, a drive's <c>C:/</c>, or the slashes a path from the top
    /// starts with.</summary>
    private static int RootLength(string folder)
    {
        var scheme = folder.IndexOf(SchemeMark, StringComparison.Ordinal);
        if (scheme >= 0) return scheme + SchemeMark.Length;
        if (folder.Length >= DriveLength && folder[DriveLength - 1] == DriveMark) return folder.Length > DriveLength && folder[DriveLength] == Slash ? DriveLength + 1 : DriveLength;
        var length = 0;
        while (length < folder.Length && folder[length] == Slash) length++;
        return length;
    }
}
