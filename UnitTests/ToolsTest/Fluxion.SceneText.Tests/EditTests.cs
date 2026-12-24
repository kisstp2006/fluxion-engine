// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>What each edit does to the text, and that undo gives the first bytes back.</summary>
static class EditTests
{
    private static readonly Guid RoomKey = new(Room), LampKey = new(Lamp), BallKey = new(Ball);

    public static void Run()
    {
        ChangesOneLine();
        AddsAndRemoves();
        KeepsWhatIsByHand();
        AddsEntities();
        DeletesEntities();
        MovesEntities();
        KeepsHistory();
        RefusesWhatIsWrong();
    }

    private static void ChangesOneLine()
    {
        Changes(Plain, edit => edit.Set(BallKey, "Sprite/color/r", "0.5"), ("\"r\": 1.0,", "\"r\": 0.5,"));
        Changes(Plain, edit => edit.Set(BallKey, "Sprite/color", """{ "a": 1, "b": 0.25, "g": 0.5, "r": 0.5 }"""), ("\"r\": 1.0,", "\"r\": 0.5,"));
        Changes(Plain, edit => edit.Set(LampKey, "SpotLight3D/intensity", "900"), ("\"intensity\": 500", "\"intensity\": 900"));
        Changes(Plain, edit => edit.Set(LampKey, "SpotLight3D", """{"intensity":500,"color":[1,0.5,1]}"""), ("[1, 1, 1]", "[1, 0.5, 1]"));
        Changes(Plain, edit => edit.Set(LampKey, "scripts/0/Speed", "3"), ("\"Speed\": 2", "\"Speed\": 3"));
        Changes(Plain, edit => edit.Set(LampKey, "name", "\"Lámpa\""), ("\"name\": \"Lamp\"", "\"name\": \"Lámpa\""));
        Changes(Plain, edit =>
        {
            edit.Set(LampKey, "SpotLight3D/intensity", "501");
            edit.Set(LampKey, "SpotLight3D/intensity", "502");
        }, ("\"intensity\": 500", "\"intensity\": 502"));
    }

    private static void AddsAndRemoves()
    {
        Changes(Plain, edit => edit.Set(LampKey, "SpotLight3D/range", "4"), ("\"color\": [1, 1, 1]", "\"color\": [1, 1, 1],\n        \"range\": 4"));
        Changes(Plain, edit => edit.Set(RoomKey, "Transform3D/position", "[1, 2, 3]"), ("{}", "{ \"position\": [1, 2, 3] }"));
        Changes(Plain, edit => edit.Set(LampKey, "Transform3D/position/x", "1"),
            ("\"color\": [1, 1, 1]\n      },", "\"color\": [1, 1, 1]\n      },\n      \"Transform3D\": { \"position\": { \"x\": 1 } },"));
        Changes(Plain, edit => edit.Set(LampKey, "scripts/1", """{ "type": "Example.Hum" }"""), ("\" }\n      ]", "\" },\n        { \"type\": \"Example.Hum\" }\n      ]"));
        Changes(Plain, edit => edit.Set(BallKey, "enabled", "false"), ("\"name\": \"Ball\",", "\"name\": \"Ball\",\n      \"enabled\": false,"));
        Changes(Plain, edit => edit.Set(BallKey, "Follow", $$"""{ "target": "{{Lamp}}", "others": ["{{Room}}", "{{Lamp}}"], "speed": 1 }"""), ("\"] }", "\"], \"speed\": 1 }"));
        // A value of several lines takes the indent of its place and the file's line breaks.
        foreach (var lineBreak in new[] { "\n", "\r\n" })
        {
            var file = Read(Plain.Replace("\n", lineBreak));
            using var edit = file.Edit("add a box");
            edit.Set(RoomKey, "Box", "{\r\n    \"size\": 1\n  }");
            Expect.Text(file, Plain.Replace("\"Transform3D\": {}", "\"Transform3D\": {},\n      \"Box\": {\n        \"size\": 1\n      }").Replace("\n", lineBreak), "lines are fitted");
        }
        Changes(Plain, edit => edit.Remove(BallKey, "Follow/target"), ($"\"target\": \"{Lamp}\", ", ""));
        Changes(Plain, edit => edit.Remove(LampKey, "SpotLight3D/color"), ("500,\n        \"color\": [1, 1, 1]", "500"));
        Changes(Plain, edit => edit.Remove(LampKey, "SpotLight3D"), ("\"SpotLight3D\": {\n        \"intensity\": 500,\n        \"color\": [1, 1, 1]\n      },\n      ", ""));
        Changes(Plain, edit =>
        {
            foreach (var part in new[] { "r", "g", "b", "a" }) edit.Remove(BallKey, "Sprite/color/" + part);
        }, ("{\n          \"r\": 1.0,\n          \"g\": 0.5,\n          \"b\": 0.25,\n          \"a\": 1.0\n        }", "{}"));
        Changes(Plain, edit => edit.Remove(LampKey, "scripts/0"), ($$"""

                    { "type": "Example.Flicker", "Speed": 2, "Target": "{{Ball}}" }

            """.ReplaceLineEndings("\n") + "      ", ""));
        // The way another tool writes: the keys in order, with a space before each colon.
        var sorted = $$"""
            { "entities" : [
              {
                "Sprite" : { "width" : 2 },
                "name" : "a",
                "uuid" : "{{Ball}}"
              }
            ], "fluxion_scene" : 3 }
            """.ReplaceLineEndings("\n");
        Changes(sorted, edit => edit.Set(BallKey, "Label", "{}"), ("\"width\" : 2 },", "\"width\" : 2 },\n    \"Label\" : {},"));
        Changes(sorted, edit => edit.Set(BallKey, "Sprite/height", "1"), ("\"width\" : 2", "\"width\" : 2, \"height\" : 1"));
    }

