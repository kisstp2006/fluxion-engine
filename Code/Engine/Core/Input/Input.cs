// SPDX-License-Identifier: BSD-3-Clause
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Platform;

namespace Fluxion.Core;

/// <summary>Which edges <see cref="Input.JustPressed"/> and the rest answer from.</summary>
public enum InputClock : byte
{
    /// <summary>Since the top of this frame: what every phase but the fixed steps sees.</summary>
    Frame,
    /// <summary>Since the last fixed step ran: what <see cref="Phase.Fixed"/> sees.</summary>
    Fixed,
}

public enum StickSide : byte { Left, Right }

/// <summary>Something typed this frame, in order: a character meant, or a key that may mean an edit (an arrow, a
/// backspace, a repeat of one).</summary>
public readonly struct TypedInput
{
    internal TypedInput(uint character, in KeyData key)
    {
        Character = character;
        Key = key;
    }

    /// <summary>The codepoint, or nought for a key.</summary>
    public uint Character { get; }
    public KeyData Key { get; }
    public bool IsCharacter => Character != 0;
}

/// <summary>What the keyboard, the mouse and the controllers say this frame, and the game's actions over them.
/// <see cref="GameApplication"/> folds the platform's events in between <see cref="BeginFrame"/> and the world's
/// step; systems ask. Every edge is kept twice, for the frame and since the last fixed step, and
/// <see cref="Clock"/> says which a question answers from, so a fixed system asking <see cref="JustPressed"/> is
/// simply right. Nothing here allocates once the actions are set up.</summary>
public sealed class Input
{
    public const int MaxPads = Context.MaxGamepads;
    /// <summary>Typed characters and key events kept a frame; more are dropped rather than grown.</summary>
    public const int TypedCapacity = 32;
    public const float DefaultStickDeadzone = 0.2f;
    public const float DefaultTriggerDeadzone = 0.1f;
    /// <summary>The pointer's velocity is worked out over at least this many seconds.</summary>
    public const float VelocityWindow = 0.1f;
    /// <summary>Still for this many seconds, the pointer's velocity is nought.</summary>
    private const float VelocityForgetSeconds = 3f;
    /// <summary>How far a stick or a trigger goes before the player counts as using the controller: a resting
    /// stick's drift does not.</summary>
    private const float DeviceThreshold = 0.5f;
    private const float MaxDeadzone = 0.99f;
    internal const int MouseButtonCount = (int)MouseButton.Button8 + 1;
    internal const int PadButtonCount = (int)GamepadButton.DpadLeft + 1;
    internal const int PadAxisCount = (int)GamepadAxis.RightTrigger + 1;

    [Flags]
    private enum Happening : byte { None = 0, Suspended = 1, Resumed = 2, LowMemory = 4 }

    private KeyBits _down, _pressed, _released, _fixedPressed, _fixedReleased;
    /// <summary>The same keys by what the layout calls them: what an action bound to a key that is not physical
    /// reads.</summary>
    private KeyBits _virtualDown, _virtualPressed;
    private uint _buttonDown, _buttonPressed, _buttonReleased, _buttonDouble, _fixedButtonPressed, _fixedButtonReleased;
    private readonly PadState[] _pads = new PadState[MaxPads];
    /// <summary>Every slot at once, gathered once a frame rather than for every binding that asks: buttons and edges
    /// joined, and each axis the furthest it is pushed the positive way; <see cref="_anyPadNegative"/> the
    /// negative.</summary>
    private PadState _anyPad;
    private PadAxes _anyPadNegative;
    private bool _anyPadStale;
    /// <summary>Something the actions read changed since they were last worked out. Worked out again with nothing
    /// changed, every action would come out as it is, with no edge, so <see cref="UpdateActions"/> passes them
    /// over.</summary>
    private bool _actionsStale = true;
    /// <summary>Edges were added since <see cref="BeginFrame"/> and since <see cref="EndFixedStep"/>: with none,
    /// forgetting them is nothing to do.</summary>
    private bool _frameEdgesHeld, _fixedEdgesHeld;
    private readonly TypedInput[] _typed = new TypedInput[TypedCapacity];
    private readonly KeyData[] _keyEvents = new KeyData[TypedCapacity];
    private int _typedCount, _keyEventCount;
    private Happening _happened;
    private Vector2 _pointerMoved;
    private float _pointerElapsed, _pointerStill;

