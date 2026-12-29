// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>An open edit of a scene. What it does is in the file at once, and is one step to undo when it is committed. An
/// edit that is cancelled, or let go without a commit, leaves the file as it was.</summary>
public sealed partial class SceneEdit : IDisposable
{
    private static ReadOnlySpan<byte> EmptyList => "[]"u8;

    private readonly SceneFile _file;
    private readonly SceneRewriter _rewriter;
    /// <summary>The first text of everything this edit wrote to.</summary>
    private readonly Dictionary<SceneEntity, ReadOnlyMemory<byte>> _textBefore = [];
    /// <summary>What was changed in each that this edit wrote to once, which then need not be looked for.</summary>
    private readonly Dictionary<SceneEntity, IReadOnlyList<SceneTextCut>> _cutsOf = [];
    private readonly HashSet<SceneEntity> _moved = [];
    /// <summary>The entities as they stood; null while none came, went or moved.</summary>
    private SceneEntity[]? _listBefore;
    /// <summary>The UUIDs that are written in more than one entity, or that none may have: they are no keys, and still taken.</summary>
    private HashSet<Guid>? _writtenTwice;
    private readonly List<Dictionary<Guid, Guid>> _calledNow = [];
    private bool _isOver;

    internal SceneEdit(SceneFile file, string name)
    {
        (_file, Name) = (file, name);
        _rewriter = new(file.NewLine);
    }

    public string Name { get; }

    /// <summary>For each <see cref="Copy"/>, <see cref="Add"/>, <see cref="Renew"/> and <see cref="MakePrefab"/> of this edit what things are called by now, by what those were called that they are of:
    /// in the scene, in the text that was added, or before they went into the file. What another file says of the first can so be said of the others.</summary>
    public IReadOnlyList<IReadOnlyDictionary<Guid, Guid>> CalledNow => _calledNow;

    /// <summary>Gives a value at a path such as <c>SpotLight3D/intensity</c>. A component or field that is not there is
    /// added, and <c>scripts/2</c> where there are two adds a third.</summary>
    /// <exception cref="ArgumentException">The entity, the path or the JSON is wrong; nothing is changed.</exception>
    public void Set(Guid entity, string path, string json)
    {
        var target = Target(entity, path);
        var value = SceneRewriter.ValueOf(json);
        if (PieceOf(target, path, part => _rewriter.Set(part, 0, path, value)) is { } piece) Rewrite(target, piece);
        else Rewrite(target, _rewriter.Set(target.Text.ToArray(), target.Start, path, value));
    }

    /// <summary>Gives several fields of the object at a path at once, and takes away those whose value is null: the same as one
    /// after the other, but the entity's text is gone over once, as the chunks of a large tile map need it. An object that is
    /// left with nothing goes too.</summary>
    /// <param name="path">As <c>cells</c>. It is made where it is not there.</param>
    public void SetWithin(Guid entity, string path, IReadOnlyList<KeyValuePair<string, string?>> values)
    {
        var target = Target(entity, path);
        List<KeyValuePair<string, byte[]?>> written = [.. values.Select(value => new KeyValuePair<string, byte[]?>(value.Key, value.Value is { } json ? SceneRewriter.ValueOf(json) : null))];
        if (target.Index is { Inside: { } inside } index && index.InsideName == path && _rewriter.PiecesWithin(target.Text.Span, inside, written) is { } pieces) Rewrite(target, pieces);
        else Rewrite(target, _rewriter.SetWithin(target.Text.ToArray(), target.Start, path, written));
    }

    /// <summary>Takes away a component, a field or an item of a list; nothing when it is not there.</summary>
    public void Remove(Guid entity, string path)
    {
        var target = Target(entity, path);
        if (path.Contains('/') && PieceOf(target, path, part => SceneRewriter.Remove(part, 0, path)) is { } piece) Rewrite(target, piece);
        else Rewrite(target, SceneRewriter.Remove(target.Text.ToArray(), target.Start, path));
    }

