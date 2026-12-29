// SPDX-License-Identifier: MIT OR Apache-2.0
// Scripts on entities: their hooks in the order they were added, before the
// game's systems, only the hooks they override, pausing and switching off,
// stopping at the frame's end, failures reported and passed over, and a frame
// of scripts that allocates nothing.
using System.Runtime.CompilerServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

/// <summary>Says each hook it is given, with its name.</summary>
internal sealed class Noting(List<string> seen, string name) : Script
{
    public int Fixed, Frames;

    protected override void OnStart() => seen.Add(name + " start");
    protected override void OnFixedUpdate(float delta) => Fixed++;
    protected override void OnUpdate(float delta)
    {
        Frames++;
        seen.Add(name + " update");
    }
    protected override void OnStop() => seen.Add(name + " stop");
}

/// <summary>A script with one hook: the others cost nothing.</summary>
internal sealed class FramesOnly : Script
{
    public int Frames;
    public float Seconds;

    protected override void OnUpdate(float delta)
    {
        Frames++;
        Seconds += delta;
    }
}

/// <summary>Finds out as it runs which hooks it has a use for.</summary>
internal sealed class Choosing(ScriptHooks first, List<string> seen, string name) : Script
{
    public void Take(ScriptHooks hooks) => CallOnly(hooks);
    public async void TakeLater(ScriptHooks hooks)
    {
        await NextFrame();
        CallOnly(hooks);
    }

    protected override void OnStart() => CallOnly(first);
    protected override void OnFixedUpdate(float delta) => seen.Add(name + " fixed");
    protected override void OnUpdate(float delta) => seen.Add(name + " update");
    protected override void OnStop() => seen.Add(name + " stop");
}

/// <summary>Begins once more as it is told to, as one does whose file had a mistake at first.</summary>
internal sealed class Beginning(List<string> seen, string name) : Script, IHears<Opened>
{
    public void Again() => CallStartAgain();

    protected override void OnStart() => seen.Add(name + " start");
    protected override void OnUpdate(float delta) => seen.Add(name + " update");
    protected override void OnStop() => seen.Add(name + " stop");
    void IHears<Opened>.OnMessage(in Opened message) => seen.Add(name + " hears");
}

internal sealed class Throwing : Script
{
    protected override void OnUpdate(float delta) => throw new InvalidOperationException("a script's own mistake");
}

/// <summary>Puts a script on a new entity of its own from its first frame, and another on its own entity at its start.</summary>
internal sealed class Spawning(List<string> seen) : Script
{
    private bool _spawned;

    protected override void OnStart() => Entity.AddScript(new Noting(seen, "added at start"));

    protected override void OnUpdate(float delta)
    {
        if (_spawned) return;
        _spawned = true;
        World.Spawn().AddScript(new Noting(seen, "spawned"));
    }
}

internal readonly record struct Opened(int Times);

internal sealed class Door : Script
{
    public int Heard;

    protected override void OnStart() => Entity.Connect((Entity _, in Opened opened) => Heard += opened.Times);
    protected override void OnUpdate(float delta) => Send(new Opened(2));
}

internal static partial class Program
{
    /// <summary>Notes what the game's own systems of the frame see.</summary>
    internal sealed class GameFrame(List<string> seen) : GameSystem
    {
        protected override void Update() => seen.Add("system");
    }

    private sealed class Collected : LogWriter
    {
        public readonly List<string> Errors = [];
        public override void Write(in LogEntry entry)
        {
            if (entry.Level == LogLevel.Error) Errors.Add(entry.Text);
        }
    }

