// SPDX-License-Identifier: MIT OR Apache-2.0
// A copy of a game for another computer: which files go, what is copied again, what is refused, and what is missing. The
// program is a made-up one, so nothing is built; FLUXION_TEST_EXPORT=1 also makes the smallest starter, publishes it, moves
// the copy and runs it there without the engine, and one with a graph ("graphs" that alone).
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.PortableExecutable;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Export;

const string Hero = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e111", Lost = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e222", Main = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e333";

var watch = Stopwatch.StartNew();
var checks = 0;
var folder = Directory.CreateTempSubdirectory("Fluxion export Égi út ");
try
{
    var (project, program) = (Path.Combine(folder.FullName, "Game"), Path.Combine(folder.FullName, "program"));
    MakeProject(project);
    MakeProgram(program);
    var copy = Path.Combine(folder.FullName, "Copy, of; it");

    CopiesWhatAGameReads(project, program, copy);
    CopiesOnlyWhatChanged(project, program, copy);
    SaysWhatIsMissing(project, program, copy);
    RefusesOtherFolders(project, program, copy);
    Stops(project, program);
    MakesIcons();
    GraphTests.MakesFilesForPlayers(project, program, copy, Check);
    GraphTests.CompilesGraphs(folder.FullName, Check);
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_EXPORT") is "1") RunsElsewhere();
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_EXPORT") is "1" or "graphs") GraphTests.RunsWithoutTheCompiler(folder.FullName, Check);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Fluxion.Export: {checks} checks passed in {watch.Elapsed.TotalSeconds:0.0} s"));
    return 0;
}
catch (Exception failed)
{
    Console.Error.WriteLine(failed);
    return 1;
}
finally
{
    folder.Delete(recursive: true);
}

void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

static void Put(string root, string path, string text)
{
    var file = Path.Combine(root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, text);
}

// A project with one of everything a copy takes and leaves.
static void MakeProject(string root)
{
    Put(root, "project.fluxion", $$"""{ "fluxion_project": 2, "application": { "name": "Night: Flight", "main_scene": "{{Main}}" }, "export": { "leave_out": ["Assets/Drafts/*", "*.psd"] } }""");
    Put(root, ".fluxion/secrets.json", """{ "scores": { "key": "k" } }""");
    Put(root, ".fluxion/older/main.json", "{}");
    Put(root, ".git/config", "");
    Put(root, ".gitignore", "");
    Put(root, "README.md", "");
    Put(root, "NightFlight.slnx", "");
    Put(root, "Directory.Build.props", "");
    Put(root, "Game/Game.csproj", "");
    Put(root, "Game/icon.ico", "");
    Put(root, "Game/Properties/launchSettings.json", "{}");
    Put(root, ".vscode/launch.json", "{}");
    Put(root, "Game/Door.cs", "");
    Put(root, "Game/Door.cs.uid", Lost);
    Put(root, "Game/obj/made.json", "");
    Put(root, "Game/bin/Release/Game.dll", "");
    Put(root, "scenes/main.json", $$"""{ "fluxion_scene": 1, "entities": [ { "name": "Hero", "Sprite": { "picture": "{{Hero}}", "sound": "res://Assets/step.wav", "part": "{{Hero}}#mesh/0" } } ] }""");
    Put(root, "scenes/main.json.uid", Main + "\n");
    Put(root, "Assets/hero.png", "a picture");
    Put(root, "Assets/hero.png.uid", Hero + "\n");
    Put(root, "Assets/hero.png.import", "{}");
    Put(root, "Assets/notes.md", "read by the game");
    Put(root, "Assets/step.wav", "a sound");
    Put(root, "Assets/hero.psd", "layers");
    Put(root, "Assets/hero.psd.uid", Lost);
    Put(root, "Assets/Drafts/old.png", "");
}

static void MakeProgram(string root)
{
    Put(root, "NightFlight.exe", "a program");
    Put(root, "NightFlight.dll", "code");
    Put(root, "NightFlight.pdb", "symbols");
    Put(root, "Fluxion.Image.dll", "code");
    Put(root, "Fluxion.Image.xml", "documentation");
    Put(root, "dxil.dll", "native");
    Put(root, "NightFlight.runtimeconfig.json", """{ "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "10.0.0" } } }""");
}

static ExportResult Export(string project, string program, string copy, CancellationToken stop = default, Action<ExportProgress>? progressed = null)
{
    var export = new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = program });
    export.Progressed += progressed;
    return export.Run(stop);
}

