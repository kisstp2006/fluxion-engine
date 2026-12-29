// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>Values of the types that the scripting API describes, in the bytes a script holds them in: read in every form in which a scene has the fields
/// of components and scripts, and written as those of a script are. For what no code was generated for: what a connection gives a method, and what a
/// graph's variables hold.</summary>
/// <remarks>A record is an object of its fields, named as in code or in snake case, of which those left out stay as they are; or a list of all of them.
/// The type is sought in the part <c>near</c> first, if one is given, then in all others.</remarks>
public static class DescribedValues
{
    /// <summary>As far as the members of an enum are written by their names, as the generated code has them.</summary>
    private const int HighestNamed = 255;

    /// <summary>How many bytes a type of the API has; 0 for one nothing describes.</summary>
    public static int SizeOf(string type, ScriptApiPart? near = null) => type switch
    {
        "bool" or "byte" or "sbyte" => sizeof(byte),
        "short" or "ushort" or "char" => sizeof(short),
        "int" or "uint" or "float" => sizeof(int),
        "long" or "ulong" or "double" or ApiTypeNames.Handle => sizeof(long),
        ApiTypeNames.Text => 2 * sizeof(long),
        _ => ConnectionNames.FindType(type, near)?.Size ?? 0,
    };

    /// <summary>Reads a value over <paramref name="into"/>: null, or what the type takes where something is none of it. The rest of a record is read all the
    /// same.</summary>
    /// <param name="names">What the things and the files named in it are; without it nothing but <c>null</c> is a thing.</param>
    public static string? Read(string type, JsonElement value, Span<byte> into, SceneValue? names = null, ScriptApiPart? near = null)
    {
        var isNumber = value.ValueKind == JsonValueKind.Number;
        switch (type)
        {
            case "bool": return value.ValueKind is JsonValueKind.True or JsonValueKind.False && Put(value.GetBoolean(), into) ? null : "true or false";
            case "float": return isNumber && value.TryGetSingle(out var single) && Put(single, into) ? null : "a number";
            case "double": return isNumber && value.TryGetDouble(out var precise) && Put(precise, into) ? null : "a number";
            case "sbyte": return isNumber && value.TryGetSByte(out var smallest) && Put(smallest, into) ? null : "a whole number from -128 to 127";
            case "byte": return isNumber && value.TryGetByte(out var small) && Put(small, into) ? null : "a whole number from 0 to 255";
            case "short": return isNumber && value.TryGetInt16(out var little) && Put(little, into) ? null : "a 16-bit whole number";
            case "ushort": return isNumber && value.TryGetUInt16(out var unsignedLittle) && Put(unsignedLittle, into) ? null : "an unsigned 16-bit whole number";
            case "int": return isNumber && value.TryGetInt32(out var whole) && Put(whole, into) ? null : "a whole number";
            case "uint": return isNumber && value.TryGetUInt32(out var unsigned) && Put(unsigned, into) ? null : "an unsigned whole number";
            case "long": return isNumber && value.TryGetInt64(out var large) && Put(large, into) ? null : "a 64-bit whole number";
            case "ulong": return isNumber && value.TryGetUInt64(out var largest) && Put(largest, into) ? null : "an unsigned 64-bit whole number";
            case "char": return value.ValueKind == JsonValueKind.String && value.GetString() is [var letter] && Put(letter, into) ? null : "one letter";
            case ApiTypeNames.Handle:
                EntityId thing = default;
                return (value.ValueKind == JsonValueKind.Null || names?.IsThing(value, out thing) == true) && Put(thing, into) ? null : "an entity";
        }
        if (ConnectionNames.FindType(type, near) is not { } described) return $"a {type}, which no code here describes";
        return described.Kind == ApiTypeKind.Enum ? ReadMember(described, value, into) : ReadRecord(described, value, into, names, near);
    }

