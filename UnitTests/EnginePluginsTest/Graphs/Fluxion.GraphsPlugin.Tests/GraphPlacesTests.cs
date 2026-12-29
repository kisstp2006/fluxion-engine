// SPDX-License-Identifier: MIT OR Apache-2.0
// Where something is wrong in a graph is said as the line of its file, to which an editor leads as to any other place, and its node.
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

internal static class GraphPlacesTests
{
    // The node 7 is there twice; the second divides by nought.
    private const string Divider = """
        {
          "fluxion_graph": 2, "name": "divider", "doc": "{ \"nodes\": [ { \"id\": 7 } ] }",
          "variables": [ { "name": "sum", "type": "int" } ],
          "functions": [
            { "name": "OnStart", "kind": "hook",
              "nodes": [
                { "id": 7, "kind": "entry", "at": [0, 0] }
              ],
              "links": [] },
            {
              "links": [ { "from": { "node": 1, "pin": "then" }, "to": { "node": 5, "pin": "in" } }, { "from": { "node": 7, "pin": "value" }, "to": { "node": 5, "pin": "value" } }, { "from": { "node": 9, "pin": "value" }, "to": { "node": 7, "pin": "b" } } ],
              "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 5, "kind": "var.set", "member": "sum" },
                { "id": 7, "kind": "math.div", "values": { "a": 1 } },
                { "id": 9, "kind": "var.get", "member": "sum" }
              ],
              "name": "OnUpdate", "kind": "hook" }
          ]
        }
        """;

    public static void Run(Action<bool, string> check)
    {
        var heard = new Heard();
        Log.AddWriter(heard);
        try
        {
            using var host = new GraphHost();
            using var world = new GameWorld(new FrameTime(GraphProject.FrameSeconds));
            host.Graphs.Attach(world);
            var divider = host.Graphs.Load("res://my doors/divider.fxgraph", Divider);
            world.Spawn().AddGraph(divider);
            world.Step();
            check(heard.Lines.Contains("res://my doors/divider.fxgraph:15, node 7: division by zero"), "an error is said at the line of its node: " + string.Join(" | ", heard.Lines));

            heard.Lines.Clear();
            host.Graphs.Reload(divider, Divider.Replace("math.div", "math.no_such"));
            check(heard.Lines is [var wrong, ..] && wrong.StartsWith("res://my doors/divider.fxgraph:15, node 7: OnUpdate: "), "and so is what keeps it from being compiled: " + string.Join(" | ", heard.Lines));

            heard.Lines.Clear();
            host.Graphs.Reload(divider, Divider[..200]);
            check(heard.Lines is [var broken, ..] && broken.StartsWith("res://my doors/divider.fxgraph: not a graph's file"), "a file broken off names itself: " + string.Join(" | ", heard.Lines));
        }
        finally
        {
            Log.RemoveWriter(heard);
        }
    }

    private sealed class Heard : LogWriter
    {
        public List<string> Lines { get; } = [];
        public override void Write(in LogEntry entry) => Lines.Add(entry.Text);
    }
}
