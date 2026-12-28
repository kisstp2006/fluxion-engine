// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;

namespace Fluxion.Animation.Evaluation;

/// <summary>
/// A property a track names, found in its component's schema: <c>Transform3D.position</c>, a part of one,
/// <c>Sprite.tint.a</c>, an element, <c>Expressions3D.custom[2]</c>, or several of one component that a vector's parts
/// go to in turn, <c>Transform2D.x,y</c>. Each part is at its place in the component's bytes, as the schema lays them
/// out: a float, a struct or array of floats (a vector, a rotation, a colour), an integer, a flag or an enum, which
/// takes a name by its member's.
/// </summary>
public sealed unsafe class PropertyField
{
    private enum PartKind : byte { Floats, Double, Integer, Flag, Enum }

    private readonly record struct Part(int Offset, PartKind Kind, int Count, int Bytes, bool Signed, IReadOnlyList<string>? Members, bool Colour = false);

    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, (PropertyField? Field, TrackProblem Problem)> Known = new(StringComparer.Ordinal);
    private const int BitsPerByte = 8;
    private const int SingleBits = 32, DoubleBits = 64, EntityBytes = 8;

    private readonly SceneComponent _component;
    private readonly Part[] _parts;

    private PropertyField(SceneComponent component, Part[] parts, ValueKind kind)
    {
        _component = component;
        _parts = parts;
        Kind = kind;
    }

    /// <summary>The kind of value it holds: a number, a vector of as many numbers as its parts have, a rotation or a
    /// colour of four, a flag, or a name for an enum.</summary>
    public ValueKind Kind { get; }

    /// <summary>The component it is a part of.</summary>
    public SceneComponent Component => _component;

    /// <summary>The field <paramref name="property"/> names, found once and kept; null for one no component has.</summary>
    public static PropertyField? Resolve(string property) => Resolve(property, out _);

    /// <summary>The same, with why there is none.</summary>
    public static PropertyField? Resolve(string property, out TrackProblem problem)
    {
        lock (Guard)
        {
            if (!Known.TryGetValue(property, out var known)) Known[property] = known = (Find(property, out problem), problem);
            problem = known.Problem;
            return known.Field;
        }
    }

    private static PropertyField? Find(string property, out TrackProblem problem)
    {
        problem = TrackProblem.UnknownComponent;
        var dot = property.IndexOf('.');
        if (dot <= 0 || SceneComponents.Find(property.AsSpan(0, dot)) is not { Schema: { } schema } component) return null;
        var parts = new List<Part>();
        foreach (var path in property[(dot + 1)..].Split(','))
        {
            if (PartOf(schema, path.Trim(), out problem) is not { } part) return null;
            parts.Add(part);
        }
        return new PropertyField(component, [.. parts], KindOf(parts));
    }

    private static ValueKind KindOf(List<Part> parts)
    {
        if (parts.Count == 1 && parts[0].Kind == PartKind.Flag) return ValueKind.Flag;
        if (parts.Count == 1 && parts[0].Kind == PartKind.Enum) return ValueKind.Name;
        var numbers = 0;
        foreach (var part in parts) numbers += part.Count;
        return numbers switch
        {
            1 => ValueKind.Number,
            2 => ValueKind.Vector2,
            3 => ValueKind.Vector3,
            _ => parts.Count == 1 && parts[0].Colour ? ValueKind.Color : ValueKind.Rotation,
        };
    }

    /// <summary>The part a path of field names leads to from <paramref name="root"/>, with its place.</summary>
    private static Part? PartOf(SchemaType root, string path, out TrackProblem problem)
    {
        problem = TrackProblem.NoField;
        var type = root;
        var offset = 0;
        foreach (var step in path.Split('.'))
        {
            var name = step;
            var element = -1;
            var bracket = step.IndexOf('[');
            if (bracket > 0 && step.EndsWith(']'))
            {
                if (!int.TryParse(step.AsSpan(bracket + 1, step.Length - bracket - 2), out element)) return null;
                name = step[..bracket];
            }
            if (type.Kind != SchemaKind.Struct) return null;
            var found = false;
            var at = 0;
            foreach (var field in type.Fields)
            {
                var (size, alignment) = LayoutOf(field.Type);
                at = AlignUp(at, alignment);
                if (field.Name == name)
                {
                    offset += at;
                    type = field.Type;
                    found = true;
                    break;
                }
                at += size;
            }
            if (!found) return null;
            if (element >= 0)
            {
                if (type.Kind != SchemaKind.Array || element >= type.Length) return null;
                type = type.Element!;
                offset += element * LayoutOf(type).Size;
            }
        }
        var leaf = LeafOf(type, offset);
        problem = leaf is null ? TrackProblem.CannotMove : TrackProblem.None;
        return leaf;
    }

    private static Part? LeafOf(SchemaType type, int offset)
    {
        switch (type.Kind)
        {
            case SchemaKind.Float when type.Bits == SingleBits:
                return new Part(offset, PartKind.Floats, 1, sizeof(float), false, null);
            case SchemaKind.Float when type.Bits == DoubleBits:
                return new Part(offset, PartKind.Double, 1, sizeof(double), false, null);
            case SchemaKind.Int or SchemaKind.UInt:
                var bytes = IntegerBytes(type.Bits);
                return bytes <= sizeof(long) ? new Part(offset, PartKind.Integer, 1, bytes, type.Kind == SchemaKind.Int, null) : null;
            case SchemaKind.Bool:
                return new Part(offset, PartKind.Flag, 1, 1, false, null);
            case SchemaKind.Enum:
                return new Part(offset, PartKind.Enum, 1, IntegerBytes(type.Bits), type.SignedTag, type.Members);
            case SchemaKind.Struct when type.Fields.Count is > 0 and <= 4 && type.Fields.All(field => IsSingle(field.Type)):
                return new Part(offset, PartKind.Floats, type.Fields.Count, sizeof(float), false, null, type.Fields[0].Name == "r");
            case SchemaKind.Array when type.Length is > 0 and <= 4 && IsSingle(type.Element!):
                return new Part(offset, PartKind.Floats, type.Length, sizeof(float), false, null);
            default:
                return null;
        }
    }

