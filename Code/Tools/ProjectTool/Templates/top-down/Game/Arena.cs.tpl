using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Knows where the walls are, by the map of tiles that it is on, and what is between two places.</summary>
public sealed class Arena : Script
{
    /// <summary>What a tile says of itself in the tile set where nobody can walk although it is no wall, as in the well.</summary>
    private const string InTheWay = "in_the_way";

    /// <summary>The physics layer that the walls are on.</summary>
    [LayersOf(Fluxion.Core.Project.LayerKind.Physics2D)] public uint Walls = 1;

    private TileRectangle? _cells;

    private TileMaps Maps => World.Module<TileMaps>();

    /// <summary>How wide a tile is. Speeds and lengths in this game are counted in tiles.</summary>
    public float TileSize => Maps.TileSizeOf(Entity.Id).X;

    /// <summary>All that is painted: how large the garden is.</summary>
    public TileRectangle Cells => _cells ??= Maps.UsedCells(Entity.Id) ?? default;

    public bool IsWall(int column, int row) => !IsInside(column, row) || Maps.TileSetOf(Entity.Id)?.TileOf(Maps.TileAt(Entity.Id, column, row)).Collision == TileCollision.Full;

    /// <summary>Whether one can walk there.</summary>
    public bool IsFree(int column, int row) => !IsWall(column, row) && Maps.TileData(Entity.Id, column, row, InTheWay) is not { Truth: true };

    public bool IsInside(int column, int row) => column >= Cells.X && row >= Cells.Y && column < Cells.X + Cells.Width && row < Cells.Y + Cells.Height;

    /// <summary>The tile that a place is in.</summary>
    public (int Column, int Row) CellOf(Vector2 place) => ((int)MathF.Floor(place.X / TileSize), (int)MathF.Floor(place.Y / TileSize));

    public Vector2 MiddleOf(int column, int row) => new Vector2(column + 0.5f, row + 0.5f) * TileSize;

    /// <summary>Whether no wall is between two places.</summary>
    public bool CanSee(Vector2 from, Vector2 to) => World.Module<PhysicsWorld2D>().CastRay(from, to, Walls) is null;
}
