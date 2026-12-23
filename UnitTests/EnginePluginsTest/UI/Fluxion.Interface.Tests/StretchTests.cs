// SPDX-License-Identifier: MIT OR Apache-2.0
// The interface of a game made at one size, in a window of another: laid out as at
// its own size, and pressed where it is seen.
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Plugins.UI;

internal static class StretchTests
{
    private const uint Width = 480, Height = 270;
    // Twice the game's size, with a bar of twenty pixels at each side.
    private const uint WindowWidth = 2 * Width + 40, WindowHeight = 2 * Height;

    public static void Run(string folder)
    {
        foreach (var mode in new[] { StretchMode.Canvas, StretchMode.Picture })
        {
            using var application = new TestApp(new GameApplicationOptions
            {
                Backend = Backend.None, Width = WindowWidth, Height = WindowHeight, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
                CapturePath = Path.Combine(folder, "stretched.png"), FixedFrameSeconds = 1f / 60, ShowConsole = false,
                GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
            });
            var graphics = application.Graphics!;
            graphics.Stretch = new DisplayStretch { Mode = mode, Width = Width, Height = Height };
            var game = new Menu(false);
            application.SetState(game);
            application.RunFrame();
            application.RunFrame();
            var seen = graphics.ReadPixels();
            Vector2 InWindow(float x, float y) => new(2 * x + 20, 2 * y);
            Check.Pixel(seen, WindowWidth, (int)InWindow(78, 188).X, (int)InWindow(78, 188).Y, 20, 200, 80, $"{mode}: a picture is where it is at the game's own size");
            Check.Pixel(seen, WindowWidth, 5, 300, 0, 0, 0, $"{mode}: a bar at the side");
            Check.That(game.Button.TryGetUiRect(out var button) && button == new Vector4(48, 27, 132, 32) * graphics.Area.Scale, $"{mode}: the button is laid out as at the game's own size {button}");
            var middle = graphics.Area.ToWindow(new Vector2(button.X + button.Z / 2, button.Y + button.W / 2));
            Check.That(Vector2.Distance(middle, InWindow(48 + 132 / 2, 27 + 32 / 2)) < 0.01f, $"{mode}: and seen in the same place of the window {middle}");
            application.Move(middle.X, middle.Y);
            application.RunFrame();
            application.Mouse(middle.X, middle.Y, KeyAction.Press);
            application.RunFrame();
            application.Mouse(middle.X, middle.Y, KeyAction.Release);
            application.RunFrame();
            Check.That(game.Presses == 1, $"{mode}: it is pressed where it is seen");
        }
    }
}
