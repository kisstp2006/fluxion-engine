// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Animation.Clips;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Files that a person or a merge has damaged: something is said of them, the rest plays, and the game goes on.</summary>
internal static class DamageTests
{
    private const string Hero = "8f0c7a4e-1b2d-4c3e-9f50-a1b2c3d4e5f6";

    /// <summary>What a value of a good file is changed into, one at a time; null takes it out. The last is half of a letter that needs two.</summary>
    private static readonly string?[] Wrong = [null, "null", "true", "-1", "1e30", "1e-30", "1e999", "\"#12\"", "[]", "[1e999, 0]", "[0, [1e999, 1, 1]]", "{ \"x\": \"far\" }", "\"\\ud800\""];

    /// <summary>How far it goes from one damage to the next that is tried: no divisor of how many wrong values there are, so that each comes to stand in many places.</summary>
    public static int Step { get; set; } = 23;

    public static void Run()
    {
        ASetterThatThrowsIsLeftAlone();
        ReadsValuesAsPeopleWriteThem();
        TimelinesNeverEndAGame();
        LibrariesNeverEndAGame();
        SaysWhyAFileIsNotPlayed();
    }

    private static string Clips => """
        { "fluxion_animation": 1, "animations": [ { "name": "sway", "length": 0.5, "loop": "repeat", "tracks": [
            { "target": "Hand", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0, "out": [0.1, 2] }, { "time": 0.5, "value": 4, "ease": "quad_in", "in": [-0.1, 0] } ] },
            { "target": "Hand", "property": "Lamp.tint", "keys": [ { "time": 0, "value": [1, 0.5, 0.2] } ] } ],
            "events": [ { "time": 0.25, "name": "half", "number": 1, "text": "way" } ] } ],
          "blend_spaces": [ { "name": "move", "axes": 2, "points": [ { "animation": "sway", "at": [0, 1] } ] } ],
          "masks": [ { "name": "arm", "humanoid": ["spine"], "bones": [ { "target": "Hand", "bone": "wrist" } ], "targets": ["Hand"] } ] }
        """;

    private static string TimelineOf(string library, string sound, string inner) => $$"""
        { "fluxion_timeline": 1, "length": 0.5, "rate": 30, "at_end": "put_back",
          "roles": { "hero": { "entity": "{{Hero}}", "name": "Hero" }, "hand": { "role": "hero", "path": "Hand" } },
          "tracks": {
            "field": { "kind": "property", "role": "hand", "field": "Transform2D.x,y", "keys": [
              { "time": 0, "value": [0, 0], "out": [0.1, [1, 1]] }, { "time": 0.4, "value": [4, 4], "ease": "quad_in", "in": [-0.1, [0, 0]] } ] },
            "color": { "kind": "property", "role": "hero", "field": "Lamp.tint", "keys": [ { "time": 0, "value": "#ffcc66" } ] },
            "asset": { "kind": "property", "role": "hero", "field": "Lamp.show", "keys": [ { "time": 0, "value": "{{inner}}" } ] },
            "mode": { "kind": "property", "role": "hero", "field": "Lamp.mode", "keys": [ { "time": 0, "value": "off" } ] },
            "way": { "kind": "script", "role": "hero", "script": "{{typeof(Door).FullName}}", "field": "Way", "keys": [ { "time": 0, "value": [0, 1, 0] } ] },
            "sign": { "kind": "script", "role": "hero", "script": "{{typeof(Door).FullName}}", "field": "Sign", "keys": [ { "time": 0, "value": "open" } ] },
            "switch": { "kind": "switch", "role": "hand", "off": false, "keys": [ { "time": 0.25, "value": false } ] },
            "clip": { "kind": "clip", "role": "hero", "blocks": [ { "id": "b", "at": 0, "length": 0.5, "from": 0.1, "speed": 2, "library": "{{library}}", "clip": "sway", "fade": 0.1, "fade_out": 0.2 } ] },
            "sprite": { "kind": "sprite", "role": "hero", "blocks": [ { "id": "b", "at": 0, "animation": "run" } ] },
            "sound": { "kind": "sound", "role": "hero", "blocks": [ { "id": "b", "at": 0, "sound": "{{sound}}", "bus": "Voice", "volume_db": -6, "loop": true } ] },
            "event": { "kind": "event", "marks": [ { "at": 0.25, "name": "opens", "number": 2, "text": "now", "always": true } ] },
            "inner": { "kind": "timeline", "blocks": [ { "id": "b", "at": 0, "from": 0.1, "speed": 1, "timeline": "{{inner}}", "roles": { "actor": "hero" } } ] } } }
        """;

