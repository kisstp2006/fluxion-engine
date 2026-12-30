// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using Fluxion.Core.Input;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.World;

/// <summary>A world: its entities, the modules that work on them, the systems that run each frame, its messages and
/// its time. <see cref="Step"/> runs one frame: <see cref="Phase.Startup"/> before the first, then input, the fixed
/// steps the time makes room for, update, late and the interface; <see cref="Dispose"/> runs
/// <see cref="Phase.Shutdown"/> and lets the modules go.</summary>
public sealed class GameWorld : IDisposable, IScriptCurrent<GameWorld>
{
    private static int _moduleKinds, _made;
    private readonly List<WorldModule> _modules = [];
    /// <summary>The module found for each type asked for, by <see cref="ModuleKind{TModule}"/>: a module is never
    /// taken out of its world, so once found it is found at once.</summary>
    private WorldModule?[] _found = [];
    private int _systemsAdded;
    private bool _started, _disposed;
    [ThreadStatic] private static GameWorld? _running;

    /// <param name="input">What the world's systems read the player by; an application with more worlds than one
    /// gives them its own.</param>
    public GameWorld(FrameTime? time = null, InputManager? input = null)
    {
        Time = time ?? new FrameTime();
        Input = input ?? new InputManager();
        Tree = new EntityTree(this);
        Entities.Owner = this;
    }

    /// <summary>Counted from 1 as worlds are made in this program, so that a number of an entity said with it is never taken for one of another world.</summary>
    public int Number { get; } = Interlocked.Increment(ref _made);

    /// <summary>The entities and their components, as the systems' queries see them.</summary>
    public Ecs.World Entities { get; } = new();

    /// <summary>What the entities hang from, what they are called, their groups and their UUIDs.</summary>
    public EntityTree Tree { get; }
    /// <summary>What its scenes have loaded of files.</summary>
    internal Scenes.SceneResources SceneResources { get; } = new();
    public Schedule Schedule { get; } = new();
    public MessageBus Messages { get; } = new();
    public FrameTime Time { get; }
    public InputManager Input { get; }

    /// <summary>The state whose world it is; null for a world a tool or a test made for itself.</summary>
    internal Application.GameState? State { get; set; }
    /// <summary>Paused, only the systems that ask to run paused do; time still passes for them.</summary>
    public bool Paused { get; set; }

    /// <summary>Whether <see cref="Step"/> is inside the fixed steps.</summary>
    public bool InFixedStep { get; private set; }

    /// <summary>Adds a system to run in its phase each frame, as its attributes say. A system is in one world at a
    /// time; two of the same type both run.</summary>
    public TSystem AddSystem<TSystem>(TSystem system) where TSystem : GameSystem
    {
        system.Join(this, _systemsAdded++);
        Schedule.Add(system);
        return system;
    }

    public TSystem AddSystem<TSystem>() where TSystem : GameSystem, new() => AddSystem(new TSystem());

    /// <summary>A reload's newer code in place of the older: the components whose fields changed first, then what the scripts
    /// hear let go, and the modules, systems, message handlers and scripts made again.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal void SwapCode(Scripting.CodeReload reload)
    {
        reload.SwapComponents(Entities);
        TryGetModule<Scripting.Scripts>(out var scripts);
        scripts?.LetGoOfHearing(reload);
        TryGetModule<Scenes.SceneConnections>(out var connections);
        connections?.LetGoOfCode(reload);
        for (var index = 0; index < _modules.Count; index++)
        {
            var module = _modules[index];
            if (!reload.IsPrevious(module.GetType())) continue;
            if (reload.Remake(module) is WorldModule made) _modules[index] = made;
            else
            {
                reload.Lose($"World module {module.GetType().Name} does not exist in the new code and was removed.");
                _modules.RemoveAt(index--);
            }
        }
        _found = [];
        Schedule.Swap(reload);
        Messages.Swap(reload);
        scripts?.Swap(reload);
        connections?.BindAgain();
    }

    /// <summary>Takes a system out of the world; false when it was not in it.</summary>
    public bool RemoveSystem(GameSystem system)
    {
        if (system.World != this || !Schedule.Remove(system)) return false;
        system.Leave();
        return true;
    }

    /// <summary>Adds a module, which adds its systems; at most one of each type.</summary>
    public TModule AddModule<TModule>(TModule module) where TModule : WorldModule
    {
        if (TryGetModule<TModule>(out _)) throw new InvalidOperationException($"the world has a {typeof(TModule).Name} already");
        _modules.Add(module);
        module.Join(this);
        return module;
    }

