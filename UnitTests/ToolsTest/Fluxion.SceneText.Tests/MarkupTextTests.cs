// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>XML that is changed in place.</summary>
static class MarkupTextTests
{
    private static readonly string Odd = """
        <?xml version='1.0'?>
        <!-- by hand: <not an="element"> -->
        <materialx version="1.38"
                   colorspace='lin_rec709'>
          <!-- the paint -->
          <image name='paint' type="color3">  <!-- kept -->
            <input name="file" type="filename" value="Őszi &amp; &quot;rét&quot; &#x151;.png"/> <input name='uv' value='a "b"' />
          </image>
          <fluxion:toon name="t"><![CDATA[ <x> ]]> text &nothing; </fluxion:toon>
          <empty />

          <last name="z"></last>
        </materialx>
        """.ReplaceLineEndings("\n");

    public static void Run()
    {
        Reads();
        Changes();
        Lays();
        SaysWhatIsWrong();
        ComesBack();
        IsQuick();
    }

    private static MarkupText Of(string text) => MarkupText.Read(Encoding.UTF8.GetBytes(text), "one.mtlx");

    private static void Reads()
    {
        foreach (var text in (string[])[Odd, "\uFEFF" + Odd.ReplaceLineEndings("\r\n")])
        {
            var read = Of(text);
            Expect.True(read.ToString() == text && read.Edit().Done() == read, "nothing is other");
            var root = read.Root;
            Expect.True(root.Name == "materialx" && root["colorspace"] == "lin_rec709" && root["none"] is null && root.Line == 3, "the first element");
            Expect.True(string.Join(' ', root.Children.Select(static child => $"{child.Name}@{child.Line}")) == "image@6 fluxion:toon@9 empty@10 last@12", "its children, and their lines");
            Expect.True(root.Children[0].Children[0]["value"] == "Őszi & \"rét\" ő.png" && root.Children[0].Children[1]["value"] == "a \"b\"", "what stands for letters");
            Expect.True(read.TextOf(root.Children[2]) == "<empty />", "its own text");
        }
        Expect.True(Of("<a/>").Root is { Children.Length: 0, Attributes.Length: 0 }, "the least there is");
    }

    private static void Changes()
    {
        void Becomes(Action<MarkupEdit, MarkupElement> change, string from, string to, string what)
        {
            var read = Of(from);
            var edit = read.Edit();
            change(edit, read.Root);
            var done = edit.Done().ToString();
            Expect.True(done == to, $"{what}: {done}");
        }
        void Same(Action<MarkupEdit, MarkupElement> change, string old, string by, string what) => Becomes(change, Odd, Odd.Replace(old, by), what);

        Same((edit, root) => edit.Set(root.Children[0], "type", "color4"), "type=\"color3\"", "type=\"color4\"", "a value");
        Same((edit, root) => edit.Set(root.Children[0], "name", "O'Hara \"<&>\""), "name='paint'", "name='O&apos;Hara \"&lt;&amp;>\"'", "quotes stay as they were");
        Same((edit, root) => { edit.Set(root.Children[0], "xpos", "1.5"); edit.Set(root.Children[0], "ypos", "2"); }, "type=\"color3\">", "type=\"color3\" xpos=\"1.5\" ypos=\"2\">", "new ones behind");
        Same((edit, root) => { edit.Set(root.Children[0], "type", null); edit.Set(root.Children[0], "doc", "a\nb"); }, " type=\"color3\">", " doc=\"a&#10;b\">", "the last is another");
        Same((edit, root) => edit.Set(root, "version", null), " version=\"1.38\"\n", "\n", "taken away with the blanks before it");
        Expect.Throws<ArgumentException>(() => Of("<a><b/></a>").Edit().Set(Of("<a><b/></a>").Root.Children[0], "c", "1"), "an element of another text");
        Same((edit, root) => edit.Set(root.Children[2], "name", "e"), "<empty />", "<empty name=\"e\" />", "of one without any");
        Same((edit, root) => { edit.Set(root.Children[2], "none", null); edit.Set(root.Children[0], "type", "color3"); }, "<empty />", "<empty />", "what is so already");
        Expect.True(Of("<a b='1'/>") is var asked && asked.Edit() is var set && set.ValueOf(asked.Root, "b") == "1", "what it says");
        set.Set(asked.Root, "b", null);
        Expect.True(set.ValueOf(asked.Root, "b") is null, "and will say");
    }

