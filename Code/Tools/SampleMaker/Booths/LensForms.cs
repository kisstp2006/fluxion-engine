// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static Fluxion.SampleMaker.Booths.Things;
using static Fluxion.SampleMaker.Showcase.Models;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What stands on the top floor, whose sets are about the air and the camera: a winter garden, a game of chess, candles, a carousel, a boat's
/// house.</summary>
internal static class LensForms
{
    public static IEnumerable<(string Name, Func<Form> Form)> All() =>
    [
        ("Skylight", Skylight), ("Orange tree", OrangeTree), ("Fern", Fern), ("Watering can", WateringCan),
        ("Chessboard", Chessboard), ("Pawn", () => Piece(PieceKind.Pawn)), ("Rook", () => Piece(PieceKind.Rook)), ("Bishop", () => Piece(PieceKind.Bishop)), ("Queen", () => Piece(PieceKind.Queen)),
        ("King", () => Piece(PieceKind.King)), ("String of lights", StringOfLights),
        ("Tall candle", () => Candle(0.3f, 0.036f, 1)), ("Candle", () => Candle(0.19f, 0.034f, 2)), ("Low candle", () => Candle(0.1f, 0.045f, 3)), ("Flame", Flame), ("Candle steps", CandleSteps),
        ("Carousel foot", CarouselFoot), ("Carousel", Carousel),
        ("Left door", () => DoorLeaf(1)), ("Right door", () => DoorLeaf(-1)), ("Boat", Boat), ("Trestle", Trestle), ("Oars", Oars), ("Lifebelt", Lifebelt), ("Rope", Rope),
    ];

    /// <summary>A roof of glass without its glass: bars of iron over an opening of 1.9 by 1.5 m.</summary>
    private static Form Skylight()
    {
        const float width = 1.9f, depth = 1.5f, frame = 0.09f;
        const int across = 5, along = 4;
        var light = new Form();
        foreach (var side in (int[])[-1, 1])
            light.Add(Block("Iron", frame, 0.1f, depth + 2 * frame), side * (width + frame) / 2, 0, 0).Add(Block("Iron", width, 0.1f, frame), 0, 0, side * (depth + frame) / 2);
        for (var bar = 1; bar < across; bar++) light.Add(Block("Iron", 0.045f, 0.06f, depth, 0.006f), (bar / (float)across - 0.5f) * width, 0, 0);
        for (var bar = 1; bar < along; bar++) light.Add(Block("Iron", width, 0.05f, 0.045f, 0.006f), 0, 0, (bar / (float)along - 0.5f) * depth);
        return light;
    }

    /// <summary>A small tree full of leaves, with oranges in it, in a pot of clay.</summary>
    private static Form OrangeTree()
    {
        const int leavesOfATwig = 15;
        var tree = Pot("Clay", 0.24f, 0.36f);
        var number = 0;
        Grow(tree, "Bark", new(0, 0.28f, 0), Vector3.Normalize(new Vector3(0.04f, 1, 0.03f)), 0.46f, 0.034f, 3, 5, (end, way) =>
        {
            for (var leaf = 0; leaf < leavesOfATwig; leaf++)
            {
                float Random(int part) => Uneven.At(number, leaf, part, 8);
                var place = end + new Vector3(Random(1) - 0.5f, Random(2) - 0.5f, Random(3) - 0.5f) * 0.3f - way * 0.03f;
                tree.Add(Blade("Leaf", 0.115f, 0.052f, 1.1f, 0.5f), At(place.X, place.Y, place.Z, turn: Random(4), lean: (Random(5) - 0.5f) * 0.25f));
            }
            if (number++ % 3 == 0) tree.Add(Egg("Orange", 0.037f, 0.036f, 0.037f, 8), end.X, end.Y - 0.075f, end.Z + 0.03f);
        });
        return tree;
    }

