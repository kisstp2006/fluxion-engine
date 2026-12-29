// SPDX-License-Identifier: MIT OR Apache-2.0
// Timelines and clips that play while the game's code is taken in anew: they go on with the newer code's components, and a kind of track that is gone
// with the older code is told of.
using System.Runtime.CompilerServices;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Plugins.Scripting;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Scripting;

internal static class TimelineRun
{
    private const float Eighth = 0.125f;

    private const string Source = """
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;
        using Fluxion.Plugins.Timeline;
        using Fluxion.Plugins.Timeline.Playing;
        using Fluxion.Plugins.Timeline.Tracks;

        namespace Stages;

        public enum Cloth { Plain, Velvet }

        [Component] public struct Curtain
        {
            //2 public float Weight;
            public float Open;
            public Cloth Cloth;
        }

        public sealed class ShakeTrack(string kind) : TimelineTrack
        {
            public override string Kind => kind;
            protected override void Read(TimelineObject json) { }
            protected override void Write(TimelineWriter json) { }
            protected override TrackPlaying? Bind(TrackBinder binder) => null;
        }

        public sealed class Usher : Script
        {
            protected override void OnReloaded() => TimelineTrackKinds.Add("nod", static () => new ShakeTrack("nod"));
        }

        public static class Make
        {
            public static void Hang(Entity entity) => entity.Add(new Curtain { Open = 0.25f });
            public static float Open(Entity entity) => entity.Get<Curtain>().Value.Open;
            public static bool IsVelvet(Entity entity) => entity.Get<Curtain>().Value.Cloth == Cloth.Velvet;
            public static void AddKinds(Entity entity)
            {
                entity.AddScript(new Usher());
                foreach (var kind in (string[])["shake", "nod"]) TimelineTrackKinds.Add(kind, () => new ShakeTrack(kind));
            }
        }
        """;

    public sealed class Level : GameState;

    private sealed class Heard(List<string> said) : LogWriter
    {
        public override void Write(in LogEntry entry) => said.Add(entry.Text);
    }

    private static byte[] Compile(int version) =>
        Game.CompileSource("Stages", string.Join('\n', Source.Split('\n').Select(line => line.TrimStart() is ['/', '/', '2', ..] ? version == 2 ? line.TrimStart()[4..] : "" : line)));

    public static void Run(Action<bool, string> check)
    {
        foreach (var plugin in (Type[])[typeof(AnimationPlayer), typeof(Fluxion.Renderer2D.Transform2D), typeof(TimelinePlayer)]) RuntimeHelpers.RunModuleConstructor(plugin.Module.ModuleHandle);
        var folder = Directory.CreateTempSubdirectory("fluxion-timeline-run").FullName;
        var said = new List<string>();
        var heard = new Heard(said);
        try
        {
            using var scripting = new ScriptingHost();
            using var application = new GameApplication(new GameApplicationOptions
            {
                Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
                Plugins = ["Animation", "Renderer2D", "Timeline"], FixedFrameSeconds = Eighth, ShowConsole = false,
            });
            application.SetState(new Level());
            scripting.CSharp.Attach(application);
            check(scripting.Host.Load(Path.Combine(folder, "Stages.csproj"), Compile(1), out var module) == ScriptingStatus.Ok, "a game whose component a timeline moves loads");
            object? Call(string name, Entity entity) => scripting.CSharp.CodeOf(module)!.Assembly.GetType("Stages.Make")!.GetMethod(name)!.Invoke(null, [entity]);
            void Frames(int count)
            {
                for (var frame = 0; frame < count; frame++) application.RunFrame();
            }

            const string Clip = """{ "fluxion_animation": 1, "animations": [ { "name": "open", "length": 8, "tracks": [ { "target": "", "property": "Stages.Curtain.Open", "keys": [ { "time": 0, "value": 0 }, { "time": 8, "value": 8 } ] } ] } ] }""";
            File.WriteAllText(Path.Combine(folder, "open.anim"), Clip);
            var library = application.Files.Assets.EnsureId("res://open.anim").ToString();
            var clips = application.Resources.Load<AnimationLibrary>(library);
            var world = application.State!.World;
            Entity Hang()
            {
                var made = world.Spawn();
                Call("Hang", made);
                return made;
            }
            Entity Play(TimelineTrack track)
            {
                track.Id = "a";
                var made = Hang();
                made.Add(TimelinePlayer.Of(application.Resources.Add($"{track.Kind}.timeline", new Timeline { Length = 8, Tracks = { track } }), autoplay: true));
                return made;
            }
            var byKeys = Play(new PropertyTrack("Stages.Curtain.Open") { Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(8, 8f) } });
            var byClip = Play(new ClipTrack { Blocks = { new ClipBlock { Library = library, Clip = "open" } } });
            var byPlayer = Hang();
            var player = AnimationPlayer.Of(clips);
            player.Play(0, blend: 0);
            byPlayer.Add(player);
            Call("AddKinds", world.Spawn());
            Frames(4);
            foreach (var (entity, what) in ((Entity, string)[])[(byKeys, "keys"), (byClip, "a clip of a timeline"), (byPlayer, "a player")])
                check(Call("Open", entity) is 0.5f, $"{what} move a component of the game: {Call("Open", entity)}");
            check(TimelineTrackKinds.Make("shake")?.Kind == "shake", "the game has kinds of tracks of its own");

            Log.AddWriter(heard);
            check(scripting.Host.Reload(module, Compile(2)) == ScriptingStatus.Ok, "newer code with another field in the component loads");
            Frames(4);
            foreach (var (entity, what) in ((Entity, string)[])[(byKeys, "keys"), (byClip, "a clip of a timeline"), (byPlayer, "a player")])
                check(Call("Open", entity) is 1f, $"{what} go on moving it as it is now: {Call("Open", entity)}");
            var code = scripting.CSharp.CodeOf(module)!.Assembly;
            check(TimelineTrackKinds.Make("nod") is { } nod && nod.GetType().Assembly == code, "a kind of track that is added again as the code is reloaded is the newer one");
            check(TimelineTrackKinds.Make("shake") is null && said.Count(line => line.Contains("shake") && line.Contains("OnReloaded")) == 1 && !said.Any(line => line.Contains("nod")),
                "of one that is not, a person is told what to do: " + string.Join("; ", said));
            scripting.CSharp.Detach(application);
        }
        finally
        {
            Log.RemoveWriter(heard);
            try { Directory.Delete(folder, recursive: true); } catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
        }
    }
}
