// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Time;

/// <summary>Which clock a <see cref="Timer"/> counts by.</summary>
public enum TimerClock : byte
{
    /// <summary>Each fixed step: the same on every machine, for what plays the game.</summary>
    Fixed,
    /// <summary>Each frame.</summary>
    Update,
}

/// <summary>A countdown on an entity that sends it a <see cref="Timer.Timeout"/> when it runs out: once, or again every
/// <see cref="WaitTime"/>. Heard before the game's systems of its clock's phase, so what it starts happens in the step
/// it ran out in.
/// <code>
/// var ball = world.Spawn(new Timer { WaitTime = 1.2f, OneShot = true, Autostart = true, Clock = TimerClock.Fixed });
/// ball.Connect((Entity entity, in Timer.Timeout _) => Serve(entity));
/// </code></summary>
[Component(Name = "Timer", SnakeCaseFields = true)]
[ScriptApi, GraphNode("Timer", "Time", Icon = "clock", Words = "alarm countdown delay")]
public struct Timer
{
    public float WaitTime = 1;
    /// <summary>Stops at its first timeout.</summary>
    public bool OneShot;
    /// <summary>Starts by itself when it is first counted.</summary>
    public bool Autostart;
    /// <summary>Keeps its time and says nothing.</summary>
    public bool Paused;
    public TimerClock Clock = TimerClock.Update;
    [Result] public float TimeLeft;
    /// <summary>Whether it has been counted, so <see cref="Autostart"/> starts it once.</summary>
    [Browsable(false)] public bool Counted;

    public Timer() { }

    /// <summary>Starts it again from the top: from <paramref name="seconds"/>, which becomes its wait, or from its wait
    /// when nought or less.</summary>
    [GraphNode("Start the timer", Words = "begin countdown restart")]
    public void Start(float seconds = -1)
    {
        if (seconds > 0) WaitTime = seconds;
        TimeLeft = Math.Max(WaitTime, 0);
    }

    [GraphNode("Stop the timer", Words = "end countdown cancel")]
    public void Stop() => TimeLeft = 0;

    [GraphNode("Has the timer stopped", Words = "over done running")]
    public readonly bool IsStopped => TimeLeft <= 0;

    /// <summary>A <see cref="Timer"/> ran out.</summary>
    [GraphNode("The timer runs out", "Time", Icon = "alarmClock", Words = "timeout finished over", IsCommon = true)]
    [Message] public readonly record struct Timeout;
}

/// <summary>What counts the timers of one clock: the world's own, first in its phase.</summary>
public abstract class TimerCounting(TimerClock clock) : GameSystem
{
    private readonly List<EntityId> _fired = [];

    protected override void Update()
    {
        var delta = Time.Delta;
        if (delta <= 0) return;
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<Timer>())
        {
            var timers = chunk.Column<Timer>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < timers.Length; row++)
            {
                ref var timer = ref timers[row];
                if (timer.Clock != clock || !running.Has(entities[row])) continue;
                if (!timer.Counted)
                {
                    timer.Counted = true;
                    if (timer.Autostart) timer.Start();
                }
                if (timer.Paused || timer.IsStopped) continue;
                timer.TimeLeft -= delta;
                if (timer.TimeLeft > 0) continue;
                timer.TimeLeft = timer.OneShot ? 0 : Math.Max(timer.TimeLeft + timer.WaitTime, 0);
                _fired.Add(entities[row]);
            }
        }
        foreach (var entity in _fired) World.Messages.Send(entity, new Timer.Timeout());
        _fired.Clear();
    }
}

/// <summary>Counts the timers of <see cref="TimerClock.Fixed"/> at the start of each fixed step.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class FixedTimers() : TimerCounting(TimerClock.Fixed);

/// <summary>Counts the timers of <see cref="TimerClock.Update"/> before the game's frame.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class FrameTimers() : TimerCounting(TimerClock.Update);