    private static Form Fern()
    {
        const int fronds = 13, leaflets = 15;
        var fern = Pot("Clay", 0.15f, 0.22f);
        for (var frond = 0; frond < fronds; frond++)
        {
            var share = frond * 0.381966f;
            var (length, bend) = (0.42f + 0.18f * Uneven.At(frond, 0, 0, 2), 1.5f + 0.5f * Uneven.At(frond, 1, 0, 2));
            var stem = new List<Vector3> { Vector3.Zero };
            for (var step = 0; step < leaflets; step++)
            {
                var angle = 1.35f - bend * MathF.Pow((step + 0.5f) / leaflets, 1.5f);
                stem.Add(stem[^1] + new Vector3(0, MathF.Sin(angle), MathF.Cos(angle)) * (length / leaflets));
            }
            var whole = Rod("Leaf", 0.0025f, [.. stem]);
            for (var leaflet = 2; leaflet <= leaflets; leaflet++)
                foreach (var side in (int[])[-1, 1])
                    whole.Add(Blade("Leaf", 0.13f * MathF.Sin(MathF.PI * (0.15f + 0.8f * leaflet / leaflets)), 0.026f, 0.5f, 0.15f), At(stem[leaflet].X, stem[leaflet].Y, stem[leaflet].Z, turn: side * 0.2f));
            fern.Add(whole, At(0, 0.19f, 0, turn: share));
        }
        return fern;
    }

    private static Form WateringCan()
    {
        var can = new Form().Turned("Zinc", 36, [new(0, 0), new(0.105f, 0), new(0.112f, 0.008f), new(0.105f, 0.02f), new(0.1f, 0.21f), new(0.104f, 0.22f), new(0.096f, 0.222f), new(0.09f, 0.2f), new(0.09f, 0.05f)]);
        can.Tube("Zinc", 14, part => 0.021f - 0.008f * part, new(0.08f, 0.05f, 0), new(0.2f, 0.15f, 0), new(0.3f, 0.27f, 0));
        can.Add(new Form().Turned("Zinc", 24, [new(0.013f, 0), new(0.045f, 0.045f), new(0.044f, 0.052f), new(0, 0.058f)]), At(0.293f, 0.262f, 0, roll: -0.13f));
        return can.Tube("Zinc", 10, _ => 0.008f, Curve(6, new Vector3(-0.09f, 0.05f, 0), new(-0.2f, 0.12f, 0), new(-0.17f, 0.27f, 0), new(-0.05f, 0.33f, 0), new(0.06f, 0.29f, 0), new(0.09f, 0.21f, 0)));
    }

    /// <summary>Sixty-four fields of 0.09 m in a frame.</summary>
    private static Form Chessboard()
    {
        const float field = 0.09f;
        var board = Block("Frame", 8 * field + 0.1f, 0.03f, 8 * field + 0.1f, 0.008f);
        for (var at = 0; at < 64; at++) board.Add(Block((at + at / 8) % 2 == 0 ? "Dark field" : "Light field", field, 0.012f, field, 0.001f), (at % 8 - 3.5f) * field, 0.0125f, (at / 8 - 3.5f) * field);
        return new Form().Add(board, 0, 0.0115f, 0);
    }

    private enum PieceKind { Pawn, Rook, Bishop, Queen, King }

    /// <summary>A piece of the game, turned of one wood that its material gives.</summary>
    private static Form Piece(PieceKind kind)
    {
        // All of them have the same foot, and differ from there up.
        Vector2[] foot = [new(0, 0), new(0.032f, 0), new(0.034f, 0.006f), new(0.033f, 0.014f), new(0.026f, 0.02f), new(0.027f, 0.026f), new(0.02f, 0.034f)];
        Vector2[] upper = kind switch
        {
            PieceKind.Pawn => [new(0.0115f, 0.066f), new(0.0185f, 0.071f), new(0.0185f, 0.0745f), new(0.0105f, 0.078f), new(0.0165f, 0.086f), new(0.0185f, 0.095f), new(0.0155f, 0.106f), new(0.008f, 0.112f), new(0, 0.114f)],
            PieceKind.Rook => [new(0.0165f, 0.078f), new(0.0235f, 0.084f), new(0.0235f, 0.09f), new(0.025f, 0.092f), new(0.025f, 0.113f), new(0.017f, 0.113f), new(0.017f, 0.104f), new(0, 0.104f)],
            PieceKind.Bishop => [new(0.0115f, 0.094f), new(0.0205f, 0.1f), new(0.0205f, 0.104f), new(0.011f, 0.108f), new(0.0175f, 0.119f), new(0.0185f, 0.13f), new(0.012f, 0.147f), new(0.005f, 0.156f), new(0.0065f, 0.161f), new(0.004f, 0.167f), new(0, 0.168f)],
            PieceKind.Queen => [new(0.012f, 0.112f), new(0.022f, 0.119f), new(0.022f, 0.123f), new(0.012f, 0.128f), new(0.0155f, 0.15f), new(0.0255f, 0.178f), new(0.0215f, 0.18f), new(0.0165f, 0.176f), new(0.009f, 0.184f), new(0.009f, 0.19f), new(0.005f, 0.196f), new(0, 0.197f)],
            _ => [new(0.0125f, 0.122f), new(0.023f, 0.13f), new(0.023f, 0.134f), new(0.0125f, 0.139f), new(0.016f, 0.16f), new(0.0245f, 0.187f), new(0.0245f, 0.191f), new(0.012f, 0.2f), new(0.0045f, 0.203f), new(0, 0.204f)],
        };
        var piece = new Form().Turned("Piece", 36, [.. foot, .. upper]);
        if (kind == PieceKind.King) piece.Add(Block("Piece", 0.007f, 0.034f, 0.006f, 0.002f), 0, 0.217f, 0).Add(Block("Piece", 0.024f, 0.007f, 0.006f, 0.002f), 0, 0.22f, 0);
        if (kind == PieceKind.Queen) for (var point = 0; point < 9; point++) piece.Add(Egg("Piece", 0.0042f, 0.0055f, 0.0042f, 4), Matrix4x4.CreateTranslation(Round(point / 9f, 0.0235f, 0.181f)));
        // The hills between the towers of a rook.
        if (kind == PieceKind.Rook) for (var tower = 0; tower < 6; tower++) piece.Add(Block("Piece", 0.013f, 0.014f, 0.009f, 0.002f), At(0, 0, 0) * Matrix4x4.CreateTranslation(0, 0.118f, 0.0208f) * Matrix4x4.CreateRotationY(tower * MathF.Tau / 6));
        return piece;
    }

