// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Cards;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Plugins.UI;

namespace Fluxion.Samples.Tests;

/// <summary>A game without a window that is told what a player does.</summary>
internal sealed class PlayedGame(GameApplicationOptions options) : GameApplication(options)
{
    private const int Across = 4, MostSteps = 12;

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

    public void Point(Vector2 at)
    {
        HandleEvent(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = at.X, Y = at.Y } });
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

    public void Press(Key key)
    {
        foreach (var action in (KeyAction[])[KeyAction.Press, KeyAction.Release])
        {
            HandleEvent(new Event { Kind = EventKind.Key, Key = new KeyData { Key = key, Action = action } });
            RunFrame();
        }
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

    /// <summary>Goes by the arrows to a card, as they lie in rows.</summary>
    public void GoTo(IReadOnlyList<Card> cards, Card wanted, Action<Key> press)
    {
        var to = IndexOf(cards, card => card == wanted);
        for (var step = 0; step < MostSteps; step++)
        {
            var now = IndexOf(cards, card => card.Entity.UiHasFocus());
            if (now == to) return;
            press(now < 0 ? Key.Right : now / Across < to / Across ? Key.Down : now / Across > to / Across ? Key.Up : now < to ? Key.Right : Key.Left);
        }
        throw new InvalidOperationException($"{wanted.Entity.Name} was not come to");
    }

    private static int IndexOf(IReadOnlyList<Card> cards, Func<Card, bool> fits)
    {
        for (var at = 0; at < cards.Count; at++)
            if (fits(cards[at])) return at;
        return -1;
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
