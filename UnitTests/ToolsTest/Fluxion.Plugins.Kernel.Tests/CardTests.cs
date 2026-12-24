// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Versions, and the cards made from DLLs and read from files.</summary>
static class CardTests
{
    private const string Dialogue = """
        namespace Acme.Dialogue;

        [EditorPlugin("acme.dialogue", Title = "Párbeszéd", Version = "1.2.0", Author = "Acme", EditorApi = "1.3")]
        [Needs("fluxion.scene", "1.0"), Needs("fluxion.assets", "0.3"), WorksWith("fluxion.timeline", "1.4.2")]
        [StandsInFor("acme.old", "2.0"), Hides("fluxion.start.news")]
        public sealed class DialogueEditor : EditorPlugin
        {
            public override void Start(IEditorContext editor) => throw new Exception("making a card runs nothing");

            [System.Runtime.InteropServices.DllImport("speech")] public static extern void Speak();
            [System.Runtime.InteropServices.DllImport("kernel32")] public static extern int GetTickCount();
        }

        [Panel("lines", Title = "Lines", Icon = "chat", Order = 3, Place = Place.Bottom, Several = true, Search = ["talk", "say"])]
        public sealed class LinesPanel : Panel { public override string Draw() => "lines"; }

        [Panel("tree"), Replaces("fluxion.tree.tree")]
        public sealed class BetterTree : Panel { public override string Draw() => "tree"; }

        public interface IVoices { }

        [Service(typeof(IVoices)), Wraps("fluxion.sound.voices")]
        public sealed class SpokenVoices : IVoices
        {
            public sealed class Inner { [Command("acme.dialogue.check", "Ctrl+D")] public void Check() { } }
        }

        [Service, Obsolete("not a row of anybody")]
        public sealed class Dialogues { }
        """;

    public static void Run(Checks check)
    {
        Versions(check);
        FromDll(check);
        FromFile(check);
    }

    private static void Versions(Checks check)
    {
        static bool Serves(string has, string wanted) => PluginVersion.Parse(has).Serves(PluginVersion.Parse(wanted));
        check.That(Serves("1.2", "1.0") && Serves("1.2.0", "1.2") && !Serves("1.2", "1.3") && !Serves("1.2", "2.0") && !Serves("2.0", "1.9"), "a later version serves, but no new first number");
        check.That(Serves("0.3", "0.3") && Serves("0.3.4", "0.3.1") && !Serves("0.3", "0.2") && !Serves("0.3", "0.4") && !Serves("1.0", "0.9"), "before 1.0 the second number is the first");
        check.Same(PluginVersion.Parse("1.2"), new PluginVersion(1, 2, 0), "what is left out is 0");
        check.Same(PluginVersion.Parse("10.20.30").ToString(), "10.20.30", "a version as a text");
        foreach (var wrong in new[] { "", "1.", "1.2.3.4", "-1.2", "one", " 1.2" })
            check.Throws<FormatException>(() => PluginVersion.Parse(wrong), $"the version \"{wrong}\"", $"\"{wrong}\"");
    }

