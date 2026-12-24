// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>Bytes of a text that others take the place of.</summary>
/// <param name="Place">Where they start, in the text as it was.</param>
internal readonly record struct TextPiece(int Place, int Length, ReadOnlyMemory<byte> After)
{
    public int End => Place + Length;
    public int Longer => After.Length - Length;

    /// <summary>Pieces done one after the other, each at its place in the text the ones before it left, as pieces of the first
    /// text from its start to its end; null where one changes what another wrote.</summary>
    public static List<TextPiece>? AtOnce(IReadOnlyList<TextPiece> pieces) => FromTheFirst(pieces) ?? FromTheLast(pieces);

    /// <summary>Pieces of one text, from its start to its end, each at its place once the ones before it are done.</summary>
    public static List<TextPiece> InTurn(List<TextPiece> pieces)
    {
        var longer = 0;
        var all = new List<TextPiece>(pieces.Count);
        foreach (var piece in pieces)
        {
            all.Add(piece with { Place = piece.Place + longer });
            longer += piece.Longer;
        }
        return all;
    }

    /// <summary>Those that go from the start of the text to its end: each is moved by the ones before it.</summary>
    private static List<TextPiece>? FromTheFirst(IReadOnlyList<TextPiece> pieces)
    {
        var all = new List<TextPiece>(pieces.Count);
        var longer = 0;
        foreach (var piece in pieces)
        {
            if (all.Count > 0 && piece.Place - longer < all[^1].End) return null;
            all.Add(piece with { Place = piece.Place - longer });
            longer += piece.Longer;
        }
        return all;
    }

    /// <summary>Those that go from the end of the text to its start, as when a step is undone: none moves another.</summary>
    private static List<TextPiece>? FromTheLast(IReadOnlyList<TextPiece> pieces)
    {
        for (var at = 1; at < pieces.Count; at++)
            if (pieces[at].End > pieces[at - 1].Place) return null;
        return [.. pieces.Reverse()];
    }

    /// <summary>The same with the bytes they take the place of, which are found in the text.</summary>
    public static IEnumerable<SceneTextCut> CutsOf(Guid entity, ReadOnlyMemory<byte> text, IReadOnlyList<TextPiece> pieces)
    {
        if (FromTheFirst(pieces) is { } first)
        {
            for (var at = 0; at < pieces.Count; at++) yield return pieces[at].On(entity, text, first[at].Place);
            yield break;
        }
        var isAtOnce = FromTheLast(pieces) is not null;
        foreach (var piece in pieces)
        {
            yield return piece.On(entity, text, piece.Place);
            if (!isAtOnce) text = Apply(text.Span, [piece]);
        }
    }

    private SceneTextCut On(Guid entity, ReadOnlyMemory<byte> text, int place) => new(entity, Place, text.Slice(place, Length).ToArray(), After);

    /// <summary>The text with all of them done, written in one go.</summary>
    public static byte[] Apply(ReadOnlySpan<byte> text, List<TextPiece> pieces)
    {
        var whole = GC.AllocateUninitializedArray<byte>(text.Length + pieces.Sum(piece => piece.Longer));
        var (copied, written) = (0, 0);
        foreach (var piece in pieces)
        {
            Put(text[copied..piece.Place], whole);
            Put(piece.After.Span, whole);
            copied = piece.End;
        }
        Put(text[copied..], whole);
        return whole;

        void Put(ReadOnlySpan<byte> bytes, byte[] into)
        {
            bytes.CopyTo(into.AsSpan(written));
            written += bytes.Length;
        }
    }
}

/// <summary>What became another in an entity since a text it had before, for one whose text is too long to be compared whole.</summary>
/// <param name="Within">The key whose fields are told of, as <c>cells</c>; null for the entity's own keys.</param>
/// <param name="Before">An object with those that are others now or gone, as they were.</param>
/// <param name="Now">An object with those that are others now or new.</param>
/// <param name="Order">All fields of the key in their order, when some came or went; null when none did.</param>
public sealed record SceneEntityChange(string? Within, ReadOnlyMemory<byte> Before, ReadOnlyMemory<byte> Now, IReadOnlyList<string>? Order);

