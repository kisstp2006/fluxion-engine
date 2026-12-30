// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Evaluation;

/// <summary>
/// A property a track names, found in its component's schema: <c>Transform3D.position</c>, a part of one,
/// <c>Sprite.tint.a</c>, an element, <c>Expressions3D.custom[2]</c>, or several of one component that a vector's parts
/// go to in turn, <c>Transform2D.x,y</c>. Each part is at its place in the component's bytes, as the schema lays them
/// out: a float, a struct or array of floats (a vector, a rotation, a colour), an integer, a flag or an enum, which
/// takes a name by its member's. What a scene holds by a name, as a resource, and a set of layers are no numbers to move:
/// one in between two of them is another thing.
/// </summary>
public sealed unsafe class PropertyField
{
    private enum PartKind : byte { Floats, Double, Integer, Flag, Enum, Whole }

    /// <summary>So many numbers beside each other, each of so many bytes, which are a value of <paramref name="Holds"/> together.</summary>
    private readonly record struct Part(int Offset, PartKind Kind, int Count, int Bytes, ValueKind Holds, bool Signed = false, IReadOnlyList<string>? Members = null);

    private const int MostNumbers = 4;
    private static readonly Lock Guard = new();
    /// <summary>What was found, by its path in its component: let go of with a component whose code is unloaded, and not that of the newer one that has its name then.</summary>
    private static readonly ConditionalWeakTable<SceneComponent, Dictionary<string, PropertyField>> Known = [];
    private const int BitsPerByte = 8;
    private const int SingleBits = 32, DoubleBits = 64, EntityBytes = 8;

    private readonly SceneComponent _component;
    private readonly string _path;
    private readonly Part[] _parts;

    private PropertyField(SceneComponent component, string path, Part[] parts, ValueKind kind, string? unit = null)
    {
        Unit = unit;
        _component = component;
        _path = path;
        _parts = parts;
        Kind = kind;
        Size = parts.Sum(static part => part.Count * part.Bytes);
    }

    /// <summary>The kind of value it holds: a number, a vector of as many numbers as its parts have, a rotation, a
    /// colour, a flag, or a name for an enum. None for one that <see cref="ResolveWhole(string)"/> gave: it has only its bytes.</summary>
    public ValueKind Kind { get; }

    /// <summary>How many bytes all its parts are: what <see cref="KeepBytes"/> needs room for.</summary>
    public int Size { get; }

    /// <summary>What the code says that it is measured in, as <see cref="UnitAttribute"/> has it: "m" or "°"; null where it does not.</summary>
    public string? Unit { get; }

    /// <summary>The component it is a part of.</summary>
    public SceneComponent Component => _component;

    /// <summary>The field <paramref name="property"/> names, in the code that is loaded now; null for one no component has.</summary>
    public static PropertyField? Resolve(string property) => Resolve(property, out _);

    /// <summary>The same, with why there is none.</summary>
    public static PropertyField? Resolve(string property, out TrackProblem problem) => Find(property, FieldOf, out problem);

    /// <summary>The field <paramref name="property"/> names whatever it holds, also a resource, an entity, a set of layers or a whole struct: its bytes are kept and given, and it
    /// goes from one value to another at once. Found anew each time: keep it.</summary>
    public static PropertyField? ResolveWhole(string property) => ResolveWhole(property, out _);

    /// <summary>The same, with why there is none.</summary>
    public static PropertyField? ResolveWhole(string property, out TrackProblem problem) => Find(property, WholeOf, out problem);

    private delegate PropertyField? Finder(SceneComponent component, string path, out TrackProblem problem);

    private static PropertyField? Find(string property, Finder fieldOf, out TrackProblem problem)
    {
        problem = TrackProblem.UnknownComponent;
        // The name of a component may have dots itself, and may go on from another's: MyGame.Health, MyGame.Health.Shield.
        for (var dot = property.IndexOf('.'); dot >= 0; dot = property.IndexOf('.', dot + 1))
            if (SceneComponents.Find(property.AsSpan(0, dot)) is { } component && fieldOf(component, property[(dot + 1)..], out problem) is { } field) return field;
        return null;
    }

    private static PropertyField? FieldOf(SceneComponent component, string path, out TrackProblem problem)
    {
        lock (Guard)
        {
            var known = Known.GetOrCreateValue(component);
            problem = TrackProblem.None;
            if (known.TryGetValue(path, out var held)) return held;
            var parts = new List<Part>();
            string? unit = null;
            foreach (var one in PathsIn(path))
            {
                if (PartOf(component, one, out problem) is not { } part) return null;
                unit ??= UnitOf(component, one);
                parts.Add(part);
            }
            var kind = KindOf(component, path, parts);
            if (kind != ValueKind.None) return known[path] = new PropertyField(component, path, [.. parts], kind, unit);
            problem = TrackProblem.CannotMove;
            return null;
        }
    }

