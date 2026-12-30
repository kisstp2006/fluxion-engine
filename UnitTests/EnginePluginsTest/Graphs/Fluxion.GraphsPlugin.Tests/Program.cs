// SPDX-License-Identifier: MIT OR Apache-2.0
// Graphs on entities, run by the graph VM: their hooks, their entity's messages, their waits, a scene that holds them, a
// reload and an error at its node.
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.GraphsPlugin.Tests;
using Fluxion.Id;
using Fluxion.Plugins.Scripting;
using Fluxion.Reflect;
using Fluxion.Scripting;
using Timer = Fluxion.Core.Time.Timer;

const float FrameSeconds = 1f / 60;
const double WarmUpSeconds = 1;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

if (PlayedGraphTests.IsGame(args)) return;
if (args is [GraphGamesTests.PlayArgument, var graphs])
{
    GraphGamesTests.PlayWith(int.Parse(graphs));
    return;
}
if (args is ["bench", "followed"])
{
    GraphWatchTests.Bench();
    return;
}
if (args is ["bench", "waits"])
{
    GraphWaitBench.Run();
    return;
}
if (args is ["bench"])
{
    GraphBench();
    GraphCosts.Print();
    return;
}
if (args is ["played"])
{
    await PlayedGraphTests.GivenFromOutside(Check);
    Console.WriteLine($"played: {checks} checks passed");
    return;
}
if (args is ["files"])
{
    GraphFilesTests.Run(Check);
    Console.WriteLine($"files: {checks} checks passed");
    return;
}
if (args is ["turns"])
{
    GraphTurnsTests.Run(Check);
    Console.WriteLine($"turns: {checks} checks passed");
    return;
}
GraphsRun();
GraphWorldTests.Run(Check);
GraphTurnsTests.Run(Check);
GraphCodeTests.Run(Check);
GraphFilesTests.Run(Check);
GraphPluginTests.Run(Check);
GraphPlacesTests.Run(Check);
GraphWatchTests.Run(Check);
await PlayedGraphTests.Run(Check);
await PlayedGraphTests.GivenFromOutside(Check);
GraphGamesTests.Run(Check);
Console.WriteLine($"Fluxion.GraphsPlugin: {checks} checks passed");
return;

unsafe void GraphsRun()
{
    using var scripting = new GraphHost();
    var api = ApiDescription.Parse(scripting.Graphs.Api);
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
    var pointer = scripting.Graphs.Load("res://pointer.fxgraph", GraphGame.Pointer(api.Handle), new AssetId(Uuid.FromUInt128(0x52)));
    var holder = world.Spawn();
    var aimed = world.Spawn();
    aimed.SetParent(holder);
    var pointing = holder.AddGraph(pointer);
    world.Step();
    ulong* Handle(GraphScript graph, string name) => (ulong*)graph.Instance!.Variable(name)!.Value.Address;
    *Handle(pointing, "target") = aimed.Id.Value;
    *Handle(pointing, "action") = world.Input.Actions.Find("ui_cancel")!.Handle;
    var pointed = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = holder.Id }));
    Check(System.Text.Json.Nodes.JsonNode.Parse(SceneParts.StandardOf(pointing))!.AsObject().TryGetPropertyValue("target", out var nobody) && nobody is null, "a thing that nobody gave is nothing");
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
    var namer = scripting.Graphs.Load("res://namer.fxgraph", GraphGame.Namer(api.Types.Values.First(type => type.Kind == Fluxion.Graph.Compiler.TypeKind.String).Name), new AssetId(Uuid.FromUInt128(0x53)));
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
    // One that runs takes a value at once, as a person changes it in the running game; and what it began with is known, also of what stands as it did.
    SceneParts.Give(naming, """{ "title": "fancy" }""", world);
    Check(Said(naming, "title") == "fancy" && Said(naming, "called") == "Lamp", $"a value given to one that runs is there at once: {Said(naming, "title")}");
    var standard = System.Text.Json.Nodes.JsonNode.Parse(SceneParts.StandardOf(naming))!;
    var whole = System.Text.Json.Nodes.JsonNode.Parse(SceneParts.AllOf(naming, world))!;
    Check(standard["title"]?.ToString() == "plain" && whole["title"]?.ToString() == "fancy" && whole["code"]?.ToString() == looksLikeUuid, $"what it has, and what a new one has: {whole.ToJsonString()} {standard.ToJsonString()}");
    SceneParts.Give(naming, standard.ToJsonString(), world);
    Check(Said(naming, "title") == "plain" && Said(naming, "code") == standard["code"]?.ToString(), $"which can be given back: {Said(naming, "title")} {Said(naming, "code")}");
    lampNamed.Despawn();

    var presser = scripting.Graphs.Load("res://presser.fxgraph", GraphGame.Presser(api.Handle));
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

    var knocker = scripting.Graphs.Load("res://knocker.fxgraph", GraphGame.Knocker());
    var knocking = world.Spawn().AddGraph(knocker);
    int Knocked(string name) => *(int*)knocking.Instance!.Variable(name)!.Value.Address;
    world.Input.BeginFrame();
    world.Input.Apply(space);
    world.Input.Apply(space with { Key = space.Key with { Action = Fluxion.Platform.KeyAction.Release } });
    world.Step();
    Check(knocker.HasCode && Knocked("knocks") == 1 && Knocked("asked") == 2,
          $"a key pressed and let go within a frame is one press, of which its state is told with both: {(knocker.HasCode ? (Knocked("knocks"), Knocked("asked")) : default)}; "
          + string.Join("; ", scripting.Host.Diagnostics(knocker.Module).Select(said => said.Message)));
    knocking.Remove();

    script.Remove();
    world.Step();
    Check(script.Instance is null && !script.IsAttached, "taken off, its instance goes");
}

