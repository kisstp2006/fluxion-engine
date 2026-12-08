// SPDX-License-Identifier: BSD-3-Clause
// The input: edges for the frame and for the fixed steps, the mouse and the
// pointer, controllers with their dead zones, actions over all of them, the
// input map file as the Zig engine wrote it, and the application with a game
// state on the headless platform.
using System.Numerics;
using Fluxion.Core;
using Fluxion.Platform;

internal static partial class Program
{
    private const ushort NoButtons = 0;
    private static readonly float[] RestingAxes = new float[(int)GamepadAxis.RightTrigger + 1];

    private static Event KeyEvent(Key key, KeyAction action, Key? virtualKey = null) =>
        new() { Kind = EventKind.Key, Key = new KeyData { Key = key, VirtualKey = virtualKey ?? key, Action = action } };

    private static Event ButtonEvent(MouseButton button, KeyAction action, double x = 0, double y = 0, bool doubleClick = false) =>
        new() { Kind = EventKind.MouseButton, Button = new ButtonData { Button = button, Action = action, X = x, Y = y, DoubleClick = doubleClick } };

    private static Event CursorEvent(double x, double y, double movedX, double movedY) =>
        new() { Kind = EventKind.Cursor, Cursor = new CursorData { X = x, Y = y, Dx = movedX, Dy = movedY } };

    private static bool Near(float value, float expected) => MathF.Abs(value - expected) < Tolerance;

