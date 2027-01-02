// SPDX-License-Identifier: MIT OR Apache-2.0
// The core without a window: the schedule's order and its phases, pausing,
// the fixed steps and their backlog, messages heard after each system, the
// modules, a frame that allocates nothing, the input and its actions, and the
// application running a game state on the headless platform, and the game's
// files and assets by id. Run with
// `dotnet run --project UnitTests/CoreTest/Fluxion.Core.Tests -c Release`.
using System.Diagnostics;

[Component] internal struct Position { public float X, Y; }
[Component] internal struct Velocity { public float X, Y; }
internal readonly record struct Hit(int Damage);
internal readonly record struct Echo(int Remaining);

internal static partial class Program
{
    private const float FrameSeconds = 1f / 30f;
    private const float Tolerance = 1e-5f;
    /// <summary>A test that takes this many seconds is told with its time.</summary>
    private const double WorthTelling = 2;
    private static int _checks;

    private static void Check(bool condition, string what)
    {
        _checks++;
        if (!condition) throw new Exception("check failed: " + what);
    }

    private static GameWorld TestWorld(float frameSeconds = FrameSeconds) => new(new FrameTime(frameSeconds));

    // Each says its name when it runs; where is its attributes'.
    internal abstract class Note(List<string> seen) : GameSystem
    {
        protected override void Update() => seen.Add(GetType().Name);
    }

    internal sealed class One(List<string> seen) : Note(seen);
    internal sealed class Two(List<string> seen) : Note(seen);
    [RunBefore(typeof(One))] internal sealed class BeforeOne(List<string> seen) : Note(seen);
    [RunAfter(typeof(Two))] internal sealed class AfterTwo(List<string> seen) : Note(seen);
    [RunIn(Phase.Update, Band = SystemBand.EngineLast)] internal sealed class EngineLast(List<string> seen) : Note(seen);
    [RunIn(Phase.Update, Band = SystemBand.EngineFirst)] internal sealed class EngineFirst(List<string> seen) : Note(seen);
    [RunIn(Phase.Late)] internal sealed class Late(List<string> seen) : Note(seen);
    [RunIn(Phase.Input)] internal sealed class Reading(List<string> seen) : Note(seen);
    [RunIn(Phase.Startup)] internal sealed class Startup(List<string> seen) : Note(seen);

    [RunAfter(typeof(Egg))] internal sealed class Chicken : GameSystem { protected override void Update() { } }
    [RunAfter(typeof(Chicken))] internal sealed class Egg : GameSystem { protected override void Update() { } }

    private static void Order()
    {
        using var world = TestWorld();
        var seen = new List<string>();
        var one = world.AddSystem(new One(seen));
        world.AddSystem(new Two(seen));
        world.AddSystem(new BeforeOne(seen));
        world.AddSystem(new AfterTwo(seen));
        world.AddSystem(new EngineLast(seen));
        world.AddSystem(new EngineFirst(seen));
        world.AddSystem(new Late(seen));
        world.AddSystem(new Reading(seen));
        world.AddSystem(new Startup(seen));
        world.Step();
        Check(seen.SequenceEqual(["Startup", "Reading", "EngineFirst", "BeforeOne", "One", "Two", "AfterTwo", "EngineLast", "Late"]),
              "phases in order; within one the band, then before and after, then as added: " + string.Join(", ", seen));
        seen.Clear();
        world.Step();
        Check(!seen.Contains("Startup"), "startup runs once");

        using var circle = TestWorld();
        circle.AddSystem<Chicken>();
        circle.AddSystem<Egg>();
        try
        {
            circle.Step();
            Check(false, "a circle is refused");
        }
        catch (InvalidOperationException circleFound)
        {
            Check(circleFound.Message.Contains("Chicken") && circleFound.Message.Contains("Egg"), "the circle is named");
        }
        Check(Throws<InvalidOperationException>(() => circle.AddSystem(one)), "a system in two worlds");
        seen.Clear();
        world.AddSystem(new One(seen));
        world.Step();
        Check(seen.Count(name => name == "One") == 2, "two of a type both run");
        Check(world.RemoveSystem(one) && !circle.RemoveSystem(one) && one.World == null, "taken out of its world");
    }

