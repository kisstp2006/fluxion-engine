// SPDX-License-Identifier: BSD-3-Clause
// Hot reload on the scripting core's host: two versions of a small game,
// compiled here with the engine's generators, loaded as a module of the C#
// runtime and reloaded while its world runs. The scripts, a system and a
// component go on with the newer code, their fields kept; a build that fails
// leaves the older code running, with its errors said where they are; the
// older code's context is collected.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Generators;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Ecs.Generators;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Diagnostic = Fluxion.Scripting.Diagnostic;

const float FrameSeconds = 1f / 60;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

if (args is ["bench"])
{
    ReloadBench();
    return;
}
Reloads();
BuildsRead();
UsedCodeStays();
Console.WriteLine($"Fluxion.ScriptingPlugin: {checks} checks passed");
return;

void Reloads()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    scripting.CSharp.Attach(world);
    var project = Path.GetFullPath("Game/Game.csproj");
    Check(scripting.Host.Load(project, Game.Compile(1), out var module) == ScriptingStatus.Ok, "the game's code loads as a module of the C# runtime");
    var (guard, partner, older, ran) = Game.SetUp(world, scripting, module);
    Check(ran == (4, 2, 2), "the older code ran: a frame each, the hit heard and connected");

    Check(scripting.Host.Reload(module, Game.Compile(2)) == ScriptingStatus.Ok, "the newer code loads in its place");
    var code = scripting.CSharp.CodeOf(module)!;
    var script = guard.Scripts[0];
    Check(script.GetType().Assembly == code.Assembly && ScriptTypes.Find("Game.Guard")!.Type == script.GetType(),
          "the guard is the newer code's, and its name stands for the newer type");
    Check(Game.Read<int>(script, "Health") == 42 && Game.Read<object>(script, "Mood")!.ToString() == "Angry"
          && Game.Read<object>(script, "Mood")!.GetType().Assembly == code.Assembly, "its fields kept: a number, an enum by its name");
    Check(Game.Read<int>(Game.Read<object>(script, "Stats")!, "Level") == 3 && Game.Read<List<System.Numerics.Vector2>>(script, "Path")![0].Y == 2,
          "a struct of the game's field by field, a list as it was");
    Check(Game.Read<Dictionary<string, Script>>(script, "Friends")!["partner"] == partner.Scripts[0],
        "a dictionary both codes share holds the newer script in place of the older");
    Check(Game.Read<object>(script, "Partner") == partner.Scripts[0] && Game.Read<int>(script, "_frames") == 4,
          "another script as the one it became, a private field kept");
    Check(Game.Read<int>(script, "Armor") == 5, "a field new to the code gets the newer constructor's value");
    var done = Game.Read<Action>(script, "Done")!;
    done();
    Check(done.Target == script && done.Method.DeclaringType == script.GetType() && Game.Read<int>(script, "Finished") == 1,
        "a handler of a type both codes share, here an Action, calls the newer script's method");
    Check(older.Scripts.Count == 0 && scripting.Host.Diagnostics(module).Any(said => said.Severity == Severity.Warning && said.Message.Contains("Old")),
          "a script whose type is gone is taken off, and said");

    world.Step();
    Game.Hit(guard, 3);
    world.Step();
    Check(Game.Read<int>(script, "_frames") == 24, "the newer code's update runs");
    Check(Game.Read<int>(script, "Heard") == 2 + 6 && Game.Read<int>(script, "Connected") == 2 + 3,
          "it hears by IHears with the newer code, and its own connection moved to the newer method");
    Check(Game.Read<int>(script, "SeenMarker") == 7, "a component of the game kept its data in the world");
    var counter = world.Schedule.SystemsIn(Phase.Update).Single(system => system.GetType().Name == "Counter");
    Check(counter.GetType().Assembly == code.Assembly && Game.Read<int>(counter, "Runs") == 4 + 200, "the game's system went on, its count kept");
    for (var frame = 0; frame < 90; frame++) world.Step();
    Check(Game.Read<int>(script, "Waited") == 0, "what the older code awaited never comes back");

    var built = new ProjectBuildResult(project, null, [new Diagnostic(Severity.Error, "CS0103: The name 'Helth' does not exist in the current context", "Game/Guard.cs", 12, 9, 103)]);
    scripting.CSharp.Built(built);
    Check(scripting.Host.Reload(module, []) == ScriptingStatus.LoadFailed, "a build that failed does not load");
    var error = scripting.Host.Diagnostics(module).Single();
    Check(error is { Severity: Severity.Error, File: "Game/Guard.cs", Line: 12, Column: 9, Code: 103 }, "its error is the module's, with file, line and column");
    var frames = Game.Read<int>(script, "_frames");
    world.Step();
    Check(guard.Scripts[0] == script && Game.Read<int>(script, "_frames") == frames + 10, "and the code before runs on");

    Check(Game.Collected(), "the first code's context is collected: nothing of the engine holds it");
    scripting.CSharp.Detach(world);
}

