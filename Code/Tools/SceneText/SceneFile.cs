// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A scene file held as its text: what stands before its list of entities, the text of each entity, and what
/// stands after. What no edit touches is given back byte for byte, comments and unknown fields with it. One thread at a
/// time may use it.</summary>
public sealed class SceneFile
{
    /// <summary>What stands before and after the list of entities is held as two more entities, under keys no entity has.</summary>
    internal static readonly Guid HeadKey = Guid.Empty, EndKey = Guid.AllBitsSet;

    private readonly List<SceneEntity> _entities = [];
    private readonly Dictionary<Guid, SceneEntity> _byKey = [];
    private SceneEdit? _open;

    private SceneFile(byte[] text, string name)
    {
        Name = name;
        History = new(this);
        DiskHash = SHA256.HashData(text);
        NewLine = SceneSyntax.NewLineOf(text);
        var start = SceneSyntax.StartOf(text);
        (Head, End) = Split(text, start);
        _byKey[HeadKey] = Head;
        _byKey[EndKey] = End;
        // A long text is gone over now, when it is read, rather than at the first change.
        foreach (var entity in _entities) _ = entity.Index;
    }

    /// <summary>The path it was opened from, or the name it was given.</summary>
    public string Name { get; private set; }
    public IReadOnlyList<SceneEntity> Entities => _entities;
    public SceneHistory History { get; }
    /// <summary>Raised when a step is done, undone or redone, with what was done to the text.</summary>
    public event Action<SceneStep>? Changed;

    /// <summary>Raised before <see cref="Changed"/>, for the journal: a step is on the disk before anybody who hears of it
    /// may throw, or edit on.</summary>
    internal event Action<SceneStep>? Journaling;
    internal event Action<string>? Moving;

    /// <summary>Its file is at another path now, or is called otherwise: it goes on there, with its history, and work that is lost is found there.</summary>
    public void MovedTo(string path)
    {
        Name = path;
        Moving?.Invoke(path);
    }

    internal SceneEntity Head { get; }
    internal SceneEntity End { get; }
    /// <summary>Where the scene's object starts in <see cref="Head"/>.</summary>
    internal int ObjectStart => ObjectStartIn(Head.Text.Span);

    private static int ObjectStartIn(ReadOnlySpan<byte> text) => SceneSyntax.StartOf(text) is var start ? start + SceneGaps.LengthOf(text[start..]) : 0;
    internal string NewLine { get; }
    /// <summary>The hash of the file as it was last read or saved: another program's change is seen by it.</summary>
    internal byte[] DiskHash { get; set; }
    /// <summary>False for a scene that is written without a list of entities yet.</summary>
    internal bool HasList => Head.Text.Span[^1] == '[';

    /// <exception cref="SceneTextException">It is no scene, or its text is broken.</exception>
    public static SceneFile Open(string path) => new(File.ReadAllBytes(path), path);

    /// <summary>Reads a scene from its bytes, which it keeps.</summary>
    public static SceneFile Read(byte[] text, string name) => new(text, name);

    /// <summary>All of the text in its pieces, none of which is ever written to again.</summary>
    internal IReadOnlyList<ReadOnlyMemory<byte>> Pieces => [Head.Text, .. _entities.Select(entity => entity.Text), End.Text];

    public byte[] ToBytes()
    {
        var length = Head.Text.Length + End.Text.Length;
        foreach (var entity in _entities) length += entity.Text.Length;
        var bytes = new byte[length];
        var rest = bytes.AsMemory();
        Put(Head);
        foreach (var entity in _entities) Put(entity);
        Put(End);
        return bytes;

        void Put(SceneEntity piece)
        {
            piece.Text.CopyTo(rest);
            rest = rest[piece.Text.Length..];
        }
    }

    /// <summary>A scene of only these entities, or of all, in which each has its key for a UUID: what a world is made from in
    /// which entities go by their keys. Nothing else is another, but it is not the text to save.</summary>
    public byte[] ToLoad(IEnumerable<SceneEntity>? entities = null)
    {
        var bytes = new List<byte>(Head.Text.Length + End.Text.Length);
        bytes.AddRange(Head.Text.Span);
        if (!HasList) return ToBytes();
        var rewriter = new SceneRewriter(NewLine);
        var isFirst = true;
        foreach (var entity in entities ?? _entities)
        {
            if (!isFirst) bytes.Add((byte)',');
            isFirst = false;
            bytes.AddRange(ToLoad(entity, rewriter).Span);
        }
        bytes.AddRange(End.Text.Span[SceneGaps.LengthOf(End.Text.Span)..]);
        return [.. bytes];
    }

    /// <summary>The object of one entity with its key for a UUID.</summary>
    public ReadOnlyMemory<byte> ToLoad(SceneEntity entity) => ToLoad(entity, new SceneRewriter(NewLine));