    private static void KeepsWhatIsByHand()
    {
        Changes(ByHand, edit => edit.Set(BallKey, "Sprite/color/r", "0"), ("\"r\": 1", "\"r\": 0"));
        Changes(ByHand, edit => edit.Set(BallKey, "Sprite/height", "20"), ("20 // in units", "20, // in units\n        \"height\": 20"));
        Changes(ByHand, edit => edit.Remove(BallKey, "Sprite/width"), (", // more of it later\n        \"width\": 20 // in units", " // more of it later"));
        Changes(ByHand, edit => edit.Remove(BallKey, "Sprite/color"), ("\n        // Red, as the ball is.\n        \"color\": { \"r\": 1 }, // more of it later", ""));
        Changes(ByHand, edit => edit.Set(LampKey, "SpotLight3D/intensity", "500"));
        Changes(ByHand, edit => edit.Set(LampKey, "SpotLight3D/intensity", "501"), ("5e2", "501"));
        Changes(ByHand, edit => edit.Remove(BallKey, "uuid2"));
        Changes(ByHand, edit => edit.Delete(BallKey), ("""
            , {
                  "Sprite": {
                    // Red, as the ball is.
                    "color": { "r": 1 }, // more of it later
                    "width": 20 // in units
                  },
                  "name": "Gömb",
                  "uuid": "33333333-3333-4333-8333-333333333333", // last here
                },
            """.ReplaceLineEndings("\n"), ""), ($"\"parent\": \"{Lamp}\" }}\n    ", $"\"parent\": \"{Lamp}\" }},"));
        var file = Read(ByHand);
        using (var edit = file.Edit("name the room"))
        {
            edit.Set(file.Entities[0].Key, "name", "\"Hall\"");
            edit.Commit();
        }
        Expect.Text(file, ByHand.Replace("\"name\": \"Room\"", "\"name\": \"Hall\""), "an entity without a UUID is edited, and still has none");
    }

    private static void AddsEntities()
    {
        const string New = "44444444-4444-4444-8444-444444444444";
        Changes(Plain, edit => Expect.Equal(edit.Add($$"""{ "uuid": "{{New}}", "name": "Chair" }""", RoomKey, LampKey).Single(), new Guid(New), "a free UUID is kept"),
            ($"\"Target\": \"{Ball}\" }}\n      ]\n    }},", $$"""
            "Target": "{{Ball}}" }
                  ]
                },
                { "uuid": "{{New}}", "parent": "{{Room}}", "name": "Chair" },
            """.ReplaceLineEndings("\n")));
        Changes("{\n  \"fluxion_scene\": 3\n}\n", edit => edit.Add($$"""{ "uuid": "{{New}}" }""", null, null),
            ("3\n", $"3,\n  \"entities\": [\n    {{ \"uuid\": \"{New}\" }}\n  ]\n"));
        Changes("{ \"fluxion_scene\": 3, \"entities\": [] }", edit => edit.Add($$"""{ "uuid": "{{New}}" }""", null, null), ("[]", $"[ {{ \"uuid\": \"{New}\" }} ]"));

        // A copied branch, added beside itself: its UUIDs are made anew, and what the copies say of each other follows.
        var file = Read(Plain);
        string[] copied = [Encoding.UTF8.GetString(Whole(file, RoomKey)), Encoding.UTF8.GetString(Whole(file, LampKey))];
        IReadOnlyList<Guid> keys;
        using (var edit = file.Edit("paste"))
        {
            keys = edit.Add($"[{string.Join(',', copied)}, {{ \"name\": \"Watcher\", \"Follow\": {{ \"target\": \"{Lamp}\", \"other\": \"{Ball}\" }} }}]", BallKey, null);
            edit.Commit();
        }
        var (room, lamp, watcher) = (file.Find(keys[0])!, file.Find(keys[1])!, file.Find(keys[2])!);
        Expect.True(keys.Distinct().Count() == 3 && !keys.Contains(RoomKey) && !keys.Contains(LampKey), "taken UUIDs are made anew");
        Expect.True(room.Parent == BallKey && lamp.Parent == room.Key && watcher.Parent == BallKey, "a branch hangs where it is put");
        Expect.True(watcher.Json("Follow/target") == $"\"{lamp.Key}\"" && watcher.Json("Follow/other") == $"\"{Ball}\"", "references inside it follow, and others stay");
        Expect.True(lamp.Json("scripts/0/Target") == $"\"{Ball}\"", "in scripts too");
        Expect.True(SceneFile.Read(file.ToBytes(), "again").Entities.Select(entity => entity.Key).SequenceEqual(file.Entities.Select(entity => entity.Key)), "and are what is written");
    }