    /// <summary>Four wires of 4.2 m with bulbs on them, each higher and nearer than the one before.</summary>
    private static Form StringOfLights()
    {
        const int wires = 4, bulbs = 11;
        var lights = new Form();
        for (var wire = 0; wire < wires; wire++)
        {
            Vector3 On(float share) => new((share - 0.5f) * 4.2f, 0.4f * wire + (0.26f + 0.06f * (wire % 2)) * (MathF.Pow(share * 2 - 1, 2) - 1), 0.3f * wire + 0.1f * MathF.Sin(share * 5 + wire));
            lights.Add(Rod("Wire", 0.004f, [.. Enumerable.Range(0, 41).Select(at => On(at / 40f))]), Matrix4x4.Identity);
            for (var bulb = 0; bulb < bulbs; bulb++)
            {
                var place = On((bulb + 0.5f + (wire % 2 == 0 ? 0 : 0.35f)) / (bulbs + 0.4f)) - new Vector3(0, 0.045f, 0);
                lights.Add(new Form().Turned("Wire", 10, [new(0.012f, 0.02f), new(0.012f, 0.045f), new(0, 0.046f)]), Matrix4x4.CreateTranslation(place)).Add(Egg("Bulbs", 0.022f, 0.027f, 0.022f, 5), Matrix4x4.CreateTranslation(place));
            }
        }
        return lights;
    }

    /// <summary>A candle that has burned a while: a hollow round its wick, and wax that has run down it.</summary>
    private static Form Candle(float height, float radius, int seed)
    {
        const int around = 36;
        var outline = new (float Far, float Up)[] { (0, 0), (1, 0), (1, 0.1f), (1, 0.35f), (1, 0.6f), (1, 0.82f), (1, 0.94f), (0.97f, 0.985f), (0.88f, 1), (0.75f, 0.985f), (0.5f, 0.955f), (0, 0.945f) };
        var candle = new Form().Net("Wax", outline.Length, around + 1, (row, column) =>
        {
            var share = (column % around) / (float)around;
            var (far, up) = outline[row];
            var run = MathF.Pow(MathF.Max(MathF.Sin(share * MathF.Tau * 2 + seed) * 0.6f + MathF.Sin(share * MathF.Tau * 5 + seed * 2) * 0.4f, 0), 2);
            var thick = far >= 1 && up > 0.1f ? 0.13f * run * Math.Clamp((up - 0.25f - 0.3f * Uneven.At(column % around / 6, seed, 0, 1)) * 5, 0, 1) : 0;
            var rim = up > 0.9f && far > 0.6f ? 0.012f * MathF.Sin(share * MathF.Tau * 3 + seed) : 0;
            return new(Round(share, radius * (far + thick), up * height + rim), Vector2.Zero);
        });
        return candle.Tube("Wick", 6, _ => 0.0018f, new(0, height * 0.94f, 0), new(0.001f, height * 0.94f + 0.012f, 0), new(0.004f, height * 0.94f + 0.02f, 0));
    }

