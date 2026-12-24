// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;

// A game's code followed as an editor follows it, in a folder with spaces and accents: constructors that never come
// back, errors, mended code, sources that move, and another build at the same time.
const string GuardCode = """
    namespace Meadow;

    /// <summary>Walks to and fro.</summary>
    public sealed class Guard : Script
    {
        [Unit("m/s")] public float Speed = 3;
        public Mood Mood = Mood.Alert;
        public event Action? Noticed;
        public void Notice() => Noticed?.Invoke();
    }

    public enum Mood { Calm, Alert }

    [Component] public struct Post { public int Number; }
    """;
const string BadCode = """
    namespace Meadow;
    public sealed class Endless : Script { public int Kept = 1; public Endless() { while (true) Thread.Sleep(1); } }
    public sealed class Deep : Script { public Deep() => Down(1); static int Down(int depth) => Down(depth + 1) + depth; }
    public sealed class Leaves : Script { public Leaves() => Environment.Exit(0); }
    public sealed class Refuses : Script { public Refuses() => throw new InvalidOperationException("no luck"); }
    """;
const int Saves = 5;
var checks = 0;
var watch = Stopwatch.StartNew();
var waitAtMost = TimeSpan.FromMinutes(2);
var work = Directory.CreateTempSubdirectory("Égi út ");
try
{
    var root = NewGame("Őszi rét, 2");
    Check(File.ReadAllLines(Path.Combine(root, ".gitignore")).Contains(".fluxion/"), "a new game's repository leaves the folder out");
    string guard = Path.Combine(root, "Game", "Guard.cs"), bad = Path.Combine(root, "Game", "Bad.cs");
    File.WriteAllText(guard, GuardCode);
    File.WriteAllText(bad, BadCode);
    var alone = Task.Run(EndsWithItsStarter);
    using (var worker = CodeWorker.Start(root, new CodeWorkerOptions()))
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_SHOW") is not null) worker.Changed += () => Said($"{worker.State} {string.Join(", ", worker.Problems)}");
        Constructors(worker);
        Check(!Directory.Exists(Path.Combine(root, "Game", "obj")) && !Directory.Exists(Path.Combine(root, "Plugins", "bin")), "nothing is written but in its own folder");
        Mended(worker);
        using var build = AnotherBuild();
        Errors(worker);
        Sources(worker);
        ProjectFile(worker);
        Initializers(worker);
        build.WaitForExit();
        Check(build.ExitCode == 0, "another build at the same time is well too");
        Said("another build ended");
    }
    using (var worker = CodeWorker.Start(root, new CodeWorkerOptions()))
        Check(Part(worker, "Meadow.Guard").Fields.Count == 2, "another worker knows at once what the last one knew");
    alone.Wait();
    Console.WriteLine($"Fluxion code worker: {checks} checks passed");

    void Constructors(CodeWorker worker)
    {
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && worker.Problems.Count == 0, "scripts that cannot be made are no errors of the code: " + string.Join("\n", worker.Problems));
        Check(Part(worker, "Meadow.Guard") is { IsScript: true, OfTheGame: true, Doc: "Walks to and fro.", Fault: null, Raises: [{ Name: "Noticed" }], Fields: [{ Key: "Speed", Default: "3" }, { Key: "Mood", Default: "\"alert\"" }] }, "a script is described");
        Check(Part(worker, "Meadow.Post") is { IsScript: false, OfTheGame: true } && Part(worker, "Transform3D") is { OfTheGame: false }, "a component, and the engine's");
        Check(Part(worker, "Meadow.Endless") is { Fault: "its constructor did not return", Fields: [{ Key: "Kept", Default: null }] }, "one that never returns: " + Part(worker, "Meadow.Endless").Fault);
        Check(Part(worker, "Meadow.Deep").Fault == "ended the program", "one that overflows the stack: " + Part(worker, "Meadow.Deep").Fault);
        Check(Part(worker, "Meadow.Leaves").Fault == "ended the program", "one that ends the program: " + Part(worker, "Meadow.Leaves").Fault);
        Check(Part(worker, "Meadow.Refuses").Fault == "its constructor threw InvalidOperationException: no luck", "one that throws: " + Part(worker, "Meadow.Refuses").Fault);
        Said("described, four bad constructors named");
    }

    void Mended(CodeWorker worker)
    {
        File.WriteAllText(bad, "namespace Meadow; public sealed class Endless : Script { public int Kept = 1; }");
        Settle(worker);
        Check(Part(worker, "Meadow.Endless") is { Fault: null, Fields: [{ Default: "1" }] } && worker.Latest!.Parts.All(part => part.Name != "Meadow.Deep"), "mended, it is made again");
        File.Delete(bad);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && worker.Latest!.Parts.All(part => part.Name != "Meadow.Endless"), "a file taken away takes its scripts");
        Said("mended");
    }

    void Errors(CodeWorker worker)
    {
        var before = worker.Latest!;
        File.WriteAllText(guard, GuardCode.Replace("= 3;", "= missing;"));
        Settle(worker);
        Check(worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true, Line: 6, Column: 40 } problem] && problem.File == guard && problem.Message.Contains("CS0103"),
              "a save with an error says its file, line and column: " + string.Join("\n", worker.Problems));
        Check(worker.Latest!.Parts.Count == before.Parts.Count && Part(worker, "Meadow.Guard").Fields.Count == 2, "and the fields before are known still");
        File.WriteAllText(guard, GuardCode);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && worker.Latest!.ToJson() == before.ToJson(), "mended, it is as it was, to the last character");
        Check(File.ReadAllText(Path.Combine(root, ".fluxion", "code", "description.json")) == before.ToJson(), "and so is the file");

        var took = new List<double>();
        for (var save = 1; save <= Saves; save++)
        {
            using var known = new ManualResetEventSlim();
            var name = "Pace" + save;
            void Look()
            {
                if (worker.State == CodeWorkerState.Ready && Part(worker, "Meadow.Guard").Fields.Any(field => field.Key == name)) known.Set();
            }
            worker.Changed += Look;
            var began = Stopwatch.GetTimestamp();
            File.WriteAllText(guard, GuardCode.Replace("Speed", name));
            Check(known.Wait(waitAtMost), "a save is seen with nobody asking");
            took.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            worker.Changed -= Look;
        }
        Said("from a save to its description: " + string.Join(", ", took.Select(milliseconds => milliseconds.ToString("0", CultureInfo.InvariantCulture))) + " ms");
    }

    void Sources(CodeWorker worker)
    {
        var inner = Path.Combine(root, "Plugins", "Doors");
        Directory.CreateDirectory(inner);
        File.WriteAllText(Path.Combine(inner, "Door.cs"), "namespace Meadow; public abstract class Door : Script { public bool Open; }");
        File.WriteAllText(guard, GuardCode + "\npublic sealed class Gate : Door;");
        Settle(worker);
        Check(Part(worker, "Meadow.Gate").Fields is [{ Key: "Open", Default: "false" }], "a new file of the other project, and the code that uses it");
        Directory.Delete(inner, recursive: true);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Failed && worker.Problems.Any(problem => problem.File == guard && problem.Message.Contains("Door")), "taken away, the code that used it is wrong");
        File.WriteAllText(guard, GuardCode);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready, "until it is not used");
        Said("sources moved");
    }

    void ProjectFile(CodeWorker worker)
    {
        var project = Path.Combine(root, "Game", "Game.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "<DefineConstants>$(DefineConstants);EXTRA</DefineConstants></PropertyGroup>"));
        File.WriteAllText(guard, GuardCode + "\n#if EXTRA\npublic sealed class Extra : Script;\n#endif");
        Settle(worker);
        Check(Part(worker, "Meadow.Extra") is not null, "a changed project file is taken: " + string.Join("\n", worker.Problems));
        Said("a changed project file taken");
    }

    void Initializers(CodeWorker worker)
    {
        File.WriteAllText(bad, "static class First { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() => Environment.Exit(0); }");
        Settle(worker);
        Check(worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true } problem] && problem.Message.Contains("module initializer") && Part(worker, "Meadow.Extra") is not null,
              "code that ends the program as it loads: " + string.Join("\n", worker.Problems));
        Said("a bad initializer said");
    }

    Process AnotherBuild()
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var argument in (string[])["build", Path.Combine(root, "Meadow.slnx"), "-nologo", "-v:q", "-clp:ErrorsOnly", "-nr:false"]) start.ArgumentList.Add(argument);
        return Process.Start(start)!;
    }
}
finally
{
    work.Delete(recursive: true);
}

