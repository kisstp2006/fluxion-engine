// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>Tiles that stay on the card draw to the bit what gathering every one draws: worlds of tile maps and sprites
/// changed at random, with quiet frames between for the tiles to settle, each frame drawn both ways.</summary>
static class StillTiles
{
    private const int Worlds = 3, Rounds = 40, MostMaps = 6, SpritesBetween = 12, FarthestCell = 24, SheetSide = 64, TileSide = 16;
    private const int ChangeOneRoundIn = 5;
    private const uint Width = 160, Height = 120;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var renderer = service.Renderer!;
        var random = new Random(24122026);
        var picture = graphics.CreatePicture(Width, Height, "still tiles");
        var target = new RenderTarget(default, picture, Width, Height, Color4.Black);
        var (kept, gathered) = (new byte[Width * Height * 4], new byte[Width * Height * 4]);
        var started = Stopwatch.GetTimestamp();
        var (keptDrawn, allDrawn, changes) = (0L, 0L, 0);
        try
        {
            for (var one = 0; one < Worlds; one++)
            {
                var world = new GameWorld(new FrameTime(1f / 60));
                world.ModuleOrAdd<Scene2D>();
                var sheets = new[] { Sheet(service.Textures, random), Sheet(service.Textures, random) };
                var set = TileSet.Parse("still.tileset", """{ "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0 }, { "id": 1 }] }"""u8.ToArray());
                (set.Sources[0].Texture, set.Sources[1].Texture) = (sheets[0], sheets[1]);
                var handle = service.AddTileSet($"still-{one}.tileset", set);
                var maps = new List<Entity>();
                for (var map = 0; map < MostMaps / 2; map++) maps.Add(MakeMap(world, handle, random));
                for (var sprite = 0; sprite < SpritesBetween; sprite++)
                    world.Spawn(Transform2D.At(random.Next((int)Width), random.Next((int)Height)),
                        new Sprite2D { Texture = sheets[0], Width = 60, Height = 60, Tint = RandomColour(random), SortLayer = (short)random.Next(3), SortOrder = random.Next(3) });
                var view = View2D.Screen(Width, Height);
                for (var round = 0; round < Rounds; round++)
                {
                    if (random.Next(ChangeOneRoundIn) == 0)
                    {
                        Change(world, maps, set, sheets, handle, random);
                        changes++;
                    }
                    if (random.Next(2) == 0) view = view with { X = view.X + random.Next(-20, 21), Y = view.Y + random.Next(-20, 21) };
                    if (random.Next(20) == 0) view = view with { Rotation = random.NextSingle() * 6, ZoomX = 0.5f + random.NextSingle(), ZoomY = 0.5f + random.NextSingle() };

                    // An odd number of frames a round, so that tiles settle in frames of both kinds.
                    renderer.KeepsTiles = true;
                    renderer.Render(world, view, target);
                    renderer.Render(world, view, target);
                    graphics.Device.ReadTexture(picture, kept);
                    var drawn = renderer.Stats;
                    keptDrawn += renderer.KeptDrawn;
                    allDrawn += drawn.Drawn;
                    renderer.KeepsTiles = false;
                    renderer.Render(world, view, target);
                    graphics.Device.ReadTexture(picture, gathered);
                    if (!kept.AsSpan().SequenceEqual(gathered)) check(false, $"world {one}, round {round}: tiles on the card draw what gathered ones do");
                    if (renderer.KeptDrawn != 0 || drawn with { DrawCalls = 0 } != renderer.Stats with { DrawCalls = 0 })
                        check(false, $"world {one}, round {round}: both draw as much: {drawn} and {renderer.Stats}");
                }
            }
        }
        finally
        {
            renderer.KeepsTiles = true;
            graphics.Device.Destroy(picture);
        }
        check(keptDrawn > allDrawn / 4, $"tiles that stay as they are stay on the card: {keptDrawn} of {allDrawn} quads, though the worlds changed {changes} times");
        Console.WriteLine($"{Worlds * Rounds} pictures of tiles on the card and gathered take {Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");
    }

    private static Entity MakeMap(GameWorld world, Fluxion.Core.Resources.Handle<TileSet> set, Random random)
    {
        var placed = Transform2D.At(random.Next(-100, 100), random.Next(-100, 100));
        if (random.Next(2) == 0) placed = placed with { Rotation = random.NextSingle() * 6, ScaleX = random.NextSingle() - 1.5f, ScaleY = 0.5f + random.NextSingle() };
        var map = world.Spawn(placed, TileMap2D.Of(random.Next(6) == 0 ? default : set) with
        {
            Tint = RandomColour(random), SortLayer = (short)random.Next(3), SortOrder = random.Next(3),
        });
        // Some full, some with a tile here and there.
        var oneIn = random.Next(1, 4);
        for (var y = -FarthestCell; y < FarthestCell; y++)
            for (var x = -FarthestCell; x < FarthestCell; x++)
                if (random.Next(oneIn) == 0) map.SetTile(x, y, RandomTile(random));
        return map;
    }

    private static void Change(GameWorld world, List<Entity> maps, TileSet set, TextureId[] sheets, Fluxion.Core.Resources.Handle<TileSet> handle, Random random)
    {
        var at = random.Next(maps.Count);
        var map = maps[at];
        switch (random.Next(12))
        {
            case 0 or 1 or 2: map.SetTile(random.Next(-5, 20), random.Next(-5, 15), random.Next(3) == 0 ? TileCell.Empty : RandomTile(random)); break;
            case 3: map.Get<TileMap2D>().Value.Tint = RandomColour(random); break;
            case 4: map.Get<TileMap2D>().Value.SortOrder = random.Next(3); break;
            case 5: map.Get<Transform2D>().Value.X += random.Next(-9, 10); break;
            case 6: map.Get<Transform2D>().Value.Rotation += random.NextSingle(); break;
            case 7: map.Get<TileMap2D>().Value.Visible ^= true; break;
            case 8: set.Sources[random.Next(2)].MarginX = (ushort)random.Next(8); break;
            case 9: set.Sources[random.Next(2)].Texture = random.Next(3) == 0 ? default : sheets[random.Next(sheets.Length)]; break;
            case 10: set.TileWidth = random.Next(12, 20); break;
            case 11 when maps.Count > 1 && random.Next(2) == 0:
                map.Despawn();
                maps.RemoveAt(at);
                break;
            default:
                if (maps.Count < MostMaps) maps.Add(MakeMap(world, handle, random));
                break;
        }
    }

    private static TileCell RandomTile(Random random) =>
        new((byte)random.Next(3), (byte)random.Next(SheetSide / TileSide), (byte)random.Next(SheetSide / TileSide), TileFlags.Present | (TileFlags)(random.Next(8) << 1));

    private static Color RandomColour(Random random) => new(random.NextSingle(), random.NextSingle(), random.NextSingle(), 0.4f + random.NextSingle() * 0.6f);

    private static TextureId Sheet(Textures2D textures, Random random)
    {
        var pixels = new byte[SheetSide * SheetSide * 4];
        random.NextBytes(pixels);
        return textures.FromPixels(SheetSide, SheetSide, pixels, TextureFilter.Nearest);
    }
}
