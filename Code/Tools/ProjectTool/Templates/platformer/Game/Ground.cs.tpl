using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Says what the tiles of its map do: hold, hurt, or let through from below. That stands with each tile in the tile set.</summary>
public sealed class Ground : Script
{
    // The names of the tile set's own data.
    private const string OneWay = "one_way", Earth = "earth", Spiky = "hurts";

    private TileRectangle? _cells;

    private TileMaps Maps => World.Module<TileMaps>();

    /// <summary>How wide a tile is. All else in this game is counted in tiles.</summary>
    public float TileSize => Maps.TileSizeOf(Entity.Id).X;

    /// <summary>All that is painted: how large the level is.</summary>
    public TileRectangle Cells => _cells ??= Maps.UsedCells(Entity.Id) ?? default;

    /// <summary>The row below the lowest tile.</summary>
    public int Bottom => Cells.Y + Cells.Height;

    /// <summary>Whether nothing gets through the tile. At both sides the level ends as if at a wall.</summary>
    public bool IsSolid(int column, int row) => column < Cells.X || column >= Cells.X + Cells.Width ||
        Maps.TileSetOf(Entity.Id)?.TileOf(Maps.TileAt(Entity.Id, column, row)).Collision == TileCollision.Full;

    /// <summary>Whether one can stand on the tile: a solid one, or a board that one comes up through from below.</summary>
    public bool Holds(int column, int row) => IsSolid(column, row) || Says(column, row, OneWay);

    public bool Hurts(int column, int row) => Says(column, row, Spiky);

    public bool IsEarth(int column, int row) => Says(column, row, Earth);

    private bool Says(int column, int row, string name) => Maps.TileData(Entity.Id, column, row, name) is { Truth: true };

    /// <summary>Whether a solid tile of the column is anywhere between two heights.</summary>
    public bool IsWall(int column, float top, float bottom)
    {
        for (var row = (int)MathF.Floor(top); row < bottom; row++)
            if (IsSolid(column, row)) return true;
        return false;
    }

    /// <summary>Whether a tile of the row holds who stands on it from one place to another. Boards count only where they are asked for.</summary>
    public bool IsFloor(int row, float left, float right, bool withBoards)
    {
        for (var column = (int)MathF.Floor(left); column < right; column++)
            if (withBoards ? Holds(column, row) : IsSolid(column, row)) return true;
        return false;
    }

    /// <summary>Where a thing is, in tiles.</summary>
    public Vector2 PlaceOf(Entity thing) => thing.Get<Transform2D>().Value.Position / TileSize;

    public void Put(Entity thing, Vector2 place) => thing.Get<Transform2D>().Value.Position = place * TileSize;
}
