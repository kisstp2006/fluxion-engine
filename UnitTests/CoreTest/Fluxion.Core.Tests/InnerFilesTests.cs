// SPDX-License-Identifier: MIT OR Apache-2.0
// Files inside files, read by their paths as every other: opened once for all
// that is asked at once, anew once the file is another, and closed after a
// moment; as assets of their own and as what others go on from; and described
// objects written down by the names of their assets.
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

/// <summary>A box of weathers and notes: a JSON object of its files by their names, the whole of it read as the weather "all".</summary>
internal sealed class TestBox : InnerFiles
{
    public static int Opened, Closed;

    public override IReadOnlyList<string> Endings => [".box"];

    public override string? EndingOf(string part) => part.Length == 0 ? ".weather" : part.StartsWith("note/", StringComparison.Ordinal) ? ".txt" : part.Contains('/') ? null : ".weather";

    public override OpenedFile Open(GameFiles files, string path)
    {
        var content = new Content(JsonDocument.Parse(files.ReadBytes(path)));
        Interlocked.Increment(ref Opened);
        return content;
    }

    private sealed class Content(JsonDocument json) : OpenedFile
    {
        public override byte[]? Read(string part) =>
            json.RootElement.TryGetProperty(part.Length == 0 ? "all" : part, out var found) ? Encoding.UTF8.GetBytes(found.ValueKind == JsonValueKind.String ? found.GetString()! : found.GetRawText()) : null;

        public override void Dispose()
        {
            Interlocked.Increment(ref Closed);
            json.Dispose();
            base.Dispose();
        }
    }
}

internal static partial class Program
{
    private static readonly TimeSpan BoxesClosedWithin = TimeSpan.FromSeconds(20);

    private static void FilesInFiles()
    {
        Check(InnerFiles.EndingAt("res://a.box#storm") == ".weather" && InnerFiles.EndingAt("res://a.box#note/1") == ".txt" && InnerFiles.EndingAt("res://a.box#other/1") is null
              && InnerFiles.EndingAt("res://a.box") == ".box" && InnerFiles.EndingAt("res://a.png#storm") is null, "what a part is read as is told by its path");
        Check(InnerFiles.PathAs("res://a.WEATHER", [".weather"]) == "res://a.WEATHER" && InnerFiles.PathAs("res://a.box#storm", [".weather"]) == "res://a.box#storm" && InnerFiles.PathAs("res://a.box", [".weather"]) == "res://a.box#"
              && InnerFiles.PathAs("res://a.box#note/1", [".weather"]) is null && InnerFiles.PathAs("res://a.png", [".weather"]) is null, "and where its bytes are as a file of a kind");

        const string Box = "res://sky.box", Storm = "res://sky.box#storm", Mild = "res://mild.weather";
        const string InBox = """{ "all": { "rain": 0.5 }, "storm": { "rain": 1, "mood": "wild", "clouds": { "height": 200 } }, "note/1": "by hand" }""";
        var files = ProjectOf("boxes", ("sky.box", InBox), ("mild.weather", ""));
        var box = files.Assets.EnsureId(Box);
        (TestBox.Opened, TestBox.Closed) = (0, 0);
        Check(files.ReadText(Storm).Contains("wild") && files.ReadText($"{box}#note/1") == "by hand" && files.ReadText(Box + "#").Contains("0.5"), "what is inside a file is read by its path, or the id of the file");
        Check(!files.TryReadBytes("res://sky.box#calm", out _) && !files.TryReadBytes("res://sky.box#other/1", out _) && !files.TryReadBytes("res://gone.box#storm", out _), "what is not in it is not there");
        Parallel.For(0, 64, _ => files.ReadText(Storm));
        Check(TestBox.Opened == 1, $"it is opened once for all that is asked at once: {TestBox.Opened}");

        files.WriteText(Mild, $$"""{ "base": "{{box}}#storm", "rain": 0.75 }""");
        TestWeather mild = null!;
        var said = WarningsOf(() => mild = AssetFile.Read<TestWeather>(files, Mild));
        Check(said.Count == 0 && mild is { Rain: 0.75f, Mood: "wild", Clouds.Height: 200 }, "an asset goes on from one inside another file: " + string.Join("; ", said));
        Check(AssetFile.FilesOf(files, Mild).SequenceEqual([Mild, Box]), "and is made of that file: " + string.Join(", ", AssetFile.FilesOf(files, Mild)));
        Check(AssetFile.Read<TestWeather>(files, $"{box}#storm").Rain == 1 && AssetFile.Read<TestWeather>(files, Box).Rain == 0.5f, "one inside is read itself, and the whole file where that is one");
        files.WriteText(Mild, $$"""{ "base": "{{box}}", "mood": "grey" }""");
        Check(AssetFile.Read<TestWeather>(files, Mild) is { Rain: 0.5f, Mood: "grey" }, "and gone on from as one");
        files.WriteText(Mild, $$"""{ "base": "{{box}}#calm", "mood": "grey" }""");
        said = WarningsOf(() => mild = AssetFile.Read<TestWeather>(files, Mild));
        Check(mild is { Rain: 0.25f, Mood: "grey" } && said is [var none] && none.Contains("sky.box#calm") && none.Contains("is not there"), "a base that is not in its file is said: " + string.Join("; ", said));

        var laid = "";
        files.Laid += file => laid += file;
        files.Lay(Box, """{ "storm": { "rain": 0.125 } }"""u8.ToArray());
        Check(laid == Box, "whoever listens is told what is laid: " + laid);
        Check(AssetFile.Read<TestWeather>(files, Storm).Rain == 0.125f && TestBox.Opened == 2 && TestBox.Closed == 1, "text laid over the file is what is read from then on");
        files.Lay(Box, "no box"u8.ToArray());
        Check(Catch<IOException>(() => files.ReadBytes(Storm)) is { Message: var why } && why.Contains("sky.box cannot be looked into"), "a file that is not what it should be is one that cannot be read");
        files.WriteText(Mild, $$"""{ "base": "{{box}}#storm", "mood": "grey" }""");
        said = WarningsOf(() => mild = AssetFile.Read<TestWeather>(files, Mild));
        Check(mild.Mood == "grey" && said is [var broken] && broken.Contains("cannot be looked into"), "and costs who goes on from it no more than that: " + string.Join("; ", said));
        files.Lay(Box, null);

        // A loader is given what is inside as any file, and it is read again with the file it is in.
        using (var resources = new ResourceManager(files))
        {
            var loader = new HeldLoader();
            resources.AddLoader(loader);
            var note = resources.Load<Counted>("res://sky.box#note/1");
            Check(resources.StateOf(note) == ResourceState.Ready && resources.Get(note)!.Text == "by hand" && resources.Get(resources.Load<Counted>($"{box}#note/1")) == resources.Get(note), $"a resource is read from inside a file: {resources.ErrorOf(note)}");
            var storm = resources.Load<Counted>(Storm);
            Check(!resources.IdOf(storm).IsNone && resources.IdOf(storm) == resources.IdOf(resources.Load<Counted>(Storm)) && files.Assets.PathOf(resources.IdOf(storm)) == Storm, "an asset inside a file has an id for scenes to name it by");
        }

        SpinWait.SpinUntil(() => TestBox.Closed == TestBox.Opened, BoxesClosedWithin);
        Check(TestBox.Closed == TestBox.Opened, $"a file nothing is asked of any more is closed: {TestBox.Opened} opened, {TestBox.Closed} closed");
        files.ReadText(Storm);
        files.Dispose();
        Check(TestBox.Closed == TestBox.Opened, "and all of them with the project's files");
    }

