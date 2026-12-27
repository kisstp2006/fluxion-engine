// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.PlayJoin.Live;

/// <summary>Something of the running game that the editor shows, looked at over and over: a step in a frame, or some, for as long as there is time.</summary>
/// <param name="steps">Goes on without an end; each step is short, and the last of a round gives true.</param>
/// <param name="pace">From the start of a round to that of the next at least.</param>
internal sealed class LiveLook(IEnumerable<bool> steps, TimeSpan pace)
{
    /// <summary>However long a round takes, the game has at least so many times as long between two of them.</summary>
    private const int LeastRest = 200;

    private readonly IEnumerator<bool> _steps = steps.GetEnumerator();
    private readonly long _pace = (long)(pace.TotalSeconds * Stopwatch.Frequency);
    private long _next, _began, _spent, _spentBefore;
    private bool _isUnderWay;

    /// <summary>Whether somebody waits for what the next round finds.</summary>
    public bool IsAwaited { get; private set; }

    /// <summary>It is looked at in this frame, however short a while ago it was.</summary>
    public void Soon() => (_next, IsAwaited) = (0, true);

    /// <summary>Goes a step on.</summary>
    /// <returns>False where nothing is due.</returns>
    public bool Step()
    {
        var now = Stopwatch.GetTimestamp();
        if (!_isUnderWay)
        {
            if (now < _next) return false;
            (_isUnderWay, _began, _spent, _next) = (true, now, 0, long.MaxValue);
        }
        _steps.MoveNext();
        _spent += Stopwatch.GetTimestamp() - now;
        if (!_steps.Current) return true;
        _isUnderWay = false;
        // One that took long by chance, as the first of all does, is not taken for what they cost.
        var cost = Math.Min(_spent, _spentBefore);
        _spentBefore = _spent;
        // Where it was asked for meanwhile it goes on at once.
        if (_next == 0) return true;
        (_next, IsAwaited) = (_began + Math.Max(_pace, cost * LeastRest), false);
        return true;
    }
}
