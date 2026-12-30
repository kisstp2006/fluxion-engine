// SPDX-License-Identifier: MIT OR Apache-2.0
// Scenes in the scene file's format, version 3: a world written and read
// back whole, assets by their ids alone, an old scene's res:// paths found by
// its assets and the .uid files, instances of other scenes whose insides get
// UUIDs made from the instance's, components nothing here knows kept, and a
// scene that is wrong said with where, leaving the world as it was.
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Id;

namespace Fluxion.Core.Tests.Scenes
{
    public enum Facing { Left, UpAndAway }

    public struct Tint
    {
        public float R, G, B, A;
    }

    [InlineArray(8)]
    public struct Label
    {
        private byte _first;
    }

    [InlineArray(4)]
    public struct Steps
    {
        private int _first;
    }

    [Component(Name = "Placed", SnakeCaseFields = true)]
    public struct Placed
    {
        [SavedAs("x", "y")] public Vector2 Position;
        public float Turn;
        [SavedAs("scale_x", "scale_y")] public Vector2 Scale = Vector2.One;

        public Placed() { }
    }

    [Component(Name = "Look", SnakeCaseFields = true)]
    public struct Look
    {
        public AssetId Picture;
        public Fluxion.Core.Resources.Handle<TextResource> Words;
        public Tint Color;
        public Facing Facing;
        public Label Label;
        public Steps Steps;
        public int Layer;
    }

    [Component(Name = "Follows", SnakeCaseFields = true)]
    public struct Follows
    {
        public EntityId Target;
        private int _distance;

        public int Distance
        {
            readonly get => _distance;
            set => _distance = value;
        }
    }

    public struct Task
    {
        public Fluxion.Core.Resources.Handle<TextResource> Words;
        public EntityId Of;
        public float Strength = 1;
        public Tint Color;

        public Task() { }
    }

    [InlineArray(3)]
    public struct Tasks
    {
        private Task _first;
    }

    [InlineArray(3)]
    public struct Others
    {
        private EntityId _first;
    }

    [InlineArray(3)]
    public struct Texts
    {
        private Fluxion.Core.Resources.Handle<TextResource> _first;
    }

    [InlineArray(3)]
    public struct Pictures
    {
        private AssetId _first;
    }

    [InlineArray(3)]
    public struct Ways
    {
        private Facing _first;
    }

    [Component(Name = "Lists", SnakeCaseFields = true)]
    public struct Lists
    {
        public Tasks Tasks;
        public Others Others;
        public Texts Texts;
        public Pictures Pictures;
        public Ways Ways;
    }

    [Component(Name = "Marked")]
    public struct Marked;
}

internal static partial class Program
{
    private const string HeroJsonUid = "uid://7c9e6679-7425-40de-944b-e07fc1f90ae7";

