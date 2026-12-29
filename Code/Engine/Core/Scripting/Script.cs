// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Input;
using Fluxion.Core.Time;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>The game's logic for one entity: an object on it whose hooks the world calls, in the order the scripts were
/// added, before the game's systems of the same phase. The work many entities share belongs in a
/// <see cref="GameSystem"/>.
/// <code>
/// public sealed class Door : Script
/// {
///     public bool Open;
///
///     protected override void OnStart() => Entity.Connect((Entity _, in Timer.Timeout _) => Open = !Open);
///
///     protected override void OnUpdate(float delta)
///     {
///         if (Open) Entity.Get&lt;Transform2D&gt;().Value.Rotation += delta;
///     }
/// }
///
/// world.Spawn(new Transform2D()).AddScript&lt;Door&gt;();
/// </code>
/// Only the hooks a script overrides are called: Fluxion.Core.Generators writes down which, so a script with no
/// <see cref="OnFixedUpdate"/> costs the fixed step nothing. A hook that throws is said in the log with its file and
/// line and counted in <see cref="Scripts.Failures"/>; the other scripts run on.
/// <para>A scene saves a script with its entity: its public fields and public auto-properties with public setters,
/// those that do not hold what a new one holds. <c>[NonSerialized]</c> leaves one out, <c>[SavedAs]</c> renames one,
/// and <see cref="ScriptType"/> lists them typed, for tools.</para></summary>
public abstract class Script
{
    internal Scripts? Owner;
    internal ScriptHooks Hooks;
    [NotCarriedOver] private ScriptType? _scriptType;
    [NotCarriedOver] internal ScriptHearing? Hearings;
    /// <summary>When it was added, for <see cref="OnStop"/>s in the order the scripts were added.</summary>
    internal long Order;
    internal bool Started;
    internal bool FromLegacyScene;

    // What a hook's walk asks of each script, in one byte it reads once: whether it is taken off, switched off, or on
    // an entity that was not active when the walk last looked (asked again only when the world's structure has
    // changed since), and which of the world's paused and unpaused frames it runs in.
    internal const byte Stopping = 1 << 0, Disabled = 1 << 1, Inactive = 1 << 2, Blocked = Stopping | Disabled;
    private const int PauseShift = 3;
    internal const int RunsUnpaused = 1 << PauseShift + (int)PauseBehavior.Pausable | 1 << PauseShift + (int)PauseBehavior.Always;
    internal const int RunsWhenPaused = 1 << PauseShift + (int)PauseBehavior.WhenPaused | 1 << PauseShift + (int)PauseBehavior.Always;
    internal byte State { get; private set; } = 1 << PauseShift + (int)PauseBehavior.Pausable;
    /// <summary>Where it stands in the walks of its crowd.</summary>
    [NotCarriedOver] internal int PlaceInUpdate, PlaceInFixed;

    internal bool Stopped
    {
        get => (State & Stopping) != 0;
        set => Flag(Stopping, value);
    }

    internal void Flag(byte flag, bool on) => Take((byte)(on ? State | flag : State & ~flag));

    private void Take(byte state)
    {
        if (State == state) return;
        State = state;
        if (ScriptCrowd is not null) Owner?.Follow(this);
    }

    /// <summary>What can call its <see cref="OnUpdate"/> and <see cref="OnFixedUpdate"/> together with others', from its <see cref="OnStart"/> on; null for one that is always called
    /// by itself, as those are that are written in C#.</summary>
    protected internal virtual ScriptCrowd? ScriptCrowd => null;

    /// <summary>What its <see cref="ScriptCrowd"/> knows it by, as long as it runs.</summary>
    protected internal virtual nint CrowdMember => 0;

    /// <summary>The entity it is on.</summary>
    public Entity Entity { get; internal set; }

    /// <summary>The entity's world.</summary>
    public GameWorld World => Entity.World;

    /// <summary>The world's time: the frame's delta, or the fixed step's inside <see cref="OnFixedUpdate"/>.</summary>
    protected FrameTime Time => World.Time;

    /// <summary>What the player does.</summary>
    protected InputManager Input => World.Input;

    /// <summary>The game itself: <c>Application.RequestQuit()</c> ends it, <c>Application.SetState</c> moves it on, and
    /// <c>Application.StartPlace</c> is where a developer wants the player to begin.</summary>
    protected GameApplication Application => World.State?.Application ?? OutsideAGame();

