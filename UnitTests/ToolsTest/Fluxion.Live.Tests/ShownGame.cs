// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.Rhi;

namespace Fluxion.Live.Tests;

/// <summary>This program played as a game with a window, whose picture says how it stands: red is how many keys were pressed, green where the pointer is,
/// blue how far its frames are, and it does what single keys ask for.</summary>
internal static class ShownGame
{
    /// <summary>The variable that has this program be that game.</summary>
    public const string Variable = "FLUXION_TEST_SHOWN_GAME";
    /// <summary>What a key more adds to the red, and a pixel of the pointer's way to the green, of 255.</summary>
    public const int RedOfKey = 10, PixelsOfGreen = 4;
    public static readonly TimeSpan Hangs = TimeSpan.FromSeconds(1.5);

    public static int Run(string[] args)
    {
        using var application = new GameApplication(GameApplicationOptions.FromArguments(args, new() { Width = 320, Height = 200, ShowConsole = false }));
        var paint = new Paint(application);
        application.Graphics!.AddLayer(paint);
        while (application.RunFrame())
        {
            var (keys, window) = (application.Input.Keyboard, application.Window!.Value);
            foreach (var drop in application.Input.Drops) Console.WriteLine($"dropped {string.Join(',', drop.Paths)} at {drop.Position.X},{drop.Position.Y}");
            if (keys.JustPressed(Key.L)) application.Input.Mouse.Locked = !application.Input.Mouse.Locked;
            if (keys.JustPressed(Key.H)) Thread.Sleep(Hangs);
            if (keys.JustPressed(Key.T)) window.TextInput = true;
            foreach (var key in (ReadOnlySpan<Key>)[Key.A, Key.L, Key.H, Key.T])
                if (keys.JustPressed(key)) paint.Keys++;
            if (keys.JustPressed(Key.S)) Console.WriteLine($"stands at {window.FramebufferSize}, {application.Graphics.Device.Backend}, {application.FrameCount} frames");
        }
        return 0;
    }

    private sealed class Paint(GameApplication application) : RenderLayer
    {
        public int Keys;
        private int _frames;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            var list = new CommandList();
            // Unfinished it is another picture altogether.
            Clear(list, target, new(1, 1, 1, 1));
            Clear(list, target, new(Keys * RedOfKey / 255f, (int)application.Input.Mouse.Position.X / PixelsOfGreen / 255f, _frames++ % 256 / 255f, 1));
            graphics.Device.Submit(list);
        }

        private static void Clear(CommandList list, in RenderTarget target, Color4 colour)
        {
            list.BeginPass((target with { Clear = colour }).Pass());
            list.EndPass();
        }
    }
}
