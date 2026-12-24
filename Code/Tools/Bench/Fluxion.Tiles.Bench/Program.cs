// SPDX-License-Identifier: MIT OR Apache-2.0
// What tile maps cost: cells painted and read, a chunk's solid tiles made into its body again, and a headless frame
// with a screen of tiles beside one without; and headless frames of maps larger than the screen, of sprites under
// parents and of much text; and how long the physics takes to go over colliders that hang from bodies at rest. Each case
// is the best of several runs. dotnet publish -c Release, then run the exe pinned to one core; "frames" after it runs
// those three alone, "colliders" the last, and "card D3D12" maps on the graphics card, full and thin, still and scrolled past.
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

const int PaintedSide = 256, PaintedCells = PaintedSide * PaintedSide;
const int SolidSide = 128, SolidChunks = SolidSide / TileChunk.Side * (SolidSide / TileChunk.Side), Rebuilds = 50;
const int ScreenWidth = 960, ScreenHeight = 540, TilePixels = 16;
const int ScreenColumns = ScreenWidth / TilePixels, ScreenRows = (ScreenHeight + TilePixels - 1) / TilePixels, ScreenTiles = ScreenColumns * ScreenRows;
const int Runs = 5, WarmUpFrames = 200, FrameRuns = 200, MeasuredFrames = 50;
const int LargeWidth = 1920, LargeHeight = 1080, LargeLayers = 3, CellsAround = TileChunk.Side * 4;
const int Parents = 2_000, SpritesUnderEach = 10, Labels = 100, LettersInEach = 50;
const int LargeRuns = 100, LargeFrames = 10;
const int CardStep = 4;
const int CollidersUnderEach = 4, Syncs = 1000;
// Two whole tiles and a ramp, and a picture that is no more than that.
const string TileSetText = """
    {
      "fluxion_tileset": 1,
      "tile_size": [16, 16],
      "sources": [{ "id": 0, "tiles": [
        { "at": [0, 0], "collision": "full" },
        { "at": [1, 0], "collision": "full" },
        { "at": [2, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] }
      ] }]
    }
    """;

var folder = Path.Combine(Path.GetTempPath(), "fluxion-tiles-bench");
Directory.CreateDirectory(folder);

GameApplication Headless(uint width = ScreenWidth, uint height = ScreenHeight) => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = width, Height = height,
    ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D"], ShowConsole = false,
});

Entity MakeMap(GameApplication application)
{
    application.SetState(new Empty());
    var set = application.Plugins.Service<Graphics2D>().AddTileSet("bench.tileset", TileSetText);
    return application.State!.World.Spawn(new Transform2D(), TileMap2D.Of(set));
}

// Every fourth row a floor, and a ramp here and there across the rest.
static TileCell Level(int x, int y) => y % 4 == 3 ? TileCell.At(0, 0, 0) : (x + y) % 17 == 0 ? TileCell.At(0, 2, 0) : TileCell.Empty;

// A frame of what is spawned, its best and its middle time, and what it drew.
void LargeFrame(string what, Action<GameApplication, Entity> spawn)
{
    using var application = Headless(LargeWidth, LargeHeight);
    spawn(application, MakeMap(application));
    for (var frame = 0; frame < WarmUpFrames; frame++) application.RunFrame();
    var times = new double[LargeRuns];
    for (var run = 0; run < LargeRuns; run++)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < LargeFrames; frame++) application.RunFrame();
        times[run] = Stopwatch.GetElapsedTime(started).TotalMicroseconds / LargeFrames;
    }
    Array.Sort(times);
    var stats = application.Plugins.Service<Graphics2D>().Renderer!.Stats;
    Console.WriteLine($"{what,-42} {times[0],8:F1} us  ({times[LargeRuns / 2]:F1} in the middle; {stats.Drawn} quads, {stats.TileChunksDrawn} chunks drawn)");
}

void LargeFramesOfAll()
{
    LargeFrame($"{LargeLayers} maps past {LargeWidth} x {LargeHeight}:", (application, map) =>
    {
        for (var layer = 0; layer < LargeLayers; layer++)
        {
            if (layer > 0) map = application.State!.World.Spawn(new Transform2D(), map.Get<TileMap2D>().Value with { SortLayer = (short)layer });
            for (var y = -CellsAround; y < LargeHeight / TilePixels + CellsAround; y++)
                for (var x = -CellsAround; x < LargeWidth / TilePixels + CellsAround; x++) map.SetTile(x, y, TileCell.At(0, 3, 0));
        }
    });
    LargeFrame($"{Parents * SpritesUnderEach} unturned sprites under parents:", (application, _) =>
    {
        var world = application.State!.World;
        for (var one = 0; one < Parents; one++)
        {
            var parent = world.Spawn(Transform2D.At(one % LargeWidth, one % LargeHeight));
            for (var child = 0; child < SpritesUnderEach; child++) world.Spawn(Transform2D.At(child, child), new Sprite2D { Width = 8, Height = 8 }).SetParent(parent);
        }
    });
    LargeFrame($"{Labels * LettersInEach} letters:", (application, _) =>
    {
        for (var label = 0; label < Labels; label++)
            application.State!.World.Spawn(Transform2D.At(label % 10 * 20, label * 10) with { Rotation = label % 2 * 0.1f }, new Text2D { Size = 16 }).SetText(new string('m', LettersInEach));
    });
}