    private static bool IsSingle(SchemaType type) => type.Kind == SchemaKind.Float && type.Bits == SingleBits;

    /// <summary>How many bytes a type takes and what it lies at a multiple of, as C lays it out.</summary>
    private static (int Size, int Alignment) LayoutOf(SchemaType type)
    {
        switch (type.Kind)
        {
            case SchemaKind.Bool:
                return (1, 1);
            case SchemaKind.UInt or SchemaKind.Int or SchemaKind.Enum:
                var bytes = IntegerBytes(type.Bits);
                return (bytes, bytes);
            case SchemaKind.Float:
                return (type.Bits / BitsPerByte, type.Bits / BitsPerByte);
            case SchemaKind.Entity:
                return (EntityBytes, EntityBytes);
            case SchemaKind.Array:
                var (size, alignment) = LayoutOf(type.Element!);
                return (size * type.Length, alignment);
            default:
                int at = 0, widest = 1;
                foreach (var field in type.Fields)
                {
                    var (fieldSize, fieldAlignment) = LayoutOf(field.Type);
                    at = AlignUp(at, fieldAlignment) + fieldSize;
                    widest = Math.Max(widest, fieldAlignment);
                }
                return (Math.Max(AlignUp(at, widest), 1), widest);
        }
    }

    private static int IntegerBytes(int bits)
    {
        var bytes = 1;
        while (bytes * BitsPerByte < bits) bytes *= 2;
        return bytes;
    }

    private static int AlignUp(int at, int alignment) => (at + alignment - 1) / alignment * alignment;

    /// <summary>Whether the entity has the component now.</summary>
    public bool IsThere(World world, EntityId entity) => _component.AddressOf(world, entity) != null;

    /// <summary>Puts <paramref name="value"/> in the entity's component, its numbers to the parts in turn: false where
    /// the entity has none of it.</summary>
    public bool Write(World world, EntityId entity, in TrackValue value)
    {
        var bytes = (byte*)_component.AddressOf(world, entity);
        if (bytes == null) return false;
        var next = 0;
        foreach (ref readonly var part in _parts.AsSpan())
        {
            var at = bytes + part.Offset;
            switch (part.Kind)
            {
                case PartKind.Floats:
                    for (var number = 0; number < part.Count && next < 4; number++) ((float*)at)[number] = value.Data[next++];
                    break;
                case PartKind.Double:
                    *(double*)at = value.Data[next++];
                    break;
                case PartKind.Flag:
                    *at = value.Kind == ValueKind.Flag ? (byte)(value.Flag ? 1 : 0) : (byte)(value.Data[next] != 0 ? 1 : 0);
                    next++;
                    break;
                case PartKind.Enum when value.Kind == ValueKind.Name:
                    var member = part.Members!.IndexOf(value.Name);
                    if (member >= 0) WriteInteger(at, part.Bytes, member);
                    next++;
                    break;
                default:
                    WriteInteger(at, part.Bytes, (long)MathF.Round(value.Data[next++]));
                    break;
            }
            if (next >= 4) break;
        }
        return true;
    }

    /// <summary>What the entity's component holds there, as a value of <see cref="Kind"/>: false where the entity has
    /// none of it.</summary>
    public bool TryRead(World world, EntityId entity, out TrackValue value)
    {
        value = default;
        var bytes = (byte*)_component.AddressOf(world, entity);
        if (bytes == null) return false;
        var numbers = Vector4.Zero;
        var next = 0;
        foreach (ref readonly var part in _parts.AsSpan())
        {
            var at = bytes + part.Offset;
            switch (part.Kind)
            {
                case PartKind.Floats:
                    for (var number = 0; number < part.Count && next < 4; number++) numbers[next++] = ((float*)at)[number];
                    break;
                case PartKind.Double:
                    numbers[next++] = (float)*(double*)at;
                    break;
                case PartKind.Flag:
                    numbers[next++] = *at != 0 ? 1 : 0;
                    break;
                case PartKind.Enum:
                    var member = (int)ReadInteger(at, part.Bytes, part.Signed);
                    if (Kind == ValueKind.Name)
                    {
                        value = TrackValue.OfName((uint)member < (uint)part.Members!.Count ? part.Members[member] : "");
                        return true;
                    }
                    numbers[next++] = member;
                    break;
                default:
                    numbers[next++] = ReadInteger(at, part.Bytes, part.Signed);
                    break;
            }
            if (next >= 4) break;
        }
        value = TrackValue.Raw(Kind, numbers);
        return true;
    }

    private static long ReadInteger(byte* at, int bytes, bool signed) => bytes switch
    {
        1 => signed ? *(sbyte*)at : *at,
        2 => signed ? *(short*)at : *(ushort*)at,
        4 => signed ? *(int*)at : *(uint*)at,
        _ => *(long*)at,
    };

    private static void WriteInteger(byte* at, int bytes, long number)
    {
        switch (bytes)
        {
            case 1: *at = (byte)number; break;
            case 2: *(short*)at = (short)number; break;
            case 4: *(int*)at = (int)number; break;
            default: *(long*)at = number; break;
        }
    }
}

file static class Lists
{
    public static int IndexOf(this IReadOnlyList<string> names, string name)
    {
        for (var at = 0; at < names.Count; at++)
            if (names[at] == name) return at;
        return -1;
    }
}
