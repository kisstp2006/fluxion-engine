// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Diagnostics;
using Fluxion.Core.Input;
using Fluxion.Core.Time;

namespace Fluxion.Core.World;

/// <summary>Work a world does each frame on many entities at once: movement, physics, a camera that follows. Its phase
/// and its order are attributes, written down at compile time by Fluxion.Core.Generators, and a world runs it once in
/// its phase each frame.
/// <code>
/// [RunIn(Phase.Fixed), RunAfter(typeof(Steering))]
/// public sealed class Movement : GameSystem
/// {
///     protected override void Update()
///     {
///         foreach (var chunk in World.Entities.Query&lt;Position, Velocity&gt;()) { ... }
///     }
/// }
///
/// world.AddSystem(new Movement());
/// </code></summary>
public abstract class GameSystem
{
    internal SystemDescription Description = null!;
    /// <summary><see cref="Description"/>'s, kept here for the loop that asks it of every system every frame.</summary>
    internal PauseBehavior Pause;
    /// <summary>Its place among every system the world was given, for the order nothing else decides.</summary>
    internal int Added;
    internal long TicksThisFrame, TicksLastFrame;

    /// <summary>The world it was added to.</summary>
    public GameWorld World { get; private set; } = null!;

    /// <summary>The world's time: the frame's delta, or the fixed step's inside <see cref="Phase.Fixed"/>.</summary>
    protected FrameTime Time => World.Time;

    /// <summary>What the player does, which the world's systems read.</summary>
    protected InputManager Input => World.Input;

    /// <summary>Whether it runs; switched off it stays in its place.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>What it took last frame, while <see cref="Schedule.MeasureSystems"/> is on.</summary>
    public TimeSpan TimeLastFrame => Stopwatch.GetElapsedTime(0, TicksLastFrame);

    /// <summary>Once a frame, in its phase.</summary>
    protected abstract void Update();

    /// <summary>It is in its world now: set up what needs the world, a message handler or a query's ids.</summary>
    protected virtual void OnAdded() { }

    /// <summary>Its code was reloaded: it was made again in the newer code with its fields kept, before the next
    /// frame, and <c>OnAdded</c> does not run again.</summary>
    protected virtual void OnReloaded() { }

    internal void RunReloaded() => OnReloaded();

    internal void Join(GameWorld world, int added)
    {
        if (World is not null) throw new InvalidOperationException($"{GetType().Name} is in a world already");
        Description = SystemDescriptions.Of(GetType());
        Pause = Description.Pause;
        Added = added;
        World = world;
        OnAdded();
    }

    internal void Leave() => World = null!;

    /// <summary>What the schedule calls: <see cref="Update"/> stays protected to every assembly alike.</summary>
    internal void Run() => Update();
}

/// <summary>The phase a system runs in, and where in it: its band, and whether it runs while the world is paused.
/// Without it a system runs in <see cref="Phase.Update"/>, with the game's, while the world is not paused.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RunInAttribute(Phase phase) : Attribute
{
    public Phase Phase { get; } = phase;
    public SystemBand Band { get; init; }
    public PauseBehavior Pause { get; init; }
}

/// <summary>The systems of the same phase this one runs after: those of these types, and of types made from them.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class RunAfterAttribute(params Type[] systems) : Attribute
{
    public IReadOnlyList<Type> Systems { get; } = systems;
}

/// <summary>The systems of the same phase this one runs before.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class RunBeforeAttribute(params Type[] systems) : Attribute
{
    public IReadOnlyList<Type> Systems { get; } = systems;
}

/// <summary>A system that only makes what is drawn out of what the components say (a shape's mesh, a skeleton's bones), so
/// it also runs in a world that is looked at and not played: see <see cref="GameWorld.Look"/>. It must not change what a
/// scene saves in a way that would build up from one look to the next.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RunsStillAttribute : Attribute;

/// <summary>A system that moves components' fields along animations: what plays by itself in a component (a sprite's
/// frames) runs before every such system, so that what an animation says of it holds.
/// <code>
/// [RunBefore(typeof(AnimatingSystem))]
/// </code></summary>
public abstract class AnimatingSystem : GameSystem;

/// <summary>The system that runs the scripts' frame, <see cref="Scripting.Script.Update"/>. What scripts are to find done, and may change after it, runs before it.
/// <code>
/// [RunBefore(typeof(ScriptFrameSystem))]
/// </code></summary>
public abstract class ScriptFrameSystem : GameSystem;

/// <summary>Where a system runs, as its attributes say, and whether it runs in a still world (<see cref="RunsStillAttribute"/>).</summary>
public sealed record SystemDescription(Phase Phase, SystemBand Band, PauseBehavior Pause, Type[] After, Type[] Before, bool RunsStill = false);

/// <summary>Every system type's description, handed over by the module initializers Fluxion.Core.Generators writes:
/// nothing is looked up by reflection, so it runs compiled ahead of time.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SystemDescriptions
{
    private static readonly Dictionary<Type, SystemDescription> Described = [];
    private static readonly Lock Guard = new();

    /// <summary>A system type's description; a generic one's is under its definition, <c>typeof(Some&lt;&gt;)</c>.</summary>
    public static void Add(Type system, SystemDescription description)
    {
        lock (Guard) Described[system] = description;
        Scripting.LoadedCode.WhenUnloaded(system.Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
            foreach (var system in Described.Keys.Where(system => system.Assembly == assembly).ToList()) Described.Remove(system);
    }

    internal static SystemDescription Of(Type system)
    {
        lock (Guard)
        {
            if (Described.TryGetValue(system, out var found)) return found;
            if (system.IsGenericType && Described.TryGetValue(system.GetGenericTypeDefinition(), out found)) return found;
        }
        throw new InvalidOperationException(
            $"{system} has no description: Fluxion.Core.Generators writes every system's phase and order at compile time, so reference it as an analyzer");
    }
}
