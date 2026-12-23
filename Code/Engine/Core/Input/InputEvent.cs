// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>One thing the player did this frame, as an object of its own kind, asked which by a pattern:
/// <code>
/// protected override void OnInput(InputEvent input)
/// {
///     if (input is KeyEvent { Key: Key.Space, Pressed: true, Echo: false }) Jump();
///     else if (input is MouseButtonEvent { Button: MouseButton.Left, Pressed: true } click) Shoot(click.Position);
/// }
/// </code>
/// The frame's are <see cref="InputManager.Events"/>. The objects are the input's own and are filled again next frame,
/// so nothing is allocated for them: keep what is needed of one, not the event.</summary>
public abstract class InputEvent
{
    /// <summary>Taken: the scripts after the one that took it, and every <c>OnUnhandledInput</c>, do not hear it.</summary>
    public bool Handled { get; set; }
}

/// <summary>A key going down, coming up, or held long enough to repeat.</summary>
public sealed class KeyEvent : InputEvent
{
    internal KeyData Data;

    /// <summary>The key where it sits on a US keyboard, whatever the player's layout calls it: a game's WASD.</summary>
    public Key Key => Data.Key;
    /// <summary>The key the player's layout names it: what "press E" means.</summary>
    public Key VirtualKey => Data.VirtualKey;
    /// <summary>Going down, or a repeat; false as it comes up.</summary>
    public bool Pressed => Data.Action != KeyAction.Release;
    /// <summary>Held long enough that the system repeats it.</summary>
    public bool Echo => Data.Action == KeyAction.Repeat;
    public Mods Mods => Data.Mods;
}

/// <summary>What the pointer or the fingers did: one of <see cref="InputManager.PointerEvents"/>, by its kind.</summary>
public abstract class PointerInputEvent : InputEvent
{
    internal PointerEvent Data;

    /// <summary>All of it, as <see cref="InputManager.PointerEvents"/> holds it.</summary>
    public ref readonly PointerEvent Pointer => ref Data;
    /// <summary>Where, in the game area's pixels; halfway between the fingers for two fingers' gestures.</summary>
    public Vector2 Position => Data.Position;
}

/// <summary>A mouse button pressed or let go.</summary>
public sealed class MouseButtonEvent : PointerInputEvent
{
    public MouseButton Button => Data.Button;
    /// <summary>Going down; false as it comes up.</summary>
    public bool Pressed => Data.Pressed;
    /// <summary>The second press of a double click, by the system's own rule.</summary>
    public bool DoubleClick => Data.DoubleClick;
    /// <summary>What is held after it.</summary>
    public MouseButtons Buttons => Data.Buttons;
    public Mods Mods => Data.Mods;
}

/// <summary>The pointer moved: one a frame, with the frame's moving added up.</summary>
public sealed class MouseMotionEvent : PointerInputEvent
{
    public Vector2 Relative => Data.Relative;
    public MouseButtons Buttons => Data.Buttons;
    public Mods Mods => Data.Mods;
}

/// <summary>The wheel turned, by notches, up and right positive.</summary>
public sealed class WheelEvent : PointerInputEvent
{
    public Vector2 Notches => Data.Relative;
    public Mods Mods => Data.Mods;
}

/// <summary>A finger touched or was lifted.</summary>
public sealed class TouchEvent : PointerInputEvent
{
    public uint Finger => Data.Finger;
    /// <summary>Touching; false as it is lifted.</summary>
    public bool Pressed => Data.Pressed;
    /// <summary>Lifted by the system rather than the player: whatever the finger was doing should not happen.</summary>
    public bool Canceled => Data.Canceled;
    public float Pressure => Data.Pressure;
}

/// <summary>A finger moved: one a frame for each finger, with its moving added up.</summary>
public sealed class TouchMotionEvent : PointerInputEvent
{
    public uint Finger => Data.Finger;
    public Vector2 Relative => Data.Relative;
    public float Pressure => Data.Pressure;
}

/// <summary>A finger touched and was lifted soon, near where it touched.</summary>
public sealed class TapEvent : PointerInputEvent
{
    public uint Finger => Data.Finger;
    /// <summary>1 for a tap, 2 for a double tap, and on.</summary>
    public int TapCount => Data.TapCount;
}

/// <summary>A finger held still long enough: said once, while it is still down.</summary>
public sealed class LongPressEvent : PointerInputEvent
{
    public uint Finger => Data.Finger;
}

/// <summary>A finger flicked across the screen.</summary>
public sealed class SwipeEvent : PointerInputEvent
{
    public uint Finger => Data.Finger;
    /// <summary>Where the finger touched.</summary>
    public Vector2 Start => Data.Start;
    /// <summary>How fast it was going, in pixels a second.</summary>
    public Vector2 Velocity => Data.Velocity;
    public SwipeDirection Direction => Data.SwipeDirection;
}

/// <summary>Two fingers spread apart or drew together, or the wheel turned with Ctrl.</summary>
public sealed class PinchEvent : PointerInputEvent
{
    /// <summary>How much farther apart than at the last one: what a zoom is multiplied by.</summary>
    public float Factor => Data.Factor;
    /// <summary>How much farther apart than when the pinch began.</summary>
    public float Scale => Data.Scale;
}

/// <summary>Two fingers moved across the screen together.</summary>
public sealed class PanEvent : PointerInputEvent
{
    public Vector2 Relative => Data.Relative;
}

