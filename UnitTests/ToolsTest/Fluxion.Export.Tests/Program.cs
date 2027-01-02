// SPDX-License-Identifier: MIT OR Apache-2.0
// A copy of a game for another computer: which files go, what is copied again, what is refused, and what is missing. The
// program is a made-up one, so nothing is built; FLUXION_TEST_EXPORT=1 also makes the smallest starter, publishes it, moves
// the copy and runs it there without the engine, and one with a graph ("graphs" that alone).
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.PortableExecutable;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Export;

const string Hero = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e111", Lost = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e222", Main = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e333",
    Talk = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e444", Sign = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e555";
const string Spare = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e444";

// The exports below start this program as though it were the game.
if (PretendedGame.IsAsked(args)) return PretendedGame.Run(args);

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
    SaysWhatNothingUses(project, program);
    PacksTheCopy(project, program);
    StartsTheCopy(project);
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
    Put(root, "scenes/main.json", $$"""{ "fluxion_scene": 1, "entities": [ { "name": "Hero", "Sprite": { "picture": "{{Hero}}", "sound": "res://Assets/step.wav", "part": "{{Hero}}#mesh/0" } }, { "name": "Sign", "Sprite": { "picture": "{{Sign}}" } } ] }""");
    Put(root, "scenes/main.json.uid", Main + "\n");
    Put(root, "Assets/hero.png", "a picture");
    Put(root, "Assets/hero.png.uid", Hero + "\n");
    Put(root, "Assets/hero.png.import", "{}");
    Put(root, "Assets/notes.md", "read by the game");
    Put(root, "Assets/step.wav", "a sound");
    Put(root, "Assets/hero.psd", "layers");
    Put(root, "Assets/hero.psd.uid", Lost);
    Put(root, "Assets/Drafts/old.png", "");
    // A plugin that was given from another game.
    foreach (var path in (string[])["package.json", "installed.json", "README.md", "LICENSE", "Engine/Talk.cs", "Engine/Talk.dll", "Editor/Talk.Editor.dll", "Editor/words/en.json", "Source/Engine/Talk.cs", "Assets/bubble.png", "Example/talk.png", "Example/sign.png"])
        Put(root, "Plugins/Talk/" + path, "of the plugin");
    // Of its example the game uses the sign alone.
    Put(root, "Plugins/Talk/Example/talk.png.uid", Talk);
    Put(root, "Plugins/Talk/Example/sign.png.uid", Sign);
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
    Put(root, "coreclr.dll", "of .NET");
    Put(root, "System.Runtime.dll", "of .NET too");
    Put(root, "NightFlight.deps.json", """
        { "targets": { ".NETCoreApp,Version=v10.0/win-x64": {
          "NightFlight/1.0.0": { "runtime": { "NightFlight.dll": {} } },
          "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.0": { "runtime": { "System.Runtime.dll": {} }, "native": { "coreclr.dll": {} } } } } }
        """);
}

static ExportResult Export(string project, string program, string copy, CancellationToken stop = default, Action<ExportProgress>? progressed = null)
{
    var export = new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = program, TestFrames = 0 });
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
        "Night Flight.exe", "NightFlight.deps.json", "NightFlight.dll", "NightFlight.runtimeconfig.json", "Plugins/Talk/Assets/bubble.png", "Plugins/Talk/Example/sign.png", "Plugins/Talk/LICENSE", "System.Runtime.dll", "coreclr.dll", "dxil.dll", "fluxion-assets.list",
        "fluxion-export.json", "project.fluxion", "scenes/main.json",
    ];
    var others = files.Where(file => !file.StartsWith("Licences/", StringComparison.Ordinal)).ToArray();
    Check(others.SequenceEqual(wanted), "what a game reads is there and nothing else:\n" + string.Join('\n', others));
    Check(result.Files == files.Length - 1 && result.Copied == result.Files && result.Removed == 0, "it counts what it wrote");
    Check(result.Bytes == files.Where(file => file != "fluxion-export.json").Sum(file => new FileInfo(Path.Combine(copy, file)).Length), "it knows its size");
    Check(result.Parts is [{ Kind: ExportPartKind.Runtime, Files: 2 }, { Kind: ExportPartKind.Program }, { Kind: ExportPartKind.Assets }] && result.Parts.Sum(part => part.Files) == result.Files
          && result.Parts.Sum(part => part.Bytes) == result.Bytes && result.Parts[0].Bytes == "of .NET".Length + "of .NET too".Length, "it knows how much of it is what: " + string.Join(", ", result.Parts));
    Check(result.Licences == files.Count(file => file.StartsWith("Licences/", StringComparison.Ordinal)) - 1, "it counts the licences, the list of them being none");
    Check(result is { TestedFrames: 0, TestPicture: "", TestFaults: [], Zip: "" }, "what was not asked for is not done");
    Check(result.Program == Path.Combine(copy, "Night Flight.exe") && File.ReadAllText(result.Program) == "a program", "the program is called as the game is");
    Check(result is { WithRuntime: false, Runtime: "Microsoft.NETCore.App 10.0.0" }, "it says which .NET it needs");
    Check(result.HasSecrets, "it says that the secret settings are in the copy");
    Check(result is { NotMadeAhead.Count: 1 }, "a program that cannot make anything ahead is told, and the copy is made: " + string.Join(", ", result.NotMadeAhead));
    var (listed, inCopy) = (File.ReadAllText(Path.Combine(copy, AssetDatabase.ListFile)), new AssetDatabase(copy));
    Check(listed.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).SequenceEqual([Hero + " Assets/hero.png", Main + " scenes/main.json", Sign + " Plugins/Talk/Example/sign.png"]) && inCopy.Count == 3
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