    /// <summary>It stands on nought, and is 0.055 m high.</summary>
    private static Form Flame() => new Form().Turned("Flame", 16, Bent(4, new(0, 0), new(0.0055f, 0.004f), new(0.0095f, 0.016f), new(0.0065f, 0.033f), new(0.002f, 0.049f), new(0, 0.055f)));

    /// <summary>Four broad steps for candles to stand on.</summary>
    private static Form CandleSteps()
    {
        var steps = new Form();
        for (var step = 0; step < 4; step++) steps.Add(Block("Wood", 2.7f - 0.3f * step, 0.22f * (step + 1), 0.3f, 0.012f), 0, 0.11f * (step + 1), -0.3f * step);
        return steps;
    }

    private static Form CarouselFoot()
    {
        var foot = new Form().Turned("White", 72, [new(0, 0), new(1.12f, 0), new(1.13f, 0.01f), new(1.13f, 0.09f), new(1.1f, 0.1f), new(1.05f, 0.1f)]).Turned("Red", 72, [new(1.06f, 0.1f), new(1.06f, 0.16f), new(1.04f, 0.17f), new(0, 0.17f)]);
        return foot.Turned("Gold", 40, [new(0.27f, 0.17f), new(0.27f, 0.21f), new(0.22f, 0.24f), new(0, 0.24f)]);
    }

