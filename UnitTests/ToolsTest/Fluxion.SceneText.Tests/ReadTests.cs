// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>Scenes are read, given back to the byte and looked into.</summary>
static class ReadTests
{
    public static void Run(IReadOnlyList<TestScene> scenes)
    {
        foreach (var (name, bytes) in scenes)
        {
            var file = SceneFile.Read([.. bytes], name);
            foreach (var entity in file.Entities) Expect.True(file.Find(entity.Key) == entity && entity.Parts.All(part => entity.Json(part) is not null && entity.Has(part)) && !entity.Has("no such part"), $"{name}: an entity is found by its key");
            Expect.SameBytes(file.ToBytes(), bytes, name);
        }
        LooksInside();
        HasKeys();
        SaysWhereItIsWrong();
    }

    private static void LooksInside()
    {
        var file = Read(Plain);
        var lamp = file.Find(new(Lamp))!;
        Expect.True(file.Entities.Count == 3 && lamp.Name == "Lamp" && lamp.Parent == new Guid(Room) && lamp.Instance is null, "an entity says who it is");
        Expect.Equal(string.Join(' ', lamp.Parts), "SpotLight3D scripts", "what it is made of");
        Expect.Equal(lamp.Json("SpotLight3D/intensity"), "500", "a field");
        Expect.Equal(lamp.Json("SpotLight3D/color/2"), "1", "an item of a list");
        Expect.Equal(lamp.Json("scripts/0/Speed"), "2", "a script's field");
        Expect.True(lamp.Json("SpotLight3D/range") is null && lamp.Json("scripts/1") is null && lamp.Json("name/0") is null, "what is not written is null");
        Expect.True(file.Named("Lamp").Single() == lamp && file.Named("Room/Lamp").Single() == lamp && file.Named("Ball/Lamp").Count == 0, "found by name and path");
        Expect.Equal(file.PathOf(lamp), "Room/Lamp", "its path");
        var escaped = Read($$"""{"fluxion_scene":3,"entities":[{"uuid":"{{Room}}","n\u0061me":"\"A/B\""}]}""");
        Expect.True(escaped.Named("\"A/B\"").Count == 1, "an escaped key, and a name with a slash");
        var twice = Read($$"""{"fluxion_scene":3,"entities":[{"uuid":"{{Room}}","Box":{"size":1,"s\u0069ze":[4,5]},"Box":{"size":[6,7,8]},"last":[]}]}""").Entities[0];
        Expect.Equal(twice.Json("Box"), "{\"size\":[6,7,8]}", "of a key written twice the last one counts");
        Expect.Equal(twice.Json("Box/size/2"), "8", "in what is in it too");
        Expect.True(twice.Json("Box/size/3") is null && twice.Json("Box/size/02") is null && twice.Json("Box/size/x") is null && twice.Json("last/0") is null, "a list has only its own numbers");
        var circle = Read($$"""{"fluxion_scene":3,"entities":[{"uuid":"{{Room}}","name":"a","parent":"{{Lamp}}"},{"uuid":"{{Lamp}}","name":"b","parent":"{{Room}}"}]}""");
        Expect.Equal(circle.PathOf(circle.Entities[0]), "b/a", "entities that hang from each other end somewhere");
    }

    private static void HasKeys()
    {
        var (file, again) = (Read(ByHand), Read(ByHand));
        Expect.Equal(file.Entities.Select(entity => entity.Key).Distinct().Count(), 4, "each entity has a key of its own");
        Expect.True(file.Entities[1].Key == new Guid(Lamp) && file.Entities[2].Key != new Guid(Lamp), "the first of two keeps the UUID");
        Expect.True(file.Entities.Select(entity => entity.Key).SequenceEqual(again.Entities.Select(entity => entity.Key)), "the keys are the same when it is read again");
    }

    private static void SaysWhereItIsWrong()
    {
        Fails("{\n  \"fluxion_scene\": 3,\n  \"entities\": [\n    { \"name\": \"é\" x", 4, 19);
        Fails(Plain[..Plain.IndexOf("Ball", StringComparison.Ordinal)], 23, 16);
        Fails("{ \"entities\": [] }", 1, 1);
        Fails("{ \"fluxion_scene\": 2 }", 1, 20);
        Fails("\uFEFF{ \"fluxion_scene\": 3, \"entities\": 1 }", 1, 35);
        Fails("{ \"fluxion_scene\": 3, \"entities\": [\n 7 ] }", 2, 2);
        Fails("{ \"fluxion_scene\": 3 }\n}", 2, 1);
        Fails("[]", 1, 1);
        Fails("", 1, 1);
        // Written in the code page of an old editor, where é is one byte. In a comment it is no text of the scene, but would be lost by an edit.
        FailsAt(Encoding.Latin1.GetBytes("{ \"fluxion_scene\": 3, // e\n  \"entities\": [\n    { \"name\": \"Lé\" } ] }"), 3, 17, "UTF-8");
        FailsAt(Encoding.Latin1.GetBytes("// Lé\n{ \"fluxion_scene\": 3 }"), 1, 5, "UTF-8");
        FailsAt(Encoding.Latin1.GetBytes("{ \"fluxion_scene\": 3 } // é"), 1, 27, "UTF-8");
        FailsAt(Encoding.Unicode.GetPreamble(), 1, 1, "UTF-8");

        static void Fails(string text, int line, int column) => FailsAt(Encoding.UTF8.GetBytes(text), line, column, "");

        static void FailsAt(byte[] text, int line, int column, string reason)
        {
            var wrong = Expect.Throws<SceneTextException>(() => SceneFile.Read(text, "test"), Encoding.UTF8.GetString(text));
            Expect.True(wrong.Line == line && wrong.Column == column && wrong.File == "test" && wrong.Message.Contains(reason), $"{wrong.Message}, and not at {line},{column}");
        }
    }

    private static SceneFile Read(string text) => SceneFile.Read(Encoding.UTF8.GetBytes(text), "test");
}
