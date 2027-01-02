// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Fluxion.Play;
using Fluxion.Core.Project;
using Fluxion.PluginPackages;
using Fluxion.Plugins.Scripting;

// Run the actual CLI outside the engine and the games, like a build agent would. FLUXION_TEST_STARTERS names the starters
// made and run, apart by commas; all of them where it is not set.
const int ProcessorsPerGame = 3, CommandsAtOnce = 4;
var catalog = new ProjectCatalog(ProjectCatalog.FindEngine());
var work = Directory.CreateTempSubdirectory("Fluxion CLI ");
var buildHelpers = work.Name;
var checks = 0;
var watch = Stopwatch.StartNew();
try
{
    (int Expected, string[] Command)[] wrong =
    [
        (2, ["new", "--unknown"]), (2, ["run", "--unknown"]), (2, ["describe", "--unknown"]), (2, ["describe", "--out"]),
        (2, ["describe", "--out", "a.json", "--out", "b.json"]), (1, ["describe", "missing"]), (1, ["run", "missing"]), (2, ["new", "Test", "--engine"]),
        (1, ["new", "Test", "--modules", "missing-module"]),
        (2, ["ide", "--unknown"]), (2, ["ide", "a", "b"]), (1, ["ide", "missing"]),
        (2, ["use"]), (2, ["use", "source"]), (2, ["use", "packages", "1.0.0", "a", "b"]), (1, ["use", "source", "missing"]), (1, ["use", "packages", "missing"]),
        (2, ["scene"]), (2, ["scene", "list"]), (2, ["scene", "set", "a.json", "Lamp", "name"]), (1, ["scene", "list", "missing.json"]),
    ];
    var few = new ParallelOptions { MaxDegreeOfParallelism = CommandsAtOnce };
    Parallel.ForEach(wrong, few, each => Invoke(each.Expected, each.Command));
    Parallel.ForEach(["new", "run", "describe", "scene", "ide", "use", "plugin", "upgrade"], few, command => Check(Invoke(0, command, "--help").Contains("fluxion " + command), command + " help"));
    Check(!work.EnumerateFileSystemInfos().Any(), "invalid commands wrote files");

    var list = Invoke(0, "new", "--list", "--engine", catalog.EngineFolder);
    Check(catalog.Modules.All(m => list.Contains(m.Id)), "missing modules in --list");
    using var engineCode = JsonDocument.Parse(Invoke(0, "describe"));
    Check(engineCode.RootElement.GetProperty("api").GetProperty("functions").GetArrayLength() > 0, "empty engine API");

    EditScene();
    EditInsideInstances();
    GivesAPlugin();

    var starters = catalog.Starters.ToArray();
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_STARTERS") is { Length: > 0 } named)
        starters = [.. named.Split(',').Select(catalog.Starter)];
    // A game with the modules of them all, built as "new" says to: the engine's projects are then built, and the games run
    // side by side only read them.
    var everything = Path.Combine(work.FullName, "everything");
    string[] modules = [.. starters.SelectMany(starter => starter.Requires).Distinct()];
    Invoke(0, ["new", "Everything", everything, .. modules.Length > 0 ? (string[])["--modules", string.Join(',', modules)] : []]);
    // As an IDE builds it that was started by itself: nothing says where the engine and its libraries are but the files.
    File.WriteAllText(Path.Combine(everything, "Game", "EverydayNames.cs"), """
        namespace Everything;

        /// <summary>Names that a script uses without saying where they are from.</summary>
        public sealed class EverydayNames : Script
        {
            public Color Tint = Color.White;
            public Vector3 Way = Vector3.UnitY;
            public Timer? Wait;

            protected override void OnUpdate(float delta) => Entity.Get<Transform3D>().Value.RotateY(delta);
        }
        """);
    IsToldNothing(() => Dotnet(0, "build", Path.Combine(everything, "Everything.slnx"), "-v", "q"));
    Said("the engine built for them");
    await JoinsTheEditor(everything);
    GivesAnOlderProjectWhatItLacks(everything);
    Said("a game started from an IDE joined the editor");
    ChangesItsEngine(everything);
    Said("a project given another engine");
    IsUpgraded(everything);
    Said("a project of an older engine upgraded and taken back");
    Parallel.ForEach(starters, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(Environment.ProcessorCount / ProcessorsPerGame, 1) }, starter =>
    {
        var folder = Path.Combine(work.FullName, starter.Id);
        string[] create = ["new", "Égi út", folder, "--template", starter.Id, "--namespace", "ExampleGame"];
        var preview = Invoke(0, [.. create, "--dry-run"]);
        Check(list.Contains(starter.Id) && preview.Contains("ExampleGame.slnx") && !Directory.Exists(folder), "preview");
        Invoke(0, create);
        Invoke(1, create);
        var stats = Path.Combine(work.FullName, starter.Id + ".json");
        var said = Invoke(0, "run", folder, "--", "--headless", "--frames", "3", "--user", Path.Combine(work.FullName, "User " + starter.Id),
            "--console", "off", "--stats", stats);
        Check(!said.Contains("error", StringComparison.OrdinalIgnoreCase) && !said.Contains("warning", StringComparison.OrdinalIgnoreCase), starter.Id + " plays without a fault: " + said);
        using var report = JsonDocument.Parse(File.ReadAllText(stats));
        Check(report.RootElement.GetProperty("frames").GetInt32() == 3, "game arguments");
        var described = Path.Combine(work.FullName, "output " + starter.Id, "code.json");
        Check(Invoke(0, "describe", folder, "--out", described).Length == 0, "unexpected stdout for --out");
        var code = CodeDescription.Read(described);
        Check(code.Problems.Count == 0 && code.Parts.Where(part => part.Fault is null).SelectMany(part => part.Fields).All(field => field.Default is not null), "each part of " + starter.Id + " is described with its defaults");
        Check(code.Api.Contains("\"functions\""), "its scripting API");
        var scenes = Path.GetDirectoryName(Path.Combine(folder, ProjectTemplate.MainScenePath))!;
        var faults = Directory.Exists(scenes) ? SceneAndCode.Faults(scenes, Path.Combine(folder, "Game"), code, Path.Combine(folder, "Plugins")) : [];
        Check(faults.Count == 0, $"the scenes of {starter.Id} fit its code: {string.Join("; ", faults)}");
        if (Directory.Exists(Path.Combine(folder, "Tests"))) Dotnet(0, "run", "--project", Path.Combine(folder, "Tests"));
        Said(starter.Id + " made, built, run and described");
    });
    Console.WriteLine($"Fluxion CLI: {checks} checks passed");
}
finally
{
    Dotnet(0, "build-server", "shutdown", "--msbuild");
    work.Delete(recursive: true);
}

