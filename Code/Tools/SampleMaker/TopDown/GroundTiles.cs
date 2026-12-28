// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.Showcase;
using static Fluxion.SampleMaker.TopDown.Solids;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>The tiles of the ground: slabs of stone with grass in the gaps between them, and meadow. Grass goes round the edge of each of them, so that any
/// tile can lie beside any other.</summary>
internal static class GroundTiles
{
    private const int Tile = Garden.Tile;

    /// <summary>Slabs of a tile, each by its left, top, right and bottom edge.</summary>
    private static readonly Vector4[][] Paved =
    [
        [new(3, 3, 93, 93)],
        [new(3, 3, 46, 93), new(50, 3, 93, 93)],
        [new(3, 3, 93, 46), new(3, 50, 93, 93)],
        [new(3, 3, 46, 46), new(50, 3, 93, 46), new(3, 50, 46, 93), new(50, 50, 93, 93)],
        [new(3, 3, 93, 58), new(3, 62, 46, 93), new(50, 62, 93, 93)],
        [new(3, 3, 58, 46), new(62, 3, 93, 46), new(3, 50, 34, 93), new(38, 50, 93, 93)],
        // Broken, and with one that is gone.
        [new(3, 3, 52, 38), new(56, 3, 93, 62), new(3, 42, 52, 93), new(56, 66, 93, 93)],
        [new(3, 3, 46, 46), new(50, 3, 93, 46), new(3, 50, 46, 93)],
    ];

    /// <summary>How many tiles lie beside each other in a row of the sheet, and how many rows there are.</summary>
    public const int Columns = 8, Rows = 2;

    /// <summary>What is on the tiles of the second row, which are meadow.</summary>
    private enum Meadow { Plain, Thick, Flowers, Leaves, SteppingStones, RoundStone, Pebbles, Earth }

    public static Model Tiled(int column, int row) => row == 0 ? Of(Paved[column], column, Meadow.Plain) : Of((Meadow)column switch
    {
        Meadow.SteppingStones => [new(8, 14, 44, 46), new(48, 44, 86, 80)],
        Meadow.RoundStone => [new(18, 20, 76, 76)],
        Meadow.Pebbles => [new(16, 24, 30, 36), new(56, 14, 74, 28), new(64, 62, 80, 76), new(24, 66, 36, 76)],
        _ => [],
    }, Columns + column, (Meadow)column);

    private static Model Of(Vector4[] slabs, int seed, Meadow meadow)
    {
        var middle = new Vector2(Tile / 2f);
        var solids = slabs.Select((slab, at) =>
        {
            // No two of them lie alike: one is a little higher, and each leans a little.
            var height = 5 + 2.5f * TiledNoise.OfCell(at, seed, 11);
            var lean = new Vector2(TiledNoise.OfCell(at, seed, 12) - 0.5f, TiledNoise.OfCell(at, seed, 13) - 0.5f) * 0.05f;
            var (from, to) = (new Vector2(slab.X, slab.Y) - middle, new Vector2(slab.Z, slab.W) - middle);
            var round = meadow == Meadow.Plain ? 4 : MathF.Min(to.X - from.X, to.Y - from.Y) * 0.36f;
            var stone = Pillow(new((from + to) / 2, 0), (to - from) / 2, height, round);
            return (Solid)(point => stone(point + new Vector3(0, 0, Vector2.Dot(new Vector2(point.X, point.Y) - (from + to) / 2, lean))));
        }).ToArray();
        var stones = solids.Length == 0 ? point => float.MaxValue : Any(solids);
        bool IsGrass(Vector2 at) => stones(new(at, 1)) > 1.5f;
        return new Model()
            .Add(point => BladeAt(new(point.X, point.Y), seed, meadow, IsGrass) ?? Soil(point, meadow), point => point.Z, 0)
            .Add(point => BladeAt(new(point.X, point.Y), seed, meadow, IsGrass) ?? SlabColor(point), Rough(stones, 0.7f, point => TiledNoise.Soft(new(point.X / 6, point.Y / 6, seed), 16)), 0.08f);

        Vector3 SlabColor(Vector3 point)
        {
            var which = 0;
            for (var at = 1; at < solids.Length; at++)
                if (solids[at](point) < solids[which](point)) which = at;
            var own = TiledNoise.OfCell(which, seed, 14);
            return Garden.Stone(point + new Vector3(0, 0, 40 * own), 0x86848F, 0x696874) * (0.84f + 0.2f * own);
        }
    }

