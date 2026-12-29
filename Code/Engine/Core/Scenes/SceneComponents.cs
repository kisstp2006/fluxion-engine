// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>Reads the field of a struct whose key <paramref name="json"/> is at over <paramref name="value"/>, which
/// starts as the default, or as what an instance's scene gave it: whether it is one of its fields. When it is, the
/// value is read and the reader left at its end; when not, the reader is left at the key.</summary>
public delegate bool SceneFieldsReader<T>(SceneReader reader, ref Utf8JsonReader json, ref T value);

/// <summary>Writes a component's fields that do not hold their defaults.</summary>
public delegate void SceneFieldsWriter<T>(SceneWriter writer, in T value, in T defaults) where T : unmanaged;

/// <summary>A field of a component, for an inspector: what a scene keys it by, its name in code, its type, its doc and
/// hints.</summary>
public sealed record SceneField(string Name, string Member, Type Type, FieldHints Hints)
{
    /// <summary>Whether a scene holds it as one name, of an entity, an asset or what else a plugin names: what numbers it is made of means nothing by itself.</summary>
    public bool IsNamed { get; init; }

    /// <summary>What is inside its struct or list and is more than a number, an enum or a flag with no hints, however deep: each by its path from here, <c>turn</c>,
    /// <c>[].turn</c> of each of a list, <c>[]</c> for each itself. What the component's <see cref="SceneComponent.Schema"/> does not know of it.</summary>
    public IReadOnlyList<SceneField> Inside { get; init; } = [];
}

/// <summary>A component a scene can hold, under the name a scene keys it by: every <c>[Component]</c> struct, written
/// down by the generator.</summary>
public abstract class SceneComponent(string name, Type type)
{
    public string Name { get; } = name;
    public Type Type { get; } = type;

    /// <summary>Its fields a scene holds, a struct's as one; what an inspector lists.</summary>
    public abstract IReadOnlyList<SceneField> Fields { get; }

    /// <summary>The doc and hints of the component itself.</summary>
    public FieldHints Hints { get; init; } = FieldHints.None;

    /// <summary>The summary of its doc comment, or null.</summary>
    public string? Doc => Hints.Doc;

    /// <summary>Its bytes as the world's schema lays them out, each field at its place: what an animation track finds
    /// a field by. Null when the generator gave none.</summary>
    public abstract SchemaType? Schema { get; }

    /// <summary>Where the entity's component is, in place, or null when it has none: what an animation track writes a
    /// field through, until the world's next change of what an entity has.</summary>
    public abstract unsafe void* AddressOf(Ecs.World world, EntityId entity);

    /// <summary>The same, also of a component that is switched off.</summary>
    public abstract unsafe void* AddressEvenDisabled(Ecs.World world, EntityId entity);

    /// <summary>Its fields kept outside of its value, or null when it has none.</summary>
    internal abstract SceneFieldsBeside? Beside { get; }

    internal abstract ushort IdIn(Ecs.World world);
    /// <summary>Whether the entity's is switched on, or null when it has none.</summary>
    internal abstract bool? IsEnabled(Ecs.World world, EntityId entity);
    internal abstract void SetEnabled(Ecs.World world, EntityId entity, bool on);
    internal abstract void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json, bool overriding);
    /// <summary>Writes the entity's fields that do not hold their defaults, as an object.</summary>
    internal abstract void Write(SceneWriter writer, EntityId entity, bool disabled);
    /// <summary>Writes every field at its default, as an object.</summary>
    internal abstract void WriteDefaults(SceneWriter writer);
    /// <summary>Writes every field of the entity's and whether it is switched on, as an object.</summary>
    internal abstract void WriteAll(SceneWriter writer, EntityId entity);
    internal abstract void Remove(Ecs.World world, EntityId entity);
    /// <summary>Whether some of its fields are kept outside of it (<see cref="SceneComponentMembers{T}"/>).</summary>
    internal abstract bool HasMembersBeside { get; }
}

