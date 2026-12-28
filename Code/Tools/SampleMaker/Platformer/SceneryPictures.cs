// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.Platformer.Paints;

namespace Fluxion.SampleMaker.Platformer;

/// <summary>What is far behind the level, in layers that each fit onto themselves at their sides, and the trees that stand in it. The farther
/// away, the more of it is the colour of the evening air.</summary>
internal static class SceneryPictures
{
    public const int Wide = 2048;

    /// <summary>A line of hills that comes to itself again at the picture's end.</summary>
    /// <param name="waves">For each wave, how many of it there are across, how high it is and where it begins.</param>
    private static Func<float, float> Line(float height, params (int Times, float High, float From)[] waves) => x =>
        height + waves.Sum(wave => MathF.Sin((x / Wide + wave.From) * MathF.Tau * wave.Times) * wave.High);

    private static Figure Hills(Func<float, float> line, float bottom) => Figure.Under(line, 0, Wide, bottom, 0);

    /// <summary>What is near one side is seen at the other too.</summary>
    public static IEnumerable<Cell> Around(Cell cell, float x, float y) => [cell.Moved(x, y), cell.Moved(x - Wide, y), cell.Moved(x + Wide, y)];

    /// <summary>Blue mountains, and a village on a hill.</summary>
    public static byte[] Far()
    {
        const int Height = 640;
        var canvas = new Canvas(Wide, Height);
        var cell = canvas.Whole;
        var mountains = Line(330, (2, 46, 0.1f), (5, 24, 0.33f), (9, 11, 0.6f), (17, 5, 0.2f));
        cell.Fill(Hills(mountains, Height), Down(230, 0xC7A6BC, 520, 0xF3CDB4), 1.5f);
        var hills = Line(442, (3, 34, 0.55f), (7, 13, 0.1f));
        cell.Fill(Hills(hills, Height), Down(370, 0xB88FAE, 640, 0xE3B4AC), 1.5f);
        cell.Fill(Hills(hills, Height).Without(Hills(x => hills(x) + 7, Height)), 0xFFE0BC, 0.55f, 5);
        foreach (var x in (float[])[1180, 1232, 1290, 1338]) House(cell.Moved(x, hills(x) + 4), 1 + x % 3 * 0.12f);
        for (var tree = 0; tree < 34; tree++)
        {
            var x = Wide * (tree + 0.6f * MathF.Sin(tree * 7.7f)) / 34;
            if (x is > 1130 and < 1480) continue;
            foreach (var place in Around(cell, x, hills((x + Wide) % Wide) + 5)) place.Fill(Figure.Egg(0, -11, 7 + 4 * MathF.Sin(tree * 3.1f), 14 + 5 * MathF.Sin(tree * 5.3f)), 0xA98099);
        }
        return canvas.ToPng();
    }

    private static void House(Cell cell, float size)
    {
        var house = cell.Sized(size);
        house.Fill(Figure.Box(0, -10, 15, 13, 1), 0xE9C6B2).Fill(Figure.Corners(1, new(-19, -21), new(0, -39), new(19, -21)), 0xA3627C);
        house.Fill(Figure.Box(-5, -10, 3, 4, 0.5f), 0xFFF3B8).Fill(Figure.Box(6, -10, 3, 4, 0.5f), 0xFFF3B8);
    }

    /// <summary>The mill that stands beside the village, without its sails: those turn, and are a picture of their own.</summary>
    public static byte[] Mill()
    {
        const int Width = 72, Height = 124;
        var canvas = new Canvas(Width, Height);
        var cell = canvas.In(0, 0, Width, Height, Width / 2f, Height - 6);
        cell.Fill(Figure.Corners(1, new(-20, 4), new(-13, -82), new(13, -82), new(20, 4)), Between(new(-18, 0), 0xF6DCC6, new(18, 0), 0xCDA2A6));
        cell.Fill(Figure.Corners(2, new(-17, -80), new(-9, -98), new(0, -104), new(9, -98), new(17, -80)), Between(new(-16, 0), 0xB87288, new(16, 0), 0x8E5276));
        foreach (var y in (float[])[-22, -52]) cell.Fill(Figure.Box(-2, y, 3.5f, 5, 1), 0xFFF3B8);
        return canvas.ToPng();
    }

    public static byte[] Sails()
    {
        const int Side = 144;
        var canvas = new Canvas(Side, Side);
        var cell = canvas.In(0, 0, Side, Side, Side / 2f, Side / 2f);
        for (var sail = 0; sail < 4; sail++)
            cell.Turned(sail / 4f).Fill(Figure.Box(6, -40, 6, 23, 1), 0xFFF0DA, 0.95f).Fill(Figure.Line(new(0, 0), new(0, -64), 3), 0x8A5A78)
                .Fill(Figure.Any([.. ((float[])[-24, -40, -56]).Select(y => Figure.Line(new(0, y), new(11, y), 1.4f))]), 0xB98A96);
        cell.Fill(Figure.Ball(0, 0, 5), 0x7A4A6C);
        return canvas.ToPng();
    }

