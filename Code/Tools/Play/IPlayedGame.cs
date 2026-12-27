// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Play;

/// <summary>A game that is heard and steered from here, whoever started it: a <see cref="PlaySession"/> from this program, a
/// <see cref="JoinedGame"/> from an IDE. The events come one at a time, from another thread.</summary>
public interface IPlayedGame : IDisposable
{
    event Action<PlayLine>? Said;
    /// <summary>After the last line; once.</summary>
    event Action<PlayEnd>? Ended;
    /// <summary>Nought while there is none.</summary>
    int ProcessId { get; }
    /// <summary>How it ended, once it has.</summary>
    Task<PlayEnd> Completion { get; }
    /// <summary>A command for the game's console, taken before its next frame; does not wait for it. False where no game runs.</summary>
    bool Send(string command);
    /// <summary>What lives in the game and how it fares, once it joined; one built without what tells of it never does.</summary>
    LiveGame Live { get; }
    /// <summary>Asks it to end, and waits until it has.</summary>
    Task<PlayEnd> StopAsync();
}

// Public here and not in the game, which is compiled with the same messages.
public sealed partial record PlayHello;
public sealed partial record PlayWelcome;