    /// <summary>Puts an item of a list, as <c>scripts</c>, to another place in it with the comments about it. The other items keep every
    /// byte.</summary>
    /// <param name="to">Its place afterwards.</param>
    /// <exception cref="ArgumentException">There is no such list or item; nothing is changed.</exception>
    public void MoveItem(Guid entity, string path, int from, int to)
    {
        var target = Target(entity, path);
        if (PieceOf(target, path, part => _rewriter.MoveItem(part, 0, path, from, to)) is { } piece) Rewrite(target, piece);
        else Rewrite(target, _rewriter.MoveItem(target.Text.ToArray(), target.Start, path, from, to));
    }

    /// <summary>Gives a field or a component another key, in its place and with its value as it is; nothing when it is not
    /// there.</summary>
    /// <param name="path">As <c>scripts/0/Health</c>.</param>
    /// <param name="newKey">As <c>Life</c>.</param>
    /// <exception cref="ArgumentException">There is a field of the new key already, or it is an item of a list; nothing is changed.</exception>
    public void RenameKey(Guid entity, string path, string newKey)
    {
        var target = Target(entity, path);
        if (!path.Contains('/') && newKey is SceneSyntax.Uuid or SceneSyntax.Parent) throw new ArgumentException($"{newKey} is what the scene knows an entity by, and no name for {path}");
        if (path.Contains('/') && PieceOf(target, path, part => SceneRewriter.RenameKey(part, 0, path, newKey)) is { } piece) Rewrite(target, piece);
        else Rewrite(target, SceneRewriter.RenameKey(target.Text.ToArray(), target.Start, path, newKey));
    }

    /// <summary>Adds an entity from its JSON, or a list of them, such as a copied branch. Those that hang from nothing in
    /// the list hang from <paramref name="parent"/>, behind its child <paramref name="after"/>, or first when that is
    /// null. A UUID that is missing or taken is made anew, and what the added ones say of each other follows.</summary>
    /// <param name="partOf">What a part of an instance is called in another instance of the same file: given the two instances'
    /// UUIDs and the part's, as only that file knows it; null for a UUID that is none. A copied instance's changes follow by it.</param>
    /// <returns>The keys of the added entities, in the order they were given.</returns>
    public IReadOnlyList<Guid> Add(string json, Guid? parent, Guid? after, Func<Guid, Guid, Guid, Guid?>? partOf = null)
    {
        ThrowIfOver();
        CheckPlace(parent, after);
        var text = SceneRewriter.ValueOf(json);
        var bodies = text[0] == '[' ? SceneSyntax.ItemsAt(text, 0)!.All.Select(item => text[item.ValueStart..item.ValueEnd]).ToArray() : [text];
        if (bodies.Any(body => body[0] != '{')) throw new ArgumentException("an entity is an object, and what is added is not");

        // Also the made-up keys, as people write UUIDs that look like them. What is added in this edit goes by its own UUID.
        _writtenTwice ??= [.. _file.Entities.Where(entity => entity.Uuid != entity.Key).Select(entity => entity.Uuid).OfType<Guid>()];
        var taken = new HashSet<Guid>();
        var newUuids = new Dictionary<Guid, Guid>();
        var added = new Dictionary<Guid, SceneEntity>();
        foreach (var body in bodies)
        {
            var written = new SceneEntity(Guid.Empty, body).Uuid;
            var isFree = written is { } own && _file.HolderOf(own) is null && !_file.HasKey(own) && !_writtenTwice.Contains(own) && taken.Add(own);
            var key = isFree ? written!.Value : Guid.NewGuid();
            if (written is { } uuid) newUuids.TryAdd(uuid, key);
            added.Add(key, new(key, isFree ? body : _rewriter.Set(body, 0, SceneSyntax.Uuid, Quoted(key))));
        }
        var instances = partOf is null ? [] : newUuids.Where(each => added[each.Value].Instance is not null).ToList();
        if (newUuids.Count > 0) _calledNow.Add(newUuids);
        // They come one behind the other, which keeps their order below each parent.
        var place = PlaceBehind(parent, after);
        foreach (var entity in added.Values)
        {
            var hangsFromAdded = entity.Parent is { } above && NewOf(above) is { } now && now != entity.Key;
            entity.Text = WithReferences(entity, uuid => NewOf(uuid) is { } changed && changed != uuid ? Quoted(changed) : null);
            if (!hangsFromAdded) entity.Text = WithParent(entity, parent);
            PutIn(place++, entity);
        }
        return [.. added.Keys];

        Guid? NewOf(Guid uuid)
        {
            if (newUuids.TryGetValue(uuid, out var changed)) return changed;
            foreach (var (from, to) in instances)
                if (partOf!(from, to, uuid) is { } part) return part;
            return null;
        }
    }