    /// <summary>A flat stone with a round edge.</summary>
    private static Solid Pillow(Vector3 middle, Vector2 half, float height, float round) => point =>
    {
        var past = Vector2.Abs(new Vector2(point.X, point.Y) - new Vector2(middle.X, middle.Y)) - half + new Vector2(round);
        var aside = Vector2.Max(past, Vector2.Zero).Length() + MathF.Min(MathF.Max(past.X, past.Y), 0) - round;
        const float edge = 3;
        var over = new Vector2(aside + edge, point.Z - height + edge);
        return Vector2.Max(over, Vector2.Zero).Length() + MathF.Min(MathF.Max(over.X, over.Y), 0) - edge;
    };

    private static Vector3 Soil(Vector3 point, Meadow meadow)
    {
        var spots = Math.Clamp(0.5f + TiledNoise.Clouds(new(point.X / 24, point.Y / 24, 3), 4, 4), 0, 1);
        var grass = Vector3.Lerp(Model.ColorOf(0x344B3C), Model.ColorOf(0x435E44), spots);
        if (meadow != Meadow.Earth) return grass;
        var bare = Math.Clamp((Tile * 0.36f - new Vector2(point.X, point.Y).Length()) / 14 + 2 * (spots - 0.5f), 0, 1) * 0.8f;
        return Vector3.Lerp(grass, Vector3.Lerp(Model.ColorOf(0x4A4A40), Model.ColorOf(0x5D5848), spots), bare);
    }

    /// <summary>The blade of grass, the petal or the leaf that is seen at a place, or none.</summary>
    private static Vector3? BladeAt(Vector2 at, int seed, Meadow meadow, Func<Vector2, bool> isGrass)
    {
        const int cells = 14;
        const float size = Tile / (float)cells;
        var place = (at + new Vector2(Tile / 2f)) / size;
        var (column, row) = ((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));
        // From before to behind: the first one that is there hides the others.
        for (var below = 2; below >= -1; below--)
            for (var beside = -1; beside <= 1; beside++)
            {
                var (x, y) = (column + beside, row + below);
                // At the edge of a tile all of them have the same blades, and so nobody sees where it ends.
                var isEdge = x <= 0 || y <= 0 || x >= cells - 1 || y >= cells - 1;
                var (cellX, cellY, own) = ((x + cells) % cells, (y + cells) % cells, isEdge ? 0 : seed + 1);
                float Number(int which) => TiledNoise.OfCell(cellX, cellY, own * 32 + which);
                if (Number(0) > (meadow switch { Meadow.Thick => 1, Meadow.Earth => isEdge ? 0.8f : 0.12f, _ => 0.72f })) continue;
                var root = new Vector2(x + Number(1), y + Number(2)) * size - new Vector2(Tile / 2f);
                if (!isGrass(root)) continue;
                if (Flower(at - root, meadow, isEdge ? 1 : Number(6), Number(7)) is { } petal) return petal;
                var tip = root + new Vector2((Number(3) - 0.5f) * 8, -5 - 7 * Number(4));
                var along = Math.Clamp(Vector2.Dot(at - root, tip - root) / (tip - root).LengthSquared(), 0, 1);
                if (Vector2.Distance(at, Vector2.Lerp(root, tip, along)) > 1.5f * (1 - 0.75f * along)) continue;
                return Vector3.Lerp(Model.ColorOf(0x406048), Model.ColorOf(0x6B8F5C), along * 0.7f + 0.3f * Number(5));
            }
        return null;
    }

    private static Vector3? Flower(Vector2 from, Meadow meadow, float chance, float color)
    {
        if (meadow == Meadow.Flowers && chance < 0.09f)
        {
            from.Y += 5;
            var turn = MathF.Atan2(from.Y, from.X) * 5 + color * 6;
            if (from.Length() < 1.7f) return Model.ColorOf(0xC9A550);
            if (from.Length() < 3.6f + 1.2f * MathF.Cos(turn)) return Model.ColorOf(color < 0.6f ? 0xC9C6DAu : 0xA78CC4u);
        }
        if (meadow == Meadow.Leaves && chance < 0.12f)
        {
            var (sine, cosine) = MathF.SinCos(color * MathF.Tau);
            var turned = new Vector2(from.X * cosine - from.Y * sine, from.X * sine + from.Y * cosine);
            if ((turned / new Vector2(6, 2.8f)).Length() < 1) return MathF.Abs(turned.Y) < 0.6f ? Model.ColorOf(0x6E4A3C) : Model.ColorOf(color < 0.5f ? 0xA5694Au : 0xB58A50u);
        }
        return null;
    }
}
