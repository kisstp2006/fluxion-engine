// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.Export;

/// <summary>Graphs go to players compiled, against what the game's own program has for them to call: neither the graph's text goes with the game nor what
/// compiles it. One with a problem ends the export.</summary>
public sealed class CompiledGraphs : IPlayersFileMaker
{
    /// <summary>What the graphs' plugin writes what graphs can call into.</summary>
    internal const string ApiFile = "graphs.api.json";
    private const string Extension = ".fxgraph";

    private (GameDescription Game, ApiDescription? Api)? _described;

    public bool Takes(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    public byte[] Make(string path, byte[] file, GameDescription game, ICollection<string> faults)
    {
        // Compiled already, by whoever made the project's file.
        if (GraphText.IsCompiled(file)) return file;
        if (_described is not { } described || described.Game != game) _described = described = (game, game.Text(ApiFile) is { } text ? ApiDescription.Parse(text) : null);
        // A game without the plugin runs no graph.
        if (described.Api is not { } api) return file;
        GraphFile graph;
        try
        {
            graph = GraphFile.Parse(GraphText.Of(file));
        }
        catch (Exception unreadable) when (GraphText.IsUnreadable(unreadable))
        {
            faults.Add($"{GameFiles.ProjectScheme}{path}: not a graph's file: {unreadable.Message}");
            return file;
        }
        var compiled = GraphCompiler.Compile(graph, api);
        foreach (var problem in compiled.Problems)
        {
            var line = GraphText.LineOf(file, problem.Function, problem.Node);
            faults.Add(GameFiles.ProjectScheme + path + (line == 0 ? "" : $":{line}") + (problem.Node == 0 ? "" : $", node {problem.Node}") + ": "
                       + (problem.Function.Length == 0 ? "" : problem.Function + ": ") + problem.Message);
        }
        return compiled.Image ?? file;
    }
}
