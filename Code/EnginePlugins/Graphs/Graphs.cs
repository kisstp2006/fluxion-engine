// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Graph;
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// The graph VM as a runtime of the scripting host: each graph (an <c>.fxgraph</c> file) compiled when first used,
/// against the description of the API running, and loaded as a module named by its path. What a graph runs on is a
/// <see cref="GraphScript"/> on an entity.
/// <code>
/// var guard = scripting.Graphs.Load(guardAsset);
/// world.Spawn().AddGraph(guard);
/// </code>
/// What goes wrong in a graph, as it compiles or as it runs, is said in the log at its node and kept with its module
/// (<see cref="ScriptHost.Diagnostics"/>).
/// </summary>
public sealed partial class Graphs : IDisposable
{
    /// <summary>What a graph's file ends in, whether it holds its text or, in a copy for players, what that was compiled to.</summary>
    public const string Extension = ".fxgraph";

    /// <summary>The runtime's name in the host.</summary>
    public const string RuntimeName = "graph";

    // The hooks of Script's a graph has, as the API names them: a graph's function of that name is the hook.
    public const string StartHook = "OnStart", FixedUpdateHook = "OnFixedUpdate", UpdateHook = "OnUpdate", StopHook = "OnStop";
    public const string InputHook = "OnInput", UnhandledInputHook = "OnUnhandledInput";

    /// <summary>Whether the engine calls a graph's function of that name by itself.</summary>
    internal static bool IsHook(string function) => function is StartHook or FixedUpdateHook or UpdateHook or StopHook or InputHook or UnhandledInputHook;

    private const string NoFile = "there is no such file";
    private const string NoCompiler = "it is not compiled, and a copy of a game for players compiles none: export the game again";
    private readonly GraphHost _scripting;
    private readonly GraphCalls _calls;
    private readonly Dictionary<string, Graph> _byPath = [];
    private readonly Dictionary<ulong, Graph> _byModule = [];
    private readonly Dictionary<AssetId, Graph> _byAsset = [];
    private string? _api;
    private GameFiles? _files;
    private bool _relink;

    internal Graphs(GraphHost scripting)
    {
        _scripting = scripting;
        Runtime = new GraphRuntime(scripting.Host, RuntimeName, [Extension], UsualStepsACall);
        Runtime.IsThere = IsThere;
        TimedCalls.Add(_calls = new GraphCalls(Runtime));
        IGraphCompiler? compiler = null;
        TakeCompiler(ref compiler);
        Compiler = compiler;
        HandleType = scripting.Api.HandleType.Name;
        Start = scripting.Api.Hook(StartHook);
        FixedUpdate = scripting.Api.Hook(FixedUpdateHook);
        Update = scripting.Api.Hook(UpdateHook);
        Stop = scripting.Api.Hook(StopHook);
        Input = scripting.Api.Hook(InputHook);
        UnhandledInput = scripting.Api.Hook(UnhandledInputHook);
        Runtime.Said += Say;
        scripting.Host.Reloaded += Reloaded;
        scripting.Host.Reported += Reported;
        ScriptApiParts.Added += ApiAdded;
        scripting.Engine.Changed += ApiChanged;
    }

    public const int UsualStepsACall = 10_000_000;

    /// <summary>How many times one call may go back to an earlier node, as a loop does at each turn, before it is ended with an error
    /// at the node: what tells of a loop without end where the game would stand still for good. 0 is without a limit.</summary>
    public int StepsACall
    {
        get;
        set => Runtime.Budget = (uint)(field = value);
    } = UsualStepsACall;

    public GraphRuntime Runtime { get; }

    /// <summary>How often calls may have ended in the middle: with their thing, by an error, or as their graph was read again.</summary>
    internal int CutOff;

    /// <summary>A graph was read again: what others named in it may be another now.</summary>
    internal Action? FilesChanged;

    public ScriptHost Host => _scripting.Host;

    /// <summary>The host it is of.</summary>
    internal GraphHost Owner => _scripting;

    /// <summary>What the graphs are compiled against: the API as it is now, as JSON, described again when an assembly adds its part or
    /// the game's scripts change.</summary>
    public string Api
    {
        get
        {
            _scripting.Engine.TakeScripts();
            return _api ??= _scripting.Engine.Describe();
        }
    }

