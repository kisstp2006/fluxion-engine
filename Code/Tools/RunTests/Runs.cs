// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Xml.Linq;

namespace Fluxion.RunTests;

/// <summary>The graphics card a run draws on: none, the fast one, or the other.</summary>
enum Card { None, First, Second }

/// <summary>One program of tests run with its arguments and environment. <paramref name="Seconds"/> is about how long it
/// takes, for the longest to start first, and <paramref name="Threads"/> how many of the processor's it keeps busy.</summary>
sealed record Run(string Name, string Project, int Seconds, int Threads = 1)
{
    public string[] Arguments { get; init; } = [];
    public (string Name, string Value)[] Environment { get; init; } = [];
    public Card On { get; init; }
    /// <summary>For a run that draws what another draws, by another graphics API or on another device: only a change to how
    /// the engine speaks to the graphics card reaches it.</summary>
    public bool OtherDevice { get; init; }
    /// <summary>For a long run about one part of the engine: what the paths of that part's own files have in them. Between
    /// two steps of a work (<c>--near</c>) only a change to one of those reaches it.</summary>
    public string[] OwnFiles { get; init; } = [];
}

/// <summary>Every run of the engine's tests, and which of them a change can reach.</summary>
sealed class Runs(string engine, string libraries)
{
    private const string Groups = "FLUXION_TEST_GROUPS", Only = "FLUXION_TEST_ONLY", OnCard = "FLUXION_TEST_GPU", Starters = "FLUXION_TEST_STARTERS";
    private const string Core = "Fluxion.Core.Tests", Tool = "Fluxion.ProjectTool.Tests", Renderer = "Fluxion.Renderer3D.Tests", Interface = "Fluxion.Interface.Tests";
    /// <summary>The 3D groups that draw otherwise on a device of the processor's own.</summary>
    private const string SoftwareGroups = "surfaces,decals,picture-effects,toon,cluster-levels,streamed-levels,streamed-pictures,pictures,models";
    /// <summary>The 3D groups that hold materials against pictures of other renderers and by eye: about half of the time,
    /// they run beside the others.</summary>
    private const string MaterialGroups = "surfaces,toon,spheres,openpbr,matrix", OtherGroups = "-surfaces,-toon,-spheres,-openpbr,-matrix";
    /// <summary>The 3D groups worth their time between two steps of a work: whether a scene starts, is placed, let go and
    /// drawn as its pictures say.</summary>
    private const string NearGroups = "starting,placing,letting-go,readying,pictures,models";
    /// <summary>The starter that needs no module, and those made between two steps of a work.</summary>
    private const string EmptyStarter = "empty";
    private static readonly string[] NearStarters = [EmptyStarter, "3d"];
    private const string Templates = "Code/Tools/ProjectTool/Templates/";

    /// <summary>What decides how the engine speaks to the graphics card, beside the libraries that do. Of the core's
    /// graphics these are the files that make, draw or show something with it, and a new one that does belongs here: a
    /// fault of one left out shows on the other devices only once all is run.</summary>
    private static readonly string[] CardPaths =
        ["Data/Base/Shaders/", "Code/Engine/Core/Graphics/GraphicsDevice.cs", "Code/Engine/Core/Graphics/ShaderCache.cs", "Code/Engine/Core/Graphics/GlContext.cs",
            "Code/Engine/Core/Graphics/WindowSurface.cs", "Code/Engine/Core/Graphics/DisplayStretch.cs", "Code/Engine/Core/Graphics/FlatPicture.cs",
            "Code/Engine/Core/Graphics/PlacedPicture.cs", "Code/Engine/RendererCore/Renderer3D/Gpu/ShaderLibrary3D.cs", "Code/Engine/RendererCore/Renderer3D/Gpu/DriverShaders3D.cs",
            "Code/Engine/RendererCore/Renderer3D/Gpu/RenderGraph"];
    private static readonly string[] CardLibraries = ["fluxion-rhi/", "fluxion-shader/"];
    /// <summary>What no C# test reads: the documentation, the CI, the benches and what fetches large scenes.</summary>
    private static readonly string[] Untested = [".github/", ".gitignore", ".gitattributes", "LICENSE", "Code/Tools/Bench/", "Scenes/"];

