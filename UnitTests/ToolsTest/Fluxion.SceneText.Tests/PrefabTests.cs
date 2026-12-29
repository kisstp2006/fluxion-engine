// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Id;

namespace Fluxion.SceneText.Tests;

/// <summary>A script with links, one alone and some in a list.</summary>
public sealed class Wire : Script
{
    public Entity Target;
    public List<Entity> Others = [];
    public float Length = 1;
}

/// <summary>Files made of what stands in a scene, instances unpacked and changed for others: the engine reads the scene before and after, and has
/// to find the same world, and each is one step whose undo gives the first bytes back.</summary>
static class PrefabTests
{
    private const string WireType = "Fluxion.SceneText.Tests.Wire";
    private const string LampRoot = "10000000-0000-4000-8000-000000000001", Bulb = "10000000-0000-4000-8000-000000000002";
    private const string Room = "20000000-0000-4000-8000-000000000001", Desk = "20000000-0000-4000-8000-000000000002", Drawer = "20000000-0000-4000-8000-000000000003",
        DeskLamp = "20000000-0000-4000-8000-000000000004", Sticker = "20000000-0000-4000-8000-000000000005", Watcher = "20000000-0000-4000-8000-000000000006", Ceiling = "20000000-0000-4000-8000-000000000007";

    private static readonly string LampScene = $$"""
        { "fluxion_scene": 3, "entities": [
          { "uuid": "{{LampRoot}}", "name": "Lamp", "scripts": [ { "type": "{{WireType}}", "Length": 2 } ] },
          { "uuid": "{{Bulb}}", "parent": "{{LampRoot}}", "name": "Bulb", "scripts": [ { "type": "{{WireType}}", "Target": "{{LampRoot}}" }, { "type": "{{WireType}}", "Length": 7 } ] } ] }
        """;

    /// <summary>As people write one: a desk with a drawer and a lamp on it, whose parts name each other and things of the room, and things of
    /// the room that name parts of the desk.</summary>
    private static readonly string RoomScene = $$"""
        // The office.
        {
          "fluxion_scene": 3,
          "entities": [
            { "uuid": "{{Room}}", "name": "Room" },
            // The desk by the window.
            {
              "uuid": "{{Desk}}",
              "parent": "{{Room}}",
              "name": "Desk", // oak
              "locked": true,
              "scripts": [ { "type": "{{WireType}}", "Target": "{{Ceiling}}", "Others": ["{{Drawer}}", "{{Ceiling}}"], "Length": 3 } ]
            },
            { "uuid": "{{Ceiling}}", "parent": "{{Room}}", "name": "Ceiling" }, // white
            // It sticks.
            { "uuid": "{{Drawer}}", "parent": "{{Desk}}", "name": "Drawer", "scripts": [ { "type": "{{WireType}}", "Length": 1.5 }, { "type": "{{WireType}}", "Target": "{{Watcher}}" } ] },
            { "uuid": "{{DeskLamp}}", "parent": "{{Drawer}}", "instance": "res://lamp.json", "changes": [
              { "uuid": "{{In(DeskLamp, Bulb)}}", "path": "Bulb", "scripts": [ { "type": "{{WireType}}" }, { "type": "{{WireType}}", "Target": "{{Ceiling}}", "Length": 9 } ] } ] },
            { "uuid": "{{Sticker}}", "parent": "{{In(DeskLamp, Bulb)}}", "name": "Sticker" },
            { "uuid": "{{Watcher}}", "name": "Watcher", "scripts": [ { "type": "{{WireType}}", "Target": "{{In(DeskLamp, Bulb)}}", "Others": ["{{Desk}}", "{{Drawer}}", "{{Room}}"] } ] }
          ]
        }
        """.ReplaceLineEndings("\n");

    private static string In(string instance, string part) => InInstance(new(instance), new(part)).ToString();
    private static Guid InInstance(Guid instance, Guid part) => Uuid.FromName(Uuid.FromGuid(instance), Uuid.FromGuid(part).ToByteArray()).ToGuid();

    public static void Run()
    {
        using var folder = new TestFolder();
        using var project = new Project(folder.Make("prefabs"));
        project.Write("lamp.json", Encoding.UTF8.GetBytes(LampScene));
        MakesOne(project);
        MakesOneInAnother(project);
        MakesAVariant(project);
        Unpacks(project);
        Swaps(project);
        Renews(project);
    }

