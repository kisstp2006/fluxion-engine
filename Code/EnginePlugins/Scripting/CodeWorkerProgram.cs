// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>The program a <see cref="CodeWorker"/> starts: it compiles a game's code as it is saved, loads it and
/// describes it, so that code which hangs or ends its program ends this one and not the tool's. It says what it does a
/// line of JSON at a time on its output, and is told what to do on its input, whose end is its own.</summary>
public static partial class CodeWorkerProgram
{
    /// <summary>What the <c>fluxion</c> tool runs it by.</summary>
    public const string Command = "code-worker";

    /// <summary>What it ends with when the engine it loaded was built again, to be started again.</summary>
    internal const int EngineChanged = 3;

    private const string LoadsCode = "It loads a game's code, which only a build run by the JIT does.";
    /// <summary>How long the files must stay unchanged: an editor's save writes more than once.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(60);
    private const int MostReads = 10;
    /// <summary>How long after a file could not be read it is tried again: that it can be now, nobody says.</summary>
    private static readonly TimeSpan ReadAgain = TimeSpan.FromSeconds(1);
    /// <summary>How often the code compiled by the program that follows it is waited for.</summary>
    private const int MostWaits = 100;

    /// <summary>Follows the code of the game in <paramref name="folder"/> until its input ends.</summary>
    public static int Run(string folder)
    {
        var output = Console.OpenStandardOutput();
        // What the game's code prints is no line of ours.
        Console.SetOut(Console.Error);
        if (OperatingSystem.IsWindows()) KeepToItself();
        using var worker = new Worker(folder, output);
        return worker.Follow(new StreamReader(Console.OpenStandardInput(), Encoding.UTF8));
    }

    /// <summary>The programs this one starts do not hold its input and output open after it, and Windows asks nobody
    /// what to do when the game's code ends it.</summary>
    private static void KeepToItself()
    {
        const uint NoFaultBox = 0x2, NoCriticalErrors = 0x1, Inherited = 0x1;
        SetErrorMode(NoFaultBox | NoCriticalErrors);
        foreach (var standard in (int[])[-10, -11]) SetHandleInformation(GetStdHandle(standard), Inherited, 0);
    }

    [LibraryImport("kernel32")]
    private static partial uint SetErrorMode(uint mode);

    [LibraryImport("kernel32")]
    private static partial nint GetStdHandle(int standard);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetHandleInformation(nint handle, uint mask, uint flags);

    private sealed class Worker : IDisposable
    {
        private readonly Stream _output;
        private readonly string _root;
        private readonly string _file;
        private readonly GameCode _code;
        private readonly AutoResetEvent _look = new(false);
        /// <summary>The files of the assemblies the game runs with, by name.</summary>
        private readonly Dictionary<string, string> _assemblies = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The scripts not made as the code was described, and what is known of each.</summary>
        private Dictionary<string, string> _faults = [];
        private WorkerTold _told = new(null, null, 0);
        private long _changedAt;
        private int _settled, _programAsked, _assembliesAsked;
        private bool _isUnread;
        /// <summary>Whether the code followed last compiled.</summary>
        private bool _isCompiled;

        public Worker(string folder, Stream output)
        {
            _root = Path.GetFullPath(folder);
            _output = output;
            _file = CodeWorker.DescriptionFile(_root);
            _code = new GameCode(_root, Path.GetDirectoryName(_file)!, progress => Say(new(WorkerSays.Progress) { Progress = progress }));
            AssemblyLoadContext.Default.Resolving += ResolveAssembly;
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveNative;
        }

