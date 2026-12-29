// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Graph;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>What was seen of one graph as it ran, laid out by its code as it is now. In a frame it only counts and copies; what of it is told is written
/// when it is asked for. Neither takes memory once each node has run.</summary>
internal sealed unsafe class SeenOfGraph
{
    private const byte Ran = 1, Told = 2;

    /// <summary>An input or an output of a node: which, its first mark says.</summary>
    private struct Socket
    {
        public int InFrame, Size, Room;
        public ValueText Text;
        public JsonEncodedText Pin;
        public uint Node;
        public int Function;
        public bool IsInput;
        /// <summary><see cref="Ran"/> where it had a value since the last telling, <see cref="Told"/> where one was told of the thing that is told of.</summary>
        public byte Is;
        /// <summary>The call in which it was seen last, for a call that stands still.</summary>
        public int Call;
    }

    private readonly Socket[] _sockets;
    /// <summary>Each socket's last value, the one that was told, and the one of the last call: at its own place in each.</summary>
    private readonly byte[] _now, _told, _ofCall;
    private readonly JsonEncodedText _name;

    public SeenOfGraph(GraphWatch watch, GraphWatch.Followed of)
    {
        var graph = of.Graph;
        _name = JsonEncodedText.Encode(of.Name);
        var (types, handle) = (graph.Graphs.Host.Api.Types, graph.Graphs.Host.Api.HandleType);
        Functions = [.. GraphImage.Functions(graph.Image).Select((name, index) => new FunctionSeen(this, index, name))];
        var room = 0;
        _sockets = [.. GraphImage.Sockets(graph.Image).Select(socket =>
        {
            var text = watch.TextOf(types.Find(socket.Type), handle);
            var made = new Socket { InFrame = socket.Offset, Size = text.Size, Room = room, Text = text, Pin = JsonEncodedText.Encode(socket.Pin), Function = -1 };
            room += text.HoldsText ? TextRoom : text.Size;
            return made;
        })];
        (_now, _told, _ofCall) = (new byte[room], new byte[room], new byte[room]);
    }

    public FunctionSeen[] Functions { get; }

    /// <summary>Text is gone when the call goes on, so it is kept as it is told: its length, and its characters.</summary>
    private const int TextRoom = sizeof(int) + ValueText.Longest * sizeof(char);

    /// <summary>One mark of the thing that is followed, or of any.</summary>
    public void Count(in GraphMark mark, GraphScript script)
    {
        var function = Functions[mark.Function];
        if (mark.Kind == MarkKind.Took)
        {
            if (mark.Number >= (uint)function.Wires.Length) Array.Resize(ref function.Wires, (int)mark.Number + 1);
            function.Wires[mark.Number]++;
        }
        else
        {
            if (mark.Kind == MarkKind.Ran) CollectionsMarshal.GetValueRefOrAddDefault(function.Nodes, mark.Number, out _)++;
            for (var index = 0; index < mark.Count; index++)
            {
                ref var socket = ref _sockets[mark.Socket(index)];
                Keep(ref socket, mark, script, _now);
                socket.Is |= Ran;
            }
        }
        (function.HasRun, function.By) = (true, script);
    }

    /// <summary>One mark of a call that may be stopped, whose values are kept apart from those of the thing that is followed.</summary>
    public void CountOfCall(in GraphMark mark, GraphScript script)
    {
        if (mark.Count == 0) return;
        var function = Functions[mark.Function];
        if (function.CallBy != script || function.CallFrame != mark.Frame) (function.CallBy, function.CallFrame, function.Call) = (script, mark.Frame, function.Call + 1);
        for (var index = 0; index < mark.Count; index++)
        {
            ref var socket = ref _sockets[mark.Socket(index)];
            Keep(ref socket, mark, script, _ofCall);
            socket.Call = function.Call;
        }
    }

    private static void Keep(ref Socket socket, in GraphMark mark, GraphScript script, byte[] into)
    {
        if (socket.Function < 0) (socket.Function, socket.Node, socket.IsInput) = ((int)mark.Function, mark.Number, mark.Kind == MarkKind.Ran);
        var value = (byte*)mark.Frame + socket.InFrame;
        if (!socket.Text.HoldsText)
        {
            new ReadOnlySpan<byte>(value, socket.Size).CopyTo(into.AsSpan(socket.Room));
            return;
        }
        var room = into.AsSpan(socket.Room, TextRoom);
        var line = new ShortLine(MemoryMarshal.Cast<byte, char>(room[sizeof(int)..]));
        socket.Text.Write(ref line, value, script.World);
        MemoryMarshal.Write(room, line.Text.Length);
    }

    /// <summary>All is told again, as to who has not heard any of it.</summary>
    public void TellAll()
    {
        foreach (ref var socket in _sockets.AsSpan()) socket.Is = 0;
        foreach (var function in Functions) function.Forget();
    }

