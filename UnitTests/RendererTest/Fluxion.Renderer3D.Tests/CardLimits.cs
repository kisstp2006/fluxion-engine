// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using Fluxion.Renderer3D;

/// <summary>What the graphics card is asked for has an end, whatever a game or a file says: a loop of its shaders runs a whole number of
/// times there is a most of, so that infinity and what is no number end it too, and the settings its numbers come from are kept to what
/// it can do. A card kept busy for seconds is taken from the program by the system.</summary>
static partial class CardLimits
{
    /// <summary>What Direct3D 12 and Vulkan draw at most by one call of mesh shaders.</summary>
    private const uint MostMeshGroups = 1 << 22;

    /// <summary>The loops that go on for as long as something says so, by their file, and where the number is that brings each to its end: the
    /// walk over a pixel's lights, and a path of light. None is needed for the walk through the path tracer's tree, which comes to each box
    /// once, nor for the graphics card's own through the scene.</summary>
    private static readonly Dictionary<(string File, string Goes), (string File, string Number)?> GoingOn = new()
    {
        [("lit.fxs", "light_walk_going()")] = ("light-bins.fxs", "walk_last"),
        [("toon.fxs", "light_walk_going()")] = ("light-bins.fxs", "walk_last"),
        [("light-around.fxs", "light_walk_going()")] = ("light-bins.fxs", "walk_last"),
        [("shade-pixel.fxs", "light_walk_going()")] = ("light-bins.fxs", "walk_last"),
        [("path-trace-body.fxs", "going")] = ("path-trace-body.fxs", "bounces"),
        [("path-trace-tree.fxs", "going")] = null,
        [("path-trace-rays.fxs", "ray_next(ray)")] = null,
    };