    /// <summary>Two rows of round hills with fields and trees on them.</summary>
    public static byte[] Middle()
    {
        const int Height = 840;
        var canvas = new Canvas(Wide, Height);
        var cell = canvas.Whole;
        var back = Line(190, (2, 52, 0.75f), (5, 20, 0.15f));
        Meadow(cell, back, Height, 0xC98E9A, 0xD9A48F, 0xFFD9A8);
        Trees(cell, back, 26, 21, 0.8f, 0xC89098, 0x9F6B8C, 0x7F5480);
        var front = Line(330, (3, 40, 0.2f), (4, 30, 0.6f), (11, 6, 0.1f));
        Meadow(cell, front, Height, 0xA87590, 0xC08A84, 0xF7C795);
        // Furrows, which run along the hill.
        for (var furrow = 1; furrow < 6; furrow++)
        {
            var down = furrow * 34 + furrow * furrow * 3;
            cell.Fill(Hills(x => front(x) + down + 5 * MathF.Sin(x / Wide * MathF.Tau * 6), Height).Without(Hills(x => front(x) + down + 5 + 5 * MathF.Sin(x / Wide * MathF.Tau * 6), Height)), 0x935F84, 0.22f, 3);
        }
        Trees(cell, front, 30, 5, 1.15f, 0xB27E8C, 0x875680, 0x673F70);
        return canvas.ToPng();
    }

    private static void Meadow(Cell cell, Func<float, float> line, float bottom, uint top, uint low, uint edge)
    {
        cell.Fill(Hills(line, bottom), point => Vector4.Lerp(Color(top), Color(low), Smooth((point.Y - line(point.X)) / 260)), 1.5f);
        cell.Fill(Hills(line, bottom).Without(Hills(x => line(x) + 9, bottom)), edge, 0.6f, 6);
    }

    private static void Trees(Cell cell, Func<float, float> line, int count, int seed, float size, uint light, uint own, uint shade)
    {
        var random = new Random(seed);
        for (var tree = 0; tree < count; tree++)
        {
            var (x, isSlim, big) = (Wide * (tree + random.NextSingle()) / count, random.Next(3) == 0, size * (0.75f + random.NextSingle() * 0.6f));
            foreach (var place in Around(cell, x, line(x) + 8))
            {
                var grown = place.Sized(big);
                grown.Fill(Figure.Box(0, -14, 3.5f, 18, 1), shade);
                var crown = isSlim ? Figure.Leaf(new(0, -8), new(0, -112), 32) : Figure.Any(Figure.Egg(0, -56, 27, 24), Figure.Egg(-20, -40, 20, 16), Figure.Egg(20, -39, 21, 17));
                Rimmed(grown, crown, own, light);
            }
        }
    }

    /// <summary>The wood just behind the level: only its outlines, with the low sun on their upper left.</summary>
    public static byte[] Near()
    {
        const int Height = 1000;
        const float Ground = 430;
        var canvas = new Canvas(Wide, Height);
        var cell = canvas.Whole;
        var random = new Random(9);
        for (var trunk = 0; trunk < 11; trunk++)
        {
            var x = Wide * (trunk + 0.3f + random.NextSingle() * 0.4f) / 11;
            var (high, lean, size) = (210 + random.NextSingle() * 90, random.NextSingle() * 40 - 20, 0.85f + random.NextSingle() * 0.3f);
            foreach (var place in Around(cell, x, Ground)) WoodTree(place, high, lean, size);
        }
        foreach (var (row, low, own, light) in ((int, float, uint, uint)[])[(0, 0, 0x74496F, 0xB57F92), (1, 58, 0x583766, 0x8C5E82)])
            for (var bush = 0; bush < 17; bush++)
            {
                var (x, big) = (Wide * (bush + row * 0.5f + random.NextSingle() * 0.5f) / 17, 66 + random.NextSingle() * 40);
                foreach (var place in Around(cell, x, Ground + 24 + low)) Rimmed(place, Figure.Egg(0, 0, big * 1.15f, big), own, light);
            }
        cell.Fill(Figure.Box(Wide / 2f, Ground + 380, Wide, 290, 0), Down(Ground + 60, 0x583766, Ground + 170, 0x472C5A), 50);
        return canvas.ToPng();
    }

    private static void WoodTree(Cell cell, float high, float lean, float size)
    {
        cell.Fill(Figure.Curl(new(0, 40), new(lean * 0.2f, -high / 2), new(lean, -high), 13, 6), Between(new(-12, 0), 0x93607C, new(6, 0), 0x633D66));
        var crown = cell.Moved(lean, -high).Sized(size);
        Rimmed(crown, Figure.Any(Figure.Egg(-52, 14, 48, 34), Figure.Egg(50, 10, 52, 36), Figure.Egg(0, 22, 60, 30)), 0x6A4270, 0x94667F);
        Rimmed(crown, Figure.Any(Figure.Egg(-44, -16, 38, 32), Figure.Egg(-16, -44, 44, 40), Figure.Egg(30, -40, 40, 36), Figure.Egg(52, -14, 32, 28), Figure.Egg(6, -14, 50, 34)), 0x7E5079, 0xC08A98);
    }

