// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Project;

namespace Fluxion.Plugins.Scripting;

/// <summary>What a <see cref="CodeWorker"/> does now.</summary>
public enum CodeWorkerState
{
    /// <summary>The code as it was saved last is not known yet.</summary>
    Compiling,

    /// <summary><see cref="CodeWorker.Latest"/> is of the code as it was saved last.</summary>
    Ready,

    /// <summary>The code saved last has errors: <see cref="CodeWorker.Latest"/> is of the code before.</summary>
    Failed,

    /// <summary>It follows the code no more: it was disposed, or its program does not stay up.</summary>
    Stopped,
}

/// <summary>How a <see cref="CodeWorker"/> works.</summary>
public sealed record CodeWorkerOptions
{
    /// <summary>The <c>fluxion</c> tool of the engine the game is of, which the code is loaded in.</summary>
    public string Tool { get; init; } = Path.Combine(AppContext.BaseDirectory, "fluxion.dll");

    /// <summary>How long a script's constructor may take before it is given up.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>
/// Knows a game's code for a tool, as it is saved: its components, scripts and errors. The code is compiled and loaded
/// in a program of its own, so nothing in it can hang or end the tool. A script whose constructor does either is named
/// by its <see cref="PartDescription.Fault"/> and the rest described all the same.
/// <para>Everything is written inside the game's <c>.fluxion/code</c>, the last description too, which the next worker
/// starts from.</para>
/// <code>
/// using var worker = CodeWorker.Start("Meadow", new CodeWorkerOptions());
/// worker.Changed += () => inspector.Refresh(worker.Latest, worker.Problems);
/// </code></summary>
public sealed class CodeWorker : IDisposable
{
    /// <summary>Loading takes the engine's modules and the game's initializers: longer than one script.</summary>
    private const int LoadingPatience = 15;
    private const int MostEndings = 3, StopMilliseconds = 500;
    private const string DidNotReturn = "its constructor did not return", EndedProgram = "ended the program";

    private readonly string _root, _file;
    private readonly CodeWorkerOptions _options;
    private readonly Lock _guard = new();
    private readonly Dictionary<string, KnownFault> _faults = [];
    private readonly List<(int Number, TaskCompletionSource Done)> _waiting = [];
    private readonly Thread _thread;
    private Process? _program;
    private string _lastError = "";
    private int _asked;
    private volatile bool _stopping;
    private volatile CodeDescription? _latest;
    private volatile CodeWorkerState _state;

    /// <summary>How the program ended, by what it had said last, or was ended.</summary>
    private readonly record struct Ending(WorkerLine Last, bool Hung, int Code);

    private CodeWorker(string root, CodeWorkerOptions options)
    {
        _root = root;
        _file = DescriptionFile(root);
        _options = options;
        _latest = LastIn(root);
        _thread = new Thread(Run) { IsBackground = true, Name = "code worker" };
    }

    /// <summary>What the code last had that compiled, with the errors of the code now; null until it is first known.</summary>
    public CodeDescription? Latest => _latest;

    /// <summary>The errors and warnings of the code as it was saved last.</summary>
    public IReadOnlyList<CodeProblem> Problems => _latest?.Problems ?? [];

    public CodeWorkerState State => _state;

    /// <summary>Raised when any of these is another, on a thread of the worker's own.</summary>
    public event Action? Changed;

    /// <summary>Follows the game in the folder <paramref name="project"/>, made by <c>fluxion new</c>.</summary>
    public static CodeWorker Start(string project, CodeWorkerOptions options)
    {
        var root = Path.GetFullPath(project);
        if (!File.Exists(Path.Combine(root, ProjectTemplate.GameProject))) throw new FileNotFoundException($"{root} has no {ProjectTemplate.GameProject}: it is not a game's folder");
        if (!File.Exists(options.Tool)) throw new FileNotFoundException($"the code worker's program is not there: {options.Tool}");
        var worker = new CodeWorker(root, options);
        worker._thread.Start();
        return worker;
    }

    /// <summary>Done when the files as they are now have been seen to: compiled and described, or found to have
    /// errors.</summary>
    public Task Settled(CancellationToken stop)
    {
        lock (_guard)
        {
            if (_state == CodeWorkerState.Stopped) return Task.CompletedTask;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Add((++_asked, done));
            if (_program is { } program) Tell(program, new([], null, _asked));
            return done.Task.WaitAsync(stop);
        }
    }

    internal static string DescriptionFile(string root) => Path.Combine(root, ".fluxion", "code", "description.json");

