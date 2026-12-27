// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fluxion.Play;

/// <summary>Reads what a build and a game write: MSBuild's errors, the log's JSON lines, and the places an exception
/// names.</summary>
internal static partial class PlayText
{
    /// <summary><c>C:\Game\Door.cs(12,5): error CS0103: The name … [C:\Game\Game.csproj]</c>, and the same of no column, no
    /// file and no code.</summary>
    [GeneratedRegex(@"^\s*(?:(?<file>.+?)\((?<line>\d+)(?:,(?<column>\d+)(?:,\d+,\d+)?)?\)|(?<where>[^:]*(?::\\[^:]*)?)) ?: (?<level>error|warning) (?:: |(?=\w+: ))(?<text>.*?)(?: \[[^\]]+\])?$")]
    private static partial Regex BuildLine();

    /// <summary><c>   at Game.Door.Open() in C:\Game\Door.cs:line 12</c>.</summary>
    [GeneratedRegex(@"^\s+at .* in (?<file>.+):line (?<line>\d+)\s*$", RegexOptions.Multiline)]
    private static partial Regex ThrownAt();

    /// <summary><c>res://shaders/glow.fxs:12:5: …</c>, and a file without a line, whose name may have spaces in it.</summary>
    [GeneratedRegex(@"res://(?<file>[^:*?""<>|\r\n]+?\.\w+)(?::(?<line>\d+)(?::(?<column>\d+))?)?(?![\w/]|[.:]\w)")]
    private static partial Regex FileNamed();

    /// <summary>An error or a warning of a build; null for anything else it says.</summary>
    public static PlayLine? OfBuild(string line)
    {
        if (BuildLine().Match(line) is not { Success: true } said) return null;
        var level = said.Groups["level"].Value == "error" ? PlayLevel.Error : PlayLevel.Warning;
        PlayPlace? place = said.Groups["file"].Success
            ? new(said.Groups["file"].Value, int.Parse(said.Groups["line"].Value), said.Groups["column"].Success ? int.Parse(said.Groups["column"].Value) : 0) : null;
        return new PlayLine(level, PlaySpeaker.Build, said.Groups["text"].Value, Place: place);
    }

    /// <summary>A line of the game's output: an entry of its log, or what its own code wrote.</summary>
    public static PlayLine OfGame(string line, string projectFolder)
    {
        if (!line.StartsWith("{\"log\":", StringComparison.Ordinal)) return new PlayLine(PlayLevel.Info, PlaySpeaker.Program, line);
        try
        {
            using var entry = JsonDocument.Parse(line);
            var said = entry.RootElement;
            var text = said.GetProperty("text").GetString() ?? "";
            var level = Enum.TryParse<PlayLevel>(said.GetProperty("log").GetString(), out var known) ? known : PlayLevel.Info;
            return new PlayLine(level, PlaySpeaker.Log, text, said.GetProperty("depth").GetInt32(), PlaceIn(text, projectFolder), ThingOf(said));
        }
        catch (Exception wrong) when (wrong is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return new PlayLine(PlayLevel.Info, PlaySpeaker.Program, line);
        }
    }

    private static PlayThing? ThingOf(JsonElement said) => !said.TryGetProperty("about", out var about) ? null
        : new(about.ThingOf("id"), about.WholeOf("world"), Guid.TryParse(about.TextOf("uuid"), out var uuid) ? uuid : null, about.TextOf("name") ?? "");

    /// <summary>The first place in the project's code an exception went through, or else the first place at all; where none did, the first file of the
    /// project that is named.</summary>
    public static PlayPlace? PlaceIn(string text, string projectFolder)
    {
        PlayPlace? first = null;
        foreach (Match thrown in ThrownAt().Matches(text))
        {
            var place = new PlayPlace(thrown.Groups["file"].Value, int.Parse(thrown.Groups["line"].Value));
            if (place.File.StartsWith(projectFolder, StringComparison.OrdinalIgnoreCase)) return place;
            first ??= place;
        }
        if (first is not null || FileNamed().Match(text) is not { Success: true } named) return first;
        return new(Path.GetFullPath(Path.Combine(projectFolder, named.Groups["file"].Value)), Number(named.Groups["line"]), Number(named.Groups["column"]));

        static int Number(Group group) => group.Success ? int.Parse(group.Value) : 0;
    }
}
