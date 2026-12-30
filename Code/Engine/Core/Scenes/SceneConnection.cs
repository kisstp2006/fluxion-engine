// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What a scene has called when an entity sends a message: one row of the entity's <c>connections</c>, which
/// <see cref="SceneConnections"/> describes.</summary>
/// <param name="On">The message, by its name in the scripting API: <c>Timer.Timeout</c>.</param>
/// <param name="To">The entity whose part is called; null for the one that sends the message, and nil for one that was deleted.</param>
/// <param name="Call">The part, by the name a scene gives it, and its method: <c>Game.Door.Open</c>.</param>
/// <param name="Once">Whether it is gone once it has been called.</param>
/// <param name="Later">Whether it is called at the frame's end rather than at once.</param>
public sealed record SceneConnection(string On, Uuid? To, string Call, bool Once = false, bool Later = false)
{
    /// <summary>What the method is given, as JSON: an object of its parameters by their names, each a value, <c>{"from":
    /// "Speed"}</c> for a field of the message or <c>{"sender": true}</c> for the entity that sends it. Null where the method's
    /// defaults do.</summary>
    public string? With { get; init; }
}

/// <summary>One row of an entity's connections: its text, kept as the scene has it, what it says, and what is bound by it.</summary>
internal sealed class ConnectionRow
{
    internal const string OnKey = "on", ToKey = "to", CallKey = "call", WithKey = "with", OnceKey = "once", LaterKey = "later";

    /// <summary>A UUID in the text, with its quotes: what it names may go by another where the row is written.</summary>
    private readonly record struct Link(int Start, int Length, Uuid Uuid);

    private static readonly JsonWriterOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly byte[] _text;
    private readonly List<Link> _links = [];
    /// <summary>Where what the method is given stands in the text.</summary>
    private (int Start, int End) _with;

    /// <summary>Reads a row; one that says something that is none is kept, with what is wrong in <see cref="Fault"/>.</summary>
    /// <param name="scope">What the file calls its entities; null for a row made by code, which calls them what the world does.</param>
    public ConnectionRow(EntityId sender, ReadOnlySpan<byte> text, SceneScope? scope, string place)
    {
        (Sender, Scope, Place) = (sender, scope, place);
        _text = Plain(text);
        Read();
    }

    public ConnectionRow(EntityId sender, SceneConnection connection, string place) : this(sender, TextOf(connection), null, place) { }

    public EntityId Sender { get; }
    public SceneScope? Scope { get; }

    /// <summary>Where it is written, for what is said of it.</summary>
    public string Place { get; }

    /// <summary>What it says; null where that could not be read.</summary>
    public SceneConnection? Says { get; private set; }

    /// <summary>What is wrong with it, and at which key; null for nothing.</summary>
    public (string Key, string Message, SceneProblemKind Kind)? Fault { get; set; }

    /// <summary>What it calls, once its names are found; null for one that does nothing.</summary>
    public ConnectionCall? Call { get; set; }

    /// <summary>What the message is disconnected by.</summary>
    public object? Connected { get; set; }

    /// <summary>The entity it calls, found last.</summary>
    public EntityId Target { get; set; }

    /// <summary>Whether it has been said that what it calls is not there.</summary>
    public bool IsSaid { get; set; }

    /// <summary>The entity a UUID of the row names now; none for none.</summary>
    public EntityId Find(Uuid uuid, World.GameWorld world) => uuid.IsNil ? default : Scope?.Find(uuid, world) ?? world.Tree.FindUuid(uuid);

    /// <summary>The text with no comment and no comma too many, which nothing that writes a scene could take in.</summary>
    private static byte[] Plain(ReadOnlySpan<byte> text)
    {
        var bytes = text.ToArray();
        try
        {
            var strict = new Utf8JsonReader(bytes);
            while (strict.Read()) { }
            return bytes;
        }
        catch (JsonException)
        {
            using var parsed = JsonDocument.Parse(bytes, HandWrittenJson.Document);
            var plain = new ArrayBufferWriter<byte>();
            using (var json = new Utf8JsonWriter(plain, Relaxed)) parsed.RootElement.WriteTo(json);
            return plain.WrittenSpan.ToArray();
        }
    }

