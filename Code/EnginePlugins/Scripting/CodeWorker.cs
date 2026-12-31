// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Plugins.Scripting;

/// <summary>What a <see cref="CodeWorker"/> does now.</summary>
public enum CodeWorkerState
{
    /// <summary>The code as it was saved last is not known yet.</summary>
    Compiling,

    /// <summary><see cref="CodeWorker.Latest"/> is of the code as it was saved last.</summary>
    Ready,

    /// <summary>The code saved last has errors, or ended the program it was loaded in: <see cref="CodeWorker.Latest"/> is
    /// what was last known. It is tried again when a file changes.</summary>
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

    /// <summary>Is told how far a compile is, each time it comes to another project or is done with one, on a thread of the worker's own.
    /// A compile that began ends with <see cref="BuildStep.Done"/>, unless the worker is disposed before.</summary>
    public Action<BuildProgress>? Progressed { get; init; }
}

/// <summary>
/// Knows a game's code for a tool, as it is saved: its components, scripts and errors. The code is compiled and loaded
/// in a program of its own, so nothing in it can hang or end the tool. A script whose constructor does either is named
/// by its <see cref="PartDescription.Fault"/> and the rest described all the same; with each later save it is tried
/// again in a program beside, so that the others are not waited for.
/// <para>Everything is written inside the game's <c>.fluxion/code</c>, the last description too, which the next worker
/// starts from.</para>
/// <code>
/// using var worker = CodeWorker.Start("Meadow", new CodeWorkerOptions());
/// worker.Changed += () => inspector.Refresh(worker.Latest, worker.Problems);
/// </code></summary>
public sealed class CodeWorker : IDisposable
{
    private const int MostEndings = 3, StopMilliseconds = 500;
    private const string DidNotReturn = "its constructor did not return", EndedProgram = "ended the program";

    private readonly string _root, _file;
    private readonly CodeWorkerOptions _options;
    private readonly Lock _guard = new();
    private readonly Dictionary<string, KnownFault> _faults = [];
    private readonly List<(int Number, TaskCompletionSource Done)> _waiting = [];
    /// <summary>Those who want to play, by the number they asked with.</summary>
    private readonly List<(int Number, TaskCompletionSource<string?> Given)> _players = [];
    /// <summary>Those who play already, and want the newer code.</summary>
    private readonly List<(int Number, TaskCompletionSource<GameAssemblies?> Given)> _playing = [];
    private readonly Thread _thread;
    /// <summary>The program that follows the code, and the one beside it that tries scripts known not to come back.</summary>
    private WorkerProcess? _program, _beside;
    private bool _isTrying;
    /// <summary>The files last described, until others are being seen to; and those whose code ended the program, for good and once.</summary>
    private string? _described, _leave, _endedLoading;
    private int _asked, _settled, _programAsked, _assembliesAsked, _endings;
    private volatile bool _stopping;
    private volatile CodeDescription? _latest;
    private volatile CodeWorkerState _state;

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
    /// errors, and each script known not to come back tried again.</summary>
    public Task Settled(CancellationToken stop)
    {
        lock (_guard)
        {
            if (_state == CodeWorkerState.Stopped) return Task.CompletedTask;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Add((++_asked, done));
            _program?.Tell(Told());
            return done.Task.WaitAsync(stop);
        }
    }

    /// <summary>The game's program of the files as they are now, an assembly that is started as it is: it is compiled with each save, and
    /// built by MSBuild only when a project file or the engine changed. Null where the code has an error, and where
    /// only a build of the project itself makes it whole, as with targets of its own: it is to be built then.</summary>
    public Task<string?> ProgramAsync(CancellationToken stop)
    {
        lock (_guard)
        {
            if (_state == CodeWorkerState.Stopped) return Task.FromResult<string?>(null);
            var given = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _players.Add((++_programAsked, given));
            _program?.Tell(Told());
            return given.Task.WaitAsync(stop);
        }
    }