    private static void Lays()
    {
        void Becomes(Action<MarkupEdit, MarkupElement> change, string from, string to, string what)
        {
            var read = Of(from);
            var edit = read.Edit();
            change(edit, read.Root);
            var done = edit.Done().ToString();
            Expect.True(done == to, $"{what}: {done}");
        }
        static Markup New(string name) => new("new") { ["name"] = name };
        const string Three = "<r>\n\t<a/> <!-- of a -->\n\t<!-- above b -->\n\t<b x='1'/>\n\t<c>\n\t\t<d/>\n\t</c>\n</r>\n";

        Becomes((edit, root) => edit.Add(root, New("n")), Three, Three.Replace("</c>\n", "</c>\n\t<new name=\"n\"/>\n"), "behind all");
        Becomes((edit, root) => edit.Add(root, New("n"), root.Children[1]), Three, Three.Replace("of a -->\n", "of a -->\n\t<new name=\"n\"/>\n"), "between");
        Becomes((edit, root) => edit.Add(root, New("n"), root.Children[0]), Three, Three.Replace("<r>\n", "<r>\n\t<new name=\"n\"/>\n"), "the first");
        Becomes((edit, root) => { var made = New("n"); made.Children.Add(New("in")); edit.Add(root.Children[2], made); }, Three, Three.Replace("<d/>\n", "<d/>\n\t\t<new name=\"n\">\n\t\t\t<new name=\"in\"/>\n\t\t</new>\n"), "with something in it");
        Becomes((edit, root) => { edit.Add(root.Children[1], New("n")); edit.Add(root.Children[1], New("m")); }, Three, Three.Replace("<b x='1'/>", "<b x='1'>\n\t\t<new name=\"n\"/>\n\t\t<new name=\"m\"/>\n\t</b>"), "into one that ended at once");
        Becomes((edit, root) => { edit.Set(root.Children[1], "y", "2"); edit.Add(root.Children[1], New("n")); }, Three, Three.Replace("<b x='1'/>", "<b x='1' y=\"2\">\n\t\t<new name=\"n\"/>\n\t</b>"), "and changed too");
        Becomes((edit, root) => edit.Remove(root.Children[0]), Three, Three.Replace("\t<a/> <!-- of a -->\n", ""), "with its line");
        Becomes((edit, root) => { edit.Remove(root.Children[1]); edit.Remove(root.Children[2]); edit.Remove(root.Children[2].Children[0]); edit.Add(root, New("n")); }, Three, "<r>\n\t<a/> <!-- of a -->\n\t<new name=\"n\"/>\n\t<!-- above b -->\n</r>\n", "in place of others");
        Becomes((edit, root) => { foreach (var child in root.Children) edit.Remove(child); edit.Add(root, New("n")); }, "<r>\n  <a/>\n  <b/>\n</r>", "<r>\n  <new name=\"n\"/>\n</r>", "in place of all");
        Becomes((edit, root) => { edit.Remove(root.Children[1]); edit.Add(root, New("n"), root.Children[2]); }, "<r><a/> <b/> <c/></r>", "<r><a/> <new name=\"n\"/> <c/></r>", "on one line");
        Becomes((edit, root) => edit.Add(root, New("n")), "<r></r>", "<r>\n  <new name=\"n\"/>\n</r>", "into an empty one");
        Becomes((edit, root) => edit.Add(root, New("n")), "<r />\r\n", "<r>\r\n  <new name=\"n\"/>\r\n</r>\r\n", "with the file's own ends of lines");
        // One like another, and what is not to be done.
        var read = Of(Three);
        var copied = read.Edit();
        copied.Add(read.Root, Markup.Like(read.Root.Children[2]));
        Expect.True(copied.Done().ToString() == Three.Replace("</c>\n", "</c>\n\t<c>\n\t\t<d/>\n\t</c>\n"), "a copy");
        try
        {
            var wrong = read.Edit();
            wrong.Add(read.Root, New("n"), read.Root.Children[2].Children[0]);
            wrong.Done();
            Expect.True(false, "before a child of another");
        }
        catch (ArgumentException) { Expect.True(true, "before a child of another"); }
    }

