// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>A connection's names found and its values made ready: what it hears, what it calls, and where each argument comes
/// from. Called, it allocates nothing.</summary>
internal sealed unsafe class ConnectionCall
{
    private const string FromKey = "from", SenderKey = "sender";

    private enum Source : byte { Constant, MessageField, Sender, Entity }

    /// <param name="Offset">Where it is among the constants, or in the message.</param>
    /// <param name="Uuid">The entity it is, sought at each call: it may come and go with a layer.</param>
    private readonly record struct Argument(Source Source, int Offset = 0, Uuid Uuid = default);

    private readonly Argument[] _arguments;
    /// <summary>The constants as the method takes them, in memory that does not move.</summary>
    private readonly byte[] _constants;
    private readonly string?[] _texts;
    private readonly int _resultSlots;

    private ConnectionCall(ConnectionMessage message, ConnectionMethod method, Argument[] arguments, ConnectionConstants constants)
    {
        (Message, Method, _arguments, _texts) = (message, method, arguments, constants.Texts);
        _constants = constants.Pinned();
        MessageSize = message.Holds?.Size ?? 0;
        // A result is written somewhere, and let go. A text is a pointer and a length.
        _resultSlots = 2 + (method.InFile?.ResultSize ?? ((method.Function?.Result ?? method.Answer?.Result) is { } result ? ConnectionConstants.SizeOf(result, method.Described) : 0)) / sizeof(ulong);
    }

    public ConnectionMessage Message { get; }
    public ConnectionMethod Method { get; }
    public int MessageSize { get; }

    /// <summary>Finds what the row names; null, with what is wrong, where something is not there or does not fit.</summary>
    public static ConnectionCall? Of(SceneConnection says, ConnectionNames names, out (string Key, string Message) wrong)
    {
        wrong = (ConnectionRow.OnKey, "");
        var message = names.FindMessage(says.On, out var unknown);
        if (message is null)
        {
            wrong.Message = unknown;
            return null;
        }
        var method = names.FindMethod(says.Call, out unknown);
        if (method is null)
        {
            wrong = (ConnectionRow.CallKey, unknown);
            return null;
        }
        using var given = says.With is { } with ? JsonDocument.Parse(with) : null;
        if (given is not null)
            foreach (var value in given.RootElement.EnumerateObject())
                if (!Array.Exists(method.Parameters, parameter => parameter.Name == value.Name))
                {
                    wrong = ($"{ConnectionRow.WithKey}/{value.Name}", $"{says.Call} takes no \"{value.Name}\", but {Names(method.Parameters)}");
                    return null;
                }
        var constants = new ConnectionConstants(method.Parameters.Length, method.Described, takesPointers: method.Answer is null);
        var arguments = new Argument[method.Parameters.Length];
        for (var index = 0; index < arguments.Length; index++)
        {
            var parameter = method.Parameters[index];
            string? why;
            JsonElement value = default;
            var isGiven = given is not null && given.RootElement.TryGetProperty(parameter.Name, out value);
            if (isGiven) why = Take(value, parameter, message, constants, index, out arguments[index]);
            else if (parameter.Default is null) why = $"{says.Call} has to be given \"{parameter.Name}\"";
            else (why, arguments[index]) = (null, new(Source.Constant, constants.AddDefault(parameter, index)));
            if (why is null) continue;
            wrong = ($"{ConnectionRow.WithKey}/{parameter.Name}", why);
            return null;
        }
        return new(message, method, arguments, constants);
    }