    /// <summary>The first module that is a <typeparamref name="T"/>, for what the engine knows by an interface alone; null for none.</summary>
    internal T? ModuleThatIs<T>() where T : class => _modules.Find(static module => module is T) as T;

    /// <summary>The module of that type, joined now when the world has none.</summary>
    public TModule ModuleOrAdd<TModule>() where TModule : WorldModule, new() =>
        TryGetModule<TModule>(out var module) ? module : AddModule(new TModule());

    public bool TryGetModule<TModule>(out TModule module) where TModule : WorldModule
    {
        var kind = ModuleKind<TModule>.Index;
        if ((uint)kind < (uint)_found.Length && _found[kind] is { } known)
        {
            module = Unsafe.As<TModule>(known);
            return true;
        }
        foreach (var joined in _modules)
            if (joined is TModule found)
            {
                if (kind >= _found.Length) Array.Resize(ref _found, Math.Max(kind + 1, _found.Length * 2));
                _found[kind] = found;
                module = found;
                return true;
            }
        module = null!;
        return false;
    }

    /// <summary>A number for each type a module is asked for by.</summary>
    private static class ModuleKind<TModule> where TModule : WorldModule
    {
        public static readonly int Index = Interlocked.Increment(ref _moduleKinds) - 1;
    }

    public TModule Module<TModule>() where TModule : WorldModule =>
        TryGetModule<TModule>(out var module) ? module : throw new KeyNotFoundException($"the world has no {typeof(TModule).Name}");

    /// <summary>The lists that graphs hold by handles.</summary>
    public Scripting.ScriptLists Lists => ModuleOrAdd<Scripting.ScriptLists>();

    // ---- Entities ---------------------------------------------------------------------------------

    /// <summary>A new entity with no components, last among the roots nobody placed.</summary>
    [ScriptApi, GraphNode("Spawn empty object", "Objects", Icon = "boxAdd", Words = "spawn create new")]
    public Entity Spawn() => new(this, Entities.Spawn());

    /// <summary>A new entity with one component.</summary>
    public Entity Spawn<T1>(T1 first) where T1 : unmanaged => new(this, Entities.Spawn(first));

    /// <summary>A new entity with two components.</summary>
    public Entity Spawn<T1, T2>(T1 first, T2 second) where T1 : unmanaged where T2 : unmanaged => new(this, Entities.Spawn(first, second));

    /// <summary>A new entity with three components.</summary>
    public Entity Spawn<T1, T2, T3>(T1 first, T2 second, T3 third) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged =>
        new(this, Entities.Spawn(first, second, third));

    /// <summary>A new entity with four components.</summary>
    public Entity Spawn<T1, T2, T3, T4>(T1 first, T2 second, T3 third, T4 fourth)
        where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged =>
        new(this, Entities.Spawn(first, second, third, fourth));

    /// <summary>A new entity with five components, in one table from the start.</summary>
    public unsafe Entity Spawn<T1, T2, T3, T4, T5>(T1 first, T2 second, T3 third, T4 fourth, T5 fifth)
        where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged =>
        new(this, Entities.Spawn([Entities.Id<T1>(), Entities.Id<T2>(), Entities.Id<T3>(), Entities.Id<T4>(), Entities.Id<T5>()],
            [(nint)(&first), (nint)(&second), (nint)(&third), (nint)(&fourth), (nint)(&fifth)]));

    /// <summary>A new entity with six components, in one table from the start.</summary>
    public unsafe Entity Spawn<T1, T2, T3, T4, T5, T6>(T1 first, T2 second, T3 third, T4 fourth, T5 fifth, T6 sixth)
        where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged where T5 : unmanaged where T6 : unmanaged =>
        new(this, Entities.Spawn([Entities.Id<T1>(), Entities.Id<T2>(), Entities.Id<T3>(), Entities.Id<T4>(), Entities.Id<T5>(), Entities.Id<T6>()],
            [(nint)(&first), (nint)(&second), (nint)(&third), (nint)(&fourth), (nint)(&fifth), (nint)(&sixth)]));

    /// <summary>The entity <paramref name="id"/> names here: what a component's <see cref="EntityId"/> field or a
    /// query's row points at.</summary>
    public Entity EntityOf(EntityId id) => new(this, id);

    /// <summary>The first living entity called <paramref name="name"/>, in the order they were given it; none when
    /// nothing is.</summary>
    [ScriptApi, Pure, GraphNode("Find object by name", "Objects", Icon = "search", Words = "get player object called", IsCommon = true)]
    public Entity FindByName(string name) => new(this, Tree.Find(name));

