// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.Platformer.Paints;

namespace Fluxion.SampleMaker.Platformer;

/// <summary>The tiles the level is painted with, on one sheet: earth with grass on it for each way its neighbours can be, stones, boards, spikes, and
/// what grows in front of and behind them. A tile goes on past its edges into the gap around it, so that nothing of another is seen at its edge.</summary>
internal static class GroundPictures
{
    private const int Side = 96, Gap = 2, Across = 8, Down = 11, Step = Side + 2 * Gap;
    private const float Corner = 22;

    [Flags]
    private enum Beside { None = 0, North = 1, NorthEast = 2, East = 4, SouthEast = 8, South = 16, SouthWest = 32, West = 64, NorthWest = 128 }

    /// <summary>The ways the ground beside a tile can be, in their order on the sheet, which <c>GroundEdges.cs</c> of the sample counts them in too:
    /// a neighbour across a corner matters only where there is ground on both sides of that corner.</summary>
    private static readonly Beside[] Ways = [.. Enumerable.Range(0, 256).Select(all => Seen((Beside)all)).Distinct().Order()];

    private static Beside Seen(Beside all)
    {
        foreach (var (corner, sides) in ((Beside, Beside)[])[(Beside.NorthEast, Beside.North | Beside.East), (Beside.SouthEast, Beside.South | Beside.East),
                     (Beside.SouthWest, Beside.South | Beside.West), (Beside.NorthWest, Beside.North | Beside.West)])
            if ((all & sides) != sides) all &= ~corner;
        return all;
    }

    public static byte[] Sheet()
    {
        var canvas = new Canvas(Across * Step, Down * Step);
        // A tile's point nought is its upper left corner, or, for what stands on the ground, the middle of its lower edge.
        Cell Tile(int column, int row, float x = 0, float y = 0) => canvas.In(column * Step, row * Step, Step, Step, Gap + x, Gap + y);
        Cell Standing(int column, int row) => Tile(column, row, Side / 2f, Side);

        for (var way = 0; way < Ways.Length; way++) Earth(Tile(way % Across, way / Across), Ways[way], way);
        for (var other = 0; other < 3; other++) Earth(Tile(other, 6), Ways[^1], Ways.Length + other, stones: 1 + other);
        for (var kind = 0; kind < BuriedPictures.Kinds; kind++)
        {
            Earth(Tile(kind, 10), Ways[^1], kind);
            BuriedPictures.Paint(Tile(kind, 10, Side / 2f, Side / 2f), kind);
        }
        for (var stone = 0; stone < 3; stone++) Stone(Tile(3 + stone, 6, Side / 2f, Side / 2f), stone);
        Spikes(Standing(6, 6));
        Board(Tile(0, 7), isLeftEnd: true, isRightEnd: false);
        Board(Tile(1, 7), isLeftEnd: false, isRightEnd: false);
        Board(Tile(2, 7), isLeftEnd: false, isRightEnd: true);
        Board(Tile(3, 7), isLeftEnd: true, isRightEnd: true);
        Post(Tile(4, 7, Side / 2f), hasTop: false);
        Post(Tile(5, 7, Side / 2f), hasTop: true);
        Track(Tile(6, 7, Side / 2f), isEnd: false);
        Track(Tile(7, 7, Side / 2f), isEnd: true);

        Grass(Standing(0, 8), 1, 9, 30);
        Grass(Standing(1, 8), 2, 7, 38);
        Grass(Standing(2, 8), 3, 11, 24);
        Poppies(Standing(3, 8));
        Daisies(Standing(4, 8));
        Mushrooms(Standing(5, 8));
        Fern(Standing(6, 8));
        Pebbles(Standing(7, 8));
        Vines(Tile(0, 9, Side / 2f), 4, 58);
        Vines(Tile(1, 9, Side / 2f), 5, 84);
        Grass(Standing(2, 9), 6, 5, 20);
        Grass(Standing(3, 9), 7, 8, 34);
        return canvas.ToPng();
    }

    // ---- Earth ---------------------------------------------------------------------------------