    private static ReadOnlyMemory<byte> ToLoad(SceneEntity entity, SceneRewriter rewriter) => entity.Uuid == entity.Key ? entity.Object
        : rewriter.Set(entity.Object.ToArray(), 0, SceneSyntax.Uuid, Encoding.UTF8.GetBytes($"\"{entity.Key}\""));

    public SceneEntity? Find(Guid key) => key == HeadKey || key == EndKey ? null : _byKey.GetValueOrDefault(key);

    /// <summary>The entities of a name, or of the end of a path of names: <c>Room/Lamp</c> is each Lamp that hangs from
    /// a Room.</summary>
    public IReadOnlyList<SceneEntity> Named(string nameOrPath) => [.. _entities.Where(entity => IsNamed(entity, nameOrPath))];

    /// <summary>Who names one of these UUIDs, and where. Which UUIDs an entity names is known for all of them, so only the text of those
    /// that name one is read.</summary>
    public IReadOnlyList<SceneUse> UsesOf(IReadOnlySet<Guid> uuids) => UsesOf(uuids.Contains);

    /// <summary>As the other, of each UUID that is <paramref name="isWanted"/>: such as those nothing has.</summary>
    public IReadOnlyList<SceneUse> UsesOf(Func<Guid, bool> isWanted)
    {
        var found = new List<SceneUse>();
        foreach (var entity in _entities)
        {
            if (!entity.Names(isWanted)) continue;
            var json = new Utf8JsonReader(entity.Body, SceneSyntax.Reading);
            json.Read();
            SceneUse.Find(ref json, entity.Key, "", isWanted, found);
        }
        return found;
    }

    /// <summary>The instance of the scene that a UUID is a part of, which only those can tell who read the files of the instances; null for what is
    /// none. By it, what hangs from a part goes with the instance, and nothing that is added is called as a part is.</summary>
    public Func<Guid, Guid?>? InstanceAround { get; set; }

    /// <summary>What has a UUID here: an entity, or the instance that has the part of that name. Null for what is neither.</summary>
    public SceneEntity? HolderOf(Guid uuid) => Find(uuid) ?? (InstanceAround?.Invoke(uuid) is { } instance ? Find(instance) : null);

    /// <summary>What an entity hangs from, which is the instance where it hangs from a part of one; null for nothing, and for what is not there.</summary>
    public SceneEntity? ParentOf(SceneEntity entity) => entity.Parent is { } parent ? HolderOf(parent) : null;

    /// <summary>The names from the root to the entity: <c>House/Room/Lamp</c>. One without a name is a question mark.</summary>
    public string PathOf(SceneEntity entity)
    {
        var names = new List<string>();
        var met = new HashSet<SceneEntity>();
        // A file written by hand may have entities that hang from each other in a circle.
        for (var at = entity; at is not null && met.Add(at); at = ParentOf(at)) names.Insert(0, at.Name ?? "?");
        return string.Join('/', names);
    }

    /// <summary>Begins an edit, which is one step to undo. Only one can be open.</summary>
    public SceneEdit Edit(string name)
    {
        ThrowIfEditing();
        return _open = new(this, name);
    }

    /// <summary>The keys of all entities, and of what stands before and after them.</summary>
    internal IEnumerable<Guid> Keys => _byKey.Keys;
    internal bool HasKey(Guid key) => _byKey.ContainsKey(key);

