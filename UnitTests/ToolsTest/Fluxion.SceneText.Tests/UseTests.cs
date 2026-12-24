// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>Who names a UUID, and at which path.</summary>
static class UseTests
{
    private const int Many = 100_000, OneInHowMany = 1000, MostMilliseconds = 500;

    public static void Run()
    {
        FindsEachPath();
        FindsAmongMany();
    }

    private static void FindsEachPath()
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "plain");
        Expect.True(Told(file.UsesOf(new HashSet<Guid> { new(Ball) })).SequenceEqual(["Lamp scripts/0/Target"]), "a script's field: " + string.Join(", ", Told(file.UsesOf(new HashSet<Guid> { new(Ball) }))));
        Expect.True(Told(file.UsesOf(new HashSet<Guid> { new(Lamp), new(Room) })).SequenceEqual(["Ball Follow/target", "Ball Follow/others/0", "Ball Follow/others/1"]), "a component's, and a list's items; a parent is no use");
        using (var edit = file.Edit("link"))
        {
            edit.Set(new(Room), "connections", $$"""[{ "on": "Timer.Timeout", "to": "{{Ball}}", "with": { "a/b": "{{Ball}}" } }]""");
            edit.Set(new(Room), "changes", $$"""[{ "uuid": "{{Ball}}", "path": "Ball", "scripts": [{ "type": "A", "uuid": "{{Ball}}" }], "Follow": { "target": "{{Ball}}" } }]""");
            edit.Commit();
        }
        var uses = file.UsesOf(new HashSet<Guid> { new(Ball) });
        Expect.True(Told(uses).SequenceEqual(["Room connections/0/to", "Room connections/0/with/a~1b", "Room changes/0/scripts/0/uuid", "Room changes/0/Follow/target", "Lamp scripts/0/Target"]),
            "a connection's, and what is changed in a part, but not which part that is: " + string.Join(", ", Told(uses)));
        foreach (var use in uses) Expect.Equal(file.Find(use.Entity)!.Json(use.Path), $"\"{use.Named}\"", "the path leads to it");
        // Another thread is given the text as it was, while the scene goes on being changed.
        var (room, text) = (file.Find(new(Room))!, file.Find(new(Room))!.Object);
        using (var edit = file.Edit("on")) edit.Remove(new(Room), "connections");
        Expect.True(SceneUse.In(room.Key, text).SequenceEqual(uses.Where(use => use.Entity == room.Key)), "from a text of before: " + string.Join(", ", Told(SceneUse.In(room.Key, text))));
        Expect.True(file.UsesOf(uuid => file.Find(uuid) is null).Count == 0, "nothing is missing");
        file.History.Undo();
        Expect.Equal(file.UsesOf(new HashSet<Guid> { new(Ball) }).Count, 1, "after an undo too");

        IEnumerable<string> Told(IReadOnlyList<SceneUse> uses) => uses.Select(use => $"{file.Find(use.Entity)!.Name} {use.Path}");
    }

    private static void FindsAmongMany()
    {
        var target = Key(0);
        var text = new StringBuilder("{ \"fluxion_scene\": 3, \"entities\": [\n");
        for (var at = 0; at < Many; at++)
            text.Append(CultureInfo.InvariantCulture, $"{(at == 0 ? "" : ",\n")}{{ \"uuid\": \"{Key(at)}\", \"name\": \"Thing {at}\", \"Transform3D\": {{ \"x\": {at} }}, \"scripts\": [{{ \"type\": \"A\", \"Next\": \"{Key(at % OneInHowMany == 0 ? 0 : at - 1)}\" }}] }}");
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(text.Append("\n] }").ToString()), "many");
        var watch = Stopwatch.StartNew();
        var uses = file.UsesOf(new HashSet<Guid> { target });
        var first = watch.Elapsed.TotalMilliseconds;
        Expect.Equal(uses.Count, Many / OneInHowMany + 1, "each that names it");
        watch.Restart();
        Expect.Equal(file.UsesOf(uuid => file.Find(uuid) is null).Count, 0, "none names what is not there");
        var missing = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"         who names one of {Many} things: {first:0.0} ms; who names one that is missing: {missing:0.0} ms"));
        Expect.True(first < MostMilliseconds, $"found in {first} ms");

        static Guid Key(int at) => new(at + 1, 0, 0x4000, [0x80, 0, 0, 0, 0, 0, 0, 1]);
    }
}
