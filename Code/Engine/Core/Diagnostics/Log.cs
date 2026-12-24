// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Diagnostics;

/// <summary>How much a message matters, the most first: a log shows those up to its <see cref="Log.Level"/>.</summary>
public enum LogLevel : byte
{
    Error,
    /// <summary>Something went wrong that the game carries on past, but should not have.</summary>
    SeriousWarning,
    Warning,
    /// <summary>Something that worked and is worth saying so.</summary>
    Success,
    Info,
    /// <summary>For the people making the game.</summary>
    Dev,
    /// <summary>For the people making the engine.</summary>
    Debug,
}

/// <summary>A message, and how many groups deep it was said.</summary>
public readonly record struct LogEntry(LogLevel Level, string Text, int Depth)
{
    /// <summary>The text, an error or a warning called one.</summary>
    public string Said => Level switch
    {
        LogLevel.Error => "Error: " + Text,
        LogLevel.SeriousWarning => "Serious warning: " + Text,
        LogLevel.Warning => "Warning: " + Text,
        _ => Text,
    };
}

/// <summary>Where the log goes: the console, a file, the developer console's lines, the error display.</summary>
public abstract class LogWriter
{
    public abstract void Write(in LogEntry entry);
    public virtual void BeginGroup(string name, int depth) { }
    public virtual void EndGroup(string name, int depth) { }
}

/// <summary>The engine's and the game's log: what happened, said once, to every <see cref="LogWriter"/>. A group
/// says where a stretch of work starts and ends, and what is said inside it is set in under it:
/// <code>
/// using (Log.Group("Plugins"))
///     Log.Info("Renderer2D 1.0.0");
/// </code>
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static LogWriter[] _writers = [new ConsoleLogWriter()];
    private static int _depth;
    private static int _errors, _warnings;

    /// <summary>The least important message still said; Dev unless changed.</summary>
    public static LogLevel Level { get; set; } = LogLevel.Dev;

    /// <summary>How many errors and warnings were said since the start.</summary>
    public static int ErrorCount => _errors;
    public static int WarningCount => _warnings;

    /// <summary>The writers, the console's first.</summary>
    public static ReadOnlySpan<LogWriter> Writers => _writers;

    public static void AddWriter(LogWriter writer)
    {
        lock (Gate) _writers = [.. _writers, writer];
    }

    public static bool RemoveWriter(LogWriter writer)
    {
        lock (Gate)
        {
            var at = Array.IndexOf(_writers, writer);
            if (at < 0) return false;
            _writers = [.. _writers[..at], .. _writers[(at + 1)..]];
            return true;
        }
    }

    public static void Error(string text) => Write(LogLevel.Error, text);
    public static void SeriousWarning(string text) => Write(LogLevel.SeriousWarning, text);
    public static void Warning(string text) => Write(LogLevel.Warning, text);
    public static void Success(string text) => Write(LogLevel.Success, text);
    public static void Info(string text) => Write(LogLevel.Info, text);
    public static void Dev(string text) => Write(LogLevel.Dev, text);
    public static void Debug(string text) => Write(LogLevel.Debug, text);

    /// <summary>Whether a message of <paramref name="level"/> would be said: a costly one is made only then.</summary>
    public static bool Says(LogLevel level) => level <= Level;

    public static void Write(LogLevel level, string text)
    {
        if (level <= LogLevel.Warning)
        {
            if (level == LogLevel.Error) Interlocked.Increment(ref _errors);
            else Interlocked.Increment(ref _warnings);
        }
        if (level > Level) return;
        lock (Gate)
        {
            var entry = new LogEntry(level, text, _depth);
            foreach (var writer in _writers) writer.Write(entry);
        }
    }

    /// <summary>The console is told in JSON from here on: see <see cref="JsonLogWriter"/>.</summary>
    internal static void TellAsJson()
    {
        lock (Gate) _writers = [new JsonLogWriter(), .. _writers.Where(writer => writer is not (ConsoleLogWriter or JsonLogWriter))];
    }

    /// <summary>Starts a group, ended when what this gives is disposed.</summary>
    public static LogGroup Group(string name)
    {
        lock (Gate)
        {
            foreach (var writer in _writers) writer.BeginGroup(name, _depth);
            _depth++;
        }
        return new LogGroup(name);
    }

    internal static void EndGroup(string name)
    {
        lock (Gate)
        {
            _depth = Math.Max(_depth - 1, 0);
            foreach (var writer in _writers) writer.EndGroup(name, _depth);
        }
    }
}

/// <summary>A group of the log, ended by <see cref="Dispose"/>.</summary>
public readonly struct LogGroup(string name) : IDisposable
{
    public void Dispose() => Log.EndGroup(name);
}

/// <summary>The log on the console: coloured by how much a message matters, set in by its group, errors and
/// warnings on the error stream.</summary>
public sealed class ConsoleLogWriter : LogWriter
{
    private const int Indent = 2;

    public override void Write(in LogEntry entry)
    {
        var important = entry.Level <= LogLevel.Warning;
        var stream = important ? Console.Error : Console.Out;
        var coloured = SetColour(ColourOf(entry.Level), important);
        ConsoleEcho.IsOfLog = true;
        try
        {
            stream.Write(new string(' ', entry.Depth * Indent));
            stream.WriteLine(entry.Said);
        }
        catch (IOException)
        {
            // A console closed under the writer: the other writers still have it.
        }
        finally
        {
            ConsoleEcho.IsOfLog = false;
            if (coloured) ResetColour();
        }
    }

    public override void BeginGroup(string name, int depth) => Line(depth, $"+++++ {name} +++++");
    public override void EndGroup(string name, int depth) => Line(depth, $"----- {name} -----");

    private static void Line(int depth, string text)
    {
        ConsoleEcho.IsOfLog = true;
        try
        {
            Console.Out.Write(new string(' ', depth * Indent));
            Console.Out.WriteLine(text);
        }
        catch (IOException) { }
        finally { ConsoleEcho.IsOfLog = false; }
    }

    private static ConsoleColor? ColourOf(LogLevel level) => level switch
    {
        LogLevel.Error => ConsoleColor.Red,
        LogLevel.SeriousWarning => ConsoleColor.Magenta,
        LogLevel.Warning => ConsoleColor.Yellow,
        LogLevel.Success => ConsoleColor.Green,
        LogLevel.Dev => ConsoleColor.Gray,
        LogLevel.Debug => ConsoleColor.DarkGray,
        _ => null,
    };

    /// <summary>Colours only a console: a file or a pipe takes the text as it is.</summary>
    private static bool SetColour(ConsoleColor? colour, bool important)
    {
        if (colour is null || !ConsoleWindow.IsTerminal(important)) return false;
        try
        {
            Console.ForegroundColor = colour.Value;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void ResetColour()
    {
        try
        {
            Console.ResetColor();
        }
        catch (IOException) { }
    }
}
