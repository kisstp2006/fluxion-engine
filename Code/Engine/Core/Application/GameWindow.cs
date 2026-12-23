// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Project;
using Fluxion.Image;
using Fluxion.Platform;

namespace Fluxion.Core.Application;

/// <summary>Gives the platform's window what the project's <see cref="DisplaySettings"/> ask of it.</summary>
internal static class GameWindow
{
    /// <summary>The sides a window's icon is made at: a title bar's, a task bar's, a large icon's, and the largest the
    /// system shows.</summary>
    private static readonly int[] IconSides = [16, 32, 48, 256];
    /// <summary>What a title bar needs above the window's content, so that it can always be taken hold of.</summary>
    private const int TitleBarRoom = 32;
    private const int BytesPerPixel = 4;

    /// <summary>All that is set while the window is still hidden.</summary>
    public static void Place(Context context, Window window, DisplaySettings display)
    {
        if (display.AlwaysOnTop) window.Topmost = true;
        if (display.MinWidth > 0 || display.MinHeight > 0) window.SetSizeLimits(display.MinWidth, display.MinHeight);
        if (display.Mode is WindowMode.Maximized) return;
        if (display.InitialPosition == WindowPlacement.Absolute)
        {
            window.SetPosition((int)display.Position.X, (int)display.Position.Y);
            return;
        }
        var monitors = context.Monitors;
        var screen = ScreenOf(context, display);
        if ((uint)screen >= (uint)monitors.Length) return;
        var room = monitors[screen].WorkArea;
        var (width, height) = window.Size;
        var titleBar = display.Borderless ? 0 : TitleBarRoom;
        window.SetPosition(room.X + ((int)room.Width - (int)width) / 2, Math.Max(room.Y + ((int)room.Height - (int)height) / 2, room.Y + titleBar));
    }

    private static int ScreenOf(Context context, DisplaySettings display) =>
        display.InitialPosition == WindowPlacement.CenterOfPrimaryScreen ? context.PrimaryMonitor : display.Screen;

    /// <summary>The mode a shown window goes into.</summary>
    public static void Enter(Context context, Window window, DisplaySettings display)
    {
        switch (display.Mode)
        {
            case WindowMode.Minimized:
                window.Iconify();
                break;
            case WindowMode.Fullscreen:
                window.Fullscreen = new Fullscreen { Kind = FullscreenKind.Borderless, Monitor = ScreenIn(context, window) };
                break;
            case WindowMode.ExclusiveFullscreen:
                var screen = ScreenIn(context, window);
                var now = context.Monitors[(int)screen].Current;
                var (width, height) = display.WindowSize;
                window.Fullscreen = new Fullscreen { Kind = FullscreenKind.Exclusive, Monitor = screen, Mode = now with { Width = width, Height = height } };
                break;
        }
    }

    private static nuint ScreenIn(Context context, Window window) => (nuint)Math.Max(window.Monitor, 0);

    /// <summary>A picture as a window's icon: whole, in the middle of a square, at each size the system asks for one.</summary>
    public static PixelImage[] IconOf(DecodedImage picture) => [.. IconSides.Select(side => new PixelImage(FitSquare(picture, side), (uint)side, (uint)side))];

    /// <summary>The picture drawn as large as fits a square. A pixel is the mean of those it covers, by how much each is
    /// there, so a clear one's colour does not show at the edges.</summary>
    internal static byte[] FitSquare(DecodedImage picture, int side)
    {
        var pixels = new byte[side * side * BytesPerPixel];
        var step = Math.Max(picture.Width, picture.Height) / (float)side;
        var margin = (new Vector2(side) - new Vector2(picture.Width, picture.Height) / step) / 2;
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var from = (new Vector2(x, y) - margin) * step;
                Mean(picture, from, from + new Vector2(step)).CopyTo(pixels.AsSpan((y * side + x) * BytesPerPixel));
            }
        return pixels;
    }

    private static byte[] Mean(DecodedImage picture, Vector2 from, Vector2 to)
    {
        var (left, top) = ((int)MathF.Floor(from.X), (int)MathF.Floor(from.Y));
        var (right, bottom) = (Math.Max((int)MathF.Ceiling(to.X), left + 1), Math.Max((int)MathF.Ceiling(to.Y), top + 1));
        var (light, there, all) = (Vector3.Zero, 0f, 0);
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                all++;
                if ((uint)x >= (uint)picture.Width || (uint)y >= (uint)picture.Height) continue;
                var pixel = picture.Pixels.AsSpan((y * picture.Width + x) * BytesPerPixel, BytesPerPixel);
                light += new Vector3(pixel[0], pixel[1], pixel[2]) * pixel[3];
                there += pixel[3];
            }
        if (there == 0) return new byte[BytesPerPixel];
        light /= there;
        return [(byte)light.X, (byte)light.Y, (byte)light.Z, (byte)(there / all)];
    }
}

/// <summary>What a project's game does when nothing else is asked of it: opens the main scene, whose scripts are the game.</summary>
internal sealed class MainSceneState : GameState
{
    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
    }
}