/// <summary>Where the keys of a long entity stand, and the fields of the longest of them: thousands of chunks, for a large tile
/// map. It follows each change of the text, of which only what is about the change is read again.</summary>
internal sealed class SceneIndex
{
    /// <summary>A shorter text is gone over sooner than it is kept in mind.</summary>
    internal static int LongText = 1 << 16;
    internal static ReadOnlySpan<byte> Stub => "\"\":0"u8;

    /// <summary>What one going over found: the items as they are now, those that are others, and whether some came or went.</summary>
    private readonly record struct Followed(SceneItems Items, List<string> Changed, bool AreOthers);

    private SceneIndex(SceneItems fields, string? insideName, SceneItems? inside) => (Fields, InsideName, Inside) = (fields, insideName, inside);

    public SceneItems Fields { get; private set; }
    /// <summary>The key with the longest object, and what that holds.</summary>
    public string? InsideName { get; private set; }
    public SceneItems? Inside { get; private set; }

    public static SceneIndex Of(ReadOnlySpan<byte> text, int start)
    {
        var fields = SceneSyntax.ItemsAt(text, start)!;
        SceneItem? longest = null;
        foreach (var field in fields.All)
            if (text[field.ValueStart] == '{' && fields.All[fields.IndexOf(field.Name)] == field && field.ValueEnd - field.ValueStart > (longest is { } other ? other.ValueEnd - other.ValueStart : 0)) longest = field;
        return longest is { } found ? new(fields, found.Name, SceneSyntax.ItemsAt(text, found.ValueStart)) : new(fields, null, null);
    }

    /// <summary>All of it stands so much further on.</summary>
    public void Move(int by) => (Fields, Inside) = (Moved(Fields, by), Inside is null ? null : Moved(Inside, by));

    private static SceneItems Moved(SceneItems items, int by) => new(items.IsList, items.Open + by, items.Close + by, [.. items.All.Select(item => item.Moved(by))]);

    /// <summary>Follows a change of the text.</summary>
    /// <param name="pieces">From the start of the text to its end.</param>
    /// <returns>What is another now; null when the text has to be gone over again.</returns>
    public SceneEntityChange? Follow(ReadOnlySpan<byte> before, ReadOnlySpan<byte> now, List<TextPiece> pieces)
    {
        if (Inside is { } inside && pieces[0].Place >= inside.Open && pieces[^1].End <= inside.Close)
        {
            if (Follow(inside, before, now, pieces) is not { } followed) return null;
            Inside = followed.Items;
            Fields = Grown(Fields, inside, followed.Items.Close - inside.Close);
            return new(InsideName, ObjectOf(before, inside, followed.Changed), ObjectOf(now, followed.Items, followed.Changed), followed.AreOthers ? [.. followed.Items.All.Select(item => item.Name)] : null);
        }
        if (pieces[0].Place < Fields.Open || pieces[^1].End > Fields.Close || Follow(Fields, before, now, pieces) is not { } outer) return null;
        var was = Fields;
        Fields = outer.Items;
        if (InsideName is { } name)
        {
            if (outer.Changed.Contains(name)) return null;
            var by = Fields.All[Fields.IndexOf(name)].ValueStart - was.All[was.IndexOf(name)].ValueStart;
            if (by != 0) Inside = Moved(Inside!, by);
        }
        // An instance is followed otherwise than an entity of the scene's own, so it has to be seen in both.
        List<string> told = [.. outer.Changed, .. outer.Changed.Contains(SceneSyntax.Instance) ? (ReadOnlySpan<string>)[] : [SceneSyntax.Instance]];
        return new(null, ObjectOf(before, was, told), ObjectOf(now, Fields, told), null);
    }

