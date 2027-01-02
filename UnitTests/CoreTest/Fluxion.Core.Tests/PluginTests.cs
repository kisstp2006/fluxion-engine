// SPDX-License-Identifier: MIT OR Apache-2.0
// Plugins: registered by the generator from their attributes and namespaces,
// started in the order they need each other with their services made from
// what their constructors ask, settings sections read from the project file
// and its secrets, a plugin's systems added to a state's world, a plugin off
// left out, and what is wrong said before anything starts.
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using TestGame.Plugins;

namespace TestGame.Plugins
{
    /// <summary>What the plugins below did, in order.</summary>
    internal static class Happened
    {
        public static readonly List<string> Log = [];
    }

    public enum Region { NorthAmerica, Europe }
}

namespace TestGame.Plugins.Net
{
    [Plugin("Networking", Version = "1.3.0", MinimumEngine = "0.5")]
    public sealed class NetPlugin : GamePlugin
    {
        public override void Start(PluginContext context) => Happened.Log.Add("net started");
        public override void Stop() => Happened.Log.Add("net stopped");
    }

    [ProjectSettings("net", Label = "Networking")]
    public sealed class NetSettings
    {
        public string Host = "localhost";
        public int Port = 80;
        public Region Region = Region.NorthAmerica;
    }

    public sealed class NetClient(NetSettings settings) : GameService
    {
        public NetSettings Settings { get; } = settings;
        protected override void Start() => Happened.Log.Add("client started");
        protected override void Stop() => Happened.Log.Add("client stopped");
    }
}

namespace TestGame.Plugins.Scores
{
    [Plugin("Scoreboard", Version = "2.0", LeaveOut = ["Examples/**"])]
    [DependsOn(typeof(Net.NetPlugin), MinimumVersion = "1.2")]
    [UsesIfPresent(typeof(Unused.UnusedPlugin))]
    [FormerName("Points", "HighScores")]
    public sealed class ScoresPlugin : GamePlugin
    {
        public override void Start(PluginContext context) => Happened.Log.Add("scores started with " + context.Service<Net.NetClient>().Settings.Host);
        public override void Stop() => Happened.Log.Add("scores stopped");
    }

    [ProjectSettings("scores")]
    public sealed class ScoresSettings
    {
        public string GameId = "";
        [Secret] public string PrivateKey = "";
        public string[] Tables = ["main"];
        public bool HighFirst = true;
        public float Wait = 0.5f;
    }

    public sealed class ScoreBoard(ScoresSettings settings, Net.NetClient net, Board board) : GameService
    {
        public ScoresSettings Settings { get; } = settings;
        public Net.NetClient Net { get; } = net;
        public Board Board { get; } = board;
        public int Frames { get; private set; }
        protected override void Update() => Frames++;
    }

    /// <summary>Asked for by <see cref="ScoreBoard"/>, so made before it whatever their names.</summary>
    public sealed class Board : GameService;

    public sealed class Sender : GameSystem
    {
        public static int Calls;
        protected override void Update() => Calls++;
    }
}

namespace TestGame.Plugins.Unused
{
    [Plugin("Never on", Graphics = Fluxion.Rhi.Backend.D3D12)]
    public sealed class UnusedPlugin : GamePlugin
    {
        public override void Start(PluginContext context) => Happened.Log.Add("unused started");
    }

    public sealed class UnusedService : GameService;

    [ProjectSettings("unused")]
    public sealed class UnusedSettings
    {
        public int Count = 1;
    }
}

internal static partial class Program
{
    [ProjectSettings("test_game")]
    public sealed class TestGameSettings
    {
        public string Title = "untitled";
        public Fluxion.Core.Assets.AssetId FirstLevel;
    }

    private sealed class Playing : GameState;

    private const string PluginProject = """
        {
          "fluxion_project": 2,
          "application": { "name": "Plugged" },
          "plugins": { "enabled": ["Scores", "Net"] },
          "net": { "host": "example.test", "port": 7777, "region": "europe" },
          "scores": { "game_id": "1234", "tables": ["daily", "weekly"], "high_first": false, "wait": 2, "private_key": "in the wrong file" },
          "test_game": { "title": "Plugged", "first_level": "uid://0f8fad5b-d9cb-469f-a165-70867728950e" }
        }
        """;

