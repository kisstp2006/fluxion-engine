// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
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
        ChangesInsideInstances();
        MovesNotesAlong();
        KeepsEachNote();
        LeavesNotesSetApart();
        LeavesNothingBehind();
        KeepsMadeUpKeysApart();
        KeepsWhatHasNoLetters();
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

    /// <summary>What comes and goes again, as a difference that is put back, leaves every byte: comments, and what shares a line.</summary>
    private static void LeavesNothingBehind()
    {
        const string Desk = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
        foreach (var entity in new[]
        {
            """
            { "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "name": "Desk", "instance": "uid://desk" }
            """,
            """
            { "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
              "name": "Desk", "instance": "uid://desk", // by the door
              "Transform3D": {}
            }
            """,
            """
            {
              "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "name": "Desk", /* a desk */ "instance": "uid://desk", // by the door
              // where it stands
              "Transform3D": {}, "Sprite": {} // the last
            }
            """,
        })
            foreach (var part in new[] { "enabled", "groups", "removed", "changes", "scripts", "PointLight3D" })
            {
                var text = $$"""{ "fluxion_scene": 3, "entities": [ {{entity}} ] }""".Replace("\r", "");
                var file = Read(text);
                using var edit = file.Edit("there and back");
                edit.Set(new(Desk), part, "[]");
                Expect.True(file.Entities[0].Json(part) == "[]", part + " is there");
                edit.Remove(new(Desk), part);
                Expect.Text(file, text, part + " came and went");
            }
    }

    private static void ChangesInsideInstances()
    {
        const string Desk = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", Bulb = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", Shade = "cccccccc-cccc-4ccc-8ccc-cccccccccccc", Copied = "dddddddd-dddd-4ddd-8ddd-dddddddddddd";
        const string Before = """
            {
              "fluxion_scene": 3,
              "entities": [
                {
                  "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
                  "instance": "uid://desk",
                  "Transform3D": {}
                }
              ]
            }
            """;
        var file = Read(Before.Replace("\r", ""));
        var (desk, bulb, shade) = (new Guid(Desk), new Guid(Bulb), new Guid(Shade));
        using (var edit = file.Edit("brighter"))
        {
            edit.SetInside(desk, bulb, "Lamp/Bulb", "SpotLight3D/intensity", "900");
            edit.SetInside(desk, bulb, "Lamp/Bulb", "SpotLight3D/range", "4");
            edit.TakeOffInside(desk, bulb, "Lamp/Bulb", "AudioPlayer3D");
            edit.TakeOffInside(desk, bulb, "Lamp/Bulb", "Game.Hum#2");
            edit.TakeOffInside(desk, bulb, "Lamp/Bulb", "Game.Hum#2");
            edit.SetInside(desk, shade, "Lamp/Shade", "enabled", "false");
            edit.DeleteInside(desk, shade, "Lamp/Shade");
            edit.Commit();
        }
        var entity = file.Entities[0];
        Expect.Equal(entity.Json("changes/0/SpotLight3D"), """{ "intensity": 900, "range": 4 }""", "the changed fields of a part");
        Expect.Equal(entity.Json("changes/0/removed"), """["AudioPlayer3D","Game.Hum#2"]""", "what a part is without");
        Expect.True(entity.Changes is [{ Path: "Lamp/Bulb", IsDeleted: false, Changed: ["SpotLight3D", "removed"] or ["removed", "SpotLight3D"] }, { IsDeleted: true, Changed.Count: 0 }] && entity.Changes[1].Part == shade,
            "the changes are listed: " + entity.Json("changes"));
        using (var edit = file.Edit("copy"))
        {
            var copy = edit.Add(Encoding.UTF8.GetString(entity.Body), null, desk, (_, _, part) => part == bulb ? new Guid(Copied) : null)[0];
            Expect.Equal(file.Find(copy)!.Changes[0].Part, new Guid(Copied), "a copied instance's changes follow its new UUID");
        }
        using (var edit = file.Edit("back"))
        {
            edit.PutBack(desk, bulb, "SpotLight3D/range");
            Expect.Equal(entity.Json("changes/0/SpotLight3D"), """{ "intensity": 900 }""", "a field is put back");
            edit.PutBack(desk, bulb, "SpotLight3D/intensity");
            Expect.True(entity.Json("changes/0/SpotLight3D") is null, "a component with no change left goes");
            edit.PutBack(desk, bulb, "removed");
            edit.PutBack(desk, shade);
            Expect.Text(file, Before.Replace("\r", ""), "with every change put back the file is as it was");
            Expect.Throws<ArgumentException>(() => edit.SetInside(desk, bulb, "Bulb", "SpotLight3D/range", "4 5"), "a wrong value");
            Expect.Text(file, Before.Replace("\r", ""), "a wrong value writes nothing");
        }
        using var wrong = Read(Plain).Edit("wrong");
        Expect.Throws<ArgumentException>(() => wrong.SetInside(LampKey, bulb, "Bulb", "enabled", "false"), "what is no instance has no parts to change");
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

    private static void MovesNotesAlong()
    {
        const string Yard = "[ // the yard\n", Sun = $"    // The sun.\n    {{ \"uuid\": \"{Room}\", \"name\": \"Sun\" }}", Six = " // sets at six\n",
            Heading = "\n    // ===== Lamps from here on =====\n    // { \"name\": \"Old lamp\" },\n\n",
            Key = $"    // The key light. Above 900 the wall burns out.\n    // Ask before it is moved.\n    {{\n      \"uuid\": \"{Lamp}\",\n      \"name\": \"Key\"\n    }}", Door = " // by the door\n",
            Fill = $"    {{ \"uuid\": \"{Ball}\", \"name\": \"Fill\" }}", End = "    // No more lamps.\n";
        Expect.True(WithNotes.Contains(Yard + Sun + "," + Six + Heading + Key + "," + Door + Fill + "\n" + End), "the parts are those of the scene");
        Becomes(edit => edit.Move(LampKey, null, null), Yard + Key + "," + Door + Sun + "," + Six + Heading + Fill + "\n" + End);
        Becomes(edit => edit.Move(LampKey, null, BallKey), Yard + Sun + "," + Six + Heading + Fill + ",\n" + Key + Door + End);
        Becomes(edit => edit.Move(BallKey, null, RoomKey), Yard + Sun + "," + Six + Fill + ",\n" + Heading + Key + Door + End);
        Becomes(edit => edit.Move(RoomKey, null, BallKey), Yard + Heading + Key + "," + Door + Fill + ",\n" + Sun + Six + End);
        // Moved to a list that is on one line, an entity brings lines along where its notes need them.
        Changes(WithNotes.Replace("\n    { \"uuid\": \"" + Ball, " { \"uuid\": \"" + Ball).Replace(Door[..^1], ""), edit => edit.Move(RoomKey, null, BallKey),
            (Sun + "," + Six + Heading, Heading), ("\"Fill\" }\n", "\"Fill\" },\n" + Sun + Six));

        static void Becomes(Action<SceneEdit> action, string wanted) =>
            Changes(WithNotes, action, (Yard + Sun + "," + Six + Heading + Key + "," + Door + Fill + "\n" + End, wanted));
    }

    /// <summary>However entities are moved about, no note is lost, and those written line by line stand by their own.</summary>
    private static void KeepsEachNote()
    {
        const int Entities = 6, Moves = 300;
        var numbered = string.Concat(Enumerable.Range(0, Entities).Select(number =>
            $"    // {number} above\n    {{ \"uuid\": \"{new Guid(number + 1, 1, 1, new byte[8])}\", \"name\": \"{number}\" }}{(number < Entities - 1 ? "," : "")} // {number} behind\n"));
        numbered = "{\n  \"fluxion_scene\": 3,\n  \"entities\": [\n" + numbered + "  ]\n}\n";
        var mixed = $$"""
            { "fluxion_scene": 3, "entities": [ /* first */ { "uuid": "{{Room}}" }, /* second */ { "uuid": "{{Lamp}}" } /* its own */, // of the line
              /* third */ { "uuid": "{{Ball}}", "at": [ // here
                1 ] } // behind it
              , { "name": "no UUID" }, { "name": "last" } /* last */ ] } // end
            """.ReplaceLineEndings("\n");
        foreach (var scene in new[] { numbered, mixed, ByHand, WithNotes })
            foreach (var text in new[] { scene, scene.Replace("\n", "\r\n") })
            {
                var file = Read(text);
                var wanted = Notes(file);
                var random = new Random(Moves);
                for (var move = 0; move < Moves; move++)
                {
                    using (var edit = file.Edit("move"))
                    {
                        var (entity, after) = (file.Entities[random.Next(file.Entities.Count)], file.Entities[random.Next(file.Entities.Count)]);
                        if (entity != after && after.Parent is null) edit.Move(entity.Key, null, after.Key);
                        else if (entity != after) edit.Move(entity.Key, null, null);
                        edit.Commit();
                    }
                    file = Again(file);
                    Expect.Equal(Notes(file), wanted, $"the notes after move {move}");
                    if (scene != numbered) continue;
                    var lines = Encoding.UTF8.GetString(file.ToBytes()).ReplaceLineEndings("\n").Split('\n');
                    foreach (var (line, entity) in lines.Index().Where(each => each.Item.Contains("\"name\"")))
                    {
                        var number = entity.Split("\"name\": \"")[1][0];
                        Expect.True(lines[line - 1] == $"    // {number} above" && entity.EndsWith($" // {number} behind", StringComparison.Ordinal), $"the notes of {number} stand by it after move {move}");
                    }
                }
            }

        static SceneFile Again(SceneFile file) => SceneFile.Read(file.ToBytes(), "again");
    }

    /// <summary>All comments of a scene, in the order of their letters.</summary>
    private static string Notes(SceneFile file)
    {
        var notes = new List<string>();
        var json = new Utf8JsonReader(file.ToBytes(), new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Allow });
        while (json.Read())
            if (json.TokenType == JsonTokenType.Comment) notes.Add(json.GetComment());
        return string.Join('\n', notes.Order(StringComparer.Ordinal));
    }

    private static void LeavesNotesSetApart()
    {
        Changes(WithNotes, edit => edit.Delete(LampKey),
            ($"    // The key light. Above 900 the wall burns out.\n    // Ask before it is moved.\n    {{\n      \"uuid\": \"{Lamp}\",\n      \"name\": \"Key\"\n    }}, // by the door\n", ""));
        // Without another entity behind it.
        var last = WithNotes.Replace($",\n    {{ \"uuid\": \"{Ball}\", \"name\": \"Fill\" }}", "").Replace($", // by the door\n    {{ \"uuid\": \"{Ball}\", \"name\": \"Fill\" }}\n    // No more lamps.", " // by the door");
        Changes(last, edit => edit.Delete(LampKey), ("\"Sun\" },", "\"Sun\" }"),
            ($"    // The key light. Above 900 the wall burns out.\n    // Ask before it is moved.\n    {{\n      \"uuid\": \"{Lamp}\",\n      \"name\": \"Key\"\n    }} // by the door\n", ""));
        // So it is with a field.
        Changes(ByHand.Replace("later\n", "later\n\n        // Sizes.\n\n        // How wide it is.\n"), edit => edit.Remove(BallKey, "Sprite/width"),
            ("}, // more", "} // more"), ("        // How wide it is.\n        \"width\": 20 // in units\n", ""));
    }

    /// <summary>An entity without a UUID goes by a made-up key, which somebody may write as a UUID.</summary>
    private static void KeepsMadeUpKeysApart()
    {
        var file = Read(ByHand);
        var (room, before) = (file.Entities[0], file.ToBytes());
        using (var edit = file.Edit("add"))
        {
            var added = edit.Add($$"""[{ "uuid": "{{room.Key}}", "name": "New" }, { "name": "Child", "parent": "{{room.Key}}" }]""", null, null);
            Expect.True(added[0] != room.Key && file.Find(added[1])!.Parent == added[0], "the added one gets a UUID of its own");
            edit.Commit();
        }
        Expect.True(file.Find(room.Key) == room && file.Entities.Select(entity => entity.Key).Distinct().Count() == file.Entities.Count, "each is found by its key");
        file.History.Undo();
        Expect.SameBytes(file.ToBytes(), before, "undone");
    }

    /// <summary>Half a letter in an escape is JSON, though no text: it is left alone, and shown as it is written.</summary>
    private static void KeepsWhatHasNoLetters()
    {
        const string Half = "\\ud83d";
        var scene = Plain.Replace("\"name\": \"Ball\"", $"\"name\": \"cut {Half}\",\n      \"{Half}\": \"{Half}\"").Replace("\"speed\"", $"\"{Half}\"");
        var ball = Read(scene).Find(BallKey)!;
        Expect.True(ball.Name == "cut " + Half && ball.Json(Half) == $"\"{Half}\"" && ball.Parts.Contains(Half), "it is shown as it is written");
        Changes(scene, edit => edit.Delete(LampKey), ($$"""
                {
                  "uuid": "{{Lamp}}",
                  "parent": "{{Room}}",
                  "name": "Lamp",
                  "SpotLight3D": {
                    "intensity": 500,
                    "color": [1, 1, 1]
                  },
                  "scripts": [
                    { "type": "Example.Flicker", "Speed": 2, "Target": "{{Ball}}" }
                  ]
                },

            """.ReplaceLineEndings("\n"), ""), ($"\"target\": \"{Lamp}\", \"others\": [\"{Room}\", \"{Lamp}\"]", $"\"target\": null, \"others\": [\"{Room}\", null]"));
        Changes(scene, edit => edit.Set(BallKey, "name", "\"whole\""), ("cut " + Half, "whole"));
        Changes(scene, edit => edit.Set(BallKey, Half, "1"), ($"\"{Half}\": \"{Half}\"", $"\"{Half}\": 1"));
        Changes(scene, edit => edit.Set(LampKey, "name", $"\"{Half}\""), ("\"Lamp\"", $"\"{Half}\""));
        Changes(scene, edit => edit.Move(BallKey, RoomKey, LampKey), ($"\"uuid\": \"{Ball}\",", $"\"uuid\": \"{Ball}\",\n      \"parent\": \"{Room}\","));
        var header = Read($$"""{ "{{Half}}": 1, "fluxion_scene": 3, "entities": [{ "\u0075uid": "{{Ball}}", "{{Half}}": 1 }] }""");
        Expect.True(header.Find(BallKey) is not null, "a key may be one too");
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