    /// <summary>Takes one argument as the scene gives it: null, or what is wrong with it.</summary>
    private static string? Take(JsonElement value, ApiParameter parameter, ConnectionMessage message, ConnectionConstants constants, int index, out Argument argument)
    {
        argument = default;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(FromKey, out var from))
        {
            var name = from.ValueKind == JsonValueKind.String ? from.GetString() : null;
            foreach (var field in message.Holds?.Fields ?? [])
            {
                if (field.Name != name) continue;
                if (field.Type != parameter.Type) return $"{message.Event.Name}'s {name} is {field.Type}, and {parameter.Name} takes {parameter.Type}";
                argument = new(Source.MessageField, field.Offset);
                return null;
            }
            return $"{message.Event.Name} has no \"{name}\"";
        }
        var isEntity = parameter.Type == ApiTypeNames.Handle;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(SenderKey, out var sender))
        {
            if (!isEntity || sender.ValueKind != JsonValueKind.True) return $"{parameter.Name} takes {parameter.Type}, and not the sender";
            argument = new(Source.Sender);
            return null;
        }
        if (isEntity && value.ValueKind == JsonValueKind.String)
        {
            if (!Uuid.TryParse(value.GetString(), out var uuid)) return $"{parameter.Name} takes the UUID of an entity";
            argument = new(Source.Entity, Uuid: uuid);
            return null;
        }
        var why = constants.Add(parameter.Type, value, index, out var offset);
        argument = new(Source.Constant, offset);
        return why is null ? null : $"{parameter.Name} takes {why}";
    }

    /// <summary>What a method takes, to be said.</summary>
    private static string Names(ApiParameter[] parameters) => parameters.Length == 0 ? "nothing" : string.Join(", ", parameters.Select(static parameter => parameter.Name));

    /// <summary>Calls the method: of <paramref name="script"/>, or of what <paramref name="target"/> has.</summary>
    public void Run(ConnectionRow row, GameWorld world, EntityId target, Script? script, byte* message)
    {
        // The entity a component's method is called on goes before what it is given.
        var before = script is null ? 1 : 0;
        var count = _arguments.Length;
        var pointers = stackalloc void*[count + 1];
        var handles = stackalloc ulong[count + 1];
        handles[count] = target.Value;
        pointers[0] = &handles[count];
        var constants = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(_constants, 0);
        for (var index = 0; index < count; index++)
        {
            ref readonly var argument = ref _arguments[index];
            void* at = &handles[index];
            switch (argument.Source)
            {
                case Source.Constant: at = constants + argument.Offset; break;
                case Source.MessageField: at = message + argument.Offset; break;
                case Source.Sender: handles[index] = row.Sender.Value; break;
                default: handles[index] = row.Find(argument.Uuid, world).Value; break;
            }
            pointers[before + index] = at;
        }
        var room = stackalloc ulong[_resultSlots];
        var result = new ApiResult(room);
        if (Method.InFile is { } inFile) inFile.Call(script!, pointers, room);
        else if (script is not null) Method.Answer!.Call(script, new ScriptAnswerArgs(pointers, _texts), result);
        else Method.Function!.Invoke(new ApiArgs(pointers), result);
    }
}

/// <summary>Turns what a scene gives a method into what the method takes, one after another in one piece of memory.</summary>
/// <param name="takesPointers">Whether a text is given as the scripting core gives one, by a pointer to its bytes, rather than from
/// <see cref="Texts"/>.</param>
internal sealed class ConnectionConstants(int count, ScriptApiPart? near, bool takesPointers)
{
    /// <summary>What any value may lie at a multiple of.</summary>
    private const int Alignment = 16;

    private readonly List<byte> _bytes = [];
    private readonly List<(int At, int Bytes, int Length)> _pointers = [];

    /// <summary>The texts, by the places of their parameters.</summary>
    public string?[] Texts { get; } = new string?[count];

    /// <summary>Adds a value: null, or what its type takes when it is none of it.</summary>
    public string? Add(string type, JsonElement value, int index, out int offset)
    {
        offset = 0;
        if (type == ApiTypeNames.Text)
        {
            if (value.ValueKind != JsonValueKind.String) return "a text";
            offset = AddText(value.GetString()!, index);
            return null;
        }
        var into = new byte[SizeOf(type, near)];
        if (Write(type, value, into) is { } wrong) return wrong;
        offset = Add(into);
        return null;
    }

    /// <summary>Adds what a parameter is given that a scene leaves out.</summary>
    public int AddDefault(ApiParameter parameter, int index)
    {
        if (parameter.Default is string text) return AddText(text, index);
        if (parameter.Default is byte[] itself) return Add(itself);
        var into = new byte[SizeOf(parameter.Type, near)];
        Span<byte> number = stackalloc byte[sizeof(ulong)];
        switch (parameter.Default)
        {
            case bool truth: number[0] = truth ? (byte)1 : (byte)0; break;
            case float single: MemoryMarshal.Write(number, single); break;
            case double precise: MemoryMarshal.Write(number, precise); break;
            case ulong large: MemoryMarshal.Write(number, large); break;
            case { } whole: MemoryMarshal.Write(number, Convert.ToInt64(whole, System.Globalization.CultureInfo.InvariantCulture)); break;
        }
        number[..Math.Min(number.Length, into.Length)].CopyTo(into);
        return Add(into);
    }

    private int Add(ReadOnlySpan<byte> value)
    {
        while (_bytes.Count % Alignment != 0) _bytes.Add(0);
        var at = _bytes.Count;
        _bytes.AddRange(value);
        return at;
    }

