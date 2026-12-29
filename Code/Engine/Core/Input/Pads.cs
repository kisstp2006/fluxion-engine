// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Configuration;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

public enum StickSide : byte { Left, Right }

/// <summary>The controllers, a slot each, as the platform last read them.
/// <code>
/// var walk = Input.Pads.Any.LeftStick;
/// if (Input.Pads[0].JustPressed(GamepadButton.A)) Jump();
/// </code></summary>
public sealed class Gamepads : IScriptCurrent<Gamepads>
{
    public const int MaxCount = Context.MaxGamepads;
    private const float MaxDeadzone = 0.99f;
    /// <summary>The dead zones the player chose, in the place of the game's; below nought the player chose none.</summary>
    private const float NotChosen = -1;
    private static readonly FloatCVar PlayersStickDeadzone = new("input.player_stick_deadzone", NotChosen,
        "How far a stick leans before it counts, as the player needs it; below nought it is the game's", CVarFlags.Save, NotChosen, MaxDeadzone);
    private static readonly FloatCVar PlayersTriggerDeadzone = new("input.player_trigger_deadzone", NotChosen,
        "How far a trigger goes before it counts, as the player needs it; below nought it is the game's", CVarFlags.Save, NotChosen, MaxDeadzone);
    internal const int ButtonCount = (int)GamepadButton.DpadLeft + 1;
    internal const int AxisCount = (int)GamepadAxis.RightTrigger + 1;

    private static readonly PadState NoPad;

    private readonly InputManager _input;
    private readonly PadState[] _pads = new PadState[MaxCount];
    /// <summary>Every slot at once, gathered once a frame rather than for every binding that asks: buttons and edges
    /// joined, and each axis the furthest it is pushed the positive way; <see cref="_anyNegative"/> the
    /// negative.</summary>
    private PadState _any;
    private PadAxes _anyNegative;
    private bool _anyStale;

    internal Gamepads(InputManager input) => _input = input;

    /// <summary>How far a stick leans and a trigger goes before they count: the project's <see cref="InputSettings"/> until the game
    /// says otherwise, and the player's own where there is one.</summary>
    public float StickDeadzone { get => PlayersOr(PlayersStickDeadzone, _stickDeadzone); set => _stickDeadzone = value; }
    public float TriggerDeadzone { get => PlayersOr(PlayersTriggerDeadzone, _triggerDeadzone); set => _triggerDeadzone = value; }

    /// <summary>What a menu of settings lets the player choose for a stick that drifts or a trigger that sticks, kept from run to run;
    /// null for the game's. An action whose own dead zone is smaller takes the player's.
    /// <code>
    /// Input.Gamepads.PlayerStickDeadzone = 0.35f;
    /// </code></summary>
    public float? PlayerStickDeadzone { get => ChosenIn(PlayersStickDeadzone); set => Choose(PlayersStickDeadzone, value); }
    public float? PlayerTriggerDeadzone { get => ChosenIn(PlayersTriggerDeadzone); set => Choose(PlayersTriggerDeadzone, value); }

    /// <summary>How far a stick or a trigger goes before the player counts as using the controller.</summary>
    public float DeviceThreshold { get; set; }

    private float _stickDeadzone, _triggerDeadzone;

    private static float PlayersOr(FloatCVar players, float games) => players.Value >= 0 ? players.Value : games;
    private void Choose(FloatCVar players, float? chosen)
    {
        players.Value = chosen ?? NotChosen;
        _input.ActionsChanged();
    }

    private static float? ChosenIn(FloatCVar players) => players.Value >= 0 ? players.Value : null;

    /// <summary>The controller in a slot, from nought.</summary>
    public GamepadView this[int slot] => new(this, slot);

    /// <summary>A headset's two hand controllers, as one controller.</summary>
    public GamepadView Headset => new(this, InputBinding.HeadsetPad);

    /// <summary>Every connected controller at once: a button any of them holds, the stick leaning furthest.</summary>
    public GamepadView Any => new(this, InputBinding.AnyPad);

    static Gamepads IScriptCurrent<Gamepads>.Current => ApiCall.Current<GameWorld>().Input.Gamepads;

