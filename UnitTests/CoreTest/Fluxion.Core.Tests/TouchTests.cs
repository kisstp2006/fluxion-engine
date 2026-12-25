// SPDX-License-Identifier: MIT OR Apache-2.0
// Fingers and the gestures they make, the pointer's events for picking,
// drops and dialog answers, an axis binding kept in a component, and an
// action said in words.
using System.Numerics;
using Fluxion.Core.Configuration;
using Fluxion.Core.Project;

internal static partial class Program
{
    private const float TouchFrameSeconds = 1f / 60f;

    private static Event TouchEvent(uint finger, TouchPhase phase, double x, double y) =>
        new() { Kind = EventKind.Touch, Touch = new TouchData { Finger = finger, Phase = phase, X = x, Y = y, Pressure = 1 } };

    /// <summary>One frame of fingers: the frame begins, the events come, and the gestures are followed.</summary>
    private static void TouchFrame(InputManager input, float seconds = TouchFrameSeconds, params Event[] happenings)
    {
        input.BeginFrame();
        foreach (var happened in happenings) input.Apply(happened);
        input.Track(seconds);
    }

    private static int Count(InputManager input, PointerEventKind kind)
    {
        var count = 0;
        foreach (ref readonly var pointerEvent in input.PointerEvents)
            if (pointerEvent.Kind == kind) count++;
        return count;
    }

    private static PointerEvent First(InputManager input, PointerEventKind kind)
    {
        foreach (ref readonly var pointerEvent in input.PointerEvents)
            if (pointerEvent.Kind == kind) return pointerEvent;
        throw new InvalidOperationException("no " + kind);
    }

    private static void Fingers()
    {
        var input = new InputManager();
        TouchFrame(input, happenings: [TouchEvent(7, TouchPhase.Down, 100, 100)]);
        Check(input.Touch.HasTouchscreen && input.Touch.FingersDown == 1 && input.Touch.TryGet(7, out var touch) && touch.Pressed && touch.IsMouse,
              "a finger touches, the first is the mouse");
        TouchFrame(input, happenings: [TouchEvent(7, TouchPhase.Move, 102, 100), TouchEvent(7, TouchPhase.Move, 104, 101)]);
        Check(input.Touch.TryGet(7, out touch) && !touch.Pressed && touch.Relative == new Vector2(4, 1) && Count(input, PointerEventKind.TouchMotion) == 1,
              "a frame's moving is one motion event a finger");
        TouchFrame(input, happenings: [TouchEvent(7, TouchPhase.Up, 104, 101)]);
        Check(input.Touch.TryGet(7, out touch) && touch.Released && input.Touch.FingersDown == 0 && Count(input, PointerEventKind.Tap) == 1,
              "lifted near where it touched: a tap, the finger kept for its last frame");
        TouchFrame(input, happenings: [TouchEvent(8, TouchPhase.Down, 106, 100), TouchEvent(8, TouchPhase.Up, 106, 100)]);
        Check(!input.Touch.TryGet(7, out _) && First(input, PointerEventKind.Tap).TapCount == 2, "soon and near: a double tap");

        TouchFrame(input, happenings: [TouchEvent(1, TouchPhase.Down, 0, 0)]);
        var longPresses = 0;
        const int HeldFrames = 40;
        for (var frame = 0; frame < HeldFrames; frame++)
        {
            TouchFrame(input);
            longPresses += Count(input, PointerEventKind.LongPress);
        }
        Check(longPresses == 1, "held still past half a second: a long press, said once");
        TouchFrame(input, happenings: [TouchEvent(1, TouchPhase.Up, 0, 0)]);
        Check(Count(input, PointerEventKind.Tap) == 0, "a long press is no tap");

        TouchFrame(input, happenings: [TouchEvent(2, TouchPhase.Down, 0, 300)]);
        TouchFrame(input, happenings: [TouchEvent(2, TouchPhase.Move, 50, 300)]);
        TouchFrame(input, happenings: [TouchEvent(2, TouchPhase.Move, 100, 300)]);
        TouchFrame(input, happenings: [TouchEvent(2, TouchPhase.Up, 100, 300)]);
        var swipe = First(input, PointerEventKind.Swipe);
        Check(swipe.SwipeDirection == SwipeDirection.Right && swipe.Start == new Vector2(0, 300) && swipe.Velocity.X > input.Touch.SwipeSpeed,
              "flicked far and fast: a swipe, " + swipe.Velocity);

        TouchFrame(input, happenings: [TouchEvent(3, TouchPhase.Down, 100, 100), TouchEvent(4, TouchPhase.Down, 200, 100)]);
        Check(input.Touch.TwoFingers.Active && input.Touch.TwoFingers.Factor == 1 && Count(input, PointerEventKind.Pinch) == 0, "a new pair says nothing yet");
        TouchFrame(input, happenings: [TouchEvent(3, TouchPhase.Move, 50, 100), TouchEvent(4, TouchPhase.Move, 250, 100)]);
        Check(Near(input.Touch.TwoFingers.Factor, 2) && Near(First(input, PointerEventKind.Pinch).Scale, 2) && Count(input, PointerEventKind.Pan) == 0,
              "spread to twice as far apart, the middle still: a pinch");
        TouchFrame(input, happenings: [TouchEvent(4, TouchPhase.Move, 150, 200)]);
        Check(input.Touch.TwoFingers.Rotation > 0 && Count(input, PointerEventKind.Rotate) == 1 && Count(input, PointerEventKind.Pan) == 1,
              "one finger moved round: they turned and their middle moved");
        TouchFrame(input, happenings: [TouchEvent(3, TouchPhase.Cancel, 50, 100)]);
        Check(Count(input, PointerEventKind.Tap) == 0 && First(input, PointerEventKind.Touch).Canceled, "canceled: nothing happens");
        TouchFrame(input, happenings: [TouchEvent(4, TouchPhase.Up, 150, 200)]);
        Check(Count(input, PointerEventKind.Tap) == 0 && !input.Touch.TwoFingers.Active, "a pair's finger is no tap");
    }

