// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>One entity of a scene file. It is held as its text, and read closely only when something is asked of it.</summary>
public sealed class SceneEntity
{
    /// <summary>What an entity's object says of the entity itself. Start is where the object starts, behind the gap that
    /// parts it from the entity before.</summary>
    private sealed record Facts(int Start, Guid? Uuid, Guid? Parent, string? Name, string? Instance);

    private ReadOnlyMemory<byte> _text;
    private Facts? _facts;
    private Guid[]? _named;
    private string[]? _parts;
    /// <summary>What the object of a short text holds, one beside the other: found in one going over, as each is asked for again and again.</summary>
    private SceneItem[]? _fields;
    private SceneIndex? _index;
    /// <summary>What the last change did, and to which text.</summary>
    private (WeakReference<byte[]> Text, int Length, SceneEntityChange What)? _lastChange;

    internal SceneEntity(Guid key, ReadOnlyMemory<byte> text, Guid[]? named = null)
    {
        Key = key;
        (_text, _named) = (text, named);
    }

    /// <summary>The entity's UUID. One that has none, or one an entity before it has already, goes by a key made from its
    /// place, which is never written to the file.</summary>
    public Guid Key { get; }
    /// <summary>The UUID of what it hangs from, which may be inside an instance and so not in this file.</summary>
    public Guid? Parent => Read().Parent;
    public string? Name => Read().Name;
    /// <summary>The scene or model it is an instance of, as the file names it.</summary>
    public string? Instance => Read().Instance;

    /// <summary>The names of what it is made of, in the file's order: its components, <c>scripts</c>, <c>groups</c> and
    /// whatever else is written beside its UUID, parent, name and instance.</summary>
    public IReadOnlyList<string> Parts => _parts ??= PartsIn(FieldsNow);

    private static string[] PartsIn(ReadOnlySpan<SceneItem> fields)
    {
        var parts = new List<string>(fields.Length);
        foreach (var (name, _, _, _, _) in fields)
            if (name is not (SceneSyntax.Uuid or SceneSyntax.Parent or SceneSyntax.Name or SceneSyntax.Instance) && !parts.Contains(name)) parts.Add(name);
        return [.. parts];
    }

    /// <summary>What the scene changes in the parts of the instance this is, in the file's order.</summary>
    public IReadOnlyList<SceneChange> Changes
    {
        get
        {
            var found = new List<SceneChange>();
            if (!SceneSyntax.TryFind(_text.Span, Start, [SceneSyntax.Changes], out var list) || SceneSyntax.ItemsAt(_text.Span, list.ValueStart) is not { IsList: true } items) return found;
            foreach (var item in items.All) found.Add(SceneChange.Read(_text.Span, item.ValueStart));
            return found;
        }
    }

    /// <summary>The value at a path such as <c>SpotLight3D/intensity</c> or <c>scripts/0/Health</c>, as the file has it;
    /// null when it is not written there.</summary>
    public string? Json(string path)
    {
        // Most paths are the name of a part alone, or that of a field in it.
        if (path.Contains('~') || path.Length == 0)
        {
            var names = SceneSyntax.Split(path);
            return Field(names[0]) is { } own ? TextAt(own, names.AsSpan(1..)) : null;
        }
        var end = path.IndexOf('/');
        if (end < 0) return Field(path) is { } whole ? TextAt(whole, []) : null;
        return Field(path.AsSpan(0, end)) is { } part ? TextAt(part, SceneSyntax.Split(path[(end + 1)..])) : null;
    }

    private string? TextAt(SceneItem found, ReadOnlySpan<string> below) =>
        below.Length == 0 || SceneSyntax.TryFind(_text.Span, found.ValueStart, below, out found) ? Encoding.UTF8.GetString(_text.Span[found.ValueStart..found.ValueEnd]) : null;

    /// <summary>Whether it has a part or another key of this name, without its value being read.</summary>
    public bool Has(string name) => Field(name) is not null;

    /// <summary>Of a key written twice the last one counts, as it does for the engine.</summary>
    private SceneItem? Field(ReadOnlySpan<char> name)
    {
        // What stands before and after the entities has no object.
        if (Start >= _text.Length || _text.Span[Start] is not ((byte)'{' or (byte)'[')) return null;
        var fields = FieldsNow;
        for (var at = fields.Length - 1; at >= 0; at--)
            if (name.SequenceEqual(fields[at].Name)) return fields[at];
        return null;
    }

    /// <summary>Its object as the file has it, <c>{ … }</c>. The same piece of memory is given until it is changed.</summary>
    public ReadOnlyMemory<byte> Object => _text[Read().Start..];

    /// <summary>Whether a value somewhere in it is one of these UUIDs, its own and its parent's left out.</summary>
    public bool Names(IReadOnlySet<Guid> uuids) => Names(uuids.Contains);

    internal bool Names(Func<Guid, bool> isWanted)
    {
        _named ??= FindNamed(Body);
        foreach (var uuid in _named)
            if (isWanted(uuid)) return true;
        return false;
    }