    /// <summary>How deep a point of a tile is in the ground, and the way to where that is the nearest.</summary>
    private static (float Depth, Vector2 Out) DepthAt(Vector2 point, Beside ground)
    {
        var (depth, way) = (float.MaxValue, Vector2.Zero);
        void Nearer(float distance, Vector2 outwards)
        {
            if (distance < depth) (depth, way) = (distance, outwards);
        }
        bool Has(Beside side) => (ground & side) != 0;
        // Each of the four corners with the two sides that meet there.
        foreach (var (right, bottom, across, down, corner) in ((bool, bool, Beside, Beside, Beside)[])[
                     (false, false, Beside.West, Beside.North, Beside.NorthWest), (true, false, Beside.East, Beside.North, Beside.NorthEast),
                     (false, true, Beside.West, Beside.South, Beside.SouthWest), (true, true, Beside.East, Beside.South, Beside.SouthEast)])
        {
            var outwards = new Vector2(right ? 1 : -1, bottom ? 1 : -1);
            var inwards = new Vector2(right ? Side - point.X : point.X, bottom ? Side - point.Y : point.Y);
            if (!Has(across)) Nearer(inwards.X, outwards with { Y = 0 });
            if (!Has(down)) Nearer(inwards.Y, outwards with { X = 0 });
            if (!Has(across) && !Has(down) && inwards.X < Corner && inwards.Y < Corner)
            {
                // Rounded off.
                var toMiddle = new Vector2(Corner) - inwards;
                (depth, way) = (Corner - toMiddle.Length(), Vector2.Normalize(toMiddle + new Vector2(1e-4f)) * outwards);
                break;
            }
            // Where the ground goes round a hollow, the nearest of it is the hollow's corner.
            if (Has(across) && Has(down) && !Has(corner)) Nearer(Vector2.Max(inwards, Vector2.Zero).Length(), outwards * 0.7f);
        }
        return (depth, way);
    }

    private static void Earth(Cell cell, Beside ground, int seed, int stones = 0)
    {
        const float Deepest = 84;
        var tile = new Figure(point => -DepthAt(point, ground).Depth, new(-Gap), new(Side + Gap));
        cell.Fill(tile, point =>
        {
            var (depth, way) = DepthAt(point, ground);
            var color = Vector4.Lerp(Color(0xC58356), Color(0x8A4C47), Smooth(depth / Deepest));
            // The sides are light where the sun falls on them and dark where it does not, and there is a line where the earth ends.
            var side = Smooth(1 - depth / 13);
            var isLit = way.X * -0.8f + way.Y * -0.6f;
            color = Vector4.Lerp(color, isLit > 0 ? Color(0xEFB37C) : Color(0x6B3547), side * MathF.Min(MathF.Abs(isLit), 1) * 0.75f);
            return Vector4.Lerp(color, Color(0x5A2D42), Smooth(1 - depth / 3.2f) * 0.8f);
        });
        // Most tiles have nothing in them: they are used again and again, and that would be seen.
        if (stones > 0) Embedded(cell, tile, new Random(seed), stones);
        if ((ground & Beside.North) == 0) Turf(cell, tile);
    }

    /// <summary>Stones and crumbs in the earth, never at its edge.</summary>
    private static void Embedded(Cell cell, Figure tile, Random random, int stones)
    {
        for (var crumb = 0; crumb < 5; crumb++)
        {
            var (x, y) = (12 + random.NextSingle() * 72, 12 + random.NextSingle() * 72);
            if (tile.Distance(new(x, y)) > -12) continue;
            cell.Fill(Figure.Egg(x, y, 2 + random.NextSingle() * 3, 1.6f + random.NextSingle() * 1.6f), random.Next(3) == 0 ? 0xE0A070u : 0x6E3A42u, 0.24f);
        }
        for (var stone = 0; stone < stones; stone++)
        {
            var (x, y, size) = (20 + random.NextSingle() * 56, 20 + random.NextSingle() * 56, 4 + random.NextSingle() * 7);
            var shape = Figure.Egg(x, y, size * 1.25f, size);
            if (tile.Distance(new(x, y)) > -size * 1.6f) continue;
            cell.Fill(shape.Grown(1.6f).Moved(0.6f, 1.4f), 0x5E3040, 0.7f).Lit(shape, 0xD9A78A, 0xA8736A, 0x744A5C, size);
        }
    }