    private static void PointerEventsHeard()
    {
        var input = new InputManager();
        input.BeginFrame();
        input.Apply(ButtonEvent(MouseButton.Left, KeyAction.Press, 10, 20));
        input.Apply(CursorEvent(12, 20, 2, 0));
        input.Apply(CursorEvent(15, 24, 3, 4));
        input.Apply(new Event { Kind = EventKind.Scroll, Scroll = new ScrollData { Y = 2, Mods = Mods.Control } });
        var events = input.PointerEvents.ToArray();
        Check(events[0].IsPressed(MouseButton.Left) && events[0].Buttons == MouseButtons.Left && events[0].Position == new Vector2(10, 20),
              "a press, with what is held after it");
        Check(events.Count(pointerEvent => pointerEvent.Kind == PointerEventKind.MouseMotion) == 1 &&
              events.First(pointerEvent => pointerEvent.Kind == PointerEventKind.MouseMotion).Relative == new Vector2(5, 4),
              "the frame's moving is one motion");
        Check(First(input, PointerEventKind.Wheel).Relative.Y == 2 && Near(First(input, PointerEventKind.Pinch).Factor, 1.21f),
              "the wheel, and with Ctrl a pinch");
        Check(!input.Touch.TryGet(Touch.MouseAsFinger, out _), "the mouse is no finger unless asked");
        input.PointerHandled = true;
        input.BeginFrame();
        Check(input.PointerEvents.IsEmpty && !input.PointerHandled, "a new frame forgets the pointer's events and who took it");

        input.Apply(new Event { Kind = EventKind.Drop, Paths = new PathsData { X = 30, Y = 40 } });
        input.DropFiles(new FileDrop(["level.json"], new Vector2(1, 2)));
        input.AnswerDialog(new DialogAnswer(5, ["a.png", "b.png"]));
        input.AnswerDialog(new DialogAnswer(6, []));
        Check(input.Drops.Length == 2 && input.Drops[0].Position == new Vector2(30, 40) && input.Drops[1].Paths.Single() == "level.json",
              "drops, where they were let go");
        Check(input.TryGetDialogAnswer(5, out var chosen) && chosen.Length == 2 && input.TryGetDialogAnswer(6, out var cancelled) &&
              cancelled.Length == 0 && !input.TryGetDialogAnswer(7, out _), "dialog answers by id, a cancel among them");
        input.BeginFrame();
        Check(input.Drops.IsEmpty && input.DialogAnswers.IsEmpty, "a frame's only");

        const int Many = 40;
        for (var number = 0; number < Many; number++)
        {
            input.DropFiles(new FileDrop([$"{number}.png"], Vector2.Zero));
            input.Apply(ButtonEvent(MouseButton.Left, number % 2 == 0 ? KeyAction.Press : KeyAction.Release, 10, 20));
            input.Apply(KeyEvent(Key.A, number % 2 == 0 ? KeyAction.Press : KeyAction.Release));
        }
        Check(input.Drops.Length == Many && input.Drops[Many - 1].Paths.Single() == "39.png" && input.PointerEvents.Length == Many && input.Events.Length == 2 * Many,
              "none of a frame's many drops, clicks and keys is lost");

        var mouseTouch = new InputManager { Touch = { FromMouse = true } };
        mouseTouch.BeginFrame();
        mouseTouch.Apply(ButtonEvent(MouseButton.Left, KeyAction.Press, 10, 20));
        mouseTouch.Apply(CursorEvent(15, 24, 5, 4));
        Check(mouseTouch.Touch.TryGet(Touch.MouseAsFinger, out var mouseFinger) && mouseFinger.Position == new Vector2(15, 24) &&
              !mouseFinger.IsMouse, "the left button is a finger as well, when asked");
    }