    // A controller by its slot, -1 for every connected one at once: what a script of another language asks, which
    // holds no PadView.

    /// <summary>Whether the controller in <paramref name="slot"/> is connected; any, for -1.</summary>
    [ScriptApi, Pure, GraphNode("Is a gamepad there", "Input", Words = "connected controller pad joined")]
    public bool IsConnected(int slot) => View(slot).Connected;

    /// <summary>Whether the controller in <paramref name="slot"/> holds <paramref name="button"/>; any, for -1.</summary>
    [ScriptApi, Pure, GraphNode("Is a gamepad's button held down", "Input", Words = "pressed controller pad", IsCommon = true)]
    public bool IsDown(int slot, GamepadButton button) => View(slot).IsDown(button);

    /// <summary>Whether <paramref name="button"/> went down on the controller in <paramref name="slot"/> by the input's
    /// clock; on any, for -1.</summary>
    [ScriptApi, Pure, GraphNode("Was a gamepad's button just pressed", "Input", Words = "controller pad", IsCommon = true)]
    public bool JustPressed(int slot, GamepadButton button) => View(slot).JustPressed(button);

    /// <summary>Whether <paramref name="button"/> came up on the controller in <paramref name="slot"/> by the input's
    /// clock; on any, for -1.</summary>
    [ScriptApi, Pure, GraphNode("Was a gamepad's button just let go", "Input", Words = "released controller pad")]
    public bool JustReleased(int slot, GamepadButton button) => View(slot).JustReleased(button);

    /// <summary>A stick of the controller in <paramref name="slot"/>, its dead zone taken out, up negative; the one
    /// leaning furthest, for -1.</summary>
    [ScriptApi, Pure, GraphNode("Way of a gamepad's stick", "Input", Icon = "directions", Words = "joystick thumbstick controller move aim", IsCommon = true)]
    public Vector2 Stick(int slot, StickSide side) => View(slot).Stick(side);

    /// <summary>One axis of the controller in <paramref name="slot"/>, its dead zone taken out; a trigger's from nought
    /// to one.</summary>
    [ScriptApi, Pure, GraphNode("How far a gamepad's trigger or stick is pushed", "Input", Icon = "gauge", Words = "axis trigger controller")]
    public float Axis(int slot, GamepadAxis axis) => View(slot).Axis(axis);

    private GamepadView View(int slot) => slot < 0 ? Any : this[slot];

    internal InputClock Clock => _input.Clock;

    /// <summary>Whether a controller holds a button or a stick past its dead zone.</summary>
    internal bool AnythingHeld
    {
        get
        {
            foreach (ref readonly var state in _pads.AsSpan())
            {
                if (!state.Connected) continue;
                if (state.Down != 0) return true;
                for (var axis = 0; axis < AxisCount; axis++)
                    if (MathF.Abs(state.Axes[axis]) > StickDeadzone) return true;
            }
            return false;
        }
    }

    private PadReading _headset;
    private int _headsetSlot = NoSlot;
    private const int NoSlot = int.MinValue;

    /// <summary>What a headset's hand controllers hold, for the next <see cref="Read"/>: they take the first slot no other
    /// controller is in, so a game made for a controller hears them too. Not connected, the slot is let go.</summary>
    public void ReadHeadset(in PadReading held) => _headset = held;

    private int SlotForHeadset(ReadOnlySpan<Gamepad> devices)
    {
        bool Free(ReadOnlySpan<Gamepad> all, int slot) => slot >= all.Length || !all[slot].Connected;
        if (!_headset.Connected) return NoSlot;
        if (_headsetSlot != NoSlot && Free(devices, _headsetSlot)) return _headsetSlot;
        for (var slot = 0; slot < MaxCount; slot++)
            if (Free(devices, slot)) return slot;
        return NoSlot;
    }

    /// <summary>The slot a binding's controller is in now.</summary>
    private int SlotOf(int pad) => pad == InputBinding.HeadsetPad ? _headsetSlot : pad;

    /// <summary>Whether a headset's hand controllers are in <paramref name="slot"/>.</summary>
    internal bool IsHeadset(int slot) => slot == _headsetSlot;

