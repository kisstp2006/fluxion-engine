// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static Fluxion.SampleMaker.Booths.Things;
using static Fluxion.SampleMaker.Showcase.Models;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What stands on the ground floor, whose sets are about lamps: a cage, a bare tree, a laid table, a room behind blinds, a nursery.</summary>
internal static class LampForms
{
    public static IEnumerable<(string Name, Func<Form> Form)> All() =>
    [
        ("Cage", Cage), ("Round table", () => RoundTable("Wood", 0.27f, 0.62f)), ("Books", Books), ("Lamp foot", LampFoot),
        ("Tree", BareTree), ("Footlight", Footlight), ("Cove", Cove),
        ("Table", () => RoundLegged("Wood", 1.5f, 0.76f, 0.78f)), ("Jug", Jug), ("Bowl of fruit", BowlOfFruit), ("Runner", Runner), ("Window", Window), ("Curtain", Curtain), ("Picture frame", PictureFrame), ("Chair", Chair),
        ("Blinds", Blinds), ("Armchair", Armchair), ("Cat", Cat), ("Bow hemp", BowHemp), ("Rug", () => Block("Rug", 2.1f, 0.014f, 1.4f, 0.006f).Pictured((place, _) => new(place.X / 2.1f + 0.5f, place.Z / 1.4f + 0.5f))),
        ("Rocking horse", RockingHorse), ("Toy blocks", ToyBlocks), ("Lantern foot", LanternFoot), ("Pennants", Pennants),
    ];

    /// <summary>A cage of brass with a small bird on its swing.</summary>
    private static Form Cage()
    {
        const int bars = 20, rings = 3;
        const float radius = 0.24f, straight = 0.4f, dome = 0.25f, bar = 0.0055f;
        var cage = new Form().Turned("Brass", 56, [new(0, 0), new(radius + 0.01f, 0), new(radius + 0.025f, 0.012f), new(radius + 0.025f, 0.04f), new(radius + 0.004f, 0.05f), new(radius + 0.004f, 0.025f), new(0, 0.025f)]);
        for (var at = 0; at < bars; at++)
        {
            var share = at / (float)bars;
            Vector3[] arch = [.. Enumerable.Range(0, 9).Select(step => step / 8f * MathF.PI / 2).Select(angle => Round(share, MathF.Max(radius * MathF.Cos(angle), 0.012f), 0.04f + straight + dome * MathF.Sin(angle)))];
            cage.Add(new Form().Tube("Brass", 6, _ => bar, [Round(share, radius, 0.03f), Round(share, radius, 0.04f + straight / 2), .. arch]), Matrix4x4.Identity);
        }
        for (var ring = 0; ring < rings; ring++) cage.Add(Ring("Brass", radius, bar * 1.2f), 0, 0.04f + straight * (ring + 1) / rings, 0);
        cage.Add(Ring("Brass", radius * 0.71f, bar), 0, 0.04f + straight + dome * 0.707f, 0);
        cage.Add(Egg("Brass", 0.022f, 0.022f, 0.022f), 0, 0.04f + straight + dome + 0.012f, 0).Add(Ring("Brass", 0.035f, 0.006f, 24), At(0, 0.04f + straight + dome + 0.062f, 0, lean: 0.25f));
        // The swing, and who sits on it.
        const float swing = 0.2f;
        foreach (var side in (int[])[-1, 1]) cage.Add(Rod("Brass", 0.0028f, new(side * 0.09f, swing, 0), new(side * 0.02f, 0.04f + straight + dome - 0.02f, 0)), Matrix4x4.Identity);
        return cage.Add(Rod("Wood", 0.008f, new(-0.105f, swing, 0), new(0.105f, swing, 0)), Matrix4x4.Identity).Add(Bird(), At(0.01f, swing + 0.006f, 0, turn: 0.17f, size: 1.35f));
    }

