// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>The mouse this frame: where the pointer is in the game area and how it moves, the wheel, and the buttons
/// with their edges by the input's <see cref="InputManager.Clock"/>.
/// <code>
/// if (Input.Mouse.JustPressed(MouseButton.Left)) Shoot(Input.Mouse.Position);
/// </code></summary>
[ScriptApi, GraphNode("", "Input", Icon = "target")]
public sealed class Mouse : IScriptCurrent<Mouse>
{
    static Mouse IScriptCurrent<Mouse>.Current => ApiCall.Current<GameWorld>().Input.Mouse;

    /// <summary>The pointer's velocity is worked out over at least this many seconds.</summary>
    public const float VelocityWindow = 0.1f;
    /// <summary>Still for this many seconds, the pointer's velocity is nought.</summary>
    private const float VelocityForgetSeconds = 3f;
    internal const int ButtonCount = (int)MouseButton.Button8 + 1;

    private readonly InputManager _input;
    private uint _down, _pressed, _released, _double, _fixedPressed, _fixedReleased;
    private Vector2 _moved;
    private float _elapsed, _still;

    internal Mouse(InputManager input) => _input = input;

    /// <summary>In the game area's pixels from its top left.</summary>
    [GraphNode("Place of the mouse", Words = "cursor pointer position screen", IsCommon = true)]
    public Vector2 Position { get; private set; }
    /// <summary>How far the pointer moved this frame.</summary>
    [GraphNode("How far the mouse moved", Words = "delta look around", IsCommon = true)]
    public Vector2 Delta { get; private set; }
    /// <summary>In pixels a second, over at least <see cref="VelocityWindow"/>.</summary>
    [GraphNode("How fast the mouse moves", Words = "velocity speed")]
    public Vector2 Velocity { get; private set; }
    [GraphNode("Is the mouse in the window", Words = "inside cursor")]
    public bool Inside { get; internal set; } = true;
    /// <summary>Locks the pointer to the game's window and hides it, for a game that looks round with the mouse: the
    /// position stays where it was and only the delta moves. While another program has the keyboard, or the game is held
    /// still, the pointer is free.</summary>
    [GraphNode("Is the mouse locked", Icon = "lock", Words = "capture hide cursor first person")]
    public bool Locked { get; set; }
    /// <summary>How far the wheel turned this frame, in notches; positive y is away from the player.</summary>
    [GraphNode("How far the wheel turned", Words = "scroll zoom")]
    public Vector2 Wheel { get; private set; }
    /// <summary>Whether a finger's mouse is heard: the pointer it moves and the left button it holds.</summary>
    public bool FromTouch { get; set; } = true;

    [GraphNode("Mouse buttons that are held", Words = "pressed")]
    public MouseButtons Held => (MouseButtons)_down;

    [Pure, GraphNode("Is a mouse button held down", Words = "pressed click hold", IsCommon = true)]
    public bool IsDown(MouseButton button) => (_down & ButtonBit(button)) != 0;
    [Pure, GraphNode("Was a mouse button just pressed", Words = "click shoot", IsCommon = true)]
    public bool JustPressed(MouseButton button) => ((_input.Clock == InputClock.Fixed ? _fixedPressed : _pressed) & ButtonBit(button)) != 0;
    [Pure, GraphNode("Was a mouse button just let go", Words = "released up")]
    public bool JustReleased(MouseButton button) => ((_input.Clock == InputClock.Fixed ? _fixedReleased : _released) & ButtonBit(button)) != 0;
    /// <summary>Whether its press this frame was the second of a double click, by the system's rule.</summary>
    [Pure, GraphNode("Was it a double click", Words = "twice")]
    public bool DoubleClicked(MouseButton button) => (_double & ButtonBit(button)) != 0;

    /// <summary>How far down a button binding is, nought or one; <paramref name="tapped"/> is set when it went down
    /// this frame.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Read(in CompiledBinding binding, ref bool tapped)
    {
        tapped |= (_pressed & (uint)binding.Source) != 0;
        return (_down & (uint)binding.Source) != 0 ? 1 : 0;
    }