    /// <summary>The object's items after what stands inside one of them grew.</summary>
    private static SceneItems Grown(SceneItems items, SceneItems grown, int longer) => longer == 0 ? items : items with
    {
        Close = items.Close + longer,
        All = [.. items.All.Select(item => item.ValueEnd < grown.Open ? item : item.ValueStart < grown.Open ? item with { ValueEnd = item.ValueEnd + longer } : item.Moved(longer))],
    };

    private static byte[] ObjectOf(ReadOnlySpan<byte> text, SceneItems items, IReadOnlyCollection<string> names)
    {
        var wanted = names.ToHashSet();
        var all = new List<byte> { (byte)'{' };
        foreach (var item in items.All)
        {
            if (!wanted.Contains(item.Name)) continue;
            if (all.Count > 1) all.Add((byte)',');
            all.AddRange(text[item.Start..item.KeyEnd]);
            all.Add((byte)':');
            all.AddRange(text[item.ValueStart..item.ValueEnd]);
        }
        all.Add((byte)'}');
        return [.. all];
    }

    /// <summary>Reads the items about each piece again, from the one before to the one behind, and moves the others.</summary>
    private static Followed? Follow(SceneItems items, ReadOnlySpan<byte> before, ReadOnlySpan<byte> now, List<TextPiece> pieces)
    {
        var all = new List<SceneItem>(items.All.Count);
        var changed = new List<string>();
        var (longer, kept, areOthers) = (0, 0, false);
        for (var at = 0; at < pieces.Count;)
        {
            var first = FirstEndingAt(items.All, kept, pieces[at].Place);
            var (last, by) = (first - 1, 0);
            // Pieces that touch the same item, or the gap beside it, are read as one.
            do
            {
                while (last + 1 < items.All.Count && items.All[last + 1].Start <= pieces[at].End) last++;
                by += pieces[at].Longer;
                at++;
            }
            while (at < pieces.Count && pieces[at].Place <= items.StartOf(last + 1));
            for (; kept < first; kept++) all.Add(items.All[kept].Moved(longer));
            kept = last + 1;

            var (start, end) = (items.EndBefore(first), items.StartOf(kept));
            byte[] read = [(byte)'{', .. first > 0 ? Stub : [], .. now[(start + longer)..(end + longer + by)], .. kept < items.All.Count ? Stub : [], (byte)'}'];
            if (ItemsOf(read) is not { } found) return null;
            var (from, to) = (first > 0 ? 1 : 0, found.All.Count - (kept < items.All.Count ? 1 : 0));
            if (to < from || first > 0 && found.All[0] is not { Start: 1, Name: "" } || kept < items.All.Count && found.All[^1].ValueEnd != read.Length - 1) return null;
            var moved = start + longer - 1 - (first > 0 ? Stub.Length : 0);
            var isSame = to - from == kept - first;
            for (var index = from; index < to; index++)
            {
                var item = found.All[index].Moved(moved);
                all.Add(item);
                var old = first + index - from;
                if (isSame && items.All[old].Name == item.Name && before[items.All[old].ValueStart..items.All[old].ValueEnd].SequenceEqual(now[item.ValueStart..item.ValueEnd])) continue;
                isSame = isSame && items.All[old].Name == item.Name;
                changed.Add(item.Name);
            }
            if (!isSame)
            {
                areOthers = true;
                for (var old = first; old < kept; old++) changed.Add(items.All[old].Name);
            }
            longer += by;
        }
        for (; kept < items.All.Count; kept++) all.Add(items.All[kept].Moved(longer));
        return new(new(false, items.Open, items.Close + longer, all), changed, areOthers);
    }

    private static SceneItems? ItemsOf(byte[] text)
    {
        try { return SceneSyntax.ItemsAt(text, 0) is { } items && items.Close == text.Length - 1 ? items : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>The first item that ends at a place or behind it.</summary>
    private static int FirstEndingAt(List<SceneItem> items, int from, int place)
    {
        var end = items.Count;
        while (from < end)
        {
            var middle = (from + end) / 2;
            if (items[middle].ValueEnd < place) from = middle + 1;
            else end = middle;
        }
        return from;
    }
}
