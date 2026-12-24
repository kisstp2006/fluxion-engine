// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Waiting for the player's next key, mouse button, controller button or push of a stick or a trigger, for a menu
/// that says "press a key". Begun by <see cref="InputManager.Listen"/>, and asked each frame:
/// <code>
/// _listening = Input.Listen(seconds: 5);
/// // each frame:
/// if (_listening is { Finished: true })
/// {
///     if (_listening.Binding is { } pressed) Input.Actions.Player.Replace(jump, jump.Bindings[0], pressed);
///     _listening = null;
/// }
/// </code>
/// No action goes down while it waits, nor by what was pressed until that is let go: the menu does not move, and the
/// new key does not make the player jump.</summary>
public sealed class InputListening
{
    /// <summary>How far a stick or a trigger goes to be the answer.</summary>
    private const float PushedThreshold = 0.6f;
    /// <summary>The longest the actions wait for a stick that was the answer to be let go: one that never comes to rest does
    /// not hold them for good.</summary>
    private const float LongestLettingGo = 1;

    private readonly InputManager _input;
    private readonly InputBinding _cancel;
    private readonly InputDevice? _only;
    private readonly int _startFrame;
    /// <summary>Which ways of which axes were pushed all the time, a bit each: they answer once they came back.</summary>
    private readonly uint[] _pushed = new uint[Gamepads.MaxCount];
    private float _secondsLeft, _lettingGo = LongestLettingGo;
    /// <summary>What ended it, until it is let go.</summary>
    private InputBinding? _held;
    /// <summary>The key by what the player's layout calls it, beside <see cref="Binding"/>'s, which is its place.</summary>
    private Key _letter;

    internal InputListening(InputManager input, float seconds, InputBinding cancel, InputDevice? only, int startFrame)
    {
        _input = input;
        _secondsLeft = seconds;
        _cancel = cancel;
        _only = only;
        _startFrame = startFrame;
        for (var slot = 0; slot < _pushed.Length; slot++) _pushed[slot] = PushedNow(slot);
    }

    /// <summary>Whether it waits no longer: something was pressed, or it was cancelled, or the time ran out.</summary>
    public bool Finished { get; private set; }

    /// <summary>What the player pressed: a key by its place, so that it stays there on another layout, and a controller's
    /// input for whichever controller. Null while it waits, and once cancelled or out of time.</summary>
    public InputBinding? Binding { get; private set; }

    /// <summary>The time left, for a menu that counts down.</summary>
    public float SecondsLeft => Finished ? 0 : _secondsLeft;

    /// <summary>The actions that what was pressed sets off already: for "Space is Jump's. Take it?"</summary>
    public IEnumerable<InputAction> UsedBy
    {
        get
        {
            foreach (var action in _input.Actions)
                foreach (var binding in action.Bindings)
                    if (IsPressed(binding))
                    {
                        yield return action;
                        break;
                    }
        }
    }

    private bool IsPressed(InputBinding binding)
    {
        if (Binding is not { } pressed || binding.Kind != pressed.Kind) return false;
        return binding.Kind switch
        {
            InputBindingKind.Key => binding.Key == (binding.Physical ? pressed.Key : _letter),
            InputBindingKind.MouseButton => binding.MouseButton == pressed.MouseButton,
            InputBindingKind.PadButton => binding.PadButton == pressed.PadButton && SameController(binding.Pad, pressed.Pad),
            _ => binding.PadAxis == pressed.PadAxis && binding.Direction == pressed.Direction && SameController(binding.Pad, pressed.Pad),
        };
    }

    // A slot's controller is one the player may well have pressed.
    private static bool SameController(int first, int second) =>
        first == second || first == InputBinding.AnyPad || second == InputBinding.AnyPad;

    /// <summary>Waits no longer, as though the player had cancelled.</summary>
    public void Cancel() => Finished = true;

    /// <summary>Whether it still keeps the actions still.</summary>
    internal bool HoldsActions => !Finished || _held is not null;

    /// <summary>Counts the time, by the player's clock.</summary>
    internal void Track(float unscaledDelta)
    {
        if (Finished)
        {
            _lettingGo -= unscaledDelta;
            return;
        }
        _secondsLeft -= unscaledDelta;
        if (_secondsLeft <= 0) Finished = true;
    }

    /// <summary>Looks at what the frame brought; not at that of the frame it was begun in, which began it.</summary>
    internal void Look(int frame)
    {
        if (Finished)
        {
            if (_held is { } held && (!IsHeld(held) || held.Kind == InputBindingKind.PadAxis && _lettingGo <= 0)) _held = null;
            return;
        }
        if (frame == _startFrame || Pressed() is not { } pressed) return;
        Finished = true;
        _held = pressed;
        if (pressed != _cancel && pressed.WithPad(_cancel.Pad) != _cancel) Binding = pressed;
    }

    private InputBinding? Pressed()
    {
        foreach (ref readonly var key in _input.Keyboard.Events)
        {
            if (key.Action != KeyAction.Press || !KeyBits.TryIndex(key.Key, out _)) continue;
            var binding = InputBinding.OfKey(key.Key);
            if (_only == InputDevice.Pad && binding != _cancel) continue;
            _letter = key.VirtualKey;
            return binding;
        }
        for (var button = 0; button < Mouse.ButtonCount && _only != InputDevice.Pad; button++)
            if (_input.Mouse.PressedThisFrame((MouseButton)button)) return InputBinding.OfMouseButton((MouseButton)button);
        for (var slot = 0; slot < _pushed.Length; slot++)
            if (PressedOn(slot) is { } pressed && (_only != InputDevice.Keyboard || pressed.WithPad(_cancel.Pad) == _cancel)) return pressed;
        return null;
    }

    private InputBinding? PressedOn(int slot)
    {
        var pad = _input.Gamepads.IsHeadset(slot) ? InputBinding.HeadsetPad : InputBinding.AnyPad;
        var buttons = _input.Gamepads.PressedThisFrame(slot);
        if (buttons != 0) return InputBinding.OfPadButton((GamepadButton)System.Numerics.BitOperations.TrailingZeroCount(buttons), pad);
        var pushed = PushedNow(slot);
        var fresh = pushed & ~_pushed[slot];
        _pushed[slot] &= pushed;
        if (fresh == 0) return null;
        var way = System.Numerics.BitOperations.TrailingZeroCount(fresh);
        return InputBinding.OfPadAxis((GamepadAxis)(way / 2), (AxisDirection)(way % 2), pad);
    }

    /// <summary>Which ways of the axes of a slot are pushed now, two bits an axis.</summary>
    private uint PushedNow(int slot)
    {
        uint pushed = 0;
        for (var way = 0; way < Gamepads.AxisCount * 2; way++)
            if (_input.Gamepads.Pushed(slot, (GamepadAxis)(way / 2), (AxisDirection)(way % 2)) >= PushedThreshold) pushed |= 1u << way;
        return pushed;
    }

    private bool IsHeld(InputBinding binding) => binding.Kind switch
    {
        InputBindingKind.Key => _input.Keyboard.IsDown(binding.Key),
        InputBindingKind.MouseButton => _input.Mouse.IsDown(binding.MouseButton),
        InputBindingKind.PadButton => _input.Gamepads.Any.IsDown(binding.PadButton),
        _ => _input.Gamepads.Pushed(InputBinding.AnyPad, binding.PadAxis, binding.Direction) > _input.Gamepads.StickDeadzone,
    };
}