    internal void ApplyButton(in ButtonData button)
    {
        if (button.FromTouch && !FromTouch) return;
        _input.Keyboard.Mods = button.Mods;
        // A locked pointer has no position to report.
        if (!Locked) Position = _input.ToArea(button.X, button.Y);
        var bit = ButtonBit(button.Button);
        if (bit == 0) return;
        if (button.Action != KeyAction.Repeat)
        {
            _input.ActionsChanged();
            _input.EdgesAdded();
        }
        if (button.Action == KeyAction.Press)
        {
            _down |= bit;
            _pressed |= bit;
            _fixedPressed |= bit;
            if (button.DoubleClick) _double |= bit;
            _input.LastDevice = InputDevice.Keyboard;
        }
        else if (button.Action == KeyAction.Release)
        {
            _down &= ~bit;
            _released |= bit;
            _fixedReleased |= bit;
        }
        if (button.Action == KeyAction.Repeat) return;
        _input.PushPointer(new PointerEvent
        {
            Kind = PointerEventKind.MouseButton, Button = button.Button, Pressed = button.Action == KeyAction.Press,
            DoubleClick = button.DoubleClick, Position = Position, Buttons = Held, Mods = button.Mods,
        });
        if (_input.Touch.FromMouse && !button.FromTouch && button.Button == MouseButton.Left && !Locked)
            _input.Touch.Touched(Touch.MouseAsFinger, Position, button.Action == KeyAction.Press ? TouchPhase.Down : TouchPhase.Up, 1);
    }

    internal void ApplyScroll(in ScrollData scroll)
    {
        _input.Keyboard.Mods = scroll.Mods;
        var notches = new Vector2((float)scroll.X, (float)scroll.Y);
        if (notches == Vector2.Zero) return;
        Wheel += notches;
        _input.PushPointer(new PointerEvent
        {
            Kind = PointerEventKind.Wheel, Relative = notches, Position = Position, Buttons = Held, Mods = scroll.Mods,
        });
        if ((scroll.Mods & Mods.Control) != 0 && notches.Y != 0 && _input.Touch.PinchFromCtrlWheel) _input.Touch.WheelPinch(notches.Y);
    }

    internal void ApplyCursor(in CursorData cursor)
    {
        if (cursor.FromTouch && !FromTouch) return;
        var moved = new Vector2((float)cursor.Dx, (float)cursor.Dy) * _input.AreaRatio;
        if (Locked)
        {
            // Movement only, and only while the window has the keyboard: in the background the mouse is another
            // program's.
            if (_input.Focused)
            {
                Delta += moved;
                _input.PushMouseMotion(moved);
            }
            return;
        }
        Position = _input.ToArea(cursor.X, cursor.Y);
        Delta += moved;
        _input.PushMouseMotion(moved);
        if (_input.Touch.FromMouse && !cursor.FromTouch && IsDown(MouseButton.Left)) _input.Touch.Touched(Touch.MouseAsFinger, Position, TouchPhase.Move, 1);
    }

    /// <summary>Keeps the position right through movement another took, such as a tool window: no delta, no event.</summary>
    internal void Follow(in CursorData cursor)
    {
        if (!Locked && (!cursor.FromTouch || FromTouch)) Position = _input.ToArea(cursor.X, cursor.Y);
    }

    internal void BeginFrame()
    {
        Delta = Vector2.Zero;
        Wheel = Vector2.Zero;
    }

    /// <summary>Takes this frame's wheel from the game: what the interface scrolled with is not the game's too.</summary>
    public void TakeWheel() => Wheel = Vector2.Zero;

    /// <summary>Whether it went down this frame, whichever clock is asked by.</summary>
    internal bool PressedThisFrame(MouseButton button) => (_pressed & ButtonBit(button)) != 0;

    internal void ForgetFrameEdges() => _pressed = _released = _double = 0;

    internal void ForgetFixedEdges() => _fixedPressed = _fixedReleased = 0;

    /// <summary>Every button held lets go, with its edge.</summary>
    internal void ReleaseAll()
    {
        _released |= _down;
        _fixedReleased |= _down;
        _down = 0;
    }

    /// <summary>Works out the pointer's velocity, with the unscaled delta: the pointer is the player's hand, not the
    /// game's clock.</summary>
    internal void Track(float unscaledDelta)
    {
        _moved += Delta;
        _elapsed += unscaledDelta;
        _still = Delta == Vector2.Zero ? _still + unscaledDelta : 0;
        if (_elapsed >= VelocityWindow)
        {
            Velocity = _moved / _elapsed;
            _moved = Vector2.Zero;
            _elapsed = 0;
        }
        if (_still >= VelocityForgetSeconds) Velocity = Vector2.Zero;
    }

    private static uint ButtonBit(MouseButton button) => (uint)button < ButtonCount ? 1u << (int)button : 0;
}
