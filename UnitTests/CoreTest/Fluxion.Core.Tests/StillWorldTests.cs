// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;

internal static partial class Program
{
    [RunIn(Phase.Late), RunsStill] internal sealed class Draws(List<string> seen) : Note(seen);
    [RunIn(Phase.Input), RunsStill] internal sealed class DrawsFirst(List<string> seen) : Note(seen);

    private static void StillWorldLooked()
    {
        using var world = TestWorld();
        var seen = new List<string>();
        world.AddSystem(new Startup(seen));
        world.AddSystem(new One(seen));
        world.AddSystem(new Draws(seen));
        world.AddSystem(new DrawsFirst(seen));
        world.Paused = true;
        world.Look();
        Check(seen.SequenceEqual(["DrawsFirst", "Draws"]) && world.Time.Elapsed == 0, "only what is marked runs in a world looked at, in the phases' order, and no time goes by");
        world.Look(0.5f);
        Check(world.Time is { Elapsed: 0.5, Delta: 0.5f, Accumulator: 0, Frame: 2 }, "or as much as is said, with no fixed steps owed");
        var parent = world.Spawn();
        var child = world.Spawn();
        child.SetParent(parent);
        world.Entities.Despawn(parent.Id);
        world.Look();
        Check(!child.IsAlive, "what hung from the dead goes, as after a step");
        seen.Clear();
        world.Paused = false;
        world.Step();
        Check(seen.SequenceEqual(["Startup", "DrawsFirst", "One", "Draws"]), "stepped, all of them run");
    }

    // A project's scene in a world of no state, and another scene and unsaved files played instead of the project's.
    private static void PlayedAsAsked()
    {
        var (folder, overlay) = (NewFolder("played"), NewFolder("laid-over"));
        ProjectTemplate.Create(folder, "Played", EngineFolder());
        const string Main = "scenes/main.json", Hero = "11111111-1111-4111-8111-111111111111";
        static string SceneOf(string name) => $$"""{ "fluxion_scene": 3, "entities": [{ "uuid": "{{Hero}}", "name": "{{name}}" }] }""";
        File.WriteAllText(Path.Combine(folder, Main), SceneOf("Saved"));
        File.WriteAllText(Path.Combine(folder, "scenes", "two.json"), SceneOf("Second"));
        Directory.CreateDirectory(Path.Combine(overlay, "scenes"));
        File.WriteAllText(Path.Combine(overlay, Main), SceneOf("Changed"));
        File.WriteAllText(Path.Combine(overlay, "scenes", "new.txt"), "new");
        File.WriteAllText(Path.Combine(overlay, "scenes", "new.txt.uid"), HeroUid);

        GameApplicationOptions Options(params string[] arguments) => GameApplicationOptions.FromArguments(
            ["--headless", "--project", folder, "--user", TestUserFolder, "--frames", "1", .. arguments]);
        string? NameIn(params string[] arguments)
        {
            using var application = new GameApplication(Options(arguments));
            application.Run();
            return application.State!.World.FindUuid(Fluxion.Id.Uuid.Parse(Hero)).Name;
        }
        Check(NameIn() == "Saved" && NameIn("--scene", "res://scenes/two.json") == "Second", "a game starts in the scene it is told");
        Check(NameIn("--overlay", overlay) == "Changed" && NameIn("--overlay", Path.Combine(overlay, "gone")) == "Saved", "a file laid over the project's is read instead");
        using (var files = new GameFiles(folder, TestUserFolder, overlayRoot: overlay))
        {
            Check(files.Assets.PathOf(AssetId.Parse(HeroUid)) == "res://scenes/new.txt" && files.ReadText(HeroUid) == "new", "an asset only the overlay has");
            Check(files.Assets.FileSystemPathOf(AssetId.Parse(HeroUid)) == Path.Combine(overlay, "scenes", "new.txt"), "and where it is");
        }
        Check(File.ReadAllText(Path.Combine(folder, Main)) == SceneOf("Saved"), "and the project's stays as it was");

        using var told = new MemoryStream();
        var writer = new Fluxion.Core.Diagnostics.JsonLogWriter(told);
        writer.Write(new(Fluxion.Core.Diagnostics.LogLevel.Error, "two\nlines, \"ő\" and half a letter \uD83D", 2));
        writer.BeginGroup("loading", 0);
        var lines = System.Text.Encoding.UTF8.GetString(told.ToArray()).Split('\n');
        using var entry = System.Text.Json.JsonDocument.Parse(lines[0]);
        Check(lines.Length == 3 && lines[2].Length == 0 && lines[0].Contains('ő') && entry.RootElement.GetProperty("log").GetString() == "Error"
              && entry.RootElement.GetProperty("text").GetString() == "two\nlines, \"ő\" and half a letter \uFFFD" && entry.RootElement.GetProperty("depth").GetInt32() == 2,
              "each entry of the log is one line of JSON, whatever its text: " + lines[0]);

        using var still = new GameApplication(Options());
        using var world = still.MakeStillWorld();
        var roots = Fluxion.Core.Scenes.Scene.Load(world, still.Files.ReadBytes("res://" + Main), new SceneLoadOptions { Files = still.Files, Resources = still.Resources, WithoutCode = true });
        world.Look();
        Check(still.State is null && roots.Single().Name == "Saved" && world.Time.Elapsed == 0, "a scene is opened and looked at with no state");
    }
}