    /// <summary>Deletes an entity with all that hangs from it, and sets to <c>null</c> every value that is one of their
    /// UUIDs. What hangs from an entity inside a deleted instance is not found, as only the instance's own file knows it.</summary>
    public void Delete(Guid entity) => Delete([entity]);

    /// <summary>The same for many, which goes over the scene once and not for each of them. One may hang from another.</summary>
    public void Delete(IReadOnlyCollection<Guid> entities)
    {
        SceneEntity[] first = [.. entities.Select(Target)];
        // A UUID two entities have still names the one that stays.
        var owners = _file.Entities.Where(each => each.Uuid is not null).GroupBy(each => each.Uuid!.Value).ToDictionary(group => group.Key, group => group.Count());
        var children = _file.Entities.ToLookup(each => _file.ParentOf(each)?.Uuid);
        var (deleted, gone) = (first.ToHashSet(), new HashSet<Guid>());
        var waiting = new Queue<SceneEntity>(deleted);
        while (waiting.TryDequeue(out var next))
        {
            if (next.Uuid is not { } uuid || --owners[uuid] > 0) continue;
            gone.Add(uuid);
            foreach (var child in children[uuid])
                if (deleted.Add(child)) waiting.Enqueue(child);
        }
        foreach (var each in _file.Entities)
            if (!deleted.Contains(each)) AddPartsNamedBy(each);
        for (var index = _file.Entities.Count - 1; index >= 0; index--)
            if (deleted.Contains(_file.Entities[index])) TakeOut(index);
        foreach (var each in _file.Entities)
            if (each.Names(gone) || each.Parent is { } parent && gone.Contains(parent)) Rewrite(each, WithReferences(each, uuid => gone.Contains(uuid) ? "null"u8.ToArray() : null));

        // The parts of an instance go with it. They are known by it, and so while it is there.
        void AddPartsNamedBy(SceneEntity entity) => entity.Names(uuid =>
        {
            if (!_file.HasKey(uuid) && _file.InstanceAround?.Invoke(uuid) is { } instance && gone.Contains(instance)) gone.Add(uuid);
            return false;
        });
    }

    /// <summary>Hangs an entity from another, or from nothing, behind its child <paramref name="after"/>, or first when
    /// that is null. The parent may be inside an instance, and so not in this file.</summary>
    public void Move(Guid entity, Guid? parent, Guid? after)
    {
        var target = Target(entity);
        CheckPlace(parent, after);
        if (after == entity) throw new ArgumentException($"{_file.PathOf(target)} cannot stand behind itself");
        var met = new HashSet<SceneEntity>();
        for (var holder = parent is { } key ? _file.HolderOf(key) : null; holder is not null && met.Add(holder); holder = _file.ParentOf(holder))
            if (holder == target) throw new ArgumentException($"{_file.PathOf(target)} cannot hang from itself or from what hangs from it");
        Rewrite(target, WithParent(target, parent));
        // Its place in the list only says which child comes before which, so it moves only when that is wrong.
        if (IsBehind(target, after)) return;
        var (above, behind) = TakeOut(_file.IndexOf(target));
        _moved.Add(target);
        PutIn(PlaceBehind(parent, after), target, above, behind);
    }