    private void Read()
    {
        var json = new Utf8JsonReader(_text);
        json.Read();
        if (json.TokenType != JsonTokenType.StartObject)
        {
            Fault = ("", "Expected a connection object", SceneProblemKind.WrongValue);
            return;
        }
        string? on = null, call = null, with = null;
        Uuid? to = null;
        bool once = false, later = false;
        while (SceneReader.NextField(ref json))
        {
            var key = json.GetString()!;
            json.Read();
            switch (key)
            {
                case OnKey when json.TokenType == JsonTokenType.String: on = json.GetString(); break;
                case CallKey when json.TokenType == JsonTokenType.String: call = json.GetString(); break;
                case OnceKey when json.TokenType is JsonTokenType.True or JsonTokenType.False: once = json.GetBoolean(); break;
                case LaterKey when json.TokenType is JsonTokenType.True or JsonTokenType.False: later = json.GetBoolean(); break;
                case ToKey when json.TokenType == JsonTokenType.Null: to = default(Uuid); break;
                case ToKey when TakeLink(json) is { } named: to = named; break;
                case WithKey when json.TokenType == JsonTokenType.StartObject:
                    var start = (int)json.TokenStartIndex;
                    while (SceneReader.NextField(ref json))
                    {
                        json.Read();
                        TakeLink(json);
                        json.Skip();
                    }
                    _with = (start, (int)json.BytesConsumed);
                    with = Encoding.UTF8.GetString(_text.AsSpan(start, _with.End - start));
                    break;
                default:
                    Fault ??= (key, key switch
                    {
                        OnKey => "Expected the name of a message",
                        CallKey => "Expected a component or script and its method, for example 'Timer.Start'",
                        ToKey => "Expected the UUID of the entity to call",
                        WithKey => "Expected an object with the parameters of the method",
                        OnceKey or LaterKey => "Expected true or false",
                        _ => $"Unknown property '{key}' of a connection",
                    }, SceneProblemKind.WrongValue);
                    json.Skip();
                    break;
            }
        }
        if (Fault is null && (on is null || call is null))
            Fault = ("", $"Property '{(on is null ? OnKey : CallKey)}' is missing", SceneProblemKind.WrongValue);
        if (Fault is null) Says = new(on!, to, call!, once, later) { With = with };
    }

    private Uuid? TakeLink(in Utf8JsonReader json)
    {
        if (json.TokenType != JsonTokenType.String || !Uuid.TryParse(json.GetString(), out var uuid)) return null;
        _links.Add(new((int)json.TokenStartIndex, (int)(json.BytesConsumed - json.TokenStartIndex), uuid));
        return uuid;
    }

    /// <summary>Writes the row as it was read, but each entity by what the scene written calls it.</summary>
    public void Write(SceneWriter writer) => writer.Json.WriteRawValue(Named(0, _text.Length, uuid => NameOf(uuid, writer)), skipInputValidation: true);

    /// <summary>What the method is given, with each entity by the UUID it has in the world, which is another inside an instance.</summary>
    public string? WithIn(World.GameWorld world)
    {
        if (Says?.With is null || !_links.Exists(link => link.Start >= _with.Start && link.Start < _with.End)) return Says?.With;
        return Encoding.UTF8.GetString(Named(_with.Start, _with.End, uuid => Find(uuid, world) is { IsNone: false } found ? world.Tree.UuidOrNew(found) : uuid));
    }

    /// <summary>A piece of the text with each UUID in it as <paramref name="nameOf"/> has it.</summary>
    private ReadOnlySpan<byte> Named(int start, int end, Func<Uuid, Uuid> nameOf)
    {
        var written = start;
        ArrayBufferWriter<byte>? changed = null;
        foreach (var link in _links)
        {
            if (link.Start < start || link.Start >= end || nameOf(link.Uuid) is var named && named == link.Uuid) continue;
            changed ??= new(end - start);
            changed.Write(_text.AsSpan(written, link.Start - written));
            // An entity that is not saved is none.
            changed.Write(named.IsNil ? "null"u8 : Encoding.UTF8.GetBytes($"\"{named}\""));
            written = link.Start + link.Length;
        }
        if (changed is null) return _text.AsSpan(start, end - start);
        changed.Write(_text.AsSpan(written, end - written));
        return changed.WrittenSpan;
    }

    /// <summary>What the scene written calls the entity. One that is not there, as while a layer is away, goes by what it is given
    /// each time the instance is made.</summary>
    private Uuid NameOf(Uuid uuid, SceneWriter writer)
    {
        var entity = Find(uuid, writer.World);
        if (!entity.IsNone) return writer.LeavesOut(entity) ? default : writer.UuidInFile(entity);
        return Scope is { Instance: not null, Root: { IsNone: false } root } && !uuid.IsNil && writer.World.Entities.IsAlive(root)
            ? InstanceSteps.Of(uuid, null).From(writer.UuidInFile(root)) : uuid;
    }

    /// <summary>What a row made by code would be in a scene.</summary>
    private static byte[] TextOf(SceneConnection connection)
    {
        var text = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(text, Relaxed))
        {
            json.WriteStartObject();
            json.WriteString(OnKey, connection.On);
            if (connection.To is { } to)
            {
                if (to.IsNil) json.WriteNull(ToKey);
                else json.WriteString(ToKey, to.ToString());
            }
            json.WriteString(CallKey, connection.Call);
            if (connection.With is { } with)
            {
                json.WritePropertyName(WithKey);
                json.WriteRawValue(with);
            }
            if (connection.Once) json.WriteBoolean(OnceKey, true);
            if (connection.Later) json.WriteBoolean(LaterKey, true);
            json.WriteEndObject();
        }
        return text.WrittenSpan.ToArray();
    }
}
