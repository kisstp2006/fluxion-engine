// SPDX-License-Identifier: MIT OR Apache-2.0
// Entities that are made while the game runs and are not to be saved: a saved scene has neither them nor what hangs from them, nothing in it names
// one, and an instance is as its file has it but for what is the scene's own.
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Scripted;
using Fluxion.Core.Tests.Services;
using Fluxion.Id;
using Timer = Fluxion.Core.Time.Timer;

internal static partial class Program
{
    private static void EntitiesNotSaved()
    {
        LeftOutOfTheScene();
        LeftOutOfInstances();
    }

    private static void LeftOutOfTheScene()
    {
        using var world = new GameWorld();
        Entity Named(string name, Entity parent = default)
        {
            var made = world.Spawn(new Timer());
            made.Name = name;
            if (!parent.IsNone) made.SetParent(parent);
            return made;
        }
        Uuid UuidOf(Entity entity) => world.Tree.UuidOrNew(entity.Id);
        var (keeper, puppet) = (Named("keeper"), Named("puppet"));
        var (cord, gift, hat) = (Named("cord", puppet), Named("gift", keeper), Named("hat", keeper));
        Check(keeper.IsSaved && !Entity.None.IsSaved, "an entity is saved unless it says otherwise");
        puppet.IsSaved = hat.IsSaved = false;
        Check(!puppet.IsSaved && cord.IsSaved && !hat.IsSaved, "which is said of it alone");
        keeper.Add(new TunePlayer { Listener = cord.Id });
        gift.Add(new TunePlayer { Listener = keeper.Id });
        keeper.AddScript(new Guard { Target = puppet, Partner = gift.Id });
        var connections = world.ModuleOrAdd<SceneConnections>();
        connections.Add(keeper, new SceneConnection("Timer.Timeout", UuidOf(cord), "Timer.Start"));
        connections.Add(keeper, new SceneConnection("Timer.Timeout", UuidOf(gift), "Timer.Stop"));

        var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 }));
        Check(!saved.Contains("puppet") && !saved.Contains("cord") && !saved.Contains("hat") && saved.Contains("keeper") && saved.Contains("gift"), "neither it nor what hangs from it is in the scene: " + saved);
        Check(!saved.Contains(UuidOf(puppet).ToString()) && !saved.Contains(cord.Uuid.ToString()) && saved.Contains("\"to\":null,\"call\":\"Timer.Start\"") && saved.Contains($"\"Partner\":\"{gift.Uuid}\""),
              "and what points at one of them points at none: " + saved);
        using (var again = new GameWorld())
        {
            Scene.Load(again, Encoding.UTF8.GetBytes(saved));
            var read = again.FindByName("keeper");
            Check(again.Tree.ChildCountOf(default) == 1 && read.Children.Count == 1 && read.Get<TunePlayer>().Value.Listener.IsNone && read.GetScript<Guard>()!.Target.IsNone, "so it loads as the game had it");
        }
        Check(SceneParts.All(keeper).Contains(cord.Uuid.ToString()), "one that looks at the running game is told what it points at");

        var alone = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0, Root = puppet.Id }));
        Check(alone.Contains("puppet") && alone.Contains("cord"), "one that is asked for itself is written with all of it: " + alone);
        puppet.IsSaved = true;
        saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 }));
        Check(saved.Contains("puppet") && saved.Contains($"\"listener\":\"{cord.Uuid}\"") && !saved.Contains("hat"), "and once it is to be saved it is there again: " + saved);
        puppet.IsSaved = false;
        puppet.Despawn();
        Check(!puppet.IsSaved && Named("next").IsSaved, "one that comes in the place of another says nothing of it");
    }

    private static void LeftOutOfInstances()
    {
        using var files = new GameFiles(ServiceProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        var instance = $$"""{"uuid":"{{FirstDesk}}","instance":"res://loud.json"}""";
        using var world = Opened(instance, options);
        var (cabin, radio) = (world.FindUuid(Uuid.Parse(FirstDesk)), world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, Radio))));
        var antenna = world.Spawn(new Timer());
        antenna.SetParent(radio);
        antenna.IsSaved = false;
        cabin.Get<TunePlayer>().Value.Listener = antenna.Id;
        string Saved() => Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources, Indent = 0 }));
        Check(Saved().Contains($"[{instance}]"), "an instance that a system hung something from is as its file has it: " + Saved());

        radio.IsSaved = false;
        radio.Get<TunePlayer>().Value.Volume = 9;
        cabin.Get<TunePlayer>().Value.Listener = radio.Id;
        Check(Saved().Contains($$$"""
            "TunePlayer":{"listener":"{{{radio.Uuid}}}"}}]
            """), "a part that is not saved is there as the file has it, and can be pointed at: " + Saved());
        cabin.IsSaved = false;
        Check(!Saved().Contains("loud.json"), "and an instance that is not saved is left out whole");
    }
}