    /// <summary>Makes the whole text that of another version of the scene, to the byte, as when an older one is brought back. What both have
    /// is the same entity still.</summary>
    public void TakeOver(SceneFile version)
    {
        ThrowIfOver();
        _writtenTwice = null;
        _listBefore ??= [.. _file.Entities];
        var here = _file.Entities.ToDictionary(entity => entity.Key);
        for (var index = _file.Entities.Count - 1; index >= 0; index--) _file.TakeOut(index);
        foreach (var theirs in version.Entities)
        {
            if (here.TryGetValue(theirs.Key, out var entity))
            {
                Rewrite(entity, theirs.Text);
                _moved.Add(entity);
            }
            else entity = new(theirs.Key, theirs.Text);
            _file.PutIn(_file.Entities.Count, entity);
        }
        Rewrite(_file.Head, version.Head.Text);
        Rewrite(_file.End, version.End.Text);
    }

    /// <summary>Ends the edit. Gives the step it left, or null when it changed nothing.</summary>
    public SceneStep? Commit()
    {
        ThrowIfOver();
        var lists = ListCuts();
        var came = lists.Where(cut => cut.From < 0).Select(cut => cut.Entity).ToHashSet();
        var went = lists.Where(cut => cut.To < 0).Select(cut => cut.Entity).ToHashSet();
        var texts = new List<SceneTextCut>();
        foreach (var (entity, before) in _textBefore)
        {
            // An undo puts an entity back as it was, and a redo as it came. One that came and went in this edit is nowhere.
            if (went.Contains(entity)) entity.Text = before;
            else if (came.Contains(entity) || !_file.Holds(entity)) continue;
            else if (_cutsOf.TryGetValue(entity, out var known)) texts.AddRange(known);
            else if (SceneTextCut.Between(entity.Key, before, entity.Text) is { } cut) texts.Add(cut);
        }
        _isOver = true;
        var step = texts.Count + lists.Count == 0 ? null : new SceneStep(SceneStepKind.Edit, Name, texts, lists);
        _file.EndEdit(step);
        return step;
    }

    /// <summary>Puts everything back as it was before the edit.</summary>
    public void Cancel()
    {
        ThrowIfOver();
        if (_listBefore is not null)
        {
            for (var index = _file.Entities.Count - 1; index >= 0; index--) _file.TakeOut(index);
            foreach (var entity in _listBefore) _file.PutIn(_file.Entities.Count, entity);
        }
        foreach (var (entity, before) in _textBefore) entity.Text = before;
        _isOver = true;
        _file.EndEdit(null);
    }

    public void Dispose()
    {
        if (!_isOver) Cancel();
    }

    private void ThrowIfOver()
    {
        if (_isOver) throw new InvalidOperationException($"the edit \"{Name}\" is over");
    }

    private SceneEntity Target(Guid entity)
    {
        ThrowIfOver();
        return _file.Find(entity) ?? throw new ArgumentException($"{_file.Name} has no entity {entity}");
    }

    private SceneEntity Target(Guid entity, string path)
    {
        if (path is SceneSyntax.Uuid) throw new ArgumentException("an entity's UUID is what the rest of the scene knows it by, and stays");
        if (path is SceneSyntax.Parent) throw new ArgumentException("an entity gets another parent by being moved");
        return Target(entity);
    }

    private void CheckPlace(Guid? parent, Guid? after)
    {
        if (parent is { } above && _file.Find(above) is { } found && found.Uuid != above)
            throw new ArgumentException($"nothing can hang from {_file.PathOf(found)}, as it has no UUID of its own");
        if (after is { } before && Target(before).Parent != parent)
            throw new ArgumentException($"{_file.PathOf(Target(before))} hangs from something else");
    }

