// SPDX-License-Identifier: MIT OR Apache-2.0
// A game that was started as an ordinary program and is told by an editor to go on in newer code of its projects: both ends of the wire are here.
extern alias game;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Play;
using LiveHost = game::Fluxion.PlayJoin.Live.LiveHost;

internal static class TakenRun
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private const int ManyTimes = 30;

    /// <summary>What the game's Plugins project has.</summary>
    private const string Grounds = """
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;

        namespace Grounds;

        [Component] public struct Pole
        {
            public int Rings;
            //2 public float Height = 2;
            //2 public Pole() { }
        }
        """;

    /// <summary>The game, which uses it.</summary>
    private const string Meadow = """
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;
        using Grounds;
        using System.Threading.Tasks;

        namespace Meadow;

        public sealed class Walker : Script
        {
            public static TaskCompletionSource Gate = new();
            public int Steps;
            //2 public string Song = "new";
            public int Opened;
            protected override void OnStart()
            {
                Open();
                Pass();
            }
            private async void Open() { await Wait(1000); Opened++; }
            private async void Pass() { await Gate.Task; var me = Entity; me.Name = "walked by older code"; }
            protected override void OnUpdate(float delta)
            {
                //1 Steps++;
                //2 Steps += 100;
            }
            protected override void OnReloaded() => Entity.Get<Pole>().Value.Rings++;
        }

        [RunIn(Phase.Update)]
        public sealed class Counter : GameSystem
        {
            public static int Made, Frames;
            public Counter() => Made++;
            protected override void Update() => Frames++;
        }

        public static class Make
        {
            public static void Walk(Entity entity)
            {
                entity.Add(new Pole { Rings = 3 });
                entity.AddScript(new Walker { Steps = 7 });
            }

            public static void Count(Entity entity) => entity.World.AddSystem(new Counter());

            public static int Rings(Entity entity) => entity.Get<Pole>().Value.Rings;
            //2 public static float Height(Entity entity) => 2;
        }
        """;

    public sealed class Level : GameState;

    private static string Of(string source, int version) =>
        string.Join('\n', source.Split('\n').Select(line => line.TrimStart() is ['/', '/', var mark and ('1' or '2'), ..] ? mark - '0' == version ? line.TrimStart()[4..] : "" : line));

    public static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("Fluxion newer code Égi út ").FullName;
        byte[] grounds = Game.CompileSource("Grounds", Of(Grounds, 1)), taller = Game.CompileSource("Grounds", Of(Grounds, 2));
        // As a program has what it was started with.
        AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(grounds));
        var meadow = Game.CompileSource("Meadow", Of(Meadow, 1), grounds);
        AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(meadow));
        foreach (var name in (string[])["Grounds", "Meadow"]) RuntimeHelpers.RunModuleConstructor(Newest(name).ManifestModule.ModuleHandle);

        using var application = new GameApplication(GameApplicationOptions.FromArguments([], new() { Backend = Fluxion.Platform.Backend.None, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user") }));
        using var live = new LiveGame();
        application.SetState(new Level());
        var host = LiveHost.Join(application, live.Pipe);
        void Until(Func<bool> isSo, string what)
        {
            var watch = Stopwatch.StartNew();
            while (!isSo())
            {
                if (watch.Elapsed > Patience) throw new TimeoutException("waited in vain until " + what);
                application.RunFrame();
                Thread.Sleep(1);
            }
        }
        var saves = 0;
        string[] Save(byte[] ofGrounds, byte[] ofMeadow)
        {
            var place = Directory.CreateDirectory(Path.Combine(folder, "code", $"{++saves}")).FullName;
            string[] files = [Path.Combine(place, "Grounds.dll"), Path.Combine(place, "Meadow.dll")];
            File.WriteAllBytes(files[0], ofGrounds);
            File.WriteAllBytes(files[1], ofMeadow);
            return files;
        }
        LiveCode Take(byte[] ofGrounds, byte[] ofMeadow)
        {
            var taken = live.TakeCodeAsync(Save(ofGrounds, ofMeadow));
            Until(() => taken.IsCompleted, "the code is taken in");
            return taken.Result;
        }

        try
        {
            Until(() => live.State.World > 0, "the game joins");
            check(live.Can("code"), "a game that runs by the JIT says that it takes code");
            var walker = application.State!.World.Spawn();
            Call("Walk", walker);
            Call("Count", walker);
            for (var frame = 0; frame < 3; frame++) application.RunFrame();
            check(Field(walker, "Steps") is int and > 7, "it runs");

            check(Take(grounds, meadow) is { IsNewer: false, Wrong: null, Objects: 0, Lost: [] }, "what is as it runs is left alone");
            check(Newest("Meadow").IsCollectible is false, "and nothing was loaded");

            // The game alone.
            var gate = (TaskCompletionSource)Newest("Meadow").GetType("Meadow.Walker")!.GetField("Gate")!.GetValue(null)!;
            var newer = Game.CompileSource("Meadow", Of(Meadow, 2), grounds);
            var steps = (int)Field(walker, "Steps")!;
            var took = Take(grounds, newer);
            check(took is { IsNewer: true, Wrong: null, Components: 0 } && took.Objects >= 2, $"the script and the system were made again: {took}");
            check(took.Lost is ["a wait of Walker.Open ended"], "what waited has ended: " + string.Join("; ", took.Lost));
            check(Field(walker, "Song") is "new" && Field(walker, "Steps") is int now && now >= steps && (int)Call("Rings", walker)! == 4, "its fields are as they were, new ones as the code has them, and it was told");
            application.RunFrame();
            check((int)Field(walker, "Steps")! >= steps + 100, "the newer code runs");
            check(!Newest("Grounds").IsCollectible, "what did not change goes on as it is");
            gate.SetResult();
            Thread.Sleep(50);
            for (var frame = 0; frame < 3; frame++) application.RunFrame();
            check(walker.Name != "walked by older code", "a task that ends later brings no older code back");

            // The project that the game uses: the game, as it was, is of the older one's types.
            var newerStill = Game.CompileSource("Meadow", Of(Meadow, 2), taller);
            took = Take(taller, newerStill);
            check(took is { IsNewer: true, Wrong: null, Components: 1 } && took.Objects >= 2, $"both were taken in, with a component whose fields changed: {took}");
            check((int)Call("Rings", walker)! == 5 && Newest("Grounds").IsCollectible, "what was in it is there yet");

            // Another world has the newest code alone.
            application.SetState(new Level());
            application.RunFrame();
            Call("Count", application.State!.World.Spawn());
            application.RunFrame();
            var before = Counted();
            application.RunFrame();
            check(Counted() is var after && after[^1] == before[^1] + 1 && after.SkipLast(1).SequenceEqual(before.SkipLast(1)), $"a new world runs the newest system, and none of the older code: {string.Join(", ", before)} to {string.Join(", ", after)}");
            check(ScriptTypes.Find("Meadow.Walker")!.Type.Assembly == Newest("Meadow"), "a scene's script is of the newest");
            check(ScriptTypes.All.Count(type => type.Type.FullName == "Meadow.Walker") == 1, "and stands in the lists once");

            // What cannot be taken in.
            check(Take(taller, [1, 2, 3]) is { IsNewer: false, Wrong.Length: > 0 }, "what is no code is refused");
            var needy = Game.CompileSource("Meadow", "public static class Needs { public static object It = new Elsewhere.Thing(); }", Game.CompileSource("Elsewhere", "namespace Elsewhere; public sealed class Thing;"));
            took = Take(taller, needy);
            check(took is { IsNewer: false, Wrong: "Meadow uses Elsewhere, which this game was not started with" }, "what needs more than the program has: " + took.Wrong);
            check(ScriptTypes.Find("Meadow.Walker")!.Type.Assembly == Newest("Meadow"), "the game goes on in what it had");

            // Over and over.
            var warnings = new Warnings();
            Log.AddWriter(warnings);
            Call("Walk", application.State!.World.Spawn());
            var (longest, all) = (0.0, 0.0);
            for (var time = 0; time < ManyTimes; time++)
            {
                took = Take(taller, Game.CompileSource("Meadow", Of(Meadow, 2) + $"\n// {time}\npublic static class Time {{ public const int It = {time}; }}", taller));
                if (!took.IsNewer) break;
                (longest, all) = (Math.Max(longest, took.Seconds), all + took.Seconds);
            }
            Log.RemoveWriter(warnings);
            check(took.IsNewer && took.Lost is ["a wait of Walker.Open ended"] == false, "after many times too: " + took.Wrong);
            check(warnings.Heard == 0, "the older code is let go of");
            Console.WriteLine($"newer code taken into a running game: {all / ManyTimes * 1000:F0} ms, at most {longest * 1000:F0}");
        }
        finally
        {
            host.Dispose();
        }
        live.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private sealed class Warnings : LogWriter
    {
        public int Heard;

        public override void Write(in LogEntry entry)
        {
            if (entry.Text.Contains("still in memory", StringComparison.Ordinal)) Heard++;
        }
    }

    /// <summary>How often the system of each code that is in memory ran, the newest's last.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int[] Counted() => [.. AppDomain.CurrentDomain.GetAssemblies().Where(assembly => assembly.GetName().Name == "Meadow").Select(assembly => (int)assembly.GetType("Meadow.Counter")!.GetField("Frames")!.GetValue(null)!)];

    private static Assembly Newest(string name) => AppDomain.CurrentDomain.GetAssemblies().Last(assembly => assembly.GetName().Name == name);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object? Call(string name, Entity entity) => Newest("Meadow").GetType("Meadow.Make")!.GetMethod(name)!.Invoke(null, [entity]);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object? Field(Entity entity, string name) => entity.Scripts[0] is var script ? script.GetType().GetField(name)?.GetValue(script) : null;
}
