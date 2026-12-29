// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Core.Time;

/// <summary>How long frames are: the frame's delta, the fixed steps it makes room for, the time scale. Read the
/// clock once a frame with <see cref="Tick"/>.</summary>
public sealed class FrameTime : IScriptCurrent<FrameTime>
{
    static FrameTime IScriptCurrent<FrameTime>.Current => ApiCall.Current<GameWorld>().Time;

    public const float DefaultFixedDelta = 1f / 60f;
    /// <summary>The longest a frame may claim to have been: a stall slows the world for a moment instead of moving
    /// everything through the walls.</summary>
    public const float DefaultMaxDelta = 0.25f;
    /// <summary>The most fixed steps one frame runs; past it the backlog is dropped, so a slow machine runs slow
    /// instead of never catching up.</summary>
    public const int DefaultMaxFixedSteps = 8;

    private readonly float? _fixedFrameSeconds;
    private long _lastTimestamp;
    private bool _restarting, _stepOnce;
    private int _countedFrames;
    private float _countedSeconds;

    /// <summary>A clock read from the system's monotonic timer, or every frame exactly
    /// <paramref name="fixedFrameSeconds"/> long, as tests and captures want.</summary>
    public FrameTime(float? fixedFrameSeconds = null) => _fixedFrameSeconds = fixedFrameSeconds;

    /// <summary>The seconds the running phase covers: one fixed step inside <see cref="Phase.Fixed"/>, the last frame
    /// everywhere else, scaled by <see cref="Scale"/> and clamped by <see cref="MaxDelta"/>.</summary>
    [ScriptApi, GraphNode("Seconds since the last frame", "Time", Icon = "clock", Words = "delta time step", IsCommon = true)] public float Delta { get; internal set; }
    /// <summary><see cref="Delta"/> before <see cref="Scale"/>: what a pause menu animates on.</summary>
    [ScriptApi, GraphNode("Seconds since the last frame, however fast time goes", "Time", Icon = "clock", Words = "unscaled delta pause menu real")] public float UnscaledDelta { get; private set; }
    /// <summary>Seconds since the first frame, scaled. Double: a float stops telling a sixtieth of a second apart
    /// after about a day.</summary>
    [ScriptApi, GraphNode("Seconds since the game began", "Time", Icon = "clock", Words = "elapsed total now", IsCommon = true)] public double Elapsed { get; private set; }
    [ScriptApi, GraphNode("Number of the frame", "Time", Icon = "film", Words = "count")] public ulong Frame { get; private set; }
    /// <summary>Over the last whole second; zero until one has gone by.</summary>
    [ScriptApi, GraphNode("Frames each second", "Time", Icon = "gauge", Words = "fps speed rate")] public float FramesPerSecond { get; private set; }
    /// <summary>0.5 is slow motion, 0 is paused. Scales the fixed steps too.</summary>
    [ScriptApi, GraphNode("How fast time goes", "Time", Icon = "gauge", Words = "time scale slow motion pause freeze", IsCommon = true)] public float Scale { get; set; } = 1;
    /// <summary>How fast the clock itself runs, for a tool that watches the game slowly or quickly: beside <see cref="Scale"/>, which stays as the game
    /// set it, and over <see cref="UnscaledDelta"/> too, so a pause menu slows down with the rest.</summary>
    public float ToolSpeed { get; set; } = 1;
    public float FixedDelta { get; set; } = DefaultFixedDelta;
    public float MaxDelta { get; set; } = DefaultMaxDelta;
    public int MaxFixedSteps { get; set; } = DefaultMaxFixedSteps;
    /// <summary>Time not yet spent on a whole fixed step.</summary>
    public float Accumulator { get; private set; }

    /// <summary>Where the frame sits between two fixed steps, from 0 to 1: what interpolation blends by.</summary>
    [ScriptApi, GraphNode("How far it is to the next step", "Time", Icon = "clock", Words = "alpha interpolation fixed")] public float Alpha => Math.Clamp(Accumulator / FixedDelta, 0, 1);

    /// <summary>The next frame is exactly one fixed step, even paused: an editor's Step button.</summary>
    public void StepOnce() => _stepOnce = true;

    /// <summary>The next frame measures nothing from the clock: the time the program was away is not a frame.</summary>
    public void Restart() => _restarting = true;

    /// <summary>Read the clock and work out this frame's length.</summary>
    public void Tick()
    {
        var restarting = _restarting;
        _restarting = false;
        float rawSeconds;
        if (_fixedFrameSeconds is { } fixedSeconds) rawSeconds = fixedSeconds;
        else
        {
            var now = Stopwatch.GetTimestamp();
            rawSeconds = Frame == 0 || restarting ? 0 : (float)Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
            _lastTimestamp = now;
        }
        var (scale, speed) = (Scale, ToolSpeed);
        if (_stepOnce)
        {
            _stepOnce = false;
            rawSeconds = FixedDelta;
            (scale, speed) = (1, 1);
        }
        UnscaledDelta = MathF.Min(rawSeconds, MaxDelta) * speed;
        Delta = UnscaledDelta * scale;
        Elapsed += Delta;
        Frame++;
        Accumulator += Delta;
        _countedFrames++;
        _countedSeconds += rawSeconds;
        if (_countedSeconds >= 1)
        {
            FramesPerSecond = _countedFrames / _countedSeconds;
            _countedFrames = 0;
            _countedSeconds = 0;
        }
    }

    /// <summary>A frame of exactly this length, whatever the clock says, that owes no fixed steps: a still world's.</summary>
    internal void Pass(float seconds)
    {
        UnscaledDelta = Delta = seconds;
        Elapsed += seconds;
        Frame++;
    }

    /// <summary>Takes one whole fixed step out of the accumulator, if there is one.</summary>
    public bool TakeFixedStep()
    {
        if (Accumulator < FixedDelta) return false;
        Accumulator -= FixedDelta;
        return true;
    }

    /// <summary>Throws away a backlog too big to work through: see <see cref="MaxFixedSteps"/>.</summary>
    public void DropBacklog() => Accumulator = MathF.Min(Accumulator, FixedDelta * MaxFixedSteps);
}
