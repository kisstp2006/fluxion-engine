// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;

namespace Fluxion.Core.World;

/// <summary>The parts of a frame, in order. A system runs in one.</summary>
public enum Phase
{
    /// <summary>Once, before the first frame: spawn the world.</summary>
    Startup,
    /// <summary>After the events are in: turn keys into intent.</summary>
    Input,
    /// <summary>Zero or more times a frame, at a constant delta: forces, steering, physics.</summary>
    Fixed,
    /// <summary>Once, at whatever the frame took: everything else.</summary>
    Update,
    /// <summary>After <see cref="Update"/>, before anything is drawn: cameras follow here.</summary>
    Late,
    /// <summary>Last before drawing: the interface is declared.</summary>
    Ui,
    /// <summary>Once, after the last frame.</summary>
    Shutdown,
}

/// <summary>Where in its phase a system runs, before the order its <see cref="RunAfterAttribute"/> and
/// <see cref="RunBeforeAttribute"/> ask for: the engine's own work comes before and after the game's.</summary>
public enum SystemBand { EngineFirst = -1, Game = 0, EngineLast = 1 }

/// <summary>Whether a system runs while the world is paused. Asked of the frame's phases, not of
/// <see cref="Phase.Startup"/> or <see cref="Phase.Shutdown"/>.</summary>
public enum PauseBehavior
{
    /// <summary>Not while paused: every system, unless it says otherwise.</summary>
    Pausable,
    /// <summary>Only while paused: a pause menu's.</summary>
    WhenPaused,
    /// <summary>Paused or not: the key that pauses.</summary>
    Always,
}

/// <summary>A system that threw, and where.</summary>
public sealed class SystemFailedException(Phase phase, GameSystem system, Exception inner)
    : Exception($"the {system.GetType().Name} system in phase {phase} failed: {inner.Message}", inner)
{
    public Phase Phase { get; } = phase;
    public GameSystem System { get; } = system;
}

/// <summary>Which systems run in each phase, in order. Within a phase the order is the band, then what
/// <see cref="RunAfterAttribute"/> and <see cref="RunBeforeAttribute"/> ask, then the order they were added in.
/// After each system the world's messages are delivered, so what one system sets off is heard before the next.</summary>
public sealed class Schedule
{
    private static readonly int PhaseCount = Enum.GetValues<Phase>().Length;

    private readonly List<GameSystem>[] _added = new List<GameSystem>[PhaseCount];
    private readonly GameSystem[][] _ordered = new GameSystem[PhaseCount][];
    private readonly bool[] _stale = new bool[PhaseCount];

    public Schedule()
    {
        for (var phase = 0; phase < PhaseCount; phase++)
        {
            _added[phase] = [];
            _ordered[phase] = [];
        }
    }

    /// <summary>Whether each system's time is measured: see <see cref="GameSystem.TimeLastFrame"/>.</summary>
    public bool MeasureSystems { get; set; }

    /// <summary>The systems of a phase, in the order they run.</summary>
    public IReadOnlyList<GameSystem> SystemsIn(Phase phase) => Array.AsReadOnly(Ordered(phase));

    /// <summary>Whether a system of exactly <paramref name="type"/> is in the schedule, in any phase.</summary>
    public bool Holds(Type type)
    {
        foreach (var phase in Enum.GetValues<Phase>())
            foreach (var system in Ordered(phase))
                if (system.GetType() == type) return true;
        return false;
    }

    internal void Add(GameSystem system)
    {
        var phase = (int)system.Description.Phase;
        _added[phase].Add(system);
        _stale[phase] = true;
    }