    /// <summary>A game with a thing for each kind of track to move.</summary>
    private sealed class Stage : IDisposable
    {
        public Stage()
        {
            Game = new Game();
            Game.MixSounds();
            Library = Game.Write("damage.anim", Clips);
            Sound = Game.Write("damage.wav", Audio.Wav.Write<float>(new float[4800], Audio.WavEncoding.F32, 1, 48000));
            Inner = Game.Write("damage_inner.timeline", """
                { "fluxion_timeline": 1, "length": 0.3, "tracks": { "a": { "kind": "event", "marks": [ { "at": 0.2, "name": "inside" } ] } } }
                """);
            var resources = Game.Application.Resources;
            (_, _) = (resources.Load<AnimationLibrary>(Library), resources.Load<Timeline>(Inner));
            var frames = new SpriteFrames("test") { Animations = { new SpriteAnimation("run", 4) { Frames = { new SpriteFrame(default, 0, 0, 8, 8), new SpriteFrame(default, 8, 0, 8, 8) } } } };
            Hero = Game.Spawn("Hero", new Lamp());
            Hero.World.Tree.TrySetUuid(Hero.Id, Id.Uuid.TryParse(DamageTests.Hero, out var id) ? id : default);
            Hero.Add(AnimatedSprite2D.Autoplaying(Game.Application.Plugins.Service<Graphics2D>().SpriteFrames.Add(frames), 0));
            Fluxion.Core.Scripting.EntityScripts.AddScript(Hero, new Door());
            Hand = Game.Spawn("Hand", new Transform2D());
            Hand.Add(new Lamp());
            Hand.SetParent(Hero);
        }

        public Game Game { get; }
        public Entity Hero { get; }
        public Entity Hand { get; }
        public string Library { get; }
        public string Sound { get; }
        public string Inner { get; }

        /// <summary>Plays it to its end and once more by leaps, and takes the player away.</summary>
        public Dictionary<string, string> Play(Timeline timeline, string what)
        {
            try
            {
                var player = Game.World.Spawn(TimelinePlayer.Of(Game.Add(timeline, "damage"), autoplay: true));
                Game.Begin(player);
                Game.Frames(5);
                player.Get<TimelinePlayer>().Value.Play();
                Game.Frames(1);
                player.Get<TimelinePlayer>().Value.Skip();
                Game.Frames(1);
                var problems = Game.Timelines.ProblemsOf(player.Id).ToDictionary();
                player.Despawn();
                Game.Frames(1);
                return problems;
            }
            catch (Exception ended)
            {
                throw new Exception($"check failed: {what} ends the game", ended);
            }
        }

        public void Dispose() => Game.Dispose();
    }

    /// <summary>The file with each value in it, large and small, changed into each of the wrong ones in turn.</summary>
    private static IEnumerable<(string What, string Text)> Damaged(string file)
    {
        var damages = PlacesIn(JsonNode.Parse(file)!, []).SelectMany(static _ => Wrong, static (place, wrong) => (Place: place, Wrong: wrong)).ToArray();
        for (var at = 0; at < damages.Length; at += Step)
        {
            var (place, wrong) = damages[at];
            yield return ($"{string.Join('/', place)} as {wrong ?? "nothing"}", Changed(file, place, wrong));
        }
    }

