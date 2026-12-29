// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Platform;

namespace Fluxion.Core.Application;

public partial class GameApplication
{
    /// <summary>Raised again and again, on the game's thread, while it stands still in the middle of a frame (<see cref="StandStill"/>): for who follows the
    /// game and has it go on. The game's code is in the middle of its work, so nothing of its world is changed from here.</summary>
    public event Action? StandingStill;

    /// <summary>Whether it stands in the middle of a frame.</summary>
    public bool StandsMidFrame { get; private set; }

    /// <summary>What came to the window meanwhile, for the next frame.</summary>
    private readonly Queue<Event> _cameMidFrame = new();

    /// <summary>Stands still where it is, in the middle of the frame, as a debugger of what the game's things do has it stand at one step of them. Its
    /// window stays alive and keeps its picture, sounds stand as those of a game held still do (<see cref="IsHeld"/>), and the time until it goes on is no
    /// frame's.
    /// <code>
    /// application.StandStill(() => _goesOn);
    /// </code>
    /// To be called on the game's thread. It goes on too where the game is let go on, runs one frame, or is to end.</summary>
    /// <param name="goesOn">Asked again after each thing that is heard, and a few times a second.</param>
    public void StandStill(Func<bool> goesOn)
    {
        ArgumentNullException.ThrowIfNull(goesOn);
        // What is asked for while it stands does not stand by itself.
        if (StandsMidFrame) return;
        var (wasHeld, began) = (IsHeld, Stopwatch.GetTimestamp());
        (StandsMidFrame, IsHeld) = (true, true);
        try
        {
            HoldPointer();
            while (true)
            {
                StandingStill?.Invoke();
                while (_commands.TryDequeue(out var command)) Console.Execute(command);
                if (goesOn() || !IsHeld || _runsOne || QuitRequested) break;
                WaitForEvents(LongestWaitMilliseconds);
                while (Context.Poll(out var happened))
                    if (happened.Kind == EventKind.Close && QuitOnClose) RequestQuit();
                    else _cameMidFrame.Enqueue(happened);
            }
        }
        finally
        {
            StandsMidFrame = false;
            // The rest of this frame is the one that a game held still was to run.
            if (_runsOne) _runsOne = false;
            else IsHeld = wasHeld && IsHeld;
            _frameStarted += Stopwatch.GetTimestamp() - began;
        }
    }
}
