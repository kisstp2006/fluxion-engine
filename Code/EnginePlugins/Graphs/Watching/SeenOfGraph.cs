// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.World;
using Fluxion.Graph;

namespace Fluxion.Plugins.Scripting;

/// <summary>What was seen of one graph as it ran, laid out by its code as it is now. The machine counts and copies by itself while a frame runs (<see cref="GraphSeen"/>);
/// what of it is told is written when it is asked for. Neither takes memory.</summary>
internal sealed unsafe class SeenOfGraph : IDisposable
{
    /// <summary>An input or an output of a node.</summary>
    private struct Socket
    {
        public int InFrame, Size, Room;
        public ValueText Text;
        public JsonEncodedText Pin;
        public uint Node;
        /// <summary>By its place in the graph; -1 for one that no mark shows.</summary>
        public int Function;
        public bool IsInput;
        /// <summary>Whether its last value was told of the thing that is told of.</summary>
        public bool IsTold;
        /// <summary>Of one that is written at once: whether that was since the last telling, and in which call.</summary>
        public bool IsWritten;
        public uint Call;
    }

    /// <summary>How many bytes of a value's texts are kept: as many letters as are told of it at most, and one more, which says that there are more.</summary>
    private const int BytesOfText = (ValueText.Longest + 1) * 3;
    /// <summary>What is written at once: its length, and its characters.</summary>
    private const int RoomOfWritten = sizeof(int) + ValueText.Longest * sizeof(char);

    private readonly Socket[] _sockets;
    /// <summary>What was told of each socket, and what was written of those that are written at once, each at its own place.</summary>
    private readonly byte[] _told, _written;
    private readonly JsonEncodedText _name;

    public SeenOfGraph(GraphWatch watch, GraphWatch.Followed of)
    {
        var graph = of.Graph;
        _name = JsonEncodedText.Encode(of.Name);
        Seen = new GraphSeen(graph.Graphs.Runtime, graph.Module, BytesOfText);
        var room = 0;
        _sockets = [.. GraphImage.Sockets(graph.Image).Select(socket =>
        {
            var text = watch.TextOf(graph.Graphs.TypeNamed(socket.Type));
            var size = text.IsGoneAfterwards ? RoomOfWritten : text.HoldsText ? text.Size + BytesOfText : text.Size;
            var made = new Socket { InFrame = socket.Offset, Size = size, Room = room, Text = text, Pin = JsonEncodedText.Encode(socket.Pin), Function = -1 };
            room += size;
            return made;
        })];
        (_told, _written) = (new byte[room], new byte[room]);
        for (var index = 0; index < _sockets.Length; index++) Seen.Keep(index, !_sockets[index].Text.IsGoneAfterwards);
        Functions = [.. GraphImage.Functions(graph.Image).Select((name, index) => new FunctionSeen(this, index, name))];
        foreach (ref readonly var mark in Seen.Marks)
            for (var index = mark.Socket; index < mark.Socket + mark.Values; index++)
            {
                ref var socket = ref _sockets[index];
                (socket.Function, socket.Node, socket.IsInput) = ((int)mark.Function, mark.Number, mark.Kind == MarkKind.Ran);
            }
    }

    public void Dispose() => Seen.Dispose();

    /// <summary>What the machine counts and copies into.</summary>
    public GraphSeen Seen { get; }

    public FunctionSeen[] Functions { get; }

    /// <summary>Where the watch is told in the middle of a call: at the nodes that may be stopped at, or at every one; and where there is a value that has to be written at
    /// once.</summary>
    /// <param name="stops">Each a node by its <see cref="GraphWatch.Key"/>.</param>
    public void StopAt(ulong[] stops, bool everywhere)
    {
        Seen.Step = everywhere;
        for (var index = 0; index < Seen.Marks.Length; index++)
        {
            ref readonly var mark = ref Seen.Marks[index];
            var isStop = mark.Kind == MarkKind.Ran && stops.AsSpan().Contains(GraphWatch.Key(mark.Function, mark.Number));
            for (var socket = mark.Socket; socket < mark.Socket + mark.Values; socket++) isStop |= _sockets[socket].Text.IsGoneAfterwards;
            Seen.Stops[index] = isStop ? (byte)1 : (byte)0;
        }
    }