    /// <summary>What a person or a merge is most likely to do to a timeline.</summary>
    private static IEnumerable<(string What, string Text)> Likely(string file)
    {
        foreach (var (what, good, bad) in ((string, string, string)[])
        [
            ("a block from beyond the end of what it plays", "\"from\": 0.1, \"speed\": 1", "\"from\": 7, \"speed\": 1"), ("a clip from beyond its end", "\"from\": 0.1, \"speed\": 2", "\"from\": 7, \"speed\": 2"),
            ("a way that nobody knows", "quad_in", "sideways"), ("a role that is not there", "\"role\": \"hero\", \"field\": \"Lamp.tint\"", "\"role\": \"nobody\", \"field\": \"Lamp.tint\""),
            ("a field that is not there", "Lamp.tint", "Lamp.taint"), ("a component that is not there", "Lamp.tint", "Lump.tint"), ("a script that is not there", "Tests.Door\", \"field\": \"Way\"", "Tests.Floor\", \"field\": \"Way\""),
            ("a clip that is not there", "\"clip\": \"sway\"", "\"clip\": \"swoon\""), ("a word for a number", "[4, 4]", "\"open\""), ("three numbers for two", "[4, 4]", "[4, 4, 4]"), ("too many numbers", "[0, 1, 0]", "[0, 1, 0, 1, 0]"),
            ("a member that is not there", "\"off\"", "\"offish\""), ("no keys", "[ { \"time\": 0, \"value\": \"open\" } ]", "[]"), ("a line of a merge", "\"tracks\": {", "\"tracks\": {\n<<<<<<< ours"),
            ("a comma that is gone", "\"rate\": 30,", "\"rate\": 30"), ("a comment and a last comma", "[4, 4]", "[4, /* up */ 4,]"), ("a role under itself", "\"role\": \"hero\", \"path\": \"Hand\"", "\"role\": \"hand\", \"path\": \"Hand\""),
        ])
        {
            var bent = file.Replace(good, bad);
            Check(bent != file, $"{what} is in the file");
            yield return (what, bent);
        }
    }

    private static IEnumerable<object[]> PlacesIn(JsonNode? node, object[] way)
    {
        if (way.Length > 0) yield return way;
        var inside = node switch
        {
            JsonObject all => all.Select(static field => ((object)field.Key, field.Value)),
            JsonArray all => all.Select(static (item, at) => ((object)at, item)),
            _ => [],
        };
        foreach (var (step, value) in inside)
            foreach (var place in PlacesIn(value, [.. way, step])) yield return place;
    }

    /// <summary>Written over as text, as no writer of JSON would write half a letter.</summary>
    private static string Changed(string file, object[] place, string? wrong)
    {
        const string Mark = "\"what is changed\"";
        var root = JsonNode.Parse(file)!;
        var owner = root;
        foreach (var step in place[..^1]) owner = step is string name ? owner![name]! : owner![(int)step]!;
        if (wrong is null)
        {
            if (place[^1] is string gone) owner!.AsObject().Remove(gone);
            else owner!.AsArray().RemoveAt((int)place[^1]);
        }
        else if (place[^1] is string field) owner![field] = "what is changed";
        else owner![(int)place[^1]] = "what is changed";
        return root.ToJsonString().Replace(Mark, wrong);
    }

    private static void TimelinesNeverEndAGame()
    {
        using var stage = new Stage();
        var good = TimelineOf(stage.Library, stage.Sound, stage.Inner);
        var problems = stage.Play(Timeline.Read(Bytes(good), "good"), "a good file");
        Check(problems.Count == 0, "a good file plays whole: " + string.Join("; ", problems));
        var (read, refused) = (0, 0);
        foreach (var (what, text) in Likely(good).Concat(Damaged(good)))
        {
            Timeline timeline;
            try
            {
                timeline = Timeline.Read(Bytes(text), "damaged");
            }
            catch (InvalidDataException wrong)
            {
                if (!wrong.Message.Contains("damaged")) throw new Exception($"check failed: {what} is refused with no word of the file: {wrong.Message}");
                refused++;
                continue;
            }
            catch (Exception other)
            {
                throw new Exception($"check failed: {what} is no fault that a reader of the file expects", other);
            }
            stage.Play(timeline, what);
            var place = stage.Hand.Get<Transform2D>().Value;
            if (!float.IsFinite(place.X) || !float.IsFinite(place.Y)) throw new Exception($"check failed: {what} leaves a thing nowhere");
            read++;
        }
        Check(read > 0 && refused > 0, "no damage to a timeline ends a game");
        Console.WriteLine($"  damaged timelines: {read} played, {refused} refused with a word");
    }

