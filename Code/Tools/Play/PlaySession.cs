// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Fluxion.Plugins.Scripting;

namespace Fluxion.Play;

/// <summary>One play of a project's game: built, started in its own window as a program of its own, and listened to until
/// it ends. Nothing it does can harm the program that plays it, and it ends with that program, however that does.
/// <code>
/// var play = new PlaySession(new PlayOptions { ProjectFolder = folder, Scene = "res://levels/two.json", OverlayFolder = unsaved });
/// play.Said += line => output.Add(line);
/// play.Ended += end => ShowEnd(end);
/// play.Start();
/// …
/// await play.StopAsync();
/// </code>
/// The events come one at a time, from another thread than the one that started it. A listener that throws does not hold up
/// the game or the other events: <see cref="Completion"/> throws the first such fault once the game has ended.</summary>
public sealed class PlaySession : IPlayedGame
{
    /// <summary>How .NET begins what it says of an exception nothing caught.</summary>
    private const string Uncaught = "Unhandled exception.";

    private readonly PlayOptions _options;
    private readonly string _folder;
    private readonly CancellationTokenSource _stopping = new();
    private readonly TaskCompletionSource<PlayEnd> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Held while an event is told, so that they come one at a time.</summary>
    private readonly Lock _telling = new();
    /// <summary>Held to start, ask and end the program.</summary>
    private readonly Lock _program = new();
    private readonly StringBuilder _errors = new();
    private Process? _game;
    private string _lastError = "";
    private bool _started;
    private Exception? _listenersFault;