    internal abstract class Counting : GameSystem
    {
        public int Runs;

        protected override void Update() => Runs++;
    }

    internal sealed class Pausable : Counting;
    [RunIn(Phase.Update, Pause = PauseBehavior.WhenPaused)] internal sealed class PauseMenu : Counting;
    [RunIn(Phase.Update, Pause = PauseBehavior.Always)] internal sealed class PauseKey : Counting;
    [RunIn(Phase.Fixed)] internal sealed class FixedCounting : Counting;

    private static void Pausing()
    {
        using var world = TestWorld();
        var pausable = world.AddSystem<Pausable>();
        var menu = world.AddSystem<PauseMenu>();
        var key = world.AddSystem<PauseKey>();
        var switchedOff = world.AddSystem(new Pausable { Enabled = false });
        world.Step();
        world.Paused = true;
        world.Step();
        switchedOff.Enabled = true;
        world.Paused = false;
        world.Step();
        Check(pausable.Runs == 2 && menu.Runs == 1 && key.Runs == 3 && switchedOff.Runs == 1, "pause, and a system switched off");
    }

    [RunIn(Phase.Fixed)]
    internal sealed class StepWatch : GameSystem
    {
        public int Steps;
        public bool DeltasRight = true;

        protected override void Update()
        {
            Steps++;
            DeltasRight &= World.InFixedStep && Time.Delta == Time.FixedDelta;
        }
    }

    internal sealed class FrameWatch : GameSystem
    {
        public int Frames;
        public bool DeltasRight = true;

        protected override void Update()
        {
            Frames++;
            DeltasRight &= !World.InFixedStep && MathF.Abs(Time.Delta - FrameSeconds) < Tolerance;
        }
    }

    private static void FixedSteps()
    {
        using var world = TestWorld();
        var steps = world.AddSystem<StepWatch>();
        var frames = world.AddSystem<FrameWatch>();
        const int Frames = 10;
        for (var frame = 0; frame < Frames; frame++) world.Step();
        Check(steps.Steps == Frames * 2 && frames.Frames == Frames, "a thirtieth of a second is two sixtieths: " + steps.Steps);
        Check(steps.DeltasRight && frames.DeltasRight, "the step's delta inside, the frame's outside");
        Check(Math.Abs(world.Time.Elapsed - Frames * FrameSeconds) < Tolerance, "elapsed");

        const float Stall = 1f;
        using var stalled = TestWorld(Stall);
        var stalledSteps = stalled.AddSystem<FixedCounting>();
        stalled.Step();
        var clamped = (int)(FrameTime.DefaultMaxDelta / FrameTime.DefaultFixedDelta);
        Check(stalledSteps.Runs == Math.Min(clamped, FrameTime.DefaultMaxFixedSteps), "a stall clamped, the backlog dropped: " + stalledSteps.Runs);

        using var stopped = TestWorld();
        var stoppedSteps = stopped.AddSystem<FixedCounting>();
        stopped.Time.Scale = 0;
        stopped.Step();
        Check(stoppedSteps.Runs == 0, "scale 0: no steps");
        stopped.Time.StepOnce();
        stopped.Step();
        Check(stoppedSteps.Runs == 1, "step once moves a stopped world one step");

        using var watched = TestWorld();
        var (time, slowSteps) = (watched.Time, watched.AddSystem<FixedCounting>());
        (time.ToolSpeed, time.Scale) = (0.25f, 0.5f);
        for (var frame = 0; frame < 16; frame++) watched.Step();
        Check(Math.Abs(time.UnscaledDelta - FrameSeconds / 4) < Tolerance && Math.Abs(time.Delta - FrameSeconds / 8) < Tolerance && time.Scale == 0.5f,
              $"a tool slows the whole clock, a pause menu's too, and leaves the game's own scale: {time.UnscaledDelta}, {time.Delta}");
        Check(slowSteps.Runs is 3 or 4, $"and the fixed steps with it: {slowSteps.Runs} in the time of thirty-two");
        time.StepOnce();
        watched.Step();
        Check(time.Delta == time.FixedDelta, "one frame of a slowed game is a whole fixed step");
        time.ToolSpeed = 100;
        watched.Step();
        Check(time.UnscaledDelta > FrameTime.DefaultMaxDelta, "and a hurried one is not held to the longest frame");
    }

