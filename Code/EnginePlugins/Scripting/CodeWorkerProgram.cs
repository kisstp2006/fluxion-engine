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
        private readonly Dictionary<string, KnownFault> _faults = [];
        /// <summary>The files of the assemblies the game runs with, by name.</summary>
        private readonly Dictionary<string, string> _assemblies = new(StringComparer.OrdinalIgnoreCase);
        private long _changedAt;
        private int _asked, _settled;

        public Worker(string folder, Stream output)
        {
            _root = Path.GetFullPath(folder);
            _output = output;
            _file = CodeWorker.DescriptionFile(_root);
            _code = new GameCode(_root, Path.GetDirectoryName(_file)!);
            AssemblyLoadContext.Default.Resolving += ResolveAssembly;
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveNative;
        }

        public int Follow(StreamReader input)
        {
            if (ReadTold(input) is not { } start) return 0;
            foreach (var fault in start.Faults) _faults[fault.Name] = fault;
            _asked = start.Settle;
            new Thread(() => Listen(input)) { IsBackground = true, Name = "code worker: listens" }.Start();
            using var watcher = Watch();
            while (true)
            {
                var asked = Volatile.Read(ref _asked);
                if (_code.Look() && _code.Id != start.Leave && !Follow()) return EngineChanged;
                if (asked != _settled) Say(new(WorkerSays.Settled) { Settle = _settled = asked });
                if (_code.IsCold) WarmUp();
                GC.Collect();
                if (asked != Volatile.Read(ref _asked)) continue;
                _look.WaitOne();
                while (Volatile.Read(ref _asked) == asked && Stopwatch.GetElapsedTime(Volatile.Read(ref _changedAt)) < Quiet) Thread.Sleep(Quiet / 4);
            }
        }

        /// <summary>Makes the next save as quick as those after it.</summary>
        private void WarmUp()
        {
            try
            {
                _code.Compile();
            }
            catch (IOException)
            {
                // The files are being written: they are looked at again as that ends.
            }
        }

        private static WorkerTold? ReadTold(StreamReader input) =>
            input.ReadLine() is { } line ? JsonSerializer.Deserialize(line, WorkerJson.Default.WorkerTold) : null;

        private void Listen(StreamReader input)
        {
            while (ReadTold(input) is { } told)
            {
                Volatile.Write(ref _asked, told.Settle);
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
            var code = Compile();
            if (HasEngine && _code.EngineChanged) return false;
            Say(new(WorkerSays.Loading) { Code = _code.Id });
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
                    return (HasEngine ? null : _code.Left()) ?? _code.Compile();
                }
                catch (IOException) when (attempt < MostReads)
                {
                    // Being written, or gone since it was found.
                    Thread.Sleep(Quiet);
                    _code.Look();
                }
                catch (IOException unread)
                {
                    return CompiledGame.Of([new ProjectBuildResult(_root, null, [new Diagnostic(Severity.Error, unread.Message, _root, 0, 0, 0)])]);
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
            LoadEngine();
            using var scripting = new ScriptingHost();
            foreach (var project in code.Projects)
            {
                scripting.CSharp.Built(new ProjectBuildResult(project.Project, [], project.Image!, null));
                scripting.Host.Load(project.Project, [], out var module);
                if (scripting.CSharp.CodeOf(module) is not null) continue;
                Fail([.. code.Problems, .. scripting.Host.Diagnostics(module).Select(CodeProblem.Of)]);
                return;
            }
            var known = _faults.ToDictionary(fault => fault.Key, fault => fault.Value.Fault);
            Ready(new CodeDescriber(Making, known).Describe());
            // Those that did not come back in older code may in this one. They are tried when the rest is known already.
            foreach (var older in _faults.Values.Where(fault => fault.Code != _code.Id).ToList()) _faults.Remove(older.Name);
            if (_faults.Count == known.Count) return;
            known = _faults.ToDictionary(fault => fault.Key, fault => fault.Value.Fault);
            Ready(new CodeDescriber(Making, known).Describe());

            void Ready(List<PartDescription> parts)
            {
                Making(null);
                new CodeDescription(CodeDescription.CurrentVersion, parts, code.Problems, scripting.Api.Describe()).Write(_file);
                Say(new(WorkerSays.Ready));
            }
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
internal enum WorkerSays { Compiling, Loading, Making, Ready, Failed, Settled }

/// <summary>A line of the worker's program.</summary>
/// <param name="Says">What it does from now on.</param>
internal sealed record WorkerLine(WorkerSays Says)
{
    /// <summary>The script it makes one of next; null when it made the last.</summary>
    public string? Name { get; init; }

    /// <summary>The files it is of.</summary>
    public string? Code { get; init; }

    /// <summary>The number it was asked with.</summary>
    public int Settle { get; init; }
}

/// <summary>A line the worker's program is told: all of it as it starts, later only the number to answer when it has seen
/// to the files as they are now.</summary>

/// <param name="Leave">The files whose code ended the program as it loaded: they are left until one changes.</param>
internal sealed record WorkerTold(IReadOnlyList<KnownFault> Faults, string? Leave, int Settle);

/// <summary>A script none can be made of, and the files that was found in.</summary>
internal sealed record KnownFault(string Name, string Fault, string Code);

[JsonSerializable(typeof(WorkerLine))]
[JsonSerializable(typeof(WorkerTold))]
[JsonSerializable(typeof(CompiledFiles))]
internal sealed partial class WorkerJson : JsonSerializerContext;
