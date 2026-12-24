// SPDX-License-Identifier: MIT OR Apache-2.0
// The player's own inputs: put over the game's, kept through a state's change and
// a newer version of the game, written and read back; and a menu that waits for
// the next key, button or push of a stick.
using Fluxion.Core.Files;

internal static partial class Program
{
    private static readonly InputActionDefinition[] PlayerGame =
    [
        new("jump", [InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A)]),
        new("left", [InputBinding.OfKey(Key.A), InputBinding.OfKey(Key.Left)]),
        new("second_fire", [InputBinding.OfPadButton(GamepadButton.X, pad: 1)]),
    ];

    private static void PlayerInputs()
    {
        var input = new InputManager();
        input.Actions.Reset(PlayerGame);
        var player = input.Actions.Player;
        var (jump, left) = (input.Actions["jump"], input.Actions["left"]);
        InputBinding key(Key named) => InputBinding.OfKey(named);

        Check(player.Replace(left, key(Key.A), key(Key.J)) && left.Bindings.SequenceEqual([key(Key.J), key(Key.Left)]), "a key in the place of another");
        Check(player.Replace(left, key(Key.J), key(Key.K)) && left.Bindings[0] == key(Key.K), "changed again, at its place still");
        Check(!player.Replace(left, key(Key.A), key(Key.B)) && !player.Add(left, key(Key.K)), "only what it has gives way, and nothing is there twice");
        Check(player.Replace(left, key(Key.K), key(Key.A)) && !player.AnyChanged, "put back by hand, it is unchanged");
        Check(player.Add(jump, key(Key.W)) && player.Remove(jump, key(Key.Space)) && jump.Bindings.Count == 2 && player.IsChanged(jump) && !player.IsChanged(left),
              "one more and one less");
        player.Replace(input.Actions["second_fire"], InputBinding.OfPadButton(GamepadButton.X, 1), InputBinding.OfPadButton(GamepadButton.B));
        Check(input.Actions["second_fire"].Bindings.Single() == InputBinding.OfPadButton(GamepadButton.B, 1), "a slot stays the game's to choose");

        // Another state, and a newer version of the game: a pad's button more for jump, and an action more.
        var written = player.Write();
        Check(!written.Contains("\"pad\": 1,") && written.Split("\"pad\": 1").Length == 2, "the slot is written with the game's input alone: " + written);
        input.Actions.Reset([PlayerGame[0] with { Bindings = [.. PlayerGame[0].Bindings, InputBinding.OfPadButton(GamepadButton.Y)] }, new("crouch", [key(Key.C)])]);
        Check(input.Actions["jump"].Bindings.SequenceEqual([InputBinding.OfPadButton(GamepadButton.A), InputBinding.OfPadButton(GamepadButton.Y), key(Key.W)]),
              "the player's changes go over what a new state gives");
        Check(input.Actions["crouch"].Bindings.Single() == key(Key.C) && player.Write() == written, "a new action has its own, and one not here now is kept");

        var again = new InputManager();
        Check(again.Actions.Player.Read(written).Count == 0, "read before the game has its actions");
        again.Actions.Reset(PlayerGame);
        Check(again.Actions["second_fire"].Bindings.Single().Pad == 1 && again.Actions.Player.Write() == written, "read back the same");
        var problems = again.Actions.Player.Read("""{ "actions": { "jump": [ { "to": { "type": "key", "key": "nope" } }, { "to": { "type": "key", "key": "t" } } ] } }""");
        Check(problems.Count == 1 && again.Actions["jump"].Bindings.Count == 3, "a change that cannot be read is named and the others taken");
        again.Actions.Player.Reset(again.Actions["jump"]);
        Check(again.Actions["jump"].Bindings.SequenceEqual(PlayerGame[0].Bindings) && !again.Actions.Player.AnyChanged, "one action as the game has it");
        player.ResetAll();
        Check(input.Actions["jump"].Bindings.Count == 3 && !player.AnyChanged, "and every action");

        // A game that gives its inputs in code, after the player's were read.
        again = new InputManager();
        again.Actions.Player.Read("""{ "actions": { "dash": [ { "from": { "type": "key", "key": "e" }, "to": { "type": "key", "key": "f" } } ] } }""");
        var dash = again.Actions.Add(new InputActionDefinition("dash", []));
        Check(dash.Bind(key(Key.E)) && !dash.Bind(key(Key.E)) && dash.Bindings.SequenceEqual([key(Key.F)]), "what the player put in the place of an input goes over one bound in code");
        dash.UnbindAll();
        dash.Bind(key(Key.E));
        Check(dash.Bindings.SequenceEqual([key(Key.F)]) && again.Actions.Player.IsChanged(dash), "and over one bound again");
        dash.Bind(key(Key.F));
        again.Actions.Player.Reset(dash);
        Check(dash.Bindings.SequenceEqual([key(Key.E), key(Key.F)]) && dash.Unbind(key(Key.F)) && !dash.Unbind(key(Key.F)), "and without the player's, the game's own are all there");
    }

    private static void PlayerInputsKept()
    {
        var options = Headless(ProjectWith("inputs", """{ "fluxion_project": 2 }"""), NewFolder("inputs-player"));
        using (var application = new GameApplication(options)) application.SetState(new Jumping());
        Check(!File.Exists(Path.Combine(options.UserRoot!, "input.json")), "a player who changes nothing has no file");
        using (var application = new GameApplication(options))
        {
            application.SetState(new Jumping());
            application.Input.Actions.Player.Replace(application.Input.Actions["jump"], InputBinding.OfKey(Key.J), InputBinding.OfKey(Key.U));
            application.SetState(new Jumping());
            Check(application.Input.Actions["jump"].Bindings.Single() == InputBinding.OfKey(Key.U), "kept as the state changes");
        }
        using (var application = new GameApplication(options))
        {
            application.SetState(new Jumping());
            Check(application.Input.Actions["jump"].Bindings.Single() == InputBinding.OfKey(Key.U), "and in the next run");
        }
        File.WriteAllText(Path.Combine(options.UserRoot!, "input.json"), "{ broken");
        using (var application = new GameApplication(options)) Check(application.SettingsProblems.Count == 1, "a broken file is named and does not stop the game");
    }

    private static void WaitsForAKey()
    {
        const float Second = 1;
        var input = new InputManager();
        input.Actions.Reset([new("jump", [InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A), InputBinding.OfPadAxis(GamepadAxis.LeftY)]),
                             new("say", [InputBinding.OfKey(Key.Q, physical: false)])]);
        var jump = input.Actions["jump"];
        void Frame(params Event[] events)
        {
            input.BeginFrame();
            foreach (var happened in events) input.Apply(happened);
            input.Track(Second);
            input.UpdateActions();
        }

        Frame(KeyEvent(Key.Enter, KeyAction.Press));
        var listening = input.Listen(seconds: 5);
        input.UpdateActions();
        Check(!listening.Finished && input.IsListening, "the key that began it is no answer");
        Frame(KeyEvent(Key.Enter, KeyAction.Release));
        Frame(KeyEvent(Key.Space, KeyAction.Press));
        Check(listening is { Finished: true, Binding: { } } && listening.Binding == InputBinding.OfKey(Key.Space), "the next key is");
        Check(listening.UsedBy.Contains(jump) && !jump.IsDown && !jump.JustPressed && input.KeyboardHandled, "whose key it is, and it does not jump");
        Frame();
        Check(!jump.IsDown, "nor while it is held");
        Frame(KeyEvent(Key.Space, KeyAction.Release));
        Check(!input.IsListening && !jump.JustPressed, "let go, the actions are back");
        Frame(KeyEvent(Key.Space, KeyAction.Press));
        Check(jump.JustPressed, "and hear the next press");
        Frame(KeyEvent(Key.Space, KeyAction.Release));

        listening = input.Listen();
        Frame(KeyEvent(Key.A, KeyAction.Press, Key.Q));
        Check(listening.Binding == InputBinding.OfKey(Key.A) && listening.UsedBy.Single().Name == "say", "a key by its place, with the letter another action goes by");
        Frame(KeyEvent(Key.A, KeyAction.Release, Key.Q));

        listening = input.Listen();
        Frame(KeyEvent(Key.Escape, KeyAction.Press));
        Check(listening is { Finished: true, Binding: null } && !input.Actions["ui_cancel"].IsDown, "cancelled, and the menu stays");
        Frame(KeyEvent(Key.Escape, KeyAction.Release));

        listening = input.Listen(seconds: 2);
        Frame();
        Check(!listening.Finished && Near(listening.SecondsLeft, 1), "the time runs");
        Frame();
        Check(listening is { Finished: true, Binding: null } && !input.IsListening, "and runs out");

        var axes = (float[])RestingAxes.Clone();
        axes[(int)GamepadAxis.LeftY] = 1;
        input.Gamepads.ReadSlot(2, connected: true, NoButtons, axes);
        listening = input.Listen(only: InputDevice.Pad);
        Frame(KeyEvent(Key.T, KeyAction.Press), ButtonEvent(MouseButton.Left, KeyAction.Press));
        Check(!listening.Finished, "only a controller is asked, and a stick pushed all along is no answer");
        input.Gamepads.ReadSlot(2, connected: true, NoButtons, RestingAxes);
        Frame();
        input.Gamepads.ReadSlot(2, connected: true, NoButtons, axes);
        Frame();
        Check(listening.Binding == InputBinding.OfPadAxis(GamepadAxis.LeftY) && listening.UsedBy.Contains(jump), "pushed anew, it is, for any controller");
        input.Gamepads.ReadSlot(2, connected: true, NoButtons, RestingAxes);
        Frame();

        listening = input.Listen();
        Frame(ButtonEvent(MouseButton.Right, KeyAction.Press));
        Check(listening.Binding == InputBinding.OfMouseButton(MouseButton.Right) && input.PointerHandled && !listening.UsedBy.Any(), "a mouse button, which nothing has yet");
        listening = input.Listen();
        listening.Cancel();
        Check(listening.Finished && !input.IsListening, "taken back by the menu");
    }
}