    /// <summary>What of a mark has to be written at once: a list is empty, or another's, by the time that it is told.</summary>
    public void WriteAtOnce(in GraphMark mark, GameWorld world)
    {
        for (var index = 0; index < mark.Count; index++)
        {
            ref var socket = ref _sockets[mark.Socket(index)];
            if (!socket.Text.IsGoneAfterwards) continue;
            var room = _written.AsSpan(socket.Room, RoomOfWritten);
            // All of it is compared with what was told.
            room.Clear();
            var line = new ShortLine(MemoryMarshal.Cast<byte, char>(room[sizeof(int)..]));
            socket.Text.Write(ref line, (byte*)mark.Frame + socket.InFrame, world);
            MemoryMarshal.Write(room, line.Text.Length);
            (socket.IsWritten, socket.Call) = (true, Seen.Call((int)mark.Function));
        }
    }

    /// <summary>All is told anew, as to who has not heard any of it, and from here on.</summary>
    public void TellAll()
    {
        Seen.Times.Clear();
        for (var index = 0; index < _sockets.Length; index++)
        {
            Seen.Take(index);
            (_sockets[index].IsTold, _sockets[index].IsWritten) = (false, false);
        }
        foreach (var function in Functions) function.Left = function.ToldOf = null;
    }

    /// <summary>A thing goes, of which something may be told yet.</summary>
    public void Leave(GraphScript script)
    {
        foreach (var function in Functions)
            if (ThingOf(function.Index) == script) function.Left = Named(script);
    }

    private GraphScript? ThingOf(int function) => Seen.By(function)?.Owner as GraphScript;

    private static (int World, ulong Id) Named(GraphScript script) => (script.World.Number, script.Entity.Id.Value);

    /// <summary>Whether a function ran since the last telling.</summary>
    public bool HasRun(FunctionSeen function) => function.HasRun(Seen);

