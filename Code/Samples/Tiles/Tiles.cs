// SPDX-License-Identifier: MIT OR Apache-2.0
// Tile maps: a level painted from a tile set, every way a tile turns, a map blocked out with no tile set, a turned
// map, and crates landing on them.
//
// Left mouse paints ground where the pointer is, right mouse erases it, space drops a crate there. F3 shows what the
// physics sees, F11 fills the screen, Escape leaves.
//
// The sheet is drawn here, eight tiles of sixteen pixels, and the tile set says which of them are solid: ground,
// brick, checker and stone whole, the ramp by the three corners of its slope. A map's solid tiles are one static body
// a chunk, so the crates stand on them as on any collider. A cell is a tile and how it is turned: the row of arrows
// is one tile eight ways, as drawn, flipped across, upside down, both, and each of those along the diagonal, which
// with the flips is every quarter turn.
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.DebugDraw;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace Fluxion.Samples.Tiles;

internal static class Rules
{
    public const float FieldWidth = 960, FieldHeight = 540;
    public const int TilePixels = 16, SheetColumns = 4, SheetRows = 2;
    public const float MapScale = 2, CrateSize = 28, CrateFriction = 0.7f;
    /// <summary>A hundred pixels to the metre, falling as things do on Earth.</summary>
    public const float Gravity = 981;
    public const int LevelWidth = 30, FloorRow = 15, StoneRow = 16;
    public const float SlopeTurn = 0.25f;
}

internal static class Theme
{
    public static readonly Color Background = Color.Hex(0x11151C);
    public static readonly Color Crate = Color.Oklch(0.74f, 0.12f, 65);
    public static readonly Color Blocked = Color.Hex(0x7FD1AE);
    public static readonly Color Turned = Color.Hex(0xFFE0D8);
}

/// <summary>Where each tile is on the sheet.</summary>
internal static class Sheet
{
    public static readonly TileCell Ground = TileCell.At(0, 0, 0), Brick = TileCell.At(0, 1, 0), Ramp = TileCell.At(0, 2, 0),
        Grass = TileCell.At(0, 3, 0), Water = TileCell.At(0, 0, 1), Arrow = TileCell.At(0, 1, 1), Checker = TileCell.At(0, 2, 1),
        Stone = TileCell.At(0, 3, 1);

    public const string TileSetText = """
        {
          "fluxion_tileset": 1,
          "tile_size": [16, 16],
          "data_layers": [{ "name": "damage", "type": "int" }],
          "sources": [{ "id": 0, "tiles": [
            { "at": [0, 0], "collision": "full" },
            { "at": [1, 0], "collision": "full" },
            { "at": [2, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] },
            { "at": [0, 1], "data": { "damage": 1 } },
            { "at": [2, 1], "collision": "full" },
            { "at": [3, 1], "collision": "full" }
          ] }]
        }
        """;

    /// <summary>The eight tiles, drawn by rule rather than read: every pixel a whole number of each colour, so both
    /// engines draw the same sheet.</summary>
    public static TextureId Draw(Textures2D textures)
    {
        const int Width = Rules.SheetColumns * Rules.TilePixels, Height = Rules.SheetRows * Rules.TilePixels, BytesPerPixel = 4;
        var pixels = new byte[Width * Height * BytesPerPixel];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                PixelOf(x / Rules.TilePixels + y / Rules.TilePixels * Rules.SheetColumns, x % Rules.TilePixels, y % Rules.TilePixels)
                    .CopyTo(pixels.AsSpan((y * Width + x) * BytesPerPixel));
        return textures.FromPixels(Width, Height, pixels, TextureFilter.Nearest);
    }

