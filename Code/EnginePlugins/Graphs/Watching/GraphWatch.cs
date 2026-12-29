// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Graph;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// What the editor's page of a graph and a game that is played from it say to each other, on <see cref="Channel"/>: what one graph does on a thing is shown on
/// its wires as it runs, and the game stands still at the nodes where it is to.
/// <code>
/// editor: { "watch": { "graph": "uid://…", "world": 1, "id": 42 } }   the thing that is followed; without world and id any with the graph, and { } nobody
///         { "stops": [ { "graph": "uid://…", "function": "Open", "node": 1414213562 } ] }   all the nodes to stand still at, on whatever thing
///         { "go": "on" }                                              on, next, into or out, from where it stands
/// game:   { "graph": "uid://…", "count": 1, "things": [ { "graph": "uid://…", "world": 1, "id": 42, "name": "Café door 1" } ] }
///         { "ran": { "graph": "uid://…", "world": 1, "id": 42, "function": "Open", "nodes": [[node, times]], "took": [[wire, times]],
///                    "values": [[node, "pin", isInput, "text"]] } }
///         { "held": { "graph": "uid://…", "world": 1, "id": 42, "name": "Café door 1", "function": "Open", "node": 1414213562, "calls": [["Open", 1414213562]],
///                     "variables": { "Opening time": "0.8" }, "values": [[node, "pin", isInput, "text"]] } }
///         { "goes": true }
/// </code>
/// A wire is named by its place among its function's. <c>ran</c> comes at most ten times a second for each function, with what was counted since the last, and
/// the values that are others than told before. A game that the editor did not start is compiled without all of this.
/// </summary>
internal sealed class GraphWatch : IDisposable
{
    public const string Channel = "fluxion.graphs";

    /// <summary>How many things a list of them has at most; how many there are is told beside it.</summary>
    private const int MostThings = 200;
    private static readonly long TicksBetween = Stopwatch.Frequency / 10;

    /// <summary>How a call goes on from where it stands: until something else stops it, to the next node, into what the node calls, or out to who called it.</summary>
    private enum Go { On, Next, Into, Out }

    /// <summary>A node to stand still at, as the editor names it.</summary>
    private readonly record struct Stop(string Graph, string Function, uint Node);

    /// <summary>What stands still, and how it is to go on.</summary>
    private sealed record Step(Go How, GraphScript On, nint Frame, GraphPlace[] Calls, long GameFrame);

    private readonly Graphs _graphs;
    private readonly GameApplication _application;
    private readonly List<Followed> _followed = [];
    private readonly Dictionary<nint, ValueText> _texts = [];

    private string? _watched;
    private (int World, ulong Id)? _thing;
    private Stop[] _stops = [];
    private Step? _step;
    private Go? _go;
    private bool _areThingsOthers, _isHeard;
    private long _due;

    /// <summary>One graph's things, and what was seen of it.</summary>
    internal sealed class Followed(Graph graph)
    {
        public Graph Graph { get; } = graph;
        public string Name { get; } = graph.Asset == AssetId.None ? graph.Path : graph.Asset.ToString();
        public HashSet<GraphScript> Things { get; } = [];
        public SeenOfGraph? Seen;
        /// <summary>Function and node of each stop, as one number.</summary>
        public ulong[] Stops = [];
    }

    public GraphWatch(Graphs graphs, GameApplication application)
    {
        (_graphs, _application) = (graphs, application);
        graphs.Runtime.Marked += Hear;
        application.StandingStill += Tell;
        Live.On(Channel, Hear, alsoMidFrame: true);
    }

    public void Dispose()
    {
        Live.Off(Channel);
        _application.StandingStill -= Tell;
        _graphs.Runtime.Marked -= Hear;
    }

    /// <summary>How values of a type are written, found once for each.</summary>
    public ValueText TextOf(ReflectType type, ReflectType handle)
    {
        ref var text = ref CollectionsMarshal.GetValueRefOrAddDefault(_texts, type.Pointer, out _);
        return text ??= ValueText.Of(type, handle);
    }

    private Followed Of(Graph graph)
    {
        if (graph.Followed is { } known) return known;
        var made = graph.Followed = new Followed(graph);
        _followed.Add(made);
        FindStops(made);
        return made;
    }

    // ---- What the game's things tell it

