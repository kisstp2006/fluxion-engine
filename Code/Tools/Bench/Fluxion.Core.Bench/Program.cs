// SPDX-License-Identifier: MIT OR Apache-2.0
// What the core costs a frame: systems called, scripts' hooks, messages heard, fixed steps,
// the input with its actions, and the application's frame on the headless platform;
// then the tree, and a scene of scripted entities read with the frame that starts them,
// and written.
// dotnet publish -c Release, then run the exe pinned to one core. "follow" for
// the components followed alone, "instances" for those and a scene of prefabs.
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;

const int SystemCount = 50, MessagesPerFrame = 1000, WarmUpFrames = 1000, MeasuredFrames = 20000, Runs = 5;
const int ActionCount = 32, EventsPerFrame = 4;
const int ScriptCount = 10000, ScriptWarmUpFrames = 100, ScriptFrames = 500;
const float FrameSeconds = 1f / 60f;

FollowBench.Run();
if (args is ["follow"]) return;
InstanceBench.Run();
if (args is ["instances"]) return;

double BestNanosecondsPerFrame(GameWorld world, int warmUpFrames = WarmUpFrames, int measuredFrames = MeasuredFrames)
{
    for (var frame = 0; frame < warmUpFrames; frame++) world.Step();
    var best = double.MaxValue;
    for (var run = 0; run < Runs; run++)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < measuredFrames; frame++) world.Step();
        best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalNanoseconds / measuredFrames);
    }
    return best;
}

double emptyFrame;
using (var empty = new GameWorld(new FrameTime(FrameSeconds)))
{
    emptyFrame = BestNanosecondsPerFrame(empty);
    Console.WriteLine($"an empty frame (no systems):              {emptyFrame,8:F1} ns");
}

// A script's update: a field of the script's own moved on each frame.
using (var scripted = new GameWorld(new FrameTime(FrameSeconds)))
{
    var movers = new Mover[ScriptCount];
    for (var index = 0; index < ScriptCount; index++) movers[index] = scripted.Spawn().AddScript(new Mover());
    var frame = BestNanosecondsPerFrame(scripted, ScriptWarmUpFrames, ScriptFrames);
    Console.WriteLine($"a script's update, of {ScriptCount}:            {(frame - emptyFrame) / ScriptCount,8:F2} ns  ({movers[^1].X:F1} s)");
}

// The mover asking its entity whether it is alive first: an engine call from a script.
using (var checking = new GameWorld(new FrameTime(FrameSeconds)))
{
    var checkers = new Checker[ScriptCount];
    for (var index = 0; index < ScriptCount; index++) checkers[index] = checking.Spawn().AddScript(new Checker());
    var frame = BestNanosecondsPerFrame(checking, ScriptWarmUpFrames, ScriptFrames);
    Console.WriteLine($"a script's update that asks its entity:     {(frame - emptyFrame) / ScriptCount,8:F2} ns  ({checkers[^1].X:F1} s)");
}

// A script's task: a loop that moves a field and awaits the next frame.
using (var waiting = new GameWorld(new FrameTime(FrameSeconds)))
{
    var waiters = new Waiter[ScriptCount];
    for (var index = 0; index < ScriptCount; index++) waiters[index] = waiting.Spawn().AddScript(new Waiter());
    var frame = BestNanosecondsPerFrame(waiting, ScriptWarmUpFrames, ScriptFrames);
    Console.WriteLine($"an await of the next frame, of {ScriptCount}:   {(frame - emptyFrame) / ScriptCount,8:F2} ns  ({waiters[^1].X:F0} frames)");
}

// A scene of scripted entities: each entity's script made, given five fields
// and started by the first frame; and the world written back.
{
    var scene = new StringBuilder("{ \"fluxion_scene\": 3, \"entities\": [\n");
    for (var index = 0; index < ScriptCount; index++)
        scene.Append($"  {{ \"uuid\": \"00000000-0000-4000-8000-{index:D12}\", \"scripts\": [ {{ \"type\": \"Guard\", \"Health\": 42, \"Speed\": 2.5, ")
             .Append("\"Motto\": \"go\", \"Path\": [[0, 0], [16, 0]], \"Target\": \"00000000-0000-4000-8000-000000000000\" } ] }")
             .Append(index + 1 < ScriptCount ? ",\n" : "\n");
    var bytes = Encoding.UTF8.GetBytes(scene.Append("] }\n").ToString());
    double bestRead = double.MaxValue, bestWrite = double.MaxValue;
    var written = 0;
    for (var run = 0; run <= Runs; run++)
    {
        using var world = new GameWorld(new FrameTime(FrameSeconds));
        var started = Stopwatch.GetTimestamp();
        Scene.Load(world, bytes);
        world.Step();
        var read = Stopwatch.GetElapsedTime(started).TotalNanoseconds / ScriptCount;
        started = Stopwatch.GetTimestamp();
        written = Scene.Save(world).Length;
        var write = Stopwatch.GetElapsedTime(started).TotalNanoseconds / ScriptCount;
        if (world.Module<Scripts>().Count != ScriptCount || Guard.Started != ScriptCount * (run + 1)) throw new InvalidOperationException("the scene's scripts did not all start");
        // The first run warms up.
        if (run == 0) continue;
        bestRead = Math.Min(bestRead, read);
        bestWrite = Math.Min(bestWrite, write);
    }
    Console.WriteLine($"a scripted entity read and started, of {ScriptCount}: {bestRead,8:F0} ns");
    Console.WriteLine($"a scripted entity written, of {ScriptCount}:   {bestWrite,8:F0} ns  ({written / ScriptCount} bytes)");
}