    /// <summary>The buttons that went down this frame on the controller in <paramref name="slot"/>, a bit each.</summary>
    internal ushort PressedThisFrame(int slot) => _pads[slot].Pressed;

    /// <summary>The controllers as the platform last read them. An unplugged one lets go of everything.</summary>
    public void Read(ReadOnlySpan<Gamepad> devices)
    {
        Span<float> axes = stackalloc float[AxisCount];
        _headsetSlot = SlotForHeadset(devices);
        for (var slot = 0; slot < MaxCount; slot++)
        {
            if (slot == _headsetSlot)
            {
                ReadSlot(slot, connected: true, _headset.Down, _headset.Axes);
                continue;
            }
            var connected = slot < devices.Length && devices[slot].Connected;
            // An empty slot that stays empty, most of the sixteen: skipped before anything is cleared or called.
            ref readonly var state = ref _pads[slot];
            if (!connected && !state.Connected && state.Down == 0) continue;
            ushort down = 0;
            axes.Clear();
            if (connected)
            {
                ref readonly var device = ref devices[slot];
                for (var button = 0; button < ButtonCount; button++)
                    if (device.Button((GamepadButton)button)) down |= ButtonBit((GamepadButton)button);
                for (var axis = 0; axis < AxisCount; axis++) axes[axis] = device.Axis((GamepadAxis)axis);
            }
            ReadSlot(slot, connected, down, axes);
        }
    }

    /// <summary>One controller slot: its buttons a bit each by <see cref="GamepadButton"/>, and its axes.</summary>
    internal void ReadSlot(int slot, bool connected, ushort down, ReadOnlySpan<float> axes)
    {
        ref var state = ref _pads[slot];
        // An empty slot that stays empty: nothing to do, the common case for most of them.
        if (!connected && !state.Connected && state.Down == 0) return;
        var pressed = (ushort)(down & ~state.Down);
        var released = (ushort)(state.Down & ~down);
        var changed = pressed != 0 || released != 0 || connected != state.Connected;
        if (pressed != 0) _input.LastDevice = InputDevice.Pad;
        for (var axis = 0; axis < AxisCount; axis++)
        {
            if (axes[axis] == state.Axes[axis]) continue;
            changed = true;
            _input.RecordPad(new PadChange((byte)slot, IsAxis: true, (byte)axis, Pressed: false, axes[axis]));
            if (MathF.Abs(axes[axis]) > DeviceThreshold && MathF.Abs(state.Axes[axis]) <= DeviceThreshold) _input.LastDevice = InputDevice.Pad;
            state.Axes[axis] = axes[axis];
        }
        if (!changed) return;
        _anyStale = true;
        _input.ActionsChanged();
        if (pressed != 0 || released != 0)
        {
            _input.EdgesAdded();
            for (var buttons = (uint)(pressed | released); buttons != 0; buttons &= buttons - 1)
            {
                var button = BitOperations.TrailingZeroCount(buttons);
                _input.RecordPad(new PadChange((byte)slot, IsAxis: false, (byte)button, (pressed & 1 << button) != 0, 0));
            }
        }
        state.Pressed |= pressed;
        state.Released |= released;
        state.FixedPressed |= pressed;
        state.FixedReleased |= released;
        state.Down = down;
        state.Connected = connected;
    }

    internal ReadOnlySpan<PadState> States(int slot)
    {
        slot = SlotOf(slot);
        if (slot == InputBinding.AnyPad) return _pads;
        return (uint)slot < MaxCount ? _pads.AsSpan(slot, 1) : [];
    }

    /// <summary>The joined state of <paramref name="slot"/>: one slot's own, or every slot's for
    /// <see cref="InputBinding.AnyPad"/>. A slot out of range is nothing.</summary>
    internal ref readonly PadState Joined(int slot)
    {
        if (slot == InputBinding.AnyPad)
        {
            if (_anyStale) Gather();
            return ref _any;
        }
        slot = SlotOf(slot);
        if ((uint)slot < MaxCount) return ref _pads[slot];
        return ref NoPad;
    }

