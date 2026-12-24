// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Which edges <see cref="Keyboard.JustPressed"/> and the rest answer from.</summary>
public enum InputClock : byte
{
    /// <summary>Since the top of this frame: what every phase but the fixed steps sees.</summary>
    Frame,
    /// <summary>Since the last fixed step ran: what <see cref="World.Phase.Fixed"/> sees.</summary>
    Fixed,
}

/// <summary>What the player does this frame: the <see cref="Keyboard"/>, the <see cref="Mouse"/>, the fingers on a
/// <see cref="Touch"/> screen, the controllers in <see cref="Gamepads"/>, and the game's <see cref="Actions"/> over them.
/// The application folds the platform's events in between <see cref="BeginFrame"/> and the world's step; systems
/// ask. Every edge is kept twice, for the frame and since the last fixed step, and <see cref="Clock"/> says which a
/// question answers from, so a fixed system asking <see cref="Keyboard.JustPressed"/> is simply right. Nothing here
/// allocates once the actions are set up.</summary>
public sealed class InputManager
{
    /// <summary>Pointer events kept a frame; more are dropped rather than grown.</summary>
    public const int PointerEventCapacity = 32;
    /// <summary>Drops and dialog answers kept a frame.</summary>
    public const int DropCapacity = 4;
    public const int AnswerCapacity = 8;
    /// <summary>Keys and controller changes kept a frame for <see cref="Events"/>; more are dropped rather than grown.</summary>
    public const int KeyEventCapacity = 32;
    public const int PadChangeCapacity = 32;

    [Flags]
    private enum Happening : byte { None = 0, Suspended = 1, Resumed = 2, LowMemory = 4 }

    /// <summary>Something the actions read changed since they were last worked out. Worked out again with nothing
    /// changed, every action would come out as it is, with no edge, so <see cref="UpdateActions"/> passes them
    /// over.</summary>
    private bool _actionsStale = true;
    /// <summary>Edges were added since <see cref="BeginFrame"/> and since <see cref="EndFixedStep"/>: with none,
    /// forgetting them is nothing to do.</summary>
    private bool _frameEdgesHeld, _fixedEdgesHeld;
    private readonly PointerEvent[] _pointerEvents = new PointerEvent[PointerEventCapacity];
    private readonly FileDrop[] _drops = new FileDrop[DropCapacity];
    private readonly DialogAnswer[] _answers = new DialogAnswer[AnswerCapacity];
    private readonly KeyData[] _keys = new KeyData[KeyEventCapacity];
    private readonly PadChange[] _padChanges = new PadChange[PadChangeCapacity];
    private int _pointerEventCount, _dropCount, _answerCount, _keyCount, _padChangeCount;
    private InputEventPool? _eventPool;
    /// <summary>Whether <see cref="Events"/> holds everything told since the frame began.</summary>
    private bool _eventsCurrent;
    private Happening _happened;

    public InputManager()
    {
        Keyboard = new Keyboard(this);
        Mouse = new Mouse(this);
        Touch = new Touch(this);
        Gamepads = new Gamepads(this);
        Actions = new InputActions(this);
    }

    public Keyboard Keyboard { get; }
    public Mouse Mouse { get; }
    public Touch Touch { get; }
    public Gamepads Gamepads { get; }

    /// <summary>The game's actions, and where each stands this frame.</summary>
    public InputActions Actions { get; }

    /// <summary>Set by the world around its fixed steps; nothing else should.</summary>
    public InputClock Clock { get; internal set; }

    /// <summary>What the player last pressed something on: what an action is named by to them.</summary>
    public InputDevice LastDevice { get; internal set; }

    private InputListening? _listening;
    private int _frame;

    /// <summary>Waits for the player's next key, button or push of a stick, which becomes the answer's
    /// <see cref="InputListening.Binding"/>: for "press a key" in a menu of keys. It ends without one by
    /// <paramref name="cancel"/>, Escape where none is given, or once <paramref name="seconds"/> are over;
    /// <paramref name="only"/> hears nothing but the keyboard and the mouse, or nothing but the controllers. One that waits
    /// already is cancelled.</summary>
    public InputListening Listen(float seconds = float.PositiveInfinity, InputBinding? cancel = null, InputDevice? only = null)
    {
        _listening?.Cancel();
        ActionsChanged();
        return _listening = new InputListening(this, seconds, cancel ?? InputBinding.OfKey(Key.Escape), only, _frame);
    }