// A plugin is begun in one project, made one file, and put into another without its example, from which it goes again.
void GivesAPlugin()
{
    string Project(string title)
    {
        var folder = work.CreateSubdirectory(title).FullName;
        File.WriteAllText(Path.Combine(folder, ProjectFile.FileName), "{}");
        return folder;
    }
    var (from, to) = (Project("Ahonnan jön"), Project("Éjjel, nappal"));
    Invoke(0, "plugin", "new", "Talk", "--project", from, "--option", "game");
    Invoke(1, "plugin", "new", "Talk", "--project", from, "--option", "game");
    Check(Invoke(0, "plugin", "list", from).Contains("made here"), "a plugin that was begun is listed");
    var about = Path.Combine(from, "Plugins", "Talk", PackageDescription.FileName);
    File.WriteAllText(about, File.ReadAllText(about).Replace("\"author\": \"\"", "\"author\": \"Somebody\""));
    var made = Invoke(0, "plugin", "pack", Path.Combine(from, "Plugins", "Talk"), "--to", work.FullName, "--code", "source", "--nuget").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    Check(made is [var package, var forNuGet] && File.Exists(package) && File.Exists(forNuGet) && forNuGet.EndsWith(".nupkg", StringComparison.Ordinal), "it is packed twice: " + string.Join(", ", made));
    Check(Invoke(0, "plugin", "look-into", made[0], "--project", to).Contains("Example/Turning.json  new"), "what is in it is listed");
    Invoke(0, "plugin", "add", made[0], "--project", to, "--without", "Example");
    var plugin = Path.Combine(to, "Plugins", "Talk");
    Check(Directory.Exists(Path.Combine(plugin, PluginParts.Engine)) && !Directory.Exists(Path.Combine(plugin, PluginParts.Example)), "it is installed without what was left out");
    Check(File.ReadAllText(Path.Combine(to, ProjectFile.FileName)).Contains("\"Talk\""), "and switched on");
    Invoke(1, "plugin", "add", ProjectFile.FileName, "--project", to);
    var id = Invoke(0, "plugin", "list", to).Split(' ')[0];
    Invoke(0, "plugin", "remove", id, "--project", to);
    Check(!Directory.Exists(plugin) && !File.ReadAllText(Path.Combine(to, ProjectFile.FileName)).Contains("Talk"), "and gone again");

    Invoke(0, "plugin", "new", "Tool", "--project", to, "--option", "editor");
    var said = Dotnet(1, "build", Path.Combine(to, "Plugins", "Tool", PluginParts.Editor, "Tool.Editor.csproj"), "-v", "q", "-p:FluxionEditor=nowhere/");
    Check(said.Contains("There is no Fluxion editor in nowhere/"), "whoever builds one for the editor by hand is told what is missing: " + said);
    Said("a plugin given from project to project");
}