static string[] FilesIn(string root) => [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];

void CopiesWhatAGameReads(string project, string program, string copy)
{
    var steps = new List<ExportStep>();
    var result = Export(project, program, copy, progressed: progress => steps.Add(progress.Step));
    Check(result.Outcome == ExportOutcome.Done, "it is made: " + string.Join('\n', result.Faults));
    var files = FilesIn(copy);
    string[] wanted =
    [
        ".fluxion/secrets.json", "Assets/hero.png", "Assets/hero.png.import", "Assets/notes.md", "Assets/step.wav", "Fluxion.Image.dll",
        "Night Flight.exe", "NightFlight.dll", "NightFlight.runtimeconfig.json", "dxil.dll", "fluxion-assets.list", "fluxion-export.json", "project.fluxion", "scenes/main.json",
    ];
    var others = files.Where(file => !file.StartsWith("Licences/", StringComparison.Ordinal)).ToArray();
    Check(others.SequenceEqual(wanted), "what a game reads is there and nothing else:\n" + string.Join('\n', others));
    Check(result.Files == files.Length - 1 && result.Copied == result.Files && result.Removed == 0, "it counts what it wrote");
    Check(result.Bytes == files.Where(file => file != "fluxion-export.json").Sum(file => new FileInfo(Path.Combine(copy, file)).Length), "it knows its size");
    Check(result.Program == Path.Combine(copy, "Night Flight.exe") && File.ReadAllText(result.Program) == "a program", "the program is called as the game is");
    Check(result is { WithRuntime: false, Runtime: "Microsoft.NETCore.App 10.0.0" }, "it says which .NET it needs");
    Check(result.HasSecrets, "it says that the secret settings are in the copy");
    Check(result is { MadeAheadBytes: 0, NotMadeAhead.Count: 1 }, "a program that cannot make anything ahead is told, and the copy is made: " + string.Join(", ", result.NotMadeAhead));
    var (listed, inCopy) = (File.ReadAllText(Path.Combine(copy, AssetDatabase.ListFile)), new AssetDatabase(copy));
    Check(listed.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).SequenceEqual([Hero + " Assets/hero.png", Main + " scenes/main.json"]) && inCopy.Count == 2
          && inCopy.PathOf(Hero) == "res://Assets/hero.png" && inCopy.TryFindId("res://scenes/main.json", out var main) && main.ToString() == Main, "the ids are in one list, without those of files that are not there: " + listed);
    Check(result is { Missing: [], OnlyHere: [] }, "nothing is missing: " + string.Join(", ", result.Missing));
    Check(steps.Distinct().SequenceEqual([ExportStep.Reading, ExportStep.MakingAhead, ExportStep.Copying, ExportStep.Checking]), "it tells its steps in order");

    Check(files.Contains("Licences/Fluxion.txt") && files.Contains("Licences/.NET.txt") == false && files.Contains("Licences/NET.txt"), "the licences are there");
    Check(files.Contains("Licences/DirectX Shader Compiler.txt") && !files.Contains("Licences/AMD FidelityFX SDK.txt"), "a library's licence goes with the library");
    var credits = File.ReadAllText(Path.Combine(copy, "Licences/Credits.txt"));
    Check(credits.Contains("DirectX Shader Compiler") && !credits.Contains("The project creator's font"), "the credits are of what is in the copy");
}

void CopiesOnlyWhatChanged(string project, string program, string copy)
{
    Check(Export(project, program, copy) is { Copied: 0, Removed: 0 }, "the same again copies nothing");
    Put(copy, "saves/slot.json", "the player's");
    Put(project, "Assets/step.wav", "a SOUND");
    File.SetLastWriteTimeUtc(Path.Combine(project, "Assets/hero.png"), DateTime.UtcNow);
    File.Move(Path.Combine(project, "Assets/notes.md"), Path.Combine(project, "scenes/notes.md"));
    var again = Export(project, program, copy);
    Check(again is { Copied: 2, Removed: 1 }, $"a changed and a moved file are copied, one only touched is not: {again.Copied}, {again.Removed}");
    Check(File.ReadAllText(Path.Combine(copy, "Assets/step.wav")) == "a SOUND" && !File.Exists(Path.Combine(copy, "Assets/notes.md")), "the copy is as the project is");
    Check(File.Exists(Path.Combine(copy, "saves/slot.json")), "what is not the export's stays");
}