    /// <summary>In one colour, with a soft light along its upper left.</summary>
    private static void Rimmed(Cell cell, Figure figure, uint own, uint light) =>
        cell.Fill(figure, own).Fill(figure.Without(figure.Moved(11, 14)).Within(figure.Grown(-4)), light, 0.8f, 8);

    /// <summary>A tree of the level itself, in its colours.</summary>
    public static byte[] Tree()
    {
        const int Width = 432, Height = 520;
        var canvas = new Canvas(Width, Height);
        var cell = canvas.In(0, 0, Width, Height, Width / 2f, Height - 8);
        var trunk = Figure.Curl(new(0, 4), new(-12, -150), new(8, -290), 27, 15).Melted(Figure.Horn(new(-34, 4), new(-4, -50), 7, 12), 24)
            .Melted(Figure.Horn(new(38, 4), new(6, -54), 7, 12), 24).Melted(Figure.Horn(new(-2, -190), new(-84, -270), 13, 7), 20).Melted(Figure.Horn(new(2, -170), new(86, -256), 12, 6), 20).Above(2);
        Crown(cell, isBack: true);
        cell.Lit(trunk, 0xE8A873, 0xA9664E, 0x613450, 24, 4);
        foreach (var (x, y, high) in ((float, float, float)[])[(-6, -60, 26), (8, -108, 30), (-9, -150, 20), (10, -36, 16)])
            cell.Fill(Figure.Curl(new(x, y), new(x + 4, y - high / 2), new(x, y - high), 1.6f, 1), 0x6E3E50, 0.7f);
        Crown(cell, isBack: false);
        return canvas.ToPng();
    }

    private static void Crown(Cell cell, bool isBack)
    {
        (float X, float Y, float Size)[] balls = isBack
            ? [(-122, -300, 62), (120, -296, 64), (0, -290, 70), (-64, -260, 50), (66, -256, 50)]
            : [(-98, -352, 76), (92, -350, 80), (-42, -424, 72), (46, -430, 68), (0, -366, 84)];
        var all = Figure.Any([.. balls.Select(ball => Figure.Ball(ball.X, ball.Y, ball.Size))]);
        cell.Fill(all.Grown(4.5f), isBack ? 0x2F4A46u : 0x3A5A44u);
        foreach (var (x, y, size) in balls)
        {
            var ball = Figure.Ball(x, y, size);
            cell.Fill(ball, isBack ? Lit(ball, 0x6E9E48, 0x4C7E46, 0x34584A, size) : Lit(ball, 0xE0EC7A, 0x8FC04A, 0x437E48, size * 0.95f));
        }
        if (isBack) return;
        // Leaves that catch the light, and some in the shade.
        var random = new Random(3);
        for (var leaf = 0; leaf < 90; leaf++)
        {
            var (at, share) = (new Vector2(random.Next(-170, 170), random.Next(-495, -280)), random.NextSingle());
            if (all.Distance(at) > -12) continue;
            var isLit = share < 0.75f - (at.X + at.Y + 390) / 420;
            cell.Moved(at.X, at.Y).Turned(random.NextSingle()).Fill(Figure.Leaf(new(0, 8), new(0, -8), 8), isLit ? 0xEFF79Cu : 0x3F7A48u, isLit ? 0.65f : 0.5f);
        }
    }

    public static byte[] Bush()
    {
        const int Width = 256, Height = 144;
        var canvas = new Canvas(Width, Height);
        var cell = canvas.In(0, 0, Width, Height, Width / 2f, Height - 6);
        (float X, float Y, float Size)[] balls = [(-70, -30, 36), (72, -32, 38), (-30, -58, 46), (34, -62, 48), (0, -34, 46)];
        cell.Fill(Figure.Any([.. balls.Select(ball => Figure.Ball(ball.X, ball.Y, ball.Size))]).Above(2).Grown(4), 0x3A5A44);
        foreach (var (x, y, size) in balls)
        {
            var ball = Figure.Ball(x, y, size);
            cell.Fill(ball.Above(2), Lit(ball, 0xD3E56E, 0x82B548, 0x3D7548, size));
        }
        foreach (var (x, y) in ((float, float)[])[(-58, -44), (-22, -82), (16, -58), (52, -84), (80, -40), (-6, -34)])
            cell.Lit(Figure.Ball(x, y, 6.5f), 0xFFC6A0, 0xF0604A, 0x9C2A4C, 6, 2, 0x5E2A44);
        return canvas.ToPng();
    }
}
