// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Graph;

namespace Fluxion.Plugins.Scripting;

// How it comes to know: the machine calls for each mark of a thing that is watched. What is told of it does not hang on this.
internal sealed unsafe partial class SeenOfGraph
{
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
        if (!socket.Text.PointsAtIt)
        {
            new ReadOnlySpan<byte>(value, socket.Size).CopyTo(into.AsSpan(socket.Room));
            return;
        }
        var room = into.AsSpan(socket.Room, TextRoom);
        var line = new ShortLine(MemoryMarshal.Cast<byte, char>(room[sizeof(int)..]));
        socket.Text.Write(ref line, value, script.World);
        MemoryMarshal.Write(room, line.Text.Length);
    }
}