    private void Rewrite(SceneEntity entity, ReadOnlyMemory<byte> text)
    {
        if (text.Equals(entity.Text)) return;
        // Of a long text what is known is kept.
        if (entity.Index is not null)
        {
            Rewrite(entity, SceneTextCut.Between(entity.Key, entity.Text, text) is { } cut ? [cut.Piece] : []);
            return;
        }
        _textBefore.TryAdd(entity, entity.Text);
        _cutsOf.Remove(entity);
        entity.Text = text;
    }

    /// <param name="pieces">In the text as it is, from its start to its end.</param>
    private void Rewrite(SceneEntity entity, List<TextPiece> pieces)
    {
        if (pieces.Count == 0) return;
        var cuts = TextPiece.CutsOf(entity.Key, entity.Text, TextPiece.InTurn(pieces)).ToList();
        if (_textBefore.TryAdd(entity, entity.Text)) _cutsOf[entity] = cuts;
        else _cutsOf.Remove(entity);
        entity.Change([.. cuts.Select(cut => cut.Piece)]);
    }

    /// <summary>What a change of a value inside one key of a long entity does to its text, found from that key alone; null for a
    /// short entity, a key that is not there, and one that has no line of its own to show how far in it stands.</summary>
    /// <param name="change">Changes an object that has the key.</param>
    private static List<TextPiece>? PieceOf(SceneEntity entity, string path, Func<byte[], byte[]> change)
    {
        if (entity.Index is not { Fields: var fields } || fields.IndexOf(SceneSyntax.Split(path)[0]) is not (>= 0 and var index)) return null;
        var (start, item) = (fields.EndBefore(index), fields.All[index]);
        var text = entity.Text.Span;
        if (!SceneGaps.HasLineBreak(text[start..item.Start])) return null;
        byte[] opening = index > 0 ? [.. "{"u8, .. SceneIndex.Stub] : [.. "{"u8];
        byte[] part = [.. opening, .. text[start..item.ValueEnd], (byte)'}'];
        return SceneTextCut.Between(entity.Key, part, change(part)) is { } cut ? [cut.Piece with { Place = cut.Place - opening.Length + start }] : [];
    }

    private ReadOnlyMemory<byte> WithParent(SceneEntity entity, Guid? parent)
    {
        if (entity.Parent == parent) return entity.Text;
        var text = entity.Text.ToArray();
        return parent is { } above ? _rewriter.Set(text, entity.Start, SceneSyntax.Parent, Quoted(above)) : SceneRewriter.Remove(text, entity.Start, SceneSyntax.Parent);
    }

    /// <summary>The entity's text with each value that is a UUID put through <paramref name="change"/>, which gives null to
    /// leave it. Its own UUID stays.</summary>
    private static ReadOnlyMemory<byte> WithReferences(SceneEntity entity, Func<Guid, byte[]?> change)
    {
        var text = entity.Text;
        var changed = new List<byte>();
        var (copied, depth) = (0, 0);
        var isOwn = false;
        var json = new Utf8JsonReader(text.Span[entity.Start..], SceneSyntax.Reading);
        while (json.Read())
        {
            depth = json.CurrentDepth;
            if (json.TokenType == JsonTokenType.PropertyName) isOwn = depth == 1 && SceneSyntax.IsText(ref json, SceneSyntax.Uuid);
            else if (!isOwn && SceneSyntax.UuidOf(ref json) is { } uuid && change(uuid) is { } other)
            {
                var (start, end) = SceneSyntax.SkipValue(ref json);
                changed.AddRange(text.Span[copied..(entity.Start + start)]);
                changed.AddRange(other);
                copied = entity.Start + end;
            }
        }
        if (copied == 0) return text;
        changed.AddRange(text.Span[copied..]);
        return changed.ToArray();
    }