    private static void MakesOne(Project project)
    {
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        var before = project.WorldOf(room);
        Make(project, room, Desk, "desk.json");
        var desk = SceneFile.Read(project.Read("desk.json"), "desk.json");
        Expect.True(desk.Entities.Select(entity => entity.Key.ToString()).SequenceEqual([Desk, Drawer, DeskLamp, Sticker]), "the file has the things with the UUIDs they had");
        Expect.True(room.Entities.Select(entity => entity.Key.ToString()).SequenceEqual([Room, Desk, Ceiling, Watcher]), "the scene has one thing in their place");
        var instance = room.Find(new(Desk))!;
        Expect.Equal(instance.Instance, "res://desk.json", "which is an instance of the file");
        Expect.True(instance.Json("locked") == "true" && desk.Find(new(Desk))!.Json("locked") is null, "what is of its place stays with the scene");
        Expect.True(Encoding.UTF8.GetString(room.ToBytes()).Contains("// The desk by the window.") && Encoding.UTF8.GetString(desk.ToBytes()).Contains("// It sticks."), "comments go with what they are about");
        Expect.True(!desk.Entities.Any(entity => entity.Names(new HashSet<Guid> { new(Ceiling), new(Watcher), new(Room) })), "no other scene has what the file would name");
        project.IsSame(room, before, Inside(Desk, Drawer, DeskLamp, Sticker), "a desk made a prefab");
    }

    /// <summary>One of the prefab's own things is made a prefab in the prefab's file: the scene names what is in there two instances deep.</summary>
    private static void MakesOneInAnother(Project project)
    {
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        var before = project.WorldOf(room);
        Make(project, room, Desk, "desk.json");
        var desk = SceneFile.Read(project.Read("desk.json"), "desk.json");
        Make(project, desk, Drawer, "drawer.json");
        project.Write("desk.json", desk.ToBytes());
        var names = Inside(Desk, Drawer);
        foreach (var part in (string[])[DeskLamp, Sticker]) names[new(part)] = InInstance(InInstance(new(Desk), new(Drawer)), new(part));
        names[new(In(DeskLamp, Bulb))] = InInstance(names[new(DeskLamp)], new(Bulb));
        // The room's own file still says the drawer's parts as the desk had them: the editor follows each scene that has the desk by this.
        using (var edit = room.Edit("Follow"))
        {
            edit.Rename(uuid => names.TryGetValue(uuid, out var now) ? now : InInstance(new(Desk), new(DeskLamp)) == uuid ? names[new(DeskLamp)] : InInstance(new(Desk), new(Sticker)) == uuid ? names[new(Sticker)]
                : uuid == InInstance(InInstance(new(Desk), new(DeskLamp)), new(Bulb)) ? InInstance(names[new(DeskLamp)], new(Bulb)) : null);
            edit.Commit();
        }
        project.IsSame(room, before, names, "a drawer made a prefab in the desk's");
    }

    private static void MakesAVariant(Project project)
    {
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        var before = project.WorldOf(room);
        Make(project, room, DeskLamp, "desk-lamp.json");
        var variant = SceneFile.Read(project.Read("desk-lamp.json"), "desk-lamp.json");
        Expect.True(variant.Entities is [{ Instance: "res://lamp.json", Changes.Count: 1 }, _], "a prefab made of an instance is a variant of its file, with what differed");
        Expect.True(room.Find(new(DeskLamp)) is { Instance: "res://desk-lamp.json", Changes: [{ Changed: ["scripts"] }] }, "and only the link to the room is a difference of the scene still");
        project.IsSame(room, before, Inside(DeskLamp, Sticker), "a lamp made a variant");
    }

    private static void Unpacks(Project project)
    {
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        Make(project, room, Desk, "desk.json");
        var before = project.WorldOf(room);
        var (packed, step) = (room.ToBytes(), room.History.Done.Count);
        project.Unpack(room, new(Desk));
        Expect.True(room.Find(new(Desk)) is { Instance: null } && room.Find(InInstance(new(Desk), new(DeskLamp))) is { Instance: "res://lamp.json" }, "one level is unpacked");
        project.IsSame(room, before, [], "a desk that is the room's own");
        Expect.True(room.Find(new(Desk))!.Json("locked") == "true" && Encoding.UTF8.GetString(room.ToBytes()).Contains("// The desk by the window."), "what is about it stays");
        project.Unpack(room, InInstance(new(Desk), new(DeskLamp)));
        Expect.True(room.Entities.All(entity => entity.Instance is null), "and then what is in it");
        project.IsSame(room, before, [], "a room without instances");
        while (room.History.Done.Count > step) room.History.Undo();
        Expect.SameBytes(room.ToBytes(), packed, "unpacking undone");
        using var edit = room.Edit("wrong");
        Expect.Throws<ArgumentException>(() => edit.Unpack(new(Ceiling), "[]"), "what is no instance is not unpacked");
        Expect.Throws<ArgumentException>(() => edit.Unpack(new(Desk), "[]"), "nor into nothing");
    }