    /// <summary>The assemblies of the game's own projects of the files as they are now, for a game that runs to go on in. Null where the code has an error,
    /// and where only a build of the project itself makes them whole.</summary>
    public Task<GameAssemblies?> AssembliesAsync(CancellationToken stop)
    {
        lock (_guard)
        {
            if (_state == CodeWorkerState.Stopped) return Task.FromResult<GameAssemblies?>(null);
            var given = new TaskCompletionSource<GameAssemblies?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _playing.Add((++_assembliesAsked, given));
            _program?.Tell(Told());
            return given.Task.WaitAsync(stop);
        }
    }

    private WorkerTold Told() => new([.. _faults.Values], _leave, _asked, _programAsked, _assembliesAsked);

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
        while (!_stopping)
        {
            try
            {
                using var program = new WorkerProcess(_options.Tool, _root);
                lock (_guard)
                {
                    program.Tell(Told());
                    _program = program;
                    if (_stopping) program.Close();
                }
                try
                {
                    Attend(program);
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
            if (_state == CodeWorkerState.Stopped) break;
        }
        _state = CodeWorkerState.Stopped;
        Answer(int.MaxValue);
        Give(_players, int.MaxValue, null);
        Give(_playing, int.MaxValue, null);
    }

    /// <summary>Hears the program until it ends, and sees to it that the next one does not end of the same.</summary>
    private void Attend(WorkerProcess program)
    {
        var saves = 0;
        var ending = program.Hear(_options.Patience, said =>
        {
            if (said.Says == WorkerSays.Compiling) saves++;
            Heed(said);
        });
        if (_stopping || ending.Code == CodeWorkerProgram.EngineChanged) return;
        var isDescribed = ending.Last.Says == WorkerSays.Ready;
        // What code from before had started may have ended it: a new program, which has only the code now, tells.
        if (saves > 1 && (program.Threw || isDescribed)) return;
        if (ending.Last is { Says: WorkerSays.Making, Name: { } script, Code: { } code })
        {
            // Started again without that script.
            lock (_guard) _faults[script] = Fault(script, ending, code);
        }
        else if (!isDescribed && !ending.Hung && ending.Last is { Says: WorkerSays.Loading, Code: { } loading } && _endedLoading != loading)
            // Something else may have ended it, as an engine that is built just then: a new program tells.
            _endedLoading = loading;
        else if (isDescribed || ending.Last.Says == WorkerSays.Loading)
        {
            lock (_guard) _leave = ending.Last.Code;
            Give(CodeWorkerState.Failed, isDescribed ? $"the code ended the program after it was described: {program.Error}"
                : ending.Hung ? "the code did not finish loading: one of its module initializers does not return"
                : "the code ended the program as it loaded, as a module initializer does that ends it or throws" + (program.Error.Length > 0 ? ": " + program.Error : ""));
        }
        else if (++_endings == MostEndings) Give(CodeWorkerState.Stopped, $"the code worker ended by itself: {program.Error}");
    }

    private static KnownFault Fault(string script, WorkerProcess.Ending ending, string code) => new(script, ending.Hung ? DidNotReturn : EndedProgram, code);

    private void Heed(WorkerLine said)
    {
        switch (said.Says)
        {
            case WorkerSays.Settled:
                lock (_guard)
                {
                    _settled = said.Settle;
                    if (!_isTrying) Answer(_settled);
                }
                break;
            case WorkerSays.Progress:
                _options.Progressed?.Invoke(said.Progress!);
                break;
            case WorkerSays.Program:
                Give(_players, said.Settle, said.Name);
                break;
            case WorkerSays.Assemblies:
                Give(_playing, said.Settle, said.Assemblies);
                break;
            case WorkerSays.Compiling:
                lock (_guard) _described = null;
                Give(CodeWorkerState.Compiling);
                break;
            case WorkerSays.Ready:
                // It got through a save: how others ended before says nothing of it.
                _endings = 0;
                _latest = LastIn(_root) ?? _latest;
                TryOlder(said.Code!);
                Give(CodeWorkerState.Ready);
                break;
            case WorkerSays.Failed:
                _latest = LastIn(_root) ?? _latest;
                Give(CodeWorkerState.Failed);
                break;
        }
    }

    /// <summary>Has the scripts that did not come back in older code tried in the code described now, beside the program
    /// that follows it: one that still does not come back would end that one, and the next save wait for its start.</summary>
    private void TryOlder(string code)
    {
        lock (_guard)
        {
            _described = code;
            var parts = _latest?.Parts ?? [];
            foreach (var name in _faults.Keys.Where(name => parts.All(part => part.Name != name)).ToList()) _faults.Remove(name);
            if (_isTrying || !Older().Any()) return;
            _isTrying = true;
        }
        new Thread(TryAgain) { IsBackground = true, Name = "code worker: tries again" }.Start();
    }

    private IEnumerable<string> Older() => _described is null ? [] : _faults.Values.Where(fault => fault.Code != _described).Select(fault => fault.Name);

    private void TryAgain()
    {
        var isMended = false;
        while (true)
        {
            List<string> older;
            string code;
            lock (_guard)
            {
                older = [.. Older()];
                if (older.Count == 0 || _stopping)
                {
                    _isTrying = false;
                    if (isMended)
                    {
                        // The program describes them, and answers all who wait after that.
                        _asked++;
                        _program?.Tell(Told());
                    }
                    else Answer(_settled);
                    return;
                }
                code = _described!;
            }
            isMended |= Try(older, code);
        }
    }

    /// <summary>Makes one of each of <paramref name="scripts"/> in a program of its own, until one does not come back: whether
    /// any did.</summary>
    private bool Try(List<string> scripts, string code)
    {
        var made = new List<string?>();
        WorkerProcess.Ending ending;
        try
        {
            using var program = new WorkerProcess(_options.Tool, _root);
            lock (_guard)
            {
                _beside = program;
                program.Tell(new(null, null, 0) { Try = scripts, Code = code });
                if (_stopping) program.Close();
            }
            try
            {
                ending = program.Hear(_options.Patience, said =>
                {
                    if (said.Says == WorkerSays.Making) made.Add(said.Name);
                });
            }
            finally
            {
                lock (_guard) _beside = null;
            }
        }
        catch (Exception failure) when (failure is IOException or System.ComponentModel.Win32Exception)
        {
            ending = default;
        }
        lock (_guard)
        {
            // Others are described by now: those are tried next.
            if (_described != code) return false;
            // Each but the last came back; of none said, the code did not load there, and they are left as they are.
            var isThrough = made is [.., null];
            var cameBack = isThrough ? scripts : [.. made.SkipLast(1).OfType<string>()];
            foreach (var name in cameBack) _faults.Remove(name);
            if (made.LastOrDefault() is { } stuck) _faults[stuck] = Fault(stuck, ending, code);
            else if (!isThrough)
                foreach (var name in scripts) _faults[name] = _faults[name] with { Code = code };
            return cameBack.Count > 0;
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

    /// <summary>Answers all who asked until then.</summary>
    private void Give<T>(List<(int Number, TaskCompletionSource<T> Given)> waiting, int number, T what)
    {
        lock (_guard)
        {
            foreach (var (_, given) in waiting.Where(one => one.Number <= number)) given.SetResult(what);
            waiting.RemoveAll(one => one.Number <= number);
        }
    }

    private void Answer(int number)
    {
        lock (_guard)
        {
            foreach (var (_, done) in _waiting.Where(waiting => waiting.Number <= number)) done.SetResult();
            _waiting.RemoveAll(waiting => waiting.Number <= number);
        }
    }

    /// <summary>Ends the program, and a build it had started with it.</summary>
    public void Dispose()
    {
        lock (_guard)
        {
            if (_stopping) return;
            _stopping = true;
            _program?.Close();
            _beside?.Kill();
        }
        if (Thread.CurrentThread != _thread && !_thread.Join(StopMilliseconds)) lock (_guard) _program?.Kill();
    }
}
