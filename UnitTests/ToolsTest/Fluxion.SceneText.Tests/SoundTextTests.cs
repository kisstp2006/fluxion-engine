// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>What a text that is known to be whole holds is found by its brackets as it is by reading it.</summary>
static class SoundTextTests
{
    private static readonly string[] Texts =
    [
        "{}", "[]", "[ ]", "{ /* nothing */ }", "[1]", "[1,2,3]", "[ 1 , -2.5e+3 , true,null ,\"a\"]", "[[],[[]],{},{\"a\":[]}]", "[1, // one\n 2, /* two */ 3 /* end */]", "[1,]", "{\"a\":1,}",
        """{ "a": "}", "b": "]\"[", "c": "\\", "d": "\\\"", "e/f": "//", "g": "/* no comment */" }""", """{ "a\"b": 1, "\u00e9": 2, "\ud83d": 3, "é": [ "é", { "ő": "ű" } ] }""",
        "{ // a { bracket\n \"a\" : /* ] } */ 1 // \"\n, \"b\":{\"c\":// {\r\n[1,2]}}", "[\n  { \"time\": 1, \"value\": [1, 2] }, // [\n  { \"time\": 2 }\n]",
    ];

    public static void Run()
    {
        foreach (var text in Texts) Compare(Encoding.UTF8.GetBytes(text), 0);
        var random = new Random(5);
        for (var each = 0; each < 200; each++)
        {
            var text = new StringBuilder();
            Write(text, random, 0);
            Compare(Encoding.UTF8.GetBytes(text.ToString()), 0);
        }

        HandedOn(random);

        // A list of thousands, as one of nodes or keys.
        var large = Encoding.UTF8.GetBytes("[" + string.Join(",\n", Enumerable.Range(0, 4000).Select(static each => $$"""{ "id": {{each}}, "kind": "flow.wait", "at": [240, 0], "values": { "seconds": 0.5 } }""")) + "]");
        var (read, passed) = (Quickest(() => SceneSyntax.ItemsAt(large, 0)), Quickest(() => SoundText.ItemsAt(large, 0)));
        Expect.True(passed < read, $"4,000 items are found in {passed:0.00} ms, and by reading in {read:0.00} ms");

        static double Quickest(Action act)
        {
            var quickest = double.MaxValue;
            for (var each = 0; each < 60; each++)
            {
                var watch = Stopwatch.StartNew();
                act();
                quickest = Math.Min(quickest, watch.Elapsed.TotalMilliseconds);
            }
            return quickest;
        }
    }

    /// <summary>One act after the other on the same lists: what a text was told by the one before it is what is found in it.</summary>
    private static void HandedOn(Random random)
    {
        var text = JsonText.Read(Encoding.UTF8.GetBytes("""{ "first": [1, 2, 3], "in": [ { "a": [1], "b": { "c": [4, 5] } }, { "a": [], "b": { "c": [6] } } ], "last": { "x": [7] } }"""), "test");
        string[] paths = ["first", "in/0/a", "in/0/b/c", "in/1/a", "in/1/b/c", "last/x"];
        for (var act = 0; act < 400; act++)
        {
            var lists = paths.Where(_ => random.Next(3) == 0).Select(path =>
            {
                var count = System.Text.Json.Nodes.JsonNode.Parse(text.Json(path)!)!.AsArray().Count;
                var items = Enumerable.Range(0, count).Where(_ => random.Next(4) != 0).Select(static place => new JsonItem(place)).ToList();
                if (random.Next(2) == 0) items.Insert(random.Next(items.Count + 1), new(JsonItem.New, new string('8', random.Next(1, 6))));
                return new KeyValuePair<string, IReadOnlyList<JsonItem>>(path, items);
            }).ToArray();
            var fresh = JsonText.Read(text.Bytes.ToArray(), "test").WithLists(lists);
            text = text.WithLists(lists);
            foreach (var path in paths) Expect.Equal(text.Json(path), fresh.Json(path), path);
            Expect.SameBytes(text.Bytes.ToArray(), fresh.Bytes.ToArray(), $"act {act}");
        }
    }

    /// <summary>What is found at a place and in all that lies in it.</summary>
    private static void Compare(byte[] text, int start)
    {
        var (read, passed) = (SceneSyntax.ItemsAt(text, start), SoundText.ItemsAt(text, start));
        Expect.True((read is null) == (passed is null), Encoding.UTF8.GetString(text));
        if (read is null) return;
        Expect.True((read.IsList, read.Open, read.Close) == (passed!.IsList, passed.Open, passed.Close) && read.All.SequenceEqual(passed.All), $"{Encoding.UTF8.GetString(text)} at {start}: {string.Join(' ', passed.All)} and not {string.Join(' ', read.All)}");
        foreach (var name in read.All.Select(static item => item.Name).Concat(["", "-1", "01", "99", "none"]).Distinct())
            Expect.Equal((SoundText.TryFindItem(text, start, name, out var one), one), (SceneSyntax.TryFindItem(text, start, name, out var other), other), $"{name} in {Encoding.UTF8.GetString(text)}");
        foreach (var item in read.All) Compare(text, item.ValueStart);
    }

    private static void Write(StringBuilder text, Random random, int depth)
    {
        const int Deepest = 4;
        string[] gaps = ["", " ", "\n  ", "\r\n", "/* { */", "// ]\n", "\t"], values = ["1", "-0.5", "true", "null", "\"\"", "\"a }\\\" [\"", "\"\\\\\"", "\"é\""];
        void Gap() => text.Append(gaps[random.Next(gaps.Length)]);
        if (depth == Deepest || depth > 0 && random.Next(3) == 0)
        {
            text.Append(values[random.Next(values.Length)]);
            return;
        }
        var isList = random.Next(2) == 0;
        text.Append(isList ? '[' : '{');
        Gap();
        for (var (each, count) = (0, random.Next(5)); each < count; each++)
        {
            if (!isList)
            {
                text.Append($"\"k{(random.Next(4) == 0 ? "\\n" : "")}{each}\"");
                // A comment between a name and its colon is no JSON that anybody here reads.
                text.Append(random.Next(2) == 0 ? " :" : ":");
                Gap();
            }
            Write(text, random, depth + 1);
            Gap();
            if (each < count - 1 || random.Next(4) == 0) text.Append(',');
            Gap();
        }
        text.Append(isList ? ']' : '}');
    }
}
