// SPDX-License-Identifier: MIT OR Apache-2.0
// Hot reload on the scripting core's host: two versions of a small game,
// compiled here with the engine's generators, loaded as a module of the C#
// runtime and reloaded while its world runs. The scripts, a system and a
// component go on with the newer code, their fields kept; a build that fails
// leaves the older code running, with its errors said where they are; the
// older code's context is collected. The engine's scripting API, as its
// assemblies and the game's describe it, read by the graph and called through
// the scripting core. Graphs on entities, run by the graph VM: their hooks,
// their entity's messages, their waits, a reload and an error at its node.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Generators;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Ecs.Generators;
using Fluxion.Graph.Compiler;
using Fluxion.Id;
using Fluxion.Reflect;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;
using Fluxion.ScriptingPlugin.Tests;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Diagnostic = Fluxion.Scripting.Diagnostic;
using Timer = Fluxion.Core.Time.Timer;

const float FrameSeconds = 1f / 60;
const double WarmUpSeconds = 1;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

if (args is ["components"])
{
    ComponentRun.Run(Check);
    return;
}
if (args is ["timelines"])
{
    TimelineRun.Run(Check);
    return;
}
if (args is ["taken"])
{
    TakenRun.Run(Check);
    Console.WriteLine($"{checks} checks of newer code in a running game passed");
    return;
}
if (args is ["assets"])
{
    AssetRun.Run(Check);
    return;
}
if (args is ["api"])
{
    ApiRun.Run(Check);
    Console.WriteLine($"{checks} checks of what a graph may do with a game's code passed");
    return;
}
if (args is ["bench", "graph"])
{
    GraphBench();
    return;
}
if (args is ["bench", "api"])
{
    ApiBench();
    return;
}
if (args is ["bench"])
{
    // The benches of code that has warmed up first: once a bench has compiled code in the process, the JIT keeps
    // putting off making what runs after it faster, and a call measured then costs nine times its own.
    ApiBench();
    GraphBench();
    SaveBench();
    ReloadBench();
    return;
}
Reloads();
BuildsRead();
UsedCodeReloadsWithItsUser();
ClosedElsewhere();
ApiDescribed();
ApiCalled();
GameApiReloads();
ApiRun.Run(Check);
ConnectionsReload();
ReloadsWhileASceneOpens();
ConnectionsSaid();
GraphsRun();
GraphFilesReload();
PluginsReload();
ComponentRun.Run(Check);
TimelineRun.Run(Check);
InAProgramOfItsOwn("taken");
Console.WriteLine($"Fluxion.ScriptingPlugin: {checks} checks passed");
return;

