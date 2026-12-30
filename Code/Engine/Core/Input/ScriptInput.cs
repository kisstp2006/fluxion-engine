// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using Fluxion.Core.Scripting;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Which kind of <see cref="InputEvent"/> a <see cref="ScriptInput"/> is.</summary>
public enum InputKind : byte
{
    Key, MouseButton, MouseMotion, Wheel, Touch, TouchMotion, Tap, LongPress, Swipe, Pinch, Pan, Rotate, PadButton, PadAxis,
}

/// <summary>
/// An <see cref="InputEvent"/> as a script of another language, a graph's above all, is given it: one record with the
/// values of every kind, those its kind has not nought. C# scripts take the event itself.
/// </summary>
public struct ScriptInput
{
    public InputKind Kind;
    /// <summary>A key's, where it sits on a US keyboard.</summary>
    public Key Key;
    public MouseButton Button;
    public GamepadButton PadButton;
    public GamepadAxis Axis;
    /// <summary>A key, a button or a finger going down; false as it comes up.</summary>
    public bool Pressed;
    /// <summary>A key held long enough that the system repeats it.</summary>
    public bool Echo;
    public Mods Mods;
    /// <summary>Where the pointer or the fingers are, in the game area's pixels.</summary>
    public Vector2 Position;
    /// <summary>How far the pointer, a finger or two fingers moved; the wheel's notches; a swipe's speed.</summary>
    public Vector2 Relative;
    /// <summary>A controller's slot, from 0.</summary>
    public int Pad;
    public uint Finger;
    /// <summary>An axis's place, a finger's pressure, a click's or a tap's count, a pinch's factor or a turn's
    /// radians.</summary>
    public float Value;

    /// <summary>Whether it is this key going down: once for each press, and not while the key is held. Whether a key was just pressed is true for the
    /// whole frame instead, and so for everything else that the player does in it.</summary>
    [ScriptApi, Pure, GraphNode("Event is a key press", "Input", Icon = "keyboard", Words = "hit down pressed", IsCommon = true)]
    public static bool IsPress(ScriptInput input, Key key) => input is { Kind: InputKind.Key, Pressed: true, Echo: false } && input.Key == key;

    /// <summary>Whether it is this button of the mouse going down: once for each click.</summary>
    [ScriptApi, Pure, GraphNode("Event is a click", "Input", Icon = "target", Words = "mouse button press shoot", IsCommon = true)]
    public static bool IsClick(ScriptInput input, MouseButton button = MouseButton.Left) => input is { Kind: InputKind.MouseButton, Pressed: true } && input.Button == button;

    /// <summary>What <paramref name="input"/> says, as a record.</summary>
    public static ScriptInput Of(InputEvent input) => input switch
    {
        KeyEvent key => new() { Kind = InputKind.Key, Key = key.Key, Pressed = key.Pressed, Echo = key.Echo, Mods = key.Mods },
        MouseButtonEvent click => new()
        {
            Kind = InputKind.MouseButton, Button = click.Button, Pressed = click.Pressed, Position = click.Position, Mods = click.Mods,
            Value = click.DoubleClick ? 2 : 1,
        },
        MouseMotionEvent motion => new() { Kind = InputKind.MouseMotion, Position = motion.Position, Relative = motion.Relative, Mods = motion.Mods },
        WheelEvent wheel => new() { Kind = InputKind.Wheel, Position = wheel.Position, Relative = wheel.Notches, Mods = wheel.Mods },
        TouchEvent touch => new()
        {
            Kind = InputKind.Touch, Position = touch.Position, Finger = touch.Finger, Pressed = touch.Pressed && !touch.Canceled, Value = touch.Pressure,
        },
        TouchMotionEvent moved => new()
        {
            Kind = InputKind.TouchMotion, Position = moved.Position, Finger = moved.Finger, Relative = moved.Relative, Value = moved.Pressure,
        },
        TapEvent tap => new() { Kind = InputKind.Tap, Position = tap.Position, Finger = tap.Finger, Value = tap.TapCount },
        LongPressEvent held => new() { Kind = InputKind.LongPress, Position = held.Position, Finger = held.Finger },
        SwipeEvent swipe => new() { Kind = InputKind.Swipe, Position = swipe.Position, Finger = swipe.Finger, Relative = swipe.Velocity },
        PinchEvent pinch => new() { Kind = InputKind.Pinch, Position = pinch.Position, Value = pinch.Factor },
        PanEvent pan => new() { Kind = InputKind.Pan, Position = pan.Position, Relative = pan.Relative },
        RotateEvent turn => new() { Kind = InputKind.Rotate, Position = turn.Position, Value = turn.Angle },
        PadButtonEvent button => new() { Kind = InputKind.PadButton, PadButton = button.Button, Pad = button.Pad, Pressed = button.Pressed },
        PadAxisEvent axis => new() { Kind = InputKind.PadAxis, Axis = axis.Axis, Pad = axis.Pad, Value = axis.Value },
        _ => default,
    };
}
