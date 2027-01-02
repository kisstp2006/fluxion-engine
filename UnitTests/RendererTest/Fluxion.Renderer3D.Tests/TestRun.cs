// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Fluxion.Core.Graphics;

/// <summary>One run of the suite, in groups. FLUXION_TEST_GROUPS names the groups it runs, apart by commas, or a set of
/// them (<see cref="Sets"/>); otherwise the mode's, less those that run only when named (<see cref="Named"/>). A name
/// there with <see cref="LeaveOut"/> before it leaves that group or set out, of the mode's when no other is named. The
/// quick tier runs them on the first GPU of each backend along its compute path alone; the full one on every device and
/// path. Each group says how long it took and how many checks it made, and the run ends with a table of seconds by
/// group and device. A group stops at its first failed check, which says the numbers it compared (<see cref="Limit"/>);
/// the run goes on with the next group and fails at the end, listing the failures and the checks that passed near their
/// limits.</summary>
sealed class TestRun
{
    /// <summary>Every group, in the order a run takes them.</summary>
    public static readonly string[] Groups =
    [
        "cameras", "primitives", "shader-names", "triangle-tree", "shaders", "meshlets", "simplifying", "materialx-import", "surface-reading", "material-files", "graph", "closed-without-card", "starting",
        "lighting", "picture-effects", "cuts", "only-while-on", "settings", "looks", "past-the-limits", "mirrors", "lens", "transparency", "surfaces", "moved-corners", "shader-holes", "material-graphs", "picture-passes", "surface-materials", "own-values", "decals", "toon", "spheres", "openpbr", "matrix", "bodies", "fog", "particles", "views", "xr", "sky", "shadows", "gi",
        "gi-scenarios", "path-tracing", "cluster-levels", "left-out", "placing", "editor-view", "flat-scenes", "closed-while-opening", "letting-go", "growing", "read-again", "materials-followed", "sides-drawn", "picture-channels", "relief", "soft-edges", "readying", "streamed-levels", "streamed-pictures", "kept-on-disk", "pictures", "models", "avatar", "skin", "opengl",
    ];

    /// <summary>Groups by the names of the modes that ran them before groups had names: "light", the lighting and what
    /// draws with it; "levels", the levels of detail.</summary>
    public static readonly Dictionary<string, string[]> Sets = new()
    {
        ["light"] = ["cameras", "graph", "lighting", "picture-effects", "cuts", "only-while-on", "settings", "looks", "past-the-limits", "mirrors", "lens", "transparency", "surfaces", "moved-corners", "shader-holes", "material-graphs", "picture-passes", "surface-materials", "own-values", "decals", "toon", "spheres", "openpbr", "matrix", "bodies", "fog", "particles", "views", "xr",
            "sky", "shadows", "opengl"],
        ["levels"] = ["cameras", "shader-names", "shaders", "meshlets", "simplifying", "materialx-import", "surface-reading", "material-files", "graph", "starting", "cluster-levels", "left-out", "placing", "letting-go", "streamed-levels", "streamed-pictures", "opengl"],
    };

    /// <summary>Groups a run takes only when FLUXION_TEST_GROUPS names them: the light from everywhere in its many
    /// scenarios, which takes about four minutes on each device.</summary>
    public static readonly string[] Named = ["gi-scenarios"];

    /// <summary>Where a group needs no device.</summary>
    public const string NoDevice = "no GPU";

    /// <summary>Before a name in FLUXION_TEST_GROUPS, it leaves that group or set out of the run.</summary>
    public const char LeaveOut = '-';

    /// <summary>The least width of a column of seconds.</summary>
    private const int CellWidth = 6;

    private readonly HashSet<string> _wanted;
    /// <summary>Each group's time on each place, as its column says the place.</summary>
    private readonly List<(string Group, string Place, double Seconds, bool Failed)> _times = [];
    private readonly List<string> _near = [], _failures = [];
    private readonly long _started = Stopwatch.GetTimestamp();
    private string _place = NoDevice;

