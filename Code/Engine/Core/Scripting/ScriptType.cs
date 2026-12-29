// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>The hooks a script type overrides: only those are called.</summary>
[Flags]
public enum ScriptHooks : byte
{
    None = 0,
    Start = 1 << 0,
    FixedUpdate = 1 << 1,
    Update = 1 << 2,
    Stop = 1 << 3,
    Input = 1 << 4,
    UnhandledInput = 1 << 5,
    All = Start | FixedUpdate | Update | Stop | Input | UnhandledInput,
}

/// <summary>Reads the field of a script whose key <paramref name="json"/> is at: whether it is one of its fields. When
/// it is, the value is read and the reader left at its end; when not, the reader is left at the key.</summary>
public delegate bool ScriptFieldsReader<in TScript>(SceneReader reader, ref Utf8JsonReader json, TScript script) where TScript : Script;

/// <summary>Writes a script's fields that do not hold what <paramref name="defaults"/>, a new one, holds; every field when
/// there is none.</summary>
public delegate void ScriptFieldsWriter<in TScript>(SceneWriter writer, TScript script, TScript? defaults) where TScript : Script;

/// <summary>A field a scene holds of a script: a public field, or a public auto-property with a public setter, of a
/// type a scene can write. <see cref="ScriptField{TScript, TValue}"/> reads and writes it typed.</summary>
public abstract class ScriptField(string name, string member, Type valueType)
{
    /// <summary>What a scene keys it by: its name, or the one <c>[SavedAs]</c> gives it.</summary>
    public string Name { get; } = name;

    /// <summary>Its name in code.</summary>
    public string Member { get; } = member;

    public Type ValueType { get; } = valueType;

    /// <summary>Its doc and what an inspector is told of it: <c>[Range]</c>, <c>[Category]</c>...</summary>
    public FieldHints Hints { get; init; } = FieldHints.None;

    /// <summary>Its value boxed, for a tool that lists any script's fields, such as an inspector.</summary>
    public abstract object? GetValue(Script script);

    public abstract void SetValue(Script script, object? value);

    /// <summary>How many bytes <see cref="TryRead"/> gives; nought for a value that is no plain data, as a text, a list, or an entity with its world.</summary>
    public virtual int Size => 0;

    /// <summary>Copies its value's bytes with no garbage, for what knows neither the script's type nor the field's. False for a value that is no plain data, and for a script
    /// of another type.</summary>
    /// <param name="into">Room for <see cref="Size"/> bytes.</param>
    public virtual bool TryRead(Script script, Span<byte> into) => false;

    /// <summary>Sets its value from the bytes <see cref="TryRead"/> gave, with no garbage but what the script's own setter makes. A setter is the game's code: on the game's
    /// thread only.</summary>
    public virtual bool TryWrite(Script script, ReadOnlySpan<byte> from) => false;

    /// <summary>Gives its value as the scripting API has it: a text as text, an entity or a component by the entity's handle, plain data as it is.</summary>
    internal virtual void Give(Script script, ApiResult result) => throw new NotSupportedException($"{this} is no value of the scripting API");

    /// <summary>Sets its value from the argument at <paramref name="index"/>, as <see cref="Give"/> gives it; a component is not set by an entity's
    /// handle.</summary>
    internal virtual void Take(Script script, ApiArgs args, int index) => throw new NotSupportedException($"{this} is not set by the scripting API");

    public override string ToString() => $"{Member}: {ValueType.Name}";
}

/// <summary>A script's field, read and written typed, with no reflection.</summary>
public sealed class ScriptField<TScript, TValue>(string name, string member, Func<TScript, TValue> get, Action<TScript, TValue> set)
    : ScriptField(name, member, typeof(TValue)) where TScript : Script
{
    public TValue Get(TScript script) => get(script);

    public void Set(TScript script, TValue value) => set(script, value);

    public override object? GetValue(Script script) => get((TScript)script);

    public override void SetValue(Script script, object? value) => set((TScript)script, (TValue)value!);

    public override int Size => RuntimeHelpers.IsReferenceOrContainsReferences<TValue>() ? 0 : Unsafe.SizeOf<TValue>();

    public override bool TryRead(Script script, Span<byte> into)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>() || script is not TScript owner) return false;
        ArgumentOutOfRangeException.ThrowIfLessThan(into.Length, Unsafe.SizeOf<TValue>(), nameof(into));
        Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(into), get(owner));
        return true;
    }

    public override bool TryWrite(Script script, ReadOnlySpan<byte> from)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>() || script is not TScript owner) return false;
        ArgumentOutOfRangeException.ThrowIfLessThan(from.Length, Unsafe.SizeOf<TValue>(), nameof(from));
        set(owner, Unsafe.ReadUnaligned<TValue>(ref MemoryMarshal.GetReference(from)));
        return true;
    }

    internal override void Give(Script script, ApiResult result)
    {
        var value = get((TScript)script);
        if (typeof(TValue) == typeof(string)) result.SetText(Unsafe.As<TValue, string?>(ref value));
        else if (typeof(TValue) == typeof(Entity)) result.Set(Unsafe.As<TValue, Entity>(ref value).Id.Value);
        else if (value is IComponentHandle part) result.Set(part.Entity.Id.Value);
        else if (!RuntimeHelpers.IsReferenceOrContainsReferences<TValue>()) result.Copy(value);
        else base.Give(script, result);
    }

    internal override void Take(Script script, ApiArgs args, int index)
    {
        TValue value;
        if (typeof(TValue) == typeof(string))
        {
            var text = args.Text(index);
            value = Unsafe.As<string, TValue>(ref text);
        }
        else if (typeof(TValue) == typeof(Entity))
        {
            var entity = ApiCall.FromHandle<Entity>(args.At<ulong>(index));
            value = Unsafe.As<Entity, TValue>(ref entity);
        }
        else if (!RuntimeHelpers.IsReferenceOrContainsReferences<TValue>()) value = args.Copy<TValue>(index);
        else
        {
            base.Take(script, args, index);
            return;
        }
        set((TScript)script, value);
    }
}