        public int Follow(StreamReader input)
        {
            if (ReadTold(input) is not { } start) return 0;
            _told = start;
            _faults = FaultsIn(start);
            new Thread(() => Listen(input)) { IsBackground = true, Name = "code worker: listens" }.Start();
            if (start is { Try: { } scripts, Code: { } code })
            {
                Try(scripts, code);
                return 0;
            }
            using var watcher = Watch();
            while (true)
            {
                var told = Volatile.Read(ref _told);
                var isOther = Look();
                var faults = FaultsIn(told);
                if (!_isUnread && (isOther || !faults.Keys.ToHashSet().SetEquals(_faults.Keys)) && _code.Id != told.Leave)
                {
                    _faults = faults;
                    if (!Follow()) return EngineChanged;
                }
                if (told.Program != _programAsked)
                {
                    var program = ProgramNow();
                    if (program is null && WantsProgram())
                    {
                        if (!Follow()) return EngineChanged;
                        program = ProgramNow();
                    }
                    Say(new(WorkerSays.Program) { Settle = _programAsked = told.Program, Name = program });
                }
                GiveAssemblies(told);
                if (told.Settle != _settled) Say(new(WorkerSays.Settled) { Settle = _settled = told.Settle });
                if (_code.IsCold) WarmUp();
                GC.Collect();
                if (told != Volatile.Read(ref _told)) continue;
                _look.WaitOne(_isUnread ? ReadAgain : Timeout.InfiniteTimeSpan);
                while (Volatile.Read(ref _told) == told && Stopwatch.GetElapsedTime(Volatile.Read(ref _changedAt)) < Quiet) Thread.Sleep(Quiet / 4);
            }
        }

        /// <summary>Whether the code is good, and its program, which is not whole, is to be built anew.</summary>
        private bool WantsProgram() => _isCompiled && !_isUnread && Asked(_code.WantsProgram);

        /// <summary>For a game that runs. Where the code has an error, there are none.</summary>
        private void GiveAssemblies(WorkerTold told)
        {
            if (told.Assemblies == _assembliesAsked) return;
            Say(new(WorkerSays.Assemblies) { Settle = _assembliesAsked = told.Assemblies, Assemblies = _isCompiled && !_isUnread ? Asked(_code.Assemblies) : null });
        }

        private string? ProgramNow() => _isCompiled && !_isUnread ? Asked(_code.Program) : null;

        /// <summary>What <paramref name="ask"/> says, or nothing where a file could not be read: whoever wants to play then has the
        /// game built in the ordinary way.</summary>
        private static T? Asked<T>(Func<T?> ask)
        {
            try { return ask(); }
            catch (Exception unread) when (IsHeld(unread)) { return default; }
        }

        private static Dictionary<string, string> FaultsIn(WorkerTold told) => (told.Faults ?? []).ToDictionary(fault => fault.Name, fault => fault.Fault);

