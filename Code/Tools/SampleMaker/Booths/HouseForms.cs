// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static Fluxion.SampleMaker.Booths.Things;
using static Fluxion.SampleMaker.Showcase.Models;
using static Fluxion.SampleMaker.Showcase.Pictures;

namespace Fluxion.SampleMaker.Booths;

/// <summary>The house that the sets are in, what stands on its roof, and the land and the lake round it. The house looks to the south, along +z, and its
/// ground is at nought.</summary>
internal static class HouseForms
{
    /// <summary>How far north of the origin the shore is before the house.</summary>
    private const float Shore = 3.1f;

    public static IEnumerable<(string Name, Func<Form> Form)> All() =>
    [
        ("Frame", Frame), ("Deck", Deck), ("Railing", Railing), ("Sundial", Sundial), ("Planter", Planter), ("Clipped tree", ClippedTree), ("Bench", Bench),
        ("Land", Land), ("Forest", Forest), ("Reeds", Reeds),
    ];

    /// <summary>What is seen of a room's walls from before it: a frame of 4.5 by 3 m round an opening of 4.2 by 2.6.</summary>
    private static Form Frame()
    {
        const float depth = 0.1f;
        var frame = new Form();
        foreach (var side in (int[])[-1, 1]) frame.Add(Block("Frame", 0.15f, 3, depth, 0.012f), side * 2.175f, 1.3f, 0).Add(Block("Frame", 4.22f, 0.2f, depth, 0.012f), 0, side < 0 ? -0.1f : 2.7f, 0);
        return frame;
    }

    /// <summary>Boards before the house, on posts that stand in the lake.</summary>
    private static Form Deck()
    {
        const int boards = 62;
        const float board = 0.38f, depth = 1.7f, high = 0.42f;
        var deck = new Form();
        for (var at = 0; at < boards; at++) deck.Add(Block("Boards", board - 0.014f, 0.045f, depth + 0.03f * Uneven.At(at, 0, 0, 3), 0.006f), (at - (boards - 1) / 2f) * board, high, Shore - depth / 2 + 0.5f);
        foreach (var z in (float[])[Shore - 0.9f, Shore + 0.35f]) deck.Add(Block("Beams", boards * board, 0.12f, 0.1f), 0, high - 0.085f, z);
        for (var post = 0; post < 10; post++) deck.Add(new Form().Turned("Beams", 12, [new(0.075f, -1.2f), new(0.07f, high + 0.3f), new(0.06f, high + 0.32f), new(0, high + 0.33f)]), (post - 4.5f) * 2.55f, 0, Shore + 0.5f);
        return deck;
    }

    /// <summary>Thin bars along the edge of the roof, 22.4 m long.</summary>
    private static Form Railing()
    {
        const int posts = 13;
        const float length = 22.4f, height = 0.55f;
        var railing = Rod("Iron", 0.016f, new(-length / 2, height, 0), new(length / 2, height, 0));
        foreach (var y in (float[])[0.2f, 0.37f]) railing.Add(Rod("Iron", 0.006f, new(-length / 2, y, 0), new(length / 2, y, 0)), Matrix4x4.Identity);
        for (var post = 0; post < posts; post++) railing.Add(Rod("Iron", 0.013f, new((post / (posts - 1f) - 0.5f) * length, 0, 0), new((post / (posts - 1f) - 0.5f) * length, height, 0)), Matrix4x4.Identity);
        return railing;
    }

