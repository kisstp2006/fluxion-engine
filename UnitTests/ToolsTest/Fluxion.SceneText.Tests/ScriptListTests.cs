// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>Scripts moved in their list, fields given another key, and what a scene changes in the scripts of an instance.</summary>
static class ScriptListTests
{
    private const string Door = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", Handle = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
    private static readonly Guid DoorKey = new(Door), HandleKey = new(Handle);

    public static void Run()
    {
        MovesOnLines();
        MovesOnOneLine();
        RenamesKeys();
        ChangesScriptsInside();
        RefusesWhatIsWrong();
    }

    private static void MovesOnLines()
    {
        const string First = "{ \"type\":\"A\",   \"Speed\": 1.50 }", Second = "{\n        \"type\": \"B\" // odd\n      }", Third = "{\"type\":\"C\"}";
        var before = Scene($"\n      // opens\n      {First}, // first\n      {Second},\n      // turns\n      {Third} // third\n    ");
        Becomes(before, edit => edit.MoveItem(DoorKey, "scripts", 0, 1), Scene($"\n      {Second},\n      // opens\n      {First}, // first\n      // turns\n      {Third} // third\n    "));
        Becomes(before, edit => edit.MoveItem(DoorKey, "scripts", 2, 0), Scene($"\n      // turns\n      {Third}, // third\n      // opens\n      {First}, // first\n      {Second}\n    "));
        Becomes(before, edit => edit.MoveItem(DoorKey, "scripts", 0, 2), Scene($"\n      {Second},\n      // turns\n      {Third}, // third\n      // opens\n      {First} // first\n    "));
        Becomes(before, edit =>
        {
            edit.MoveItem(DoorKey, "scripts", 1, 0);
            edit.MoveItem(DoorKey, "scripts", 0, 1);
        }, before);
    }

    private static void MovesOnOneLine()
    {
        Becomes(Scene("""{"type":"A"}, {"type":"B"},{"type":"C"}"""), edit => edit.MoveItem(DoorKey, "scripts", 2, 0), Scene("""{"type":"C"}, {"type":"A"},{"type":"B"}"""));
        Becomes(Scene(""" { "type": "A" }, { "type": "B" } """), edit => edit.MoveItem(DoorKey, "scripts", 0, 1), Scene(""" { "type": "B" }, { "type": "A" } """));
        Becomes(Scene("""{"type":"A"},{"type":"B"}"""), edit => edit.MoveItem(DoorKey, "scripts", 1, 1), Scene("""{"type":"A"},{"type":"B"}"""));
    }

    private static void RenamesKeys()
    {
        const string Script = "\n      { \"type\": \"A\", \"Old\"  : 1.50, /* here */ \"a/b\": 2 }\n    ";
        Becomes(Scene(Script), edit => edit.RenameKey(DoorKey, "scripts/0/Old", "Új"), Scene(Script.Replace("Old", "Új")));
        Becomes(Scene(Script), edit => edit.RenameKey(DoorKey, "scripts/0/a~1b", "c~d"), Scene(Script.Replace("a/b", "c~d")));
        Becomes(Scene(Script), edit => edit.RenameKey(DoorKey, "scripts/0/Gone", "New"), Scene(Script));
        Becomes(Scene(Script), edit => edit.RenameKey(DoorKey, "Box", "Crate"), Scene(Script).Replace("Box", "Crate"));
        var file = Read(Scene(Script));
        Expect.Equal(file.Entities[0].Json("scripts/0/a~1b"), "2", "a key with a slash in it is read by its path");
    }