    /// <summary>Sends a hit of each damage to its target every frame.</summary>
    internal sealed class Hitter(Entity target, params int[] damages) : GameSystem
    {
        protected override void Update()
        {
            foreach (var damage in damages) target.Send(new Hit(damage));
        }
    }

    internal sealed class NextSystem(List<string> heard) : GameSystem
    {
        protected override void Update() => heard.Add("next system");
    }

    [RunIn(Phase.Late)]
    internal sealed class Echoes(Entity target, int times) : GameSystem
    {
        protected override void Update() => target.Send(new Echo(times));
    }

    internal sealed class HalfDone : GameSystem
    {
        protected override void Update()
        {
            World.Messages.Send(default, new Hit(1));
            throw new InvalidOperationException("broken");
        }
    }

    private static void MessagesHeard()
    {
        using var world = TestWorld();
        var heard = new List<string>();
        var target = world.Spawn();
        world.Messages.Handle((Entity to, in Hit hit) => heard.Add($"hit {hit.Damage} on {to.Id.Index}"));
        world.Messages.Handle((Entity to, in Echo echo) =>
        {
            heard.Add($"echo {echo.Remaining}");
            if (echo.Remaining > 0) to.Send(new Echo(echo.Remaining - 1));
        });
        world.AddSystem(new Hitter(target, 3, 5));
        world.AddSystem(new NextSystem(heard));
        world.AddSystem(new Echoes(target, 2));
        world.Step();
        Check(heard.SequenceEqual([$"hit 3 on {target.Id.Index}", $"hit 5 on {target.Id.Index}", "next system", "echo 2", "echo 1", "echo 0"]),
              "heard after the system that sent them, in order, and what handlers send in the same delivery: " + string.Join(", ", heard));

        using var looping = TestWorld();
        looping.Messages.Handle((Entity to, in Echo _) => to.Send(new Echo(0)));
        looping.AddSystem(new Echoes(looping.Spawn(), 0));
        Check(Throws<SystemFailedException>(looping.Step), "a handler answering itself is stopped");

        using var failing = TestWorld();
        var failedHits = 0;
        failing.Messages.Handle((Entity _, in Hit _) => failedHits++);
        var halfDone = failing.AddSystem<HalfDone>();
        try
        {
            failing.Step();
            Check(false, "a failing system throws");
        }
        catch (SystemFailedException failure)
        {
            Check(failure.System == halfDone && failure.Phase == Phase.Update && failure.InnerException is InvalidOperationException
                  && failure.Message.Contains(nameof(HalfDone)), "the failure names its system");
        }
        failing.RemoveSystem(halfDone);
        failing.Step();
        Check(failedHits == 0, "what a failed system sent is not heard");
    }

    [RunIn(Phase.Fixed, Band = SystemBand.EngineLast)]
    internal sealed class Move : GameSystem
    {
        private PreparedQuery _moving = null!;

        protected override void OnAdded() => _moving = World.Entities.Prepare<Position, Velocity>();

        protected override void Update()
        {
            var step = Time.Delta;
            foreach (var chunk in _moving)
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
    }