    private static void PluginsRegistered()
    {
        Check(PluginCatalog.Find("Net") is { Name: "Networking", Version: "1.3.0" }, "a plugin's id is its namespace's last part");
        var scores = PluginCatalog.Find("Scores")!;
        Check(scores.DependsOn.SequenceEqual([new PluginDependency("Net", "1.2")]) && scores.UsesIfPresent.SequenceEqual(["Unused"]),
              "what it needs and uses, by id");
        Check(scores.LeaveOut.SequenceEqual(["Examples/**"]) && scores.Services.Select(service => service.Type.Name).SequenceEqual(["Board", "ScoreBoard"]),
              "its files left out of an export, and its services, each after those it asks for");
        Check(PluginCatalog.Find("Points") == scores && PluginCatalog.IdNow("HighScores") == "Scores" && PluginCatalog.IdNow("Nowhere") == "Nowhere", "found by what it was called before");
        using (var older = ProjectFile.FromText("""{ "fluxion_project": 2, "plugins": { "enabled": ["Points", "Net", "Scores"] } }"""))
            Check(older.EnabledPlugins.SequenceEqual(["Scores", "Net"]), "a project that names it so has it, once: " + string.Join(", ", older.EnabledPlugins));
        Check(scores.Systems.Length == 1 && scores.Systems[0]() is TestGame.Plugins.Scores.Sender, "and its systems");
        Check(SettingsCatalog.Find(typeof(TestGame.Plugins.Net.NetSettings)) is { Section: "net", Label: "Networking", Plugin: "Net" }, "a plugin's settings are its own");
        var game = SettingsCatalog.Find(typeof(TestGameSettings))!;
        Check(game.Plugin is null && game.Fields.Select(field => field.Key).SequenceEqual(["title", "first_level"]), "the game's settings, keys in snake case");
        Check(SettingsCatalog.Find(typeof(TestGame.Plugins.Scores.ScoresSettings))!.Fields.Single(field => field.Secret).Key == "private_key", "a secret field is marked");
    }

