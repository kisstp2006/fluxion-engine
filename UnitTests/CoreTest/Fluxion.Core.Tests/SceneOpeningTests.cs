// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.Tests.Scenes;
using Fluxion.Core.World;
using Fluxion.Id;

namespace Fluxion.Core.Tests.Scenes
{
    /// <summary>Tells what it sees of the world as it is made, starts and runs.</summary>
    public sealed class Newcomer : Script
    {
        public static int Starts, Updates;
        public static bool FoundTheLast;
        protected override void OnStart()
        {
            Starts++;
            FoundTheLast = !World.FindByName("The last").IsNone;
        }
        protected override void OnUpdate(float delta) => Updates++;
    }
}

/// <summary>A scene opened over many frames: the same as at once, not seen before it is whole, and gone without a trace when it is let go.</summary>
internal static partial class Program
{
    /// <summary>What a scene on its way may show a system: the entities with a component that every part of it has.</summary>
    internal sealed class CountsMarked : GameSystem
    {
        public int Seen;
        protected override void Update()
        {
            foreach (var row in World.Entities.Query<Marked>()) Seen += row.Length;
        }
    }

    /// <summary>The level of the islands with what else a scene can have: something switched off, a group, an old connection, an unknown
    /// component, a script and, where <paramref name="isFaulty"/>, faults.</summary>
    private static byte[] BusyLevel(GameFiles files, bool isFaulty)
    {
        var level = Encoding.UTF8.GetString(files.ReadBytes("res://level.json"));
        var more = """
              { "uuid": "50000000-0000-4000-8000-000000000001", "name": "Off", "enabled": false, "Marked": {}, "groups": ["land"], "Unheard": { "of": 3 } },
              { "uuid": "50000000-0000-4000-8000-000000000002", "parent": "50000000-0000-4000-8000-000000000001", "name": "Below", "Marked": {} },
              { "uuid": "50000000-0000-4000-8000-000000000003", "name": "Hidden hut", "instance": "res://hut.json", "enabled": false },
              { "uuid": "50000000-0000-4000-8000-000000000004", "name": "Player", "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.Newcomer" } ], "groups": ["land"] },
            """;
        if (isFaulty)
            more += """
              { "uuid": "50000000-0000-4000-8000-000000000005", "name": "Lost", "instance": "res://nowhere.json", "Placed": { "x": 2 } },
              { "uuid": "50000000-0000-4000-8000-000000000006", "name": "Lost cellar", "SceneLayer": { "scene": "res://nowhere.json" }, "Placed": { "x": "wide" } },
            """;
        more += """{ "uuid": "50000000-0000-4000-8000-000000000007", "name": "The last", "Marked": {} }""";
        return Encoding.UTF8.GetBytes(level[..level.LastIndexOf(']')] + ", " + more + " ] }");
    }

    /// <summary>Goes on with an opening a step at a time, with <paramref name="between"/> after each; how many steps there were.</summary>
    private static int StepByStep(SceneOpening opening, ResourceManager resources, Action between)
    {
        const int MostSeconds = 20;
        var (steps, before, started) = (0, 0f, Stopwatch.GetTimestamp());
        for (; !opening.Continue(TimeSpan.Zero); steps++)
        {
            resources.Update();
            // Its files are read by others, which have the processor meanwhile.
            if (opening.Progress == 0) Thread.Sleep(1);
            Check(Stopwatch.GetElapsedTime(started).TotalSeconds < MostSeconds && !opening.Finished && opening.Roots.Count == 0, "a scene on its way says so");
            Check(opening.Progress >= before && opening.Progress <= 1, $"it gets on: {before} and then {opening.Progress}");
            before = opening.Progress;
            between();
        }
        Check(opening is { Finished: true, Progress: 1, Current: null } && opening.Continue(TimeSpan.Zero), "a scene that is there says so");
        return steps;
    }

    private static void SceneInSteps()
    {
        OpensTheSame();
        SeenWholeOrNotAtAll();
        LayersWaitForTheirScene();
        LetGoHalfWay();
        ClearedMeanwhile();
        LetGoStartsNothing();
        FaultyInSteps();
        LargeSceneInSteps();
    }