    private static void FromDll(Checks check)
    {
        var dll = Toys.Compile("Acme.Dialogue", Dialogue);
        var folder = Path.GetDirectoryName(dll)!;
        File.WriteAllText(Path.Combine(folder, "speech.dll"), "");
        Directory.CreateDirectory(Path.Combine(folder, "words"));
        var card = CardMaker.Make(dll);
        check.Same($"{card.Id} {card.Title} {card.Version} {card.Author} {card.EditorApi} {card.Dll} {card.Words} {card.Start}",
            "acme.dialogue Párbeszéd 1.2.0 Acme 1.3.0 Acme.Dialogue.dll words Acme.Dialogue.DialogueEditor", "what the plugin says of itself");
        check.That(card.Needs.Count == 2 && card.Needs["fluxion.assets"] == PluginVersion.Parse("0.3") && card.WorksWith["fluxion.timeline"] == PluginVersion.Parse("1.4.2")
            && card.StandsInFor["acme.old"] == PluginVersion.Parse("2.0"), "what it needs, works with and stands in for");
        check.That(card.Hides.SequenceEqual(["fluxion.start.news"]) && card.Natives.SequenceEqual(["speech.dll"]), "what it hides, and the machine code beside it, but not Windows' own");

        var lines = card.Rows.Single(row => row.Id == "acme.dialogue.lines");
        check.Same($"{lines.Kind} {lines.Type}", "panel Acme.Dialogue.LinesPanel", "a row, with the plugin's id in front of its own");
        check.Same(string.Join(' ', lines.Values.OrderBy(value => value.Key).Select(value => $"{value.Key}={value.Value}")),
            "icon=chat order=3 place=bottom search=talk,say several=true title=Lines", "all it was given");
        check.Same(card.Rows.Single(row => row.Id == "acme.dialogue.tree").Replaces, "fluxion.tree.tree", "a row in the place of another");
        var voices = card.Rows.Single(row => row.Id == "acme.dialogue.spoken-voices");
        check.Same($"{voices.Kind} {voices.Values["gives"]} {voices.Wraps}", "service Acme.Dialogue.IVoices fluxion.sound.voices", "a service, called after its class");
        check.Same(card.Rows.Single(row => row.Id == "acme.dialogue.dialogues").Values["gives"], "Acme.Dialogue.Dialogues", "a service that is asked for by its own class");
        var command = card.Rows.Single(row => row.Kind == "command");
        check.Same($"{command.Id} {command.Type} {command.Values["keys"]}", "acme.dialogue.check Acme.Dialogue.SpokenVoices+Inner.Check Ctrl+D", "a row on a method, its id written in full");
        check.Same(card.Rows.Count, 5, "and no other rows");

        var file = Path.Combine(folder, PluginCard.FileName);
        card.Write(file);
        var read = PluginCard.Read(file);
        check.Same(read, card, "the card, written and read again");
        check.That(File.ReadAllText(file).Contains("Párbeszéd"), "words with accents are written as they are");
        check.That(read != card with { Version = new(1, 2, 1) }, "another version is another card");
        var renamed = card with { Rows = [card.Rows[0] with { Values = new Dictionary<string, string> { ["title"] = "Other" } }, .. card.Rows.Skip(1)] };
        check.That(read != renamed, "and so is one with another title on a row");
        File.Delete(dll);

        var quiet = Toys.Compile("Quiet", """[EditorPlugin("acme.quiet")] public sealed class Quiet : EditorPlugin { public void Start(int times) { } }""");
        check.That(CardMaker.Make(quiet) is { Start: null, Title: "acme.quiet", EditorApi: null, Words: null, Rows.Count: 0 }, "a plugin that does nothing at the start");
        var parent = Toys.Compile("Parent", """
            public abstract class Middle : EditorPlugin { public override void Start(IEditorContext editor) { } }
            [EditorPlugin("acme.parent")] public sealed class Parent : Middle { }
            """);
        check.Same(CardMaker.Make(parent).Start, "Parent", "one that is started by the class it derives from");

        void Wrong(string what, string source, params string[] words) => check.Throws<PluginCardException>(() => CardMaker.Make(Toys.Compile("Wrong", source)), what, ["Wrong.dll", .. words]);
        const string Plugin = """[EditorPlugin("acme.wrong")] public sealed class Wrong : EditorPlugin { } """;
        Wrong("two rows of one id", Plugin + """
            [Panel("one")] public sealed class First { }
            [Command("one", "")] public sealed class Second { }
            """, "acme.wrong.one", "First", "Second");
        Wrong("no plugin", "public sealed class Nothing { }", "[EditorPlugin]");
        Wrong("two plugins", Plugin + """[EditorPlugin("acme.other")] public sealed class Other : EditorPlugin { }""", "Wrong", "Other");
        Wrong("a plugin that is none", """[EditorPlugin("acme.wrong")] public sealed class Wrong { }""", "EditorPlugin");
        Wrong("a wrong version", """[EditorPlugin("acme.wrong", Version = "new")] public sealed class Wrong : EditorPlugin { }""", "new");
        Wrong("a row that replaces and wraps", Plugin + """[Panel("one"), Replaces("x.a"), Wraps("x.b")] public sealed class First { }""", "acme.wrong.one");

        Wrong("a method that wraps on a service", Plugin + """[Service] public sealed class First { [Command("one", ""), Wraps("x.b")] public void Go() { } }""", "First.Go", "constructor");
        Wrong("one that has no object", Plugin + """public sealed class First { [Command("one", ""), Wraps("x.b")] public static void Go() { } }""", "First.Go", "constructor");

        var kinds = Toys.Compile("Kinds", "public sealed class ToolAttribute(string id) : RowAttribute(id) { }");
        var user = Toys.Compile("User", Plugin + """[Tool("brush")] public sealed class Brush { }""", null, kinds);
        check.Throws<PluginCardException>(() => CardMaker.Make(user), "a kind that is not found", "ToolAttribute", "Kinds.dll");
        check.Same(CardMaker.Make(user, [kinds, typeof(PluginCard).Assembly.Location]).Rows.Single().Kind, "tool", "a kind from a DLL that is given");
        var text = Path.Combine(Toys.Folder, "Text.dll");
        File.WriteAllText(text, "no DLL at all");
        check.Throws<PluginCardException>(() => CardMaker.Make(text), "a text as a DLL", "Text.dll");
    }