    /// <summary>What was last known of the game in <paramref name="root"/>; null when nothing is, or by another version.</summary>
    internal static CodeDescription? LastIn(string root)
    {
        try
        {
            return CodeDescription.Read(DescriptionFile(root));
        }
        catch (Exception unread) when (unread is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Run()
    {
        string? leave = null;
        var endings = 0;
        while (!_stopping)
        {
            Ending ending;
            try
            {
                using var program = StartProgram(leave);
                try
                {
                    ending = Attend(program, ref endings);
                }
                finally
                {
                    lock (_guard) _program = null;
                }
            }
            catch (Exception failure) when (failure is IOException or System.ComponentModel.Win32Exception)
            {
                Give(CodeWorkerState.Stopped, $"the code worker did not start: {failure.Message}");
                break;
            }
            if (_stopping || ending.Code == CodeWorkerProgram.EngineChanged) continue;
            if (ending.Last is { Says: WorkerSays.Making, Name: { } script, Code: { } code })
            {
                // Started again without that script.
                _faults[script] = new(script, ending.Hung ? DidNotReturn : EndedProgram, code);
            }
            else if (ending.Last.Says == WorkerSays.Loading)
            {
                leave = ending.Last.Code;
                Give(CodeWorkerState.Failed, ending.Hung ? "the code did not finish loading: one of its module initializers does not return" : "the code ended the program as it loaded: one of its module initializers does");
            }
            else if (++endings == MostEndings)
            {
                Give(CodeWorkerState.Stopped, $"the code worker ended by itself: {_lastError}");
                break;
            }
        }
        _state = CodeWorkerState.Stopped;
        Answer(int.MaxValue);
    }

    private Process StartProgram(string? leave)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), StandardOutputEncoding = Encoding.UTF8,
            // Not the game's folder, which a running program would keep from being moved.
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(_options.Tool))!,
        };
        foreach (var argument in (string[])[_options.Tool, CodeWorkerProgram.Command, _root]) start.ArgumentList.Add(argument);
        var program = Process.Start(start) ?? throw new IOException("dotnet did not start");
        program.ErrorDataReceived += (_, said) =>
        {
            if (said.Data is not { Length: > 0 } line) return;
            _lastError = line;
            // .NET ends it by itself, but writes the whole stack first, which takes seconds.
            if (line.StartsWith("Stack overflow", StringComparison.Ordinal)) program.Kill();
        };
        program.BeginErrorReadLine();
        lock (_guard)
        {
            Tell(program, new([.. _faults.Values], leave, _asked));
            _program = program;
            if (_stopping) program.StandardInput.Close();
        }
        return program;
    }

    private static void Tell(Process program, WorkerTold told)
    {
        try
        {
            program.StandardInput.WriteLine(JsonSerializer.Serialize(told, WorkerJson.Default.WorkerTold));
            program.StandardInput.Flush();
        }
        catch (IOException)
        {
            // It ended: the one started in its place is told all again.
        }
    }

    /// <summary>Hears the program until it ends, or ends it when the game's code in it does not go on.</summary>
    private Ending Attend(Process program, ref int endings)
    {
        var last = new WorkerLine(WorkerSays.Compiling);
        while (true)
        {
            var line = program.StandardOutput.ReadLineAsync();
            var patience = last switch
            {
                { Says: WorkerSays.Making, Name: not null } => _options.Patience,
                { Says: WorkerSays.Loading } => _options.Patience * LoadingPatience,
                _ => Timeout.InfiniteTimeSpan,
            };
            if (!line.Wait(patience))
            {
                program.Kill();
                program.WaitForExit();
                return new(last, Hung: true, 0);
            }
            if (line.Result is not { } text) break;
            if (Read(text) is not { } said) continue;
            if (said.Says == WorkerSays.Settled)
            {
                Answer(said.Settle);
                continue;
            }
            // It got through one save and to the next: how others ended before says nothing of it.
            if (said.Says == WorkerSays.Compiling && last.Says != WorkerSays.Compiling) endings = 0;
            last = said;
            if (said.Says == WorkerSays.Compiling) Give(CodeWorkerState.Compiling);
            else if (said.Says is WorkerSays.Ready or WorkerSays.Failed)
            {
                _latest = LastIn(_root) ?? _latest;
                Give(said.Says == WorkerSays.Ready ? CodeWorkerState.Ready : CodeWorkerState.Failed);
            }
        }
        program.WaitForExit();
        return new(last, Hung: false, program.ExitCode);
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

    private void Give(CodeWorkerState state, string? problem = null)
    {
        if (problem is not null)
        {
            var before = _latest ?? new CodeDescription(CodeDescription.CurrentVersion, [], [], "{}");
            _latest = before with { Problems = [new CodeProblem(_root, 0, 0, problem, IsError: true)] };
        }
        _state = state;
        Changed?.Invoke();
    }

    private void Answer(int number)
    {
        lock (_guard)
        {
            foreach (var (_, done) in _waiting.Where(waiting => waiting.Number <= number)) done.SetResult();
            _waiting.RemoveAll(waiting => waiting.Number <= number);
        }
    }

    /// <summary>Ends the program. A build it had started ends by itself.</summary>
    public void Dispose()
    {
        lock (_guard)
        {
            if (_stopping) return;
            _stopping = true;
            try
            {
                _program?.StandardInput.Close();
            }
            catch (IOException)
            {
                // It ended already.
            }
        }
        if (Thread.CurrentThread != _thread && !_thread.Join(StopMilliseconds)) lock (_guard) _program?.Kill();
    }
}