    private static void DeletesEntities()
    {
        // The lamp goes with the room, and what pointed at them points at nothing.
        var file = Read(Plain);
        using (var edit = file.Edit("delete"))
        {
            edit.Delete(RoomKey);
            edit.Commit();
        }
        var ball = file.Entities.Single();
        Expect.Equal(ball.Json("Follow"), "{ \"target\": null, \"others\": [null, null] }", "references to what is deleted");
        Expect.Equal(ball.Json("Sprite/texture"), "\"uid://2f8a1c40-1111-4111-8111-111111111111\"", "an asset is none");
        Expect.True(Encoding.UTF8.GetString(file.ToBytes()).StartsWith("{\n  \"fluxion_scene\": 3,\n  \"entities\": [\n    {\n      \"uuid\": \"333", StringComparison.Ordinal), "the list begins as before");
        file.History.Undo();
        Expect.Text(file, Plain, "undone");
        file.History.Redo();
        using (var edit = file.Edit("delete the last"))
        {
            edit.Delete(BallKey);
            edit.Commit();
        }
        Expect.Text(file, "{\n  \"fluxion_scene\": 3,\n  \"entities\": []\n}\n", "nothing is left");
        file.History.Undo();
        file.History.Undo();
        Expect.Text(file, Plain, "both undone");

        // Of two entities with one UUID one goes: what points at them points at the other.
        var twins = Read(ByHand);
        using (var edit = twins.Edit("delete a twin"))
        {
            edit.Delete(LampKey);
            edit.Commit();
        }
        Expect.True(twins.Entities.Count == 3 && twins.Entities[1].Parent == LampKey, "the UUID still names the other twin");
    }

    private static void MovesEntities()
    {
        Changes(Plain, edit => edit.Move(BallKey, RoomKey, LampKey), ($"\"uuid\": \"{Ball}\",", $"\"uuid\": \"{Ball}\",\n      \"parent\": \"{Room}\","));
        Changes(Plain, edit => edit.Move(LampKey, null, RoomKey), ($"\n      \"parent\": \"{Room}\",", ""));
        Changes(Plain, edit => edit.Move(LampKey, RoomKey, null));
        var file = Read(Plain);
        using (var edit = file.Edit("ball first"))
        {
            edit.Move(BallKey, null, null);
            Expect.True(edit.Commit() is { Lists.Count: 1 }, "one entity moves");
        }
        Expect.Equal(string.Join(' ', file.Entities.Select(entity => entity.Name)), "Ball Room Lamp", "the order");
        Expect.Equal(SceneFile.Read(file.ToBytes(), "again").Entities.Count, 3, "and it is a scene");
        file.History.Undo();
        Expect.Text(file, Plain, "moved back");
        Changes(Plain, edit =>
        {
            edit.Move(BallKey, null, null);
            edit.Move(BallKey, null, RoomKey);
        });
    }