// What it loads as a program has it from its beginning stays loaded.
void InAProgramOfItsOwn(string run)
{
    using var program = System.Diagnostics.Process.Start(Environment.ProcessPath!, run);
    program.WaitForExit();
    Check(program.ExitCode == 0, $"the run \"{run}\" ends well");
}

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
    Check(Game.Read<int>(script, "Reloads") == 1, "and its OnReloaded ran once, OnStart not again");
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
    Check(Game.Read<int>(counter, "Reloads") == 1, "and was told it was reloaded");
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
        C:\Meadow\Directory.Build.props : error : The engine is not there. [C:\Meadow\Game\Game.csproj]
        """;
    var failed = ProjectBuild.Read(@"C:\Meadow\Game\Game.csproj", Output, succeeded: false);
    Check(!failed.Succeeded && failed.Diagnostics.Count == 4, "a failed build: each diagnostic once");
    Check(failed.Diagnostics[0] is { Severity: Severity.Error, File: @"C:\Meadow\Game\Guard.cs", Line: 12, Column: 9, Code: 103 }
          && failed.Diagnostics[0].Message == "CS0103: The name 'Helth' does not exist in the current context", "an error with its file, line, column and code");
    Check(failed.Diagnostics[1] is { Severity: Severity.Warning, Line: 3, Column: 1, Code: 4 }, "a warning, its span's start");
    Check(failed.Diagnostics[2] is { Severity: Severity.Error, File: @"C:\Meadow\Plugins\Plugins.csproj", Line: 0, Code: 4025 }, "an error of no line");
    Check(failed.Diagnostics[3] is { Severity: Severity.Error, File: @"C:\Meadow\Directory.Build.props", Message: "The engine is not there.", Code: 0 }, "an error of no code, as a check in a project file gives");
    Check(ProjectBuild.Read(@"C:\Meadow\Game\Game.csproj", "  Restoring\nOut of memory\n\n", succeeded: false).Diagnostics is [{ Severity: Severity.Error } unsaid] && unsaid.Message.EndsWith("Out of memory"), "a build that says no error: what it said last");
    const string Both = """
          Plugins -> C:\Meadow\Plugins\bin\Debug\net10.0\Meadow.Plugins.dll
          Game -> C:\Meadow\Game\bin\Debug\net10.0\Meadow.dll
        """;
    var succeeded = ProjectBuild.Read(@"C:\Meadow\Game\Game.csproj", Both, succeeded: true);
    Check(succeeded.AssemblyPath == @"C:\Meadow\Game\bin\Debug\net10.0\Meadow.dll" && succeeded.Diagnostics.Count == 0, "the assembly the project built, not one it used");
    Check(ProjectBuild.Read(@"C:\Meadow\Plugins\Plugins.csproj", Both, succeeded: true).AssemblyPath == @"C:\Meadow\Plugins\bin\Debug\net10.0\Meadow.Plugins.dll",
          "and the one it used, for its own project");
    Check(!ProjectBuild.Read(@"C:\Meadow\Other\Other.csproj", Both, succeeded: true).Succeeded, "none for a project the build says nothing of");
}

// A project another uses, reloaded: the one using it is built again against it, and both are swapped in one reload.
void UsedCodeReloadsWithItsUser()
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
    var newer = Game.CompileLibrary(factor: 3);
    Check(scripting.Host.Reload(lib, newer) == ScriptingStatus.LoadFailed
          && scripting.Host.Diagnostics(lib).Single().Message.Contains("did not build against its newer code"),
          "a project another uses is not reloaded without that one built against it");
    var usesPath = Path.GetFullPath("Uses/Uses.csproj");
    scripting.CSharp.Built(new ProjectBuildResult(usesPath, [], Game.CompileUser(newer, extra: true), null));
    var olderUser = scripting.CSharp.CodeOf(user)!.Assembly;
    Check(scripting.Host.Reload(lib, newer) == ScriptingStatus.Ok, "with it, both reload as one");
    var userCode = scripting.CSharp.CodeOf(user)!;
    Check(userCode.Assembly != olderUser && scripting.Host.Version(user) == 1 && userCode.Assembly.GetType("Uses.Extra") is not null,
          "the user's module takes its newer code in place");
    Check(userCode.Assembly.GetCustomAttributes(typeof(BuiltAgainstAttribute), false).Cast<BuiltAgainstAttribute>().Any(against => against.Assembly == "Lib"),
          "checked against the newer library's scripting API it was built against, not the older one's");
    Check(entity.Scripts[0].GetType().Assembly == userCode.Assembly && Game.Read<int>(entity.Scripts[0], "Value") == 4,
          "its script is the newer code's, its value kept");
    world.Step();
    Check(Game.Read<int>(entity.Scripts[0], "Value") == 12, "and calls the library's newer code");
}

// A generic script of one project closed with a type of another that uses it: the user's code writes its table, with
// what the script's own project says it saves.
void ClosedElsewhere()
{
    using var scripting = new ScriptingHost();
    var shelf = Game.CompileShelf();
    Check(scripting.Host.Load(Path.GetFullPath("Shelf/Shelf.csproj"), shelf, out _) == ScriptingStatus.Ok, "a project with a generic script loads");
    Check(scripting.Host.Load(Path.GetFullPath("Store/Store.csproj"), Game.CompileStore(shelf), out var store) == ScriptingStatus.Ok,
          "and one closing it");
    var type = ScriptTypes.Find("Shelf.Holder<Store.Coin>")!;
    Check(type is { CanCreate: true, Hooks: ScriptHooks.Update } && type.Type.GenericTypeArguments[0] == scripting.CSharp.CodeOf(store)!.Assembly.GetType("Store.Coin")
          && type.Fields.Select(field => field.Name).SequenceEqual(["Item", "count", "Label"]),
          "the closed type has a table: its hook, a field, one saved under another name, a property, but not one never saved");
    byte[] saved;
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.CSharp.Attach(world);
        var holder = world.Spawn().AddScript(type);
        type.Fields[0].SetValue(holder, Enum.Parse(type.Fields[0].ValueType, "Gold"));
        type.Fields[1].SetValue(holder, 3);
        type.Fields[2].SetValue(holder, "till");
        saved = Scene.Save(world);
    }
    var text = Encoding.UTF8.GetString(saved);
    Check(text.Contains("\"Shelf.Holder<Store.Coin>\"") && text.Contains("\"count\"") && !text.Contains("\"Seen\""),
          "a scene writes it by the name its user's code gives it: " + text);
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.CSharp.Attach(world);
        var holder = Scene.Load(world, saved)[0].Scripts[0];
        Check(holder.GetType() == type.Type && type.Fields.Select(field => field.GetValue(holder)?.ToString()).SequenceEqual(["Gold", "3", "till"]),
              "and reads it back, its fields as they were");
    }
}

// The engine's part of the API, as the graph compiler reads the core's description of it.
void ApiDescribed()
{
    using var scripting = new ScriptingHost();
    var described = ApiDescription.Parse(scripting.Api.Describe());
    var entity = described.Classes["Entity"];
    Check(described.Function("Entity.SetParent") is { Pure: false } setParent && setParent.Params[^1] == new ParamInfo("parent", described.Handle)
          && setParent.Doc.StartsWith("Hangs it from parent"), "an entity's method, which takes an entity by its handle, with its doc");
    Check(described.Function("Entity.IsAlive") is { Pure: true, Result: "bool" } && entity.Methods.All(method => method.Name != "Entity.Get"),
          "a property's getter is pure; a generic method is left out");
    Check(described.Function("GameWorld.FindByName") is { Params: [{ Name: "name", Type: "ReflectStr" }] } find && find.Result == described.Handle,
          "a member of the world in use is a function, text given as the core's string");
    var timer = described.Types["Timer"];
    var sample = new Timer();
    Check(described.Classes["Timer"].Type == "Timer" && timer.Fields.Count == 7 && timer.Size == Unsafe.SizeOf<Timer>()
          && timer.Fields.Single(field => field.Name == "TimeLeft").Offset == (int)Unsafe.ByteOffset(ref Unsafe.As<Timer, byte>(ref sample), ref Unsafe.As<float, byte>(ref sample.TimeLeft)),
          "a component is a record of its fields where they are, and a class of its methods");
    Check(described.Types["TimerClock"].Kind == Fluxion.Graph.Compiler.TypeKind.Enum && timer.Fields.Single(field => field.Name == "Clock").Type == "TimerClock",
          "an enum a field holds");
    Check(described.Function("Timer.IsStopped") is { Pure: true } && described.Events.ContainsKey("Timer.Timeout"), "a component's method, and a message");
    Check(described.Hooks["OnUpdate"].Params is [{ Name: "delta", Type: "float" }]
          && described.Hooks["OnInput"] is { Params: [{ Name: "input", Type: "ScriptInput" }], Result: "bool" }
          && described.Types["ScriptInput"].Fields.Any(field => field.Name == "Key" && field.Type == "Key"),
          "the hooks, the input's as the record a script of another language holds, giving whether it took it");
    Check(scripting.Api.Fingerprint != 0 && scripting.Api.Fingerprint == new ScriptingHost().Api.Fingerprint, "a fingerprint, the same for the same API");
}

// The engine's calls through the scripting core, while a world steps.
unsafe void ApiCalled()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    var api = scripting.Api;
    var door = world.Spawn(new Timer());
    door.Name = "Door";
    var plain = world.Spawn();
    var ran = false;
    world.AddSystem(new Probe(() =>
    {
        var name = "Door"u8.ToArray();
        fixed (byte* text = name)
        {
            var given = new ReflectStr(text, (nuint)name.Length);
            ulong found = 0;
            void** findArgs = stackalloc void*[] { &given };
            Check(api.Call(api.Function("GameWorld.FindByName"), findArgs, &found) == ScriptingStatus.Ok && found == door.Id.Value, "a function finds an entity by its name");
        }
        var handle = door.Id.Value;
        var seconds = 2.5f;
        void** startArgs = stackalloc void*[] { &handle, &seconds };
        Check(api.Call(api.Function("Timer.Start"), startArgs, null) == ScriptingStatus.Ok && door.Get<Timer>().Value.WaitTime == 2.5f,
              "a component's method changes it in place");
        Check(api.GetComponent(api.Component("Timer"), handle) == Unsafe.AsPointer(ref door.Get<Timer>().Value)
              && api.GetComponent(api.Component("Timer"), plain.Id.Value) == null, "a component reached on an entity's handle, in its storage");
        var none = plain.Id.Value;
        void** stopArgs = stackalloc void*[] { &none };
        Check(api.Call(api.Function("Timer.Stop"), stopArgs, null) == ScriptingStatus.Raised && FluxionScripting.TakeError()!.Value.Message.Contains("has no Timer"),
              "what a call throws is raised to its caller");
        ran = true;
    }));
    world.Step();
    Check(ran, "the calls ran while the world stepped");
}

// A game's own part of the API: registered when its code loads, its calls the newer code's after a reload that keeps
// the API, refused after one that changes it; and code built against another engine refused.
unsafe void GameApiReloads()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    var api = scripting.Api;
    var project = Path.GetFullPath("Doors/Doors.csproj");
    Check(scripting.Host.Load(project, Game.CompileDoors(2), out var module) == ScriptingStatus.Ok, "a game with an API loads");
    var twice = api.Function("Doors.Twice");
    float Called(uint function)
    {
        float speed = 3, result = 0;
        void** args = stackalloc void*[] { &speed };
        return api.Call(function, args, &result) == ScriptingStatus.Ok ? result : -1;
    }
    Check(twice != FluxionScripting.None && Called(twice) == 6 && api.Component("Door") != FluxionScripting.None
          && ApiDescription.Parse(api.Describe()).Types["Door"].Fields.Count == 2, "its function and component are in the API");
    var same = api.Function("Doors.Same");
    var described = ApiDescription.Parse(api.Describe());
    Check(same != FluxionScripting.None && described.Types["Uuid"].Fields.Select(field => field.Name).SequenceEqual(["A", "B"]),
          "a function taking and giving a UUID is in it, the UUID a record of its halves");
    var id = Uuid.Random();
    var back = default(Uuid);
    void** given = stackalloc void*[] { &id };
    Check(api.Call(same, given, &back) == ScriptingStatus.Ok && back == id, "and hands it on as it is");
    fixed (byte* word = "héllo"u8)
    {
        var text = new ApiText(word, 6);
        var letters = 0;
        void** worded = stackalloc void*[] { &text };
        Check(api.Call(api.Function("Doors.Letters"), worded, &letters) == ScriptingStatus.Ok && letters == 5, $"text given as characters, decoded with no string made: {letters}");
    }
    Check(scripting.Host.Reload(module, Game.CompileDoors(3)) == ScriptingStatus.Ok && Called(twice) == 9, "a reload keeping the API calls the newer code");

    // A graph linked to the game's part, which follows it as it changes.
    scripting.Graphs.Attach(world);
    var speeder = scripting.Graphs.Load("res://speeder.fxgraph", GraphGame.Speeder());
    var runner = world.Spawn().AddGraph(speeder);
    float Fast() => *(float*)runner.Instance!.Variable("fast")!.Value.Address;
    world.Step();
    Check(Fast() == 9, $"a graph calls the game's function: {Fast()}");

    var hinge = api.Class("Hinge");
    Check(scripting.Host.Reload(module, Game.CompileDoors(3, more: true)) == ScriptingStatus.Ok && Called(twice) == 9
          && Called(api.Function("Doors.Thrice")) == 9, "a reload adding to the API keeps what it had and adds the rest");
    ulong held = 1;
    float swung = 0;
    void** holder = stackalloc void*[] { &held };
    Check(api.Class("Hinge") == hinge && api.Method(hinge, "Swing") is var swing && swing != FluxionScripting.None
          && api.Call(swing, holder, &swung) == ScriptingStatus.Ok && swung == 45, "a method new to a class the API has, added to it");
    float CalledBy(uint function, float by)
    {
        float speed = 3, result = 0;
        void** args = stackalloc void*[] { &speed, &by };
        return api.Call(function, args, &result) == ScriptingStatus.Ok ? result : -1;
    }
    Check(scripting.Host.Reload(module, Game.CompileDoors(3, by: true)) == ScriptingStatus.Ok && api.Function("Doors.Twice") == twice
          && CalledBy(twice, 4) == 13 && api.Describe().Contains("\"name\":\"by\",\"type\":\"float\",\"optional\":true,\"default\":2"),
          "one changing a function's signature replaces it in place, its default described");
    world.Step();
    Check(Fast() == 7, $"and the graph, linked again, calls it as it is now with the default it leaves out: {Fast()}");
    Check(api.Function("Doors.Thrice") is var thrice && Called(thrice) == -1 && FluxionScripting.TakeError()!.Value.Message.Contains("run the game again"),
          "what it no longer has is refused");
    var knocked = api.Event("Knocked");
    var pushed = api.Hook("OnPushed");
    Check(api.EventPayload(knocked).Size == 8 && api.HookType(pushed).Param(0).Type.Size == 8, "a message and a hook of the game's record");
    Check(scripting.Host.Reload(module, Game.CompileDoors(3, by: true, wide: true)) == ScriptingStatus.Ok && CalledBy(twice, 4) == 13
          && ApiDescription.Parse(api.Describe()).Types["Door"].Fields.Count == 3 && api.Component("Door") != FluxionScripting.None,
          "one laying a type out otherwise defines it again, and keeps what does not hold it");
    Check(api.Event("Knocked") == knocked && api.EventPayload(knocked).Size == 12 && api.Hook("OnPushed") == pushed && api.HookType(pushed).Param(0).Type.Size == 12,
          "a message holding it and a hook taking it are given again in place, as they are now");
    world.Step();
    Check(Fast() == 7, $"and the graph, linked again, still runs: {Fast()}");
    Check(scripting.Host.Load(Path.GetFullPath("Stale/Stale.csproj"), Game.CompileStale(), out var stale) == ScriptingStatus.LoadFailed
          && scripting.Host.Diagnostics(stale).Single().Message.Contains("built against another Fluxion.Core"), "code built against another engine is refused");
}

/// What is wrong with a message is loud where a script says that scenes hear it, and quiet where it only has a message.
void ConnectionsSaid()
{
    string[] SaidOf(string messages, string sends = "") => Game.SaidOfConnections($$"""
        using Fluxion.Core.Messages; using Fluxion.Core.Scripting; using Fluxion.Core.World;
        namespace Said;
        {{sends}} public sealed class Counter : Script { {{messages}} }
        [Message] internal readonly record struct Hidden(int Count);
        """);
    var own = SaidOf("[Message] private readonly record struct Ticked(int Count); [Message] internal readonly record struct Told(int Count);");
    Check(own.Length == 0, "a message a script keeps to itself is its own affair: " + string.Join("; ", own));
    var generic = SaidOf("[Message] public readonly record struct Took<T>(int Count);");
    Check(generic is [var quiet] && quiet.StartsWith("Info FXCORE010"), "a public one no scene can hear is told of and stops no build: " + string.Join("; ", generic));
    var sent = SaidOf("", "[Sends(typeof(Hidden))]");
    Check(sent is [var loud] && loud.StartsWith("Warning FXCORE010"), "one it says it sends to scenes is warned about: " + string.Join("; ", sent));
}

// The reload bench: the script 10,000 entities hold, of five fields a scene gives, reloaded with the newer code built.
unsafe void GraphsRun()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    world.AddSystem(new FrameTimers());
    scripting.Graphs.Attach(world);
    var blinkerAsset = new AssetId(Uuid.FromUInt128(0x51));
    var blinker = scripting.Graphs.Load("res://blinker.fxgraph", GraphGame.Blinker(1), blinkerAsset);
    Check(blinker.HasCode && scripting.Host.Diagnostics(blinker.Module).Length == 0,
          "a graph compiles against the engine's API and loads: " + string.Join("; ", scripting.Host.Diagnostics(blinker.Module).Select(said => said.Message)));
    Check(scripting.Graphs.Load("res://blinker.fxgraph", "") == blinker, "and is given again by its path");

    var lamp = world.Spawn(new Timer());
    var script = lamp.AddGraph(blinker);
    int Int(GraphScript on, string name) => *(int*)on.Instance!.Variable(name)!.Value.Address;
    float Float(GraphScript on, string name) => *(float*)on.Instance!.Variable(name)!.Value.Address;
    const int Frames = 75;
    for (var frame = 0; frame < Frames; frame++) world.Step();
    var ticks = Int(script, "ticks");
    Check(ticks is >= Frames - 1 and <= Frames && MathF.Abs(Float(script, "elapsed") - ticks * FrameSeconds) < 1e-3f,
          $"its OnUpdate ran each frame with the frame's delta: {ticks} frames, {Float(script, "elapsed")} s");
    Check(Int(script, "heard") == 2, $"the timer its OnStart started on its entity was heard twice: {Int(script, "heard")}");
    Check(*(bool*)script.Instance!.Variable("waited")!.Value.Address, "its second's wait went on");

    var heard = Int(script, "heard");
    world.Spawn(new Timer { WaitTime = 0.05f, Autostart = true });
    for (var frame = 0; frame < 10; frame++) world.Step();
    Check(Int(script, "heard") == heard, "another entity's timeouts are not its own");

    ticks = Int(script, "ticks");
    Check(scripting.Graphs.Reload(blinker, GraphGame.Blinker(2)), "a changed graph reloads");
    world.Step();
    Check(Int(script, "ticks") == ticks + 2 && Int(script, "extra") == 7 && Int(script, "heard") == heard,
          "the newer code runs on the variables kept, a new one at its default");
    for (var frame = 0; frame < 30; frame++) world.Step();
    Check(Int(script, "heard") == heard + 1, $"its handler hears on after the reload: {Int(script, "heard") - heard}");

    var broken = scripting.Graphs.Load("res://broken.fxgraph", "{ no graph");
    Check(!broken.HasCode && scripting.Host.Diagnostics(broken.Module).Any(said => said.Message.Contains("not a graph's file")),
          "a graph that does not compile is loaded with no code, saying why");
    var mended = world.Spawn(new Timer()).AddGraph(broken);
    world.Step();
    Check(scripting.Graphs.Reload(broken, GraphGame.Blinker(1)) && broken.HasCode, "and a reload mends it");
    world.Step();
    Check(Int(mended, "ticks") == 1, "a script on it runs the mended code from the next frame");

    var divider = scripting.Graphs.Load("res://divider.fxgraph", GraphGame.Divider(out var divide));
    world.Spawn().AddGraph(divider);
    ticks = Int(script, "ticks");
    world.Step();
    Check(scripting.Host.Diagnostics(divider.Module).Any(said => said.Line == divide && said.Severity == Severity.Error)
          && Int(script, "ticks") == ticks + 2, "a division by nought is said at its node, and the other graphs run on");

    *(int*)script.Instance!.Variable("ticks")!.Value.Address = 42;
    var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = lamp.Id }));
    Check(saved.Contains($"\"graph\": \"{AssetId.Scheme}{blinkerAsset.Uuid}\"") && saved.Contains("\"ticks\": 42") && !saved.Contains("\"elapsed\"") && !saved.Contains("\"heard\""),
          "a scene holds a graph by its asset, with the exported variables that differ from the graph's: " + saved);
    using (var again = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(again);
        var read = Scene.Load(again, Encoding.UTF8.GetBytes(saved));
        var lampAgain = read.Single();
        again.Step();
        var readScript = (GraphScript)lampAgain.Scripts[0];
        Check(readScript.Graph == blinker && Int(readScript, "ticks") == 44, $"and gives it back before it starts: {Int(readScript, "ticks")}");
    }

    // A handle naming an entity is kept by the entity's UUID and found again among the entities read; another object's
    // handle means nothing in another run, and is not kept.
    var pointer = scripting.Graphs.Load("res://pointer.fxgraph", GraphGame.Pointer(scripting.Graphs.Api.Handle), new AssetId(Uuid.FromUInt128(0x52)));
    var holder = world.Spawn();
    var aimed = world.Spawn();
    aimed.SetParent(holder);
    var pointing = holder.AddGraph(pointer);
    world.Step();
    ulong* Handle(GraphScript graph, string name) => (ulong*)graph.Instance!.Variable(name)!.Value.Address;
    *Handle(pointing, "target") = aimed.Id.Value;
    *Handle(pointing, "action") = world.Input.Actions.Find("ui_cancel")!.Handle;
    var pointed = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = holder.Id }));
    Check(pointer.HasCode && pointed.Contains($"\"target\": \"{aimed.Uuid}\"") && !pointed.Contains("\"action\""),
          "a scene keeps a graph's entity handle by the entity's UUID, and no other object's: " + pointed);
    using (var again = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(again);
        var holderAgain = Scene.Load(again, Encoding.UTF8.GetBytes(pointed)).Single();
        again.Step();
        var readPointer = (GraphScript)holderAgain.Scripts[0];
        Check(*Handle(readPointer, "target") == holderAgain.Children[0].Id.Value && *Handle(readPointer, "action") == 0,
              $"and gives it back as the entity read from it: {*Handle(readPointer, "target")}");
        var resaved = Encoding.UTF8.GetString(Scene.Save(again, new SceneSaveOptions { Root = holderAgain.Id }));
        Check(resaved.Contains($"\"target\": \"{holderAgain.Children[0].Uuid}\""), "and keeps it again");
    }
    holder.Despawn();

    // Text variables: kept when they differ from the graph's, read back as text though one looks like a UUID.
    var namer = scripting.Graphs.Load("res://namer.fxgraph", GraphGame.Namer(scripting.Graphs.Api.Types.Values.First(type => type.Kind == Fluxion.Graph.Compiler.TypeKind.String).Name), new AssetId(Uuid.FromUInt128(0x53)));
    var lampNamed = world.Spawn();
    lampNamed.Name = "Lamp";
    var naming = lampNamed.AddGraph(namer);
    world.Step();
    string Said(GraphScript graph, string name) => ((ReflectStr*)graph.Instance!.Variable(name)!.Value.Address)->ToString();
    Check(namer.HasCode && Said(naming, "title") == "plain" && Said(naming, "called") == "Lamp",
          "a graph keeps text in its variables: " + string.Join("; ", scripting.Host.Diagnostics(namer.Module).Select(said => said.Message)));
    var looksLikeUuid = Uuid.FromUInt128(0x1234).ToString();
    var code = Encoding.UTF8.GetBytes(looksLikeUuid);
    fixed (byte* bytes = code)
    {
        var given = new ReflectStr(bytes, (nuint)code.Length);
        naming.Instance!.Set("code", &given);
    }
    var namedScene = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = lampNamed.Id }));
    Check(namedScene.Contains("\"called\": \"Lamp\"") && namedScene.Contains($"\"code\": \"{looksLikeUuid}\"") && !namedScene.Contains("\"title\""),
          "a scene keeps the text that differs from the graph's: " + namedScene);
    using (var again = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(again);
        var lampAgain = Scene.Load(again, Encoding.UTF8.GetBytes(namedScene.Replace("\"called\": \"Lamp\"", "\"title\": \"fancy\", \"called\": \"Lamp\""))).Single();
        var notStarted = Encoding.UTF8.GetString(Scene.Save(again, new SceneSaveOptions { Root = lampAgain.Id }));
        Check(notStarted.Contains($"\"code\": \"{looksLikeUuid}\"") && notStarted.Contains("\"title\": \"fancy\""), "and writes it as it read it before it starts: " + notStarted);
        again.Step();
        var readNamer = (GraphScript)lampAgain.Scripts[0];
        Check(Said(readNamer, "title") == "fancy" && Said(readNamer, "code") == looksLikeUuid && Said(readNamer, "called") == "Lamp",
              $"and gives it back as text: {Said(readNamer, "title")} {Said(readNamer, "code")}");
    }
    lampNamed.Despawn();

    var presser = scripting.Graphs.Load("res://presser.fxgraph", GraphGame.Presser(scripting.Graphs.Api.Handle));
    Check(presser.HasCode, "a graph calls the input and the time in use, and an object it holds by handle: "
          + string.Join("; ", scripting.Host.Diagnostics(presser.Module).Select(said => said.Message)));
    var pressing = world.Spawn().AddGraph(presser);
    world.Step();
    Check(scripting.Host.Diagnostics(presser.Module).Any(said => said.Message.Contains("no input action is given")),
          "a call on a handle of nothing is said: " + string.Join("; ", scripting.Host.Diagnostics(presser.Module).Select(said => said.Message)));
    var accept = world.Input.Actions.Find("ui_accept")!;
    *(ulong*)pressing.Instance!.Variable("action")!.Value.Address = accept.Handle;
    world.Step();
    var frameRead = *(ulong*)pressing.Instance!.Variable("frame")!.Value.Address;
    Check(accept.IsDown && *(bool*)pressing.Instance!.Variable("down")!.Value.Address && frameRead == world.Time.Frame,
          $"it pressed the input action it holds, and read the frame in use: {frameRead} of {world.Time.Frame}");
    world.Input.Actions.Remove("ui_accept");
    world.Step();
    Check(scripting.Host.Diagnostics(presser.Module).Any(said => said.Message.Contains("taken out")), "and a call on one taken out is said");
    pressing.Remove();

    var finder = scripting.Graphs.Load("res://finder.fxgraph", GraphGame.Finder("ui_cancel"));
    var finding = world.Spawn().AddGraph(finder);
    world.Step();
    Check(finder.HasCode && world.Input.Actions.Find("ui_cancel")!.IsDown && *(bool*)finding.Instance!.Variable("down")!.Value.Address,
          "a graph finds an input action by the text it gives: " + string.Join("; ", scripting.Host.Diagnostics(finder.Module).Select(said => said.Message)));
    finding.Remove();

    var asker = scripting.Graphs.Load("res://asker.fxgraph", GraphGame.Asker());
    var asking = world.Spawn().AddGraph(asker);
    int Asked(string name) => *(int*)asking.Instance!.Variable(name)!.Value.Address;
    world.Step();
    Randomness.Seed(7);
    int first = Randomness.Int(0, 1000), second = Randomness.Int(0, 1000);
    Check(asker.HasCode && Asked("first") == first && Asked("second") == second && first != second
          && *(bool*)asking.Instance!.Variable("pad")!.Value.Address == false && Asked("fingers") == 0,
          $"a graph draws random numbers from a seed as C# does, and asks the pads and the fingers: {Asked("first")}, {Asked("second")}; "
          + string.Join("; ", scripting.Host.Diagnostics(asker.Module).Select(said => said.Message)));
    asking.Remove();

    var taker = scripting.Graphs.Load("res://taker.fxgraph", GraphGame.Taker());
    var taking = world.Spawn().AddGraph(taker);
    int Taken(string name) => *(int*)taking.Instance!.Variable(name)!.Value.Address;
    world.Step();
    var space = new Fluxion.Platform.Event
    {
        Kind = Fluxion.Platform.EventKind.Key,
        Key = new Fluxion.Platform.KeyData { Key = Fluxion.Platform.Key.Space, VirtualKey = Fluxion.Platform.Key.Space, Action = Fluxion.Platform.KeyAction.Press },
    };
    world.Input.BeginFrame();
    world.Input.Apply(space);
    world.Step();
    Check(taker.HasCode && Taken("presses") == 1 && Taken("unhandled") == 0 && world.Input.Events[0].Handled,
          "a graph's OnInput hears a key as a record, and takes it by giving true: "
          + string.Join("; ", scripting.Host.Diagnostics(taker.Module).Select(said => said.Message)));
    world.Input.BeginFrame();
    world.Input.Apply(space with { Key = space.Key with { Action = Fluxion.Platform.KeyAction.Release } });
    world.Step();
    Check(Taken("presses") == 1 && Taken("unhandled") == 1 && !world.Input.Events[0].Handled, "and what it does not take its OnUnhandledInput hears");
    taking.Remove();

    script.Remove();
    world.Step();
    Check(script.Instance is null && !script.IsAttached, "taken off, its instance goes");
}

// The time from a saved change to the newer code loaded, in a development run of a new game: compiled in the process,
// and built by MSBuild as a file added or taken away is.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The bench runs on the JIT.")]
void SaveBench()
{
    const int Saves = 5;
    var engine = AppContext.BaseDirectory;
    while (!File.Exists(Path.Combine(engine, "Fluxion.props"))) engine = Path.GetDirectoryName(engine.TrimEnd(Path.DirectorySeparatorChar))!;
    var folder = Path.Combine(Path.GetTempPath(), "fluxion-save-bench");
    if (!File.Exists(Path.Combine(folder, Fluxion.Core.Project.ProjectFile.FileName))) Fluxion.Core.Project.ProjectTemplate.Create(folder, "Meadow", engine);
    const string Original = "namespace Meadow;\n";
    var marked = Path.Combine(folder, "Game", "Marked.cs");
    File.WriteAllText(marked, Original);
    using var run = DevelopmentRun.Start(folder);
    Check(run.Loaded, "a new game builds and loads in a development run");
    run.PrepareCompilers();
    double Save(int number, WatcherChangeTypes change)
    {
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        File.WriteAllText(marked, Original + $"public static class SaveMark {{ public const int Number = {number}; }}" + "\n");
        run.FileChanged(marked, change);
        run.BuildPending();
        run.LoadBuilt();
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        Check(run.Game?.GetType("Meadow.SaveMark")?.GetField("Number")?.GetRawConstantValue() is int loaded && loaded == number,
              $"save {number} runs the newer code");
        return took;
    }
    // A change to the plugins' code, which the game uses: the game is built again against it, and both reload as one.
    var tune = Path.Combine(folder, "Plugins", "Tune.cs");
    double SaveTune(int value, WatcherChangeTypes change)
    {
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        File.WriteAllText(tune, $"namespace Meadow.Plugins;\npublic static class Tune {{ public static int Value => {value}; }}\n");
        run.FileChanged(tune, change);
        run.BuildPending();
        run.LoadBuilt();
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        Check(run.Game?.GetType("Meadow.UsesTune")?.GetMethod("Read")?.Invoke(null, null) is int read && read == value,
              $"plugins save {value} runs in the game");
        return took;
    }
    try
    {
        var compiled = Enumerable.Range(1, Saves).Select(number => Save(number, WatcherChangeTypes.Changed)).Order().ToArray();
        var built = Save(Saves + 1, WatcherChangeTypes.Created);
        Console.WriteLine($"a saved change loaded, compiled in the process: {compiled[0],6:F0} ms best, {compiled[Saves / 2],6:F0} ms median");
        Console.WriteLine($"a saved change loaded, built by MSBuild:        {built,6:F0} ms");
        File.WriteAllText(marked, Original + "public static class UsesTune { public static int Read() => Meadow.Plugins.Tune.Value; }\n");
        run.FileChanged(marked, WatcherChangeTypes.Changed);
        var pluginsBuilt = SaveTune(1, WatcherChangeTypes.Created);
        var pluginsCompiled = Enumerable.Range(2, Saves).Select(value => SaveTune(value, WatcherChangeTypes.Changed)).Order().ToArray();
        Console.WriteLine($"a saved change to the plugins loaded with the game, compiled in the process: {pluginsCompiled[0],6:F0} ms best, {pluginsCompiled[Saves / 2],6:F0} ms median");
        Console.WriteLine($"a saved change to the plugins loaded with the game, built by MSBuild:        {pluginsBuilt,6:F0} ms");
    }
    finally
    {
        File.WriteAllText(marked, Original);
        if (File.Exists(tune)) File.Delete(tune);
    }
}

// What Code/Tools/Bench measures of a script's update, a field of its own moved each frame, done by a graph.
unsafe void GraphBench()
{
    const int Count = 10_000, Frames = 500, Runs = 5;
    static double Best(GameWorld world)
    {
        // Warmed up for a time rather than a number of frames: the runtime makes the code a frame runs fast only once
        // nothing new has been compiled for a while, and a short warm-up would measure part of it before.
        var warming = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(warming).TotalSeconds < WarmUpSeconds) world.Step();
        var best = double.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var frame = 0; frame < Frames; frame++) world.Step();
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Frames);
        }
        return best;
    }
    using var scripting = new ScriptingHost();
    double empty;
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(world);
        empty = Best(world);
    }
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(world);
        var mover = scripting.Graphs.Load("res://mover.fxgraph", GraphGame.Mover());
        var movers = new GraphScript[Count];
        for (var index = 0; index < Count; index++) movers[index] = world.Spawn().AddGraph(mover);
        var frame = Best(world);
        Console.WriteLine($"a graph's update, of {Count}:             {(frame - empty) / Count,8:F2} ns  ({*(float*)movers[^1].Instance!.Variable("x")!.Value.Address:F1} s)");

        // Where it goes: the host's call for each instance, the compiled entry called straight, every instance in one
        // host call, and an update that does nothing: the VM's own cost of a call.
        var idler = scripting.Graphs.Load("res://idler.fxgraph", GraphGame.Idler());
        var idlers = new GraphScript[Count];
        for (var index = 0; index < Count; index++) idlers[index] = world.Spawn().AddGraph(idler);
        world.Step();
        var update = scripting.Api.Hook(Graphs.UpdateHook);
        nint[] moving = [.. movers.Select(script => script.Instance!.Pointer)], idling = [.. idlers.Select(script => script.Instance!.Pointer)];
        var delta = FrameSeconds;
        void** args = stackalloc void*[] { &delta };
        var host = scripting.Host;
        Console.WriteLine($"  the host's hook call, each:            {Each(Way.HostCall, host, mover.Module, update, moving, args),8:F2} ns");
        Console.WriteLine($"  its entry called straight, each:       {Each(Way.Entry, host, mover.Module, update, moving, args),8:F2} ns");
        Console.WriteLine($"  every instance in one host call:       {Each(Way.AllAtOnce, host, mover.Module, update, moving, args),8:F2} ns");
        Console.WriteLine($"  an update doing nothing, its entry:    {Each(Way.Entry, host, idler.Module, update, idling, args),8:F2} ns");
        // What a call into native code costs before any work: with the switch of the GC's mode, and without it.
        var runtime = scripting.Graphs.Runtime;
        Console.WriteLine($"  a native call doing nothing:           {Native(runtime, switched: true),8:F2} ns");
        Console.WriteLine($"  the same without the GC's switch:      {Native(runtime, switched: false),8:F2} ns");
    }

    static double Native(Fluxion.Graph.GraphRuntime runtime, bool switched)
    {
        var best = double.MaxValue;
        var kept = 0;
        for (var run = -1; run < Runs; run++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var call = 0; call < Count; call++) kept += switched ? runtime.Tick(0) : runtime.Waiting;
            if (run >= 0) best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Count);
        }
        return best + kept;
    }

    static double Each(Way way, Fluxion.Scripting.ScriptHost host, ulong module, uint hook, nint[] instances, void** args)
    {
        var entry = host.Entry(module, Graphs.UpdateHook);
        var best = double.MaxValue;
        for (var run = -1; run < Runs; run++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var frame = 0; frame < Frames; frame++)
            {
                switch (way)
                {
                    case Way.HostCall:
                        foreach (var instance in instances) host.CallHook(module, hook, (void*)instance, args);
                        break;
                    case Way.Entry:
                        foreach (var instance in instances) entry.Call(entry.Context, (void*)instance, args, null);
                        break;
                    default:
                        host.CallHookAll(module, hook, instances, args);
                        break;
                }
            }
            // The first run warms up.
            if (run >= 0) best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Frames / instances.Length);
        }
        return best;
    }
}


// A graph given by its asset, its file saved again: what a development run reloads between two frames.
unsafe void GraphFilesReload()
{
    var folder = Path.Combine(Path.GetTempPath(), $"fluxion-graph-files-{Environment.ProcessId}");
    Directory.CreateDirectory(folder);
    try
    {
        var file = Path.Combine(folder, "door.fxgraph");
        File.WriteAllText(file, GraphGame.Blinker(1));
        var files = new Fluxion.Core.Files.GameFiles(folder, Path.Combine(folder, "user"));
        using var scripting = new ScriptingHost();
        using var world = new GameWorld(new FrameTime(FrameSeconds));
        scripting.Graphs.Attach(files);
        scripting.Graphs.Attach(world);
        var door = world.Spawn(new Timer()).AddGraph(scripting.Graphs.Load(files.Assets.EnsureId("res://door.fxgraph")));
        world.Step();
        var ticks = *(int*)door.Instance!.Variable("ticks")!.Value.Address;
        File.WriteAllText(file, GraphGame.Blinker(2));
        Check(scripting.Graphs.ReloadFile(file) && !scripting.Graphs.ReloadFile(Path.Combine(folder, "other.fxgraph")),
              "a graph's saved file reloads it, and a file of no graph's reloads nothing");
        world.Step();
        Check(*(int*)door.Instance!.Variable("ticks")!.Value.Address == ticks + 2, "and its newer code runs from the next frame");
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

// A plugin of the game's code reloaded in a running application: its service and settings section made again in the
// newer code with their fields kept and told so, and the system the newer code adds put into the world.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The tests run on the JIT.")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The tests run on the JIT.")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The tests run on the JIT.")]
// A scene's connections are found again by their names in the newer code: a method, a message and a constant. One whose
// method is gone is kept, does nothing, and calls again when a later build has it.
void ConnectionsReload()
{
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    scripting.CSharp.Attach(world);
    Check(scripting.Host.Load(Path.GetFullPath("Bells/Bells.csproj"), Game.CompileBells(1), out var module) == ScriptingStatus.Ok, "a game with a marked method loads");
    var older = Game.ContextOf(scripting, module);
    const string Row = """{ "on": "Rung", "call": "Bells.Bell.Ring", "with": { "times": { "from": "Times" }, "side": "Right" } }""";
    var bell = Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ { "name": "bell", "scripts": [ { "type": "Bells.Bell" } ], "connections": [ {{Row}} ] } ] }"""))[0];
    int Rung()
    {
        Game.Ring(scripting, module, bell, 3);
        world.Step();
        return Game.Read<int>(bell.Scripts[0], "Total");
    }
    world.Step();
    Check(Rung() == 31, "a message of the game's calls a method of the game's");
    Check(scripting.Host.Reload(module, Game.CompileBells(2)) == ScriptingStatus.Ok && Rung() == 31 + 302, $"the newer method is called after a reload: {Game.Read<int>(bell.Scripts[0], "Total")}");
    Check(Game.IsCollected(older), "and nothing of a connection holds the older code");
    Check(scripting.Host.Reload(module, Game.CompileBells(2, method: "Chime")) == ScriptingStatus.Ok && Rung() == 333, "a method that is gone is not called");
    Check(Encoding.UTF8.GetString(Scene.Save(world)).Contains(Row), "its row stays as it was written");
    Check(scripting.Host.Reload(module, Game.CompileBells(1)) == ScriptingStatus.Ok && Rung() == 333 + 31, "and calls again once it is back");
}

