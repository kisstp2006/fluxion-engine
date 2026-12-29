// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scripting;

/// <summary>A world's scripts: which entity each is on, and what calls their hooks. It joins a world with its first
/// script. Each hook keeps a dense array of the scripts that override it, in the order they were added, and calls them
/// one after another: a script hook is a plain virtual call, with no lookup and nothing allocated.</summary>
public sealed partial class Scripts : WorldModule
{
    /// <summary>The scripts that override one hook, in the order they were added; the taken off are closed up at the
    /// frame's end, so a walk never loses its place.</summary>
    /// <param name="lineup">Of a hook that crowds are called for.</param>
    private sealed class HookList(Lineup? lineup = null)
    {
        public Script[] Items = [];
        public int Count;
        public Lineup? Lineup { get; } = lineup;

        public void Add(Script script)
        {
            if (Count == Items.Length) Array.Resize(ref Items, Math.Max(Count * 2, InitialCapacity));
            Items[Count++] = script;
            Lineup?.Added(script);
        }

        public void Clear()
        {
            Array.Clear(Items);
            Count = 0;
            Lineup?.Cleared();
        }

        public void DropStopped()
        {
            var kept = 0;
            for (var index = 0; index < Count; index++)
                if (!Items[index].Stopped) Items[kept++] = Items[index];
            Array.Clear(Items, kept, Count - kept);
            if (kept < Count) Lineup?.Changed();
            Count = kept;
        }
    }

    /// <summary>Which hook a walk calls.</summary>
    private enum Walked : byte { FixedUpdate, Update, Input, UnhandledInput }

    private const int InitialCapacity = 16;

    private readonly HookList _fixed = new(new Lineup(isFixed: true)), _update = new(new Lineup(isFixed: false)), _input = new(), _unhandled = new(), _stop = new();
    private readonly List<Script> _starting = [], _stopping = [];
    /// <summary>Those of a scene that is not all there yet: they start once it is.</summary>
    private readonly List<Script> _heldBack = [];
    private readonly Dictionary<EntityId, List<Script>> _byEntity = [];
    private long _added;
    /// <summary>The world's structure when every script's <see cref="Script.Inactive"/> was last asked.</summary>
    private ulong _activeAt = ulong.MaxValue;

    /// <summary>Called once, when all that were added are started: calls that waited for it.</summary>
    internal Action? WhenStarted { get; set; }

    /// <summary>How many scripts are on entities.</summary>
    public int Count { get; private set; }

    /// <summary>How many were ever put on an entity, those that are gone too: another number tells that one came since.</summary>
    public long Added => _added;

    /// <summary>How many hooks have thrown.</summary>
    public int Failures { get; private set; }

    /// <summary>What the last hook to throw threw.</summary>
    public Exception? LastFailure { get; private set; }

    protected override void Initialize()
    {
        _context = new ScriptContext(this);
        _mainThread = Environment.CurrentManagedThreadId;
        World.AddSystem(new InputScripts(this));
        World.AddSystem(new FixedScripts(this));
        World.AddSystem(new FrameScripts(this));
    }