    /// <summary>The grass on top, which hangs over the earth in rounded tongues.</summary>
    private static void Turf(Cell cell, Figure tile)
    {
        const float Thick = 19, Tongue = Side / 4f;
        float[] hangs = [11, 7, 13, 8];
        float ThickAt(float x)
        {
            var along = (x / Tongue % 4 + 4) % 4;
            var across = along % 1 * 2 - 1;
            return Thick + hangs[(int)along] * MathF.Sqrt(MathF.Max(1 - across * across, 0));
        }
        var turf = new Figure(point => MathF.Max(tile.Distance(point), point.Y - ThickAt(point.X)), new(-Gap), new(Side + Gap, 42));
        cell.Fill(turf.Moved(0, 6).Within(tile), 0x542B40, 0.5f, 5);
        cell.Fill(turf, point =>
        {
            var share = point.Y / ThickAt(point.X);
            var color = Vector4.Lerp(Color(0x9CCB4C), Color(0x568F43), Smooth(share * 1.05f));
            return Vector4.Lerp(color, Color(0xE6F388), Smooth(1 - tile.Distance(point) / -6.5f) * 0.85f);
        });
    }

    /// <summary>A piece of ground, two tiles wide, for the picture of the sample.</summary>
    public static void Island(Cell cell)
    {
        Earth(cell, Beside.East, 3);
        Earth(cell.Moved(Side, 0), Beside.West, 4);
    }

    // ---- What is made --------------------------------------------------------------------------

    private static void Stone(Cell cell, int number)
    {
        const float Half = Side / 2f;
        var block = Figure.Box(0, 0, Half - 0.5f, Half - 0.5f, 13);
        cell.Fill(block, 0x4A3860);
        var face = Figure.Box(0, -1, Half - 3.5f, Half - 4.5f, 11);
        cell.Lit(face, 0xE6D8D4, number == 1 ? 0xA391A6u : 0x9A88A0u, 0x5E4C78, 15);
        cell.Fill(Figure.Box(0, -1, Half - 17, Half - 18, 7), Between(new(-30, -30), 0xB5A3B2, new(30, 30), 0x8A7894), 6);
        var random = new Random(number + 40);
        for (var dent = 0; dent < 6; dent++)
            cell.Fill(Figure.Egg(random.Next(-32, 32), random.Next(-30, 30), 2 + random.NextSingle() * 3, 1.5f + random.NextSingle() * 2), 0x6C5A80, 0.55f);
        if (number == 1)
            cell.Fill(Figure.Any(Figure.Line(new(16, -43), new(8, -22), 3), Figure.Line(new(8, -22), new(19, -6), 2.4f), Figure.Line(new(8, -22), new(-4, -14), 2)), 0x584670, 0.85f);
        if (number != 2) return;
        // Moss over its upper edge.
        var moss = Figure.Any(Figure.Egg(-26, -40, 20, 12), Figure.Egg(-2, -43, 18, 11), Figure.Egg(-38, -28, 9, 15), Figure.Egg(20, -45, 15, 7)).Within(face.Grown(2));
        cell.Lit(moss, 0xDCEB7E, 0x8FBF4A, 0x4F8646, 8);
    }

    private static void Spikes(Cell cell)
    {
        foreach (var (x, high, half) in ((float, float, float)[])[(-24, 50, 13), (24, 50, 13), (0, 64, 14), (-42, 34, 9), (42, 34, 9)])
        {
            var (tip, left, right) = (new Vector2(x, -high), new Vector2(x - half, 2), new Vector2(x + half, 2));
            cell.Fill(Figure.Corners(1.5f, tip, right, left).Grown(3.5f), Cell.Ink);
            cell.Fill(Figure.Corners(1, tip, right, left), Down(-high, 0xFFF9F0, 0, 0xB99CB8));
            cell.Fill(Figure.Corners(0.5f, tip, right, new(x + half * 0.1f, 2)), Down(-high, 0xC9B4D0, 0, 0x6E5284));
        }
        cell.Lit(Figure.Any(Figure.Egg(-34, 0, 15, 9), Figure.Egg(-8, 1, 18, 10), Figure.Egg(20, 0, 15, 9), Figure.Egg(39, 1, 11, 7)), 0xC9A79C, 0x8E6272, 0x573A58, 9, 3);
    }

