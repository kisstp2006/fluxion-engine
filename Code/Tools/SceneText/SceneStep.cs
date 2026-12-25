// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>Whether a step came from an edit, or takes one back or does it again.</summary>
public enum SceneStepKind { Edit, Undo, Redo }

/// <summary>A change inside one entity's text: at a place in it, the bytes that stood there and those that do now.</summary>
public readonly record struct SceneTextCut(Guid Entity, int Place, ReadOnlyMemory<byte> Before, ReadOnlyMemory<byte> After)
{
    /// <summary>What differs between two texts of an entity; null when nothing does.</summary>
    internal static SceneTextCut? Between(Guid entity, ReadOnlyMemory<byte> before, ReadOnlyMemory<byte> after)
    {
        var start = before.Span.CommonPrefixLength(after.Span);
        if (start == before.Length && start == after.Length) return null;
        var (endBefore, endAfter) = (before.Length, after.Length);
        const int Block = 4096;
        while (endBefore - Block >= start && endAfter - Block >= start && before.Span[(endBefore - Block)..endBefore].SequenceEqual(after.Span[(endAfter - Block)..endAfter])) (endBefore, endAfter) = (endBefore - Block, endAfter - Block);
        while (endBefore > start && endAfter > start && before.Span[endBefore - 1] == after.Span[endAfter - 1]) (endBefore, endAfter) = (endBefore - 1, endAfter - 1);
        // Copies, as a part of an entity's old text would hold all of it.
        return new(entity, start, before[start..endBefore].ToArray(), after[start..endAfter].ToArray());
    }

    internal TextPiece Piece => new(Place, Before.Length, After);
}

/// <summary>An entity put into the list, taken out of it or moved in it: its places before and after, -1 for none.</summary>
public readonly record struct SceneListCut(SceneEntity Entity, int From, int To);

/// <summary>What one edit did to a scene, by which it is taken back and done again to the byte.</summary>
public sealed class SceneStep
{
    /// <summary>About what a cut takes in memory beside its bytes.</summary>
    private const int CutSize = 80;

    internal SceneStep(SceneStepKind kind, string name, IReadOnlyList<SceneTextCut> texts, IReadOnlyList<SceneListCut> lists, object? edit = null)
    {
        Edit = edit ?? new object();
        (Kind, Name, Texts, Lists) = (kind, name, texts, lists);
        HeldBytes = (texts.Count + lists.Count) * CutSize + texts.Sum(cut => (long)cut.Before.Length + cut.After.Length) + lists.Sum(cut => (long)cut.Entity.Text.Length);
    }

    public SceneStepKind Kind { get; }
    /// <summary>Stands for the edit it came from: the same for the edit, for each taking back of it and for each doing again.</summary>
    public object Edit { get; }
    /// <summary>What the edit was called, for the undo menu.</summary>
    public string Name { get; }
    /// <summary>The entities whose text changed. One whose neighbour came or went may be among them for its comma alone,
    /// and what stands before and after the list of entities goes by <see cref="Guid.Empty"/> and <see cref="Guid.AllBitsSet"/>.
    /// Several cuts of one entity are done one after the other: each is at its place in the text the ones before it left.</summary>
    public IReadOnlyList<SceneTextCut> Texts { get; }
    public IReadOnlyList<SceneListCut> Lists { get; }
    public long HeldBytes { get; }

    internal SceneStep Reversed(SceneStepKind kind) => new(kind, Name,
        [.. Texts.Reverse().Select(cut => cut with { Before = cut.After, After = cut.Before })],
        [.. Lists.Select(cut => cut with { From = cut.To, To = cut.From })], Edit);

    /// <summary>Takes out what goes, from the last place to the first, and puts in what comes, from the first to the last:
    /// so each place is right when it is used.</summary>
    internal void ApplyLists(SceneFile file)
    {
        foreach (var cut in Lists.Where(cut => cut.From >= 0).OrderByDescending(cut => cut.From)) file.TakeOut(cut.From);
        foreach (var cut in Lists.Where(cut => cut.To >= 0).OrderBy(cut => cut.To)) file.PutIn(cut.To, cut.Entity);
    }

    internal void ApplyTexts(SceneFile file)
    {
        for (var at = 0; at < Texts.Count;)
        {
            var entity = Texts[at].Entity;
            var pieces = new List<TextPiece>();
            for (; at < Texts.Count && Texts[at].Entity == entity; at++) pieces.Add(Texts[at].Piece);
            file.Piece(entity).Change(pieces);
        }
    }
}