    private static void KeepsHistory()
    {
        var file = Read(Plain);
        var history = file.History;
        var heard = new List<SceneStepKind>();
        file.Changed += step => heard.Add(step.Kind);
        Expect.True(!history.CanUndo && history.NextUndo is null && history.Undo() is null, "nothing to undo at first");
        Dim(1);
        Dim(2);
        Dim(2);
        Expect.True(history.NextUndo == "dim to 2" && history.HeldBytes > 0, "the last step");
        Expect.True(history.Undo()!.Name == "dim to 2" && history.NextUndo == "dim to 1" && history.NextRedo == "dim to 2", "one step back; the edit that changed nothing left none");
        history.Undo();
        Expect.Text(file, Plain, "all undone");
        history.Redo();
        Dim(3);
        Expect.True(!history.CanRedo && history.NextUndo == "dim to 3", "a new edit ends the redo steps");
        Expect.True(heard.SequenceEqual([SceneStepKind.Edit, SceneStepKind.Edit, SceneStepKind.Undo, SceneStepKind.Undo, SceneStepKind.Redo, SceneStepKind.Edit]), "each is told");
        for (var intensity = 4; intensity < 100; intensity++) Dim(intensity);
        const int Few = 1000;
        history.MostBytes = Few;
        Expect.True(history.HeldBytes <= Few, "the oldest steps go");
        var left = 0;
        for (; history.CanUndo; left++) history.Undo();
        Expect.True(left is > 1 and < 90 && file.Find(LampKey)!.Json("SpotLight3D/intensity") == $"{99 - left}", $"{left} steps are left");
        history.MostBytes = 1;
        Dim(1);
        Expect.True(history.CanUndo, "the newest always stays");

        file = Read(Plain);
        using (var edit = file.Edit("cancelled"))
        {
            edit.Set(LampKey, "SpotLight3D/intensity", "1");
            edit.Delete(RoomKey);
            edit.Add("{}", null, null);
            edit.Cancel();
        }
        Expect.Text(file, Plain, "a cancelled edit leaves nothing");
        using (var edit = file.Edit("let go")) edit.Move(LampKey, null, null);
        Expect.True(!file.History.CanUndo && file.Find(LampKey)!.Parent == RoomKey, "nor one let go");
        Expect.Text(file, Plain, "let go");

        void Dim(int intensity)
        {
            using var edit = file.Edit($"dim to {intensity}");
            edit.Set(LampKey, "SpotLight3D/intensity", $"{intensity}");
            edit.Commit();
        }
    }

    private static void RefusesWhatIsWrong()
    {
        var file = Read(ByHand);
        using (var edit = file.Edit("wrong"))
        {
            Refuses(() => edit.Set(BallKey, "name", "Gömb"));
            Refuses(() => edit.Set(BallKey, "name", "1, 2"));
            Refuses(() => edit.Set(BallKey, "name", ""));
            Refuses(() => edit.Set(BallKey, "name/first", "1"));
            Refuses(() => edit.Set(BallKey, "scripts/0", "{}"));
            Refuses(() => edit.Set(BallKey, "Sprite//color", "1"));
            Refuses(() => edit.Set(BallKey, "uuid", "1"));
            Refuses(() => edit.Set(BallKey, "parent", "null"));
            Refuses(() => edit.Set(new(Room), "name", "1"));
            Refuses(() => edit.Move(LampKey, LampKey, null));
            Refuses(() => edit.Move(LampKey, null, LampKey));
            Refuses(() => edit.Move(BallKey, file.Entities[0].Key, null));
            Refuses(() => edit.Add("[1]", null, null));
            Refuses(() => edit.Add("{}", BallKey, LampKey));
            Expect.Throws<InvalidOperationException>(() => file.Edit("second"), "a second edit");
            Expect.Throws<InvalidOperationException>(() => file.History.Undo(), "undo in an edit");
            Expect.True(edit.Commit() is null, "what is refused changes nothing");
            Expect.Throws<InvalidOperationException>(() => edit.Delete(BallKey), "an edit that is over");
        }
        Expect.Text(file, ByHand, "what is refused");

        static void Refuses(Action action) => Expect.Throws<ArgumentException>(action, "a wrong edit");
    }

    /// <summary>Does an edit, and checks that just these texts are changed for others, in every way of writing lines, that
    /// undo gives the first bytes back and redo the last.</summary>
    private static void Changes(string scene, Action<SceneEdit> action, params (string From, string To)[] changes)
    {
        foreach (var write in new Func<string, string>[] { text => text, text => text.Replace("\n", "\r\n"), text => "\uFEFF" + text.Replace("  ", "\t") })
        {
            var (before, after) = (write(scene), scene);
            foreach (var (from, to) in changes)
            {
                Expect.Equal(after.Split(from).Length, 2, $"\"{from}\" is once in the scene");
                after = after.Replace(from, to);
            }
            after = write(after);
            var file = Read(before);
            using (var edit = file.Edit("change"))
            {
                action(edit);
                Expect.Equal(edit.Commit() is null, changes.Length == 0, "a step is left where something changed");
            }
            Expect.Text(file, after, "after the edit");
            file.History.Undo();
            Expect.Text(file, before, "undone");
            file.History.Redo();
            Expect.Text(file, after, "done again");
        }
    }

    private static byte[] Whole(SceneFile file, Guid key)
    {
        var text = Encoding.UTF8.GetString(file.ToBytes());
        var start = text.LastIndexOf('{', text.IndexOf($"\"uuid\": \"{key}\"", StringComparison.Ordinal));
        return Encoding.UTF8.GetBytes(text[start..(text.IndexOf("\n    }", start, StringComparison.Ordinal) + "\n    }".Length)]);
    }

    private static SceneFile Read(string text) => SceneFile.Read(Encoding.UTF8.GetBytes(text), "test");
}