    /// <summary>Whether a <see cref="Listen"/> has the player's keys, buttons and clicks now, so that nothing else takes
    /// them.</summary>
    public bool IsListening => _listening is { HoldsActions: true };

    /// <summary>Where on the window the game area is shown, and how many of its pixels one of the window's is: what
    /// turns every pointer position and movement from the window's pixels into the game area's.</summary>
    public Vector2 AreaOrigin { get; set; }
    public float AreaRatio { get; set; } = 1;

    /// <summary>What the pointer and the fingers did this frame, oldest first: presses, releases, the wheel, one
    /// motion for the frame's moving, touches and the gestures they made.</summary>
    public ReadOnlySpan<PointerEvent> PointerEvents => _pointerEvents.AsSpan(0, _pointerEventCount);

    /// <summary>Whether something has taken this frame's pointer: picking stops there, and a system that asks leaves
    /// it alone. What keeps a click on an interface from the world behind it.</summary>
    public bool PointerHandled { get; set; }

    /// <summary>Whether something has the keys this frame, as a field being typed in: a script's
    /// <c>OnUnhandledInput</c> does not hear them.</summary>
    public bool KeyboardHandled { get; set; }

    /// <summary>Everything the player did this frame, as objects asked which by a pattern: the keys, then the
    /// pointer's and the fingers' (<see cref="PointerEvents"/>), then the controllers' buttons and axes. Made the first
    /// time they are asked for in a frame, of objects used again every frame.</summary>
    public ReadOnlySpan<InputEvent> Events
    {
        get
        {
            var pool = _eventPool ??= new();
            if (_eventsCurrent) return pool.Current;
            _eventsCurrent = true;
            return pool.Fill(_keys.AsSpan(0, _keyCount), PointerEvents, _padChanges.AsSpan(0, _padChangeCount));
        }
    }

    public bool Focused { get; private set; } = true;
    /// <summary>In the background, from a suspend to a resume: an Android app switched away from.</summary>
    public bool Suspended { get; private set; }
    /// <summary>The window has nothing to draw on, from a lost surface to a new one.</summary>
    public bool SurfaceLost { get; private set; }
    public bool JustSuspended => (_happened & Happening.Suspended) != 0;
    public bool JustResumed => (_happened & Happening.Resumed) != 0;
    public bool LowMemory => (_happened & Happening.LowMemory) != 0;

    /// <summary>Files let go over the window this frame, in order.</summary>
    public ReadOnlySpan<FileDrop> Drops => _drops.AsSpan(0, _dropCount);

    /// <summary>The file and folder dialogs answered this frame.</summary>
    public ReadOnlySpan<DialogAnswer> DialogAnswers => _answers.AsSpan(0, _answerCount);

    /// <summary>The paths one dialog came back with this frame (none when cancelled), or false when it has not come
    /// back this frame.</summary>
    public bool TryGetDialogAnswer(uint dialog, out string[] paths)
    {
        foreach (ref readonly var answer in DialogAnswers)
            if (answer.Dialog == dialog)
            {
                paths = answer.Paths;
                return true;
            }
        paths = [];
        return false;
    }

    /// <summary>Files let go over the window, for this frame's systems: what a drop event does, and what a test
    /// calls. Past <see cref="DropCapacity"/> in a frame, it is dropped.</summary>
    public void DropFiles(FileDrop drop)
    {
        if (_dropCount < DropCapacity) _drops[_dropCount++] = drop;
    }

    /// <summary>A dialog's answer for this frame's systems: what a dialog event does, and what a test calls.</summary>
    public void AnswerDialog(DialogAnswer answer)
    {
        if (_answerCount < AnswerCapacity) _answers[_answerCount++] = answer;
    }

    /// <summary>How far a binding says its axis is pushed, from -1 to 1. Its sources are added up and held to that
    /// range, so all of them at once is no faster; both ends held is a standstill; a stick is read with its dead zone
    /// taken out.</summary>
    public float AxisOf(in AxisBinding binding)
    {
        var sum = AnyKeyDown(binding.Positive) - AnyKeyDown(binding.Negative);
        var controller = binding.Pad == AxisBinding.AnyPad ? Gamepads.Any : Gamepads[binding.Pad];
        // A number out of range (no input, or a save from a build with more) is no input rather than an enum that
        // does not exist.
        if (binding.PadAxis < Gamepads.AxisCount) sum += controller.Axis((GamepadAxis)binding.PadAxis);
        if (binding.PadPositive < Gamepads.ButtonCount && controller.IsDown((GamepadButton)binding.PadPositive)) sum += 1;
        if (binding.PadNegative < Gamepads.ButtonCount && controller.IsDown((GamepadButton)binding.PadNegative)) sum -= 1;
        return Math.Clamp(sum, -1, 1);
    }