    private static void SaysWhatIsWrong()
    {
        foreach (var (text, line, column, said) in ((string, int, int, string)[])
        [
            ("", 1, 1, "no element"), ("{ \"a\": 1 }", 1, 1, "no XML"), ("<a>\n  <b>\n</a>", 3, 1, "<b>, on line 2"), ("<a>\n  <b/>", 1, 1, "no end"), ("<a/>\n<b/>", 2, 1, "one element"), ("<a/> x", 1, 6, "one element"),
            ("<a b/>", 1, 4, "no value"), ("<a b=c/>", 1, 6, "quotes"), ("<a b='c/>", 1, 4, "closing quote"), ("<a b='1' b='2'/>", 1, 10, "twice"), ("<a b='&x;'/>", 1, 7, "&x;"), ("<a b='x & y'/>", 1, 9, "&amp;"),
            ("<a b='<'/>", 1, 7, "&lt;"), ("<a><!-- x </a>", 1, 4, "no end"), ("<a", 1, 1, "no end"), ("<a>< b/></a>", 1, 5, "name"), ("</a>", 1, 1, "not begun"), ("<a></a", 1, 7, ">"),
        ])
            try
            {
                Of(text);
                Expect.True(false, "read: " + text);
            }
            catch (SceneTextException wrong) { Expect.True(wrong.Line == line && wrong.Column == column && wrong.Message.Contains(said), $"{text}: {wrong.Message}"); }
        try
        {
            MarkupText.Read([(byte)'<', (byte)'a', 0xFF, (byte)'/', (byte)'>'], "x");
            Expect.True(false, "letters of another encoding");
        }
        catch (SceneTextException wrong) { Expect.True(wrong.Column == 3, "letters of another encoding"); }
    }

    /// <summary>Whatever is done and in what order, the way back ends at the same bytes, and what was read of a changed text is what was put into it.</summary>
    private static void ComesBack()
    {
        const int Rounds = 400;
        var chance = new Random(6);
        foreach (var start in (string[])[Odd, Odd.ReplaceLineEndings("\r\n"), "<r a=\"1\"/>"])
        {
            var texts = new List<MarkupText> { Of(start) };
            for (var round = 0; round < Rounds; round++)
            {
                var text = texts[^1];
                MarkupElement[] all = [.. All(text.Root)];
                var edit = text.Edit();
                var count = all.Length;
                for (var each = chance.Next(1, 4); each > 0; each--)
                {
                    var element = all[chance.Next(all.Length)];
                    switch (chance.Next(count > 60 ? 6 : 5))
                    {
                        case 0: edit.Set(element, "name", $"n{round}"); break;
                        case 1: edit.Set(element, "v" + chance.Next(3), chance.Next(2) == 0 ? null : "<\"'&ő" + round); break;
                        case 2 or 3: edit.Add(element, new("made") { ["name"] = $"m{round}" }, element.Children.Length > 0 && chance.Next(2) == 0 ? element.Children[chance.Next(element.Children.Length)] : null); break;
                        default: if (element.Parent is not null) edit.Remove(element); break;
                    }
                }
                var next = edit.Done();
                Expect.True(text.CutTo(next) is not { } cut || (next.CutTo(text) is { } back && back.Place == cut.Place), "both ways");
                texts.Add(next);
                // Nothing is left of what was taken away but an end of a line, and what is there can be read.
                Expect.True(!next.ToString().Contains(" \n") || start.Contains(" \n"), "no blanks are left behind");
            }
            Expect.True(texts[0].ToString() == start, "the first is as it was");
        }

        static IEnumerable<MarkupElement> All(MarkupElement element) => element.Children.SelectMany(All).Prepend(element);
    }

    private static void IsQuick()
    {
        const int Nodes = 2000;
        var text = new StringBuilder("<materialx version=\"1.39\">\n");
        for (var node = 0; node < Nodes; node++)
            text.Append($"  <mix name=\"mix{node}\" type=\"color3\" xpos=\"{node}\" ypos=\"0\">\n    <input name=\"bg\" type=\"color3\" value=\"0.1, 0.2, 0.3\"/>\n    <input name=\"fg\" type=\"color3\" nodename=\"mix{node - 1}\"/>\n    <input name=\"mix\" type=\"float\" value=\"0.5\"/>\n  </mix>\n");
        var bytes = Encoding.UTF8.GetBytes(text.Append("</materialx>\n").ToString());
        MarkupText.Read(bytes, "warm");
        var watch = Stopwatch.StartNew();
        var read = MarkupText.Read(bytes, "large");
        var reading = watch.Elapsed.TotalMilliseconds;
        var edit = read.Edit();
        foreach (var node in read.Root.Children) edit.Set(node, "xpos", "7.5");
        var done = edit.Done();
        Expect.True(done.Root.Children.All(static node => node["xpos"] == "7.5"), "all moved");
        Console.WriteLine($"  {Nodes} nodes, {bytes.Length / 1024} KB: read in {reading:0.0} ms, all moved in {watch.Elapsed.TotalMilliseconds - reading:0.0} ms");
        Expect.True(reading < 100, "read quickly");
    }
}
