// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>Any JSON file changed as its text, and taken back by its pieces.</summary>
static class JsonTextTests
{
    private const string Settings = """
        // How it is brought in.
        {
          "base": "uid://one", // the pixels
          "wrap" : "repeat",
          "materials": [
            { "from": "Body/Skin", "to": 1 },
            { "from": "Eye", "to": 2 }, // both
          ],
          "bones": { "a/b": "Hips", "~": "x" }
        }
        """;

    public static void Run()
    {
        foreach (var newLine in (string[])["\n", "\r\n"])
        {
            var text = Settings.ReplaceLineEndings(newLine);
            Becomes(text, json => json.With("wrap", "\"mirror\""), text.Replace("repeat", "mirror"));
            Becomes(text, json => json.With("wrap", null), text.Replace("  \"wrap\" : \"repeat\"," + newLine, ""));
            Becomes(text, json => json.With("bones/a~1b", "\"Spine\""), text.Replace("Hips", "Spine"));
            Becomes(text, json => json.With("max_size", "512"), text.Replace("\"~\": \"x\" }", "\"~\": \"x\" }," + newLine + "  \"max_size\": 512"));
            Becomes(text, json => json.With("scripts", "[]").With("uuid", "1").With("scripts", null).With("uuid", null), text);
            Becomes(text, json => json.WithKey("wrap", "edge"), text.Replace("\"wrap\"", "\"edge\""));
            Becomes(text, json => json.WithMoved("materials", 0, 1), text.Replace("    { \"from\": \"Body/Skin\", \"to\": 1 }," + newLine, "").Replace("// both", "// both" + newLine + "    { \"from\": \"Body/Skin\", \"to\": 1 },"));
        }
        var read = Read(Settings);
        Expect.True(read.Json("materials/1/to") == "2" && read.Json("bones/~0") == "\"x\"" && read.Json("none/at/all") is null, "values by their paths");
        Expect.True(read.Keys.SequenceEqual(["base", "wrap", "materials", "bones"]) && JsonText.PathOf("a/b~") == "a~1b~0", "its keys, and one as a path has it");
        Expect.True(read.LineOf("base") == 3 && read.LineOf("materials/1") == 7 && read.LineOf("materials/1/to") == 7 && read.LineOf("none") == 1, "the lines they stand on");
        string[] asked = ["materials/1/to", "base", "none/at/all", "materials/1", "bones/a~1b", "base", "materials/01", "materials/9"];
        Expect.True(read.LinesOf(asked).SequenceEqual(asked.Select(read.LineOf)) && read.LinesOf([]).Length == 0, "the lines of many, in whichever order");
        Expect.True(ReferenceEquals(read.With("wrap", "\"repeat\""), read) && read.CutTo(read) is null, "nothing changed is the same text");
        Becomes("{}", json => json.With("wrap", "\"repeat\"").With("filter", "1"), "{\n  \"wrap\": \"repeat\",\n  \"filter\": 1\n}");
        Becomes("\uFEFF{ }\n", json => json.With("one/two", "true"), "\uFEFF{\n  \"one\": { \"two\": true }\n}\n");
        Becomes("[1, 2]", json => json.With("2", "3"), "[1, 2, 3]");
        var broken = Expect.Throws<SceneTextException>(() => Read("{\n  \"a\": 1,\n  \"b\" 2\n}"), "a broken file");
        Expect.True(broken.Line == 3 && broken.Column > 1, $"with its place: {broken.Message}");
        Expect.Throws<SceneTextException>(() => Read(""), "an empty file");
        Expect.Throws<SceneTextException>(() => Read("{} {}"), "two in one file");
        Expect.Throws<ArgumentException>(() => Read("{}").With("a", "1 2"), "a wrong value");
        Expect.Throws<ArgumentException>(() => Read("5").With("a", "1"), "nothing inside a number");
        var cut = read.CutTo(read.With("wrap", "\"mirror\""))!.Value;
        Expect.Throws<ArgumentException>(() => read.With("base", null).With(cut), "a change of another text");
    }

    private static void Becomes(string before, Func<JsonText, JsonText> change, string after)
    {
        var first = Read(before);
        var last = change(first);
        Expect.SameBytes(last.Bytes.ToArray(), Encoding.UTF8.GetBytes(after), "after the change");
        if (first.CutTo(last) is not { } cut) return;
        Expect.SameBytes(first.With(cut).Bytes.ToArray(), last.Bytes.ToArray(), "done again by its piece");
        Expect.SameBytes(last.With(cut.Reversed).Bytes.ToArray(), first.Bytes.ToArray(), "and taken back");
    }

    private static JsonText Read(string text) => JsonText.Read(Encoding.UTF8.GetBytes(text), "test.import");
}