/// <summary>The fields a script type of this assembly saves of its own, each by its member's name and then the key a
/// scene gives it: written by Fluxion.Core.Generators for a script another project may derive from or close, whose
/// generator reads them here, since an assembly shows another neither its private backing fields nor which fields
/// are <c>[NonSerialized]</c>.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SavedMembersAttribute(Type script, params string[] membersAndKeys) : Attribute
{
    public Type Script { get; } = script;
    public string[] MembersAndKeys { get; } = membersAndKeys;
}

/// <summary>What the engine knows of a script type, written down at compile time by Fluxion.Core.Generators so nothing
/// is asked by reflection: the hooks it overrides, the messages it hears (<see cref="IHears{TMessage}"/>), its fields,
/// and how a scene makes it and holds them. <see cref="ScriptType{TScript}"/> is one typed:
/// <code>
/// var guard = ScriptTypes.Of&lt;Guard&gt;().Create();
/// ScriptTypes.Of&lt;Guard&gt;().Field&lt;int&gt;("Health")!.Set(guard, 20);
/// </code></summary>
public class ScriptType
{
    public ScriptType(Type type, string name, ScriptHooks hooks)
    {
        Type = type;
        Name = name;
        Hooks = hooks;
        // As the scene writer writes its other text: a closed generic one's name keeps its angle brackets.
        EncodedName = JsonEncodedText.Encode(name, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
    }

    public Type Type { get; }

    /// <summary>What a scene names it by: its full name, <c>Game.Guard</c>.</summary>
    public string Name { get; }

    public ScriptHooks Hooks { get; }

    /// <summary>The fields a scene holds, in the order the type declares them, its base's after.</summary>
    public IReadOnlyList<ScriptField> Fields { get; init; } = [];

    /// <summary>Its methods a scene may have called: those marked <see cref="ConnectableAttribute"/>, its base's after its
    /// own.</summary>
    public IReadOnlyList<ScriptAnswer> Answers { get; init; } = [];

    /// <summary>The one called <paramref name="name"/>, or called so before it was renamed; null for none.</summary>
    public ScriptAnswer? Answer(string name)
    {
        foreach (var answer in Answers)
            if (answer.Name == name) return answer;
        foreach (var answer in Answers)
            if (Array.IndexOf(answer.Former, name) >= 0) return answer;
        return null;
    }

    /// <summary>The doc and hints of the script itself.</summary>
    public FieldHints Hints { get; init; } = FieldHints.None;

    /// <summary>What connects its <see cref="IHears{TMessage}"/> as a script of it starts; null when it hears none.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Action<Script>? Hears { get; init; }

    /// <summary>Whether one is made by its type alone, as a scene makes it: a type with a constructor that takes
    /// nothing. One that takes arguments is put on entities by code, and no scene holds it.</summary>
    public virtual bool CanCreate => false;

    internal JsonEncodedText EncodedName { get; }

    /// <summary>A new one, its fields at their defaults, on no entity yet.</summary>
    public Script Create() => CreateScript();

    private protected virtual Script CreateScript() =>
        throw new InvalidOperationException($"{Name} has no constructor that takes nothing, so nothing makes one by its type");

    public ScriptField? Field(string name)
    {
        foreach (var field in Fields)
            if (field.Name == name || field.Member == name) return field;
        return null;
    }

    /// <summary>Reads the field whose key a scene's reader is at: whether it is one of its fields.</summary>
    internal virtual bool Read(SceneReader reader, ref Utf8JsonReader json, Script script) => false;

    internal virtual void Write(SceneWriter writer, Script script) { }

    /// <summary>Writes every field, those at their defaults too.</summary>
    internal virtual void WriteAll(SceneWriter writer, Script script) { }

    public override string ToString() => Name;
}

/// <summary>A script type, typed: what <see cref="ScriptTypes.Of{TScript}"/> gives.</summary>
public sealed class ScriptType<TScript>(string name, ScriptHooks hooks, Func<TScript>? create = null,
    ScriptFieldsReader<TScript>? read = null, ScriptFieldsWriter<TScript>? write = null)
    : ScriptType(typeof(TScript), name, hooks) where TScript : Script
{
    private TScript? _defaults;

    public override bool CanCreate => create is not null;

    /// <summary>A new one, its fields at their defaults, on no entity yet.</summary>
    public new TScript Create() => create is not null ? create() : (TScript)base.CreateScript();

    private protected override Script CreateScript() => Create();

    /// <summary>A field by its name, typed: null when it has none of that name and type.</summary>
    public ScriptField<TScript, TValue>? Field<TValue>(string name) => Field(name) as ScriptField<TScript, TValue>;

    internal override bool Read(SceneReader reader, ref Utf8JsonReader json, Script script) =>
        read is not null && read(reader, ref json, (TScript)script);

    internal override void Write(SceneWriter writer, Script script)
    {
        if (write is null) return;
        write(writer, (TScript)script, _defaults ??= Create());
    }

    internal override void WriteAll(SceneWriter writer, Script script) => write?.Invoke(writer, (TScript)script, null);
}

/// <summary>Every script type, handed in by the generated code of each assembly as it loads: by its type, and by the
/// name a scene gives it. A name handed in again, by a hot reload's newer code, stands for the newer type; when either
/// code is unloaded, its types leave and the other's name stands again.</summary>
public static class ScriptTypes
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<Type, ScriptType> ByType = [];
    private static readonly Dictionary<string, ScriptType> ByName = new(StringComparer.Ordinal);
    /// <summary>Those a scene can name, in the order they were handed in.</summary>
    private static readonly List<ScriptType> Named = [];
    private static readonly FormerNames<ScriptType> ByFormerName = new();
    private static ScriptType[] _all = [];
    private static int _changes;