    /// <summary>Writes a value as a scene has one of a script's; false for a type nothing describes.</summary>
    public static bool Write(SceneWriter scene, string type, ReadOnlySpan<byte> from, ScriptApiPart? near = null)
    {
        var json = scene.Json;
        switch (type)
        {
            case "bool": json.WriteBooleanValue(from[0] != 0); return true;
            case "float": scene.Number(MemoryMarshal.Read<float>(from)); return true;
            case "double": scene.Number(MemoryMarshal.Read<double>(from)); return true;
            case "sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long": json.WriteNumberValue(NumberOf(type, from)); return true;
            case "ulong": json.WriteNumberValue(MemoryMarshal.Read<ulong>(from)); return true;
            case "char": json.WriteStringValue(MemoryMarshal.Read<char>(from).ToString()); return true;
            case ApiTypeNames.Handle: scene.EntityValue(MemoryMarshal.Read<EntityId>(from)); return true;
            case nameof(AssetId): scene.AssetValue(MemoryMarshal.Read<AssetId>(from)); return true;
            case nameof(Uuid): json.WriteStringValue(MemoryMarshal.Read<Uuid>(from).ToString()); return true;
        }
        if (ConnectionNames.FindType(type, near) is not { } described) return false;
        if (described.Kind == ApiTypeKind.Enum)
        {
            var number = NumberOf(described.Underlying, from);
            var isNamed = number >= 0 && number <= Math.Max(HighestNamed, described.Members.Length - 1);
            var name = isNamed ? Array.Find(described.Members, member => member.Value == number).Name : null;
            if (name is null) json.WriteNumberValue(number);
            else json.WriteStringValue(JsonNamingPolicy.SnakeCaseLower.ConvertName(name));
            return true;
        }
        // A vector or a rotation is the list of its numbers.
        var isList = type is "Vector2" or "Vector3" or "Vector4" or "Quaternion";
        if (isList) json.WriteStartArray();
        else json.WriteStartObject();
        foreach (var field in described.Fields)
        {
            if (!isList) json.WritePropertyName(field.Name);
            if (!Write(scene, field.Type, from.Slice(field.Offset, SizeOf(field.Type, near)), near)) json.WriteNullValue();
        }
        if (isList) json.WriteEndArray();
        else json.WriteEndObject();
        return true;
    }

    private static bool Put<T>(T value, Span<byte> into) where T : unmanaged
    {
        MemoryMarshal.Write(into, value);
        return true;
    }

    private static long NumberOf(string type, ReadOnlySpan<byte> from) => type switch
    {
        "sbyte" => (sbyte)from[0],
        "byte" => from[0],
        "short" => MemoryMarshal.Read<short>(from),
        "ushort" => MemoryMarshal.Read<ushort>(from),
        "int" => MemoryMarshal.Read<int>(from),
        "uint" => MemoryMarshal.Read<uint>(from),
        _ => MemoryMarshal.Read<long>(from),
    };

    /// <summary>Whether what a scene says is a name in code: the same, or in snake case.</summary>
    private static bool IsNamed(string name, string said) =>
        name == said || string.Equals(name.Replace("_", ""), said.Replace("_", ""), StringComparison.OrdinalIgnoreCase);

    /// <summary>An enum's member by its name or by its number.</summary>
    private static string? ReadMember(ApiType type, JsonElement value, Span<byte> into)
    {
        long number = 0;
        var isFound = value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out number);
        if (value.ValueKind == JsonValueKind.String)
        {
            var name = value.GetString()!;
            foreach (var member in type.Members)
                if (IsNamed(member.Name, name)) (number, isFound) = (member.Value, true);
        }
        if (!isFound) return "one of " + string.Join(", ", type.Members.Select(static member => member.Name));
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        MemoryMarshal.Write(bytes, number);
        bytes[..into.Length].CopyTo(into);
        return null;
    }

    private static string? ReadRecord(ApiType type, JsonElement value, Span<byte> into, SceneValue? names, ScriptApiPart? near)
    {
        if (type.Name == nameof(Uuid) && value.ValueKind == JsonValueKind.String)
            return Uuid.TryParse(value.GetString(), out var uuid) && Put(uuid, into) ? null : "a UUID";
        if (type.Name == nameof(AssetId) && value.ValueKind is JsonValueKind.String or JsonValueKind.Null)
        {
            var asset = AssetId.None;
            var isFile = value.ValueKind == JsonValueKind.Null || names?.IsFile(value, out asset) == true || AssetId.TryParse(value.GetString(), out asset);
            return isFile && Put(asset, into) ? null : $"a file's {AssetId.Scheme}";
        }
        string? wrong = null;
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (value.GetArrayLength() != type.Fields.Length) return $"a list of {type.Fields.Length} values";
            var at = 0;
            foreach (var item in value.EnumerateArray()) wrong = ReadField(type.Fields[at++], item, into, names, near) ?? wrong;
            return wrong;
        }
        if (value.ValueKind != JsonValueKind.Object) return $"an object of the fields of a {type.Name}";
        foreach (var given in value.EnumerateObject())
            wrong = (FieldNamed(type, given.Name) is { } field ? ReadField(field, given.Value, into, names, near) : $"a {type.Name}, which has no \"{given.Name}\"") ?? wrong;
        return wrong;
    }

    /// <summary>A record's field by its name, or by one it had before, unless another has that now.</summary>
    private static ApiField? FieldNamed(ApiType type, string name)
    {
        foreach (var field in type.Fields)
            if (field.Name == name) return field;
        foreach (var field in type.Fields)
            if (IsNamed(field.Name, name)) return field;
        foreach (var field in type.Fields)
            if (field.Former is { } former && Array.Exists(former.Split(','), before => IsNamed(before, name))) return field;
        return null;
    }

    private static string? ReadField(ApiField field, JsonElement value, Span<byte> into, SceneValue? names, ScriptApiPart? near) =>
        Read(field.Type, value, into.Slice(field.Offset, SizeOf(field.Type, near)), names, near) is { } wrong ? $"{wrong} at {field.Name}" : null;
}