    public Input()
    {
        Actions = new InputActions(this);
    }

    /// <summary>The game's actions, and where each stands this frame.</summary>
    public InputActions Actions { get; }

    /// <summary>Set by the world around its fixed steps; nothing else should.</summary>
    public InputClock Clock { get; internal set; }

    /// <summary>What the player last pressed something on: what an action is named by to them.</summary>
    public InputDevice LastDevice { get; private set; }

    /// <summary>Where on the window the game area is shown, and how many of its pixels one of the window's is: what
    /// turns every pointer position and movement from the window's pixels into the game area's.</summary>
    public Vector2 AreaOrigin { get; set; }
    public float AreaRatio { get; set; } = 1;

    /// <summary>In the game area's pixels from its top left.</summary>
    public Vector2 PointerPosition { get; private set; }
    /// <summary>How far the pointer moved this frame.</summary>
    public Vector2 PointerDelta { get; private set; }
    /// <summary>In pixels a second, over at least <see cref="VelocityWindow"/>.</summary>
    public Vector2 PointerVelocity { get; private set; }
    public bool PointerInside { get; private set; } = true;
    /// <summary>While the cursor is locked the position stays where it was and only the delta moves. Set by the
    /// application with the cursor.</summary>
    public bool PointerLocked { get; set; }
    /// <summary>How far the wheel turned this frame, in notches; positive y is away from the player.</summary>
    public Vector2 Wheel { get; private set; }
    /// <summary>What was held down when the last event came.</summary>
    public Mods Mods { get; private set; }
    /// <summary>Whether a finger's mouse is heard: the pointer it moves and the left button it holds.</summary>
    public bool MouseFromTouch { get; set; } = true;
    public bool Focused { get; private set; } = true;
    /// <summary>In the background, from a suspend to a resume: an Android app switched away from.</summary>
    public bool Suspended { get; private set; }
    /// <summary>The window has nothing to draw on, from a lost surface to a new one.</summary>
    public bool SurfaceLost { get; private set; }
    public bool JustSuspended => (_happened & Happening.Suspended) != 0;
    public bool JustResumed => (_happened & Happening.Resumed) != 0;
    public bool LowMemory => (_happened & Happening.LowMemory) != 0;

    public float StickDeadzone { get; set; } = DefaultStickDeadzone;
    public float TriggerDeadzone { get; set; } = DefaultTriggerDeadzone;

    /// <summary>Everything typed this frame, in order.</summary>
    public ReadOnlySpan<TypedInput> Typed => _typed.AsSpan(0, _typedCount);
    /// <summary>Every key that went down, came up or repeated this frame, in order.</summary>
    public ReadOnlySpan<KeyData> KeyEvents => _keyEvents.AsSpan(0, _keyEventCount);

    // --- Keys and buttons ---------------------------------------------------------------------------------------

    public bool IsDown(Key key) => KeyBits.TryIndex(key, out var index) && _down.Contains(index);

    /// <summary>Whether it went down this frame, or since the last fixed step in a fixed system.</summary>
    public bool JustPressed(Key key) =>
        KeyBits.TryIndex(key, out var index) && (Clock == InputClock.Fixed ? _fixedPressed : _pressed).Contains(index);

    public bool JustReleased(Key key) =>
        KeyBits.TryIndex(key, out var index) && (Clock == InputClock.Fixed ? _fixedReleased : _released).Contains(index);

    /// <summary>-1, 0 or 1 from two keys held.</summary>
    public float KeyAxis(Key negative, Key positive) => (IsDown(positive) ? 1 : 0) - (IsDown(negative) ? 1 : 0);