    private sealed class Mover(List<string> log) : WorldModule
    {
        protected override void Initialize()
        {
            log.Add("mover joins");
            World.AddSystem<Move>();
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
        EntityId mover;
        using (var world = TestWorld())
        {
            world.AddModule(new Mover(log));
            world.AddModule(new Watcher(log));
            Check(Throws<InvalidOperationException>(() => world.AddModule(new Mover(log))), "one module of a type");
            mover = world.Entities.Spawn(new Position(), new Velocity { X = 60, Y = -30 });
            world.Step();
            ref var at = ref world.Entities.Get<Position>(mover);
            Check(MathF.Abs(at.X - 2) < Tolerance && MathF.Abs(at.Y + 1) < Tolerance, "the module's system moved the entity two steps");
            Check(world.Module<Mover>() != null && world.Schedule.SystemsIn(Phase.Fixed).Single() is Move, "the module and its system");
        }
        Check(log.SequenceEqual(["mover joins", "watcher joins, mover is there: True", "watcher goes", "mover goes"]), "modules leave in reverse: " + string.Join(", ", log));
    }

    internal sealed class HitCounter : GameSystem
    {
        public int Hits;

        protected override void OnAdded() => World.Messages.Handle((Entity _, in Hit hit) => Hits += hit.Damage);

        protected override void Update() { }
    }

    private static void NothingAllocated()
    {
        using var world = TestWorld();
        world.AddModule(new Mover([]));
        var target = world.Spawn(new Position(), new Velocity { X = 1 });
        var counter = world.AddSystem<HitCounter>();
        world.AddSystem(new Hitter(target, 1));
        const int WarmUpFrames = 4, MeasuredFrames = 1000;
        for (var frame = 0; frame < WarmUpFrames; frame++) world.Step();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < MeasuredFrames; frame++) world.Step();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && counter.Hits == WarmUpFrames + MeasuredFrames, $"a frame allocates nothing ({allocated} bytes in {MeasuredFrames} frames)");
    }