    /// <summary>One if any of these keys is down: two keys for the same end count once.</summary>
    private float AnyKeyDown(in AxisBinding.KeyPair keys)
    {
        foreach (var key in keys)
            if (Keyboard.IsDown((Key)key)) return 1;
        return 0;
    }

    /// <summary>Whether anything at all is held: a key, a button, or a stick past its dead zone.</summary>
    public bool AnythingHeld => Keyboard.AnyDown || Mouse.Held != MouseButtons.None || Gamepads.AnythingHeld;

    // --- Actions ------------------------------------------------------------------------------------------------

    /// <summary>Every action from this frame's keys, buttons and sticks. A world calls it before its input phase; a
    /// host reading input without a world calls it itself.</summary>
    public void UpdateActions()
    {
        if (_listening is not null) Hear(_listening);
        if (!_actionsStale) return;
        _actionsStale = false;
        var bindings = Actions.Compiled;
        foreach (var action in Actions.All) Evaluate(action, IsListening ? [] : bindings.Slice(action.FirstBinding, action.BindingCount));
    }

    private void Hear(InputListening listening)
    {
        listening.Look(_frame);
        if (listening.HoldsActions)
        {
            PointerHandled = KeyboardHandled = true;
            return;
        }
        _listening = null;
        ActionsChanged();
    }

    /// <summary>A binding, a dead zone, the set of actions or what they read changed.</summary>
    internal void ActionsChanged() => _actionsStale = true;

