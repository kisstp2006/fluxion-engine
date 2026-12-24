// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;

namespace Fluxion.Core.Diagnostics;

/// <summary>The log for another program over a stream of its own, and that program's commands back: see
/// <see cref="Application.GameApplicationOptions.Supervisor"/>. Both go on threads of their own, so a program that does not
/// read, or is gone, never holds up a frame: what it is too slow for is left out, and it is told how much.</summary>
internal sealed class SupervisorLink : LogWriter, IDisposable
{
    /// <summary>How many entries may wait to be read: some seconds of a game that says far too much.</summary>
    internal const int Capacity = 4096;
    /// <summary>How long the end of a game waits for its last words to be taken.</summary>
    private const int LastWordsMilliseconds = 500;

    private readonly Stream _stream;
    private readonly JsonLogWriter _json;
    private readonly BlockingCollection<LogEntry> _waiting = new(Capacity);
    private readonly Thread _writing;
    private int _leftOut;

    /// <param name="hear">Takes each command, from another thread than the game's.</param>
    /// <param name="gone">Called from there too, once the other program has closed the stream.</param>
    public SupervisorLink(Stream stream, Action<string> hear, Action gone)
    {
        (_stream, _json) = (stream, new JsonLogWriter(stream));
        _writing = Start("log for the supervisor", WriteAll);
        Start("commands of the supervisor", () => ReadAll(hear, gone));
    }

    private static Thread Start(string name, Action work)
    {
        var thread = new Thread(() => work()) { IsBackground = true, Name = name };
        thread.Start();
        return thread;
    }

    public override void Write(in LogEntry entry)
    {
        try
        {
            if (!_waiting.TryAdd(entry)) Interlocked.Increment(ref _leftOut);
        }
        catch (InvalidOperationException)
        {
            // Said after the game's end.
        }
    }

    public override void BeginGroup(string name, int depth) => Write(new LogEntry(LogLevel.Dev, name, depth));

    private void WriteAll()
    {
        try
        {
            foreach (var entry in _waiting.GetConsumingEnumerable())
            {
                _json.Write(entry);
                if (Interlocked.Exchange(ref _leftOut, 0) is > 0 and var many)
                    _json.Write(new LogEntry(LogLevel.Warning, $"{many} entries of the log are left out here: they came faster than they were read", 0));
            }
        }
        catch (Exception)
        {
            // Whatever befell the stream, as its end while the other program was not reading: no reason for a game to end.
        }
    }

    private void ReadAll(Action<string> hear, Action gone)
    {
        try
        {
            using var commands = new StreamReader(_stream, leaveOpen: true);
            while (commands.ReadLine() is { } command) hear(command);
        }
        catch (Exception)
        {
            // As at its end.
        }
        if (!_waiting.IsAddingCompleted) gone();
    }

    /// <summary>Says the last words, for as long as somebody listens, and closes the stream.</summary>
    public void Dispose()
    {
        if (_waiting.IsAddingCompleted) return;
        _waiting.CompleteAdding();
        _writing.Join(LastWordsMilliseconds);
        _stream.Dispose();
    }
}
