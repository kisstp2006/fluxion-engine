// SPDX-License-Identifier: MIT OR Apache-2.0
// How assets are brought in: a file's own settings over those of the presets
// it goes on from, former keys, and everything that is wrong said and passed
// over with the rest still read.
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;

/// <summary>A part of a list in an import file.</summary>
public readonly record struct TestReplacement(string Name, string With) : ISettingValue<TestReplacement>
{
    static bool ISettingValue<TestReplacement>.TryReadSetting(JsonElement value, out TestReplacement read)
    {
        read = value.ValueKind == JsonValueKind.Object && value.TryGetProperty("name", out var name) && value.TryGetProperty("with", out var with)
            ? new(name.GetString() ?? "", with.GetString() ?? "") : default;
        return read.Name is { Length: > 0 };
    }

    static void ISettingValue<TestReplacement>.WriteSetting(Utf8JsonWriter writer, TestReplacement value)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        writer.WriteString("with", value.With);
        writer.WriteEndObject();
    }
}

/// <summary>A game's own kind of file.</summary>
[ImportSettings("level", ".level", ".lvl")]
public sealed class TestLevelImport
{
    /// <summary>How large a tile is.</summary>
    [Range(1, 256), Unit("px"), FormerName("CellSize", "Scale")] public int TileSize = 16;
    public float Scale = 1;
    public bool Loop;
    public PictureFilter Filter;
    public AssetId Theme;
    public TestReplacement[] Replacements = [];
}

internal static partial class Program
{
    /// <summary>A project of settings files, each asset with an id of its own.</summary>
    private static GameFiles ProjectOf(string name, params (string Path, string Text)[] texts)
    {
        var folder = NewFolder(name);
        foreach (var (path, text) in texts)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
        return new GameFiles(folder, TestUserFolder, projectWritable: true);
    }

    private static List<string> WarningsOf(Action act)
    {
        var log = new Warnings();
        Log.AddWriter(log);
        try
        {
            act();
        }
        finally
        {
            Log.RemoveWriter(log);
        }
        return log.Said;
    }

