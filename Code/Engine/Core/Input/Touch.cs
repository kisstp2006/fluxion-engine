// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>The fingers on a touch screen this frame, in the order they touched, and the gestures they make.
/// <code>
/// foreach (ref readonly var finger in Input.Touch.Points)
///     if (finger.Pressed) Spark(finger.Position);
/// </code></summary>
public sealed class Touch : IScriptCurrent<Touch>
{
    /// <summary>The most fingers followed at once.</summary>
    public const int MaxFingers = 16;
    /// <summary>The finger the left mouse button is, when <see cref="FromMouse"/> says it is one.</summary>
    public const uint MouseAsFinger = uint.MaxValue;

    private readonly InputManager _input;
    private readonly TouchPoint[] _fingers = new TouchPoint[MaxFingers];
    private readonly Gestures _gestures = new();
    private int _count;

    internal Touch(InputManager input) => _input = input;

    /// <summary>This frame's fingers in the order they touched: those down, and those lifted this frame.</summary>
    public ReadOnlySpan<TouchPoint> Points => _fingers.AsSpan(0, _count);

    [ScriptApi, GraphNode("Fingers of this frame", "Input", Icon = "hand", Words = "touch screen count")]
    public int Count => _count;

    /// <summary>The <paramref name="index"/>th of this frame's <see cref="Points"/>.</summary>
    public ref readonly TouchPoint this[int index] => ref Points[index];

    static Touch IScriptCurrent<Touch>.Current => ApiCall.Current<GameWorld>().Input.Touch;

    /// <summary>The finger at <paramref name="index"/> of <see cref="Points"/>, or none past the last.</summary>
    [ScriptApi, Pure, GraphNode("Finger by its place", "Input", Icon = "hand", Words = "touch point screen")]
    public TouchPoint PointAt(int index) => (uint)index < (uint)_count ? _fingers[index] : default;

    /// <summary>The finger numbered <paramref name="finger"/> this frame, or none.</summary>
    [ScriptApi, Pure, GraphNode("Finger by its number", "Input", Icon = "hand", Words = "touch screen")]
    public TouchPoint Finger(uint finger) => TryGet(finger, out var touch) ? touch : default;

    public bool TryGet(uint finger, out TouchPoint touch)
    {
        foreach (ref readonly var held in Points)
            if (held.Finger == finger)
            {
                touch = held;
                return true;
            }
        touch = default;
        return false;
    }

    [ScriptApi, GraphNode("Fingers on the screen", "Input", Icon = "hand", Words = "touch count down", IsCommon = true)]
    public int FingersDown
    {
        get
        {
            var count = 0;
            foreach (ref readonly var held in Points)
                if (held.IsDown) count++;
            return count;
        }
    }

    /// <summary>What two fingers did this frame.</summary>
    [ScriptApi, GraphNode("What two fingers did", "Input", Icon = "hand", Words = "pinch zoom turn touch gesture")]
    public TwoFingers TwoFingers => _gestures.TwoFingers;

    /// <summary>A screen a finger has touched.</summary>
    [ScriptApi, GraphNode("Is there a touch screen", "Input", Icon = "phonePortrait", Words = "finger phone tablet")]
    public bool HasTouchscreen { get; private set; }

    /// <summary>Whether the left mouse button is a finger as well (<see cref="MouseAsFinger"/>): to try a game made for
    /// a touch screen with a mouse.</summary>
    public bool FromMouse { get; set; }

    /// <summary>Whether a wheel turned with Ctrl is a pinch as well: what a precision touchpad's pinch is.</summary>
    public bool PinchFromCtrlWheel { get; set; } = true;