    private static void PluginsStarted()
    {
        var project = NewFolder("plugged");
        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), PluginProject);
        Directory.CreateDirectory(Path.Combine(project, ".fluxion"));
        File.WriteAllText(Path.Combine(project, ".fluxion", "secrets.json"), """{ "scores": { "private_key": "hidden", "game_id": "not read here" } }""");
        Happened.Log.Clear();
        TestGame.Plugins.Scores.Sender.Calls = 0;
        var options = new GameApplicationOptions { Backend = Backend.None, ProjectRoot = project, UserRoot = TestUserFolder, FixedFrameSeconds = FrameSeconds };
        using (var application = new GameApplication(options))
        {
            var plugins = application.Plugins;
            Check(plugins.Enabled.Select(plugin => plugin.Id).SequenceEqual(["Net", "Scores"]), "a plugin starts after the one it needs");
            Check(Happened.Log.SequenceEqual(["net started", "client started", "scores started with example.test"]),
                  "each plugin, then its services: " + string.Join(", ", Happened.Log));
            var net = plugins.Settings<TestGame.Plugins.Net.NetSettings>();
            Check(net is { Host: "example.test", Port: 7777, Region: Region.Europe }, "a section read into its fields, an enum by its snake-case name");
            var scores = plugins.Settings<TestGame.Plugins.Scores.ScoresSettings>();
            Check(scores.GameId == "1234" && scores.Tables.SequenceEqual(["daily", "weekly"]) && !scores.HighFirst && scores.Wait == 2f, "strings, arrays, booleans, numbers");
            Check(scores.PrivateKey == "hidden", "a secret only from the secrets file, and the rest never from it");
            var game = plugins.Settings<TestGameSettings>();
            Check(game.Title == "Plugged" && game.FirstLevel == Fluxion.Core.Assets.AssetId.Parse(HeroUid), "the game's own section, an asset by its id");
            Check(!plugins.TryGetSettings<TestGame.Plugins.Unused.UnusedSettings>(out _) && !plugins.IsEnabled("Unused"), "a plugin off has no settings and does not start");
            var board = plugins.Service<TestGame.Plugins.Scores.ScoreBoard>();
            Check(plugins.TryGetService<TestGame.Plugins.Scores.ScoreBoard>(out var same) && same == board && !plugins.TryGetService<TestGame.Plugins.Unused.UnusedService>(out _),
                  "a service is asked for by its type, and one of a plugin that is off is not there");
            Check(board.Net == plugins.Service<TestGame.Plugins.Net.NetClient>() && board.Board == plugins.Service<TestGame.Plugins.Scores.Board>(), "services made with the services they ask for");

            application.SetState(new Playing());
            application.RunFrame();
            application.RunFrame();
            Check(board.Frames == 2 && TestGame.Plugins.Scores.Sender.Calls == 2, "services and a plugin's systems run every frame");
            Happened.Log.Clear();
        }
        Check(Happened.Log.SequenceEqual(["scores stopped", "client stopped", "net stopped"]), "stopped the other way round: " + string.Join(", ", Happened.Log));

        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), """{ "fluxion_project": 2, "plugins": { "enabled": ["Scores", "Nowhere"] } }""");
        try
        {
            using var broken = new GameApplication(options);
            Check(false, "a project with plugins missing does not start");
        }
        catch (InvalidOperationException wrong)
        {
            Check(wrong.Message.Contains("Nowhere is turned on but is not built into the game") && wrong.Message.Contains("Scoreboard needs the plugin Net"),
                  "what is wrong is said, all of it: " + wrong.Message);
        }
        var unfit = new List<UnfitPlugin>();
        options.PluginProblems = unfit;
        using (new GameApplication(options)) { }
        options.PluginProblems = null;
        Check(unfit.Any(problem => problem is { Lacking: "Scoreboard", Needed: "Net" }) && unfit.Any(problem => problem.Needed is null && problem.Message.Contains("Nowhere")),
              "one that lacks another says which, for an editor to turn it on: " + string.Join("; ", unfit));
        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), """{ "fluxion_project": 1 }""");
        Check(Throws<FormatException>(() => new GameApplication(options).Dispose()), "a project file of another version is refused");
        Check(PluginCatalog.AtLeast("1.10", "1.9") && !PluginCatalog.AtLeast("1.2", "1.2.1") && PluginCatalog.AtLeast("2", ""), "versions held number by number");
        string[] inOrder = ["0.9", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.2", "1.0.0-alpha.10", "1.0.0-alpha.next", "1.0.0-beta", "1.0", "1.0.1-alpha.1", "1.0.1", "1.10"];
        for (var at = 1; at < inOrder.Length; at++)
            Check(VersionNumber.Compare(inOrder[at - 1], inOrder[at]) < 0 && VersionNumber.Compare(inOrder[at], inOrder[at - 1]) > 0, $"{inOrder[at - 1]} comes before {inOrder[at]}");
        Check(VersionNumber.Compare("1", "1.0.0") == 0 && VersionNumber.Compare("1.0.0+abc", "1.0.0") == 0, "noughts at the end and how it was built make no other version");
        Check(GameApplication.EngineVersion == EngineFolders.NumberOf(EngineFolder()), "the engine knows its number: " + GameApplication.EngineVersion);
    }
}

