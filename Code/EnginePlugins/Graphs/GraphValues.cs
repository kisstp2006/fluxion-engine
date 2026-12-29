// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>What C# gives a graph and is given by it: a value of C#'s laid out as the graph's type has it, and back.</summary>
internal static unsafe class GraphValues
{
    /// <summary>Whether a <typeparamref name="T"/> lies in memory just as a value of <paramref name="type"/>, and is copied as it is.</summary>
    public static bool IsAlike<T>(string type) => Named<T>.Name == type;

    /// <summary>A type's name in the scripting API: with the type it is in, <c>Timer.Timeout</c>.</summary>
    private static string NameOf(Type clr) => ApiTypeNames.OfNumber(clr) ?? (clr.DeclaringType is { } outer ? $"{NameOf(outer)}.{clr.Name}" : clr.Name);

    // Worked out once: a graph may be read in each frame.
    private static class Named<T>
    {
        public static readonly string? Name = RuntimeHelpers.IsReferenceOrContainsReferences<T>() ? null : NameOf(typeof(T));
    }

    /// <summary>Writes a value over <paramref name="into"/>, which is all nought: null, or what the type takes when it is none of it. A text
    /// is kept by <paramref name="texts"/>.</summary>
    public static string? Write(ReflectType type, object? value, byte* into, List<nint> texts)
    {
        var isThing = type.Name == HandleName;
        switch (value)
        {
            case null: return isThing || type.Kind == ReflectKind.String || GraphLists.Named(type.Name) is not null ? null : Takes(type);
            case string text when type.Kind == ReflectKind.String:
                var bytes = Encoding.UTF8.GetByteCount(text);
                var at = (byte*)NativeMemory.Alloc((nuint)bytes + 1);
                texts.Add((nint)at);
                *(ReflectStr*)into = new ReflectStr(at, (nuint)Encoding.UTF8.GetBytes(text, new Span<byte>(at, bytes)));
                return null;
            case Entity thing when isThing: return Put(into, thing.Id.Value);
            case EntityId id when isThing: return Put(into, id.Value);
        }
        if (GraphLists.Named(type.Name) is { } list) return list.HandleOf(value) is { } handle ? Put(into, handle) : Takes(type);
        if (value is ValueType && NameOf(value.GetType()) == type.Name && RuntimeHelpers.SizeOf(value.GetType().TypeHandle) == type.Size) return Copy(value, into, type.Size);
        return IsNumber(value) ? WriteNumber(type, value, into) : Takes(type);
    }

    /// <summary>A thing and a text as the graphs' types name them.</summary>
    internal const string HandleName = "fx_scripting_handle", TextName = "ReflectStr";

    /// <summary>What a type takes, to be said.</summary>
    public static string Takes(ReflectType type) => type.Name == HandleName ? "a thing" : type.Kind switch
    {
        ReflectKind.String => "a text",
        ReflectKind.Bool => "true or false",
        ReflectKind.Float => "a number",
        ReflectKind.Int when GraphLists.Named(type.Name) is { } list => $"a {list.Title}",
        ReflectKind.Int => "a whole number",
        _ => $"a {type.Name}",
    };

    private static bool IsNumber(object value) => value is Enum || Type.GetTypeCode(value.GetType()) is >= TypeCode.SByte and <= TypeCode.Decimal;

    /// <summary>A number of another sort, where nothing of it is lost but a fraction's last places: 2 or 2.5 for a float, 2 for a long or a member of an enum.</summary>
    private static string? WriteNumber(ReflectType type, object value, byte* into)
    {
        if (type.Kind == ReflectKind.Float)
        {
            var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return type.Size == sizeof(float) ? Put(into, (float)number) : Put(into, number);
        }
        if (type.Kind is not (ReflectKind.Int or ReflectKind.Enum) || value is float or double or decimal) return Takes(type);
        var whole = value is ulong large ? large : (Int128)Convert.ToInt64(value, CultureInfo.InvariantCulture);
        var bits = type.Size * 8;
        // An enum takes the number of any of its members; what it is made of is not asked.
        var isSigned = type.Kind == ReflectKind.Enum ? whole < 0 : type.Name is "sbyte" or "short" or "int" or "long";
        var (least, most) = isSigned ? (-(Int128.One << bits - 1), (Int128.One << bits - 1) - 1) : (Int128.Zero, (Int128.One << bits) - 1);
        if (whole < least || whole > most) return $"{Takes(type)} from {least} to {most}";
        new ReadOnlySpan<byte>(&whole, type.Size).CopyTo(new Span<byte>(into, type.Size));
        return null;
    }

    /// <summary>The next place that is a multiple of <paramref name="alignment"/>.</summary>
    public static int Aligned(int at, int alignment) => (at + alignment - 1) / alignment * alignment;

    private static string? Put<T>(byte* into, T value) where T : unmanaged
    {
        Unsafe.WriteUnaligned(into, value);
        return null;
    }

    /// <summary>A struct in its box, copied as it lies there.</summary>
    private static string? Copy(object box, byte* into, int size)
    {
        ref var first = ref Unsafe.As<Box>(box).First;
        MemoryMarshal.CreateReadOnlySpan(ref first, size).CopyTo(new Span<byte>(into, size));
        return null;
    }

    private sealed class Box
    {
        public byte First;
    }

    /// <summary>Reads a value as a <typeparamref name="T"/>; false where it is none.</summary>
    /// <param name="type">The value's type by its name.</param>
    public static bool TryRead<T>(string type, void* at, GameWorld world, out T value)
    {
        value = default!;
        if (IsAlike<T>(type))
        {
            value = Unsafe.ReadUnaligned<T>(at);
            return true;
        }
        if (typeof(T) == typeof(string) && type == TextName) value = (T)(object)((ReflectStr*)at)->ToString();
        else if (typeof(T) == typeof(Entity) && type == HandleName)
        {
            var thing = *(ulong*)at is 0 ? default : world.EntityOf(new EntityId(*(ulong*)at));
            value = Unsafe.As<Entity, T>(ref thing);
        }
        else if (GraphLists.Named(type)?.Held(world.Lists, *(ulong*)at) is T list) value = list;
        else return false;
        return true;
    }
}