void BuildsRead()
{
    const string Output = """
          Determining projects to restore...
        C:\Meadow\Game\Guard.cs(12,9): error CS0103: The name 'Helth' does not exist in the current context [C:\Meadow\Game\Game.csproj]
        C:\Meadow\Game\Guard.cs(12,9): error CS0103: The name 'Helth' does not exist in the current context [C:\Meadow\Game\Game.csproj]
        C:\Meadow\Game\Door.cs(3,1,3,9): warning FXCORE004: Door.Key is left out of scenes [C:\Meadow\Game\Game.csproj]
        C:\Meadow\Plugins\Plugins.csproj : error MSB4025: The project file could not be loaded.
        """;
    var failed = ProjectBuild.Read(@"C:\Meadow\Game\Game.csproj", Output, succeeded: false);
    Check(!failed.Succeeded && failed.Diagnostics.Count == 3, "a failed build: each diagnostic once");
    Check(failed.Diagnostics[0] is { Severity: Severity.Error, File: @"C:\Meadow\Game\Guard.cs", Line: 12, Column: 9, Code: 103 }
          && failed.Diagnostics[0].Message == "CS0103: The name 'Helth' does not exist in the current context", "an error with its file, line, column and code");
    Check(failed.Diagnostics[1] is { Severity: Severity.Warning, Line: 3, Column: 1, Code: 4 }, "a warning, its span's start");
    Check(failed.Diagnostics[2] is { Severity: Severity.Error, File: @"C:\Meadow\Plugins\Plugins.csproj", Line: 0, Code: 4025 }, "an error of no line");
    var succeeded = ProjectBuild.Read(@"C:\Meadow\Game\Game.csproj", """
          Plugins -> C:\Meadow\Plugins\bin\Debug\net10.0\Meadow.Plugins.dll
          Game -> C:\Meadow\Game\bin\Debug\net10.0\Meadow.dll
        """, succeeded: true);
    Check(succeeded.AssemblyPath == @"C:\Meadow\Game\bin\Debug\net10.0\Meadow.dll" && succeeded.Diagnostics.Count == 0, "the assembly the project built, not one it used");
}

void UsedCodeStays()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    scripting.CSharp.Attach(world);
    var library = Game.CompileLibrary();
    Check(scripting.Host.Load(Path.GetFullPath("Lib/Lib.csproj"), library, out var lib) == ScriptingStatus.Ok, "a library project loads");
    Check(scripting.Host.Load(Path.GetFullPath("Uses/Uses.csproj"), Game.CompileUser(library), out var user) == ScriptingStatus.Ok,
          "a project using it loads, finding it in its own context");
    var entity = world.Spawn();
    entity.AddScript(ScriptTypes.Find("Uses.Doubler")!);
    world.Step();
    world.Step();
    Check(Game.Read<int>(entity.Scripts[0], "Value") == 4, "its script calls the library's code");
    Check(scripting.Host.Reload(lib, library) == ScriptingStatus.LoadFailed
          && scripting.Host.Diagnostics(lib).Single().Message.Contains("running the game again"), "a project another uses waits for the next run");
    Check(scripting.Host.Version(user) == 1, "and the one using it is as it was");
}