    private static void FromFile(Checks check)
    {
        var file = Path.Combine(Toys.Folder, PluginCard.FileName);
        PluginCard Read(string text)
        {
            File.WriteAllText(file, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return PluginCard.Read(file);
        }
        var card = Read("""
            {
                // Written by hand.
                "newer": { "than": ["this"] },
                "rows": [ { "kind": "words", "language": "hu", "folder": "hu", "loud": true, "size": 12 }, ],
                "id": "acme.hungarian",
            }
            """);
        check.That(card is { Dll: null, Title: "acme.hungarian", Version: { Major: 1, Minor: 0, Patch: 0 } } && card.Folder == Toys.Folder, "a card without code, and with a key that is not known");
        check.Same(card.Rows.Single().Id, "acme.hungarian.words", "a row without an id is called after its kind");
        check.That(card.Rows[0].Values is { Count: 4 } values && values["loud"] == "true" && values["size"] == "12", "and keeps all its values");
        card.Write(file);
        check.Same(PluginCard.Read(file), card, "which is written and read again too");

        void Wrong(string what, string text, params string[] words) => check.Throws<PluginCardException>(() => Read(text), what, [PluginCard.FileName, .. words]);
        Wrong("a card that is not JSON", "{\n  \"id\": \"acme.a\"\n  \"title\": 1\n}", "line 3");
        Wrong("an empty card", "", "line 1");
        Wrong("a card without an id", "{ \"title\": \"Nobody\" }", "id");
        Wrong("a list as a card", "[]", "{ }");
        Wrong("needs as a list", """{ "id": "acme.a", "needs": ["fluxion.scene"] }""", "needs");
        Wrong("a version as a number", """{ "id": "acme.a", "version": 1.2 }""", "version");
        Wrong("a version that is none", """{ "id": "acme.a", "needs": { "fluxion.scene": "new" } }""", "new");
        Wrong("a row without a kind", """{ "id": "acme.a", "rows": [ { "id": "b" } ] }""", "kind");
        Wrong("a service without a class", """{ "id": "acme.a", "rows": [ { "kind": "service", "id": "b" } ] }""", "acme.a.b");
        Wrong("half a character", """{ "id": "acme.a", "title": "\ud800" }""");
        Wrong("half a character in a name", """{ "id": "acme.a", "needs": { "\ud800": "1.0" } }""");
        Wrong("two rows of one id", """{ "id": "acme.a", "rows": [ { "kind": "panel", "id": "b", "type": "One" }, { "kind": "tool", "id": "acme.a.b", "type": "Two" } ] }""", "One", "Two");
    }
}
