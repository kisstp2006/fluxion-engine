// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>How a cell is turned. With the transpose first and the flips after it, every quarter turn is three of
/// them: see <see cref="TileCell.Place"/>.</summary>
[Flags]
public enum TileFlags : byte
{
    None = 0,
    /// <summary>Set on a cell that holds a tile at all: a zeroed cell is empty.</summary>
    Present = 1 << 0,
    FlipH = 1 << 1,
    FlipV = 1 << 2,
    /// <summary>Mirrored along its top-left to bottom-right diagonal: the diagonal flip.</summary>
    Transpose = 1 << 3,
}

/// <summary>One tile of a map: which tile of which source of its tile set, and how it is turned. Four bytes, and the
/// sheet's column and row rather than an index, so a tile added to the sheet leaves every painted cell where it
/// was.</summary>
public readonly record struct TileCell(byte Source, byte X, byte Y, TileFlags Flags)
{
    public static TileCell Empty => default;

    /// <summary>The tile at column <paramref name="x"/>, row <paramref name="y"/> of <paramref name="source"/>, the
    /// way round the sheet has it.</summary>
    public static TileCell At(byte source, byte x, byte y) => new(source, x, y, TileFlags.Present);

    public bool IsEmpty => (Flags & TileFlags.Present) == 0;

    public bool Has(TileFlags flag) => (Flags & flag) != 0;

    /// <summary>The same tile mirrored across, upside down, or both; mirrored again, it is as it was.</summary>
    public TileCell Mirrored(bool horizontal, bool vertical) =>
        this with { Flags = Flags ^ (horizontal ? TileFlags.FlipH : 0) ^ (vertical ? TileFlags.FlipV : 0) };

    /// <summary>The same cell with one of the flags on or off.</summary>
    public TileCell With(TileFlags flag, bool on) => this with { Flags = on ? Flags | flag : Flags & ~flag };

    /// <summary>Where a point of the tile's picture lands in the cell, both in fractions from the top left. The
    /// transpose comes first and the flips after it, in the cell's own frame: the renderer places its corners this way
    /// and the physics the corners of a tile's shape, so a slope's shape and its picture point the same way.</summary>
    public Vector2 Place(float u, float v)
    {
        var (x, y) = Has(TileFlags.Transpose) ? (v, u) : (u, v);
        if (Has(TileFlags.FlipH)) x = 1 - x;
        if (Has(TileFlags.FlipV)) y = 1 - y;
        return new(x, y);
    }

    /// <summary>How the renderer draws it: the part of the picture, and whether the quad is turned a quarter
    /// anticlockwise about its middle. The shader reads a corner's u from the quad's own x, so no region can swap the
    /// two: a transposed cell is drawn turned, and its flips fold into the region the other way round.</summary>
    public (Region Region, bool Turned) DrawnFrom(Region picture)
    {
        if (!Has(TileFlags.Transpose))
        {
            if (Has(TileFlags.FlipH)) picture = picture.FlippedX();
            if (Has(TileFlags.FlipV)) picture = picture.FlippedY();
            return (picture, false);
        }
        if (Has(TileFlags.FlipH)) picture = picture.FlippedY();
        if (!Has(TileFlags.FlipV)) picture = picture.FlippedX();
        return (picture, true);
    }
}

/// <summary>A grid of tiles from a <see cref="Renderer2D.TileSet"/>, on its <see cref="Transform2D"/>: cell (0, 0)
/// has its top left corner there, and cells go right and down, negative to the left and above. The cells are kept by
/// the world's <see cref="TileMaps"/> in chunks of sixteen by sixteen, each culled as one and each one static body
/// for its solid tiles; a scene writes them with the map.
/// <code>
/// var terrain = graphics.LoadTileSet(GameAssets.Art.Terrain);
/// var level = World.Spawn(new Transform2D(), TileMap.Of(terrain));
/// level.SetTile(3, 7, TileCell.At(0, 1, 0));
/// </code></summary>
[Component(Name = "TileMap", SnakeCaseFields = true)]
public struct TileMap
{
    /// <summary>What the cells name their tiles in. Without one a map draws its cells as white squares its tint
    /// colours, and stops nothing: a level blocked out before its art exists.</summary>
    public Handle<TileSet> TileSet;
    /// <summary>A colour every tile is multiplied by.</summary>
    public Color Tint = Color.White;
    /// <summary>Drawn with the sprites of this layer, sorted by <see cref="Order"/> inside it.</summary>
    public short Layer;
    public float Order;
    public bool Visible = true;
    /// <summary>The layers its solid tiles are on, and those they stop: the map's own, not each tile's.</summary>
    public uint CollisionLayer = 1, CollisionMask = 1;
    /// <summary>How much its solid tiles grip what slides on them.</summary>
    public float Friction = 0.5f;
    /// <summary>How much what hits its solid tiles bounces off.</summary>
    public float Bounce;
    /// <summary>Whether its solid tiles cast the shadows of the 2D lights that have them; kept with the map for when
    /// the 2D lights are drawn here.</summary>
    public bool LightOcclusion;

