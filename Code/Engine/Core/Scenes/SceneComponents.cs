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
public sealed record SceneField(string Name, string Member, Type Type, FieldHints Hints);

/// <summary>A component a scene can hold, under the name a scene keys it by: every <c>[Component]</c> struct, written
/// down by the generator.</summary>
public abstract class SceneComponent(string name, Type type)
{
    public string Name { get; } = name;
    public Type Type { get; } = type;

    /// <summary>Its fields a scene holds, a struct's as one; what an inspector lists.</summary>
    public IReadOnlyList<SceneField> Fields { get; init; } = [];

    /// <summary>Its bytes as the world's schema lays them out, each field at its place: what an animation track finds
    /// a field by. Null when the generator gave none.</summary>
    public abstract SchemaType? Schema { get; }

    /// <summary>Where the entity's component is, in place, or null when it has none: what an animation track writes a
    /// field through, until the world's next change of what an entity has.</summary>
    public abstract unsafe void* AddressOf(Ecs.World world, EntityId entity);

    internal abstract ushort IdIn(Ecs.World world);
    internal abstract void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json, bool overriding);
    internal abstract void Write(SceneWriter writer, EntityId entity, bool disabled);
    internal abstract void Remove(Ecs.World world, EntityId entity);
}

internal sealed class SceneComponent<T>(string name, T defaults, SceneFieldsReader<T> read, SceneFieldsWriter<T> write)
    : SceneComponent(name, typeof(T)) where T : unmanaged
{
    private const string EnabledKey = "enabled";
    private readonly T _defaults = defaults;

    public override SchemaType? Schema => ComponentSchemas.TryGet<T>(out _, out var schema) ? schema : null;

    public override unsafe void* AddressOf(Ecs.World world, EntityId entity)
    {
        ref var found = ref world.Find<T>(entity);
        return Unsafe.IsNullRef(ref found) ? null : Unsafe.AsPointer(ref found);
    }

    internal override ushort IdIn(Ecs.World world) => world.Id<T>();

    internal override void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json, bool overriding)
    {
        if (json.TokenType != JsonTokenType.StartObject) reader.Fail(Name, "a component, which is an object of its fields");
        var world = reader.World.Entities;
        var value = _defaults;
        var held = false;
        if (overriding)
        {
            ref var existing = ref world.FindEvenDisabled<T>(entity);
            if (!Unsafe.IsNullRef(ref existing))
            {
                value = existing;
                held = true;
            }
        }
        var on = !world.IsDisabled<T>(entity) || !held;
        while (SceneReader.NextField(ref json))
        {
            if (json.ValueTextEquals("enabled"u8))
            {
                json.Read();
                on = reader.Boolean(ref json, EnabledKey);
            }
            else if (!read(reader, ref json, ref value) &&
                     !(SceneComponentMembers<T>.Read?.Invoke(reader, entity, ref json) ?? false)) json.Skip();
        }
        if (held) world.FindEvenDisabled<T>(entity) = value;
        else world.Add(entity, value);
        if (!on) world.SetEnabled<T>(entity, false);
    }

    internal override void Write(SceneWriter writer, EntityId entity, bool disabled)
    {
        var json = writer.Json;
        json.WriteStartObject(Name);
        if (disabled) json.WriteBoolean(EnabledKey, false);
        ref var value = ref writer.World.Entities.FindEvenDisabled<T>(entity);
        write(writer, in value, in _defaults);
        SceneComponentMembers<T>.Write?.Invoke(writer, entity);
        json.WriteEndObject();
    }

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
    private static SceneComponent[] _all = [];

    public static void Add<T>(string name, T defaults, SceneFieldsReader<T> read, SceneFieldsWriter<T> write, params SceneField[] fields) where T : unmanaged
    {
        lock (Guard)
        {
            var component = new SceneComponent<T>(name, defaults, read, write) { Fields = fields };
            ByName[name] = component;
            Added.Add(component);
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
        }
        Scripting.LoadedCode.WhenUnloaded(typeof(T).Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
        {
            Added.RemoveAll(component => component.Type.Assembly == assembly);
            ByName.Clear();
            foreach (var component in Added) ByName[component.Name] = component;
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
        }
    }

    public static SceneComponent? Find(ReadOnlySpan<char> name)
    {
        lock (Guard) return ByName.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var component) ? component : null;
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