    /// <summary>A function ran since the last telling: how often each of its nodes did, which wires it went along, and the values that are others by now.</summary>
    private void WriteRan(FunctionSeen function, Utf8JsonWriter json)
    {
        var by = function.By!;
        var isOther = function.ToldBy != by;
        function.ToldBy = by;
        json.WriteStartObject("ran");
        json.WriteString("graph", _name);
        json.WriteNumber("world", by.World.Number);
        json.WriteNumber("id", by.Entity.Id.Value);
        json.WriteString("function", function.Name);
        json.WriteStartArray("nodes");
        foreach (var (node, _) in function.Nodes)
        {
            ref var times = ref CollectionsMarshal.GetValueRefOrNullRef(function.Nodes, node);
            if (times == 0) continue;
            WritePair(json, node, times);
            times = 0;
        }
        json.WriteEndArray();
        json.WriteStartArray("took");
        for (var wire = 0; wire < function.Wires.Length; wire++)
        {
            if (function.Wires[wire] == 0) continue;
            WritePair(json, (uint)wire, function.Wires[wire]);
            function.Wires[wire] = 0;
        }
        json.WriteEndArray();
        json.WriteStartArray("values");
        foreach (ref var socket in _sockets.AsSpan())
        {
            if (socket.Function != function.Index) continue;
            if (isOther) socket.Is &= Ran;
            if ((socket.Is & Ran) == 0) continue;
            var size = socket.Text.HoldsText ? TextRoom : socket.Size;
            var now = _now.AsSpan(socket.Room, size);
            var told = _told.AsSpan(socket.Room, size);
            if (socket.Text.HoldsText) now[(sizeof(int) + MemoryMarshal.Read<int>(now) * sizeof(char))..].Clear();
            var isNew = (socket.Is & Told) == 0 || !now.SequenceEqual(told);
            socket.Is = Told;
            if (!isNew) continue;
            now.CopyTo(told);
            WriteValue(json, socket, _now, by);
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WritePair(Utf8JsonWriter json, uint number, int times)
    {
        json.WriteStartArray();
        json.WriteNumberValue(number);
        json.WriteNumberValue(times);
        json.WriteEndArray();
    }

    /// <summary>The values of the call that stands still in a function, as far as it came.</summary>
    public void WriteValuesOfCall(int function, Utf8JsonWriter json)
    {
        var (call, by) = (Functions[function].Call, Functions[function].CallBy);
        foreach (ref readonly var socket in _sockets.AsSpan())
            if (socket.Function == function && socket.Call == call && by is not null) WriteValue(json, socket, _ofCall, by);
    }

    private static void WriteValue(Utf8JsonWriter json, in Socket socket, byte[] from, GraphScript by)
    {
        json.WriteStartArray();
        json.WriteNumberValue(socket.Node);
        json.WriteStringValue(socket.Pin);
        json.WriteBooleanValue(socket.IsInput);
        if (socket.Text.HoldsText)
        {
            var room = from.AsSpan(socket.Room, TextRoom);
            json.WriteStringValue(MemoryMarshal.Cast<byte, char>(room[sizeof(int)..])[..MemoryMarshal.Read<int>(room)]);
        }
        else
        {
            var line = new ShortLine(stackalloc char[ValueText.Longest]);
            // At the end of the room there may be one of no size.
            fixed (byte* at = from.AsSpan(socket.Room)) socket.Text.Write(ref line, at, by.IsAttached ? by.World : null);
            json.WriteStringValue(line.Text);
        }
        json.WriteEndArray();
    }

    /// <summary>One function, by its place in the graph's file.</summary>
    internal sealed class FunctionSeen
    {
        public FunctionSeen(SeenOfGraph graph, int index, string name)
        {
            (Index, Name) = (index, name);
            Write = json => graph.WriteRan(this, json);
        }

        public int Index { get; }
        public string Name { get; }
        /// <summary>Writes what it did since this was asked for last.</summary>
        public Action<Utf8JsonWriter> Write { get; }

        /// <summary>How often each node ran since the last telling.</summary>
        public readonly Dictionary<uint, int> Nodes = [];
        /// <summary>The same of each wire, by its place among the function's.</summary>
        public int[] Wires = [];
        public bool HasRun;
        /// <summary>The thing that it ran on last, and that of the last telling.</summary>
        public GraphScript? By, ToldBy;

        /// <summary>The call that marks came from last.</summary>
        public GraphScript? CallBy;
        public nint CallFrame;
        public int Call;

        public void Forget()
        {
            Nodes.Clear();
            Array.Clear(Wires);
            (HasRun, By, ToldBy, CallBy) = (false, null, null, null);
        }
    }
}