    private static void ImportsRead()
    {
        var descriptor = ImportSettingsCatalog.Find(typeof(TestLevelImport))!;
        Check(descriptor.Kind == "level" && descriptor.Endings.SequenceEqual([".level", ".lvl"]) && ImportSettingsCatalog.For("res://A.LVL").Single() == descriptor, "a kind and its files");
        Check(descriptor.Fields.Select(field => field.Key).SequenceEqual(["tile_size", "scale", "loop", "filter", "theme", "replacements"]), "its fields by their keys");
        var tile = descriptor.Fields[0].Hints;
        Check(tile.Doc == "How large a tile is." && tile.Get<RangeAttribute>() is { Maximum: 256 } && tile.Get<UnitAttribute>()!.Unit == "px", "and what the code says of them");
        Check(descriptor.TextOf(descriptor.Create()) == """{"tile_size":16,"scale":1,"loop":false,"filter":"project","theme":"","replacements":[]}""",
              "what each is where no file says: " + descriptor.TextOf(descriptor.Create()));
        Check(ImportSettingsCatalog.For("res://hero.png").Single().Type == typeof(PictureImport), "the engine's own pictures");

        using var files = ProjectOf("imports", ("one.level", ""), ("far.preset", ""), ("near.preset", ""), ("one.level.import", ""), ("plain.level", ""));
        var (far, near) = (files.Assets.EnsureId("res://far.preset"), files.Assets.EnsureId("res://near.preset"));
        var id = files.Assets.EnsureId("res://one.level");
        files.WriteText("res://far.preset", $$"""{ "for": "level", "tile_size": 8, "loop": true, "filter": "nearest", "replacements": [{ "name": "a", "with": "b" }, { "name": "c", "with": "d" }] }""");
        files.WriteText("res://near.preset", $$"""
            // A hand's own words.
            { "base": "{{far}}", "for": "level", "cell_size": 32, "replacements": [{ "name": "e", "with": "f" }], }
            """);
        files.WriteText("res://one.level.import", $$"""{ "base": "{{near}}", "scale": 2.5, "of_a_plugin": { "kept": 1 } }""");
        TestLevelImport read = null!;
        var said = WarningsOf(() => read = ImportFile.Read<TestLevelImport>(files, id.ToString()));
        Check(read is { TileSize: 32, Scale: 2.5f, Loop: true, Filter: PictureFilter.Nearest }, "its own over its base's, over that one's base");
        Check(read.Replacements.SequenceEqual([new TestReplacement("e", "f")]), "a list is the nearest's, whole");
        Check(said.Count == 0, "comments, a last comma, a former key and a plugin's own are no fault: " + string.Join("; ", said));
        Check(ImportFile.FilesOf(files, "res://one.level").SequenceEqual(["res://one.level.import", "res://near.preset", "res://far.preset"]), "the files that say it");
        Check(ImportFile.Read<TestLevelImport>(files, "res://plain.level").TileSize == 16 && ImportFile.FilesOf(files, "res://plain.level").Count == 0, "none has the class's own");

        void Wrong(string text, Func<TestLevelImport, bool> still, string why, int warnings = 1)
        {
            files.WriteText("res://one.level.import", text);
            var warned = WarningsOf(() => read = ImportFile.Read<TestLevelImport>(files, "res://one.level"));
            Check(still(read), $"{text} still reads");
            Check(warned.Count == warnings && (warnings == 0 || warned.Any(line => line.Contains(why))),
                  $"{text} is said: {string.Join("; ", warned)}");
        }
        Wrong("""{ "tile_size": "large", "scale": 3 }""", level => level is { TileSize: 16, Scale: 3 }, "'tile_size': \"large\"");
        Wrong("""{ "loop": 1, "filter": "soft", "theme": 4, "scale": null, "replacements": [1], "tile_size": 2.5 }""", level => level is { Loop: false, Scale: 1, TileSize: 16 }, "'filter': \"soft\"", warnings: 6);
        Wrong("""{ "tile_size": 4, """, level => level.TileSize == 16, "is ignored");
        Wrong("[]", level => level.TileSize == 16, "not a JSON object");
        Wrong("", level => level.TileSize == 16, "is ignored");
        Wrong("""{ "base": "res://near.preset", "tile_size": 5 }""", level => level is { TileSize: 5, Loop: true }, "", warnings: 0);
        Wrong("""{ "base": "res://nowhere.preset", "tile_size": 5 }""", level => level is { TileSize: 5, Loop: false }, "does not exist");
        Wrong("""{ "base": 7, "tile_size": 5 }""", level => level is { TileSize: 5, Loop: false }, "is not an asset");
        Wrong($$"""{ "base": "{{AssetId.Parse("uid://0190b8f0-0000-7000-8000-000000000001")}}", "tile_size": 5 }""", level => level.TileSize == 5, "is not an asset");

        files.WriteText("res://far.preset", $$"""{ "base": "{{near}}", "loop": true }""");
        Wrong($$"""{ "base": "{{near}}" }""", level => level is { TileSize: 32, Loop: true }, "refers back to itself");
        files.WriteText("res://far.preset", $$"""{ "base": "{{far}}", "loop": true }""");
        Wrong($$"""{ "base": "{{far}}" }""", level => level.Loop, "refers back to itself");
        files.WriteText("res://far.preset", """{ "for": "picture", "loop": true }""");
        Wrong($$"""{ "base": "{{far}}", "scale": 4 }""", level => level is { Loop: false, Scale: 4 }, "is a preset for 'picture'");
        files.WriteText("res://far.preset", "broken");
        Wrong($$"""{ "base": "{{far}}", "scale": 4 }""", level => level.Scale == 4, "far.preset");

        // One after another: eight are gone on from, and a ninth is not.
        for (var depth = 0; depth <= ImportFile.MostBases; depth++) files.WriteText($"res://deep{depth}.preset", "{}");
        var deep = Enumerable.Range(0, ImportFile.MostBases + 1).Select(depth => files.Assets.EnsureId($"res://deep{depth}.preset")).ToArray();
        for (var depth = 0; depth < deep.Length; depth++)
            files.WriteText($"res://deep{depth}.preset", depth + 1 < deep.Length ? $$"""{ "base": "{{deep[depth + 1]}}", "tile_size": {{100 + depth}} }""" : """{ "loop": true }""");
        Wrong($$"""{ "base": "{{deep[1]}}" }""", level => level is { TileSize: 101, Loop: true }, "", warnings: 0);
        Wrong($$"""{ "base": "{{deep[0]}}" }""", level => level is { TileSize: 100, Loop: false }, "exceeds the limit of 8 bases");
    }
}