    private static void ScriptsRun()
    {
        Check(ScriptTypes.Of(typeof(FramesOnly)).Hooks == ScriptHooks.Update, "the generator wrote down the one hook overridden");
        Check(ScriptTypes.Of(typeof(Noting)).Hooks == (ScriptHooks.Start | ScriptHooks.FixedUpdate | ScriptHooks.Update | ScriptHooks.Stop),
              "and the four of a script with those");

        var seen = new List<string>();
        using var world = TestWorld();
        world.AddSystem(new GameFrame(seen));
        var first = world.Spawn().AddScript(new Noting(seen, "first"));
        var second = world.Spawn().AddScript(new Noting(seen, "second"));
        Check(first.Entity.GetScript<Noting>() == first && first.Entity.Scripts.Count == 1, "a script found on its entity");
        Check(seen.Count == 0 && first.IsAttached, "nothing runs before the frame");
        world.Step();
        Check(seen.SequenceEqual(["first start", "second start", "first update", "second update", "system"]),
              "started, then updated in the order added, before the game's systems: " + string.Join(", ", seen));
        var fixedCounting = world.AddSystem(new FixedCounting());
        for (var frame = 0; frame < 4; frame++) world.Step();
        Check(first.Fixed > 0 && first.Fixed - fixedCounting.Runs == second.Fixed - fixedCounting.Runs, "a fixed step each, as the systems'");

        seen.Clear();
        var firstEntity = first.Entity;
        firstEntity.Enabled = false;
        second.Enabled = false;
        world.Step();
        Check(!seen.Contains("first update") && !seen.Contains("second update"), "an entity switched off, and a script switched off, are passed over");
        firstEntity.Enabled = true;
        second.Enabled = true;
        world.Paused = true;
        second.Pause = PauseBehavior.Always;
        seen.Clear();
        world.Step();
        Check(seen.SequenceEqual(["second update"]), "paused, only what runs paused: " + string.Join(", ", seen));
        world.Paused = false;
    }

    private static void ScriptsChooseTheirHooks()
    {
        var seen = new List<string>();
        var world = TestWorld();
        var first = world.Spawn().AddScript(new Choosing(ScriptHooks.Stop, seen, "first"));
        var second = world.Spawn().AddScript(new Choosing(ScriptHooks.Update, seen, "second"));
        world.Step();
        world.Step();
        Check(seen.SequenceEqual(["second update", "second update"]), "only the hooks a script has a use for are called: " + string.Join(", ", seen));
        seen.Clear();
        first.Take(ScriptHooks.All);
        world.Step();
        Check(seen.Where(said => said.EndsWith("update", StringComparison.Ordinal)).SequenceEqual(["first update", "second update"]),
              "one taken up later is called in its script's place: " + string.Join(", ", seen));
        second.TakeLater(ScriptHooks.None);
        world.Step();
        seen.Clear();
        world.Step();
        Check(!seen.Contains("second update") && seen.Contains("first update"), "and one let go of after a wait is called no more: " + string.Join(", ", seen));
        seen.Clear();
        world.Dispose();
        Check(seen.SequenceEqual(["first stop"]), "as at the end: " + string.Join(", ", seen));
    }

    private static void ScriptsStartAgain()
    {
        var seen = new List<string>();
        var world = TestWorld();
        var first = world.Spawn().AddScript(new Beginning(seen, "first"));
        var second = world.Spawn().AddScript(new Beginning(seen, "second"));
        first.Again();
        world.Step();
        Check(seen.SequenceEqual(["first start", "second start", "first update", "second update"]), "one that is to start starts once: " + string.Join(", ", seen));
        seen.Clear();
        first.Again();
        first.Again();
        first.Entity.Send(new Opened(1));
        world.Step();
        world.Step();
        Check(seen.Count(static said => said == "first start") == 1 && seen.IndexOf("first start") < seen.IndexOf("first update") && seen.Count(static said => said == "first hears") == 1
              && seen.Where(static said => said.EndsWith("update", StringComparison.Ordinal)).SequenceEqual(["first update", "second update", "first update", "second update"]),
              "one that has started may do so again, and is called as before: " + string.Join(", ", seen));
        first.Again();
        first.Remove();
        seen.Clear();
        world.Step();
        world.Step();
        Check(seen.SequenceEqual(["second update", "first stop", "second update"]), "but not once it is taken off: " + string.Join(", ", seen));
        second.Again();
        seen.Clear();
        world.Dispose();
        Check(seen.SequenceEqual(["second stop"]), "nor as the world ends: " + string.Join(", ", seen));
    }