// One value of a scene in a project is set: one line of the file is another, and the version before is kept.
void EditScene()
{
    const string Lamp = "22222222-2222-4222-8222-222222222222";
    var project = work.CreateSubdirectory("Égi út").FullName;
    File.WriteAllText(Path.Combine(project, ProjectFile.FileName), "{}");
    var scene = Path.Combine(Directory.CreateDirectory(Path.Combine(project, "Levels")).FullName, "room.json");
    var before = $$"""
        {
          "fluxion_scene": 3,
          "entities": [
            { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Room" },
            {
              "uuid": "{{Lamp}}", // over the door
              "parent": "11111111-1111-4111-8111-111111111111",
              "name": "Lamp",
              "SpotLight3D": { "intensity": 500 }
            },
            { "uuid": "33333333-3333-4333-8333-333333333333", "name": "Lamp" }
          ]
        }
        """;
    File.WriteAllText(scene, before);
    Check(Invoke(0, "scene", "list", scene).Contains($"{Lamp}  Room/Lamp  SpotLight3D"), "a scene's entities");
    Invoke(1, "scene", "set", scene, "Lamp", "SpotLight3D/intensity", "900");
    Invoke(1, "scene", "set", scene, "Door", "SpotLight3D/intensity", "900");
    Invoke(1, "scene", "set", scene, Lamp, "name", "not JSON");
    Check(File.ReadAllText(scene) == before && !Directory.Exists(Path.Combine(project, ".fluxion")), "a wrong command changed a scene");
    Invoke(0, "scene", "set", scene, "Room/Lamp", "SpotLight3D/intensity", "900");
    Check(File.ReadAllText(scene) == before.Replace("500", "900"), "one value is set");
    Check(Invoke(0, "scene", "set", scene, Lamp, "SpotLight3D/intensity", "9e2").Contains("already"), "the same value");
    var older = Directory.GetFiles(Path.Combine(project, ".fluxion", "older", "Levels", "room.json")).Single();
    Check(File.ReadAllText(older) == before, "the version before is kept");
    File.WriteAllText(scene, before[..^1]);
    Invoke(1, "scene", "list", scene);
    // In the code page of an old editor, which has a byte for the letter that UTF-8 has not.
    var oldBytes = System.Text.Encoding.Latin1.GetBytes(before.Replace("\"Room\"", "\"Szobá\""));
    File.WriteAllBytes(scene, oldBytes);
    Invoke(1, "scene", "list", scene);
    Invoke(1, "scene", "set", scene, Lamp, "SpotLight3D/intensity", "900");
    Check(File.ReadAllBytes(scene).AsSpan().SequenceEqual(oldBytes), "a scene that is not UTF-8 is left alone");
}

