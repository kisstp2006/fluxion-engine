// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using Fluxion.Id;

namespace Fluxion.Core.Assets;

/// <summary>Moves and copies the files of a project together with what lies beside them, <c>.uid</c> and <c>.import</c>: all of
/// it or, when it throws, nothing. What names an asset by its id still finds it after a move; a copy is an asset of its own.
/// Paths are <c>res://art/hero.png</c> or <c>art/hero.png</c>, of a file or a whole folder.
/// <code>AssetFiles.Move(assets, "art/hero.png", "art/people/hero.png");</code></summary>
public static class AssetFiles
{
    /// <summary>The endings of what lies beside an asset, belongs to it and goes where it goes.</summary>
    public static IReadOnlyList<string> Beside { get; } = [AssetDatabase.UidExtension, ImportFile.Extension];
    /// <summary>A copy of a folder is made under a hidden name first, so that nobody sees half of it.</summary>
    private const string Unfinished = ".unfinished-";
    private static readonly char[] Separators = ['/', '\\'];
    private static readonly SearchValues<char> NotInNames = SearchValues.Create(Path.GetInvalidFileNameChars());

    /// <exception cref="IOException">Something is there already, a folder would go into itself, or a file is held by another
    /// program. All is as it was.</exception>
    /// <exception cref="ArgumentException"><paramref name="to"/> is outside the project, or Windows would write it otherwise.</exception>
    public static void Move(AssetDatabase assets, string from, string to)
    {
        var (source, target) = (WholePath(assets, from), TargetPath(assets, to));
        if (source == target) return;
        var isOnlySpelling = source.Equals(target, StringComparison.OrdinalIgnoreCase);
        Check(source, target, isOnlySpelling);
        var made = MakeFolder(target);
        var moved = new List<(string From, string To)>();
        try
        {
            if (Directory.Exists(source)) Directory.Move(source, target);
            else
                foreach (var file in Together(source))
                {
                    File.Move(source + file, target + file);
                    moved.Add((source + file, target + file));
                }
        }
        catch
        {
            // Half of it would be a file without its id.
            foreach (var (was, now) in moved) File.Move(now, was);
            DropFolder(made);
            throw;
        }
        assets.Moved(from, Path.GetRelativePath(assets.ProjectRoot, target));
    }

