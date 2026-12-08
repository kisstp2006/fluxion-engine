// SPDX-License-Identifier: BSD-3-Clause
// The core without a window: the schedule's order and its phases, pausing,
// the fixed steps and their backlog, messages heard after each system, the
// modules, a frame that allocates nothing, the input and its actions, and the
// application running a game state on the headless platform. Run with `zig build test-managed`.
using Fluxion.Core;
using Fluxion.Ecs;

[Component] internal struct Position { public float X, Y; }
[Component] internal struct Velocity { public float X, Y; }
internal readonly record struct Hit(int Damage);
internal readonly record struct Echo(int Remaining);

internal static partial class Program
{
    private const float FrameSeconds = 1f / 30f;
    private const float Tolerance = 1e-5f;
    private static int _checks;

    private static void Check(bool condition, string what)
    {
        _checks++;
        if (!condition) throw new Exception("check failed: " + what);
    }

    private static GameWorld TestWorld(float frameSeconds = FrameSeconds) => new(new FrameTime(frameSeconds));

    private static void Order()
    {
        using var world = TestWorld();
        var seen = new List<string>();
        SystemFunction Note(string name) => _ => seen.Add(name);
        world.AddSystem(Phase.Update, "first", Note("first"));
        world.AddSystem(Phase.Update, "second", Note("second"));
        world.AddSystem(Phase.Update, "before first", Note("before first"), new SystemOptions { Before = ["first"] });
        world.AddSystem(Phase.Update, "after second", Note("after second"), new SystemOptions { After = ["second"] });
        world.AddSystem(Phase.Update, "engine last", Note("engine last"), new SystemOptions { Band = SystemBand.EngineLast });
        world.AddSystem(Phase.Update, "engine first", Note("engine first"), new SystemOptions { Band = SystemBand.EngineFirst });
        world.AddSystem(Phase.Late, "late", Note("late"));
        world.AddSystem(Phase.Input, "input", Note("input"));
        world.AddSystem(Phase.Startup, "startup", Note("startup"));
        world.Step();
        Check(seen.SequenceEqual(["startup", "input", "engine first", "before first", "first", "second", "after second", "engine last", "late"]),
              "phases in order; within one the band, then before and after, then as added: " + string.Join(", ", seen));
        seen.Clear();
        world.Step();
        Check(!seen.Contains("startup"), "startup runs once");

        using var circle = TestWorld();
        circle.AddSystem(Phase.Update, "a chicken", _ => { }, new SystemOptions { After = ["an egg"] });
        circle.AddSystem(Phase.Update, "an egg", _ => { }, new SystemOptions { After = ["a chicken"] });
        try
        {
            circle.Step();
            Check(false, "a circle is refused");
        }
        catch (InvalidOperationException circleFound)
        {
            Check(circleFound.Message.Contains("a chicken") && circleFound.Message.Contains("an egg"), "the circle is named");
        }
        Check(Throws<ArgumentException>(() => world.AddSystem(Phase.Update, "first", _ => { })), "a name twice in a phase");
    }

    private static void Pausing()
    {
        using var world = TestWorld();
        int pausable = 0, whenPaused = 0, always = 0, gated = 0;
        var open = false;
        world.AddSystem(Phase.Update, "pausable", _ => pausable++);
        world.AddSystem(Phase.Update, "menu", _ => whenPaused++, new SystemOptions { Pause = PauseBehavior.WhenPaused });
        world.AddSystem(Phase.Update, "pause key", _ => always++, new SystemOptions { Pause = PauseBehavior.Always });
        world.AddSystem(Phase.Update, "gated", _ => gated++, new SystemOptions { RunIf = _ => open });
        world.Step();
        world.Paused = true;
        world.Step();
        open = true;
        world.Paused = false;
        world.Step();
        Check(pausable == 2 && whenPaused == 1 && always == 3 && gated == 1, "pause and conditions");
    }

    private static void FixedSteps()
    {
        using var world = TestWorld();
        int steps = 0, framesSeen = 0;
        var deltasRight = true;
        world.AddSystem(Phase.Fixed, "step", seen =>
        {
            steps++;
            deltasRight &= seen.InFixedStep && seen.Time.Delta == seen.Time.FixedDelta;
        });
        world.AddSystem(Phase.Update, "frame", seen =>
        {
            framesSeen++;
            deltasRight &= !seen.InFixedStep && MathF.Abs(seen.Time.Delta - FrameSeconds) < Tolerance;
        });
        const int Frames = 10;
        for (var frame = 0; frame < Frames; frame++) world.Step();
        Check(steps == Frames * 2 && framesSeen == Frames, "a thirtieth of a second is two sixtieths: " + steps);
        Check(deltasRight, "the step's delta inside, the frame's outside");
        Check(Math.Abs(world.Time.Elapsed - Frames * FrameSeconds) < Tolerance, "elapsed");

        const float Stall = 1f;
        using var stalled = TestWorld(Stall);
        var stalledSteps = 0;
        stalled.AddSystem(Phase.Fixed, "step", _ => stalledSteps++);
        stalled.Step();
        var clamped = (int)(FrameTime.DefaultMaxDelta / FrameTime.DefaultFixedDelta);
        Check(stalledSteps == Math.Min(clamped, FrameTime.DefaultMaxFixedSteps), "a stall clamped, the backlog dropped: " + stalledSteps);

        using var stopped = TestWorld();
        var stoppedSteps = 0;
        stopped.AddSystem(Phase.Fixed, "step", _ => stoppedSteps++);
        stopped.Time.Scale = 0;
        stopped.Step();
        Check(stoppedSteps == 0, "scale 0: no steps");
        stopped.Time.StepOnce();
        stopped.Step();
        Check(stoppedSteps == 1, "step once moves a stopped world one step");
    }

