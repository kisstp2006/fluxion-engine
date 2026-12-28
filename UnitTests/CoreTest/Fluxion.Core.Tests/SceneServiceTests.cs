// SPDX-License-Identifier: MIT OR Apache-2.0
// A component that names what a plugin's service gives out, a sound or a picture, in a world where that plugin is off: the scene opens with the rest
// of it, and what the component says is kept and written back as it was, in an instance and in an editor's still world too.
using System.Text;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Services;
using Fluxion.Id;

namespace Fluxion.Core.Tests.Services
{
    /// <summary>What a world has while the plugin of the tunes is on.</summary>
    internal sealed class JukeBox : WorldModule
    {
        public static readonly string[] Tunes = ["", "waltz", "polka"];

        protected override void Initialize() { }
    }

    internal readonly record struct TuneId(int Number) : ISceneNamed<TuneId>
    {
        static TuneId ISceneNamed<TuneId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
        {
            var name = reader.Text(ref json, key);
            if (!reader.World.TryGetModule<JukeBox>(out _)) reader.FailWithoutService(key, "this world has no juke box");
            return new(Array.IndexOf(JukeBox.Tunes, name));
        }

        static void ISceneNamed<TuneId>.Write(SceneWriter writer, TuneId tune) => writer.TextValue(JukeBox.Tunes[tune.Number]);
    }

    internal struct TunePair
    {
        public TuneId First, Second;
    }

    [Component(Name = "TunePlayer", SnakeCaseFields = true)]
    internal struct TunePlayer
    {
        public TuneId Tune;
        public TunePair Others;
        public float Volume = 1;
        public EntityId Listener;

        public TunePlayer() { }
    }

    /// <summary>What a plugin that is off would load.</summary>
    internal sealed class Notes;

    [Component(Name = "NoteStand", SnakeCaseFields = true)]
    internal struct NoteStand
    {
        public Fluxion.Core.Resources.Handle<Notes> Notes;
        public float Height = 1;

        public NoteStand() { }
    }

    internal struct TuneToCome
    {
        public TuneId Tune;
        public float Delay;
    }

    /// <summary>A script that names tunes, each beside something else.</summary>
    internal sealed class Pianist : Script
    {
        public TuneToCome Next;
        public List<TuneToCome> Later = [];
        public float Tempo = 1;
    }
}

internal static partial class Program
{
    private const string Cabin = "10101010-1010-4010-8010-101010101010", Radio = "20202020-2020-4020-8020-202020202020";

    private static void PluginsOffKeepTheirComponents()
    {
        var said = new Warnings();
        Log.AddWriter(said);
        try
        {
            KeptWithoutService(said);
            KeptInInstances();
            KeptInAStillWorld();
            ScriptsWithoutService();
        }
        finally
        {
            Log.RemoveWriter(said);
        }
    }

