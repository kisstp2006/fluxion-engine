// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Generators;

namespace Fluxion.Assets;

/// <summary>A file or a folder that goes from one path of the project to another.</summary>
public readonly record struct PathMove(string From, string To);

/// <summary>An asset that code calls by another name after a move: the moved one, or a neighbour.</summary>
/// <param name="Now">Null for one that has none any more, as another took it.</param>
public sealed record ChangedCodeName(string Path, string? Before, string? Now);

/// <summary>A line that names something by what a move changes.</summary>
/// <param name="File">The file, or a <c>.import</c> file, by its path before the move.</param>
/// <param name="Before">The line as it is, without the space around it.</param>
/// <param name="Now">As it would be; the same as before where nothing can be put for it, and a person has to look.</param>
public sealed record NamingLine(string File, int Line, string Before, string Now)
{
    public bool CanChange => Before != Now;
}

/// <summary>A file's text before and after its lines were changed. All bytes but the names are as they were.</summary>
/// <param name="File">By its path before the move.</param>
/// <param name="FileNow">Where it is after the move: a moved file may name others, or itself.</param>
public sealed record ChangedText(string File, string FileNow, byte[] Before, byte[] Now);

/// <summary>What moving or renaming files does to those that name them by path, by their names in code or from their own folder. Made before the move.
/// It changes nothing itself: a person sees the lines, takes some out, and whoever moves the files writes the texts.
/// <code>
/// var changes = NameChanges.Of(index, [new("art/hero.png", "art/knight.png")]);
/// foreach (var line in changes.Lines) …                       // GameAssets.Art.Hero, GameAssets.Art.Knight
/// foreach (var text in changes.Texts(line => !unticked.Contains(line))) …
/// </code></summary>
public sealed class NameChanges
{
    private sealed record Place(int Start, int Length, byte[]? Now, NamingLine Line);
    private sealed record FileChange(string File, string FileNow, byte[] Text, List<Place> Places);

    private readonly List<FileChange> _files;

    private NameChanges(IReadOnlyList<ChangedCodeName> codeNames, List<FileChange> files, IReadOnlyList<string> notRead)
    {
        (CodeNames, _files, NotRead) = (codeNames, files, notRead);
        Lines = [.. files.SelectMany(file => file.Places.Select(place => place.Line).Distinct())];
    }

    public IReadOnlyList<ChangedCodeName> CodeNames { get; }
    public IReadOnlyList<NamingLine> Lines { get; }
    /// <summary>Files that name what moves but could not be read.</summary>
    public IReadOnlyList<string> NotRead { get; }

    /// <summary>Reads each file that names something whose name changes, so it is not for the window's thread.</summary>
    /// <param name="moves">All at once, each path as it is before any of them.</param>
    public static NameChanges Of(AssetIndex index, IReadOnlyList<PathMove> moves)
    {
        var plain = moves.Select(move => new PathMove(index.Inside(move.From), AssetFiles.AsOnDisk(index.Root, index.Inside(move.To)))).ToList();
        var (pathOf, users) = index.NamesForMove(path => Moved(path) != path);
        var before = pathOf.ToDictionary(name => name.Value, name => name.Key, StringComparer.Ordinal);
        var now = AssetNames.Of(index.PathsWithId().Select(Moved));
        var changed = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (path, name) in before)
            if (now.GetValueOrDefault(Moved(path)) is var after && after != name) changed.Add(name, after);
        var names = index.PathsWithId().Select(path => new ChangedCodeName(path, before.GetValueOrDefault(path), now.GetValueOrDefault(Moved(path))))
            .Where(name => name.Before != name.Now).OrderBy(name => name.Path, StringComparer.OrdinalIgnoreCase).ToList();
        users.UnionWith(index.CodeUsersOf(changed.Keys));

        var (files, notRead) = (new List<FileChange>(), new List<string>());
        foreach (var user in users.Order(StringComparer.OrdinalIgnoreCase))
            foreach (var file in (string[])[user, user + FileReading.ImportExtension])
            {
                if (index.TryReadText(file) is { } text)
                {
                    if (PlacesIn(file, text, found => Now(file, found)) is { Count: > 0 } places) files.Add(new(file, file == user ? Moved(user) : Moved(user) + FileReading.ImportExtension, text, places));
                }
                else if (index.IsThere(file)) notRead.Add(file);
            }
        return new(names, files, notRead);

        string Moved(string path)
        {
            foreach (var move in plain)
                if (path.Equals(move.From, StringComparison.OrdinalIgnoreCase)) return move.To;
                else if (path.StartsWith(move.From + "/", StringComparison.OrdinalIgnoreCase)) return move.To + path[move.From.Length..];
            return path;
        }

