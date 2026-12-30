// SPDX-License-Identifier: MIT OR Apache-2.0
// What a scene has loaded of files: held once by its world however many things name it, and let go of when the world goes, when the game changes its
// scene or its state, but not while something that outlives the scene may use it.
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Platform;

internal static partial class Program
{
    private const string WordsOfOne = "res://words/one.txt", WordsOfBoth = "res://words/both.txt", WordsOfTwo = "res://words/two.txt";

    /// <summary>Two scenes that name a file each and share a third.</summary>
    private static string TwoScenes()
    {
        var project = NewFolder("scene-resources");
        Directory.CreateDirectory(Path.Combine(project, "words"));
        foreach (var (name, id) in ((string, int)[])[("one", 1), ("both", 2), ("two", 3)])
        {
            File.WriteAllText(Path.Combine(project, "words", name + ".txt"), name);
            File.WriteAllText(Path.Combine(project, "words", name + ".txt.uid"), $"uid://aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa{id}");
        }
        File.WriteAllText(Path.Combine(project, "one.json"), SceneThatReads(WordsOfOne, WordsOfBoth, WordsOfOne));
        File.WriteAllText(Path.Combine(project, "two.json"), SceneThatReads(WordsOfTwo, WordsOfBoth));
        return project;
    }

    private static string SceneThatReads(params ReadOnlySpan<string> words)
    {
        var entities = new List<string>();
        foreach (var file in words) entities.Add($$"""{ "uuid": "{{Guid.NewGuid()}}", "Look": { "words": "{{file}}" } }""");
        return $$"""{ "fluxion_scene": 3, "entities": [ {{string.Join(", ", entities)}} ] }""";
    }

    private static string[] HeldWords(ResourceManager resources) => [.. resources.Held<TextResource>().Select(text => text.Text).Order()];

    private static void WorldLetsGoOfItsFiles()
    {
        var project = TwoScenes();
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        var own = resources.Load<TextResource>(WordsOfBoth);
        using (var world = new GameWorld())
        {
            for (var time = 0; time < 3; time++) Scene.Load(world, files.ReadBytes("res://one.json"), options, "one.json");
            Check(HeldWords(resources).SequenceEqual(["both", "one"]), "a world holds what its scenes name");
            using var opening = Scene.Begin(world, files.ReadBytes("res://two.json"), options, "two.json");
            while (!opening.Continue(TimeSpan.FromMilliseconds(1))) resources.Update();
            Check(HeldWords(resources).SequenceEqual(["both", "one", "two"]), "and what one names that was opened over many frames");
        }
        Check(HeldWords(resources).SequenceEqual(["both"]), "what it held goes with it, and what the game holds itself stays: " + string.Join(", ", HeldWords(resources)));
        resources.Release(own);
        Check(HeldWords(resources).Length == 0, "each was held once by the world, however often it was named");
    }

    private static void WorldLetsGoOfTheFilesOfItsLayers()
    {
        using var files = new GameFiles(TwoScenes(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes($$"""
                { "fluxion_scene": 3, "entities": [
                  { "uuid": "{{Island}}", "name": "Island", "SceneLayer": { "load": "by_code", "from_start": true } },
                  { "uuid": "{{Hut}}", "parent": "{{Island}}", "name": "Hut", "Look": { "words": "{{WordsOfOne}}" } } ] }
                """), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "layered.json");
            Check(HeldWords(resources).SequenceEqual(["one"]), "a layer that is there from the start holds what it names");
        }
        Check(HeldWords(resources).Length == 0, "and lets go of it when the world goes: " + string.Join(", ", HeldWords(resources)));
    }

    private static void OpeningGivenUpLetsGoOfItsFiles()
    {
        var project = TwoScenes();
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var opening = Scene.Begin(world, files.ReadBytes("res://two.json"), new SceneLoadOptions { Files = files, Resources = resources }, "two.json");
        while (opening.Progress == 0)
        {
            resources.Update();
            opening.Continue(TimeSpan.FromTicks(1));
        }
        Check(!opening.Finished, "it is given up on the way");
        opening.Dispose();
        resources.FinishAll();
        Check(HeldWords(resources).Length == 0, "a scene that was given up while it opened leaves none of its files: " + string.Join(", ", HeldWords(resources)));
    }

    private static void ChangedSceneLetsGoOfItsFiles()
    {
        using var application = new GameApplication(new GameApplicationOptions { Backend = Backend.None, UserRoot = TestUserFolder, ProjectRoot = TwoScenes() });
        var resources = application.Resources;
        var state = new LevelState([]);
        application.SetState(state);
        state.LoadScene("res://one.json");
        application.RunFrame();
        var shared = resources.Load<TextResource>(WordsOfBoth);
        resources.Release(shared);
        state.ChangeScene("res://two.json");
        application.RunFrame();
        Check(HeldWords(resources).SequenceEqual(["both", "two"]), "another scene has the files of the one before go: " + string.Join(", ", HeldWords(resources)));
        Check(resources.Get(shared) is not null, "what both name is not read again");

        // As a thing that plays the music, which was read with the scene.
        var stays = Entity.None;
        foreach (var root in state.World.Roots) stays = root;
        stays.IsSaved = false;
        state.ChangeScene("res://one.json");
        application.RunFrame();
        Check(HeldWords(resources).SequenceEqual(["both", "one", "two"]), "what outlives its scene keeps the files that came with it");
        stays.Despawn();
        state.ChangeScene("res://one.json");
        application.RunFrame();
        Check(HeldWords(resources).SequenceEqual(["both", "one"]), "until it is gone too: " + string.Join(", ", HeldWords(resources)));

        var next = new LevelState([]);
        application.SetState(next);
        Check(HeldWords(resources).Length == 0, "another state has them go as well");
    }
}
