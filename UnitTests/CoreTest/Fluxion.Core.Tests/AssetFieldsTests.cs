// SPDX-License-Identifier: MIT OR Apache-2.0
// Files that a class describes: its keys, those of its groups and those it
// reads itself, over what its bases say, and one wrong value that costs no more
// than itself.
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

/// <summary>What the sky does over a game's world.</summary>
[AssetFields("weather", ".weather")]
public sealed class TestWeather : IReadsOwnKeys
{
    /// <summary>How much it rains.</summary>
    [Range(0, 1), FormerName("Wetness")] public float Rain { get; set; } = 0.25f;
    public PictureFilter Filter { get; set; }
    [LinearColor] public Vector4 Light { get; set; } = Vector4.One;
    [LinearColor] public Vector3 Shade { get; set; }
    public Vector2 Wind;
    [SavedWith("side", nameof(Side))] public Handle<TestCloth> Cover { get; set; }
    [NotInFiles] public PictureWrap Side { get; set; } = PictureWrap.Clamp;
    [SavedAs("clouds")] internal TestClouds Clouds { get; } = new();
    [SavedAs("mood")] internal string Mood { get; set; } = "calm";
    public Dictionary<string, float> Gusts { get; } = [];

    [NotInFiles] public int Changes { get; set; }
    public int Told => Changes;
    internal int Hidden { get; set; }

    static IReadOnlyList<AssetField> IReadsOwnKeys.OwnFields => [new("gusts", nameof(Gusts), typeof(float), FieldHints.None)];

    bool IReadsOwnKeys.TryRead(string key, JsonElement value, string path, AssetFieldsReader reader)
    {
        if (key != "gusts") return false;
        foreach (var gust in value.EnumerateObject())
            if (gust.Value.ValueKind == JsonValueKind.Number) Gusts[gust.Name] = gust.Value.GetSingle();
            else reader.PassedOver($"{path}/{gust.Name}", gust.Value);
        return true;
    }
}

[AssetGroup]
public sealed class TestClouds
{
    [Unit("m")] public float Height { get; set; } = 900;
    public Handle<TestCloth> Cloth { get; set; }
}

public sealed class TestCloth;

internal static partial class Program
{
    /// <summary>Keeps what a file asks for until it is read whole, as a loader does that finds nothing before.</summary>
    private sealed class LateReader : AssetFieldsReader
    {
        public readonly Dictionary<string, (string Asset, Delegate Give)> Asked = [];

        protected override void Find<T>(string path, string asset, Action<Handle<T>> give) => Asked[path] = (asset, give);
    }

