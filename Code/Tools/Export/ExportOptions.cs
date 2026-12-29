// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Export;

/// <summary>What is exported, and where to.</summary>
public sealed class ExportOptions
{
    /// <summary>The folder with the game's <c>project.fluxion</c>.</summary>
    public required string ProjectFolder { get; init; }
    /// <summary>The folder the copy is made in: a new or empty one, or one an earlier export of the same game made.</summary>
    public required string Folder { get; init; }
    /// <summary>The C# project that is the game's program, from <see cref="ProjectFolder"/>.</summary>
    public string GameProject { get; init; } = ProjectTemplate.GameProject;
    /// <summary>Whether .NET comes with the game. It does only where this computer has the files of it that a game brings:
    /// see <see cref="ExportResult.WithRuntime"/>.</summary>
    public bool WithRuntime { get; init; } = true;
    /// <summary>Given to <c>dotnet publish</c> besides the export's own: <c>-m:2</c>.</summary>
    public IReadOnlyList<string> BuildArguments { get; init; } = [];
    /// <summary>A folder with the game's program already published, taken as it is; null publishes it.</summary>
    public string? ProgramFolder { get; init; }
    /// <summary>Whether what a player's first start would wait for goes with the game: its shaders compiled, for the graphics interfaces
    /// the project's <c>export.graphics</c> names, and its pictures and meshes as they are drawn. The copy is larger for it
    /// (<see cref="ExportResult.MadeAheadBytes"/>).</summary>
    public bool WithMadeAhead { get; init; } = true;
    /// <summary>What makes of some of the project's files something else for the players; each is asked in turn, and the first that takes a file makes it.</summary>
    public IReadOnlyList<IPlayersFileMaker> Makers { get; init; } = [new CompiledGraphs()];
}

/// <summary>What an export is doing, in this order.</summary>
public enum ExportStep { Reading, Publishing, MakingAhead, Copying, Checking }

/// <summary>How far an export is.</summary>
/// <param name="Done">How many of the step's files are done; nought where <paramref name="Count"/> is.</param>
/// <param name="Count">How many files the step has; nought where nobody can say.</param>
/// <param name="About">What it is at: a file, or a project of the C# code just built, or a warning of it.</param>
public readonly record struct ExportProgress(ExportStep Step, int Done, int Count, string About);

public enum ExportOutcome
{
    /// <summary>The copy is whole; <see cref="ExportResult.Missing"/> may still have something to say.</summary>
    Done,
    /// <summary>It was asked to stop. What was copied stays, and the next export goes on from there.</summary>
    Stopped,
    /// <summary><see cref="ExportResult.Faults"/> says why.</summary>
    Failed,
}

/// <summary>A file of the copy that names something the copy lacks, or a place on this computer alone.</summary>
/// <param name="File">From the copy's folder: <c>scenes/main.json</c>.</param>
/// <param name="Named">As the file has it: <c>uid://…</c>, <c>res://…</c> or a path.</param>
public readonly record struct NamedPlace(string File, string Named);

/// <summary>What came of an export.</summary>
public sealed record ExportResult(ExportOutcome Outcome)
{
    /// <summary>Why it failed: a line for each error of the build, or the one reason.</summary>
    public IReadOnlyList<string> Faults { get; init; } = [];
    /// <summary>The program that starts the game.</summary>
    public string Program { get; init; } = "";
    /// <summary>Whether .NET is in the copy. Where not, the player's computer needs <see cref="Runtime"/>.</summary>
    public bool WithRuntime { get; init; }
    /// <summary>The .NET the game runs on: <c>Microsoft.NETCore.App 10.0</c>. Empty where it is in the copy.</summary>
    public string Runtime { get; init; } = "";
    /// <summary>All files of the copy, and their size.</summary>
    public int Files { get; init; }
    public long Bytes { get; init; }
    /// <summary>How much of it is what was made ahead for the first start, and why some of that is not there: a line for each
    /// graphics interface it could not be made for.</summary>
    public long MadeAheadBytes { get; init; }
    public IReadOnlyList<string> NotMadeAhead { get; init; } = [];
    /// <summary>How many of them this export wrote, and how many it took away as the game has them no more.</summary>
    public int Copied { get; init; }
    public int Removed { get; init; }
    /// <summary>Assets that a scene, a material or another file of the game names and the copy has not.</summary>
    public IReadOnlyList<NamedPlace> Missing { get; init; } = [];
    /// <summary>Paths into the project's folder on this computer, which no other computer has.</summary>
    public IReadOnlyList<NamedPlace> OnlyHere { get; init; } = [];
    /// <summary>Whether the project's secret settings are in the copy, where whoever has it can read them.</summary>
    public bool HasSecrets { get; init; }
    /// <summary>Engine plugins the game's projects are built with and the project file leaves off. They are in the copy,
    /// as the program loads what it was built with; taking the reference out of the C# project leaves them out.</summary>
    public IReadOnlyList<string> UnusedPlugins { get; init; } = [];
}

/// <summary>Why an export cannot go on, said to whoever asked for it.</summary>
internal sealed class ExportException(IReadOnlyList<string> faults) : Exception(string.Join('\n', faults))
{
    public ExportException(string fault) : this([fault]) { }

    public IReadOnlyList<string> Faults { get; } = faults;
}