// What an instance holds is changed by a path of names, two instances deep, and put back.
void EditInsideInstances()
{
    const string Room = "aaaaaaaa-0000-4000-8000-000000000001", RoomDesk = "aaaaaaaa-0000-4000-8000-000000000002", Desk = "bbbbbbbb-0000-4000-8000-000000000001";
    const string FirstLamp = "bbbbbbbb-0000-4000-8000-000000000002", SecondLamp = "bbbbbbbb-0000-4000-8000-000000000003";
    var project = Directory.CreateDirectory(Path.Combine(work.FullName, "rooms")).FullName;
    File.WriteAllText(Path.Combine(project, ProjectFile.FileName), "{}");
    string Write(string name, string entities)
    {
        var path = Path.Combine(project, name);
        File.WriteAllText(path, $$"""{ "fluxion_scene": 3, "entities": [ {{entities}} ] }""");
        return path;
    }
    Write("desk.scene", $$"""{ "uuid": "{{Desk}}", "name": "Desk" }, { "uuid": "{{FirstLamp}}", "parent": "{{Desk}}", "name": "Lamp" }, { "uuid": "{{SecondLamp}}", "parent": "{{Desk}}", "name": "Lamp" }""");
    Write("room.scene", $$"""{ "uuid": "{{Room}}", "name": "Room" }, { "uuid": "{{RoomDesk}}", "parent": "{{Room}}", "instance": "res://desk.scene" }""");
    var scene = Write("level.scene", $$"""{ "uuid": "{{Room}}", "name": "Hall", "instance": "res://room.scene" }""");
    var before = File.ReadAllText(scene);
    var wanted = Room;
    foreach (var step in (string[])[RoomDesk, SecondLamp])
    {
        var bytes = new byte[16];
        Fluxion.Id.Uuid.Parse(step).WriteBytes(bytes);
        wanted = Fluxion.Id.Uuid.FromName(Fluxion.Id.Uuid.Parse(wanted), bytes).ToString();
    }
    Invoke(0, "scene", "change", scene, "Hall", "Desk/Lamp#2", "SpotLight3D/intensity", "900");
    var changes = Invoke(0, "scene", "changes", scene);
    Check(changes.Contains(wanted) && changes.Contains("Desk/Lamp#2") && changes.Contains("SpotLight3D"), "a part two instances deep, by its path: " + changes);
    Invoke(1, "scene", "change", scene, "Hall", "Desk/Lamp#3", "SpotLight3D/intensity", "900");
    Invoke(0, "scene", "back", scene, "Hall", "Desk/Lamp#2");
    Check(File.ReadAllText(scene) == before, "and put back the file is as it was: " + File.ReadAllText(scene));
}