    /// <summary>What compiles a graph's text; null in a copy for players, which loads graphs that are compiled already.</summary>
    public IGraphCompiler? Compiler { get; set; }

    /// <summary>What an editor looks into the running graphs by; null in a game that none started. Graphs are compiled with marks where it is set
    /// before they are read.</summary>
    internal GraphWatch? Watch { get; set; }

    /// <summary>Done by what is in the folder Compiling, which a copy for players is built without.</summary>
    static partial void TakeCompiler(ref IGraphCompiler? compiler);

    /// <summary>What a variable is of that holds an entity or another object of the engine's.</summary>
    internal string HandleType { get; }

    internal ReflectType TypeNamed(string name) => _scripting.Api.Types.Find(name);

    // The hooks a graph's script calls, by their ids in the core.
    internal uint Start { get; }
    internal uint FixedUpdate { get; }
    internal uint Update { get; }
    internal uint Stop { get; }
    internal uint Input { get; }
    internal uint UnhandledInput { get; }

    /// <summary>Where graphs given by their asset are read from: the game's files.</summary>
    public void Attach(GameFiles files) => _files = files;

    /// <summary>Lets graphs run in <paramref name="world"/>: their waits counted with its time, and the graphs a scene
    /// names read from the files attached.</summary>
    public void Attach(GameWorld world) => GraphWorld.Join(world, () => this);

    /// <summary>What a graph's "Is there" is told of a handle: whether the entity still is. Another object's, whose upper half is
    /// nought, is held by the engine as long as a graph can hold it.</summary>
    private static bool IsThere(ulong handle) =>
        handle <= uint.MaxValue || GameWorld.Running is { } world && world.Entities.IsAlive(new EntityId(handle));

    /// <summary>The graph of <paramref name="asset"/>, read from the files attached and compiled when first asked
    /// for.</summary>
    public Graph Load(AssetId asset)
    {
        if (_byAsset.TryGetValue(asset, out var known)) return known;
        var files = _files ?? throw new InvalidOperationException("graphs are read from a game's files, and none are attached");
        var path = files.Assets.PathOf(asset) ?? throw new InvalidOperationException($"no asset has the id {asset}");
        if (_byPath.TryGetValue(path, out var held))
        {
            if (PathNow(held) == path) return _byAsset[asset] = held;
            // That one's file was moved, and another is where it was.
            held.Path = PathNow(held);
            _byPath.Remove(path);
            _byPath[held.Path] = held;
        }
        // One whose file is gone is as one with a problem: it runs once the file is there again.
        return files.TryReadBytes(path, out var file) ? Load(path, file, asset)
            : Take(path, [], new CompiledGraph(null, [new GraphProblem("", 0, NoFile, IsError: true)]), asset);
    }

    /// <summary>The graph of <paramref name="asset"/> if it was asked for before; null for one that is not read yet.</summary>
    internal Graph? Known(AssetId asset) => _byAsset.GetValueOrDefault(asset);

    /// <summary>The graph whose file at <paramref name="path"/> holds <paramref name="text"/>; one loaded from that
    /// path before is given again. A graph that does not compile is loaded with no code, saying why, so that a
    /// reload can mend it.</summary>
    public Graph Load(string path, string text, AssetId asset = default) => Load(path, Encoding.UTF8.GetBytes(text), asset);

    /// <summary>The same for what the file holds as it is: its text, or what that was compiled to.</summary>
    public Graph Load(string path, byte[] file, AssetId asset = default) =>
        _byPath.TryGetValue(path, out var held) ? held : Take(path, file, Compile(file), asset);

    private Graph Take(string path, byte[] file, CompiledGraph compiled, AssetId asset)
    {
        _scripting.Engine.TakeScripts();
        var loaded = Host.Load(path, compiled.Image ?? [], out var module) == ScriptingStatus.Ok;
        var graph = new Graph(this, path, asset, module) { File = file, Tried = file };
        _byPath[path] = graph;
        _byModule[module] = graph;
        if (asset != AssetId.None) _byAsset[asset] = graph;
        Trying(graph, () =>
        {
            // What the host found as it loaded it was said before it was known whose that is.
            if (compiled.Image is not null)
                foreach (var said in Host.Diagnostics(module)) Reported(module, said);
            Report(graph, compiled.Problems);
            if (loaded) graph.Found(compiled.Image!);
        });
        return graph;
    }

