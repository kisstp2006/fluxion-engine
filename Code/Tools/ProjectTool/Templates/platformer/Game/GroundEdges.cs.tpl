using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Gives each tile of earth the edges and the grass it needs beside its neighbours when the game begins. So any tile of earth will do
/// to paint with.</summary>
public sealed class GroundEdges : Script
{
    /// <summary>How many tiles the picture has beside each other.</summary>
    private const int Across = 8;

    /// <summary>The neighbours, once around from the top. The place of each in this list is its bit in a number that says which are earth.</summary>
    private static readonly (int Column, int Row)[] Around = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    /// <summary>All the ways earth can lie around a tile, in the order that the picture has them in. The last is the middle, with earth all around.</summary>
    private static readonly int[] Ways = [.. Enumerable.Range(0, 1 << Around.Length).Select(WithoutLooseCorners).Distinct().Order()];

    private Ground _ground = null!;

    protected override void OnStart()
    {
        _ground = Entity.GetScript<Ground>()!;
        var cells = _ground.Cells;
        for (var row = cells.Y; row < _ground.Bottom; row++)
            for (var column = cells.X; column < cells.X + cells.Width; column++)
            {
                if (!_ground.IsEarth(column, row)) continue;
                var way = Array.IndexOf(Ways, WayAt(column, row));
                // For the middle there are many tiles, with a stone or a root in them: it stays as it was painted.
                if (way < Ways.Length - 1) Entity.PaintTile(column, row, (byte)(way % Across), (byte)(way / Across));
            }
    }

    private int WayAt(int column, int row)
    {
        var way = 0;
        for (var side = 0; side < Around.Length; side++)
            if (GoesOn(column + Around[side].Column, row + Around[side].Row, isAbove: Around[side].Row < 0)) way |= 1 << side;
        return WithoutLooseCorners(way);
    }

    /// <summary>Earth goes on into all that is solid, and past the sides and the bottom of the level. No grass grows under spikes.</summary>
    private bool GoesOn(int column, int row, bool isAbove) =>
        row >= _ground.Bottom || _ground.IsSolid(column, row) || isAbove && _ground.Hurts(column, row);

    /// <summary>The earth across a corner is only seen where there is earth on both sides of that corner.</summary>
    private static int WithoutLooseCorners(int way)
    {
        for (var corner = 1; corner < Around.Length; corner += 2)
        {
            var sides = 1 << (corner - 1) | 1 << ((corner + 1) % Around.Length);
            if ((way & sides) != sides) way &= ~(1 << corner);
        }
        return way;
    }
}