    private static PropertyField? WholeOf(SceneComponent component, string path, out TrackProblem problem)
    {
        problem = TrackProblem.None;
        var parts = new List<Part>();
        foreach (var one in PathsIn(path))
        {
            if (PlaceOf(component, one, out problem) is not var (type, offset, _)) return null;
            parts.Add(new Part(offset, PartKind.Whole, 1, LayoutOf(type).Size, ValueKind.None));
        }
        return new PropertyField(component, path, [.. parts], ValueKind.None);
    }

    private static string[] PathsIn(string path) => path.Split(',', StringSplitOptions.TrimEntries);

    private static ValueKind KindOf(SceneComponent component, string path, List<Part> parts)
    {
        if (parts.Count == 1) return parts[0].Holds;
        var numbers = parts.Sum(static part => part.Count);
        // A struct may be saved as a key for each of its numbers: it is that struct when all of them are named.
        var keys = string.Join(", ", PathsIn(path));
        return KindOf(numbers, component.Fields.FirstOrDefault(field => field.Name == keys)?.Type);
    }

    /// <summary>What so many numbers are together: four are a rotation or a colour only where the code says so.</summary>
    private static ValueKind KindOf(int numbers, Type? type) => numbers switch
    {
        1 => ValueKind.Number,
        2 => ValueKind.Vector2,
        3 => ValueKind.Vector3,
        MostNumbers when type == typeof(Quaternion) => ValueKind.Rotation,
        MostNumbers when type == typeof(Color) => ValueKind.Color,
        MostNumbers => ValueKind.Vector4,
        _ => ValueKind.None,
    };

    /// <summary>The unit that the code says of what a path leads to, or of the field that this is a part of.</summary>
    private static string? UnitOf(SceneComponent component, string path)
    {
        var own = component.Fields.FirstOrDefault(field => path.AsSpan().StartsWith(field.Name) && (path.Length == field.Name.Length || path[field.Name.Length] is '.' or '['));
        return (PlaceOf(component, path, out _)?.Said?.Hints.Get<UnitAttribute>() ?? own?.Hints.Get<UnitAttribute>())?.Unit;
    }

    /// <summary>The part of the component a path leads to, when it is one that moves.</summary>
    private static Part? PartOf(SceneComponent component, string path, out TrackProblem problem)
    {
        if (PlaceOf(component, path, out problem) is not var (type, offset, said)) return null;
        var isNumber = said is not { IsNamed: true } && said?.Hints.Get<LayersOfAttribute>() is null;
        var leaf = isNumber ? LeafOf(type, offset, said?.Type) : null;
        problem = leaf is null ? TrackProblem.CannotMove : TrackProblem.None;
        return leaf;
    }

    /// <summary>What a path of field names leads to from the component: its type, its place among the component's bytes, and what the code says of it where that is more
    /// than the type.</summary>
    private static (SchemaType Type, int Offset, SceneField? Said)? PlaceOf(SceneComponent component, string path, out TrackProblem problem)
    {
        problem = TrackProblem.CannotMove;
        if (component.Schema is not { } type) return null;
        var offset = 0;
        SceneField? field = null, said = null;
        // Within the component's own field, as that field names what is inside it.
        string? within = null;
        foreach (var step in path.Split('.'))
        {
            var isOwn = within is null;
            // A part of a name is no name.
            if (said is { IsNamed: true }) return null;
            var bracket = step.IndexOf('[');
            var name = bracket < 0 ? step : step[..bracket];
            problem = TrackProblem.NoField;
            if (type.Kind != SchemaKind.Struct || !TryField(ref type, ref offset, name))
            {
                // One that the component keeps beside its bytes, as a text.
                if (isOwn && component.Fields.Any(kept => kept.Name == name)) problem = TrackProblem.CannotMove;
                return null;
            }
            if (isOwn) (said, within) = (field = component.Fields.FirstOrDefault(own => own.Name == name), "");
            else said = Inside(within!.Length == 0 ? name : $"{within}.{name}");
            if (bracket < 0) continue;
            if (type.Kind != SchemaKind.Array || !step.EndsWith(']') || !int.TryParse(step.AsSpan(bracket + 1, step.Length - bracket - 2), out var element) || element < 0 || element >= type.Length) return null;
            type = type.Element!;
            offset += element * LayoutOf(type).Size;
            said = Inside(within + "[]") ?? said;
        }
        problem = TrackProblem.None;
        return (type, offset, said);

        SceneField? Inside(string at)
        {
            within = at;
            return field?.Inside.FirstOrDefault(inside => inside.Name == at);
        }
    }

