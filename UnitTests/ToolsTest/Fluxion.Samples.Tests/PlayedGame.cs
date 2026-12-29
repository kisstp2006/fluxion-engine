// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Plugins.UI;

namespace Fluxion.Samples.Tests;

/// <summary>A game without a window that is told what a player does.</summary>
internal sealed class PlayedGame(GameApplicationOptions options) : GameApplication(options)
{
    /// <summary>The main scene is opened by the first frame, and its things are laid out by the second.</summary>
    public void Start()
    {
        SetState(new OpensMainScene());
        Frames(10);
    }

    /// <summary>What a game is in that sets no state of its own.</summary>
    private sealed class OpensMainScene : GameState
    {
        protected override void OnActivated() => LoadScene(Application.MainScene!);
    }

    public void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++) RunFrame();
    }

    private Vector2 _pointer;

    /// <summary>Moves the mouse there as a hand does: how far it went is told too, so that what is pulled along comes along.</summary>
    public void Point(Vector2 at)
    {
        var way = at - _pointer;
        Send(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = at.X, Y = at.Y, Dx = way.X, Dy = way.Y } });
        _pointer = at;
        RunFrame();
    }

    public void Click(Entity control)
    {
        if (!control.TryGetUiRect(out var box)) throw new InvalidOperationException($"{control.Name} is not shown");
        var middle = new Vector2(box.X + box.Z / 2, box.Y + box.W / 2);
        Point(middle);
        foreach (var action in (KeyAction[])[KeyAction.Press, KeyAction.Release])
        {
            HandleEvent(new Event { Kind = EventKind.MouseButton, Button = new ButtonData { X = middle.X, Y = middle.Y, Button = MouseButton.Left, Action = action } });
            RunFrame();
        }
    }

    /// <summary>Turns the wheel by so many notches, away from the hand where they are more than nought.</summary>
    public void Wheel(float notches)
    {
        Send(new Event { Kind = EventKind.Scroll, Scroll = new ScrollData { Y = notches } });
        RunFrame();
    }

    /// <summary>Presses the left mouse button where the pointer is, or lets go of it.</summary>
    public void Button(KeyAction action)
    {
        var at = Input.Mouse.Position;
        Send(new Event { Kind = EventKind.MouseButton, Button = new ButtonData { X = at.X, Y = at.Y, Button = MouseButton.Left, Action = action } });
        RunFrame();
    }

    public void Press(Key key)
    {
        Down(key);
        RunFrame();
        Up(key);
        RunFrame();
    }

    /// <summary>Holds keys down for so many frames.</summary>
    public void Hold(int frames, params ReadOnlySpan<Key> keys)
    {
        foreach (var key in keys) Down(key);
        Frames(frames);
        foreach (var key in keys) Up(key);
        RunFrame();
    }

    public void Down(Key key) => Say(key, KeyAction.Press);
    public void Up(Key key) => Say(key, KeyAction.Release);

    /// <summary>Heard within the next frame, as a real key is: what is heard before a frame begins has no edge for its scripts.</summary>
    private void Say(Key key, KeyAction action) => Send(new Event { Kind = EventKind.Key, Key = new KeyData { Key = key, Action = action } });

    /// <summary>Runs frames until something holds, and says so when it does not within the time.</summary>
    public void Until(Func<bool> holds, string what, int mostFrames = 1200)
    {
        var frame = 0;
        while (!holds() && frame++ < mostFrames) RunFrame();
        Check.True(holds(), what);
    }

    /// <summary>What does the same on a gamepad as a key does.</summary>
    public void PressPad(Key key)
    {
        var button = key switch
        {
            Key.Left => GamepadButton.DpadLeft,
            Key.Right => GamepadButton.DpadRight,
            Key.Up => GamepadButton.DpadUp,
            Key.Down => GamepadButton.DpadDown,
            _ => GamepadButton.A,
        };
        foreach (var isDown in (bool[])[true, false])
        {
            var held = new PadReading { Connected = true };
            held.Hold(button, isDown);
            Input.Gamepads.ReadHeadset(held);
            RunFrame();
        }
    }

    public void Picture(string? folder, string name)
    {
        if (folder is not null) Graphics!.SaveCapture(Path.Combine(folder, name + ".png"));
    }
}

internal static class Check
{
    public static int Count { get; private set; }

    public static void True(bool holds, string what)
    {
        if (!holds) throw new InvalidOperationException(what);
        Count++;
        Console.WriteLine("good  " + what);
    }
}