internal sealed class SceneComponent<T>(string name, T defaults, SceneFieldsReader<T> read, SceneFieldsWriter<T> write, SceneField[] fields)
    : SceneComponent(name, typeof(T)) where T : unmanaged
{
    private const string EnabledKey = "enabled";
    private readonly T _defaults = defaults;
    /// <summary>It has a field of its own under the word that a scene switches a component by, as whether a shadow is cast: the two are one there.</summary>
    private readonly bool _namesItsSwitch = fields.Any(field => field.Name == EnabledKey);

    public override IReadOnlyList<SceneField> Fields => SceneComponentMembers<T>.Fields is { Length: > 0 } beside ? [.. fields, .. beside] : fields;

    public override SchemaType? Schema => ComponentSchemas.TryGet<T>(out _, out var schema) ? schema : null;

    public override unsafe void* AddressOf(Ecs.World world, EntityId entity)
    {
        ref var found = ref world.Find<T>(entity);
        return Unsafe.IsNullRef(ref found) ? null : Unsafe.AsPointer(ref found);
    }

    public override unsafe void* AddressEvenDisabled(Ecs.World world, EntityId entity)
    {
        ref var found = ref world.FindEvenDisabled<T>(entity);
        return Unsafe.IsNullRef(ref found) ? null : Unsafe.AsPointer(ref found);
    }

    internal override SceneFieldsBeside? Beside => SceneComponentMembers<T>.Beside;

    internal override ushort IdIn(Ecs.World world) => world.Id<T>();

    internal override bool? IsEnabled(Ecs.World world, EntityId entity) =>
        world.IsDisabled<T>(entity) ? false : world.Has<T>(entity) ? true : null;

    internal override void SetEnabled(Ecs.World world, EntityId entity, bool on) => world.SetEnabled<T>(entity, on);

    internal override void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json, bool overriding)
    {
        if (json.TokenType != JsonTokenType.StartObject) reader.Fail(Name, "a component, which is an object of its fields");
        var world = reader.World.Entities;
        var value = _defaults;
        var held = false;
        if (overriding || reader.ReadsAgain)
        {
            ref var existing = ref world.FindEvenDisabled<T>(entity);
            if (!Unsafe.IsNullRef(ref existing))
            {
                if (overriding) value = existing;
                held = true;
            }
        }
        var wasOn = !held || !world.IsDisabled<T>(entity);
        var on = wasOn || !overriding;
        while (SceneReader.NextField(ref json))
        {
            if (!reader.ListsProblems)
            {
                var start = json.TokenStartIndex;
                if (!ReadField(reader, entity, ref json, ref value, ref on)) json.Skip();
                if (reader.HasSeenLinks) reader.KeepLink(entity, Name, null, start, in json);
                continue;
            }
            var field = json;
            var (valueBefore, onBefore) = (value, on);
            try
            {
                if (!ReadField(reader, entity, ref json, ref value, ref on)) reader.PassOverUnknown(ref json, Name);
            }
            catch (Exception wrong) when (wrong is not SceneException { IsWithoutService: true })
            {
                (value, on) = (valueBefore, onBefore);
                reader.PassOver(ref json, field, wrong);
            }
        }
        if (held) world.FindEvenDisabled<T>(entity) = value;
        else world.Add(entity, value);
        if (on != wasOn) world.SetEnabled<T>(entity, on);
    }

    /// <summary>Reads the field whose key the reader is at: whether the component has it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ReadField(SceneReader reader, EntityId entity, ref Utf8JsonReader json, ref T value, ref bool on)
    {
        if (!json.ValueTextEquals("enabled"u8))
            return read(reader, ref json, ref value) || (SceneComponentMembers<T>.Read?.Invoke(reader, entity, ref json) ?? false);
        json.Read();
        on = reader.Boolean(ref json, EnabledKey);
        return true;
    }

    internal override void Write(SceneWriter writer, EntityId entity, bool disabled)
    {
        if (_namesItsSwitch && disabled)
        {
            writer.WriteOneSwitch(EnabledKey, () => WriteFields(writer, entity, disabled));
            return;
        }
        WriteFields(writer, entity, disabled);
    }

    private void WriteFields(SceneWriter writer, EntityId entity, bool disabled)
    {
        var json = writer.Json;
        json.WriteStartObject();
        if (disabled) json.WriteBoolean(EnabledKey, false);
        ref var value = ref writer.World.Entities.FindEvenDisabled<T>(entity);
        write(writer, in value, in _defaults);
        SceneComponentMembers<T>.Write?.Invoke(writer, entity);
        json.WriteEndObject();
    }

    internal override void WriteDefaults(SceneWriter writer)
    {
        writer.Json.WriteStartObject();
        WriteEvery(writer, EntityId.None, in _defaults);
        writer.Json.WriteEndObject();
    }

    internal override void WriteAll(SceneWriter writer, EntityId entity)
    {
        if (_namesItsSwitch) writer.WriteOneSwitch(EnabledKey, () => WriteAllFields(writer, entity));
        else WriteAllFields(writer, entity);
    }

    private void WriteAllFields(SceneWriter writer, EntityId entity)
    {
        writer.Json.WriteStartObject();
        writer.Json.WriteBoolean(EnabledKey, !writer.World.Entities.IsDisabled<T>(entity));
        WriteEvery(writer, entity, in writer.World.Entities.FindEvenDisabled<T>(entity));
        writer.Json.WriteEndObject();
    }

    private void WriteEvery(SceneWriter writer, EntityId entity, in T value)
    {
        // The writer leaves out what holds its default, so it is given defaults that are other in every byte.
        var other = value;
        foreach (ref var part in MemoryMarshal.AsBytes(new Span<T>(ref other))) part = (byte)~part;
        write(writer, in value, in other);
        SceneComponentMembers<T>.Write?.Invoke(writer, entity);
    }

    internal override bool HasMembersBeside => SceneComponentMembers<T>.Read is not null;

    internal override void Remove(Ecs.World world, EntityId entity)
    {
        if (world.Has<T>(entity) || world.IsDisabled<T>(entity)) world.Remove<T>(entity);
    }
}