    private static void Swaps(Project project)
    {
        const string OtherRoot = "30000000-0000-4000-8000-000000000001", OtherBulb = "30000000-0000-4000-8000-000000000002";
        project.Write("other.json", Encoding.UTF8.GetBytes(LampScene.Replace(LampRoot, OtherRoot).Replace(Bulb, OtherBulb).Replace("\"Length\": 7", "\"Length\": 70")));
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        var (first, before) = (room.ToBytes(), project.WorldOf(room));
        using (var edit = room.Edit("Swap"))
        {
            edit.Swap(new(DeskLamp), "res://other.json", part => part == new Guid(In(DeskLamp, Bulb)) ? (new Guid(In(DeskLamp, OtherBulb)), "Bulb") : null);
            edit.Commit();
        }
        Expect.Equal(room.Find(new(DeskLamp))!.Instance, "res://other.json", "an instance is one of another file");
        // Each of the two bulb scripts says its own length or target in the room, so that nothing of the other file is seen but by name.
        project.IsSame(room, before, new() { [new(In(DeskLamp, Bulb))] = new(In(DeskLamp, OtherBulb)) }, "a lamp of the same parts");
        room.History.Undo();
        Expect.SameBytes(room.ToBytes(), first, "a swap undone");
    }

    private static void Renews(Project project)
    {
        var room = SceneFile.Read(Encoding.UTF8.GetBytes(RoomScene), "room.json");
        var (first, before) = (room.ToBytes(), project.WorldOf(room));
        IReadOnlyDictionary<Guid, Guid> now;
        using (var edit = room.Edit("Renew"))
        {
            now = edit.Renew([new(DeskLamp)], static (from, to, part) => part == InInstance(from, new(Bulb)) ? InInstance(to, new(Bulb)) : null);
            edit.Commit();
        }
        Expect.True(room.Find(new(DeskLamp)) is null && room.Find(now[new(DeskLamp)]) is not null, "it is called otherwise");
        project.IsSame(room, before, new(now) { [new(In(DeskLamp, Bulb))] = InInstance(now[new(DeskLamp)], new(Bulb)) }, "an instance of another name");
        room.History.Undo();
        Expect.SameBytes(room.ToBytes(), first, "other names undone");
    }

    private static Dictionary<Guid, Guid> Inside(string instance, params string[] parts)
    {
        var names = parts.ToDictionary(part => new Guid(part), part => InInstance(new(instance), new(part)));
        if (names.TryGetValue(new(DeskLamp), out var lamp)) names[new(In(DeskLamp, Bulb))] = InInstance(lamp, new(Bulb));
        return names;
    }

    private static void Make(Project project, SceneFile file, string top, string name)
    {
        var first = file.ToBytes();
        SceneFile made;
        using (var opened = project.Open(file))
        using (var edit = file.Edit("Make"))
        {
            made = edit.MakePrefab(new(top), opened.Below(new(top)), new($"res://{name}", name, InInstance, opened.PartOf, opened.IsThere, uuid => opened.PathTo(new(top), uuid)) { StaysInScene = ["locked"] });
            Expect.True(edit.CalledNow.Any(called => called[new(top)] == new Guid(top)), "and says what it is all called now");
            edit.Commit();
        }
        project.Write(name, made.ToBytes());
        var last = file.ToBytes();
        file.History.Undo();
        Expect.SameBytes(file.ToBytes(), first, $"{name} undone");
        file.History.Redo();
        Expect.SameBytes(file.ToBytes(), last, $"{name} done again");
        Expect.SameBytes(SceneFile.Read(last, "read").ToBytes(), last, $"what {name} was made of is read again");
    }

    /// <summary>A folder of scenes, as the engine reads them.</summary>
    private sealed class Project(string folder) : IDisposable
    {
        private readonly GameFiles _files = new(folder, folder);