    /// <summary>What makes a tap, a long press, a double tap, a swipe and a wheel's pinch: the project's <see cref="TouchSettings"/>, where each
    /// is told, until the game says otherwise, as for a player whose hand needs longer.
    /// <code>
    /// Input.Touch.LongPressDelay = 1;
    /// </code></summary>
    public float TapSlop { get; set; }
    public float LongPressDelay { get; set; }
    public float DoubleTapDelay { get; set; }
    public float DoubleTapSlop { get; set; }
    public float SwipeDistance { get; set; }
    public float SwipeSpeed { get; set; }
    public float PinchPerNotch { get; set; }
    public float WheelPinchPause { get; set; }

    /// <summary>How many of the game area's pixels a density-independent pixel (a 160th of an inch) is, so a gesture is
    /// the same size under a finger on any screen. Set by the application.</summary>
    public float DensityPixel { get; set; } = 1;

    /// <summary>A finger the screen reported, at <paramref name="at"/> in the game area's pixels.</summary>
    internal void Apply(uint finger, Vector2 at, TouchPhase phase, float pressure)
    {
        HasTouchscreen = true;
        Touched(finger, at, phase, pressure);
    }

    /// <summary>A finger touched, moved or was lifted, at <paramref name="at"/> in the game area's pixels.</summary>
    internal void Touched(uint finger, Vector2 at, TouchPhase phase, float pressure)
    {
        switch (phase)
        {
            case TouchPhase.Down:
            {
                if (LiveFinger(finger) >= 0 || _count == MaxFingers) return;
                // The platform's rule for the finger that is the mouse: the one that touches when no other is down.
                var isMouse = finger != MouseAsFinger && FingersDown == 0;
                _fingers[_count++] = new TouchPoint
                {
                    Finger = finger, Position = at, Start = at, Pressure = pressure, Pressed = true, IsMouse = isMouse,
                };
                _input.PushPointer(new PointerEvent { Kind = PointerEventKind.Touch, Finger = finger, Pressed = true, Position = at, Pressure = pressure });
                break;
            }
            case TouchPhase.Move:
            {
                var index = LiveFinger(finger);
                if (index < 0) return;
                ref var held = ref _fingers[index];
                var moved = at - held.Position;
                held.Position = at;
                held.Relative += moved;
                held.Pressure = pressure;
                _input.PushTouchMotion(finger, at, moved, pressure);
                break;
            }
            default:
            {
                var index = LiveFinger(finger);
                if (index < 0) return;
                ref var held = ref _fingers[index];
                held.Position = at;
                held.Released = true;
                held.Canceled = phase == TouchPhase.Cancel;
                _input.PushPointer(new PointerEvent { Kind = PointerEventKind.Touch, Finger = finger, Canceled = held.Canceled, Position = at, Pressure = pressure });
                break;
            }
        }
    }

    /// <summary>The fingers lifted last frame go, and the rest start the frame still.</summary>
    internal void BeginFrame()
    {
        var stillDown = 0;
        for (var index = 0; index < _count; index++)
        {
            if (_fingers[index].Released) continue;
            ref var kept = ref _fingers[stillDown++];
            kept = _fingers[index];
            kept.Pressed = false;
            kept.Relative = Vector2.Zero;
        }
        _count = stillDown;
    }

    /// <summary>Every finger down is lifted, cancelled: what losing the focus does.</summary>
    internal void CancelAll()
    {
        for (var index = 0; index < _count; index++)
        {
            if (_fingers[index].Released) continue;
            _fingers[index].Released = true;
            _fingers[index].Canceled = true;
        }
    }

    /// <summary>What the fingers made this frame, on the unscaled delta.</summary>
    internal void Track(float unscaledDelta) => _gestures.Follow(_input, unscaledDelta);

    /// <summary>A wheel turned with Ctrl, as a pinch at the pointer.</summary>
    internal void WheelPinch(float notches) => _gestures.WheelPinch(_input, notches);

    /// <summary>A finger down now, by its number, or -1.</summary>
    private int LiveFinger(uint finger)
    {
        for (var index = 0; index < _count; index++)
            if (_fingers[index].Finger == finger && _fingers[index].IsDown) return index;
        return -1;
    }
}
