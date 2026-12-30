// SPDX-License-Identifier: MIT OR Apache-2.0
// The graphs the tests run on entities, built as an editor would save them.
using System.Text.Json.Nodes;
using Fluxion.Graph.Compiler;

namespace Fluxion.GraphsPlugin.Tests;

internal static class GraphGame
{
    /// <summary>Starts its entity's timer and counts what follows: frames and their time, the timeouts its entity
    /// hears, and a second's wait. The second version counts two a frame and has a variable more.</summary>
    public static string Blinker(int version)
    {
        var graph = new GraphFile { Name = "blinker" };
        if (version == 2) graph.Variables.Add(new Variable { Name = "extra", Type = "int", Default = 7 });
        graph.Variables.Add(new Variable { Name = "ticks", Type = "int", Exported = true });
        graph.Variables.Add(new Variable { Name = "elapsed", Type = "float" });
        graph.Variables.Add(new Variable { Name = "heard", Type = "int" });
        graph.Variables.Add(new Variable { Name = "waited", Type = "bool" });

        // OnStart: the timer started at half a second, then a second's wait, then waited = true.
        var start = Hook(graph, "OnStart", out var began);
        var timer = Node(start, "call", "Timer.Start").Set("seconds", 0.5);
        start.Link(Node(start, "self"), "value", timer, "self");
        start.Link(began, "then", timer, "in");
        var wait = Node(start, "flow.wait").Set("seconds", 1.0);
        start.Link(timer, "then", wait, "in");
        var waited = Node(start, "var.set", "waited").Set("value", true);
        start.Link(wait, "then", waited, "in");

        // OnUpdate(delta): elapsed += delta, then ticks += 1 (2 in the second version).
        var update = Hook(graph, "OnUpdate", out var frame);
        var elapsed = Add(update, "elapsed", frame, "delta", null);
        update.Link(frame, "then", elapsed, "in");
        var ticks = Add(update, "ticks", null, null, version == 2 ? 2 : 1);
        update.Link(elapsed, "then", ticks, "in");

        // On each Timer.Timeout its entity hears: heard += 1.
        var handler = new Function { Name = "OnTimeout", Kind = FunctionKind.Handler, Event = "Timer.Timeout" };
        graph.Functions.Add(handler);
        var heard = Add(handler, "heard", null, null, 1);
        handler.Link(handler.Add("entry"), "then", heard, "in");
        return graph.Write();
    }

    /// <summary>Each frame finds the input action named <paramref name="name"/> and presses it, keeping whether it is
    /// down: text given to the engine.</summary>
    public static string Finder(string name)
    {
        var graph = new GraphFile { Name = "finder" };
        graph.Variables.Add(new Variable { Name = "down", Type = "bool" });
        var update = Hook(graph, "OnUpdate", out var entry);
        var find = Node(update, "call", "InputActions.Find").Set("name", name);
        update.Link(entry, "then", find, "in");
        var press = Node(update, "call", "InputAction.Press").Set("strength", 1.0);
        update.Link(find, "value", press, "self");
        update.Link(find, "then", press, "in");
        var isDown = Node(update, "call", "InputAction.IsDown");
        update.Link(find, "value", isDown, "self");
        var down = Node(update, "var.set", "down");
        update.Link(isDown, "value", down, "value");
        update.Link(press, "then", down, "in");
        return graph.Write();
    }

    /// <summary>Seeds the random numbers with 7 and draws two, and asks whether any controller is connected and how
    /// many fingers there are: the engine's parts a graph reaches through the API.</summary>
    public static string Asker()
    {
        var graph = new GraphFile { Name = "asker" };
        graph.Variables.Add(new Variable { Name = "first", Type = "int" });
        graph.Variables.Add(new Variable { Name = "second", Type = "int" });
        graph.Variables.Add(new Variable { Name = "pad", Type = "bool" });
        graph.Variables.Add(new Variable { Name = "fingers", Type = "int" });
        var update = Hook(graph, "OnUpdate", out var frame);
        var seed = Node(update, "call", "Randomness.Seed").Set("seed", 7);
        update.Link(frame, "then", seed, "in");
        var last = seed;
        foreach (var name in (string[])["first", "second"])
        {
            var draw = Node(update, "call", "Randomness.Int").Set("min", 0).Set("max", 1000);
            update.Link(last, "then", draw, "in");
            var set = Node(update, "var.set", name);
            update.Link(draw, "value", set, "value");
            update.Link(draw, "then", set, "in");
            last = set;
        }
        var pad = Node(update, "var.set", "pad");
        update.Link(Node(update, "call", "Gamepads.IsConnected").Set("slot", -1), "value", pad, "value");
        update.Link(last, "then", pad, "in");
        var fingers = Node(update, "var.set", "fingers");
        update.Link(Node(update, "call", "Touch.Count"), "value", fingers, "value");
        update.Link(pad, "then", fingers, "in");
        return graph.Write();
    }