internal static partial class Program
{
    private static void NewProjects()
    {
        var engine = EngineFolder();
        ProjectStarters(engine);
        var folder = NewFolder("new-game");
        var written = ProjectTemplate.Create(folder, "Meadow", engine);
        Check(written.Contains("Meadow.slnx") && written.Contains("Game/Game.csproj") && written.Contains("Plugins/Plugins.csproj")
              && written.Contains("Directory.Build.props") && written.Contains(ProjectTemplate.MainScenePath + ".uid"), "a game's files: " + string.Join(", ", written));
        Check(File.ReadAllText(Path.Combine(folder, "Directory.Build.props")).Contains("Fluxion.props") && !File.ReadAllText(Path.Combine(folder, "Game", "Program.cs")).Contains('\r'),
              "its props bring in the engine's, its text has LF line ends");
        var game = System.Xml.Linq.XDocument.Load(Path.Combine(folder, "Game", "Game.csproj"));
        var icon = game.Descendants("ApplicationIcon").Single().Value;
        var localIcon = Path.Combine(folder, "Game", icon);
        var templateIcon = Path.Combine(new ProjectCatalog(engine).Templates, "common", "Game", icon);
        Check(icon == "icon.ico" && File.ReadAllBytes(localIcon).SequenceEqual(File.ReadAllBytes(templateIcon)),
              "the game uses a local copy of the wizard icon");
        File.WriteAllBytes(localIcon, [1, 2, 3]);
        Check(new FileInfo(templateIcon).Length > 3, "replacing the game icon leaves the common template unchanged");
        using (var project = ProjectFile.FromText(File.ReadAllText(Path.Combine(folder, ProjectFile.FileName))))
        {
            var mainId = File.ReadAllText(Path.Combine(folder, "scenes", "main.json.uid")).Trim();
            Check(project.Name == "Meadow" && project.MainScene == mainId && project.EnabledPlugins.Count == 0, "the project names its main scene by its id");
        }
        Check(Throws<IOException>(() => ProjectTemplate.Create(folder, "Meadow", engine)) && Throws<ArgumentException>(() => ProjectTemplate.Create(NewFolder("bad-name"), "2 Fast", engine)),
              "never over another folder, and a name a namespace can have");

        var report = Path.Combine(folder, "stats.json");
        var options = GameApplicationOptions.FromArguments(["--headless", "--frames", "3", "--mine", "--project", folder, "--stats", report, "--vsync", "off"]);
        Check(options.Backend == Fluxion.Platform.Backend.None && options.FrameLimit == 3 && options.ProjectRoot == Path.GetFullPath(folder)
              && options.StatsPath == Path.GetFullPath(report) && options.VerticalSync == false, "a game's command line");
        options.UserRoot = TestUserFolder;
        var frames = 0;
        using (var application = new GameApplication(options))
        {
            Check(application.MainScene is { } scene && scene.StartsWith(AssetId.Scheme, StringComparison.Ordinal), "the application knows the main scene");
            application.SetState(new FrameCounting(() => frames++));
            application.Run();
        }
        Check(frames == 3, "and runs as many frames as it is told");
        using (var application = new GameApplication(options))
        {
            var asking = new SceneAsking();
            application.SetState(asking);
            application.Run();
            Check(asking.Asker.Rooted && asking.Asker.Report.Finished, "a script of another language saves and loads a scene through the running state, and reads what is loading");
            Check(asking.Asker.TextRead, "and loads the scene's file as a text resource by its handle, and reads it");
        }
        using (var stats = System.Text.Json.JsonDocument.Parse(File.ReadAllText(report)))
        {
            var root = stats.RootElement;
            Check(root.GetProperty("fluxion_frame_stats").GetInt32() == FrameStats.FormatVersion && root.GetProperty("frames").GetInt32() == 3
                  && root.GetProperty("work_ms").GetProperty("max").GetDouble() > 0 && root.GetProperty("busy_ms").GetProperty("max").GetDouble() > 0
                  && root.GetProperty("parts_busy_ms").EnumerateObject().Any() && root.GetProperty("slowest").GetArrayLength() == 3
                  && root.GetProperty("allocated_bytes").GetProperty("max").GetDouble() >= 0 && root.GetProperty("collections").GetInt32() >= 0,
                  "a report of what each frame cost, every frame of a run too short to leave a warm-up out");
            Check(root.GetProperty("parts_ms").TryGetProperty("files read", out var reading) && reading.GetDouble() >= 0 && root.GetProperty("card_ms").ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("card_p10_ms", out _)
                  && root.GetProperty("slowest")[0].GetProperty("parts_ms").EnumerateObject().Any(), "and of what its parts took, in all frames and in each of the slowest");
        }
        Check(Fluxion.Core.Graphics.GraphicsDevice.VerticalSync.Value == false, "this run's frames do not wait for the screen");
        Fluxion.Core.Graphics.GraphicsDevice.VerticalSync.Reset();
        const int TakenBytes = 100_000;
        var taking = new FrameStats(report, 1);
        taking.Add(default);
        // Longer than there is room for, which the frames must not be charged with.
        taking.Add(default);
        var taken = new byte[TakenBytes];
        GC.Collect();
        taking.Add(default);
        GC.KeepAlive(taken);
        taking.Add(default);
        Check(taking.Frames is [_, { AllocatedBytes: 0 }, { AllocatedBytes: >= TakenBytes and < TakenBytes * 2, Collections: >= 1 }, { AllocatedBytes: 0 }],
              $"each frame's memory and collections are its own, without the report's own room: {string.Join(", ", taking.Frames.ToArray())}");
        var spread = FrameStats.Spread.Of([5, 1, 4, 2, 3, 100, 6, 7, 8, 9]);
        Check(Math.Abs(spread.Mean - 14.5) < 1e-9 && spread.P50 == 6 && spread.P95 == 100 && spread.Max == 100,
              "the spread of a frame's times: the mean, the middle, the slow ones, the slowest");
    }

