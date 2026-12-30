// SPDX-License-Identifier: MIT OR Apache-2.0
// Components whose fields change while the game runs: what was in a field is
// there again in the newer code's, on everyone who had it.
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Core.Time;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;

internal static class ComponentRun
{
    private const float FrameSeconds = 1f / 60;
    private const int Many = 100_000, Rounds = 4;
    private const double MostSeconds = 3;

    /// <summary>A game of several components, with what each reload changes about them; each line is of the versions that its mark names.</summary>
    private const string Source = """
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;
        using System.Runtime.CompilerServices;

        namespace Game;

        //1 public enum Mood { Calm, Angry }
        //2 public enum Mood { Asleep, Calm, [FormerName("Angry")] Furious }
        //1 public struct Wear { public int Hits; }
        //2 public struct Wear { public float Hits; public float Rust; }
        [InlineArray(2)] public struct Two { private int _first; }
        //1 [InlineArray(2)] public struct Few { private Wear _first; }
        //2 [InlineArray(3)] public struct Few { private Wear _first; }

        [Component] public struct Door
        {
            //1 public int Speed;
            //2 [FormerName("Speed")] public float OpeningSpeed;
            //1 public int Useless;
            //2 public float Height = 2.5f;
            public Mood Mood;
            public Wear Wear;
            public EntityId Key;
            public Two Two;
            public Few Few;
            //2 public Door() { }
        }

        [Component] public struct Same { public int Value; public Mood2 Mood; }
        public enum Mood2 { None, Some }

        //1 [Component] public struct Marked { }
        //2 [Component] public struct Marked { public int Since = 7; public Marked() { } }

        //1 [Component] public struct Left { public int Value; }
        //1 [Component] public struct Lamp { public float Power; }
        //2 [Component, FormerName("Game.Lamp")] public struct Light { public float Power; }
        //1 [Component(Name = "Bell")] public struct Bell { public int Rings; }
        //2 [Component(Name = "Gong")] public struct Bell { public int Rings; }

        //1 public sealed class OldKeeper : Script
        //2 [FormerName("Game.OldKeeper")] public sealed class Keeper : Script
        {
            public Component<Door> Door;
            public Component<Same> Same;
            //1 public int Count = 3;
            //2 [FormerName("Count")] public long Total { get; set; }
        }

        public static class Make
        {
            public static Entity[] Doors(GameWorld world, int count)
            {
                var made = new Entity[count];
                for (var index = 0; index < count; index++)
                {
                    var entity = made[index] = world.Spawn();
                    //1 var door = new Door { Speed = index, Mood = Mood.Angry, Wear = new Wear { Hits = 4 }, Key = made[0].Id };
                    //1 (door.Two[0], door.Two[1]) = (11, 12);
                    //1 (door.Few[0], door.Few[1]) = (new Wear { Hits = 21 }, new Wear { Hits = 22 });
                    //1 entity.Add(door);
                    entity.Add(new Same { Value = index, Mood = Mood2.Some });
                    //1 if (index % 2 == 0) entity.Add(new Marked());
                    //1 if (index % 3 == 0) entity.Get<Door>().Enabled = false;
                    //1 if (index % 5 == 0) entity.Add(new Left { Value = 1 });
                    //1 if (index % 5 == 1) entity.Add(new Lamp { Power = index });
                    //1 if (index % 5 == 2) entity.Add(new Bell { Rings = index });
                }
                return made;
            }

            //1 public static void Keep(Entity on, Entity door) { var keeper = on.AddScript(new OldKeeper()); keeper.Door = door.Get<Door>(); keeper.Same = door.Get<Same>(); }

            /// What is wrong with the thing of this number, or nothing.
            //2 public static string Check(Entity entity, int index, EntityId first)
            //2 {
            //2     if (entity.Has<Door>() != (index % 3 != 0)) return "switched on or off";
            //2     ref var door = ref entity.World.Entities.FindEvenDisabled<Door>(entity.Id);
            //2     if (Unsafe.IsNullRef(ref door)) return "no door";
            //2     if (door.OpeningSpeed != index) return $"a renamed number of another kind: {door.OpeningSpeed}";
            //2     if (door.Height != 2.5f) return $"a new field: {door.Height}";
            //2     if (door.Mood != Mood.Furious) return $"a renamed member of an enum: {door.Mood}";
            //2     if (door.Wear.Hits != 4 || door.Wear.Rust != 0) return "a struct inside";
            //2     if (door.Key != first) return "an entity";
            //2     if (door.Two[0] != 11 || door.Two[1] != 12) return $"numbers in line: {door.Two[0]}, {door.Two[1]}";
            //2     if (door.Few[0].Hits != 21 || door.Few[1].Hits != 22 || door.Few[2].Hits != 0) return "structs in line";
            //2     if (entity.Get<Same>().Value.Value != index || entity.Get<Same>().Value.Mood != Mood2.Some) return "one that is as it was";
            //2     if (entity.Has<Marked>() != (index % 2 == 0) || entity.Has<Marked>() && entity.Get<Marked>().Value.Since != 7) return "a tag that got a field";
            //2     if (entity.Has<Light>() != (index % 5 == 1) || entity.Has<Light>() && entity.Get<Light>().Value.Power != index) return entity.Has<Light>() ? $"one that was renamed: {entity.Get<Light>().Value.Power}" : "one that was renamed: gone";
            //2     if (entity.Has<Bell>() != (index % 5 == 2) || entity.Has<Bell>() && entity.Get<Bell>().Value.Rings != index) return "one that is saved under another name";
            //2     return "";
            //2 }

            //2 public static string Kept(Entity on, Entity door)
            //2 {
            //2     var keeper = on.GetScript<Keeper>();
            //2     return keeper is null ? "no keeper" : keeper.Door.Entity != door || keeper.Door.Value.OpeningSpeed != 1 ? "a handle to one that changed" : keeper.Same.Value.Value != 1 ? "a handle to one that did not" : keeper.Total != 3 ? $"a field that became a property: {keeper.Total}" : "";
            //2 }
        }
        """;