    /// <summary>The graph's file holds <paramref name="text"/> now: compiled and loaded in place of its code, the
    /// variables of its instances kept by name. One that holds the start value of the older code has the newer one's, unless a scene or a person
    /// gave it that. Nothing takes note of what the graph or the game's code writes: a variable that they set back to its start value goes with it.
    /// What is wrong with the text is said where the text before it had not the same wrong. Whether it loaded; if not, the older code runs on.</summary>
    public bool Reload(Graph graph, string text) => Reload(graph, Encoding.UTF8.GetBytes(text));

    /// <summary>The same for what the file holds as it is.</summary>
    public bool Reload(Graph graph, byte[] file)
    {
        graph.Taken = ++graph.Readings;
        return Take(graph, file, Compile(file));
    }

    private bool Take(Graph graph, byte[] file, CompiledGraph compiled)
    {
        graph.Tried = file;
        var loaded = false;
        Trying(graph, () =>
        {
            _scripting.Engine.TakeScripts();
            if (compiled.Image is { } image)
            {
                graph.Pending = image;
                loaded = Host.Reload(graph.Module, image) == ScriptingStatus.Ok;
            }
            Report(graph, compiled.Problems);
        });
        return loaded;
    }

    /// <summary>What is reported while <paramref name="load"/> runs is of the text that is being loaded, and not of the code that runs.</summary>
    private void Trying(Graph graph, Action load)
    {
        var (around, wrong) = (_wrong, new HashSet<Wrong>());
        _wrong = wrong;
        try
        {
            load();
        }
        finally
        {
            (graph.Wrong, _wrong) = (wrong, around);
        }
    }

    /// <summary>The graph loaded from <paramref name="path"/>, or null.</summary>
    public Graph? Find(string path) => _byPath.GetValueOrDefault(path);

    /// <summary>Every graph compiled again against the API as it is now and reloaded, its variables kept: what links its
    /// calls to the engine's functions again after a reload changed them in place. Done by itself once the module
    /// whose reload changed them is loaded. How many reloaded.</summary>
    public int Relink()
    {
        _relink = false;
        var reloaded = 0;
        foreach (var graph in _byPath.Values.ToArray())
        {
            var (tried, compiled) = (graph.Tried, Compile(graph.Tried));
            // Where its file has a mistake, the code of an older text that runs is linked again all the same.
            var wrong = graph.Wrong;
            var runs = compiled.Image is null && graph.HasCode && Take(graph, graph.File, Compile(graph.File) with { Problems = [] });
            graph.Wrong = wrong;
            if (Take(graph, tried, compiled) || runs) reloaded++;
        }
        return reloaded;
    }

    // Describing the API takes a while, and nothing asks for it in a copy for players.
    private CompiledGraph Compile(byte[] file) => Compile(file, GraphText.IsCompiled(file) ? "" : Api);

    private CompiledGraph Compile(byte[] file, string api)
    {
        if (GraphText.IsCompiled(file)) return new CompiledGraph(file, []);
        if (Compiler is null) return new CompiledGraph(null, [new GraphProblem("", 0, NoCompiler, IsError: true)]);
        return Compiler.Compile(GraphText.Of(file), api, watched: Watch is not null);
    }

    /// <summary>The function that a problem is in which is being reported, by which its node is found in the text.</summary>
    private string _reportedIn = "";

    /// <summary>Something wrong with a graph's text, by its node: its line is another when something before it is.</summary>
    internal readonly record struct Wrong(string Function, uint Node, string Message);

    /// <summary>What was wrong up to now with the text that is being loaded; null where none is.</summary>
    private HashSet<Wrong>? _wrong;