void SaysWhatIsMissing(string project, string program, string copy)
{
    File.Delete(Path.Combine(project, "Assets/step.wav"));
    Put(project, "Assets/wall.mat3d", $$"""{ "picture": "{{Lost}}", "source": {{System.Text.Json.JsonSerializer.Serialize(Path.Combine(project, "Art", "wall.png"))}} }""");
    var result = Export(project, program, copy);
    Check(result.Outcome == ExportOutcome.Done && result.Missing.Order(Comparer<NamedPlace>.Create((a, b) => string.CompareOrdinal(a.Named, b.Named)))
        .SequenceEqual([new("scenes/main.json", "res://Assets/step.wav"), new("Assets/wall.mat3d", Lost)]), "what is named and not there is told: " + string.Join(", ", result.Missing));
    Check(result.OnlyHere is [{ File: "Assets/wall.mat3d" }], "a path of this computer is told");
}

void RefusesOtherFolders(string project, string program, string copy)
{
    void Refused(string into, string what, string because)
    {
        var before = Directory.Exists(into) ? FilesIn(into) : [];
        var result = Export(project, program, into);
        Check(result.Outcome == ExportOutcome.Failed && result.Faults is [var fault] && fault.Contains(because), $"{what} is refused: {string.Join('\n', result.Faults)}");
        Check((Directory.Exists(into) ? FilesIn(into) : []).SequenceEqual(before), $"{what} is left as it was");
    }

    var other = Path.Combine(folder.FullName, "Other");
    Put(other, "letters/one.txt", "dear");
    Refused(other, "a folder that holds something else", "holds something else");
    Refused(Path.Combine(other, "letters/one.txt"), "a file", "is a file");
    Refused(project, "the project's folder", "the project itself");
    Refused(folder.FullName, "a folder above the project", "the project itself");
    Refused(Path.Combine(project, "Out"), "a folder in the project", "in the project's own folder");
    Put(other + " game", "fluxion-export.json", """{ "game": "Another", "files": ["a.txt"] }""");
    Refused(other + " game", "another game's copy", "a copy of Another");
    Put(other + " list", "fluxion-export.json", """{ "game": "Night: Flight", "files": ["../Other/letters/one.txt"] }""");
    Refused(other + " list", "a list that names files outside", "cannot be read");
    Check(File.Exists(Path.Combine(other, "letters/one.txt")), "nothing outside the copy is taken away");
    var wrong = Path.Combine(folder.FullName, "Wrong");
    Put(wrong, "project.fluxion", """{ "fluxion_project": 2, "export": { "leave_out": ["*.psd", 5], "graphics": ["crayons"] } }""");
    var refused = Export(wrong, program, Path.Combine(folder.FullName, "Wrong copy"));
    Check(refused.Outcome == ExportOutcome.Failed && refused.Faults is [var list, var graphics] && list.Contains("export.leave_out") && graphics.Contains("export.graphics"),
          "settings an export cannot have end it: " + string.Join('\n', refused.Faults));
    Check(Export(other, program, copy).Faults is [var no] && no.Contains("not a game's folder"), "a folder without a project is no game");
    Check(Export(project, program, Path.Combine(project, "bin/copy")).Outcome == ExportOutcome.Done, "a folder of the project where no asset is looked for will do");
}

void Stops(string project, string program)
{
    var copy = Path.Combine(folder.FullName, "Stopped");
    using var stop = new CancellationTokenSource();
    var result = Export(project, program, copy, stop.Token, progress =>
    {
        if (progress is { Step: ExportStep.Copying, Done: 3 }) stop.Cancel();
    });
    Check(result.Outcome == ExportOutcome.Stopped && FilesIn(copy).Length < 8, "it stops where it is");
    Check(Export(project, program, copy) is { Outcome: ExportOutcome.Done, Copied: > 0 } rest && rest.Copied < rest.Files, "the next one goes on from there");
}

void MakesIcons()
{
    var pixels = Enumerable.Repeat((byte)200, 40 * 20 * 4).ToArray();
    var icon = IconFile.Of(Fluxion.Image.Image.Decode(Fluxion.Image.Image.EncodePng(pixels, 40, 20)));
    Check(icon is [0, 0, 1, 0, 4, 0, 16, 16, ..], "an icon file has the sizes of a window's icon");
    var (length, place) = (BitConverter.ToInt32(icon, 6 + 8), BitConverter.ToInt32(icon, 6 + 12));
    var smallest = Fluxion.Image.Image.Decode(icon.AsSpan(place, length).ToArray());
    Check(smallest is { Width: 16, Height: 16 }, "each is a picture of its size");
}