    /// <summary>Counts up each time a type comes or goes, as when a game's code is loaded again: whoever keeps types found by
    /// their names finds them again then.</summary>
    internal static int Changes => Volatile.Read(ref _changes);

    public static void Add(ScriptType type)
    {
        lock (Guard)
        {
            ByType[type.Type] = type;
            if (!type.Type.IsGenericTypeDefinition)
            {
                // A closed generic one is written by each project that names it: the last kept.
                ByName[type.Name] = type;
                Named.RemoveAll(known => known.Type == type.Type);
                Named.Add(type);
                ByFormerName.Add(type.Name, type.Hints, type.Type, type);
            }
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
            _changes++;
        }
        LoadedCode.WhenAnyUnloaded(type.Type, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
        {
            foreach (var type in ByType.Keys.Where(type => LoadedCode.Uses(type, assembly)).ToList()) ByType.Remove(type);
            Named.RemoveAll(type => LoadedCode.Uses(type.Type, assembly));
            ByName.Clear();
            ByFormerName.Clear();
            foreach (var type in Named)
            {
                ByName[type.Name] = type;
                ByFormerName.Add(type.Name, type.Hints, type.Type, type);
            }
            _all = [.. ByName.Values.OrderBy(known => known.Name, StringComparer.Ordinal)];
            _changes++;
        }
    }

    /// <summary>What <paramref name="script"/> is known as. A generic one is under its definition,
    /// <c>typeof(Some&lt;&gt;)</c>. One the generator did not see, such as a private nested type, has every hook
    /// called, whose base ones are empty, hears no message by <see cref="IHears{TMessage}"/>, and no scene holds it.</summary>
    public static ScriptType Of(Type script)
    {
        lock (Guard)
        {
            if (ByType.TryGetValue(script, out var found)) return found;
            if (script.IsGenericType && ByType.TryGetValue(script.GetGenericTypeDefinition(), out found)) return found;
            return ByType[script] = new ScriptType(script, script.FullName ?? script.Name, ScriptHooks.All);
        }
    }

    /// <summary>A script type, typed.</summary>
    public static ScriptType<TScript> Of<TScript>() where TScript : Script
    {
        var found = Of(typeof(TScript));
        if (found is ScriptType<TScript> typed) return typed;
        typed = new ScriptType<TScript>(found.Name, found.Hooks) { Hears = found.Hears };
        lock (Guard) ByType[typeof(TScript)] = typed;
        return typed;
    }

    /// <summary>A script type by the name a scene gives it, or gave it before it was renamed; null for none.</summary>
    public static ScriptType? Find(string name)
    {
        lock (Guard) return ByName.GetValueOrDefault(name) ?? ByFormerName.Find(name);
    }

    /// <summary>Every one a scene can name, by name.</summary>
    public static IReadOnlyList<ScriptType> All => Volatile.Read(ref _all);
}
