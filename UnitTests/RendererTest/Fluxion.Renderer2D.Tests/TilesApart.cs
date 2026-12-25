// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>A tile read softly between its texels shows nothing of the one beside it on the sheet, however large and wherever it is drawn: turned,
/// mirrored, and with sides that are not alike.</summary>
static class TilesApart
{
    private const int TileWidth = 16, TileHeight = 24, Columns = 3, Rows = 3, Views = 60;
    private const uint Width = 200, Height = 160;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var renderer = service.Renderer!;
        var random = new Random(25122026);
        var picture = graphics.CreatePicture(Width, Height, "tiles apart");
        var target = new RenderTarget(default, picture, Width, Height, Color4.Black);
        var pixels = new byte[Width * Height * 4];
        try
        {
            // The tile in the middle is red, and all around it are green.
            var sheet = new byte[TileWidth * Columns * TileHeight * Rows * 4];
            for (var at = 0; at < sheet.Length / 4; at++)
            {
                var isMiddle = at % (TileWidth * Columns) / TileWidth == 1 && at / (TileWidth * Columns) / TileHeight == 1;
                (sheet[at * 4], sheet[at * 4 + 1], sheet[at * 4 + 3]) = (isMiddle ? byte.MaxValue : (byte)0, isMiddle ? (byte)0 : byte.MaxValue, byte.MaxValue);
            }
            var set = TileSet.Parse("apart.tileset", System.Text.Encoding.UTF8.GetBytes($$"""{ "fluxion_tileset": 1, "tile_size": [{{TileWidth}}, {{TileHeight}}], "sources": [{ "id": 0 }] }"""));
            set.Sources[0].Texture = service.Textures.FromPixels(TileWidth * Columns, TileHeight * Rows, sheet, TextureFilter.Linear);
            var world = new GameWorld(new FrameTime(1f / 60));
            world.ModuleOrAdd<Scene2D>();
            var map = world.Spawn(new Transform2D(), TileMap2D.Of(service.AddTileSet("apart.tileset", set)));
            for (var x = 0; x < 6; x++)
                for (var y = 0; y < 6; y++) map.SetTile(x, y, new TileCell(0, 1, 1, TileFlags.Present | (TileFlags)0 | (x % 2 == 0 ? TileFlags.FlipH : 0) | (y % 2 == 0 ? TileFlags.Transpose : 0)));
            var worst = 0;
            for (var view = 0; view < Views; view++)
            {
                var zoom = 0.6f + random.NextSingle() * 4;
                renderer.Render(world, new View2D(48 + random.NextSingle(), 72 + random.NextSingle(), zoom, zoom, view % 3 == 0 ? random.NextSingle() * 6 : 0, Width, Height, uint.MaxValue), target);
                graphics.Device.ReadTexture(picture, pixels);
                for (var at = 1; at < pixels.Length; at += 4) worst = Math.Max(worst, pixels[at]);
            }
            check(worst == 0, $"a tile shows nothing of its neighbour on the sheet: {worst} of 255");
        }
        finally { graphics.Device.Destroy(picture); }
    }
}