    internal void Evaluate(InputAction action) => Evaluate(action, IsListening ? [] : Actions.Compiled.Slice(action.FirstBinding, action.BindingCount));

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
            var bindingStrength = binding.Kind switch
            {
                InputBindingKind.Key => Keyboard.Read(binding, ref tapped),
                InputBindingKind.MouseButton => Mouse.Read(binding, ref tapped),
                InputBindingKind.PadButton => Gamepads.ReadButton(binding, ref tapped),
                _ => Gamepads.ReadAxis(binding, deadzone),
            };
            strength = Larger(strength, bindingStrength);
            if (binding.Kind != InputBindingKind.Key) strengthOffKeys = Larger(strengthOffKeys, bindingStrength);
        }
        ref var state = ref action.State;
        var forced = state.TouchHeld ? 1 : state.Forced;
        strength = Larger(strength, forced);
        strengthOffKeys = Larger(strengthOffKeys, forced);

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

    // --- Being told ---------------------------------------------------------------------------------------------

    /// <summary>Forget the frame's edges and movement, before its events are folded in. The fixed step's edges stay:
    /// a frame that runs no step passes them on.</summary>
    public void BeginFrame()
    {
        _frame++;
        _happened = Happening.None;
        _pointerEventCount = 0;
        _dropCount = 0;
        _answerCount = 0;
        _keyCount = 0;
        _padChangeCount = 0;
        _eventsCurrent = false;
        PointerHandled = false;
        KeyboardHandled = false;
        Keyboard.BeginFrame();
        Mouse.BeginFrame();
        Touch.BeginFrame();
        if (!_frameEdgesHeld) return;
        _frameEdgesHeld = false;
        Keyboard.ForgetFrameEdges();
        Mouse.ForgetFrameEdges();
        Actions.ForgetFrameEdges();
        Gamepads.ForgetFrameEdges();
    }

    /// <summary>Forget the edges a fixed step has just seen. Called by the world after every fixed step, and on a
    /// frame that gave the fixed steps no time, so a key pressed on a pause menu does not reach the first step after
    /// it.</summary>
    internal void EndFixedStep()
    {
        if (!_fixedEdgesHeld) return;
        _fixedEdgesHeld = false;
        Keyboard.ForgetFixedEdges();
        Mouse.ForgetFixedEdges();
        Actions.ForgetFixedEdges();
        Gamepads.ForgetFixedEdges();
    }

    /// <summary>Folds one platform event in. Events that are not input are passed over, so a caller may hand over
    /// everything the queue gave.</summary>
    public void Apply(in Event happened)
    {
        switch (happened.Kind)
        {
            case EventKind.Key:
                Keyboard.Apply(happened.Key);
                break;
            case EventKind.Char:
                Keyboard.Type(happened.Character.Codepoint, happened.Character.Mods);
                break;
            case EventKind.MouseButton:
                Mouse.ApplyButton(happened.Button);
                break;
            case EventKind.Cursor:
                Mouse.ApplyCursor(happened.Cursor);
                break;
            case EventKind.Touch:
                Touch.Apply(happened.Touch.Finger, ToArea(happened.Touch.X, happened.Touch.Y), happened.Touch.Phase, happened.Touch.Pressure);
                break;
            case EventKind.Drop:
                DropFiles(new FileDrop(happened.Paths.ToArray(), ToArea(happened.Paths.X, happened.Paths.Y)));
                break;
            case EventKind.FileDialog:
                AnswerDialog(new DialogAnswer(happened.Paths.Dialog, happened.Paths.ToArray()));
                break;
            case EventKind.CursorEnter:
                Mouse.Inside = happened.State.Value;
                break;
            case EventKind.Scroll:
                Mouse.ApplyScroll(happened.Scroll);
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

    /// <summary>Lets go of every key and button, with their edges, and cancels every finger: what losing the focus
    /// does.</summary>
    public void ReleaseEverything()
    {
        ActionsChanged();
        EdgesAdded();
        Keyboard.ReleaseAll();
        Mouse.ReleaseAll();
        Touch.CancelAll();
    }

    /// <summary>Works out the pointer's velocity and what the fingers made. Called by the world once a frame with the
    /// unscaled delta: the pointer is the player's hand, not the game's clock.</summary>
    internal void Track(float unscaledDelta)
    {
        Mouse.Track(unscaledDelta);
        Touch.Track(unscaledDelta);
        _listening?.Track(unscaledDelta);
    }

    internal void EdgesAdded() => _frameEdgesHeld = _fixedEdgesHeld = true;

    internal Vector2 ToArea(double windowX, double windowY) => (new Vector2((float)windowX, (float)windowY) - AreaOrigin) * AreaRatio;

    // --- Pointer events -----------------------------------------------------------------------------------------

    /// <summary>A key as it came, for <see cref="Events"/>; dropped rather than grown past
    /// <see cref="KeyEventCapacity"/>.</summary>
    internal void RecordKey(in KeyData key)
    {
        if (_keyCount == KeyEventCapacity) return;
        _keys[_keyCount++] = key;
        _eventsCurrent = false;
    }

    /// <summary>A controller's button or axis that changed, for <see cref="Events"/>.</summary>
    internal void RecordPad(in PadChange change)
    {
        if (_padChangeCount == PadChangeCapacity) return;
        _padChanges[_padChangeCount++] = change;
        _eventsCurrent = false;
    }

    /// <summary>One pointer event; dropped rather than grown past <see cref="PointerEventCapacity"/>.</summary>
    internal void PushPointer(in PointerEvent pointerEvent)
    {
        _eventsCurrent = false;
        if (_pointerEventCount < PointerEventCapacity) _pointerEvents[_pointerEventCount++] = pointerEvent;
    }

    /// <summary>The mouse's motion, added to the last event when that is motion too: a frame's moving is one
    /// event.</summary>
    internal void PushMouseMotion(Vector2 moved)
    {
        if (_pointerEventCount != 0)
        {
            ref var last = ref _pointerEvents[_pointerEventCount - 1];
            if (last.Kind == PointerEventKind.MouseMotion)
            {
                last = last with { Position = Mouse.Position, Relative = last.Relative + moved, Buttons = Mouse.Held, Mods = Keyboard.Mods };
                return;
            }
        }
        PushPointer(new PointerEvent { Kind = PointerEventKind.MouseMotion, Position = Mouse.Position, Relative = moved, Buttons = Mouse.Held, Mods = Keyboard.Mods });
    }

    /// <summary>A finger's motion, added to its last motion this frame when nothing else of that finger came since.</summary>
    internal void PushTouchMotion(uint finger, Vector2 at, Vector2 moved, float pressure)
    {
        for (var index = _pointerEventCount - 1; index >= 0; index--)
        {
            ref var earlier = ref _pointerEvents[index];
            if (!earlier.HasFinger || earlier.Finger != finger) continue;
            if (earlier.Kind != PointerEventKind.TouchMotion) break;
            earlier = earlier with { Position = at, Relative = earlier.Relative + moved, Pressure = pressure };
            return;
        }
        PushPointer(new PointerEvent { Kind = PointerEventKind.TouchMotion, Finger = finger, Position = at, Relative = moved, Pressure = pressure });
    }
}