    private static bool Throws<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return true; }
        return false;
    }

    /// <summary>All tests, in the order they run.</summary>
    private static readonly Action[] Tests =
    [
        Order,
        Pausing,
        FixedSteps,
        MessagesHeard,
        Modules,
        NothingAllocated,
        EntityHandles,
        Tree,
        NamesAndPaths,
        GroupsAndUuids,
        SwitchedOff,
        Death,
        Connections,
        WalksWhileTheTreeChanges,
        HandlesAllocateNothing,
        KeysAndButtons,
        Controllers,
        HeadsetPad,
        Actions,
        FixedClock,
        InputMapFile,
        PlayerInputs,
        PlayerInputsKept,
        WaitsForAKey,
        Fingers,
        Background,
        PointerEventsHeard,
        HandsOfAProject,
        AxesAndWords,
        Settings,
        ConsoleCommands,
        Application,
        ScriptsReachTheGame,
        InputAllocatesNothing,
        FilesBySchemes,
        Credits,
        AssetIds,
        GeneratedAssets,
        PlayerSettingsFile,
        Saves,
        PlacesInTheWorld,
        MemoryForAWhile,
        TextsOfCalls,
        PlacesInAFlatWorld,
        CubicCurves,
        FreeLooks,
        InputLent,
        SeenFromSides,
        ScriptsByType,
        ScenesMadeReady,
        FilesOfFieldsReadAhead,
        ResourcesLoaded,
        ResourcesInTheBackground,
        ImportsRead,
        AssetFieldsRead,
        FilesInFiles,
        DescribedWrittenDown,
        ShaderFilesRead,
        FormatsRead,
        FilesLaidOver,
        ResourcesReadAgain,
        MadeOfOthers,
        ManyReadAgain,
        AssetsFollowed,
        ReadOnceForAll,
        PluginsRegistered,
        PluginsStarted,
        PluginsStopAllTheSame,
        PreparedParts,
        TransformChanges,
        FollowedComponents,
        ScenesWrittenAndRead,
        ListsOfThingsWrittenAndRead,
        MadeInMemoryIsLeftOut,
        OldScenesRead,
        ChangesInsideInstances,
        PluginsOffKeepTheirComponents,
        EntitiesNotSaved,
        Prefabs,
        NamesInFiles,
        WorkGoesInTurns,
        ConsoleDoesNotHoldTheGame,
        PartsOfFrames,
        SceneInSteps,
        LayersComeAndGo,
        NewProjects,
        OlderProjectsForIdes,
        ProjectsNameAnotherEngine,
        () => PluginsForProjects(isOlder: false),
        () => PluginsForProjects(isOlder: true),
        StarterOfAnother,
        GraphicsCaptured,
        FlatLayersApart,
        HeldStill,
        PaceOutOfSight,
        ProjectObeyed,
        SettingsExplained,
        ProjectWrittenBack,
        MainSceneOpened,
        StillWorldLooked,
        PlayedAsAsked,
        StartPlaces,
        StartChangedByATool,
        SupervisedOverAStream,
        SupervisorThatDoesNotRead,
        StretchPlaced,
        StretchDrawn,
        WindowAsAsked,
        OtherBackendsTried,
        PluginsSayWhatDrawsBest,
        PointerLocked,
        FramesShownElsewhere,
        WindowUnseen,
        ShadersKeptOnDisk,
        PipelinesKeptOnDisk,
        UnusedShadersTrimmed,
        KeptOnDisk,
        KeptWhereToldAndMemorySaid, EarlierCallsAreReady,
        MadeAheadIsFoundAndCopied,
        ScenesDrawnForAnExport,
        ScriptsRun,
        ScriptsChooseTheirHooks,
        ScriptsStartAgain, ScriptsStop,
        ScriptsAddedAndHeard,
        ScriptFailures,
        ScriptsAllocateNothing,
        ScriptInput,
        ScriptMessages,
        ScriptsWait,
        ScriptTypesTyped,
        ScriptsSavedAndLoaded,
        ScriptScenesKeptAndRefused,
        ScriptsMadeOtherwise,
        ScriptsOnInstances,
        EveryComponentByName,
        WhatAWorldHas,
        OneFieldGiven,
        OneSwitch,
        FormerNamesRead,
        EnumsWithGaps,
        EveryFieldOfAScript,
        FormerNamesClaimedTwice,
        // Before the tests' own code is read a second time, whose tables then stand for it.
        MarkedMethods,
        PartsPointedAt,
        ConnectionsCall,
        ConnectionsComeAfterCode,
        ConnectionsKept,
        OldConnectionsKept,
        ConnectionsInInstances,
        ConnectionsOfLayers,
        ConnectionsFollow,
        ConnectionsAllocateNothing,
        FaultsListed,
        WrongScriptsPlayed,
        ReadWithoutCode,
        WorldLetsGoOfItsFiles,
        WorldLetsGoOfTheFilesOfItsLayers,
        OpeningGivenUpLetsGoOfItsFiles,
        ChangedSceneLetsGoOfItsFiles,
    ];

    /// <summary>Runs all, or with "2/3" the second third of them, so that several of these programs share them out.</summary>
    private static int Main(string[] args)
    {
        if (args is [CallsLate, ..])
        {
            CallLate(args);
            return 0;
        }
        // A part of all, as "2/4", or those that are named.
        int[] part = [.. (args is [var asked] && asked.Contains('/') ? asked : "1/1").Split('/').Select(int.Parse)];
        var (first, end) = (Tests.Length * (part[0] - 1) / part[1], Tests.Length * part[0] / part[1]);
        foreach (var test in args.Length == 0 || args[0].Contains('/') ? Tests[first..end] : Tests.Where(test => args.Contains(test.Method.Name)))
        {
            var started = Stopwatch.GetTimestamp();
            test();
            if (Stopwatch.GetElapsedTime(started) is { TotalSeconds: >= WorthTelling } time) Console.WriteLine($"{test.Method.Name} took {time.TotalSeconds:0.0} s");
        }
        Console.WriteLine($"Fluxion.Core: {_checks} checks passed");
        RemoveRunFolder();
        return 0;
    }
}