        /// <summary>Looks at the files: whether any is another than at the last look. One that cannot be read, as another
        /// program writes or replaces it, is waited for; then it is said, and looked for again before long.</summary>
        private bool Look()
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var isOther = _code.Look() || _isUnread;
                    _isUnread = false;
                    return isOther;
                }
                catch (Exception unread) when (IsHeld(unread))
                {
                    if (attempt < MostReads)
                    {
                        Thread.Sleep(Quiet);
                        continue;
                    }
                    if (!_isUnread) Fail(Unread(unread).Problems);
                    _isUnread = true;
                    return false;
                }
            }
        }

        private static bool IsHeld(Exception failure) => failure is IOException or UnauthorizedAccessException;

        private CompiledGame Unread(Exception unread) => CompiledGame.Of([new ProjectBuildResult(_root, null, [new Diagnostic(Severity.Error, unread.Message, _root, 0, 0, 0)])]);

        /// <summary>Makes one of each of <paramref name="scripts"/> in the code as the program that follows it compiled it,
        /// and ends; <paramref name="code"/> stands for its files. When the files are others by now, it makes none.</summary>
        private void Try(IReadOnlyList<string> scripts, string code)
        {
            for (var wait = 0; wait < MostWaits; wait++)
            {
                try
                {
                    _code.Look();
                    if (_code.Id != code) return;
                    if (_code.Left() is { } compiled)
                    {
                        Say(new(WorkerSays.Loading) { Code = code });
                        using var scripting = new ScriptingHost();
                        if (Load(compiled, scripting) is not null) return;
                        new CodeDescriber(Making).Try(scripts);
                        Making(null);
                        return;
                    }
                }
                catch (Exception unread) when (IsHeld(unread))
                {
                    // It is being written.
                }
                Thread.Sleep(Quiet);
            }
        }

        /// <summary>Makes the next save as quick as those after it. That takes some seconds, in which whoever wants to play the code as
        /// it is does not wait.</summary>
        private void WarmUp()
        {
            var warming = Task.Run(() =>
            {
                try { _code.WarmUp(); }
                catch (Exception unread) when (IsHeld(unread))
                {
                    // The files are being written: they are looked at again as that ends.
                }
            });
            var isDone = ((IAsyncResult)warming).AsyncWaitHandle;
            var isCalled = false;
            while (WaitHandle.WaitAny([isDone, _look]) != 0)
            {
                isCalled = true;
                var told = Volatile.Read(ref _told);
                if (told.Program == _programAsked && told.Settle == _settled && told.Assemblies == _assembliesAsked || !Asked(_code.IsAsSeen) || ProgramNow() is not { } program) continue;
                Say(new(WorkerSays.Program) { Settle = _programAsked = told.Program, Name = program });
                GiveAssemblies(told);
                Say(new(WorkerSays.Settled) { Settle = _settled = told.Settle });
            }
            warming.GetAwaiter().GetResult();
            // What else it was called for is seen to now.
            if (isCalled) _look.Set();
        }

        private static WorkerTold? ReadTold(StreamReader input) =>
            input.ReadLine() is { } line ? JsonSerializer.Deserialize(line, WorkerJson.Default.WorkerTold) : null;

        private void Listen(StreamReader input)
        {
            while (ReadTold(input) is { } told)
            {
                Volatile.Write(ref _told, told);
                _look.Set();
            }
            // Whoever started it is gone or wants no more; the game's code may be running still.
            Environment.Exit(0);
        }

        private FileSystemWatcher Watch()
        {
            var watcher = new FileSystemWatcher(_root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName };
            void Changed(object _, FileSystemEventArgs change)
            {
                if (ProjectCompiler.IsBuilt(Path.GetRelativePath(_root, change.FullPath))) return;
                Volatile.Write(ref _changedAt, Stopwatch.GetTimestamp());
                _look.Set();
            }
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Changed;
            // So many at once that Windows lost count: anything may have changed.
            watcher.Error += (_, _) => _look.Set();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        /// <summary>Compiles and describes the files as they are now; false when the engine is another by now.</summary>
        private bool Follow()
        {
            Say(new(WorkerSays.Compiling));
            _isCompiled = false;
            var code = Compile();
            if (HasEngine && _code.EngineChanged) return false;
            Say(new(WorkerSays.Loading) { Code = _code.Id });
            _isCompiled = code.Succeeded;
            if (code.Succeeded) Describe(code);
            else Fail(code.Problems);
            return true;
        }

        private CompiledGame Compile()
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    // Being written the last time, or gone since it was found.
                    if (attempt > 1) _code.Look();
                    return (HasEngine ? null : _code.Left()) ?? _code.Compile();
                }
                catch (Exception unread) when (IsHeld(unread))
                {
                    if (attempt == MostReads)
                    {
                        _isUnread = true;
                        return Unread(unread);
                    }
                    Thread.Sleep(Quiet);
                }
            }
        }

        /// <summary>Keeps what was known of the code before, with the errors of the code now; with none before, says what
        /// the engine has.</summary>
        private void Fail(IReadOnlyList<CodeProblem> problems)
        {
            var before = CodeWorker.LastIn(_root);
            if (before is null)
            {
                LoadEngine();
                using var scripting = new ScriptingHost();
                before = CodeDescription.OfLoaded(scripting);
            }
            (before with { Problems = problems }).Write(_file);
            Say(new(WorkerSays.Failed));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Describe(CompiledGame code)
        {
            using var scripting = new ScriptingHost();
            if (Load(code, scripting) is { } wrong)
            {
                Fail([.. code.Problems, .. wrong]);
                return;
            }
            var described = CodeDescription.Of(new CodeDescriber(Making, _faults, CodeWorker.LastIn(_root)?.Parts, _code.PlaceOf), code.Problems, scripting);
            Making(null);
            described.Write(_file);
            Say(new(WorkerSays.Ready) { Code = _code.Id });
        }

        /// <summary>Loads the engine and the game's projects; what was wrong with one, or null.</summary>
        private IEnumerable<CodeProblem>? Load(CompiledGame code, ScriptingHost scripting)
        {
            LoadEngine();
            foreach (var project in code.Projects)
            {
                scripting.CSharp.Built(new ProjectBuildResult(project.Project, [], project.Image!, null));
                scripting.Host.Load(project.Project, [], out var module);
                if (scripting.CSharp.CodeOf(module) is null) return [.. scripting.Host.Diagnostics(module).Select(CodeProblem.Of)];
            }
            return null;
        }

        private void Making(string? script) => Say(new(WorkerSays.Making) { Name = script, Code = _code.Id });

        /// <summary>Loads every engine and package assembly the game runs with, for their components and scripts to be
        /// known, always in the same order.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsCode)]
        private void LoadEngine()
        {
            // Those found since: a project file with an error at first gave none.
            var found = _code.Uses.Where(used => _assemblies.TryAdd(Path.GetFileNameWithoutExtension(used.File), used.File)).ToList();
            foreach (var used in found.Where(used => used.Project.Length > 0))
                RuntimeHelpers.RunModuleConstructor(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(Path.GetFileNameWithoutExtension(used.File))).ManifestModule.ModuleHandle);
        }

        private bool HasEngine => _assemblies.Count > 0;

        /// <summary>From memory, so that a build may write the file, and Windows looks through no new file before it is
        /// run.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsCode)]
        private Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name) =>
            name.Name is { } simple && _assemblies.TryGetValue(simple, out var file) ? context.LoadFromStream(new MemoryStream(File.ReadAllBytes(file))) : null;

        private nint ResolveNative(Assembly _, string name)
        {
            var file = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
            foreach (var folder in _assemblies.Values.Select(Path.GetDirectoryName).Distinct())
                if (Path.Combine(folder!, file) is var path && File.Exists(path)) return NativeLibrary.Load(path);
            return 0;
        }

        private void Say(WorkerLine line)
        {
            lock (_output)
            {
                _output.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(line, WorkerJson.Default.WorkerLine) + "\n"));
                _output.Flush();
            }
        }

        public void Dispose()
        {
            AssemblyLoadContext.Default.Resolving -= ResolveAssembly;
            AssemblyLoadContext.Default.ResolvingUnmanagedDll -= ResolveNative;
            _code.Dispose();
        }
    }
}