    private static byte[] PixelOf(int tile, int x, int y)
    {
        byte[] clear = [0, 0, 0, 0], earth = [0x6B, 0x4A, 0x2F, 0xFF], leaf = [0x5F, 0xA0, 0x3C, 0xFF];
        return tile switch
        {
            // Ground: earth with a grass top and a speck here and there.
            0 => y < 2 ? leaf : (x * 7 + y * 3) % 11 == 0 ? [0x52, 0x38, 0x24, 0xFF] : earth,
            // Brick: courses of eight, each half a brick along from the last.
            1 => y % 8 == 0 || (x + y / 8 * 8) % 16 == 0 ? [0x8A, 0x84, 0x7A, 0xFF] : [0xA4, 0x4A, 0x3A, 0xFF],
            // A ramp rising to the right, grass along its slope.
            2 => x + y < 15 ? clear : x + y < 17 ? leaf : earth,
            // Grass: blades, and nothing between them.
            3 => y >= 10 && x % 3 == 1 ? [0x7C, 0xC8, 0x4E, 0xFF] : clear,
            // Water, see-through, with a ripple.
            4 => (x + y * 2) % 8 == 0 ? [0x7F, 0xB6, 0xE8, 0xC0] : [0x2E, 0x6F, 0xB8, 0xC0],
            // An arrow pointing right, a mark at its top left so a turn shows.
            5 => x < 3 && y < 3 ? [0xE0, 0x50, 0x50, 0xFF]
                : x is >= 9 and <= 14 && Math.Abs(2 * y - 15) <= 2 * (14 - x) + 1 || x is >= 2 and <= 10 && y is 7 or 8 ? [0xF2, 0xC9, 0x4C, 0xFF]
                : [0x22, 0x28, 0x33, 0xFF],
            // Checker, four pixels a square.
            6 => (x / 4 + y / 4) % 2 == 0 ? [0xC9, 0xD3, 0xDF, 0xFF] : [0x5A, 0x66, 0x78, 0xFF],
            // Stone with a darker edge.
            _ => x == 0 || y == 0 || x == 15 || y == 15 ? [0x4C, 0x52, 0x5C, 0xFF] : [0x70, 0x78, 0x84, 0xFF],
        };
    }
}

/// <summary>The level, the arrows, the blocked-out map, the turned slope and the crates.</summary>
public sealed class TilesGame(bool showViews) : GameState
{
    private Entity _level;