    private static void MessagesHeard()
    {
        using var world = TestWorld();
        var heard = new List<string>();
        var target = world.Entities.Spawn();
        world.Messages.Handle((GameWorld _, Entity to, in Hit hit) => heard.Add($"hit {hit.Damage} on {to.Index}"));
        world.Messages.Handle((GameWorld from, Entity to, in Echo echo) =>
        {
            heard.Add($"echo {echo.Remaining}");
            if (echo.Remaining > 0) from.Send(to, new Echo(echo.Remaining - 1));
        });
        world.AddSystem(Phase.Update, "hitter", from =>
        {
            from.Send(target, new Hit(3));
            from.Send(target, new Hit(5));
        });
        world.AddSystem(Phase.Update, "after", _ => heard.Add("next system"));
        world.AddSystem(Phase.Late, "echoes", from => from.Send(target, new Echo(2)));
        world.Step();
        Check(heard.SequenceEqual([$"hit 3 on {target.Index}", $"hit 5 on {target.Index}", "next system", "echo 2", "echo 1", "echo 0"]),
              "heard after the system that sent them, in order, and what handlers send in the same delivery: " + string.Join(", ", heard));

        using var looping = TestWorld();
        looping.Messages.Handle((GameWorld from, Entity to, in Echo _) => from.Send(to, new Echo(0)));
        looping.AddSystem(Phase.Update, "start", from => from.Send(default, new Echo(0)));
        Check(Throws<SystemFailedException>(looping.Step), "a handler answering itself is stopped");

        using var failing = TestWorld();
        var failedHits = 0;
        failing.Messages.Handle((GameWorld _, Entity _, in Hit _) => failedHits++);
        failing.AddSystem(Phase.Update, "half done", from =>
        {
            from.Send(default, new Hit(1));
            throw new InvalidOperationException("broken");
        });
        try
        {
            failing.Step();
            Check(false, "a failing system throws");
        }
        catch (SystemFailedException failure)
        {
            Check(failure.System == "half done" && failure.Phase == Phase.Update && failure.InnerException is InvalidOperationException, "the failure names its system");
        }
        failing.Schedule.Remove(Phase.Update, "half done");
        failing.Step();
        Check(failedHits == 0, "what a failed system sent is not heard");
    }

    private sealed class Mover(List<string> log) : WorldModule
    {
        protected override void Initialize()
        {
            log.Add("mover joins");
            World.AddSystem(Phase.Fixed, "move", Move, new SystemOptions { Band = SystemBand.EngineLast });
        }

        private static void Move(GameWorld world)
        {
            var step = world.Time.Delta;
            foreach (var chunk in world.Entities.Query<Position, Velocity>())
            {
                var positions = chunk.Column<Position>(0);
                var velocities = chunk.Column<Velocity>(1);
                for (var row = 0; row < positions.Length; row++)
                {
                    positions[row].X += velocities[row].X * step;
                    positions[row].Y += velocities[row].Y * step;
                }
            }
        }

        public override void Dispose()
        {
            log.Add("mover goes");
            base.Dispose();
        }
    }

    private sealed class Watcher(List<string> log) : WorldModule
    {
        protected override void Initialize() => log.Add("watcher joins, mover is there: " + World.TryGetModule<Mover>(out _));

        public override void Dispose()
        {
            log.Add("watcher goes");
            base.Dispose();
        }
    }

    private static void Modules()
    {
        var log = new List<string>();
        Entity mover;
        using (var world = TestWorld())
        {
            world.AddModule(new Mover(log));
            world.AddModule(new Watcher(log));
            Check(Throws<InvalidOperationException>(() => world.AddModule(new Mover(log))), "one module of a type");
            mover = world.Entities.Spawn(new Position(), new Velocity { X = 60, Y = -30 });
            world.Step();
            ref var at = ref world.Entities.Get<Position>(mover);
            Check(MathF.Abs(at.X - 2) < Tolerance && MathF.Abs(at.Y + 1) < Tolerance, "the module's system moved the entity two steps");
            Check(world.Module<Mover>() != null && world.Schedule.SystemsIn(Phase.Fixed).Single() == "move", "the module and its system");
        }
        Check(log.SequenceEqual(["mover joins", "watcher joins, mover is there: True", "watcher goes", "mover goes"]), "modules leave in reverse: " + string.Join(", ", log));
    }

    private static void NothingAllocated()
    {
        using var world = TestWorld();
        world.AddModule(new Mover([]));
        var target = world.Entities.Spawn(new Position(), new Velocity { X = 1 });
        var hits = 0;
        world.Messages.Handle((GameWorld _, Entity _, in Hit hit) => hits += hit.Damage);
        world.AddSystem(Phase.Update, "hitter", from => from.Send(target, new Hit(1)));
        const int WarmUpFrames = 4, MeasuredFrames = 1000;
        for (var frame = 0; frame < WarmUpFrames; frame++) world.Step();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < MeasuredFrames; frame++) world.Step();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && hits == WarmUpFrames + MeasuredFrames, $"a frame allocates nothing ({allocated} bytes in {MeasuredFrames} frames)");
    }

    private static bool Throws<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return true; }
        return false;
    }

    private static int Main()
    {
        Order();
        Pausing();
        FixedSteps();
        MessagesHeard();
        Modules();
        NothingAllocated();
        KeysAndButtons();
        Pads();
        Actions();
        FixedClock();
        InputMapFile();
        Fingers();
        PointerEventsHeard();
        AxesAndWords();
        Settings();
        ConsoleCommands();
        Application();
        InputAllocatesNothing();
        Console.WriteLine($"Fluxion.Core: {_checks} checks passed");
        return 0;
    }
}