// The bench beside the Zig engine's core bench: the script 10,000 entities hold, of five fields a scene gives, reloaded
// with the newer code built; Zig's compiles the newer text of a Flux script.
void ReloadBench()
{
    const int Count = 10_000;
    const int Runs = 5;
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    scripting.CSharp.Attach(world);
    byte[][] versions = [Game.CompileBench(1), Game.CompileBench(2)];
    scripting.Host.Load(Path.GetFullPath("Bench/Bench.csproj"), versions[0], out var module);
    scripting.CSharp.CodeOf(module)!.Assembly.GetType("Bench.Make")!.GetMethod("Guards")!.Invoke(null, [world, Count]);
    world.Step();
    var best = double.MaxValue;
    for (var run = 0; run <= Runs; run++)
    {
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        if (scripting.Host.Reload(module, versions[(run + 1) % 2]) != ScriptingStatus.Ok) throw new Exception("a reload failed");
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Count;
        world.Step();
        var first = world.Module<Scripts>().Count;
        if (first != Count || scripting.Host.Diagnostics(module).Length != 0) throw new Exception("a reload lost scripts or fields");
        // The first run warms up.
        if (run > 0) best = Math.Min(best, took);
    }
    Console.WriteLine($"a script reloaded, of {Count}:          {best,8:F0} ns each");
}

/// <summary>The game the tests reload, in two versions.</summary>
internal static class Game
{
    private const string Source = """
        using System.Collections.Generic;
        using System.Numerics;
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;

        namespace Game;

        public enum Mood { Calm, Angry }
        public readonly record struct Hit(int Damage);
        public struct Stats { public int Level; public float Speed; }
        [Component] public struct Marker { public int Value; }

        public static class Poke
        {
            public static void Hit(Entity entity, int damage) => entity.Send(new Hit(damage));

            public static Script Make(Entity entity, Script? partner)
            {
                var guard = entity.AddScript(new Guard());
                guard.Health = 42;
                guard.Mood = Mood.Angry;
                guard.Stats = new Stats { Level = 3, Speed = 1.5f };
                guard.Path.Add(new Vector2(1, 2));
                guard.Partner = partner as Guard;
                if (partner is not null) guard.Friends["partner"] = partner;
                return guard;
            }
        }

        public sealed class Guard : Script, IHears<Hit>
        {
            public int Health = 10;
            public Mood Mood;
            public Stats Stats;
            public List<Vector2> Path = [];
            public Guard? Partner;
            public Dictionary<string, Script> Friends = [];
            public int Heard, Connected, Waited, SeenMarker, Finished;
            public System.Action? Done;
            private int _frames;
            //V2 public int Armor = 5;

            protected override async void OnStart()
            {
                Entity.Connect<Hit>(Counted);
                Entity.Add(new Marker { Value = 7 });
                Done = Finish;
                await Wait(1f);
                Waited++;
            }

            private void Counted(Entity entity, in Hit hit) => Connected += hit.Damage;

            private void Finish() => Finished++;

            protected override void OnUpdate(float delta)
            {
                _frames += FRAME_STEP;
                //V2 SeenMarker = Entity.Get<Marker>().Value.Value;
            }

            public void OnMessage(in Hit hit) => Heard += hit.Damage * HEARD_TIMES;
        }

        //V1 public sealed class Old : Script { }

        public sealed class Counter : GameSystem
        {
            public int Runs;

            protected override void Update() => Runs += RUN_STEP;
        }
        """;

    /// <summary>The game's code, version 1 or 2: the second adds a field, steps its counts faster, hears twice as hard,
    /// reads its component and has no <c>Old</c> script.</summary>
    public static byte[] Compile(int version)
    {
        var source = Source.Replace("FRAME_STEP", version == 1 ? "1" : "10").Replace("HEARD_TIMES", version == 1 ? "1" : "2")
                           .Replace("RUN_STEP", version == 1 ? "1" : "100").Replace($"//V{version} ", "");
        return Build("Game", source);
    }

