// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Graph;
using Fluxion.Graph.Compiler;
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
public sealed class Graphs : IDisposable
{
    /// <summary>The runtime's name in the host.</summary>
    public const string RuntimeName = "graph";

    // The hooks of Script's a graph has, as the API names them: a graph's function of that name is the hook.
    public const string StartHook = "OnStart", FixedUpdateHook = "OnFixedUpdate", UpdateHook = "OnUpdate", StopHook = "OnStop";
    public const string InputHook = "OnInput", UnhandledInputHook = "OnUnhandledInput";

    private readonly ScriptingHost _scripting;
    private readonly Dictionary<string, Graph> _byPath = [];
    private readonly Dictionary<ulong, Graph> _byModule = [];
    private readonly Dictionary<AssetId, Graph> _byAsset = [];
    private ApiDescription? _api;
    private GameFiles? _files;
    private bool _relink;

    internal Graphs(ScriptingHost scripting)
    {
        _scripting = scripting;
        Runtime = new GraphRuntime(scripting.Host, RuntimeName, [GraphFile.Extension]);
        Start = scripting.Api.Hook(StartHook);
        FixedUpdate = scripting.Api.Hook(FixedUpdateHook);
        Update = scripting.Api.Hook(UpdateHook);
        Stop = scripting.Api.Hook(StopHook);
        Input = scripting.Api.Hook(InputHook);
        UnhandledInput = scripting.Api.Hook(UnhandledInputHook);
        scripting.Host.Reloaded += Reloaded;
        scripting.Host.Reported += Reported;
        ScriptApiParts.Added += ApiAdded;
        scripting.Engine.Changed += ApiChanged;
    }

    public GraphRuntime Runtime { get; }

    public ScriptHost Host => _scripting.Host;

    /// <summary>What the graphs are compiled against: the core's API as it is now, described again when an assembly
    /// adds its part.</summary>
    public ApiDescription Api => _api ??= ApiDescription.Parse(_scripting.Api.Describe());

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
    public void Attach(GameWorld world)
    {
        if (!world.TryGetModule<GraphWorld>(out _)) world.AddModule(new GraphWorld(this));
    }

    /// <summary>The graph of <paramref name="asset"/>, read from the files attached and compiled when first asked
    /// for.</summary>
    public Graph Load(AssetId asset)
    {
        if (_byAsset.TryGetValue(asset, out var known)) return known;
        var files = _files ?? throw new InvalidOperationException("graphs are read from a game's files, and none are attached");
        var path = files.Assets.PathOf(asset) ?? throw new InvalidOperationException($"no asset has the id {asset}");
        return _byPath.TryGetValue(path, out var held) ? _byAsset[asset] = held : Load(path, files.ReadText(path), asset);
    }

    /// <summary>The graph whose file at <paramref name="path"/> holds <paramref name="text"/>; one loaded from that
    /// path before is given again. A graph that does not compile is loaded with no code, saying why, so that a
    /// reload can mend it.</summary>
    public Graph Load(string path, string text, AssetId asset = default)
    {
        if (_byPath.TryGetValue(path, out var held)) return held;
        var image = Compile(path, text, out var model, out var problems);
        Host.Load(path, image ?? [], out var module);
        var graph = new Graph(this, path, asset, module) { Text = text };
        _byPath[path] = graph;
        _byModule[module] = graph;
        if (asset != AssetId.None) _byAsset[asset] = graph;
        Report(module, path, problems);
        if (image is not null) graph.Found(model!, image);
        return graph;
    }

    /// <summary>The graph's file holds <paramref name="text"/> now: compiled and loaded in place of its code, the
    /// variables of its instances kept by name. Whether it loaded; if not, the older code runs on.</summary>
    public bool Reload(Graph graph, string text)
    {
        graph.Text = text;
        var image = Compile(graph.Path, text, out var model, out var problems);
        if (image is null)
        {
            Report(graph.Module, graph.Path, problems);
            return false;
        }
        graph.Pending = (model!, image);
        return Host.Reload(graph.Module, image) == ScriptingStatus.Ok;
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
            if (Reload(graph, graph.Text)) reloaded++;
        return reloaded;
    }

    /// <summary>The graph loaded from its asset whose file on disk is <paramref name="file"/>, read again and reloaded:
    /// what a development run does when the file is saved. Whether one was reloaded.</summary>
    public bool ReloadFile(string file)
    {
        if (_files is null) return false;
        file = System.IO.Path.GetFullPath(file);
        foreach (var graph in _byAsset.Values)
            if (_files.Assets.FileSystemPathOf(graph.Asset) is { } path && string.Equals(System.IO.Path.GetFullPath(path), file, StringComparison.OrdinalIgnoreCase))
                return Reload(graph, File.ReadAllText(file));
        return false;
    }

    private byte[]? Compile(string path, string text, out GraphFile? model, out IReadOnlyList<Problem> problems)
    {
        try
        {
            model = GraphFile.Parse(text);
        }
        catch (Exception unreadable) when (unreadable is System.Text.Json.JsonException or FormatException or InvalidOperationException)
        {
            model = null;
            problems = [new Problem("", 0, $"not a graph's file: {unreadable.Message}")];
            return null;
        }
        var compiled = GraphCompiler.Compile(model, Api);
        problems = compiled.Problems;
        return compiled.Image;
    }

