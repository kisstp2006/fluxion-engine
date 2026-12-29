// SPDX-License-Identifier: MIT OR Apache-2.0
// The plugin in a game: turned on by its name or by the one it had, and what the project's file says of graphs.
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

internal static unsafe class GraphPluginTests
{
    private const int Turns = 100;

    public static void Run(Action<bool, string> check)
    {
        foreach (var (name, file) in ((string, string)[])[("by its name", """ "plugins": { "enabled": ["Graphs"] } """), ("by the name it had", """ "plugins": { "enabled": ["Scripting"] } """)])
        {
            using var project = new GraphProject(file);
            var script = project.Put("counter", project.Add("graphs/counter.fxgraph", Counter()));
            project.Run(2);
            check(project.Game.Plugins.IsEnabled("Graphs") && Turned(script) >= Turns && Said(project, script).Length == 0, $"a project turns graphs on {name}: {Turned(script)} turns; {Said(project, script)}");
        }
        using (var strict = new GraphProject(""" "plugins": { "enabled": ["Graphs"] }, "graphs": { "steps_a_call": 40 } """))
        {
            var script = strict.Put("counter", strict.Add("counter.fxgraph", Counter()));
            strict.Run(1);
            check(Turned(script) is > 30 and < 50 && Said(strict, script).Contains("budget"), $"the project says after how many steps a call is ended: {Turned(script)} turns; {Said(strict, script)}");
        }
        using (var free = new GraphProject(""" "plugins": { "enabled": ["Graphs"] }, "graphs": { "steps_a_call": 0 } """))
        {
            var script = free.Put("counter", free.Add("counter.fxgraph", Counter()));
            free.Run(1);
            check(Turned(script) == Turns && Said(free, script).Length == 0, "nought is without a limit");
        }
        DescribesItself(check);
        check(PluginCatalog.Find("Graphs") is { Name: "Graphs", FormerIds: ["Scripting"] }, "the plugin is called as its folder");
    }

    /// <summary>Run by a tool that asks, a game plays nothing, and says what its graphs can call.</summary>
    private static void DescribesItself(Action<bool, string> check)
    {
        using var project = new GraphProject();
        var folder = project.PathOf("described");
        using var game = new GameApplication(GameApplicationOptions.FromArguments(["--project", project.Folder, "--user", project.PathOf(".user"), "--describe", folder]));
        game.SetState(new Playing());
        check(game.State is null, "a game that is asked what it is made of plays nothing");
        game.Run();
        var api = ApiDescription.Parse(File.ReadAllText(Path.Combine(folder, "graphs.api.json")));
        check(api.Hooks.ContainsKey("OnUpdate") && api.Functions.ContainsKey("Paints.Orange"), "and says what its graphs can call, its own functions too");
    }

    private sealed class Playing : GameState;

    private static int Turned(GraphScript script) => *(int*)script.Instance!.Variable("turns")!.Value.Address;

    private static string Said(GraphProject project, GraphScript script) =>
        string.Join("; ", project.Graphs.Host.Diagnostics(script.Graph!.Module).Select(said => $"{said.Severity} at {said.Line}: {said.Message}"));

    /// <summary>Goes round a hundred times as it starts.</summary>
    private static string Counter()
    {
        var graph = new GraphFile { Name = "counter" };
        graph.Variables.Add(new Variable { Name = "turns", Type = "int" });
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var loop = GraphGame.Node(start, "flow.for").Set("from", 0).Set("to", Turns);
        start.Link(entry, "then", loop, "in");
        start.Link(loop, "body", GraphGame.Add(start, "turns", null, null, 1), "in");
        return graph.Write();
    }
}
