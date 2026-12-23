// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Core.Diagnostics;

/// <summary>The log in a file, each line with when it was said, for a look at what happened after the game is gone. Each
/// run has a file of its own, named by when it started; the last few runs' are kept. A line is with the system as soon as
/// it is said, so a game that crashes leaves its last words.</summary>
public sealed class FileLogWriter : LogWriter, IDisposable
{
    /// <summary>How many runs' files are kept, this one's among them.</summary>
    public const int RunsKept = 5;
    private const string Extension = ".log";
    private const string NameFormat = "yyyy-MM-dd HH-mm-ss";
    private const string TimeFormat = "HH:mm:ss.fff ";
    private const int Indent = 2;

    private readonly StreamWriter _file;
    private bool _closed;

    /// <summary>Starts this run's file in <paramref name="folder"/>, made where it is not there, and lets go of the oldest
    /// past <see cref="RunsKept"/>.</summary>
    public FileLogWriter(string folder)
    {
        Directory.CreateDirectory(folder);
        var name = Path.Combine(folder, DateTime.Now.ToString(NameFormat, CultureInfo.InvariantCulture));
        FilePath = name + Extension;
        // Two started in the same second each have their own.
        for (var again = 2; File.Exists(FilePath); again++) FilePath = $"{name}_{again}{Extension}";
        _file = new StreamWriter(new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        foreach (var old in Directory.GetFiles(folder, "*" + Extension).OrderDescending(StringComparer.Ordinal).Skip(RunsKept))
            try
            {
                File.Delete(old);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                // Still written by another run, or being read: a later run lets go of it.
            }
    }

    /// <summary>This run's file.</summary>
    public string FilePath { get; }

    public override void Write(in LogEntry entry) => Line(entry.Depth, entry.Said);
    public override void BeginGroup(string name, int depth) => Line(depth, $"+++++ {name} +++++");
    public override void EndGroup(string name, int depth) => Line(depth, $"----- {name} -----");

    private void Line(int depth, string text)
    {
        if (_closed) return;
        try
        {
            _file.Write(DateTime.Now.ToString(TimeFormat, CultureInfo.InvariantCulture));
            _file.Write(new string(' ', depth * Indent));
            _file.WriteLine(text);
        }
        catch (IOException)
        {
            // A full disc: the game goes on, and the other writers still have it.
        }
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        try
        {
            _file.Dispose();
        }
        catch (IOException) { }
    }
}
