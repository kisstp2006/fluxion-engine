// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using static Fluxion.Upgrades.Tests.Trial;

namespace Fluxion.Upgrades.Tests;

/// <summary>Scenes and other files of a game that change.</summary>
internal static class SceneTests
{
    private const string Scene = """
        {
          "fluxion_scene": 3, // by hand
          "entities": [
            { "uuid": "1", "name": "Sprite", "Sprite": { "tint": "#fff", "texture": "uid://1" }, "Label": { "tint": "#000" } },
            { "uuid": "2",   "instance": "uid://2", "changes": [ { "uuid": "3", "Sprite": { "tint": [1, 0.5] } } ],
              "scripts": [ { "type": "Game.Fox", "tint": 4, "Sprite": { "tint": 1 } } ] },
            { "uuid": "4", "Lamp": { "strength": 2.5, }, },
          ]
        }
        """;
    private const string Timeline = """{ "fluxion_timeline": 1, "tracks": { "a": { "field": "Sprite.tint", "role": "Sprite" }, "b": { "field": "Sprite.tinted" } } }""";

    private static string Changed(string path, string text, Action<UpgradeJob> run)
    {
        var project = Project((path, text));
        UpgradePlan.For(project, Engine, [new Step(run)]).Do();
        return Read(project, path);
    }

    public static void RenamesFields()
    {
        static void Tint(UpgradeJob job) => job.RenameField("Sprite", "tint", "color");
        Same(Changed("scenes/main.json", Scene, Tint), Scene.Replace("\"Sprite\": { \"tint\": \"#fff\"", "\"Sprite\": { \"color\": \"#fff\"").Replace("\"tint\": [1", "\"color\": [1"), "in entities, and in what is changed of an instance");
        Same(Changed("Assets/Night.timeline", Timeline, Tint), Timeline.Replace("Sprite.tint\"", "Sprite.color\""), "where a timeline names it");
        Same(Changed("Assets/settings.json", """{ "entities": [ { "Sprite": { "tint": 1 } } ] }""", Tint), """{ "entities": [ { "Sprite": { "tint": 1 } } ] }""", "a file that is no scene");
        Same(Changed("scenes/main.json", Scene[..^4], Tint), Scene[..^4], "a broken file is left alone");
    }

    public static void RenamesComponents()
    {
        static void Picture(UpgradeJob job) => job.RenameComponent("Sprite", "Picture");
        Same(Changed("scenes/main.json", Scene, Picture), Scene.Replace("\"name\": \"Sprite\", \"Sprite\": { \"tint\": \"#fff\"", "\"name\": \"Sprite\", \"Picture\": { \"tint\": \"#fff\"").Replace("\"Sprite\": { \"tint\": [1", "\"Picture\": { \"tint\": [1"), "in a scene, where a thing of that name keeps it");
        Same(Changed("Assets/Night.timeline", Timeline, Picture), Timeline.Replace("Sprite.tint\"", "Picture.tint\"").Replace("Sprite.tinted", "Picture.tinted"), "where a timeline names a field of it");
    }

    public static void ChangesValues() => Same(Changed("scenes/main.json", Scene, static job => job.ChangeField("Lamp", "strength", static value => (value.GetDouble() * 100).ToString(CultureInfo.InvariantCulture))),
        Scene.Replace("2.5", "250"), "a value in another unit");
}