    private static void KeysAndButtons()
    {
        var input = new Input();
        input.BeginFrame();
        input.Apply(KeyEvent(Key.W, KeyAction.Press));
        input.Apply(KeyEvent(Key.A, KeyAction.Press, Key.Q));
        Check(input.IsDown(Key.W) && input.JustPressed(Key.W) && !input.JustReleased(Key.W), "a key down with its edge");
        Check(input.KeyAxis(Key.A, Key.D) == -1 && input.AnyKeyDown, "an axis from two keys");
        Check(!input.IsDown(Key.Unknown) && !input.JustPressed((Key)999), "keys out of range are never down");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.W, KeyAction.Repeat));
        Check(input.IsDown(Key.W) && !input.JustPressed(Key.W), "held, no new edge; a repeat is none");
        Check(input.Typed.Length == 1 && !input.Typed[0].IsCharacter && input.KeyEvents.Length == 1, "a repeat is typed, for text");
        input.Apply(new Event { Kind = EventKind.Char, Character = new CharData { Codepoint = 'é' } });
        Check(input.Typed.Length == 2 && input.Typed[1].Character == 'é', "characters typed in order");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.W, KeyAction.Release));
        Check(!input.IsDown(Key.W) && input.JustReleased(Key.W) && input.Typed.Length == 0, "released with its edge; a release types nothing");

        input.AreaOrigin = new Vector2(100, 50);
        input.AreaRatio = 0.5f;
        input.Apply(ButtonEvent(MouseButton.Right, KeyAction.Press, 300, 250, doubleClick: true));
        Check(input.IsDown(MouseButton.Right) && input.JustPressed(MouseButton.Right) && input.DoubleClicked(MouseButton.Right),
              "a mouse button, a double click");
        Check(input.PointerPosition == new Vector2(100, 100), "the pointer in the game area's pixels: " + input.PointerPosition);
        input.Apply(CursorEvent(320, 270, 20, 20));
        input.Apply(CursorEvent(340, 290, 20, 20));
        Check(input.PointerDelta == new Vector2(20, 20), "movement adds up over the frame, scaled to the area");
        input.PointerLocked = true;
        input.Apply(CursorEvent(0, 0, 4, 0));
        Check(input.PointerPosition == new Vector2(120, 120) && input.PointerDelta == new Vector2(22, 20), "a locked pointer only moves");
        input.Apply(new Event { Kind = EventKind.Scroll, Scroll = new ScrollData { Y = -1 } });
        Check(input.Wheel == new Vector2(0, -1), "the wheel");

        input.BeginFrame();
        input.Apply(new Event { Kind = EventKind.Focus, State = new StateData { Value = false } });
        Check(!input.Focused && !input.IsDown(Key.A) && input.JustReleased(Key.A) && input.JustReleased(MouseButton.Right),
              "losing the focus lets go of everything, with the edges");
        Check(input.PointerDelta == Vector2.Zero && input.Wheel == Vector2.Zero, "a new frame starts still");
        Check(InputBinding.OfKey(Key.Kp7).ToString() == "Keypad 7" && InputBinding.OfKey(Key.LeftShift).ToString() == "Left Shift" &&
              InputBinding.OfMouseButton(MouseButton.Button4).ToString() == "Mouse 4" &&
              InputBinding.OfPadButton(GamepadButton.Start, 1).ToString() == "Pad Start (pad 2)" &&
              InputBinding.OfPadAxis(GamepadAxis.LeftX, AxisDirection.Negative).ToString() == "Left Stick Left",
              "an input reads as a player would say it");
    }

    private static void Pads()
    {
        var input = new Input();
        input.BeginFrame();
        var axes = (float[])RestingAxes.Clone();
        axes[(int)GamepadAxis.LeftX] = 0.6f;
        axes[(int)GamepadAxis.LeftY] = 0.8f;
        axes[(int)GamepadAxis.RightTrigger] = 0.55f;
        input.ReadPad(1, connected: true, Input.PadButtonBit(GamepadButton.A), axes);
        Check(input.Pad(1).Connected && !input.Pad(0).Connected && input.AnyPad.Connected, "slots");
        Check(input.Pad(1).IsDown(GamepadButton.A) && input.AnyPad.JustPressed(GamepadButton.A) && input.LastDevice == InputDevice.Pad,
              "a button with its edge, any pad, and the player is on the controller");
        var stick = input.AnyPad.Stick(StickSide.Left);
        Check(Near(stick.Length(), 1) && Near(stick.X / stick.Y, 0.75f), "a full stick is length one, its direction kept: " + stick);
        Check(Near(input.Pad(1).Axis(GamepadAxis.RightTrigger), 0.5f), "a trigger past its dead zone is rescaled");

        axes[(int)GamepadAxis.LeftX] = 0.1f;
        axes[(int)GamepadAxis.LeftY] = 0.1f;
        input.BeginFrame();
        input.ReadPad(1, connected: true, NoButtons, axes);
        Check(input.AnyPad.Stick(StickSide.Left) == Vector2.Zero && input.Pad(1).JustReleased(GamepadButton.A), "a resting stick is still");
        input.BeginFrame();
        input.ReadPad(1, connected: false, NoButtons, RestingAxes);
        Check(!input.AnyPad.Connected && !input.AnythingHeld, "unplugged");
    }

    private static void Actions()
    {
        var input = new Input();
        Check(input.Actions.Count == InputActions.Builtin.Count && input.Actions.Find("ui_accept") != null, "the built-in actions are there");
        input.Actions.Reset([
            new InputActionDefinition("ui_accept", [InputBinding.OfKey(Key.J)]),
            new InputActionDefinition("jump", [InputBinding.OfKey(Key.Space), InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A)], 2),
            new InputActionDefinition("left", [InputBinding.OfKey(Key.A), InputBinding.OfPadAxis(GamepadAxis.LeftX, AxisDirection.Negative)]),
            new InputActionDefinition("right", [InputBinding.OfKey(Key.D)]),
            new InputActionDefinition("up", [InputBinding.OfKey(Key.W)]),
            new InputActionDefinition("down", [InputBinding.OfKey(Key.S)]),
            new InputActionDefinition("use", [InputBinding.OfKey(Key.E, physical: false)]),
        ]);
        var jump = input.Actions["jump"];
        Check(input.Actions["ui_accept"].Bindings.Single() == InputBinding.OfKey(Key.J), "a project's action takes the built-in one's place");
        Check(jump.Bindings.Count == 2 && Near(jump.Deadzone, 0.99f), "an input once; the dead zone held under one");
        Check(Throws<ArgumentException>(() => input.Actions.Add(new InputActionDefinition("jump", []))), "a name twice");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Press));
        var axes = (float[])RestingAxes.Clone();
        axes[(int)GamepadAxis.LeftX] = -0.75f;
        input.ReadPad(0, connected: true, Input.PadButtonBit(GamepadButton.A), axes);
        input.UpdateActions();
        var left = input.Actions["left"];
        Check(jump.IsDown && jump.JustPressed && jump.Strength == 1, "down by a key, with its edge");
        Check(Near(left.Strength, 0.5f) && Near(left.StrengthOffKeys, 0.5f), "a stick past the dead zone, rescaled: " + left.Strength);

        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Release));
        input.UpdateActions();
        Check(jump.IsDown && !jump.JustPressed && !jump.JustReleased, "held by the pad as the key goes: no edge");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.D, KeyAction.Press));
        input.Apply(KeyEvent(Key.D, KeyAction.Release));
        input.Apply(KeyEvent(Key.Q, KeyAction.Press, Key.E));
        input.UpdateActions();
        var right = input.Actions["right"];
        Check(!right.IsDown && right.JustPressed && right.JustReleased, "a tap inside one frame is a press and a release");
        Check(input.Actions["use"].IsDown, "a key that is not physical is where the layout puts it");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.D, KeyAction.Press));
        input.Apply(KeyEvent(Key.S, KeyAction.Press));
        input.UpdateActions();
        var walk = Input.ActionVector(left, right, input.Actions["up"], input.Actions["down"]);
        Check(Near(walk.Length(), 1) && walk.X > 0 && walk.Y > 0, "a direction no longer than one: " + walk);

        var use = input.Actions["use"];
        input.BeginFrame();
        input.Apply(KeyEvent(Key.Q, KeyAction.Release, Key.E));
        use.Press(0.25f);
        Check(use.IsDown && Near(use.Strength, 0.25f) && !use.JustPressed, "held from code as its key goes");
        use.Release();
        Check(!use.IsDown && use.JustReleased, "let go from code");
        Check(input.Actions.Remove("use") && !use.Alive && input.Actions.Find("use") == null, "taken out");
        input.Actions.Rename(jump, "leap");
        Check(input.Actions.Find("leap") == jump && input.Actions.Find("jump") == null, "renamed");
    }

    private static void FixedClock()
    {
        using var world = TestWorld();
        var input = world.Input;
        var jump = input.Actions.Add(new InputActionDefinition("jump", [InputBinding.OfKey(Key.Space)]));
        var keySteps = new List<bool>();
        var actionSteps = new List<bool>();
        var framePressed = false;
        world.AddSystem(Phase.Fixed, "step", seen =>
        {
            keySteps.Add(seen.Input.JustPressed(Key.Space));
            actionSteps.Add(jump.JustPressed);
        });
        world.AddSystem(Phase.Update, "frame", seen => framePressed = seen.Input.JustPressed(Key.Space) && jump.JustPressed);

        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Press));
        world.Step();
        Check(keySteps.SequenceEqual([true, false]) && actionSteps.SequenceEqual([true, false]), "the first fixed step hears the press, the next does not");
        Check(framePressed && input.Clock == InputClock.Frame, "the frame hears it after the steps");

        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Release));
        world.Paused = true;
        world.Step();
        world.Paused = false;
        keySteps.Clear();
        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Press));
        world.Time.Scale = 0;
        world.Step();
        Check(keySteps.Count == 0, "a stopped frame runs no step");
        world.Time.Scale = 1;
        input.BeginFrame();
        world.Step();
        Check(keySteps.SequenceEqual([false, false]), "and a press in a stopped frame does not reach the step after it");
    }

    // The file the Zig engine's Actions.write gives for these actions.
    private const string ZigInputMap = """
        {
          "fluxion_input_map": 1,
          "actions": [
            { "name": "jump", "bindings": [ { "type": "key", "key": "space" }, { "type": "pad_button", "button": "a" } ] },
            { "name": "move_left", "deadzone": 0.2, "bindings": [
              { "type": "key", "key": "a" },
              { "type": "pad_axis", "axis": "left_x", "direction": "negative", "pad": 1 },
            ] },
            // A player's own keys.
            { "name": "use", "bindings": [ { "type": "key", "key": "e", "physical": false }, { "type": "key", "key": "kp_7" },
              { "type": "key", "key": "0" }, { "type": "key", "key": "f5" }, { "type": "mouse_button", "button": "button_4" },
              { "type": "pad_button", "button": "dpad_up" }, { "type": "key", "key": "left_shift" } ] },
            { "name": "gone_in_this_build", "bindings": [] }
          ]
        }
        """;

    private static void InputMapFile()
    {
        var input = new Input();
        input.Actions.Reset([new("jump", []), new("move_left", []), new("use", [])]);
        Check(input.Actions.Read(ZigInputMap) == 3, "the actions this game has are taken; one it has not is passed over");
        var moveLeft = input.Actions["move_left"];
        Check(Near(moveLeft.Deadzone, 0.2f) && moveLeft.Bindings[1] == InputBinding.OfPadAxis(GamepadAxis.LeftX, AxisDirection.Negative, 1),
              "a dead zone, a stick's way and its pad");
        Check(input.Actions["use"].Bindings.SequenceEqual([
            InputBinding.OfKey(Key.E, physical: false), InputBinding.OfKey(Key.Kp7), InputBinding.OfKey(Key.D0), InputBinding.OfKey(Key.F5),
            InputBinding.OfMouseButton(MouseButton.Button4), InputBinding.OfPadButton(GamepadButton.DpadUp), InputBinding.OfKey(Key.LeftShift),
        ]), "every name as the Zig engine writes it");

        var written = input.Actions.Write();
        Check(written.Contains("\"kp_7\"") && written.Contains("\"physical\": false") && !written.Contains("\"physical\": true") &&
              !written.Contains("positive"), "written as Zig writes it, defaults left out");
        var again = new Input();
        again.Actions.Reset([new("jump", []), new("move_left", []), new("use", [])]);
        Check(again.Actions.Read(written) == input.Actions.Count && again.Actions.Write() == written, "read back the same");
        Check(Throws<FormatException>(() => again.Actions.Read("""{ "fluxion_input_map": 2, "actions": [] }""")), "another version is refused");
        Check(Throws<FormatException>(() => again.Actions.Read("""{ "actions": [ { "name": "jump", "bindings": [ { "type": "key", "key": "nope" } ] } ] }""")),
              "an unknown key is refused");
    }

    private sealed class MenuState(List<string> log) : GameState
    {
        public int InputFrames;

        protected override IEnumerable<InputActionDefinition> InputActions => [new("pause", [InputBinding.OfKey(Key.Escape)])];

        protected override void OnActivated()
        {
            log.Add("menu on, pause there: " + (Application.Input.Actions.Find("pause") != null));
            World.AddSystem(Phase.Update, "count", _ => log.Add("update"));
            Camera.Position = new Vector3(0, 0, 10);
            Camera.LookAt(Vector3.Zero, Vector3.UnitY);
        }

        protected override void ProcessInput()
        {
            InputFrames++;
            if (InputFrames == 2) Application.RequestQuit();
        }

        protected override void BeforeWorldUpdate() => log.Add("before");
        protected override void AfterWorldUpdate() => log.Add("after");
        protected override void OnDeactivated() => log.Add("menu off");
    }

    private sealed class LevelState(List<string> log) : GameState
    {
        protected override void OnActivated() => log.Add("level on, pause gone: " + (Application.Input.Actions.Find("pause") == null));
        protected override void OnDeactivated() => log.Add("level off");
    }

    private static void Application()
    {
        var log = new List<string>();
        var menu = new MenuState(log);
        using (var application = new GameApplication(new GameApplicationOptions { Backend = Backend.None, FixedFrameSeconds = FrameSeconds }))
        {
            Check(application.Context.Backend == Backend.None && application.Window == null, "headless: no window");
            application.SetState(menu);
            application.Run();
            Check(menu.InputFrames == 2 && application.QuitRequested, "frames run until the state asks to quit");
            Check(Near(Vector3.Distance(menu.Camera.Forward, -Vector3.UnitZ), 0) &&
                  Near(Vector3.Transform(Vector3.Zero, menu.Camera.ViewMatrix).Z, -10), "the camera looks at the origin from ten away");
            application.SetState(new LevelState(log));
        }
        Check(log.SequenceEqual(["menu on, pause there: True", "before", "update", "after", "before", "update", "after", "menu off",
                                 "level on, pause gone: True", "level off"]),
              "states start, run around their world, and go: " + string.Join(", ", log));
    }

    private static void InputAllocatesNothing()
    {
        using var world = TestWorld();
        var input = world.Input;
        var jump = input.Actions.Add(new InputActionDefinition("jump", [InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A)]));
        var presses = 0;
        world.AddSystem(Phase.Fixed, "jumper", _ => presses += jump.JustPressed ? 1 : 0);
        var press = KeyEvent(Key.Space, KeyAction.Press);
        var release = KeyEvent(Key.Space, KeyAction.Release);
        var moved = CursorEvent(10, 10, 1, 1);
        void Frame(int frame)
        {
            input.BeginFrame();
            input.Apply(frame % 2 == 0 ? press : release);
            input.Apply(moved);
            input.ReadPad(0, connected: true, NoButtons, RestingAxes);
            world.Step();
        }
        const int WarmUpFrames = 4, MeasuredFrames = 1000;
        for (var frame = 0; frame < WarmUpFrames; frame++) Frame(frame);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < MeasuredFrames; frame++) Frame(frame);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && presses == (WarmUpFrames + MeasuredFrames) / 2, $"input in a frame allocates nothing ({allocated} bytes, {presses} presses)");
    }
}
