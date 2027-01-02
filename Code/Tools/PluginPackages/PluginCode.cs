// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.RegularExpressions;

namespace Fluxion.PluginPackages;

/// <summary>What the C# of a plugin's half says of it, so that its description need not say it again. The code is read as text: nothing is compiled or run.</summary>
/// <param name="Id">In the half for the game what a project switches it on by, which is the last part of its namespace; in the half for the editor the id it gives itself.</param>
public sealed partial record PluginCode(string Id, string Name, string Version, string Author, string Description, string MinimumEngine)
{
    private const string Before = """\[\s*(?:\w+\s*,\s*)*""", Given = """\(\s*"(?<first>(?:[^"\\]|\\.)*)"(?<more>[^)]*)\)""";

    [GeneratedRegex(Before + "Plugin" + Given)]
    private static partial Regex GameMark { get; }

    [GeneratedRegex(Before + "EditorPlugin" + Given)]
    private static partial Regex EditorMark { get; }

    [GeneratedRegex("""(?<name>\w+)\s*=\s*"(?<value>(?:[^"\\]|\\.)*)"(?!\w)""")]
    private static partial Regex Values { get; }

    [GeneratedRegex("""^\s*namespace\s+(?<name>[\w.]+)""", RegexOptions.Multiline)]
    private static partial Regex Namespace { get; }

    /// <summary>The plugins whose C# lies in a folder with halves for the game.</summary>
    public static IReadOnlyList<PluginCode> ForGameIn(string folder) => In(folder, OfGame);

    /// <summary>The plugins whose C# lies in a folder with halves for the editor.</summary>
    public static IReadOnlyList<PluginCode> ForEditorIn(string folder) => In(folder, OfEditor);

    private static IReadOnlyList<PluginCode> In(string folder, Func<string, IEnumerable<PluginCode>> read) => !Directory.Exists(folder) ? []
        : [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).Select(File.ReadAllText).SelectMany(read).DistinctBy(plugin => plugin.Id)];

    private static IEnumerable<PluginCode> OfGame(string code)
    {
        foreach (Match mark in GameMark.Matches(code))
            if (Namespace.Matches(code).LastOrDefault(space => space.Index < mark.Index) is { } space)
                yield return Said(mark, space.Groups["name"].Value.Split('.')[^1], name: First(mark));
    }

    private static IEnumerable<PluginCode> OfEditor(string code) => EditorMark.Matches(code).Select(mark => Said(mark, First(mark), name: null));

    private static string First(Match mark) => Regex.Unescape(mark.Groups["first"].Value);

    private static PluginCode Said(Match mark, string id, string? name)
    {
        var values = Values.Matches(mark.Groups["more"].Value).ToLookup(value => value.Groups["name"].Value, value => Regex.Unescape(value.Groups["value"].Value));
        string Of(string what) => values[what].FirstOrDefault() ?? "";
        return new(id, name ?? Of("Title"), Of("Version"), Of("Author"), Of("Description"), Of("MinimumEngine"));
    }
}