    /// <summary>A function ran since the last telling: how often each of its nodes did, which wires it went along, and the values that are others by now.</summary>
    private void WriteRan(FunctionSeen function, Utf8JsonWriter json)
    {
        var by = ThingOf(function.Index);
        var its = by is null ? function.Left.GetValueOrDefault() : Named(by);
        var isOther = function.ToldOf != its;
        function.ToldOf = its;
        function.Count(Seen);
        json.WriteStartObject("ran");
        json.WriteString("graph", _name);
        json.WriteNumber("world", its.World);
        json.WriteNumber("id", its.Id);
        json.WriteString("function", function.Name);
        json.WriteStartArray("nodes");
        for (var node = 0; node < function.Nodes.Length; node++) WritePair(json, function.Nodes[node], ref function.TimesOfNodes[node]);
        json.WriteEndArray();
        json.WriteStartArray("took");
        for (var wire = 0; wire < function.TimesOfWires.Length; wire++) WritePair(json, (uint)wire, ref function.TimesOfWires[wire]);
        json.WriteEndArray();
        json.WriteStartArray("values");
        for (var index = 0; index < _sockets.Length; index++)
        {
            ref var socket = ref _sockets[index];
            if (socket.Function != function.Index) continue;
            socket.IsTold &= !isOther;
            var hasNew = socket.IsWritten || (Seen.Take(index) & SeenState.Seen) != 0;
            socket.IsWritten = false;
            if (!hasNew) continue;
            var now = Bytes(index);
            var told = _told.AsSpan(socket.Room, socket.Size);
            if (socket.IsTold && now.SequenceEqual(told)) continue;
            now.CopyTo(told);
            socket.IsTold = true;
            WriteValue(json, index, by?.World);
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>A socket's last value as it is kept, its texts with it.</summary>
    private ReadOnlySpan<byte> Bytes(int index)
    {
        ref readonly var socket = ref _sockets[index];
        return socket.Text.IsGoneAfterwards ? _written.AsSpan(socket.Room, socket.Size) : new ReadOnlySpan<byte>((void*)Seen.Value(index).Address, socket.Size);
    }

    private static void WritePair(Utf8JsonWriter json, uint number, ref uint times)
    {
        if (times == 0) return;
        json.WriteStartArray();
        json.WriteNumberValue(number);
        json.WriteNumberValue(times);
        json.WriteEndArray();
        times = 0;
    }

    /// <summary>The values of the call that stands still in a function, as far as it came.</summary>
    public void WriteValuesOfCall(int function, GameWorld world, Utf8JsonWriter json)
    {
        var call = Seen.Call(function);
        for (var index = 0; index < _sockets.Length; index++)
        {
            ref readonly var socket = ref _sockets[index];
            if (socket.Function == function && call == (socket.Text.IsGoneAfterwards ? socket.Call : Seen.CallOf(index))) WriteValue(json, index, world);
        }
    }

    private void WriteValue(Utf8JsonWriter json, int index, GameWorld? world)
    {
        ref readonly var socket = ref _sockets[index];
        json.WriteStartArray();
        json.WriteNumberValue(socket.Node);
        json.WriteStringValue(socket.Pin);
        json.WriteBooleanValue(socket.IsInput);
        if (socket.Text.IsGoneAfterwards)
        {
            var room = Bytes(index);
            json.WriteStringValue(MemoryMarshal.Cast<byte, char>(room[sizeof(int)..])[..MemoryMarshal.Read<int>(room)]);
        }
        else
        {
            var line = new ShortLine(stackalloc char[ValueText.Longest]);
            socket.Text.Write(ref line, (byte*)Seen.Value(index).Address, world);
            json.WriteStringValue(line.Text);
        }
        json.WriteEndArray();
    }

    /// <summary>One function, by its place in the graph's file.</summary>
    internal sealed class FunctionSeen
    {
        /// <summary>Its marks among the graph's, and for each the place of its node or wire among those that are told.</summary>
        private readonly int _first;
        private readonly int[] _places;

        public FunctionSeen(SeenOfGraph graph, int index, string name)
        {
            (Index, Name) = (index, name);
            Write = json => graph.WriteRan(this, json);
            var marks = graph.Seen.Marks;
            while (_first < marks.Length && marks[_first].Function != index) _first++;
            var end = _first;
            while (end < marks.Length && marks[end].Function == index) end++;
            var its = marks[_first..end];
            var nodes = new List<uint>();
            var wires = 0;
            _places = new int[its.Length];
            for (var at = 0; at < its.Length; at++)
            {
                var number = its[at].Number;
                if (its[at].Kind == MarkKind.Ran && !nodes.Contains(number)) nodes.Add(number);
                if (its[at].Kind == MarkKind.Took) wires = Math.Max(wires, (int)number + 1);
                _places[at] = its[at].Kind switch { MarkKind.Ran => nodes.IndexOf(number), MarkKind.Took => (int)number, _ => -1 };
            }
            (Nodes, TimesOfNodes, TimesOfWires) = ([.. nodes], new uint[nodes.Count], new uint[wires]);
        }

        public int Index { get; }
        public string Name { get; }
        /// <summary>Writes what it did since this was asked for last.</summary>
        public Action<Utf8JsonWriter> Write { get; }

        /// <summary>Its nodes, and how often each ran since the last telling; and the same of its wires by their places.</summary>
        public readonly uint[] Nodes, TimesOfNodes, TimesOfWires;

        /// <summary>The thing of the last telling; and the one that it ran on last, where that is gone.</summary>
        public (int World, ulong Id)? ToldOf, Left;

        /// <summary>Whether it ran since the last telling.</summary>
        public bool HasRun(GraphSeen seen) => seen.Times.Slice(_first, _places.Length).ContainsAnyExcept(0u);

        /// <summary>Takes over what the machine counted. A node whose code stands in several places ran as often as all of them say.</summary>
        public void Count(GraphSeen seen)
        {
            var marks = seen.Marks.Slice(_first, _places.Length);
            var times = seen.Times.Slice(_first, _places.Length);
            for (var at = 0; at < _places.Length; at++)
                if (times[at] > 0 && _places[at] >= 0) (marks[at].Kind == MarkKind.Took ? TimesOfWires : TimesOfNodes)[_places[at]] += times[at];
            times.Clear();
        }
    }
}
