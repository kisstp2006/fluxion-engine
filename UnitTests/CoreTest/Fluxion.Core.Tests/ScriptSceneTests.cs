// SPDX-License-Identifier: MIT OR Apache-2.0
// Scripts in scenes: each type's generated table, typed, made and its fields
// read and written with no reflection; a script saved with its entity by its
// type's name and the fields a new one would not hold, read back before its
// OnStart; one of an unknown type kept, a wrong value said where, and an
// instance root's scripts given over rather than doubled. A field's doc and
// hints, for an inspector, on a script and on a component.
using System.ComponentModel;
using System.Numerics;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Scripted;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Tests.Scripted
{
    public enum Mood { Calm, Angry, VeryAngry }

    public struct Stats
    {
        public int Strength;
        public float Reach = 1;
        public string? Title;

        public Stats() { }
    }

    public sealed class Guard : Script
    {
        /// <summary>What it takes to stop it.</summary>
        [Category("Combat"), Range(0, 100, Step = 5)]
        public int Health = 10;
        public float Speed = 1.5f;
        [Multiline] public string? Motto = "halt";
        public Mood Mood;
        public Vector2 Post;
        public List<Vector2> Path = [];
        public int[]? Codes;
        public Entity Target;
        public EntityId Partner;
        [AssetFilter("png", "jpg")] public AssetId Look;
        public Stats Stats = new();
        public int Level { get; set; } = 1;
        [SavedAs("courage")] public float Bravery = 0.5f;
        [NonSerialized] public int Hidden = 3;

        /// <summary>No setter, so not held: what OnStart saw.</summary>
        public int SeenHealth { get; private set; } = -1;

        public int Twice => Health * 2;

        protected override void OnStart() => SeenHealth = Health;
    }

    public sealed class Gate : Script
    {
        public bool Open;
    }

    /// <summary>A component whose fields an inspector is told of.</summary>
    [Component]
    public struct Lamp
    {
        /// <summary>How bright, from dark to full.</summary>
        [Range(0, 1)] public float Brightness;
        [Description("Whether it is lit.")] public bool On;
    }

    /// <summary>Made with an argument: put on by code, and no scene holds it.</summary>
    public sealed class Made(int number) : Script
    {
        public int Number = number;
    }

    /// <summary>Made by code with an argument, and by a scene through its private constructor.</summary>
    public sealed class Shy : Script
    {
        public int Level = 1;

        public Shy(int level) => Level = level;

        private Shy() { }
    }

    /// <summary>Made with an argument that has a default.</summary>
    public sealed class Tuned(int level = 3) : Script
    {
        public int Level = level;
    }

    /// <summary>A generic script: a scene holds each closed type the code names, under that name.</summary>
    public sealed class Holder<TItem> : Script
    {
        public TItem? Item;
        public int Count;
    }
}

internal static partial class Program
{
    private const string GuardType = "Fluxion.Core.Tests.Scripted.Guard";
    private const string GateType = "Fluxion.Core.Tests.Scripted.Gate";

    private sealed class Warnings : LogWriter
    {
        public readonly List<string> Said = [];

        public override void Write(in LogEntry entry)
        {
            if (entry.Level == LogLevel.Warning) Said.Add(entry.Text);
        }
    }

