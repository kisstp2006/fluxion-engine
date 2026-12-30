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
        _resultSlots = 2 + (method.InFile?.ResultSize ?? ((method.Function?.Result ?? method.Answer?.Result) is { } result ? DescribedValues.SizeOf(result, method.Described) : 0)) / sizeof(ulong);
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
                    wrong = ($"{ConnectionRow.WithKey}/{value.Name}", $"'{says.Call}' has no parameter '{value.Name}'. Its parameters: {Names(method.Parameters)}");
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
            else if (parameter.Default is null) why = $"'{says.Call}' requires a value for '{parameter.Name}'";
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
                if (field.Type != parameter.Type) return $"'{name}' of {message.Event.Name} is of type {field.Type}, but '{parameter.Name}' requires {parameter.Type}";
                argument = new(Source.MessageField, field.Offset);
                return null;
            }
            return $"{message.Event.Name} has no field '{name}'";
        }
        var isEntity = parameter.Type == ApiTypeNames.Handle;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(SenderKey, out var sender))
        {
            if (!isEntity || sender.ValueKind != JsonValueKind.True) return $"'{parameter.Name}' requires {parameter.Type}, not the sender";
            argument = new(Source.Sender);
            return null;
        }
        if (isEntity && value.ValueKind == JsonValueKind.String)
        {
            if (!Uuid.TryParse(value.GetString(), out var uuid)) return $"'{parameter.Name}' requires the UUID of an entity";
            argument = new(Source.Entity, Uuid: uuid);
            return null;
        }
        var why = constants.Add(parameter.Type, value, index, out var offset);
        argument = new(Source.Constant, offset);
        return why is null ? null : $"'{parameter.Name}' requires {why}";
    }

    /// <summary>What a method takes, to be said.</summary>
    private static string Names(ApiParameter[] parameters) => parameters.Length == 0 ? "none" : string.Join(", ", parameters.Select(static parameter => parameter.Name));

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
        var into = new byte[DescribedValues.SizeOf(type, near)];
        if (DescribedValues.Read(type, value, into, near: near) is { } wrong) return wrong;
        offset = Add(into);
        return null;
    }

    /// <summary>Adds what a parameter is given that a scene leaves out.</summary>
    public int AddDefault(ApiParameter parameter, int index)
    {
        if (parameter.Default is string text) return AddText(text, index);
        if (parameter.Default is byte[] itself) return Add(itself);
        var into = new byte[DescribedValues.SizeOf(parameter.Type, near)];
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
}