    private static void ScenesWrittenAndRead()
    {
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        using var resources = new ResourceManager(files);
        var hero = AssetId.Parse(HeroUid);
        byte[] saved;
        Uuid playerUuid, turretUuid;
        using (var world = new GameWorld())
        {
            var player = world.Spawn(new Fluxion.Core.Tests.Scenes.Placed { Position = new(320, 180) });
            player.Name = "player";
            player.Groups.Add("heroes");
            var look = new Fluxion.Core.Tests.Scenes.Look
            {
                Picture = hero, Words = resources.Load<TextResource>(hero), Color = new() { R = 0.5f, A = 1 },
                Facing = Fluxion.Core.Tests.Scenes.Facing.UpAndAway, Layer = -100,
            };
            "hero"u8.CopyTo(look.Label);
            look.Steps[0] = 1;
            look.Steps[1] = 2;
            player.Add(look);
            var turret = world.Spawn(new Fluxion.Core.Tests.Scenes.Placed { Position = new(0, -6) });
            turret.Name = "turret";
            turret.SetParent(player);
            turret.Add(new Fluxion.Core.Tests.Scenes.Follows { Target = player.Id, Distance = 5 });
            turret.Add(new Fluxion.Core.Tests.Scenes.Marked());
            world.Entities.SetEnabled<Fluxion.Core.Tests.Scenes.Marked>(turret.Id, false);
            var asleep = world.Spawn();
            asleep.Name = "asleep";
            asleep.Enabled = false;
            saved = Scene.Save(world, new SceneSaveOptions { Resources = resources });
            playerUuid = player.Uuid;
            turretUuid = turret.Uuid;
        }
        var text = Encoding.UTF8.GetString(saved);
        Check(text.Contains("\"fluxion_scene\": 3") && text.Contains("\"x\": 320") && text.Contains("\"picture\": \"" + HeroUid + "\"")
              && text.Contains("\"words\": \"" + HeroUid + "\""), "a scene of version 3, assets by their ids: " + text);
        Check(!text.Contains("scale_x") && !text.Contains("\"turn\"") && !text.Contains("res://"), "a field that holds its default is left out, and no path is written");
        Check(text.Contains("\"facing\": \"up_and_away\"") && text.Contains("\"label\": \"hero\"") && text.Contains("\"steps\": [") && text.Contains("\"Marked\": {"),
              "an enum by its member's name, a name kept in bytes as text, a list, a tag");
        Check(text.IndexOf("\"name\": \"player\"", StringComparison.Ordinal) < text.IndexOf("\"name\": \"turret\"", StringComparison.Ordinal), "a parent before what hangs from it");

        using (var world = new GameWorld())
        {
            var roots = Scene.Load(world, saved, new SceneLoadOptions { Files = files, Resources = resources });
            Check(roots.Count == 2 && world.Entities.Count == 3, "the scene's roots, and every entity");
            var player = world.FindUuid(playerUuid);
            var turret = world.FindUuid(turretUuid);
            Check(player.Name == "player" && player.Groups.Contains("heroes") && turret.Parent == player, "UUIDs, names, groups and the tree come back");
            var placed = player.Get<Fluxion.Core.Tests.Scenes.Placed>().Value;
            Check(placed.Position == new Vector2(320, 180) && placed.Scale == Vector2.One, "fields given, and defaults for the rest");
            var look = player.Get<Fluxion.Core.Tests.Scenes.Look>().Value;
            Check(look.Picture == hero && resources.Get(look.Words)?.Text.TrimEnd() == "hero" && look.Color.R == 0.5f && look.Facing == Fluxion.Core.Tests.Scenes.Facing.UpAndAway
                  && look.Layer == -100 && look.Steps[1] == 2 && Encoding.UTF8.GetString(((ReadOnlySpan<byte>)look.Label)[..4]) == "hero",
                  "an asset, a resource loaded by its id, a nested struct, an enum, a name, a list");
            var follows = turret.Get<Fluxion.Core.Tests.Scenes.Follows>().Value;
            Check(follows.Target == player.Id && follows.Distance == 5, "an entity by its UUID, and a field code cannot reach");
            Check(world.Entities.IsDisabled<Fluxion.Core.Tests.Scenes.Marked>(turret.Id) && !world.FindByName("asleep").Enabled, "a component switched off, an entity switched off");

            var again = Scene.Load(world, saved, new SceneLoadOptions { Files = files, Resources = resources });
            Check(world.Entities.Count == 6 && world.EntityOf(again[0].Id).Uuid != playerUuid && world.FindUuid(playerUuid) == player,
                  "a scene read twice: new UUIDs the second time");
            var secondTurret = again[0].FindPath("turret");
            Check(secondTurret.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target == again[0].Id, "a reference points inside its own scene first");
        }
        Check(Encoding.UTF8.GetString(saved) == text, "and writing it again changes nothing");
    }