/// <summary>Every component a scene can hold, by its name, handed in by the generated code of each assembly as it
/// loads. A name handed in again, by a hot reload's newer code, stands for the newer type until either code is
/// unloaded, as <see cref="Scripting.ScriptTypes"/> does.</summary>
public static class SceneComponents
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, SceneComponent> ByName = new(StringComparer.Ordinal);
    private static readonly List<SceneComponent> Added = [];
    private static readonly FormerNames<SceneComponent> ByFormerName = new();
    private static SceneComponent[] _all = [];
    private static int _changes;

    /// <summary>Counts up when a component is handed in or let go of, as those of newer code: what keeps one looks then whether it is still <see cref="Find"/>'s.</summary>
    public static int Changes => Volatile.Read(ref _changes);

    public static void Add<T>(string name, T defaults, SceneFieldsReader<T> read, SceneFieldsWriter<T> write, FieldHints? hints = null,
        params SceneField[] fields) where T : unmanaged
    {
        lock (Guard)
        {
            var component = new SceneComponent<T>(name, defaults, read, write, fields) { Hints = hints ?? FieldHints.None };
            ByName[name] = component;
            Added.Add(component);
            ByFormerName.Add(name, component.Hints, component.Type, component);
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
            _changes++;
        }
        LoadedCode.WhenUnloaded(typeof(T).Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
        {
            Added.RemoveAll(component => component.Type.Assembly == assembly);
            ByName.Clear();
            ByFormerName.Clear();
            foreach (var component in Added)
            {
                ByName[component.Name] = component;
                ByFormerName.Add(component.Name, component.Hints, component.Type, component);
            }
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
            _changes++;
        }
    }

    /// <summary>The component a scene keys by <paramref name="name"/>, or keyed by it before it was renamed.</summary>
    public static SceneComponent? Find(ReadOnlySpan<char> name)
    {
        lock (Guard) return ByName.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var component) ? component : ByFormerName.Find(name.ToString());
    }

    /// <summary>The component of that name now.</summary>
    internal static SceneComponent? Named(string name)
    {
        lock (Guard) return ByName.GetValueOrDefault(name);
    }

    /// <summary>What a world holds under an id of its own, and whether it is held switched off there; no component where a scene cannot hold it.</summary>
    internal static (SceneComponent? Component, bool IsDisabled) Of(Ecs.World world, ushort id)
    {
        var info = world.InfoOf(id);
        return (Named(info.Disabled ? world.InfoOf(info.Other).Name : info.Name), info.Disabled);
    }

    /// <summary>Those that some entity of the world has, switched on. The world is asked what it has, not after each component there is.</summary>
    public static IReadOnlyCollection<SceneComponent> OnIn(Ecs.World world)
    {
        var ids = new HashSet<ushort>();
        for (var table = 0; table < world.ArchetypeCount; table++)
            if (!world.EntitiesIn(table).IsEmpty)
                foreach (var id in world.ComponentsOf(table)) ids.Add(id);
        var on = new HashSet<SceneComponent>();
        foreach (var id in ids)
            if (Of(world, id) is { Component: { } component, IsDisabled: false }) on.Add(component);
        return on;
    }

    /// <summary>All of them, by name.</summary>
    public static ReadOnlySpan<SceneComponent> All => Volatile.Read(ref _all);
}

/// <summary>What the generated code compares a field with its default by, and reads a list with.</summary>
public static class SceneValues
{
    /// <summary>Whether two values hold the same bytes: a nested struct written whole when any of it differs.</summary>
    public static bool Same<T>(in T first, in T second) where T : unmanaged =>
        MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in first)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in second)));

    /// <summary>Whether two lists hold the same items, in order: a script's list written when it does not.</summary>
    public static bool SameItems<T>(IReadOnlyList<T>? first, IReadOnlyList<T>? second)
    {
        if (ReferenceEquals(first, second)) return true;
        if (first is null || second is null || first.Count != second.Count) return false;
        var comparer = EqualityComparer<T>.Default;
        for (var index = 0; index < first.Count; index++)
            if (!comparer.Equals(first[index], second[index])) return false;
        return true;
    }

    /// <summary>How many of a list's items are written: up to its last that is not the default's.</summary>
    public static int End<T>(ReadOnlySpan<T> items, ReadOnlySpan<T> defaults) where T : unmanaged
    {
        var end = items.Length;
        while (end > 0 && Same(in items[end - 1], in defaults[end - 1])) end--;
        return end;
    }
}
