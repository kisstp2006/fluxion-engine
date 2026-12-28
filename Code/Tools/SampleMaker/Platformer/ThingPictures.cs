// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Platformer;

/// <summary>What is found, stood on and touched in the platformer: a coin, a spring board, a floating board, a flag, a door, a sign, dust and sparks.</summary>
internal static class ThingPictures
{
    public const int CoinSide = 72, CoinTurns = 8, PuffSide = 144, PuffSteps = 7, SpringWidth = 128, SpringHeight = 112, SpringSteps = 4;
    public const int FlagWidth = 144, FlagHeight = 208, FlagSteps = 6, DoorWidth = 224, DoorHeight = 272, DoorSteps = 4;
    private const uint WoodLight = 0xF0BE84, Wood = 0xBE7A4C, WoodShade = 0x71405A, WoodLine = 0x8E5444;
    private const uint StoneLight = 0xDCCFD2, Stone = 0x9C8AA0, StoneShade = 0x5A4870;

    /// <summary>Half a turn, after which it looks as it did.</summary>
    public static byte[] Coin()
    {
        var canvas = new Canvas(CoinSide * CoinTurns, CoinSide);
        for (var step = 0; step < CoinTurns; step++)
            Coin(canvas.In(step * CoinSide, 0, CoinSide, CoinSide, CoinSide / 2f, CoinSide / 2f), (step + 0.5f) / CoinTurns * MathF.PI);
        return canvas.ToPng();
    }

    public static void Coin(Cell cell, float turn)
    {
        const float Radius = 25, Thickness = 5;
        var (wide, side) = (MathF.Max(MathF.Abs(MathF.Cos(turn)), 0.02f), MathF.Sin(turn) * Thickness * MathF.Sign(MathF.Cos(turn) + 1e-4f));
        var (back, front) = (Figure.Egg(-side, 0, Radius * wide, Radius), Figure.Egg(side, 0, Radius * wide, Radius));
        var rim = Figure.Any(back, front, Figure.Box(0, 0, MathF.Max(MathF.Abs(side), 4), Radius, 3));
        cell.Fill(rim.Grown(3.5f), 0x8A3F2E).Fill(rim, Paints.Down(-Radius, 0xF2A32E, Radius, 0xB5571F));
        if (wide < 0.1f) return;
        var face = cell.Moved(side, 0).Sized(wide, 1);
        face.Lit(Figure.Ball(0, 0, Radius), 0xFFF6B8, 0xFFCB3A, 0xE8902A, 9);
        face.Fill(Figure.Ball(0, 0, 17.5f), 0xE59A28).Fill(Figure.Ball(0.8f, 1.2f, 16.2f), Paints.Between(new(-12, -14), 0xFFC02E, new(12, 14), 0xFFE070));
        // A leaf, as on the runner's head.
        face.Fill(Figure.Leaf(new(-8, 9), new(9, -10), 12).Moved(0.8f, 1), 0xD07F22).Fill(Figure.Leaf(new(-8, 9), new(9, -10), 12), 0xFFF3B0).Fill(Figure.Line(new(-10, 11), new(4, -4), 2), 0xE59A28);
        face.Fill(Figure.Curl(new(-20, -4), new(-17, -17), new(-3, -20), 1.6f, 1.2f), 0xFFFFFF, 0.8f, 1);
    }

    /// <summary>Two rows: dust that rolls away over the ground, and sparks that fly apart. The last of each row is empty.</summary>
    public static byte[] Puffs()
    {
        var canvas = new Canvas(PuffSide * (PuffSteps + 1), PuffSide * 2);
        for (var step = 0; step < PuffSteps; step++)
        {
            var share = (step + 0.5f) / PuffSteps;
            Dust(canvas.In(step * PuffSide, 0, PuffSide, PuffSide, PuffSide / 2f, PuffSide - 24), share);
            Sparks(canvas.In(step * PuffSide, PuffSide, PuffSide, PuffSide, PuffSide / 2f, PuffSide / 2f), share);
        }
        return canvas.ToPng();
    }

    private static void Dust(Cell cell, float share)
    {
        var far = 1 - (1 - share) * (1 - share);
        foreach (var (way, high, size) in ((float, float, float)[])[(-1, 0.1f, 17), (1, 0.1f, 17), (-0.66f, 0.5f, 15), (0.7f, 0.45f, 15), (-0.28f, 0.62f, 13), (0.3f, 0.58f, 14)])
        {
            var ball = Figure.Ball(way * 40 * far, -9 - high * 26 * far, size * (1 - 0.55f * share));
            cell.Fill(ball, Paints.Between(new(0, ball.Least.Y), 0xFFF8E6, new(0, ball.Most.Y), 0xE8C3A0, 0.95f * (1 - share * 0.6f), 0.95f * (1 - share * 0.6f)), 3 + 9 * share);
        }
    }

