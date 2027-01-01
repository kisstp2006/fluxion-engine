// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using Fluxion.SampleMaker.Showcase;
using static Fluxion.SampleMaker.Shapes;
using static Fluxion.SampleMaker.Showcase.Pictures;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What floors, walls and cloths look like, and what a lamp, a wall and a door show. Those of floors and walls begin again at their sides.</summary>
internal static class SetPictures
{
    private const int Channels = 4;

    public static IEnumerable<(string Name, Func<byte[]> Picture)> All() =>
    [
        ("Plaster normal", () => Leaning(512, 3, PlasterHeight)),
        ("Boards", Boards), ("Boards normal", () => Leaning(1024, 5, at => BoardHeight(at))), ("Boards rough", BoardsRough),
        ("Bricks", Bricks), ("Bricks normal", () => Leaning(512, 7, at => BrickAt(at).Height)), ("Bricks height", BricksRaised),
        ("Tiles", Tiles), ("Tiles normal", () => Leaning(512, 5, at => TileAt(at).Height)),
        ("Wet street", WetStreet), ("Wet street normal", () => Leaning(512, 7, StreetHeight)), ("Ripples normal", () => Leaning(512, 1.1f, RippleHeight)),
        ("Stars", Stars), ("Lantern", Lantern), ("Evening", Evening), ("Rug", Rug), ("Dial", DialPictures.Face), ("Shade", Shade), ("Sea", Sea),
        ("Fox", Fox), ("Splash", Splash), ("Drips", Drips), ("Arrow", Arrow), ("Poster", Poster), ("Poster normal", () => Leaning(256, 2, PosterHeight)), ("Paw", Paw), ("Hopscotch", Hopscotch),
    ];

    /// <summary>A normal map of a height that is told in pictures, so many times as steep as it is.</summary>
    private static byte[] Leaning(int side, float steep, Func<Vector2, float> height)
    {
        var beside = 1f / side;
        return Painted(side, side, at =>
        {
            var here = height(at);
            var slope = new Vector2(height(at + new Vector2(beside, 0)) - here, height(at + new Vector2(0, beside)) - here) * (side / 512f) * steep * 10;
            return new(Vector3.Normalize(new(-slope.X, slope.Y, 1)) * 0.5f + new Vector3(0.5f), 1);
        });
    }

    private static float PlasterHeight(Vector2 at) => TiledNoise.Clouds(new(at * 5, 1), 5, 6) * 0.05f + TiledNoise.Clouds(new(at.X * 9, at.Y * 3, 4), 9, 3) * 0.02f;

    /// <summary>Six boards across a picture, each cut somewhere: which board a place is on, a number of its own, and how far it is from its edge.</summary>
    private static (float Own, float Edge, Vector2 Grain) BoardAt(Vector2 at)
    {
        const int boards = 6;
        var across = at.Y * boards;
        var row = (int)MathF.Floor(across) % boards;
        if (row < 0) row += boards;
        var cut = TiledNoise.OfCell(row, 3);
        var along = at.X - cut - MathF.Floor(at.X - cut);
        var piece = along < 0.55f ? 0 : 1;
        var own = TiledNoise.OfCell(row, 11 + piece);
        var within = across - MathF.Floor(across);
        var end = piece == 0 ? MathF.Min(along, 0.55f - along) : MathF.Min(along - 0.55f, 1 - along);
        return (own, MathF.Min(MathF.Min(within, 1 - within) / boards, end), new(at.X * 2, at.Y * boards * 3 + own * 17));
    }

    private static float WoodGrain(Vector2 at)
    {
        var (own, _, _) = BoardAt(at);
        var bent = TiledNoise.Clouds(new(at.X * 3, at.Y * 24, own * 5), 24, 3);
        return 0.5f + 0.5f * MathF.Sin((at.Y * 170 + bent * 9 + own * 40) * 1.1f) * (0.55f + TiledNoise.Clouds(new(at.X * 4, at.Y * 48, own * 3), 48, 2));
    }

    private static float BoardHeight(Vector2 at) => Smooth(0.0005f, 0.004f, BoardAt(at).Edge) * 0.35f + WoodGrain(at) * 0.012f;