    /// <summary>It looks along +z, and its feet are at nought.</summary>
    private static Form Bird()
    {
        var bird = Egg("Bird", 0.036f, 0.038f, 0.056f, 10).Add(Egg("Breast", 0.029f, 0.031f, 0.04f), 0, -0.006f, 0.018f)
            .Add(Block("Bird", 0.026f, 0.007f, 0.085f, 0.003f), At(0, -0.012f, -0.085f, lean: -0.05f));
        foreach (var side in (int[])[-1, 1]) bird.Add(Egg("Wing", 0.009f, 0.025f, 0.05f), At(side * 0.033f, 0.004f, -0.016f, lean: -0.03f, turn: side * 0.015f));
        var whole = new Form().Add(bird, At(0, 0.058f, 0, lean: -0.09f));
        whole.Add(Egg("Bird", 0.029f, 0.028f, 0.029f), 0, 0.108f, 0.036f).Add(new Form().Turned("Beak", 10, [new(0.009f, 0), new(0.001f, 0.021f)]), At(0, 0.105f, 0.06f, lean: 0.25f));
        foreach (var side in (int[])[-1, 1])
            whole.Add(Egg("Eye", 0.0045f, 0.0045f, 0.0045f, 4), side * 0.022f, 0.113f, 0.053f).Add(Rod("Beak", 0.0025f, new(side * 0.013f, 0.03f, 0.004f), new(side * 0.013f, 0, 0.004f)), Matrix4x4.Identity);
        return whole;
    }

    private static Form Books()
    {
        var pile = new Form();
        var height = 0f;
        foreach (var (surface, width, thick, depth, turn) in (ReadOnlySpan<(string, float, float, float, float)>)
                 [("Red cover", 0.33f, 0.055f, 0.24f, 0.02f), ("Blue cover", 0.3f, 0.04f, 0.22f, -0.03f), ("Cream cover", 0.27f, 0.05f, 0.2f, 0.045f)])
        {
            var book = Block("Pages", width - 0.016f, thick - 0.012f, depth - 0.014f, 0.002f);
            foreach (var side in (int[])[-1, 1]) book.Add(Block(surface, width, 0.005f, depth, 0.002f), 0, side * (thick / 2 - 0.0025f), 0);
            book.Add(Block(surface, width, thick, 0.007f, 0.003f), 0, 0, -depth / 2);
            pile.Add(book, At(0, height + thick / 2, 0, turn: turn + 0.5f));
            height += thick;
        }
        return pile;
    }

    /// <summary>A foot of brass for the globe of a lamp, 0.16 m high.</summary>
    private static Form LampFoot() => new Form().Turned("Brass", 40, Bent(4, new(0, 0), new(0.075f, 0.001f), new(0.078f, 0.012f), new(0.03f, 0.03f), new(0.014f, 0.06f), new(0.02f, 0.085f), new(0.013f, 0.11f), new(0.024f, 0.14f), new(0.034f, 0.16f), new(0, 0.161f)));

    /// <summary>A tree without a leaf, in a white pot.</summary>
    private static Form BareTree()
    {
        var tree = Pot("Pot", 0.21f, 0.3f);
        Grow(tree, "Bark", new(0, 0.24f, 0), Vector3.Normalize(new Vector3(0.09f, 1, 0.02f)), 0.5f, 0.04f, 5, 21);
        return tree;
    }

    /// <summary>A lamp of the stage that stands on the floor and shines up along +z.</summary>
    private static Form Footlight()
    {
        var can = new Form().Turned("Housing", 28, [new(0, -0.13f), new(0.045f, -0.13f), new(0.062f, -0.1f), new(0.062f, 0.05f), new(0.07f, 0.052f), new(0.07f, 0.075f), new(0.058f, 0.075f), new(0.058f, 0.05f)])
            .Turned("Glass", 28, [new(0.058f, 0.05f), new(0, 0.056f)]);
        for (var rib = 0; rib < 4; rib++) can.Add(Ring("Housing", 0.063f, 0.004f, 28, 6), 0, -0.085f + rib * 0.02f, 0);
        var lamp = Block("Housing", 0.14f, 0.012f, 0.1f, 0.004f).Add(new Form().Tube("Housing", 8, _ => 0.006f, Curve(4, new(-0.075f, 0.1f, 0), new(-0.075f, 0.03f, 0), new(-0.05f, 0.008f, 0), new(0.05f, 0.008f, 0), new(0.075f, 0.03f, 0), new(0.075f, 0.1f, 0))), Matrix4x4.Identity);
        return lamp.Add(can, At(0, 0.1f, 0, lean: 0.19f));
    }