/// <summary>What the worker's program says it does.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkerSays>))]
internal enum WorkerSays { Compiling, Loading, Making, Ready, Failed, Settled, Program, Assemblies, Progress }

/// <summary>A line of the worker's program.</summary>
/// <param name="Says">What it does from now on.</param>
internal sealed record WorkerLine(WorkerSays Says)
{
    /// <summary>The script it makes one of next; null when it is made and read. Or the file of the game's program; null where there is
    /// none to be started as it is.</summary>
    public string? Name { get; init; }

    /// <summary>The files it is of.</summary>
    public string? Code { get; init; }

    /// <summary>What a game that runs goes on in; null where there is nothing for it.</summary>
    public GameAssemblies? Assemblies { get; init; }

    /// <summary>How far the compiling is.</summary>
    public BuildProgress? Progress { get; init; }

    /// <summary>The number it was asked with.</summary>
    public int Settle { get; init; }
}

/// <summary>A line the worker's program is told, always all of it.</summary>
/// <param name="Faults">The scripts it makes none of.</param>
/// <param name="Leave">The files whose code ended the program: they are left until one changes.</param>
/// <param name="Settle">The number to answer when it has seen to the files as they are now.</param>
/// <param name="Program">The number to answer when the game's program is of the files as they are now.</param>
/// <param name="Assemblies">The number to answer with the game's assemblies of the files as they are now, for one that runs.</param>
internal sealed record WorkerTold(IReadOnlyList<KnownFault>? Faults, string? Leave, int Settle, int Program = 0, int Assemblies = 0)
{
    /// <summary>Has it only make one of each of these scripts, in the code of the files <see cref="Code"/> stands for, and
    /// end.</summary>
    public IReadOnlyList<string>? Try { get; init; }

    public string? Code { get; init; }
}

/// <summary>A script none can be made of, and the files that was found in.</summary>
internal sealed record KnownFault(string Name, string Fault, string Code);

[JsonSerializable(typeof(WorkerLine))]
[JsonSerializable(typeof(WorkerTold))]
[JsonSerializable(typeof(CompiledFiles))]
internal sealed partial class WorkerJson : JsonSerializerContext;