// The game as an IDE starts it, by its first launch profile: with an editor, and with none.
async Task JoinsTheEditor(string project)
{
    string[] run = ["run", "--project", Path.Combine(project, "Game"), "--no-build", "--", "--headless", "--user", Path.Combine(work.FullName, "User joined")];
    Check(Dotnet(0, [.. run, "--frames", "3"]).Contains("runs on its own"), "with no editor it plays alone");

    var overlay = work.CreateSubdirectory("unsaved").FullName;
    Directory.CreateDirectory(Path.Combine(overlay, "scenes"));
    File.WriteAllText(Path.Combine(overlay, "scenes", "changed.json"), """{ "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Unsaved", "scripts": [ { "type": "Nothing.OfThisName" } ] } ] }""");
    var came = new TaskCompletionSource<JoinedGame>(TaskCreationOptions.RunContinuationsAsynchronously);
    var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
    using var door = new PlayDoor(project, hello => Task.FromResult<PlayWelcome?>(new PlayWelcome("res://scenes/changed.json", overlay, "1,2")));
    door.Joined += joined =>
    {
        joined.Said += line => lines.Enqueue(line.Text);
        came.TrySetResult(joined);
    };
    var game = Task.Run(() => Dotnet(0, run));
    var played = await await Task.WhenAny(came.Task, game.ContinueWith(ended => came.Task.IsCompleted ? came.Task.Result : throw new Exception("it ended and never came: " + ended.Result))).WaitAsync(TimeSpan.FromMinutes(1));
    var watched = Stopwatch.StartNew();
    while (!lines.Any(line => line.Contains("changed.json")) && watched.Elapsed < TimeSpan.FromSeconds(20)) await Task.Delay(20);
    Check(lines.Any(line => line.Contains("changed.json")), "what is not saved in the editor is played, and its log is heard there: " + string.Join('\n', lines));
    var end = await played.StopAsync().WaitAsync(TimeSpan.FromSeconds(20));
    Check(end is { Outcome: PlayOutcome.Stopped, ExitCode: 0 } && (await game).Contains("connected to the editor"), "and it stops when the editor asks: " + end);
}

// A copy of a project as an older engine made it.
void GivesAnOlderProjectWhatItLacks(string project)
{
    var solution = Path.Combine(project, "Everything.Source.slnx");
    var made = File.ReadAllText(solution);
    var line = made.Split('\n').Single(each => each.Contains("Fluxion.PlayJoin.csproj")) + "\n";
    File.WriteAllText(solution, made.Replace(line, ""));
    Directory.Delete(Path.Combine(project, ".vscode"), recursive: true);
    var game = Path.Combine(project, "Game", "Game.csproj");
    File.WriteAllText(game, File.ReadAllText(game).Replace(";$(FluxionProjectRoot)**/*.fxgraph", ""));
    Check(Invoke(0, "ide", project) is var done && done.Contains("Everything.Source.slnx") && done.Contains("*.fxgraph"), "what was done is said: " + done);
    Check(File.ReadAllText(game).Contains("Include=\"$(FluxionProjectRoot)**/*.fxgraph\""), "its graphs have names in code from now on");
    Check(File.ReadAllText(solution) == made, "its solution lists all of the engine again");
    Check(Invoke(0, "ide", project).Contains("Nothing was missing") && File.Exists(Path.Combine(project, ".vscode", "launch.json")), "and nothing the second time");
}

// From the engine's source to an installed engine and back: for everybody the project says only the engine's number.
void ChangesItsEngine(string project)
{
    const string Number = "9.0.0";
    string[] ofSource = [Path.Combine(project, "Fluxion.local.props"), Path.Combine(project, "Everything.Source.slnx")];
    string Props() => File.ReadAllText(Path.Combine(project, "Directory.Build.props"));
    var (props, before) = (Props(), ofSource.Select(File.ReadAllText).ToArray());
    Check(Invoke(1, "use", "packages", project) is var _ && ofSource.All(File.Exists), "one that is not installed is not taken");

    // Enough of an engine for a project to name it.
    var engines = work.CreateSubdirectory("Engines").FullName;
    File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(engines, Number)).FullName, "engine.json"), $$"""{ "fluxion_engine": 1, "version": "{{Number}}", "modules": [] }""");
    Environment.SetEnvironmentVariable("FluxionEngines", engines);
    try
    {
        Check(Invoke(0, "use", "packages", Number, project).Contains(Number), "which engine it is now is said");
        Check(Props() == props.Replace(catalog.Version, Number) && !ofSource.Any(File.Exists), "the number is another one, and what was for this computer alone is gone: " + Props());
        Invoke(0, "use", "source", catalog.EngineFolder, project);
        Check(Props() == props && ofSource.Select(File.ReadAllText).SequenceEqual(before), "and back all is as it was");
    }
    finally { Environment.SetEnvironmentVariable("FluxionEngines", null); }
}