// Bodies that nothing moves, each with colliders a link below it: how long the physics takes to go over them.
void HangingColliders()
{
    using var application = Headless();
    application.SetState(new Empty());
    var world = application.State!.World;
    for (var body = 0; body < Parents; body++)
    {
        var at = world.Spawn(Transform2D.At(body % 50 * 200, body / 50 * 200), new RigidBody2D { GravityScale = 0 });
        for (var one = 0; one < CollidersUnderEach; one++) world.Spawn(Transform2D.At(one * TilePixels, 0), new Collider2D { Extents = new Vector2(TilePixels / 2f) }).SetParent(at);
    }
    var physics = world.ModuleOrAdd<PhysicsWorld2D>();
    var times = new double[Syncs];
    for (var sync = 0; sync < Syncs; sync++)
    {
        var started = Stopwatch.GetTimestamp();
        physics.Sync();
        times[sync] = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
    }
    Array.Sort(times);
    Console.WriteLine($"{Parents * CollidersUnderEach} colliders under bodies gone over:   {times[0],8:F1} us  ({times[Syncs / 2]:F1} in the middle)");
}

// Maps drawn by the graphics card itself through a view that stands or moves: the processor's time and the card's, a frame
// begun once the card is done with the one before.
void CardFrames(Fluxion.Rhi.Backend backend, int oneCellIn, float step)
{
    const int Settling = 100, Frames = 600, CellsPast = CardStep * (Settling + Frames) / TilePixels + TileChunk.Side;
    using var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, CapturePath = Path.Combine(folder, "card.png"), SoftwareCapture = false,
        Width = LargeWidth, Height = LargeHeight, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D"], ShowConsole = false,
    });
    var map = MakeMap(application);
    var world = application.State!.World;
    for (var layer = 0; layer < LargeLayers; layer++)
    {
        if (layer > 0) map = world.Spawn(new Transform2D(), map.Get<TileMap2D>().Value with { SortLayer = (short)layer });
        for (var y = -CellsAround; y < LargeHeight / TilePixels + CellsAround; y++)
            for (var x = -CellsAround; x < LargeWidth / TilePixels + CellsPast; x++)
                if ((x + y * 7 & int.MaxValue) % oneCellIn == 0) map.SetTile(x, y, TileCell.At(0, 3, 0));
    }
    var graphics = application.Graphics!;
    var renderer = application.Plugins.Service<Graphics2D>().Renderer!;
    var picture = graphics.CreatePicture(LargeWidth, LargeHeight, "tiles");
    var target = new RenderTarget(default, picture, LargeWidth, LargeHeight, Fluxion.Rhi.Color4.Black);
    var (before, after) = (new Fluxion.Rhi.CommandList(1), new Fluxion.Rhi.CommandList(1));
    before.Timestamp(0);
    after.Timestamp(1);
    var waiting = graphics.Device.CreateBuffer(Fluxion.Rhi.BufferKind.Vertex, sizeof(uint), false, "waited for", Fluxion.Rhi.BufferUsage.Storage);
    var nothing = new uint[1];
    var (processor, card, draws) = (new double[Frames], new List<double>(Frames), 0);
    for (var frame = -Settling; frame < Frames; frame++)
    {
        var view = View2D.Screen(LargeWidth, LargeHeight);
        view = view with { X = view.X + step * (frame + Settling) };
        graphics.Device.Submit(before);
        var started = Stopwatch.GetTimestamp();
        renderer.Render(world, view, target);
        var took = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        graphics.Device.Submit(after);
        // The marks of the frame before, then a wait for this one: what is read back is of no use.
        var isTimed = graphics.Device.TryGetTimings(out var timings);
        graphics.Device.ReadBuffer<uint>(waiting, 0, nothing);
        if (frame < 0) continue;
        processor[frame] = took;
        if (isTimed) card.Add((timings.Marks[1] - timings.Marks[0]) / 1000.0);
        draws += renderer.Stats.DrawCalls;
    }
    graphics.Device.Destroy(waiting);
    graphics.Device.Destroy(picture);
    Array.Sort(processor);
    card.Sort();
    Console.WriteLine($"{backend}, one cell in {oneCellIn,3}, {(step == 0 ? "still" : "scrolled"),-8}: processor {processor[0],7:F1} us ({processor[Frames / 2]:F1} in the middle, {processor[Frames * 99 / 100]:F1} of the longest hundredth), "
        + $"card {card[0],7:F1} us ({card[card.Count / 2]:F1}); {renderer.Stats.Drawn} quads, {(double)draws / Frames:F1} draws a frame");
}