    /// <summary>Each system of a reload's older code made again in the newer, in the phase and order the newer code
    /// gives it; one whose type the newer code no longer has leaves.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal void Swap(Scripting.CodeReload reload)
    {
        var moved = new List<GameSystem>();
        for (var phase = 0; phase < PhaseCount; phase++)
        {
            var systems = _added[phase];
            for (var index = systems.Count - 1; index >= 0; index--)
            {
                var system = systems[index];
                if (!reload.IsPrevious(system.GetType())) continue;
                systems.RemoveAt(index);
                if (reload.Remake(system) is GameSystem made) moved.Add(made);
                else reload.Lose($"System {system.GetType().Name} does not exist in the new code and was removed.");
            }
            _stale[phase] = true;
        }
        foreach (var system in moved)
        {
            system.Description = SystemDescriptions.Of(system.GetType());
            system.Pause = system.Description.Pause;
            _added[(int)system.Description.Phase].Add(system);
        }
    }

    internal bool Remove(GameSystem system)
    {
        var phase = (int)system.Description.Phase;
        var removed = _added[phase].Remove(system);
        _stale[phase] |= removed;
        return removed;
    }

    internal void BeginFrame()
    {
        foreach (var systems in _ordered)
            foreach (var system in systems)
            {
                system.TicksLastFrame = system.TicksThisFrame;
                system.TicksThisFrame = 0;
            }
    }

    /// <param name="still">Only the systems that run in a still world, paused or not.</param>
    internal void Run(Phase phase, GameWorld world, bool still = false)
    {
        var lifetimePhase = phase is Phase.Startup or Phase.Shutdown;
        foreach (var system in Ordered(phase))
        {
            if (!system.Enabled) continue;
            if (still ? !system.Description.RunsStill : !lifetimePhase && !MayRunPaused(system.Pause, world.Paused)) continue;
            var started = MeasureSystems ? Stopwatch.GetTimestamp() : 0;
            using var part = FrameParts.Of(system);
            try
            {
                system.Run();
                world.Messages.Deliver(world);
            }
            catch (Exception failure) when (failure is not SystemFailedException)
            {
                world.Messages.Clear();
                throw new SystemFailedException(phase, system, failure);
            }
            if (MeasureSystems) system.TicksThisFrame += Stopwatch.GetTimestamp() - started;
            if (still) WorkInTurns.MayPause();
        }
    }

    private static bool MayRunPaused(PauseBehavior behavior, bool paused) => behavior switch
    {
        PauseBehavior.Pausable => !paused,
        PauseBehavior.WhenPaused => paused,
        _ => true,
    };

    private GameSystem[] Ordered(Phase phase)
    {
        if (_stale[(int)phase])
        {
            _ordered[(int)phase] = Sort(phase, _added[(int)phase]);
            _stale[(int)phase] = false;
        }
        return _ordered[(int)phase];
    }

    /// <summary>The phase's systems with every one after what it must follow, and otherwise as they were added, the
    /// band first: a schedule with no constraints runs as it was written.</summary>
    private static GameSystem[] Sort(Phase phase, List<GameSystem> systems)
    {
        var written = systems.OrderBy(system => system.Description.Band).ThenBy(system => system.Added).ToList();
        var mustFollow = systems.ToDictionary(system => system, _ => new List<GameSystem>());
        foreach (var system in systems)
            foreach (var other in systems)
            {
                if (other == system) continue;
                if (IsOneOf(other, system.Description.After)) mustFollow[system].Add(other);
                if (IsOneOf(other, system.Description.Before)) mustFollow[other].Add(system);
                if (other.Description.Band < system.Description.Band) mustFollow[system].Add(other);
            }

        var order = new List<GameSystem>(systems.Count);
        var visiting = new HashSet<GameSystem>();
        var placed = new HashSet<GameSystem>();
        void Place(GameSystem system)
        {
            if (placed.Contains(system)) return;
            if (!visiting.Add(system))
                throw new InvalidOperationException($"the systems of phase {phase} wait on each other in a circle: {string.Join(", ", visiting.Select(waiting => waiting.GetType().Name))}");
            foreach (var earlier in mustFollow[system].OrderBy(written.IndexOf)) Place(earlier);
            visiting.Remove(system);
            placed.Add(system);
            order.Add(system);
        }
        foreach (var system in written) Place(system);
        return [.. order];
    }

    private static bool IsOneOf(GameSystem system, Type[] types)
    {
        foreach (var type in types)
            if (type.IsInstanceOfType(system)) return true;
        return false;
    }
}