// A project that says an older engine's number is listed, changed, built and opened, and then put back.
void IsUpgraded(string project)
{
    const string Older = "0.9.0";
    var numbers = Path.Combine(project, "Directory.Build.props");
    var now = File.ReadAllText(numbers);
    Check(Invoke(2, "upgrade", "--unknown").Length == 0 && Invoke(1, "upgrade", project).Length == 0 && Invoke(1, "upgrade", "back", project).Length == 0, "one of this engine is not upgraded, and nothing is taken back");
    File.WriteAllText(numbers, now.Replace(catalog.Version, Older));
    Check(Invoke(0, "upgrade", "list", project).Contains($"{Older} to {catalog.Version}") && File.ReadAllText(numbers).Contains(Older), "it is listed without being changed");
    var list = JsonDocument.Parse(Invoke(0, "upgrade", "list", project, "--json")).RootElement;
    Check(list.GetProperty("from").GetString() == Older && list.GetProperty("items").GetArrayLength() > 0, "the list for another program: " + list);

    string[] said = [.. Invoke(0, "upgrade", project, "--json").Split('\n', StringSplitOptions.RemoveEmptyEntries)];
    string[] steps = [.. said.Select(static line => JsonDocument.Parse(line).RootElement.GetProperty("step").GetString()!)];
    Check(steps.Contains("copy") && steps.Contains("done") && steps.Contains("build") && steps.Contains("scene") && !steps.Contains("problem"), "each step is told: " + string.Join('\n', said));
    Check(File.ReadAllText(numbers) == now && Directory.GetDirectories(Path.GetDirectoryName(project)!, "* backup *").Length == 1, "it is of this engine, with a copy of it beside it");

    var script = Path.Combine(project, "Game", "Broken.cs");
    File.WriteAllText(script, "class Broken { NoSuchType Field; }");
    Check(Invoke(1, "upgrade", "check", project, "--json").Contains("Game/Broken.cs(1,16)"), "what does not build is told with its place");
    File.Delete(script);
    Invoke(0, "upgrade", "back", project);
    Check(File.ReadAllText(numbers).Contains(Older), "and it is as it was");
    File.WriteAllText(numbers, now);
}

void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
    Interlocked.Increment(ref checks);
}

void Said(string what) => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {what}"));

string Invoke(int expected, params string[] arguments) => Dotnet(expected, [Path.Combine(AppContext.BaseDirectory, "fluxion.dll"), .. arguments]);

// Runs what is started meanwhile without the variables that say where the engine and its libraries are.
static void IsToldNothing(Action act)
{
    var said = ((string[])["FluxionDeps", "FluxionEngine", "FLUXION_ENGINE", "FluxionSource"]).Select(name => (Name: name, Value: Environment.GetEnvironmentVariable(name))).ToArray();
    foreach (var (name, _) in said) Environment.SetEnvironmentVariable(name, null);
    try { act(); }
    finally { foreach (var (name, value) in said) Environment.SetEnvironmentVariable(name, value); }
}

string Dotnet(int expected, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = work.FullName, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
    };
    // A build's helpers are kept for the next one, which then starts in a fraction of the time: but this test's alone,
    // which it stops at its end, and not those of whoever else builds on this computer.
    start.Environment["MSBUILDNODEHANDSHAKESALT"] = buildHelpers;
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(TimeSpan.FromMinutes(5)))
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit();
        throw new TimeoutException(string.Join(" ", arguments));
    }
    Check(process.ExitCode == expected, $"dotnet {string.Join(" ", arguments)} returned {process.ExitCode}, expected {expected}\n{error.Result}\n{output.Result}");
    return output.Result;
}