    /// <summary>Counts the presses its <c>OnInput</c> hears and takes them, and counts what its
    /// <c>OnUnhandledInput</c> hears: input as a record, and a hook's result.</summary>
    public static string Taker()
    {
        var graph = new GraphFile { Name = "taker" };
        graph.Variables.Add(new Variable { Name = "presses", Type = "int" });
        graph.Variables.Add(new Variable { Name = "unhandled", Type = "int" });

        var input = Hook(graph, "OnInput", out var heard);
        var parts = Node(input, "break");
        parts.Type = "ScriptInput";
        input.Link(heard, "input", parts, "value");
        var pressed = Node(input, "flow.branch");
        input.Link(heard, "then", pressed, "in");
        input.Link(parts, "Pressed", pressed, "condition");
        var counted = Add(input, "presses", null, null, 1);
        input.Link(pressed, "true", counted, "in");
        input.Link(counted, "then", Node(input, "return").Set("value", true), "in");
        input.Link(pressed, "false", Node(input, "return").Set("value", false), "in");

        var unhandled = Hook(graph, "OnUnhandledInput", out var missed);
        var noted = Add(unhandled, "unhandled", null, null, 1);
        unhandled.Link(missed, "then", noted, "in");
        unhandled.Link(noted, "then", Node(unhandled, "return").Set("value", false), "in");
        return graph.Write();
    }

    /// <summary>Counts how often its <c>OnInput</c> hears the space bar pressed: by the event itself, and by the key's state.</summary>
    public static string Knocker()
    {
        var graph = new GraphFile { Name = "knocker" };
        graph.Variables.Add(new Variable { Name = "knocks", Type = "int" });
        graph.Variables.Add(new Variable { Name = "asked", Type = "int" });
        var input = Hook(graph, "OnInput", out var heard);
        var both = Node(input, "flow.sequence");
        input.Link(heard, "then", both, "in");
        Count("0", "knocks", "ScriptInput.IsPress");
        Count("1", "asked", "Keyboard.JustPressed");
        return graph.Write();

        void Count(string way, string counted, string question)
        {
            var isSo = Node(input, "call", question).Set("key", "Space");
            if (question.StartsWith("ScriptInput")) input.Link(heard, "input", isSo, "input");
            var branch = Node(input, "flow.branch");
            input.Link(both, way, branch, "in");
            input.Link(isSo, "value", branch, "condition");
            input.Link(branch, "true", Add(input, counted, null, null, 1), "in");
        }
    }

    /// <summary>Keeps <c>Doors.Twice</c> of 3 each frame, what else it takes left to its defaults: a graph linked to a
    /// game's own part of the API.</summary>
    public static string Speeder()
    {
        var graph = new GraphFile { Name = "speeder" };
        graph.Variables.Add(new Variable { Name = "fast", Type = "float" });
        var update = Hook(graph, "OnUpdate", out var frame);
        var twice = Node(update, "call", "Doors.Twice").Set("speed", 3);
        var set = Node(update, "var.set", "fast");
        update.Link(frame, "then", twice, "in");
        update.Link(twice, "value", set, "value");
        update.Link(twice, "then", set, "in");
        return graph.Write();
    }

    /// <summary>An update that does nothing: what the VM costs a call before any work.</summary>
    public static string Idler()
    {
        var graph = new GraphFile { Name = "idler" };
        Hook(graph, "OnUpdate", out _);
        return graph.Write();
    }

    /// <summary>Moves a variable of its own by each frame's delta: what the benches' mover script does.</summary>
    public static string Mover()
    {
        var graph = new GraphFile { Name = "mover" };
        graph.Variables.Add(new Variable { Name = "x", Type = "float" });
        var update = Hook(graph, "OnUpdate", out var frame);
        var moved = Add(update, "x", frame, "delta", null);
        update.Link(frame, "then", moved, "in");
        return graph.Write();
    }

