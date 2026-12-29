// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText.Tests;

/// <summary>Lists of a JSON text given as they are to be: items moved, put in, taken out and changed at once, with their lines and comments.</summary>
static class JsonListTests
{
    private const string Track = """
        { "length": 2,
          "tracks": {
            "a": { "keys": [
              { "time": 0, "value": 1.0 },
              // The door is open here.
              { "time": 1, "value": 2 }, // fully
              { "time": 2,  "value": 3 }
            ] },
            "b": { "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1 } ] },
            "c": { "keys": [] }
          }
        }
        """;
    private const string Keys = "tracks/a/keys";

    public static void Run()
    {
        foreach (var newLine in (string[])["\n", "\r\n"])
        {
            string Lines(string text) => text.ReplaceLineEndings(newLine);
            var text = Lines(Track);
            Becomes(text, [new(Keys, [new(0), new(1), new(2)])], text, "all as they are");
            Becomes(text, [new(Keys, [new(0), new(1, Fields: [new("time", "1.5")]), new(2, Fields: [new("time", "2.0")])])], text.Replace("\"time\": 1, \"value\": 2 ", "\"time\": 1.5, \"value\": 2 "), "a number changed, and one that is the same");
            Becomes(text, [new(Keys, [new(0), new(1, Fields: [new("ease", "\"quad_in\"")]), new(2, Fields: [new("value", null)])])],
                text.Replace("\"value\": 2 }", "\"value\": 2, \"ease\": \"quad_in\" }").Replace("{ \"time\": 2,  \"value\": 3 }", "{ \"time\": 2 }"), "a field that comes and one that goes");
            Becomes(text, [new(Keys, [new(0), new(2), new(1)])], text.Replace(Lines("""
                      // The door is open here.
                      { "time": 1, "value": 2 }, // fully
                      { "time": 2,  "value": 3 }
                """), Lines("""
                      { "time": 2,  "value": 3 },
                      // The door is open here.
                      { "time": 1, "value": 2 } // fully
                """)), "one goes past another with its comments");
            Becomes(text, [new(Keys, [new(0), new(2)])], text.Replace(Lines("      // The door is open here.\n      { \"time\": 1, \"value\": 2 }, // fully\n"), ""), "one goes with its comments");
            Becomes(text, [new(Keys, [new(1), new(2)])], text.Replace(Lines("      { \"time\": 0, \"value\": 1.0 },\n"), ""), "the first goes");
            Becomes(text, [new(Keys, [new(0), new(1)])], text.Replace(Lines("2 }, // fully\n      { \"time\": 2,  \"value\": 3 }"), "2 } // fully"), "the last goes");
            Becomes(text, [new(Keys, [New(-1), new(0), new(1), New(1.5), new(2), New(3)])], text
                .Replace("      { \"time\": 0, \"value\": 1.0 }", Lines("      { \"time\": -1 },\n      { \"time\": 0, \"value\": 1.0 }"))
                .Replace("      { \"time\": 2,  \"value\": 3 }", Lines("      { \"time\": 1.5 },\n      { \"time\": 2,  \"value\": 3 },\n      { \"time\": 3 }")), "some come, each on a line of its own");
            Becomes(text, [new(Keys, [])], text.Replace(Lines("""
                [
                      { "time": 0, "value": 1.0 },
                      // The door is open here.
                      { "time": 1, "value": 2 }, // fully
                      { "time": 2,  "value": 3 }
                    ]
                """), "[]"), "all go");
            Becomes(text, [new("tracks/c/keys", [New(0), New(1)]), new("tracks/b/keys", [new(1), new(0), New(5)]), new(Keys, [new(0), new(1), new(2, Fields: [new("time", "9")])])], text
                .Replace("\"c\": { \"keys\": [] }", Lines("\"c\": { \"keys\": [\n      { \"time\": 0 },\n      { \"time\": 1 }\n    ] }"))
                .Replace("[ { \"time\": 0, \"value\": 0 }, { \"time\": 1, \"value\": 1 } ]", "[ { \"time\": 1, \"value\": 1 }, { \"time\": 0, \"value\": 0 }, { \"time\": 5 } ]")
                .Replace("\"time\": 2,  ", "\"time\": 9,  "), "several lists at once, an empty one and one on a line");
            Becomes(text, [new("tracks/d/keys", [New(0)])], text.Replace("\"c\": { \"keys\": [] }", Lines("\"c\": { \"keys\": [] },\n    \"d\": { \"keys\": [\n      { \"time\": 0 }\n    ] }")), "a list that is not there");
            Becomes(Lines("{\n  \"list\": [ // none yet\n    /* nor here */\n  ]\n}"), [new("list", [New(0), New(1)])],
                Lines("{\n  \"list\": [ // none yet\n    /* nor here */\n    { \"time\": 0 },\n    { \"time\": 1 }\n  ]\n}"), "what is said in an empty list stays as the first come");
            Becomes(Lines("{\n  \"list\": [ /* none */ ]\n}"), [new("list", [New(0)])], Lines("{\n  \"list\": [ /* none */\n    { \"time\": 0 }\n  ]\n}"), "also on its line");
        }
        const string Headed = "[\n  1,\n\n  // ---- second half\n\n  2,\n  3, // three\n]";
        Becomes(Wrapped(Headed), [new("list", [new(0), new(2)])], Wrapped("[\n  1,\n\n  // ---- second half\n  3, // three\n]"), "a heading stays");
        Becomes(Wrapped(Headed), [new("list", [new(2), new(1)])], Wrapped("[\n  3, // three\n\n  // ---- second half\n\n  2,\n]"), "and a comma at the end");
        var read = JsonText.Read(Encoding.UTF8.GetBytes(Track), "test");
        Expect.True(ReferenceEquals(read.WithLists([]), read) && ReferenceEquals(read.WithLists([new(Keys, [new(0), new(1), new(2)])]), read), "nothing changed is the same text");
        Expect.Throws<ArgumentException>(() => read.WithLists([new(Keys, [new(0), new(0)])]), "one item twice");
        Expect.Throws<ArgumentException>(() => read.WithLists([new(Keys, [new(3)])]), "one that is not there");
        Expect.Throws<ArgumentException>(() => read.WithLists([new("length", [new(0)])]), "no list");
        Expect.Throws<ArgumentException>(() => read.WithLists([new(Keys, [new(JsonItem.New, "{ \"time\" 1 }")])]), "no JSON");
        foreach (var number in (string[])["1.2.3", "01", "-", "1-2", "", "1, 2"]) Expect.Throws<ArgumentException>(() => read.WithLists([new(Keys, [new(0, Fields: [new("time", number)])])]), "no number: " + number);
        Fields();
        AnyOrder();
        Many();
    }