    /// <summary>Where a path of names leads from the roots: "Level/Door".</summary>
    [ScriptApi, Pure, GraphNode("Find object by path", "Objects", Icon = "search", Words = "get object")]
    public Entity FindPath(ReadOnlySpan<char> path) => new(this, Tree.FindPath(default, path));

    /// <summary>The living entity with <paramref name="uuid"/>, or none.</summary>
    public Entity FindUuid(Uuid uuid) => Tree.FindUuid(uuid) is var found && Tree.IsHidden(found) ? default : new(this, found);

    /// <summary>The entities with no parent, in their order.</summary>
    public EntityChildren Roots => Tree.ChildrenOf(default);

    /// <summary>Every group: <c>world.Groups["enemies"]</c>.</summary>
    public EntityGroups Groups => new(this);

    /// <summary>The world stepping on this thread, if one is: where the scripting API's calls find the entities they
    /// are given.</summary>
    public static GameWorld? Running => _running;

    // The throw in a method of its own, so the getter stays small enough to be inlined into every call.
    static GameWorld IScriptCurrent<GameWorld>.Current => _running ?? NotStepping();

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static GameWorld NotStepping() => throw new InvalidOperationException("the scripting API reaches the world only while it steps");

    /// <summary>One frame.</summary>
    public void Step()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var running = Enter();
        Frame();
    }

    /// <summary>Makes it the <see cref="Running"/> one until what this gives is disposed of: for calls into scripts and graphs from outside its frame.</summary>
    public RunningScope Enter() => new(this);

    public readonly ref struct RunningScope
    {
        private readonly GameWorld? _outer;

        internal RunningScope(GameWorld world) => (_outer, _running) = (_running, world);

        public void Dispose() => _running = _outer;
    }

    /// <summary>A frame of a world that is looked at and not played, as an editor shows it: time goes on by
    /// <paramref name="seconds"/> (nought stands still), and only the systems marked <see cref="RunsStillAttribute"/> run.
    /// No script, no physics, no sound and no fixed step.</summary>
    public void Look(float seconds = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var running = Enter();
        Schedule.BeginFrame();
        Time.Pass(seconds);
        for (var phase = Phase.Input; phase < Phase.Shutdown; phase++) Schedule.Run(phase, this, still: true);
        Tree.Sweep();
        EndFrame();
    }

    private void Frame()
    {
        if (!_started)
        {
            _started = true;
            Schedule.Run(Phase.Startup, this);
        }
        Schedule.BeginFrame();
        Time.Tick();
        Input.Track(Time.UnscaledDelta);
        Input.UpdateActions();
        Schedule.Run(Phase.Input, this);
        FixedSteps();
        Schedule.Run(Phase.Update, this);
        Schedule.Run(Phase.Late, this);
        Schedule.Run(Phase.Ui, this);
        // What was despawned straight in the entities takes what hung from it, and its name, with it; the families
        // close up the holes the frame left.
        Tree.Sweep();
        EndFrame();
    }

    /// <summary>Counted anew at each, as a module may have another join.</summary>
    private void EndFrame()
    {
        for (var index = 0; index < _modules.Count; index++) _modules[index].OnFrameEnd();
    }

    /// <summary>As many fixed steps as the time makes room for, each with the step as its delta and the input's
    /// edges counted since the step before.</summary>
    private void FixedSteps()
    {
        Time.DropBacklog();
        var frameDelta = Time.Delta;
        Time.Delta = Time.FixedDelta;
        InFixedStep = true;
        Input.Clock = InputClock.Fixed;
        try
        {
            while (Time.TakeFixedStep())
            {
                Schedule.Run(Phase.Fixed, this);
                Input.EndFixedStep();
            }
        }
        finally
        {
            InFixedStep = false;
            Input.Clock = InputClock.Frame;
            Time.Delta = frameDelta;
        }
        // A stopped or paused frame gives the fixed steps no time, and so no edges: a key pressed on a pause menu
        // must not reach the first step after it.
        if (frameDelta == 0 || Paused) Input.EndFixedStep();
    }

    /// <summary>Whether it ended, or is ending just now.</summary>
    public bool IsDisposed => _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        // What is called last, as a script's OnStop, reaches the world as in any frame.
        using var running = Enter();
        try
        {
            if (_started) Schedule.Run(Phase.Shutdown, this);
        }
        finally
        {
            _disposed = true;
            for (var index = _modules.Count - 1; index >= 0; index--) _modules[index].Dispose();
            _modules.Clear();
            _found = [];
            Entities.Dispose();
            SceneResources.HandOver().LetGo();
        }
    }
}