    private unsafe int AddText(string text, int index)
    {
        Texts[index] = text;
        if (!takesPointers) return 0;
        var bytes = Encoding.UTF8.GetBytes(text);
        var at = Add(new byte[sizeof(ApiText)]);
        _pointers.Add((at, Add(bytes), bytes.Length));
        return at;
    }

    /// <summary>All of it, in memory that does not move.</summary>
    public unsafe byte[] Pinned()
    {
        // At least a byte, so that there is an address.
        var pinned = GC.AllocateArray<byte>(_bytes.Count + 1, pinned: true);
        _bytes.CopyTo(pinned);
        var start = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(pinned, 0);
        foreach (var (at, bytes, length) in _pointers) *(ApiText*)(start + at) = new ApiText(start + bytes, (nuint)length);
        return pinned;
    }

    /// <summary>How many bytes a type of the API has; 0 for one nothing describes.</summary>
    public static int SizeOf(string type, ScriptApiPart? near) => type switch
    {
        "bool" or "byte" or "sbyte" => sizeof(byte),
        "short" or "ushort" or "char" => sizeof(short),
        "int" or "uint" or "float" => sizeof(int),
        "long" or "ulong" or "double" or ApiTypeNames.Handle => sizeof(long),
        ApiTypeNames.Text => 2 * sizeof(long),
        _ => ConnectionNames.FindType(type, near)?.Size ?? 0,
    };

    /// <summary>Writes a value over <paramref name="into"/>: null, or what the type takes when it is none of it.</summary>
    private string? Write(string type, JsonElement value, Span<byte> into)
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
            case ApiTypeNames.Handle: return value.ValueKind == JsonValueKind.Null ? null : "an entity";
        }
        if (ConnectionNames.FindType(type, near) is not { } described) return $"a {type}, which no code here describes";
        return described.Kind == ApiTypeKind.Enum ? WriteMember(described, value, into) : WriteRecord(described, value, into);
    }

    private static bool Put<T>(T value, Span<byte> into) where T : unmanaged
    {
        MemoryMarshal.Write(into, value);
        return true;
    }

    /// <summary>An enum's member by its name, in snake case or as in code, or by its number.</summary>
    private static string? WriteMember(ApiType type, JsonElement value, Span<byte> into)
    {
        long number = 0;
        var isFound = value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out number);
        if (value.ValueKind == JsonValueKind.String)
        {
            var name = value.GetString()!.Replace("_", "");
            foreach (var member in type.Members)
                if (string.Equals(member.Name.Replace("_", ""), name, StringComparison.OrdinalIgnoreCase)) (number, isFound) = (member.Value, true);
        }
        if (!isFound) return "one of " + string.Join(", ", type.Members.Select(static member => member.Name));
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        MemoryMarshal.Write(bytes, number);
        bytes[..into.Length].CopyTo(into);
        return null;
    }

    /// <summary>A struct as an object of its fields, or as a list of all of them, as a scene has a vector.</summary>
    private string? WriteRecord(ApiType type, JsonElement value, Span<byte> into)
    {
        if (type.Name == nameof(Uuid) && value.ValueKind == JsonValueKind.String)
            return Uuid.TryParse(value.GetString(), out var uuid) && Put(uuid, into) ? null : "a UUID";
        if (type.Name == nameof(AssetId) && value.ValueKind == JsonValueKind.String)
            return AssetId.TryParse(value.GetString(), out var asset) && Put(asset, into) ? null : $"a file's {AssetId.Scheme}";
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (value.GetArrayLength() != type.Fields.Length) return $"a list of {type.Fields.Length} values";
            var at = 0;
            foreach (var item in value.EnumerateArray())
                if (WriteField(type.Fields[at++], item, into) is { } wrong) return wrong;
            return null;
        }
        if (value.ValueKind != JsonValueKind.Object) return $"an object of the fields of a {type.Name}";
        foreach (var given in value.EnumerateObject())
        {
            var at = Array.FindIndex(type.Fields, field => field.Name == given.Name);
            if (at < 0) return $"a {type.Name}, which has no \"{given.Name}\"";
            if (WriteField(type.Fields[at], given.Value, into) is { } wrong) return wrong;
        }
        return null;
    }

    private string? WriteField(ApiField field, JsonElement value, Span<byte> into) =>
        Write(field.Type, value, into.Slice(field.Offset, SizeOf(field.Type, near))) is { } wrong ? $"{wrong} at {field.Name}" : null;
}