    private static void AssetFieldsRead()
    {
        var weather = AssetFieldsCatalog.Find(typeof(TestWeather))!;
        Check(weather.Kind == "weather" && AssetFieldsCatalog.For("res://sky/STORM.WEATHER") == weather && AssetFieldsCatalog.For("res://storm.png") is null, "a kind and its files");
        Check(weather.Fields.Select(field => field.Key).SequenceEqual(["rain", "filter", "light", "shade", "wind", "cover", "clouds", "mood", "gusts"]),
              "a key for what is public and can be set, a group, and what says its key itself: " + string.Join(", ", weather.Fields.Select(field => field.Key)));
        Check(weather.Find("rain")!.Hints is { Doc: "How much it rains." } hints && hints.Get<RangeAttribute>() is { Maximum: 1 }, "with what the code says of it");
        Check(weather.Find("clouds/height")!.Hints.Get<UnitAttribute>()!.Unit == "m" && weather.Find("cover/side")!.Type == typeof(PictureWrap) && weather.Find("clouds/rain") is null,
              "the keys of a group, and what is said with an asset, by their paths");
        Check(weather.TextOf(weather.Create()) is var usual && usual == """{"rain":0.25,"filter":"project","light":[1,1,1,1],"shade":[0,0,0],"wind":[0,0],"cover":null,"clouds":{"height":900,"cloth":null},"mood":"calm"}""",
              "what each is where no file says: " + usual);

        using var files = ProjectOf("weathers", ("far.weather", ""), ("near.weather", ""), ("storm.weather", ""), ("cloth.png", ""), ("other.model", ""));
        var (far, near, storm) = (files.Assets.EnsureId("res://far.weather"), files.Assets.EnsureId("res://near.weather"), files.Assets.EnsureId("res://storm.weather"));
        files.WriteText("res://far.weather", """{ "rain": 0.5, "clouds": { "height": 300, "cloth": "uid://far" }, "cover": { "test_cloth": "uid://x", "side": "repeat" }, "gusts": { "slow": 1, "fast": 2 }, "mood": "grey" }""");
        files.WriteText("res://near.weather", $$"""{ "base": "{{far}}", "wetness": 0.75, "light": { "r": 1, "g": 0.5, "b": 0.25 }, "shade": [0.1, 0.2, 0.3, 1] }""");
        files.WriteText("res://storm.weather", $$"""
            // By hand.
            { "base": "{{near}}", "clouds": { "cloth": null }, "gusts": { "fast": 9 }, "wind": [3, 4], "cover": "uid://y", }
            """);
        TestWeather read = null!;
        var late = new LateReader();
        var said = WarningsOf(() => read = AssetFile.Read<TestWeather>(files, storm.ToString(), late));
        Check(read is { Rain: 0.75f, Mood: "grey", Clouds.Height: 300 } && read.Wind == new Vector2(3, 4), "its own over its base's, over that one's base, a group's keys one by one");
        Check(read.Light == new Vector4(1, 0.5f, 0.25f, 1) && read.Shade == new Vector3(0.1f, 0.2f, 0.3f), "colours as arrays or by letters, an alpha of one where none is said and let be where none is held");
        Check(read.Gusts["slow"] == 1 && read.Gusts["fast"] == 9, "the keys it reads itself are gone through too");
        Check(late.Asked["clouds/cloth"].Asset == "" && late.Asked["cover"].Asset == "uid://y" && read.Side == PictureWrap.Clamp, "the nearest names the assets, null for none, and what a base said with one goes with it");
        Check(said.Count == 0, "nothing of that is a fault: " + string.Join("; ", said));
        Check(AssetFile.FilesOf(files, "res://storm.weather").SequenceEqual(["res://storm.weather", "res://near.weather", "res://far.weather"]), "the files it is made of");

        void Wrong(string text, Func<TestWeather, bool> still, params string[] why)
        {
            files.WriteText("res://storm.weather", text);
            var warned = WarningsOf(() => read = AssetFile.Read<TestWeather>(files, "res://storm.weather"));
            Check(still(read), $"{text} still reads");
            Check(warned.Count == why.Length && why.Zip(warned).All(pair => pair.Second.Contains(pair.First)), $"{text} is said: {string.Join("; ", warned)}");
        }
        Wrong("""{ "rain": "a lot", "mood": "wild" }""", one => one is { Rain: 0.25f, Mood: "wild" }, "res://storm.weather: rain cannot be \"a lot\"");
        Wrong("""{ "clouds": { "height": true, "colour": 1 }, "filter": "soft", "light": [1, 2], "shade": 4, "wind": [1, "2"], "cover": { "side": "clamp" }, "changes": 4, "rain": 1 }""",
              one => one is { Rain: 1, Changes: 0, Clouds.Height: 900 } && one.Light == Vector4.One && one.Wind == default,
              "clouds/height cannot be true", "a weather has no \"clouds/colour\"", "filter cannot be \"soft\"", "light cannot be [1, 2]", "shade cannot be 4", "wind cannot be", "cover cannot be", "has no \"changes\"");
        Wrong("""{ "cover": { "test_cloth": "uid://x", "side": "up" }, "gusts": { "slow": "no", "fast": 3 } }""", one => one.Gusts["fast"] == 3 && !one.Gusts.ContainsKey("slow"), "cover/side cannot be \"up\"", "gusts/slow cannot be \"no\"");
        files.WriteText("res://storm.weather", """{ "rain": 1, """);
        Check(Catch<InvalidDataException>(() => AssetFile.Read<TestWeather>(files, "res://storm.weather")) is not null && AssetFile.FilesOf(files, "res://storm.weather").SequenceEqual(["res://storm.weather"]),
              "a file that is no JSON is no asset, for what was read of it before to stay");
        files.WriteText("res://far.weather", $$"""{ "base": "{{storm}}", "rain": 0.9 }""");
        Wrong($$"""{ "base": "{{far}}", "mood": "round" }""", one => one is { Rain: 0.9f, Mood: "round" }, "storm.weather -> far.weather -> storm.weather");

        // Another kind of asset at the end of the row is for whoever reads the files.
        var model = files.Assets.EnsureId("res://other.model");
        files.WriteText("res://storm.weather", $$"""{ "base": "{{model}}#sky/2" }""");
        using var chain = AssetFile.Open(files, "res://storm.weather", files.ReadBytes("res://storm.weather"), weather);
        Check(chain is { Files.Count: 1, Further: "res://other.model#sky/2" }, $"a base of another kind is handed on: {chain.Further}");
        Check(Catch<ArgumentException>(() => AssetFile.Read<TestCloth>(files, "res://storm.weather"))?.Message.Contains("[AssetFields]") == true, "a class that describes no file is refused");
    }
}
