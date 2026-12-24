// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Plugins.UI;
using Fluxion.Rhi;

/// <summary>The controls of worlds that are not the running state's, drawn into pictures at a scale and with a theme of
/// their own, and found again under a point.</summary>
static class ViewTests
{
    private const uint Width = 400, Height = 240;

    public static void Run(TestApp application, string pictures)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<UserInterface>();
        var world = new GameWorld(new FrameTime(1f / 60));
        var screen = world.Spawn(new CanvasLayer(), Control.Fill());
        var below = world.Spawn(At(20, 20, 200, 120), new ColorRect { Color = Color.Red });
        var above = world.Spawn(At(100, 60, 200, 120), new ColorRect { Color = Color.Green });
        var last = world.Spawn(At(60, 100, 200, 120), new ColorRect { Color = Color.Blue });
        var panel = world.Spawn(At(320, 10, 60, 40), new PanelContainer());
        var clipping = world.Spawn(At(320, 100, 40, 40) with { Clip = true });
        var clipped = world.Spawn(At(0, 0, 80, 20), new ColorRect { Color = Color.White });
        foreach (var control in (Entity[])[below, above, last, panel, clipping]) control.SetParent(screen);
        clipped.SetParent(clipping);

        var picture = graphics.CreatePicture(Width, Height, "a tool's window");
        try
        {
            using (var view = new InterfaceView(service, world))
            {
                var pixels = Drawn(graphics, view, picture);
                File.WriteAllBytes(Path.Combine(pictures, "interface-view.png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
                Check.Pixel(pixels, Width, 40, 40, 255, 0, 0, "a world's controls are drawn into a picture");
                Check.Pixel(pixels, Width, 150, 120, 0, 0, 255, "the last over the others");
                Check.Pixel(pixels, Width, 330, 20, 32, 64, 96, "with the project's theme");
                Check.That(view.BoundsOf(above) is { X: 100, Y: 60, Width: 200, Height: 120 }, $"a control's box is told {view.BoundsOf(above)}");
                var met = new List<Entity>();
                view.ControlsAt(new Vector2(150, 120), met);
                Check.That(met.SequenceEqual([last, above, below, screen]), $"the controls at a point come the topmost first ({string.Join(", ", met.Select(entity => entity.Id))})");
                Check.That(view.ControlAt(new Vector2(330, 110)) == clipped && view.ControlAt(new Vector2(380, 110)) == screen, "one clipped away at a point is not there");
                Check.That(view.ControlAt(new Vector2(Width + 5, 5)).IsNone, "and none is where none was drawn");

                view.Scale = 0.5f;
                pixels = Drawn(graphics, view, picture);
                Check.Pixel(pixels, Width, 75, 60, 0, 0, 255, "at half the scale everything is half as large and as far");
                Check.That(view.BoundsOf(above) is { X: 50, Y: 30, Width: 100, Height: 60 }, $"and so are the boxes {view.BoundsOf(above)}");
            }
            using (var plain = new InterfaceView(service, world, theme: ""))
            {
                var pixels = Drawn(graphics, plain, picture);
                var at = (20 * (int)Width + 330) * 4;
                Check.That(pixels[at] != 32 || pixels[at + 1] != 64 || pixels[at + 2] != 96, "a view with no theme does not have the project's");
            }
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }

    private static Control At(float x, float y, float width, float height) =>
        new() { Placement = ControlPosition.Anchored, OffsetLeft = x, OffsetTop = y, Width = ControlSize.Fixed(width), Height = ControlSize.Fixed(height) };

    private static byte[] Drawn(GraphicsDevice graphics, InterfaceView view, Texture picture)
    {
        view.Draw(new RenderTarget(default, picture, Width, Height, Color4.Black), 1f / 60);
        var pixels = new byte[Width * Height * 4];
        graphics.Device.ReadTexture(picture, pixels);
        return pixels;
    }
}