    private readonly Projects _projects = Projects.Of(engine, libraries);

    public Run[] All { get; } =
    [
        new("ProjectTool", Tool, 200, 3),
        new("Renderer3D on Direct3D 12", Renderer, 480, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "D3D12"), (Groups, OtherGroups + ",-gi")], On = Card.First },
        new("Materials on Direct3D 12", Renderer, 300, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "D3D12"), (Groups, MaterialGroups)], On = Card.First, OwnFiles = ["/Material", "/Toon", "/toon", "/OpenPbr", "/openpbr", "/surface-"] },
        new("Renderer3D on Direct3D 11", Renderer, 500, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "D3D11"), (Groups, OtherGroups + ",-opengl")], On = Card.First, OtherDevice = true },
        new("Materials on Direct3D 11", Renderer, 400, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "D3D11"), (Groups, MaterialGroups)], On = Card.First, OtherDevice = true },
        new("Renderer3D on Vulkan", Renderer, 450, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "Vulkan"), (Groups, OtherGroups + ",-opengl")], On = Card.First, OtherDevice = true },
        new("Materials on Vulkan", Renderer, 300, 2) { Arguments = ["quick"], Environment = [(OnCard, "1"), (Only, "Vulkan"), (Groups, MaterialGroups)], On = Card.First, OtherDevice = true },
        new("Renderer3D on the processor", Renderer, 120, 4) { Arguments = ["quick"], Environment = [(OnCard, "0"), (Groups, SoftwareGroups)], OtherDevice = true },
        new("Light from everywhere", Renderer, 60, 2) { Environment = [(OnCard, "1"), (Only, "D3D12 HighPerformance"), (Groups, "gi")], On = Card.First, OwnFiles = ["/Gi", "/gi-", "/GlobalIllumination", "/Probe", "/probe", "/ScreenGi", "/DistanceFields", "/Glow", "/glow"] },
        new("Light from everywhere on the second card", Renderer, 130, 2) { Environment = [(OnCard, "1"), (Only, "D3D12 LowPower"), (Groups, "gi")], On = Card.Second, OtherDevice = true },
        new("XR", "Fluxion.XRPlugin.Tests", 70, 3) { OwnFiles = ["/XR", "/fluxion-xr/"] },
        new("Scripting", "Fluxion.ScriptingPlugin.Tests", 30),
        new("Graphs", "Fluxion.GraphsPlugin.Tests", 5),
        new("Graphs in games", "Fluxion.GraphGames.Tests", 20),
        new("Animation", "Fluxion.Animation.Tests", 10),
        new("Play", "Fluxion.Play.Tests", 20, 2),
        new("Live", "Fluxion.Live.Tests", 15, 2),
        new("Code description", "Fluxion.CodeDescription.Tests", 15, 2),
        new("Code worker", "Fluxion.CodeWorker.Tests", 40, 2),
        new("Plugin kernel", "Fluxion.Plugins.Kernel.Tests", 20, 2),
        new("Scene text", "Fluxion.SceneText.Tests", 10),
        new("Export", "Fluxion.Export.Tests", 5),
        new("Assets", "Fluxion.Assets.Tests", 60),
        new("Core", Core, 10),
        new("Material graphs", "Fluxion.MaterialGraphs.Tests", 10),
        new("Renderer2D", "Fluxion.Renderer2D.Tests", 10),
        new("Interface", Interface, 10),
        new("Interface shaders", Interface, 10) { Arguments = ["--shaders", "pictures"] },
        new("CSG", "Fluxion.CsgPlugin.Tests", 5),
        new("ImmediateUI", "Fluxion.ImmediateUI.Tests", 5),
        new("Icons", "Fluxion.IconFontMaker.Tests", 5),
        new("Import", "Fluxion.ImportPlugin.Tests", 5),
        new("Navigation", "Fluxion.Navigation.Tests", 5),
        new("Physics2D", "Fluxion.Physics2D.Tests", 5),
        new("Physics3D", "Fluxion.Physics3DPlugin.Tests", 5),
        new("Ragdoll", "Fluxion.RagdollPlugin.Tests", 5),
        new("Sound", "Fluxion.Sound.Tests", 5),
        new("Subtitles", "Fluxion.Subtitles.Tests", 5),
        new("Timeline", "Fluxion.Timeline.Tests", 5),
        new("Samples", "Fluxion.Samples.Tests", 15),
    ];

    /// <summary>The project file of a run.</summary>
    public string ProjectOf(Run run) => Array.Find(_projects.All, project => project.EndsWith($"/{run.Project}.csproj", StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"no project {run.Project}");

    /// <summary>The test projects no run is of: one is to be added for each.</summary>
    public IEnumerable<string> WithoutRun() => _projects.All.Where(project => project.EndsWith(".Tests.csproj", StringComparison.Ordinal) && !All.Any(run => ProjectOf(run) == project));

    /// <summary>The libraries' folders the tests are built from.</summary>
    public IEnumerable<string> Libraries() => All.SelectMany(run => _projects.BuiltFrom(ProjectOf(run)))
        .Where(project => project.StartsWith(libraries, StringComparison.OrdinalIgnoreCase)).Select(project => libraries + project[libraries.Length..].Split('/')[0] + "/").Distinct();

    /// <summary>The runs <paramref name="files"/> can reach, and those that only draw the same again on other
    /// devices.</summary>
    public (List<Run> Reached, List<Run> OnOtherDevices) ReachedBy(IReadOnlyCollection<string> files)
    {
        var (reached, others) = (new List<Run>(), new List<Run>());
        var changes = files.Select(file => new Change(this, file)).Where(change => !change.Untested).ToArray();
        foreach (var run in All)
        {
            if (run.Project == Tool)
            {
                if (StartersReachedBy(changes) is not { } starters) continue;
                reached.Add(run with { Environment = [(Starters, starters)] });
                continue;
            }
            var from = _projects.BuiltFrom(ProjectOf(run));
            var reaching = Array.FindAll(changes, change => change.Reaches(from) || run.Project == Core && change.ReadByCore);
            // The change to the card's part has to be one that reaches the run: an interface shader is nothing to the 3D renderer.
            if (reaching.Length > 0) (run.OtherDevice && !Array.Exists(reaching, change => change.Card || change.Unknown) ? others : reached).Add(run);
        }
        return (reached, others);
    }

    /// <summary>What of <paramref name="reached"/> is worth its time between two steps of a work: a few groups of the 3D
    /// renderer's tests, and <paramref name="moreGroups"/>, on Direct3D 12; the long runs about one part only where that
    /// part's own files are among <paramref name="files"/>; and two starters. With it, what that leaves out.</summary>
    public (List<Run> Kept, List<string> LeftOut) Near(IEnumerable<Run> reached, IReadOnlyCollection<string> files, string? moreGroups)
    {
        var (kept, leftOut) = (new List<Run>(), new List<string>());
        var parts = files.Select(file => file.Replace(engine, "/", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var run in reached)
        {
            if (run.OtherDevice || run.OwnFiles.Length > 0 && !Array.Exists(parts, file => run.OwnFiles.Any(file.Contains))) leftOut.Add(run.Name);
            else if (run.Project == Renderer && run.OwnFiles.Length == 0)
            {
                kept.Add(run with { Environment = [.. run.Environment.Where(set => set.Name != Groups), (Groups, moreGroups is null ? NearGroups : $"{NearGroups},{moreGroups}")] });
                leftOut.Add($"the other groups of {run.Name}");
            }
            else if (run.Project == Tool)
            {
                var asked = run.Environment.First(set => set.Name == Starters).Value;
                var starters = NearStarters.Where(starter => asked.Length == 0 || asked.Split(',').Contains(starter)).ToArray();
                if (starters.Length > 0) kept.Add(run with { Environment = [(Starters, string.Join(',', starters))] });
                leftOut.Add($"the other starters of {run.Name}");
            }
            else kept.Add(run);
        }
        return (kept, leftOut);
    }

    /// <summary>The starters of new games to make and run for the changes, apart by commas; all of them where it is empty,
    /// and null where neither they nor the tool that makes them is reached.</summary>
    private string? StartersReachedBy(Change[] changes)
    {
        var tool = _projects.BuiltFrom(ProjectOf(All.First(run => run.Project == Tool)));
        if (Array.Exists(changes, change => change.Reaches(tool) && change.Template is null)) return "";
        var modules = _projects.Modules;
        var starters = new List<string>();
        foreach (var folder in Directory.EnumerateDirectories(engine + Templates))
        {
            var (id, description) = (Path.GetFileName(folder), Path.Combine(folder, "template.xml"));
            if (!File.Exists(description)) continue;
            var needed = ((string?)XDocument.Load(description).Root!.Attribute("Requires") ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
            var from = needed.SelectMany(module => modules[module]).SelectMany(_projects.BuiltFrom).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (Array.Exists(changes, change => change.Template == id || change.Template is null && change.Reaches(from))) starters.Add(id);
        }
        // What the templates share is in folders that are no starter's.
        if (Array.Exists(changes, change => change.Template is { } id && !File.Exists($"{engine}{Templates}{id}/template.xml"))) return "";
        // The tool lists the modules by their project files.
        if (starters.Count == 0 && Array.Exists(changes, change => change.IsModuleProject)) starters.Add(EmptyStarter);
        return starters.Count == 0 ? null : string.Join(',', starters);
    }

    /// <summary>One changed file, and what it is to the tests.</summary>
    private sealed class Change
    {
        private readonly HashSet<string> _with;
        private readonly string? _library;

        public Change(Runs runs, string file)
        {
            var (engine, libraries) = (runs.Engine, runs.LibrariesFolder);
            var inEngine = file.StartsWith(engine, StringComparison.OrdinalIgnoreCase) ? file[engine.Length..] : null;
            _library = inEngine is null ? libraries + file[libraries.Length..].Split('/')[0] + "/" : null;
            _with = inEngine is null ? [] : runs._projects.With(file);
            Untested = file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || inEngine is not null && Array.Exists(Runs.Untested, inEngine.StartsWith);
            Unknown = !Untested && _library is null && _with.Count == 0;
            Card = inEngine is null ? CardLibraries.Any(library => _library!.EndsWith("/" + library, StringComparison.Ordinal)) : Array.Exists(CardPaths, inEngine.StartsWith);
            Template = inEngine?.StartsWith(Templates, StringComparison.Ordinal) == true ? inEngine[Templates.Length..].Split('/')[0] : null;
            var inCode = inEngine?.StartsWith("Code/Engine", StringComparison.Ordinal) == true;
            IsModuleProject = inCode && file.EndsWith(".csproj", StringComparison.Ordinal);
            ReadByCore = Template is not null || IsModuleProject || inCode && file.EndsWith("Plugin.cs", StringComparison.Ordinal);
        }

        /// <summary>Whether no test reads it.</summary>
        public bool Untested { get; }
        /// <summary>Whether nothing here says what it is: it is taken to reach everything.</summary>
        public bool Unknown { get; }
        /// <summary>Whether it is part of how the engine speaks to the graphics card.</summary>
        public bool Card { get; }
        /// <summary>The folder of the templates it is in.</summary>
        public string? Template { get; }
        public bool IsModuleProject { get; }
        /// <summary>Whether the core's tests read it as they run: they hold the plugins and templates against each other.</summary>
        public bool ReadByCore { get; }

        /// <summary>Whether it is part of one of the projects something is built from.</summary>
        public bool Reaches(HashSet<string> builtFrom) =>
            Unknown || (_library is not null ? builtFrom.Any(project => project.StartsWith(_library, StringComparison.OrdinalIgnoreCase)) : _with.Overlaps(builtFrom));
    }

    private string Engine => engine;
    private string LibrariesFolder => libraries;
}
