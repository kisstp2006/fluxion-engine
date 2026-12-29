// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Scripting;

/// <summary>Makes of a graph's text what the VM runs. A game while it is made has one; the copy its players have has none, as its
/// graphs were compiled when it was exported.</summary>
public interface IGraphCompiler
{
    /// <summary>Called from the thread that reads files too.</summary>
    /// <param name="text">What the graph's file holds.</param>
    /// <param name="api">The scripting API it is compiled against, as <c>ScriptApi.Describe</c> says it: the same text object as long
    /// as nothing of it changed.</param>
    /// <param name="watched">With marks, by which an editor follows what runs and has the game stand still at a node.</param>
    CompiledGraph Compile(string text, string api, bool watched);
}

/// <param name="Image">What the VM loads; null where the graph has a problem.</param>
/// <param name="Problems">What keeps it from running, and what lets it run but is hardly meant.</param>
public sealed record CompiledGraph(byte[]? Image, IReadOnlyList<GraphProblem> Problems);

/// <param name="Function">The function it is in; empty for the graph as a whole.</param>
/// <param name="Node">The number of the node it is at; nought for the function as a whole.</param>
/// <param name="IsError">Whether the graph cannot run for it.</param>
public readonly record struct GraphProblem(string Function, uint Node, string Message, bool IsError);