    private static void KeptWithoutService(Warnings said)
    {
        const string First = """{ "volume": 0.50, "tune": "waltz" }""", Second = """{ "others": { "second": "polka" } }""", Stand = """{ "notes": "uid://0f8fad5b-d9cb-469f-a165-70867728950e", "height": 2 }""";
        var scene = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstUuid}}", "name": "first", "TunePlayer": {{First}}, "Placed": { "x": 3 } },
              { "uuid": "{{SecondUuid}}", "name": "second", "TunePlayer": {{Second}}, "NoteStand": {{Stand}} },
              { "uuid": "{{Radio}}", "name": "third", "TunePlayer": { "volume": 0.5 }, "NoteStand": { "height": 3 } } ] }
            """;
        using var files = new GameFiles(NewFolder("services"), TestUserFolder);
        using var resources = new ResourceManager(files);
        var (options, saving) = (new SceneLoadOptions { Files = files, Resources = resources }, new SceneSaveOptions { Resources = resources });
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), options, "level.json");
            var (first, second, third) = (world.FindByName("first"), world.FindByName("second"), world.FindByName("third"));
            Check(!first.Has<TunePlayer>() && !second.Has<TunePlayer>() && !second.Has<NoteStand>() && first.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Position.X == 3,
                  "a component that needs a plugin which is off is not on its entity, and the rest of the scene is there");
            Check(third.Get<TunePlayer>().Value.Volume == 0.5f && third.Get<NoteStand>().Value.Height == 3, "one that names nothing of the plugin's is");
            Check(said.Said.Count(text => text.Contains("TunePlayer")) == 1 && said.Said.Count(text => text.Contains("NoteStand")) == 1 && said.Said.Any(text => text.Contains("level.json: /entities/0/TunePlayer/tune") && text.Contains("no juke box")),
                  "it is said once for each kind of component: " + string.Join("; ", said.Said));
            var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(saved.Contains(First) && saved.Contains(Second) && saved.Contains(Stand), "and written back as it was, to the letter: " + saved);
        }
        using (var world = new GameWorld())
        {
            world.AddModule(new JukeBox());
            Scene.Load(world, Encoding.UTF8.GetBytes(scene.Replace("NoteStand", "Stand")), options, "level.json");
            Check(world.FindByName("first").Get<TunePlayer>().Value is { Tune.Number: 1, Volume: 0.5f } && world.FindByName("second").Get<TunePlayer>().Value.Others.Second.Number == 2, "with the plugin on it is a component like any other");
        }
    }

    /// <summary>A cabin with a radio in it, in three kinds: one whose radio names a tune, one whose does not.</summary>
    private static string ServiceProject()
    {
        var project = NewFolder("service-instances");
        foreach (var (name, radio) in ((string, string)[])[("loud", """{ "volume": 3, "listener": "@" }"""), ("tuned", """{ "tune": "waltz", "volume": 3 }""")])
            File.WriteAllText(Path.Combine(project, name + ".json"), $$"""
                { "fluxion_scene": 3, "entities": [ { "uuid": "{{Cabin}}", "name": "{{name}}", "TunePlayer": { "volume": 4 } },
                  { "uuid": "{{Radio}}", "parent": "{{Cabin}}", "name": "Radio", "TunePlayer": {{radio.Replace("@", Cabin)}} } ] }
                """);
        return project;
    }

    private static void KeptInInstances()
    {
        using var files = new GameFiles(ServiceProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var saving = new SceneSaveOptions { Resources = resources, Indent = 0 };
        var (loudRadio, tunedRadio) = (InsideOf(FirstDesk, Radio), InsideOf(SecondDesk, Radio));
        var entities = $$"""
            { "uuid": "{{FirstDesk}}", "instance": "res://loud.json", "TunePlayer": { "tune": "polka" },
              "changes": [ { "uuid": "{{loudRadio}}", "path": "Radio", "TunePlayer": { "tune": "polka" } } ] },
            { "uuid": "{{SecondDesk}}", "instance": "res://tuned.json",
              "changes": [ { "uuid": "{{tunedRadio}}", "path": "Radio", "TunePlayer": { "volume": 2 } } ] },
            { "uuid": "{{Hand}}", "instance": "res://tuned.json", "changes": [ { "uuid": "{{InsideOf(Hand, Radio)}}", "path": "Radio", "removed": ["TunePlayer"] } ] }
            """;
        foreach (var options in (SceneLoadOptions[])[new() { Files = files, Resources = resources }, new() { Files = files, Resources = resources, Problems = [], WithoutCode = true }])
        {
            using var world = Opened(entities, options);
            Entity Of(string uuid) => world.FindUuid(Uuid.Parse(uuid));
            Check(!Of(FirstDesk).Has<TunePlayer>() && !Of(loudRadio).Has<TunePlayer>(), "what an instance's own scene put on goes where the scene names something of the plugin's on it");
            Check(!Of(tunedRadio).Has<TunePlayer>() && Of(SecondDesk).Get<TunePlayer>().Value.Volume == 4, "what is text in an instance's own scene stays text where the scene changes it");
            var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(saved.Contains($$$"""{"uuid":"{{{FirstDesk}}}","instance":"res://loud.json","TunePlayer":{"tune":"polka"},"changes":[{"uuid":"{{{loudRadio}}}","path":"Radio","TunePlayer":{"tune":"polka"}}]}""")
                  && saved.Contains($$$"""{"uuid":"{{{SecondDesk}}}","instance":"res://tuned.json","changes":[{"uuid":"{{{tunedRadio}}}","path":"Radio","TunePlayer":{"volume":2}}]}""")
                  && saved.Contains("\"removed\":[\"TunePlayer\"]"), "each differs from its file in what it did: " + saved);

            // Made the scene's own they are whole without their files.
            var kept = world.Module<SceneKept>();
            kept.MakeOwn(Of(FirstDesk).Id);
            kept.MakeOwn(Of(SecondDesk).Id);
            var whole = Encoding.UTF8.GetString(Scene.Save(world, saving));
            using var on = new GameWorld();
            on.AddModule(new JukeBox());
            Scene.Load(on, Encoding.UTF8.GetBytes(whole), new() { Files = files, Resources = resources }, "level.json");
            TunePlayer Playing(string uuid) => on.FindUuid(Uuid.Parse(uuid)).Get<TunePlayer>().Value;
            Check(Playing(FirstDesk) is { Tune.Number: 2, Volume: 4 } && Playing(loudRadio) is { Tune.Number: 2, Volume: 3 } loud && loud.Listener == on.FindUuid(Uuid.Parse(FirstDesk)).Id
                  && Playing(tunedRadio) is { Tune.Number: 1, Volume: 2 }, "and nothing of them is lost once the plugin is on: " + whole);
        }
    }

    private static void KeptInAStillWorld()
    {
        const string Before = """{ "uuid": "10101010-1010-4010-8010-101010101010", "name": "Cabin", "TunePlayer": { "tune": "waltz", "volume": 2 } }""";
        var problems = new List<SceneProblem>();
        var options = new SceneLoadOptions { Problems = problems, WithoutCode = true };
        using var world = Opened(Before, options);
        var (cabin, kept) = (world.FindByName("Cabin"), world.Module<SceneKept>());
        Check(problems is [{ Kind: SceneProblemKind.UnknownComponent, Place: "/entities/0/TunePlayer/tune" }] && problems[0].Entity == Uuid.Parse(Cabin), "an editor is told once, on the thing: " + string.Join("; ", problems));
        Check(!cabin.Has<TunePlayer>() && SceneParts.All(cabin).Contains("""{"tune":"waltz","volume":2}"""), "all that the thing has is told, to be copied: " + SceneParts.All(cabin));

        SceneParts.Set(cabin, "TunePlayer", """{ "volume": 5 }""", options);
        Check(!cabin.Has<TunePlayer>() && SceneParts.All(cabin).Contains("""{"tune":"waltz","volume":5}"""), "one field of it is given: " + SceneParts.All(cabin));
        Check(SceneParts.Has(cabin, "TunePlayer") && SceneParts.Get(cabin, "TunePlayer") == """{"tune":"waltz","volume":5}""", "a tool that asks for it by its name finds its text");
        SceneParts.SetEnabled(cabin, "TunePlayer", true);
        Check(SceneParts.Get(cabin, "TunePlayer") == """{"tune":"waltz","volume":5}""", "it is on already: " + SceneParts.Get(cabin, "TunePlayer"));
        SceneParts.SetEnabled(cabin, "TunePlayer", false);
        Check(SceneParts.Get(cabin, "TunePlayer") == """{"tune":"waltz","volume":5,"enabled":false}""", "and is switched off in its text: " + SceneParts.Get(cabin, "TunePlayer"));
        SceneParts.SetEnabled(cabin, "TunePlayer", true);
        Check(SceneParts.Get(cabin, "TunePlayer") == """{"tune":"waltz","volume":5,"enabled":true}""", "and on: " + SceneParts.Get(cabin, "TunePlayer"));

        var untuned = Before.Replace("\"tune\": \"waltz\", ", "");
        Scene.Follow(world, cabin.Id, Encoding.UTF8.GetBytes(Before), Encoding.UTF8.GetBytes(untuned), options);
        Check(cabin.Get<TunePlayer>().Value.Volume == 2 && kept.UnknownOf(cabin.Id).Count == 0, "once its text names nothing of the plugin's it is on the thing");
        Scene.Follow(world, cabin.Id, Encoding.UTF8.GetBytes(untuned), Encoding.UTF8.GetBytes(Before), options);
        Check(!cabin.Has<TunePlayer>() && kept.UnknownOf(cabin.Id) is [{ Key: "TunePlayer" }], "and then it is text again");
        Scene.Follow(world, cabin.Id, Encoding.UTF8.GetBytes(Before), Encoding.UTF8.GetBytes($$"""{ "uuid": "{{Cabin}}", "name": "Cabin" }"""), options);
        Check(kept.UnknownOf(cabin.Id).Count == 0, "taken out of the text it is gone");

        SceneParts.Set(cabin, "TunePlayer", """{ "tune": "polka" }""", options);
        Check(kept.UnknownOf(cabin.Id) is [{ Key: "TunePlayer" }] && SceneParts.Remove(cabin, "TunePlayer") && kept.UnknownOf(cabin.Id).Count == 0 && !SceneParts.Remove(cabin, "TunePlayer") && !SceneParts.Has(cabin, "TunePlayer"), "and it can be taken off like any other");
    }

    /// <summary>A script runs without what it names, and has all else that its scene says, also what stands beside a tune in the same value.</summary>
    private static void ScriptsWithoutService()
    {
        const string PianistType = "Fluxion.Core.Tests.Services.Pianist";
        var cabin = $$"""
            { "uuid": "{{Cabin}}", "name": "Cabin", "scripts": [
              { "type": "{{PianistType}}", "Next": { "Tune": "waltz", "Delay": 3 }, "Later": [ { "Tune": "polka", "Delay": 4 }, { "Delay": 5 } ], "Tempo": "fast" }, { "type": "{{PianistType}}", "Tempo": "slow" } ] }
            """;
        var problems = new List<SceneProblem>();
        foreach (var options in (SceneLoadOptions[])[new(), new() { Problems = problems }])
        {
            using var world = Opened(cabin, options);
            var pianist = world.FindByName("Cabin").GetScript<Pianist>()!;
            Check(pianist.Next is { Tune.Number: 0, Delay: 3 } && pianist.Later.Select(tune => tune.Delay).SequenceEqual([4f, 5f]), $"what stands beside a tune is read: {pianist.Next.Delay}, {string.Join(" ", pianist.Later.Select(tune => tune.Delay))}");
            var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 }));
            Check(((float[])[3, 4, 5]).All(delay => saved.Contains($"\"Delay\":{delay}")), "and saved again: " + saved);
        }
        var places = problems.Select(problem => problem.Place).ToArray();
        Check(places.SequenceEqual(["/entities/0/scripts/0/Next/Tune", "/entities/0/scripts/0/Later/Tune", "/entities/0/scripts/0/Tempo", "/entities/0/scripts/1/Tempo"]), "a tool is told of each in its place: " + string.Join("; ", places));
    }
}
