// SPDX-License-Identifier: MIT OR Apache-2.0
// What a player waits for: a flat level and a level of models, each opened with nothing kept from an earlier run and then with
// it, at once and in the background, with the longest frame meanwhile; how long a program takes from its start to its first
// frame, with nothing kept and with it; and where the memory is once each level is there.
//   flat | models      the level opened twice, then the memory; shaders are kept from run to run, as this is not about them
//   start              the first start and the later ones, each a process of its own
//   export             the project exported with what was made ahead, and without; then the first start of each copy
//   assets             a project of thousands of files gone through for their ids
// After it, "vulkan" or "d3d11" for another graphics interface than Direct3D 12, "cache FOLDER" for what is kept to be in that folder,
// "background" for the first opening to be in the background too, and "picture" to save what the level looks like.
using System.Diagnostics;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Export;
using Fluxion.Rhi;

var mode = args.Length > 0 ? args[0] : "";
var backend = args.Contains("vulkan") ? Backend.Vulkan : args.Contains("d3d11") ? Backend.D3D11 : Backend.D3D12;
var work = Path.Combine(Path.GetTempPath(), "fluxion-loading-bench");
var project = Said("project") ?? Path.Combine(work, "project");
var kept = Said("cache") ?? Path.Combine(work, "kept");
Directory.CreateDirectory(work);

if (args.Contains("--make-ahead"))
{
    using var game = new GameApplication(GameApplicationOptions.FromArguments(args));
    game.Run();
    return 0;
}

switch (mode)
{
    case "flat" or "models":
        BenchProject.MakeIn(project);
        // So that the disk is as warm for the first as for the second.
        foreach (var file in Directory.GetFiles(project)) File.ReadAllBytes(file);
        var scene = mode == "flat" ? BenchProject.FlatScene : BenchProject.ModelScene;
        if (Directory.Exists(kept))
            foreach (var folder in Directory.GetDirectories(kept).Where(folder => Path.GetFileName(folder) != "ShaderCache")) Directory.Delete(folder, recursive: true);
        if (args.Contains("background")) Open(scene, "nothing kept, in the background", inBackground: true);
        else Open(scene, "nothing kept, at once ", inBackground: false);
        Open(scene, "kept, at once         ", inBackground: false);
        Open(scene, "kept, in the background", inBackground: true, sayMemory: true);
        break;
    case "start":
        BenchProject.MakeIn(project);
        if (Directory.Exists(kept)) Directory.Delete(kept, recursive: true);
        Console.WriteLine($"the first start: {Started(Environment.ProcessPath!, project, ""):F0} ms to the first frame");
        for (var again = 0; again < 3; again++) Console.WriteLine($"another start:   {Started(Environment.ProcessPath!, project, ""):F0} ms");
        break;
    case "started":
        using (var application = Application())
        {
            application.SetState(new Level(args.Contains("models") ? BenchProject.ModelScene : null));
            application.RunFrame();
            Console.WriteLine((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds);
        }
        break;
    case "export":
        BenchProject.MakeIn(project);
        foreach (var withMadeAhead in new[] { false, true })
        {
            var copy = Path.Combine(work, withMadeAhead ? "copy made ahead" : "copy");
            var began = Stopwatch.GetTimestamp();
            // This program is the game's, too: it takes the arguments of one.
            var made = new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = AppContext.BaseDirectory, WithMadeAhead = withMadeAhead, TestFrames = 0 }).Run();
            foreach (var line in made.Faults.Concat(made.NotMadeAhead)) Console.WriteLine(line);
            if (made.Outcome != ExportOutcome.Done) return 1;
            Console.WriteLine($"{Path.GetFileName(copy)}: {Stopwatch.GetElapsedTime(began).TotalSeconds:F1} s, {made.Bytes / 1e6:F1} MB, of it made ahead {made.BytesOf(ExportPartKind.MadeAhead) / 1e6:F1} MB");
            for (var again = 0; again < 2; again++)
            {
                if (again == 0 && Directory.Exists(kept)) Directory.Delete(kept, recursive: true);
                Console.WriteLine($"  {(again == 0 ? "the first start" : "the second     ")}: {Started(made.Program, copy, "models"):F0} ms to the level's first frame");
            }
        }
        break;
    case "assets":
        Assets();
        break;
    default:
        Console.WriteLine("flat | models | start | export | assets, then d3d12 | vulkan | d3d11");
        return 1;
}
return 0;