    private static JsonItem New(double time) => new(JsonItem.New, string.Create(CultureInfo.InvariantCulture, $"{{ \"time\": {time} }}"));
    private static string Wrapped(string list) => "{ \"list\": " + list + " }";

    private static void Becomes(string before, IReadOnlyList<KeyValuePair<string, IReadOnlyList<JsonItem>>> lists, string after, string what) =>
        Expect.SameBytes(JsonText.Read(Encoding.UTF8.GetBytes(before), "test").WithLists(lists).Bytes.ToArray(), Encoding.UTF8.GetBytes(after), what);

    /// <summary>However a list is laid out, it has the items it was given in their order, and the comments beside those that stayed.</summary>
    private static void AnyOrder()
    {
        const int Rounds = 4000, MostItems = 7;
        var chance = new Random(11);
        string[] gaps = [" ", "\n  ", "\n\n  ", " /* {0} */ ", "\n  // {0}\n  ", "\n\n  // set apart {0}\n\n  ", "\n  /* {0} */\n  "], ends = ["", " // behind {0}", " /* behind {0} */"];
        for (var round = 0; round < Rounds; round++)
        {
            var count = chance.Next(MostItems);
            var newLine = round % 2 == 0 ? "\n" : "\r\n";
            var list = new StringBuilder("[");
            for (var at = 0; at < count; at++)
            {
                list.Append(CultureInfo.InvariantCulture, $"{string.Format(CultureInfo.InvariantCulture, gaps[chance.Next(gaps.Length)], "a" + at)}{{ \"n\": {at} }}");
                var isLast = at == count - 1;
                if (!isLast || chance.Next(3) == 0) list.Append(',');
                var end = string.Format(CultureInfo.InvariantCulture, ends[chance.Next(ends.Length)], "b" + at);
                list.Append(end);
                if (end.Contains("//", StringComparison.Ordinal) || isLast && chance.Next(2) == 0) list.Append('\n');
            }
            var text = JsonText.Read(Encoding.UTF8.GetBytes(Wrapped(list.Append(']').ToString()).ReplaceLineEndings(newLine)), "test");
            var wanted = Enumerable.Range(0, count).Where(_ => chance.Next(4) > 0).OrderBy(at => chance.Next(3) == 0 ? chance.Next(count) : at)
                .Select(at => chance.Next(4) == 0 ? new JsonItem(at, Fields: [new("n", $"{100 + at}")]) : new JsonItem(at)).ToList();
            for (var added = chance.Next(3); added > 0; added--) wanted.Insert(chance.Next(wanted.Count + 1), new(JsonItem.New, $"{{ \"n\": {200 + added} }}"));
            var now = text.WithLists([new("list", wanted)]);
            Expect.True(JsonText.Read(now.Bytes.ToArray(), "again").Keys.SequenceEqual(now.Keys), "read again");
            using var read = JsonDocument.Parse(now.Bytes, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var numbers = read.RootElement.GetProperty("list").EnumerateArray().Select(item => item.GetProperty("n").GetInt32()).ToArray();
            Expect.True(numbers.SequenceEqual(wanted.Select(item => item.From == JsonItem.New ? int.Parse(item.Json!.AsSpan("{ \"n\": ".Length, 3), CultureInfo.InvariantCulture) : item.Fields is null ? item.From : 100 + item.From)),
                $"round {round}: {string.Join(' ', numbers)} of\n{text}\nis\n{now}");
            Expect.True(!now.ToString().Replace("\r\n", "\n").Contains('\r') && (newLine == "\n" || !text.ToString().Contains(newLine) || !now.ToString().Replace("\r\n", "").Contains('\n')), $"round {round}: its line breaks");
            foreach (var item in wanted.Where(item => item.From != JsonItem.New))
                foreach (var note in (string[])[$" a{item.From} ", $" a{item.From}\r", $" a{item.From}\n"])
                    if (text.ToString().Contains(note, StringComparison.Ordinal)) Expect.True(now.ToString().Contains(note, StringComparison.Ordinal), $"round {round}: the comment{note.TrimEnd()} of\n{text}\nis gone in\n{now}");
        }
    }

    /// <summary>The fields of an object change places as the items of a list do, with their keys.</summary>
    private static void Fields()
    {
        const string Text = """
            { "tracks": {
              "a": { "n": 1 }, // first
              "b": { "n": 2 },
              "c": { "n": 3 }
            } }
            """;
        Becomes(Text, [new("tracks", [new(2), new(0), new(JsonItem.New, "{ \"n\": 4 }", Key: "d"), new(1, Fields: [new("n", "5")])])], """
            { "tracks": {
              "c": { "n": 3 },
              "a": { "n": 1 }, // first
              "d": { "n": 4 },
              "b": { "n": 5 }
            } }
            """, "fields in another order, one that comes and one that is changed");
        Becomes("{ \"tracks\": {} }", [new("tracks", [new(JsonItem.New, "1", Key: "a")])], "{ \"tracks\": {\n    \"a\": 1\n  } }".Replace("\n    ", "\n  ").Replace("\n  }", "\n}"), "the first field of an empty object");
        Becomes("{ \"a\": 1 }", [new("b", [new(JsonItem.New, "2", Key: "c")])], "{ \"a\": 1, \"b\": {\n  \"c\": 2\n} }", "an object that was not there");
        var read = JsonText.Read(Encoding.UTF8.GetBytes(Text), "test");
        Expect.Throws<ArgumentException>(() => read.WithLists([new("tracks", [new(JsonItem.New, "1")])]), "a field without a key");
        Expect.Throws<ArgumentException>(() => read.WithLists([new("tracks", [new(0), new(JsonItem.New, "1", Key: "a")])]), "a key that is there");
    }

    /// <summary>A thousand of ten thousand keys are moved in one going over, and not in a thousand.</summary>
    private static void Many()
    {
        const int Tracks = 200, EachHas = 50, Moved = 20, Rounds = 40;
        const double Most = 20;
        var text = JsonText.Read(Encoding.UTF8.GetBytes("{ \"tracks\": {" + string.Join(",", Enumerable.Range(0, Tracks).Select(track =>
            $"\n  \"t{track}\": {{ \"kind\": \"property\", \"keys\": [{string.Join(",", Enumerable.Range(0, EachHas).Select(key => $"\n    {{ \"time\": {key}, \"value\": {key * track} }}"))}\n  ] }}")) + "\n} }"), "test");
        var fastest = double.MaxValue;
        for (var round = 1; round <= Rounds; round++)
        {
            var watch = Stopwatch.GetTimestamp();
            var time = string.Create(CultureInfo.InvariantCulture, $"{EachHas + round * 0.5}");
            var now = text.WithLists([.. Enumerable.Range(0, Moved).Select(track => new KeyValuePair<string, IReadOnlyList<JsonItem>>($"tracks/t{track * 7}/keys",
                [.. Enumerable.Range(0, EachHas).Select(key => new JsonItem(key, Fields: [new("time", time)]))]))]);
            fastest = Math.Min(fastest, Stopwatch.GetElapsedTime(watch).TotalMilliseconds);
            Expect.True(now.Json("tracks/t7/keys/3/time") == time && now.Json("tracks/t8/keys/3/time") == "3", "those that were meant");
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"          1000 of 10000 items of 20 lists in {fastest:0.00} ms, {text.Bytes.Length / 1024} KB"));
        var alone = double.MaxValue;
        for (var round = 0; round < Rounds; round++)
        {
            var watch = Stopwatch.GetTimestamp();
            JsonText.Read(text.Bytes.ToArray(), "test");
            alone = Math.Min(alone, Stopwatch.GetElapsedTime(watch).TotalMilliseconds);
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"          read alone in {alone:0.00} ms"));
        Expect.True(fastest < Most, $"many at once take {fastest:0.0} ms");
    }
}
