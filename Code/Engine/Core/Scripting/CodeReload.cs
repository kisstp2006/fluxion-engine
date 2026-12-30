// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Application;
using Fluxion.Core.Configuration;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>
/// Swaps the code a running game was built from for newer code of the same project while it runs. Every script,
/// system, world module and message handler of the older code, and the game state, becomes an object of the newer
/// code's type of the same name, with its fields kept.
/// <code>
/// var reload = new CodeReload([previousGame], [nextGame]);
/// reload.Apply(application);
/// foreach (var lost in reload.Lost) Log.Warning(lost);
/// </code>
/// <para>A field keeps its value when the newer type has a field of that name. A value of a type both codes share is
/// kept as it is. A value of the older code's type is converted:</para>
/// <list type="bullet">
/// <item>an enum by its member's name;</item>
/// <item>a struct or object field by field, each object once, so two fields that held one object still do;</item>
/// <item>an array, list or dictionary item by item, and any other collection, such as a set, a queue or a stack, made
/// again from its items; each keeps a comparer of its own;</item>
/// <item>a script type's table, or one of its fields, as the newer code's;</item>
/// <item>a delegate that calls the older code, whatever its own type, to the newer code's method of the same name.</item>
/// </list>
/// <para>A field the older type did not have keeps what the newer type's constructor gives it. A number keeps its
/// value when its field changes to another kind of number.</para>
/// <para>What cannot be carried over is let go and listed in <see cref="Lost"/>: a value that fits no field of the
/// newer type, a script, system or module whose type the newer code no longer has, and a handler whose method it no
/// longer has.</para>
/// <para>A script's waits end, because they belong to the older code. Its <c>OnStart</c> does not run again: once
/// everything is swapped, <see cref="Finish"/> runs <c>OnReloaded</c> on each script, system, game state and service
/// made again. What a script hears by <see cref="IHears{TMessage}"/> is connected again as the newer code declares.
/// The plugins' services, settings sections and systems are swapped too, and a system a plugin of the newer code
/// lists that the world lacks is added.</para>
/// <para>A component stays where it is while its fields are the same. One whose fields changed is given to its entities
/// again, its fields kept by their names; one the newer code does not have is taken off them.</para>
/// <para>What was renamed is known by the <see cref="FormerNameAttribute"/> of its type, its field or its enum's member.</para>
/// <para>What the engine holds of the older code elsewhere is swapped too: the handlers of the engine's static events,
/// of the application's frame, of the console's commands and of every setting, and the resources of the game's own types with their loaders,
/// each kept in its slot so a handle to one still names it. A setting the older code made in a static field is taken
/// out first, its value kept for the newer code's setting of the same name.</para>
/// </summary>
[RequiresUnreferencedCode(Why)]
[RequiresDynamicCode(Why)]
public sealed partial class CodeReload
{
    internal const string Why = "A reload matches the older code's types to the newer code's by name at run time, which only a build run by the JIT can do, never a NativeAOT one.";
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const BindingFlags AnyMethod = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const BindingFlags AnyConstructor = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly Assembly[] _previous;
    private readonly Dictionary<string, Assembly> _nextByName;
    private readonly Dictionary<Type, bool> _isPrevious = [];
    private readonly Dictionary<Type, Type?> _newer = [];
    private readonly Dictionary<object, object?> _remade = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, Making?> _makings = [];
    private readonly Dictionary<Type, InLine?> _inLine = [];
    private readonly List<string> _lost = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    /// <summary>The scripts, systems, states and services made again, in the order they were.</summary>
    private readonly List<object> _told = [];
    private bool _begun;