    private void Report(Graph graph, IReadOnlyList<GraphProblem> problems)
    {
        foreach (var problem in problems)
        {
            _reportedIn = problem.Function;
            Host.Report(graph.Module, problem.IsError ? Severity.Error : Severity.Warning,
                        problem.Function.Length == 0 ? problem.Message : $"{problem.Function}: {problem.Message}", graph.Path, problem.Node);
        }
        _reportedIn = "";
    }

    private void Reloaded(ulong module, bool loaded)
    {
        if (!_byModule.TryGetValue(module, out var graph))
        {
            // The scripts of the code that came are looked at first: a graph may call one that changed.
            _scripting.Engine.TakeScripts();
            if (_relink) Relink();
            return;
        }
        if (loaded && graph.Pending is { } pending)
        {
            graph.File = graph.Tried;
            graph.Found(pending);
            FilesChanged?.Invoke();
        }
        // The newer code cannot go on where the older one stood.
        if (loaded && Runtime.Cut(module) is > 0 and var ended)
        {
            CutOff++;
            Log.Info($"{graph.Path}: {ended} waiting calls were cancelled because the graph was reloaded.");
        }
        graph.Pending = null;
    }

    /// <summary>A graph says a message of its own: its thing is sent it, as any other, also as the graph is taken off it.</summary>
    private unsafe void Say(GraphSaid said)
    {
        if (said.Instance?.Owner is GraphScript { Graph: { } graph, Entity.IsAlive: true } script && said.Message < graph.Messages.Length)
            script.World.Module<GraphWorld>().Send(script, graph.Messages[said.Message], said.Args);
    }

    private void Reported(ulong module, Diagnostic said)
    {
        if (!_byModule.TryGetValue(module, out var graph)) return;
        CutOff++;
        if (_wrong is { } wrong)
        {
            var one = new Wrong(_reportedIn, said.Line, said.Message);
            wrong.Add(one);
            if (graph.Wrong.Contains(one)) return;
        }
        // By the line an editor leads there, as to any other file; a graph that was compiled as the game was exported has none.
        var line = _wrong is not null ? GraphText.LineOf(graph.Tried, _reportedIn, said.Line) : graph.LineOf(said.Line);
        var where = (line == 0 ? graph.Path : $"{graph.Path}:{line}") + (said.Line == 0 ? "" : $", node {said.Line}");
        if (said.Severity == Severity.Error) Log.Error($"{where}: {said.Message}");
        else Log.Warning($"{where}: {said.Message}");
    }

    private void ApiAdded(ScriptApiPart part) => _api = null;

    private void ApiChanged()
    {
        _api = null;
        _relink = true;
    }

    public void Dispose()
    {
        TimedCalls.Remove(_calls);
        ScriptApiParts.Added -= ApiAdded;
        _scripting.Engine.Changed -= ApiChanged;
        Host.Reloaded -= Reloaded;
        Host.Reported -= Reported;
    }
}

/// <summary>A graph loaded into the host: its module, the hooks it has and the messages it hears, found again each
/// time it reloads.</summary>
public sealed class Graph
{
    private static readonly Handler[] NoHandlers = [];
    private static readonly Awaited[] NoneWaited = [];

    internal Graph(Graphs graphs, string path, AssetId asset, ulong module)
    {
        Graphs = graphs;
        Path = path;
        Asset = asset;
        Module = module;
        Host = graphs.Host;
        Crowd = new GraphCrowd(this);
    }

    public Graphs Graphs { get; }

    /// <summary>The file it was read from. One that was moved has its new one once another graph is read from where it was.</summary>
    public string Path { get; internal set; }

    /// <summary>What its file held that its code was made of.</summary>
    internal byte[] File
    {
        get;
        set
        {
            field = value;
            _lines.Clear();
        }
    } = [];

    /// <summary>What its file held when it was read last: the same, or with a mistake for which the older code runs on.</summary>
    internal byte[] Tried = [];

    /// <summary>What was wrong with that, for the next to say only what is new.</summary>
    internal HashSet<Graphs.Wrong> Wrong = [];

    /// <summary>How often a reading of its file was begun, and which of them was taken last: one that is done after a later one is thrown away.</summary>
    internal int Readings, Taken;

    /// <summary>Those that were asked for: an error may come again in each frame.</summary>
    private readonly Dictionary<uint, int> _lines = [];