    public TestRun(string mode)
    {
        Quick = mode == "quick";
        string[] given = Environment.GetEnvironmentVariable("FLUXION_TEST_GROUPS") is { Length: > 0 } groups
            ? groups.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        var taken = given.Where(name => name[0] != LeaveOut).ToArray();
        var named = taken.Length > 0 ? taken : Sets.TryGetValue(mode, out var set) ? set : Groups.Except(Named).ToArray();
        _wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in named) _wanted.UnionWith(GroupsOf(name));
        foreach (var name in given.Where(name => name[0] == LeaveOut)) _wanted.ExceptWith(GroupsOf(name[1..]));
    }

    /// <summary>The groups a name in FLUXION_TEST_GROUPS stands for: a set's, or the one it names.</summary>
    private static string[] GroupsOf(string name) =>
        Sets.TryGetValue(name, out var members) ? members
        : Groups.Contains(name, StringComparer.OrdinalIgnoreCase) ? [name]
        : throw new ArgumentException($"FLUXION_TEST_GROUPS: no group {name}; the groups are {string.Join(", ", Groups)}, and the sets {string.Join(", ", Sets.Keys)}");

    /// <summary>The quick tier: the first GPU of each backend, along its compute path.</summary>
    public bool Quick { get; }

    /// <summary>The checks passed so far.</summary>
    public int Checks { get; private set; }

    /// <summary>The group running now, if any.</summary>
    public string? Group { get; private set; }

    /// <summary>Whether the processor draws in place of a graphics card. Its frames take seconds, so nothing is asked of their time.</summary>
    public static bool IsInSoftware(GraphicsDevice graphics) => graphics.Device.Info.Renderer.Contains("Basic Render", StringComparison.Ordinal);

    /// <summary>Whether something was done soon enough, which is asked of a graphics card alone.</summary>
    public static bool IsInTime(GraphicsDevice graphics, TimeSpan taken, double mostSeconds) => taken.TotalSeconds < mostSeconds || IsInSoftware(graphics);

    public bool Wants(string group) => _wanted.Contains(group);

    public bool WantsAny(IEnumerable<string> groups) => groups.Any(Wants);

    /// <summary>Runs <paramref name="body"/> as <paramref name="group"/> on <paramref name="place"/> where the run wants
    /// that group: timed, and said when done as <paramref name="what"/> says it, or as failed.</summary>
    public void Run(string group, string place, string what, Action body)
    {
        if (!Wants(group)) return;
        (Group, _place) = (group, place);
        Limit.Take(out _);
        var (checks, started) = (Checks, Stopwatch.GetTimestamp());
        string? failed = null;
        try
        {
            body();
        }
        catch (CheckFailed failure)
        {
            failed = failure.Message;
        }
        catch (Exception failure)
        {
            failed = failure.ToString();
        }
        var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        _times.Add((group, Short(place), seconds, failed is not null));
        Group = null;
        if (failed is null)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{place}: {what} ({seconds:0.0} s, {Checks - checks} checks)"));
            return;
        }
        _failures.Add($"{place}, {group}: {failed}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"FAIL  {place}, {group}, after {seconds:0.0} s: {failed}"));
        // On GitHub it stands on the run's page as well, where it is read without signing in.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") Console.WriteLine($"::error title=3D renderer::{InOneLine(_failures[^1])}");
    }

    /// <summary>A check in a group: a failure ends the group, saying what was compared.</summary>
    public void Check(bool passed, string what)
    {
        var compared = Limit.Take(out var near);
        if (!passed) throw new CheckFailed(what + compared);
        Checks++;
        if (near) _near.Add($"{_place}, {Group}: {what}{compared}");
    }

    /// <summary>A check said as it is made, for the modes that run one part alone and say every check: "ok", "near"
    /// or "FAIL", with what was compared; a failure fails the run.</summary>
    public void Say(bool passed, string what)
    {
        var compared = Limit.Take(out var near);
        if (!passed) Environment.ExitCode = 1;
        Console.WriteLine((passed ? near ? "near  " : "ok    " : "FAIL  ") + what + compared);
    }

    /// <summary>The table of seconds by group and device, the checks near their limits and the failures; the exit code.</summary>
    public int Finish()
    {
        var places = _times.Select(time => time.Place).Distinct().ToList();
        var groups = Groups.Where(group => _times.Any(time => time.Group == group)).ToList();
        var widths = places.Select(label => Math.Max(label.Length, CellWidth) + 2).ToList();
        var groupWidth = Math.Max(groups.DefaultIfEmpty("").Max(group => group.Length), "total".Length) + 2;
        var table = new StringBuilder("\nSeconds by group and device:\n");
        table.Append("".PadRight(groupWidth));
        for (var at = 0; at < places.Count; at++) table.Append(places[at].PadLeft(widths[at]));
        table.Append("total".PadLeft(CellWidth + 2)).Append('\n');
        foreach (var group in groups)
        {
            table.Append(group.PadRight(groupWidth));
            for (var at = 0; at < places.Count; at++)
            {
                var cells = _times.Where(time => time.Group == group && time.Place == places[at]).ToList();
                var cell = cells.Count == 0 ? "" : cells.Any(time => time.Failed) ? "FAIL" : Seconds(cells.Sum(time => time.Seconds));
                table.Append(cell.PadLeft(widths[at]));
            }
            table.Append(Seconds(_times.Where(time => time.Group == group).Sum(time => time.Seconds)).PadLeft(CellWidth + 2)).Append('\n');
        }
        table.Append("total".PadRight(groupWidth));
        for (var at = 0; at < places.Count; at++)
            table.Append(Seconds(_times.Where(time => time.Place == places[at]).Sum(time => time.Seconds)).PadLeft(widths[at]));
        table.Append(Seconds(_times.Sum(time => time.Seconds)).PadLeft(CellWidth + 2)).Append('\n');
        Console.Write(table.ToString());
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The run took {Stopwatch.GetElapsedTime(_started).TotalSeconds:0.0} s."));
        using (var process = Process.GetCurrentProcess())
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The most the process held was {process.PeakWorkingSet64 / MemoryUse.Gigabyte:0.00} GB."));
        if (_near.Count > 0)
        {
            Console.WriteLine($"\nPassed within {Limit.NearShare:P0} of their limits:");
            foreach (var near in _near) Console.WriteLine("  " + near);
        }
        if (_failures.Count == 0)
        {
            Console.WriteLine($"Renderer3D: {Checks} checks passed");
            return 0;
        }
        Console.WriteLine("\nFailed:");
        foreach (var failure in _failures) Console.WriteLine("  " + failure);
        Console.WriteLine($"Renderer3D: FAILED in {_failures.Count} groups, with {Checks} good checks");
        return 1;
    }

    /// <summary>A text as GitHub's commands take it.</summary>
    private static string InOneLine(string text) => text.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

    private static string Seconds(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>A device and path as a column of the table says it: "D3D12 HP", "Vulkan LP mesh", "WARP".</summary>
    private static string Short(string place) =>
        place.Replace("Direct3D 11 WARP", "WARP").Replace("HighPerformance", "HP").Replace("LowPower", "LP")
             .Replace(", Compute", "").Replace(", MeshShaders", " mesh");
}

/// <summary>A check that failed, its group ending there.</summary>
sealed class CheckFailed(string what) : Exception("check failed: " + what);