    internal TScript Add<TScript>(Entity entity, TScript script) where TScript : Script
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Owner is not null) throw new InvalidOperationException($"{script.GetType().Name} is on an entity already");
        if (!entity.IsAlive) throw new InvalidOperationException($"{entity} is not alive to take {script.GetType().Name}");
        var type = ScriptTypes.Of(script.GetType());
        script.Owner = this;
        script.Entity = entity;
        script.ScriptType = type;
        script.Hooks = type.Hooks;
        script.Order = _added++;
        if (!_byEntity.TryGetValue(entity.Id, out var onEntity))
        {
            _byEntity.Add(entity.Id, onEntity = []);
            World.Tree.Scripted(entity.Id);
        }
        onEntity.Add(script);
        (World.Tree.IsHidden(entity.Id) ? _heldBack : _starting).Add(script);
        Count++;
        return script;
    }

    internal void Remove(Script script)
    {
        if (script.Owner != this || script.Stopped) return;
        script.Stopped = true;
        _stopping.Add(script);
    }

    /// <summary>One that has started is to do so once more.</summary>
    internal void StartAgain(Script script)
    {
        if (script.Started && !script.Stopped && !_starting.Contains(script)) _starting.Add(script);
    }

    internal TScript? Find<TScript>(Entity entity) where TScript : Script
    {
        if (_byEntity.TryGetValue(entity.Id, out var onEntity))
            foreach (var script in onEntity)
                if (!script.Stopped && script is TScript found) return found;
        return null;
    }

    internal Script? Find(Entity entity, string type)
    {
        if (_byEntity.TryGetValue(entity.Id, out var onEntity))
            foreach (var script in onEntity)
                if (!script.Stopped && script.ScriptType.Name == type) return script;
        return null;
    }

    /// <summary>The entity's first script of that type, or of one that derives from it; null for none.</summary>
    internal Script? Find(EntityId entity, ScriptType type)
    {
        if (ListOn(entity) is not { } all) return null;
        foreach (var script in all)
            if (!script.Stopped && (script.ScriptType == type || type.Type.IsInstanceOfType(script))) return script;
        return null;
    }

    /// <summary>The first script of its type in the world, the earliest added; null for none.</summary>
    internal TScript? First<TScript>() where TScript : Script
    {
        TScript? first = null;
        foreach (var onEntity in _byEntity.Values)
            foreach (var script in onEntity)
                if (script is TScript found && !script.Stopped && !World.Tree.IsHidden(script.Entity.Id) && (first is null || script.Order < first.Order)) first = found;
        return first;
    }

    /// <summary>Every script of its type in the world, in the order they were added.</summary>
    internal IReadOnlyList<TScript> All<TScript>() where TScript : Script
    {
        var all = new List<TScript>();
        foreach (var onEntity in _byEntity.Values)
            foreach (var script in onEntity)
                if (script is TScript found && !script.Stopped && !World.Tree.IsHidden(script.Entity.Id)) all.Add(found);
        all.Sort(static (one, other) => one.Order.CompareTo(other.Order));
        return all;
    }

    internal IReadOnlyList<Script> On(Entity entity) =>
        _byEntity.TryGetValue(entity.Id, out var onEntity) ? onEntity.AsReadOnly() : [];

    /// <summary>The scripts on an entity, taken off ones too until the frame ends; null for none.</summary>
    internal List<Script>? ListOn(EntityId entity) => _byEntity.GetValueOrDefault(entity);

    /// <summary>The entity died: its scripts stop at the frame's end. Said by the tree, as the entity goes.</summary>
    internal void Died(EntityId entity)
    {
        if (!_byEntity.TryGetValue(entity, out var onEntity)) return;
        foreach (var script in onEntity)
        {
            if (script.Stopped) continue;
            script.Stopped = true;
            _stopping.Add(script);
        }
    }

    /// <summary>Has the scripts start whose scene is all there by now, or was let go.</summary>
    internal void LetStart()
    {
        for (var at = 0; at < _heldBack.Count; at++)
            if (!World.Tree.IsHidden(_heldBack[at].Entity.Id)) _starting.Add(_heldBack[at]);
        _heldBack.RemoveAll(script => !World.Tree.IsHidden(script.Entity.Id));
    }

    /// <summary>Starts what was added since, in the order it was added: its messages connected, then its
    /// <c>OnStart</c>. A script added by an <c>OnStart</c> starts in the same pass.</summary>
    private void StartAdded()
    {
        for (var index = 0; index < _starting.Count; index++)
        {
            var script = _starting[index];
            if (script.Stopped) continue;
            // One that starts again hears its messages and stands in the lists already.
            var isAgain = script.Started;
            script.Started = true;
            MarkActive(script);
            _current = _isStarting = script;
            try
            {
                if (!isAgain) script.ScriptType.Hears?.Invoke(script);
                if ((script.Hooks & ScriptHooks.Start) != 0) script.Start();
            }
            catch (Exception failure)
            {
                Fail(script, "OnStart", failure);
            }
            // By now it has said which it has a use for.
            if (isAgain) _areHooksOthers = true;
            else Hook(script);
        }
        _current = _isStarting = null;
        _starting.Clear();
        // What a scene has called of them, now that they are started.
        var whenStarted = WhenStarted;
        WhenStarted = null;
        whenStarted?.Invoke();
    }

    /// <summary>Into the lists of the hooks that are called of it.</summary>
    private void Hook(Script script)
    {
        var hooks = script.Hooks;
        if ((hooks & ScriptHooks.FixedUpdate) != 0) _fixed.Add(script);
        if ((hooks & ScriptHooks.Update) != 0) _update.Add(script);
        if ((hooks & ScriptHooks.Input) != 0) _input.Add(script);
        if ((hooks & ScriptHooks.UnhandledInput) != 0) _unhandled.Add(script);
        if ((hooks & ScriptHooks.Stop) != 0) _stop.Add(script);
    }

    /// <summary>Other hooks of a script are called from the next walk on. The one that starts just now is not in the lists yet.</summary>
    internal void HooksChanged(Script script) => _areHooksOthers |= script.Started && script != _isStarting;
    private bool _areHooksOthers;
    private Script? _isStarting;

    /// <summary>Each event of the frame, in order: to each <c>OnInput</c> until one takes it; then, if none did and the
    /// interface did not have it, to each <c>OnUnhandledInput</c> until one takes it.</summary>
    private void RunInput()
    {
        using var scope = Enter();
        if (_starting.Count > 0) StartAdded();
        if (_input.Count + _unhandled.Count == 0) return;
        var input = World.Input;
        foreach (var happened in input.Events)
        {
            Walk(_input, Walked.Input, happened);
            if (happened.Handled || TakenByInterface(input, happened)) continue;
            Walk(_unhandled, Walked.UnhandledInput, happened);
        }
    }

    /// <summary>Whether the interface had it: a key while a field has the keys, the pointer's and the fingers' while
    /// the pointer is over what it draws.</summary>
    private static bool TakenByInterface(InputManager input, InputEvent happened) => happened switch
    {
        KeyEvent => input.KeyboardHandled,
        PointerInputEvent => input.PointerHandled,
        _ => false,
    };

    private void RunFixed()
    {
        using var scope = Enter();
        if (_starting.Count > 0) StartAdded();
        Walk(_fixed, Walked.FixedUpdate, null);
    }

    private void RunUpdate()
    {
        using var scope = Enter();
        if (_starting.Count > 0) StartAdded();
        if (_waitingCount > 0) ResumeWaiting();
        Walk(_update, Walked.Update, null);
    }

    /// <summary>Calls one hook of every script in <paramref name="hook"/> that runs now: not taken off, switched on,
    /// running in this frame's pause, and on an active entity. An input hook stops at the script that takes the event.
    /// The try is around the walk, not each call: a hook that throws is reported and the walk goes on after it.</summary>
    private void Walk(HookList hook, Walked which, InputEvent? happened)
    {
        if (_areHooksOthers) HookAgain();
        var world = World;
        var entities = world.Entities;
        if (entities.Structure != _activeAt) RefreshActive(entities);
        var allowed = world.Paused ? Script.RunsWhenPaused : Script.RunsUnpaused;
        if (hook.Lineup is { HasCrowds: true } lineup) WalkGroups(hook, lineup, which, allowed);
        else Walk(hook, which, happened, allowed, 0, hook.Count);
    }

    /// <summary>The same from one place of the list to another, each called by itself.</summary>
    private void Walk(HookList hook, Walked which, InputEvent? happened, int allowed, int index, int count)
    {
        var world = World;
        var entities = world.Entities;
        var delta = world.Time.Delta;
        var activeAt = _activeAt;
        var scripts = hook.Items;
        while (index < count)
        {
            try
            {
                for (; index < count; index++)
                {
                    var script = scripts[index];
                    var state = script.State;
                    if ((state & allowed) == 0 || (state & Script.Blocked) != 0) continue;
                    // A hook before this one changed the world: ask this entity alone rather than every one again.
                    if (entities.Structure == activeAt ? (state & Script.Inactive) != 0 : !script.Entity.IsActive) continue;
                    switch (which)
                    {
                        case Walked.Update:
                            script.Update(delta);
                            break;
                        case Walked.FixedUpdate:
                            script.FixedUpdate(delta);
                            break;
                        case Walked.Input:
                            script.HearInput(happened!);
                            if (happened!.Handled) return;
                            break;
                        default:
                            script.HearUnhandledInput(happened!);
                            if (happened!.Handled) return;
                            break;
                    }
                }
            }
            catch (Exception failure)
            {
                Fail(scripts[index], NameOf(which), failure);
                index++;
            }
        }
    }

    private static string NameOf(Walked which) => which switch
    {
        Walked.Update => "OnUpdate",
        Walked.FixedUpdate => "OnFixedUpdate",
        Walked.Input => "OnInput",
        _ => "OnUnhandledInput",
    };

    private void RefreshActive(Ecs.World entities)
    {
        RefreshActive(_fixed);
        RefreshActive(_update);
        RefreshActive(_input);
        RefreshActive(_unhandled);
        _activeAt = entities.Structure;
    }

    private static void RefreshActive(HookList hook)
    {
        var scripts = hook.Items;
        for (var index = 0; index < hook.Count; index++) MarkActive(scripts[index]);
    }

    private static void MarkActive(Script script) => script.Flag(Script.Inactive, !script.Stopped && !script.Entity.IsActive);

    /// <summary>Whether a script's hooks are called now: it is switched on, runs in this frame's pause, and its entity is active.
    /// While they are not, what it waits for stands still.</summary>
    public bool Runs(Script script) =>
        (script.State & (World.Paused ? Script.RunsWhenPaused : Script.RunsUnpaused)) != 0 && (script.State & Script.Blocked) == 0 &&
        script.Entity.IsActive;

    /// <summary>The scripts taken off this frame, and those whose entity died, stop: their messages let go, their
    /// <c>OnStop</c> in the order they were added, and they leave every hook.</summary>
    protected internal override void OnFrameEnd()
    {
        _frame++;
        if (_postedCount > 0) RunPosted();
        if (_stopping.Count == 0) return;
        using var scope = Enter();
        if (_stopping.Count > 1) _stopping.Sort(static (left, right) => left.Order.CompareTo(right.Order));
        // An OnStop that takes off another script adds to the list being walked; it stops in this pass too.
        for (var index = 0; index < _stopping.Count; index++)
        {
            var script = _stopping[index];
            Forget(script);
            StopHearing(script);
            if (!script.Started || (script.Hooks & ScriptHooks.Stop) == 0) continue;
            try
            {
                script.Stop();
            }
            catch (Exception failure)
            {
                Fail(script, "OnStop", failure);
            }
        }
        _fixed.DropStopped();
        _update.DropStopped();
        _input.DropStopped();
        _unhandled.DropStopped();
        _stop.DropStopped();
        // One that went before it could start does not start any more.
        _starting.RemoveAll(static script => script.Stopped);
        _heldBack.RemoveAll(static script => script.Stopped);
        // Off its entity, a script may be put on one again.
        foreach (var script in _stopping)
        {
            script.Owner = null;
            script.Started = script.Stopped = false;
        }
        _stopping.Clear();
    }

    private void Forget(Script script)
    {
        Count--;
        if (_byEntity.TryGetValue(script.Entity.Id, out var onEntity))
        {
            onEntity.Remove(script);
            if (onEntity.Count == 0) _byEntity.Remove(script.Entity.Id);
        }
    }

    /// <summary>Counts and logs what a hook threw; <paramref name="script"/> is null for code an <c>await</c> came back
    /// to on another thread's word, whose own place the trace says.</summary>
    internal void Fail(Script? script, string hook, Exception failure)
    {
        Failures++;
        LastFailure = failure;
        var who = script is null ? $"A script's {hook}" : $"{script.GetType().Name}.{hook} on {script.Entity}";
        Log.Error($"{who} threw {failure.GetType().Name}: {failure.Message}{Where(failure)}", script?.Entity ?? default);
    }

    /// <summary>Where it was thrown: the first frame with a file, " at Door.cs:12"; in a build with no line
    /// information, as one compiled ahead of time, the trace's first frame, " at Door.OnUpdate(Single) + 0x2a".</summary>
    private static string Where(Exception failure)
    {
        foreach (var frame in new StackTrace(failure, fNeedFileInfo: true).GetFrames())
            if (frame.GetFileName() is { } file)
                return $" at {Path.GetFileName(file)}:{frame.GetFileLineNumber()}";
        var trace = failure.StackTrace.AsSpan().TrimStart();
        var end = trace.IndexOfAny("\r\n");
        return trace.IsEmpty ? "" : " " + (end < 0 ? trace : trace[..end]).TrimEnd().ToString();
    }

    /// <summary>The world ends: every script that started and has not stopped, stops, in the order they were added.</summary>
    public override void Dispose()
    {
        OnFrameEnd();
        using (Enter())
        {
            var scripts = _stop.Items;
            for (var index = 0; index < _stop.Count; index++)
            {
                var script = scripts[index];
                if (script.Stopped) continue;
                script.Stopped = true;
                try
                {
                    script.Stop();
                }
                catch (Exception failure)
                {
                    Fail(script, "OnStop", failure);
                }
            }
        }
        _stop.Count = 0;
        _waitingCount = 0;
        base.Dispose();
    }

    /// <summary>The scripts' input, before the game's.</summary>
    [RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
    internal sealed class InputScripts(Scripts scripts) : GameSystem
    {
        protected override void Update() => scripts.RunInput();
    }

    /// <summary>The scripts' fixed step, before the game's.</summary>
    [RunIn(Phase.Fixed, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
    internal sealed class FixedScripts(Scripts scripts) : GameSystem
    {
        protected override void Update() => scripts.RunFixed();
    }

    /// <summary>The scripts' frame, before the game's: what waited comes back first.</summary>
    [RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
    internal sealed class FrameScripts(Scripts scripts) : ScriptFrameSystem
    {
        protected override void Update() => scripts.RunUpdate();
    }
}