// As when the tool that started it is gone, however that ended: its end of the pipe closes.
void EndsWithItsStarter()
{
    var root = NewGame("Másik rét");
    File.WriteAllText(Path.Combine(root, "Game", "Endless.cs"), "public sealed class Endless : Script { public Endless() { while (true) Thread.Sleep(1); } }");
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in (string[])[Path.Combine(AppContext.BaseDirectory, "fluxion.dll"), CodeWorkerProgram.Command, root]) start.ArgumentList.Add(argument);
    using var program = Process.Start(start)!;
    _ = program.StandardError.ReadToEndAsync();
    program.StandardInput.WriteLine(JsonSerializer.Serialize(new { Faults = Array.Empty<string>(), Settle = 0 }));
    program.StandardInput.Flush();
    while (program.StandardOutput.ReadLine() is { } line && !line.Contains("\"Endless\"")) { }
    Check(!program.HasExited, "it is in a constructor that does not return");
    program.StandardInput.Close();
    var ended = program.WaitForExit(TimeSpan.FromSeconds(10));
    if (!ended) program.Kill();
    Check(ended, "and ends all the same when its starter is gone");
    Said("ended with its starter");
}

string NewGame(string title)
{
    var root = Path.Combine(work.FullName, title);
    ProjectTemplate.Plan(new ProjectCatalog(ProjectCatalog.FindEngine()), root, title, "empty", null, "Meadow").Create();
    return root;
}

void Settle(CodeWorker worker)
{
    using var stop = new CancellationTokenSource(waitAtMost);
    worker.Settled(stop.Token).GetAwaiter().GetResult();
}

static PartDescription Part(CodeWorker worker, string name) =>
    worker.Latest!.Parts.FirstOrDefault(part => part.Name == name) ?? throw new InvalidOperationException($"{name} is not described: {worker.State} {string.Join("\n", worker.Problems)}");

void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
    Interlocked.Increment(ref checks);
}

void Said(string what) => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {what}"));