    private static void ListsOfThingsWrittenAndRead()
    {
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        using var resources = new ResourceManager(files);
        var hero = AssetId.Parse(HeroUid);
        byte[] saved;
        using (var world = new GameWorld())
        {
            var other = world.Spawn();
            other.Name = "other";
            var lists = new Fluxion.Core.Tests.Scenes.Lists();
            lists.Tasks[1] = new() { Words = resources.Load<TextResource>(hero), Of = other.Id, Strength = 0.5f, Color = new() { G = 0.25f } };
            lists.Others[0] = other.Id;
            lists.Texts[2] = resources.Load<TextResource>(hero);
            lists.Pictures[0] = hero;
            lists.Ways[1] = Fluxion.Core.Tests.Scenes.Facing.UpAndAway;
            world.Spawn(lists).Name = "holder";
            saved = Scene.Save(world, new SceneSaveOptions { Resources = resources });
        }
        var text = Encoding.UTF8.GetString(saved);
        using (var world = new GameWorld())
        {
            Scene.Load(world, saved, new SceneLoadOptions { Files = files, Resources = resources });
            var lists = world.FindByName("holder").Get<Fluxion.Core.Tests.Scenes.Lists>().Value;
            var other = world.FindByName("other").Id;
            Check(resources.Get(lists.Tasks[1].Words)?.Text.TrimEnd() == "hero" && lists.Tasks[1].Of == other && lists.Tasks[1].Strength == 0.5f
                  && lists.Tasks[1].Color.G == 0.25f && lists.Tasks[0].Words.IsNone && lists.Tasks[2].Strength == 0, "a list of structs comes back, each at its place: " + text);
            Check(lists.Others[0] == other && resources.Get(lists.Texts[2])?.Text.TrimEnd() == "hero" && lists.Texts[0].IsNone && lists.Pictures[0] == hero
                  && lists.Ways[1] == Fluxion.Core.Tests.Scenes.Facing.UpAndAway && lists.Ways[0] == Fluxion.Core.Tests.Scenes.Facing.Left,
                  "and lists of entities, of resources, of assets and of enums");
            Check(Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources })) == text, "and written again it is the same");
        }

        var given = """{ "fluxion_scene": 3, "entities": [ { "name": "short", "Lists": { "tasks": [ { "color": { "r": 1 } }, {}, {}, { "strength": 9 } ], "ways": [ "up_and_away" ] } } ] }""";
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(given), new SceneLoadOptions { Files = files, Resources = resources });
            var lists = world.FindByName("short").Get<Fluxion.Core.Tests.Scenes.Lists>().Value;
            Check(lists.Tasks[0].Strength == 1 && lists.Tasks[0].Color.R == 1 && lists.Tasks[1].Strength == 1, "what an item leaves out is as the struct's own constructor has it");
            Check(lists.Ways[0] == Fluxion.Core.Tests.Scenes.Facing.UpAndAway && lists.Tasks[2].Strength == 1, "and more items than there is room for are passed over");
        }
        var wrong = """{ "fluxion_scene": 3, "entities": [ { "name": "wrong", "Lists": { "tasks": [ 5 ] } } ] }""";
        using (var world = new GameWorld())
        {
            var said = "";
            try { Scene.Load(world, Encoding.UTF8.GetBytes(wrong), new SceneLoadOptions { Files = files, Resources = resources }, "wrong.json"); }
            catch (Exception problem) { said = problem.Message; }
            Check(said.Contains("tasks") && said.Contains("wrong.json"), "an item that is no object is said with its list's name: " + said);
        }
    }

    private static void MadeInMemoryIsLeftOut()
    {
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        world.Spawn(new Fluxion.Core.Tests.Scenes.Look { Words = resources.Add("made here", new TextResource("words")), Layer = 2 });
        var text = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources }));
        Check(text.Contains("\"layer\": 2") && !text.Contains("words"), "a resource made in memory, which no file can name, is left out: " + text);
    }

    private static void OldScenesRead()
    {
        var project = NewFolder("old-scenes");
        Directory.CreateDirectory(Path.Combine(project, "art"));
        File.WriteAllText(Path.Combine(project, "art", "hero.txt"), "hero");
        File.WriteAllText(Path.Combine(project, "art", "hero.txt.uid"), HeroUid + "\n");
        File.WriteAllText(Path.Combine(project, "art", "words.txt"), "words");
        Directory.CreateDirectory(Path.Combine(project, "parts"));
        File.WriteAllText(Path.Combine(project, "parts", "lamp.json"), """
            {
              "fluxion_scene": 3,
              "entities": [
                { "uuid": "11111111-1111-4111-8111-111111111111", "name": "lamp", "Placed": { "x": 1 }, "Marked": {} },
                { "uuid": "22222222-2222-4222-8222-222222222222", "parent": "11111111-1111-4111-8111-111111111111", "name": "bulb",
                  "Follows": { "target": "11111111-1111-4111-8111-111111111111" } }
              ]
            }
            """);
        var old = """
            {
              "fluxion_scene": 3,
              "entities": [
                {
                  "uuid": "3ab03436-4122-4d20-99c2-52d212f6c3a1",
                  "name": "camera",
                  "Placed": { "x": 320.0, "y": 180.0 },
                  "Script": { "source": "res://scripts/follow.flux" }
                },
                {
                  "uuid": "50a33769-85f2-4763-b7c2-afe968d70bc9",
                  "parent": "3ab03436-4122-4d20-99c2-52d212f6c3a1",
                  "Look": { "picture": "res://art/hero.txt", "words": "res://art/words.txt", "color": { "r": 0.25, "g": 0, "b": 0, "a": 1 }, "facing": "left" }
                },
                { "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "name": "first", "instance": "res://parts/lamp.json", "Placed": { "y": 9 }, "removed": ["Marked"] },
                { "uuid": "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", "name": "second", "instance": "res://parts/lamp.json" }
              ],
              "assets": {
                "res://art/words.txt": { "uid": "uid://16fd2706-8baf-433b-82eb-8c7fada847da" },
                "res://art/atlas.png": { "uid": "uid://2f8a1c40-6d3e-4b17-9f22-c1a5e7b90d34", "filter": "nearest" }
              }
            }
            """;
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var roots = Scene.Load(world, Encoding.UTF8.GetBytes(old), new SceneLoadOptions { Files = files, Resources = resources }, "old.json");
        var camera = world.FindByName("camera");
        var below = Entity.None;
        foreach (var child in camera.Children) below = child;
        var look = below.Get<Fluxion.Core.Tests.Scenes.Look>().Value;
        Check(look.Picture == AssetId.Parse(HeroUid) && look.Color.R == 0.25f, "a res:// path read by the .uid file beside it");
        Check(resources.IdOf(look.Words) == AssetId.Parse("uid://16fd2706-8baf-433b-82eb-8c7fada847da"), "and by the id the scene's assets give it");

        var first = world.FindByName("first");
        var second = world.FindByName("second");
        Check(roots.Count == 3 && first.Uuid == Uuid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"), "an instance's root is the entity the scene names");
        var placed = first.Get<Fluxion.Core.Tests.Scenes.Placed>().Value;
        Check(placed.Position == new Vector2(1, 9) && !first.Has<Fluxion.Core.Tests.Scenes.Marked>() && second.Has<Fluxion.Core.Tests.Scenes.Marked>(),
              "its scene's components, with what the instance gives over them and takes away");
        var bulb = first.FindPath("bulb");
        Span<byte> bytes = stackalloc byte[16];
        Uuid.Parse("22222222-2222-4222-8222-222222222222").WriteBytes(bytes);
        Check(bulb.Uuid == Uuid.FromName(first.Uuid, bytes) && second.FindPath("bulb").Uuid != bulb.Uuid, "its insides get UUIDs made by name from the instance's and their own");
        Check(bulb.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target == first.Id, "a reference inside an instance points at its own");

        var written = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources }));
        Check(written.Contains("\"Script\": {") && written.Contains("res://scripts/follow.flux"), "a component nothing here knows is kept and written back");
        Check(written.Contains("\"instance\": \"res://parts/lamp.json\"") && !written.Contains("\"bulb\"") && !written.Contains("res://art/"),
              "an instance is written as one, and assets by their ids: " + written);

        var count = world.Entities.Count;
        var wrong = old.Replace("\"x\": 320.0", "\"x\": \"far\"");
        try
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(wrong), new SceneLoadOptions { Files = files, Resources = resources }, "wrong.json");
            Check(false, "a wrong scene is refused");
        }
        catch (SceneException mistake)
        {
            Check(mistake.Message == "wrong.json: /entities/0/Placed/x: Expected a number", "where it is wrong, and why: " + mistake.Message);
        }
        Check(world.Entities.Count == count, "and the world is left as it was");
        Check(Throws<SceneException>(() => Scene.Load(world, "{ \"fluxion_scene\": 2 }"u8)), "a scene of another version is refused");
        const string circle = """
            { "fluxion_scene": 3, "entities": [
              { "uuid": "11111111-1111-4111-8111-111111111111", "parent": "22222222-2222-4222-8222-222222222222" },
              { "uuid": "22222222-2222-4222-8222-222222222222", "parent": "11111111-1111-4111-8111-111111111111" } ] }
            """;
        var round = Catch<SceneException>(() => Scene.Load(world, Encoding.UTF8.GetBytes(circle), new SceneLoadOptions { Files = files, Resources = resources }, "round.json"));
        Check(round?.Message == "round.json: /entities/1/parent: An entity cannot be its own parent or a child of one of its descendants" && world.Entities.Count == count, "parents that go round in a circle are refused, and where: " + round?.Message);
        var (upper, lower) = (world.Spawn(), world.Spawn());
        lower.SetParent(upper);
        Check(Throws<InvalidOperationException>(() => upper.SetParent(lower)) && Throws<InvalidOperationException>(() => upper.SetParent(upper)) && upper.Parent.IsNone && lower.Parent == upper, "and so are those of a running game");
        for (var link = 0; link < 10_000; link++)
        {
            var next = world.Spawn();
            next.SetParent(lower);
            lower = next;
        }
        lower.Name = "end of the rope";
        var rope = Scene.Save(world, new SceneSaveOptions { Root = upper.Id });
        using (var other = new GameWorld())
        {
            var read = Scene.Load(other, rope).Single();
            Check(other.Entities.Count == 10_002 && other.Tree.FindIn(read.Id, "end of the rope") is { IsNone: false } end && end == other.FindByName("end of the rope").Id, "a chain of ten thousand is saved, read and gone through");
        }
        upper.Despawn();
        File.WriteAllText(Path.Combine(project, "parts", "lamp.json"), """{ "fluxion_scene": 3, "entities": [{ "instance": "res://parts/lamp.json" }] }""");
        Check(Throws<SceneException>(() => Scene.Load(world, files, "res://parts/lamp.json")) && world.Entities.Count == count, "a scene that is an instance of itself");
    }
}