    /// <summary>The shaders' loops: each ends at a constant, at a whole number that <c>loop_end</c> (numbers.fxs) made of the float a buffer
    /// has, at a list's own length, which was a whole number all along, or once nothing is left of a number that is halved or of a word whose
    /// bits are taken away. One that is of no such kind, nor among <see cref="GoingOn"/>, is told as one without an end.</summary>
    public static void Loops(Action<bool, string> check)
    {
        var assembly = typeof(ShaderLibrary3D).Assembly;
        var sources = assembly.GetManifestResourceNames().Where(name => name.StartsWith(ShaderLibrary3D.Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)
                              .ToDictionary(name => name[ShaderLibrary3D.Prefix.Length..], name =>
                              {
                                  using var text = new StreamReader(assembly.GetManifestResourceStream(name)!);
                                  return text.ReadToEnd();
                              });
        var constants = NamesOf(Constant());
        var privates = NamesOf(Private());
        var loops = 0;
        var endless = new List<string>();
        foreach (var (file, source) in sources)
            foreach (Match loop in Loop().Matches(source))
            {
                loops++;
                if (!HasEnd(file, source, loop.Groups)) endless.Add($"{file}: {loop.Groups["goes"].Value}");
            }
        check(loops > 0 && endless.Count == 0, $"of the shaders' {loops} loops {endless.Count} go on for as long as a buffer's float says, or nobody knows how long:\n  {string.Join("\n  ", endless)}");

        bool HasEnd(string file, string source, GroupCollection loop)
        {
            var (counter, goes) = (loop["counter"].Value, loop["goes"].Value);
            if (GoingOn.TryGetValue((file, goes), out var asked)) return asked is not { } by || IsKept(sources[by.File], by.Number);
            if (goes == $"{counter} >= 0") return IsConstant(source, loop["start"].Value);
            if (Left().Match(goes) is { Success: true } left) return Regex.IsMatch(source, string.Format(CultureInfo.InvariantCulture, @"\b{0} = {0} (?:/ 2u|>> 1u|& \({0} - 1u\))[;)]", left.Groups["counter"].Value));
            var ends = goes.Split(" && ").Select(part => End().Match(part).Groups).Where(end => end["end"].Success && (counter.Length == 0 || end["counter"].Value == counter))
                           .Select(end => end["end"].Value).ToArray();
            return ends.Any(end => IsConstant(source, end))
                || ends.Length > 0 && loop["type"].Value != "float" && ends.All(end => IsLength(source, end) && Word().Matches(end).All(word => IsLength(source, MadeAs(source, word.Value))));
        }

        HashSet<string> NamesOf(Regex declared) => sources.Values.SelectMany(source => declared.Matches(source)).Select(found => found.Groups["name"].Value).ToHashSet();
        // Made of numbers and constants alone, which a variable of the file's own may be named as.
        bool IsConstant(string source, string value) =>
            Word().Matches(value).All(word => word.Value is "int" or "uint" || constants.Contains(word.Value) && !Regex.IsMatch(source, $@"(?<!const )\b(?:float|uint|int) {word.Value}\b"));
        // No float cut to a whole number, nor what a function left in a variable of the whole file's, which may be one.
        bool IsLength(string source, string value) =>
            IsConstant(source, value) || !FromFloat().IsMatch(value) && (value.Contains("loop_end(", StringComparison.Ordinal) || !Word().Matches(value).Any(word => privates.Contains(word.Value)));
        // A constant, loop_end's, or the lesser of a number and a constant, whatever it is given.
        bool IsKept(string source, string name)
        {
            var given = Regex.Matches(source, $@"\b{name} = (?<value>[^;]*);").Select(found => found.Groups["value"].Value).ToArray();
            return given.Length > 0 && given.All(value => IsConstant(source, value) || value.StartsWith("loop_end(", StringComparison.Ordinal)
                                                       || Lesser().Match(value) is { Success: true } lesser && IsConstant(source, lesser.Groups["most"].Value));
        }
        static string MadeAs(string source, string name) => Regex.Match(source, $@"\bu?int {name} = (?<value>[^;]*);").Groups["value"].Value;
    }

    /// <summary>A path of light is ended by chance however much light it carries, and what those that go on carry is divided by how likely they were to,
    /// so that the picture stays as bright: between white walls each would go by as many surfaces as there may be otherwise.</summary>
    public static void Paths(Action<bool, string> check)
    {
        var chance = Chance().Match(ShaderLibrary3D.Source("path-trace-body.fxs"));
        var most = chance.Success ? float.Parse(chance.Groups["most"].Value, CultureInfo.InvariantCulture) : 1;
        check(most < 1, string.Create(CultureInfo.InvariantCulture, $"of the paths that carry all their light {most:P0} go on from a surface"));
    }

    /// <summary>The most the shaders' loops count to is the most their settings can be.</summary>
    public static void Settings(Action<bool, string> check)
    {
        var asked = QualityPreset3D.Default with { FocusSamples = int.MaxValue, BlurSamples = int.MaxValue, SmaaSearch = int.MaxValue, ReflectionSteps = int.MaxValue };
        var kept = asked.Clamped;
        var clouds = SkyRenderer3D.Quality(new Sky3D { CloudQuality = CloudQuality3D.Custom, CloudSteps = int.MaxValue, CloudLightSteps = int.MaxValue });
        var bounces = PathTracer3D.BouncesOf(new PathTracing3D { Bounces = int.MaxValue });
        var groups = SceneRenderer3D.MostItemsOf(GeometryPath3D.MeshShaders);
        var told = string.Create(CultureInfo.InvariantCulture,
            $"focus {kept.FocusSamples}, blur {kept.BlurSamples}, edges {kept.SmaaSearch}, reflections {kept.ReflectionSteps}, clouds {clouds.Steps} and {clouds.LightSteps}, bounces {bounces}, mesh groups {groups}");
        check(kept is { FocusSamples: 512, BlurSamples: 512, SmaaSearch: 512, ReflectionSteps: 512 } && clouds is { Steps: 512, LightSteps: 64 } && bounces == 64 && groups == MostMeshGroups,
              $"numbers without an end are the most a card's loop takes and one call draws: {told}");
        var least = (asked with { FocusSamples = -1, BlurSamples = -1, SmaaSearch = -1 }).Clamped;
        var fewest = SkyRenderer3D.Quality(new Sky3D { CloudQuality = CloudQuality3D.Custom, CloudSteps = -1, CloudLightSteps = -1 });
        check(least is { FocusSamples: 1, BlurSamples: 2, SmaaSearch: 1 } && fewest is { Steps: 1, LightSteps: 1 } && PathTracer3D.BouncesOf(new PathTracing3D { Bounces = -1 }) == 0,
              $"and those under nought the least: {least}, clouds {fewest}");
    }

    [GeneratedRegex(@"^\s*const (?:uint|int|float) (?<name>\w+) = ", RegexOptions.Multiline)]
    private static partial Regex Constant();

    [GeneratedRegex(@"^\s*private \w+ (?<name>\w+);", RegexOptions.Multiline)]
    private static partial Regex Private();

    [GeneratedRegex(@"^\s*(?:\[\[\w+\]\] )?(?:for \((?<type>\w+) (?<counter>\w+) = (?<start>[^;]*); (?<goes>[^;]*);|(?:for|while) \((?<goes>.*)\) \{)", RegexOptions.Multiline)]
    private static partial Regex Loop();

    /// <summary>For as long as anything is left of a number.</summary>
    [GeneratedRegex(@"^(?<counter>\w+) (?:!=|>) 0u$")]
    private static partial Regex Left();

    [GeneratedRegex(@"^(?<counter>\w+) <=? (?<end>.+)$")]
    private static partial Regex End();

    /// <summary>A float cut to a whole number.</summary>
    [GeneratedRegex(@"\bu?int\((?!loop_end\(|local_id\b)")]
    private static partial Regex FromFloat();

    [GeneratedRegex(@"^(?<asked>\S+) < (?<most>\w+) \? \k<asked> : \k<most>$")]
    private static partial Regex Lesser();

    /// <summary>How likely a path goes on at the most, by which the light of one that does is divided.</summary>
    [GeneratedRegex(@"^const float most_followed = (?<most>[\d.]+);.*\bfollowed = clamp\([^;]*, most_followed\);\s*going = chance\(\) < followed;\s*carried = carried / followed;", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Chance();

    [GeneratedRegex(@"\b[a-z_]\w*")]
    private static partial Regex Word();
}
