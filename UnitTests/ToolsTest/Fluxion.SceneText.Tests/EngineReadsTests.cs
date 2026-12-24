// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Id;

namespace Fluxion.SceneText.Tests;

public sealed class Door : Script
{
    public float Speed = 1;
    public string Creak = "none";
}

/// <summary>What is written about the scripts of an instance, read by the engine itself: it has the doors a person sees after the edit.</summary>
static class EngineReadsTests
{
    private const string DoorType = "Fluxion.SceneText.Tests.Door", Second = DoorType + "#2";
    private static readonly Guid House = new("11111111-1111-4111-8111-111111111111"), Instance = new("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"), Room = new("22222222-2222-4222-8222-222222222222");
    private static readonly Guid RoomInside = Uuid.FromName(Uuid.FromGuid(Instance), Uuid.FromGuid(Room).ToByteArray()).ToGuid();

    public static void Run()
    {
        using var files = new TestFolder();
        var folder = files.Make("houses");
        const string Doors = $$"""[ { "type": "{{DoorType}}", "Speed": 10 }, { "type": "{{DoorType}}", "Speed": 20 } ]""";
        File.WriteAllText(Path.Combine(folder, "house.json"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{House}}", "scripts": {{Doors}} }, { "uuid": "{{Room}}", "parent": "{{House}}", "name": "Room", "scripts": {{Doors}} } ] }
            """);
        foreach (var part in (Guid[])[Instance, RoomInside]) TakesScriptsOff(folder, part);
    }

    private static void TakesScriptsOff(string folder, Guid part)
    {
        Reads("nothing", "10 none, 20 none", _ => { });
        Reads("a changed one", "10 none", edit => Creaks(edit, 1), edit => TakeOff(edit, Second));
        Reads("the one before a changed one", "20 loud", edit => Creaks(edit, 1), edit => TakeOff(edit, DoorType));
        Reads("a changed one before another", "20 none", edit => Creaks(edit, 0), edit => TakeOff(edit, DoorType));
        Reads("the only one left", "", edit => Creaks(edit, 1), edit => TakeOff(edit, DoorType), edit => TakeOff(edit, Second));
        Reads("the same, the last first", "", edit => Creaks(edit, 0), edit => TakeOff(edit, Second), edit => TakeOff(edit, DoorType));
        Reads("one before one the scene added", "20 none, 1 none, 1 loud", edit => Creaks(edit, 3), edit => TakeOff(edit, DoorType));
        Reads("one with a plain one the scene added behind it", "10 none, 1 none", edit =>
        {
            edit.SetScriptInside(Instance, part, "Room", new(DoorType, 2), "Creak", "\"loud\"");
            edit.PutBackScript(Instance, part, new(DoorType, 2), "Creak", isAdded: true);
        }, edit => TakeOff(edit, Second));
        Reads("and one put back", "10 none, 20 loud", edit => TakeOff(edit, DoorType), edit => Creaks(edit, 0), edit => edit.PutBack(Instance, part, "removed/0"));
        Reads("and both put back", "10 none, 20 none, 1 loud", edit => TakeOff(edit, DoorType), edit => TakeOff(edit, Second), edit => Creaks(edit, 0), edit => edit.PutBack(Instance, part, "removed"));
        Reads("one twice", "20 loud", edit => Creaks(edit, 1), edit => TakeOff(edit, DoorType), edit => TakeOff(edit, DoorType));

        void Creaks(SceneEdit edit, int nth) => edit.SetScriptInside(Instance, part, "Room", new(DoorType, nth), "Creak", "\"loud\"");
        void TakeOff(SceneEdit edit, string name) => edit.TakeOffInside(Instance, part, "Room", name);

        void Reads(string what, string doors, params ReadOnlySpan<Action<SceneEdit>> actions)
        {
            var file = SceneFile.Read(Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{Instance}}", "instance": "res://house.json" } ] }"""), "test");
            using (var edit = file.Edit(what))
            {
                foreach (var action in actions) action(edit);
                edit.Commit();
            }
            Expect.Equal(DoorsOf(folder, file, part), doors, $"{what}, by {Encoding.UTF8.GetString(file.ToBytes())}");
        }
    }

    private static string DoorsOf(string folder, SceneFile file, Guid part)
    {
        using var files = new GameFiles(folder, folder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        Scene.Load(world, file.ToBytes(), new SceneLoadOptions { Files = files, Resources = resources }, "test");
        // What is taken off is gone once a frame is over.
        world.Step();
        return string.Join(", ", world.FindUuid(Uuid.FromGuid(part)).Scripts.OfType<Door>().Select(door => string.Create(CultureInfo.InvariantCulture, $"{door.Speed} {door.Creak}")));
    }
}