// The real thing: the starter that needs no plugin, built, moved, and run where neither the project nor the engine is told.
void RunsElsewhere()
{
    var engine = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(data => data.Key == "EngineRoot").Value!;
    var game = Path.Combine(folder.FullName, "Smallest");
    ProjectTemplate.Plan(new ProjectCatalog(engine), game, "Smallest", "empty").Create();
    var copy = Path.Combine(folder.FullName, "Published");
    // Stopped as the first project is built, it ends the build, and the next export goes on from there.
    using var stop = new CancellationTokenSource();
    var stopped = new GameExport(new ExportOptions { ProjectFolder = game, Folder = copy, BuildArguments = ["-m:2"] });
    stopped.Progressed += progress =>
    {
        if (progress.About.StartsWith("Fluxion.", StringComparison.Ordinal)) stop.Cancel();
    };
    Check(stopped.Run(stop.Token).Outcome == ExportOutcome.Stopped && !Directory.Exists(copy), "a build under way is stopped");
    var going = new GameExport(new ExportOptions { ProjectFolder = game, Folder = copy, BuildArguments = ["-m:2"] });
    bool? isAhead = null;
    going.Progressed += progress =>
    {
        if (progress.About.StartsWith("the game's code is compiled ", StringComparison.Ordinal)) isAhead = progress.About.Contains("compiled ahead with");
    };
    var result = going.Run();
    Check(result.Outcome == ExportOutcome.Done && result.Missing.Count == 0, "the smallest starter is exported: " + string.Join('\n', result.Faults));
    using (var library = new PEReader(File.OpenRead(Path.Combine(copy, "Fluxion.Core.dll"))))
        Check(isAhead == library.PEHeaders.CorHeader!.ManagedNativeHeaderDirectory.Size > 0, $"it says whether its code is compiled ahead: {isAhead}");
    var again = new GameExport(new ExportOptions { ProjectFolder = game, Folder = copy, BuildArguments = ["-m:2"] }).Run();
    Check(again is { Outcome: ExportOutcome.Done, Copied: 0, Removed: 0 }, $"published again, nothing is copied: {again.Copied} {string.Join('\n', again.Faults)}");
    // What joins a game to an editor is for those who make it. Its launch profiles were beside it, as every starter has them.
    Check(File.Exists(Path.Combine(game, "Game/Properties/launchSettings.json")) && !FilesIn(copy).Any(file => file.Contains("PlayJoin") || file.Contains("launch")), "an exported game has nothing of the editor's");
    Check(Directory.GetFiles(copy, "*.json").Concat(Directory.GetFiles(copy, "*.exe")).All(file => File.ReadAllBytes(file).AsSpan().IndexOf("Fluxion.PlayJoin"u8) < 0), "nor names it");

    Check(BuiltWith().Contains("PlayJoin") && !BuiltWith("-p:_IsPublishing=true").Contains("PlayJoin"), "nor does one that .NET's own command publishes have what joins it to an editor");

    var moved = Path.Combine(folder.FullName, "Moved");
    Directory.Move(copy, moved);
    Directory.Delete(game, recursive: true);
    var start = new ProcessStartInfo(Path.Combine(moved, "Smallest.exe"), ["--headless", "--frames", "3", "--user", Path.Combine(folder.FullName, "user")])
        { UseShellExecute = false, WorkingDirectory = folder.FullName, RedirectStandardError = true, RedirectStandardOutput = true };
    foreach (var name in (string[])["FluxionDeps", "FluxionEngine", "FLUXION_ENGINE"]) start.Environment.Remove(name);
    using var run = Process.Start(start)!;
    var errors = run.StandardError.ReadToEndAsync();
    var output = run.StandardOutput.ReadToEnd();
    run.WaitForExit();
    Check(run.ExitCode == 0, $"the moved copy runs: {output}\n{errors.Result}");

    // The projects its game is built of, without building it. `dotnet publish` tells every project so that it is publishing.
    string BuiltWith(params string[] more)
    {
        var ask = new ProcessStartInfo("dotnet", ["msbuild", Path.Combine(game, "Game/Game.csproj"), "-getItem:ProjectReference", .. more]) { RedirectStandardOutput = true, UseShellExecute = false };
        using var asked = Process.Start(ask)!;
        var told = asked.StandardOutput.ReadToEnd();
        asked.WaitForExit();
        return told;
    }
}