    /// <summary>A thing begins to run a graph.</summary>
    public void Began(GraphScript script)
    {
        var of = Of(script.Graph!);
        of.Things.Add(script);
        Follow(of, script);
        _areThingsOthers |= Names(of, _watched);
    }

    public void Ended(GraphScript script)
    {
        var of = Of(script.Graph!);
        of.Things.Remove(script);
        _areThingsOthers |= Names(of, _watched);
        if (_step?.On == script) SetStep(null);
    }

    /// <summary>A graph's code is another: what was seen of the older one says nothing of it, and a function may have another place.</summary>
    public void Changed(Graph graph)
    {
        if (graph.Followed is not { } of) return;
        of.Seen = null;
        FindStops(of);
        Follow(of);
    }

    /// <summary>Its marks are told only where somebody asks for them.</summary>
    private void Follow(Followed of, GraphScript script)
    {
        script.IsFollowed = Names(of, _watched) && (_thing is not { } thing || script.Entity.Id.Value == thing.Id && script.World.Number == thing.World);
        script.Instance!.Watched = script.IsFollowed || of.Stops.Length > 0 || _step is { How: Go.Into } || _step?.On == script;
    }

    private void Follow(Followed of)
    {
        foreach (var script in of.Things) Follow(of, script);
    }

    private static bool Names(Followed of, string? graph) => graph is not null && (of.Name == graph || of.Graph.Path == graph);

    /// <summary>A mark of a thing that is watched, in the middle of its call.</summary>
    private void Hear(GraphMark mark)
    {
        if (mark.Instance?.Owner is not GraphScript { Graph.Followed: { } of } script) return;
        var seen = of.Seen ??= new SeenOfGraph(this, of);
        if (script.IsFollowed) seen.Count(mark, script);
        if (_stops.Length == 0 && _step is null) return;
        seen.CountOfCall(mark, script);
        if (mark.Kind == MarkKind.Ran && (of.Stops.AsSpan().Contains(Key(mark.Function, mark.Number)) || _step is { } step && IsReached(step, mark, script))) Hold(of, mark, script);
    }

    private static ulong Key(uint function, uint node) => (ulong)function << 32 | node;

    private void FindStops(Followed of)
    {
        if (_stops.Length == 0 && of.Stops.Length == 0) return;
        var functions = GraphImage.Functions(of.Graph.Image);
        of.Stops = [.. from stop in _stops where Names(of, stop.Graph) let function = Array.IndexOf(functions, stop.Function) where function >= 0 select Key((uint)function, stop.Node)];
    }

    // ---- Standing still

    /// <summary>Whether the call that stood still has come to where it is to stand again. A wait is stepped over too: the call is the same when it goes on.</summary>
    private bool IsReached(Step step, in GraphMark mark, GraphScript script)
    {
        if (script == step.On && mark.Frame <= step.Frame)
        {
            // One of its own calls: the same as before or, once that has returned, the one that called it.
            var up = step.Calls.Length - 1 - mark.Depth;
            if (up < 0 || up >= step.Calls.Length || step.Calls[up].Function != mark.Function) return false;
            if (_graphs.Runtime.NodeAt(mark.Module, mark.Function, 0) != mark.Number) return up > 0 || step.How != Go.Out;
            // It begins anew: the call that stood still is over.
            SetStep(null);
            return false;
        }
        // What the node called, in whatever thing.
        return step.How == Go.Into && mark.Frame > step.Frame && step.GameFrame == _application.FrameCount;
    }

    private void SetStep(Step? step)
    {
        if (_step == step) return;
        _step = step;
        _followed.ForEach(Follow);
    }

    private void Hold(Followed of, in GraphMark mark, GraphScript script)
    {
        // Nobody could let it go on, or it is on its way out.
        if (_application.StandsMidFrame || _application.QuitRequested || !Live.IsWatched) return;
        TellRan();
        var (function, node, frame, calls) = (mark.Function, mark.Number, mark.Frame, mark.Calls());
        Live.Send(Channel, json => WriteHeld(json, of, script, function, node, calls));
        _go = null;
        _application.StandStill(() => _go is not null || !Live.IsWatched);
        SetStep(_go is { } go and not Go.On ? new Step(go, script, frame, calls, _application.FrameCount) : null);
        Live.Send(Channel, static json => json.WriteBoolean("goes", true));
    }