    /// <summary>Divides by a variable that is nought, each frame: what raises at a node.</summary>
    public static string Divider(out uint divide)
    {
        var graph = new GraphFile { Name = "divider" };
        graph.Variables.Add(new Variable { Name = "zero", Type = "int" });
        graph.Variables.Add(new Variable { Name = "result", Type = "int" });
        var update = Hook(graph, "OnUpdate", out var frame);
        var division = Node(update, "math.div").Set("a", 1);
        update.Link(Node(update, "var.get", "zero"), "value", division, "b");
        var set = Node(update, "var.set", "result");
        update.Link(division, "value", set, "value");
        update.Link(frame, "then", set, "in");
        divide = division.Id;
        return graph.Write();
    }

    /// <summary>Holds two handles a scene keeps: an entity it points at, and an input action.</summary>
    public static string Pointer(string handle)
    {
        var graph = new GraphFile { Name = "pointer" };
        graph.Variables.Add(new Variable { Name = "target", Type = handle, Exported = true });
        graph.Variables.Add(new Variable { Name = "action", Type = handle, Exported = true });
        Hook(graph, "OnStart", out _);
        return graph.Write();
    }

    /// <summary>Text kept: a title with a default, the name of its entity taken as it starts, and a code a scene gives.</summary>
    public static string Namer(string text)
    {
        var graph = new GraphFile { Name = "namer" };
        graph.Variables.Add(new Variable { Name = "title", Type = text, Default = "plain", Exported = true });
        graph.Variables.Add(new Variable { Name = "called", Type = text, Exported = true });
        graph.Variables.Add(new Variable { Name = "code", Type = text, Exported = true });
        var start = Hook(graph, "OnStart", out var entry);
        var called = Node(start, "var.set", "called");
        var name = Node(start, "call", "Entity.Name");
        start.Link(Node(start, "self"), "value", name, "self");
        start.Link(name, "value", called, "value");
        start.Link(entry, "then", called, "in");
        return graph.Write();
    }

    /// <summary>Each frame presses the input action whose handle it is given, then keeps whether the action is down
    /// and the frame's number: the engine's objects a graph holds by handle, and those in use. A handle's type is
    /// <paramref name="handle"/>, as the engine's API names it.</summary>
    public static string Presser(string handle)
    {
        var graph = new GraphFile { Name = "presser" };
        graph.Variables.Add(new Variable { Name = "action", Type = handle });
        graph.Variables.Add(new Variable { Name = "down", Type = "bool" });
        graph.Variables.Add(new Variable { Name = "frame", Type = "ulong" });
        var update = Hook(graph, "OnUpdate", out var entry);
        var press = Node(update, "call", "InputAction.Press").Set("strength", 1.0);
        update.Link(Node(update, "var.get", "action"), "value", press, "self");
        update.Link(entry, "then", press, "in");
        var isDown = Node(update, "call", "InputAction.IsDown");
        update.Link(Node(update, "var.get", "action"), "value", isDown, "self");
        var down = Node(update, "var.set", "down");
        update.Link(isDown, "value", down, "value");
        update.Link(press, "then", down, "in");
        var frame = Node(update, "var.set", "frame");
        update.Link(Node(update, "call", "FrameTime.Frame"), "value", frame, "value");
        update.Link(down, "then", frame, "in");
        return graph.Write();
    }

    public static Function Hook(GraphFile graph, string name, out Node entry)
    {
        var function = new Function { Name = name, Kind = FunctionKind.Hook };
        graph.Functions.Add(function);
        entry = function.Add("entry");
        return function;
    }

    public static Node Node(Function function, string kind, string member = "")
    {
        var node = function.Add(kind);
        node.Member = member;
        return node;
    }

    /// <summary>variable = variable + (a pin's value, or <paramref name="constant"/>): its setting node.</summary>
    public static Node Add(Function function, string variable, Node? from, string? pin, JsonNode? constant)
    {
        var sum = Node(function, "math.add");
        function.Link(Node(function, "var.get", variable), "value", sum, "a");
        if (from is not null) function.Link(from, pin!, sum, "b");
        else sum.Set("b", constant);
        var set = Node(function, "var.set", variable);
        function.Link(sum, "value", set, "value");
        return set;
    }
}
