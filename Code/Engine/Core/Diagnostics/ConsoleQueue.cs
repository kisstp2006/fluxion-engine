// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;

namespace Fluxion.Core.Diagnostics;

/// <summary>Writes to the console window on a thread of its own. Windows stops whoever writes to a console for as long as text is picked in it, for
/// which one click is enough, and the game would stand still with it. So the lines are handed over: as a rule they are there before
/// <see cref="Write"/> comes back, and while the console is held they wait and the game goes on.</summary>
/// <param name="paint">Gives the console the colour a text is written in; null for its own again.</param>
internal sealed class ConsoleQueue(Action<ConsoleColor?> paint)
{
    /// <summary>How long a writer waits to see its text there: longer than a console that is free ever takes, and shorter than a frame.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(10);
    /// <summary>How many texts wait at most. Of more, the oldest are left out, as a console would have scrolled them away.</summary>
    internal const int MostWaiting = 5_000;

    private readonly record struct Piece(TextWriter To, string Text, ConsoleColor? Colour);

    private readonly object _gate = new();
    private readonly Queue<Piece> _waiting = [];
    private Thread? _writing;
    /// <summary>How many texts were handed over, and how many are done with.</summary>
    private long _given, _done;
    private int _leftOut;
    /// <summary>Somebody waited in vain: nobody waits again until all is written.</summary>
    private bool _isHeld;

    public void Write(TextWriter to, string text, ConsoleColor? colour)
    {
        lock (_gate)
        {
            if (_writing is null)
            {
                _writing = new Thread(WriteOn) { IsBackground = true, Name = "console" };
                _writing.Start();
            }
            if (_waiting.Count == MostWaiting)
            {
                _waiting.Dequeue();
                _leftOut++;
                _done++;
            }
            _waiting.Enqueue(new(to, text, colour));
            _given++;
            Monitor.PulseAll(_gate);
            if (!_isHeld) _isHeld = !WaitForAll(Patience);
        }
    }

    /// <summary>Waits until all is written, <paramref name="atMost"/> so long: whether it is.</summary>
    public bool Finish(TimeSpan atMost)
    {
        lock (_gate) return WaitForAll(atMost);
    }

    private bool WaitForAll(TimeSpan atMost)
    {
        var (last, began) = (_given, Stopwatch.GetTimestamp());
        while (_done < last)
        {
            var left = atMost - Stopwatch.GetElapsedTime(began);
            if (left <= TimeSpan.Zero) return false;
            Monitor.Wait(_gate, left);
        }
        return true;
    }

    private void WriteOn()
    {
        while (true)
        {
            Piece piece;
            int leftOut;
            lock (_gate)
            {
                while (_waiting.Count == 0) Monitor.Wait(_gate);
                piece = _waiting.Dequeue();
                (leftOut, _leftOut) = (_leftOut, 0);
            }
            try
            {
                if (leftOut > 0) piece.To.WriteLine($"({leftOut} lines were left out while the console was held)");
                if (piece.Colour is { } colour) paint(colour);
                piece.To.Write(piece.Text);
                if (piece.Colour is not null) paint(null);
            }
            catch (Exception gone) when (gone is IOException or ObjectDisposedException)
            {
                // A console closed under the writer: the log's other writers still have it.
            }
            lock (_gate)
            {
                _done++;
                if (_waiting.Count == 0) _isHeld = false;
                Monitor.PulseAll(_gate);
            }
        }
    }
}

/// <summary>A console's stream that is written to through a <see cref="ConsoleQueue"/>.</summary>
internal sealed class QueuedConsole(ConsoleQueue queue, TextWriter own) : TextWriter
{
    /// <summary>What this thread writes in just now; null for the console's own colour.</summary>
    [ThreadStatic] internal static ConsoleColor? Colour;

    public override Encoding Encoding => own.Encoding;

    public override void Write(char value) => queue.Write(own, value.ToString(), Colour);
    public override void Write(string? value)
    {
        if (!string.IsNullOrEmpty(value)) queue.Write(own, value, Colour);
    }
    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));
    public override void Write(ReadOnlySpan<char> buffer) => Write(buffer.ToString());
    public override void WriteLine() => Write(CoreNewLine, 0, CoreNewLine.Length);
    public override void WriteLine(string? value) => Write(value + NewLine);
}