    /// <summary>Copies a file or a folder. Each asset in it gets a new id and keeps its import settings; what it names is what the
    /// first one names.</summary>
    /// <exception cref="IOException">As for <see cref="Move"/>.</exception>
    public static void Copy(AssetDatabase assets, string from, string to)
    {
        var (source, target) = (WholePath(assets, from), TargetPath(assets, to));
        Check(source, target, isOnlySpelling: false);
        var made = MakeFolder(target);
        var written = new List<string>();
        var unfinished = Path.Combine(Path.GetDirectoryName(target)!, Unfinished + Guid.NewGuid().ToString("N"));
        try
        {
            if (Directory.Exists(source))
            {
                CopyFolder(source, unfinished);
                Directory.Move(unfinished, target);
            }
            else
                foreach (var file in Together(source)) CopyFile(source + file, target + file);
        }
        catch
        {
            if (Directory.Exists(unfinished)) Drop(unfinished);
            else foreach (var file in written) DropFile(file);
            DropFolder(made);
            throw;
        }
        foreach (var file in Directory.Exists(target) ? Directory.EnumerateFiles(target, "*" + AssetDatabase.UidExtension, SearchOption.AllDirectories) : [target + AssetDatabase.UidExtension])
            assets.TryAdd(Path.GetRelativePath(assets.ProjectRoot, file[..^AssetDatabase.UidExtension.Length]));

        void CopyFolder(string folder, string into)
        {
            Directory.CreateDirectory(into);
            foreach (var file in Directory.EnumerateFiles(folder)) CopyFile(file, Path.Combine(into, Path.GetFileName(file)));
            foreach (var inner in Directory.EnumerateDirectories(folder)) CopyFolder(inner, Path.Combine(into, Path.GetFileName(inner)));
        }

        void CopyFile(string file, string into)
        {
            var isId = file.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase);
            if (isId) WriteNew(into, new AssetId(Uuid.Random()) + "\n");
            else File.Copy(file, into);
            written.Add(into);
        }
    }

    /// <summary>A path of the project as it will be once something is moved or copied there: folders that are there keep the letters
    /// the disk has, <c>People/hero.png</c> for <c>people/hero.png</c>.</summary>
    public static string AsOnDisk(string projectRoot, string path)
    {
        var names = AssetDatabase.WithoutScheme(path).Split(Separators);
        var folder = projectRoot;
        for (var at = 0; at < names.Length - 1 && Directory.Exists(Path.Combine(folder, names[at])); at++)
        {
            if (names[at] is not ("" or "." or ".."))
                names[at] = new DirectoryInfo(folder).EnumerateDirectories(names[at]).FirstOrDefault()?.Name ?? names[at];
            folder = Path.Combine(folder, names[at]);
        }
        return string.Join('/', names);
    }

    /// <summary>Where something is to go. A name Windows would write otherwise is refused: it drops a space or a dot at the end, and
    /// takes what is behind a colon for a hidden part of the file.</summary>
    private static string TargetPath(AssetDatabase assets, string path)
    {
        path = AssetDatabase.WithoutScheme(path);
        var drive = Path.GetPathRoot(path) ?? "";
        foreach (var name in path[drive.Length..].Split(Separators))
            if (name is not ("." or "..") && (name.EndsWith(' ') || name.EndsWith('.') || name.AsSpan().ContainsAny(NotInNames)))
                throw new ArgumentException($"\"{name}\" cannot be a file's name: it has a sign no name may have, or ends in a space or a dot", nameof(path));
        if (drive.Length > 0) path = Path.GetRelativePath(assets.ProjectRoot, path);
        return WholePath(assets, AsOnDisk(assets.ProjectRoot, path));
    }

    private static void WriteNew(string file, string text)
    {
        using var stream = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write));
        stream.Write(text);
    }

    private static string WholePath(AssetDatabase assets, string path)
    {
        var whole = Path.GetFullPath(Path.Combine(assets.ProjectRoot, AssetDatabase.WithoutScheme(path)));
        var inside = Path.GetRelativePath(assets.ProjectRoot, whole);
        if (inside is "." or ".." || inside.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(inside))
            throw new ArgumentException($"{path} is not in the project's folder", nameof(path));
        return Path.TrimEndingDirectorySeparator(whole);
    }

    private static void Check(string source, string target, bool isOnlySpelling)
    {
        if (!File.Exists(source) && !Directory.Exists(source)) throw new FileNotFoundException($"{source} is not there", source);
        if (isOnlySpelling) return;
        if (target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(source)) throw new IOException($"{source} cannot go into itself");
        // What is left beside a file that is gone counts too: it would become the new one's.
        foreach (var file in (string[])["", .. Beside])
            if (File.Exists(target + file) || Directory.Exists(target + file)) throw new IOException($"{target + file} is there already");
    }

    private static IEnumerable<string> Together(string file) => ((string[])["", .. Beside]).Where(beside => File.Exists(file + beside));

    /// <summary>Makes the folder a file goes into. Gives the topmost that was not there, to be taken away again.</summary>
    private static string? MakeFolder(string target)
    {
        string? made = null;
        for (var folder = Path.GetDirectoryName(target); folder is not null && !Directory.Exists(folder); folder = Path.GetDirectoryName(folder)) made = folder;
        if (made is not null) Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        return made;
    }

    private static void DropFolder(string? made)
    {
        if (made is not null && Directory.Exists(made)) Drop(made);
    }

    private static void Drop(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) DropFile(file);
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>A read-only file has a read-only copy, which could not be deleted.</summary>
    private static void DropFile(string file)
    {
        File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
    }
}
