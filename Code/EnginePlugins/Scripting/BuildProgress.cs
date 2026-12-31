// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Scripting;

/// <summary>What a build is at.</summary>
public enum BuildStep
{
    /// <summary>MSBuild reads the project files and restores packages. How many projects there are is not known yet.</summary>
    Reading,

    /// <summary>The C# compiler is at a project. It takes all the project's files together, so a project is the smallest step there is.</summary>
    Compiling,

    /// <summary>A compiled DLL is turned into the processor's own code, so that the program starts quickly.</summary>
    CompilingAhead,

    /// <summary>It is over, well or not.</summary>
    Done,
}

/// <summary>How far a build is.</summary>
/// <param name="Step">What it is at.</param>
/// <param name="Name">The project or DLL that is compiled now, of several at once the one begun last; or the one that was just done, where <see cref="Took"/> says how long it took.</param>
/// <param name="Files">How many source files the project has; nought for a DLL.</param>
/// <param name="Done">How many projects, or DLLs, are done.</param>
/// <param name="Count">How many there are.</param>
/// <param name="Part">How much of the whole is done, from 0 to 1; less than 0 while that is not known. It never goes back.</param>
public sealed record BuildProgress(BuildStep Step, string Name = "", int Files = 0, int Done = 0, int Count = 0, float Part = -1)
{
    /// <summary>The seconds it took, once it is done; null as it begins. One that was up to date is passed over in no time, and nothing is said of it.</summary>
    public double? Took { get; init; }
}
