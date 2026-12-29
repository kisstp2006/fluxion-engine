// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Input;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Graph;
using Fluxion.Id;
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// A graph on an entity: a script among its C# scripts, so it runs in the order they were added, is switched off,
/// paused, taken off and saved as they are. Its hooks (<c>OnStart</c>, <c>OnFixedUpdate</c>, <c>OnUpdate</c>,
/// <c>OnStop</c>) run in the graph VM with <c>SELF</c> its entity, and its handlers of a message hear the ones its
/// entity is sent, as a C# script's <see cref="IHears{TMessage}"/> does. A scene holds it by its graph's asset, with
/// the graph's exported variables that differ from the graph's own values.
/// <code>
/// world.Spawn(new Timer { WaitTime = 1, Autostart = true }).AddGraph(scripting.Graphs.Load(blinkAsset));
/// </code>
/// </summary>
public sealed unsafe partial class GraphScript : Script, IScriptVariables
{
    private Graph? _graph;
    private GraphInstance? _instance;
    // The instance's native pointer kept here too: an update reaches it without loading the wrapper first, one miss
    // of the cache fewer for each graph of a large world.
    private void* _pointer;
    /// <summary>The values a scene gave its variables, as JSON, kept until it starts; a UUID also as the entity it names,
    /// which a handle variable takes and text does not.</summary>
    private Dictionary<string, string>? _given;
    private Dictionary<string, EntityId>? _givenEntities;
    private bool _hasStarted;
    /// <summary>Whether an editor is told what it does.</summary>
    internal bool IsFollowed;
    /// <summary>What sees it, for whatever reason.</summary>
    internal SeenOfGraph? SeenBy
    {
        get;
        set
        {
            // The machine takes who is seen anew to be in another call.
            if (field == value) return;
            field = value;
            _instance!.See(value?.Seen);
        }
    }
    private Hearing[] _hearing = [];

    /// <summary>One whose graph a scene gives, by <see cref="Asset"/>.</summary>
    public GraphScript() { }

    public GraphScript(Graph graph)
    {
        _graph = graph;
        Asset = graph.Asset;
    }

    internal const string GraphKey = "graph";
    private const string NoPlugin = "graphs run only in a game whose project has the plugin Graphs turned on";

    /// <summary>The graph's asset: what a scene holds it by.</summary>
    [SavedAs(GraphKey)]
    public AssetId Asset;

    /// <summary>Its graph, once it has started or was given one.</summary>
    public Graph? Graph => _graph;

    /// <summary>The graph's variables for this entity, while it runs.</summary>
    public GraphInstance? Instance => _instance;

    protected override void OnStart()
    {
        // One that cannot begin has no use for the frames that follow.
        CallOnly(ScriptHooks.Start | ScriptHooks.Stop);
        Made();
        _hasStarted = true;
        _graph!.Graphs.Watch?.Began(this);
        TakeCode();
        _graph.Running.Add(this);
        if (_graph.Starts) Call(_graph, _graph.Graphs.Start, null);
    }

    /// <summary>The graph's code is there, or is another: its variables have their lists, its handlers are connected, and the hooks called that it has.</summary>
    internal void TakeCode()
    {
        MakeLists();
        Connect();
        CallOnly(ScriptHooks.Start | ScriptHooks.Stop | _graph!.Hooks);
    }

    private GraphWorld Runs => World.TryGetModule<GraphWorld>(out var world) ? world : throw new InvalidOperationException(NoPlugin);

    /// <summary>Its graph, read when it is first asked for.</summary>
    internal Graph Loaded() => _graph ??= Runs.Graphs.Load(Asset);

    /// <summary>The graph's variables for this entity, made when it starts, or before when code reads or gives one.</summary>
    private GraphInstance Made()
    {
        if (_instance is not null) return _instance;
        if (!IsAttached) throw new InvalidOperationException($"{Loaded()} is on no entity, and runs on none");
        _instance = Loaded().Graphs.Runtime.CreateInstance(_graph!.Module, Entity.Id.Value, Runs.Clock);
        _instance.Owner = this;
        _pointer = (void*)_instance.Pointer;
        MakeLists();
        TakeGiven();
        if (!_hasStarted) Runs.MadeEarly(this);
        return _instance;
    }

    /// <summary>Lets go of what was made before it started, if it never will; false where it may yet, or has.</summary>
    internal bool EndsUnstarted()
    {
        if (_hasStarted || IsAttached) return false;
        LetGo();
        return true;
    }

    /// <summary>Whether what was made for it goes when it stops.</summary>
    internal bool HasStarted => _hasStarted;

    private void LetGo()
    {
        LetGoOfLists();
        _instance?.Dispose();
        _instance = null;
        _pointer = null;
    }

    protected override void OnFixedUpdate(float delta) => Call(_graph!, _graph!.Graphs.FixedUpdate, &delta);