    /// <summary>White paper that comes down a wall and goes over into the floor without an edge.</summary>
    private static Form Cove()
    {
        const float width = 4.1f, front = 1.58f, back = -1.5f, radius = 0.6f, top = 2.56f;
        const int turn = 14;
        List<Vector2> way = [new(front, 0), new(0.4f, 0)];
        for (var step = 0; step <= turn; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * step / turn);
            way.Add(new(back + radius - radius * sine, radius - radius * cosine));
        }
        way.Add(new(back, top));
        return new Form().Net("Paper", way.Count, 2, (row, column) => new(new((column - 0.5f) * width, way[row].Y, way[row].X), new(column, row / (float)way.Count)));
    }

    private static Form RoundLegged(string surface, float width, float height, float depth) => Table(surface, width, height, depth, 0.075f);

    /// <summary>An outline turned round, and pushed out here and there: how far at each share of the way round, and height.</summary>
    private static Form Thrown(string surface, int around, Vector2[] outline, Func<float, float, float> push) => new Form().Net(surface, outline.Length, around + 1, (row, column) =>
    {
        var share = (float)(column % around) / around;
        return new(Round(share, outline[row].X * (1 + push(share, outline[row].Y)), outline[row].Y), new((float)column / around, outline[row].Y));
    });

    private static Form Jug()
    {
        const float height = 0.34f;
        var outline = Bent(5, new(0, 0), new(0.062f, 0), new(0.07f, 0.012f), new(0.1f, 0.08f), new(0.108f, 0.14f), new(0.07f, 0.235f), new(0.052f, 0.275f), new(0.062f, height), new(0.056f, height + 0.003f), new(0.045f, 0.27f), new(0.05f, 0.2f));
        // The lip goes out to one side.
        return Thrown("Glaze", 48, outline, (share, up) => MathF.Pow(MathF.Max(MathF.Cos((share - 0.25f) * MathF.Tau), 0), 14) * Math.Clamp((up - 0.255f) / (height - 0.255f), 0, 1) * 0.75f)
            .Tube("Glaze", 12, _ => 0.011f, Curve(6, new(-0.055f, 0.3f, 0), new(-0.12f, 0.315f, 0), new(-0.158f, 0.24f, 0), new(-0.135f, 0.15f, 0), new(-0.1f, 0.11f, 0)));
    }

    private static Form Lemon() => new Form().Turned("Lemon", 20, Bent(4, new(0, -0.052f), new(0.008f, -0.049f), new(0.026f, -0.034f), new(0.036f, 0), new(0.026f, 0.034f), new(0.009f, 0.048f), new(0, 0.055f)));

    private static Form Apple() => new Form().Turned("Apple", 24, Bent(4, new(0, -0.03f), new(0.016f, -0.036f), new(0.038f, -0.018f), new(0.045f, 0.008f), new(0.034f, 0.032f), new(0.012f, 0.032f), new(0, 0.022f)))
        .Tube("Stalk", 6, _ => 0.0022f, new(0, 0.02f, 0), new(0.003f, 0.036f, 0), new(0.01f, 0.05f, 0));

    private static Form Pear() => new Form().Turned("Pear", 24, Bent(4, new(0, -0.042f), new(0.018f, -0.044f), new(0.043f, -0.014f), new(0.036f, 0.018f), new(0.02f, 0.046f), new(0.016f, 0.064f), new(0, 0.07f)))
        .Tube("Stalk", 6, _ => 0.0022f, new(0, 0.066f, 0), new(0.004f, 0.082f, 0), new(0.013f, 0.096f, 0));

    private static Form BowlOfFruit()
    {
        var bowl = new Form().Turned("Clay", 48, Bent(5, new(0, 0), new(0.055f, 0), new(0.06f, 0.012f), new(0.09f, 0.03f), new(0.145f, 0.075f), new(0.152f, 0.08f), new(0.14f, 0.076f), new(0.08f, 0.036f), new(0, 0.028f)));
        bowl.Add(Apple(), At(-0.055f, 0.09f, 0.03f, lean: 0.04f)).Add(Apple(), At(0.03f, 0.085f, 0.065f, turn: 0.3f, lean: -0.05f)).Add(Pear(), At(0.05f, 0.105f, -0.03f, turn: 0.1f, lean: 0.05f, roll: -0.09f));
        bowl.Add(Lemon(), At(-0.025f, 0.09f, -0.055f, lean: 0.22f, turn: 0.1f)).Add(Apple(), At(-0.002f, 0.145f, 0.01f, turn: 0.6f, roll: 0.05f));
        return bowl.Add(Lemon(), At(0.25f, 0.035f, 0.1f, lean: 0.25f, turn: 0.13f)).Add(Pear(), At(0.33f, 0.041f, 0.01f, turn: 0.4f, roll: 0.2f));
    }

    /// <summary>A strip of linen over a table 0.78 m deep, hanging down before it.</summary>
    private static Form Runner()
    {
        const float width = 0.62f, back = -0.39f, front = 0.405f, hang = 0.34f, height = 0.765f, corner = 0.02f;
        const int along = 40;
        var length = front - back + hang;
        return new Form().Sheet("Linen", along, 36, (across, up) =>
        {
            // From the seam that hangs lowest, up, and back over the board.
            var way = up * length;
            var hanging = MathF.Max(hang - way, 0) / hang;
            var side = (across - 0.5f) * width * (1 + hanging * 0.05f);
            var folds = MathF.Sin(across * 23 + 0.6f) * 0.6f + MathF.Sin(across * 11 + 2) * 0.4f;
            var over = MathF.Max(way - hang, 0);
            var ripple = MathF.Sin(across * 9 + over * 7) * 0.0015f + 0.002f;
            return way < hang ? new(side, height - corner * 0.3f - (hang - way), front + folds * 0.022f * hanging) : new(side, height + ripple - MathF.Max(corner - over, 0) * 0.3f, front - over);
        });
    }

    private static Form Sheet(this Form form, string surface, int rows, int columns, Func<float, float, Vector3> at) => form.Add(Things.Sheet(surface, rows, columns, at), Matrix4x4.Identity);

    /// <summary>A frame of 1.3 by 1.5 m with a cross in it, that is seen from +z, and its sill.</summary>
    private static Form Window()
    {
        const float width = 1.3f, height = 1.5f, frame = 0.07f, depth = 0.1f;
        var window = new Form();
        foreach (var side in (int[])[-1, 1])
            window.Add(Block("Frame", frame, height + frame, depth), side * width / 2, 0, 0).Add(Block("Frame", width + frame, frame, depth), 0, side * height / 2, 0);
        window.Add(Block("Frame", 0.035f, height, 0.05f), 0, 0, 0).Add(Block("Frame", width, 0.035f, 0.05f), 0, 0.2f, 0);
        return window.Add(Block("Frame", width + 0.24f, 0.035f, 0.2f), 0, -height / 2 - frame / 2, 0.06f);
    }

    /// <summary>Half a pair of curtains, 0.5 m wide and 1.9 high, that hangs from nought.</summary>
    private static Form Curtain()
    {
        const float width = 0.5f, height = 1.9f;
        return new Form().Sheet("Curtain", 14, 72, (across, up) =>
        {
            var folds = MathF.Sin(across * MathF.Tau * 5.5f) + 0.3f * MathF.Sin(across * MathF.Tau * 9 + 1 + up * 1.5f);
            return new((across - 0.5f) * width * (1.1f - 0.12f * MathF.Sin(up * MathF.PI)), (up - 1) * height, folds * (0.045f - 0.018f * up));
        }).Add(Rod("Rod", 0.011f, new(-0.32f, 0.01f, 0), new(0.32f, 0.01f, 0)), Matrix4x4.Identity).Add(Egg("Rod", 0.02f, 0.02f, 0.02f), 0.33f, 0.01f, 0).Add(Egg("Rod", 0.02f, 0.02f, 0.02f), -0.33f, 0.01f, 0);
    }

    /// <summary>A picture of 0.72 by 0.54 m in a frame that is seen from +z.</summary>
    private static Form PictureFrame()
    {
        const float width = 0.72f, height = 0.54f, frame = 0.055f;
        var framed = new Form().Sheet("Picture", 1, 1, (across, up) => new((across - 0.5f) * width, (up - 0.5f) * height, 0.008f));
        foreach (var side in (int[])[-1, 1])
            framed.Add(Block("Frame", frame, height + 2 * frame, 0.035f, 0.01f), side * (width + frame) / 2, 0, 0.012f).Add(Block("Frame", width, frame, 0.035f, 0.01f), 0, side * (height + frame) / 2, 0.012f);
        return framed;
    }

    /// <summary>A chair of wood that faces +z.</summary>
    private static Form Chair()
    {
        const float seat = 0.45f, half = 0.2f;
        var chair = Block("Wood", 0.44f, 0.03f, 0.42f, 0.012f);
        var whole = new Form().Add(chair, 0, seat, 0);
        foreach (var side in (int[])[-1, 1])
        {
            whole.Add(Rod("Wood", 0.016f, new(side * half * 1.05f, 0, 0.2f), new(side * half * 0.92f, seat, 0.17f)), Matrix4x4.Identity);
            whole.Add(Rod("Wood", 0.016f, new(side * half * 1.05f, 0, -0.23f), new(side * half * 0.95f, seat, -0.18f), new(side * half * 0.95f, 0.72f, -0.21f), new(side * half * 0.95f, 0.95f, -0.27f)), Matrix4x4.Identity);
            whole.Add(Rod("Wood", 0.009f, new(side * half * 0.98f, 0.2f, 0.18f), new(side * half * 0.98f, 0.2f, -0.205f)), Matrix4x4.Identity);
        }
        foreach (var (height, back) in (ReadOnlySpan<(float, float)>)[(0.62f, -0.196f), (0.74f, -0.215f), (0.87f, -0.245f)]) whole.Add(Block("Wood", 0.4f, 0.055f, 0.016f, 0.006f), At(0, height, back, lean: -0.03f));
        return whole;
    }

    /// <summary>Fourteen slats that lean, 1.5 m wide, before a window 1.3 m high; its middle is at nought.</summary>
    private static Form Blinds()
    {
        const int slats = 14;
        const float width = 1.5f, apart = 0.095f, top = (slats - 1) * apart / 2;
        var blinds = Block("Slats", width + 0.03f, 0.05f, 0.06f, 0.006f);
        var whole = new Form().Add(blinds, 0, top + 0.05f, 0);
        for (var slat = 0; slat < slats; slat++) whole.Add(Block("Slats", width, 0.005f, 0.075f, 0.002f), At(0, top - slat * apart, 0, lean: 0.125f));
        foreach (var x in (float[])[-0.5f, 0.5f]) whole.Add(Rod("Cords", 0.002f, new(x, top + 0.04f, 0.033f), new(x, -top - 0.02f, 0.033f)), Matrix4x4.Identity);
        return whole.Add(Block("Slats", width, 0.018f, 0.05f, 0.005f), 0, -top - 0.03f, 0).Add(Rod("Cords", 0.0022f, new(0.68f, top + 0.03f, 0.045f), new(0.685f, -0.35f, 0.05f)), Matrix4x4.Identity).Add(Egg("Cords", 0.008f, 0.02f, 0.008f, 5), 0.685f, -0.37f, 0.05f);
    }

    /// <summary>A low armchair that faces +z.</summary>
    private static Form Armchair()
    {
        var chair = new Form().Add(Block("Leather", 0.58f, 0.15f, 0.6f, 0.05f), At(0, 0.36f, 0.02f, lean: -0.015f)).Add(Block("Leather", 0.58f, 0.6f, 0.15f, 0.06f), At(0, 0.68f, -0.27f, lean: -0.04f))
            .Add(Block("Leather", 0.44f, 0.13f, 0.13f, 0.055f), At(0, 0.94f, -0.31f, lean: -0.04f));
        foreach (var side in (int[])[-1, 1])
        {
            chair.Add(new Form().Tube("Wood", 10, _ => 0.02f, Curve(4, new(side * 0.35f, 0, 0.34f), new(side * 0.34f, 0.3f, 0.3f), new(side * 0.34f, 0.55f, 0.27f))), Matrix4x4.Identity);
            chair.Add(new Form().Tube("Wood", 10, _ => 0.02f, Curve(4, new(side * 0.35f, 0, -0.4f), new(side * 0.34f, 0.3f, -0.32f), new(side * 0.34f, 0.62f, -0.36f))), Matrix4x4.Identity);
            chair.Add(Block("Wood", 0.065f, 0.028f, 0.72f, 0.012f), At(side * 0.34f, 0.575f, -0.04f, lean: -0.012f)).Add(Rod("Wood", 0.014f, new(side * 0.34f, 0.27f, 0.31f), new(side * 0.34f, 0.25f, -0.33f)), Matrix4x4.Identity);
        }
        return chair;
    }

    /// <summary>A plant whose leaves stand up like swords.</summary>
    private static Form BowHemp()
    {
        const int leaves = 13;
        var plant = Pot("Pot", 0.15f, 0.26f);
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var share = leaf * 0.381966f;
            var length = 0.42f + 0.42f * Uneven.At(leaf, 0, 0, 4);
            var place = Round(share, 0.02f + 0.06f * leaf / leaves, 0.22f);
            plant.Add(Blade("Leaf", length, 0.075f, 0.12f, 1.5f - 0.16f * leaf / leaves), At(place.X, place.Y, place.Z, turn: share));
        }
        return plant;
    }

    /// <summary>It looks along +x.</summary>
    private static Form RockingHorse()
    {
        var horse = new Form().Add(Egg("Horse", 0.27f, 0.135f, 0.12f, 12), At(0, 0.56f, 0, roll: 0.01f));
        horse.Tube("Horse", 14, part => 0.105f - 0.045f * part, Curve(5, new Vector3(0.15f, 0.58f, 0), new(0.26f, 0.7f, 0), new(0.31f, 0.86f, 0)));
        horse.Add(Egg("Horse", 0.115f, 0.062f, 0.055f, 10), At(0.375f, 0.855f, 0, roll: -0.09f)).Add(Egg("Mane", 0.045f, 0.047f, 0.044f), 0.455f, 0.81f, 0);
        foreach (var side in (int[])[-1, 1])
        {
            horse.Add(new Form().Turned("Horse", 8, Bent(3, new(0.017f, 0), new(0.013f, 0.035f), new(0.001f, 0.075f))), At(0.305f, 0.905f, side * 0.032f, roll: 0.03f, lean: side * 0.03f));
            horse.Add(Egg("Eye", 0.012f, 0.014f, 0.007f, 5), 0.385f, 0.88f, side * 0.049f).Add(Egg("Mane", 0.006f, 0.008f, 0.005f, 4), 0.487f, 0.822f, side * 0.022f);
            // The legs go down to the rockers.
            horse.Tube("Horse", 10, part => 0.052f - 0.026f * part, new(0.17f, 0.52f, side * 0.06f), new(0.27f, 0.32f, side * 0.11f), new(0.34f, 0.135f, side * 0.14f));
            horse.Tube("Horse", 10, part => 0.058f - 0.03f * part, new(-0.17f, 0.54f, side * 0.06f), new(-0.27f, 0.34f, side * 0.11f), new(-0.33f, 0.13f, side * 0.14f));
            horse.Tube("Rocker", 10, _ => 0.02f, Curve(5, new Vector3(-0.56f, 0.17f, side * 0.15f), new(-0.3f, 0.055f, side * 0.15f), new(0, 0.022f, side * 0.15f), new(0.3f, 0.055f, side * 0.15f), new(0.58f, 0.18f, side * 0.15f)));
            horse.Add(Rod("Saddle", 0.0045f, new(0.44f, 0.84f, side * 0.047f), new(0.3f, 0.78f, side * 0.075f), new(0.1f, 0.72f, side * 0.05f)), Matrix4x4.Identity);
        }
        foreach (var x in (float[])[-0.42f, 0.44f]) horse.Add(Rod("Rocker", 0.014f, new(x, 0.105f, -0.16f), new(x, 0.105f, 0.16f)), Matrix4x4.Identity);
        horse.Add(Egg("Saddle", 0.13f, 0.05f, 0.128f), At(-0.02f, 0.665f, 0)).Add(Egg("Saddle", 0.03f, 0.05f, 0.09f), At(-0.125f, 0.7f, 0, roll: 0.05f));
        horse.Add(Ring("Saddle", 0.061f, 0.006f, 24, 6), At(0.41f, 0.838f, 0, roll: 0.16f));
        for (var clasp = 0; clasp < 8; clasp++)
        {
            var share = clasp / 7f;
            horse.Add(Egg("Mane", 0.034f, 0.05f, 0.022f, 6), At(float.Lerp(0.29f, 0.13f, share), float.Lerp(0.935f, 0.7f, share), clasp % 2 == 0 ? 0.012f : -0.012f, roll: 0.09f));
        }
        return horse.Tube("Mane", 10, part => 0.02f + 0.022f * MathF.Sin(part * 2.6f), Curve(5, new Vector3(-0.25f, 0.6f, 0), new(-0.36f, 0.62f, 0), new(-0.41f, 0.48f, 0), new(-0.39f, 0.32f, 0)));
    }

    private static Form ToyBlocks()
    {
        const float side = 0.13f;
        return Block("Red", side, side, side, 0.012f).Add(Block("Yellow", side, side, side, 0.012f), At(0.16f, 0, 0.03f, turn: 0.06f)).Add(Block("Teal", side, side, side, 0.012f), At(0.075f, side, 0.01f, turn: -0.04f))
            .Add(new Form().Turned("Red", 28, [new(0, 0), new(0.065f, 0), new(0.067f, 0.005f), new(0.004f, 0.12f), new(0, 0.121f)]), 0.08f, side * 1.5f, 0.01f)
            .Add(new Form().Turned("Yellow", 24, [new(0, 0), new(0.036f, 0), new(0.038f, 0.004f), new(0.038f, 0.12f), new(0.034f, 0.124f), new(0, 0.124f)]), At(-0.17f, -side / 2 + 0.038f, 0.12f, lean: 0.25f, turn: 0.2f))
            .Add(Egg("Teal", 0.055f, 0.055f, 0.055f, 10), 0.33f, -side / 2 + 0.055f, 0.13f);
    }

    /// <summary>Two rings and three feet for a ball of 0.17 m to lie in.</summary>
    private static Form LanternFoot()
    {
        var foot = Ring("Brass", 0.1f, 0.009f, 40).Add(Ring("Brass", 0.07f, 0.006f, 40), 0, -0.035f, 0);
        for (var toe = 0; toe < 3; toe++) foot.Tube("Brass", 8, _ => 0.007f, Curve(4, Round(toe / 3f, 0.1f), Round(toe / 3f, 0.105f, -0.03f), Round(toe / 3f, 0.13f, -0.055f)));
        return new Form().Add(foot, 0, 0.062f, 0);
    }

    /// <summary>A string of small flags that hangs through, 3.4 m long.</summary>
    private static Form Pennants()
    {
        const int flags = 15;
        const float half = 1.7f, sag = 0.3f;
        static Vector3 On(float share) => new((share * 2 - 1) * half, sag * (MathF.Pow(share * 2 - 1, 2) - 1), 0);
        var line = Rod("Cord", 0.004f, [.. Enumerable.Range(0, 25).Select(at => On(at / 24f))]);
        string[] surfaces = ["Red", "Cream", "Teal", "Yellow"];
        for (var flag = 0; flag < flags; flag++)
        {
            var (left, right) = (On((flag + 0.08f) / flags), On((flag + 0.92f) / flags));
            var tip = (left + right) / 2 - new Vector3(0, 0.21f, -0.02f * MathF.Sin(flag * 2.1f));
            line.Add(Things.Sheet(surfaces[flag % surfaces.Length], 4, 2, (across, up) => Vector3.Lerp(tip, Vector3.Lerp(left, right, across), MathF.Max(up, 0.001f)) + new Vector3(0, 0, MathF.Sin(up * 3 + flag) * 0.01f)), Matrix4x4.Identity);
        }
        return line;
    }
}