    /// <summary>What moves a script's fields by their names, every frame, knows no types and leaves no garbage.</summary>
    private static void ScriptFieldsAsBytes(ScriptType<Guard> type, Guard guard)
    {
        ScriptField health = type.Field("Health")!, post = type.Field("Post")!, level = type.Field("Level")!;
        Check(health.Size == 4 && post.Size == 8 && type.Field("Mood")!.Size > 0 && type.Field("Partner")!.Size == 8, "a plain field has a size");
        Span<byte> bytes = stackalloc byte[8];
        Check(health.TryRead(guard, bytes) && System.Runtime.InteropServices.MemoryMarshal.Read<int>(bytes) == guard.Health, "read as bytes");
        var (healthBefore, levelBefore) = (guard.Health, guard.Level);
        System.Runtime.InteropServices.MemoryMarshal.Write(bytes, 77);
        Check(health.TryWrite(guard, bytes) && guard.Health == 77 && level.TryWrite(guard, bytes) && guard.Level == 77, "written, a property too");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var time = 0; time < 1000; time++)
        {
            post.TryRead(guard, bytes);
            post.TryWrite(guard, bytes);
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "with no garbage");
        foreach (var name in (string[])["Motto", "Path", "Codes", "Target"])
            Check(type.Field(name)!.Size == 0 && !type.Field(name)!.TryRead(guard, bytes) && !type.Field(name)!.TryWrite(guard, bytes), $"{name} is no plain data");
        Check(!health.TryRead(new Gate(), bytes) && !health.TryWrite(new Gate(), bytes), "a script of another type has it not");
        Check(Throws<ArgumentException>(() => health.TryRead(guard, new byte[3])), "too little room is told");
        (guard.Health, guard.Level) = (healthBefore, levelBefore);
    }

    private static void ScriptTypesTyped()
    {
        var type = ScriptTypes.Of<Guard>();
        Check(type.Name == GuardType && type.CanCreate && ScriptTypes.Find(GuardType) == type && ScriptTypes.All.Contains(type),
              "a script type's table, named by its full name");
        Check(type.Hooks == ScriptHooks.Start, "with its hooks");
        Check(type.Fields.Select(field => field.Name).SequenceEqual(
                  ["Health", "Speed", "Motto", "Mood", "Post", "Path", "Codes", "Target", "Partner", "Look", "Stats", "Level", "courage"]),
              "its fields, in the order it declares them: " + string.Join(", ", type.Fields));
        var guard = type.Create();
        Check(guard.Health == 10 && guard.Motto == "halt", "made at its defaults");
        type.Field<int>("Health")!.Set(guard, 20);
        Check(guard.Health == 20 && type.Field<int>("Health")!.Get(guard) == 20, "a field read and written typed");
        Check(type.Field<float>("Health") is null && type.Field("courage")!.Member == "Bravery" && type.Field("Hidden") is null,
              "asked for by its type, and by its saved name or its own");
        type.Field("Motto")!.SetValue(guard, "go");
        Check((string?)type.Field("Motto")!.GetValue(guard) == "go" && type.Field("Path")!.ValueType == typeof(List<Vector2>), "or boxed, for an inspector");
        ScriptFieldsAsBytes(type, guard);
        var health = type.Field("Health")!.Hints;
        Check(health.Doc == "What it takes to stop it." && health.Get<CategoryAttribute>()!.Category == "Combat"
              && health.Get<RangeAttribute>() is { Minimum: 0, Maximum: 100, Step: 5 }, "a field's doc and hints, made as written, for an inspector");
        Check(type.Field("Motto")!.Hints.Get<MultilineAttribute>() is not null && type.Field("Look")!.Hints.Get<AssetFilterAttribute>()!.Endings.SequenceEqual(["png", "jpg"])
              && type.Field("Speed")!.Hints == FieldHints.None, "text over several lines, the files an asset may be; none on a plain field");
        var lamp = SceneComponents.Find("Fluxion.Core.Tests.Scripted.Lamp")!.Fields;
        Check(lamp.Count == 2 && lamp[0] is { Name: "Brightness", Member: "Brightness" } && lamp[0].Type == typeof(float)
              && lamp[0].Hints.Doc == "How bright, from dark to full." && lamp[0].Hints.Get<RangeAttribute>()!.Maximum == 1
              && lamp[1].Hints.Get<DescriptionAttribute>()!.Description == "Whether it is lit.", "a component's fields, with theirs");
        Check(!ScriptTypes.Of<Made>().CanCreate && Throws<InvalidOperationException>(() => ScriptTypes.Of<Made>().Create()),
              "a script made with arguments is not made by its type");

        using var world = TestWorld();
        var door = world.Spawn().AddScript<Gate>();
        Check(door.ScriptType == ScriptTypes.Of<Gate>() && door.Entity.Scripts.Count == 1, "AddScript<T>() makes one");
        Check(world.Spawn().AddScript(ScriptTypes.Find(GateType)!) is Gate, "and a tool puts one on by its type");
    }

    private static void ScriptsSavedAndLoaded()
    {
        var hero = AssetId.Parse(HeroUid);
        byte[] saved;
        using (var world = TestWorld())
        {
            var post = world.Spawn();
            post.Name = "post";
            var guarding = world.Spawn();
            guarding.Name = "guard";
            guarding.AddScript(new Guard
            {
                Health = 42, Motto = null, Mood = Mood.VeryAngry, Post = new(3, 4), Path = [new(0, 0), new(16, 0)], Codes = [7, 9],
                Target = post, Partner = post.Id, Look = hero, Stats = new() { Strength = 5, Title = "sir" }, Level = 3, Bravery = 0.75f,
            });
            guarding.AddScript<Gate>().Enabled = false;
            guarding.AddScript(new Made(5));
            world.Spawn().AddScript(new Gate { Open = true }).Pause = PauseBehavior.Always;
            saved = Scene.Save(world);
        }
        var text = Encoding.UTF8.GetString(saved);
        Check(text.Contains($"\"type\": \"{GuardType}\"") && text.Contains("\"Health\": 42") && text.Contains("\"Motto\": null"),
              "a script is written by its type's name with its fields: " + text);
        Check(!text.Contains("Speed") && !text.Contains("Hidden") && !text.Contains("SeenHealth") && !text.Contains("Twice") && !text.Contains("Made"),
              "but not a field at a new one's value, one left out, one with no setter, nor a script made with arguments");
        Check(text.Contains("\"Mood\": \"very_angry\"") && text.Contains("\"courage\": 0.75") && text.Contains("\"Post\": [")
              && text.Contains("\"Strength\": 5") && text.Contains(HeroUid), "an enum by name, a renamed field, a vector, a struct, an asset");
        Check(text.Contains("\"enabled\": false") && text.Contains("\"pause\": \"always\""), "a switched-off script, and one that runs paused");

        using (var world = TestWorld())
        {
            Scene.Load(world, saved);
            var guarding = world.FindByName("guard");
            var post = world.FindByName("post");
            var guard = guarding.GetScript<Guard>()!;
            Check(guard.Health == 42 && guard.Speed == 1.5f && guard.Motto == null && guard.Mood == Mood.VeryAngry && guard.Post == new Vector2(3, 4)
                  && guard.Path.SequenceEqual([new Vector2(0, 0), new Vector2(16, 0)]) && guard.Codes!.SequenceEqual([7, 9]) && guard.Look == hero
                  && guard.Stats is { Strength: 5, Reach: 1, Title: "sir" } && guard.Level == 3 && guard.Bravery == 0.75f && guard.Hidden == 3,
                  "read back, each field what it was");
            Check(guard.Target == post && guard.Partner == post.Id, "an entity, by its UUID, the one the scene made");
            Check(guard.SeenHealth == -1, "made with its fields given, it waits for the next frame to start");
            world.Step();
            Check(guard.SeenHealth == 42, "and its OnStart sees what the scene gave it");
            Check(guarding.Scripts.Count == 2 && guarding.Scripts[1] is Gate { Enabled: false }, "the entity's scripts, in order");
            Check(Encoding.UTF8.GetString(Scene.Save(world)) == text, "and writing it again changes nothing");
        }
    }

    private static void ScriptsMadeOtherwise()
    {
        var log = new Warnings();
        Log.AddWriter(log);
        byte[] saved;
        try
        {
            using var world = TestWorld();
            var keeper = world.Spawn();
            keeper.AddScript(new Shy(7));
            keeper.AddScript(new Tuned(5));
            keeper.AddScript(new Holder<int> { Item = 4, Count = 2 });
            keeper.AddScript(new Holder<string> { Item = "coin" });
            keeper.AddScript(new Made(5));
            keeper.AddScript(new Made(6));
            saved = Scene.Save(world);
        }
        finally
        {
            Log.RemoveWriter(log);
        }
        var text = Encoding.UTF8.GetString(saved);
        Check(text.Contains("\"Fluxion.Core.Tests.Scripted.Holder<int>\"") && text.Contains("\"Fluxion.Core.Tests.Scripted.Holder<string>\""),
              "a closed generic script is written by the name its code gives it: " + text);
        Check(log.Said.Count(said => said.Contains("Fluxion.Core.Tests.Scripted.Made is not saved")) == 1,
              "a script no scene can make is left out, said once a save");
        using (var world = TestWorld())
        {
            var keeper = Scene.Load(world, saved)[0];
            Check(keeper.GetScript<Shy>() is { Level: 7 } && keeper.GetScript<Tuned>() is { Level: 5 },
                  "a script with a private constructor of none, and one whose argument has a default, are made again");
            Check(keeper.GetScript<Holder<int>>() is { Item: 4, Count: 2 } && keeper.GetScript<Holder<string>>() is { Item: "coin", Count: 0 },
                  "and each closed generic one, its fields as they were");
            Check(keeper.GetScript<Made>() is null, "but not one made with arguments");
        }
    }

    private static void ScriptScenesKeptAndRefused()
    {
        var log = new Warnings();
        Log.AddWriter(log);
        try
        {
            using var world = TestWorld();
            var kept = $$"""
                { "fluxion_scene": 3, "entities": [
                  { "uuid": "0f0f0f0f-0f0f-4f0f-8f0f-0f0f0f0f0f0f", "name": "keeper", "scripts": [
                    { "type": "Game.FromANewerBuild", "Power": 9 },
                    { "type": "Game.FromANewerBuild" },
                    { "type": "{{GateType}}", "Open": true, "Gone": 1 } ] }
                ] }
                """;
            Scene.Load(world, Encoding.UTF8.GetBytes(kept), source: "kept.json");
            Check(world.FindByName("keeper").GetScript<Gate>() is { Open: true }, "a known script is read beside an unknown one");
            Check(log.Said.Any(said => said.Contains("kept.json: /entities/0/scripts/2/Gone") && said.Contains("has no field")),
                  "a field the type no longer has is said, where: " + string.Join(" | ", log.Said));
            Check(log.Said.Count(said => said.Contains("Game.FromANewerBuild")) == 1 && log.Said.Any(said => said.Contains("kept.json: /entities/0/scripts/0")),
                  "a script no assembly here has is said, where, and once: " + string.Join(" | ", log.Said));
            var written = Encoding.UTF8.GetString(Scene.Save(world));
            Check(written.Contains("Game.FromANewerBuild") && written.Contains("\"Power\": 9"), "and one of a type no assembly here has is kept and written back");

            // Keys in any order: a child before its parent, a script's type after its fields, an entity's UUID after
            // what it holds, the header last; a reference to an entity further on, a UUID in capitals, comments.
            var anyOrder = $$"""
                { "entities": [
                  { "name": "post", "parent": "2d2d2d2d-2d2d-4d2d-8d2d-2d2d2d2d2d2d", "Odd": { "kept": [1, { "deep": true }] },
                    "uuid": "1E1E1E1E-1E1E-4E1E-8E1E-1E1E1E1E1E1E" },
                  /* the guard, which points at the post */
                  { "scripts": [ { "Health": 7, "Target": "1e1e1e1e-1e1e-4e1e-8e1e-1e1e1e1e1e1e", "type": "{{GuardType}}" } ],
                    "name": "watch", "uuid": "2d2d2d2d-2d2d-4d2d-8d2d-2d2d2d2d2d2d" },
                ],
                "fluxion_scene": 3 } // the end
                """;
            Scene.Load(world, Encoding.UTF8.GetBytes(anyOrder), source: "order.json");
            var watch = world.FindByName("watch");
            var post = world.FindByName("post");
            Check(watch.GetScript<Guard>() is { Health: 7 } guard && guard.Target == post && post.Parent == watch,
                  "keys in any order, a reference to an entity further on, a child before its parent");
            Check(Encoding.UTF8.GetString(Scene.Save(world)).Contains("\"deep\": true"), "and a key no component has is kept whole");

            var count = world.Entities.Count;
            var scripts = world.Module<Scripts>().Count;
            var wrong = $$"""{ "fluxion_scene": 3, "entities": [ { "name": "w" }, { "scripts": [ { "type": "{{GuardType}}", "Health": "lots" } ] } ] }""";
            var errors = Log.ErrorCount;
            Scene.Load(world, Encoding.UTF8.GetBytes(wrong), source: "wrong.json");
            Check(world.Entities.Count == count + 2 && world.Module<Scripts>().Count == scripts + 1 && Log.ErrorCount == errors + 1, "a scene with a wrong value in a script opens, and that is said");
            Check(Throws<SceneException>(() => Scene.Load(world, """{ "fluxion_scene": 3, "entities": [ { "scripts": [ { "Health": 1 } ] } ] }"""u8)),
                  "a script that says no type");
        }
        finally
        {
            Log.RemoveWriter(log);
        }
    }

    private static void ScriptsOnInstances()
    {
        var project = NewFolder("scripted-scenes");
        Directory.CreateDirectory(Path.Combine(project, "parts"));
        File.WriteAllText(Path.Combine(project, "parts", "guard.json"), $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "12121212-1212-4121-8121-121212121212", "name": "guard",
                "scripts": [ { "type": "{{GuardType}}", "Health": 30 }, { "type": "{{GateType}}" } ] }
            ] }
            """);
        var level = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "34343434-3434-4343-8343-343434343434", "name": "first", "instance": "res://parts/guard.json",
                "scripts": [ { "type": "{{GuardType}}", "Speed": 4 } ] }
            ] }
            """;
        using var files = new GameFiles(project, TestUserFolder);
        using var world = TestWorld();
        Scene.Load(world, Encoding.UTF8.GetBytes(level), new SceneLoadOptions { Files = files }, "level.json");
        var first = world.FindByName("first");
        var guard = first.GetScript<Guard>();
        Check(first.Scripts.Count == 2 && guard is { Health: 30, Speed: 4 }, "an instance's root is given what the scene says over its own scripts, not a second");
    }

    private static TException? Catch<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException caught)
        {
            return caught;
        }
        return null;
    }
}