    private static byte[] Compile(int version) =>
        Game.CompileSource("Doorways", string.Join('\n', Source.Split('\n').Select(line => line.TrimStart() is ['/', '/', var mark and ('1' or '2'), ..] ? mark - '0' == version ? line.TrimStart()[4..] : "" : line)));

    public static void Run(Action<bool, string> check)
    {
        byte[][] versions = [Compile(1), Compile(2)];
        Kept(check, versions);
        Speed(check, versions);
    }

    private static void Kept(Action<bool, string> check, byte[][] versions)
    {
        using var scripting = new ScriptingHost();
        using var world = new GameWorld(new FrameTime(FrameSeconds));
        using var other = new GameWorld(new FrameTime(FrameSeconds));
        scripting.CSharp.Attach(world);
        scripting.CSharp.Attach(other);
        check(scripting.Host.Load(Path.GetFullPath("Doorways/Doorways.csproj"), versions[0], out var module) == ScriptingStatus.Ok, "a game of components loads");
        const int Few = 60;
        var (made, there, keeper, older) = Fill(scripting, module, world, other, Few);
        var orderBefore = Holders(world, "Game.Same");
        check(scripting.Host.Reload(module, versions[1]) == ScriptingStatus.Ok, "its newer code loads");
        var said = scripting.Host.Diagnostics(module).Select(each => each.Message).ToArray();
        check(Wrong(scripting, module, made) == "", $"each has what it had: {Wrong(scripting, module, made)}; {string.Join("; ", said)}");
        check(Wrong(scripting, module, there) == "", $"and in another world: {Wrong(scripting, module, there)}");
        check(Call(scripting, module, "Kept", keeper, made[1]) is "", $"what a script holds: {Call(scripting, module, "Kept", keeper, made[1])}");
        check(world.Entities.Find("Game.Left") is null && said.Any(line => line.Contains("Component Game.Left does not exist in the new code. It was removed from 12 entities.")), "one that is gone is taken off and said: " + string.Join("; ", said));
        check(said.Count(line => line.Contains("Door.Useless")) == 1 && !said.Any(line => line.Contains("Speed")), "a field that is gone is said once, a renamed one is not");
        check(Holders(world, "Game.Same").Order().SequenceEqual(orderBefore.Order()), "nobody is lost");
        check(scripting.CSharp.CodeOf(module)!.RemadeComponents == 2 * (Few + Few / 2 + Few / 5 * 2), $"how many were made again: {scripting.CSharp.CodeOf(module)!.RemadeComponents}");
        world.Step();
        var saved = world.Entities.Save();
        check(saved.Length > 0 && !System.Text.Encoding.Latin1.GetString(saved).Contains("Game.Left"), "a world that is saved knows nothing of what is gone");
        check(SceneText(world, made[2]).Contains("\"OpeningSpeed\""), "a scene is written with the newer fields: " + SceneText(world, made[2]));
        check(Game.IsCollected(older), "the older code is let go of");
        scripting.CSharp.Detach(world);
        scripting.CSharp.Detach(other);
    }