// What Code/Tools/Bench measures of a script's update, a field of its own moved each frame, done by a graph.
unsafe void GraphBench()
{
    // Many short runs, of which the fastest had the processor to itself, whatever else the computer does meanwhile.
    const int Count = 10_000, Frames = 10, Runs = 250;
    static (double Best, double Median) Took(GameWorld world)
    {
        // Warmed up for a time rather than a number of frames: the runtime makes the code a frame runs fast only once
        // nothing new has been compiled for a while, and a short warm-up would measure part of it before.
        var warming = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(warming).TotalSeconds < WarmUpSeconds) world.Step();
        var took = new double[Runs];
        for (var run = 0; run < Runs; run++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var frame = 0; frame < Frames; frame++) world.Step();
            took[run] = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalNanoseconds / Frames;
        }
        Array.Sort(took);
        return (took[0], took[Runs / 2]);
    }
    // The first graph of a game, for which all that runs them is made: one that was compiled, as in a copy for players, and a text.
    var compiled = GraphCompiler.Compile(GraphFile.Parse(GraphGame.Idler()), ApiDescription.Parse(OfAnother())).Image!;
    static string OfAnother()
    {
        using var another = new GraphHost();
        return another.Graphs.Api;
    }
    foreach (var (what, file) in ((string, byte[])[])[("compiled before", compiled), ("a text", Encoding.UTF8.GetBytes(GraphGame.Idler()))])
    {
        var took = new double[20];
        for (var time = 0; time < took.Length; time++)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            using var made = new GraphHost();
            made.Graphs.Load("res://first.fxgraph", file);
            took[time] = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        }
        var first = took[0];
        Array.Sort(took);
        Console.WriteLine($"the first graph of a game, {what}: {first:F2} ms, once the code is warm {took[0]:F2}, median {took[took.Length / 2]:F2}");
    }
    using var scripting = new GraphHost();
    (double Best, double Median) empty;
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(world);
        empty = Took(world);
    }
    using (var world = new GameWorld(new FrameTime(FrameSeconds)))
    {
        scripting.Graphs.Attach(world);
        var mover = scripting.Graphs.Load("res://mover.fxgraph", GraphGame.Mover());
        var movers = new GraphScript[Count];
        for (var index = 0; index < Count; index++) movers[index] = world.Spawn().AddGraph(mover);
        var frame = Took(world);
        Console.WriteLine($"a graph's update, of {Count}:             {(frame.Best - empty.Best) / Count,8:F2} ns, median {(frame.Median - empty.Median) / Count:F2}  ({*(float*)movers[^1].Instance!.Variable("x")!.Value.Address:F1} s)");

        MixedBench(mover, empty.Best, empty.Median);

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

    // What a frame costs in which there is more than one graph, or none.
    void MixedBench(Graph mover, double emptyBest, double emptyMedian)
    {
        var other = scripting.Graphs.Load("res://other mover.fxgraph", GraphGame.Mover());
        Action<GameWorld, int> graph = (world, _) => world.Spawn().AddGraph(mover), script = (world, _) => world.Spawn().AddScript(new Moving());
        foreach (var (what, add, comesAndGoes) in ((string, Action<GameWorld, int>, bool)[])
                 [
                     ("C# scripts", script, false),
                     ("two graphs in alternation", (world, index) => world.Spawn().AddGraph(index % 2 == 0 ? mover : other), false),
                     ("two graphs, two of each", (world, index) => world.Spawn().AddGraph(index % 4 < 2 ? mover : other), false),
                     ("two graphs, four of each", (world, index) => world.Spawn().AddGraph(index % 8 < 4 ? mover : other), false),
                     ("two graphs, eight of each", (world, index) => world.Spawn().AddGraph(index % 16 < 8 ? mover : other), false),
                     ("C# scripts and graphs in alternation", (world, index) => (index % 2 == 0 ? graph : script)(world, index), false),
                     ("a graph, and a thing comes and goes in each frame", graph, true),
                     ("C# scripts, and a thing comes and goes in each frame", script, true),
                     ("nothing, and a thing comes and goes in each frame", (world, _) => world.Spawn(), true),
                 ])
        {
            using var world = new GameWorld(new FrameTime(FrameSeconds));
            scripting.Graphs.Attach(world);
            if (comesAndGoes) world.AddSystem(new Coming(mover));
            for (var index = 0; index < Count; index++) add(world, index);
            var (best, median) = Took(world);
            Console.WriteLine($"  an update of {what}: {(best - emptyBest) / Count:F2} ns, median {(median - emptyMedian) / Count:F2}");
        }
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
/// <summary>How the graph bench calls an update.</summary>
internal enum Way { HostCall, Entry, AllAtOnce }

/// <summary>What the mover's graph does, in C#.</summary>
internal sealed class Moving : Script
{
    private float _x;
    protected override void OnUpdate(float delta) => _x += delta;
}

/// <summary>Has a thing with a graph come in each frame, and the one of the frame before go.</summary>
internal sealed class Coming(Graph graph) : GameSystem
{
    private Entity _last;

    protected override void Update()
    {
        if (!_last.IsNone) _last.Despawn();
        _last = World.Spawn();
        _last.AddGraph(graph);
    }
}