    // The throw in a method of its own, so the getter is inlined.
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static GameApplication OutsideAGame() => throw new InvalidOperationException("a script reaches the game only in the world of a state the game is in");

    /// <summary>Whether its <see cref="OnFixedUpdate"/> and <see cref="OnUpdate"/> are called; off, it keeps its place
    /// and its state.</summary>
    public bool Enabled
    {
        get => (State & Disabled) == 0;
        set => Flag(Disabled, !value);
    }

    /// <summary>Whether it runs while the world is paused: not, by default; a pause menu's only then; or always.</summary>
    public PauseBehavior Pause
    {
        get => (PauseBehavior)BitOperations.TrailingZeroCount(State >> PauseShift);
        set => Take((byte)(State & (1 << PauseShift) - 1 | 1 << PauseShift + (int)value));
    }

    /// <summary>Whether it is on an entity and has not been taken off.</summary>
    public bool IsAttached => Owner is not null && !Stopped;

    /// <summary>What the engine knows of the script's type: its hooks, and the fields a scene holds of it.</summary>
    public ScriptType ScriptType
    {
        get => _scriptType ??= ScriptTypes.Of(GetType());
        internal set => _scriptType = value;
    }

    /// <summary>Before anything else of it: in the first fixed step or frame after it was added.</summary>
    [ScriptHook, GraphNode("When it starts", Icon = "playButton", Words = "begin ready load first", IsCommon = true)]
    protected virtual void OnStart() { }

    /// <summary>Every fixed step, at <see cref="FrameTime.FixedDelta"/>, while its entity is active.</summary>
    [ScriptHook, GraphNode("Each fixed step", Icon = "refresh", Words = "update tick physics always")]
    protected virtual void OnFixedUpdate([GraphNode("Seconds since the last")] float delta) { }

    /// <summary>Every frame, while its entity is active.</summary>
    [ScriptHook, GraphNode("Each frame", Icon = "refresh", Words = "update tick always", IsCommon = true)]
    protected virtual void OnUpdate([GraphNode("Seconds since the last")] float delta) { }

    /// <summary>Last, if it started: at the end of the frame its entity died in or it was taken off, or when the world
    /// ends.</summary>
    [ScriptHook, GraphNode("When it stops", Icon = "exitRight", Words = "end leave gone last")]
    protected virtual void OnStop() { }

    /// <summary>Its code was reloaded: it was made again in the newer code with its fields kept, before the next frame.
    /// <c>OnStart</c> does not run again, so what the newer code sets up there that a running script needs too is set up
    /// here.</summary>
    protected virtual void OnReloaded() { }

    /// <summary>Each thing the player did this frame, in order, before the frame's fixed steps; asked which by a
    /// pattern, <c>input is KeyEvent { Key: Key.Space, Pressed: true }</c>. Setting
    /// <see cref="InputEvent.Handled"/> keeps it from the scripts after and from every
    /// <see cref="OnUnhandledInput"/>.</summary>
    protected virtual void OnInput(InputEvent input) { }

    /// <summary>What no script's <see cref="OnInput"/> took and the interface did not have: a click on the world rather
    /// than on a button over it, a key while no field has the keys.</summary>
    protected virtual void OnUnhandledInput(InputEvent input) { }

    /// <summary>Each thing the player did this frame, in order, before the frame's fixed steps, as a record of its
    /// values; giving true takes it from the scripts after and from every <c>OnUnhandledInput</c>.</summary>
    [ScriptHook(Name = nameof(OnInput)), GraphNode("When the player does something", Icon = "hand", Words = "input key mouse touch press click", IsCommon = true)]
    private static bool OnInputDescribed(ScriptInput input) => false;

    /// <summary>What no script's <c>OnInput</c> took and the interface did not have, as a record of its values: a click
    /// on the world rather than on a button over it, a key while no field has the keys. Giving true takes it from the
    /// scripts after.</summary>
    [ScriptHook(Name = nameof(OnUnhandledInput)), GraphNode("When the player does what nobody took", Icon = "hand", Words = "unhandled input key mouse touch press click")]
    private static bool OnUnhandledInputDescribed(ScriptInput input) => false;

    /// <summary>Waits <paramref name="seconds"/> of the world's time while the script runs:
    /// <c>await Wait(1.5f)</c>; see <see cref="ScriptWait"/>.</summary>
    protected ScriptWait Wait(float seconds) => new(this, seconds);

