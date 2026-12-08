// SPDX-License-Identifier: BSD-3-Clause
using System.Diagnostics;

namespace Fluxion.Core;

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

/// <summary>Where in its phase a system runs, before the order its <see cref="SystemOptions.After"/> and
/// <see cref="SystemOptions.Before"/> ask for: the engine's own work comes before and after the game's.</summary>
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

/// <summary>A system: a plain function of the world; its state lives in the world.</summary>
public delegate void SystemFunction(GameWorld world);

public readonly record struct SystemOptions
{
    public SystemBand Band { get; init; }
    public PauseBehavior Pause { get; init; }
    /// <summary>The systems of the same phase this one runs after, by name.</summary>
    public string[]? After { get; init; }
    /// <summary>The systems of the same phase this one runs before, by name.</summary>
    public string[]? Before { get; init; }
    /// <summary>Asked each time the system would run.</summary>
    public Func<GameWorld, bool>? RunIf { get; init; }
}

/// <summary>A system that threw, and where.</summary>
public sealed class SystemFailedException(Phase phase, string system, Exception inner)
    : Exception($"the '{system}' system in phase {phase} failed: {inner.Message}", inner)
{
    public Phase Phase { get; } = phase;
    public string System { get; } = system;
}

/// <summary>Which systems run in each phase, in order. Within a phase the order is the band, then what
/// <see cref="SystemOptions.After"/> and <see cref="SystemOptions.Before"/> ask, then the order they were added in.
/// After each system the world's messages are delivered, so what one system sets off is heard before the next.</summary>
public sealed class Schedule
{
    private static readonly int PhaseCount = Enum.GetValues<Phase>().Length;

    private sealed class Entry(string name, SystemFunction run, SystemOptions options, int added)
    {
        public readonly string Name = name;
        public readonly SystemFunction Run = run;
        public readonly SystemOptions Options = options;
        public readonly int Added = added;
        public long TicksThisFrame, TicksLastFrame;
    }

    private readonly List<Entry>[] _added = new List<Entry>[PhaseCount];
    private readonly Entry[][] _ordered = new Entry[PhaseCount][];
    private readonly bool[] _stale = new bool[PhaseCount];
    private int _addedCount;

    public Schedule()
    {
        for (var phase = 0; phase < PhaseCount; phase++)
        {
            _added[phase] = [];
            _ordered[phase] = [];
        }
    }

    /// <summary>Whether each system's time is measured: see <see cref="TimeOf"/>.</summary>
    public bool MeasureSystems { get; set; }

    public void Add(Phase phase, string name, SystemFunction run, SystemOptions options = default)
    {
        if (_added[(int)phase].Exists(entry => entry.Name == name))
            throw new ArgumentException($"a system named '{name}' is in phase {phase} already", nameof(name));
        _added[(int)phase].Add(new Entry(name, run, options, _addedCount++));
        _stale[(int)phase] = true;
    }

    public bool Remove(Phase phase, string name)
    {
        var removed = _added[(int)phase].RemoveAll(entry => entry.Name == name) > 0;
        _stale[(int)phase] |= removed;
        return removed;
    }

    /// <summary>The systems of a phase by name, in the order they run.</summary>
    public IEnumerable<string> SystemsIn(Phase phase) => Ordered(phase).Select(entry => entry.Name);

    /// <summary>What a system took last frame, if <see cref="MeasureSystems"/> is on.</summary>
    public TimeSpan TimeOf(Phase phase, string name) =>
        Ordered(phase).FirstOrDefault(entry => entry.Name == name) is { } found ? Stopwatch.GetElapsedTime(0, found.TicksLastFrame) : TimeSpan.Zero;

    internal void BeginFrame()
    {
        foreach (var entries in _ordered)
            foreach (var entry in entries)
            {
                entry.TicksLastFrame = entry.TicksThisFrame;
                entry.TicksThisFrame = 0;
            }
    }

    internal void Run(Phase phase, GameWorld world)
    {
        var lifetimePhase = phase is Phase.Startup or Phase.Shutdown;
        foreach (var entry in Ordered(phase))
        {
            if (!lifetimePhase && !MayRunPaused(entry.Options.Pause, world.Paused)) continue;
            if (entry.Options.RunIf is { } runIf && !runIf(world)) continue;
            var started = MeasureSystems ? Stopwatch.GetTimestamp() : 0;
            try
            {
                entry.Run(world);
                world.Messages.Deliver(world);
            }
            catch (Exception failure) when (failure is not SystemFailedException)
            {
                world.Messages.Clear();
                throw new SystemFailedException(phase, entry.Name, failure);
            }
            if (MeasureSystems) entry.TicksThisFrame += Stopwatch.GetTimestamp() - started;
        }
    }

    private static bool MayRunPaused(PauseBehavior behavior, bool paused) => behavior switch
    {
        PauseBehavior.Pausable => !paused,
        PauseBehavior.WhenPaused => paused,
        _ => true,
    };

    private Entry[] Ordered(Phase phase)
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
    private static Entry[] Sort(Phase phase, List<Entry> entries)
    {
        var written = entries.OrderBy(entry => entry.Options.Band).ThenBy(entry => entry.Added).ToList();
        var byName = entries.ToDictionary(entry => entry.Name);
        var mustFollow = entries.ToDictionary(entry => entry, _ => new List<Entry>());
        foreach (var entry in entries)
        {
            foreach (var name in entry.Options.After ?? [])
                if (byName.TryGetValue(name, out var earlier)) mustFollow[entry].Add(earlier);
            foreach (var name in entry.Options.Before ?? [])
                if (byName.TryGetValue(name, out var later)) mustFollow[later].Add(entry);
        }
        foreach (var later in entries)
            foreach (var earlier in entries)
                if (earlier.Options.Band < later.Options.Band) mustFollow[later].Add(earlier);

        var order = new List<Entry>(entries.Count);
        var visiting = new HashSet<Entry>();
        var placed = new HashSet<Entry>();
        void Place(Entry entry)
        {
            if (placed.Contains(entry)) return;
            if (!visiting.Add(entry))
                throw new InvalidOperationException($"the systems of phase {phase} wait on each other in a circle: {string.Join(", ", visiting.Select(waiting => waiting.Name))}");
            foreach (var earlier in mustFollow[entry].OrderBy(written.IndexOf)) Place(earlier);
            visiting.Remove(entry);
            placed.Add(entry);
            order.Add(entry);
        }
        foreach (var entry in written) Place(entry);
        return [.. order];
    }
}