    private static byte[] Boards() => Painted(1024, 1024, at =>
    {
        var (own, edge, _) = BoardAt(at);
        var grain = WoodGrain(at);
        var color = Vector3.Lerp(Rgb(0x9A6A42), Rgb(0xC49463), own) * (0.8f + grain * 0.26f);
        color *= 1 + TiledNoise.Clouds(new(at.X * 2, at.Y * 12, own * 9), 12, 4) * 0.35f;
        return new(color * (0.28f + 0.72f * Smooth(0.0004f, 0.003f, edge)), 1);
    });

    private static byte[] BoardsRough() => Painted(512, 512, at =>
    {
        var rough = 0.34f + WoodGrain(at) * 0.12f + TiledNoise.Clouds(new(at * 4, 6), 4, 4) * 0.3f + (1 - Smooth(0.001f, 0.004f, BoardAt(at).Edge)) * 0.4f;
        return new(rough, rough, rough, 1);
    });

    /// <summary>Bricks half beside each other, four and a half to a row's height of their length.</summary>
    private static (float Own, float Inside, float Height) BrickAt(Vector2 at)
    {
        const int rows = 12, columns = 4;
        var wobble = TiledNoise.Clouds(new(at * 16, 2), 16, 3) * 0.05f;
        var y = at.Y * rows;
        var row = (int)MathF.Floor(y);
        var x = at.X * columns + (row % 2 != 0 ? 0.5f : 0);
        var column = ((int)MathF.Floor(x) % columns + columns) % columns;
        var (inX, inY) = (x - MathF.Floor(x), y - row);
        var edge = MathF.Min(MathF.Min(inX, 1 - inX) * 3, MathF.Min(inY, 1 - inY)) + wobble;
        var own = TiledNoise.OfCell(column, (row % rows + rows) % rows, 5);
        var inside = Smooth(0.07f, 0.16f, edge);
        return (own, inside, inside * (0.75f + own * 0.25f) * 0.5f + TiledNoise.Clouds(new(at * 40, 3), 40, 4) * 0.12f);
    }

    private static byte[] Bricks() => Painted(1024, 1024, at =>
    {
        var (own, inside, _) = BrickAt(at);
        var grain = TiledNoise.Clouds(new(at * 30, 8), 30, 4);
        var brick = Vector3.Lerp(Rgb(0x8E4633), Rgb(0xB56A4A), own) * (own > 0.86f ? 0.62f : 1);
        var color = Vector3.Lerp(Rgb(0x9A948A) * 0.8f, brick * (0.92f + TiledNoise.Clouds(new(at * 9, 5), 9, 4) * 0.5f), inside);
        return new(color * (0.95f + grain * 0.35f), 1);
    });

    /// <summary>How high the bricks stand: white where the highest does, black where the mortar is lowest.</summary>
    private static byte[] BricksRaised() => Painted(512, 512, at =>
    {
        const float lowest = -0.05f, highest = 0.55f;
        return new(new Vector3((BrickAt(at).Height - lowest) / (highest - lowest)), 1);
    });

    private static (float Own, float Inside, float Height) TileAt(Vector2 at)
    {
        const int tiles = 6;
        var (x, y) = (at.X * tiles, at.Y * tiles);
        var (inX, inY) = (x - MathF.Floor(x), y - MathF.Floor(y));
        var edge = MathF.Min(MathF.Min(inX, 1 - inX), MathF.Min(inY, 1 - inY));
        var own = TiledNoise.OfCell(((int)MathF.Floor(x) % tiles + tiles) % tiles, ((int)MathF.Floor(y) % tiles + tiles) % tiles, 4);
        var inside = Smooth(0.02f, 0.06f, edge);
        return (own, inside, inside * 0.3f + TiledNoise.Clouds(new(at * 8, 2), 8, 3) * 0.05f);
    }

    private static byte[] Tiles() => Painted(512, 512, at =>
    {
        var (own, inside, _) = TileAt(at);
        var color = Vector3.Lerp(Rgb(0xB9A47F), Rgb(0xD9C9A6), own) * (0.95f + TiledNoise.Clouds(new(at * 12, 5), 12, 4) * 0.4f);
        return new(Vector3.Lerp(Rgb(0x8A8068) * 0.75f, color, inside), 1);
    });