    private static void OpensTheSame()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        foreach (var (what, isFaulty, isEditors, byDistance) in new[] { ("a tool's", false, false, false), ("a game's", false, false, true), ("an editor's", true, true, false), ("a faulty tool's", true, false, false) })
        {
            var text = BusyLevel(files, isFaulty);
            (string Saved, string Problems, int Roots, int Steps) Opened(Func<GameWorld, SceneLoadOptions, (int Roots, int Steps)> open)
            {
                using var world = new GameWorld();
                var problems = isFaulty ? new List<SceneProblem>() : null;
                var (roots, steps) = open(world, new SceneLoadOptions { Files = files, Resources = resources, WithoutCode = isEditors, LayersByDistance = byDistance, Problems = problems });
                return (Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources })), string.Join('\n', problems ?? []), roots, steps);
            }
            var atOnce = Opened((world, options) => (Scene.Load(world, text, options, "level.json").Count, 0));
            var inSteps = Opened((world, options) =>
            {
                using var opening = Scene.Begin(world, text, options, "level.json");
                var steps = StepByStep(opening, resources, () => { });
                return (opening.Roots.Count, steps);
            });
            Same(atOnce.Saved, inSteps.Saved, $"{what} scene opened in steps is saved as one opened at once");
            Same(atOnce.Problems, inSteps.Problems, $"{what} scene has the same problems");
            Check(atOnce.Roots == inSteps.Roots && inSteps.Steps > 20 && isFaulty == (atOnce.Problems.Length > 0), $"{what} scene has {inSteps.Roots} roots in {inSteps.Steps} steps, and {atOnce.Roots} at once");
        }
    }

    private static void SeenWholeOrNotAtAll()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var counts = new CountsMarked();
        world.AddSystem(counts);
        var saving = new SceneSaveOptions { Resources = resources };
        world.Spawn().Name = "Here before";
        var alone = Encoding.UTF8.GetString(Scene.Save(world, saving));
        (Newcomer.Starts, Newcomer.Updates) = (0, 0);

        using var opening = Scene.Begin(world, BusyLevel(files, isFaulty: false), new SceneLoadOptions { Files = files, Resources = resources }, "level.json");
        var steps = StepByStep(opening, resources, () =>
        {
            world.Step();
            Check(counts.Seen == 0 && Newcomer.Starts == 0 && Newcomer.Updates == 0, $"no system and no script sees a scene that is half made: {counts.Seen} seen, {Newcomer.Starts} started, {Newcomer.Updates} updated at {opening.Progress}");
            Check(world.FindByName("Player").IsNone && world.FindPath("Player").IsNone && world.FindUuid(Uuid.Parse(Player)).IsNone && world.Groups["land"].Count == 0
                && world.FindByName("Here before") is { IsNone: false }, "nothing of it is found");
        });
        Same(alone, Saved2(), "a world saved while a scene is on its way has nothing of it");
        world.Step();
        Check(counts.Seen > 0 && Newcomer.Starts == 1 && Newcomer.Updates == 1 && Newcomer.FoundTheLast, $"after its {steps} steps all of it runs, and starts in a world that is whole");
        Check(world.FindUuid(Uuid.Parse(Player)) is { IsNone: false, IsActive: true } && world.Groups["land"].Count == 3, "and is found");
        var off = world.FindByName("Off");
        Check(off is { IsNone: false, Enabled: false } && !world.FindPath("Off/Below").IsActive && world.FindPath("Off/Below").Enabled
            && world.FindByName("Hidden hut") is { IsNone: false, Enabled: false }, "what the scene has switched off stays off");
        off.Enabled = true;
        Check(world.FindPath("Off/Below").IsActive, "and comes on with what hangs from it");

        string Saved2()
        {
            using var other = new GameWorld();
            other.Spawn().Name = "Here before";
            using var second = Scene.Begin(other, BusyLevel(files, isFaulty: false), new SceneLoadOptions { Files = files, Resources = resources }, "level.json");
            for (var step = 0; second.Progress < 0.8f; step++)
            {
                second.Continue(TimeSpan.Zero);
                resources.Update();
            }
            return Encoding.UTF8.GetString(Scene.Save(other, saving)).Replace(other.FindByName("Here before").Uuid.ToString(), world.FindByName("Here before").Uuid.ToString());
        }
    }

    private static void LayersWaitForTheirScene()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var layers = world.ModuleOrAdd<SceneLayers>();
        layers.AddViewpoint(world.Spawn(Transform3D.At(500, 0, 0)));
        using var opening = Scene.Begin(world, files.ReadBytes("res://level.json"), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "level.json");
        StepByStep(opening, resources, () =>
        {
            world.Step();
            Check(layers.Layers.All(static layer => layer.State is LayerState.Away or LayerState.Here), "no layer of a scene on its way comes or goes");
        });
        var island = layers.Of(world.FindUuid(Uuid.Parse(Island)))!;
        Check(island.State == LayerState.Away && island.Entity.Enabled, "the far island is not there yet, and is on");
        Check(RunsUntil(world, resources, () => island.IsHere) && island.Entity.IsActive && !world.FindUuid(Uuid.Parse(InsideOf(Island, Palm))).IsNone, "it comes once the scene is there");
    }

    private static void LetGoHalfWay()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        world.Spawn().Name = "Here before";
        var (text, options) = (BusyLevel(files, isFaulty: false), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true });
        var isDone = false;
        for (var most = 0; !isDone; most++)
        {
            var opening = Scene.Begin(world, text, options, "level.json");
            for (var step = 0; step < most && !isDone;)
            {
                var before = opening.Progress;
                isDone = opening.Continue(TimeSpan.Zero);
                resources.Update();
                if (opening.Progress != before) step++;
            }
            if (isDone) break;
            opening.Dispose();
            opening.Dispose();
            world.Step();
            Check(world.Entities.Count == 1 && world.ModuleOrAdd<SceneLayers>().Layers.Count() == 0, $"after {most} steps it is let go, and {world.Entities.Count - 1} entities are left");
            Check(Throws<ObjectDisposedException>(() => opening.Continue(TimeSpan.Zero)), "one let go does not go on");
        }
        Check(!world.FindUuid(Uuid.Parse(Player)).IsNone, "the scene opens after all that with its own UUIDs");
    }

    /// <summary>A game takes its old level away while the next is on its way, which it does not see yet.</summary>
    private static void ClearedMeanwhile()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var holder = world.Spawn();
        holder.Name = "Holder";
        using var opening = Scene.Begin(world, BusyLevel(files, isFaulty: false), new SceneLoadOptions { Files = files, Resources = resources }, "level.json");
        StepByStep(opening, resources, () =>
        {
            var level = world.Spawn();
            level.SetParent(holder);
            Check(world.Roots.Count == 1 && world.Roots[0] == holder && world.Roots[1].IsNone, $"at {opening.Progress} the roots are what was there before");
            foreach (var root in world.Roots)
                foreach (var child in root.Children) child.Despawn();
            Check(holder.IsAlive && holder.Children.Count == 0, "what was there goes");
        });
        foreach (var root in world.Roots) Check(root == holder || opening.Roots.Contains(root), "once it is there its roots are the world's");
        Check(!world.FindUuid(Uuid.Parse(Player)).IsNone && world.Roots.Count == opening.Roots.Count + 1, "and the next level is whole");
    }

    /// <summary>A script whose entity went before it could start never starts.</summary>
    private static void LetGoStartsNothing()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var many = string.Join(",", Enumerable.Range(0, 200).Select(static _ => """{ "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.Newcomer" } ] }"""));
        var text = Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{many}} ] }""");
        foreach (var isWithParent in new[] { false, true })
        {
            using var world = new GameWorld();
            Newcomer.Starts = 0;
            var parent = world.Spawn();
            var opening = Scene.Begin(world, text, new SceneLoadOptions { Files = files, Resources = resources, Parent = isWithParent ? parent.Id : default });
            while (opening.Progress < 0.9f)
            {
                opening.Continue(TimeSpan.Zero);
                resources.Update();
            }
            world.Step();
            var acts = new ActsOnce(isWithParent ? parent.Despawn : opening.Dispose);
            world.AddSystem(acts);
            for (var frame = 0; frame < 3; frame++) world.Step();
            opening.Dispose();
            world.Step();
            Check(Newcomer.Starts == 0, $"no script of a scene that was let go starts: {Newcomer.Starts} did");
        }
        using var other = new GameWorld();
        Script? script = null;
        other.AddSystem(new ActsOnce(() =>
        {
            var entity = other.Spawn();
            script = entity.AddScript<Newcomer>();
            entity.Despawn();
        }));
        for (var frame = 0; frame < 3; frame++) other.Step();
        Check(Newcomer.Starts == 0, "nor one that came and went in a frame");
        other.Spawn().AddScript(script!);
        other.Step();
        Check(Newcomer.Starts == 1, "put on another it starts, once");
    }

    /// <summary>Does one thing in the first frame it is there.</summary>
    internal sealed class ActsOnce(Action act) : GameSystem
    {
        private bool _isDone;
        protected override void Update()
        {
            if (!_isDone) act();
            _isDone = true;
        }
    }

    private static void FaultyInSteps()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var text = BusyLevel(files, isFaulty: true);
        string Wrong(Action open)
        {
            try
            {
                open();
                return "";
            }
            catch (SceneException wrong)
            {
                return wrong.Message;
            }
        }
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        var atOnce = Wrong(() => Scene.Load(world, text, options));
        var inSteps = Wrong(() =>
        {
            using var opening = Scene.Begin(world, text, options);
            StepByStep(opening, resources, () => { });
        });
        Check(atOnce.Length > 0 && atOnce == inSteps, $"what is wrong is thrown in steps as at once: {atOnce} and {inSteps}");
        Check(Wrong(() => Scene.Begin(world, "[]"u8.ToArray(), options).Continue(Timeout.InfiniteTimeSpan)).Length > 0, "so is what is no scene");
        Check(world.Entities.Count == 0, "and nothing is left");

        // One with more entities than are found in a step, and what stands beside them after that.
        const int Many = 2500;
        var many = string.Join(",\n", Enumerable.Range(0, Many).Select(at => $$"""{ "uuid": "{{new Uuid(BitConverter.GetBytes((Int128)(at + 1)))}}", "name": "Post {{at}}", "Placed": { "x": {{at}} } }"""));
        var old = """{ "from": "a", "to": "b" }""";
        Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{many}} ], "connections": [ {{old}} ] }"""), options);
        Check(world.Entities.Count == Many && Enumerable.Range(0, Many).All(at => world.FindByName($"Post {at}").Get<Placed>().Value.Position.X == at), "a scene found in several steps is whole");
        Check(Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 })).Contains(old), "with what stands after its entities");
        var brokenAt = Wrong(() => Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{many}}, {{'\n'}} { "name" "Broken" } ] }"""), options));
        Check(brokenAt.Contains($"LineNumber: {Many}"), "a mistake late in the text is said at its place: " + brokenAt);
    }

    /// <summary>A large scene holds no frame for long, and opened at once takes no longer than its steps together.</summary>
    private static void LargeSceneInSteps()
    {
        const int Huts = 6000, Rounds = 3;
        const double MostMilliseconds = 60;
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var entities = Enumerable.Range(1, Huts).Select(at => $$"""{ "uuid": "{{new Uuid(BitConverter.GetBytes((Int128)at))}}", "name": "Hut {{at}}", "instance": "res://hut.json", "Transform3D": { "position": { "x": {{at}} } } }""");
        var text = Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{string.Join(", ", entities)}} ] }""");
        foreach (var isStill in new[] { true, false })
        {
            var options = new SceneLoadOptions { Files = files, Resources = resources, WithoutCode = isStill };
            double Whole()
            {
                using var world = new GameWorld();
                var started = Stopwatch.GetTimestamp();
                Scene.Load(world, text, options);
                return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
            var atOnce = Math.Min(Whole(), Whole());
            // The first time over, much of it is the making of the code itself.
            InSteps();
            // The best of some: whatever else the computer does meanwhile is not the scene's.
            var (longest, last, sum) = Enumerable.Range(0, Rounds).Select(_ => InSteps()).MinBy(run => run.Longest);
            Console.WriteLine($"{Huts} huts {(isStill ? "in a still world" : "in a running world")}: {atOnce:0.0} ms at once, {sum:0.0} ms in steps of 1 ms, the longest {longest:0.0} ms and the last {last:0.0} ms");
            if (isStill) Check(longest < MostMilliseconds, $"no step of a large scene takes {longest} ms");

            (double Longest, double Last, double Sum) InSteps()
            {
                using var world = new GameWorld();
                using var opening = Scene.Begin(world, text, options);
                var (longest, last, sum) = (0.0, 0.0, 0.0);
                for (var isDone = false; !isDone; resources.Update())
                {
                    var started = Stopwatch.GetTimestamp();
                    isDone = opening.Continue(TimeSpan.FromMilliseconds(1));
                    last = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    (longest, sum) = (Math.Max(longest, last), sum + last);
                }
                return (longest, last, sum);
            }
        }
    }
}
