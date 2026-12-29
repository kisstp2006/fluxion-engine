// SPDX-License-Identifier: MIT OR Apache-2.0
// The nodes of a graph's function, written one after the other as they run.
using System.Text.Json.Nodes;
using Fluxion.Graph.Compiler;

namespace Fluxion.GraphGames.Tests;

/// <summary>What a socket is given: a constant, or what another node gives.</summary>
internal readonly record struct Given(string Socket, JsonNode? Constant, Node? From = null, string Pin = "value");

internal sealed class Steps
{
    private readonly Function _function;
    private Node _last;
    private string _after = "then";

    private Steps(GraphFile graph, string name, FunctionKind kind, string @event)
    {
        _function = new Function { Name = name, Kind = kind, Event = @event };
        graph.Functions.Add(_function);
        _last = Entry = _function.Add("entry");
    }

    public static Steps Hook(GraphFile graph, string name) => new(graph, name, FunctionKind.Hook, "");

    public static Steps On(GraphFile graph, string @event) => new(graph, "On" + @event.Replace(".", ""), FunctionKind.Handler, @event);

    /// <summary>A function of the graph's own.</summary>
    public static Steps Function(GraphFile graph, string name, string result, params Param[] given)
    {
        var steps = new Steps(graph, name, FunctionKind.Function, "");
        (steps._function.Result, steps._function.Params) = (result, [.. given]);
        return steps;
    }

    /// <summary>Scenes may call it.</summary>
    public void Offered() => _function.Connectable = true;

    /// <summary>What it begins with: the hook's or the event's values come from it.</summary>
    public Node Entry { get; }

    /// <summary>A node that gives a value.</summary>
    public Node Value(string kind, string member, params Given[] given)
    {
        var node = _function.Add(kind);
        node.Member = member;
        foreach (var one in given)
            if (one.From is { } from) _function.Link(from, one.Pin, node, one.Socket);
            else node.Set(one.Socket, one.Constant);
        return node;
    }

    /// <summary>A node of a record's, that makes it or takes it apart.</summary>
    public Node Record(string kind, string type, params Given[] given)
    {
        var node = Value(kind, "", given);
        node.Type = type;
        return node;
    }

    /// <summary>What a heard message says, taken apart.</summary>
    public Node Heard(string message) => Record("break", message, Of("value", Entry, "payload"));

    public Node Call(string member, params Given[] given) => Value("call", member, given);

    /// <summary>The next step.</summary>
    public Node Do(string kind, string member, params Given[] given)
    {
        var node = Value(kind, member, given);
        _function.Link(_last, _after, node, "in");
        (_last, _after) = (node, "then");
        return node;
    }

    public Node DoCall(string member, params Given[] given) => Do("call", member, given);

    /// <summary>What follows is done where <paramref name="condition"/> is so.</summary>
    public void If(Node condition, string pin = "value")
    {
        Do("flow.branch", "", new Given("condition", null, condition, pin));
        _after = "true";
    }

    /// <summary>What follows is done after this way out of the last step, or of <paramref name="step"/>.</summary>
    public Steps After(string way, Node? step = null)
    {
        (_last, _after) = (step ?? _last, way);
        return this;
    }

    public Node This() => Value("self", "");

    public static Given Of(string socket, Node from, string pin = "value") => new(socket, null, from, pin);

    public static Given Is(string socket, JsonNode? constant) => new(socket, constant);

    public static JsonObject Two(double x, double y) => new() { ["X"] = x, ["Y"] = y };

    public static JsonObject Three(double x, double y, double z) => new() { ["X"] = x, ["Y"] = y, ["Z"] = z };
}