    private static void Sparks(Cell cell, float share)
    {
        const int Count = 8;
        var far = 1 - MathF.Pow(1 - share, 2.2f);
        cell.Fill(Figure.Ball(0, 0, 14 + 30 * far).Without(Figure.Ball(0, 0, 14 + 30 * far - 7 * (1 - share))), 0xFFE27A, 0.8f * (1 - share), 2);
        for (var spark = 0; spark < Count; spark++)
        {
            var (isLong, turned) = (spark % 2 == 0, cell.Turned((spark + 0.5f) / Count));
            var at = (isLong ? 58 : 44) * far;
            var size = (isLong ? 13 : 9) * (1 - share * 0.85f);
            var star = Figure.Corners(0.6f, new(-size * 0.32f, -at), new(0, -at - size), new(size * 0.32f, -at), new(0, -at + size));
            turned.Fill(star.Grown(2.5f), 0xF29A2E, 0.8f).Fill(star, 0xFFF9D0);
        }
    }

    /// <summary>A spring board at rest, pressed down, sprung up, and on its way back.</summary>
    public static byte[] Spring()
    {
        var canvas = new Canvas(SpringWidth * SpringSteps, SpringHeight);
        foreach (var (step, high) in ((float[])[30, 13, 62, 40]).Index())
        {
            var cell = canvas.In(step * SpringWidth, 0, SpringWidth, SpringHeight, SpringWidth / 2f, SpringHeight - 4);
            // The coil, its far half first.
            for (var isNear = 0; isNear < 2; isNear++)
                for (var ring = 0; ring < 4; ring++)
                {
                    var (low, up) = (-10 - high * ring / 4f, -10 - high * (ring + 0.5f) / 4f);
                    var wire = isNear == 1 ? Figure.Line(new(-22, low), new(22, up), 7) : Figure.Line(new(22, up), new(-22, up - high / 8f), 7);
                    cell.Fill(wire.Grown(2.5f), Cell.Ink).Fill(wire, isNear == 1 ? 0xE9DCE4u : 0x8E7D9Au);
                }
            cell.Lit(Figure.Box(0, -7, 40, 7, 5), StoneLight, Stone, StoneShade, 8, 4);
            var top = Figure.Egg(0, -14 - high, 48, 11).Melted(Figure.Box(0, -10 - high, 46, 6, 6), 6);
            cell.Lit(top, 0xFFC79A, 0xF26A4F, 0xA82E54, 12, 4);
            foreach (var x in (float[])[-27, 0, 27]) cell.Fill(Figure.Box(x, -14 - high, 7, 14, 1).Within(top.Grown(-2.5f)), 0xFFF3D8, 0.9f);
            cell.Fill(Figure.Curl(new(-37, -18 - high), new(0, -26 - high), new(30, -22 - high), 1.8f, 1), 0xFFFFFF, 0.55f, 2);
        }
        return canvas.ToPng();
    }

    /// <summary>The board that goes to and fro: three tiles of planks under two leaves that turn.</summary>
    public static byte[] Platform()
    {
        const int Width = 304, Height = 80;
        var canvas = new Canvas(Width, Height);
        var cell = canvas.In(0, 0, Width, Height, Width / 2f, 8);
        foreach (var x in (float[])[-96, 96])
        {
            cell.Lit(Figure.Corners(4, new(x - 20, 24), new(x + 20, 24), new(x + 8, 46), new(x - 8, 46)), StoneLight, Stone, StoneShade, 10, 4);
            cell.Fill(Figure.Ball(x, 52, 13), 0xFFD98A, 0.35f, 14).Lit(Figure.Ball(x, 50, 8), 0xFFFBD8, 0xFFD25E, 0xF08A3A, 8, 3);
        }
        Planks(cell, 144, 3, isBolted: true);
        return canvas.ToPng();
    }