    protected override void OnUpdate(float delta) => Call(_graph!, _graph!.Graphs.Update, &delta);

    protected override ScriptCrowd? Crowd => _pointer is null ? null : _graph!.Crowd;

    protected override nint Member => (nint)_pointer;

    protected override void OnStop()
    {
        if (_instance is null) return;
        if (_graph!.Stops) Call(_graph, _graph.Graphs.Stop, null);
        Disconnect();
        _graph.Running.Remove(this);
        _graph.Graphs.Watch?.Ended(this);
        LetGo();
        _hasStarted = false;
    }

    protected override void OnInput(InputEvent input)
    {
        if (_graph is not null) Hear(_graph.Graphs.Input, input);
    }

    protected override void OnUnhandledInput(InputEvent input)
    {
        if (_graph is not null) Hear(_graph.Graphs.UnhandledInput, input);
    }

    // Of thousands in each frame: the graph's own fields are at hand from the one before, and nothing else is read of this one.
    private void Call(Graph graph, uint hook, float* delta) => graph.Host.CallHook(graph.Module, hook, _pointer, (void**)&delta);

    /// <summary>An input hook given the event as a record: taken when the graph gives true.</summary>
    private void Hear(uint hook, InputEvent input)
    {
        if (_instance is null) return;
        var record = ScriptInput.Of(input);
        byte taken = 0;
        void** args = stackalloc void*[] { &record };
        if (_graph!.Host.CallHook(_graph.Module, hook, _pointer, args, &taken) == ScriptingStatus.Ok && taken != 0) input.Handled = true;
    }

    bool IScriptVariables.ReadVariable(SceneReader scene, string name, ref Utf8JsonReader value)
    {
        // A UUID is an entity a handle names, found in the scene first, then the world; or text. Which, the graph says when it
        // starts.
        if (value.TokenType == JsonTokenType.String && Uuid.TryParse(value.GetString(), out _)) (_givenEntities ??= [])[name] = scene.Entity(ref value, name);
        else if (value.TokenType == JsonTokenType.StartArray) ReadThings(scene, name, value);
        (_given ??= [])[name] = scene.RawText(ref value);
        // One that runs has it at once.
        if (_instance is not null) TakeGiven();
        return true;
    }

    void IScriptVariables.WriteStandards(SceneWriter scene)
    {
        if (_instance is null) return;
        using var fresh = _graph!.Graphs.Runtime.CreateInstance(_graph.Module, 0, World.Module<GraphWorld>().Clock);
        Write(scene, fresh, writesAll: true);
    }

    void IScriptVariables.WriteVariables(SceneWriter scene)
    {
        var json = scene.Json;
        if (_instance is null || _graph is null)
        {
            // An entity by its UUID in the scene written; anything else as it was read.
            foreach (var (name, value) in _given ?? [])
            {
                json.WritePropertyName(name);
                WriteGiven(scene, name, value);
            }
            return;
        }
        Write(scene, _instance, scene.WritesAll);
    }

    /// <param name="writesAll">Also what is as the graph has it.</param>
    private void Write(SceneWriter scene, GraphInstance instance, bool writesAll)
    {
        var json = scene.Json;
        var memory = (byte*)instance.Memory;
        foreach (var variable in _graph!.Variables)
        {
            if (!variable.Exported) continue;
            var at = memory + variable.Offset;
            if (variable.Type == _graph.Graphs.HandleType)
            {
                // An entity of this world by its UUID. Another object's handle means nothing in another run, and is not
                // kept; it is never an entity's, whose generation is never nought.
                var entity = new EntityId(*(ulong*)at);
                var isThere = scene.World.Entities.IsAlive(entity);
                if (!isThere && !writesAll) continue;
                json.WritePropertyName(variable.Name);
                if (isThere) scene.EntityValue(entity);
                else json.WriteNullValue();
                continue;
            }
            if (variable.List is { } kind)
            {
                var isEmpty = kind.CountOf(scene.World.Lists, *(ulong*)at) == 0;
                if (isEmpty && !writesAll) continue;
                json.WritePropertyName(variable.Name);
                if (isEmpty) json.WriteRawValue("[]");
                else kind.Write(scene, _graph.Graphs.TypeNamed(kind.Item), *(ulong*)at);
                continue;
            }
            if (!writesAll && (variable.HoldsText ? instance.AtInitial(variable.Name) : new ReadOnlySpan<byte>(at, variable.Size).SequenceEqual(variable.Initial))) continue;
            json.WritePropertyName(variable.Name);
            if (variable.Type == nameof(AssetId)) scene.AssetValue(*(AssetId*)at);
            else json.WriteRawValue(instance.Variable(variable.Name)!.Value.ToJsonUtf8(), skipInputValidation: true);
        }
    }

