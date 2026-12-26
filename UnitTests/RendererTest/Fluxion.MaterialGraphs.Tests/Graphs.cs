// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>Documents and what they are made into.</summary>
static class Graphs
{
    public static readonly GraphTarget[] Targets = [MaterialX.Target, Graph2D.Target, GraphPass.Target];

    public static MaterialGraph Read(string inside, GraphTarget? target = null, NodeLibrary? library = null) =>
        MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes($"<materialx version=\"1.39\">\n{inside}\n</materialx>"), "one.mtlx"), target ?? MaterialX.Target, library: library);

    public static WrittenMaterial Write(MaterialGraph graph, bool isBeingEdited = false, string? material = null) =>
        GraphWriter.Write(graph, graph.Material(material) ?? throw new Exception("no material is in it: " + Problems(graph)), new() { Name = "one.mtlx", Folder = "res://", IsBeingEdited = isBeingEdited });

    /// <summary>A document's shader; "" where it needs none.</summary>
    public static string ShaderOf(string inside, GraphTarget? target = null, bool isBeingEdited = false) => Write(Read(inside, target), isBeingEdited).Shader ?? "";

    /// <summary>The shader of a graph's first material; "" where it needs none.</summary>
    public static string ShaderText(MaterialGraph graph) => Write(graph).Shader ?? "";

    /// <summary>What is wrong with a shader of a target's kind, or null.</summary>
    public static string? Fault(GraphTarget target, string shader)
    {
        var file = ShaderFile.Read(target.Shader, "one", shader);
        return file.CanBeDrawn && !file.Faults.Any(static fault => fault.IsFault) ? null : string.Join("\n", file.Faults);
    }

    public static string Problems(MaterialGraph graph) => string.Join("\n", graph.Problems);
}