    private static Guid[] FindNamed(ReadOnlySpan<byte> body)
    {
        var found = new List<Guid>();
        var json = new Utf8JsonReader(body, SceneSyntax.Reading);
        var isOfEntity = false;
        while (json.Read())
        {
            if (json.TokenType == JsonTokenType.PropertyName)
                isOfEntity = json.CurrentDepth == 1 && (SceneSyntax.IsText(ref json, SceneSyntax.Uuid) || SceneSyntax.IsText(ref json, SceneSyntax.Parent));
            else if (!isOfEntity && SceneSyntax.UuidOf(ref json) is { } uuid) found.Add(uuid);
        }
        return [.. found];
    }

    /// <summary>The gap before the entity and then its object.</summary>
    internal ReadOnlyMemory<byte> Text
    {
        get => _text;
        set => (_text, _facts, _named, _parts, _fields, _index, _lastChange) = (value, null, null, null, null, null, null);
    }

    /// <summary>Where the keys of a long text stand; null for a short one, and for what stands before and after the entities.</summary>
    internal SceneIndex? Index => Key == SceneFile.HeadKey || Key == SceneFile.EndKey || _text.Length < SceneIndex.LongText || Start >= _text.Length || _text.Span[Start] != (byte)'{' ? null : _index ??= SceneIndex.Of(_text.Span, Start);

    private ReadOnlySpan<SceneItem> FieldsNow => Index is { } index ? CollectionsMarshal.AsSpan(index.Fields.All) : _fields ??= FieldsOf(_text.Span, Start);

    /// <summary>The names are the same few in all entities, and each is held once.</summary>
    private static SceneItem[] FieldsOf(ReadOnlySpan<byte> text, int start)
    {
        SceneItem[] fields = [.. SceneSyntax.ItemsAt(text, start)!.All];
        foreach (ref var field in fields.AsSpan()) field = field with { Name = string.Intern(field.Name) };
        return fields;
    }

    /// <summary>What became another since it had that text, as the <see cref="Object"/> it was then; null when that is not known, as
    /// for every entity whose text is short, and the two have to be compared.</summary>
    public SceneEntityChange? ChangeSince(ReadOnlyMemory<byte> before) =>
        _lastChange is { } last && MemoryMarshal.TryGetArray(before, out var piece) && last.Text.TryGetTarget(out var text) && piece.Array == text && piece.Count == last.Length ? last.What : null;

    /// <summary>Changes places of the text, written one after the other. What is known of a long one stays known.</summary>
    internal void Change(IReadOnlyList<TextPiece> pieces)
    {
        if (pieces.Count == 0) return;
        if (TextPiece.AtOnce(pieces) is not { } atOnce)
        {
            foreach (var piece in pieces) Change([piece]);
            return;
        }
        var (index, facts, named, before) = (_index, _facts, _named, _text);
        var objectLength = facts is null ? 0 : before.Length - facts.Start;
        Text = TextPiece.Apply(before.Span, atOnce);
        if (index is not null && facts is not null && atOnce[^1].End <= facts.Start)
        {
            // Only the gap before it is another, as when a neighbour came or went.
            if (SceneGaps.LengthOf(_text.Span) is var start && start != _text.Length - objectLength) return;
            index.Move(start - facts.Start);
            (_index, _facts, _named) = (index, facts with { Start = start }, named);
            return;
        }
        if (index is null || facts is null || index.Follow(before.Span, _text.Span, atOnce) is not { } change) return;
        _index = index;
        if (change.Within is not null || !TouchesFacts(change)) _facts = facts;
        if (named is not null && FindNamed(change.Before.Span).Length == 0 && FindNamed(change.Now.Span).Length == 0) _named = named;
        if (MemoryMarshal.TryGetArray(before, out var array)) _lastChange = (new(array.Array!), objectLength, change);
    }

    private static bool TouchesFacts(SceneEntityChange change) => new[] { change.Before, change.Now }.Any(text =>
        SceneSyntax.ItemsAt(text.Span, 0)!.All.Any(item => item.Name is SceneSyntax.Uuid or SceneSyntax.Parent or SceneSyntax.Name or SceneSyntax.Instance));

    internal int Start => Read().Start;
    /// <summary>The UUID the file gives it, which another entity may have too.</summary>
    internal Guid? Uuid => Read().Uuid;
    internal ReadOnlySpan<byte> Gap => _text.Span[..Start];
    internal ReadOnlySpan<byte> Body => _text.Span[Start..];

    private Facts Read()
    {
        if (_facts is not null) return _facts;
        var start = SceneGaps.LengthOf(_text.Span);
        Guid? uuid = null, parent = null;
        string? name = null, instance = null;
        // What stands before the list of entities or after it is held as an entity too, and has no object.
        if (start < _text.Length && _text.Span[start] == '{')
        {
            var json = new Utf8JsonReader(_text.Span[start..], SceneSyntax.Reading);
            json.Read();
            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                var key = SceneSyntax.TextOf(ref json);
                json.Read();
                if (key == SceneSyntax.Uuid) uuid = SceneSyntax.UuidOf(ref json);
                else if (key == SceneSyntax.Parent) parent = SceneSyntax.UuidOf(ref json);
                else if (json.TokenType == JsonTokenType.String && key == SceneSyntax.Name) name = SceneSyntax.TextOf(ref json);
                else if (json.TokenType == JsonTokenType.String && key == SceneSyntax.Instance) instance = SceneSyntax.TextOf(ref json);
                json.Skip();
            }
        }
        return _facts = new(start, uuid, parent, name, instance);
    }
}