    /// <summary>How far an axis of <paramref name="slot"/> is pushed one way, as a positive number.</summary>
    internal float Pushed(int slot, GamepadAxis axis, AxisDirection direction)
    {
        if (slot == InputBinding.AnyPad)
        {
            if (_anyStale) Gather();
            return direction == AxisDirection.Negative ? _anyNegative[(int)axis] : _any.Axes[(int)axis];
        }
        slot = SlotOf(slot);
        if ((uint)slot >= MaxCount || !_pads[slot].Connected) return 0;
        var value = _pads[slot].Axes[(int)axis];
        return MathF.Max(direction == AxisDirection.Negative ? -value : value, 0);
    }

    /// <summary>How far down a controller button binding is, nought or one; <paramref name="tapped"/> is set when it
    /// went down this frame.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float ReadButton(in CompiledBinding binding, ref bool tapped)
    {
        ref readonly var state = ref Joined(binding.Pad);
        tapped |= (state.Pressed & binding.Source) != 0;
        return (state.Down & binding.Source) != 0 ? 1 : 0;
    }

    /// <summary>How far an axis binding is pushed past the action's <paramref name="deadzone"/>, or past the player's own where that is
    /// larger, from nought to one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float ReadAxis(in CompiledBinding binding, float deadzone)
    {
        var axis = (GamepadAxis)binding.Source;
        var players = axis is GamepadAxis.LeftTrigger or GamepadAxis.RightTrigger ? PlayersTriggerDeadzone : PlayersStickDeadzone;
        deadzone = MathF.Max(deadzone, players.Value);
        var furthest = Pushed(binding.Pad, axis, binding.Direction);
        return furthest <= deadzone ? 0 : MathF.Min((furthest - deadzone) / (1 - deadzone), 1);
    }

    internal void ForgetFrameEdges()
    {
        foreach (ref var state in _pads.AsSpan())
        {
            state.Pressed = 0;
            state.Released = 0;
        }
        _any.Pressed = 0;
        _any.Released = 0;
    }

    internal void ForgetFixedEdges()
    {
        foreach (ref var state in _pads.AsSpan())
        {
            state.FixedPressed = 0;
            state.FixedReleased = 0;
        }
        _any.FixedPressed = 0;
        _any.FixedReleased = 0;
    }

    private void Gather()
    {
        _any = default;
        _anyNegative = default;
        foreach (ref readonly var state in _pads.AsSpan())
        {
            _any.Down |= state.Down;
            _any.Pressed |= state.Pressed;
            _any.Released |= state.Released;
            _any.FixedPressed |= state.FixedPressed;
            _any.FixedReleased |= state.FixedReleased;
            if (!state.Connected) continue;
            _any.Connected = true;
            for (var axis = 0; axis < AxisCount; axis++)
            {
                _any.Axes[axis] = MathF.Max(_any.Axes[axis], state.Axes[axis]);
                _anyNegative[axis] = MathF.Max(_anyNegative[axis], -state.Axes[axis]);
            }
        }
        _anyStale = false;
    }

    internal static Vector2 RoundDeadzone(float horizontal, float vertical, float deadzone)
    {
        var dead = Math.Clamp(deadzone, 0, MaxDeadzone);
        var length = MathF.Sqrt(horizontal * horizontal + vertical * vertical);
        if (length <= dead) return Vector2.Zero;
        var rescaled = (MathF.Min(length, 1) - dead) / (1 - dead);
        return new Vector2(horizontal, vertical) * (rescaled / length);
    }

    internal static float TriggerReading(float raw, float deadzone)
    {
        var dead = Math.Clamp(deadzone, 0, MaxDeadzone);
        return raw <= dead ? 0 : MathF.Min((raw - dead) / (1 - dead), 1);
    }

    internal static ushort ButtonBit(GamepadButton button) => (uint)button < ButtonCount ? (ushort)(1 << (int)button) : (ushort)0;
}

[InlineArray(Gamepads.AxisCount)]
internal struct PadAxes
{
    private float _element;
}

/// <summary>What a controller the platform does not know holds now: its buttons and how far its axes are pushed.</summary>
public struct PadReading
{
    internal ushort Down;
    internal PadAxes Axes;