    /// <summary>The line on which a node of the code that runs stands, from 1; nought where its file is no text, or has no such node.</summary>
    internal int LineOf(uint node) => _lines.TryGetValue(node, out var known) ? known : _lines[node] = GraphText.LineOf(File, "", node);

    /// <summary>The asset it is, or none for a graph given as text.</summary>
    public AssetId Asset { get; }

    public ulong Module { get; }

    /// <summary>One more each time its code changes.</summary>
    public int Version { get; private set; }

    /// <summary>Whether it has code: false while it has never compiled.</summary>
    public bool HasCode => Version > 0;

    /// <summary>Its variables as its code lays them out, with what a new instance holds.</summary>
    public IReadOnlyList<GraphVariable> Variables { get; private set; } = [];

    /// <summary>What code and scenes call in it by its name.</summary>
    public IReadOnlyDictionary<string, GraphEntry> Functions => _functions ??= GraphImage.Entries(Image, Graphs.Host, Module);
    private Dictionary<string, GraphEntry>? _functions;

    /// <summary>The messages of its own that it says about its thing.</summary>
    internal GraphMessage[] Messages => _messages ??= GraphImage.Messages(Image, Graphs.Host.Api.Types);
    private GraphMessage[]? _messages;

    /// <summary>What its code was read from.</summary>
    internal byte[] Image = [];

    /// <summary>What an editor follows of it.</summary>
    internal GraphWatch.Followed? Followed;

    /// <summary>The image a reload is loading, taken when the host says it loaded.</summary>
    internal byte[]? Pending { get; set; }
    internal bool Starts, Stops;
    /// <summary>Those its code has of what is called again and again.</summary>
    internal ScriptHooks Hooks;
    internal readonly ScriptHost Host;
    /// <summary>The scripts that run it.</summary>
    internal readonly HashSet<GraphScript> Running = [];
    internal Handler[] Handlers = NoHandlers;
    internal Awaited[] Waited = NoneWaited;
    /// <summary>What runs its things together.</summary>
    internal readonly GraphCrowd Crowd;

    /// <summary>A handler of a message an entity hears: the message, and the graph's function that hears it.</summary>
    internal readonly record struct Handler(ApiEvent Message, ScriptEntry Entry);

    /// <summary>A message its code waits for in the middle of a call, by its id in the core.</summary>
    internal readonly record struct Awaited(ApiEvent Message, uint Id);

    internal void Found(byte[] image)
    {
        (Pending, Image, _functions, _messages) = (null, image, null, null);
        var host = Graphs.Host;
        Variables = GraphImage.Variables(image, host.Api.Types);
        foreach (var variable in Variables)
            if (variable.Exported && (Scene.KeepsForEveryScript(variable.Name) || variable.Name == GraphScript.GraphKey))
                host.Report(Module, Severity.Warning, $"the variable \"{variable.Name}\" is called as something that a scene keeps for every graph, and what a scene gives it is lost: give it another name", Path);
        Starts = host.HasHook(Module, Graphs.Start);
        Stops = host.HasHook(Module, Graphs.Stop);
        ScriptHooks Has(uint hook, ScriptHooks which) => host.HasHook(Module, hook) ? which : ScriptHooks.None;
        Hooks = Has(Graphs.FixedUpdate, ScriptHooks.FixedUpdate) | Has(Graphs.Update, ScriptHooks.Update)
                | Has(Graphs.Input, ScriptHooks.Input) | Has(Graphs.UnhandledInput, ScriptHooks.UnhandledInput);
        var handlers = new List<Handler>();
        foreach (var (function, heard) in GraphImage.Handlers(image))
            if (MessageNamed(heard) is { } message && host.Entry(Module, function) is { IsNull: false } entry) handlers.Add(new Handler(message, entry));
        Handlers = handlers.Count == 0 ? NoHandlers : [.. handlers];
        var waited = new List<Awaited>();
        foreach (var name in Graphs.Runtime.EventsWaitedFor(Module))
            if (MessageNamed(name) is { } message) waited.Add(new Awaited(message, host.Api.Event(name)));
        Waited = waited.Count == 0 ? NoneWaited : [.. waited];
        Crowd.TakeCode();
        Version++;
        foreach (var script in Running)
            if (Version == 1) script.TakeFirstCode();
            else script.TakeCode();
        Graphs.Watch?.Changed(this);
    }