    /// <summary>The project's idea of a gesture and of a stick at rest, and the player's own of the second.</summary>
    private static void HandsOfAProject()
    {
        var patient = new InputManager();
        new TouchSettings { LongPressDelay = 1, TapSlop = 50, DoubleTapDelay = 0.05f, SwipeDistance = 500 }.ApplyTo(patient);
        TouchFrame(patient, happenings: [TouchEvent(1, TouchPhase.Down, 0, 0)]);
        var longPresses = 0;
        const int HeldFrames = 40;
        for (var frame = 0; frame < HeldFrames; frame++)
        {
            TouchFrame(patient, happenings: [TouchEvent(1, TouchPhase.Move, frame, 0)]);
            longPresses += Count(patient, PointerEventKind.LongPress);
        }
        Check(longPresses == 0, "two thirds of a second are no long press where the project says a whole one");
        TouchFrame(patient, happenings: [TouchEvent(1, TouchPhase.Up, HeldFrames - 1, 0)]);
        Check(Count(patient, PointerEventKind.Tap) == 1 && Count(patient, PointerEventKind.Swipe) == 0, "nor does a trembling finger's straying keep it from tapping");
        for (var frame = 0; frame < 6; frame++) TouchFrame(patient);
        TouchFrame(patient, happenings: [TouchEvent(2, TouchPhase.Down, 0, 0), TouchEvent(2, TouchPhase.Up, 0, 0)]);
        Check(First(patient, PointerEventKind.Tap).TapCount == 1, "and a second tap comes too late for a double one");

        var input = new InputManager();
        new InputSettings { StickDeadzone = 0.4f, TriggerDeadzone = 0.3f }.ApplyTo(input);
        input.Actions["ui_right"].Deadzone = 0.1f;
        var axes = (float[])RestingAxes.Clone();
        axes[(int)GamepadAxis.LeftX] = 0.35f;
        axes[(int)GamepadAxis.LeftTrigger] = 0.35f;
        input.BeginFrame();
        input.Gamepads.ReadSlot(0, connected: true, 0, axes);
        input.UpdateActions();
        Check(input.Gamepads[0].LeftStick == Vector2.Zero && input.Gamepads[0].Axis(GamepadAxis.LeftTrigger) > 0 && input.Actions["ui_right"].IsDown,
              "the project's dead zones, and an action's own");
        try
        {
            input.Gamepads.PlayerStickDeadzone = 0.36f;
            input.Gamepads.PlayerTriggerDeadzone = 0.36f;
            input.UpdateActions();
            Check(input.Gamepads[0].Axis(GamepadAxis.LeftTrigger) == 0 && !input.Actions["ui_right"].IsDown, "a worn controller's player has a larger one, for actions too");
            input.Gamepads.PlayerStickDeadzone = 0.05f;
            input.UpdateActions();
            Check(input.Gamepads[0].LeftStick.X > 0 && input.Actions["ui_right"].IsDown, "or a smaller one");
            Check(CVars.Save().Contains("player_stick_deadzone"), "which is kept");
        }
        finally
        {
            input.Gamepads.PlayerStickDeadzone = input.Gamepads.PlayerTriggerDeadzone = null;
        }
        Check(input.Gamepads[0].LeftStick == Vector2.Zero && input.Gamepads.PlayerStickDeadzone is null, "until the player takes it back");
    }

    [Component(SnakeCaseFields = true)] internal struct Paddle { public AxisBinding Move; public float Speed; }

    private static void AxesAndWords()
    {
        var input = new InputManager();
        var move = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down).WithPadY(0);
        input.BeginFrame();
        input.Apply(KeyEvent(Key.S, KeyAction.Press));
        Check(input.AxisOf(move) == 1, "a key pushes one way");
        input.Apply(KeyEvent(Key.Up, KeyAction.Press));
        Check(input.AxisOf(move) == 0, "both ends held: a standstill");
        input.Apply(KeyEvent(Key.Down, KeyAction.Press));
        var axes = (float[])RestingAxes.Clone();
        axes[(int)GamepadAxis.LeftY] = 1;
        input.Gamepads.ReadSlot(0, connected: true, Gamepads.ButtonBit(GamepadButton.DpadDown), axes);
        Check(input.AxisOf(move) == 1 && input.AxisOf(AxisBinding.None) == 0, "held to the range; nothing bound reads nought");

        using var world = TestWorld();
        var paddle = world.Entities.Spawn(new Paddle { Move = move, Speed = 300 });
        Check(world.Entities.Get<Paddle>(paddle).Move.PadNegative == (byte)GamepadButton.DpadUp, "kept in a component");

        var jump = input.Actions.Add(new InputActionDefinition("jump", [InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A)]));
        input.Apply(KeyEvent(Key.E, KeyAction.Press));
        Check(jump.Describe() == "Space", "said as the keyboard's, the player on the keyboard");
        input.BeginFrame();
        input.Gamepads.ReadSlot(1, connected: true, Gamepads.ButtonBit(GamepadButton.B), RestingAxes);
        Check(jump.Describe() == "Pad A" && input.Actions.Add(new InputActionDefinition("none", [])).Describe() == "",
              "said as the controller's once the player picks one up");
    }
}