    /// <summary>The bench's guard, version 1 or 2: the second has a field more.</summary>
    public static byte[] CompileBench(int version) => Build("Bench", """
        using System.Collections.Generic;
        using System.Numerics;
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;

        namespace Bench;

        public sealed class Guard : Script
        {
            public static int Started;
            public int Health = 10;
            public float Speed = 1.5f;
            public string Motto = "halt";
            public List<Vector2> Path = [];
            public Entity Target;
            //V2 public int Armor = 5;

            protected override void OnStart()
            {
                if (Health == 42) Started++;
            }
        }

        public static class Make
        {
            public static void Guards(GameWorld world, int count)
            {
                var first = world.Spawn();
                for (var index = 0; index < count; index++)
                    (index == 0 ? first : world.Spawn()).AddScript(new Guard { Health = 42, Speed = 2.5f, Motto = "go", Path = [new(0, 0), new(16, 0)], Target = first });
            }
        }
        """.Replace($"//V{version} ", ""));

    public static byte[] CompileLibrary() =>
        Build("Lib", "namespace Lib; public static class Numbers { public static int Twice(int value) => value * 2; }");

    public static byte[] CompileUser(byte[] library) => Build("Uses", """
        using Fluxion.Core.Scripting;
        namespace Uses;
        public sealed class Doubler : Script
        {
            public int Value = 1;
            protected override void OnUpdate(float delta) => Value = Lib.Numbers.Twice(Value);
        }
        """, MetadataReference.CreateFromImage(library));

    private static byte[] Build(string name, string source, params MetadataReference[] more)
    {
        var parsing = new CSharpParseOptions(LanguageVersion.Preview);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source, parsing, path: name + ".cs")], [.. references, .. more],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
        var generators = new IIncrementalGenerator[] { new ScriptGenerator(), new SceneGenerator(), new SystemGenerator(), new ComponentGenerator() };
        CSharpGeneratorDriver.Create(generators.Select(GeneratorExtensions.AsSourceGenerator), parseOptions: parsing)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
        using var image = new MemoryStream();
        var emitted = generated.Emit(image);
        if (!emitted.Success)
            throw new Exception(string.Join("\n", emitted.Diagnostics.Where(problem => problem.Severity == DiagnosticSeverity.Error)));
        return image.ToArray();
    }

    /// <summary>Two guards, one the other's partner, and a third entity with an <c>Old</c> script, made by the older
    /// code here so no local of the tests holds an object of it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static (Entity Guard, Entity Partner, Entity Older, (int Frames, int Heard, int Connected) Ran) SetUp(GameWorld world, ScriptingHost scripting, ulong module)
    {
        var code = scripting.CSharp.CodeOf(module)!.Assembly;
        var make = code.GetType("Game.Poke")!.GetMethod("Make")!;
        var partner = world.Spawn();
        var partnerScript = (Script)make.Invoke(null, [partner, null])!;
        var guard = world.Spawn();
        make.Invoke(null, [guard, partnerScript]);
        var older = world.Spawn();
        older.AddScript(ScriptTypes.Find("Game.Old")!);
        world.AddSystem((GameSystem)Activator.CreateInstance(code.GetType("Game.Counter")!)!);
        _older = new WeakReference(AssemblyLoadContext.GetLoadContext(code));
        for (var frame = 0; frame < 3; frame++) world.Step();
        Hit(guard, 2);
        world.Step();
        var script = guard.Scripts[0];
        return (guard, partner, older, (Read<int>(script, "_frames"), Read<int>(script, "Heard"), Read<int>(script, "Connected")));
    }

    private static WeakReference? _older;

    public static void Hit(Entity entity, int damage) =>
        entity.Scripts[0].GetType().Assembly.GetType("Game.Poke")!.GetMethod("Hit")!.Invoke(null, [entity, damage]);

    /// <summary>Whether the first version's context is gone, after a few collections.</summary>
    public static bool Collected()
    {
        for (var round = 0; round < 10 && _older!.IsAlive; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !_older!.IsAlive;
    }

    public static T? Read<T>(object owner, string field)
    {
        for (var type = owner.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } found)
                return (T?)found.GetValue(owner);
        throw new MissingFieldException(owner.GetType().Name, field);
    }
}