    private void Report(ulong module, string path, IReadOnlyList<Problem> problems)
    {
        foreach (var problem in problems)
            Host.Report(module, Severity.Error, problem.Function.Length == 0 ? problem.Message : $"{problem.Function}: {problem.Message}", path, problem.Node);
    }

    private void Reloaded(ulong module, bool loaded)
    {
        if (!_byModule.TryGetValue(module, out var graph))
        {
            if (_relink) Relink();
            return;
        }
        if (loaded && graph.Pending is { } pending) graph.Found(pending.Model, pending.Image);
        graph.Pending = null;
    }

    private void Reported(ulong module, Diagnostic said)
    {
        if (!_byModule.TryGetValue(module, out var graph)) return;
        var where = said.Line == 0 ? graph.Path : $"{graph.Path}, node {said.Line}";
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

    internal Graph(Graphs graphs, string path, AssetId asset, ulong module)
    {
        Graphs = graphs;
        Path = path;
        Asset = asset;
        Module = module;
    }

    public Graphs Graphs { get; }

    /// <summary>The file it was read from, and the module's name in the host.</summary>
    public string Path { get; }

    /// <summary>What its file held when it was last loaded: what it is compiled from again when the API changes.</summary>
    internal string Text { get; set; } = "";

    /// <summary>The asset it is, or none for a graph given as text.</summary>
    public AssetId Asset { get; }

    public ulong Module { get; }

    /// <summary>One more each time its code changes: what a script on it connects its handlers again by.</summary>
    public int Version { get; private set; }

    /// <summary>Whether it has code: false while it has never compiled.</summary>
    public bool HasCode => Version > 0;

    /// <summary>Its variables as its code lays them out, with what a new instance holds.</summary>
    public IReadOnlyList<GraphVariable> Variables { get; private set; } = [];

    /// <summary>What a reload is loading: its model and image, found when the host says it loaded.</summary>
    internal (GraphFile Model, byte[] Image)? Pending { get; set; }
    internal bool Starts, FixedUpdates, Updates, Stops, Inputs, UnhandledInputs;
    internal Handler[] Handlers = NoHandlers;

    /// <summary>A handler of a message an entity hears: the message, and the graph's function that hears it.</summary>
    internal readonly record struct Handler(ApiEvent Message, ScriptEntry Entry);

    internal void Found(GraphFile model, byte[] image)
    {
        Pending = null;
        Variables = GraphVariable.Read(image, Graphs.Api);
        var host = Graphs.Host;
        Starts = host.HasHook(Module, Graphs.Start);
        FixedUpdates = host.HasHook(Module, Graphs.FixedUpdate);
        Updates = host.HasHook(Module, Graphs.Update);
        Stops = host.HasHook(Module, Graphs.Stop);
        Inputs = host.HasHook(Module, Graphs.Input);
        UnhandledInputs = host.HasHook(Module, Graphs.UnhandledInput);
        var handlers = new List<Handler>();
        foreach (var function in model.Functions)
        {
            if (function.Kind != FunctionKind.Handler || MessageNamed(function.Event) is not { } message) continue;
            if (host.Entry(Module, function.Name) is { IsNull: false } entry) handlers.Add(new Handler(message, entry));
        }
        Handlers = handlers.Count == 0 ? NoHandlers : [.. handlers];
        Version++;
    }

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

    private static bool TextIn(ApiDescription api, string type) =>
        api.Type(type) is { } info && (info.Kind == TypeKind.String || info.Kind == TypeKind.Record && info.Fields.Any(field => TextIn(api, field.Type)));

    /// <summary>The variables of a compiled image, from its header.</summary>
    internal static unsafe GraphVariable[] Read(byte[] image, ApiDescription api)
    {
        fixed (byte* at = image)
        {
            var header = (ImageHeader*)at;
            var variables = (ImageVariable*)(at + header->Variables.Offset);
            var read = new GraphVariable[header->Variables.Count];
            for (var index = 0; index < read.Length; index++)
            {
                var variable = variables[index];
                var initial = new byte[variable.Size];
                if (variable.Initial != ImageFormat.None)
                    new ReadOnlySpan<byte>(at + header->Constants.Offset + variable.Initial, initial.Length).CopyTo(initial);
                var type = Text(at, header, variable.Type);
                read[index] = new GraphVariable(Text(at, header, variable.Name), type, (int)variable.Offset, initial,
                                                (variable.Flags & ImageFormat.VariableExported) != 0, TextIn(api, type));
            }
            return read;
        }
    }

    private static unsafe string Text(byte* image, ImageHeader* header, ImageName name) =>
        System.Text.Encoding.UTF8.GetString(image + header->Strings.Offset + name.Offset, (int)name.Length);

    public override string ToString() => $"{Name}: {Type}";
}

/// <summary>What lets graphs run in a world: the graphs it reads, and their waits counted with its time.</summary>
public sealed class GraphWorld(Graphs graphs) : WorldModule
{
    public Graphs Graphs { get; } = graphs;

    protected override void Initialize() => World.AddSystem(new GraphWaits(Graphs.Runtime));

    public override string ToString() => nameof(GraphWorld);
}

/// <summary>The graphs' waits, counted with the world's time once a frame, standing still while it is paused.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst)]
public sealed class GraphWaits(GraphRuntime runtime) : GameSystem
{
    protected override void Update() => runtime.Tick(World.Time.Delta);
}