    public TileMap() { }

    public static TileMap Of(Handle<TileSet> tiles) => new() { TileSet = tiles };
}

/// <summary>Sixteen by sixteen cells of one map, from <see cref="X"/>, <see cref="Y"/> chunks of the map's origin.
/// Kept beside the world by <see cref="TileMaps"/>, never an entity of its own.</summary>
public sealed class TileChunk
{
    public const int Side = 16;
    public const int CellCount = Side * Side;

    private readonly TileCell[] _cells = new TileCell[CellCount];

    internal TileChunk(int x, int y) => (X, Y) = (x, y);

    public int X { get; }
    public int Y { get; }
    /// <summary>Steps whenever a cell changes, so what was built from it is built again; never 0.</summary>
    public uint Revision { get; private set; } = 1;
    /// <summary>How many of its cells hold a tile.</summary>
    public int Filled { get; private set; }
    public bool IsEmpty => Filled == 0;
    /// <summary>Row after row from its top left.</summary>
    public ReadOnlySpan<TileCell> Cells => _cells;

    public TileCell this[int x, int y] => _cells[y * Side + x];

    /// <summary>Puts a cell in, and says whether that changed anything.</summary>
    internal bool Set(int x, int y, TileCell cell)
    {
        ref var held = ref _cells[y * Side + x];
        if (held == cell) return false;
        Filled += (cell.IsEmpty ? 0 : 1) - (held.IsEmpty ? 0 : 1);
        held = cell;
        Step();
        return true;
    }

    /// <summary>Every cell at once: a scene's.</summary>
    internal void Load(ReadOnlySpan<TileCell> cells)
    {
        cells.CopyTo(_cells);
        Filled = 0;
        foreach (var cell in _cells)
            if (!cell.IsEmpty) Filled++;
        Step();
    }

    private void Step() => Revision = Revision == uint.MaxValue ? 1 : Revision + 1;
}

/// <summary>A cell of a map, counted in tiles from its origin.</summary>
public readonly record struct TileCoordinates(int X, int Y);

/// <summary>Cells <see cref="Width"/> across and <see cref="Height"/> down from (<see cref="X"/>, <see cref="Y"/>).</summary>
public readonly record struct TileRectangle(int X, int Y, int Width, int Height)
{
    /// <summary>The cell at its bottom right.</summary>
    public TileCoordinates Last => new(X + Width - 1, Y + Height - 1);

    internal TileRectangle Including(int x, int y)
    {
        var left = Math.Min(X, x);
        var top = Math.Min(Y, y);
        return new(left, top, Math.Max(X + Width, x + 1) - left, Math.Max(Y + Height, y + 1) - top);
    }
}

/// <summary>One shape a chunk's solid tiles make, in its cells from its top left: a box of tiles its set calls
/// <see cref="TileCollision.Full"/>, or one tile with a shape of its own, turned as its cell says.</summary>
public readonly record struct TileSolid(bool IsBox, byte X, byte Y, byte Width, byte Height, TileCell Cell);

/// <summary>What a chunk's solid tiles make: what the physics builds a chunk's body from.</summary>
public static class TileSolids
{
    /// <summary>The tiles its set calls full, merged into as few boxes as they make, each a run to the right and as
    /// many rows below it as are full all the way across, then one shape for each tile with a polygon of its own;
    /// written into <paramref name="into"/>, which has room for a chunk's every cell, and counted.</summary>
    public static int Of(TileChunk chunk, TileSet tiles, Span<TileSolid> into)
    {
        const int Side = TileChunk.Side;
        const byte None = (byte)TileCollision.None, Full = (byte)TileCollision.Full;
        Span<byte> kinds = stackalloc byte[TileChunk.CellCount];
        var cells = chunk.Cells;
        for (var at = 0; at < cells.Length; at++) kinds[at] = cells[at].IsEmpty ? None : (byte)tiles.TileOf(cells[at]).Collision;
        var count = 0;
        for (var start = 0; start < cells.Length; start++)
        {
            var kind = kinds[start];
            if (kind == None) continue;
            var x = start % Side;
            var y = start / Side;
            kinds[start] = None;
            if (kind == (byte)TileCollision.Polygon)
            {
                into[count++] = new TileSolid(false, (byte)x, (byte)y, 1, 1, cells[start]);
                continue;
            }
            var width = 1;
            while (x + width < Side && kinds[start + width] == Full) width++;
            var height = 1;
            for (; y + height < Side; height++)
            {
                var row = (y + height) * Side + x;
                if (kinds.Slice(row, width).ContainsAnyExcept(Full)) break;
            }
            for (var down = 0; down < height; down++) kinds.Slice((y + down) * Side + x, width).Fill(None);
            into[count++] = new TileSolid(true, (byte)x, (byte)y, (byte)width, (byte)height, cells[start]);
        }
        return count;
    }
}