    /// <summary>A stone with a dial on it that looks to the south, for a place at 60° north. Its rod points to the sky's pole, so that its shadow
    /// falls on the hour's line at each time of the year.</summary>
    private static Form Sundial()
    {
        const float radius = 0.55f, middle = 1.25f, thick = 0.26f, rod = 0.42f;
        const int around = 40;
        // The stone's sides go straight up and close over the dial in a half round.
        const float broad = 0.66f, foot = 0.72f;
        List<Vector2> outline = [new(foot, 0)];
        for (var step = 0; step <= around; step++) outline.Add(new Vector2(0, middle) + new Vector2(MathF.Cos(MathF.PI * step / around), MathF.Sin(MathF.PI * step / around)) * broad);
        outline.Add(new(-foot, 0));
        var stone = new Form().Slab("Stone", thick, 0.03f, [.. outline]).Add(Block("Stone", 1.8f, 0.14f, 0.62f, 0.02f), 0, 0.07f, thick / 2);
        stone.Add(new Form().Net("Dial", 2, 65, (row, column) =>
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * column / 64);
            var place = new Vector2(-sine, cosine) * (row == 0 ? radius : 0);
            return new(new(place.X, middle + place.Y, thick + 0.008f), new(place.X / radius / 2 + 0.5f, 0.5f - place.Y / radius / 2));
        }), Matrix4x4.Identity).Add(Ring("Brass", radius, 0.016f, 64), At(0, middle, thick + 0.004f, lean: 0.25f));
        // The rod comes out of the noon line's upper end, and down toward the south as steeply as the pole is high.
        var root = new Vector3(0, middle + DialPictures.RootUp * radius, thick);
        var way = new Vector3(0, -MathF.Sin(DialPictures.Latitude), MathF.Cos(DialPictures.Latitude));
        return stone.Add(Rod("Brass", 0.0125f, root, root + way * rod), Matrix4x4.Identity).Add(Egg("Brass", 0.022f, 0.022f, 0.022f, 6), Matrix4x4.CreateTranslation(root + way * rod))
            .Add(Rod("Brass", 0.007f, root + way * (rod * 0.72f), new(0, (root + way * (rod * 0.72f)).Y, thick)), Matrix4x4.Identity);
    }

    /// <summary>A long box with high grasses in it.</summary>
    private static Form Planter()
    {
        const float length = 1.7f, height = 0.36f;
        var planter = Block("Box", length, height, 0.34f, 0.012f).Add(Block("Earth", length - 0.05f, 0.02f, 0.29f, 0.005f), 0, height / 2, 0);
        var whole = new Form().Add(planter, 0, height / 2, 0);
        for (var blade = 0; blade < 190; blade++)
        {
            float Random(int part) => Uneven.At(blade, part, 0, 6);
            whole.Add(Blade("Grass", 0.3f + 0.36f * Random(1), 0.013f, 0.5f + 0.9f * Random(2), 1.5f), At((Random(3) - 0.5f) * (length - 0.12f), height, (Random(4) - 0.5f) * 0.22f, turn: Random(5)));
        }
        return whole;
    }

    private static Form ClippedTree()
    {
        var tree = Pot("Clay", 0.27f, 0.42f).Tube("Bark", 10, part => 0.032f - 0.008f * part, new(0, 0.34f, 0), new(0.012f, 0.7f, 0), new(0, 1.05f, 0));
        return tree.Add(new Form().Lump("Foliage", 22, way => 0.42f * (1 + 0.05f * Uneven.Soft(way * 9, 3) + 0.035f * Uneven.Soft(way * 23, 4)), way => new(way.X, way.Y)), 0, 1.36f, 0);
    }

    private static Form Bench()
    {
        var bench = new Form();
        for (var board = 0; board < 4; board++) bench.Add(Block("Boards", 1.5f, 0.032f, 0.1f, 0.008f), 0, 0.44f, (board - 1.5f) * 0.115f);
        foreach (var side in (int[])[-1, 1]) bench.Add(Block("Iron", 0.05f, 0.42f, 0.42f, 0.01f), side * 0.62f, 0.21f, 0);
        return bench;
    }

    /// <summary>How high the land is: flat round the house, under the lake before it, and rising to hills behind and beside.</summary>
    private static float Height(float x, float z)
    {
        // The banks come forward to both sides of the lake.
        var bank = Shore + 0.2f + MathF.Pow(MathF.Max(MathF.Abs(x) - 13, 0) / 9, 2) * 5 + 1.2f * Uneven.Soft(new(x * 0.16f, 0, 3), 5) * Smooth(11, 17, MathF.Abs(x));
        var lake = Smooth(bank + 1.4f, bank - 0.7f, z);
        var away = new Vector2(MathF.Max(MathF.Abs(x) - 15, 0), MathF.Max(-z - 7, 0)).Length();
        var rough = Uneven.Soft(new(x * 0.012f, 0, z * 0.012f), 1) * 0.6f + Uneven.Soft(new(x * 0.035f, 0, z * 0.035f), 2) * 0.28f + Uneven.Soft(new(x * 0.11f, 0, z * 0.11f), 3) * 0.1f;
        var hills = away * 0.035f + Smooth(6, 210, away) * 30 * (0.72f + rough);
        return float.Lerp(-1.5f, 0.1f + hills + Smooth(0, 20, away) * rough * 1.2f, lake);
    }

    private static Form Land()
    {
        const int across = 120, along = 90;
        // Finer near the house than far off.
        static float Spread(float share, float reach) => MathF.Sign(share) * (MathF.Abs(share) * 0.12f + 0.88f * MathF.Pow(MathF.Abs(share), 2.6f)) * reach;
        return new Form().Net("Land", along + 1, across + 1, (row, column) =>
        {
            var x = Spread(column / (float)across * 2 - 1, 420);
            var z = row < along / 3 ? 60 - 56 * MathF.Pow(row / (along / 3f), 0.6f) : 4 - 460 * MathF.Pow((row - along / 3f) / (along * 2 / 3f), 2.2f);
            return new(new(x, Height(x, z), z), new(x * 0.2f, z * 0.2f));
        });
    }

    /// <summary>Firs in groups behind the house and on the banks.</summary>
    private static Form Forest()
    {
        const int tries = 620;
        var forest = new Form();
        for (var at = 0; at < tries; at++)
        {
            float Random(int part) => Uneven.At(at, part, 0, 12);
            var x = (Random(1) - 0.5f) * 230;
            var z = 12 - 150 * MathF.Pow(Random(2), 1.35f);
            // None is on the water, before the house, or where the wood has a gap; and few are right behind the roof, so that the sky is free there.
            if (Height(x, z) < 0.12f || MathF.Abs(x) < 15.5f && z > -16 || Uneven.Soft(new(x * 0.045f, 2, z * 0.045f), 9) < -0.08f + 0.35f * Smooth(60, 0, MathF.Abs(x)) || Random(3) > 0.62f) continue;
            forest.Add(Fir(4 + 6.5f * Random(4), at), At(x, Height(x, z) - 0.1f, z, turn: Random(5)));
        }
        return forest;
    }

    private static Form Fir(float height, int seed)
    {
        const int tiers = 6, tips = 6;
        var fir = new Form().Turned("Trunk", 6, [new(0.022f * height, 0), new(0.012f * height, 0.4f * height)]);
        var slim = 0.17f + 0.06f * Uneven.At(seed, 0, 0, 13);
        for (var tier = 0; tier < tiers; tier++)
        {
            var share = tier / (float)tiers;
            var (low, radius, tall) = ((0.1f + 0.78f * share) * height, slim * MathF.Pow(1 - share, 0.85f) * height, 0.24f * (1 - share * 0.4f) * height);
            fir.Add(new Form().Net("Needles", 3, tips * 2 + 1, (row, column) =>
            {
                var corner = column % (tips * 2);
                var isTip = corner % 2 == 0;
                var far = radius * (isTip ? 0.9f + 0.25f * Uneven.At(seed, tier, corner, 14) : 0.62f);
                return row switch { 0 => new(new(0, low + tall * 0.12f, 0), Vector2.Zero), 1 => new(Round(corner / (tips * 2f) + tier * 0.13f, far, low - (isTip ? 0.028f * height : 0)), Vector2.Zero), _ => new(new(0, low + tall, 0), Vector2.Zero) };
            }, isFlat: true), Matrix4x4.Identity);
        }
        return fir;
    }

    /// <summary>High grass where the land goes into the lake, to both sides of the house.</summary>
    private static Form Reeds()
    {
        var reeds = new Form();
        for (var at = 0; at < 520; at++)
        {
            float Random(int part) => Uneven.At(at, part, 0, 15);
            var x = (at % 2 == 0 ? -1 : 1) * (13.2f + 13 * MathF.Pow(Random(1), 1.4f));
            // On the shore, found from the lake inward.
            var z = 30f;
            while (z > 2 && Height(x, z) < -0.35f + 0.5f * Random(2)) z -= 0.2f;
            if (Uneven.Soft(new(x * 0.6f, 0, 4), 16) < -0.15f) continue;
            reeds.Add(Blade("Reed", 0.8f + 0.9f * Random(3), 0.03f, 0.25f + 0.5f * Random(4), 1.52f), At(x, -0.1f, z, turn: Random(5)));
            if (at % 5 == 0) reeds.Add(new Form().Turned("Cattail", 8, [new(0.004f, 0), new(0.005f, 1.2f), new(0.022f, 1.22f), new(0.022f, 1.42f), new(0.004f, 1.44f), new(0, 1.55f)]), At(x + 0.1f, -0.1f, z, lean: 0.01f * (Random(6) - 0.5f)));
        }
        return reeds;
    }
}