    /// <summary>How deep the street lies: below nought water stands on it.</summary>
    private static float StreetDepth(Vector2 at) => TiledNoise.Clouds(new(at * 3, 2), 3, 4) + 0.02f;
    private static float StreetGrain(Vector2 at) => TiledNoise.Cells(at * 90, 90).Nearest;
    private static float StreetHeight(Vector2 at) => (0.09f * (1 - StreetGrain(at)) + TiledNoise.Clouds(new(at * 14, 4), 14, 4) * 0.1f) * Smooth(-0.03f, 0.06f, StreetDepth(at));

    /// <summary>In red how dark it is, in green how rough, for a street with puddles.</summary>
    private static byte[] WetStreet() => Painted(1024, 1024, at =>
    {
        var dry = Smooth(-0.04f, 0.12f, StreetDepth(at));
        var rough = float.Lerp(0.02f, 0.42f, dry) + (0.5f - StreetGrain(at)) * 0.12f * dry;
        return new(rough, rough, rough, 1);
    });

    private static float RippleHeight(Vector2 at) => TiledNoise.Clouds(new(at.X * 4, at.Y * 9, 1), 36, 4) * 0.06f;

    /// <summary>What a lamp throws all round it: stars of three sizes and a moon. As wide as it goes round, and as high as from straight down to straight up.</summary>
    private static byte[] Stars()
    {
        const int width = 2048, height = 1024, count = 110;
        var stars = new List<(Vector3 Way, float Size, float Turn, bool IsWarm)>();
        for (var at = 0; at < 4000 && stars.Count < count; at++)
        {
            float Random(int part) => TiledNoise.OfCell(at, part, 21);
            var up = Random(1) * 1.7f - 0.75f;
            var flat = MathF.Sqrt(MathF.Max(1 - up * up, 0));
            var way = Vector3.Normalize(new(flat * MathF.Cos(Random(2) * MathF.Tau), up, flat * MathF.Sin(Random(2) * MathF.Tau)));
            var size = Random(3) switch { < 0.18f => 0.12f, < 0.5f => 0.075f, _ => 0.04f };
            if (stars.All(star => Vector3.Distance(star.Way, way) > (star.Size + size) * 1.35f)) stars.Add((way, size, Random(4), Random(5) > 0.5f));
        }
        var moon = Vector3.Normalize(new Vector3(0.35f, 0.42f, -0.85f));
        stars.RemoveAll(star => Vector3.Distance(star.Way, moon) < 0.42f);
        return Painted(width, height, at =>
        {
            var (turn, climb) = ((at.X - 0.5f) * MathF.Tau, (0.5f - at.Y) * MathF.PI);
            var way = new Vector3(MathF.Cos(climb) * MathF.Sin(turn), MathF.Sin(climb), -MathF.Cos(climb) * MathF.Cos(turn));
            var (light, color) = (0f, Vector3.One);
            foreach (var star in stars)
            {
                var far = Vector3.Distance(star.Way, way);
                if (far > star.Size * 1.1f) continue;
                // On the plane that touches the ball there.
                var right = Vector3.Normalize(Vector3.Cross(MathF.Abs(star.Way.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY, star.Way));
                var (x, y) = (Vector3.Dot(way, right), Vector3.Dot(way, Vector3.Cross(star.Way, right)));
                var share = (MathF.Atan2(y, x) / MathF.Tau + star.Turn + 1) * 5 % 1;
                // A straight line from the tip of a ray to the corner between it and the next.
                var (aside, inner) = (MathF.PI / 5 * (1 - MathF.Abs(share * 2 - 1)), star.Size * 0.42f);
                var corner = new Vector2(MathF.Cos(MathF.PI / 5), MathF.Sin(MathF.PI / 5)) * inner;
                var edge = star.Size * corner.Y / (corner.Y * MathF.Cos(aside) + (star.Size - corner.X) * MathF.Sin(aside));
                light = 1 - Smooth(edge - 0.004f, edge + 0.004f, far);
                color = star.IsWarm ? new(1, 0.86f, 0.55f) : new(1, 0.95f, 0.84f);
            }
            var near = Vector3.Distance(moon, way);
            if (near < 0.3f) (light, color) = ((1 - Smooth(0.245f, 0.253f, near)) * Smooth(0.215f, 0.223f, Vector3.Distance(Vector3.Normalize(moon + new Vector3(0.13f, 0.07f, 0)), way)), new(1, 0.9f, 0.66f));
            const float shade = 0.012f;
            return new(Vector3.Lerp(new(shade * 0.5f, shade * 0.7f, shade * 1.6f), color, light), 1);
        });
    }

    /// <summary>How brightly paper glows round a candle, from its upper edge to its lower one.</summary>
    private static byte[] Lantern() => Painted(8, 128, at => new(Vector3.Lerp(new Vector3(1, 0.42f, 0.16f) * 0.3f, new(1, 0.93f, 0.78f), MathF.Exp(-MathF.Pow((at.Y - 0.58f) / 0.3f, 2))), 1));

    /// <summary>A small painting: hills before an evening sky.</summary>
    private static byte[] Evening() => Painted(512, 384, at =>
    {
        var brush = TiledNoise.Clouds(new(at.X * 7, at.Y * 26, 2), 52, 4) * 0.12f;
        var color = Vector3.Lerp(Rgb(0x3E6C8F), Rgb(0xF2C48A), Smooth(0, 0.6f, at.Y + brush));
        color = Vector3.Lerp(color, Rgb(0xFBE7B8), 1 - Smooth(0.055f, 0.065f, Vector2.Distance(at * new Vector2(1.33f, 1), new(0.86f, 0.42f))));
        foreach (var (line, wide, tall, paint, seed) in (ReadOnlySpan<(float, float, float, uint, int)>)[(0.56f, 3, 0.16f, 0x8C8FA8, 1), (0.66f, 4, 0.13f, 0x5F7A83, 2), (0.77f, 3, 0.12f, 0x3D5E55, 3), (0.9f, 5, 0.1f, 0x24413A, 4)])
            if (at.Y > line - TiledNoise.Soft(new(at.X * wide, seed, 0), 64) * tall) color = Rgb(paint);
        return new(color * (1 + brush * 1.4f), 1);
    });

    private static byte[] Rug() => Painted(768, 512, at =>
    {
        var place = new Vector2(at.X * 1.5f, at.Y);
        var edge = MathF.Min(MathF.Min(place.X, 1.5f - place.X), MathF.Min(place.Y, 1 - place.Y));
        var color = Rgb(0xA6472F);
        if (edge < 0.035f) color = Rgb(0xE9DCC3);
        else if (edge < 0.05f) color = Rgb(0x22384A);
        else if (edge < 0.12f)
        {
            var step = (place.X + place.Y) * 16;
            color = MathF.Abs(step - MathF.Floor(step) - 0.5f) + MathF.Abs((edge - 0.085f) * 14) < 0.42f ? Rgb(0xD9A441) : Rgb(0x22384A);
        }
        else if (edge < 0.135f) color = Rgb(0xE9DCC3);
        else
        {
            // Rhombs in rhombs.
            var (x, y) = ((place.X - 0.75f) * 4, (place.Y - 0.5f) * 4);
            var far = MathF.Abs(x - MathF.Round(x)) + MathF.Abs(y - MathF.Round(y));
            if (far is < 0.42f and > 0.33f) color = Rgb(0xE9DCC3);
            else if (far < 0.24f) color = far < 0.12f ? Rgb(0xD9A441) : Rgb(0x22384A);
        }
        var threads = 0.9f + 0.12f * MathF.Sin(at.X * 768 * 1.05f) * MathF.Sin(at.Y * 512 * 1.6f) + TiledNoise.Clouds(new(at * 20, 2), 20, 3) * 0.3f;
        return new(color * threads, 1);
    });

    /// <summary>What lies before the boat's house: a bright day over the sea.</summary>
    private static byte[] Sea() => Painted(1024, 1024, at =>
    {
        const float horizon = 0.56f;
        var color = Vector3.Lerp(Rgb(0x3F8FD6), Rgb(0xD5ECF5), Smooth(0, horizon, at.Y));
        var clouds = TiledNoise.Clouds(new(at.X * 5, at.Y * 12, 3), 60, 5);
        color = Vector3.Lerp(color, new(1), Smooth(0.02f, 0.3f, clouds + 0.12f * Smooth(0.2f, 0.45f, at.Y) - 0.02f) * Smooth(horizon, horizon - 0.12f, at.Y) * 0.95f);
        // Far land, water that is darker the farther it is, and sand.
        if (at.Y < horizon && at.Y > horizon - 0.035f - 0.04f * TiledNoise.Clouds(new(at.X * 4, 1, 0), 64, 4) - 0.05f * Smooth(0.2f, 0.9f, at.X)) color = Vector3.Lerp(Rgb(0x7FA3B5), Rgb(0x8FB3B0), at.X);
        if (at.Y > horizon)
        {
            var near = (at.Y - horizon) / (1 - horizon);
            var waves = TiledNoise.Clouds(new(at.X * 6 / (0.12f + near), 3 / (0.05f + near), 1), 512, 3);
            color = Vector3.Lerp(Rgb(0x1F6E97), Rgb(0x4FC0BE), Smooth(0, 0.7f, near)) * (1 + waves * 0.35f);
            color = Vector3.Lerp(color, new(1), Smooth(0.3f, 0.42f, waves) * Smooth(0.6f, 0.2f, near));
            var shore = 0.8f + 0.03f * MathF.Sin(at.X * 9) + 0.02f * TiledNoise.Clouds(new(at.X * 8, 0, 6), 64, 3);
            color = Vector3.Lerp(color, new(1), Smooth(shore - 0.035f, shore - 0.01f, near));
            color = Vector3.Lerp(color, Rgb(0xF0DDB0) * (1 + TiledNoise.Clouds(new(at * 60, 1), 60, 3) * 0.12f), Smooth(shore, shore + 0.012f, near));
        }
        return new(color, 1);
    });

    private static byte[] Drawn(Drawing drawing, int width, int height)
    {
        var pixels = new byte[width * height * Channels];
        drawing.Into(pixels, width, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }

    /// <summary>The head of a fox, put together from flat pieces as large as a wall.</summary>
    private static byte[] Fox()
    {
        var fox = new Drawing(768, 768);
        Drawing Piece(uint color, params Vector2[] corners) => fox.Add(color, Corners(corners));
        foreach (var side in (int[])[-1, 1])
        {
            Vector2 At(float x, float y) => new(side * x, y);
            uint Shaded(uint light, uint dark) => side < 0 ? light : dark;
            Piece(Shaded(0x1D2A4A, 0x141F3A), At(300, -345), At(105, -190), At(275, -90));
            Piece(Shaded(0xF07F2E, 0xD9641F), At(285, -300), At(140, -185), At(262, -110));
            Piece(Shaded(0xFFD9A8, 0xF2C48C), At(262, -245), At(178, -178), At(243, -135));
            Piece(Shaded(0xF9934A, 0xE8752F), At(0, -170), At(110, -190), At(150, -40), At(0, 30));
            Piece(Shaded(0xF07F2E, 0xD9641F), At(110, -190), At(278, -92), At(150, -40));
            Piece(Shaded(0xE0681F, 0xC45312), At(278, -92), At(330, 60), At(150, -40));
            Piece(Shaded(0xFFF3E0, 0xEFDCC2), At(330, 60), At(150, -40), At(120, 80), At(170, 190));
            Piece(Shaded(0xFFE6C6, 0xE3CBAA), At(170, 190), At(120, 80), At(50, 250), At(82, 282));
            Piece(Shaded(0xF9934A, 0xE8752F), At(150, -40), At(0, 30), At(0, 240), At(50, 250), At(120, 80));
            Piece(0x141F3A, At(66, 40), At(150, 4), At(128, 62));
            Piece(0xFFF3E0, At(118, 22), At(130, 18), At(126, 30));
            Piece(Shaded(0x1D2A4A, 0x141F3A), At(0, 232), At(58, 236), At(40, 285), At(0, 318));
        }
        Piece(0xFFC27A, new(0, -170), new(52, -100), new(0, -10), new(-52, -100));
        return Worn(Drawn(fox, 768, 768), 768, 768, 2);
    }

    /// <summary>A picture whose paint has come off in small spots.</summary>
    private static byte[] Worn(byte[] png, int width, int height, int seed)
    {
        var pixels = Fluxion.Image.Image.Decode(png).Pixels.ToArray();
        for (var at = 0; at < width * height; at++)
        {
            var place = new Vector2(at % width / (float)width, at / width / (float)height);
            var there = Smooth(-0.34f, -0.26f, TiledNoise.Clouds(new(place * 9, seed), 9, 6));
            pixels[at * Channels + 3] = (byte)(pixels[at * Channels + 3] * there);
        }
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }

    private static byte[] Splash() => Painted(512, 512, at =>
    {
        var place = at * 2 - Vector2.One;
        var turn = MathF.Atan2(place.Y, place.X);
        var far = place.Length();
        var arms = 0.36f + 0.1f * MathF.Sin(turn * 5 + 1) + 0.12f * MathF.Pow(MathF.Max(MathF.Sin(turn * 9 + 2 * MathF.Sin(turn * 2)), 0), 4) + 0.05f * MathF.Sin(turn * 13 + 0.5f);
        var there = 1 - Smooth(arms - 0.012f, arms + 0.012f, far);
        for (var drop = 0; drop < 26; drop++)
        {
            var way = TiledNoise.OfCell(drop, 1, 3) * MathF.Tau;
            var out_ = 0.5f + 0.42f * TiledNoise.OfCell(drop, 2, 3);
            var size = 0.012f + 0.04f * MathF.Pow(TiledNoise.OfCell(drop, 3, 3), 2);
            there = MathF.Max(there, 1 - Smooth(size - 0.008f, size + 0.008f, Vector2.Distance(place, new Vector2(MathF.Cos(way), MathF.Sin(way)) * out_)));
        }
        return new(1, 1, 1, there);
    });

    /// <summary>A broad stroke of paint that runs down.</summary>
    private static byte[] Drips() => Painted(512, 512, at =>
    {
        var top = 0.12f + 0.03f * TiledNoise.Clouds(new(at.X * 5, 1, 0), 64, 3);
        var brush = 0.4f + 0.05f * TiledNoise.Clouds(new(at.X * 7, 2, 0), 64, 3);
        var there = Smooth(top - 0.006f, top + 0.006f, at.Y) * (1 - Smooth(brush - 0.006f, brush + 0.006f, at.Y));
        there *= Smooth(0.04f, 0.06f, at.X + 0.02f * TiledNoise.Clouds(new(3, at.Y * 30, 0), 64, 3)) * Smooth(0.96f, 0.94f, at.X + 0.03f * TiledNoise.Clouds(new(5, at.Y * 40, 0), 64, 3));
        for (var run = 0; run < 13; run++)
        {
            var x = 0.09f + 0.82f * (run + 0.7f * TiledNoise.OfCell(run, 1, 9)) / 13;
            var (end, wide) = (0.5f + 0.42f * TiledNoise.OfCell(run, 2, 9), 0.008f + 0.008f * TiledNoise.OfCell(run, 3, 9));
            var aside = MathF.Abs(at.X - x);
            if (at.Y > 0.25f && at.Y < end) there = MathF.Max(there, 1 - Smooth(wide - 0.003f, wide + 0.003f, aside - 0.02f * MathF.Exp(-(at.Y - brush) * 30)));
            there = MathF.Max(there, 1 - Smooth(wide * 1.4f - 0.003f, wide * 1.4f + 0.003f, new Vector2(aside, (at.Y - end) * 0.7f).Length()));
        }
        return new(1, 1, 1, there);
    });

    private static byte[] Arrow()
    {
        var arrow = new Drawing(384, 256).Add(0xFFFFFF, Any(Corners(new(-160, -34), new(20, -34), new(20, -92), new(160, 0), new(20, 92), new(20, 34), new(-160, 34))))
            // The bridges of a stencil.
            .Within(point => MathF.Abs(point.X + 70) > 7 && MathF.Abs(point.X - 28) > 7);
        return Worn(Drawn(arrow, 384, 256), 384, 256, 5);
    }

    /// <summary>A sheet for a feast at the lake, one of its corners torn off.</summary>
    private static byte[] Poster()
    {
        var sheet = Corners(new(-150, -210), new(150, -210), new(150, 118), new(118, 128), new(104, 158), new(70, 166), new(52, 210), new(-150, 210));
        var poster = new Drawing(320, 440).Add(0xF3E6CE, sheet).Add(0x1C7487, Both(sheet, point => point.Y < 60 && MathF.Abs(point.X) < 132 && point.Y > -192))
            .Add(0xF2B24B, Both(sheet, Circle(0, -40, 78))).Add(0xE4572E, Both(sheet, point => MathF.Abs(point.X) < 132 && point.Y is > 22 and < 60 && point.Y > 34 + 9 * MathF.Sin(point.X * 0.07f)))
            .Add(0x1D2A4A, Both(sheet, Any(Corners(new(-70, 20), new(70, 20), new(46, 46), new(-46, 46)), Corners(new(-4, 14), new(-4, -110), new(-62, 14)), Corners(new(6, 14), new(6, -92), new(50, 14)))))
            .Add(0x1D2A4A, Both(sheet, Any(Moved(Box(118, 11, 3), 0, 92), Moved(Box(78, 7, 3), -40, 124), Moved(Box(92, 7, 3), -26, 148), Moved(Box(52, 7, 3), -66, 172))));
        return Drawn(poster, 320, 440);
    }

    /// <summary>Creases where the sheet was folded, and bubbles under it.</summary>
    private static float PosterHeight(Vector2 at) => TiledNoise.Clouds(new(at * 4, 3), 4, 4) * 0.12f - 0.05f * MathF.Exp(-MathF.Abs(at.X - 0.5f) * 90) - 0.05f * MathF.Exp(-MathF.Abs(at.Y - 0.5f) * 90);

    /// <summary>The print of a cat's paw.</summary>
    private static byte[] Paw() => Drawn(new Drawing(128, 128).Add(0xFFFFFF, Any(Oval(0, 20, 25, 20), Oval(-34, -4, 10, 14), Oval(-13, -28, 10, 15), Oval(13, -28, 10, 15), Oval(34, -4, 10, 14))), 128, 128);

    /// <summary>Lines of chalk to hop along: single fields and pairs, and a half round at the end.</summary>
    private static byte[] Hopscotch()
    {
        const int width = 320, height = 1024;
        const float field = 116, line = 7;
        static Shape Outline(float x, float y, float wide, float tall) => Without(Moved(Box(wide / 2 + line / 2, tall / 2 + line / 2, 4), x, y), Moved(Box(wide / 2 - line / 2, tall / 2 - line / 2, 2), x, y));
        var shapes = new List<Shape>();
        var y = height / 2 - field / 2 - 12;
        foreach (var isPair in (bool[])[false, false, true, false, true, false])
        {
            if (isPair) shapes.AddRange([Outline(-field / 2, y, field, field), Outline(field / 2, y, field, field)]);
            else shapes.Add(Outline(0, y, field, field));
            y -= field;
        }
        shapes.Add(Both(Without(Circle(0, y + field / 2, field), Circle(0, y + field / 2, field - line)), point => point.Y < y + field / 2));
        var pixels = Fluxion.Image.Image.Decode(Drawn(new Drawing(width, height).Add(0xFFFFFF, Any([.. shapes])), width, height)).Pixels.ToArray();
        for (var at = 0; at < width * height; at++)
        {
            var place = new Vector2(at % width, at / width) / 1024;
            pixels[at * Channels + 3] = (byte)(pixels[at * Channels + 3] * Smooth(-0.2f, 0.12f, TiledNoise.Clouds(new(place * 60, 4), 60, 3)));
        }
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }
}