    private static void DescribedWrittenDown()
    {
        var weather = AssetFieldsCatalog.Find(typeof(TestWeather))!;
        var names = new AssetNames();
        string Written(TestWeather one) => Encoding.UTF8.GetString(weather.ChangesOf(one, names));
        Check(Written(new TestWeather()) == "{}" && Encoding.UTF8.GetString(weather.ChangesOf(new TestWeather(), names, "rain", "mood")) == """{"rain":0.25,"mood":"calm"}""", "a new one says nothing but what is always said");
        var (wool, silk) = (names.Give<TestCloth>("res://wool.png"), names.Give<TestCloth>("uid://silk"));
        Check(wool == names.Give<TestCloth>("res://wool.png") && wool != silk && names.NameOf(silk) == "uid://silk" && names.NameOf(default(Handle<TestCloth>)) is null, "a name has one handle");
        var changed = new TestWeather { Rain = 1, Mood = "wild", Cover = silk, Side = PictureWrap.Repeat };
        (changed.Clouds.Cloth, changed.Clouds.Height) = (wool, 300);
        const string Whole = """{"rain":1,"cover":{"test_cloth":"uid://silk","side":"repeat"},"clouds":{"height":300,"cloth":"res://wool.png"},"mood":"wild"}""";
        Check(Written(changed) == Whole, "what is otherwise is said, its assets by their names: " + Written(changed));
        changed = new TestWeather { Cover = silk };
        changed.Clouds.Height = 300;
        Check(Written(changed) == """{"cover":"uid://silk","clouds":{"height":300}}""", "what goes with an asset where it is not the usual, and of a group what differs: " + Written(changed));
        changed = new TestWeather { Cover = new Handle<TestCloth>(70, 1), Side = PictureWrap.Repeat };
        Check(Written(changed) == "{}", "an asset with no name is left out: " + Written(changed));

        // What is written reads as what it was written from.
        using var files = ProjectOf("written", ("storm.weather", Whole));
        var late = new LateReader();
        var read = AssetFile.Read<TestWeather>(files, "res://storm.weather", late);
        Check(read is { Rain: 1, Mood: "wild", Clouds.Height: 300 } && late.Asked["cover"].Asset == "uid://silk" && late.Asked["clouds/cloth"].Asset == "res://wool.png", "and reads as it was");
    }
}
