// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Animation.Clips;
using Fluxion.Core.Graphics;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The bytes of a script's field from a value that has a way to another.</summary>
internal static class ScriptValues
{
    /// <summary>The kind of value a field of the type holds; none for one that goes from one value to the next at once.</summary>
    public static ValueKind KindOf(Type type)
    {
        if (type == typeof(Vector2)) return ValueKind.Vector2;
        if (type == typeof(Vector3)) return ValueKind.Vector3;
        if (type == typeof(Vector4)) return ValueKind.Vector4;
        if (type == typeof(Quaternion)) return ValueKind.Rotation;
        if (type == typeof(Color)) return ValueKind.Color;
        return !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Double ? ValueKind.Number : ValueKind.None;
    }

    /// <summary>Whether a field of the type holds whole numbers only.</summary>
    public static bool IsWhole(Type type) => KindOf(type) == ValueKind.Number && Type.GetTypeCode(type) < TypeCode.Single;

    /// <summary>The value in the bytes of a field of the type, which holds one of that kind.</summary>
    public static TrackValue Read(Type type, ValueKind kind, ReadOnlySpan<byte> bytes)
    {
        if (kind != ValueKind.Number)
        {
            var numbers = Vector4.Zero;
            bytes.CopyTo(MemoryMarshal.AsBytes(new Span<Vector4>(ref numbers)));
            return TrackValue.Raw(kind, numbers);
        }
        return TrackValue.Of(Type.GetTypeCode(type) switch
        {
            TypeCode.Double => (float)MemoryMarshal.Read<double>(bytes),
            TypeCode.Single => MemoryMarshal.Read<float>(bytes),
            TypeCode.SByte => (sbyte)bytes[0],
            TypeCode.Byte => bytes[0],
            TypeCode.Int16 => MemoryMarshal.Read<short>(bytes),
            TypeCode.UInt16 => MemoryMarshal.Read<ushort>(bytes),
            TypeCode.Int32 => MemoryMarshal.Read<int>(bytes),
            TypeCode.UInt32 => MemoryMarshal.Read<uint>(bytes),
            TypeCode.Int64 => MemoryMarshal.Read<long>(bytes),
            _ => MemoryMarshal.Read<ulong>(bytes),
        });
    }

    /// <summary>Writes a value into the bytes of a field of the type: to one of whole numbers the nearest that it can hold.</summary>
    public static void Write(Type type, in TrackValue value, Span<byte> bytes)
    {
        if (value.Kind != ValueKind.Number)
        {
            var numbers = value.Data;
            MemoryMarshal.AsBytes(new ReadOnlySpan<Vector4>(in numbers))[..bytes.Length].CopyTo(bytes);
            return;
        }
        var number = value.Number;
        var nearest = Math.Round((double)number);
        switch (Type.GetTypeCode(type))
        {
            case TypeCode.Double: MemoryMarshal.Write(bytes, (double)number); break;
            case TypeCode.Single: MemoryMarshal.Write(bytes, number); break;
            case TypeCode.SByte: MemoryMarshal.Write(bytes, sbyte.CreateSaturating(nearest)); break;
            case TypeCode.Byte: MemoryMarshal.Write(bytes, byte.CreateSaturating(nearest)); break;
            case TypeCode.Int16: MemoryMarshal.Write(bytes, short.CreateSaturating(nearest)); break;
            case TypeCode.UInt16: MemoryMarshal.Write(bytes, ushort.CreateSaturating(nearest)); break;
            case TypeCode.Int32: MemoryMarshal.Write(bytes, int.CreateSaturating(nearest)); break;
            case TypeCode.UInt32: MemoryMarshal.Write(bytes, uint.CreateSaturating(nearest)); break;
            case TypeCode.Int64: MemoryMarshal.Write(bytes, long.CreateSaturating(nearest)); break;
            default: MemoryMarshal.Write(bytes, ulong.CreateSaturating(nearest)); break;
        }
    }
}