    public PlaySession(PlayOptions options)
    {
        _options = options;
        _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.ProjectFolder)) + Path.DirectorySeparatorChar;
    }

    /// <summary>Said while the game is built and while it runs.</summary>
    public event Action<PlayLine>? Said;
    public event Action<PlayState>? StateChanged;
    /// <summary>After the last line; once.</summary>
    public event Action<PlayEnd>? Ended;
    /// <summary>After each step of a film (<see cref="PlayOptions.Film"/>).</summary>
    public event Action<FilmState>? FilmGoesOn;

    public PlayState State { get; private set; }

    /// <summary>The game's process while it runs; nought before and after.</summary>
    public int ProcessId { get; private set; }

    /// <summary>How it ended, once it has.</summary>
    public Task<PlayEnd> Completion => _end.Task;

    public LiveGame Live { get; } = new();

    /// <summary>Begins to build, and starts the game when that is done. Returns at once.</summary>
    public void Start()
    {
        if (_started) throw new InvalidOperationException("a session plays once: make another");
        _started = true;
        _ = Task.Run(PlayAsync);
    }

    /// <summary>Asks the game to end as its window's close button does, and ends it by force when it does not in
    /// <see cref="PlayOptions.StopTime"/>. A build under way is given up. A film ends with the picture it is at, and what there is of it is kept.</summary>
    public async Task<PlayEnd> StopAsync()
    {
        if (!_started) return new PlayEnd(PlayOutcome.Stopped, null);
        // On other threads: to end a build or to wait for a program that is starting takes Windows a good while, and who asks is mostly a window.
        var givenUp = _stopping.CancelAsync();
        await Task.Run(() => Write(_options.Film is null ? "quit" : FilmWire.Stop)).ConfigureAwait(false);
        await givenUp.ConfigureAwait(false);
        if (await Task.WhenAny(_end.Task, Task.Delay(_options.StopTime)).ConfigureAwait(false) != _end.Task) Kill();
        return await _end.Task.ConfigureAwait(false);
    }

    /// <summary>A command for the game's console, taken before its next frame: <c>renderer.vsync off</c>. False where no
    /// game runs.</summary>
    public bool Send(string command) => _game is not null && Write(command);

    /// <summary>Has a film stand still, or go on. False where no game runs.</summary>
    public bool PauseFilm(bool isPaused) => Send($"{FilmWire.Pause} {(isPaused ? "on" : "off")}");

    /// <summary>The same for a game that may be starting just now: it is waited for.</summary>
    private bool Write(string command)
    {
        lock (_program)
        {
            if (_game is not { HasExited: false } game) return false;
            try
            {
                game.StandardInput.WriteLine(command);
                game.StandardInput.Flush();
                return true;
            }
            catch (Exception gone) when (gone is IOException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>Ends a game that still runs, by force.</summary>
    public void Dispose()
    {
        _stopping.Cancel();
        Kill();
        Live.Dispose();
    }

    private async Task PlayAsync()
    {
        PlayEnd end;
        try
        {
            Change(PlayState.Building);
            var program = _options.Program ?? await InTurn().ConfigureAwait(false);
            end = program is null || _stopping.IsCancellationRequested ? NothingRan() : await RunAsync(program).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            end = NothingRan();
        }
        catch (Exception failed)
        {
            Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Program, failed.Message));
            end = NothingRan();
        }
        Live.Dispose();
        Change(PlayState.Ended);
        lock (_telling) Raise(() => Ended?.Invoke(end));
        if (_listenersFault is { } fault) _end.SetException(fault);
        else _end.SetResult(end);
    }

    private PlayEnd NothingRan() => new(_stopping.IsCancellationRequested ? PlayOutcome.Stopped : PlayOutcome.NotStarted, null);

    /// <summary>Builds the game while no other program builds one of the same engine, on a thread of its own: the turn is that of a thread.</summary>
    private Task<string?> InTurn()
    {
        var project = Path.GetFullPath(Path.Combine(_folder, _options.GameProject));
        return Task.Factory.StartNew(() => SharedBuild.Run(project, null, () => BuildAsync().GetAwaiter().GetResult(), _stopping.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Builds the game, telling its errors and warnings: the program it wrote, or null when it did not build.</summary>
    private async Task<string?> BuildAsync()
    {
        var project = Path.Combine(_folder, _options.GameProject);
        if (!File.Exists(project))
        {
            Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Build, $"there is no {project} to build"));
            return null;
        }
        // Where the program is, is asked of the same build: "-getProperty" alone would not build.
        var start = Program("dotnet", _options.Build ? ["build", project] : ["msbuild", project]);
        foreach (var argument in (string[])["-nologo", "-v:q", "-tl:off", "-clp:NoSummary", SharedBuild.SeveralPrograms, $"-p:Configuration={_options.Configuration}", "-p:GenerateFullPaths=true"])
            start.ArgumentList.Add(argument);
        if (_options.Build)
        {
            start.ArgumentList.Add("-t:Build");
            start.ArgumentList.Add("-restore");
        }
        start.ArgumentList.Add("-getProperty:TargetPath");
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        using var build = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start");
        build.StandardInput.Close();
        using var given = _stopping.Token.Register(() => End(build));
        var (said, program, wrong) = (new HashSet<string>(StringComparer.Ordinal), (string?)null, false);
        void Read(string line)
        {
            if (PlayText.OfBuild(line) is { } problem)
            {
                wrong |= problem.Level == PlayLevel.Error;
                // A project two others use says its warnings twice.
                if (said.Add(line)) Tell(problem);
            }
            else if (line.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(line)) program = line;
        }
        await Task.WhenAll(EachLineAsync(build.StandardOutput, Read), EachLineAsync(build.StandardError, Read)).ConfigureAwait(false);
        await build.WaitForExitAsync().ConfigureAwait(false);
        _stopping.Token.ThrowIfCancellationRequested();
        if (build.ExitCode == 0 && program is not null && File.Exists(program)) return program;
        if (!wrong)
            Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Build,
                build.ExitCode == 0 ? "the game is not built yet" : $"the build failed and said no error: run dotnet build on {project} to see why"));
        return null;
    }

    private async Task<PlayEnd> RunAsync(string library)
    {
        var program = Path.ChangeExtension(library, ".exe");
        List<string> arguments = ["--project", _folder, "--supervised"];
        if (_options.Scene is { } scene) arguments.AddRange(["--scene", scene]);
        if (_options.OverlayFolder is { } overlay) arguments.AddRange(["--overlay", Path.GetFullPath(overlay)]);
        if (_options.At is { } at) arguments.AddRange(["--at", at]);
        if (_options.StartsHeld) arguments.Add("--held");
        if (_options.Player > 1) arguments.AddRange(["--player", _options.Player.ToString(CultureInfo.InvariantCulture)]);
        if (_options.UserFolder is { } user) arguments.AddRange(["--user", Path.GetFullPath(user)]);
        arguments.AddRange(_options.Arguments);
        var start = File.Exists(program) ? Program(program, arguments) : Program("dotnet", [library, .. arguments]);
        if (!LetInto(start, library) && _options.Film is not null)
        {
            Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Build, $"{library} was built without {Joins}, which makes films. An exported game has none."));
            return NothingRan();
        }
        Process game;
        lock (_program)
        {
            _stopping.Token.ThrowIfCancellationRequested();
            game = _game = Process.Start(start) ?? throw new InvalidOperationException($"{program} did not start");
            ProcessId = game.Id;
            // However this program ends, no game is left behind that nobody can stop.
            EndsWithUs.Always.Take(game);
        }
        try
        {
            Change(PlayState.Running);
            await Task.WhenAll(EachLineAsync(game.StandardOutput, Hear), EachLineAsync(game.StandardError, HearError)).ConfigureAwait(false);
            await game.WaitForExitAsync().ConfigureAwait(false);
            TellErrors();
            var stopped = _stopping.IsCancellationRequested;
            return new PlayEnd(stopped ? PlayOutcome.Stopped : game.ExitCode == 0 ? PlayOutcome.Finished : PlayOutcome.Crashed, game.ExitCode);
        }
        finally
        {
            lock (_program)
            {
                // Whatever went wrong with listening to it, no game is left behind that nobody can stop.
                if (!game.HasExited) End(game);
                _game = null;
                ProcessId = 0;
                game.Dispose();
            }
            // Of a film that came to no end.
            if (_options.Film is { Form: FilmForm.Mp4 } film) File.Delete(FilmWire.UnfinishedOf(film.Output));
        }
    }

    /// <summary>What lets a game be looked into, and makes films of it.</summary>
    private const string Joins = "Fluxion.PlayJoin";

    /// <summary>Has the game join <see cref="Live"/>, or make its film, where it was built with what does that: .NET ends a program that has not the hook it is told of.</summary>
    /// <returns>Whether it was.</returns>
    private bool LetInto(ProcessStartInfo start, string library)
    {
        const string Hooks = "DOTNET_STARTUP_HOOKS";
        if (!File.Exists(Path.Combine(Path.GetDirectoryName(library)!, Joins + ".dll"))) return false;
        if (_options.Film is { } film) start.Environment[FilmWire.Variable] = FilmWire.Write(film);
        else start.Environment[LiveWire.Variable] = Live.Pipe;
        if (_options.ShownOnCard is { } card) start.Environment[LiveWire.CardVariable] = card.ToString(CultureInfo.InvariantCulture);
        start.Environment[Hooks] = start.Environment.TryGetValue(Hooks, out var others) && !string.IsNullOrEmpty(others) ? others + Path.PathSeparator + Joins : Joins;
        return true;
    }

    /// <summary>A line of the output.</summary>
    private void Hear(string line)
    {
        if (_options.Film is null || FilmWire.ReadState(line) is not { } state) Tell(PlayText.OfGame(line, _folder));
        else
            lock (_telling) Raise(() => FilmGoesOn?.Invoke(state));
    }

    /// <summary>A line of the error output. What .NET says of an exception nothing caught is one text to the program's end.</summary>
    private void HearError(string line)
    {
        if (_errors.Length == 0 && !line.StartsWith(Uncaught, StringComparison.Ordinal))
        {
            if (line.Length > 0) Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Program, line));
            return;
        }
        if (_errors.Length > 0) _errors.Append('\n');
        _errors.Append(line);
    }

    private void TellErrors()
    {
        var text = _errors.ToString().TrimEnd();
        if (text.Length == 0) return;
        // The engine has mostly said it in the log before it let it go.
        var first = text.Split('\n')[0][Uncaught.Length..].Trim();
        if (first.Length > 0 && _lastError.Contains(first, StringComparison.Ordinal)) return;
        Tell(new PlayLine(PlayLevel.Error, PlaySpeaker.Program, text, Place: PlayText.PlaceIn(text, _folder)));
    }

    private ProcessStartInfo Program(string file, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = _folder,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (name, value) in _options.Environment) start.Environment[name] = value;
        return start;
    }

    /// <summary>Reads on a thread of its own: Windows holds the thread that reads another program's output until that says something, and of those that all
    /// share there are only as many as processors.</summary>
    private static Task EachLineAsync(StreamReader output, Action<string> read) => Task.Factory.StartNew(() =>
    {
        while (output.ReadLine() is { } line) read(line);
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Kill()
    {
        lock (_program)
            if (_game is { } game) End(game);
    }

    private static void End(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception gone) when (gone is InvalidOperationException or Win32Exception or AggregateException)
        {
            // It ended by itself meanwhile.
        }
    }

    private void Change(PlayState state)
    {
        lock (_telling)
        {
            State = state;
            Raise(() => StateChanged?.Invoke(state));
        }
    }

    private void Tell(PlayLine line)
    {
        lock (_telling)
        {
            if (line.Level == PlayLevel.Error) _lastError = line.Text;
            Raise(() => Said?.Invoke(line));
        }
    }

    /// <summary>What a game writes must be read whatever the listeners do, or it waits to be read and never ends.</summary>
    private void Raise(Action tell)
    {
        try
        {
            tell();
        }
        catch (Exception fault)
        {
            _listenersFault ??= fault;
        }
    }
}