if (args is ["card", var asked])
{
    var backend = Enum.Parse<Fluxion.Rhi.Backend>(asked, ignoreCase: true);
    foreach (var oneCellIn in (int[])[1, 4, 8, 16, 32])
        foreach (var step in (float[])[0, CardStep]) CardFrames(backend, oneCellIn, step);
    return 0;
}
if (args is ["colliders"])
{
    HangingColliders();
    return 0;
}
if (args is ["frames"])
{
    LargeFramesOfAll();
    return 0;
}

var bestPaint = double.MaxValue;
var bestRead = double.MaxValue;
var seen = 0L;
for (var run = 0; run < Runs; run++)
{
    using var application = Headless();
    var map = MakeMap(application);
    var started = Stopwatch.GetTimestamp();
    for (var y = 0; y < PaintedSide; y++)
        for (var x = 0; x < PaintedSide; x++) map.SetTile(x, y, TileCell.At(0, (byte)(x & 1), 0));
    bestPaint = Math.Min(bestPaint, Stopwatch.GetElapsedTime(started).TotalNanoseconds / PaintedCells);
    started = Stopwatch.GetTimestamp();
    for (var y = 0; y < PaintedSide; y++)
        for (var x = 0; x < PaintedSide; x++) seen += map.TileAt(x, y).X;
    bestRead = Math.Min(bestRead, Stopwatch.GetElapsedTime(started).TotalNanoseconds / PaintedCells);
}
Console.WriteLine($"a cell painted:                            {bestPaint,8:F1} ns");
Console.WriteLine($"a cell read:                               {bestRead,8:F1} ns  ({seen} seen)");

using (var application = Headless())
{
    var map = MakeMap(application);
    var physics = application.State!.World.ModuleOrAdd<PhysicsWorld2D>();
    for (var y = 0; y < SolidSide; y++)
        for (var x = 0; x < SolidSide; x++) map.SetTile(x, y, Level(x, y));
    physics.Sync();
    var bestRebuild = double.MaxValue;
    for (var run = 0; run < Runs; run++)
    {
        var took = 0.0;
        for (var round = 0; round < Rebuilds; round++)
        {
            // A cell of every chunk changed, so every chunk's body is made again.
            for (var chunkY = 0; chunkY < SolidSide; chunkY += TileChunk.Side)
                for (var chunkX = 0; chunkX < SolidSide; chunkX += TileChunk.Side) map.SetTile(chunkX, chunkY, TileCell.At(0, (byte)(round & 1), 0));
            var started = Stopwatch.GetTimestamp();
            physics.Sync();
            took += Stopwatch.GetElapsedTime(started).TotalNanoseconds;
        }
        bestRebuild = Math.Min(bestRebuild, took / (Rebuilds * SolidChunks));
    }
    Console.WriteLine($"a chunk's body made again:                 {bestRebuild,8:F1} ns  ({physics.BodyCount} bodies)");
}

// A frame with a screen of tiles for each map: the later ones lie behind the earlier, so they are found out of order.
double BestFrame(int maps)
{
    using var application = Headless();
    var map = MakeMap(application);
    for (var one = 0; one < maps; one++)
    {
        if (one > 0) map = application.State!.World.Spawn(new Transform2D(), map.Get<TileMap2D>().Value with { SortLayer = (short)-one });
        for (var y = 0; y < ScreenRows; y++)
            // Pictures only, so the frame is the drawing and no bodies.
            for (var x = 0; x < ScreenColumns; x++) map.SetTile(x, y, TileCell.At(0, 3, (byte)(y & 1)));
    }
    for (var frame = 0; frame < WarmUpFrames; frame++) application.RunFrame();
    var best = double.MaxValue;
    for (var run = 0; run < FrameRuns; run++)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < MeasuredFrames; frame++) application.RunFrame();
        best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalNanoseconds / MeasuredFrames);
    }
    var drawn = application.Plugins.Service<Graphics2D>().Renderer?.Stats.Drawn ?? -1;
    if (maps > 0 && drawn != maps * ScreenTiles) throw new InvalidOperationException($"the frame drew {drawn} tiles, not {maps * ScreenTiles}");
    return best;
}

var emptyFrame = BestFrame(maps: 0);
var tiledFrame = BestFrame(maps: 1);
var layeredFrame = BestFrame(maps: 2);
Console.WriteLine($"a headless frame, no tiles:                {emptyFrame,8:F1} ns");
Console.WriteLine($"a headless frame, {ScreenTiles} tiles on screen:   {tiledFrame,8:F1} ns  ({(tiledFrame - emptyFrame) / ScreenTiles:F1} ns a tile)");
Console.WriteLine($"and as many behind them, found after them: {layeredFrame,8:F1} ns  ({(layeredFrame - emptyFrame) / (2 * ScreenTiles):F1} ns a tile)");
LargeFramesOfAll();
HangingColliders();
return 0;

internal sealed class Empty : GameState;
