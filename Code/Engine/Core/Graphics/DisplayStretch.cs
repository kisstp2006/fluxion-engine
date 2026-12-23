// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>How a game made at one size is shown in a window of another.</summary>
public enum StretchMode : byte
{
    /// <summary>The game is as big as the window: a bigger one shows more.</summary>
    Disabled,
    /// <summary>The 2D world and the interface are laid out at the game's size and drawn at the window's, scaled: sharp at
    /// any size.</summary>
    Canvas,
    /// <summary>Everything is drawn at the game's size, and the picture is scaled: pixel art stays pixels.</summary>
    Picture,
}

/// <summary>What gives way where the window has another shape than the game.</summary>
public enum StretchAspect : byte
{
    /// <summary>Nothing: bars fill what the window has to spare.</summary>
    Keep,
    /// <summary>The view: it grows the long way, and shows more.</summary>
    Expand,
    /// <summary>The height: a taller window shows more, a wider one has bars.</summary>
    KeepWidth,
    /// <summary>The width: a wider window shows more, a taller one has bars.</summary>
    KeepHeight,
}

public enum StretchScaling : byte
{
    /// <summary>As large as fits.</summary>
    Fractional,
    /// <summary>A whole number of times, so that every pixel of pixel art is the same size.</summary>
    Integer,
}

/// <summary>A game made at <see cref="Width"/> by <see cref="Height"/> pixels, fitted into a window of any size. Set on
/// <see cref="GraphicsDevice.Stretch"/>, or in the project file's <c>display</c> section.
/// <code>
/// // Pixel art, 320 by 180, in whole steps:
/// graphics.Stretch = new DisplayStretch { Mode = StretchMode.Picture, Scaling = StretchScaling.Integer, Width = 320, Height = 180 };
/// </code></summary>
public readonly record struct DisplayStretch
{
    private const float LeastScale = 0.01f;

    public DisplayStretch() { }

    public StretchMode Mode { get; init; }
    public StretchAspect Aspect { get; init; }
    public StretchScaling Scaling { get; init; }
    /// <summary>How big the game is drawn on top of that: two shows half as much, twice the size.</summary>
    public float Scale { get; init; } = 1;
    public uint Width { get; init; }
    public uint Height { get; init; }

    /// <summary>Where the game is in a window <paramref name="windowWidth"/> by <paramref name="windowHeight"/>, and the
    /// size it is drawn at.</summary>
    public GameArea AreaIn(uint windowWidth, uint windowHeight)
    {
        if (Mode == StretchMode.Disabled || Width == 0 || Height == 0 || windowWidth == 0 || windowHeight == 0) return GameArea.Whole(windowWidth, windowHeight);
        var window = new Vector2(windowWidth, windowHeight);
        // Drawn some times as big is made that much smaller.
        var made = new Vector2(Width, Height) / Math.Max(Scale, LeastScale);
        var (across, down) = (window.X / made.X, window.Y / made.Y);
        var scale = Math.Min(across, down);
        if (Scaling == StretchScaling.Integer && scale >= 1) scale = MathF.Floor(scale);
        var room = window / scale;
        var widens = Aspect == StretchAspect.Expand || (Aspect == StretchAspect.KeepHeight && across >= down);
        var heightens = Aspect == StretchAspect.Expand || (Aspect == StretchAspect.KeepWidth && down >= across);
        var seen = new Vector2(widens ? Math.Max(made.X, room.X) : made.X, heightens ? Math.Max(made.Y, room.Y) : made.Y);
        var shown = Round(seen * scale);
        var corner = new Vector2(MathF.Floor((window.X - shown.X) / 2), MathF.Floor((window.Y - shown.Y) / 2));
        var drawn = Mode == StretchMode.Canvas ? shown : Round(seen);
        return new GameArea((uint)drawn.X, (uint)drawn.Y, Mode == StretchMode.Canvas ? scale : 1, new Viewport(corner.X, corner.Y, shown.X, shown.Y));
    }

    private static Vector2 Round(Vector2 size) => new(Math.Max(MathF.Round(size.X), 1), Math.Max(MathF.Round(size.Y), 1));
}

/// <summary>What the game is laid out and drawn at, and where it is shown.</summary>
/// <param name="Width">The pixels it is drawn at: what the interface is laid out in, the cameras' views are as large as,
/// and the pointer is placed in.</param>
/// <param name="Scale">What the 2D world and the interface are drawn larger by: the canvas's scale. A picture is scaled
/// whole instead, and has one.</param>
/// <param name="Shown">Its place in the window, in the window's pixels.</param>
public readonly record struct GameArea(uint Width, uint Height, float Scale, Viewport Shown)
{
    internal static GameArea Whole(uint width, uint height) => new(width, height, 1, new Viewport(0, 0, width, height));

    /// <summary>Whether it is the whole of a window that large, pixel for pixel, and so is drawn straight into it.</summary>
    internal bool Fills(uint width, uint height) =>
        Shown.X == 0 && Shown.Y == 0 && Width == width && Height == height && Shown.Width == width && Shown.Height == height;

    /// <summary>How many of its pixels one of the window's is.</summary>
    public float Ratio => Width / Shown.Width;

    /// <summary>A point of the window in the area's pixels, and back.</summary>
    public Vector2 FromWindow(Vector2 point) => (point - new Vector2(Shown.X, Shown.Y)) * Ratio;

    public Vector2 ToWindow(Vector2 point) => point / Ratio + new Vector2(Shown.X, Shown.Y);
}