void SaysWhatNothingUses(string project, string program)
{
    Put(project, "Assets/spare.png", "nobody's");
    Put(project, "Assets/spare.png.uid", Spare + "\n");
    Put(project, "Assets/Drafts/spare.png.uid", Lost);
    var copy = Path.Combine(folder.FullName, "Spare");
    var result = Export(project, program, copy);
    Check(result.NotUsed is ["Assets/spare.png"] && File.Exists(Path.Combine(copy, "Assets/spare.png")), "a picture that nothing uses is told and goes all the same: " + string.Join(", ", result.NotUsed));
    Put(project, "Game/Door.cs", "var picture = GameAssets.Assets.Spare;");
    Check(Export(project, program, copy).NotUsed is [], "one that the code names is used");
    Put(project, "Game/Door.cs", "");
}

void PacksTheCopy(string project, string program)
{
    var copy = Path.Combine(folder.FullName, "Packed");
    ExportResult Pack() => new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = program, TestFrames = 0, Zip = true }).Run();
    var result = Pack();
    Check(result.Outcome == ExportOutcome.Done && result.Zip == copy + ".zip", "the copy is packed: " + string.Join('\n', result.Faults));
    var unpacked = Path.Combine(folder.FullName, "Unpacked");
    ZipFile.ExtractToDirectory(result.Zip, unpacked);
    Check(FilesIn(unpacked).SequenceEqual(FilesIn(copy).Where(file => file != "fluxion-export.json").Select(file => "Packed/" + file)), "it is one folder with all that the player needs, and not the export's own list");
    File.Delete(Path.Combine(project, "Assets/spare.png"));
    Check(Pack().Outcome == ExportOutcome.Done, "packed again it takes the place of the file before");
    using (var again = ZipFile.OpenRead(result.Zip)) Check(!again.Entries.Any(entry => entry.FullName.EndsWith("spare.png", StringComparison.Ordinal)), "and is as the project is now");
    File.WriteAllText(result.Zip, "letters");
    Check(Pack() is { Outcome: ExportOutcome.Failed, Faults: [var fault] } && fault.Contains("is something else") && File.ReadAllText(result.Zip) == "letters", "another file of that name is left as it was");
}

// The program is this one, which plays a game badly or well as it is told.
void StartsTheCopy(string project)
{
    var copy = Path.Combine(folder.FullName, "Started");
    var told = new List<ExportProgress>();
    ExportResult Start(string game)
    {
        Environment.SetEnvironmentVariable(PretendedGame.Variable, game);
        told.Clear();
        var export = new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = AppContext.BaseDirectory, TestFrames = 7, Zip = true });
        export.Progressed += told.Add;
        return export.Run();
    }

    var well = Start(PretendedGame.Well);
    Check(well is { Outcome: ExportOutcome.Done, TestFaults: [], TestedFrames: 7, NotMadeAhead: [] } && File.ReadAllText(well.TestPicture) == copy, "the copy is started in its own folder and plays: " + string.Join('\n', [.. well.Faults, .. well.TestFaults]));
    Check(told.Select(progress => progress.Step).Distinct().SequenceEqual(Enum.GetValues<ExportStep>().Where(step => step != ExportStep.Publishing)), "every step is told, in order: " + string.Join(", ", told.Select(progress => progress.Step).Distinct()));
    Check(told.Contains(new(ExportStep.MakingAhead, 1, 3, "res://scenes/main.json")), "how far the making ahead is is known");
    File.Delete(well.Zip);
    var faulty = Start(PretendedGame.Faulty);
    Check(faulty is { Outcome: ExportOutcome.Done, TestFaults: ["the door has no key"], TestedFrames: 7, Zip: "" } && !File.Exists(well.Zip), "an error it logs is told once, and what has one is not packed: " + string.Join('\n', faulty.TestFaults));
    var ending = Start(PretendedGame.Ending);
    Check(ending is { Outcome: ExportOutcome.Done, TestFaults: ["no card draws this"], TestedFrames: 0, TestPicture: "" }, "one that ends says why: " + string.Join('\n', ending.TestFaults));
    Environment.SetEnvironmentVariable(PretendedGame.Variable, null);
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
    var going = new GameExport(new ExportOptions { ProjectFolder = game, Folder = copy, BuildArguments = ["-m:2"], Zip = true });
    bool? isAhead = null;
    var building = new List<ExportProgress>();
    going.Progressed += progress =>
    {
        if (progress.About.StartsWith("the game's code is compiled ", StringComparison.Ordinal)) isAhead = progress.About.Contains("compiled ahead with");
        if (progress is { Step: ExportStep.Publishing, Count: > 0 }) building.Add(progress);
    };
    var result = going.Run();
    Check(result.Outcome == ExportOutcome.Done && result.Missing.Count == 0, "the smallest starter is exported: " + string.Join('\n', result.Faults));
    Check(result is { TestedFrames: ExportOptions.UsualTestFrames, TestFaults: [] } && File.Exists(result.TestPicture) && File.Exists(result.Zip), "the copy is started and plays: " + string.Join('\n', result.TestFaults));
    Check(building.Count > 3 && building[^1].Done <= building[^1].Count && building[0].Count > 3, $"how far the build is is known: {string.Join(", ", building)}");
    Check(!result.WithRuntime || result.BytesOf(ExportPartKind.Runtime) > result.BytesOf(ExportPartKind.Program) / 4, $".NET's part of it is known: {string.Join(", ", result.Parts)}");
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
    foreach (var name in (string[])["FluxionDeps", "FluxionEngine", "FLUXION_ENGINE", "FluxionSource"]) start.Environment.Remove(name);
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