    private static byte[] Quoted(Guid uuid) => Encoding.UTF8.GetBytes($"\"{uuid}\"");

    /// <summary>Whether an entity is the next child behind a sibling, or the first where that is null.</summary>
    private bool IsBehind(SceneEntity entity, Guid? after)
    {
        for (var place = after is { } sibling ? _file.IndexOf(_file.Find(sibling)!) + 1 : 0; place < _file.Entities.Count; place++)
            if (_file.Entities[place].Parent == entity.Parent) return _file.Entities[place] == entity;
        return false;
    }

    /// <summary>The place in the list behind a sibling and what hangs from it, or before the first sibling when
    /// <paramref name="after"/> is null, or behind the parent when there is none.</summary>
    private int PlaceBehind(Guid? parent, Guid? after)
    {
        var entities = _file.Entities;
        if (after is { } sibling)
        {
            var place = _file.IndexOf(_file.Find(sibling)!) + 1;
            while (place < entities.Count && HangsFrom(entities[place], sibling)) place++;
            return place;
        }
        for (var place = 0; place < entities.Count; place++)
            if (entities[place].Parent == parent) return place;
        return parent is { } above && _file.Find(above) is { } found ? _file.IndexOf(found) + 1 : entities.Count;
    }

    private bool HangsFrom(SceneEntity entity, Guid above)
    {
        var met = new HashSet<SceneEntity>();
        for (var at = entity; at is not null && met.Add(at); at = _file.ParentOf(at))
            if (at.Parent == above) return true;
        return false;
    }

    /// <summary>Takes an entity out of the list, and gives the comments about it, which go with it.</summary>
    private (byte[] Above, byte[] Behind) TakeOut(int index)
    {
        _listBefore ??= [.. _file.Entities];
        var (entity, hasNext) = (_file.Entities[index], index + 1 < _file.Entities.Count);
        var next = hasNext ? _file.Entities[index + 1] : _file.End;
        var notes = (SceneGaps.NotesAbove(entity.Gap), SceneGaps.NotesBehind(next.Gap));
        Rewrite(next, (byte[])[.. SceneGaps.WithoutItem(entity.Gap, next.Gap, index > 0, hasNext), .. next.Body]);
        _file.TakeOut(index);
        return notes;
    }

    private void PutIn(int index, SceneEntity entity, byte[]? above = null, byte[]? behind = null)
    {
        if (!_file.HasList) WriteList();
        _listBefore ??= [.. _file.Entities];
        var (entities, hasNext) = (_file.Entities, index < _file.Entities.Count);
        var next = hasNext ? entities[index] : _file.End;
        var gap = next.Gap.ToArray();
        byte[] separator;
        if (entities.Count == 0)
        {
            (separator, var closing) = FirstSeparator();
            if (gap.Length == 0 || SceneGaps.HasLineBreak(separator) && !SceneGaps.HasLineBreak(gap)) gap = [.. gap, .. closing];
        }
        // The first entity may stand on the line of the bracket, so where there is another, that one shows the way.
        else separator = SceneGaps.SeparatorOf((index > 1 || !hasNext ? entities[index - 1] : next).Gap);
        Rewrite(entity, Between(entity, gap, separator, index > 0, next, hasNext, above, behind));
        _file.PutIn(index, entity);
    }