    /// <summary>Says what ended a call of its code that was not the host's, at its node.</summary>
    internal void Report(ScriptError failed) => Host.Report(Module, Severity.Error, failed.Message, failed.File, failed.Line, failed.Column, failed.Code);

    private static ApiEvent? MessageNamed(string name)
    {
        foreach (var part in ScriptApiParts.All)
            foreach (var message in part.Events)
                if (message.Name == name) return message;
        return null;
    }

    public override string ToString() => Path;
}

/// <summary>A variable of a graph's: its name and type as the reflection registry names it, its bytes in an instance,
/// what a new instance holds there, and whether the graph shows it (what an inspector lists and a scene keeps).</summary>
public sealed class GraphVariable(string name, string type, int offset, byte[] initial, bool exported, bool holdsText)
{
    public string Name { get; } = name;
    public string Type { get; } = type;
    public int Offset { get; } = offset;
    public int Size => Initial.Length;
    /// <summary>What a new instance holds, as the image gives it: where it holds text, the text's place in the image.</summary>
    public byte[] Initial { get; } = initial;
    public bool Exported { get; } = exported;
    /// <summary>Whether it is or has text, which the instance owns: written only through <see cref="GraphInstance.Set"/>,
    /// and compared with its initial value by <see cref="GraphInstance.AtInitial"/>.</summary>
    public bool HoldsText { get; } = holdsText;

    /// <summary>What it lists, where it is a list: what it holds is then the list's handle.</summary>
    internal GraphLists? List { get; } = GraphLists.Named(type);

    public override string ToString() => $"{Name}: {Type}";
}

/// <summary>What lets graphs run in a world: the graphs it reads, and the clock that counts their waits with its time. Both are there once the first
/// graph of the world begins, and cost nothing before.</summary>
public sealed class GraphWorld : WorldModule, IPartByAsset
{
    private readonly Func<Graphs> _begin;
    private GraphClock? _clock;
    /// <summary>Asked each frame in place of the clock, so that a game without graphs does not even load what a clock is.</summary>
    private bool _hasBegun;

    private GraphWorld(Func<Graphs> begin) => _begin = begin;

    /// <summary>Lets the graphs that <paramref name="begin"/> gives run in a world that has none yet.</summary>
    internal static void Join(GameWorld world, Func<Graphs> begin)
    {
        if (world.TryGetModule<GraphWorld>(out _)) return;
        world.AddModule(new GraphWorld(begin)).FindAgain();
    }

    public Graphs Graphs => _graphs ??= Joined(_begin());
    private Graphs? _graphs;

    private Graphs Joined(Graphs graphs)
    {
        graphs.FilesChanged += FindAgain;
        return graphs;
    }

    /// <summary>What a scene's connections name in a graph may be another now.</summary>
    private void FindAgain()
    {
        if (World.TryGetModule<SceneConnections>(out var connections)) connections.FindFilesAgain();
    }

    PartMessage? IPartByAsset.FindMessage(AssetId file, string name, out string wrong) => new GraphParts(Graphs).FindMessage(file, name, out wrong);
    PartMethod? IPartByAsset.FindMethod(AssetId file, string name, out string wrong) => new GraphParts(Graphs).FindMethod(file, name, out wrong);

    /// <summary>What the graphs of this world wait by.</summary>
    public GraphClock Clock => _clock ??= Begin();

    /// <summary>The times that graphs count by: one for each way to run in a pause, by its number, and one that stands still, for those that are switched off.</summary>
    private GraphClock[]? _times;

    /// <summary>The one that passes as long as this script runs.</summary>
    internal GraphClock TimeOf(GraphScript script) => _times![script.Enabled && script.Entity.IsActive ? (int)script.Pause : ^1];

    /// <summary>A frame of so many seconds passes, for those that run in it.</summary>
    internal void Pass(float seconds)
    {
        _times![(int)(World.Paused ? PauseBehavior.WhenPaused : PauseBehavior.Pausable)].Tick(seconds);
        _times[(int)PauseBehavior.Always].Tick(seconds);
    }

