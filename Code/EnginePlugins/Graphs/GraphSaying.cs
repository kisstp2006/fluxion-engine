// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Reflect;
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Scripting;

/// <summary>A message of a graph's own, as who listens to the graph's thing is told of it:
/// <code>
/// door.Connect((Entity _, in GraphSaying said) =>
/// {
///     if (said.Name == "Opened") _speed = said.Get&lt;float&gt;("speed");
/// });
/// </code>
/// Its values are there until the next frame ends.</summary>
public readonly unsafe struct GraphSaying
{
    private readonly byte* _values;

    internal GraphSaying(GraphScript script, GraphMessage message, byte* values)
    {
        (Script, Message) = (script, message);
        _values = values;
    }

    /// <summary>The graph on its thing.</summary>
    public GraphScript Script { get; }

    public GraphMessage Message { get; }

    public string Name => Message.Name;

    /// <summary>All its values, each at its place.</summary>
    internal void* Values => _values;

    /// <summary>One of its values, by its name.</summary>
    public T Get<T>(string value)
    {
        for (var index = 0; index < Message.Parameters.Count; index++)
        {
            var parameter = Message.Parameters[index];
            if (parameter.Name != value) continue;
            return GraphValues.TryRead<T>(parameter.TypeName, _values + Message.Places[index], Script.World, out var read) ? read
                : throw new InvalidOperationException($"{Message}: \"{value}\" is {GraphValues.Takes(parameter.Type)}, and no {typeof(T).Name}");
        }
        throw new ArgumentException($"{Message} holds no \"{value}\"");
    }

    public override string ToString() => Message.ToString();
}

/// <summary>Where the values of messages lie that are on their way, used again from frame to frame.</summary>
internal sealed unsafe class SayingRoom
{
    private const int PieceBytes = 16 * 1024, Alignment = 16;

    // Pieces rather than one array that grows: who was told of a message may still look at it.
    private readonly List<byte[]> _pieces = [];
    private int _piece, _used;

    /// <summary>Copies a message's values, with the texts in them.</summary>
    public byte* Copy(GraphMessage message, void** values)
    {
        var into = Take(message.Size);
        for (var index = 0; index < message.Places.Length; index++)
        {
            var parameter = message.Parameters[index];
            var at = into + message.Places[index];
            new ReadOnlySpan<byte>(values[index], parameter.Size).CopyTo(new Span<byte>(at, parameter.Size));
            if (parameter.HoldsText) CopyTexts(parameter.Type, at);
        }
        return into;
    }

    public void Clear() => (_piece, _used) = (0, 0);

    private void CopyTexts(ReflectType type, byte* at)
    {
        if (type.Kind == ReflectKind.String)
        {
            var letters = ((ReflectStr*)at)->Utf8;
            var into = Take(letters.Length);
            letters.CopyTo(new Span<byte>(into, letters.Length));
            *(ReflectStr*)at = new ReflectStr(into, (nuint)letters.Length);
        }
        else if (type.Kind == ReflectKind.Record)
            for (var index = 0; index < type.FieldCount; index++) CopyTexts(type.Field(index).Type, at + type.Field(index).Offset);
    }

    private byte* Take(int bytes)
    {
        while (_piece < _pieces.Count && _used + bytes > _pieces[_piece].Length) (_piece, _used) = (_piece + 1, 0);
        if (_piece == _pieces.Count) _pieces.Add(GC.AllocateUninitializedArray<byte>(Math.Max(bytes, PieceBytes), pinned: true));
        var at = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(_pieces[_piece], _used);
        _used = GraphValues.Aligned(_used + bytes, Alignment);
        return at;
    }
}