        public void Dispose() => _files.Dispose();
        public void Write(string name, byte[] text) => File.WriteAllBytes(Path.Combine(folder, name), text);
        public byte[] Read(string name) => File.ReadAllBytes(Path.Combine(folder, name));
        public Opened Open(SceneFile file) => new(_files, file);

        public void Unpack(SceneFile file, Guid instance)
        {
            using var opened = Open(file);
            using var edit = file.Edit("Unpack");
            edit.Unpack(instance, opened.Unpacked(instance, file));
            edit.Commit();
        }

        /// <summary>Every thing of the scene written out, by its UUID.</summary>
        public Dictionary<Guid, string> WorldOf(SceneFile file)
        {
            using var opened = Open(file);
            return opened.All();
        }

        /// <param name="names">What things are called now that were called otherwise before.</param>
        public void IsSame(SceneFile file, Dictionary<Guid, string> before, Dictionary<Guid, Guid> names, string what)
        {
            var now = WorldOf(file);
            Expect.Equal(now.Count, before.Count, $"{what}: things");
            foreach (var (uuid, text) in before)
                Expect.Equal(now.GetValueOrDefault(names.GetValueOrDefault(uuid, uuid)), names.Aggregate(text, (said, name) => said.Replace(name.Key.ToString(), name.Value.ToString())), $"{what}: {uuid}");
        }
    }

    private sealed class Opened : IDisposable
    {
        private readonly ResourceManager _resources;
        private readonly GameWorld _world = new();
        private readonly SceneKept _kept;

        public Opened(GameFiles files, SceneFile file)
        {
            _resources = new(files);
            var problems = new List<SceneProblem>();
            Scene.Load(_world, file.ToBytes(), new SceneLoadOptions { Files = files, Resources = _resources, Problems = problems }, file.Name);
            Expect.True(problems.Count == 0, $"{file.Name} is read without a problem: {string.Join("; ", problems)}: {Encoding.UTF8.GetString(file.ToBytes())}");
            _kept = _world.ModuleOrAdd<SceneKept>();
        }

        public void Dispose()
        {
            _world.Dispose();
            _resources.Dispose();
        }

        private Entity Find(Guid uuid) => _world.FindUuid(Uuid.FromGuid(uuid));
        public bool IsThere(Guid uuid) => !Find(uuid).IsNone;
        public Guid? PartOf(Guid from, Guid to, Guid uuid) =>
            Find(uuid) is { IsNone: false } part && _kept.InstanceAround(part.Id) == Find(from).Id ? _kept.UuidInCopy(part.Id, Uuid.FromGuid(to))?.ToGuid() : null;
        public string PathTo(Guid top, Guid uuid) => _kept.PathIn(Find(top).Id, Find(uuid).Id);

        /// <summary>The things of the scene itself that hang from another, in instances below it too.</summary>
        public List<Guid> Below(Guid top)
        {
            var (below, waiting) = (new List<Guid>(), new Queue<Entity>([.. Find(top).Children]));
            while (waiting.TryDequeue(out var next))
            {
                if (_kept.InstanceAround(next.Id).IsNone) below.Add(next.Uuid.ToGuid());
                foreach (var child in next.Children) waiting.Enqueue(child);
            }
            return below;
        }

        public string Unpacked(Guid instance, SceneFile file)
        {
            _kept.MakeOwn(Find(instance).Id);
            var entities = Written(Find(instance).Id).Where(entity => entity.Key == instance || file.Find(entity.Key) is null);
            return $"[{string.Join(",", entities.Select(static entity => entity.Value))}]";
        }

        public Dictionary<Guid, string> All()
        {
            var waiting = new Queue<Entity>([.. _world.Tree.ChildrenOf(default)]);
            while (waiting.TryDequeue(out var next))
            {
                while (_kept.FileOf(next.Id) is not null) _kept.MakeOwn(next.Id);
                foreach (var child in next.Children) waiting.Enqueue(child);
            }
            return Written(default);
        }

        private Dictionary<Guid, string> Written(Fluxion.Ecs.EntityId root)
        {
            using var json = JsonDocument.Parse(Scene.Save(_world, new SceneSaveOptions { Root = root, Resources = _resources }));
            return json.RootElement.GetProperty("entities").EnumerateArray().ToDictionary(static entity => entity.GetProperty("uuid").GetGuid(), static entity => entity.GetRawText());
        }
    }
}