    private static void ScriptsStop()
    {
        var seen = new List<string>();
        var world = TestWorld();
        var parent = world.Spawn();
        var child = world.Spawn();
        child.SetParent(parent);
        var onParent = parent.AddScript(new Noting(seen, "parent"));
        var onChild = child.AddScript(new Noting(seen, "child"));
        var taken = world.Spawn().AddScript(new Noting(seen, "taken off"));
        var stays = world.Spawn().AddScript(new Noting(seen, "stays"));
        var neverStarted = world.Spawn().AddScript(new Noting(seen, "never started"));
        neverStarted.Remove();
        world.Step();
        Check(!seen.Contains("never started start") && !seen.Contains("never started stop"), "taken off before it started: no hook at all");

        seen.Clear();
        taken.Remove();
        Check(!taken.IsAttached && seen.Count == 0, "taken off: OnStop waits for the frame's end");
        parent.Despawn();
        world.Step();
        Check(seen.SequenceEqual(["stays update", "parent stop", "child stop", "taken off stop"]),
              "the dead and the taken off stop at the frame's end, in the order added: " + string.Join(", ", seen));
        Check(onParent.Frames == 1 && onChild.Frames == 1 && taken.Frames == 1, "and get no hook after");
        Check(world.Module<Scripts>().Count == 1 && parent.Scripts.Count == 0, "and leave the world");

        var again = world.Spawn().AddScript(taken);
        world.Step();
        Check(again.IsAttached && again.Frames == 2, "a script taken off goes on another entity");

        seen.Clear();
        world.Dispose();
        Check(seen.SequenceEqual(["stays stop", "taken off stop"]), "the world ends: the rest stop, in the order added: " + string.Join(", ", seen));
        Check(!stays.IsAttached, "and are off");
    }

    private static void ScriptsAddedAndHeard()
    {
        var seen = new List<string>();
        using var world = TestWorld();
        world.Spawn().AddScript(new Spawning(seen));
        world.Step();
        Check(seen.SequenceEqual(["added at start start", "added at start update"]), "a script its start added starts in the same pass: " + string.Join(", ", seen));
        world.Step();
        Check(seen.Contains("spawned start") && seen.Contains("spawned update"), "one a frame added starts in the next pass");

        var door = world.Spawn().AddScript(new Door());
        world.Step();
        world.Step();
        Check(door.Heard == 4, "what a script emits its entity hears, each frame: " + door.Heard);
    }

    private static void ScriptFailures()
    {
        var log = new Collected();
        Log.AddWriter(log);
        try
        {
            using var world = TestWorld();
            world.Spawn().AddScript(new Throwing());
            var after = world.Spawn().AddScript(new FramesOnly());
            world.Step();
            world.Step();
            var scripts = world.Module<Scripts>();
            Check(scripts.Failures == 2 && scripts.LastFailure is InvalidOperationException, "each throw counted");
            Check(after.Frames == 2, "and the scripts after it run on");
            Check(log.Errors.Count == 2 && log.Errors[0].Contains("Throwing.OnUpdate") && log.Errors[0].Contains("a script's own mistake")
                  && log.Errors[0].Contains(RuntimeFeature.IsDynamicCodeSupported ? "ScriptTests.cs:" : "Throwing.OnUpdate("),
                  "said in the log with its hook, its message, and its file and line, or its method compiled ahead of time: " + log.Errors.FirstOrDefault());
        }
        finally
        {
            Log.RemoveWriter(log);
        }
    }

    private static void ScriptsAllocateNothing()
    {
        const int ScriptCount = 100, WarmUpFrames = 4, MeasuredFrames = 1000;
        using var world = TestWorld();
        var scripts = new FramesOnly[ScriptCount];
        for (var index = 0; index < ScriptCount; index++) scripts[index] = world.Spawn().AddScript(new FramesOnly());
        for (var frame = 0; frame < WarmUpFrames; frame++) world.Step();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < MeasuredFrames; frame++) world.Step();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"a frame of {ScriptCount} scripts allocates nothing: {allocated} bytes");
        Check(scripts[^1].Frames == WarmUpFrames + MeasuredFrames, "every script ran every frame");
    }
}