    /// <summary>Waits for the next frame the script runs in: <c>await NextFrame()</c>.</summary>
    protected ScriptWait NextFrame() => new(this, 0);

    /// <summary>Sends <paramref name="message"/> to its entity: what <see cref="Entity.Connect{TMessage}"/> hears.</summary>
    protected void Send<TMessage>(in TMessage message) where TMessage : struct => Entity.Send(message);

    /// <summary>Takes it off its entity: no hook of it is called after this, and <see cref="OnStop"/> at the end of the
    /// frame.</summary>
    public void Remove() => Owner?.Remove(this);

    // What the world calls: the hooks stay protected to every assembly alike.
    internal void Start() => OnStart();
    /// <summary>Has only these of its class's hooks be called of this one, until it says otherwise: for a script that finds out as it runs which it has a use
    /// for, as one made of nodes does. A hook that is not called costs nothing in a frame. In <see cref="OnStart"/> or later.</summary>
    protected void CallOnly(ScriptHooks hooks)
    {
        hooks &= ScriptType.Hooks;
        if (Hooks == hooks) return;
        Hooks = hooks;
        Owner?.HooksChanged(this);
    }

    /// <summary>Has <see cref="OnStart"/> be called once more, before its other hooks of the next frame: for one that had nothing to begin with when it was put
    /// on its entity, as one whose file had a mistake that is mended now.</summary>
    protected void CallStartAgain() => Owner?.StartAgain(this);

    internal void FixedUpdate(float delta) => OnFixedUpdate(delta);
    internal void Update(float delta) => OnUpdate(delta);
    internal void Stop() => OnStop();
    internal void RunReloaded() => OnReloaded();
    internal void HearInput(InputEvent input) => OnInput(input);
    internal void HearUnhandledInput(InputEvent input) => OnUnhandledInput(input);
}

/// <summary>Scripts on an entity, and those of a whole world.</summary>
public static class EntityScripts
{
    extension(Entity entity)
    {
        /// <summary>Puts <paramref name="script"/> on the entity, after the scripts already in its world.</summary>
        public TScript AddScript<TScript>(TScript script) where TScript : Script =>
            entity.World.ModuleOrAdd<Scripts>().Add(entity, script);

        /// <summary>Puts a new <typeparamref name="TScript"/>, its fields at their defaults, on the entity.</summary>
        public TScript AddScript<TScript>() where TScript : Script, new() => entity.AddScript(new TScript());

        /// <summary>Puts a new script of <paramref name="type"/> on the entity: what a tool that lists the types does.</summary>
        public Script AddScript(ScriptType type) => entity.AddScript(type.Create());

        /// <summary>The entity's first script of <typeparamref name="TScript"/>'s type, or null.</summary>
        public TScript? GetScript<TScript>() where TScript : Script =>
            !entity.IsNone && entity.World.TryGetModule<Scripts>(out var scripts) ? scripts.Find<TScript>(entity) : null;

        /// <summary>The entity's first script of the type that a scene calls <paramref name="type"/>, or null: for what knows it by that name alone.</summary>
        public Script? GetScript(string type) =>
            !entity.IsNone && entity.World.TryGetModule<Scripts>(out var scripts) ? scripts.Find(entity, type) : null;

        /// <summary>Every script on the entity, in the order they were added.</summary>
        public IReadOnlyList<Script> Scripts =>
            !entity.IsNone && entity.World.TryGetModule<Scripts>(out var scripts) ? scripts.On(entity) : [];
    }

    extension(GameWorld world)
    {
        /// <summary>The world's first script of <typeparamref name="TScript"/>'s type, or null: the one door keeper, the one
        /// clock. It looks at every script, so keep what it gives rather than asking each frame.
        /// <code>
        /// protected override void OnStart() => _clock = World.FindScript&lt;Clock&gt;();
        /// </code></summary>
        public TScript? FindScript<TScript>() where TScript : Script =>
            world.TryGetModule<Scripts>(out var scripts) ? scripts.First<TScript>() : null;

        /// <summary>Every script of <typeparamref name="TScript"/>'s type in the world as it is now, in the order they were
        /// added, those of entities switched off among them.
        /// <code>
        /// foreach (var lamp in World.AllScripts&lt;Lamp&gt;()) lamp.GoOut();
        /// </code></summary>
        public IReadOnlyList<TScript> AllScripts<TScript>() where TScript : Script =>
            world.TryGetModule<Scripts>(out var scripts) ? scripts.All<TScript>() : [];
    }
}
