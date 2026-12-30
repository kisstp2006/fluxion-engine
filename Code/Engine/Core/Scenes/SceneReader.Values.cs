// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

// What the generated code reads the fields of components and scripts with.
public sealed partial class SceneReader
{
    /// <summary>Moves to the next key of the object being read: false at its end.</summary>
    public static bool NextField(ref Utf8JsonReader json) => json.Read() && json.TokenType == JsonTokenType.PropertyName;

    /// <summary>Moves to the next item of the list being read: false at its end.</summary>
    public static bool NextItem(ref Utf8JsonReader json) => json.Read() && json.TokenType != JsonTokenType.EndArray;

    /// <summary>A mistake at <paramref name="key"/> of the component being read: what was expected there.</summary>
    [DoesNotReturn]
    public void Fail(string key, string expected) => throw Wrong(key, expected);

    private SceneException Wrong(string key, string expected)
    {
        var reason = "Expected " + expected;
        return new SceneException($"{Where(key)}: {reason}") { Place = PlaceOf(key), Reason = reason };
    }

    /// <summary>The file, and the place in it being read: <c>level.json: /entities/3/scripts/0/Health</c>.</summary>
    private string Where(string key) => $"{_source}: {PlaceOf(key)}";

    private string PlaceOf(string key)
    {
        var where = _entityIndex < 0 ? "" : $"/{Scene.EntitiesKey}/{_entityIndex}";
        if (_change >= 0) where += $"/{Scene.ChangesKey}/{_change}";
        if (_component.Length > 0) where += "/" + _component;
        if (_item >= 0) where += "/" + _item;
        where += _nested;
        if (key.Length > 0 && key != _component) where += "/" + key;
        return where.Length == 0 ? "/" : where;
    }

    /// <summary>The value <paramref name="json"/> is at, as the scene has it, passed over.</summary>
    public string RawText(ref Utf8JsonReader json)
    {
        var start = (int)json.TokenStartIndex;
        json.Skip();
        return Encoding.UTF8.GetString(Whole.Slice(_entityStart + start, (int)json.BytesConsumed - start));
    }

    /// <summary>A nested struct's object of fields, read over <paramref name="value"/> key by key by
    /// <paramref name="read"/>, the keys it does not take passed over.</summary>
    public void Fields<T>(ref Utf8JsonReader json, string key, ref T value, SceneFieldsReader<T> read)
    {
        if (json.TokenType != JsonTokenType.StartObject) throw Wrong(key, "an object of fields");
        if (ListsProblems)
        {
            FieldsOrProblems(ref json, key, ref value, read);
            return;
        }
        while (NextField(ref json))
            if (!read(this, ref json, ref value)) json.Skip();
    }

    private void FieldsOrProblems<T>(ref Utf8JsonReader json, string key, ref T value, SceneFieldsReader<T> read)
    {
        var outer = _nested;
        _nested += "/" + key;
        try
        {
            while (NextField(ref json))
            {
                var field = json;
                var before = value;
                try
                {
                    if (!read(this, ref json, ref value)) PassOverUnknown(ref json, key);
                }
                catch (Exception wrong) when (!_readsComponent || wrong is not SceneException { IsWithoutService: true })
                {
                    value = before;
                    PassOver(ref json, field, wrong);
                }
            }
        }
        finally
        {
            _nested = outer;
        }
    }

    /// <summary>A nested struct read over <paramref name="value"/>, as a script's field holds one.</summary>
    public T Fields<T>(ref Utf8JsonReader json, string key, T value, SceneFieldsReader<T> read)
    {
        Fields(ref json, key, ref value, read);
        return value;
    }

    /// <summary>Checks that a list starts here, whose items the generated code reads one by one.</summary>
    public void ExpectList(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong(key, "a list");
    }

    /// <summary>How many items the list here has, counted ahead of reading them.</summary>
    public int ItemCount(Utf8JsonReader json, string key)
    {
        ExpectList(ref json, key);
        var count = 0;
        for (; NextItem(ref json); count++) json.Skip();
        return count;
    }