    public bool Connected { get; set; }

    public void Hold(GamepadButton button, bool held)
    {
        if (held) Down |= Gamepads.ButtonBit(button);
        else Down &= (ushort)~Gamepads.ButtonBit(button);
    }

    /// <summary>A stick's axis from -1 to 1, down and right positive; a trigger from 0 to 1.</summary>
    public void Push(GamepadAxis axis, float value) => Axes[(int)axis] = value;
}

/// <summary>One controller slot as it stood at the top of this frame. Buttons are a bit each.</summary>
internal struct PadState
{
    public bool Connected;
    public ushort Down, Pressed, Released, FixedPressed, FixedReleased;
    public PadAxes Axes;
}

/// <summary>A controller, or every connected one at once: its buttons with their edges by the input's clock, and its
/// sticks and triggers with their dead zones taken out.</summary>
public readonly struct GamepadView
{
    private readonly Gamepads _pads;
    private readonly int _slot;

    internal GamepadView(Gamepads pads, int slot)
    {
        _pads = pads;
        _slot = slot;
    }

    public bool Connected => _pads.Joined(_slot).Connected;

    public bool IsDown(GamepadButton button) => AnyHas(button, EdgeKind.Down);
    public bool JustPressed(GamepadButton button) => AnyHas(button, _pads.Clock == InputClock.Fixed ? EdgeKind.FixedPressed : EdgeKind.Pressed);
    public bool JustReleased(GamepadButton button) => AnyHas(button, _pads.Clock == InputClock.Fixed ? EdgeKind.FixedReleased : EdgeKind.Released);

    public Vector2 LeftStick => Stick(StickSide.Left);
    public Vector2 RightStick => Stick(StickSide.Right);

    /// <summary>A stick with a round dead zone taken out, so a diagonal does not snap to an axis, rising to a length
    /// of one. Up is negative. For every pad at once, the stick leaning furthest.</summary>
    public Vector2 Stick(StickSide side)
    {
        var horizontal = side == StickSide.Left ? GamepadAxis.LeftX : GamepadAxis.RightX;
        var vertical = side == StickSide.Left ? GamepadAxis.LeftY : GamepadAxis.RightY;
        var furthest = Vector2.Zero;
        foreach (ref readonly var state in _pads.States(_slot))
        {
            if (!state.Connected) continue;
            var leaning = Gamepads.RoundDeadzone(state.Axes[(int)horizontal], state.Axes[(int)vertical], _pads.StickDeadzone);
            if (leaning.LengthSquared() > furthest.LengthSquared()) furthest = leaning;
        }
        return furthest;
    }

    /// <summary>One axis with its dead zone taken out: a stick's agrees with <see cref="Stick"/>; a trigger reads
    /// from nought to one.</summary>
    public float Axis(GamepadAxis axis) => axis switch
    {
        GamepadAxis.LeftX => Stick(StickSide.Left).X,
        GamepadAxis.LeftY => Stick(StickSide.Left).Y,
        GamepadAxis.RightX => Stick(StickSide.Right).X,
        GamepadAxis.RightY => Stick(StickSide.Right).Y,
        _ => Trigger(axis),
    };

    private float Trigger(GamepadAxis axis)
    {
        if ((uint)axis >= Gamepads.AxisCount) return 0;
        return Gamepads.TriggerReading(_pads.Pushed(_slot, axis, AxisDirection.Positive), _pads.TriggerDeadzone);
    }

    private enum EdgeKind : byte { Down, Pressed, Released, FixedPressed, FixedReleased }

    private bool AnyHas(GamepadButton button, EdgeKind kind)
    {
        ref readonly var state = ref _pads.Joined(_slot);
        var bits = kind switch
        {
            EdgeKind.Down => state.Down,
            EdgeKind.Pressed => state.Pressed,
            EdgeKind.Released => state.Released,
            EdgeKind.FixedPressed => state.FixedPressed,
            _ => state.FixedReleased,
        };
        return (bits & Gamepads.ButtonBit(button)) != 0;
    }
}
