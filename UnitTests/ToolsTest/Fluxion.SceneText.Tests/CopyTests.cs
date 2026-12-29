// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json.Nodes;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>Things copied where they stand, and what a drag asks of each of many: values that are the same however they are written.</summary>
static class CopyTests
{
    private static readonly Guid RoomKey = new(Room), LampKey = new(Lamp), BallKey = new(Ball);

    public static void Run(IReadOnlyList<TestScene> scenes)
    {
        CopiesStandBehind();
        WhatHangsInParts();
        SaysWhatWasPutIn();
        foreach (var scene in scenes) CopiesOf(scene);
        SameNumbers();
        Rehearses();
    }

    private static void CopiesStandBehind()
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "plain");
        IReadOnlyList<(Guid Of, Guid Copy)> copies;
        using (var edit = file.Edit("copy"))
        {
            // The lamp hangs from the room, and goes with it.
            copies = edit.Copy([BallKey, LampKey, RoomKey]);
            edit.Commit();
        }
        Expect.True(copies.Select(copy => copy.Of).SequenceEqual([RoomKey, BallKey]), "each that hangs from no other is copied once");
        var (room, ball) = (copies[0].Copy, copies[1].Copy);
        var lamp = file.Entities.Single(entity => entity.Parent == room).Key;
        Expect.True(file.Entities.Select(entity => entity.Key).SequenceEqual([RoomKey, LampKey, room, lamp, BallKey, ball]), "each copy is behind what it is of, with what hangs from that");
        Expect.Equal(file.Find(ball)!.Json("Follow"), $$"""{ "target": "{{lamp}}", "others": ["{{room}}", "{{lamp}}"] }""", "what the copies say of each other leads to the copies");
        Expect.Equal(file.Find(lamp)!.Json("scripts/0/Target"), $"\"{ball}\"", "in scripts too");
        Expect.Equal(file.Find(BallKey)!.Json("Follow/target"), $"\"{Lamp}\"", "and what was there still names what it named");
        Expect.True(Encoding.UTF8.GetString(file.ToBytes()).Contains($"    }},\n    {{\n      \"uuid\": \"{room}\",\n      \"name\": \"Room\",\n", StringComparison.Ordinal), "a copy looks like what it is of");
    }

    /// <summary>What hangs from a part of an instance goes with it, though the part is in no text here.</summary>
    /// <summary>What a file beside the scene says of a thing can be said of its copy, by what the edit tells of it.</summary>
    private static void SaysWhatWasPutIn()
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "plain");
        var text = "[" + string.Join(",", file.Entities.Where(entity => entity.Key == RoomKey || entity.Key == LampKey).Select(entity => Encoding.UTF8.GetString(entity.Object.Span))) + "]";
        using var edit = file.Edit("copy");
        Expect.Equal(edit.CalledNow.Count, 0, "nothing was put in yet");
        var copies = edit.Copy([RoomKey]);
        Expect.True(edit.CalledNow is [var first] && first.Count == 2 && first[RoomKey] == copies[0].Copy && file.Find(first[LampKey])!.Parent == first[RoomKey], "all that was copied, and not the topmost alone");
        var added = edit.Add(text, null, null);
        Expect.True(edit.CalledNow is [_, var second] && second[RoomKey] == added[0] && second[LampKey] == added[1], "and what was added from a text whose names are taken");
        var renewed = edit.Renew([added[1]]);
        Expect.True(edit.CalledNow[1][LampKey] == renewed[added[1]] && edit.CalledNow[0][LampKey] != added[1] && edit.CalledNow[2][added[1]] == renewed[added[1]], "by what they are called now");
        edit.Cancel();
    }

    private static void WhatHangsInParts()
    {
        const string Desk = "aaaaaaaa-0000-4000-8000-000000000001", Pen = "aaaaaaaa-0000-4000-8000-000000000002", Fly = "aaaaaaaa-0000-4000-8000-000000000003";
        // In place of the file, each instance has one part.
        static Guid PartIn(Guid instance)
        {
            var bytes = instance.ToByteArray();
            bytes[^1] ^= 0x80;
            return new(bytes);
        }
        static Guid? PartOf(Guid from, Guid to, Guid part) => part == PartIn(from) ? PartIn(to) : null;
        SceneFile Read()
        {
            var read = SceneFile.Read(Encoding.UTF8.GetBytes($$"""
                { "fluxion_scene": 3, "entities": [
                  { "uuid": "{{Desk}}", "name": "Desk", "instance": "res://desk.json" },
                  { "uuid": "{{Pen}}", "parent": "{{PartIn(new(Desk))}}", "name": "Pen", "Follow": { "target": "{{PartIn(new(Desk))}}" } },
                  { "uuid": "{{Fly}}", "name": "Fly", "Follow": { "target": "{{PartIn(new(Desk))}}", "others": ["{{Pen}}"] } }
                ] }
                """), "desk");
            read.InstanceAround = uuid => read.Entities.FirstOrDefault(entity => entity.Instance is not null && PartIn(entity.Key) == uuid)?.Key;
            return read;
        }

        var file = Read();
        Expect.Equal(file.PathOf(file.Find(new(Pen))!), "Desk/Pen", "it hangs from the instance");
        Guid desk;
        using (var edit = file.Edit("copy"))
        {
            Expect.Throws<ArgumentException>(() => edit.Move(new(Desk), new(Pen), null), "an instance cannot hang from what hangs in it");
            desk = edit.Copy([new(Desk), new(Pen)], PartOf).Single().Copy;
            edit.Commit();
        }
        var pen = file.Entities.Single(entity => entity.Name == "Pen" && entity.Key != new Guid(Pen));
        Expect.True(pen.Parent == PartIn(desk) && pen.Json("Follow/target") == $"\"{PartIn(desk)}\"", "a copy of the instance has a copy of it in the same part");

        using (var edit = file.Edit("add"))
        {
            string TextOf(string uuid) => Encoding.UTF8.GetString(file.Find(new(uuid))!.Object.Span);
            var added = edit.Add($"[{TextOf(Desk)}, {TextOf(Pen)}]", new(Fly), null, PartOf);
            Expect.True(file.Find(added[0])!.Parent == new Guid(Fly) && file.Find(added[1])!.Parent == PartIn(added[0]), "so has one that is put in");
            var part = edit.Add($$"""{ "uuid": "{{PartIn(new(Desk))}}", "Follow": { "target": "{{PartIn(new(Desk))}}" } }""", null, null);
            Expect.True(part[0] != PartIn(new(Desk)) && file.Find(new(Fly))!.Json("Follow/target") == $"\"{PartIn(new(Desk))}\"", "what is added is not called as a part is, and the part keeps its name");
            edit.Commit();
        }

        file = Read();
        using (var edit = file.Edit("delete"))
        {
            edit.Delete(new Guid(Desk));
            edit.Commit();
        }
        Expect.True(file.Entities is [var fly] && fly.Json("Follow") == """{ "target": null, "others": [null] }""", "it is deleted with it, and nobody names the part any more");
    }

    /// <summary>Of every scene a third of the entities, whatever hangs from what in it.</summary>
    private static void CopiesOf(TestScene scene)
    {
        const int OneIn = 3;
        var file = SceneFile.Read(scene.Bytes, scene.Name);
        if (file.Entities.Count == 0) return;
        var before = file.Entities.ToDictionary(entity => entity.Key, entity => entity.Object.ToArray());
        SceneEntity[] order = [.. file.Entities];
        using (var edit = file.Edit("copy"))
        {
            var copies = edit.Copy([.. order.Where((_, index) => index % OneIn == 0).Select(entity => entity.Key)]);
            Expect.True(copies.Count > 0, $"{scene.Name}: something is copied");
            foreach (var (of, copy) in copies)
            {
                var (first, second) = (file.Find(of)!, file.Find(copy)!);
                Expect.True(second.Uuid == copy && second.Name == first.Name && second.Parts.SequenceEqual(first.Parts), $"{scene.Name}: a copy is as what it is of");
            }
            edit.Commit();
        }
        Expect.True(file.Entities.Where(entity => before.ContainsKey(entity.Key)).SequenceEqual(order), $"{scene.Name}: what was there keeps its order");
        foreach (var (key, text) in before) Expect.SameBytes(file.Find(key)!.Object.ToArray(), text, $"{scene.Name}: and its text");
        var again = SceneFile.Read(file.ToBytes(), scene.Name);
        Expect.True(again.Entities.Select(entity => (entity.Uuid, entity.Parent, entity.Name)).SequenceEqual(file.Entities.Select(entity => (entity.Uuid, entity.Parent, entity.Name))), $"{scene.Name}: it is read as it was written");
        file.History.Undo();
        Expect.SameBytes(file.ToBytes(), scene.Bytes, $"{scene.Name}: undone");
        file.History.Redo();
        Expect.SameBytes(file.ToBytes(), again.ToBytes(), $"{scene.Name}: and done again");
    }

    private static void SameNumbers()
    {
        (string First, string Second, bool Same)[] pairs =
        [
            ("1", "1.0", true), ("1.50", "1.5", true), ("10", "1", false), ("0.5", "0.05", false), ("-1", "1", false), ("0", "0.00", true), ("5e2", "500", true),
            ("100", "1e2", true), ("-0.5", "-0.50", true), ("1", "\"1\"", false), ("[1, 2.0]", "[1,2]", true), ("{ }", "{}", true), ("null", "0", false), ("0.1", "1", false),
        ];
        foreach (var (first, second, same) in pairs)
        {
            var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "plain");
            using var edit = file.Edit("number");
            edit.Set(RoomKey, "Test/value", first);
            edit.Set(RoomKey, "Test/value", second);
            var now = file.Find(RoomKey)!.Json("Test/value");
            Expect.Equal(now, same ? first : second, $"{first} given {second}");
            Expect.True(JsonNode.DeepEquals(JsonNode.Parse(now!), JsonNode.Parse(second)), $"{first} given {second} means the second");
        }
    }

    private static void Rehearses()
    {
        string[] Left() => Directory.GetDirectories(Path.GetTempPath(), "fluxion-rehearsal-*");
        var before = Left().Length;
        SceneRehearsal.Do();
        Expect.True(Left().Length <= before, "a rehearsal leaves nothing on the disk");
    }
}
