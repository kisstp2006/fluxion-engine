using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Gives each wall and each hedge of its map the picture that goes on to its neighbours, and lays the tops over all that walks. So a wall is painted
/// with any tile of its kind.</summary>
public sealed class WallEdges : Script
{
    /// <summary>The map of the tops. It is a little higher up the picture, by as much as the walls are high.</summary>
    [PointsAt(typeof(TileMap2D))] public Entity Tops;

    // The sheet has 8 tiles in a row, and two rows of each kind: one tile for each set of neighbours.
    private const int Across = 8, RowsOfAKind = 2, Kinds = 2;
    private const int Up = 1, Right = 2, Down = 4, Left = 8;

    protected override void OnStart()
    {
        if (World.Module<TileMaps>().UsedCells(Entity.Id) is not { } used) return;
        for (var row = used.Y; row < used.Y + used.Height; row++)
            for (var column = used.X; column < used.X + used.Width; column++)
                if (KindAt(column, row) is { } kind) Paint(column, row, kind);
    }

    private void Paint(int column, int row, int kind)
    {
        var neighbours = 0;
        if (KindAt(column, row - 1) == kind) neighbours |= Up;
        if (KindAt(column + 1, row) == kind) neighbours |= Right;
        if (KindAt(column, row + 1) == kind) neighbours |= Down;
        if (KindAt(column - 1, row) == kind) neighbours |= Left;
        var (across, down) = ((byte)(neighbours % Across), (byte)(kind * RowsOfAKind + neighbours / Across));
        Entity.PaintTile(column, row, across, down);
        Tops.PaintTile(column, row, across, down);
    }

    /// <summary>0 for a wall, 1 for a hedge, and nothing for any other tile.</summary>
    private int? KindAt(int column, int row) => Entity.TileAt(column, row) is { IsEmpty: false } tile && tile.Y / RowsOfAKind < Kinds ? tile.Y / RowsOfAKind : null;
}
