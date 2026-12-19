// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Which mouse buttons are held, a bit each in <see cref="MouseButton"/>'s order.</summary>
[Flags]
public enum MouseButtons : byte
{
    None = 0,
    Left = 1 << (int)MouseButton.Left,
    Right = 1 << (int)MouseButton.Right,
    Middle = 1 << (int)MouseButton.Middle,
    Button4 = 1 << (int)MouseButton.Button4,
    Button5 = 1 << (int)MouseButton.Button5,
    Button6 = 1 << (int)MouseButton.Button6,
    Button7 = 1 << (int)MouseButton.Button7,
    Button8 = 1 << (int)MouseButton.Button8,
}

public enum PointerEventKind : byte
{
    /// <summary>A mouse button pressed or let go: <see cref="PointerEvent.Button"/>, <see cref="PointerEvent.Pressed"/>.</summary>
    MouseButton,
    /// <summary>The pointer moved: one a frame, with the frame's moving added up in <see cref="PointerEvent.Relative"/>.</summary>
    MouseMotion,
    /// <summary>The wheel turned by <see cref="PointerEvent.Relative"/> notches, up and right positive.</summary>
    Wheel,
    /// <summary>A finger touched or was lifted.</summary>
    Touch,
    /// <summary>A finger moved: one a frame for each finger, with its moving added up.</summary>
    TouchMotion,
    /// <summary>A finger touched and was lifted soon, near where it touched; <see cref="PointerEvent.TapCount"/> in a row.</summary>
    Tap,
    /// <summary>A finger held still long enough: said once, while it is still down.</summary>
    LongPress,
    /// <summary>A finger flicked across the screen: lifted far from where it touched, going fast.</summary>
    Swipe,
    /// <summary>Two fingers spread apart or drew together, or the wheel turned with Ctrl.</summary>
    Pinch,
    /// <summary>Two fingers moved across the screen together.</summary>
    Pan,
    /// <summary>Two fingers turned about each other.</summary>
    Rotate,
}

public enum SwipeDirection : byte { Left, Right, Up, Down }

/// <summary>One thing the pointer or the fingers did this frame, oldest first in <see cref="InputManager.PointerEvents"/>:
/// what picking hands to whatever is under it. <see cref="Kind"/> says which of the rest is filled; positions are in
/// the game area's pixels, and for two fingers' gestures <see cref="Position"/> is halfway between them.</summary>
public readonly record struct PointerEvent
{
    public PointerEventKind Kind { get; init; }
    public Vector2 Position { get; init; }
    /// <summary>How far the pointer, the finger or two fingers' middle moved; the notches for the wheel.</summary>
    public Vector2 Relative { get; init; }
    public MouseButton Button { get; init; }
    /// <summary>Going down, or a finger touching; false as it comes up.</summary>
    public bool Pressed { get; init; }
    /// <summary>The second press of a double click, by the system's rule.</summary>
    public bool DoubleClick { get; init; }
    /// <summary>The mouse buttons held after it.</summary>
    public MouseButtons Buttons { get; init; }
    public Mods Mods { get; init; }
    /// <summary>Which finger: the same number from the frame it touches to the frame it is lifted.</summary>
    public uint Finger { get; init; }
    /// <summary>Lifted by the system rather than the player: whatever the finger was doing should not happen.</summary>
    public bool Canceled { get; init; }
    /// <summary>How hard a finger presses, from nought to one.</summary>
    public float Pressure { get; init; }
    /// <summary>1 for a tap, 2 for a double tap, and on.</summary>
    public int TapCount { get; init; }
    /// <summary>Where a swipe's finger touched.</summary>
    public Vector2 Start { get; init; }
    /// <summary>How fast a swipe's finger was going, in pixels a second.</summary>
    public Vector2 Velocity { get; init; }
    public SwipeDirection SwipeDirection { get; init; }
    /// <summary>How much farther apart a pinch's fingers are than at the last one: what a zoom is multiplied by.</summary>
    public float Factor { get; init; }
    /// <summary>How much farther apart they are than when the pinch began.</summary>
    public float Scale { get; init; }
    /// <summary>Radians turned since the last one, clockwise on the screen positive.</summary>
    public float Angle { get; init; }
    /// <summary>Radians turned since the second finger touched.</summary>
    public float TotalAngle { get; init; }

    /// <summary>Whether it is the pointer's own (a button, its motion, the wheel) rather than a finger's.</summary>
    public bool FromMouse => Kind is PointerEventKind.MouseButton or PointerEventKind.MouseMotion or PointerEventKind.Wheel;

    /// <summary>Whether it is about one finger: touching, moving, or one finger's gesture.</summary>
    public bool HasFinger => Kind is PointerEventKind.Touch or PointerEventKind.TouchMotion or PointerEventKind.Tap or
                                     PointerEventKind.LongPress or PointerEventKind.Swipe;

    public bool IsPressed(MouseButton button) => Kind == PointerEventKind.MouseButton && Pressed && Button == button;
    public bool IsReleased(MouseButton button) => Kind == PointerEventKind.MouseButton && !Pressed && Button == button;

    /// <summary>The same event with its place somewhere else: an entity's own space.</summary>
    public PointerEvent At(Vector2 place) => this with { Position = place };
}

/// <summary>Files let go over the window, and where, in the game area's pixels.</summary>
public readonly record struct FileDrop(string[] Paths, Vector2 Position);

/// <summary>What a file or folder dialog came back with: the id it was opened with, and its paths, none when it was
/// cancelled.</summary>
public readonly record struct DialogAnswer(uint Dialog, string[] Paths);