    /// <summary>Boards beside each other, whose upper edge is at nought.</summary>
    public static void Planks(Cell cell, float half, int count, bool isBolted = false)
    {
        cell.Fill(Figure.Box(0, 13, half, 13, 8).Grown(4), Cell.Ink);
        var wide = half * 2 / count;
        for (var plank = 0; plank < count; plank++)
        {
            var middle = -half + wide * (plank + 0.5f);
            var shape = Figure.Box(middle, 13, wide / 2 - 1.5f, 13, 7);
            cell.Fill(shape, Paints.Down(0, 0xE8AE74, 26, 0x9C5A4C));
            // The grain, each time another, and the light on the edge.
            foreach (var (from, to, y) in ((float, float, float)[])[(-0.36f, 0.1f, 10.5f), (0.0f, 0.4f, 15), (-0.3f, 0.3f, 20)])
                cell.Fill(Figure.Line(new(middle + wide * from, y + plank % 2), new(middle + wide * to, y + 1 - plank % 2), 1.6f), WoodLine, 0.7f);
            cell.Fill(Figure.Line(new(middle - wide / 2 + 7, 3.2f), new(middle + wide / 2 - 7, 3.2f), 3.4f), 0xFFE2A8, 0.9f);
            if (!isBolted) continue;
            foreach (var x in (float[])[-wide / 2 + 12, wide / 2 - 12]) cell.Fill(Figure.Ball(middle + x, 13, 4.4f), 0x5F3850).Fill(Figure.Ball(middle + x - 0.8f, 12, 2.6f), 0xE8D8D8);
        }
    }

    /// <summary>A flag that hangs down, and five steps of one that waves.</summary>
    public static byte[] Flag()
    {
        var canvas = new Canvas(FlagWidth * FlagSteps, FlagHeight);
        for (var step = 0; step < FlagSteps; step++)
        {
            var cell = canvas.In(step * FlagWidth, 0, FlagWidth, FlagHeight, 34, FlagHeight - 8);
            cell.Lit(Figure.Line(new(0, -4), new(0, -176), 9), WoodLight, Wood, WoodShade, 5, 4);
            if (step == 0) cell.Lit(Figure.Corners(5, new(5, -166), new(24, -160), new(27, -112), new(16, -92), new(5, -110)), 0xE8DCE0, 0xA898AC, 0x665678, 14, 4);
            else Cloth(cell, step / (FlagSteps - 1f) * MathF.Tau);
            cell.Lit(Figure.Ball(0, -181, 9), 0xFFF6B8, 0xFFCB3A, 0xE0842A, 9, 4);
            cell.Lit(Figure.Egg(0, -5, 21, 10).Above(0), StoneLight, Stone, StoneShade, 9, 4);
        }
        return canvas.ToPng();
    }

    private static void Cloth(Cell cell, float turn)
    {
        const float Long = 92, High = 58;
        float Wave(float x) => MathF.Sin(x / Long * 5.2f - turn) * 9 * x / Long;
        var cloth = new Figure(point =>
        {
            var middle = -140 + Wave(point.X);
            // Cut in like the tail of a swallow.
            var end = Long - 20 * (1 - MathF.Abs(point.Y - middle) / (High / 2));
            return MathF.Max(MathF.Max(5 - point.X, point.X - end) * 0.8f, MathF.Abs(point.Y - middle) - High / 2);
        }, new(5, -186), new(Long + 2, -94));
        cell.Fill(cloth.Grown(4), Cell.Ink).Fill(cloth, point =>
        {
            var fold = (Wave(point.X + 6) - Wave(point.X - 6)) / 12;
            var color = Vector4.Lerp(Paints.Color(0xFF7A52), Paints.Color(fold > 0 ? 0xB93A56u : 0xFFB878u), Math.Clamp(MathF.Abs(fold) * 1.7f, 0, 1));
            return color;
        });
        cell.Moved(38, -140 + Wave(38)).Turned(0.02f).Fill(Figure.Leaf(new(-13, 11), new(15, -14), 18), 0xFFF3D0).Fill(Figure.Line(new(-15, 13), new(7, -7), 2.4f), 0xE0604A);
    }

    /// <summary>A door in an arch of stones that opens in four steps, with the evening light behind it.</summary>
    public static byte[] Door()
    {
        var canvas = new Canvas(DoorWidth * DoorSteps, DoorHeight);
        for (var step = 0; step < DoorSteps; step++) Door(canvas.In(step * DoorWidth, 0, DoorWidth, DoorHeight, DoorWidth / 2f, DoorHeight - 8), step / (DoorSteps - 1f));
        return canvas.ToPng();
    }

