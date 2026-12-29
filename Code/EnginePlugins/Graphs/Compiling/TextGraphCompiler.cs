// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Graph.Compiler;

namespace Fluxion.Plugins.Scripting;

/// <summary>Compiles the text of a graph's file, as an editor saves it.</summary>
public sealed class TextGraphCompiler : IGraphCompiler
{
    private readonly Lock _reading = new();
    private (string Text, ApiDescription Read)? _api;

    public CompiledGraph Compile(string text, string api, bool watched)
    {
        GraphFile file;
        try
        {
            file = GraphFile.Parse(text);
        }
        catch (Exception unreadable) when (unreadable is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return new CompiledGraph(null, [new GraphProblem("", 0, $"not a graph's file: {unreadable.Message}", IsError: true)]);
        }
        var compiled = GraphCompiler.Compile(file, Read(api), watched);
        return new CompiledGraph(compiled.Image, [.. compiled.Problems.Select(problem => Said(problem, isError: true)),
                                                  .. compiled.Warnings.Select(problem => Said(problem, isError: false))]);
    }

    private ApiDescription Read(string api)
    {
        lock (_reading)
        {
            if (_api is not { } known || !ReferenceEquals(known.Text, api)) _api = known = (api, ApiDescription.Parse(api));
            return known.Read;
        }
    }

    private static GraphProblem Said(Problem problem, bool isError) => new(problem.Function, problem.Node, problem.Message, isError);
}

public sealed partial class Graphs
{
    static partial void TakeCompiler(ref IGraphCompiler? compiler) => compiler = new TextGraphCompiler();
}
