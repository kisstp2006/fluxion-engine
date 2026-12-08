// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Ecs;

namespace Fluxion.Core;

/// <summary>A world: its entities, the modules that work on them, the systems that run each frame, its messages and
/// its time. <see cref="Step"/> runs one frame: <see cref="Phase.Startup"/> before the first, then input, the fixed
/// steps the time makes room for, update, late and the interface; <see cref="Dispose"/> runs
/// <see cref="Phase.Shutdown"/> and lets the modules go.</summary>
public sealed class GameWorld : IDisposable
{
    private readonly List<WorldModule> _modules = [];
    private bool _started, _disposed;

    public GameWorld(FrameTime? time = null)
    {
        Time = time ?? new FrameTime();
    }

    /// <summary>The entities and their components.</summary>
    public World Entities { get; } = new();
    public Schedule Schedule { get; } = new();
    public Messages Messages { get; } = new();
    public FrameTime Time { get; }
    /// <summary>Paused, only the systems that ask to run paused do; time still passes for them.</summary>
    public bool Paused { get; set; }

    /// <summary>Whether <see cref="Step"/> is inside the fixed steps.</summary>
    public bool InFixedStep { get; private set; }

    public void AddSystem(Phase phase, string name, SystemFunction run, SystemOptions options = default) =>
        Schedule.Add(phase, name, run, options);

    /// <summary>Adds a module, which adds its systems; at most one of each type.</summary>
    public TModule AddModule<TModule>(TModule module) where TModule : WorldModule
    {
        if (TryGetModule<TModule>(out _)) throw new InvalidOperationException($"the world has a {typeof(TModule).Name} already");
        _modules.Add(module);
        module.Join(this);
        return module;
    }

    public bool TryGetModule<TModule>(out TModule module) where TModule : WorldModule
    {
        foreach (var joined in _modules)
            if (joined is TModule found)
            {
                module = found;
                return true;
            }
        module = null!;
        return false;
    }

    public TModule Module<TModule>() where TModule : WorldModule =>
        TryGetModule<TModule>(out var module) ? module : throw new KeyNotFoundException($"the world has no {typeof(TModule).Name}");

    /// <summary>Sends <paramref name="message"/> to <paramref name="target"/>: see <see cref="Core.Messages"/>.</summary>
    public void Send<TMessage>(Entity target, in TMessage message) where TMessage : struct => Messages.Send(target, message);

    /// <summary>One frame.</summary>
    public void Step()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_started)
        {
            _started = true;
            Schedule.Run(Phase.Startup, this);
        }
        Schedule.BeginFrame();
        Time.Tick();
        Schedule.Run(Phase.Input, this);
        FixedSteps();
        Schedule.Run(Phase.Update, this);
        Schedule.Run(Phase.Late, this);
        Schedule.Run(Phase.Ui, this);
    }

    /// <summary>As many fixed steps as the time makes room for, each with the step as its delta.</summary>
    private void FixedSteps()
    {
        Time.DropBacklog();
        var frameDelta = Time.Delta;
        Time.Delta = Time.FixedDelta;
        InFixedStep = true;
        try
        {
            while (Time.TakeFixedStep()) Schedule.Run(Phase.Fixed, this);
        }
        finally
        {
            InFixedStep = false;
            Time.Delta = frameDelta;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            if (_started) Schedule.Run(Phase.Shutdown, this);
        }
        finally
        {
            _disposed = true;
            for (var index = _modules.Count - 1; index >= 0; index--) _modules[index].Dispose();
            _modules.Clear();
            Entities.Dispose();
        }
    }
}
