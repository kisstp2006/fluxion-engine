// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Graphics;

/// <summary>What a shader does with one of the engine's words.</summary>
public enum ShaderWordUse { Reads, Writes, Calls }

/// <summary>One of the names the engine gives a kind of shader files, for its page to list.</summary>
/// <param name="Type">Its type, or of a function its whole first line.</param>
/// <param name="Stage">The one stage it is there in; none for all of them.</param>
public sealed record ShaderWord(string Name, ShaderWordUse Use, string Type, string Doc, string? Stage = null);

/// <summary>What a stage of a file becomes in the whole shader: a function that the engine's own stage calls.</summary>
/// <param name="Word">What the file calls it: <c>fragment</c> or <c>vertex</c>.</param>
/// <param name="Doc">What is to be done in it.</param>
/// <param name="IsNeeded">Whether every file has it. One without any stage is no shader, whatever its kind.</param>
/// <param name="NeedsReach">Whether it has to say how far it moves a point at most (<see cref="ReachAttribute"/>).</param>
/// <param name="Refused">Words of the language that mean nothing in this stage, and what is said of one.</param>
public sealed record ShaderFileStage(string Word, string Function, string Doc, bool IsNeeded = false, bool NeedsReach = false, IReadOnlyDictionary<string, string>? Refused = null);

/// <summary>A kind of shader files that games write (<see cref="ShaderFile"/>): one for what a surface is, one for how a control is drawn. It says which
/// stages a file has, what the engine gives it, and the engine's own part of the shader.</summary>
public sealed record ShaderFileKind
{
    /// <summary>What a message calls such a file: <c>a 3D shader</c>.</summary>
    public required string What { get; init; }
    /// <summary>How its files end: <c>.shader3d</c>.</summary>
    public required string Ending { get; init; }
    public required IReadOnlyList<ShaderFileStage> Stages { get; init; }
    /// <summary>The names the engine gives it. A file declares nothing else of the same name.</summary>
    public required IReadOnlyList<ShaderWord> Words { get; init; }
    /// <summary>The engine's own part, put after the file so that the file's lines keep their numbers: it declares the words and has the stages. It may
    /// depend on what the file reads (<see cref="ShaderFile.Has(string)"/>).</summary>
    public required Func<ShaderFile, string> EnginePart { get; init; }
    /// <summary>Words of the file that are called otherwise in the whole shader: <c>target</c>, where the engine's stage goes on with what the file
    /// writes.</summary>
    public IReadOnlyDictionary<string, string> Renamed { get; init; } = new Dictionary<string, string>();
    /// <summary>Words of the language that mean nothing here, and what is said of one.</summary>
    public IReadOnlyDictionary<string, string> Refused { get; init; } = new Dictionary<string, string>();
    /// <summary>How many values and pictures of its own a file has at most.</summary>
    public int MostValues { get; init; } = 64;
    public int MostPictures { get; init; } = 16;
    /// <summary>What a new file has in it: a shader that leaves everything as it is, or nearly.</summary>
    public string Template { get; init; } = "";
}