    /// <summary>All of it that goes round: a mast, a striped roof full of bulbs, and ten seats that swing out on their chains.</summary>
    private static Form Carousel()
    {
        const int sectors = 20, seats = 10, sides = 10;
        const float roof = 0.78f, eaves = 1.86f, top = 2.22f;
        var carousel = new Form();
        for (var side = 0; side < sides; side++)
        {
            // The mast has flat sides, one red and one white in turn, that widen to the roof.
            var surface = side % 2 == 0 ? "Red" : "White";
            carousel.Add(new Form().Net(surface, 4, 2, (row, column) =>
            {
                var (far, up) = row switch { 0 => (0.2f, 0.24f), 1 => (0.13f, 0.6f), 2 => (0.13f, 1.35f), _ => (0.34f, 1.8f) };
                return new(Round((side + column) / (float)sides, far, up), Vector2.Zero);
            }), Matrix4x4.Identity);
            for (var bulb = 0; bulb < 6; bulb++) carousel.Add(Egg("Bulbs", 0.016f, 0.016f, 0.016f, 4), Matrix4x4.CreateTranslation(Round(side / (float)sides, 0.142f, 0.62f + bulb * 0.14f)));
        }
        for (var sector = 0; sector < sectors; sector++)
        {
            var surface = sector % 2 == 0 ? "Red" : "White";
            carousel.Add(new Form().Net(surface, 4, 5, (row, column) =>
            {
                var share = (sector + column / 4f) / sectors;
                var up = row / 3f;
                return new(Round(share, float.Lerp(roof, 0.05f, up), eaves + 0.06f + (top - eaves - 0.06f) * MathF.Pow(up, 1.35f)), Vector2.Zero);
            }), Matrix4x4.Identity);
            // A scallop hangs from the eaves before each.
            carousel.Add(new Form().Net(sector % 2 == 0 ? "White" : "Red", 3, 7, (row, column) =>
            {
                var hang = 0.055f + 0.07f * MathF.Sin(column / 6f * MathF.PI);
                return new(Round((sector + column / 6f) / sectors, roof + 0.012f, eaves + 0.06f - hang * (1 - row / 2f)), Vector2.Zero);
            }), Matrix4x4.Identity);
            carousel.Add(Egg("Bulbs", 0.021f, 0.021f, 0.021f, 5), Matrix4x4.CreateTranslation(Round(sector / (float)sectors, roof + 0.03f, eaves + 0.075f)));
        }
        carousel.Turned("White", 60, [new(0.33f, 1.8f), new(roof, eaves + 0.03f), new(roof + 0.01f, eaves + 0.06f)]).Add(Ring("Gold", roof + 0.012f, 0.012f, 60), 0, eaves + 0.06f, 0);
        carousel.Add(Egg("Gold", 0.05f, 0.05f, 0.05f), 0, top + 0.03f, 0).Turned("Gold", 12, [new(0.012f, top + 0.06f), new(0.001f, top + 0.18f)]);
        string[] paints = ["Teal seat", "Yellow seat", "Rose seat"];
        for (var seat = 0; seat < seats; seat++)
        {
            var share = (seat + 0.5f) / seats;
            var (hook, hung) = (Round(share, 0.7f, eaves), Round(share, 1.13f, 0.86f));
            var along = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Round(share, 1)));
            foreach (var side in (float[])[-1, 1])
                carousel.Add(Rod("Chain", 0.0042f, hook + along * (side * 0.03f), hung + along * (side * 0.085f) + new Vector3(0, 0.13f, 0)), Matrix4x4.Identity);
            var paint = paints[seat % paints.Length];
            var chair = Block(paint, 0.17f, 0.022f, 0.15f, 0.008f).Add(Block(paint, 0.022f, 0.16f, 0.15f, 0.008f), At(-0.082f, 0.075f, 0, roll: 0.02f)).Add(Rod("Chain", 0.005f, new(0.07f, 0.09f, -0.085f), new(0.07f, 0.09f, 0.085f)), Matrix4x4.Identity);
            foreach (var side in (float[])[-1, 1]) chair.Add(Rod("Chain", 0.005f, new(-0.07f, 0.13f, side * 0.085f), new(-0.07f, 0, side * 0.08f), new(0.08f, 0, side * 0.08f), new(0.07f, 0.09f, side * 0.085f), new(0, 0.13f, side * 0.085f)), Matrix4x4.Identity);
            // It faces the way it goes, and leans out as far as its chains.
            carousel.Add(chair, Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateRotationZ(0.4f) * Matrix4x4.CreateRotationY(share * MathF.Tau - MathF.PI / 2) * Matrix4x4.CreateTranslation(hung));
        }
        return carousel;
    }

    /// <summary>Half of a door, 0.85 by 2.1 m, that is seen from +z and turns about nought.</summary>
    /// <param name="side">1 where it goes to the right from there, -1 to the left.</param>
    private static Form DoorLeaf(int side)
    {
        const int boards = 6;
        const float width = 0.85f, height = 2.1f;
        var leaf = new Form();
        for (var board = 0; board < boards; board++) leaf.Add(Block("Boards", width / boards - 0.004f, height, 0.03f, 0.004f), side * (board + 0.5f) * width / boards, height / 2, 0);
        foreach (var y in (float[])[0.25f, height - 0.25f]) leaf.Add(Block("Boards", width - 0.03f, 0.13f, 0.025f, 0.005f), side * width / 2, y, 0.026f).Add(Block("Iron", 0.5f, 0.04f, 0.01f, 0.004f), side * 0.25f, y, 0.042f);
        leaf.Add(Block("Boards", 0.12f, 1.66f, 0.024f, 0.005f), At(side * width / 2, height / 2, 0.026f, roll: side * -0.062f));
        return leaf.Add(Ring("Iron", 0.045f, 0.007f, 24, 6), At(side * (width - 0.09f), 1.02f, 0.035f, lean: 0.25f));
    }

    /// <summary>A rowing boat of 2.3 m that goes toward +x; its keel lies on nought.</summary>
    private static Form Boat()
    {
        const float length = 2.3f, beam = 0.42f, deep = 0.36f;
        const int stations = 26, ribs = 20;
        static float Broad(float along) => along < 0.42f ? 0.7f + 0.3f * MathF.Sin(along / 0.42f * MathF.PI / 2) : MathF.Pow(MathF.Max(1 - MathF.Pow((along - 0.42f) / 0.58f, 2.3f), 0), 0.75f);
        static float Rim(float along) => deep * (1 + 0.55f * MathF.Pow(along - 0.35f, 2));
        Vector3 Hull(float along, float round, float within)
        {
            var angle = round * MathF.PI / 2;
            var broad = MathF.Max(beam * Broad(along) - within, 0.004f);
            var keel = 0.02f + 0.1f * MathF.Pow(MathF.Max(along - 0.6f, 0) / 0.4f, 2) + within;
            var x = (along - 0.5f) * length;
            return new(x, Rim(along) - (Rim(along) - keel) * MathF.Pow(MathF.Max(MathF.Cos(angle), 0), 0.75f), broad * MathF.Sign(round) * MathF.Pow(MathF.Abs(MathF.Sin(angle)), 0.85f));
        }
        var boat = new Form().Net("Hull", ribs + 1, stations + 1, (row, column) => new(Hull(column / (float)stations, 1 - 2f * row / ribs, 0), new(column / (float)stations * length, row * 0.05f)))
            .Net("Inside", ribs + 1, stations + 1, (row, column) => new(Hull(column / (float)stations, 2f * row / ribs - 1, 0.018f), new(column / (float)stations * length, row * 0.05f)));
        // The stern is a board.
        boat.Net("Hull", 2, ribs + 1, (row, column) => new(row == 0 ? Hull(0, 2f * column / ribs - 1, 0) : new(-length / 2, Rim(0), 0), new(column * 0.04f, row * 0.3f)))
            .Net("Inside", 2, ribs + 1, (row, column) => new((row == 0 ? Hull(0, 1 - 2f * column / ribs, 0.018f) : new(-length / 2, Rim(0), 0)) + new Vector3(0.018f, 0, 0), new(column * 0.04f, row * 0.3f)));
        foreach (var side in (int[])[-1, 1])
        {
            boat.Tube("Rim", 8, _ => 0.017f, [.. Enumerable.Range(0, stations + 1).Select(at => Hull(at / (float)stations, side, 0))]);
            boat.Tube("Iron", 6, _ => 0.006f, Curve(4, new(-0.18f, deep + 0.07f, side * beam * 0.98f - 0.025f), new(-0.18f, deep + 0.03f, side * beam * 0.98f), new(-0.18f, deep + 0.07f, side * beam * 0.98f + 0.025f)));
        }
        foreach (var along in (float[])[0.2f, 0.47f, 0.74f]) boat.Add(Block("Rim", 0.18f, 0.022f, beam * Broad(along) * 1.86f, 0.006f), (along - 0.5f) * length, deep * 0.72f, 0);
        return boat.Add(Rod("Rim", 0.014f, new(-length / 2, Rim(0), -beam * 0.69f), new(-length / 2, Rim(0), beam * 0.69f)), Matrix4x4.Identity);
    }

    /// <summary>What a boat rests on, 0.45 m high.</summary>
    private static Form Trestle()
    {
        var trestle = Block("Wood", 0.07f, 0.07f, 0.78f, 0.008f);
        var whole = new Form().Add(trestle, 0, 0.415f, 0);
        foreach (var side in (int[])[-1, 1]) foreach (var lean in (int[])[-1, 1]) whole.Add(Block("Wood", 0.045f, 0.44f, 0.045f, 0.006f), At(lean * 0.075f, 0.205f, side * 0.31f, roll: lean * 0.045f));
        return whole;
    }

    /// <summary>Two oars that lean on the wall behind them.</summary>
    private static Form Oars()
    {
        var oars = new Form();
        foreach (var side in (int[])[-1, 1])
        {
            var oar = Rod("Wood", 0.017f, new(0, 0.42f, 0), new(0, 2.05f, 0)).Add(Block("Blade", 0.12f, 0.46f, 0.016f, 0.007f), 0, 0.23f, 0).Add(Rod("Leather", 0.021f, new(0, 1.35f, 0), new(0, 1.55f, 0)), Matrix4x4.Identity);
            oars.Add(oar, At(side * 0.11f, 0, 0, roll: side * 0.012f, lean: -0.03f));
        }
        return oars;
    }

    private static Form Lifebelt()
    {
        const int parts = 8;
        const float radius = 0.24f, thick = 0.062f;
        var belt = new Form();
        for (var part = 0; part < parts; part++)
            belt.Tube(part % 2 == 0 ? "White" : "Red", 18, _ => thick * (part % 2 == 0 ? 1 : 1.03f), [.. Enumerable.Range(0, 9).Select(at => Round((part + 0.5f + (at / 8f - 0.5f) * (part % 2 == 0 ? 1.4f : 0.62f)) / parts, radius))]);
        belt.Add(Ring("Cord", radius + thick + 0.012f, 0.006f, 56, 6), Matrix4x4.Identity);
        return new Form().Add(belt, At(0, 0, 0, lean: 0.25f));
    }

    private static Form Rope()
    {
        const int coils = 7, steps = 40;
        return Rod("Cord", 0.017f, [.. Enumerable.Range(0, coils * steps).Select(at => at / (float)steps).Select(turn => Round(turn, 0.21f - 0.012f * MathF.Sin(turn * 2.1f) - (turn > 5 ? (turn - 5) * 0.045f : 0), 0.018f + MathF.Min(turn, 5) * 0.031f))]);
    }
}