    private unsafe void WriteHeld(Utf8JsonWriter json, Followed of, GraphScript script, uint function, uint node, GraphPlace[] calls)
    {
        var functions = of.Seen!.Functions;
        json.WriteStartObject("held");
        WriteThing(json, of, script);
        json.WriteString("function", functions[function].Name);
        json.WriteNumber("node", node);
        json.WriteStartArray("calls");
        foreach (var call in calls)
        {
            json.WriteStartArray();
            json.WriteStringValue(functions[call.Function].Name);
            json.WriteNumberValue(call.Node);
            json.WriteEndArray();
        }
        json.WriteEndArray();
        json.WriteStartObject("variables");
        var memory = (byte*)script.Instance!.Memory;
        var api = _graphs.Host.Api;
        Span<char> room = stackalloc char[ValueText.Longest];
        foreach (var variable in of.Graph.Variables)
        {
            var line = new ShortLine(room);
            TextOf(api.Types.Find(variable.Type), api.HandleType).Write(ref line, memory + variable.Offset, script.World);
            json.WriteString(variable.Name, line.Text);
        }
        json.WriteEndObject();
        json.WriteStartArray("values");
        of.Seen.WriteValuesOfCall((int)function, json);
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteThing(Utf8JsonWriter json, Followed of, GraphScript script)
    {
        json.WriteString("graph", of.Name);
        json.WriteNumber("world", script.World.Number);
        json.WriteNumber("id", script.Entity.Id.Value);
        json.WriteString("name", script.Entity.Name);
    }

    // ---- The talk

    private void Hear(JsonElement message)
    {
        if (message.TryGetProperty("go", out var go))
        {
            _go = go.GetString() switch { "next" => Go.Next, "into" => Go.Into, "out" => Go.Out, _ => Go.On };
            return;
        }
        if (message.TryGetProperty("watch", out var watch)) Watch(watch);
        if (message.TryGetProperty("stops", out var stops))
        {
            _stops = [.. from stop in stops.EnumerateArray() select new Stop(stop.GetProperty("graph").GetString()!, stop.GetProperty("function").GetString()!, stop.GetProperty("node").GetUInt32())];
            _followed.ForEach(FindStops);
        }
        _followed.ForEach(Follow);
    }

    private void Watch(JsonElement watch)
    {
        _watched = watch.TryGetProperty("graph", out var graph) ? graph.GetString() : null;
        _thing = watch.TryGetProperty("id", out var id) ? (watch.GetProperty("world").GetInt32(), id.GetUInt64()) : null;
        _areThingsOthers = _watched is not null;
        foreach (var of in _followed)
            if (Names(of, _watched)) of.Seen?.TellAll();
    }

    /// <summary>Tells what is new, at most ten times a second. Once a frame, and while the game stands still.</summary>
    public void Tell()
    {
        if (!Live.IsWatched)
        {
            if (!_isHeard) return;
            // The editor is gone, and what it asked for with it.
            (_isHeard, _watched, _thing, _stops, _step) = (false, null, null, [], null);
            _followed.ForEach(FindStops);
            _followed.ForEach(Follow);
            return;
        }
        _isHeard = true;
        var now = Stopwatch.GetTimestamp();
        if (now < _due) return;
        _due = now + TicksBetween;
        if (_areThingsOthers)
        {
            _areThingsOthers = false;
            Live.Send(Channel, WriteThings);
        }
        TellRan();
    }

    private void TellRan()
    {
        if (_watched is null) return;
        foreach (var of in _followed)
        {
            if (of.Seen is not { } seen || !Names(of, _watched)) continue;
            foreach (var function in seen.Functions)
            {
                if (!function.HasRun) continue;
                function.HasRun = false;
                Live.Send(Channel, function.Write);
            }
        }
    }

    private void WriteThings(Utf8JsonWriter json)
    {
        var of = _followed.Find(of => Names(of, _watched));
        json.WriteString("graph", _watched);
        json.WriteNumber("count", of?.Things.Count ?? 0);
        json.WriteStartArray("things");
        if (of is not null)
            foreach (var script in of.Things.Take(MostThings))
            {
                json.WriteStartObject();
                WriteThing(json, of, script);
                json.WriteEndObject();
            }
        json.WriteEndArray();
    }
}