    private static void Board(Cell cell, bool isLeftEnd, bool isRightEnd)
    {
        const float Thick = 26, Past = 40;
        var (left, right) = (isLeftEnd ? 4 : -Past, isRightEnd ? Side - 4 : Side + Past);
        var board = Figure.Box((left + right) / 2f, Thick / 2 + 1, (right - left) / 2f, Thick / 2, 9);
        cell.Fill(board.Grown(4).Moved(0, 1), Cell.Ink).Fill(board, Down(0, 0xE8AE74, Thick, 0x9C5A4C));
        cell.Fill(Figure.Line(new(Side / 2f, 2), new(Side / 2f, Thick), 2.6f), 0x5F3450, 0.75f);
        foreach (var (from, to, y) in ((float, float, float)[])[(10, 38, 11), (-20, 24, 18), (58, 84, 12), (62, 110, 19)])
            cell.Fill(Figure.Line(new(from, y), new(to, y + 0.8f), 1.6f).Within(board.Grown(-4)), 0x8E5444, 0.7f);
        cell.Fill(Figure.Box((left + right) / 2f, 4.2f, (right - left) / 2f - 7, 1.7f, 1.7f), 0xFFE6B0, 0.9f);
        foreach (var end in (float[])[isLeftEnd ? 19 : -Past, isRightEnd ? Side - 19 : -Past])
            for (var turn = -1; turn <= 1 && end > 0; turn++)
            {
                var rope = Figure.Line(new(end + turn * 6.4f - 1, 0), new(end + turn * 6.4f + 1, Thick + 2), 5.6f);
                cell.Fill(rope.Grown(1.6f), 0x7A4A4C).Fill(rope, Down(0, 0xFFF0C8, Thick, 0xD0A070));
            }
    }

    /// <summary>What boards stand on, behind everything: a beam, and where it carries a board, a strut to each side.</summary>
    private static void Post(Cell cell, bool hasTop)
    {
        if (hasTop)
            foreach (var side in (float[])[-1, 1])
                cell.Fill(Figure.Line(new(side * 34, 26), new(0, 64), 9), 0x7E4C54);
        cell.Fill(Figure.Box(0, Side / 2f + (hasTop ? 8 : 0), 8, Side / 2f + 6, 0), Between(new(-8, 0), 0xB27A5E, new(8, 0), 0x74444F));
        cell.Fill(Figure.Line(new(2, 30), new(2.5f, 62), 1.4f), 0x5E3646, 0.5f);
    }

    /// <summary>The way a floating board goes.</summary>
    private static void Track(Cell cell, bool isEnd)
    {
        if (isEnd) cell.Fill(Figure.Ball(0, 14, 11), 0x6E4A66, 0.8f).Fill(Figure.Ball(0, 14, 6), 0xFFDFA6, 0.95f);
        else
            foreach (var x in (float[])[-36, -12, 12, 36]) cell.Fill(Figure.Ball(x, 14, 4), 0x7A5470, 0.55f);
    }

    // ---- What grows ----------------------------------------------------------------------------

    private static void Grass(Cell cell, int seed, int blades, float high)
    {
        var random = new Random(seed);
        for (var blade = 0; blade < blades; blade++)
        {
            var x = -38 + 76 * (blade + random.NextSingle() * 0.8f) / blades;
            var tip = new Vector2(x + random.NextSingle() * 22 - 11, -high * (0.55f + 0.45f * random.NextSingle()));
            cell.Fill(Figure.Curl(new(x, 4), new(x, tip.Y * 0.6f), tip, 3.8f, 0.7f), Down(tip.Y, blade % 3 == 0 ? 0xE2F08Au : 0xB4DA5Cu, 4, 0x5E9A45));
        }
    }

    private static void Stalk(Cell cell, Vector2 from, Vector2 to) =>
        cell.Fill(Figure.Curl(from, new(from.X, to.Y * 0.5f), to, 2.4f, 1.8f), 0x5B9444);

    private static void Poppies(Cell cell)
    {
        Grass(cell, 11, 6, 24);
        foreach (var (x, y, size, root) in ((float, float, float, float)[])[(-18, -46, 11, -10), (14, -60, 13, 8), (31, -35, 9, 22)])
        {
            Stalk(cell, new(root, 2), new(x, y));
            var cup = Figure.Egg(x, y, size, size * 0.86f).Melted(Figure.Egg(x - size * 0.5f, y - size * 0.35f, size * 0.6f, size * 0.6f), 4);
            cell.Lit(cup, 0xFFB083, 0xF2553F, 0xA82A4A, size, 2.4f, 0x7E2643).Fill(Figure.Egg(x + 1, y + 1, size * 0.34f, size * 0.3f), 0x4A2440);
        }
    }