    internal int IndexOf(SceneEntity entity)
    {
        // Asked for each of many, and far quicker than by whether they are equal.
        var entities = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_entities);
        for (var place = 0; place < entities.Length; place++)
            if (ReferenceEquals(entities[place], entity)) return place;
        return -1;
    }

    /// <summary>An entity, or what stands before or after them.</summary>
    internal SceneEntity Piece(Guid key) => _byKey[key];

    internal bool Holds(SceneEntity piece) => _byKey.GetValueOrDefault(piece.Key) == piece;

    internal void PutIn(int index, SceneEntity entity)
    {
        _entities.Insert(index, entity);
        _byKey[entity.Key] = entity;
    }

    /// <summary>Has it hold these, in this order, and nothing else.</summary>
    internal void PutAll(List<SceneEntity> entities)
    {
        _entities.Clear();
        _entities.AddRange(entities);
        _byKey.Clear();
        foreach (var entity in entities) _byKey[entity.Key] = entity;
    }

    internal void TakeOut(int index)
    {
        _byKey.Remove(_entities[index].Key);
        _entities.RemoveAt(index);
    }

    internal void ThrowIfEditing()
    {
        if (_open is not null) throw new InvalidOperationException($"the edit \"{_open.Name}\" of {Name} is still open");
    }

    /// <summary>Ends the open edit, with the step it left if it changed something.</summary>
    internal void EndEdit(SceneStep? step)
    {
        _open = null;
        if (step is not null) Done(step);
    }

    /// <summary>Does a step that undoes or redoes one.</summary>
    internal void Do(SceneStep step)
    {
        step.ApplyLists(this);
        step.ApplyTexts(this);
        Done(step);
    }

    private void Done(SceneStep step)
    {
        History.Note(step);
        Journaling?.Invoke(step);
        Changed?.Invoke(step);
    }

    private bool IsNamed(SceneEntity entity, string path)
    {
        if (entity.Name is not { } name) return false;
        if (name == path) return true;
        return path.EndsWith("/" + name, StringComparison.Ordinal) && ParentOf(entity) is { } parent && IsNamed(parent, path[..^(name.Length + 1)]);
    }

    /// <summary>Cuts the text into its pieces, and gives what stands before and after the entities.</summary>
    private (SceneEntity Head, SceneEntity End) Split(byte[] text, int start)
    {
        if (SceneSyntax.IndexOfNoLetter(text) is >= 0 and var place) throw At(place, "this is no letter in UTF-8, in which a scene has to be saved");
        var json = new Utf8JsonReader(text.AsSpan(start), SceneSyntax.Reading);
        var hasVersion = false;
        var listStart = -1;
        var found = new List<(int End, Guid? Uuid, Guid[] Named)>();
        var named = new List<Guid>();
        try
        {
            json.Read();
            if (json.TokenType != JsonTokenType.StartObject) throw Wrong(ref json, "a scene is an object");
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                if (SceneSyntax.IsText(ref json, SceneSyntax.Header))
                {
                    json.Read();
                    hasVersion = json.TokenType == JsonTokenType.Number && json.TryGetInt32(out var version) && version == SceneSyntax.Version
                        ? true : throw Wrong(ref json, $"only scenes of version {SceneSyntax.Version} can be read");
                }
                else if (SceneSyntax.IsText(ref json, SceneSyntax.Entities))
                {
                    if (listStart >= 0) throw Wrong(ref json, "a scene has one list of entities, and this is a second");
                    json.Read();
                    if (json.TokenType != JsonTokenType.StartArray) throw Wrong(ref json, "the entities are a list");
                    listStart = start + (int)json.TokenStartIndex + 1;
                    while (json.Read() && json.TokenType != JsonTokenType.EndArray) found.Add(ReadEntity(ref json));
                }
                else json.Skip();
            }
            // Behind the scene's object nothing may follow: the reader throws at anything else.
            json.Read();
        }
        catch (JsonException wrong)
        {
            throw SceneTextException.Of(Name, text, start, wrong);
        }
        if (!hasVersion) throw At(start, $"a scene says \"{SceneSyntax.Header}\": {SceneSyntax.Version}, and this does not");
        if (listStart < 0)
        {
            var items = SceneSyntax.ItemsAt(text, ObjectStartIn(text))!;
            listStart = items.EndBefore(items.All.Count);
        }

        var written = found.Select(entity => entity.Uuid).OfType<Guid>().ToHashSet();
        var end = listStart;
        foreach (var (entityEnd, uuid, names) in found)
        {
            var free = uuid is { } own && own != EndKey && !_byKey.ContainsKey(own);
            PutIn(_entities.Count, new(free ? uuid!.Value : KeyOfPlace(_entities.Count, written), text.AsMemory(end..entityEnd), names));
            end = entityEnd;
        }
        return (new(HeadKey, text.AsMemory(..listStart)), new(EndKey, text.AsMemory(end..)));

        (int End, Guid? Uuid, Guid[] Named) ReadEntity(ref Utf8JsonReader json)
        {
            if (json.TokenType != JsonTokenType.StartObject) throw Wrong(ref json, "an entity is an object");
            Guid? uuid = null;
            named.Clear();
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                var isUuid = SceneSyntax.IsText(ref json, SceneSyntax.Uuid);
                var isOfEntity = isUuid || SceneSyntax.IsText(ref json, SceneSyntax.Parent);
                json.Read();
                if (isUuid) uuid = SceneSyntax.UuidOf(ref json);
                for (var depth = json.CurrentDepth; ; json.Read())
                {
                    if (!isOfEntity && SceneSyntax.UuidOf(ref json) is { } other) named.Add(other);
                    if (json.CurrentDepth == depth && json.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray)) break;
                }
            }
            return (start + (int)json.TokenStartIndex + 1, uuid, [.. named]);
        }

        SceneTextException Wrong(ref Utf8JsonReader json, string message) => At(start + (int)json.TokenStartIndex, message);

        SceneTextException At(int place, string message) => SceneTextException.At(Name, text, start, place, message);
    }

    /// <summary>A key for an entity whose UUID cannot be one: the same each time the same text is read.</summary>
    private static Guid KeyOfPlace(int place, HashSet<Guid> written)
    {
        const int LastPartLength = 8;
        var lastPart = new byte[LastPartLength];
        for (byte attempt = 1; ; attempt++)
        {
            lastPart[^1] = attempt;
            var key = new Guid(place, 0, 0, lastPart);
            if (!written.Contains(key)) return key;
        }
    }
}
