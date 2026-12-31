// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;

namespace Fluxion.Plugins.Scripting;

/// <summary>Follows a build by what it prints: <c>BuildProgress.targets</c> of the engine has each project say when the compiler begins with it and
/// when it is done.</summary>
/// <param name="projectList">The file by which a restore says all the projects that are built; it need not be there before the build.</param>
internal sealed class BuildFollower(string projectList, Action<BuildProgress> tell)
{
    private const string Mark = "@fluxion|", TargetsFile = "Code/Tools/BuildProgress/BuildProgress.targets";
    /// <summary>How much of the whole the C# compiler's part is; the rest is compiling ahead, which only a changed DLL needs.</summary>
    private const float CompilersPart = 0.7f;
    /// <summary>What a project takes beside its files, as many files' worth: its references are read, and its assembly is written.</summary>
    private const int FilesWorthOfAProject = 25;

    /// <summary>The projects and DLLs that are compiled now, with their source files and when they began.</summary>
    private readonly Dictionary<string, (int Files, long Began)> _now = [];
    /// <summary>What each project counts of the whole, by its name.</summary>
    private Dictionary<string, int>? _weights;
    private readonly HashSet<string> _compiled = [];
    private int _aheadDone, _aheadCount;
    private float _part;

    /// <summary>What MSBuild is told for the build to be followed; nothing where the engine is one that cannot.</summary>
    public static IEnumerable<string> OptionsOf(string? engine) =>
        engine is not null && Path.GetFullPath(TargetsFile, engine) is var targets && File.Exists(targets)
            ? [$"-p:CustomAfterMicrosoftCommonTargets={targets}", "-p:FluxionTellsProgress=true"] : [];

    public void Begin() => tell(new(BuildStep.Reading));

    public void End() => tell(new(BuildStep.Done));

    /// <summary>Whether <paramref name="line"/> was said for this alone, and is nothing of the build's own.</summary>
    public bool Read(string line)
    {
        var mark = line.IndexOf(Mark, StringComparison.Ordinal);
        if (mark < 0) return false;
        var parts = line[(mark + Mark.Length)..].Trim().Split('|');
        var (said, name, number) = (parts[0], parts.ElementAtOrDefault(1) ?? "", int.TryParse(parts.ElementAtOrDefault(2), out var given) ? given : 0);
        switch (said)
        {
            case "compiles":
                _weights ??= WeightsOf(projectList);
                // What only helps the compiler, as the engine's generators, is not in the list.
                _weights.TryAdd(name, FilesWorthOfAProject + number);
                Begun(BuildStep.Compiling, name, number);
                break;
            case "compiled":
                _compiled.Add(name);
                Ended(BuildStep.Compiling, name, isNew: number != 0);
                break;
            case "compiles-ahead":
                Begun(BuildStep.CompilingAhead, name, 0);
                break;
            case "compiled-ahead":
                _aheadDone++;
                Ended(BuildStep.CompilingAhead, name, isNew: true);
                break;
            case "ahead":
                _aheadCount += number;
                break;
        }
        return true;
    }

    private void Begun(BuildStep step, string name, int files)
    {
        _now[name] = (files, Stopwatch.GetTimestamp());
        Tell(step, name, files, took: null);
    }

    /// <param name="isNew">Whether it was compiled, and not up to date.</param>
    private void Ended(BuildStep step, string name, bool isNew)
    {
        if (!_now.Remove(name, out var its)) return;
        if (isNew) Tell(step, name, its.Files, Stopwatch.GetElapsedTime(its.Began).TotalSeconds);
        // One that is still compiled is what is waited for.
        if (_now.Count > 0 && _now.MaxBy(other => other.Value.Began) is var last) Tell(step, last.Key, last.Value.Files, took: null);
    }

    private void Tell(BuildStep step, string name, int files, double? took)
    {
        var isAhead = step == BuildStep.CompilingAhead;
        var count = isAhead ? Math.Max(_aheadCount, _aheadDone) : _weights!.Count;
        _part = Math.Max(_part, isAhead ? CompilersPart + (1 - CompilersPart) * _aheadDone / Math.Max(count, 1) : CompilersPart * CompiledPart());
        tell(new(step, name, files, isAhead ? _aheadDone : _compiled.Count, count, _part) { Took = took });
    }

    private float CompiledPart()
    {
        long done = 0, all = 0;
        foreach (var (name, weight) in _weights!)
        {
            all += weight;
            if (_compiled.Contains(name)) done += weight;
        }
        return all == 0 ? 0 : (float)done / all;
    }

    /// <summary>The projects that a restore named, each by the source files in its folder.</summary>
    private static Dictionary<string, int> WeightsOf(string projectList)
    {
        var weights = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(projectList));
            foreach (var project in read.RootElement.GetProperty("projects").EnumerateObject())
                weights[Path.GetFileNameWithoutExtension(project.Name)] =
                    FilesWorthOfAProject + (Path.GetDirectoryName(project.Name) is { } folder && Directory.Exists(folder) ? GameCode.FilesIn(folder, GameCode.SourceEnding.Contains).Count : 0);
        }
        // The build goes on without: it is only not known how far it is.
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { }
        return weights;
    }
}
