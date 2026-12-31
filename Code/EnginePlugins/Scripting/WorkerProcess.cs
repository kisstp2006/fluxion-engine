// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Fluxion.Plugins.Scripting;

/// <summary>A program of a <see cref="CodeWorker"/>'s that runs: what it is told, what it says, and why it ended.</summary>
internal sealed class WorkerProcess : IDisposable
{
    private const string Unhandled = "Unhandled exception. ", Cause = " ---> ", StackPlace = "   at ";

    private readonly Process _program;
    private readonly Thread _errors;
    /// <summary>What it said and nobody heard yet, with null at its end.</summary>
    private readonly BlockingCollection<string?> _lines = [];
    private bool _saidPlace;

    /// <summary>How it ended: what it had said last, whether it was ended as it did not go on, and its exit code.</summary>
    public readonly record struct Ending(WorkerLine Last, bool Hung, int Code);

    /// <summary>What it said on its error output last, of an exception what was thrown first and where; empty when nothing.</summary>
    public string Error { get; private set; } = "";

    /// <summary>Whether an exception ended it. Those of constructors and initializers are caught, so a thread that the
    /// game's code had started threw it.</summary>
    public bool Threw { get; private set; }

    /// <summary>Starts <paramref name="tool"/> on the game in <paramref name="root"/>.</summary>
    public WorkerProcess(string tool, string root)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), StandardOutputEncoding = Encoding.UTF8,
            // Not the game's folder, which a running program would keep from being moved.
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(tool))!,
        };
        foreach (var argument in (string[])[tool, CodeWorkerProgram.Command, root]) start.ArgumentList.Add(argument);
        _program = Process.Start(start) ?? throw new IOException("dotnet did not start");
        // It ends as its input does too, but in the middle of a build a busy computer takes long to let it know.
        EndsWithUs.Always.Take(_program);
        _errors = OnItsOwn("What the code worker says is wrong", _program.StandardError, HearError);
        OnItsOwn("What the code worker says", _program.StandardOutput, _lines.Add);
    }

    /// <summary>Reads on a thread of its own, for as long as the program lives: Windows holds the thread that reads another program's output until that says
    /// something, and of those that all share there are only as many as processors.</summary>
    /// <param name="hear">Hears null at the end.</param>
    private static Thread OnItsOwn(string name, StreamReader output, Action<string?> hear)
    {
        var reading = new Thread(() =>
        {
            string? line;
            do
            {
                try { line = output.ReadLine(); }
                catch (Exception closed) when (closed is IOException or ObjectDisposedException) { line = null; }
                hear(line);
            }
            while (line is not null);
        }) { Name = name, IsBackground = true };
        reading.Start();
        return reading;
    }

    private void HearError(string? line)
    {
        if (string.IsNullOrEmpty(line)) return;
        if (line.StartsWith(Unhandled, StringComparison.Ordinal)) (Threw, Error) = (true, line[Unhandled.Length..]);
        else if (!Threw) Error = line;
        // An exception that another one caused, as by a type's initializer, says little: the innermost stands last, and its place first.
        else if (!_saidPlace && line.StartsWith(Cause, StringComparison.Ordinal)) Error = line[Cause.Length..];
        else if (!_saidPlace && line.StartsWith(StackPlace, StringComparison.Ordinal)) (_saidPlace, Error) = (true, $"{Error} {line.Trim()}");
        // .NET ends it by itself, but writes the whole stack first, which takes seconds.
        if (line.StartsWith("Stack overflow", StringComparison.Ordinal)) _program.Kill();
    }

    public void Tell(WorkerTold told)
    {
        try
        {
            _program.StandardInput.WriteLine(JsonSerializer.Serialize(told, WorkerJson.Default.WorkerTold));
            _program.StandardInput.Flush();
        }
        catch (IOException)
        {
            // It ended: the one started in its place is told all again.
        }
    }

    /// <summary>Gives <paramref name="heard"/> each line until the program ends, or ends it when the game's code in it does
    /// not go on: a script's constructor for <paramref name="patience"/>, the loading for longer. Time in which a busy computer let
    /// the program do nothing is no fault of the code, so only what it worked counts, or a time that is long for any computer.</summary>
    public Ending Hear(TimeSpan patience, Action<WorkerLine> heard)
    {
        // Loading takes the engine's modules and the game's initializers: longer than one script.
        const int LoadingPatience = 15;
        var last = new WorkerLine(WorkerSays.Compiling);
        while (true)
        {
            var before = Worked();
            var wait = last switch
            {
                { Says: WorkerSays.Making, Name: not null } => patience,
                { Says: WorkerSays.Loading } => patience * LoadingPatience,
                _ => Timeout.InfiniteTimeSpan,
            };
            if (!_lines.TryTake(out var line, wait) && !GoesOnLater(out line, before + wait, patience))
            {
                Kill();
                WaitForEnd();
                return new(last, Hung: true, 0);
            }
            if (line is null) break;
            if (Read(line) is not { } said) continue;
            if (said.Says is not (WorkerSays.Settled or WorkerSays.Program or WorkerSays.Assemblies or WorkerSays.Progress)) last = said;
            heard(said);
        }
        WaitForEnd();
        return new(last, Hung: false, _program.ExitCode);
    }

    /// <summary>Until it has ended and all is heard that it said was wrong.</summary>
    private void WaitForEnd()
    {
        _program.WaitForExit();
        _errors.Join();
    }

    /// <summary>Waits on for a program that had no answer in time, while it has not worked for that long.</summary>
    /// <returns>Whether it answered.</returns>
    private bool GoesOnLater(out string? line, TimeSpan mostWorked, TimeSpan patience)
    {
        const int Longer = 5, Looks = 4;
        for (var waited = Stopwatch.StartNew(); waited.Elapsed < patience * Longer && Worked() < mostWorked;)
            if (_lines.TryTake(out line, patience / Looks)) return true;
        return _lines.TryTake(out line);
    }

    /// <summary>The time processors have worked for it.</summary>
    private TimeSpan Worked()
    {
        try
        {
            _program.Refresh();
            return _program.TotalProcessorTime;
        }
        catch (InvalidOperationException)
        {
            // It ended, and its last line comes at once.
            return TimeSpan.Zero;
        }
    }

    /// <summary>A line of the program's, or null for what the game's code printed past it.</summary>
    private static WorkerLine? Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize(text, WorkerJson.Default.WorkerLine);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Has it end by itself.</summary>
    public void Close()
    {
        try
        {
            _program.StandardInput.Close();
        }
        catch (IOException)
        {
            // It ended already.
        }
    }

    /// <summary>Ends it with all that it started: a build of its own would else go on and hold the game's files.</summary>
    public void Kill()
    {
        try
        {
            _program.Kill(entireProcessTree: true);
        }
        catch (AggregateException)
        {
            // One of them ended by itself meanwhile, or is ended with the build it belongs to.
        }
    }

    public void Dispose() => _program.Dispose();
}
