// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Play;

public enum PlayState { Building, Running, Ended }

/// <summary>How much a line matters, by the names the engine's log has for it.</summary>
public enum PlayLevel : byte { Error, SeriousWarning, Warning, Success, Info, Dev, Debug }

/// <summary>Who said a line.</summary>
public enum PlaySpeaker : byte
{
    /// <summary>The compiler, before the game runs.</summary>
    Build,
    /// <summary>The game's log.</summary>
    Log,
    /// <summary>The program itself: what its code writes to the console, or .NET as it ends.</summary>
    Program,
}

/// <summary>A place in the code; the column is nought where only the line is known.</summary>
public readonly record struct PlayPlace(string File, int Line, int Column = 0)
{
    public override string ToString() => Column > 0 ? $"{File}({Line},{Column})" : $"{File}({Line})";
}

/// <summary>Something said while a game is built or runs.</summary>
/// <param name="Text">Of several lines where it was: an error with where it was thrown.</param>
/// <param name="Depth">How many groups of the log it is in.</param>
/// <param name="Place">Where in the code it is about; the project's own code before the engine's.</param>
/// <param name="About">The thing of the game that it is about.</param>
public sealed record PlayLine(PlayLevel Level, PlaySpeaker Speaker, string Text, int Depth = 0, PlayPlace? Place = null, PlayThing? About = null);

/// <summary>A thing of a running game, as it was when it was spoken of.</summary>
/// <param name="Id">Its number in the world of that number (<see cref="LiveState.World"/>): of no meaning in another.</param>
/// <param name="Uuid">What its scene calls it by; null for one made while the game runs.</param>
public sealed record PlayThing(ulong Id, int World, Guid? Uuid, string Name);

public enum PlayOutcome
{
    /// <summary>The game ended by itself.</summary>
    Finished,
    /// <summary>It was asked to stop, and did or was ended.</summary>
    Stopped,
    /// <summary>It did not build or did not start: nothing ran.</summary>
    NotStarted,
    /// <summary>It ended with an error.</summary>
    Crashed,
}

/// <summary>How a game ended.</summary>
/// <param name="ExitCode">What the program returned; null where none ran.</param>
public sealed record PlayEnd(PlayOutcome Outcome, int? ExitCode);