        // What to write in place of a name, and of how much of it; null where it stays, no text where nobody can say.
        (int Length, string? Text)? Now(string file, FoundName found)
        {
            var text = found.Name.Text;
            if (found.Name.Kind == UseKind.Link) return null;
            if (found.Name.Kind == UseKind.Path) return Moved(text) is var moved && moved != text ? (found.Length, moved) : null;
            if (found.Name.Kind == UseKind.Beside)
            {
                var (user, target) = (Moved(file), Moved(text));
                var isSame = BesideNames.Relative(BesideNames.FolderOf(user), target) == BesideNames.Relative(BesideNames.FolderOf(file), text);
                return isSame || !index.IsThere(text) ? null : (found.Length, BesideNames.Spell(user, target, found.Prefix));
            }
            if (AssetIndex.PathOfCode(text, pathOf) is { } asset)
            {
                var name = text[..asset.Length];
                return changed.TryGetValue(name, out var after) ? (LengthOf(name), after) : null;
            }
            // A folder's class, as in "using static": it has a new name where all in it went the same way.
            var inside = pathOf.Keys.Where(name => name.StartsWith(text + ".", StringComparison.Ordinal)).ToList();
            if (inside.Count == 0 || !inside.Exists(changed.ContainsKey)) return null;
            var folders = inside.Select(name => changed.GetValueOrDefault(name, name) is { } after && after.EndsWith(name[text.Length..], StringComparison.Ordinal) ? after[..^(name.Length - text.Length)] : null)
                .Distinct().ToList();
            return folders is [{ } folder] ? folder == text ? null : (LengthOf(text), folder) : (LengthOf(text), null);

            // The whole of what was found may have line breaks in it; a shorter name of it is then looked for by its dots.
            int LengthOf(string name) => name.Length == text.Length ? found.Length : -1 - name.Count(letter => letter == '.');
        }
    }

    /// <summary>The changed files, with only the lines a person leaves in.</summary>
    public IReadOnlyList<ChangedText> Texts(Func<NamingLine, bool>? isTaken = null)
    {
        var texts = new List<ChangedText>();
        foreach (var file in _files)
        {
            var taken = file.Places.Where(place => place.Now is not null && isTaken?.Invoke(place.Line) != false).ToList();
            if (taken.Count > 0) texts.Add(new(file.File, file.FileNow, file.Text, Written(file.Text, 0, file.Text.Length, taken)));
        }
        return texts;
    }

    private static List<Place> PlacesIn(string file, byte[] text, Func<FoundName, (int Length, string? Text)?> now)
    {
        var found = new List<FoundName>();
        NameFinder.Find(text, 0, text.Length, file, found);
        var places = new List<Place>();
        var nobody = new NamingLine("", 0, "", "");
        foreach (var name in found.OrderBy(name => name.Start))
            if (now(name) is { } change)
                places.Add(new(name.Start, change.Length >= 0 ? change.Length : LengthOfNames(text.AsSpan(name.Start, name.Length), -change.Length), change.Text is { } after ? Encoding.UTF8.GetBytes(after) : null, nobody));
        // All names in one line are one line to a person.
        var all = new List<Place>();
        var (line, counted) = (1, 0);
        for (var first = 0; first < places.Count;)
        {
            var start = text.AsSpan(0, places[first].Start).LastIndexOf((byte)'\n') + 1;
            var (last, end) = (first, EndOfLine(places[first]));
            while (last + 1 < places.Count && places[last + 1].Start < end) end = EndOfLine(places[++last]);
            line += text.AsSpan(counted, start - counted).Count((byte)'\n');
            counted = start;
            var together = places[first..(last + 1)];
            var after = Written(text, start, end, [.. together.Where(place => place.Now is not null)]);
            var shown = new NamingLine(file, line, AssetIndex.LineText(text.AsSpan(start..end), places[first].Start - start), AssetIndex.LineText(after, places[first].Start - start));
            all.AddRange(together.Select(place => place with { Line = shown }));
            first = last + 1;
        }
        return all;

        int EndOfLine(Place place)
        {
            var from = place.Start + place.Length;
            var length = text.AsSpan(from).IndexOfAny((byte)'\r', (byte)'\n');
            return length < 0 ? text.Length : from + length;
        }
    }

    /// <summary>How long the first names of <c>Art . Hero.ToString</c> are, with what is between them.</summary>
    private static int LengthOfNames(ReadOnlySpan<byte> text, int count)
    {
        var at = 0;
        while (true)
        {
            while (at < text.Length && NameFinder.IsLetter(text[at])) at++;
            if (--count == 0 || at == text.Length) return at;
            at = NameFinder.SkipSpace(text, at) + 1;
            at = NameFinder.SkipSpace(text, at);
        }
    }

    private static byte[] Written(byte[] text, int start, int end, List<Place> places)
    {
        var written = new MemoryStream(end - start);
        foreach (var place in places)
        {
            written.Write(text, start, place.Start - start);
            written.Write(place.Now);
            start = place.Start + place.Length;
        }
        written.Write(text, start, end - start);
        return written.ToArray();
    }
}