    /// <summary>The values of the messages on their way: this frame's, and the last one's, which a call that was put off still takes.</summary>
    private readonly SayingRoom[] _rooms = [new(), new()];
    private int _room;

    /// <summary>Those whose variables were asked for before they started.</summary>
    private readonly List<GraphScript> _early = [];

    protected override void Initialize() { }

    private GraphClock Begin()
    {
        World.AddSystem(new GraphWaits(this));
        World.Messages.Handle((Entity _, in GraphSaying said) => said.Script.Raise(said.Name));
        var clock = Graphs.Runtime.CreateClock();
        clock.BeginFrame();
        _times = [.. Enum.GetValues<PauseBehavior>().Select(_ => Graphs.Runtime.CreateClock()), Graphs.Runtime.CreateClock()];
        _hasBegun = true;
        return clock;
    }

    protected override void OnFrameEnd()
    {
        if (_hasBegun) BeginFrame();
        else if (World.TryGetModule<ScriptLists>(out var lists)) lists.EndLoops();
    }

    /// <summary>Sends a graph's thing a message of the graph's own.</summary>
    internal unsafe void Send(GraphScript script, GraphMessage message, void** values) =>
        World.Messages.Send(script.Entity.Id, new GraphSaying(script, message, _rooms[_room].Copy(message, values)));

    internal void MadeEarly(GraphScript script) => _early.Add(script);

    /// <summary>The next frame begins: what begins to wait in it is passed over by its waits, and comes back in the one after at the
    /// earliest, as a C# script's does.</summary>
    private void BeginFrame()
    {
        _clock!.BeginFrame();
        _room = 1 - _room;
        _rooms[_room].Clear();
        _early.RemoveAll(static script => script.HasStarted || script.EndsUnstarted());
        if (World.Lists.Loops != 0) EndCutLoops();
    }

    /// <summary>With how many calls that wait each frame may be asked what loops go over.</summary>
    private const int WaitsAskedAFrame = 250;
    private int _framesUnasked;

    /// <summary>The graphs' count as they were asked last, and with how many loops they are asked though it is the same: C# may have caught an error.</summary>
    private int _cutOff;
    private int _loopsToAsk;
    private ScriptLists.FindLooped? _findLooped;

    /// <summary>Lets go of what loops went over that were cut off, with their thing, by an error or as their graph was read again: a loop
    /// that goes on is a call that waits. Where very many wait, not in each frame.</summary>
    private void EndCutLoops()
    {
        _framesUnasked++;
        if (_cutOff == Graphs.CutOff && World.Lists.Loops < _loopsToAsk) return;
        if (_framesUnasked * (long)WaitsAskedAFrame < Graphs.Runtime.Waiting) return;
        (_framesUnasked, _cutOff) = (0, Graphs.CutOff);
        World.Lists.EndLoops(_findLooped ??= Graphs.Runtime.FindHeld);
        _loopsToAsk = 2 * World.Lists.Loops + 16;
    }

    public override void Dispose()
    {
        if (_graphs is not null) _graphs.FilesChanged -= FindAgain;
        foreach (var script in _early) script.EndsUnstarted();
        _early.Clear();
        _clock?.Dispose();
        foreach (var time in _times ?? []) time.Dispose();
        base.Dispose();
    }

    public override string ToString() => nameof(GraphWorld);
}

/// <summary>The graphs' waits, counted with the world's time once a frame, where the waits of C# scripts are. Those of a graph whose
/// script does not run stand still.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunBefore(typeof(ScriptFrameSystem))]
public sealed class GraphWaits(GraphWorld graphs) : GameSystem
{
    private Func<GraphInstance, bool>? _mayRun;

    protected override void Update()
    {
        graphs.Pass(World.Time.Delta);
        if (graphs.Graphs.Runtime.Waiting != 0 && World.TryGetModule<Scripts>(out var scripts)) graphs.Clock.Tick(World.Time.Delta, _mayRun ??= MayRun(scripts));
    }

    private static Func<GraphInstance, bool> MayRun(Scripts scripts) => on => on.Owner is not GraphScript script || scripts.Runs(script);
}
