// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.MaterialGraphs;

/// <summary>What the small pictures of a graph's nodes are drawn by: one shader for all of them, each in a cell of one sheet.</summary>
public sealed class WrittenPictures
{
    /// <summary>The names of its uniform blocks: what the sheet is like (<see cref="Sheet"/>), and the graph's numbers.</summary>
    public const string SheetBlock = "Sheet", NumbersBlock = "Numbers";

    /// <summary>The whole shader. It takes no buffers: a cell is a strip of four corners, and there is an instance for each.</summary>
    public required string Shader { get; init; }
    /// <summary>Whose picture is in each cell.</summary>
    public required IReadOnlyList<string> Nodes { get; init; }
    /// <summary>The numbers that are typed and offered in the graph: they change without another shader.</summary>
    public required Vector4[] Numbers { get; init; }
    /// <summary>What it reads, in the order of its slots.</summary>
    public required IReadOnlyList<ReadPicture> Pictures { get; init; }
    /// <summary>Whether some of it is another at another time.</summary>
    public required bool Moves { get; init; }

    /// <summary>What the shader's block of the same name has.</summary>
    /// <param name="Cells">How many there are across and down.</param>
    /// <param name="Shape">The height of a cell, its width being one.</param>
    public readonly record struct Sheet(Vector2 Cells, float Shape, float Seconds);
}

/// <summary>A picture that a shader reads.</summary>
/// <param name="File">What <see cref="WriteOptions.Find"/> called it; null where there is none.</param>
/// <param name="IsLight">Whether its colours are to be read as light, and not as they are stored.</param>
public readonly record struct ReadPicture(string Name, string? File, bool IsLight);