/// <summary>The game's code is loaded again while a scene of its scripts is half made.</summary>
void ReloadsWhileASceneOpens()
{
    const int Bells = 40;
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    scripting.CSharp.Attach(world);
    Check(scripting.Host.Load(Path.GetFullPath("Bells/Bells.csproj"), Game.CompileBells(1), out var module) == ScriptingStatus.Ok, "a game of bells loads");
    var many = string.Join(",", Enumerable.Repeat("""{ "scripts": [ { "type": "Bells.Bell" } ] }""", Bells));
    using var opening = Scene.Begin(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{many}} ] }"""));
    while (opening.Progress < 0.7f) opening.Continue(TimeSpan.Zero);
    Check(!opening.Finished && scripting.Host.Reload(module, Game.CompileBells(2)) == ScriptingStatus.Ok, "the newer code loads while the scene is on its way");
    opening.Continue(Timeout.InfiniteTimeSpan);
    var code = scripting.CSharp.CodeOf(module)!.Assembly;
    var older = opening.Roots.Count(bell => bell.Scripts[0].GetType().Assembly != code);
    Check(opening.Roots.Count == Bells && older == 0, $"every script is the newer code's: {older} of {opening.Roots.Count} are not");
}

void PluginsReload()
{
    var user = Path.Combine(Path.GetTempPath(), $"fluxion-plugins-reload-{Environment.ProcessId}");
    try
    {
        using var scripting = new ScriptingHost();
        scripting.Host.Load(Path.GetFullPath("Weather/Weather.csproj"), Game.CompileWeather(1), out var module);
        using var application = new Fluxion.Core.Application.GameApplication(new Fluxion.Core.Application.GameApplicationOptions { Backend = Fluxion.Platform.Backend.None, UserRoot = user, Plugins = ["Weather"] });
        scripting.CSharp.Attach(application);
        var stateType = scripting.CSharp.CodeOf(module)!.Assembly.GetType("Swap.Plugins.Weather.WeatherState", throwOnError: true)!;
        application.SetState((Fluxion.Core.Application.GameState)Activator.CreateInstance(stateType)!);
        object Of(string kind, string name)
        {
            var type = scripting.CSharp.CodeOf(module)!.Assembly.GetType("Swap.Plugins.Weather." + name)!;
            return typeof(Fluxion.Core.Plugins.PluginManager).GetMethod(kind)!.MakeGenericMethod(type).Invoke(application.Plugins, null)!;
        }
        for (var frame = 0; frame < 3; frame++) application.RunFrame();
        Check(Game.Read<int>(application.State!, "Inputs") == 3, "the original state's input runs each frame");
        Check(Game.Read<int>(Of("Service", "Forecast"), "Updates") == 3, "the game's plugin runs its service");
        var code = scripting.CSharp.CodeOf(module)!.Assembly;
        _ = code.GetType("Swap.Plugins.Weather.Knobs")!.GetField("Wind")!.GetValue(null);
        Check(Fluxion.Core.Configuration.CVars.Find("weather.wind")!.TrySetText("7", out _), "the game's setting is set");
        Directory.CreateDirectory(user);
        File.WriteAllText(Path.Combine(user, "soup.txt"), "soup");
        var older = Of("Service", "Forecast");
        older.GetType().GetMethod("Cook")!.Invoke(older, [application.Resources, "user://soup.txt"]);
        Check(older.GetType().GetMethod("Dish")!.Invoke(older, [application.Resources]) is { } soup && Game.Read<string>(soup, "Text") == "soup",
              "a resource of the game's own type loads");
        older.GetType().GetMethod("Stock")!.Invoke(older, null);
        Check(scripting.Host.Reload(module, Game.CompileWeather(2)) == ScriptingStatus.Ok, "the plugin's code reloads");
        var forecast = Of("Service", "Forecast");
        var settings = Of("Settings", "WeatherSettings");
        Check(Game.Read<int>(forecast, "Updates") == 3 && Game.Read<int>(forecast, "Reloads") == 1,
              "its service is the newer code's, its fields kept, and was told it was reloaded");
        Check(Game.Read<int>(settings, "Rain") == 3 && Game.Read<int>(settings, "Snow") == 4,
              "its settings section is the newer code's, with the field new to it");
        var newerCode = scripting.CSharp.CodeOf(module)!.Assembly;
        var wind = (Fluxion.Core.Configuration.CVar)newerCode.GetType("Swap.Plugins.Weather.Knobs")!.GetField("Wind")!.GetValue(null)!;
        Check(wind.ValueText == "7" && Fluxion.Core.Configuration.CVars.Find("weather.wind") == wind,
              "the newer code's setting of the same name takes the older one's place, and its value");
        Check(forecast.GetType().GetMethod("Dish")!.Invoke(forecast, [application.Resources]) is { } dish
              && dish.GetType().Assembly == newerCode && Game.Read<string>(dish, "Text") == "soup",
              "a resource of the game's own type is the newer code's, and the handle the service kept still names it");
        Check(forecast.GetType().GetMethod("Stocked")!.Invoke(forecast, null) is "True True first top named Height",
              "a set, one with a comparer of the game's, a queue, a stack, a dictionary with a comparer of .NET's, made again of the newer code's items, and a script field's description the newer code's");
        Check(AddedHandlers().Any(handler => handler.Method.DeclaringType!.Assembly == newerCode) && !AddedHandlers().Any(handler => handler.Method.DeclaringType!.Assembly == code),
              "a handler of an engine's static event calls the newer code");
        application.Console.Execute("rain");
        Check(application.Console.Lines.Last().Text == "rain 100", "the console's command runs the newer code");
        var ticks = Game.Read<int>(forecast, "Ticks");
        application.RunFrame();
        Check(Game.Read<int>(application.State!, "Inputs") == 103, "the input phase uses the reloaded state and keeps its counter");
        Check(Game.Read<int>(forecast, "Ticks") == ticks + 100, "and the frame's handler the newer service's");
        var world = application.State!.World;
        Check(world.Schedule.SystemsIn(Phase.Update).Any(system => system.GetType().Name == "Clouds" && Game.Read<int>(system, "Runs") == 1),
              "and the system the newer code adds runs in the world");
    }
    finally
    {
        if (Fluxion.Core.Configuration.CVars.Find("weather.wind") is { } wind) Fluxion.Core.Configuration.CVars.Unregister(wind);
        if (Directory.Exists(user)) Directory.Delete(user, recursive: true);
    }
    Check(!AddedHandlers().Any(handler => handler.Method.DeclaringType!.Namespace == "Swap.Plugins.Weather"), "and the newer code takes it off");
    static Delegate[] AddedHandlers() =>
        (typeof(ScriptApiParts).GetField(nameof(ScriptApiParts.Added), BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null) as Delegate)?.GetInvocationList() ?? [];
}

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
        // The older of the two has no Armor, and that is said.
        if (first != Count || scripting.Host.Diagnostics(module).Any(said => !said.Message.Contains("Armor"))) throw new Exception("a reload lost scripts or fields");
        // The first run warms up.
        if (run > 0) best = Math.Min(best, took);
    }
    Console.WriteLine($"a script reloaded, of {Count}:          {best,8:F0} ns each");
}

// What a call of the engine's API through the scripting core costs: a method on an entity's handle, and a component
// reached on it, each through the core's id, the plugin's slot and the generated call.
unsafe void ApiBench()
{
    const int Calls = 1_000_000;
    const int Runs = 12;
    using var scripting = new ScriptingHost();
    using var world = new GameWorld(new FrameTime(FrameSeconds));
    var api = scripting.Api;
    var door = world.Spawn(new Timer());
    world.AddSystem(new Probe(() =>
    {
        var handle = door.Id.Value;
        var alive = false;
        void** args = stackalloc void*[] { &handle };
        var isAlive = api.Function("Entity.IsAlive");
        var timer = api.Component("Timer");
        var generated = ScriptApiParts.Of("Fluxion.Core")!.Classes.Single(owner => owner.Name == "Entity").Methods.Single(method => method.Name == "IsAlive").Invoke;
        double bestCall = double.MaxValue, bestComponent = double.MaxValue, bestGenerated = double.MaxValue;
        for (var run = 0; run <= Runs; run++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var call = 0; call < Calls; call++) generated(new ApiArgs(args), new ApiResult(&alive));
            var alone = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Calls;
            began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var call = 0; call < Calls; call++) api.Call(isAlive, args, &alive);
            var called = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Calls;
            began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var call = 0; call < Calls; call++) api.GetComponent(timer, handle);
            var reached = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Calls;
            if (run == 0) continue;
            bestCall = Math.Min(bestCall, called);
            bestGenerated = Math.Min(bestGenerated, alone);
            bestComponent = Math.Min(bestComponent, reached);
        }
        Console.WriteLine($"an entity's method, its generated call alone: {bestGenerated,8:F1} ns");
        Console.WriteLine($"an entity's method called through the core: {bestCall,8:F1} ns");
        Console.WriteLine($"a component reached through the core:      {bestComponent,8:F1} ns");
    }));
    world.Step();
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
            public int Reloads;
            //V2 protected override void OnReloaded() => Reloads++;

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
            public int Runs, Reloads;
            //V2 protected override void OnReloaded() => Reloads++;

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

    /// <summary>A plugin of the game's with a service and a settings section, version 1 or 2: the second gives the
    /// settings a field more, tells its service it was reloaded, and adds a system.</summary>
    public static byte[] CompileWeather(int version) => Build("Weather", """
        using System.Collections.Generic;
        using Fluxion.Core.Commands;
        using Fluxion.Core.Configuration;
        using Fluxion.Core.Plugins;
        using Fluxion.Core.Project;
        using Fluxion.Core.Resources;
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;

        namespace Swap.Plugins.Weather;

        public sealed class WeatherState : Fluxion.Core.Application.GameState
        {
            public int Inputs;
            protected override void ProcessInput() => Inputs += VERSION;
        }

        [Plugin("Weather")]
        public sealed class WeatherPlugin : GamePlugin
        {
            public override void Start(PluginContext context)
            {
                var application = context.Application!;
                application.Resources.AddLoader(new RecipeLoader());
                application.FrameStarting += context.Service<Forecast>().Tick;
                application.Console.Add(new ConsoleCommand("rain", "Says how it rains", Rain));
                ScriptApiParts.Added += Heard;
            }

            public override void Stop() => ScriptApiParts.Added -= Heard;

            private static void Heard(ScriptApiPart part) { }

            private static void Rain(CommandConsole console, IReadOnlyList<string> arguments) => console.Print("rain VERSION");
        }

        public static class Knobs
        {
            public static readonly IntCVar Wind = new("weather.wind", 1, "How windy it is");
        }

        public sealed class Recipe
        {
            public string Text = "";
        }

        public sealed class RecipeLoader : ResourceLoader<Recipe, string>
        {
            protected override string Decode(byte[] bytes, string path) => System.Text.Encoding.UTF8.GetString(bytes);
            protected override Recipe Create(string decoded, string path) => new() { Text = decoded };
        }

        [ProjectSettings("weather")]
        public sealed class WeatherSettings
        {
            public int Rain = 3;
            //V2 public int Snow = 4;
        }

        public sealed class Forecast(WeatherSettings settings) : GameService
        {
            public WeatherSettings Settings { get; } = settings;
            public int Updates, Reloads, Ticks;
            public Handle<Recipe> Soup;
            protected override void Update() => Updates++;
            public void Tick() => Ticks += VERSION;
            public void Cook(ResourceManager resources, string path) => Soup = resources.Load<Recipe>(path);
            public Recipe? Dish(ResourceManager resources) => resources.Get(Soup);
            //V2 protected override void Reloaded() => Reloads++;
            public HashSet<Recipe> Tried = [];
            public HashSet<Recipe> ByText = new(new SameText());
            public Queue<Recipe> Next = new();
            public Stack<Recipe> Done = new();
            public Dictionary<string, Recipe> Named = new(System.StringComparer.OrdinalIgnoreCase);
            public ScriptField<Kite, int>? Line;

            public void Stock()
            {
                static Recipe Of(string text) => new() { Text = text };
                Tried.Add(Of("tried"));
                ByText.Add(Of("same"));
                Next.Enqueue(Of("first"));
                Next.Enqueue(Of("second"));
                Done.Push(Of("bottom"));
                Done.Push(Of("top"));
                Named["Soup"] = Of("named");
                Line = ScriptTypes.Of<Kite>().Field<int>("Height");
            }

            public string Stocked() => $"{Tried.Contains(System.Linq.Enumerable.Single(Tried))} {ByText.Contains(new Recipe { Text = "same" })} {Next.Peek().Text} {Done.Peek().Text} {Named["soup"].Text} {Line?.Member}";
        }

        public sealed class SameText : IEqualityComparer<Recipe>
        {
            public bool Equals(Recipe? one, Recipe? other) => one?.Text == other?.Text;
            public int GetHashCode(Recipe recipe) => recipe.Text.GetHashCode();
        }

        public sealed class Kite : Script
        {
            public int Height;
        }

        //V2 public sealed class Clouds : GameSystem { public int Runs; protected override void Update() => Runs++; }
        """.Replace($"//V{version} ", "").Replace("VERSION", version == 1 ? "1" : "100"));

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

    /// <summary>A library whose one function multiplies by <paramref name="factor"/>, with a scripting API whose shape
    /// another factor than 2 changes: what uses it is built against that API.</summary>
    public static byte[] CompileLibrary(int factor = 2) => Build("Lib", $$"""
        namespace Lib;
        public static class Numbers { public static int Twice(int value) => value * {{factor}}; }
        [Fluxion.Core.Scripting.ScriptApi]
        public static class Tools
        {
            public static int Factor() => {{factor}};
            {{(factor == 2 ? "" : "public static int More() => 1;")}}
        }
        """);

    /// <summary>A project using the library's function; <paramref name="extra"/> gives it a type more.</summary>
    public static byte[] CompileUser(byte[] library, bool extra = false) => Build("Uses", """
        using Fluxion.Core.Scripting;
        namespace Uses;
        public sealed class Doubler : Script
        {
            public int Value = 1;
            protected override void OnUpdate(float delta) => Value = Lib.Numbers.Twice(Value);
        }
        """ + (extra ? "public sealed class Extra { }" : ""), MetadataReference.CreateFromImage(library));

    /// <summary>A project with a generic script another may close, saving a field under another name, a property, whose
    /// backing field its assembly does not show, and not a field never saved, which its assembly does not tell.</summary>
    public static byte[] CompileShelf() => Build("Shelf", """
        using Fluxion.Core.Scripting;
        namespace Shelf;
        public class Holder<TItem> : Script
        {
            public TItem? Item;
            [Fluxion.Ecs.SavedAs("count")] public int Count;
            public string Label { get; set; } = "";
            [System.NonSerialized] public int Seen;
            protected override void OnUpdate(float delta) => Seen++;
        }
        """);

    /// <summary>A project closing the shelf's script with a type of its own.</summary>
    public static byte[] CompileStore(byte[] shelf) => Build("Store", """
        namespace Store;
        public enum Coin { Copper, Gold }
        public static class Till { public static Shelf.Holder<Coin> Make() => new(); }
        """, MetadataReference.CreateFromImage(shelf));

    /// <summary>The Doors game, with a component and a function of the scripting API, which multiplies by <paramref name="times"/>:
    /// <paramref name="more"/> adds a function, <paramref name="by"/> gives Twice another
    /// parameter, with a default, and <paramref name="wide"/> lays the Door out otherwise.</summary>
    public static byte[] CompileDoors(int times, bool more = false, bool by = false, bool wide = false) => Build("Doors", $$"""
        using Fluxion.Core.Scripting;
        using Fluxion.Ecs;

        namespace Doors;
        /// <summary>How a door opens.</summary>
        [Component]
        public struct Door
        {
            public float Speed;
            public bool Open;
            {{(wide ? "public float Width;" : "")}}
        }

        /// <summary>A door knocked at.</summary>
        [Fluxion.Core.Messages.Message]
        public record struct Knocked(Door Door);

        /// <summary>What a door hangs on.</summary>
        public sealed class Hinge : IScriptHandle<Hinge>
        {
            public ulong Handle => 1;
            static Hinge IScriptHandle<Hinge>.FromHandle(ulong handle) => new();
            /// <summary>How far it turns.</summary>
            [ScriptApi] public float Angle() => 90;
            {{(more ? "[ScriptApi] public float Swing() => 45;" : "")}}
        }

        /// <summary>A script a door is pushed in.</summary>
        public abstract class Pushed : Script
        {
            /// <summary>When its door is pushed.</summary>
            [ScriptHook] protected virtual void OnPushed(Door door) { }
        }

        [ScriptApi]
        public static class Doors
        {
            /// <summary>The hinge doors hang on.</summary>
            public static Hinge Hanging() => new();
            /// <summary>The speed, faster.</summary>
            {{(by ? "public static float Twice(float speed, float by = 2) => speed * by + 1;" : $"public static float Twice(float speed) => speed * {times};")}}
            /// <summary>The UUID given.</summary>
            public static Fluxion.Id.Uuid Same(Fluxion.Id.Uuid id) => id;
            /// <summary>How many letters a word has.</summary>
            public static int Letters(System.ReadOnlySpan<char> word) => word.Length;
            {{(more ? "public static float Thrice(float speed) => speed * 3;" : "")}}
        }
        """);

    /// <summary>A bell that a connection rings: ten times over in version 1 and a hundred in 2, where the sides have changed places.</summary>
    public static byte[] CompileBells(int version, string method = "Ring") => Build("Bells", $$"""
        using Fluxion.Core.Messages;
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;

        namespace Bells;
        [Message] public readonly record struct Rung(int Times);
        public enum Side { {{(version == 1 ? "Left, Right" : "Middle, Left, Right")}} }

        [Sends(typeof(Rung))]
        public sealed class Bell : Script
        {
            public int Total;
            [Connectable] public void {{method}}(int times, Side side) => Total += times * {{(version == 1 ? 10 : 100)}} + (int)side;
        }

        public static class Poke
        {
            public static void Ring(Entity bell, int times) => bell.Send(new Rung(times));
        }
        """);

    public static void Ring(ScriptingHost scripting, ulong module, Entity bell, int times) =>
        scripting.CSharp.CodeOf(module)!.Assembly.GetType("Bells.Poke")!.GetMethod("Ring")!.Invoke(null, [bell, times]);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static WeakReference ContextOf(ScriptingHost scripting, ulong module) => new(AssemblyLoadContext.GetLoadContext(scripting.CSharp.CodeOf(module)!.Assembly));

    /// <summary>A game built against another engine's scripting API than this one's.</summary>
    public static byte[] CompileStale() => Build("Stale", """
        [assembly: Fluxion.Core.Scripting.BuiltAgainst("Fluxion.Core", 1UL)]
        namespace Stale;
        public sealed class Nothing;
        """);

    /// <summary>What the checks of connections say of a script's code, each with how loud it says it.</summary>
    public static string[] SaidOfConnections(string source)
    {
        CSharpGeneratorDriver.Create([new ConnectionGenerator().AsSourceGenerator()], parseOptions: new CSharpParseOptions(LanguageVersion.Preview))
            .RunGeneratorsAndUpdateCompilation(CompilationOf("Said", source), out _, out var said);
        return [.. said.Select(problem => $"{problem.Severity} {problem.Id} {problem.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}")];
    }

    private static CSharpCompilation CompilationOf(string name, string source, params MetadataReference[] more) =>
        CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), path: name + ".cs")],
            [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)), .. more],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));

    /// <summary>The code of a game that a test writes.</summary>
    /// <param name="uses">Other code that it is compiled against.</param>
    public static byte[] CompileSource(string name, string source, params byte[][] uses) => Build(name, source, [.. uses.Select(image => MetadataReference.CreateFromImage(image))]);

    private static byte[] Build(string name, string source, params MetadataReference[] more)
    {
        var parsing = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CompilationOf(name, source, more);
        var generators = new IIncrementalGenerator[] { new ScriptGenerator(), new SceneGenerator(), new SystemGenerator(), new ComponentGenerator(), new ApiGenerator(), new PluginGenerator() };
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
    public static bool Collected() => IsCollected(_older!);

    public static bool IsCollected(WeakReference context)
    {
        for (var round = 0; round < 10 && context.IsAlive; round++)
        {
            if (round > 5) Thread.Sleep(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !context.IsAlive;
    }

    public static T? Read<T>(object owner, string field)
    {
        for (var type = owner.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } found)
                return (T?)found.GetValue(owner);
        throw new MissingFieldException(owner.GetType().Name, field);
    }
}

/// <summary>What a test runs while a world steps: described here, as the tests are not built with the engine's
/// generators.</summary>
internal sealed class Probe(Action during) : GameSystem
{
    static Probe() => SystemDescriptions.Add(typeof(Probe), new(Phase.Update, default, default, [], []));

    protected override void Update() => during();
}

/// <summary>How the graph bench calls an update.</summary>
internal enum Way { HostCall, Entry, AllAtOnce }