    /// <summary>Goes on to the field of a struct.</summary>
    private static bool TryField(ref SchemaType type, ref int offset, string name)
    {
        var at = 0;
        foreach (var field in type.Fields)
        {
            var (size, alignment) = LayoutOf(field.Type);
            at = AlignUp(at, alignment);
            if (field.Name == name)
            {
                (type, offset) = (field.Type, offset + at);
                return true;
            }
            at += size;
        }
        return false;
    }

    private static Part? LeafOf(SchemaType type, int offset, Type? codeType)
    {
        switch (type.Kind)
        {
            case SchemaKind.Float when type.Bits == SingleBits:
                return new Part(offset, PartKind.Floats, 1, sizeof(float), ValueKind.Number);
            case SchemaKind.Float when type.Bits == DoubleBits:
                return new Part(offset, PartKind.Double, 1, sizeof(double), ValueKind.Number);
            case SchemaKind.Int or SchemaKind.UInt:
                var bytes = IntegerBytes(type.Bits);
                return bytes <= sizeof(long) ? new Part(offset, PartKind.Integer, 1, bytes, ValueKind.Number, type.Kind == SchemaKind.Int) : null;
            case SchemaKind.Bool:
                return new Part(offset, PartKind.Flag, 1, 1, ValueKind.Flag);
            case SchemaKind.Enum:
                return new Part(offset, PartKind.Enum, 1, IntegerBytes(type.Bits), ValueKind.Name, type.SignedTag, type.Members);
            case SchemaKind.Struct when type.Fields.Count is > 0 and <= MostNumbers && type.Fields.All(field => IsSingle(field.Type)):
                var isColor = type.Fields.Select(static field => field.Name).SequenceEqual(ColorParts, StringComparer.OrdinalIgnoreCase);
                return new Part(offset, PartKind.Floats, type.Fields.Count, sizeof(float), KindOf(type.Fields.Count, isColor ? typeof(Color) : codeType));
            case SchemaKind.Array when type.Length is > 0 and <= MostNumbers && IsSingle(type.Element!):
                return new Part(offset, PartKind.Floats, type.Length, sizeof(float), KindOf(type.Length, null));
            default:
                return null;
        }
    }

    private static readonly string[] ColorParts = ["r", "g", "b", "a"];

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

    /// <summary>Whether it takes a value of <paramref name="kind"/>: its own; a number for a flag, the other way round, or for an enum's member; and any four numbers where
    /// they are neither a rotation nor a colour.</summary>
    public bool Takes(ValueKind kind) => kind != ValueKind.None && kind == Kind || Kind switch
    {
        ValueKind.Number => kind == ValueKind.Flag,
        ValueKind.Flag or ValueKind.Name => kind == ValueKind.Number,
        ValueKind.Vector4 => kind is ValueKind.Color or ValueKind.Rotation,
        ValueKind.Color => kind == ValueKind.Vector4,
        _ => false,
    };

    /// <summary>Puts <paramref name="value"/> in the entity's component, its numbers to the parts in turn. False, with nothing changed, where the entity has none of it, for a
    /// value it does not take, and for a name that is no member's.</summary>
    public bool Write(World world, EntityId entity, in TrackValue value)
    {
        if (!Takes(value.Kind)) return false;
        var bytes = (byte*)_component.AddressOf(world, entity);
        if (bytes == null) return false;
        var next = 0;
        foreach (ref readonly var part in _parts.AsSpan())
        {
            var at = bytes + part.Offset;
            switch (part.Kind)
            {
                case PartKind.Floats:
                    for (var number = 0; number < part.Count && next < MostNumbers; number++) ((float*)at)[number] = value.Data[next++];
                    break;
                case PartKind.Double:
                    *(double*)at = value.Data[next++];
                    break;
                case PartKind.Flag:
                    *at = value.Kind == ValueKind.Flag ? (byte)(value.Flag ? 1 : 0) : (byte)(value.Data[next] != 0 ? 1 : 0);
                    next++;
                    break;
                case PartKind.Enum when value.Kind == ValueKind.Name:
                    var member = part.Members!.PlaceOf(value.Name);
                    if (member < 0) return false;
                    WriteInteger(at, part.Bytes, member);
                    next++;
                    break;
                default:
                    WriteInteger(at, part.Bytes, (long)MathF.Round(value.Data[next++]));
                    break;
            }
            if (next >= MostNumbers) break;
        }
        return true;
    }

