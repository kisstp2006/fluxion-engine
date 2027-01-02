// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.Play;
using Fluxion.Plugins.Scripting;

// A game's code followed as an editor follows it, in a folder with spaces and accents: constructors that never come
// back, threads that throw, errors, mended code, sources that move, files held by others, and another build at the same
// time.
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
// Its default is the program it was described in.
const string WhereCode = "namespace Meadow; public sealed class Where : Script { public int Program = Environment.ProcessId; }";
const string EndlessCode = "namespace Meadow; public sealed class Endless : Script { public int Kept = 1; public Endless() { while (true) Thread.Sleep(1); } }";
const string BadCode = EndlessCode + "\n" + """
    public sealed class Deep : Script { public Deep() => Down(1); static int Down(int depth) => Down(depth + 1) + depth; }
    public sealed class Leaves : Script { public Leaves() => Environment.Exit(0); }
    // Longer than a tool waits for one that works, as where the computer has no time for it.
    public sealed class Slow : Script { public Slow() => Thread.Sleep(3500); }
    public sealed class Refuses : Script { public Refuses() => throw new InvalidOperationException("no luck"); }
    """;
const int Saves = 5;
const string WithGraphs = "Graphs";
// Runs this program as a tool that follows the game in the folder after it, until it is ended.
const string AsTool = "follow";
if (args is [AsTool, var followed])
{
    using var follows = CodeWorker.Start(followed, new CodeWorkerOptions());
    Thread.Sleep(Timeout.Infinite);
}
// Tries only the program the worker gives to be played, only what a game that runs goes on in, only what builds do to each other, only what they do to the engine, or only
// code that ends the program: the rest takes minutes.
const string ProgramAlone = "program", RunningAlone = "running", BuildsAlone = "builds", EngineAlone = "engine", EndingsAlone = "endings", GivenAlone = "given";
var checks = 0;
var watch = Stopwatch.StartNew();
// Only a worker that hangs is waited for so long: a busy computer takes minutes for a first start.
var waitAtMost = TimeSpan.FromMinutes(10);
var work = Directory.CreateTempSubdirectory("Égi út ");
try
{
    var root = NewGame("Őszi rét, 2");
    Check(File.ReadAllLines(Path.Combine(root, ".gitignore")).Contains(".fluxion/"), "a new game's repository leaves the folder out");
    string guard = Path.Combine(root, "Game", "Guard.cs"), bad = Path.Combine(root, "Game", "Bad.cs"), project = Path.Combine(root, "Game", "Game.csproj");
    File.WriteAllText(guard, GuardCode);
    File.WriteAllText(bad, BadCode);
    File.WriteAllText(Path.Combine(root, "Game", "Where.cs"), WhereCode);
    if (args is [RunningAlone])
    {
        using (var alone = CodeWorker.Start(NewGame("Játék, most", WithGraphs), new CodeWorkerOptions())) GoneOnIn(alone, "Játék, most");
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    if (args is [ProgramAlone])
    {
        var told = new List<BuildProgress>();
        var folder = NewGame("Játék, most", WithGraphs);
        File.WriteAllText(Path.Combine(folder, "Game", "Warns.cs"), "#warning seen at once\n");
        using (var alone = CodeWorker.Start(folder, new CodeWorkerOptions { Progressed = progress => { lock (told) told.Add(progress); } }))
        {
            Settle(alone);
            Check(alone.Problems is [{ IsError: false, Line: 1 } warning] && warning.Message.Contains("seen at once"), "the first build's warnings are told: " + string.Join("\n", alone.Problems));
            Followed(told, folder);
            File.AppendAllText(Path.Combine(work.FullName, "Játék, most", "Game", "Game.cs"), "\n// Saved once more.");
            Settle(alone);
            FollowedInMemory(told);
            Played(alone, "Játék, most");
            GoneOnIn(alone, "Játék, most");
        }
        CopiedByHalf("Játék, most");
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    if (args is [GivenAlone])
    {
        File.Delete(bad);
        using (var alone = CodeWorker.Start(root, new CodeWorkerOptions()))
        {
            Show(alone);
            Settle(alone);
            GivenPlugin(alone);
        }
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    if (args is [EndingsAlone])
    {
        File.Delete(bad);
        using (var alone = CodeWorker.Start(root, new CodeWorkerOptions()))
        {
            Show(alone);
            Settle(alone);
            Initializers(alone);
            LaterEnd(alone);
        }
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    TakesTheEngineAsItIs();
    if (args is [EngineAlone])
    {
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    ClosedWhileItBuilds(byItsTool: true);
    ClosedWhileItBuilds(byItsTool: false);
    WaitsForItsTurn();
    MendsWhatWasCut();
    if (args is [BuildsAlone])
    {
        Console.WriteLine($"Fluxion code worker: {checks} checks passed");
        return;
    }
    EndsWithItsStarter(root);
    using (var worker = CodeWorker.Start(root, new CodeWorkerOptions()))
    {
        Show(worker);
        Constructors(worker);
        Check(!Directory.Exists(Path.Combine(root, "Game", "obj")) && !Directory.Exists(Path.Combine(root, "Plugins", "bin")), "nothing is written but in its own folder");
        Mended(worker);
        Places(worker);
        OldDefaults(worker);
        Errors(worker);
        BesideAnotherBuild(worker);
        Sources(worker);
        GivenPlugin(worker);
        HeldFile(worker);
        Initializers(worker);
        LaterEnd(worker);
        ProjectFile(worker);
    }
    using (var worker = CodeWorker.Start(NewGame("Játék", WithGraphs), new CodeWorkerOptions()))
    {
        Played(worker, "Játék");
        GoneOnIn(worker, "Játék");
    }
    CopiedByHalf("Játék");
    using (var worker = CodeWorker.Start(root, new CodeWorkerOptions()))
        Check(Part(worker, "Meadow.Guard").Fields.Count == 2, "another worker knows at once what the last one knew");
    Console.WriteLine($"Fluxion code worker: {checks} checks passed");

    void Constructors(CodeWorker worker)
    {
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && worker.Problems.Count == 0, "scripts that cannot be made are no errors of the code: " + string.Join("\n", worker.Problems));
        Check(Part(worker, "Meadow.Guard") is { IsScript: true, OfTheGame: true, Doc: "Walks to and fro.", Fault: null, Raises: [{ Name: "Noticed" }], Fields: [{ Key: "Speed", Default: "3" }, { Key: "Mood", Default: "\"alert\"" }] }, "a script is described: " + JsonSerializer.Serialize(Part(worker, "Meadow.Guard")));
        Check(Part(worker, "Meadow.Post") is { IsScript: false, OfTheGame: true } && Part(worker, "Transform3D") is { OfTheGame: false }, "a component, and the engine's");
        Check(Part(worker, "Meadow.Endless") is { Fault: "its constructor did not return", Fields: [{ Key: "Kept", Default: null }] }, "one that never returns: " + Part(worker, "Meadow.Endless").Fault);
        Check(Part(worker, "Meadow.Slow").Fault is null, "one that comes back late and was not at work meanwhile: " + Part(worker, "Meadow.Slow").Fault);
        Check(Part(worker, "Meadow.Deep").Fault == "ended the program", "one that overflows the stack: " + Part(worker, "Meadow.Deep").Fault);
        Check(Part(worker, "Meadow.Leaves").Fault == "ended the program", "one that ends the program: " + Part(worker, "Meadow.Leaves").Fault);
        Check(Part(worker, "Meadow.Refuses").Fault == "its constructor threw InvalidOperationException: no luck", "one that throws: " + Part(worker, "Meadow.Refuses").Fault);
        Said("described, four bad constructors named");
    }

    // MSBuild's first build: what each project was, how many there are, and how far it is.
    void Followed(List<BuildProgress> told, string project)
    {
        BuildProgress[] all;
        lock (told)
        {
            all = [.. told.TakeWhile(progress => progress.Step != BuildStep.Done)];
            Check(told.Skip(all.Length).All(progress => progress.Step == BuildStep.Done), "what MSBuild compiled is not compiled once more before it is told");
            told.Clear();
        }
        Check(all[0].Step == BuildStep.Reading, "a build begins with reading the projects");
        var compiled = all.Where(progress => progress.Step == BuildStep.Compiling).ToArray();
        var own = Directory.GetFiles(Path.Combine(project, "Game"), "*.cs").Length;
        Check(compiled.Any(progress => progress is { Name: "Game", Took: > 0 } && progress.Files == own), $"the game's own project is said, with its {own} files and its time, among these: {string.Join('\n', all)}");
        Check(compiled.All(progress => progress.Count > 10 && progress.Done <= progress.Count) && compiled[^1].Done == compiled[^1].Count, $"all projects are counted, the engine's too: {compiled[^1]}");
        var parts = all.Where(progress => progress.Part >= 0).Select(progress => progress.Part).ToArray();
        Check(parts.Zip(parts.Skip(1)).All(pair => pair.Second >= pair.First) && parts[^1] is > 0.5f and <= 1, "and how far it is never goes back");
        Said("followed");
    }

    // A save is compiled by the worker itself.
    void FollowedInMemory(List<BuildProgress> told)
    {
        lock (told)
        {
            Check(told.Any(progress => progress is { Step: BuildStep.Compiling, Name: "Game", Took: > 0, Part: 1 }) && told[^1].Step == BuildStep.Done, "a save's compile is followed as well");
            Check(told.TrueForAll(progress => progress.Count <= 2), "with the game's own projects alone");
            told.Clear();
        }
        Said("followed in memory");
    }

    void Mended(CodeWorker worker)
    {
        File.WriteAllText(bad, EndlessCode);
        Settle(worker);
        var program = ProgramOf(worker);
        File.WriteAllText(guard, GuardCode + "\npublic sealed class Beside : Script;");
        Settle(worker);
        Check(Part(worker, "Meadow.Endless").Fault == "its constructor did not return" && Part(worker, "Meadow.Beside").Fault is null, "one that never returns is known to in the code after");
        Check(ProgramOf(worker) == program, "and trying it again does not end the program that follows the code");
        File.WriteAllText(guard, GuardCode);
        File.WriteAllText(bad, "namespace Meadow; public sealed class Endless : Script { public int Kept = 1; }");
        Settle(worker);
        Check(Part(worker, "Meadow.Endless") is { Fault: null, Fields: [{ Default: "1" }] } && worker.Latest!.Parts.All(part => part.Name != "Meadow.Deep"), "mended, it is made again");
        File.Delete(bad);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && worker.Latest!.Parts.All(part => part.Name != "Meadow.Endless"), "a file taken away takes its scripts");
        Said("mended");
    }

    void Places(CodeWorker worker)
    {
        string first = Path.Combine(root, "Game", "Gate.First.cs"), second = Path.Combine(root, "Game", "Gate.Second.cs");
        File.WriteAllText(first, "namespace Meadow;\n\npublic partial class Gate : Script\n{\n    public bool Open;\n}\n\npublic sealed class Latch : Gate\n{\n    public int Strength { get; set; } = 2;\n}\n");
        File.WriteAllText(second, "namespace Meadow;\npublic partial class Gate { public Hinge Hinge; public Gate() { } }\npublic struct Hinge { public float Angle; }\n");
        Settle(worker);
        Check(Part(worker, "Meadow.Guard") is { Place: { File: "Game/Guard.cs", Line: 4 }, Fields: [{ Place: { File: "Game/Guard.cs", Line: 6 } }, { Place.Line: 7 }] } && Part(worker, "Meadow.Post").Place?.Line == 14, "where a part and its fields stand: " + Part(worker, "Meadow.Guard").Place);
        var latch = Part(worker, "Meadow.Latch");
        Check(latch.Place is { File: "Game/Gate.First.cs", Line: 8 } && Place(latch, "Strength") is { Line: 10 }, "several in one file each stand at their own line");
        Check(Place(latch, "Open") is { File: "Game/Gate.First.cs", Line: 5 } && Place(latch, "Hinge") is { File: "Game/Gate.Second.cs", Line: 2 }, "and what one derives stands where it is declared");
        Check(latch.Fields.Single(field => field.Key == "Hinge").Fields[0].Place is { File: "Game/Gate.Second.cs", Line: 3 }, "as a struct's field does");
        Check(Part(worker, "Meadow.Gate").Place is { File: "Game/Gate.Second.cs", Line: 2 }, "a class in parts is where its constructor is");
        Check(Part(worker, "Transform3D").Place is null, "the engine's are in no file of the game's");
        File.WriteAllText(first, "\n" + File.ReadAllText(first));
        Settle(worker);
        Check(Place(Part(worker, "Meadow.Latch"), "Strength") is { Line: 11 }, "a line more is seen");
        File.Delete(first);
        File.Delete(second);
        Settle(worker);
        Said("places said");

        static CodePlace? Place(PartDescription part, string key) => part.Fields.Single(field => field.Key == key).Place;
    }

    void OldDefaults(CodeWorker worker)
    {
        File.WriteAllText(guard, GuardCode.Replace("public void Notice", "public Guard() => throw new InvalidOperationException(); public int New = 4; public void Notice").Replace("float Speed", "double Speed"));
        Settle(worker);
        Check(Part(worker, "Meadow.Guard") is { Fault: not null, CanCreate: true, HasOldDefaults: true, Fields: [{ Key: "Speed", Default: null }, { Key: "Mood", Default: "\"alert\"" }, { Key: "New", Default: null }] },
              "one that throws keeps the defaults it had, but for a field of another type: " + Part(worker, "Meadow.Guard").Fault);
        File.WriteAllText(guard, GuardCode);
        Settle(worker);
        Check(Part(worker, "Meadow.Guard") is { Fault: null, HasOldDefaults: false, Fields: [{ Default: "3" }, _] }, "until it can be made");
        Said("old defaults kept");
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
        Said("errors said");
    }

    // The files are saved over and over, as each is right: that build reads them too.
    void BesideAnotherBuild(CodeWorker worker)
    {
        using var build = AnotherBuild();
        var took = new List<double>();
        for (var save = 1; save <= Saves || !build.HasExited; save++)
        {
            var began = Stopwatch.GetTimestamp();
            File.WriteAllText(guard, GuardCode.Replace("Speed", "Pace" + save));
            WaitFor(worker, () => IsGuardWith(worker, "Pace" + save), "a save is seen with nobody asking");
            took.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        }
        Check(build.ExitCode == 0, "another build at the same time is well too");
        took.Sort();
        Said(string.Create(CultureInfo.InvariantCulture, $"{took.Count} saves beside another build, described after {took[0]:0} to {took[^1]:0} ms, half of them by {took[took.Count / 2]:0}"));
        File.WriteAllText(guard, GuardCode);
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

    // One that came from another game: its half for the editor and the source of its DLL are no code of this game, and the DLL is.
    void GivenPlugin(CodeWorker worker)
    {
        var plugin = Path.Combine(root, "Plugins", "Given");
        foreach (var part in (string[])[PluginParts.Engine, PluginParts.Editor, PluginParts.Source]) Directory.CreateDirectory(Path.Combine(plugin, part));
        foreach (var part in (string[])[PluginParts.Editor, PluginParts.Source]) File.WriteAllText(Path.Combine(plugin, part, "Panel.cs"), "class Panel : NotKnownToAGame;");
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready, "what is the editor's is not compiled with the game: " + string.Join("\n", worker.Problems));
        var library = typeof(CodeWorkerState).Assembly.Location;
        File.WriteAllText(guard, GuardCode + $"\npublic sealed class Uses : Script {{ public int Given = (int){typeof(CodeWorkerState).FullName}.{CodeWorkerState.Ready}; }}");
        Settle(worker);
        Check(worker.State == CodeWorkerState.Failed, "code that uses what is not there is wrong");
        File.Copy(library, Path.Combine(plugin, PluginParts.Engine, Path.GetFileName(library)));
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && Part(worker, "Meadow.Uses").Fields is [{ Key: "Given" }], "a plugin's DLL is seen as it comes: " + string.Join("\n", worker.Problems));
        File.WriteAllText(guard, GuardCode);
        Directory.Delete(plugin, recursive: true);
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready, "and nobody misses it where nobody uses it");
        Said("a given plugin taken");
    }

    // As by an IDE that saves it, or a program that looks through it.
    void HeldFile(CodeWorker worker)
    {
        var program = ProgramOf(worker);
        using (File.Open(project, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            File.WriteAllText(guard, GuardCode.Replace("Speed", "Held"));
            WaitFor(worker, () => worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true } problem] && problem.Message.Contains("Game.csproj"), "a project file nobody else may read is said");
        }
        WaitFor(worker, () => IsGuardWith(worker, "Held"), "and read once it can be, though nothing is written then");
        Check(ProgramOf(worker) == program, "by the same program");
        using (File.Open(guard, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            File.WriteAllText(bad, "namespace Meadow; public sealed class Other : Script;");
            File.SetLastWriteTimeUtc(guard, DateTime.UtcNow);
            WaitFor(worker, () => worker.State == CodeWorkerState.Failed, "nor a source");
        }
        WaitFor(worker, () => IsGuardWith(worker, "Held") && worker.Latest!.Parts.Any(part => part.Name == "Meadow.Other"), "which is read again too");
        File.Delete(bad);
        Said("held files read once they were let go");
    }

    void ProjectFile(CodeWorker worker)
    {
        var old = Directory.CreateDirectory(Path.Combine(root, "Game", "Old")).FullName;
        File.WriteAllText(Path.Combine(old, "Old.cs"), "no code");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", """
            <DefineConstants>$(DefineConstants);EXTRA</DefineConstants></PropertyGroup><ItemGroup><Compile Remove="Old/**" /></ItemGroup>
            """));
        const string Extra = GuardCode + "\n#if EXTRA\npublic sealed class Extra : Script;\n#endif";
        File.WriteAllText(guard, Extra);
        Settle(worker);
        Check(Part(worker, "Meadow.Extra") is not null && worker.State == CodeWorkerState.Ready, "a changed project file is taken, and the files it picks: " + string.Join("\n", worker.Problems));
        var asked = File.GetLastWriteTimeUtc(Path.Combine(root, ".fluxion", "code", "inputs.txt"));
        File.WriteAllText(guard, Extra.Replace("Speed", "Picked"));
        Settle(worker);
        Check(IsGuardWith(worker, "Picked") && File.GetLastWriteTimeUtc(Path.Combine(root, ".fluxion", "code", "inputs.txt")) == asked, "MSBuild is not asked again for a save");
        File.WriteAllText(bad, "namespace Meadow; public sealed class Added : Script;");
        Settle(worker);
        Check(Part(worker, "Meadow.Added") is not null, "but for a file more");
        Said("a changed project file taken");
    }

    void Initializers(CodeWorker worker)
    {
        File.WriteAllText(bad, "static class First { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() => Environment.Exit(0); }");
        Settle(worker);
        Check(worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true } problem] && problem.Message.Contains("module initializer") && Part(worker, "Meadow.Guard").Fields.Count == 2,
              "code that ends the program as it loads: " + string.Join("\n", worker.Problems));
        Said("a bad initializer said");
    }

    void LaterEnd(CodeWorker worker)
    {
        File.WriteAllText(bad, """
            namespace Meadow;
            public sealed class Late : Script { public Late() => new Thread(() => { Thread.Sleep(300); throw new Exception("too late"); }).Start(); }
            """);
        WaitFor(worker, () => worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true } problem] && problem.Message.Contains("too late at Meadow.Late."),
              "code that ends the program after it was described is said, with where");
        File.WriteAllText(bad, """
            namespace Meadow;
            static class Gate { public static readonly int Width = Measured(); static int Measured() => throw new Exception("no gate"); }
            public sealed class Late : Script { public Late() => new Thread(() => { Thread.Sleep(300); _ = Gate.Width; }).Start(); }
            """);
        WaitFor(worker, () => worker.State == CodeWorkerState.Failed && worker.Problems is [{ IsError: true } problem] && problem.Message.Contains("no gate at Meadow.Gate.Measured"),
              "of an exception that another one caused, the cause is said");
        File.WriteAllText(guard, GuardCode.Replace("Speed", "Calm"));
        File.Delete(bad);
        WaitFor(worker, () => IsGuardWith(worker, "Calm"), "and mended, it is followed again");
        Said("a thread that throws later said");
    }

    // What the worker compiled is what is played, and MSBuild is asked only for what it alone can do.
    void Played(CodeWorker worker, string title)
    {
        string root = Path.Combine(work.FullName, title), script = Path.Combine(root, "Game", "Walker.cs"), project = Path.Combine(root, "Game", "Game.csproj");
        string asked = Path.Combine(root, ".fluxion", "code", "inputs.txt"), plain = File.ReadAllText(project), engine = Path.Combine(ProjectCatalog.FindEngine(), "README.md");
        var program = ProgramFrom(worker);
        Check(program is not null && File.Exists(Path.ChangeExtension(program, ".exe")) && !Directory.Exists(Path.Combine(root, "Game", "bin")), "a new game has its program, in the worker's own folder: " + program);
        Runs(program!, "as it is given");
        var once = File.GetLastWriteTimeUtc(asked);
        var watch = Stopwatch.StartNew();
        Check(ProgramFrom(worker) == program, "asked once more, it is the same");
        Said($"the program of unchanged files after {watch.ElapsedMilliseconds} ms");

        watch.Restart();
        File.WriteAllText(script, "namespace Meadow; public sealed class Strolls : Script;");
        Check(ProgramFrom(worker) == program && Has("Strolls"), "a script more is in it");
        Said($"with a script more after {watch.ElapsedMilliseconds} ms");
        using (File.Open(program!, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            File.WriteAllText(script, "namespace Meadow; public sealed class Marches : Script;");
            Check(ProgramFrom(worker) == program && Has("Marches"), "also while a game that runs holds it");
        }
        File.WriteAllText(script, "namespace Meadow; public sealed class Marches : Script { int _wrong = missing; }");
        Check(ProgramFrom(worker) is null, "of code with an error there is none");
        File.WriteAllText(Path.Combine(root, "Plugins", "Shoe.cs"), "namespace Meadow; public sealed class Shoe;");
        File.WriteAllText(script, "namespace Meadow; public sealed class Hops : Script { public Shoe Left = new(); }");
        Check(ProgramFrom(worker) == program && Has("Hops") && Has("Shoe", "Meadow.Plugins.dll"), "mended there is, with the code of the other project");
        Runs(program!, "after all that");
        Check(File.GetLastWriteTimeUtc(asked) == once, "and MSBuild was asked but once");

        var written = File.GetLastWriteTimeUtc(engine);
        try
        {
            File.SetLastWriteTimeUtc(engine, DateTime.UtcNow);
            Check(ProgramFrom(worker) == program && File.GetLastWriteTimeUtc(asked) > once, "a changed file of the engine has MSBuild look again");
        }
        finally { File.SetLastWriteTimeUtc(engine, written); }

        var note = Path.Combine(root, "Game", "note.txt");
        File.WriteAllText(note, "one");
        File.WriteAllText(project, plain.Replace("</Project>", """<ItemGroup><None Update="note.txt" CopyToOutputDirectory="PreserveNewest" /></ItemGroup></Project>"""));
        Check(ProgramFrom(worker) == program && Beside() == "one" && Has("Hops"), "what the project copies beside its program lies there");
        File.WriteAllText(note, "two, longer");
        Check(ProgramFrom(worker) == program && Beside() == "two, longer", "and is copied again when it changes");
        File.WriteAllText(project, plain.Replace("</Project>", """<Target Name="Own" AfterTargets="Build"><Touch Files="own.txt" AlwaysCreate="true" /></Target></Project>"""));
        Check(ProgramFrom(worker) is null && worker.State == CodeWorkerState.Ready, "a project with a target of its own is only whole when it is built itself");
        File.WriteAllText(project, plain.Replace("</Project>", """<ItemGroup><EmbeddedResource Include="note.txt" /></ItemGroup></Project>"""));
        Check(ProgramFrom(worker) is null, "as is one with a file inside its assembly");
        File.WriteAllText(project, plain);
        Check(ProgramFrom(worker) == program && Has("Hops"), "and without them it is played as before");
        Said("its program given to be played");

        string Beside() => File.ReadAllText(Path.Combine(Path.GetDirectoryName(program)!, "note.txt"));
        bool Has(string type, string? file = null) => File.ReadAllBytes(file is null ? program! : Path.Combine(Path.GetDirectoryName(program)!, file)).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(type)) >= 0;
        void Runs(string assembly, string when)
        {
            using var game = Process.Start(new ProcessStartInfo(Path.ChangeExtension(assembly, ".exe"), ["--project", root, "--headless", "--frames", "3"]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var said = game.StandardError.ReadToEndAsync();
            game.StandardOutput.ReadToEnd();
            game.WaitForExit();
            Check(game.ExitCode == 0, $"the program runs {when}: {said.Result}");
        }
    }

    // A game that runs goes on in what was saved.
    void GoneOnIn(CodeWorker worker, string title)
    {
        string root = Path.Combine(work.FullName, title), script = Path.Combine(root, "Game", "Walker.cs"), live = Path.Combine(root, ".fluxion", "code", "live");
        File.WriteAllText(script, "namespace Meadow;\npublic sealed class Hops : Script\n{\n    public int High = 1;\n    private int _hopped;\n}\n");
        var program = ProgramFrom(worker);
        var given = AssembliesFrom(worker);
        Check(given is { Files: [var plugins, var game] } && Path.GetFileName(plugins) == "Meadow.Plugins.dll" && game == Path.Combine(Path.GetDirectoryName(plugins)!, Path.GetFileName(program!)) && Path.GetDirectoryName(Path.GetDirectoryName(plugins)) == live,
            "its assemblies, the one that is used first: " + string.Join(", ", given?.Files ?? []));
        Check(given!.Files.All(file => File.Exists(file) && File.Exists(Path.ChangeExtension(file, ".pdb"))), "with their symbols");
        Check(AssembliesFrom(worker) is { Changed: [] } same && same.Files.SequenceEqual(given.Files), "asked once more they are the same, and nothing was written since");

        using var session = new PlaySession(new() { ProjectFolder = root, Program = program, Arguments = ["--headless"] });
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        session.Said += line => lines.Enqueue(line.Text);
        session.Start();
        Check(session.Live.Joined.WaitAsync(waitAtMost).GetAwaiter().GetResult() && session.Live.Can("code"), "the game runs, and says that it takes code: " + string.Join("\n", lines));
        Check(Took(given) is { IsNewer: false, Wrong: null }, "it has this code already");

        var watch = Stopwatch.StartNew();
        File.WriteAllText(script, "namespace Meadow;\npublic sealed class Hops : Script\n{\n    public int High = 1;\n    private float _hopped;\n}\n");
        var newer = AssembliesFrom(worker);
        Check(newer is { Changed: [{ File: "Game/Walker.cs", Line: 5 }] } && newer.Files[0] != given.Files[0], "a save is given in another folder, with its place: " + string.Join(", ", newer?.Changed ?? []));
        var took = Took(newer!);
        Said($"a save went on in the running game after {watch.ElapsedMilliseconds} ms, of which the game took {took.Seconds * 1000:F0}");
        Check(took is { IsNewer: true, Wrong: null, Lost: [] }, $"the game goes on in it: {took} {string.Join("; ", took.Lost)}");

        // Its next folder cannot be made for a moment: something of that name is in the way.
        var inTheWay = Path.Combine(live, (int.Parse(Path.GetFileName(Path.GetDirectoryName(newer!.Files[0])!)) + 1).ToString());
        File.WriteAllText(inTheWay, "");
        File.WriteAllText(script, "namespace Meadow;\npublic sealed class Hops : Script\n{\n    public int High = 2;\n    private float _hopped;\n}\n");
        Check(AssembliesFrom(worker) is null, "of code that could not be copied there are none");
        File.Delete(inTheWay);
        Check(AssembliesFrom(worker) is { Changed: [{ Line: 4 }] } later && later.Files[0] != newer.Files[0], "and the next time it is asked for it is there, and no older one");

        // A graph gives the code its functions' names, and no more.
        string graph = Path.Combine(root, "Game", "Assets", "door.fxgraph");
        string Door(string function, int x) => "{\"fluxion_graph\": 1, \"functions\": [{\"name\": \"" + function + "\", \"nodes\": [{\"id\": 1, \"kind\": \"return\", \"at\": [" + x + ", 0]}]}]}";
        Directory.CreateDirectory(Path.GetDirectoryName(graph)!);
        File.WriteAllText(graph + ".uid", "uid://6f0c7a52-7a4e-4b0d-9c56-1f0e6a1d2b3c\n");
        File.WriteAllText(graph, Door("Open", 0));
        var withGraph = AssembliesFrom(worker);
        File.WriteAllText(graph, Door("Open", 40));
        Check(AssembliesFrom(worker) is { Changed: [] } unmoved && unmoved.Files.SequenceEqual(withGraph!.Files), "a graph whose nodes alone are others is no newer code");
        File.WriteAllText(graph, Door("Shut", 40));
        Check(AssembliesFrom(worker) is { } renamed && renamed.Files[0] != withGraph!.Files[0], "one whose function has another name is");

        File.WriteAllText(script, "namespace Meadow; public sealed class Hops : Script { int _wrong = missing; }");
        Check(AssembliesFrom(worker) is null, "of code with an error there are none");
        File.WriteAllText(script, "namespace Meadow; public sealed class Hops : Script;");
        File.WriteAllText(Path.Combine(root, "Plugins", "Shoe.cs"), "namespace Meadow; public sealed class Shoe { public int Size; }");
        newer = AssembliesFrom(worker);
        Check(newer is { Changed.Count: 2 }, "mended there are, with every place since the last: " + string.Join(", ", newer?.Changed ?? []));
        Check(Took(newer!) is { IsNewer: true, Wrong: null }, "both projects are taken in");
        Check(Directory.GetDirectories(live).Length <= 2, "older folders are gone");
        Check(!session.Completion.IsCompleted, "the game still runs");
        session.StopAsync().Wait(waitAtMost);
        Check(!lines.Any(line => line.Contains("Error", StringComparison.Ordinal)), "without a fault: " + string.Join("\n", lines));

        LiveCode Took(GameAssemblies assemblies) => session.Live.TakeCodeAsync(assemblies.Files).WaitAsync(waitAtMost).GetAwaiter().GetResult();
    }

    // Windows gives a copy its whole length first: where the build is ended meanwhile, nothing or half is in it, and it is newer than what it is of.
    void CopiedByHalf(string title)
    {
        var code = Path.Combine(work.FullName, title, ".fluxion", "code");
        var library = Directory.GetFiles(Path.Combine(code, "Game", "bin"), "fluxion_rhi.dll", SearchOption.AllDirectories).Single();
        var whole = File.ReadAllBytes(library);
        File.WriteAllBytes(library, new byte[whole.Length]);
        // It is there only where a build came to its end.
        File.Delete(Path.Combine(code, "whole-program.txt"));
        using var worker = CodeWorker.Start(Path.Combine(work.FullName, title), new CodeWorkerOptions());
        Check(ProgramFrom(worker) is not null && File.ReadAllBytes(library).AsSpan().SequenceEqual(whole), "what a build that was ended left half copied beside the program is copied again");
        Said("a library copied by half: copied again");
    }

    GameAssemblies? AssembliesFrom(CodeWorker worker)
    {
        using var stop = new CancellationTokenSource(waitAtMost);
        return worker.AssembliesAsync(stop.Token).GetAwaiter().GetResult();
    }

    string? ProgramFrom(CodeWorker worker)
    {
        using var stop = new CancellationTokenSource(waitAtMost);
        return worker.ProgramAsync(stop.Token).GetAwaiter().GetResult();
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

// Nothing a tool's worker started goes on and holds the game's folder, which could be neither moved nor taken away, whether the
// tool closes the worker or is ended itself, as by a crash.
void ClosedWhileItBuilds(bool byItsTool)
{
    var root = NewGame(byItsTool ? "Closed" : "Ended");
    using var worker = byItsTool ? CodeWorker.Start(root, new CodeWorkerOptions()) : null;
    using var tool = byItsTool ? null : Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [AsTool, root]) { UseShellExecute = false })!;
    while (!Directory.Exists(Path.Combine(root, ".fluxion", "code", "Game", "obj"))) Thread.Sleep(10);
    var closed = Stopwatch.StartNew();
    worker?.Dispose();
    tool?.Kill();
    var moved = root + " moved";
    while (Directory.Exists(root) && closed.Elapsed < TimeSpan.FromSeconds(10))
        try { Directory.Move(root, moved); }
        catch (IOException) { Thread.Sleep(50); }
    Check(Directory.Exists(moved), byItsTool ? "a build does not outlive the worker that is closed meanwhile" : "a build does not outlive the tool that is ended meanwhile");
    Said(string.Create(CultureInfo.InvariantCulture, $"{(byItsTool ? "closed" : "its tool ended")} while it built, gone after {closed.ElapsedMilliseconds} ms"));
}

// Games of one engine build its projects into the same folders: two that did so at once would give each other files written by half.
void WaitsForItsTurn()
{
    var root = NewGame("Waits");
    var turns = ProjectBuild.TurnsOf(Path.Combine(root, ProjectTemplate.GameProject)).Select(name => new Mutex(false, name)).ToArray();
    foreach (var turn in turns) turn.WaitOne();
    using var worker = CodeWorker.Start(root, new CodeWorkerOptions());
    while (!Directory.Exists(Path.Combine(root, ".fluxion", "code"))) Thread.Sleep(10);
    Thread.Sleep(2000);
    Check(!Directory.Exists(Path.Combine(root, ".fluxion", "code", "Game", "obj")), "nothing is built while another program builds");
    foreach (var turn in turns)
    {
        turn.ReleaseMutex();
        turn.Dispose();
    }
    Settle(worker);
    Check(worker.State == CodeWorkerState.Ready, "and is as soon as that is done: " + string.Join("\n", worker.Problems));
    Said("waited for another build");
}

// An engine that is built already is the same for a game more, and for one that is built anew: compiling it takes minutes.
void TakesTheEngineAsItIs()
{
    var library = Path.Combine(ProjectCatalog.FindEngine(), "Code/Engine/Core/bin/Release/net10.0/Fluxion.Core.dll");
    DateTime? before = null;
    Built(NewGame("One"), "a game");
    before = File.GetLastWriteTimeUtc(library);
    var another = NewGame("Another");
    Built(another, "a game more");
    File.AppendAllText(Path.Combine(another, "Game", "Game.csproj"), "\n");
    Built(another, "its project changed");

    void Built(string root, string what)
    {
        using var worker = CodeWorker.Start(root, new CodeWorkerOptions());
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready, what + ": " + string.Join("\n", worker.Problems));
        Check(before is null || File.GetLastWriteTimeUtc(library) == before, $"the engine is not compiled anew for {what}");
        Said(what + " built");
    }
}

// A compiler that is ended while it writes leaves a file that MSBuild takes for built from then on: every game would be given it. It is one of the engine's that is cut here, as it was.
void MendsWhatWasCut()
{
    var joined = Path.Combine(ProjectCatalog.FindEngine(), "Code/Tools/PlayJoin/obj/Release/net10.0/Fluxion.PlayJoin.dll");
    var half = new FileInfo(joined).Length / 2;
    var root = NewGame("Cut");
    // Of a new project nobody knows yet what it is built with; the second time it is known.
    foreach (var when in (string[])["a new project", "one that was built before"])
    {
        using (var file = File.OpenWrite(joined)) file.SetLength(half);
        // What it was built of last is forgotten, and MSBuild asked anew.
        if (Path.Combine(root, ".fluxion", "code", "inputs.txt") is var known && File.Exists(known)) File.Delete(known);
        using var worker = CodeWorker.Start(root, new CodeWorkerOptions());
        Settle(worker);
        Check(worker.State == CodeWorkerState.Ready && new FileInfo(joined).Length > half, when + ": " + string.Join("\n", worker.Problems));
        Said($"a file cut in two, {when}: built again");
    }
}

// As when the tool that started it is gone, however that ended: its end of the pipe closes.
void EndsWithItsStarter(string root)
{
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in (string[])[Path.Combine(AppContext.BaseDirectory, "fluxion.dll"), CodeWorkerProgram.Command, root]) start.ArgumentList.Add(argument);
    using var program = Process.Start(start)!;
    _ = program.StandardError.ReadToEndAsync();
    program.StandardInput.WriteLine(JsonSerializer.Serialize(new { Faults = new[] { Known("Meadow.Deep"), Known("Meadow.Leaves") }, Settle = 0 }));
    program.StandardInput.Flush();
    while (program.StandardOutput.ReadLine() is { } line && !line.Contains("\"Meadow.Endless\"")) { }
    Check(!program.HasExited, "it is in a constructor that does not return");
    program.StandardInput.Close();
    var ended = program.WaitForExit(TimeSpan.FromSeconds(10));
    if (!ended) program.Kill();
    Check(ended, "and ends all the same when its starter is gone");
    Said("ended with its starter");

    static object Known(string script) => new { Name = script, Fault = "ended the program", Code = "" };
}

string NewGame(string title, params string[] plugins)
{
    var root = Path.Combine(work.FullName, title);
    ProjectTemplate.Plan(new ProjectCatalog(ProjectCatalog.FindEngine()), root, title, "empty", plugins, "Meadow").Create();
    return root;
}

void Settle(CodeWorker worker)
{
    using var stop = new CancellationTokenSource(waitAtMost);
    worker.Settled(stop.Token).GetAwaiter().GetResult();
}

void Show(CodeWorker worker)
{
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_SHOW") is not null) worker.Changed += () => Said($"{worker.State} {string.Join(", ", worker.Problems)}");
}

void WaitFor(CodeWorker worker, Func<bool> isSo, string what)
{
    using var known = new ManualResetEventSlim();
    void Look()
    {
        if (isSo()) known.Set();
    }
    worker.Changed += Look;
    Look();
    Check(known.Wait(waitAtMost), what);
    worker.Changed -= Look;
}

static bool IsGuardWith(CodeWorker worker, string field) =>
    worker.State == CodeWorkerState.Ready && Part(worker, "Meadow.Guard").Fields.Any(known => known.Key == field);

static string? ProgramOf(CodeWorker worker) => Part(worker, "Meadow.Where").Fields[0].Default;

static PartDescription Part(CodeWorker worker, string name) =>
    worker.Latest!.Parts.FirstOrDefault(part => part.Name == name) ?? throw new InvalidOperationException($"{name} is not described: {worker.State} {string.Join("\n", worker.Problems)}");

void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
    Interlocked.Increment(ref checks);
}

void Said(string what) => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {what}"));