    private static readonly MethodInfo TypeOfHandle = typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle))!;
    private static readonly MethodInfo CarryValue = typeof(CodeReload).GetMethod(nameof(Carry), BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly MethodInfo ItemsInLine = typeof(CodeReload).GetMethod(nameof(ReadInLine), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo PutInLine = typeof(CodeReload).GetMethod(nameof(WriteInLine), BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly MethodInfo TypeOfObject = typeof(object).GetMethod(nameof(GetType))!;
    private static readonly MethodInfo SameType = typeof(Type).GetMethod("op_Equality", [typeof(Type), typeof(Type)])!;

    private readonly record struct FieldPair(FieldInfo Previous, FieldInfo Next);

    /// <summary>How a field's value goes over to the newer object.</summary>
    private enum Carrying
    {
        /// <summary>As it is: a value of a type both codes share that holds nothing of the older code.</summary>
        AsItIs,
        /// <summary>As it is when it is of exactly the field's type; otherwise converted, as an object of a type deriving
        /// from the field's may be the older code's.</summary>
        AsItIsWhenOfItsType,
        /// <summary>Through <see cref="TryConvert"/>.</summary>
        Converted,
    }

    /// <summary>How objects of one type of the older code are made again: as the newer type, by its constructor or not,
    /// with the copy of their fields.</summary>
    private sealed record Making(Type Next, bool ByConstructor, FieldCopy Copy);

    /// <summary>Copies an older object's fields into a newer one's: a method emitted once for each pair of types, as a
    /// reload makes many objects of few types.</summary>
    private delegate void FieldCopy(CodeReload reload, object previous, object made, string where);

    /// <param name="previous">The code running now.</param>
    /// <param name="next">The code taking its place: each assembly of the same name as one of the older.</param>
    public CodeReload(IEnumerable<Assembly> previous, IEnumerable<Assembly> next)
    {
        _previous = [.. previous];
        _nextByName = next.ToDictionary(assembly => assembly.GetName().Name!, StringComparer.Ordinal);
    }

    /// <summary>What could not be carried over, each with where it was.</summary>
    public IReadOnlyList<string> Lost => _lost;

    /// <summary>How many objects of the older code were made again in the newer.</summary>
    public int Remade { get; private set; }

    /// <summary>Swaps the older code in the application's game state, and in its world.</summary>
    public void Apply(GameApplication application)
    {
        Begin();
        application.SwapCode(this);
    }

    /// <summary>Swaps the older code in a world: its scripts, systems, modules and message handlers.</summary>
    public void Apply(GameWorld world)
    {
        Begin();
        world.SwapCode(this);
    }

    /// <summary>Once, before anything is swapped and so before the newer code makes its settings: those the older code
    /// made in its static fields are taken out, their values kept for the newer ones of the same names. Then every
    /// setting's handlers are made the newer code's.</summary>
    private void Begin()
    {
        if (_begun) return;
        _begun = true;
        const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var assembly in _previous)
            foreach (var type in TypesOf(assembly))
            {
                if (type.ContainsGenericParameters) continue;
                foreach (var field in type.GetFields(StaticFields))
                {
                    if (!typeof(CVar).IsAssignableFrom(field.FieldType)) continue;
                    try
                    {
                        if (field.GetValue(null) is CVar setting) CVars.Replaced(setting);
                    }
                    catch (TargetInvocationException failure)
                    {
                        Lose($"The settings of {type.Name} could not be read: {failure.InnerException?.Message}");
                    }
                }
            }
        CVars.SwapCode(this);
        GameApplication.SwapOpened(this);
        ScriptApiParts.SwapAdded(this);
    }

    private static Type[] TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            return [.. partly.Types.OfType<Type>()];
        }
    }

    /// <summary>A handler an engine object holds, such as an event's, with each of its methods of the older code made
    /// the newer code's method of the same name on what its target became: the handler itself when none is the older
    /// code's. A method the newer code does not have is let go, and listed in <see cref="Lost"/>.</summary>
    public TDelegate? Remake<TDelegate>(TDelegate? handler) where TDelegate : Delegate
    {
        if (handler is null) return null;
        foreach (var single in handler.GetInvocationList())
            if (single.Target is { } target && IsPrevious(target.GetType()) || single.Method.DeclaringType is { } owner && IsPrevious(owner))
                return (TDelegate?)RemakeHandler(handler, typeof(TDelegate));
        return handler;
    }

    /// <summary>Whether <paramref name="type"/> is the older code's, or made of its types, such as a list of them.</summary>
    public bool IsPrevious(Type type)
    {
        if (_isPrevious.TryGetValue(type, out var known)) return known;
        var previous = false;
        foreach (var assembly in _previous)
            if (LoadedCode.Uses(type, assembly))
            {
                previous = true;
                break;
            }
        return _isPrevious[type] = previous;
    }

    /// <summary>The newer code's type for one of the older: the type of the same name in the newer assembly of the same
    /// name, or the one that says it had that name; for a type made of older ones, such as <c>List&lt;Guard&gt;</c>, the same made of the newer. The type itself
    /// when it is not the older code's; null when the newer code has no such type.</summary>
    public Type? Newer(Type type)
    {
        if (_newer.TryGetValue(type, out var known)) return known;
        Type? found;
        if (!IsPrevious(type)) found = type;
        else if (type.IsByRef) found = Newer(type.GetElementType()!)?.MakeByRefType();
        else if (type.IsArray)
        {
            var element = Newer(type.GetElementType()!);
            found = element is null ? null : type.IsSZArray ? element.MakeArrayType() : element.MakeArrayType(type.GetArrayRank());
        }
        else if (type.IsConstructedGenericType)
        {
            var definition = Newer(type.GetGenericTypeDefinition());
            var arguments = Array.ConvertAll(type.GenericTypeArguments, Newer);
            found = definition is null || Array.IndexOf(arguments, null) >= 0 ? null : definition.MakeGenericType(arguments!);
        }
        else if (type.HasElementType || type.FullName is null) found = null;
        else found = _nextByName.TryGetValue(type.Assembly.GetName().Name!, out var next) ? next.GetType(type.FullName, throwOnError: false) ?? Renamed(next, type) : null;
        return _newer[type] = found;
    }

    /// <summary>The newer code's object for one of the older, made once with its fields kept. The object itself when it
    /// is not the older code's; null when the newer code has no type for it.</summary>
    public object? Remake(object previous)
    {
        var type = previous.GetType();
        if (!IsPrevious(type)) return previous;
        ref var remembered = ref CollectionsMarshal.GetValueRefOrAddDefault(_remade, previous, out var known);
        if (known) return remembered;
        if (MakingOf(type) is not { } making)
        {
            Lose($"{type.FullName} does not exist in the new code.");
            return null;
        }
        var made = Make(making.Next, making.ByConstructor);
        // Known before its fields are: an object that refers back to itself finds what it became.
        remembered = made;
        making.Copy(this, previous, made, making.Next.Name);
        Remade++;
        if (made is Script or GameSystem or GameState or GameService) _told.Add(made);
        return made;
    }

    /// <summary>Tells each script, system, game state and service made again that it was, in the order they were made:
    /// its <c>OnReloaded</c>. What one throws is lost with where, and the others are told still.</summary>
    public void Finish()
    {
        foreach (var made in _told)
        {
            try
            {
                switch (made)
                {
                    case Script script: script.RunReloaded(); break;
                    case GameSystem system: system.RunReloaded(); break;
                    case GameState state: state.RunReloaded(); break;
                    case GameService service: service.RunReloaded(); break;
                }
            }
            catch (Exception failure)
            {
                Lose($"OnReloaded of {made.GetType().Name} threw an exception: {failure.Message}");
            }
        }
        _told.Clear();
    }

    private Making? MakingOf(Type previous)
    {
        if (_makings.TryGetValue(previous, out var known)) return known;
        return _makings[previous] = Newer(previous) is { } next ? new Making(next, MadeByConstructor(next), Emit(previous, next)) : null;
    }

    private static bool MadeByConstructor(Type type) => type.GetConstructor(AnyConstructor, Type.EmptyTypes) is not null;

    /// <summary>Makes room to remember <paramref name="count"/> more objects made again.</summary>
    internal void Expect(int count) => _remade.EnsureCapacity(_remade.Count + count);

    /// <summary>Says what was let go, and where: once, however many things it was let go of.</summary>
    internal void Lose(string what)
    {
        if (_said.Add(what)) _lost.Add(what);
    }

    /// <summary>An object of the newer code as its constructor makes it, so a field the older type did not have gets
    /// its own first value; one whose constructor needs arguments, or throws, with every field empty.</summary>
    private object Make(Type type, bool byConstructor)
    {
        if (!byConstructor) return RuntimeHelpers.GetUninitializedObject(type);
        try
        {
            return Activator.CreateInstance(type, nonPublic: true)!;
        }
        catch (TargetInvocationException failure)
        {
            Lose($"The constructor of {type.Name} threw {failure.InnerException?.GetType().Name}. Its fields are empty.");
            return RuntimeHelpers.GetUninitializedObject(type);
        }
    }

    /// <summary>How a field's value goes over, as <see cref="TryConvert"/> would carry it but without asking it for the
    /// values it leaves as they are: those of a type both codes share, other than a script type's table, a handler and a
    /// list that may hold objects of the older code.</summary>
    private Carrying CarryingOf(FieldPair pair)
    {
        var type = pair.Next.FieldType;
        if (type != pair.Previous.FieldType || IsPrevious(type)) return Carrying.Converted;
        if (type.IsValueType || type.IsPointer || type.IsFunctionPointer) return Carrying.AsItIs;
        if (type == typeof(ScriptType) || typeof(Delegate).IsAssignableFrom(type) || IsCollection(type) && MayHoldPrevious(type))
            return Carrying.Converted;
        return type.IsSealed ? Carrying.AsItIs : Carrying.AsItIsWhenOfItsType;
    }

    /// <summary>The copy for one pair of types, field by field as <see cref="CarryingOf"/> says. A struct is copied inside
    /// its box.</summary>
    private FieldCopy Emit(Type previous, Type next)
    {
        // Owned by the newer type: made at once, and let go with its code.
        var method = new DynamicMethod($"Carry{next.Name}", null, [typeof(CodeReload), typeof(object), typeof(object), typeof(string)], next.IsValueType ? typeof(CodeReload) : next, skipVisibility: true);
        var code = method.GetILGenerator();
        var older = Unboxed(code, OpCodes.Ldarg_1, previous);
        var newer = Unboxed(code, OpCodes.Ldarg_2, next);
        foreach (var pair in PairsOf(previous, next))
        {
            var carrying = CarryingOf(pair);
            if (carrying == Carrying.Converted)
            {
                StoreConverted(code, older, newer, pair);
                continue;
            }
            var value = code.DeclareLocal(pair.Previous.FieldType);
            code.Emit(OpCodes.Ldloc, older);
            code.Emit(OpCodes.Ldfld, pair.Previous);
            code.Emit(OpCodes.Stloc, value);
            var done = code.DefineLabel();
            if (carrying == Carrying.AsItIsWhenOfItsType)
            {
                var asItIs = code.DefineLabel();
                code.Emit(OpCodes.Ldloc, value);
                code.Emit(OpCodes.Brfalse, asItIs);
                code.Emit(OpCodes.Ldloc, value);
                code.Emit(OpCodes.Call, TypeOfObject);
                code.Emit(OpCodes.Ldtoken, pair.Next.FieldType);
                code.Emit(OpCodes.Call, TypeOfHandle);
                code.Emit(OpCodes.Call, SameType);
                code.Emit(OpCodes.Brtrue, asItIs);
                StoreConverted(code, older, newer, pair);
                code.Emit(OpCodes.Br, done);
                code.MarkLabel(asItIs);
            }
            code.Emit(OpCodes.Ldloc, newer);
            code.Emit(OpCodes.Ldloc, value);
            code.Emit(OpCodes.Stfld, pair.Next);
            code.MarkLabel(done);
        }
        code.Emit(OpCodes.Ret);
        return method.CreateDelegate<FieldCopy>();
    }

    /// <summary><c>made.field = reload.Carry(previous.field, made.field, typeof(field), where, "field")</c>.</summary>
    private static void StoreConverted(ILGenerator code, LocalBuilder older, LocalBuilder newer, FieldPair pair)
    {
        code.Emit(OpCodes.Ldloc, newer);
        code.Emit(OpCodes.Ldarg_0);
        Boxed(code, older, pair.Previous);
        Boxed(code, newer, pair.Next);
        code.Emit(OpCodes.Ldtoken, pair.Next.FieldType);
        code.Emit(OpCodes.Call, TypeOfHandle);
        code.Emit(OpCodes.Ldarg_3);
        code.Emit(OpCodes.Ldstr, pair.Next.Name);
        code.Emit(OpCodes.Call, CarryValue);
        code.Emit(OpCodes.Unbox_Any, pair.Next.FieldType);
        code.Emit(OpCodes.Stfld, pair.Next);
    }

    /// <summary>An argument as its type: the object, or a struct's place inside its box.</summary>
    private static LocalBuilder Unboxed(ILGenerator code, OpCode argument, Type type)
    {
        var local = code.DeclareLocal(type.IsValueType ? type.MakeByRefType() : type);
        code.Emit(argument);
        code.Emit(type.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, type);
        code.Emit(OpCodes.Stloc, local);
        return local;
    }

    private static void Boxed(ILGenerator code, LocalBuilder owner, FieldInfo field)
    {
        code.Emit(OpCodes.Ldloc, owner);
        code.Emit(OpCodes.Ldfld, field);
        if (field.FieldType.IsValueType) code.Emit(OpCodes.Box, field.FieldType);
    }

    /// <summary>An older field's value as the newer field's, or what the newer field holds when it cannot be one.</summary>
    internal object? Carry(object? value, object? otherwise, Type target, string where, string field)
    {
        if (TryConvert(value, target, out var converted)) return converted;
        Lose($"{where}.{field}: The value is not of type {target.Name} in the new code and was reset.");
        return otherwise;
    }

    /// <summary>The fields of the newer type the older had, by name, at each level of their bases: the engine's own
    /// base classes, the same type in both codes, pair with themselves.</summary>
    private FieldPair[] PairsOf(Type previous, Type next)
    {
        var olderLevels = new Dictionary<string, Type>(StringComparer.Ordinal);
        for (var level = previous; level is not null && level != typeof(object); level = level.BaseType) olderLevels.TryAdd(LevelName(Newer(level) ?? level), level);
        var pairs = new List<FieldPair>();
        for (var level = next; level is not null && level != typeof(object); level = level.BaseType)
        {
            if (!olderLevels.TryGetValue(LevelName(level), out var older)) continue;
            var olderFields = older.GetFields(InstanceFields).ToDictionary(NameOf, StringComparer.Ordinal);
            var left = older == level ? [] : new HashSet<FieldInfo>(olderFields.Values.Where(IsForAll));
            var isOneNew = false;
            foreach (var field in level.GetFields(InstanceFields))
            {
                if (field.IsDefined(typeof(NotCarriedOverAttribute), inherit: false)) continue;
                if (OlderOf(field, olderFields) is not { } olderField)
                {
                    isOneNew |= IsForAll(field);
                    continue;
                }
                left.Remove(olderField);
                if (field.FieldType == olderField.FieldType || !IsAddress(field.FieldType) && !IsAddress(olderField.FieldType)) pairs.Add(new FieldPair(olderField, field));
            }
            // Only where another field came may it have been renamed; one that was only deleted is not worth a word.
            if (!isOneNew) continue;
            foreach (var field in left)
                Lose($"{level.Name}.{NameOf(field)} does not exist in the new code. Its value was discarded. To keep it, add [FormerName(\"{NameOf(field)}\")] to the field that replaces it.");
        }
        return [.. pairs];
    }

    private static bool IsAddress(Type type) => type.IsPointer || type.IsFunctionPointer || type.IsByRefLike;

    private static string LevelName(Type level) =>
        (level.IsConstructedGenericType ? level.GetGenericTypeDefinition().FullName : level.FullName) ?? level.Name;

    /// <summary><paramref name="value"/> as a value of <paramref name="target"/>, a type of the newer code: false when it
    /// cannot be one.</summary>
    internal bool TryConvert(object? value, Type target, out object? converted)
    {
        converted = value;
        if (value is null) return !target.IsValueType || Nullable.GetUnderlyingType(target) is not null;
        // A script type's table is its code's: the newer code's own stands in its place.
        if (value is ScriptType table)
        {
            converted = Newer(table.Type) is { } newerScript ? ScriptTypes.Of(newerScript) : null;
            return true;
        }
        if (value is ScriptField field && IsPrevious(value.GetType()))
        {
            converted = Newer(value.GetType().GenericTypeArguments[0]) is { } newerScript
                ? ScriptTypes.Of(newerScript).Fields.FirstOrDefault(newer => newer.Member == field.Member && target.IsInstanceOfType(newer))
                : null;
            return converted is not null;
        }
        var type = value.GetType();
        // A handler is the older code's when its type, a method or an object it calls is.
        if (value is Delegate handler && (IsPrevious(type) || CallsPrevious(handler)))
        {
            converted = RemakeHandler(handler, target.IsSubclassOf(typeof(Delegate)) ? target : Newer(type));
            return converted is not null;
        }
        if (!IsPrevious(type))
        {
            if (target.IsInstanceOfType(value))
            {
                if (value is IList shared && MayHoldPrevious(type)) RemakeItems(shared);
                else if (value is IDictionary entries && MayHoldPrevious(type)) RemakeEntries(entries);
                return true;
            }
            return TryNumber(value, target, out converted);
        }
        var newer = Newer(type);
        if (newer is null) return false;
        if (type.IsEnum) converted = NewerMember(value, newer);
        else if (value is Array items)
        {
            var element = newer.GetElementType()!;
            var array = Array.CreateInstance(element, items.Length);
            for (var index = 0; index < items.Length; index++)
                if (TryConvert(items.GetValue(index), element, out var item)) array.SetValue(item, index);
                else Lose($"An item of {element.Name}[] does not fit {element.Name} in the new code and was discarded.");
            converted = array;
        }
        else if (value is IDictionary dictionary && MadeEmpty(value, newer) is IDictionary madeDictionary)
        {
            var (key, entry) = ItemTypes(newer, 2);
            foreach (DictionaryEntry pair in dictionary)
                if (TryConvert(pair.Key, key, out var madeKey) && madeKey is not null && TryConvert(pair.Value, entry, out var madeValue))
                    madeDictionary[madeKey] = madeValue;
                else Lose($"An entry of {newer.Name} does not fit the new code and was discarded.");
            converted = madeDictionary;
        }
        else if (value is IList list && MadeEmpty(value, newer) is IList madeList)
        {
            var (element, _) = ItemTypes(newer, 1);
            foreach (var item in list)
                if (TryConvert(item, element, out var madeItem)) madeList.Add(madeItem);
                else Lose($"An item of {newer.Name} does not fit {element.Name} in the new code and was discarded.");
            converted = madeList;
        }
        // Another object of a type the engine or .NET made of the older code's types holds what only its own code knows how
        // to make again, such as a set's hashes: a collection is made from its items, anything else let go. A struct of
        // theirs, such as a resource's handle, is data, copied field by field as the game's own.
        else if (type.IsConstructedGenericType && !type.IsValueType && !IsPrevious(type.GetGenericTypeDefinition()))
            converted = value is IEnumerable collection ? Rebuilt(collection, newer) : null;
        // A handle to an entity's component holds the component's number, which the newer type has another of.
        else if (value is IComponentHandle handle)
            converted = Activator.CreateInstance(newer, BindingFlags.Instance | BindingFlags.NonPublic, null, [handle.Entity], null);
        else if (InLineOf(type, newer) is { } inLine)
        {
            converted = Make(newer, MadeByConstructor(newer));
            inLine.Write(converted, inLine.Read(value, inLine.Count));
        }
        else if (type.IsValueType)
        {
            var making = MakingOf(type)!;
            var made = Make(newer, making.ByConstructor);
            making.Copy(this, value, made, newer.Name);
            converted = made;
        }
        else converted = Remake(value);
        return converted is not null && target.IsInstanceOfType(converted);
    }

    /// <summary>How the items that a struct holds in line, one after another, go over to the newer code's. What reads is made for the older type
    /// and what writes for the newer: one made for both would hold the older code as long as the newer lives.</summary>
    private sealed record InLine(int Count, Func<object, int, Array> Read, Action<object, Array> Write);

    private InLine? InLineOf(Type previous, Type next)
    {
        if (_inLine.TryGetValue(previous, out var known)) return known;
        var count = Math.Min(LengthOf(previous), LengthOf(next));
        return _inLine[previous] = count == 0 ? null : new InLine(count,
            ItemsInLine.MakeGenericMethod(previous, ItemOf(previous)).CreateDelegate<Func<object, int, Array>>(),
            PutInLine.MakeGenericMethod(next, ItemOf(next)).CreateDelegate<Action<object, Array>>(this));

        static int LengthOf(Type type) => type.GetCustomAttribute<InlineArrayAttribute>()?.Length ?? 0;
        static Type ItemOf(Type inLine) => inLine.GetFields(InstanceFields)[0].FieldType;
    }

    private static Array ReadInLine<TInLine, TItem>(object previous, int count) where TInLine : struct =>
        MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<TInLine, TItem>(ref Unsafe.Unbox<TInLine>(previous)), count).ToArray();

    private void WriteInLine<TInLine, TItem>(object made, Array items) where TInLine : struct
    {
        var into = MemoryMarshal.CreateSpan(ref Unsafe.As<TInLine, TItem>(ref Unsafe.Unbox<TInLine>(made)), items.Length);
        if (items is TItem[] same) same.CopyTo(into);
        else
            for (var index = 0; index < items.Length; index++)
                if (TryConvert(items.GetValue(index), typeof(TItem), out var item)) into[index] = (TItem)item!;
                else Lose($"An item of {typeof(TInLine).Name} does not fit {typeof(TItem).Name} in the new code and was discarded.");
    }

    /// <summary>An empty collection of the newer type, with the older one's comparer when it has one of its own.</summary>
    private object MadeEmpty(object previous, Type newer)
    {
        if (ComparerOf(previous) is { } comparer)
            try
            {
                return Activator.CreateInstance(newer, comparer)!;
            }
            catch (MissingMethodException)
            {
                Lose($"{newer.Name} could not keep its comparer {comparer.GetType().Name}.");
            }
        return Make(newer, MadeByConstructor(newer));
    }

    /// <summary>A collection neither a list nor a dictionary, such as a set, a queue or a stack, made again by the newer
    /// type's constructor taking its items, each converted, and its comparer when it has one of its own. Null when the
    /// newer type has no such constructor.</summary>
    private object? Rebuilt(IEnumerable previous, Type newer)
    {
        var enumerable = newer.GetInterfaces().FirstOrDefault(contract => contract.IsConstructedGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        if (enumerable is null) return null;
        var element = enumerable.GenericTypeArguments[0];
        var converted = new List<object?>();
        foreach (var item in previous)
            if (TryConvert(item, element, out var made)) converted.Add(made);
            else Lose($"An item of {newer.Name} does not fit {element.Name} in the new code and was discarded.");
        var items = Array.CreateInstance(element, converted.Count);
        for (var index = 0; index < items.Length; index++) items.SetValue(converted[index], index);
        // A stack gives its items from the top and is made from them bottom first.
        if (newer.GetGenericTypeDefinition() == typeof(Stack<>)) Array.Reverse(items);
        try
        {
            return ComparerOf(previous) is { } comparer ? Activator.CreateInstance(newer, items, comparer) : Activator.CreateInstance(newer, items);
        }
        catch (MissingMethodException)
        {
            return null;
        }
    }

    /// <summary>The comparer a collection was made with, as the newer code's: null when it has none, or compares the
    /// older code's items as their own type does, which the newer type's own default does too.</summary>
    private object? ComparerOf(object collection)
    {
        if (collection.GetType().GetProperty("Comparer", BindingFlags.Instance | BindingFlags.Public)?.GetValue(collection) is not { } comparer) return null;
        var type = comparer.GetType();
        if (!IsPrevious(type)) return comparer;
        return type.IsConstructedGenericType && !IsPrevious(type.GetGenericTypeDefinition()) ? null : Remake(comparer);
    }

    /// <summary>A generic collection's item types: its type arguments, or <c>object</c> for those it does not
    /// give.</summary>
    private static (Type First, Type Second) ItemTypes(Type collection, int count)
    {
        var arguments = collection.IsConstructedGenericType ? collection.GenericTypeArguments : [];
        return (arguments.Length >= count ? arguments[0] : typeof(object), arguments.Length >= 2 ? arguments[1] : typeof(object));
    }

    /// <summary>A number whose field changed to another kind of number: <c>int</c> to <c>float</c>.</summary>
    private static bool TryNumber(object value, Type target, out object? converted)
    {
        converted = null;
        target = Nullable.GetUnderlyingType(target) ?? target;
        if (!target.IsPrimitive || target == typeof(bool) || target == typeof(char) || value is not IConvertible || value is bool or char) return false;
        try
        {
            converted = Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static bool IsCollection(Type type) => typeof(IList).IsAssignableFrom(type) || typeof(IDictionary).IsAssignableFrom(type);

    /// <summary>Whether a list or dictionary both codes share, such as <c>List&lt;Script&gt;</c>, may hold objects of the
    /// older code: its items, or a dictionary's values.</summary>
    private static bool MayHoldPrevious(Type collection)
    {
        var item = collection.IsArray ? collection.GetElementType()! : collection.IsConstructedGenericType ? collection.GenericTypeArguments[^1] : typeof(object);
        return !item.IsValueType && !item.IsSealed;
    }

    private void RemakeItems(IList shared)
    {
        if (shared.IsReadOnly && shared is not Array) return;
        for (var index = 0; index < shared.Count; index++)
            if (shared[index] is { } item && IsPrevious(item.GetType()))
                shared[index] = Remake(item);
    }

    private bool CallsPrevious(Delegate handler)
    {
        foreach (var single in handler.GetInvocationList())
            if (single.Method.DeclaringType is { } owner && IsPrevious(owner) || single.Target is { } receiver && IsPrevious(receiver.GetType()))
                return true;
        return false;
    }

    private void RemakeEntries(IDictionary shared)
    {
        if (shared.IsReadOnly) return;
        foreach (var key in shared.Keys.Cast<object>().ToList())
            if (shared[key] is { } item && IsPrevious(item.GetType()))
                shared[key] = Remake(item);
    }

    /// <summary>A handler of the older code as the newer code's method of the same name, on what its target became.
    /// Each method of a multicast one alike; one the newer code has no method for is let go.</summary>
    internal Delegate? RemakeHandler(Delegate handler, Type? delegateType)
    {
        if (delegateType is null)
        {
            Lose($"The type of handler {handler.GetType().Name} does not exist in the new code.");
            return null;
        }
        Delegate? made = null;
        foreach (var single in handler.GetInvocationList())
        {
            var method = single.Method;
            var declaring = method.DeclaringType is { } owner ? Newer(owner) : null;
            object? receiver = null;
            if (single.Target is not null && !TryConvert(single.Target, declaring ?? typeof(object), out receiver)) receiver = null;
            var parameters = Array.ConvertAll(method.GetParameters(), parameter => Newer(parameter.ParameterType));
            var found = declaring is null || method.IsGenericMethod || Array.IndexOf(parameters, null) >= 0 || (single.Target is not null && receiver is null)
                ? null
                : declaring.GetMethod(method.Name, AnyMethod, parameters!);
            var remade = found is null ? null : Delegate.CreateDelegate(delegateType, method.IsStatic ? null : receiver, found, throwOnBindFailure: false);
            if (remade is null) Lose($"Handler {method.DeclaringType?.Name}.{method.Name} does not exist in the new code.");
            else made = Delegate.Combine(made, remade);
        }
        return made;
    }
}

/// <summary>An engine field a reload leaves as the newer object's constructor makes it, as it records what belongs to
/// the older code: a script's table, or what it hears.</summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class NotCarriedOverAttribute : Attribute;