    public bool IsDown(MouseButton button) => (_buttonDown & ButtonBit(button)) != 0;
    public bool JustPressed(MouseButton button) => ((Clock == InputClock.Fixed ? _fixedButtonPressed : _buttonPressed) & ButtonBit(button)) != 0;
    public bool JustReleased(MouseButton button) => ((Clock == InputClock.Fixed ? _fixedButtonReleased : _buttonReleased) & ButtonBit(button)) != 0;
    /// <summary>Whether its press this frame was the second of a double click, by the system's rule.</summary>
    public bool DoubleClicked(MouseButton button) => (_buttonDouble & ButtonBit(button)) != 0;

    public bool AnyKeyDown => !_down.IsEmpty;

    /// <summary>Whether anything at all is held: a key, a button, or a stick past its dead zone.</summary>
    public bool AnythingHeld
    {
        get
        {
            if (!_down.IsEmpty || _buttonDown != 0) return true;
            foreach (ref readonly var state in _pads.AsSpan())
            {
                if (!state.Connected) continue;
                if (state.Down != 0) return true;
                for (var axis = 0; axis < PadAxisCount; axis++)
                    if (MathF.Abs(state.Axes[axis]) > StickDeadzone) return true;
            }
            return false;
        }
    }

    // --- Controllers --------------------------------------------------------------------------------------------

    /// <summary>The controller in a slot, from nought.</summary>
    public PadView Pad(int slot) => new(this, slot);

    /// <summary>Every connected controller at once: a button any of them holds, the stick leaning furthest.</summary>
    public PadView AnyPad => new(this, InputBinding.AnyPad);

    internal ReadOnlySpan<PadState> PadStates(int slot)
    {
        if (slot == InputBinding.AnyPad) return _pads;
        return (uint)slot < MaxPads ? _pads.AsSpan(slot, 1) : [];
    }

    /// <summary>The joined state of <paramref name="slot"/>: one slot's own, or every slot's for
    /// <see cref="InputBinding.AnyPad"/>. A slot out of range is nothing.</summary>
    internal ref readonly PadState JoinedPad(int slot)
    {
        if (slot == InputBinding.AnyPad)
        {
            if (_anyPadStale) GatherPads();
            return ref _anyPad;
        }
        if ((uint)slot < MaxPads) return ref _pads[slot];
        return ref NoPad;
    }

    private static readonly PadState NoPad;

    /// <summary>How far an axis of <paramref name="slot"/> is pushed one way, as a positive number.</summary>
    internal float Pushed(int slot, GamepadAxis axis, AxisDirection direction)
    {
        if (slot == InputBinding.AnyPad)
        {
            if (_anyPadStale) GatherPads();
            return direction == AxisDirection.Negative ? _anyPadNegative[(int)axis] : _anyPad.Axes[(int)axis];
        }
        if ((uint)slot >= MaxPads || !_pads[slot].Connected) return 0;
        var value = _pads[slot].Axes[(int)axis];
        return MathF.Max(direction == AxisDirection.Negative ? -value : value, 0);
    }