    private static void ChangesScriptsInside()
    {
        const string Before = """
            {
              "fluxion_scene": 3,
              "entities": [
                { "uuid": "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", "instance": "uid://door" }
              ]
            }
            """;
        var before = Before.ReplaceLineEndings("\n");
        foreach (var part in (Guid[])[DoorKey, HandleKey])
        {
            var scripts = part == DoorKey ? "scripts" : "changes/0/scripts";
            var file = Read(before);
            var entity = file.Entities[0];
            using (var edit = file.Edit("sound"))
            {
                edit.SetScriptInside(DoorKey, part, "Handle", new("Game.Door", 1), "Creak", "\"loud\"");
                Expect.Equal(entity.Json(scripts), """[ { "type": "Game.Door" }, { "type": "Game.Door", "Creak": "loud" } ]""", "the second of a type, the first there to be counted");
                edit.SetScriptInside(DoorKey, part, "Handle", new("Game.Lock"), "Bounds/Width", "2");
                edit.SetScriptInside(DoorKey, part, "Handle", new("Game.Gate", 1) { FormerTypes = ["Game.Door"] }, "enabled", "false");
                Expect.Equal(entity.Json(scripts), """[ { "type": "Game.Door" }, { "type": "Game.Door", "Creak": "loud", "enabled": false }, { "type": "Game.Lock", "Bounds": { "Width": 2 } } ]""", "one under the name its type had before is the same one");
                edit.Commit();
            }
            using (var edit = file.Edit("back"))
            {
                edit.PutBackScript(DoorKey, part, new("Game.Lock"), "Bounds/Width");
                Expect.Equal(entity.Json(scripts), """[ { "type": "Game.Door" }, { "type": "Game.Door", "Creak": "loud", "enabled": false } ]""", "one with no difference left goes");
                edit.PutBackScript(DoorKey, part, new("Game.Door", 1), "enabled");
                edit.SetScriptInside(DoorKey, part, "Handle", new("Game.Door"), "Speed", "3");
                edit.PutBackScript(DoorKey, part, new("Game.Door"));
                Expect.Equal(entity.Json(scripts), """[ { "type": "Game.Door" }, { "type": "Game.Door", "Creak": "loud" } ]""", "but for one the next is counted by");
                edit.PutBackScript(DoorKey, part, new("Game.Door", 1), "Creak", isAdded: true);
                Expect.Equal(entity.Json(scripts), """[ { "type": "Game.Door" }, { "type": "Game.Door" } ]""", "and for one the scene added");
                edit.PutBackScript(DoorKey, part, new("Game.Door", 1));
                Expect.Text(file, before, "with all put back the file is as it was");
            }
            file.History.Undo();
            Expect.Text(file, before, "undone");
        }
        var own = Read(before);
        using var root = own.Edit("root");
        root.SetInside(DoorKey, DoorKey, "", "SpotLight3D/range", "4");
        root.TakeOffInside(DoorKey, DoorKey, "", "Game.Hum#2");
        Expect.True(own.Entities[0].Json("SpotLight3D/range") == "4" && own.Entities[0].Json("removed") == """["Game.Hum#2"]""" && own.Entities[0].Json("changes") is null, "what differs of the root stands in the instance's own object");
        root.PutBack(DoorKey, DoorKey, "SpotLight3D/range");
        root.PutBack(DoorKey, DoorKey, "removed");
        Expect.Text(own, before, "and goes from there");
    }

    private static void RefusesWhatIsWrong()
    {
        var text = Scene("""{ "type": "A", "x": 1, "y": 2 }""");
        var file = Read(text);
        using var edit = file.Edit("wrong");
        Refuses(() => edit.MoveItem(DoorKey, "scripts", 0, 1));
        Refuses(() => edit.MoveItem(DoorKey, "scripts", 1, 0));
        Refuses(() => edit.MoveItem(DoorKey, "Box", 0, 0));
        Refuses(() => edit.MoveItem(DoorKey, "gone", 0, 0));
        Refuses(() => edit.RenameKey(DoorKey, "scripts/0", "one"));
        Refuses(() => edit.RenameKey(DoorKey, "scripts/0/x", "y"));
        Refuses(() => edit.RenameKey(DoorKey, "Box", "uuid"));
        Refuses(() => edit.RenameKey(DoorKey, "uuid", "id"));
        Refuses(() => edit.SetScriptInside(DoorKey, DoorKey, "", new("A"), "x", "3"));
        Expect.Text(file, text, "nothing wrong is written");

        static void Refuses(Action action) => Expect.Throws<ArgumentException>(action, "a wrong edit");
    }

    private static string Scene(string scripts) => $"{{\n  \"fluxion_scene\": 3,\n  \"entities\": [ {{\n    \"uuid\": \"{Door}\",\n    \"Box\": {{}},\n    \"scripts\": [{scripts}]\n  }} ]\n}}\n";

    /// <summary>With either line break, and as a short entity and a long one, which is changed in pieces.</summary>
    private static void Becomes(string before, Action<SceneEdit> action, string after)
    {
        var usual = SceneIndex.LongText;
        foreach (var newLine in (string[])["\n", "\r\n"])
            foreach (var length in (int[])[0, usual])
            {
                SceneIndex.LongText = length;
                var file = Read(before.Replace("\n", newLine));
                using (var edit = file.Edit("change"))
                {
                    action(edit);
                    edit.Commit();
                }
                Expect.Text(file, after.Replace("\n", newLine), "after the edit");
                while (file.History.Undo() is not null) { }
                Expect.Text(file, before.Replace("\n", newLine), "undone");
            }
        SceneIndex.LongText = usual;
    }

    private static SceneFile Read(string text) => SceneFile.Read(Encoding.UTF8.GetBytes(text), "test");
}