    /// <summary>What the scene gave its variables, into its instance: each by its name, as the graph's type reads it.</summary>
    private void TakeGiven()
    {
        var graph = _graph!;
        foreach (var (name, value) in _given ?? [])
        {
            if (graph.Variables.FirstOrDefault(variable => variable.Name == name) is not { } variable)
            {
                Log.Warning($"{graph.Path} has no variable \"{name}\", and the value a scene gave it is passed over");
                continue;
            }
            if (variable.Type == graph.Graphs.HandleType && _givenEntities is not null && _givenEntities.TryGetValue(name, out var entity))
            {
                *(ulong*)((byte*)_instance!.Memory + variable.Offset) = entity.Value;
                continue;
            }
            var place = _instance!.Variable(name)!.Value;
            // Nothing in the place of a thing or a file.
            if (value == "null" && (variable.Type == graph.Graphs.HandleType || variable.Type == nameof(AssetId)))
            {
                new Span<byte>((void*)place.Address, variable.Size).Clear();
                continue;
            }
            try
            {
                if (variable.List is { } kind)
                    kind.Read(World.Lists, graph.Graphs.TypeNamed(kind.Item), *(ulong*)place.Address, value, _givenThings?.GetValueOrDefault(name));
                else if (variable.Type == nameof(AssetId) && TryReadAsset(value, out var asset)) *(AssetId*)place.Address = asset;
                else if (variable.HoldsText) GiveText(variable, place.Type, value);
                else place.FromJson(value);
            }
            catch (Exception wrong) when (wrong is ReflectException or JsonException or InvalidOperationException or FormatException)
            {
                Log.Warning($"{graph.Path}: the value a scene gave \"{name}\" is no {variable.Type} ({wrong.Message}), and is passed over");
            }
        }
        _given = null;
        _givenEntities = null;
        _givenThings = null;
    }

    /// <summary>A variable that holds text given its JSON: read over a copy of what it holds, the text into an arena, then
    /// given to the instance, which copies the text as its own.</summary>
    private void GiveText(GraphVariable variable, ReflectType type, string json)
    {
        var copy = (byte*)NativeMemory.Alloc((nuint)Math.Max(variable.Size, 1));
        try
        {
            new ReadOnlySpan<byte>((byte*)_instance!.Memory + variable.Offset, variable.Size).CopyTo(new Span<byte>(copy, variable.Size));
            using var arena = new Arena();
            new Value(type, copy).FromJson(json, arena);
            _instance.Set(variable.Name, copy);
        }
        finally
        {
            NativeMemory.Free(copy);
        }
    }

    /// <summary>What it hears of its entity's messages, connected for the graph's code as it is now: first those its calls wait for, so
    /// that one that begins to wait in a handler waits for the next, then its handlers.</summary>
    private void Connect()
    {
        Disconnect();
        var (waited, handlers) = (_graph!.Waited, _graph.Handlers);
        _hearing = waited.Length + handlers.Length == 0 ? [] : new Hearing[waited.Length + handlers.Length];
        for (var index = 0; index < waited.Length; index++) _hearing[index] = new Hearing(this, waited[index]);
        for (var index = 0; index < handlers.Length; index++) _hearing[waited.Length + index] = new Hearing(this, handlers[index]);
    }

    private void Disconnect()
    {
        foreach (var hearing in _hearing) hearing.Disconnect();
        _hearing = [];
    }

    /// <summary>One message heard on the entity, by a handler of the graph's or by its calls that wait for it.</summary>
    private sealed class Hearing
    {
        private readonly GraphScript _script;
        private readonly ApiEvent _message;
        private readonly ScriptEntry _entry;
        private readonly uint _waited;
        private readonly object? _connection;

        public Hearing(GraphScript script, Graph.Handler handler)
        {
            (_script, _message, _entry) = (script, handler.Message, handler.Entry);
            _connection = _message.Connect(script.Entity, Hear);
        }

        public Hearing(GraphScript script, Graph.Awaited waited)
        {
            (_script, _message, _waited) = (script, waited.Message, waited.Id);
            _connection = _message.Connect(script.Entity, HearWaited);
        }

        private void HearWaited(void* message)
        {
            if (_script.IsAttached) _script._instance?.Hear(_waited, message);
        }

        private void Hear(void* message)
        {
            if (!_script.IsAttached || _script._instance is null) return;
            void** args = stackalloc void*[] { message };
            _entry.Call(_entry.Context, (void*)_script._instance.Pointer, args, null);
            _script.Report(FluxionScripting.TakeError());
        }

        public void Disconnect()
        {
            if (_connection is not null) _message.Disconnect(_script.Entity, _connection);
        }
    }
}

/// <summary>Graphs on entities.</summary>
public static class EntityGraphs
{
    /// <summary>Puts <paramref name="graph"/> on the entity, after its other scripts.</summary>
    public static GraphScript AddGraph(this Entity entity, Graph graph) => entity.AddScript(new GraphScript(graph));
}