    private void GatherPads()
    {
        _anyPad = default;
        _anyPadNegative = default;
        foreach (ref readonly var state in _pads.AsSpan())
        {
            _anyPad.Down |= state.Down;
            _anyPad.Pressed |= state.Pressed;
            _anyPad.Released |= state.Released;
            _anyPad.FixedPressed |= state.FixedPressed;
            _anyPad.FixedReleased |= state.FixedReleased;
            if (!state.Connected) continue;
            _anyPad.Connected = true;
            for (var axis = 0; axis < PadAxisCount; axis++)
            {
                _anyPad.Axes[axis] = MathF.Max(_anyPad.Axes[axis], state.Axes[axis]);
                _anyPadNegative[axis] = MathF.Max(_anyPadNegative[axis], -state.Axes[axis]);
            }
        }
        _anyPadStale = false;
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

    // --- Actions ------------------------------------------------------------------------------------------------

    /// <summary>Two actions as one axis, from -1 to 1.</summary>
    public static float ActionAxis(InputAction negative, InputAction positive) => positive.Strength - negative.Strength;

    /// <summary>Four actions as a direction no longer than one, up negative as the world's y is: what a character
    /// walks by.</summary>
    public static Vector2 ActionVector(InputAction left, InputAction right, InputAction up, InputAction down)
    {
        var toward = new Vector2(ActionAxis(left, right), ActionAxis(up, down));
        var length = toward.Length();
        return length > 1 ? toward / length : toward;
    }

    /// <summary>Every action from this frame's keys, buttons and sticks. A world calls it before its input phase; a
    /// host reading input without a world calls it itself.</summary>
    public void UpdateActions()
    {
        if (!_actionsStale) return;
        _actionsStale = false;
        var bindings = Actions.Compiled;
        foreach (var action in Actions.All) Evaluate(action, bindings.Slice(action.FirstBinding, action.BindingCount));
    }

    /// <summary>A binding, a dead zone or the set of actions changed.</summary>
    internal void ActionsChanged() => _actionsStale = true;

    internal void Evaluate(InputAction action) => Evaluate(action, Actions.Compiled.Slice(action.FirstBinding, action.BindingCount));

    /// <summary>One action against what its inputs say now. Edges only add to what the frame and the fixed step
    /// have heard: <see cref="BeginFrame"/> and <see cref="EndFixedStep"/> clear them.</summary>
    private void Evaluate(InputAction action, ReadOnlySpan<CompiledBinding> bindings)
    {
        float strength = 0, strengthOffKeys = 0;
        var tapped = false;
        var deadzone = action.Deadzone;
        foreach (ref readonly var binding in bindings)
        {
            if (binding.Source == CompiledBinding.NoSource) continue;
            var bindingStrength = Read(binding, deadzone, ref tapped);
            strength = Larger(strength, bindingStrength);
            if (binding.Kind != InputBindingKind.Key) strengthOffKeys = Larger(strengthOffKeys, bindingStrength);
        }
        ref var state = ref action.State;
        strength = Larger(strength, state.Forced);
        strengthOffKeys = Larger(strengthOffKeys, state.Forced);

        var wasDown = state.Down;
        var isDown = strength > 0;
        var pressed = !wasDown && (isDown || tapped);
        // A tap inside one frame is its release as well.
        var released = (wasDown && !isDown) || (!wasDown && !isDown && tapped);
        state.Down = isDown;
        state.Strength = strength;
        state.StrengthOffKeys = strengthOffKeys;
        state.Pressed |= pressed;
        state.Released |= released;
        state.FixedPressed |= pressed;
        state.FixedReleased |= released;
        if (pressed || released) EdgesAdded();
    }

    /// <summary>The larger of two strengths, which are never NaN: without <see cref="MathF.Max(float, float)"/>'s care
    /// for NaN and negative nought, in the loop that runs for every binding every frame.</summary>
    private static float Larger(float first, float second) => first > second ? first : second;

    /// <summary>What one input says now: how far down it is, from nought to one; and <paramref name="tapped"/> is
    /// set when it went down this frame.</summary>
    private float Read(in CompiledBinding binding, float deadzone, ref bool tapped)
    {
        switch (binding.Kind)
        {
            case InputBindingKind.Key:
            {
                if (binding.Physical)
                {
                    tapped |= _pressed.Contains(binding.Source);
                    return _down.Contains(binding.Source) ? 1 : 0;
                }
                tapped |= _virtualPressed.Contains(binding.Source);
                return _virtualDown.Contains(binding.Source) ? 1 : 0;
            }
            case InputBindingKind.MouseButton:
                tapped |= (_buttonPressed & (uint)binding.Source) != 0;
                return (_buttonDown & (uint)binding.Source) != 0 ? 1 : 0;
            case InputBindingKind.PadButton:
            {
                ref readonly var state = ref JoinedPad(binding.Pad);
                tapped |= (state.Pressed & binding.Source) != 0;
                return (state.Down & binding.Source) != 0 ? 1 : 0;
            }
            default:
            {
                var furthest = Pushed(binding.Pad, (GamepadAxis)binding.Source, binding.Direction);
                return furthest <= deadzone ? 0 : MathF.Min((furthest - deadzone) / (1 - deadzone), 1);
            }
        }
    }

    // --- Being told ---------------------------------------------------------------------------------------------

    /// <summary>Forget the frame's edges and movement, before its events are folded in. The fixed step's edges stay:
    /// a frame that runs no step passes them on.</summary>
    public void BeginFrame()
    {
        PointerDelta = Vector2.Zero;
        Wheel = Vector2.Zero;
        _typedCount = 0;
        _keyEventCount = 0;
        _happened = Happening.None;
        if (!_frameEdgesHeld) return;
        _frameEdgesHeld = false;
        _pressed = default;
        _released = default;
        _virtualPressed = default;
        _buttonPressed = _buttonReleased = _buttonDouble = 0;
        foreach (var action in Actions.All)
        {
            action.State.Pressed = false;
            action.State.Released = false;
        }
        foreach (ref var state in _pads.AsSpan())
        {
            state.Pressed = 0;
            state.Released = 0;
        }
        _anyPad.Pressed = 0;
        _anyPad.Released = 0;
    }

    /// <summary>Forget the edges a fixed step has just seen. Called by the world after every fixed step, and on a
    /// frame that gave the fixed steps no time, so a key pressed on a pause menu does not reach the first step after
    /// it.</summary>
    internal void EndFixedStep()
    {
        if (!_fixedEdgesHeld) return;
        _fixedEdgesHeld = false;
        _fixedPressed = default;
        _fixedReleased = default;
        _fixedButtonPressed = _fixedButtonReleased = 0;
        foreach (var action in Actions.All)
        {
            action.State.FixedPressed = false;
            action.State.FixedReleased = false;
        }
        foreach (ref var state in _pads.AsSpan())
        {
            state.FixedPressed = 0;
            state.FixedReleased = 0;
        }
        _anyPad.FixedPressed = 0;
        _anyPad.FixedReleased = 0;
    }

    /// <summary>The controllers as the platform last read them. An unplugged one lets go of everything.</summary>
    public void ReadPads(ReadOnlySpan<Gamepad> devices)
    {
        Span<float> axes = stackalloc float[PadAxisCount];
        for (var slot = 0; slot < MaxPads; slot++)
        {
            var connected = slot < devices.Length && devices[slot].Connected;
            ushort down = 0;
            axes.Clear();
            if (connected)
            {
                ref readonly var device = ref devices[slot];
                for (var button = 0; button < PadButtonCount; button++)
                    if (device.Button((GamepadButton)button)) down |= PadButtonBit((GamepadButton)button);
                for (var axis = 0; axis < PadAxisCount; axis++) axes[axis] = device.Axis((GamepadAxis)axis);
            }
            ReadPad(slot, connected, down, axes);
        }
    }

    /// <summary>One controller slot: its buttons a bit each by <see cref="GamepadButton"/>, and its axes.</summary>
    internal void ReadPad(int slot, bool connected, ushort down, ReadOnlySpan<float> axes)
    {
        ref var state = ref _pads[slot];
        // An empty slot that stays empty: nothing to do, the common case for most of them.
        if (!connected && !state.Connected && state.Down == 0) return;
        var pressed = (ushort)(down & ~state.Down);
        var released = (ushort)(state.Down & ~down);
        var changed = pressed != 0 || released != 0 || connected != state.Connected;
        if (pressed != 0) LastDevice = InputDevice.Pad;
        for (var axis = 0; axis < PadAxisCount; axis++)
        {
            if (axes[axis] == state.Axes[axis]) continue;
            changed = true;
            if (MathF.Abs(axes[axis]) > DeviceThreshold && MathF.Abs(state.Axes[axis]) <= DeviceThreshold) LastDevice = InputDevice.Pad;
            state.Axes[axis] = axes[axis];
        }
        if (!changed) return;
        _anyPadStale = true;
        _actionsStale = true;
        if (pressed != 0 || released != 0) EdgesAdded();
        state.Pressed |= pressed;
        state.Released |= released;
        state.FixedPressed |= pressed;
        state.FixedReleased |= released;
        state.Down = down;
        state.Connected = connected;
    }

    /// <summary>Folds one platform event in. Events that are not input are passed over, so a caller may hand over
    /// everything the queue gave.</summary>
    public void Apply(in Event happened)
    {
        switch (happened.Kind)
        {
            case EventKind.Key:
                ApplyKey(happened.Key);
                break;
            case EventKind.Char:
                Mods = happened.Character.Mods;
                PushTyped(new TypedInput(happened.Character.Codepoint, default));
                break;
            case EventKind.MouseButton:
                ApplyButton(happened.Button);
                break;
            case EventKind.Cursor:
                ApplyCursor(happened.Cursor);
                break;
            case EventKind.CursorEnter:
                PointerInside = happened.State.Value;
                break;
            case EventKind.Scroll:
                Mods = happened.Scroll.Mods;
                Wheel += new Vector2((float)happened.Scroll.X, (float)happened.Scroll.Y);
                break;
            case EventKind.Focus:
                Focused = happened.State.Value;
                // Keys held as the focus goes would stay held for ever: their release goes to the window that took it.
                if (!Focused) ReleaseEverything();
                break;
            case EventKind.Suspended:
                Suspended = true;
                _happened |= Happening.Suspended;
                break;
            case EventKind.Resumed:
                Suspended = false;
                _happened |= Happening.Resumed;
                break;
            case EventKind.LowMemory:
                _happened |= Happening.LowMemory;
                break;
            case EventKind.SurfaceLost:
                SurfaceLost = true;
                break;
            case EventKind.SurfaceCreated:
                SurfaceLost = false;
                break;
        }
    }

    private void ApplyKey(in KeyData key)
    {
        Mods = key.Mods;
        if (key.Action != KeyAction.Repeat)
        {
            _actionsStale = true;
            EdgesAdded();
        }
        // A repeat sets no edge: it is a press to a menu, not to a jump button, and reaches text through Typed.
        if (KeyBits.TryIndex(key.Key, out var index))
        {
            if (key.Action == KeyAction.Press)
            {
                _down.Add(index);
                _pressed.Add(index);
                _fixedPressed.Add(index);
                LastDevice = InputDevice.Keyboard;
            }
            else if (key.Action == KeyAction.Release)
            {
                _down.Remove(index);
                _released.Add(index);
                _fixedReleased.Add(index);
            }
        }
        if (KeyBits.TryIndex(key.VirtualKey, out var virtualIndex))
        {
            if (key.Action == KeyAction.Press)
            {
                _virtualDown.Add(virtualIndex);
                _virtualPressed.Add(virtualIndex);
            }
            else if (key.Action == KeyAction.Release)
            {
                _virtualDown.Remove(virtualIndex);
            }
        }
        if (key.Action != KeyAction.Release) PushTyped(new TypedInput(0, key));
        if (_keyEventCount < TypedCapacity) _keyEvents[_keyEventCount++] = key;
    }

    private void ApplyButton(in ButtonData button)
    {
        if (button.FromTouch && !MouseFromTouch) return;
        Mods = button.Mods;
        // A locked pointer has no position to report.
        if (!PointerLocked) PointerPosition = ToArea(button.X, button.Y);
        var bit = ButtonBit(button.Button);
        if (bit == 0) return;
        if (button.Action != KeyAction.Repeat)
        {
            _actionsStale = true;
            EdgesAdded();
        }
        if (button.Action == KeyAction.Press)
        {
            _buttonDown |= bit;
            _buttonPressed |= bit;
            _fixedButtonPressed |= bit;
            if (button.DoubleClick) _buttonDouble |= bit;
            LastDevice = InputDevice.Keyboard;
        }
        else if (button.Action == KeyAction.Release)
        {
            _buttonDown &= ~bit;
            _buttonReleased |= bit;
            _fixedButtonReleased |= bit;
        }
    }

    private void ApplyCursor(in CursorData cursor)
    {
        if (cursor.FromTouch && !MouseFromTouch) return;
        var moved = new Vector2((float)cursor.Dx, (float)cursor.Dy) * AreaRatio;
        if (PointerLocked)
        {
            // Movement only, and only while the window has the keyboard: in the background the mouse is another
            // program's.
            if (Focused) PointerDelta += moved;
            return;
        }
        PointerPosition = ToArea(cursor.X, cursor.Y);
        PointerDelta += moved;
    }

    /// <summary>Lets go of every key and button, with their edges: what losing the focus does.</summary>
    public void ReleaseEverything()
    {
        _actionsStale = true;
        EdgesAdded();
        _released.UnionWith(_down);
        _fixedReleased.UnionWith(_down);
        _buttonReleased |= _buttonDown;
        _fixedButtonReleased |= _buttonDown;
        _down = default;
        _virtualDown = default;
        _buttonDown = 0;
    }

    /// <summary>Works out the pointer's velocity. Called by the world once a frame with the unscaled delta: the
    /// pointer is the player's hand, not the game's clock.</summary>
    internal void TrackPointer(float unscaledDelta)
    {
        _pointerMoved += PointerDelta;
        _pointerElapsed += unscaledDelta;
        _pointerStill = PointerDelta == Vector2.Zero ? _pointerStill + unscaledDelta : 0;
        if (_pointerElapsed >= VelocityWindow)
        {
            PointerVelocity = _pointerMoved / _pointerElapsed;
            _pointerMoved = Vector2.Zero;
            _pointerElapsed = 0;
        }
        if (_pointerStill >= VelocityForgetSeconds) PointerVelocity = Vector2.Zero;
    }

    private void EdgesAdded() => _frameEdgesHeld = _fixedEdgesHeld = true;

    private Vector2 ToArea(double windowX, double windowY) => (new Vector2((float)windowX, (float)windowY) - AreaOrigin) * AreaRatio;

    private void PushTyped(in TypedInput typed)
    {
        // Dropped rather than grown, so nothing allocates inside the event loop.
        if (_typedCount < TypedCapacity) _typed[_typedCount++] = typed;
    }

    private static uint ButtonBit(MouseButton button) => (uint)button < MouseButtonCount ? 1u << (int)button : 0;
    internal static ushort PadButtonBit(GamepadButton button) => (uint)button < PadButtonCount ? (ushort)(1 << (int)button) : (ushort)0;
}

[InlineArray(Input.PadAxisCount)]
internal struct PadAxes
{
    private float _element;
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
public readonly struct PadView
{
    private readonly Input _input;
    private readonly int _slot;

    internal PadView(Input input, int slot)
    {
        _input = input;
        _slot = slot;
    }

    public bool Connected => _input.JoinedPad(_slot).Connected;

    public bool IsDown(GamepadButton button) => AnyHas(button, EdgeKind.Down);
    public bool JustPressed(GamepadButton button) => AnyHas(button, _input.Clock == InputClock.Fixed ? EdgeKind.FixedPressed : EdgeKind.Pressed);
    public bool JustReleased(GamepadButton button) => AnyHas(button, _input.Clock == InputClock.Fixed ? EdgeKind.FixedReleased : EdgeKind.Released);

    /// <summary>A stick with a round dead zone taken out, so a diagonal does not snap to an axis, rising to a length
    /// of one. Up is negative. For every pad at once, the stick leaning furthest.</summary>
    public Vector2 Stick(StickSide side)
    {
        var horizontal = side == StickSide.Left ? GamepadAxis.LeftX : GamepadAxis.RightX;
        var vertical = side == StickSide.Left ? GamepadAxis.LeftY : GamepadAxis.RightY;
        var furthest = Vector2.Zero;
        foreach (ref readonly var state in _input.PadStates(_slot))
        {
            if (!state.Connected) continue;
            var leaning = Input.RoundDeadzone(state.Axes[(int)horizontal], state.Axes[(int)vertical], _input.StickDeadzone);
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
        if ((uint)axis >= Input.PadAxisCount) return 0;
        return Input.TriggerReading(_input.Pushed(_slot, axis, AxisDirection.Positive), _input.TriggerDeadzone);
    }

    private enum EdgeKind : byte { Down, Pressed, Released, FixedPressed, FixedReleased }

    private bool AnyHas(GamepadButton button, EdgeKind kind)
    {
        ref readonly var state = ref _input.JoinedPad(_slot);
        var bits = kind switch
        {
            EdgeKind.Down => state.Down,
            EdgeKind.Pressed => state.Pressed,
            EdgeKind.Released => state.Released,
            EdgeKind.FixedPressed => state.FixedPressed,
            _ => state.FixedReleased,
        };
        return (bits & Input.PadButtonBit(button)) != 0;
    }
}
