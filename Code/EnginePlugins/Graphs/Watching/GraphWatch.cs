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
///         { "waits": { "graph": "uid://…", "at": [["Open", 1414213562]] } }   where the calls of whom is followed wait, each time that is elsewhere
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
    /// <summary>The thing in whose call the game stands still.</summary>
    private GraphScript? _standing;
    private Go? _go;
    private bool _areThingsOthers, _isHeard;
    /// <summary>Where calls wait, each a node by its <see cref="Key"/>: now, and as it was told last.</summary>
    private HashSet<ulong> _waits = [], _toldWaits = [];
    /// <summary>Whose waits were told last: null as somebody else is followed, and another once the graph was read again.</summary>
    private SeenOfGraph? _toldWaitsOf;
    private GraphPlace[] _places = new GraphPlace[8];
    private long _due;

    /// <summary>One graph's things, and what was seen of it.</summary>
    internal sealed class Followed(Graph graph)
    {
        public Graph Graph { get; } = graph;
        public string Name { get; } = graph.Asset == AssetId.None ? graph.Path : graph.Asset.ToString();
        public HashSet<GraphScript> Things { get; } = [];
        /// <summary>What was seen of the thing that is followed, or of all where any is; and of the others, which are only looked at so that one may stand still.</summary>
        public SeenOfGraph? Seen, SeenOfOthers;
        /// <summary>Function and node of each stop, as one number.</summary>
        public ulong[] Stops = [];

        /// <summary>What was seen says nothing any more, and nothing sees its things.</summary>
        public void Forget()
        {
            foreach (var script in Things) script.SeenBy = null;
            Seen?.Dispose();
            SeenOfOthers?.Dispose();
            Seen = SeenOfOthers = null;
        }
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
        // The next game on the same host follows them anew.
        foreach (var of in _followed)
        {
            of.Forget();
            of.Graph.Followed = null;
        }
    }

    /// <summary>How values of a type are written, found once for each.</summary>
    public ValueText TextOf(ReflectType type)
    {
        ref var text = ref CollectionsMarshal.GetValueRefOrAddDefault(_texts, type.Pointer, out _);
        return text ??= ValueText.Of(type, _graphs.Owner.Engine);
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
        if (script.IsFollowed) of.Seen?.Leave(script);
        script.SeenBy = null;
        _areThingsOthers |= Names(of, _watched);
        if (_step?.On == script) SetStep(null);
    }

    /// <summary>A graph's code is another: what was seen of the older one says nothing of it, and a function may have another place.</summary>
    public void Changed(Graph graph)
    {
        if (graph.Followed is not { } of) return;
        of.Forget();
        FindStops(of);
        Follow(of);
    }

    /// <summary>It is seen only where somebody asks for it.</summary>
    private void Follow(Followed of, GraphScript script)
    {
        script.IsFollowed = Names(of, _watched) && (_thing is not { } thing || script.Entity.Id.Value == thing.Id && script.World.Number == thing.World);
        var mayStop = of.Stops.Length > 0 || _step is { How: Go.Into } || _step?.On == script || _standing == script;
        if (!of.Graph.HasCode || !script.IsFollowed && !mayStop)
        {
            script.SeenBy = null;
            return;
        }
        ref var seen = ref script.IsFollowed ? ref of.Seen : ref of.SeenOfOthers;
        if (seen is null)
        {
            seen = new SeenOfGraph(this, of);
            SetStops(of, seen);
        }
        script.SeenBy = seen;
    }

    private void Follow(Followed of)
    {
        foreach (var script in of.Things) Follow(of, script);
        if (of.Seen is { } its) SetStops(of, its);
        if (of.SeenOfOthers is { } others) SetStops(of, others);
    }

    /// <summary>Where a call may have to stand still, the machine tells it. On the way from a node to the next one that is each of them, of whatever else is seen along with
    /// that call.</summary>
    private void SetStops(Followed of, SeenOfGraph seen) =>
        seen.StopAt(of.Stops, everywhere: _step is { How: Go.Into } || _step is { } step && step.On.Graph!.Followed == of && step.On.SeenBy == seen);

    private static bool Names(Followed of, string? graph) => graph is not null && (of.Name == graph || of.Graph.Path == graph);

    /// <summary>A mark of a thing that is seen, in the middle of its call: one at which it may have to stand still, or with something that is to be written at once.</summary>
    private void Hear(GraphMark mark)
    {
        if (mark.Instance?.Owner is not GraphScript { Graph.Followed: { } of, SeenBy: { } seen } script) return;
        seen.WriteAtOnce(mark, script.World);
        if (mark.Kind == MarkKind.Ran && (of.Stops.AsSpan().Contains(Key(mark.Function, mark.Number)) || _step is { } step && IsReached(step, mark, script))) Hold(of, seen, mark, script);
    }

    /// <summary>A node of a function as one number.</summary>
    public static ulong Key(uint function, uint node) => (ulong)function << 32 | node;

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

    private void Hold(Followed of, SeenOfGraph seen, in GraphMark mark, GraphScript script)
    {
        // Nobody could let it go on, or it is on its way out.
        if (_application.StandsMidFrame || _application.QuitRequested || !Live.IsWatched) return;
        TellRan();
        var (function, node, frame, calls) = (mark.Function, mark.Number, mark.Frame, mark.Calls());
        Live.Send(Channel, json => WriteHeld(json, of, seen, script, function, node, calls));
        _go = null;
        _standing = script;
        _application.StandStill(() => _go is not null || !Live.IsWatched);
        SetStep(_go is { } go and not Go.On ? new Step(go, script, frame, calls, _application.FrameCount) : null);
        _standing = null;
        Follow(of, script);
        Live.Send(Channel, static json => json.WriteBoolean("goes", true));
    }

    private unsafe void WriteHeld(Utf8JsonWriter json, Followed of, SeenOfGraph seen, GraphScript script, uint function, uint node, GraphPlace[] calls)
    {
        var functions = seen.Functions;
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
        Span<char> room = stackalloc char[ValueText.Longest];
        foreach (var variable in of.Graph.Variables)
        {
            var line = new ShortLine(room);
            TextOf(_graphs.TypeNamed(variable.Type)).Write(ref line, memory + variable.Offset, script.World);
            json.WriteString(variable.Name, line.Text);
        }
        json.WriteEndObject();
        json.WriteStartArray("values");
        seen.WriteValuesOfCall((int)function, script.World, json);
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
        _toldWaitsOf = null;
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
            foreach (var of in _followed)
            {
                of.Forget();
                FindStops(of);
                Follow(of);
            }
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
                if (seen.HasRun(function)) Live.Send(Channel, function.Write);
            }
            TellWaits(of, seen);
        }
    }

    private void TellWaits(Followed of, SeenOfGraph seen)
    {
        _waits.Clear();
        if (_graphs.Runtime.Waiting > 0)
            foreach (var script in of.Things)
                if (script is { IsFollowed: true, Instance: { } instance }) FindWaits(instance);
        if (_toldWaitsOf == seen && _waits.SetEquals(_toldWaits)) return;
        (_waits, _toldWaits, _toldWaitsOf) = (_toldWaits, _waits, seen);
        Live.Send(Channel, WriteWaits);
    }

    private void WriteWaits(Utf8JsonWriter json)
    {
        json.WriteStartObject("waits");
        json.WriteString("graph", _watched);
        json.WriteStartArray("at");
        foreach (var at in _toldWaits)
        {
            json.WriteStartArray();
            json.WriteStringValue(_toldWaitsOf!.Functions[at >> 32].Name);
            json.WriteNumberValue((uint)at);
            json.WriteEndArray();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private void FindWaits(GraphInstance instance)
    {
        var count = instance.Waits(_places);
        if (count > _places.Length) count = instance.Waits(_places = new GraphPlace[count * 2]);
        foreach (var place in _places.AsSpan(0, count))
            if (place.Node != ImageFormat.None) _waits.Add(Key(place.Function, place.Node));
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
