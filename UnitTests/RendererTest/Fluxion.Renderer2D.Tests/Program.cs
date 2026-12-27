// SPDX-License-Identifier: MIT OR Apache-2.0
// Pictures, fonts, frames and words named by scenes and frames files. Tile maps through a whole application with no window: chunks made, emptied, culled and drawn; solid tiles as one
// body a ray stops at; used cells and tile data; a tile's own shape turned with its cell; a crate standing on a tile
// floor; tile sets read and written back; a map's tiles in a scene; and a frame of tiles taking no memory.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

const string SolidTiles = """{ "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0, "tiles": [{ "at": [0, 0], "collision": "full" }] }] }""";
const string Ramp = """
    {
      "fluxion_tileset": 1,
      "tile_size": [16, 16],
      "sources": [{ "id": 0, "tiles": [{ "at": [0, 0], "collision": "polygon", "polygon": [[0, 16], [16, 16], [16, 0]] }] }]
    }
    """;
const float FixedStep = 1f / 60;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-renderer2d-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make(bool capture = false) => new(new GameApplicationOptions
{
    // Vulkan has no device on the CPU.
    SoftwareCapture = !string.Equals(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND"), nameof(Fluxion.Rhi.Backend.Vulkan), StringComparison.OrdinalIgnoreCase),
    Backend = Fluxion.Platform.Backend.None, CapturePath = capture ? Path.Combine(folder, "tiles.png") : null, Width = 320, Height = 240,
    GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
    ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D"], FixedFrameSeconds = FixedStep,
});

// ---- Cells and how they turn ------------------------------------------------------------------

{
    var cell = TileCell.At(2, 3, 4);
    var flipped = cell.With(TileFlags.FlipH, true);
    Check(flipped.Has(TileFlags.FlipH) && flipped.X == 3 && !flipped.With(TileFlags.FlipH, false).Has(TileFlags.FlipH), "a flag is set and taken off without touching the tile");
    Check(!TileCell.Empty.Has(TileFlags.Present) && flipped.Mirrored(true, false) == cell, "an empty cell holds nothing, and mirrored twice a cell is as it was");

    // What the vertex shader does with what DrawnFrom gives it must land each corner where Place says, or a slope's
    // shape and its picture point different ways.
    TileFlags[] flags = [TileFlags.None, TileFlags.FlipH, TileFlags.FlipV, TileFlags.Transpose];
    foreach (var first in flags)
        foreach (var second in flags)
        {
            var turned = new TileCell(0, 0, 0, TileFlags.Present | first | second);
            var (region, quarter) = turned.DrawnFrom(new Region(0, 0, 1, 1));
            foreach (var corner in (Vector2[])[new(0, 0), new(1, 0), new(0, 1), new(1, 1)])
            {
                var u = region.U0 + (region.U1 - region.U0) * corner.X;
                var v = region.V0 + (region.V1 - region.V0) * corner.Y;
                var at = quarter ? new Vector2(corner.Y, 1 - corner.X) : corner;
                Check(Vector2.Distance(at, turned.Place(u, v)) < 1e-6f, $"the corner the renderer draws for {turned.Flags} is the one Place names");
            }
        }
    Check(new TileCell(0, 0, 0, TileFlags.Present | TileFlags.Transpose | TileFlags.FlipH).Place(0, 0) == new Vector2(1, 0), "a quarter turn to the right takes the top left to the top right");
    Check(new TileCell(0, 0, 0, TileFlags.Present | TileFlags.Transpose | TileFlags.FlipV).Place(0, 0) == new Vector2(0, 1), "and to the left, to the bottom left");
}

// ---- What is not turned -----------------------------------------------------------------------

foreach (var rotation in (float[])[0f, -0f, 0.5f, -MathF.PI, float.Epsilon, float.NaN])
{
    var (sine, cosine) = MathF.SinCos(rotation);
    var turned = new Transform2D { X = 3, Y = -4, ScaleX = -2, ScaleY = 0.5f, Rotation = rotation };
    var plain = new Vector2(3 + 5 * -2 * cosine - 7 * 0.5f * sine, -4 + 5 * -2 * sine + 7 * 0.5f * cosine);
    static (int, int) Bits(float first, float second) => (BitConverter.SingleToInt32Bits(first), BitConverter.SingleToInt32Bits(second));
    Check(Bits(turned.SineCosine.Sine, turned.SineCosine.Cosine) == Bits(sine, cosine), $"the sine and cosine of {rotation} are as they are worked out, to the bit");
    Check(turned.Apply(5, 7) is var placed && Bits(placed.X, placed.Y) == Bits(plain.X, plain.Y), $"and so is a point turned by it: {placed}, not {plain}");
}

// ---- Tile sets --------------------------------------------------------------------------------

{
    var slope = TileSet.Parse("slope.tileset", Encoding.UTF8.GetBytes("""
        { "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0, "tiles": [
          { "at": [0, 0], "collision": "full" },
          { "at": [1, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] },
        ] }] }
        """));
    Check(slope.TileWidth == 16 && slope.TileOf(TileCell.At(0, 0, 0)).Collision == TileCollision.Full, "a tile set says each tile's shape");
    Check(slope.TileOf(TileCell.At(0, 1, 0)) is { Collision: TileCollision.Polygon, Polygon.Length: 3 }, "a slope has its three corners");
    Check(slope.TileOf(TileCell.At(0, 5, 5)).Collision == TileCollision.None && slope.TileOf(TileCell.At(9, 0, 0)).Collision == TileCollision.None
          && slope.TileOf(TileCell.Empty).Collision == TileCollision.None, "and nothing of the rest");

    var unread = false;
    try
    {
        TileSet.Parse("broken.tileset", Encoding.UTF8.GetBytes("""{ "fluxion_tileset": 1, "tile_sise": [8, 8] }"""));
    }
    catch (TileSetException)
    {
        unread = true;
    }
    Check(unread, "a tile set with a key a tile set has not does not read");

    var problems = new List<string>();
    var data = TileSet.Parse("data.tileset", Encoding.UTF8.GetBytes("""
        { "fluxion_tileset": 1, "tile_size": [8, 12],
          "data_layers": [{ "name": "damage", "type": "int" }, { "name": "slippery", "type": "bool" }, { "name": "speed", "type": "float" }],
          "sources": [{ "id": 3, "texture": "res://art/terrain.png", "margin": [1, 2], "separation": [3, 4], "tiles": [
            { "at": [1, 0], "probability": 0.5, "data": { "damage": 2, "slippery": true, "speed": 1 } },
            { "at": [2, 0], "data": { "damage": "lots", "colour": 3 } },
            { "at": [3, 0], "collision": "polygon", "polygon": [[0, 0], [8, 0]] }
          ] }] }
        """), problems.Add);
    var tile = data.TileOf(TileCell.At(3, 1, 0));
    Check(tile.Probability == 0.5f && tile.ValueIn(0, TileDataKind.Int) == TileValue.Of(2) && tile.ValueIn(1, TileDataKind.Bool).Truth
          && tile.ValueIn(2, TileDataKind.Float).Number == 1, "a tile's probability and data read, a whole number a float as well");
    Check(problems.Count == 3 && data.TileOf(TileCell.At(3, 2, 0)).IsPlain && data.TileOf(TileCell.At(3, 3, 0)).IsPlain,
          $"a value of the wrong kind, a layer the set has not and a shape of two corners are said and passed over: {string.Join("; ", problems)}");
    var again = TileSet.Parse("again.tileset", data.ToJson());
    Check(Encoding.UTF8.GetString(again.ToJson()) == Encoding.UTF8.GetString(data.ToJson()) && again.SourceById(3) is { MarginY: 2, SeparationX: 3, TexturePath: "res://art/terrain.png" },
          "a set written back reads as the set it was");

    data.RemoveDataLayer(0);
    Check(data.DataLayers.Count == 2 && data.TileOf(TileCell.At(3, 1, 0)).ValueIn(0, TileDataKind.Bool).Truth, "a layer taken out moves the ones after it up");
    data.SetDataLayerKind(0, TileDataKind.Int);
    Check(data.TileOf(TileCell.At(3, 1, 0)).ValueIn(0, TileDataKind.Int).IsZero, "a layer given another kind forgets its values");
    Check(data.DataOf(TileCell.At(3, 1, 0), "speed") == TileValue.Of(1.0) && data.DataOf(TileCell.At(3, 1, 0), "colour") is null && data.DataOf(TileCell.Empty, "speed") is null,
          "a tile's data asked for by the layer's name");
}

// ---- A chunk's solid tiles --------------------------------------------------------------------

{
    var set = TileSet.Parse("solid.tileset", Encoding.UTF8.GetBytes("""
        { "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0, "tiles": [
          { "at": [0, 0], "collision": "full" }, { "at": [1, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] }
        ] }] }
        """));
    using var application = Make();
    application.SetState(new Empty());
    var world = application.State!.World;
    var map = world.Spawn(Transform2D.At(0, 0), new TileMap2D());
    // A 3 by 2 block, a lone full tile and a slope; the picture-only tile makes nothing.
    for (var x = 0; x < 3; x++)
        for (var y = 0; y < 2; y++) map.PaintTile(x, y, 0, 0);
    map.PaintTile(5, 0, 0, 0);
    map.PaintTile(7, 7, 1, 0);
    map.PaintTile(9, 9, 2, 0);
    Span<TileSolid> solids = stackalloc TileSolid[TileChunk.CellCount];
    var count = TileSolids.Of(world.Module<TileMaps>().ChunkAt(map.Id, 0, 0)!, set, solids);
    Check(count == 3 && solids[0] is { IsBox: true, Width: 3, Height: 2 } && solids[1] is { IsBox: true, X: 5, Width: 1, Height: 1 }
          && solids[2] is { IsBox: false, X: 7, Y: 7 }, "a chunk's solid tiles are as few boxes as they make, and the shaped ones one each");
}

// ---- Maps in a world --------------------------------------------------------------------------

{
    using var application = Make(capture: true);
    application.SetState(new Empty());
    var world = application.State!.World;
    var graphics = application.Plugins.Service<Graphics2D>();
    var physics = world.ModuleOrAdd<PhysicsWorld2D>();
    var maps = world.Module<TileMaps>();
    var solid = graphics.AddTileSet("tiles.tileset", SolidTiles);
    var map = world.Spawn(Transform2D.At(0, 0), TileMap2D.Of(solid));
    map.SetTile(-1, -1, TileCell.At(0, 0, 0));
    map.SetTile(0, 0, TileCell.At(0, 0, 0));
    map.SetTile(1024, 1024, TileCell.At(0, 0, 0));
    application.RunFrame();
    Check(maps.ChunkAt(map.Id, -1, -1) is { X: -1, Y: -1 } && maps.ChunkAt(map.Id, 64, 64) is not null, "chunks are made to the left of, above and far from the origin");
    var drawn = graphics.Renderer!.Stats;
    Check(drawn is { TileChunksDrawn: 2, TileChunksCulled: 1, Drawn: 2 }, $"chunks out of sight are culled before their tiles: {drawn}");
    Check(map.TileAt(-1, -1).Has(TileFlags.Present) && map.EraseTile(-1, -1) && maps.ChunkAt(map.Id, -1, -1) is null && map.TileAt(-1, -1).IsEmpty,
          "an emptied chunk goes");
    Check(!map.EraseTile(-1, -1) && maps.ChunksOf(map.Id).Length == 2, "and emptying nothing changes nothing");

    // The set says which tiles are solid, and the tiles of a chunk are one body.
    map.EraseTile(1024, 1024);
    map.SetTile(1, 0, TileCell.At(0, 0, 0));
    map.SetTile(2, 0, TileCell.At(0, 3, 0));
    physics.Sync();
    Check(physics.BodyCount == 1 && physics.Physics.ShapeCount == 1, $"two solid tiles side by side are one box on one body: {physics.BodyCount} bodies, {physics.Physics.ShapeCount} shapes");
    Check(physics.CastRay(new Vector2(8, -8), new Vector2(8, 24)) is { } hit && hit.Body == map.Id && hit.Collider == map.Id, "a ray stops at the tiles, and names the map");
    Check(physics.CastRay(new Vector2(40, -8), new Vector2(40, 24)) is null, "a tile its set says nothing of stops nothing");

    // As a script casts it, through the scripting API: a hit is a record whose collider is the entity's handle, and
    // none is a hit of no collider.
    var physicsApi = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Physics2D");
    var castRay = physicsApi.Functions.Single(function => function.Name == "PhysicsWorld2D.CastRay");
    Check(physicsApi.Types.Single(type => type.Name == "RayHit2D").Fields.Take(2).All(field => field.Type == "handle") && castRay.Result == "RayHit2D"
          && castRay.Parameters.Select(parameter => parameter.Default).SequenceEqual([null, null, uint.MaxValue, false]),
          "a ray's hit is in the scripting API, its entities as handles");
    var struck = world.AddSystem(new RayProbe(castRay, new Vector2(8, -8), new Vector2(8, 24)));
    var missed = world.AddSystem(new RayProbe(castRay, new Vector2(40, -8), new Vector2(40, 24)));
    world.Step();
    Check(struck.Hit.Body == map.Id && struck.Hit.Point.Y == 0 && struck.Hit.Normal == new Vector2(0, -1) && missed.Hit.Body.IsNone,
          $"and a script's ray gives the entity it met, where and which way: {struck.Hit}");

    // The tiles and the debug drawing as a script of another language calls them: the map by its handle.
    var tilesApi = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Renderer2D");
    ApiFunction TileFunction(string name) => tilesApi.Functions.Single(function => function.Name == name);
    var drawingApi = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.DebugDrawing");
    var line = drawingApi.Functions.Single(function => function.Name == "DebugDrawing.Line");
    Check(TileFunction("Tiles.PaintTile").Parameters[0].Type == "handle" && TileFunction("Tiles.TileAt").Result == "TileCell"
          && TileFunction("Tiles.EraseTile").Result == "bool" && line.Parameters[2].Type == "Color"
          && drawingApi.Types.Single(type => type.Name == "Color").Fields.All(field => field.Type == "float"),
          "the tiles' methods are in the scripting API under Tiles, and debug drawing takes the engine's colour");
    var debug = world.ModuleOrAdd<Fluxion.Plugins.DebugDraw.DebugDrawing>();
    var linesBefore = debug.Frame.Count(Fluxion.DebugDraw.Space.World).Lines;
    var painter = world.AddSystem(new TileProbe(TileFunction("Tiles.PaintTile"), TileFunction("Tiles.TileAt"), line, map.Id.Value));
    world.Step();
    Check(painter.Painted && painter.Read == TileCell.At(0, 3, 0) && map.TileAt(5, 5) == TileCell.At(0, 3, 0)
          && debug.Frame.Count(Fluxion.DebugDraw.Space.World).Lines > linesBefore,
          $"and a script paints a tile, reads it back and draws a line: {painter.Read}");
    world.RemoveSystem(painter);

    // A tile set as a script loads it: a resource of its type, held by its handle as a map holds it.
    Check(tilesApi.Types.Single(type => type.Name == "TileMap2D").Fields.Single(field => field.Name == "TileSet").Type == "handle"
          && TileFunction("TileSets.Load").Result == "handle" && TileFunction("TileSets.State").Parameters[0].Type == "handle",
          "a tile set is in the scripting API as a resource of its type, and a map's set as its handle");
    var loader = world.AddSystem(new TileSetProbe(TileFunction("TileSets.Load"), TileFunction("TileSets.State")));
    application.RunFrame();
    Check(loader.Loaded == solid && loader.State == ResourceState.Ready, $"and a script loads the set by its name and finds it ready: {loader.Loaded}");
    world.RemoveSystem(loader);

    // A set whose file changes: the map's tiles are solid as it says now.
    const string Again = "res://again.tileset";
    void Lay(string text)
    {
        application.Files.Lay(Again, Encoding.UTF8.GetBytes(text));
        application.Resources.Reload([Again]);
        application.Resources.FinishAll();
        physics.Sync();
    }
    Lay(SolidTiles.Replace("full", "none"));
    var ground = world.Spawn(Transform2D.At(0, 1000), TileMap2D.Of(graphics.LoadTileSet(Again)));
    ground.SetTile(0, 0, TileCell.At(0, 0, 0));
    physics.Sync();
    bool IsSolid() => physics.CastRay(new Vector2(8, 990), new Vector2(8, 1024)) is { } met && met.Body == ground.Id;
    Check(!IsSolid(), "a set whose tiles stop nothing");
    Lay(SolidTiles);
    Check(IsSolid(), "stops what falls on it once its file says that its tiles are solid");
    Lay("{ broken");
    Check(IsSolid(), "and a broken file leaves it so");
    ground.Despawn();
    map.EraseTile(5, 5);
    map.EraseTile(0, 0);
    map.EraseTile(1, 0);
    physics.Sync();
    Check(physics.Physics.ShapeCount == 0, "emptied, the tiles stop nothing");

    // A frame of tiles, drawn and kept in step with the physics, takes no memory.
    for (var x = 0; x < 20; x++) map.PaintTile(x, 10, 0, 0);
    for (var warm = 0; warm < 30; warm++) application.RunFrame();
    var before = GC.GetAllocatedBytesForCurrentThread();
    application.RunFrame();
    var frameBytes = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(frameBytes == 0, $"a frame of tiles takes no memory, and this took {frameBytes} bytes");

    map.Despawn();
    application.RunFrame();
    application.RunFrame();
    Check(maps.Maps.IsEmpty && physics.Physics.ShapeCount == 0, "a map's tiles go when the map does, and its bodies with them");
}

{
    using var application = Make();
    application.SetState(new Empty());
    var world = application.State!.World;
    var graphics = application.Plugins.Service<Graphics2D>();
    var maps = world.Module<TileMaps>();

    // Used cells are the smallest rectangle round what is painted, across chunks; another map's are its own.
    var plain = world.Spawn(Transform2D.At(0, 0), new TileMap2D());
    Check(maps.UsedCells(plain.Id) is null && !maps.TryGetBounds(plain.Id, out _, out _), "a map with nothing painted uses no cells");
    plain.SetTile(3, 2, TileCell.At(0, 0, 0));
    plain.SetTile(-20, 40, TileCell.At(0, 0, 0));
    world.Spawn(Transform2D.At(0, 0), new TileMap2D()).SetTile(100, 100, TileCell.At(0, 0, 0));
    Check(maps.UsedCells(plain.Id) is { X: -20, Y: 2, Last: { X: 3, Y: 40 } }, $"used cells across chunks: {maps.UsedCells(plain.Id)}");
    Check(maps.TryGetBounds(plain.Id, out var topLeft, out var bottomRight) && topLeft == new Vector2(-320, 32) && bottomRight == new Vector2(64, 656),
          "and the box they fill, in the map's pixels");

    // A tile's data by its cell, or by a point of the world over it.
    var damage = graphics.AddTileSet("data.tileset", """
        { "fluxion_tileset": 1, "tile_size": [16, 16], "data_layers": [{ "name": "damage", "type": "int" }],
          "sources": [{ "id": 0, "tiles": [{ "at": [1, 0], "data": { "damage": 3 } }] }] }
        """);
    var hurting = world.Spawn(Transform2D.At(100, 0), TileMap2D.Of(damage));
    hurting.SetTile(2, 1, TileCell.At(0, 1, 0));
    hurting.SetTile(3, 1, TileCell.At(0, 0, 0));
    Check(maps.TileData(hurting.Id, 2, 1, "damage") == TileValue.Of(3) && maps.TileData(hurting.Id, 3, 1, "damage") == TileValue.Of(0), "a tile says its data, nought for none");
    Check(maps.TileData(hurting.Id, 4, 1, "damage") is null && maps.TileData(hurting.Id, 2, 1, "speed") is null, "an empty cell or a layer the set has not says nothing");
    Check(maps.CellAt(hurting.Id, new Vector2(140, 20)) == new TileCoordinates(2, 1) && maps.CellAt(hurting.Id, new Vector2(99, -1)) == new TileCoordinates(-1, -1),
          "a point of the world is in the cell under it, the map starting 100 to the right");
    Check(maps.TileDataAt(hurting.Id, new Vector2(140, 20), "damage") == TileValue.Of(3) && maps.CellAt(world.Spawn(Transform2D.At(0, 0)).Id, Vector2.Zero) is null,
          "a tile's data by a point, and no cell of what is no map");

    // A tile's own shape is a polygon, turned the way its cell is.
    var physics = world.ModuleOrAdd<PhysicsWorld2D>();
    var ramp = world.Spawn(Transform2D.At(0, 400), TileMap2D.Of(graphics.AddTileSet("ramp.tileset", Ramp)));
    ramp.SetTile(0, 0, TileCell.At(0, 0, 0));
    physics.Sync();
    // Rising to the right: at its left edge only the last pixels are solid, at its right edge all but the first.
    Check(physics.CastRay(new Vector2(2, 400), new Vector2(2, 410)) is null && physics.CastRay(new Vector2(14, 400), new Vector2(14, 410)) is not null,
          "a ramp rises the way its tile set draws it");
    ramp.SetTile(0, 0, TileCell.At(0, 0, 0).With(TileFlags.FlipH, true));
    physics.Sync();
    Check(physics.CastRay(new Vector2(2, 400), new Vector2(2, 410)) is not null && physics.CastRay(new Vector2(14, 400), new Vector2(14, 410)) is null,
          "flipped, it rises the other way");

    // A map's tiles are written with it under "cells", and its chunks are no entities of the scene.
    plain.Name = "level";
    plain.SetTile(-2, 18, TileCell.At(1, 7, 3).With(TileFlags.FlipH, true));
    plain.SetTile(0, 0, TileCell.At(0, 1, 1));
    var text = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
    Check(text.Contains("\"cells\"") && !text.Contains("TileChunk") && text.Length < 12000, $"a map writes its tiles with itself, a line a chunk: {text.Length} bytes");
    application.SetState(new Empty());
    var copy = application.State!.World;
    Scene.Load(copy, Encoding.UTF8.GetBytes(text), new SceneLoadOptions { Resources = application.Resources });
    var loaded = copy.FindByName("level");
    var cell = loaded.TileAt(-2, 18);
    Check(cell is { Source: 1, X: 7, Y: 3 } && cell.Has(TileFlags.FlipH) && loaded.TileAt(0, 0).X == 1 && loaded.TileAt(5, 5).IsEmpty
          && copy.Module<TileMaps>().ChunkAt(loaded.Id, -1, 1) is not null, "and reads them back");
}

{
    // A crate stands on a tile floor at rest and pushed along it, and falls off its end.
    using var application = Make();
    application.SetState(new Empty());
    var world = application.State!.World;
    world.ModuleOrAdd<PhysicsWorld2D>().Gravity = new Vector2(0, 981);
    var floor = world.Spawn(Transform2D.At(0, 0), TileMap2D.Of(application.Plugins.Service<Graphics2D>().AddTileSet("tiles.tileset", SolidTiles)));
    for (var x = 0; x < 10; x++) floor.PaintTile(x, 0, 0, 0);
    var crate = world.Spawn(Transform2D.At(40, -30), new Sprite2D { Width = 28, Height = 28 }, new RigidBody2D(), new Collider2D());
    for (var frame = 0; frame < 60; frame++) application.RunFrame();
    var resting = crate.Get<Transform2D>().Value.Y + 14;
    Check(MathF.Abs(resting) < 1, $"a crate stands on the tiles: its bottom is at {resting}");
    while (crate.Get<Transform2D>().Value.X < 165)
    {
        crate.Get<RigidBody2D>().Value.LinearVelocity = crate.Get<RigidBody2D>().Value.LinearVelocity with { X = 120 };
        application.RunFrame();
        Check(MathF.Abs(crate.Get<Transform2D>().Value.Y + 14) < 1, "pushed along, it stays on them, also with its middle past their end");
    }
    for (var frame = 0; frame < 30; frame++) application.RunFrame();
    Check(crate.Get<Transform2D>().Value.Y > 20, "off the end, it falls");
}

// ---- What a scene gives the picture ------------------------------------------------------------

{
    using var application = Make(capture: true);
    application.SetState(new Empty());
    var world = application.State!.World;
    var scene = world.Module<Scene2D>();
    world.Spawn(new Background2D { Color = Color.Hex(0x2040C0) });
    world.Spawn(new Background2D { Color = Color.Hex(0xC02020), Priority = -1 });
    world.Spawn(Transform2D.At(0, 0), Sprite2D.Solid(Color.White, 40, 40));
    application.RunFrame();
    Check(scene.Background == Color.Hex(0x2040C0), "the background a scene has, the one of the highest priority");
    scene.ClearColor = Color.Hex(0x204060);
    Check(scene.Background == Color.Hex(0x204060), "and one set in code stands before it");
    scene.ClearColor = null;
    Check(application.Resources.EndingsOf(typeof(TextureId)).Contains(".png") && application.Resources.KindsOf("level.tileset").Single() == typeof(TileSet), "what a texture and a tile set are read from");

    // An instance with tiles of its own: none of those its scene has are left under them.
    string Cells(string place) => $"\"cells\": {{ \"{place}\": \"{Convert.ToBase64String(MemoryMarshal.AsBytes<TileCell>(Enumerable.Repeat(TileCell.At(0, 0, 0), TileChunk.CellCount).ToArray()))}\" }}";
    File.WriteAllText(Path.Combine(folder, "level.json"), $$"""{ "fluxion_scene": 3, "entities": [{ "uuid": "11111111-1111-4111-8111-111111111111", "name": "map", "Transform2D": {}, "TileMap": {}, {{Cells("0,0")}} }] }""");
    Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [{ "uuid": "22222222-2222-4222-8222-222222222222", "name": "other map", "instance": "res://level.json", {{Cells("2,0")}} }] }"""), new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
    var map = world.FindByName("other map");
    Check(map.TileAt(33, 1).Has(TileFlags.Present) && map.TileAt(1, 1).IsEmpty, "an instance has its own tiles and no more");

    // One that has the tiles of its scene taken off has none, and says so when it is saved.
    Scene.Load(world, Encoding.UTF8.GetBytes("""{ "fluxion_scene": 3, "entities": [{ "uuid": "33333333-3333-4333-8333-333333333333", "name": "bare map", "instance": "res://level.json", "removed": ["cells"] }] }"""), new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
    Check(world.FindByName("bare map").TileAt(1, 1).IsEmpty, "an instance's tiles are taken off");
    var bare = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources, Indent = 0 }));
    Check(bare.Contains("\"removed\":[\"cells\"]"), "and are still when it is saved: " + bare);
}

// ---- What a 2D scene names ---------------------------------------------------------------------

{
    const uint SheetWidth = 8, SheetHeight = 4;
    const string Gone = "uid://5b0f1e52-8d4c-4c1d-9a55-1c1f6a2f0b11";
    Directory.CreateDirectory(Path.Combine(folder, "art"));
    File.WriteAllBytes(Path.Combine(folder, "art", "sheet.png"), Fluxion.Image.Image.EncodePng(new byte[SheetWidth * SheetHeight * 4], (int)SheetWidth, (int)SheetHeight));
    File.Copy(Fonts2D.SystemFontPath, Path.Combine(folder, "art", "letters.ttf"));

    using var application = Make();
    var graphics = application.Plugins.Service<Graphics2D>();
    var assets = application.Files.Assets;
    var sheet = assets.EnsureId("res://art/sheet.png");
    Check(application.Resources.ListAssets(typeof(TextureId)).Single() is { Path: "art/sheet.png" } listed && listed.Id == sheet, "the assets a texture can be read from");
    var letters = assets.EnsureId("res://art/letters.ttf");

    // A set of frames goes to a file and comes back, and what no file can say is left out of it.
    var pixelated = graphics.Textures.Load(sheet, TextureFilter.Nearest);
    var made = graphics.SpriteFrames.AddGrid("made", pixelated, 2, 1, new GridAnimation("walk", [0, 1], 8), new GridAnimation("hit", [1], 12, AnimationLoop.None));
    graphics.SpriteFrames.Get(made)!.Animations[0].Frames[1] = graphics.SpriteFrames.Get(made)!.Animations[0].Frames[1] with { Duration = 2 };
    var file = Encoding.UTF8.GetString(SpriteFramesFile.Write(graphics.SpriteFrames.Get(made)!, graphics.Textures));
    Check(file.Contains(sheet.ToString()) && file.Contains("\"filter\": \"nearest\"") && file.Contains("\"loop\": \"none\""), "frames are written with their picture's id, how it is read and how they loop: " + file);
    File.WriteAllText(Path.Combine(folder, "art", "hero.frames"), file);
    var hero = assets.EnsureId("res://art/hero.frames");
    var read = graphics.SpriteFrames.Get(graphics.SpriteFrames.Load(hero))!;
    Check(read.Animations.Count == 2 && read.Animations[0] is { Name: "walk", Speed: 8 } && read.Animations[1].Loop == AnimationLoop.None, "and read back as they were");
    Check(read.Animations[0].Frames[1] == new SpriteFrame(pixelated, 4, 0, 4, 4, 2), "each frame with the texture already held, its region and its time");
    Check(graphics.SpriteFrames.Load(hero) == graphics.SpriteFrames.Load(hero), "a file read twice is one set");
    var older = SpriteFramesFile.Read("""
        { "fluxion_frames": 2, "animations": [
          { "name": "blink", "frames": [{ "texture": "res://art/sheet.png" }, { "texture": "res://art/none.png" }] },
          { "name": "blink", "frames": [] }, { "frames": [] } ] }
        """u8, "older.frames", graphics.Textures);
    Check(older.Animations is [{ Speed: SpriteAnimation.DefaultSpeed, Frames: [{ Texture.IsNone: false, Width: 0 }, { Texture.IsNone: true }] }],
          "an older file's paths are read, and what makes no sense is left out");
    var refused = 0;
    foreach (var text in (string[])["[]", "{}", "{ \"fluxion_frames\": 3 }", "{ not"])
        try
        {
            SpriteFramesFile.Read(Encoding.UTF8.GetBytes(text), "wrong.frames", graphics.Textures);
        }
        catch (FormatException)
        {
            refused++;
        }
    Check(refused == 4, "what is no frames file is refused");

    // A scene keeps the names of what it draws, and its words.
    application.SetState(new Empty());
    var world = application.State!.World;
    var smooth = graphics.Textures.Load(sheet);
    world.Spawn(Transform2D.At(0, 0), Sprite2D.Of(smooth)).Name = "smooth";
    world.Spawn(Transform2D.At(0, 0), Sprite2D.Of(graphics.Textures.Load(sheet, TextureFilter.Nearest, TextureWrap.Repeat))).Name = "sharp";
    world.Spawn(Transform2D.At(0, 0), Sprite2D.Of(graphics.Textures.FromPixels(1, 1, [1, 2, 3, 4]))).Name = "painted";
    world.Spawn(Transform2D.At(0, 0), new Sprite2D(), AnimatedSprite2D.Autoplaying(graphics.SpriteFrames.Load(hero), 0)).Name = "hero";
    var score = world.Spawn(Transform2D.At(0, 0), new Text2D { Font = graphics.Fonts.Load(letters) });
    score.Name = "score";
    score.SetText("Ötven \"pont\"\nmegvan");
    world.Spawn(Transform2D.At(0, 0), new Text2D()).Name = "silent";
    var options = new SceneSaveOptions { Resources = application.Resources };
    var saved = Encoding.UTF8.GetString(Scene.Save(world, options));
    Check(saved.Contains(sheet.ToString()) && saved.Contains(hero.ToString()) && saved.Contains(letters.ToString()) && !saved.Contains("\"index\""),
          "a scene names its pictures, frames and fonts by their ids: " + saved);

    application.SetState(new Empty());
    world = application.State!.World;
    SceneLoadOptions reading = new() { Files = application.Files, Resources = application.Resources };
    Scene.Load(world, Encoding.UTF8.GetBytes(saved), reading);
    TextureId TextureOf(string name) => world.FindByName(name).Get<Sprite2D>().Value.Texture;
    Check(TextureOf("smooth") == smooth && TextureOf("sharp") != smooth && graphics.Textures.SizeOf(TextureOf("sharp")) == (SheetWidth, SheetHeight), "read again, they are the textures already held");
    Check(TextureOf("painted").IsNone, "one painted by code has no name to be saved by");
    Check(world.FindByName("score").Text() is "Ötven \"pont\"\nmegvan" && world.FindByName("silent").Text().IsEmpty, "a text says what it said");
    Check(world.FindByName("score").Get<Text2D>().Value.Font == graphics.Fonts.Load(letters), "in the font it had");
    var again = Encoding.UTF8.GetString(Scene.Save(world, options));
    Check(again == System.Text.RegularExpressions.Regex.Replace(saved, "\\s*\"texture\": null\\s*", ""), "and the scene is written the same again: " + again);

    // Played by name.
    var sprite = world.FindByName("hero").Get<AnimatedSprite2D>();
    sprite.Play("hit");
    Check(sprite.IsPlaying && sprite.CurrentName == "hit", "an animation is played by its name");
    for (var frame = 0; frame < 30; frame++) application.RunFrame();
    Check(!sprite.IsPlaying, "one with no loop comes to its end");
    var unknown = false;
    try
    {
        sprite.Play("fly");
    }
    catch (KeyNotFoundException)
    {
        unknown = true;
    }
    Check(unknown && sprite.CurrentName == "hit", "and one it has not is refused");

    // What cannot be had keeps its name, and an older scene's run-time number is no picture.
    Scene.Load(world, Encoding.UTF8.GetBytes($$"""
        { "fluxion_scene": 3, "entities": [
          { "name": "lost", "Transform2D": {}, "Sprite": { "texture": "{{Gone}}" }, "Text2D": { "font": "{{Gone}}" } },
          { "name": "still", "Transform2D": {}, "Sprite": {}, "AnimatedSprite2D": { "sprite_frames": "{{Gone}}" } },
          { "name": "numbered", "Transform2D": {}, "Sprite": { "texture": { "index": 3 } } } ] }
        """), reading);
    application.RunFrame();
    Check(TextureOf("numbered").IsNone, "a number from another run names nothing");
    var kept = Encoding.UTF8.GetString(Scene.Save(world, options));
    Check(kept.Split(Gone).Length == 4, "a picture, a font and frames that are not there are drawn without, and saved by their names");

    // Shared by who loads it, and gone with the last of them.
    var shared = graphics.Textures.Count;
    var mine = graphics.Textures.Load(sheet, wrap: TextureWrap.Mirror);
    var yours = graphics.Textures.Load(sheet, wrap: TextureWrap.Mirror);
    graphics.Textures.Release(mine);
    Check(mine == yours && graphics.Textures.SizeOf(yours).Width == SheetWidth && graphics.Textures.Count == shared + 1, "a picture two hold stays for the other");
    graphics.Textures.Release(yours);
    Check(graphics.Textures.Count == shared, "and goes with the last");
}

// ---- A scene's pictures, decoded on the loading threads before it opens

{
    using var application = Make();
    application.SetState(new Empty());
    var graphics = application.Plugins.Service<Graphics2D>();
    var assets = application.Files.Assets;
    const int Side = 8, Texels = Side * Side * 4;
    AssetId PictureAt(string name, byte grey)
    {
        var texels = new byte[Texels];
        Array.Fill(texels, grey);
        File.WriteAllBytes(Path.Combine(folder, name), Fluxion.Image.Image.EncodePng(texels, Side, Side));
        return assets.EnsureId("res://" + name);
    }
    var (door, wall, step) = (PictureAt("door.png", 10), PictureAt("wall.png", 20), PictureAt("step.png", 30));
    File.WriteAllText(Path.Combine(folder, "broken.png"), "no picture");
    var broken = assets.EnsureId("res://broken.png");
    File.WriteAllText(Path.Combine(folder, "climb.frames"), $$"""{ "fluxion_frames": 2, "animations": [ { "name": "climb", "speed": 5, "frames": [ { "texture": "{{step}}" }, { "texture": "{{step}}", "region": [0, 0, 4, 4] } ] } ] }""");
    var climb = assets.EnsureId("res://climb.frames");
    File.WriteAllText(Path.Combine(folder, "hall.scene"), $$"""
        { "fluxion_scene": 3, "entities": [
          { "name": "door", "Transform2D": {}, "Sprite": { "texture": "{{door}}" } }, { "name": "other door", "Transform2D": {}, "Sprite": { "texture": "{{door}}" } },
          { "name": "wall", "Transform2D": {}, "Sprite": { "texture": { "file": "{{wall}}", "filter": "nearest" } } }, { "name": "broken", "Transform2D": {}, "Sprite": { "texture": "{{broken}}" } },
          { "name": "climber", "Transform2D": {}, "Sprite": {}, "AnimatedSprite2D": { "sprite_frames": "{{climb}}" } } ] }
        """);
    var textures = graphics.Textures;
    application.State!.LoadScene("res://hall.scene");
    var world = application.State.World;
    TextureId Shown(string name) => world.FindByName(name).Get<Sprite2D>().Value.Texture;
    Check(textures.TakenAhead == 3 && textures.WaitingAhead == (0, 0), $"a scene's pictures and those its animations show are decoded before it opens, and none is held after: {textures.TakenAhead} {textures.WaitingAhead}");
    Check(Shown("door") == Shown("other door") && textures.SizeOf(Shown("door")) == (Side, Side) && textures.ReadingOf(Shown("wall")).Filter == TextureFilter.Nearest
          && textures.SizeOf(Shown("broken")) == (1, 1), "and are what they are when read one by one");
    application.State.LoadScene("res://hall.scene");
    Check(textures.TakenAhead == 3 && textures.WaitingAhead.Bytes == 0, $"what is held already is not decoded again: {textures.TakenAhead}");

    using var narrow = Make();
    var few = narrow.Plugins.Service<Graphics2D>().Textures;
    few.MostAheadBytes = Texels;
    var doorFile = File.ReadAllBytes(Path.Combine(folder, "door.png"));
    using (var waits = few.DecodeAhead(doorFile, "res://door.png"))
        Check(waits is not null && few.DecodeAhead(doorFile, "res://door.png") is null, "with room for one alone, a second is not decoded ahead while the first waits for the graphics card");
    narrow.SetState(new Empty());
    var loading = narrow.State!.LoadSceneAsync("res://hall.scene");
    while (!loading.Finished) narrow.RunFrame();
    Check(loading.Error is null && few.WaitingAhead == (0, 0) && few.SizeOf(narrow.State.World.FindByName("wall").Get<Sprite2D>().Value.Texture) == (Side, Side),
          $"in the background too, and what there was no room for is decoded as it is asked for: {few.TakenAhead} {few.WaitingAhead}");
}

// ---- Parts of a 2D scene that come when the camera is near

{
    using var application = Make();
    application.SetState(new Empty());
    var level = Path.Combine(folder, "street.scene");
    var row = string.Join(", ", Enumerable.Range(0, 5).Select(at => $$"""{ "uuid": "cccccccc-0000-4000-8000-00000000000{{at}}", "name": "House {{at}}", "instance": "res://house.scene", "Transform2D": { "x": {{at * 1000}} }, "SceneLayer": { "within": 300, "size": { "x": 200, "y": 200 } } }"""));
    File.WriteAllText(Path.Combine(folder, "house.scene"), """
        { "fluxion_scene": 3, "entities": [ { "uuid": "dddddddd-0000-4000-8000-000000000000", "name": "House", "Transform2D": {}, "Sprite": {} },
          { "uuid": "dddddddd-0000-4000-8000-000000000001", "parent": "dddddddd-0000-4000-8000-000000000000", "name": "Wall", "Transform2D": {}, "RigidBody2D": { "kind": "static" }, "Collider2D": { "extents": { "x": 8, "y": 8 } } } ] }
        """);
    File.WriteAllText(level, $$"""{ "fluxion_scene": 3, "entities": [ { "name": "Eye", "Transform2D": {}, "Camera2D": {} }, {{row}} ] }""");
    application.State!.LoadScene("res://street.scene");
    var world = application.State.World;
    var eye = world.FindByName("Eye");
    var layers = world.Module<SceneLayers>().Layers.ToList();
    var physics = world.Module<PhysicsWorld2D>();
    string There() => string.Concat(layers.Select(static layer => layer.IsHere ? 1 : 0));
    foreach (var (x, wanted) in ((float, string)[])[(0, "10000"), (1400, "01000"), (1425, "01000"), (1500, "00000"), (4000, "00001"), (0, "10000")])
    {
        eye.Get<Transform2D>().Value.X = x;
        for (var frame = 0; frame < 2000 && There() != wanted; frame++)
        {
            application.RunFrame();
            Thread.Sleep(1);
        }
        for (var frame = 0; frame < 5; frame++) application.RunFrame();
        Check(There() == wanted, $"with the camera at {x} the houses {wanted} are there, and not {There()}: {string.Join(' ', layers.Select(static layer => layer.Distance))}");
        Check(physics.BodyCount == wanted.Count(static there => there == '1'), $"and their walls alone are in the physics: {physics.BodyCount}");
    }
}

// ---- What the project says of pictures and of falling

var project = Path.Combine(folder, "with-settings");
Directory.CreateDirectory(project);
File.WriteAllText(Path.Combine(project, "project.fluxion"), """
    { "fluxion_project": 2, "rendering_2d": { "default_texture_filter": "nearest" }, "physics_2d": { "gravity": [30, 0], "default_angular_damp": 4 } }
    """);
using (var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D"], FixedFrameSeconds = FixedStep,
}))
{
    application.SetState(new Empty());
    var world = application.State!.World;
    var textures = application.Plugins.Service<Graphics2D>().Textures;
    byte[] pixel = [255, 255, 255, 255];
    Check(textures.ReadingOf(textures.FromPixels(1, 1, pixel)).Filter == TextureFilter.Nearest
          && textures.ReadingOf(textures.FromPixels(1, 1, pixel, TextureFilter.Linear)).Filter == TextureFilter.Linear, "a picture is read as the project says, unless it says itself");
    var physics = world.ModuleOrAdd<PhysicsWorld2D>();
    Check(physics.Gravity == new Vector2(30, 0) && physics.DefaultAngularDamp == 4 && physics.DefaultLinearDamp == PhysicsWorld2D.DefaultLinearDampValue, "a world's physics starts as the project says");
    var crate = world.Spawn(Transform2D.At(0, 0), new RigidBody2D(), new Collider2D { Extents = new Vector2(4) });
    for (var step = 0; step < 30; step++) world.Step();
    Check(crate.Get<Transform2D>().Value.X > 1 && MathF.Abs(crate.Get<Transform2D>().Value.Y) < 1e-3f, "and things fall that way");

    // Still walls that hang from the same group, from another one, and from none.
    Entity WallAt(float x, Entity parent)
    {
        var wall = world.Spawn(Transform2D.At(x, 0), new Collider2D { Extents = new Vector2(5) });
        wall.SetParent(parent);
        return wall;
    }
    var (near, far) = (world.Spawn(Transform2D.At(0, 1000)), world.Spawn(Transform2D.At(0, 2000)));
    var (first, second, other, alone) = (WallAt(20, near), WallAt(60, near), WallAt(20, far), WallAt(-500, Entity.None));
    bool Tops(Entity wall, float x, float y, float half) =>
        physics.CastRay(new Vector2(x, y - 90), new Vector2(x, y + 90)) is { } hit && hit.Body == wall.Id && MathF.Abs(hit.Point.Y - (y - half)) < 0.01f;
    world.Step();
    Check(Tops(first, 20, 1000, 5) && Tops(second, 60, 1000, 5) && Tops(other, 20, 2000, 5) && Tops(alone, -500, 0, 5), "walls under groups stand where their groups put them");
    (near.Get<Transform2D>().Value.ScaleX, near.Get<Transform2D>().Value.ScaleY) = (2, 2);
    world.Step();
    Check(Tops(first, 40, 1000, 10) && Tops(second, 120, 1000, 10) && Tops(other, 20, 2000, 5), "made twice as big with their group, and no others");
    near.Get<Transform2D>().Value.Y = 1500;
    second.SetParent(far);
    world.Step();
    Check(Tops(first, 40, 1500, 10) && Tops(second, 60, 2000, 5) && Tops(alone, -500, 0, 5), "moved with it, and as big as the group one was hung from since");
}

PhysicsOfAProject.Run(folder, Check);
FontsOfAProject.Run(folder, Check);
ManyLetters.Run(() => Make(capture: true), Check);

// ---- Any world into a picture ------------------------------------------------------------------

{
    using var application = Make(capture: true);
    application.SetState(new Empty());
    application.RunFrame();
    TilesInView.Run(application, Check);
    StillTiles.Run(application, Check);
    TilesApart.Run(application, Check);
    PicturesReadAgain.Run(application, Check);
    FramesOnTheirFeet.Run(application, Check);
    AnyWorld.Run(application, Check);
    ToolLooks.Run(application, Check);
    LayersSeen.Run(application, Check);
    DeepTrees.Run(application, Check);
    Materials2D.Run(application, Check);
    Passes2D.Run(application, Check);
}

Console.WriteLine($"Fluxion.Renderer2D: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

/// <summary>Paints a tile at 5, 5 and reads it back, and draws a line, each step as a script does, through the
/// scripting API's calls.</summary>
internal sealed unsafe class TileProbe(ApiFunction paint, ApiFunction tileAt, ApiFunction line, ulong map) : GameSystem
{
    public bool Painted;
    public TileCell Read;

    protected override void Update()
    {
        var handle = map;
        int x = 5, y = 5;
        byte column = 3, row = 0, source = 0;
        bool painted;
        void** painting = stackalloc void*[] { &handle, &x, &y, &column, &row, &source };
        paint.Invoke(new ApiArgs(painting), new ApiResult(&painted));
        Painted = painted;
        TileCell read;
        void** reading = stackalloc void*[] { &handle, &x, &y };
        tileAt.Invoke(new ApiArgs(reading), new ApiResult(&read));
        Read = read;
        Vector2 from = Vector2.Zero, to = new(32, 0);
        var color = Fluxion.Core.Graphics.Color.Red;
        void** drawing = stackalloc void*[] { &from, &to, &color };
        line.Invoke(new ApiArgs(drawing), new ApiResult(null));
    }
}

/// <summary>Loads the test's tile set by its name as a script does, through the scripting API's calls, once.</summary>
internal sealed unsafe class TileSetProbe(ApiFunction load, ApiFunction state) : GameSystem
{
    public Handle<TileSet> Loaded;
    public ResourceState State;

    protected override void Update()
    {
        if (!Loaded.IsNone) return;
        var name = "tiles.tileset"u8;
        fixed (byte* bytes = name)
        {
            var text = new ApiText(bytes, (nuint)name.Length);
            Handle<TileSet> loaded;
            void** naming = stackalloc void*[] { &text };
            load.Invoke(new ApiArgs(naming), new ApiResult(&loaded));
            ResourceState found;
            void** held = stackalloc void*[] { &loaded };
            state.Invoke(new ApiArgs(held), new ApiResult(&found));
            (Loaded, State) = (loaded, found);
        }
    }
}

/// <summary>Casts a ray each step as a script does, through the scripting API's call.</summary>
internal sealed unsafe class RayProbe(ApiFunction castRay, Vector2 from, Vector2 to) : GameSystem
{
    public RayHit2D Hit;

    protected override void Update()
    {
        Vector2 start = from, end = to;
        var mask = uint.MaxValue;
        var sensors = false;
        RayHit2D hit;
        void** args = stackalloc void*[] { &start, &end, &mask, &sensors };
        castRay.Invoke(new ApiArgs(args), new ApiResult(&hit));
        Hit = hit;
    }
}