/// <summary>Two fingers turned about each other.</summary>
public sealed class RotateEvent : PointerInputEvent
{
    /// <summary>Radians turned since the last one, clockwise on the screen positive.</summary>
    public float Angle => Data.Angle;
}

/// <summary>A controller's button pressed or let go.</summary>
public sealed class PadButtonEvent : InputEvent
{
    public GamepadButton Button { get; internal set; }
    /// <summary>Which controller: its slot, from 0.</summary>
    public int Pad { get; internal set; }
    /// <summary>Going down; false as it comes up.</summary>
    public bool Pressed { get; internal set; }
}

/// <summary>A controller's stick or trigger moved: one a frame for each that did, with where it is now.</summary>
public sealed class PadAxisEvent : InputEvent
{
    public GamepadAxis Axis { get; internal set; }
    /// <summary>Which controller: its slot, from 0.</summary>
    public int Pad { get; internal set; }
    /// <summary>From -1 to 1 for a stick, left and up negative; from 0 to 1 for a trigger. No dead zone.</summary>
    public float Value { get; internal set; }
}

/// <summary>A controller's button or axis that changed this frame, as <see cref="Gamepads"/> read it.</summary>
internal readonly record struct PadChange(byte Pad, bool IsAxis, byte Which, bool Pressed, float Value);

/// <summary>The event objects, made once each and filled again every frame: the frame's keys, then the pointer's and
/// the fingers', then the controllers', in the order a script's <c>input</c> lists them.</summary>
internal sealed class InputEventPool
{
    /// <summary>The objects of one kind, taken in order and all given back at once.</summary>
    private sealed class Pool<TEvent> where TEvent : InputEvent, new()
    {
        private TEvent[] _made = [];
        private int _taken;

        public void GiveBack() => _taken = 0;

        public TEvent Take()
        {
            if (_taken == _made.Length) Array.Resize(ref _made, Math.Max(_taken * 2, 4));
            var taken = _made[_taken++] ??= new TEvent();
            taken.Handled = false;
            return taken;
        }
    }

    private readonly Pool<KeyEvent> _keys = new();
    private readonly Pool<MouseButtonEvent> _mouseButtons = new();
    private readonly Pool<MouseMotionEvent> _mouseMotions = new();
    private readonly Pool<WheelEvent> _wheels = new();
    private readonly Pool<TouchEvent> _touches = new();
    private readonly Pool<TouchMotionEvent> _touchMotions = new();
    private readonly Pool<TapEvent> _taps = new();
    private readonly Pool<LongPressEvent> _longPresses = new();
    private readonly Pool<SwipeEvent> _swipes = new();
    private readonly Pool<PinchEvent> _pinches = new();
    private readonly Pool<PanEvent> _pans = new();
    private readonly Pool<RotateEvent> _rotations = new();
    private readonly Pool<PadButtonEvent> _padButtons = new();
    private readonly Pool<PadAxisEvent> _padAxes = new();
    private InputEvent[] _events = [];
    private int _count;

    /// <summary>What the last <see cref="Fill"/> made.</summary>
    public ReadOnlySpan<InputEvent> Current => _events.AsSpan(0, _count);

    public ReadOnlySpan<InputEvent> Fill(ReadOnlySpan<KeyData> keys, ReadOnlySpan<PointerEvent> pointer, ReadOnlySpan<PadChange> pads)
    {
        _keys.GiveBack();
        _mouseButtons.GiveBack();
        _mouseMotions.GiveBack();
        _wheels.GiveBack();
        _touches.GiveBack();
        _touchMotions.GiveBack();
        _taps.GiveBack();
        _longPresses.GiveBack();
        _swipes.GiveBack();
        _pinches.GiveBack();
        _pans.GiveBack();
        _rotations.GiveBack();
        _padButtons.GiveBack();
        _padAxes.GiveBack();
        _count = 0;
        var total = keys.Length + pointer.Length + pads.Length;
        if (total > _events.Length) Array.Resize(ref _events, Math.Max(total, _events.Length * 2));
        foreach (ref readonly var key in keys)
        {
            var made = _keys.Take();
            made.Data = key;
            _events[_count++] = made;
        }
        foreach (ref readonly var happened in pointer)
        {
            PointerInputEvent made = happened.Kind switch
            {
                PointerEventKind.MouseButton => _mouseButtons.Take(),
                PointerEventKind.MouseMotion => _mouseMotions.Take(),
                PointerEventKind.Wheel => _wheels.Take(),
                PointerEventKind.Touch => _touches.Take(),
                PointerEventKind.TouchMotion => _touchMotions.Take(),
                PointerEventKind.Tap => _taps.Take(),
                PointerEventKind.LongPress => _longPresses.Take(),
                PointerEventKind.Swipe => _swipes.Take(),
                PointerEventKind.Pinch => _pinches.Take(),
                PointerEventKind.Pan => _pans.Take(),
                _ => _rotations.Take(),
            };
            made.Data = happened;
            _events[_count++] = made;
        }
        foreach (ref readonly var change in pads)
        {
            if (change.IsAxis)
            {
                var axis = _padAxes.Take();
                axis.Axis = (GamepadAxis)change.Which;
                axis.Pad = change.Pad;
                axis.Value = change.Value;
                _events[_count++] = axis;
            }
            else
            {
                var button = _padButtons.Take();
                button.Button = (GamepadButton)change.Which;
                button.Pad = change.Pad;
                button.Pressed = change.Pressed;
                _events[_count++] = button;
            }
        }
        return Current;
    }
}