using (var systems = new GameWorld(new FrameTime(FrameSeconds)))
{
    var counters = new Counter[SystemCount];
    for (var index = 0; index < SystemCount; index++) counters[index] = systems.AddSystem<Counter>();
    var frame = BestNanosecondsPerFrame(systems);
    Console.WriteLine($"{SystemCount} empty systems, each:                {frame / SystemCount,8:F1} ns  ({counters.Sum(counter => counter.Calls)} calls)");
}

using (var messaging = new GameWorld(new FrameTime(FrameSeconds)))
{
    var total = 0L;
    var target = messaging.Spawn();
    messaging.Messages.Handle((Entity _, in Hit hit) => total += hit.Damage);
    messaging.AddSystem(new Sender(target, MessagesPerFrame));
    var frame = BestNanosecondsPerFrame(messaging);
    Console.WriteLine($"a message sent and heard:                 {frame / MessagesPerFrame,8:F1} ns  ({total} heard)");
}

// The input alone: a frame's edges forgotten, a few key and mouse events folded
// in, and every action worked out again.
var input = new InputManager();
input.Actions.Reset(BenchState.Actions());
var keyDown = new Event { Kind = EventKind.Key, Key = new KeyData { Key = Key.A, VirtualKey = Key.A, Action = KeyAction.Press } };
var keyUp = keyDown with { Key = keyDown.Key with { Action = KeyAction.Release } };
var cursor = new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = 10, Y = 10, Dx = 1, Dy = 1 } };
var inputFrames = 0;
void InputFrame()
{
    input.BeginFrame();
    input.Apply((inputFrames++ & 1) == 0 ? keyDown : keyUp);
    for (var index = 1; index < EventsPerFrame; index++) input.Apply(cursor);
    input.UpdateActions();
}
for (var frame = 0; frame < WarmUpFrames; frame++) InputFrame();
var bestInput = double.MaxValue;
for (var run = 0; run < Runs; run++)
{
    var started = Stopwatch.GetTimestamp();
    for (var frame = 0; frame < MeasuredFrames; frame++) InputFrame();
    bestInput = Math.Min(bestInput, Stopwatch.GetElapsedTime(started).TotalNanoseconds / MeasuredFrames);
}
Console.WriteLine($"input, {EventsPerFrame} events, {ActionCount} actions:          {bestInput,8:F1} ns a frame");

// The whole application frame without a window: pump, poll, controllers,
// actions, and the state's world.
using (var application = new GameApplication(new GameApplicationOptions { Backend = Backend.None, FixedFrameSeconds = FrameSeconds }))
{
    application.SetState(new BenchState());
    for (var frame = 0; frame < WarmUpFrames; frame++) application.RunFrame();
    var best = double.MaxValue;
    for (var run = 0; run < Runs; run++)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < MeasuredFrames; frame++) application.RunFrame();
        best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalNanoseconds / MeasuredFrames);
    }
    Console.WriteLine($"an application frame, headless:           {best,8:F1} ns");
}

TreeBench.Run();

internal readonly record struct Hit(int Damage);

/// <summary>A system that only counts its calls.</summary>
internal sealed class Mover : Script
{
    public float X;

    protected override void OnUpdate(float delta) => X += delta;
}

/// <summary>The mover, asking its entity whether it is alive first.</summary>
internal sealed class Checker : Script
{
    public float X;

    protected override void OnUpdate(float delta)
    {
        if (Entity.IsAlive) X += delta;
    }
}

internal sealed class Waiter : Script
{
    public float X;

    protected override async void OnStart()
    {
        while (true)
        {
            X += 1;
            await NextFrame();
        }
    }
}

/// <summary>The script each entity of the scene holds: five fields a scene gives, one seen as it starts.</summary>
internal sealed class Guard : Script
{
    public static int Started;

    public int Health = 10;
    public float Speed = 1.5f;
    public string? Motto = "halt";
    public List<Vector2> Path = [];
    public Entity Target;

    protected override void OnStart()
    {
        if (Health == 42) Started++;
    }
}

internal sealed class Counter : GameSystem
{
    public long Calls;

    protected override void Update() => Calls++;
}

internal sealed class Sender(Entity target, int messages) : GameSystem
{
    protected override void Update()
    {
        for (var index = 0; index < messages; index++) target.Send(new Hit(1));
    }
}

internal sealed class BenchState : GameState
{
    private const int ActionCount = 32;

    public static IEnumerable<InputActionDefinition> Actions() =>
        Enumerable.Range(0, ActionCount).Select(index => new InputActionDefinition(
            "action " + index, [InputBinding.OfKey(Key.A + index % 26), InputBinding.OfPadButton((GamepadButton)(index % 15))]));

    protected override IEnumerable<InputActionDefinition> InputActions => Actions();
}
