// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>A file that cannot be read as a scene: what is wrong, and the line and column, counted from 1, where it is.</summary>
public sealed class SceneTextException(string file, int line, int column, string message)
    : FormatException($"{file}({line},{column}): {message}")
{
    public string File { get; } = file;
    public int Line { get; } = line;
    public int Column { get; } = column;
}
