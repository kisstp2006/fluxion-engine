// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Where a text is taken from, and what is put into it.</summary>
static class WordsTests
{
    public static void Run(Checks check)
    {
        void Write(string file, string text)
        {
            file = Path.Combine(Toys.Folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
        Write("a/editor-plugin.json", """
            { "id": "acme.a", "title": "Dialogue", "words": "words", "rows": [ { "kind": "panel", "id": "lines", "title": "Lines" }, { "kind": "panel", "id": "check", "title": "Check it" } ] }
            """);
        Write("a/words/en.json", """
            { "one": "one", "two": "two", "three": "three", "four": "four", "lines.title": "All lines", "from": "{name} from {place}",
              "found": { "one": "{count} fault in {file}", "other": "{count} faults in {file}" } }
            """);
        Write("a/words/hu.json", """{ "one": "egy (own)", "two": "kettő (own)", "three": "három (own)", "found": { "one": "{count} hiba", "other": "{count} darab hiba" } }""");
        Write("hu/editor-plugin.json", """{ "id": "acme.hungarian", "rows": [ { "kind": "words", "language": "hu", "folder": "texts" } ] }""");
        Write("hu/texts/acme.a.json", """{ "one": "egy (translated)", "two": "kettő (translated)" }""");
        Write("hu/texts/acme.gone.json", """{ "one": "of a plugin that is not here" }""");
        Write("off/editor-plugin.json", """{ "id": "acme.off", "title": "Beside", "words": "words", "rows": [ { "kind": "panel", "id": "side", "title": "Side" }, { "kind": "panel", "id": "last", "title": "Last" } ] }""");
        Write("off/words/hu.json", """{ "title": "Mellette", "last.title": "Utolsó", "inner": "belső" }""");
        Write("hu/texts/acme.off.json", """{ "side.title": "Oldalt" }""");
        Write("mine.json", """{ "acme.a.one": "egy (mine)" }""");
        PluginHostOptions options = new() { Folders = [new(Toys.Folder, FromSource: false, Ours: true)], Language = "hu", UsersWords = Path.Combine(Toys.Folder, "mine.json"), Choices = new() { Off = new HashSet<string> { "acme.off" } } };

        using (var host = PluginHost.Start(options))
        {
            var words = host.Words;
            check.Same($"{words["acme.a.one"]}, {words["acme.a.two"]}, {words["acme.a.three"]}, {words["acme.a.four"]}, {words["acme.a.five"]}",
                "egy (mine), kettő (translated), három (own), four, acme.a.five", "the user's file, a translation, the plugin's own, English, and the bare id");
            check.Same($"{words["acme.a.lines.title"]}, {words["acme.a.check.title"]}, {words["acme.a.title"]}", "All lines, Check it, Dialogue", "a title on the card is English until a file says otherwise");
            check.Same($"{words.Say("acme.a.found", ("count", 1))}, {words.Say("acme.a.found", ("count", 2))}", "1 hiba, 2 darab hiba", "one and several in Hungarian");
            check.Same(string.Join(' ', words.Missing("hu")), "acme.a.check.title acme.a.four acme.a.from acme.a.lines.title acme.a.title acme.hungarian.title", "what Hungarian lacks");
            check.That(words.Missing("de").Contains("acme.a.one") && words.Missing("en").Count == 0 || words.Missing("en").All(id => id.EndsWith(".title")), "what another language lacks");
            check.Same($"{words["acme.off.title"]}, {words["acme.off.side.title"]}, {words["acme.off.last.title"]}, {words["acme.off.inner"]}", "Mellette, Oldalt, Utolsó, acme.off.inner", "one that is off has its titles, by which a person finds it, and nothing else");
            check.Same(host.Problems.Count, 0, "problems");
            check.Same(words.Language, "hu", "the language they are in");
        }

        var english = Words.Of(PluginHost.Look(options), "en", null);
        check.Same($"{english["acme.a.one"]}, {english.Say("acme.a.found", ("count", 1), ("file", "a.cs"))}, {english.Say("acme.a.found", ("count", 0), ("file", "a.cs"))}, {english.Say("acme.a.found", ("count", 1.5), ("file", "a.cs"))}",
            "one, 1 fault in a.cs, 0 faults in a.cs, 1.5 faults in a.cs", "one and several in English");
        check.Same($"{english["acme.off.title"]}, {english["acme.off.side.title"]}", "Beside, Side", "in English as on its card");
        check.Same(english.Say("acme.a.from", ("name", "Ada")), "Ada from {place}", "a value that is not given stays to be seen");

        Write("a/words/hu.json", "{ \"three\": \"három\",\n \"two\": }");
        Write("off/words/hu.json", "{");
        Write("hu/texts/acme.a.json", """{ "one": "egy", "found": { "one": "{count} hiba" } }""");
        using (var host = PluginHost.Start(options))
        {
            check.Same($"{host.Words["acme.a.three"]} {host.Words["acme.a.one"]}", "three egy (mine)", "a broken file is as if it were not there");
            check.Same(string.Join(' ', host.Problems.Select(problem => problem.PluginId)), "acme.hungarian acme.a", "and is a problem of whose it is");
            check.That(host.Problems[1].Fault.Message is { } message && message.Contains("hu.json") && message.Contains("line 2"), host.Problems[1].Fault.Message);
        }

        Write("a/words/hu.json", """{ "four": "\ud83d four", "three": "három" }""");
        using (var host = PluginHost.Start(options))
            check.Same($"{host.Words["acme.a.four"]} {host.Words["acme.a.three"]} {host.Problems.Count(problem => problem.PluginId == "acme.a")}", "four three 1", "so is one with half a character in it");
    }
}