    public bool Boolean(ref Utf8JsonReader json, string key) => json.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        _ => throw Wrong(key, "true or false"),
    };

    public string Text(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.String ? json.GetString()! : throw Wrong(key, "a text");

    public float Single(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetSingle(out var number) ? number : throw Wrong(key, "a number");

    public double Double(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetDouble(out var number) ? number : throw Wrong(key, "a number");

    public byte Byte(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetByte(out var number) ? number : throw Wrong(key, "a whole number from 0 to 255");

    public sbyte SByte(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetSByte(out var number) ? number : throw Wrong(key, "a whole number from -128 to 127");

    public short Int16(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt16(out var number) ? number : throw Wrong(key, "a 16-bit whole number");

    public ushort UInt16(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt16(out var number) ? number : throw Wrong(key, "an unsigned 16-bit whole number");

    public int Int32(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt32(out var number) ? number : throw Wrong(key, "a 32-bit whole number");

    public uint UInt32(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt32(out var number) ? number : throw Wrong(key, "an unsigned 32-bit whole number");

    public long Int64(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt64(out var number) ? number : throw Wrong(key, "a 64-bit whole number");

    public ulong UInt64(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt64(out var number) ? number : throw Wrong(key, "an unsigned 64-bit whole number");

    /// <summary>A text, or null for <c>null</c>.</summary>
    public string? TextOrNull(ref Utf8JsonReader json, string key) => json.TokenType == JsonTokenType.Null ? null : Text(ref json, key);

    /// <summary>A vector, the list of its numbers: <c>[x, y]</c>.</summary>
    public Vector2 Vector2(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[2];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1]);
    }

    public Vector3 Vector3(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[3];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2]);
    }

    public Vector4 Vector4(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>A rotation, the list of its four numbers: <c>[x, y, z, w]</c>.</summary>
    public Quaternion Quaternion(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>A list of exactly as many numbers as <paramref name="numbers"/> holds: a list of another length is
    /// said before an item that is no number.</summary>
    private void Numbers(ref Utf8JsonReader json, string key, scoped Span<float> numbers)
    {
        var count = 0;
        var allNumbers = true;
        if (json.TokenType == JsonTokenType.StartArray)
            for (; NextItem(ref json); count++)
            {
                if (count < numbers.Length && json.TokenType == JsonTokenType.Number && json.TryGetSingle(out var number)) numbers[count] = number;
                else allNumbers = false;
                json.Skip();
            }
        if (count != numbers.Length) throw Wrong(key, $"a list of {numbers.Length} numbers");
        if (!allNumbers) throw Wrong(key, "a number");
    }

    /// <summary>A name kept in bytes, as many as fit, the rest zero.</summary>
    public void Text(ref Utf8JsonReader json, string key, scoped Span<byte> bytes)
    {
        var text = Text(ref json, key);
        if (Encoding.UTF8.GetByteCount(text) > bytes.Length) throw Wrong(key, $"a name of at most {bytes.Length} bytes");
        bytes.Clear();
        Encoding.UTF8.GetBytes(text, bytes);
    }

    /// <summary>An enum member by its name in snake case, or by its number where it was written as one:
    /// <paramref name="names"/> are by the members' values, empty where there is none, and <paramref name="others"/> the
    /// names members had before, or have beyond those.</summary>
    public long Member(ref Utf8JsonReader json, string key, ReadOnlySpan<string> names, ReadOnlySpan<(string Name, long Value)> others = default)
    {
        if (json.TokenType == JsonTokenType.Number) return Int64(ref json, key);
        if (json.TokenType != JsonTokenType.String) throw Wrong(key, "a text");
        for (var at = 0; at < names.Length; at++)
            if (names[at].Length > 0 && json.ValueTextEquals(names[at])) return at;
        var text = json.GetString()!;
        for (var at = 0; at < names.Length; at++)
            if (names[at].Length > 0 && IsNamed(names[at], text)) return at;
        foreach (var (name, value) in others)
            if (IsNamed(name, text)) return value;
        throw Wrong(key, "one of " + string.Join(", ", names.ToArray().Where(static name => name.Length > 0)));

        static bool IsNamed(string name, string text) => name == text || string.Equals(name.Replace("_", ""), text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The entity a UUID names, of this world, as a script holds one; none for <c>null</c>.</summary>
    public GameEntity WorldEntity(ref Utf8JsonReader json, string key)
    {
        var entity = Entity(ref json, key);
        return entity.IsNone ? default : new GameEntity(World, entity);
    }

    /// <summary>A part of the entity a UUID names. The handle is kept where the entity has no such part, so that it is written back and
    /// is right once the entity has it, and that is said when everything is read: the entity may come later in the scene.</summary>
    public Component<T> Part<T>(ref Utf8JsonReader json, string key) where T : unmanaged
    {
        var entity = WorldEntity(ref json, key);
        if (entity.IsNone) return default;
        var part = new Component<T>(entity);
        if (_missingParts is not null && !IsThere<T>(World.Entities, entity.Id))
            _missingParts.Add(new(entity, typeof(T).Name, Where(key), PlaceOf(key), _isInside, _entity, IsThere<T>));
        return part;
    }

    private static bool IsThere<T>(Ecs.World entities, EntityId entity) where T : unmanaged => entities.Has<T>(entity) || entities.IsDisabled<T>(entity);

    /// <summary>Says which of the parts that scripts point at are still not there, everything being read.</summary>
    private void SayMissingParts()
    {
        foreach (var missing in _missingParts!)
        {
            if (!missing.Entity.IsAlive || missing.IsThere(World.Entities, missing.Entity.Id)) continue;
            // What pointed at it was taken out of an instance since.
            if (!missing.On.IsNil && !World.FindUuid(missing.On).IsAlive) continue;
            var reason = $"{missing.Entity} has no {missing.Part} component, which this property refers to";
            if (ListsProblems) _problems!.Add(new(missing.On, missing.IsInside ? missing.Where : missing.Place, reason, SceneProblemKind.MissingEntity));
            else Log.Warning($"{missing.Where}: {reason}.");
        }
        _missingParts.Clear();
    }

    /// <summary>A field of a script that points at a part its entity had not when the field was read.</summary>
    private readonly record struct MissingPart(GameEntity Entity, string Part, string Where, string Place, bool IsInside, Uuid On, Func<Ecs.World, EntityId, bool> IsThere);

    /// <summary>The entity a UUID names: in this scene first, then in the world; none for <c>null</c>.</summary>
    public EntityId Entity(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType == JsonTokenType.Null) return default;
        var uuid = UuidOf(ref json, key);
        if (_links is not null && !uuid.IsNil) _seen.Add(uuid);
        var entity = EntityOf(uuid);
        if (!entity.IsNone || uuid.IsNil) return entity;
        _options.Missing?.Add(uuid);
        if (ListsProblems) AddProblem(PlaceOf(key), $"No entity has the UUID {uuid}", SceneProblemKind.MissingEntity);
        return entity;
    }

    /// <summary>An asset: <c>uid://…</c>, or an old scene's <c>res://…</c> path, found by the UUID the scene's
    /// <c>assets</c> gives it, else by the <c>.uid</c> file beside it; none for <c>null</c>.</summary>
    public AssetId Asset(ref Utf8JsonReader json, string key)
    {
        var id = AssetNamed(ref json, key);
        if (ListsProblems && !id.IsNone && _options.Files?.Assets is { } assets && (assets.PathOf(id) is null || assets.FileSystemPathOf(id) is { } file && !File.Exists(file)))
            AddProblem(PlaceOf(key), $"No file has the ID {assets.Spell(id)}", SceneProblemKind.MissingFile);
        return id;
    }

    private AssetId AssetNamed(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType == JsonTokenType.Null) return AssetId.None;
        string text;
        if (json.TokenType == JsonTokenType.StartObject)
        {
            var file = json;
            json.Skip();
            text = Find(ref file, "file"u8) ? Text(ref file, key) : throw Wrong(key, "a text");
        }
        else text = Text(ref json, key);
        if (TryFindAsset(text, out var id)) return id;
        var wrong = Wrong(key, $"an asset ID, but '{text}' has none because its .uid file is missing");
        throw new SceneException(wrong.Message) { Place = wrong.Place, Reason = wrong.Reason, Kind = SceneProblemKind.MissingFile };
    }

    private bool TryFindAsset(string text, out AssetId id)
    {
        var assets = _options.Files?.Assets;
        if (assets?.TryParse(text, out id) ?? AssetId.TryParse(text, out id)) return true;
        // By the UUID first, so a file moved with its .uid file is found where it went; by the path when nothing here
        // holds that UUID.
        if (_scope.AssetsByPath.TryGetValue(text, out var given))
        {
            if (assets is null || assets.PathOf(given) is not null || !assets.TryFindId(text, out id)) id = given;
            return true;
        }
        return assets?.TryFindId(text, out id) == true;
    }

    /// <summary>Whether a text that may be anything is the id of an asset, or the path of one that has an id.</summary>
    internal bool HasFile(string text) =>
        (text.StartsWith(AssetId.Scheme, StringComparison.Ordinal) || text.StartsWith(AssetDatabase.ProjectScheme, StringComparison.Ordinal)) && TryFindAsset(text, out _);

    /// <summary>The resource an asset is: loaded now, shared with whatever else holds it.</summary>
    public Resources.Handle<T> Resource<T>(ref Utf8JsonReader json, string key) where T : class
    {
        var id = AssetNamed(ref json, key);
        if (id.IsNone) return Resources.Handle<T>.None;
        var resources = _options.Resources ?? throw Wrong(key, "a resource manager to load the resource");
        if (!resources.Loads<T>()) FailWithoutService(key, $"The plugin that loads {typeof(T).Name} is not enabled");
        var resource = resources.Load<T>(id);
        if (ListsProblems && resources.ErrorOf(resource) is { } error) AddProblem(PlaceOf(key), error, SceneProblemKind.MissingFile);
        return resource;
    }

    /// <summary>Takes over a hold on what was just loaded for what is read, as a plugin does that keeps its files by numbers of its own: it is let go of with what the
    /// scene has loaded else.</summary>
    public void Hold(Resources.ResourceHold hold) => _options.Resources?.Noting?.Add(hold);

    /// <summary>What a plugin gives out by a name: see <see cref="ISceneNamed{TSelf}"/>.</summary>
    public T Named<T>(ref Utf8JsonReader json, string key) where T : struct, ISceneNamed<T> => T.Read(this, ref json, key);
}
