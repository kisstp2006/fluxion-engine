// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>Tile maps turned, mirrored and stretched at random, each drawn through a small view and through one that sees
/// all of it: every tile of the second that reaches into the small view is in the first, though most chunks are left
/// out.</summary>
static class TilesInView
{
    private const int Rounds = 200, TilesInEach = 400, FarthestCell = 60, MostTiles = 40;
    private const uint Width = 320, Height = 240;
    /// <summary>How far a tile has to reach into the view for a pixel to show it, against rounding.</summary>
    private const float Seen = 0.01f;
    private const float SeesAll = 1e-4f;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var renderer = service.Renderer!;
        // Every quad is looked at below, so none may be on the card alone.
        renderer.KeepsTiles = false;
        var random = new Random(20261224);
        (int Width, int Height)[] sizes = [(16, 16), (8, 24), (40, 12)];
        var sets = Array.ConvertAll(sizes, size => service.AddTileSet($"{size.Width}x{size.Height}.tileset",
            $$"""{ "fluxion_tileset": 1, "tile_size": [{{size.Width}}, {{size.Height}}], "sources": [{ "id": 0 }] }"""));
        var picture = graphics.CreatePicture(Width, Height, "tiles in view");
        var target = new RenderTarget(default, picture, Width, Height, Color4.Black);
        try
        {
            var started = Stopwatch.GetTimestamp();
            var (drawn, left, seen) = (0, 0, 0);
            var shown = new HashSet<(Vector4, Vector4)>();
            for (var round = 0; round < Rounds; round++)
            {
                var world = new GameWorld(new FrameTime(1f / 60));
                world.ModuleOrAdd<Scene2D>();
                float Between(float least, float most) => least + (most - least) * random.NextSingle();
                float Stretch() => Between(0.3f, 3) * (random.Next(2) == 0 ? 1 : -1);
                float Turn() => random.Next(3) switch { 0 => 0, 1 => random.Next(4) * MathF.PI / 2, _ => Between(-4, 4) };
                var parent = world.Spawn(Transform2D.At(Between(-900, 900), Between(-900, 900)) with { Rotation = Turn() });
                var map = world.Spawn(new Transform2D { X = Between(-300, 300), Y = Between(-300, 300), Rotation = Turn(), ScaleX = Stretch(), ScaleY = Stretch() },
                    TileMap2D.Of(sets[random.Next(sets.Length)]));
                map.SetParent(parent);
                for (var tile = 0; tile < TilesInEach; tile++)
                {
                    var flags = (TileFlags)0;
                    foreach (var flag in (TileFlags[])[TileFlags.FlipH, TileFlags.FlipV, TileFlags.Transpose])
                        if (random.Next(2) == 0) flags |= flag;
                    map.SetTile(random.Next(-FarthestCell, FarthestCell), random.Next(-FarthestCell, FarthestCell),
                        new TileCell(0, (byte)random.Next(MostTiles), (byte)random.Next(MostTiles), TileFlags.Present | flags));
                }
                var view = new View2D(parent.Get<Transform2D>().Value.X + Between(-400, 400), parent.Get<Transform2D>().Value.Y + Between(-400, 400),
                    Between(0.5f, 3), Between(0.5f, 3), Turn(), Width, Height, uint.MaxValue);

                renderer.Render(world, view, target);
                shown.Clear();
                foreach (ref readonly var tile in renderer.LastDrawn) shown.Add((tile.Place, tile.Shape));
                (drawn, left) = (drawn + renderer.Stats.TileChunksDrawn, left + renderer.Stats.TileChunksCulled);
                renderer.Render(world, view with { ZoomX = SeesAll, ZoomY = SeesAll }, target);
                if (renderer.Stats.TileChunksCulled > 0) throw new InvalidOperationException("the view that sees all left something out");
                var (viewLeft, viewTop, viewRight, viewBottom) = view.Bounds;
                foreach (ref readonly var tile in renderer.LastDrawn)
                {
                    var (corner, across, down) = (new Vector2(tile.Place.X, tile.Place.Y), new Vector2(tile.Place.Z, tile.Place.W), new Vector2(tile.Shape.X, tile.Shape.Y));
                    var least = corner + Vector2.Min(across, Vector2.Zero) + Vector2.Min(down, Vector2.Zero);
                    var most = corner + Vector2.Max(across, Vector2.Zero) + Vector2.Max(down, Vector2.Zero);
                    if (most.X < viewLeft + Seen || least.X > viewRight - Seen || most.Y < viewTop + Seen || least.Y > viewBottom - Seen) continue;
                    seen++;
                    if (!shown.Contains((tile.Place, tile.Shape)))
                        check(false, $"round {round}: the tile from {least} to {most} is in the view {view.Bounds} and is left out");
                }
            }
            check(seen > Rounds && left > drawn, $"no tile in the view is ever missing: {seen} seen in {Rounds} maps, {drawn} chunks drawn and {left} left out");

            Console.WriteLine($"{Rounds} maps drawn twice each take {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");

            // A screen in the middle of a map of its own size and more, for how many chunks a frame goes over.
            const int Cells = 160, PixelsWide = 1920, PixelsHigh = 1080;
            var large = new GameWorld(new FrameTime(1f / 60));
            large.ModuleOrAdd<Scene2D>();
            var filled = large.Spawn(new Transform2D(), TileMap2D.Of(sets[0]));
            for (var y = -Cells; y < Cells; y++)
                for (var x = -Cells; x < Cells; x++) filled.SetTile(x, y, TileCell.At(0, 0, 0));
            renderer.Render(large, new View2D(8, 8, 1, 1, 0, PixelsWide, PixelsHigh, uint.MaxValue), target);
            // Of 256 pixels each: from -952 to 968 across and from -532 to 548 down.
            check(renderer.Stats.TileChunksDrawn == 8 * 6, $"only the chunks a screen meets are drawn: {renderer.Stats.TileChunksDrawn} of {renderer.Stats.TileChunksDrawn + renderer.Stats.TileChunksCulled}");
        }
        finally
        {
            renderer.KeepsTiles = true;
            graphics.Device.Destroy(picture);
        }
    }
}