    private static void LibrariesNeverEndAGame()
    {
        using var stage = new Stage();
        var timeline = Timeline.Read(Bytes(TimelineOf(stage.Library, stage.Sound, stage.Inner)), "good");
        timeline.Tracks.RemoveAll(static track => track is not Plugins.Timeline.Tracks.ClipTrack);
        var handle = stage.Game.Application.Resources.Load<AnimationLibrary>(stage.Library);
        var player = stage.Hero.World.Spawn(new Animation.Players.AnimationPlayer());
        var (read, refused) = (0, 0);
        foreach (var (what, text) in Damaged(Clips))
        {
            AnimationLibrary library;
            try
            {
                library = AnimationFile.Read(text, "damaged");
            }
            catch (InvalidDataException)
            {
                refused++;
                continue;
            }
            catch (Exception other)
            {
                throw new Exception($"check failed: {what} is no fault that a reader of the file expects", other);
            }
            stage.Game.Application.Resources.Add(stage.Game.Application.Resources.PathOf(handle)!, library);
            var own = Animation.Players.AnimationPlayer.Of(handle);
            if (library.Clips.Count > 0) own.Play(0);
            stage.Hero.Add(own);
            stage.Play(timeline, what);
            stage.Hero.Remove<Animation.Players.AnimationPlayer>();
            if (!float.IsFinite(stage.Hand.Get<Transform2D>().Value.X)) throw new Exception($"check failed: {what} leaves a thing nowhere");
            read++;
        }
        Check(read > 0, "no damage to a library ends a game");
        Console.WriteLine($"  damaged libraries: {read} played, {refused} refused with a word");
    }

    private static void ReadsValuesAsPeopleWriteThem()
    {
        using var game = new Game();
        var timeline = Timeline.Read(Bytes($$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": {
              "a": { "kind": "property", "field": "Transform3D.position", "keys": [
                { "time": 0, "value": [0, /* up */ 0, 0,], "out": [0.1, [0, 0, /* flat */ 0,]] }, { "time": 1, "value": { "x": 0, "y": 8, "z": 0, } } ] },
              "b": { "kind": "script", "script": "{{typeof(Door).FullName}}", "field": "Way", "keys": [ { "time": 0, "value": [0, 2, 0,] } ] } } }
            """), "a.timeline");
        var player = game.Play(timeline);
        player.Add(new Core.Spatial.Transform3D());
        var door = new Door();
        Fluxion.Core.Scripting.EntityScripts.AddScript(player, door);
        game.Frames(8);
        Check(player.Get<Core.Spatial.Transform3D>().Value.Position.Y == 8 && door.Way == new System.Numerics.Vector3(0, 2, 0), "comments and a last comma stand inside a value too: " + string.Join("; ", game.Timelines.ProblemsOf(player.Id)));
    }

    private sealed class Heard(List<string> said) : LogWriter
    {
        public override void Write(in LogEntry entry) => said.Add(entry.Text);
    }

    private static void ASetterThatThrowsIsLeftAlone()
    {
        using var game = new Game();
        var timeline = Timeline.Read(Bytes($$"""
            { "fluxion_timeline": 1, "length": 2, "at_end": "put_back", "tracks": {
              "a": { "kind": "script", "script": "{{typeof(Strict).FullName}}", "field": "Share", "keys": [ { "time": 0, "value": 0.5 }, { "time": 1, "value": 2.5 } ] },
              "b": { "kind": "property", "field": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 8 } ] } } }
            """), "a.timeline");
        var player = game.Play(timeline);
        player.Add(new Transform2D());
        var strict = new Strict();
        Fluxion.Core.Scripting.EntityScripts.AddScript(player, strict);
        game.Frames(9);
        Check(strict.Share is > 0.5f and <= 1 && player.Get<Transform2D>().Value.X == 8, $"a script that refuses a value by an exception keeps the last that it took, and all else goes on: {strict.Share}");
        player.Get<TimelinePlayer>().Value.Stop();
        game.Frames(2);
        Check(player.Get<Transform2D>().Value.X == 0, "and is put back at the end");
    }

    private static void SaysWhyAFileIsNotPlayed()
    {
        using var game = new Game();
        var file = game.Write("broken.timeline", """{ "fluxion_timeline": 1, "length": "long" }""");
        var player = game.World.Spawn(TimelinePlayer.Of(game.Application.Resources.LoadAsync<Timeline>(file), autoplay: true));
        var said = new List<string>();
        var hears = new Heard(said);
        Log.AddWriter(hears);
        game.Application.Resources.FinishAll();
        game.Frames(3);
        Log.RemoveWriter(hears);
        Check(said.Count(line => line.Contains("broken.timeline") && line.Contains("length has to be a number")) == 1, "a player whose file cannot be read says why, once: " + string.Join("; ", said));
        Check(!player.Get<TimelinePlayer>().Value.Playing, "and does not play");
    }
}

/// <summary>A script that takes no more than all, and throws at the rest.</summary>
public sealed class Strict : Fluxion.Core.Scripting.Script
{
    public float Share
    {
        get;
        set => field = value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), "a share is between nothing and all");
    }
}
