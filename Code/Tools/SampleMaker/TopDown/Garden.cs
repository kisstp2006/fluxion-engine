// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.Showcase;
using static Fluxion.SampleMaker.TopDown.Solids;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>What stands in the garden: walls and hedges, each made to meet its neighbours, lamps, hatches and the well.</summary>
internal static class Garden
{
    /// <summary>How wide a tile is, and how high the walls are.</summary>
    public const int Tile = 96, WallHeight = 60;

    /// <summary>The neighbours that a piece of a wall goes on to, as the script WallEdges counts them: above it in the picture, right, below and left.</summary>
    [Flags]
    public enum Sides { None = 0, Up = 1, Right = 2, Down = 4, Left = 8 }

    private const float Half = Tile / 2f;
    private const uint Mortar = 0x5E5B63, Iron = 0x3F4653, Brass = 0xD2A14C;

    public static Model Wall(Sides sides)
    {
        const float inset = 5, cap = 13;
        var body = Reaching(sides, Half - inset, 0, WallHeight - cap + 2, 2);
        var stones = Reaching(sides, Half - inset + 3, WallHeight - cap, WallHeight, 4);
        // The stones on top lie two to a tile, one behind the other in walls that go up the picture.
        var joints = Any(Grid(Tile / 2f, 0), sides is Sides.Up or Sides.Down or (Sides.Up | Sides.Down) ? Grid(Tile / 2f, 1) : _ => float.MaxValue);
        return new Model()
            .Add(Brick, Without(body, Courses()), 0.1f)
            .Add(point => Stone(point, 0xA5A0AA, 0x84808F), Without(stones, Both(joints, Above(WallHeight - 3))), 0.12f);

        static Vector3 Brick(Vector3 point)
        {
            var (across, course) = BrickAt(point);
            const int inATile = (int)(Tile / BrickLength);
            // The next tile has the same bricks, so that one that lies in both has one colour.
            var brick = (((int)MathF.Floor(across + 0.5f) % inATile) + inATile) % inATile;
            return Vector3.Lerp(Model.ColorOf(0xA97766), Model.ColorOf(0x84707A), TiledNoise.OfCell(brick, (int)course, 3));
        }
    }

    public static Model Hedge(Sides sides)
    {
        var body = Reaching(sides, Half - 7, 0, WallHeight - 4, 13);
        return new Model().Add(point =>
        {
            var leaf = Leaves(point);
            return Vector3.Lerp(Model.ColorOf(0x24483B), Model.ColorOf(leaf > 0.86f ? 0x7FA653u : 0x4E8250u), leaf) * (0.72f + 0.28f * point.Z / WallHeight);
        }, Rough(body, 6, Leaves), 0.12f);
    }

    /// <summary>A lamp on its post: a globe of glass, so that it is seen from above too.</summary>
    public static Model Lamp()
    {
        const float height = 112;
        return new Model()
            .Add(point => Stone(point, 0x9A96A0, 0x7A7785), Any(Post(new(0, 0, 0), 17, 9, 3), Post(new(0, 0, 8), 11, 8, 3)), 0.15f)
            .Add(Iron, Any(Post(new(0, 0, 10), 4, height - 26, 1.5f), Ball(new(0, 0, 42), 6), Post(new(0, 0, height - 20), 11, 7, 3), Ring(new(0, 0, height), Vector3.UnitZ, 17.5f, 1.7f)), 0.6f)
            .Add(0xFFE9B8, Ball(new(0, 0, height), 16.5f), shines: true)
            .Add(Brass, Any(Both(Ball(new(0, 0, height), 17.6f), Above(height + 15.2f)), Ball(new(0, 0, height + 20), 3.6f)), 0.8f);
    }

    /// <summary>The rim of a hatch in the ground and the hole in it.</summary>
    public static Model Hatch()
    {
        var rim = Without(Post(new(0, 0, -6), 47, 15, 4), Post(new(0, 0, -30), 34, 80, 1));
        return new Model()
            .Add(point => Stone(point, 0x9A96A0, 0x7A7785), Without(rim, Rays(10, 1.3f)), 0.15f)
            .Add(0x0E0B14, Post(new(0, 0, -8), 38, 4, 1), 0);
    }

    /// <summary>Its lid, with the shape of a key on it.</summary>
    public static Model Lid() => new Model()
        .Add(point => Model.ColorOf(MathF.Abs(new Vector2(point.X, point.Y).Length() - 27) < 1.6f ? 0x2A2F3Au : 0x565E6E), Without(Post(new(0, 0, 0), 36, 8, 3), Moved(Ring(new(0, 0, 9), Vector3.UnitZ, 31, 1.4f), Vector3.Zero)), 0.55f)
        .Add(Brass, Any(Around(8, Ball(new(31, 0, 8), 2.2f)), Ring(new(9, 0, 9), Vector3.UnitZ, 6.5f, 2.6f), Ring(new(-9, 0, 9), Vector3.UnitZ, 6.5f, 2.6f), Post(new(0, 0, 5), 4, 7, 1)), 0.8f);