    private static void ProjectStarters(string engine)
    {
        var catalog = new ProjectCatalog(engine);
        var folder = Path.Combine(NewFolder("starters"), "Games & Demos");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(engine, "Code"), "*Plugin.cs", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) is "GamePlugin.cs" || !File.ReadAllText(file).Contains(": GamePlugin")) continue;
            var needs = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"^\[DependsOn\(typeof\((?:\w+\.)*(\w+)Plugin\)", System.Text.RegularExpressions.RegexOptions.Multiline)
                .Select(found => found.Groups[1].Value);
            var own = catalog.Modules.SingleOrDefault(m => Path.GetFullPath(Path.GetDirectoryName(m.Project)!, engine) == Path.GetDirectoryName(file));
            Check(own is not null && needs.SequenceEqual(own.Requires), $"{Path.GetFileName(file)}'s project offers it to new projects with what it depends on");
        }
        Check(catalog.Modules.All(m => m.Summary.Length > 0 && m.Requires.All(id => catalog.Modules.Any(other => other.Id == id)))
              && catalog.Starters[0].Id == "empty" && catalog.Starters.All(s => File.Exists(s.Preview)), "every template and module describes itself");
        Check(!ProjectTemplate.IsName("class") && !ProjectTemplate.IsName("NUL") && !ProjectTemplate.IsName("Program")
              && ProjectTemplate.IsName(ProjectTemplate.SuggestName("2 Fast")), "game titles and C# identifiers are distinct");
        Check(ProjectTemplate.SuggestName("night flight") == "NightFlight" && ProjectTemplate.SuggestName("Entity") == "GameEntity"
              && ProjectTemplate.SuggestName("system") == "GameSystem" && ProjectTemplate.SuggestName("Script") == "GameScript", "a title's words are capitalised, and none hides a type the game uses");
        foreach (var id in (string[])["ui-basic", "ui-tour", "immediate-tour", "cards", "2d", "2d-graphs", "2d-basic", "platformer", "top-down", "3d", "3d-basic", "third-person", "vr", "materials", "shaders", "light", "physics", "timeline"])
        {
            var ui = ProjectTemplate.Plan(catalog, folder + " scene " + id, "Paper", id);
            ui.Create();
            var scene = File.ReadAllText(Path.Combine(ui.Folder, ProjectTemplate.MainScenePath));
            foreach (System.Text.RegularExpressions.Match script in System.Text.RegularExpressions.Regex.Matches(scene, "\"type\": \"Paper\\.(\\w+)\""))
                Check(File.ReadAllText(Path.Combine(ui.Folder, "Game", script.Groups[1].Value + ".cs")).Contains($"public sealed class {script.Groups[1].Value} : Script"), $"{id}'s scene has the script {script.Groups[1].Value}, which stands in the file called so");
            // A scene may have what others have in them, and materials what they are made of. What is for people is named by nothing.
            var named = string.Concat(ui.Files.Where(p => Path.GetExtension(p) is ".json" or ".mat3d" or ".mat2d" or ".matpass" or ".mtlx" or ".frames" or ".tileset" or ".timeline").Select(p => File.ReadAllText(Path.Combine(ui.Folder, p))));
            Check(!scene.Contains("res://") && !named.Contains("{{") && ui.Files.Where(p => p.StartsWith("Assets/") && p.EndsWith(".uid") && !p.EndsWith(".md.uid") && !p.EndsWith(".txt.uid"))
                  .All(p => named.Contains(File.ReadAllText(Path.Combine(ui.Folder, p)).Trim())), $"{id}'s scene names its assets by their ids");
        }
        foreach (var file in catalog.Starters.SelectMany(s => s.Shares.Prepend(s.Folder)).Distinct().SelectMany(from => Directory.EnumerateFiles(from, "*.json.tpl", SearchOption.AllDirectories)))
        {
            // An entity's own line is indented as far as this in every scene; what a scene used in it changes stands deeper.
            var ids = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "(?m)^ {6}\"uuid\": \"([^\"]+)\"").Select(line => line.Groups[1].Value).ToList();
            Check(ids.Distinct().Count() == ids.Count, $"every entity in {file} has a UUID of its own");
        }
        var tour = catalog.Starters.First(s => s.Shares.Count > 0);
        var toured = ProjectTemplate.Plan(catalog, folder + " tour", "A \"Tour\" & more", tour.Id);
        toured.Create();
        var readMe = File.ReadAllText(Path.Combine(toured.Folder, "README.md"));
        Check(tour.Shares.All(shared => Directory.EnumerateFiles(shared, "*.tpl", SearchOption.AllDirectories)
              .All(file => toured.Files.Contains(Path.ChangeExtension(Path.GetRelativePath(shared, file), null).Replace('\\', '/')))), "a template has the files it shares with others");
        Check(readMe.StartsWith("# A \"Tour\" & more\n\n" + tour.Controls, StringComparison.Ordinal) && !readMe.Contains("{{") && !toured.Files.Contains("guide.md"),
              "a project's README begins with its title and what its keys do, and has no guide beside it");
        foreach (var guided in catalog.Starters.Where(s => File.Exists(Path.Combine(s.Folder, "guide.md"))))
        {
            var told = ProjectTemplate.Plan(catalog, folder + " guided " + guided.Id, "Guided", guided.Id);
            told.Create();
            var guide = File.ReadAllText(Path.Combine(guided.Folder, "guide.md")).Trim().ReplaceLineEndings("\n");
            Check(File.ReadAllText(Path.Combine(told.Folder, "README.md")).Contains(guide), $"{guided.Id}'s README has its guide");
            foreach (System.Text.RegularExpressions.Match named in System.Text.RegularExpressions.Regex.Matches(guide, @"`((?:Game|Assets|scenes)/[^`*]+\.\w+)`"))
                Check(File.Exists(Path.Combine(told.Folder, named.Groups[1].Value)), $"{guided.Id}'s guide names {named.Groups[1].Value}, which is there");
        }
        var sample = ProjectTemplate.Plan(catalog, folder + " cards", "Pairs", "cards");
        sample.Create();
        Check(!sample.Files.Contains("Game/MainState.cs") && !File.ReadAllText(Path.Combine(sample.Folder, "README.md")).Contains("MainState")
              && File.ReadAllText(Path.Combine(sample.Folder, "scenes/main.json")).Split(File.ReadAllText(Path.Combine(sample.Folder, "scenes/card.json.uid")).Trim()).Length == 17,
              "a sample needs no first state, and its cards are instances of a scene named by its id");
        Check(Throws<ArgumentException>(() => ProjectTemplate.Plan(catalog, folder, "Game", "invalid"))
              && Throws<ArgumentException>(() => ProjectTemplate.Plan(catalog, folder, "Game", modules: ["Missing"]))
              && Throws<ArgumentException>(() => ProjectTemplate.Plan(catalog, folder, "Game", projectName: "../bad")),
              "unknown templates, modules and unsafe solution names are rejected");

        const string title = "Égi \"Utazás\" & {{ModuleReferences}}";
        var plan = ProjectTemplate.Plan(catalog, folder, title, "2D", ["physics2d", "Renderer2D", "Physics2D"]);
        Check(!Directory.Exists(folder) && plan.Modules.Select(m => m.Id).SequenceEqual(["Renderer2D", "Physics2D"]),
              "preview resolves the template and dependencies once without creating the folder");
        Check(!plan.Files.Any(p => p is "template.xml" or "template.png"), "a template's own description stays out of the project");
        plan.Create();
        using var project = ProjectFile.FromText(File.ReadAllText(Path.Combine(folder, ProjectFile.FileName)));
        Check(project.Name == title && project.EnabledPlugins.SequenceEqual(["Renderer2D", "Physics2D"]) && !File.ReadAllText(Path.Combine(folder, "Game/Program.cs")).Contains("{{ModuleReferences}}"),
              "a title is in the project's file alone, as it was given");
        foreach (var (kind, starter, chosen) in ((string, string, string[])[])[("2D game", "2d", []), ("small 2D game", "2d-basic", []), ("empty game with 2D physics", "empty", ["Physics2D"])])
        {
            var flat = ProjectTemplate.Plan(catalog, folder + " units " + starter, "Flat", starter, chosen);
            flat.Create();
            Check(File.ReadAllText(Path.Combine(flat.Folder, ProjectFile.FileName)).Contains("\"units_per_metre\": 100"), $"a new {kind} says how many of its units are a metre");
        }
        var tool = ProjectTemplate.Plan(catalog, folder + " tool", "Tasks", "app");
        tool.Create();
        Check(!File.ReadAllText(Path.Combine(tool.Folder, ProjectFile.FileName)).Contains("physics_2d"), "and one without it says nothing of it");
        using (var tasks = ProjectFile.FromText(File.ReadAllText(Path.Combine(tool.Folder, ProjectFile.FileName))))
            Check(tasks.Settings<DisplaySettings>() is { Width: 780, Height: 580, MinWidth: 520, MinHeight: 400 } && !tool.Files.Any(p => p.Contains("template")),
                  "a template says how large its project's window is, in the project's file");
        var refs = System.Xml.Linq.XDocument.Load(Path.Combine(folder, "Plugins/Plugins.csproj")).Descendants("PackageReference");
        Check(refs.Select(r => (string?)r.Attribute("Include")).SequenceEqual([.. plan.Modules.Select(m => m.Package).Prepend("Fluxion.Core")]),
              "each enabled plugin has its own build reference");
        Check(plan.Files.Contains("Assets/Balloon.png") && plan.Files.Where(p => p.EndsWith(".png")).All(p =>
              AssetId.TryParse(File.ReadAllText(Path.Combine(folder, p + ".uid")), out _)), "2D images have asset IDs");
        var projects = System.Xml.Linq.XDocument.Load(plan.Solution).Descendants("Project")
            .Select(p => Path.GetFullPath((string)p.Attribute("Path")!, folder)).ToArray();
        Check(projects.All(File.Exists) && projects.Distinct(StringComparer.OrdinalIgnoreCase).Count() == projects.Length
              && projects.Any(p => Path.GetFileName(p) == "Fluxion.Ecs.Generators.csproj")
              && projects.Any(p => Path.GetFileName(p) == "Fluxion.Renderer2D.csproj")
              && !projects.Any(p => Path.GetFileName(p) == "Fluxion.Renderer3D.csproj"),
              "Visual Studio can load the selected modules and their transitive references exactly once");
        foreach (var id in (string[])["2d-basic", "3d-basic"])
        {
            var basic = ProjectTemplate.Plan(catalog, folder + id, "White", id);
            Check(basic.Modules.Count == 1 && basic.Modules[0].Id == catalog.Starter(id).Requires.Single()
                  && basic.Files.Where(p => p.StartsWith("Assets/")).All(p => p.EndsWith(".mat3d") || p.EndsWith(".mat3d.uid")), $"{id} runs with just its renderer, its scene and the materials in it");
        }
        var mill = ProjectTemplate.Plan(catalog, folder + " 3D", "Windmill", "3d", ["Navigation"]);
        Check(mill.Modules.Select(m => m.Id).SequenceEqual(["Renderer3D", "Physics3D", "Navigation"])
              && !mill.Files.Any(p => p.EndsWith(".png")), "3D starter includes navigation dependencies and no 2D assets");
        Directory.CreateDirectory(mill.Folder);
        var kept = Path.Combine(mill.Folder, "keep.txt");
        File.WriteAllText(kept, "untouched");
        Check(Throws<IOException>(mill.Create) && File.ReadAllText(kept) == "untouched" && !File.Exists(mill.Solution),
              "creation rechecks the destination after preview");

        var empty = NewFolder("write-failure");
        var broken = new ProjectPlan(empty, "Game", catalog.Starters[0], [], new()
        {
            ["Game/A.cs"] = output => output.WriteByte(1),
            ["Game/B.cs"] = _ => throw new IOException("test write failure"),
        });
        Check(Throws<IOException>(broken.Create) && !Directory.EnumerateFileSystemEntries(empty).Any(),
              "failed writes remove partial files and preserve a pre-existing empty folder");
    }

    /// <summary>The engine's folder, above this source file, wherever the test was built to.</summary>
    private static string EngineFolder([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        var folder = Path.GetDirectoryName(here)!;
        while (!File.Exists(Path.Combine(folder, "Fluxion.props"))) folder = Path.GetDirectoryName(folder)!;
        return folder;
    }

    /// <summary>On its first frame, saves an entity as a scene and loads it back, and reads the loading report, as a
    /// script of another language does: through the scripting API's calls.</summary>
    internal sealed class SceneAsking : GameState
    {
        public SceneAsker Asker { get; } = new();

        protected override void OnActivated() => World.AddSystem(Asker);
    }

    internal sealed unsafe class SceneAsker : GameSystem
    {
        public bool Rooted, TextRead;
        public LoadingReport Report;
        private bool _asked;

        protected override void Update()
        {
            if (_asked) return;
            _asked = true;
            var core = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Core");
            ApiFunction Function(string name) => core.Functions.Single(function => function.Name == name);
            var saved = World.Spawn();
            var path = "user://asked.json"u8;
            fixed (byte* bytes = path)
            {
                var text = new ApiText(bytes, (nuint)path.Length);
                ulong branch = saved.Id.Value, parent = 0, root = 0;
                void** saving = stackalloc void*[] { &text, &branch };
                Function("GameState.SaveScene").Invoke(new ApiArgs(saving), new ApiResult(null));
                void** loading = stackalloc void*[] { &text, &parent };
                Function("GameState.LoadSceneRoot").Invoke(new ApiArgs(loading), new ApiResult(&root));
                Rooted = root != 0 && root != branch && World.EntityOf(new EntityId(root)).IsAlive && World.Roots.Count == 2;
                ulong words = 0;
                void** naming = stackalloc void*[] { &text };
                Function("Texts.Load").Invoke(new ApiArgs(naming), new ApiResult(&words));
                ResourceState state = default;
                ApiText read = default;
                void** held = stackalloc void*[] { &words };
                Function("Texts.State").Invoke(new ApiArgs(held), new ApiResult(&state));
                Function("Texts.Read").Invoke(new ApiArgs(held), new ApiResult(&read));
                TextRead = words != 0 && state == ResourceState.Ready && read.ToString().TrimStart().StartsWith('{')
                           && core.Functions.Single(function => function.Name == "Texts.Read").Parameters[0].Type == ApiTypeNames.Handle;
                Function("Texts.Release").Invoke(new ApiArgs(held), new ApiResult(null));
            }
            LoadingReport report;
            Function("ResourceManager.Loading").Invoke(new ApiArgs(null), new ApiResult(&report));
            Report = report;
        }
    }

    private sealed class FrameCounting(Action frame) : GameState
    {
        protected override void OnActivated() => LoadScene(Application.MainScene!);
        protected override void BeforeWorldUpdate() => frame();
    }
}