    private static void Door(Cell cell, float open)
    {
        const float Half = 54, High = 128;
        Figure Arch(float by) => Figure.Any(Figure.Ball(0, -High, Half + by), Figure.Box(0, -High / 2, Half + by, High / 2, 0));
        // The light around it. Its soft edge ends within the picture, or a straight line would be seen there.
        cell.Fill(Figure.Ball(0, -110, 84), 0xFFE08A, 0.55f * open, 52);
        cell.Fill(Arch(34), Cell.Ink);
        // The stones of the arch, and those that stand below it.
        const int Around = 9;
        for (var stone = 0; stone < Around; stone++)
        {
            var share = (stone + 0.5f) / Around * 0.5f - 0.25f;
            cell.Moved(0, -High).Turned(share).Lit(Figure.Box(0, -Half - 15, 16, 13, 6), StoneLight, stone % 2 == 0 ? Stone : 0xAE9AA8, StoneShade, 9);
        }
        for (var row = 0; row < 4; row++)
            foreach (var side in (float[])[-1, 1])
                cell.Lit(Figure.Box(side * (Half + 15), -16 - row * 32, 14, 14, 5), StoneLight, (row + (side > 0 ? 1 : 0)) % 2 == 0 ? Stone : 0xAE9AA8, StoneShade, 9);
        cell.Fill(Arch(1), Paints.Down(-High - Half, 0xFFF9D8, 0, 0xFFB45E));
        cell.Fill(Figure.Ball(0, -92, 40), 0xFFFFFF, 0.8f, 40);
        if (open < 1)
        {
            // It turns on its left side, and gets narrow.
            var leaf = cell.Moved(-Half, 0).Sized(1 - open * 0.86f, 1).Moved(Half, 0);
            var wood = Arch(-1);
            leaf.Fill(wood, Paints.Between(new(-Half, 0), 0xD98E58, new(Half, 0), 0x93504E));
            foreach (var x in (float[])[-27, 0, 27]) leaf.Fill(Figure.Line(new(x, -High - Half), new(x, 0), 3).Within(wood), 0x6A3A4E);
            foreach (var y in (float[])[-38, -122]) leaf.Lit(Figure.Box(0, y, Half - 3, 6, 2).Within(wood), 0xA895A8, 0x6E5A7A, 0x40304E, 5);
            leaf.Lit(Figure.Ball(36, -82, 8), 0xFFF6B8, 0xFFCB3A, 0xE0842A, 8, 3);
            leaf.Fill(wood, Paints.Between(new(0, -High - Half), Cell.Ink, new(0, -High), Cell.Ink, 0.35f, 0));
        }
        // A step before it, and ivy over the arch.
        cell.Lit(Figure.Box(0, -5, Half + 36, 8, 5), StoneLight, Stone, StoneShade, 8, 4);
        foreach (var (x, y, turn) in ((float, float, float)[])[(-84, -150, -0.1f), (-76, -172, 0.12f), (-90, -128, 0.45f), (-62, -190, 0.02f), (-80, -108, 0.55f), (76, -178, 0.1f), (88, -160, 0.3f)])
            cell.Moved(x, y).Turned(turn).Lit(Figure.Leaf(new(0, 12), new(0, -14), 17), 0xDDF08A, 0x86BE48, 0x3F7A46, 8, 3);
    }

    /// <summary>A sign that words are written on by the game.</summary>
    public static byte[] Sign()
    {
        const int Width = 320, Height = 224;
        var canvas = new Canvas(Width, Height);
        var cell = canvas.In(0, 0, Width, Height, Width / 2f, Height - 6);
        foreach (var x in (float[])[-84, 84]) cell.Lit(Figure.Line(new(x, 2), new(x, -140), 17).Above(0), WoodLight, 0xA8674A, WoodShade, 9, 4);
        foreach (var (y, turn) in ((float, float)[])[(-164, -0.003f), (-108, 0.004f)])
        {
            var board = Figure.Box(0, 0, 146, 28, 9);
            var plank = cell.Moved(0, y).Turned(turn);
            plank.Fill(board.Grown(4), Cell.Ink).Fill(board, Paints.Down(-28, 0xF3C48C, 28, 0xC98658));
            foreach (var (from, to, at) in ((float, float, float)[])[(-120, -40, -13), (20, 126, -16), (-132, -90, 6), (70, 134, 9), (-70, 40, 18)])
                plank.Fill(Figure.Curl(new(from, at), new((from + to) / 2, at + 3), new(to, at), 1, 1), 0xAA6A4C, 0.55f);
            plank.Fill(Figure.Line(new(-136, -23.5f), new(136, -23.5f), 3), 0xFFE6B4, 0.9f);
            foreach (var x in (float[])[-84, 84]) plank.Fill(Figure.Ball(x, -15, 4), 0x6A3F50).Fill(Figure.Ball(x - 0.8f, -15.8f, 2), 0xF0E0D8);
        }
        return canvas.ToPng();
    }
}