string? Said(string word) => Array.IndexOf(args, word) is var named and >= 0 && named + 1 < args.Length ? args[named + 1] : null;

GameApplication Application() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, CapturePath = Path.Combine(work, "unused.png"), SoftwareCapture = false,
    Width = 1280, Height = 720, ProjectRoot = project, UserRoot = Path.Combine(work, "user"), CacheRoot = kept, ShowConsole = false,
});

void Open(string scene, string how, bool inBackground, bool sayMemory = false)
{
    using var application = Application();
    // The renderer is there and has drawn, as behind a menu.
    application.SetState(new Level(null));
    application.RunFrame();
    var began = Stopwatch.GetTimestamp();
    var processor = Process.GetCurrentProcess().TotalProcessorTime;
    var level = new Level(scene, inBackground);
    application.SetState(level);
    var longest = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
    do
    {
        var frame = Stopwatch.GetTimestamp();
        application.RunFrame();
        longest = Math.Max(longest, Stopwatch.GetElapsedTime(frame).TotalMilliseconds);
    } while (!level.IsOpen);
    var opened = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
    Console.WriteLine($"{how}: {opened,8:F0} ms, {(Process.GetCurrentProcess().TotalProcessorTime - processor).TotalMilliseconds,8:F0} ms of processor, the longest frame {longest,7:F1} ms");
    if (!sayMemory) return;
    const int Settling = 30;
    for (var frame = 0; frame < Settling; frame++) application.RunFrame();
    foreach (var line in application.MemoryNow().Lines()) Console.WriteLine(line);
    if (args.Contains("picture")) application.Graphics!.SaveCapture(Path.Combine(work, mode + ".png"));
}

double Started(string program, string project, string level)
{
    using var process = Process.Start(new ProcessStartInfo(program, ["started", backend.ToString().ToLowerInvariant(), "cache", kept, "project", project, level]) { RedirectStandardOutput = true })!;
    var lines = process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    process.WaitForExit();
    return double.Parse(lines[^1]);
}

void Assets()
{
    const int Folders = 40, FilesAFolder = 100, Runs = 5;
    var root = Path.Combine(work, "assets");
    if (!Directory.Exists(root))
        for (var folder = 0; folder < Folders; folder++)
        {
            var into = Directory.CreateDirectory(Path.Combine(root, $"folder-{folder}")).FullName;
            for (var file = 0; file < FilesAFolder; file++)
            {
                File.WriteAllText(Path.Combine(into, $"asset-{file}.txt"), "x");
                File.WriteAllText(Path.Combine(into, $"asset-{file}.txt.uid"), $"uid://20000000-0000-4000-8000-{folder * FilesAFolder + file:x12}\n");
            }
        }
    var list = Path.Combine(root, AssetDatabase.ListFile);
    File.Delete(list);
    Find("by their ids, a file each");
    File.WriteAllBytes(list, AssetDatabase.ListOf(root, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))));
    Find("in the list an export has");

    void Find(string how)
    {
        var times = new double[Runs];
        var count = 0;
        for (var run = 0; run < Runs; run++)
        {
            var began = Stopwatch.GetTimestamp();
            count = new AssetDatabase(root).Count;
            times[run] = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        }
        Array.Sort(times);
        Console.WriteLine($"{count} assets found {how}: {times[0]:F1} ms, {times[Runs / 2]:F1} in the middle");
    }
}

/// <summary>A state with one scene in it, or none.</summary>
internal sealed class Level(string? scene, bool inBackground = false) : GameState
{
    private Fluxion.Core.Scenes.SceneLoading? _loading;

    public bool IsOpen => _loading is null or { Finished: true };

    protected override void OnActivated()
    {
        if (scene is null) return;
        if (inBackground) _loading = LoadSceneAsync(scene);
        else LoadScene(scene);
    }
}