    protected override void OnActivated()
    {
        var scene = World.Module<Scene2D>();
        scene.ClearColor = Theme.Background;
        World.ModuleOrAdd<PhysicsWorld2D>().Gravity = new Vector2(0, Rules.Gravity);
        var debug = World.ModuleOrAdd<DebugDrawing>();
        debug.Views.Colliders = showViews;
        World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2), Camera2D.Fitting(Rules.FieldWidth, Rules.FieldHeight));

        var tiles = TileSet.Parse("tiles.tileset", Encoding.UTF8.GetBytes(Sheet.TileSetText));
        tiles.SourceById(0)!.Texture = Sheet.Draw(scene.Textures);
        var set = scene.Library!.AddTileSet("tiles.tileset", tiles);

        _level = World.Spawn(new Transform2D { ScaleX = Rules.MapScale, ScaleY = Rules.MapScale }, new TileMap2D { TileSet = set, SortLayer = -1 });
        // The floor, a pool in it, and stone under it all.
        for (var x = 0; x < Rules.LevelWidth; x++)
        {
            _level.SetTile(x, Rules.FloorRow, x is >= 18 and < 22 ? Sheet.Water : Sheet.Ground);
            _level.SetTile(x, Rules.StoneRow, Sheet.Stone);
        }
        // A hill: a ramp up, a top, a ramp down.
        _level.SetTile(4, 14, Sheet.Ramp);
        for (var x = 5; x < 8; x++) _level.SetTile(x, 14, Sheet.Ground);
        _level.SetTile(8, 14, Sheet.Ramp.With(TileFlags.FlipH, true));
        // A brick wall, and a platform of checker.
        for (var y = 11; y < 15; y++)
        {
            _level.SetTile(24, y, Sheet.Brick);
            _level.SetTile(25, y, Sheet.Brick);
        }
        for (var x = 12; x < 18; x++) _level.SetTile(x, 9, Sheet.Checker);
        foreach (var x in (ReadOnlySpan<int>)[1, 2, 10, 11, 20]) _level.SetTile(x, 14, Sheet.Grass);

        // One arrow, eight ways round.
        ReadOnlySpan<TileFlags> ways =
        [
            TileFlags.None, TileFlags.FlipH, TileFlags.FlipV, TileFlags.FlipH | TileFlags.FlipV, TileFlags.Transpose,
            TileFlags.Transpose | TileFlags.FlipH, TileFlags.Transpose | TileFlags.FlipV, TileFlags.Transpose | TileFlags.FlipH | TileFlags.FlipV,
        ];
        for (var at = 0; at < ways.Length; at++) _level.SetTile(3 + 2 * at, 3, Sheet.Arrow with { Flags = Sheet.Arrow.Flags | ways[at] });

        // Blocked out before its art exists: white squares, tinted, stopping nothing.
        var blocked = World.Spawn(Transform2D.At(640, 96), new TileMap2D { Tint = Theme.Blocked });
        for (var x = 0; x < 6; x++)
            for (var y = 0; y < 3; y++) blocked.SetTile(x, y, TileCell.At(0, 0, 0));

        // A map turned and tinted, its stones a slope the crates stand on.
        var slope = World.Spawn(new Transform2D { X = 760, Y = 300, Rotation = Rules.SlopeTurn, ScaleX = Rules.MapScale, ScaleY = Rules.MapScale },
            new TileMap2D { TileSet = set, Tint = Theme.Turned });
        for (var y = -1; y <= 1; y++)
            for (var x = -2; x <= 2; x++) slope.SetTile(x, y, Sheet.Stone);

        Crate(464, 200);
        Crate(300, 300);
        Crate(760, 150);

        World.AddSystem(new ToggleViews(debug));
        World.AddSystem(new Edit(this, scene));
    }

    protected override void ProcessInput()
    {
        if (Application.Input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (Application.Input.Keyboard.JustPressed(Key.F11) && Application.Window is { } window)
            window.Fullscreen = new Fullscreen { Kind = window.Fullscreen.Kind == FullscreenKind.Windowed ? FullscreenKind.Borderless : FullscreenKind.Windowed };
    }

    private void Crate(float x, float y) =>
        World.Spawn(Transform2D.At(x, y).Interpolated(), Sprite2D.Solid(Theme.Crate, Rules.CrateSize, Rules.CrateSize), new RigidBody2D(),
            new Collider2D { Friction = Rules.CrateFriction });

    /// <summary>F3: the colliders, the tiles' among them.</summary>
    [RunIn(Phase.Input)]
    internal sealed class ToggleViews(DebugDrawing debug) : GameSystem
    {
        protected override void Update()
        {
            if (Input.Keyboard.JustPressed(Key.F3)) debug.Views.Colliders = !debug.Views.Colliders;
        }
    }

    /// <summary>Ground painted where the left button is held, erased where the right one is; a crate where space or a
    /// controller's A went down.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Edit(TilesGame game, Scene2D scene) : GameSystem
    {
        protected override void Update()
        {
            var at = scene.PointerInWorld;
            if (Input.Keyboard.JustPressed(Key.Space) || Input.Gamepads.Any.JustPressed(GamepadButton.A)) game.Crate(at.X, at.Y);
            var maps = World.Module<TileMaps>();
            if (maps.CellAt(game._level.Id, at) is not { } cell) return;
            if (Input.Mouse.IsDown(MouseButton.Left)) game._level.SetTile(cell.X, cell.Y, Sheet.Ground);
            if (Input.Mouse.IsDown(MouseButton.Right)) game._level.EraseTile(cell.X, cell.Y);
        }
    }
}