    private static void Daisies(Cell cell)
    {
        Grass(cell, 12, 7, 26);
        foreach (var (x, y, size, root) in ((float, float, float, float)[])[(-26, -38, 9, -20), (4, -54, 11, 2), (28, -42, 9, 24)])
        {
            Stalk(cell, new(root, 2), new(x, y));
            for (var petal = 0; petal < 8; petal++)
                cell.Moved(x, y).Turned(petal / 8f).Lit(Figure.Egg(0, -size * 0.8f, size * 0.36f, size * 0.62f), 0xFFFFFF, 0xFFF4E4, 0xD8B8C4, 5);
            cell.Lit(Figure.Ball(x, y, size * 0.45f), 0xFFF0A0, 0xFFC533, 0xD9802A, 5);
        }
    }

    private static void Mushrooms(Cell cell)
    {
        Grass(cell, 13, 5, 18);
        foreach (var (x, high, size) in ((float, float, float)[])[(-12, 40, 22), (22, 24, 14)])
        {
            cell.Lit(Figure.Horn(new(x, 2), new(x, -high + 4), size * 0.36f, size * 0.26f), 0xFFF9E8, 0xF2DCC0, 0xB08A90, 8, 2.6f, 0x7A4A58);
            var cap = Figure.Egg(x, -high + 5, size, size * 0.86f).Above(-high + 6);
            cell.Lit(cap, 0xFFC08A, 0xF0884A, 0xB04A4A, size, 2.6f, 0x7A3448);
            foreach (var (spot, up, wide) in ((float, float, float)[])[(-0.45f, 0.35f, 0.17f), (0.1f, 0.62f, 0.2f), (0.52f, 0.25f, 0.14f)])
                cell.Fill(Figure.Egg(x + spot * size, -high + 5 - up * size, wide * size, wide * size * 0.8f), 0xFFF6E0, 0.95f);
        }
    }

    private static void Fern(Cell cell)
    {
        foreach (var (bend, tip) in ((Vector2, Vector2)[])[(new(-20, -50), new(-42, -34)), (new(18, -54), new(41, -40)), (new(-8, -64), new(-16, -72)), (new(8, -60), new(20, -70))])
        {
            var rib = Figure.Curl(new(0, 4), bend, tip, 2.4f, 1);
            cell.Fill(rib, 0x4C8546);
            for (var leaf = 1; leaf <= 8; leaf++)
            {
                var along = leaf / 8.5f;
                var at = Vector2.Lerp(Vector2.Lerp(new(0, 4), bend, along), Vector2.Lerp(bend, tip, along), along);
                var way = Vector2.Normalize(Vector2.Lerp(bend - new Vector2(0, 4), tip - bend, along));
                foreach (var side in (float[])[-1, 1])
                    cell.Lit(Figure.Leaf(at, at + (new Vector2(-way.Y, way.X) * side + way * 0.7f) * (13 - 9 * along), 5.5f), 0xCBE67A, 0x7DB74C, 0x46824A, 3);
            }
        }
    }

    private static void Pebbles(Cell cell)
    {
        foreach (var (x, wide, high) in ((float, float, float)[])[(-24, 15, 11), (0, 19, 16), (24, 11, 8)])
            cell.Lit(Figure.Egg(x, -high * 0.5f, wide, high).Above(3), 0xE8DAD6, 0xA592A6, 0x64527A, high, 2.6f, 0x4A3860);
        Grass(cell, 15, 4, 14);
    }

    /// <summary>What hangs from the underside of a floating island.</summary>
    private static void Vines(Cell cell, int count, float longest)
    {
        var random = new Random(count);
        for (var vine = 0; vine < count; vine++)
        {
            var x = -38 + 76f * vine / (count - 1);
            var end = new Vector2(x + random.NextSingle() * 16 - 8, longest * (0.45f + 0.55f * random.NextSingle()));
            cell.Fill(Figure.Curl(new(x, -4), new(x + 5, end.Y * 0.5f), end, 2.6f, 1.2f), Down(0, 0x5E3646, end.Y, 0x5B8E48));
            for (var y = 16f; y < end.Y; y += 13)
            {
                var side = (int)(y / 13) % 2 == 0 ? 1 : -1;
                var at = new Vector2(float.Lerp(x, end.X, y / end.Y) + 1, y);
                cell.Lit(Figure.Leaf(at, at + new Vector2(side * 11, 8), 7), 0xCBE67A, 0x7DB74C, 0x46824A, 4);
            }
        }
    }
}