    /// <summary>A hundred thousand of one that changed are taken in before a person waits.</summary>
    private static void Speed(Action<bool, string> check, byte[][] versions)
    {
        // Again where it took long: whatever else the computer does meanwhile is not the reload's.
        var soonest = double.MaxValue;
        for (var round = 0; round < Rounds && soonest >= MostSeconds; round++) soonest = Math.Min(soonest, SecondsToReload(check, versions));
        Console.WriteLine($"{Many} things with a changed component reloaded: {soonest * 1000:F0} ms");
        check(soonest < MostSeconds, $"{Many} of a changed component are taken in soon: {soonest:F2} s");
    }

    private static double SecondsToReload(Action<bool, string> check, byte[][] versions)
    {
        using var scripting = new ScriptingHost();
        using var world = new GameWorld(new FrameTime(FrameSeconds));
        scripting.CSharp.Attach(world);
        scripting.Host.Load(Path.GetFullPath("Doorways/Doorways.csproj"), versions[0], out var module);
        var made = (Entity[])scripting.CSharp.CodeOf(module)!.Assembly.GetType("Game.Make")!.GetMethod("Doors")!.Invoke(null, [world, Many])!;
        var began = Stopwatch.GetTimestamp();
        var loaded = scripting.Host.Reload(module, versions[1]);
        var took = Stopwatch.GetElapsedTime(began).TotalSeconds;
        check(loaded == ScriptingStatus.Ok && Wrong(scripting, module, made) == "", $"many changed at once: {Wrong(scripting, module, made)}");
        scripting.CSharp.Detach(world);
        return took;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Entity[] Made, Entity[] There, Entity Keeper, WeakReference Older) Fill(ScriptingHost scripting, ulong module, GameWorld world, GameWorld other, int count)
    {
        var code = scripting.CSharp.CodeOf(module)!.Assembly;
        var make = code.GetType("Game.Make")!;
        var made = (Entity[])make.GetMethod("Doors")!.Invoke(null, [world, count])!;
        var there = (Entity[])make.GetMethod("Doors")!.Invoke(null, [other, count])!;
        var keeper = world.Spawn();
        make.GetMethod("Keep")!.Invoke(null, [keeper, made[1]]);
        return (made, there, keeper, new WeakReference(AssemblyLoadContext.GetLoadContext(code)));
    }

    private static object? Call(ScriptingHost scripting, ulong module, string name, params object[] given) =>
        scripting.CSharp.CodeOf(module)!.Assembly.GetType("Game.Make")!.GetMethod(name)!.Invoke(null, given);

    /// <summary>What is wrong with the first of them that is not as it was, or nothing.</summary>
    private static string Wrong(ScriptingHost scripting, ulong module, Entity[] made)
    {
        var check = scripting.CSharp.CodeOf(module)!.Assembly.GetType("Game.Make")!.GetMethod("Check")!.CreateDelegate<Func<Entity, int, EntityId, string>>();
        for (var index = 0; index < made.Length; index++)
            if (check(made[index], index, made[0].Id) is { Length: > 0 } wrong) return $"{index}: {wrong}";
        return "";
    }

    private static ulong[] Holders(GameWorld world, string component)
    {
        var held = new List<ulong>();
        foreach (var chunk in world.Entities.Query([world.Entities.Find(component)!.Value], all: true))
            foreach (var entity in chunk.Entities) held.Add(entity.Value);
        return [.. held];
    }

    private static string SceneText(GameWorld world, Entity entity) => SceneParts.All(entity);
}