    /// <summary>Copies what the entity's component holds there as it is, to be given back later: also of a component that is switched off. False where the entity has none.</summary>
    /// <param name="into">Room for <see cref="Size"/> bytes.</param>
    public bool KeepBytes(World world, EntityId entity, Span<byte> into)
    {
        CheckRoom(into.Length, nameof(into));
        var bytes = (byte*)_component.AddressEvenDisabled(world, entity);
        if (bytes == null) return false;
        foreach (ref readonly var part in _parts.AsSpan())
        {
            var size = part.Count * part.Bytes;
            new ReadOnlySpan<byte>(bytes + part.Offset, size).CopyTo(into);
            into = into[size..];
        }
        return true;
    }

    /// <summary>Puts there what <see cref="KeepBytes"/> or <see cref="BytesOf"/> gave of this field, bit for bit: also in a component that is switched off. False where the
    /// entity has none.</summary>
    public bool GiveBytes(World world, EntityId entity, ReadOnlySpan<byte> from)
    {
        CheckRoom(from.Length, nameof(from));
        var bytes = (byte*)_component.AddressEvenDisabled(world, entity);
        if (bytes == null) return false;
        foreach (ref readonly var part in _parts.AsSpan())
        {
            var size = part.Count * part.Bytes;
            from[..size].CopyTo(new Span<byte>(bytes + part.Offset, size));
            from = from[size..];
        }
        return true;
    }

    private void CheckRoom(int bytes, string name)
    {
        if (bytes < Size) throw new ArgumentException($"{_component.Name}.{_path} is {Size} bytes, not {bytes}", name);
    }

    /// <summary>What <see cref="GiveBytes"/> takes for the value that a scene writes as <paramref name="json"/>: <c>"uid://…"</c> for a resource, <c>[1, 0, 0]</c>, <c>"add"</c>. It is
    /// read as a scene is, on an entity that is there for this call alone, so do not call it while a query runs. Whatever resources it takes are noted in
    /// <paramref name="held"/>, and are there until those are let go of. A wrong value is a <see cref="SceneException"/>.</summary>
    /// <param name="options">With the files and the resource manager for a field that holds a resource.</param>
    public byte[] BytesOf(GameWorld world, string json, SceneLoadOptions options, HeldResources held)
    {
        if (_path.AsSpan().ContainsAny('[', ',')) throw new ArgumentException($"{_component.Name}.{_path} is not one field that a scene writes by itself", nameof(json));
        var bytes = new byte[Size];
        var reading = world.Spawn();
        try
        {
            held.While(options.Resources, () =>
            {
                SceneParts.Set(reading, _component.Name, Around(_path, json), options);
                return KeepBytes(world.Entities, reading.Id, bytes);
            });
        }
        finally
        {
            reading.Despawn();
        }
        return bytes;
    }

    /// <summary>The fields a path leads through as objects around the value: <c>{"inner":{"turn":…}}</c>.</summary>
    private static string Around(string path, string json)
    {
        var text = new StringBuilder(json);
        foreach (var name in path.Split('.').Reverse()) text.Insert(0, $"{{\"{JsonEncodedText.Encode(name)}\":").Append('}');
        return text.ToString();
    }

    /// <summary>What the entity's component holds there, as a value of <see cref="Kind"/>: false where the entity has
    /// none of it.</summary>
    public bool TryRead(World world, EntityId entity, out TrackValue value)
    {
        value = default;
        if (Kind == ValueKind.None) return false;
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
                    for (var number = 0; number < part.Count && next < MostNumbers; number++) numbers[next++] = ((float*)at)[number];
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
            if (next >= MostNumbers) break;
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

file static class Members
{
    /// <summary>The place of the member of that name, as code spells it, <c>AlphaBlend</c>, or as a scene does, <c>alpha_blend</c>; -1 for none.</summary>
    public static int PlaceOf(this IReadOnlyList<string> members, string name)
    {
        for (var at = 0; at < members.Count; at++)
            if (members[at] == name) return at;
        for (var at = 0; at < members.Count; at++)
            if (IsSame(members[at], name)) return at;
        return -1;
    }

    /// <summary>Whether they are the same but for their capitals and underscores. Found with no garbage, as a track writes its members every frame.</summary>
    private static bool IsSame(string member, string name)
    {
        var at = 0;
        foreach (var letter in name)
        {
            if (letter == '_') continue;
            while (at < member.Length && member[at] == '_') at++;
            if (at == member.Length || char.ToLowerInvariant(member[at++]) != char.ToLowerInvariant(letter)) return false;
        }
        return at == member.Length;
    }
}
