// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>A scene the tests read: its name and its bytes.</summary>
sealed record TestScene(string Name, byte[] Bytes);

/// <summary>The scenes of the engine and of the folders FLUXION_TEST_SCENES names, and some written here as people
/// write them by hand.</summary>
static class TestScenes
{
    private const string Folders = "FLUXION_TEST_SCENES";

    public const string Room = "11111111-1111-4111-8111-111111111111", Lamp = "22222222-2222-4222-8222-222222222222",
        Ball = "33333333-3333-4333-8333-333333333333";

    /// <summary>As the engine writes one.</summary>
    public static readonly string Plain = $$"""
        {
          "fluxion_scene": 3,
          "entities": [
            {
              "uuid": "{{Room}}",
              "name": "Room",
              "Transform3D": {}
            },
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
            {
              "uuid": "{{Ball}}",
              "name": "Ball",
              "Sprite": {
                "texture": "uid://2f8a1c40-1111-4111-8111-111111111111",
                "color": {
                  "r": 1.0,
                  "g": 0.5,
                  "b": 0.25,
                  "a": 1.0
                }
              },
              "Follow": { "target": "{{Lamp}}", "others": ["{{Room}}", "{{Lamp}}"] }
            }
          ]
        }

        """.ReplaceLineEndings("\n");

    /// <summary>With comments, trailing commas, an unusual order, an entity without a UUID and two with one.</summary>
    public static readonly string ByHand = $$"""
        // The first room.
        {
          "comment": "read by nobody",
          "entities": [ // the house
            // Everything hangs from here.
            {
              "name": "Room", /* no "uuid" yet */
              "Transform3D": { },
            },
            { "uuid": "{{Lamp}}", "name": "Lamp", "SpotLight3D": { "intensity": 5e2 } }, // the one above the door

            { "uuid": "{{Lamp}}", "name": "Lamp", "parent": "{{Lamp}}" }
            , {
              "Sprite": {
                // Red, as the ball is.
                "color": { "r": 1 }, // more of it later
                "width": 20 // in units
              },
              "name": "Gömb",
              "uuid": "{{Ball}}", // last here
            },
          ],
          "fluxion_scene": 3, // the version
        }
        // The end.
        """.ReplaceLineEndings("\n");

    /// <summary>With comments that each tell of the entity below them or before them on the line, and one of a part of
    /// the scene, set apart by blank lines.</summary>
    public static readonly string WithNotes = $$"""
        {
          "fluxion_scene": 3,
          "entities": [ // the yard
            // The sun.
            { "uuid": "{{Room}}", "name": "Sun" }, // sets at six

            // ===== Lamps from here on =====
            // { "name": "Old lamp" },

            // The key light. Above 900 the wall burns out.
            // Ask before it is moved.
            {
              "uuid": "{{Lamp}}",
              "name": "Key"
            }, // by the door
            { "uuid": "{{Ball}}", "name": "Fill" }
            // No more lamps.
          ]
        }

        """.ReplaceLineEndings("\n");

    private static readonly string OneLine = $$$"""{"fluxion_scene":3,"entities":[{"uuid":"{{{Room}}}","name":"Room"},{"uuid":"{{{Lamp}}}","parent":"{{{Room}}}","name":"Lamp","SpotLight3D":{"intensity":500}}]}""";

    public static readonly TestScene[] Written =
    [
        Of("plain", Plain), Of("plain, CRLF", Plain.Replace("\n", "\r\n")), Of("plain, tabs", Plain.Replace("  ", "\t")),
        Of("by hand", ByHand), Of("by hand, CRLF", ByHand.Replace("\n", "\r\n")), Of("by hand, tabs", ByHand.Replace("  ", "\t")),
        Of("with notes", WithNotes), Of("with notes, CRLF", WithNotes.Replace("\n", "\r\n")),
        Of("with a byte-order mark", "\uFEFF" + ByHand), Of("one line", OneLine),
        Of("empty", """{ "fluxion_scene": 3, "entities": [] }"""), Of("empty, lines", "{\n  \"fluxion_scene\": 3,\n  \"entities\": []\n}\n"),
        Of("no list", "{\n  \"fluxion_scene\": 3\n}\n"), Of("no list, one line", """{"fluxion_scene":3}"""),
    ];

    public static TestScene Of(string name, string text) => new(name, Encoding.UTF8.GetBytes(text));

    public static IReadOnlyList<TestScene> All()
    {
        var engine = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(item => item.Key == "EngineRoot").Value!;
        var found = InFolder(Path.Combine(engine, "Data")).Concat(InFolder(Path.Combine(engine, "Code"))).ToList();
        Console.WriteLine($"{found.Count} scenes in the engine and its templates");
        var folders = Environment.GetEnvironmentVariable(Folders);
        if (string.IsNullOrEmpty(folders)) Console.WriteLine($"{Folders} is not set: the scenes of no other project are read");
        else
        {
            var further = folders.Split(';', StringSplitOptions.RemoveEmptyEntries).SelectMany(InFolder).ToList();
            Expect.True(further.Count > 0, $"{Folders} names folders with scenes");
            Console.WriteLine($"{further.Count} scenes of {further.Sum(scene => scene.Bytes.Length)} bytes in {folders}");
            found.AddRange(further);
        }
        return [.. Written, .. found];
    }

    private static IEnumerable<TestScene> InFolder(string folder) =>
        from file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
        where !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
        let bytes = File.ReadAllBytes(file)
        where bytes.AsSpan().IndexOf("\"fluxion_scene\""u8) >= 0
        select new TestScene(file, bytes);
}
