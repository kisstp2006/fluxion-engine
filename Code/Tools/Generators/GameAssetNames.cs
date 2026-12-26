// SPDX-License-Identifier: MIT OR Apache-2.0
// The one rule by which code names an asset. The source generator that writes GameAssets compiles this file, and so does
// the library that finds those names in code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Fluxion.Core.Generators;

/// <summary>What the assets of a project are called in code: <c>art/hero_idle-2.png</c> is <c>Art.HeroIdle2</c> in
/// <c>GameAssets</c>. A folder is a class. Files that would have one name each have their kind added, <c>HeroPng</c> beside
/// <c>HeroJson</c>, so a file that comes or goes can give its neighbour another name too.</summary>
internal static class GameAssetNames
{
    public const string ClassName = "GameAssets";

    /// <summary>The name of each asset, by its path from the project's root with <c>/</c> between its folders. One whose name
    /// is taken even with its kind has none and is left out.</summary>
    public static Dictionary<string, string> Of(IEnumerable<string> paths)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        Name([.. paths.Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal)], folderStart: 0, ClassName, "", names);
        return names;
    }

    /// <summary>Names what lies in one class: files of one folder, or of two whose names say the same.</summary>
    /// <param name="folderStart">How many folders stand before it.</param>
    private static void Name(List<string> paths, int folderStart, string className, string before, Dictionary<string, string> names)
    {
        var files = new List<(string Path, string File)>();
        var folders = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var parts = path.Split('/');
            if (parts.Length == folderStart + 1)
            {
                files.Add((path, parts[folderStart]));
                continue;
            }
            var folder = FolderName(parts[folderStart], className);
            if (!folders.TryGetValue(folder, out var inside)) folders.Add(folder, inside = []);
            inside.Add(path);
        }
        // A folder's class takes its name first, and nothing in a class may be called as the class is.
        var taken = new HashSet<string>(folders.Keys, StringComparer.Ordinal) { className };
        var shared = new HashSet<string>(files.GroupBy(file => Identifier(Path.GetFileNameWithoutExtension(file.File)), StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key), StringComparer.Ordinal);
        foreach (var (path, file) in files)
        {
            var name = Identifier(Path.GetFileNameWithoutExtension(file));
            if (shared.Contains(name) || taken.Contains(name)) name += Identifier(Path.GetExtension(file).TrimStart('.'));
            if (taken.Add(name)) names[path] = before + name;
        }
        foreach (var folder in folders) Name(folder.Value, folderStart + 1, folder.Key, before + folder.Key + ".", names);
    }

    private static string FolderName(string folder, string className)
    {
        var name = Identifier(folder);
        return name == className ? name + "Folder" : name;
    }

    /// <summary>A file or folder name as a PascalCase identifier: hero_idle-2 is HeroIdle2, 3d is _3d.</summary>
    private static string Identifier(string name)
    {
        var built = new StringBuilder();
        var upper = true;
        foreach (var letter in name)
        {
            if (!char.IsLetterOrDigit(letter))
            {
                upper = true;
                continue;
            }
            built.Append(upper ? char.ToUpper(letter, CultureInfo.InvariantCulture) : letter);
            upper = false;
        }
        if (built.Length == 0 || char.IsDigit(built[0])) built.Insert(0, '_');
        return built.ToString();
    }
}