    /// <summary>The text of an entity that comes before <paramref name="next"/>, whose own gap is made to fit it.</summary>
    /// <param name="gap">What stands between those it comes between.</param>
    /// <param name="separator">What is to set it apart from the one before.</param>
    private byte[] Between(SceneEntity entity, byte[] gap, byte[] separator, bool hasPrevious, SceneEntity next, bool hasNext, byte[]? above = null, byte[]? behind = null)
    {
        // A comment ends with its line, so where there is one the entity comes on a line of its own.
        if ((above?.Length > 0 || behind?.Length > 0 || SceneGaps.NotesBehind(gap).Length > 0) && !SceneGaps.HasLineBreak(separator)) separator = LineSeparator(entity);
        var (before, after) = SceneGaps.ForNewItem(gap, separator, hasPrevious, hasNext, behind);
        if (!next.Gap.SequenceEqual(after)) Rewrite(next, (byte[])[.. after, .. next.Body]);
        byte[] body = [.. above ?? [], .. entity.Body];
        if (!SceneGaps.SeparatorOf(entity.Gap).AsSpan().SequenceEqual(separator)) body = _rewriter.Fit(body, SceneGaps.IndentOf(separator));
        return [.. before, .. body];
    }

    /// <summary>A line break and the indent that this entity had, or else the first of the list that is on a line of its own.</summary>
    private byte[] LineSeparator(SceneEntity entity) =>
        _file.Entities.Prepend(entity).Select(each => SceneGaps.SeparatorOf(each.Gap)).FirstOrDefault(separator => SceneGaps.HasLineBreak(separator)) ?? Encoding.UTF8.GetBytes(_file.NewLine);

    /// <summary>What sets the first entity of an empty list apart from the bracket, and the bracket behind it: a level
    /// deeper than the list is written.</summary>
    private (byte[] Separator, byte[] Closing) FirstSeparator()
    {
        var head = _file.Head.Text.Span;
        if (!head.Contains((byte)'\n')) return ([(byte)' '], [(byte)' ']);
        var newLine = Encoding.UTF8.GetBytes(_file.NewLine);
        var indent = SceneRewriter.IndentAt(head, head.Length);
        return ([.. newLine, .. indent, .. indent.IsEmpty ? "  "u8 : indent], [.. newLine, .. indent]);
    }

    /// <summary>Writes the empty list a scene lacks.</summary>
    private void WriteList()
    {
        byte[] whole = [.. _file.Head.Text.Span, .. _file.End.Text.Span];
        var start = _file.ObjectStart;
        whole = _rewriter.Set(whole, start, SceneSyntax.Entities, EmptyList.ToArray());
        SceneSyntax.TryFind(whole, start, [SceneSyntax.Entities], out var list);
        Rewrite(_file.Head, whole.AsMemory(..(list.ValueStart + 1)));
        Rewrite(_file.End, whole.AsMemory((list.ValueStart + 1)..));
    }

    /// <summary>What came, went and moved in the list of entities.</summary>
    private List<SceneListCut> ListCuts()
    {
        if (_listBefore is null) return [];
        // What stands as it did at the start and at the end of the list, which is most of it, is not looked at closely.
        var (list, start, end) = (_file.Entities, 0, 0);
        var shorter = Math.Min(list.Count, _listBefore.Length);
        while (start < shorter && list[start] == _listBefore[start]) start++;
        while (end < shorter - start && list[list.Count - 1 - end] == _listBefore[_listBefore.Length - 1 - end]) end++;
        var (now, before) = (Places(list, start, list.Count - end), Places(_listBefore, start, _listBefore.Length - end));
        var hasMoved = !before.Keys.Where(now.ContainsKey).SequenceEqual(now.Keys.Where(before.ContainsKey));
        var cuts = new List<SceneListCut>();
        foreach (var (entity, from) in before)
            if (!now.TryGetValue(entity, out var to)) cuts.Add(new(entity, from, -1));
            else if (hasMoved && _moved.Contains(entity)) cuts.Add(new(entity, from, to));
        foreach (var (entity, to) in now)
            if (!before.ContainsKey(entity)) cuts.Add(new(entity, -1, to));
        return cuts;

        static OrderedDictionary<SceneEntity, int> Places(IReadOnlyList<SceneEntity> list, int from, int to)
        {
            var places = new OrderedDictionary<SceneEntity, int>();
            for (; from < to; from++) places.Add(list[from], from);
            return places;
        }
    }
}
