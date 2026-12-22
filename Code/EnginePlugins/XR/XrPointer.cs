// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Platform;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>
/// The hand that points, as the game's mouse: where its ray meets the screen is the pointer, its trigger the left button
/// and its grip the right. The hand that pulled its trigger last is the one. In a 3D game the buttons are heard off the
/// screen too, with the pointer outside it, so that what the mouse does in the world the trigger does.
/// </summary>
internal sealed class XrPointer(GameApplication application, XrSettings settings)
{
    /// <summary>The pointer's place while the hand points past the screen.</summary>
    private static readonly Vector2 Outside = new(-1, -1);
    /// <summary>A second press this soon after the first, this near it in pixels, is a double click.</summary>
    private const double DoubleClickSeconds = 0.4;
    private const float DoubleClickReach = 16;

    private readonly bool[] _pulled = new bool[XrControllers.HandCount];
    private bool _left, _right;
    private Vector2 _at = Outside, _clickedAt;
    private long _clickedWhen;

    /// <summary>The hand that points.</summary>
    public XrHand Hand { get; private set; } = XrHand.Right;

    /// <summary>Whether it points at the screen, and where, in the picture's pixels.</summary>
    public bool OnScreen { get; private set; }
    public Vector2 At => _at;

    /// <summary>Moves the pointer, or the held <paramref name="screen"/>, with the hands of this frame,
    /// <paramref name="seconds"/> after the last.</summary>
    public void Update(XrHeadset headset, XrScreen screen, float seconds)
    {
        var pulledNow = false;
        for (var hand = XrHand.Left; hand <= XrHand.Right; hand++)
        {
            ref var pulled = ref _pulled[(int)hand];
            var before = pulled;
            pulled = XrControllers.IsPressed(headset.Hand(hand).Trigger, before);
            if (!pulled || before || _left || _right || screen.IsHeld) continue;
            (Hand, pulledNow) = (hand, true);
        }
        var held = headset.Hand(Hand);
        if (screen.IsHeld)
        {
            if (held.AimTracked && _pulled[(int)Hand]) screen.Drag(held.Aim, held.Stick, seconds);
            else screen.LetGo();
            return;
        }
        if (pulledNow && held.AimTracked && screen.TryHold(held.Aim)) return;
        if (settings.ControllersAsMouse) MoveMouse(held, screen);
    }

    /// <summary>Lets go of everything: the headset no longer shows the game.</summary>
    public void LetGo()
    {
        Press(MouseButton.Left, ref _left, false);
        Press(MouseButton.Right, ref _right, false);
        Array.Clear(_pulled);
        OnScreen = false;
    }

    private void MoveMouse(in XrHandInput held, XrScreen screen)
    {
        var share = Vector2.Zero;
        OnScreen = held.AimTracked && screen.TryPoint(held.Aim, out share, out _);
        // A drag that leaves the screen goes on along its edge.
        var follows = OnScreen || (_left || _right) && held.AimTracked && share != Vector2.Zero;
        var size = new Vector2(settings.ScreenPixelsAcross, settings.ScreenPixelsDown);
        MoveTo(follows ? Vector2.Clamp(share, Vector2.Zero, Vector2.One) * size : Outside);
        var heard = OnScreen || !screen.IsBig;
        Press(MouseButton.Left, ref _left, _pulled[(int)Hand] && (_left || heard));
        Press(MouseButton.Right, ref _right, XrControllers.IsPressed(held.Squeeze, _right) && (_right || heard));
    }

    private void MoveTo(Vector2 at)
    {
        if (at == _at) return;
        var moved = at == Outside || _at == Outside ? Vector2.Zero : at - _at;
        _at = at;
        application.Send(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = at.X, Y = at.Y, Dx = moved.X, Dy = moved.Y } });
    }

    private void Press(MouseButton button, ref bool down, bool now)
    {
        if (now == down) return;
        down = now;
        var doubled = false;
        if (now && button == MouseButton.Left)
        {
            doubled = System.Diagnostics.Stopwatch.GetElapsedTime(_clickedWhen).TotalSeconds < DoubleClickSeconds && Vector2.Distance(_at, _clickedAt) < DoubleClickReach;
            (_clickedWhen, _clickedAt) = (doubled ? 0 : System.Diagnostics.Stopwatch.GetTimestamp(), _at);
        }
        application.Send(new Event
        {
            Kind = EventKind.MouseButton,
            Button = new ButtonData { Button = button, Action = now ? KeyAction.Press : KeyAction.Release, X = _at.X, Y = _at.Y, DoubleClick = doubled },
        });
    }
}
