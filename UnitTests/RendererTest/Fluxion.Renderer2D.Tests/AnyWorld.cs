// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>A 2D world that is not the running state's, drawn through a view given for it, and what is under a point of its
/// picture.</summary>
static class AnyWorld
{
    private const uint Width = 320, Height = 240;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var world = new GameWorld(new FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>().ClearColor = Color.Blue;
        // A picture of two halves, the left clear.
        var half = service.Textures.FromPixels(2, 1, [255, 255, 255, 0, 255, 255, 255, 255], TextureFilter.Nearest);
        var below = world.Spawn(Transform2D.At(100, 100), new Sprite2D { Width = 40, Height = 40, Tint = Color.Red });
        var above = world.Spawn(Transform2D.At(100, 100), new Sprite2D { Texture = half, Width = 40, Height = 40, Tint = Color.Green, SortOrder = 1 });
        var turned = world.Spawn(Transform2D.At(200, 100) with { Rotation = MathF.PI / 4 }, new Sprite2D { Width = 40, Height = 40, Tint = Color.White });
        var hidden = world.Spawn(Transform2D.At(100, 100), new Sprite2D { Width = 90, Height = 90, Visible = false, SortOrder = 5 });
        // Twice as large, with the first two in the middle.
        var view = View2D.Screen(Width, Height) with { X = 100, Y = 100, ZoomX = 2, ZoomY = 2 };

        var picture = graphics.CreatePicture(Width, Height, "a tool's window");
        try
        {
            service.Renderer!.Render(world, view, new RenderTarget(default, picture, Width, Height, Color4.Black));
            var pixels = new byte[Width * Height * 4];
            graphics.Device.ReadTexture(picture, pixels);
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
                File.WriteAllBytes(Path.Combine(folder, "any-world-2d.png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
            check(At(pixels, 10, 10) is (0, 0, 255), $"a world is drawn over its own background {At(pixels, 10, 10)}");
            check(At(pixels, 140, 120) is (255, 0, 0) && At(pixels, 180, 120) is (0, 255, 0), $"through the view given for it {At(pixels, 140, 120)} {At(pixels, 180, 120)}");

            using (var ghosts = new Ghosts2D(service, graphics))
            using (var before = ghosts.Take([below], view))
            {
                below.Get<Transform2D>().Value.X = 40;
                var target = new RenderTarget(default, picture, Width, Height, Color4.Black);
                service.Renderer!.Render(world, view, target);
                ghosts.Draw([(before, new Vector4(1, 1, 1, 0.5f))], target);
                graphics.Device.ReadTexture(picture, pixels);
                if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } pictures)
                    File.WriteAllBytes(Path.Combine(pictures, "ghosts-2d.png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
                var (stood, stands, over) = (At(pixels, 140, 120), At(pixels, 40, 120), At(pixels, 180, 120));
                check(stood is (> 60, > 40, > 120), $"what stood somewhere is faint there, in the shades of its colour {stood}");
                check(stands is (255, 0, 0) && At(pixels, 10, 10) is (0, 0, 255), $"where it is now it is as it was, and so is all else {stands}");
                check(over is (> 60, > 150 and < 220, > 40), $"it lies over what is there now {over}");
                check(before.View == view && before.View != view with { ZoomX = 3 }, "and it tells the view it was seen through");
                below.Get<Transform2D>().Value.X = 100;
            }

            var picker = service.Picker;
            var found = new List<Entity>();
            picker.PickAt(world, view, new Vector2(180, 120), found);
            check(found.SequenceEqual([above, below]), "what is under a point comes the topmost first, without what is hidden");
            picker.PickAt(world, view, new Vector2(140, 120), found);
            check(found.SequenceEqual([below]), "and a picture's clear half is not met");
            check(picker.PickAt(world, view, new Vector2(10, 10)).IsNone, "nor anything where nothing is");
            // Its corner at (200 + 20 sqrt 2, 100): inside its upright box there, but not inside it at the box's own corner.
            check(picker.PickAt(world, view, view.ToScreen(new Vector2(225, 100))) == turned && picker.PickAt(world, view, view.ToScreen(new Vector2(222, 122))).IsNone,
                  "a turned sprite is met as it stands");
            var box = picker.BoundsOf(turned)!.Value;
            check(Vector2.Distance(box.Middle, new Vector2(200, 100)) < 0.01f && MathF.Abs(box.Upright.High.X - box.Upright.Low.X - 40 * MathF.Sqrt(2)) < 0.01f
                  && picker.BoundsOf(hidden) is not null, $"a sprite's box is told {box}");

            var tiles = TileSet.Parse("small.tileset", """{ "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0 }] }"""u8.ToArray());
            var map = world.Spawn(Transform2D.At(0, 0), TileMap2D.Of(service.AddTileSet("small.tileset", tiles)));
            map.SetTile(-2, 3, TileCell.At(0, 0, 0));
            check(picker.PickAt(world, view, view.ToScreen(new Vector2(-20, 50))) == map && picker.PickAt(world, view, view.ToScreen(new Vector2(-10, 50))).IsNone,
                  "a tile map is met where it has a tile");
            check(picker.BoundsOf(map)!.Value.Upright == (new Vector2(-32, 48), new Vector2(-16, 64)), $"and its box goes round its tiles {picker.BoundsOf(map)}");
            var label = world.Spawn(Transform2D.At(60, 20), new Text2D { Size = 16 });
            label.SetText("Hello");
            var words = picker.BoundsOf(label);
            check(words is { } around && picker.PickAt(world, view, view.ToScreen(around.Middle)) == label, $"a label is met where its words are {words}");

            for (var at = 0; at < 100_000; at++) world.Spawn(Transform2D.At(at % 400 * 50, 400 + at / 400 * 50), new Sprite2D { Texture = half, Width = 40, Height = 40 });
            for (var time = 0; time < 5; time++) picker.PickAt(world, view, new Vector2(180, 120), found);
            var started = Stopwatch.GetTimestamp();
            picker.PickAt(world, view, new Vector2(180, 120), found);
            var taken = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Console.WriteLine($"a point among 100000 sprites takes {taken:0.0} ms");
            check(taken < 50, $"a point among many sprites is found quickly, {taken:0.0} ms");
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }

    private static (int R, int G, int B) At(byte[] pixels, int x, int y)
    {
        var at = (y * (int)Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2]);
    }
}