    /// <summary>The well in the middle, three tiles across.</summary>
    public static Model Well()
    {
        const float radius = 128, height = 46;
        var rim = Without(Post(Vector3.Zero, radius, height, 7), Post(new(0, 0, -9), radius - 24, 80, 4));
        var course = Both(Ring(new(0, 0, 26), Vector3.UnitZ, radius, 1.8f), Post(Vector3.Zero, radius + 9, height, 0));
        return new Model()
            .Add(point => Stone(point, 0xA5A0AA, 0x807C8C), Without(rim, Any(Rays(18, 1.5f), course)), 0.15f)
            .Add(0x3E3B45, Without(Post(new(0, 0, 0), radius - 3, height - 5, 2), Post(new(0, 0, -9), radius - 21, 80, 4)), 0)
            .Add(point => Vector3.Lerp(Model.ColorOf(0x2F6F7E), Model.ColorOf(0x1B4256), new Vector2(point.X, point.Y).Length() / radius), Post(Vector3.Zero, radius - 18, 24, 0), 0.5f)
            .Add(point => Stone(point, 0xA5A0AA, 0x807C8C), Any(Post(new(0, 0, 0), 22, 74, 6), Without(Post(new(0, 0, 70), 50, 14, 7), Post(new(0, 0, 78), 41, 20, 3)), Post(new(0, 0, 76), 12, 24, 5)), 0.2f)
            .Add(Brass, Ball(new(0, 0, 106), 9), 0.85f);
    }

    /// <summary>A block in the middle of its tile that goes on to the neighbours that are there.</summary>
    private static Solid Reaching(Sides sides, float half, float bottom, float top, float round)
    {
        const float past = 30;
        var (middle, tall) = ((bottom + top) / 2, (top - bottom) / 2);
        Solid Arm(float x, float y) => Block(new(x * past, y * past, middle), new(half + MathF.Abs(x) * past, half + MathF.Abs(y) * past, tall), round);
        List<Solid> parts = [Arm(0, 0)];
        if (sides.HasFlag(Sides.Up)) parts.Add(Arm(0, -1));
        if (sides.HasFlag(Sides.Right)) parts.Add(Arm(1, 0));
        if (sides.HasFlag(Sides.Down)) parts.Add(Arm(0, 1));
        if (sides.HasFlag(Sides.Left)) parts.Add(Arm(-1, 0));
        // Where four pieces meet, each has to fill its corner, or there is a hole between them.
        var gap = Half - half + round;
        void Fill(Sides both, float x, float y)
        {
            if (sides.HasFlag(both)) parts.Add(Block(new(x * Half, y * Half, middle), new(gap, gap, tall), 0));
        }
        Fill(Sides.Up | Sides.Right, 1, -1);
        Fill(Sides.Right | Sides.Down, 1, 1);
        Fill(Sides.Down | Sides.Left, -1, 1);
        Fill(Sides.Left | Sides.Up, -1, -1);
        return Any([.. parts]);
    }

    /// <summary>Narrow gaps from the middle outwards.</summary>
    private static Solid Rays(int count, float half) => point =>
    {
        var turn = MathF.Atan2(point.Y, point.X) / MathF.Tau * count;
        return MathF.Abs(turn - MathF.Round(turn)) * MathF.Tau / count * new Vector2(point.X, point.Y).Length() - half;
    };

    /// <summary>Narrow gaps across x or y, so far apart.</summary>
    private static Solid Grid(float apart, int axis) => point =>
    {
        var at = point[axis] / apart;
        return MathF.Abs(at - MathF.Round(at)) * apart - 1.1f;
    };

    private const float CourseHeight = 15, BrickLength = 32;

    /// <summary>Which brick of the front a point is in: how many bricks along, and in which row.</summary>
    private static (float Across, float Course) BrickAt(Vector3 point)
    {
        var course = MathF.Floor(point.Z / CourseHeight);
        return ((point.X + point.Y + (course % 2 == 0 ? 0 : BrickLength / 2)) / BrickLength, course);
    }

    /// <summary>The gaps between the bricks.</summary>
    private static Solid Courses() => point =>
    {
        var (across, _) = BrickAt(point);
        var (beside, above) = (MathF.Abs(across - MathF.Round(across)) * BrickLength, point.Z / CourseHeight);
        return MathF.Min(beside, MathF.Abs(above - MathF.Round(above)) * CourseHeight) - 0.9f;
    };

    private const int StoneSpots = 4;

    /// <summary>The colour of stone, lighter and darker by spots. The next tile goes on with it.</summary>
    public static Vector3 Stone(Vector3 point, uint light, uint dark)
    {
        var spots = TiledNoise.Clouds(point * StoneSpots / Tile, StoneSpots, 4);
        return Vector3.Lerp(Model.ColorOf(dark), Model.ColorOf(light), Math.Clamp(0.55f + spots * 0.9f, 0, 1));
    }

    /// <summary>Little round leaves, one beside the other: from 0 between them to 1 in the middle of one.</summary>
    private static float Leaves(Vector3 point)
    {
        const int acrossATile = 9;
        // Seen from above, and in front from before. The next tile goes on with it.
        var (nearest, _, own) = TiledNoise.Cells(new Vector2(point.X, point.Y - point.Z * 0.9f) * acrossATile / Tile, acrossATile);
        return Math.Clamp(1 - nearest * 0.9f, 0, 1) * (0.7f + 0.3f * own);
    }
}
