// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;

namespace Fluxion.SampleMaker.Showcase;

/// <summary>The small things on the stands of the shader showcase. Most are painted from the <see cref="Palette"/>; those whose shader asks where on
/// them it is have places from nought to one, or whole times so much, round them and up them.</summary>
internal static class Models
{
    /// <summary>The surface whose colours are the palette's.</summary>
    private const string Painted = "Painted";

    public static IEnumerable<(string File, byte[] Bytes)> All() => new (string, Func<Form>)[]
    {
        ("Hall/Plinth", Plinth), ("Shared/Disc", () => Disc(2, 64)),
        ("Masks/Hut", Hut), ("Masks/Column", Column), ("Masks/Egg", Egg), ("Masks/Crystals", Crystals), ("Masks/Vase", Vase),
        ("Patterns/Stool", Stool), ("Patterns/Brazier", Brazier), ("Patterns/Flame", Flame),
        ("Projections/Rock", Rock), ("Projections/Basin", Basin), ("Projections/Roof", Roof),
        ("Corners/Cloth", Cloth), ("Corners/Meadow", Meadow), ("Corners/Sea", Sea), ("Corners/Boat", Boat), ("Corners/Bar", Bar),
        ("Light/Mushrooms", Mushrooms), ("Light/Knot", Knot), ("Light/Frame", Frame),
        ("Passes/Inkwell", Inkwell), ("Passes/Duck", Duck), ("Passes/Television", Television), ("Passes/Lighthouse", Lighthouse),
    }.Select(model => (model.Item1 + ".glb", model.Item2().ToGlb(Path.GetFileName(model.Item1))));

    private static Form In(this Form form, Paint paint) => form.Pictured((_, _) => Palette.PlaceOf(paint));
    private static Form Box(Paint paint, float width, float height, float depth, float round = 0.008f) => new Form().Box(Painted, new(width, height, depth), round).In(paint);
    private static Form Turned(Paint paint, int around, params Vector2[] outline) => new Form().Turned(Painted, around, outline).In(paint);
    private static Form Ball(Paint paint, float radius) => new Form().Lump(Painted, 8, _ => radius, _ => Vector2.Zero).In(paint);
    private static Form Rod(Paint paint, float radius, params Vector3[] through) => new Form().Tube(Painted, 10, _ => radius, through).In(paint);

    /// <summary>Moved, and leaning, rolled and turned by shares of a turn, as large as said.</summary>
    internal static Matrix4x4 At(float x, float y, float z, float turn = 0, float lean = 0, float roll = 0, float size = 1) =>
        Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationZ(roll * MathF.Tau) * Matrix4x4.CreateRotationX(lean * MathF.Tau) * Matrix4x4.CreateRotationY(turn * MathF.Tau)
        * Matrix4x4.CreateTranslation(x, y, z);

    /// <summary>A bend through all of these points, with so many more between each two.</summary>
    internal static Vector2[] Bent(int between, params Vector2[] through)
    {
        var bend = new List<Vector2>();
        for (var at = 0; at + 1 < through.Length; at++)
            for (var step = 0; step < between; step++)
                bend.Add(new Vector2(
                    Bend(through[Math.Max(at - 1, 0)].X, through[at].X, through[at + 1].X, through[Math.Min(at + 2, through.Length - 1)].X, (float)step / between),
                    Bend(through[Math.Max(at - 1, 0)].Y, through[at].Y, through[at + 1].Y, through[Math.Min(at + 2, through.Length - 1)].Y, (float)step / between)));
        bend.Add(through[^1]);
        return [.. bend];
    }

    internal static float Bend(float before, float from, float to, float after, float share) =>
        0.5f * (2 * from + (to - before) * share + (2 * before - 5 * from + 4 * to - after) * share * share + (3 * from - before - 3 * to + after) * share * share * share);

    // The hall.

    /// <summary>What a stand's thing is on: its top is at nought, and a ring of light goes round its foot.</summary>
    private static Form Plinth()
    {
        const float height = 0.3f, radius = 0.86f, foot = 0.06f, edge = 0.012f;
        return new Form()
            .Turned("Ring", 72, [new(radius - 0.05f, -height), new(radius - 0.05f, foot - height)])
            .Turned("Stone", 72, [new(radius - 0.06f, foot - height), new(radius - edge, foot - height), new(radius, foot + edge - height), new(radius, -edge), new(radius - edge, 0),
                new(radius - 3 * edge, 0), new(0, 0)]);
    }

    /// <summary>A flat round piece a metre across, its picture seen from above.</summary>
    private static Form Disc(int rings, int around) =>
        Rings("Disc", rings, around, 0.5f).Pictured((place, _) => new(place.X + 0.5f, place.Z + 0.5f));

    /// <param name="isMoved">Whether a shader moves its corners, so that they are to be kept.</param>
    private static Form Rings(string surface, int rings, int around, float radius, bool isMoved = false) => new Form().Net(surface, rings + 1, around + 1, (row, column) =>
    {
        var (sine, cosine) = MathF.SinCos(MathF.Tau * column / around);
        var far = radius * (1 - (float)row / rings);
        var high = isMoved && row > 0 && row < rings ? Kept(row, column % around) * far / radius : 0;
        return new(new(far * sine, high, far * cosine), new((float)column / around, 0));
    });

    // Masks.

    /// <summary>A hut of logs among firs on a small hill. Its window is a surface of its own, which shines.</summary>
    private static Form Hut()
    {
        const float log = 0.046f, width = 0.34f, depth = 0.28f, ground = 0.085f;
        var whole = Turned(Paint.Earth, 40, new(0.64f, 0), new(0.625f, 0.02f), new(0.5f, 0.055f), new(0.3f, 0.08f), new(0.12f, ground), new(0, ground));
        for (var layer = 0; layer < 5; layer++)
        {
            var up = ground + log * (layer + 0.5f);
            foreach (var side in (float[])[-0.5f, 0.5f])
            {
                whole.Add(Box(Paint.Wood, width + 0.07f, log, log, 0.02f), -0.08f, up, side * depth);
                whole.Add(Box(Paint.LightWood, log, log, depth + 0.07f, 0.02f), side * width - 0.08f, up + log / 2 * (layer < 4 ? 1 : 0), 0);
            }
        }
        const float eaves = ground + log * 5;
        whole.Add(new Form().Slab(Painted, depth - 0.02f, 0.004f, new(-width / 2, 0), new(width / 2, 0), new(0, 0.15f)).In(Paint.Wood), -0.08f, eaves, -depth / 2 + 0.01f);
        foreach (var side in (int[])[-1, 1])
            whole.Add(Box(Paint.DarkWood, 0.27f, 0.022f, depth + 0.13f), At(side * 0.105f - 0.08f, eaves + 0.075f, 0, roll: -side * 0.115f));
        whole.Add(Box(Paint.Stone, 0.06f, 0.16f, 0.06f), 0.02f, eaves + 0.15f, -0.05f).Add(Box(Paint.DarkStone, 0.074f, 0.02f, 0.074f), 0.02f, eaves + 0.235f, -0.05f);
        whole.Add(Box(Paint.DarkWood, 0.085f, 0.17f, 0.02f), -0.15f, ground + 0.085f, depth / 2 + 0.018f).Add(Ball(Paint.Brass, 0.007f), -0.122f, ground + 0.085f, depth / 2 + 0.032f);
        whole.Add(Box(Paint.DarkWood, 0.105f, 0.095f, 0.016f), 0, ground + 0.135f, depth / 2 + 0.018f);
        foreach (var (x, y) in (ReadOnlySpan<(float, float)>)[(-0.022f, 0.02f), (0.022f, 0.02f), (-0.022f, -0.02f), (0.022f, -0.02f)])
            whole.Add(new Form().Box("Window", new(0.037f, 0.032f, 0.01f), 0.002f), x, ground + 0.135f + y, depth / 2 + 0.024f);
        whole.Add(Fir(0.62f), 0.33f, 0.05f, -0.1f, 0.2f).Add(Fir(0.4f), 0.43f, 0.04f, 0.17f, 1.1f).Add(Fir(0.5f), -0.42f, 0.045f, -0.16f, 2);
        foreach (var post in (ReadOnlySpan<Vector2>)[new(-0.5f, 0.1f), new(-0.42f, 0.22f), new(-0.31f, 0.31f)])
            whole.Add(Box(Paint.DarkWood, 0.022f, 0.12f, 0.022f, 0.004f), post.X, 0.085f, post.Y, -0.9f);
        whole.Add(Rod(Paint.Wood, 0.008f, new(-0.52f, 0.115f, 0.075f), new(-0.42f, 0.117f, 0.22f), new(-0.29f, 0.115f, 0.325f)), Matrix4x4.Identity);
        return whole.Add(Stone(0.05f, 3), 0.16f, 0.075f, 0.3f).Add(Stone(0.035f, 5), 0.22f, 0.065f, 0.35f);
    }

    private static Form Stone(float radius, int seed, Paint paint = Paint.Stone) =>
        new Form().Lump(Painted, 5, way => radius * (1 + 0.3f * Uneven.Soft(way * 1.6f, seed)), _ => Vector2.Zero, isFlat: true).In(paint);

    /// <summary>A fir of four tiers whose branches hang down at their tips.</summary>
    private static Form Fir(float height)
    {
        const int tiers = 4, tips = 9;
        var fir = Turned(Paint.Bark, 8, new(0.045f * height, 0), new(0.035f * height, 0.25f * height));
        for (var tier = 0; tier < tiers; tier++)
        {
            var (low, radius, tall) = (0.16f + 0.185f * tier, 0.27f - 0.052f * tier, 0.34f - 0.02f * tier);
            var turned = tier * 0.37f;
            // From below its middle out to the tips, and up to its top.
            fir.Add(new Form().Net(Painted, 4, tips * 2 + 1, (row, column) =>
            {
                var (sine, cosine) = MathF.SinCos(MathF.Tau * column / (tips * 2) + turned);
                var isTip = column % 2 == 0;
                var (far, high) = row switch { 0 => (0f, 0.05f), 1 => (isTip ? radius : radius * 0.72f, isTip ? -0.035f : 0), 2 => (radius * 0.45f, tall * 0.42f), _ => (0f, tall) };
                return new(new Vector3(sine * far, low + high, cosine * far) * height, Vector2.Zero);
            }, isFlat: true).In(tier % 2 == 0 ? Paint.Fir : Paint.LightFir), Matrix4x4.Identity);
        }
        return fir;
    }

    /// <summary>A broken column. Its picture goes round it three times, and as wide up it.</summary>
    private static Form Column()
    {
        const int flutes = 16, steps = 6, around = flutes * steps, rows = 48;
        const float radius = 0.2f, foot = 0.17f, height = 1.12f, times = 4;
        static Vector3 Side(int column, float share)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * column / around);
            var within = MathF.Abs((column % steps) / (float)steps * 2 - 1);
            var far = radius - 0.022f * share - 0.016f * (1 - within * within) * Pictures.Smooth(0, 0.04f, share);
            // Where it broke off it slants and is rough.
            var broken = height + sine * 0.1f - cosine * 0.06f + 0.035f * Uneven.Soft(new(sine * 5, cosine * 5, 1), 4);
            return new(sine * far, foot + (broken - foot) * share, cosine * far);
        }
        var side = new Form()
            .Turned("Column", 64, [new(0.33f, 0), new(0.33f, 0.052f), new(0.325f, 0.057f), new(0.29f, 0.06f), new(0.3f, 0.08f), new(0.3f, 0.105f), new(0.285f, 0.125f), new(0.245f, 0.13f),
                new(0.235f, 0.145f), new(0.215f, foot), new(0, foot)])
            .Net("Column", rows + 1, around + 1, (row, column) => new(Side(column, (float)row / rows), new((float)column / around, 0)))
            .Pictured((place, at) => new(at.X * times, (new Vector2(place.X, place.Z).Length() - place.Y) * times / (MathF.Tau * radius)));
        // What broke is rough, and its picture is laid on it from above.
        const int rings = 7;
        var top = new Form().Net("Column", rings + 1, around / 2 + 1, (row, column) =>
        {
            var (edge, share) = (Side(column * 2, 1), 1 - (float)row / rings);
            var rough = row == 0 ? 0 : 0.05f * Uneven.Blocks(edge * share * 14, 3) * MathF.Sqrt(share) + 0.012f;
            return new(new(edge.X * share, height + (edge.Y - height) * share + rough, edge.Z * share), Vector2.Zero);
        }, isFlat: true).Pictured((place, _) => new Vector2(place.X, place.Z) * times / (MathF.Tau * radius));
        return side.Add(top, Matrix4x4.Identity);
    }

    private static Form Egg()
    {
        const int steps = 40;
        var outline = Enumerable.Range(0, steps + 1).Select(step =>
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * step / steps);
            return new Vector2(0.36f * sine * (1 + 0.13f * cosine), 0.6f - 0.5f * cosine);
        });
        return new Form().Turned("Egg", 64, [.. outline])
            .Add(Turned(Paint.Brass, 48, Bent(6, new(0.24f, 0), new(0.235f, 0.03f), new(0.16f, 0.06f), new(0.15f, 0.09f), new(0.2f, 0.14f), new(0.225f, 0.2f), new(0.215f, 0.21f))), Matrix4x4.Identity);
    }

    /// <summary>A bunch of crystals that grow out of one place, cut flat.</summary>
    private static Form Crystals()
    {
        var bunch = new Form();
        ReadOnlySpan<(float Turn, float Lean, float Long, float Thick)> each =
            [(0, 0, 0.62f, 0.085f), (0.05f, 0.075f, 0.44f, 0.06f), (0.28f, 0.085f, 0.4f, 0.055f), (0.5f, 0.07f, 0.47f, 0.06f), (0.73f, 0.09f, 0.38f, 0.055f), (0.9f, 0.13f, 0.27f, 0.045f), (0.4f, 0.14f, 0.25f, 0.045f)];
        foreach (var (turn, lean, tall, thick) in each)
            bunch.Add(new Form().Turned("Crystals", 6, [new(0, 0), new(thick * 0.6f, 0), new(thick, tall * 0.72f), new(0, tall)], isFlat: true), At(0, 0, 0, turn, lean));
        return bunch;
    }

    /// <summary>A vase with two handles. Its picture goes round it twice.</summary>
    private static Form Vase()
    {
        const float height = 1.02f;
        var outline = Bent(7, new(0.15f, 0), new(0.155f, 0.02f), new(0.09f, 0.06f), new(0.13f, 0.14f), new(0.27f, 0.36f), new(0.305f, 0.56f), new(0.22f, 0.74f), new(0.1f, 0.83f), new(0.088f, 0.92f),
            new(0.15f, height));
        var inside = Bent(4, new(0.139f, height + 0.004f), new(0.076f, 0.92f), new(0.083f, 0.82f), new(0, 0.72f));
        var vase = new Form().Turned("Vase", 64, [.. outline, new(0.1535f, height + 0.006f), new(0.15f, height + 0.012f), new(0.143f, height + 0.011f), .. inside]);
        foreach (var side in (int[])[-1, 1])
            vase.Tube("Vase", 12, _ => 0.02f, [.. Bent(5, new(0.09f, 0.88f), new(0.2f, 0.93f), new(0.29f, 0.86f), new(0.29f, 0.76f), new(0.22f, 0.67f)).Select(at => new Vector3(at.X * side, at.Y, 0))]);
        return vase.Pictured((place, _) => new(MathF.Atan2(place.X, place.Z) / MathF.Tau * 2, -place.Y));
    }

    // Patterns.

    /// <summary>A stool of glazed clay. The picture of its side is on it once, from nought to one.</summary>
    private static Form Stool()
    {
        const float low = 0.07f, tall = 0.62f;
        static float Radius(float share) => 0.35f + 0.075f * MathF.Sin(MathF.PI * share);
        var side = new Form().Net("Tiles", 25, 97, (row, column) =>
        {
            var share = row / 24f;
            var (sine, cosine) = MathF.SinCos(MathF.Tau * column / 96);
            return new(new(sine * Radius(share), low + tall * share, cosine * Radius(share)), new(column / 96f, 1 - share));
        });
        return side
            .Add(Turned(Paint.Navy, 64, new(0.35f, 0), new(0.37f, 0.012f), new(0.37f, 0.058f), new(0.35f, low)), Matrix4x4.Identity)
            .Add(Turned(Paint.Navy, 64, new(0.35f, low + tall), new(0.372f, low + tall + 0.012f), new(0.365f, low + tall + 0.045f), new(0.33f, low + tall + 0.062f), new(0, low + tall + 0.07f)), Matrix4x4.Identity);
    }

    private static Form Brazier()
    {
        var whole = new Form().Turned("Iron", 48, Bent(6, new(0, 0.27f), new(0.2f, 0.29f), new(0.33f, 0.38f), new(0.36f, 0.47f), new(0.375f, 0.475f), new(0.355f, 0.482f), new(0.31f, 0.39f), new(0.18f, 0.33f), new(0, 0.32f)));
        for (var leg = 0; leg < 3; leg++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * (leg / 3f + 0.08f));
            whole.Tube("Iron", 10, _ => 0.017f, [.. Bent(5, new(0.3f, 0.37f), new(0.27f, 0.2f), new(0.31f, 0.06f), new(0.38f, 0.012f)).Select(at => new Vector3(at.X * sine, at.Y, at.X * cosine))]);
        }
        for (var coal = 0; coal < 26; coal++)
        {
            var (far, turn) = (0.25f * MathF.Sqrt((coal + 0.5f) / 26), coal * 2.4f);
            var lump = new Form().Lump("Coals", 3, way => 0.055f * (1 + 0.35f * Uneven.Soft(way * 2, coal)), way => new(way.X * 0.5f, way.Y * 0.5f), isFlat: true);
            whole.Add(lump, far * MathF.Sin(turn), 0.4f - far * 0.12f, far * MathF.Cos(turn), coal);
        }
        return whole;
    }

    /// <summary>The body in which the fire burns, as a drop hangs, standing on its thick end.</summary>
    private static Form Flame() => new Form().Net("Flame", 33, 41, (row, column) =>
    {
        var share = row / 32f;
        var (sine, cosine) = MathF.SinCos(MathF.Tau * column / 40);
        var far = 0.3f * MathF.Pow(MathF.Max(0, MathF.Sin(MathF.PI * MathF.Pow(share, 0.62f))), 0.85f) * (1 - share * 0.35f);
        return new(new(sine * far, share, cosine * far), new(column / 40f, 1 - share));
    });

    // Projections.

    /// <summary>A rough rock, flat below. Its picture is wrapped round it as round a globe, and so it is drawn together at its poles, of which one looks to the front.</summary>
    private static Form Rock()
    {
        const float flatBelow = 0.24f;
        var tilted = Matrix4x4.CreateRotationX(52 * MathF.PI / 180);
        return new Form().Net("Rock", 41, 65, (row, column) =>
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * row / 40);
            var (across, into) = MathF.SinCos(MathF.Tau * column / 64);
            var way = new Vector3(sine * across, -cosine, sine * into);
            var far = 0.3f * (1 + 0.26f * Uneven.Soft(way * 1.4f + new Vector3(11), 5) + 0.07f * Uneven.Blocks(way * 2.1f + new Vector3(3), 9) + 0.05f * Uneven.Soft(way * 7, 3));
            var place = Vector3.Transform(way * new Vector3(1, 1.25f, 0.95f) * far, tilted);
            return new(place with { Y = MathF.Max(place.Y + flatBelow, 0) }, new(column / 64f * 3, 1.5f - row / 40f * 1.5f));
        });
    }

    /// <summary>A round basin with three stones where the picture of the flow has them. The water is not in it.</summary>
    private static Form Basin()
    {
        const float across = 1.24f, water = 0.238f;
        var whole = new Form().Turned("Basin", 72, Bent(5, new(0.6f, 0), new(0.66f, 0.03f), new(0.68f, 0.14f), new(0.695f, 0.245f), new(0.68f, 0.265f), new(0.645f, 0.265f), new(0.625f, 0.24f), new(0.6f, 0.1f), new(0.4f, 0.06f), new(0, 0.055f)));
        foreach (var (seed, stone) in Pictures.StonesInTheStream.Index())
            whole.Add(new Form().Lump("Stones", 10, way => stone.Z * across * (1 + 0.16f * Uneven.Soft(way * 1.7f, seed) + 0.05f * Uneven.Soft(way * 5, seed)), way => new(way.X, way.Y)),
                (stone.X - 0.5f) * across, water - stone.Z * 0.25f, (stone.Y - 0.5f) * across);
        return whole;
    }

    /// <summary>What a small house has below its walls and above them. The walls are a box.</summary>
    private static Form Roof()
    {
        const float wide = 0.56f, top = 1.1f;
        var whole = Box(Paint.DarkStone, wide + 0.09f, 0.05f, wide + 0.09f);
        whole = new Form().Add(whole, 0, 0.025f, 0).Add(Box(Paint.Stone, wide + 0.05f, 0.03f, wide + 0.05f), 0, top + 0.01f, 0).Add(Box(Paint.DarkStone, wide - 0.03f, 0.03f, wide - 0.03f), 0, top + 0.022f, 0);
        whole.Add(Box(Paint.DarkStone, 0.15f, 0.12f, 0.17f), -0.13f, top + 0.09f, -0.1f).Add(Box(Paint.Stone, 0.17f, 0.014f, 0.19f, 0.004f), -0.13f, top + 0.155f, -0.1f);
        whole.Add(Turned(Paint.Bark, 20, new(0.075f, 0), new(0.078f, 0.14f), new(0.09f, 0.142f), new(0, 0.2f)), 0.13f, top + 0.09f, 0.06f);
        foreach (var (x, z) in (ReadOnlySpan<(float, float)>)[(-0.05f, -0.05f), (0.05f, -0.05f), (-0.05f, 0.05f), (0.05f, 0.05f)])
            whole.Add(Box(Paint.DarkWood, 0.012f, 0.08f, 0.012f, 0.002f), 0.13f + x, top + 0.06f, 0.06f + z);
        return whole.Add(Rod(Paint.Stone, 0.005f, new(-0.19f, top, 0.16f), new(-0.19f, top + 0.26f, 0.16f)), Matrix4x4.Identity)
            .Add(Rod(Paint.Stone, 0.004f, new(-0.24f, top + 0.22f, 0.16f), new(-0.14f, top + 0.22f, 0.16f)), Matrix4x4.Identity);
    }

    // Moved corners.

    /// <summary>How far off the corner of a flat net is. What is flat the engine draws with fewer corners, for nobody sees the difference, and then a
    /// shader has none left to move. So each corner of the cloth and the sea is off by some of this, which their shaders take out again.</summary>
    private static float Kept(int row, int column) => 0.02f * (2 * Uneven.At(row, column, 0, 1) - 1);

    /// <summary>A cloth that hangs from its left side, flat, of so many pieces that it can bend.</summary>
    private static Form Cloth() => new Form().Net("Cloth", 33, 49, (row, column) =>
        new(new(column / 48f * 0.9f, (row / 32f - 1) * 0.6f, Kept(row, column)), new(column / 48f, 1 - row / 32f)));

    /// <summary>Blades of grass. Across its picture is a number of each blade's own, and up it how far up the blade a corner is.</summary>
    private static Form Meadow()
    {
        const int blades = 2600, pieces = 4;
        const float radius = 0.74f;
        var meadow = new Form();
        for (var blade = 0; blade < blades; blade++)
        {
            float Any(int which) => Uneven.At(blade, which, 0, 5);
            // As many near the edge as near the middle, and none twice in one place.
            var (far, turn) = (radius * MathF.Sqrt((blade + Any(0)) / blades), blade * 2.39996f);
            var foot = new Vector3(far * MathF.Sin(turn), 0, far * MathF.Cos(turn));
            var (tall, wide) = ((0.13f + 0.12f * Any(1)) * (1 - 0.35f * Pictures.Smooth(0.6f, 1, far / radius)), 0.0065f + 0.004f * Any(2));
            var (sine, cosine) = MathF.SinCos(MathF.Tau * Any(3));
            var (across, over) = (new Vector3(cosine, 0, -sine), new Vector3(sine, 0, cosine) * tall * (0.1f + 0.45f * Any(4)));
            meadow.Net("Blades", pieces + 1, 2, (row, column) =>
            {
                var up = (float)row / pieces;
                return new(foot + across * ((column * 2 - 1) * wide * (1 - up * up)) + over * (up * up) + new Vector3(0, tall * up, 0), new(Any(5), 1 - up));
            });
        }
        return meadow;
    }

    /// <summary>A round piece cut out of the sea: its top, of pieces small enough for waves, and its side down to the ground. How deep each place is, from
    /// nought to one, is what its picture has down it.</summary>
    private static Form Sea()
    {
        const float radius = 0.72f, deep = 0.34f;
        return Rings("Sea", 44, 96, radius, isMoved: true).Pictured((_, at) => new(at.X, 0))
            .Add(new Form().Net("Sea", 9, 97, (row, column) =>
            {
                var (sine, cosine) = MathF.SinCos(MathF.Tau * column / 96);
                return new(new(radius * sine, deep * (row / 8f - 1), radius * cosine), new(column / 96f, 1 - row / 8f));
            }), Matrix4x4.Identity);
    }

    private static Form Boat()
    {
        const float length = 0.3f, wide = 0.055f;
        // Its ribs from the stern to the bow, each from one side of the deck under the keel to the other.
        static Vector3 Hull(float along, float around, float size)
        {
            var width = wide * MathF.Pow(MathF.Max(0, MathF.Sin(MathF.PI * (0.22f + 0.78f * along))), 0.7f) * size;
            var (sine, cosine) = MathF.SinCos(MathF.PI * (around - 0.5f));
            var deck = 0.035f + 0.028f * along * along;
            return new(width * sine, deck - 0.06f * MathF.Pow(MathF.Max(0, cosine), 0.6f) * MathF.Pow(MathF.Sin(MathF.PI * (0.12f + 0.86f * along)), 0.5f) * size, length * (0.5f - along));
        }
        var boat = new Form().Net(Painted, 21, 17, (row, column) => new(Hull(1 - row / 20f, column / 16f, 1), Vector2.Zero)).In(Paint.Red);
        boat.Add(new Form().Net(Painted, 21, 3, (row, column) => new(Hull(row / 20f, column / 2f, column == 1 ? 0.0001f : 0.99f) - new Vector3(0, 0.008f, 0), Vector2.Zero)).In(Paint.LightWood), Matrix4x4.Identity);
        foreach (var side in (float[])[0, 1])
            boat.Add(Rod(Paint.Cream, 0.005f, [.. Enumerable.Range(0, 12).Select(step => Hull(step / 11f, side, 1))]), Matrix4x4.Identity);
        boat.Add(Box(Paint.Cream, 0.05f, 0.035f, 0.07f), 0, 0.05f, 0.06f).Add(Rod(Paint.Wood, 0.0055f, new(0, 0.02f, -0.02f), new(0, 0.33f, -0.02f)), Matrix4x4.Identity);
        // Two sails that the wind fills, each seen from both sides.
        void Sail(Paint paint, float foot, float top, float from, float to)
        {
            const int pieces = 8;
            Form.Spot At(int row, int column)
            {
                var (up, along) = ((float)row / pieces, (float)column / pieces);
                var back = float.Lerp(to, from, up);
                return new(new(0.045f * MathF.Sin(MathF.PI * along) * (1 - up) + 0.004f, foot + (top - foot) * up, from + (back - from) * along), Vector2.Zero);
            }
            boat.Add(new Form().Net(Painted, pieces + 1, pieces + 1, At).Net(Painted, pieces + 1, pieces + 1, (row, column) => At(row, pieces - column)).In(paint), Matrix4x4.Identity);
        }
        Sail(Paint.White, 0.085f, 0.32f, -0.012f, 0.14f);
        Sail(Paint.Gold, 0.075f, 0.29f, -0.03f, -0.15f);
        return boat;
    }

    /// <summary>A stack of square plates, the lowest first. Across its picture is every second plate, and down it how high the plate lies.</summary>
    private static Form Bar()
    {
        const float wide = 0.44f, tall = 1;
        const int plates = 22;
        var stack = new Form();
        for (var plate = 0; plate < plates; plate++)
        {
            var picture = new Vector2(plate % 2, 1 - (plate + 0.5f) / plates);
            stack.Add(new Form().Box("Bar", new(wide, tall / plates, wide), 0.006f).Pictured((_, _) => picture), 0, (1 - picture.Y) * tall, 0);
        }
        return stack;
    }

    // Light of its own.

    private static Form Mushrooms()
    {
        var whole = Turned(Paint.LightFir, 40, new(0.5f, 0), new(0.485f, 0.018f), new(0.38f, 0.045f), new(0.2f, 0.065f), new(0, 0.07f));
        whole.Add(Mushroom(Paint.Red, 0.78f, 1), -0.1f, 0.05f, -0.04f).Add(Mushroom(Paint.Orange, 0.46f, 2), 0.24f, 0.045f, 0.1f, 1).Add(Mushroom(Paint.Red, 0.3f, 3), 0.02f, 0.05f, 0.28f, 2);
        for (var tuft = 0; tuft < 16; tuft++)
        {
            var (far, turn) = (0.2f + 0.26f * Uneven.At(tuft, 1, 0, 2), tuft * 2.4f);
            var foot = new Vector3(far * MathF.Sin(turn), 0.075f - far * 0.12f, far * MathF.Cos(turn));
            for (var blade = 0; blade < 4; blade++)
            {
                var (sine, cosine) = MathF.SinCos(blade * 1.7f + tuft);
                var tall = 0.05f + 0.05f * Uneven.At(tuft, blade, 1, 2);
                whole.Add(new Form().Tube(Painted, 5, share => 0.007f * (1 - share), foot, foot + new Vector3(sine * 0.012f, tall * 0.6f, cosine * 0.012f), foot + new Vector3(sine * 0.04f, tall, cosine * 0.04f)).In(Paint.Leaf), Matrix4x4.Identity);
            }
        }
        return whole;
    }

    private static Form Mushroom(Paint paint, float height, int seed)
    {
        var (wide, cap) = (0.42f * height, 0.62f * height);
        var outline = Bent(6, new(wide, 0), new(wide * 0.99f, 0.05f * height), new(wide * 0.8f, 0.2f * height), new(wide * 0.45f, 0.32f * height), new(0, 0.37f * height));
        var whole = Turned(Paint.Cream, 28, Bent(5, new(0.1f * height, 0), new(0.115f * height, 0.05f * height), new(0.075f * height, 0.3f * height), new(0.07f * height, cap)))
            .Add(Turned(Paint.Cream, 36, new(0.05f * height, cap + 0.05f * height), new(wide * 0.9f, cap - 0.01f * height), new(wide, cap)), Matrix4x4.Identity)
            .Add(Turned(paint, 40, outline), 0, cap, 0)
            .Add(Turned(Paint.White, 28, new(0.075f * height, 0.42f * height), new(0.15f * height, 0.4f * height), new(0.152f * height, 0.41f * height), new(0.075f * height, 0.47f * height)), Matrix4x4.Identity);
        for (var dot = 0; dot < 13; dot++)
        {
            var (share, turn) = (MathF.Sqrt((dot + 0.4f) / 13) * 0.92f, dot * 2.4f + seed);
            var at = outline[(int)((outline.Length - 1) * (1 - share))];
            var size = (0.034f + 0.02f * Uneven.At(dot, seed, 0, 3)) * height * 1.35f;
            whole.Add(new Form().Lump(Painted, 5, _ => size, _ => Vector2.Zero).In(Paint.White), Matrix4x4.CreateScale(1, 0.4f, 1) * Matrix4x4.CreateRotationX(share * 1.1f) * Matrix4x4.CreateRotationY(turn)
                * Matrix4x4.CreateTranslation(at.X * MathF.Sin(turn), cap + at.Y, at.X * MathF.Cos(turn)));
        }
        return whole;
    }

    /// <summary>A rope tied into a knot without ends.</summary>
    private static Form Knot()
    {
        static Vector3 Middle(float turn)
        {
            var (sine, cosine) = MathF.SinCos(turn * 3);
            var far = 0.27f + 0.115f * cosine;
            return new(far * MathF.Cos(turn * 2), far * MathF.Sin(turn * 2), 0.14f * sine);
        }
        return new Form().Net("Knot", 221, 29, (row, column) =>
        {
            const float beside = 0.01f;
            var turn = MathF.Tau * (row % 220) / 220;
            var (middle, ahead) = (Middle(turn), Vector3.Normalize(Middle(turn + beside) - Middle(turn - beside)));
            var side = Vector3.Normalize(Vector3.Cross(ahead, Middle(turn + beside) + Middle(turn - beside)));
            var (sine, cosine) = MathF.SinCos(-MathF.Tau * column / 28);
            return new(middle + new Vector3(0, 0.44f, 0) + (side * cosine + Vector3.Cross(ahead, side) * sine) * 0.075f, new(column / 28f, row / 220f * 12));
        });
    }

    /// <summary>What a pane of glass stands in, 0.8 by 0.8 metres of it to be seen.</summary>
    private static Form Frame()
    {
        const float inside = 0.4f, thick = 0.05f, low = 0.12f;
        var whole = new Form();
        foreach (var side in (int[])[-1, 1])
            whole.Add(Box(Paint.DarkWood, thick, inside * 2 + thick * 2, 0.06f), side * (inside + thick / 2), low + inside, 0)
                .Add(Box(Paint.DarkWood, 0.07f, 0.04f, 0.34f), side * (inside + thick / 2), 0.02f, 0).Add(Box(Paint.DarkWood, thick, low, 0.07f), side * (inside + thick / 2), low / 2, 0)
                .Add(Box(Paint.DarkWood, inside * 2, thick, 0.06f), 0, low + inside + side * (inside + thick / 2), 0);
        return whole;
    }

    // Passes over the picture.

    private static Form Inkwell()
    {
        var whole = new Form().Add(Box(Paint.Paper, 0.62f, 0.012f, 0.46f, 0.003f), At(-0.06f, 0.008f, 0.06f, 0.03f)).Add(Box(Paint.Cream, 0.6f, 0.012f, 0.45f, 0.003f), At(-0.02f, 0.02f, 0.05f, -0.015f));
        for (var line = 0; line < 5; line++)
            whole.Add(Box(Paint.Ink, line == 4 ? 0.2f : 0.36f, 0.003f, 0.012f, 0.001f), At(line == 4 ? -0.18f : -0.1f, 0.0265f, -0.09f + line * 0.07f, -0.015f));
        whole.Add(Turned(Paint.Navy, 40, Bent(6, new(0, 0), new(0.15f, 0.005f), new(0.165f, 0.06f), new(0.155f, 0.17f), new(0.07f, 0.235f), new(0.06f, 0.29f), new(0.075f, 0.3f), new(0.07f, 0.315f), new(0.05f, 0.31f), new(0, 0.24f))), 0.24f, 0.012f, -0.08f);
        whole.Add(Turned(Paint.Brass, 40, new(0.064f, 0.245f), new(0.07f, 0.25f), new(0.07f, 0.272f), new(0.062f, 0.277f)), 0.24f, 0.012f, -0.08f);
        // A feather, its shaft leaning out of the ink.
        Vector3[] shaft = [.. Bent(8, new(0, 0.2f), new(0.05f, 0.45f), new(0.16f, 0.72f), new(0.34f, 0.95f)).Select(at => new Vector3(0.23f - at.X, at.Y, -0.08f))];
        whole.Add(new Form().Tube(Painted, 8, share => 0.011f * (1 - 0.7f * share), shaft).In(Paint.Cream), Matrix4x4.Identity);
        foreach (var side in (int[])[-1, 1])
            whole.Add(new Form().Net(Painted, shaft.Length - 6, 5, (row, column) =>
            {
                var (at, share) = (shaft[row + 6], row / (shaft.Length - 7f));
                var wide = (side < 0 ? 0.1f : 0.062f) * MathF.Pow(MathF.Sin(MathF.PI * (0.06f + 0.92f * MathF.Pow(share, 0.8f))), 0.7f) * (row % 6 == 5 ? 0.72f : 1);
                var (outward, along) = (column / 4f, Vector3.Normalize(shaft[Math.Min(row + 7, shaft.Length - 1)] - shaft[row + 5]));
                var across = Vector3.Normalize(Vector3.Cross(along, Vector3.UnitZ)) * side;
                return new(at + across * (wide * outward) + along * (0.05f * outward) + new Vector3(0, 0, 0.012f * MathF.Sin(outward * 2)), Vector2.Zero);
            }).In(side < 0 ? Paint.White : Paint.LightTeal), Matrix4x4.Identity);
        return whole;
    }

    /// <summary>A duck of dice on the water, as a small picture would have it.</summary>
    private static Form Duck()
    {
        const float side = 0.066f;
        string[] rows =
        [
            ".....yyy.....", "....yyyyy....", "....ykyyyoo..", "....yyyyyoo..", ".....yyyy....", "y....yyyy....", "yy.yyyyyyyy..", "yyyyygggyyyy.", "yyyygggyyyyy.", ".yyyyyyyyyy..", "..yyyyyyyy...", "ttTttttTtttTt",
        ];
        var duck = new Form();
        for (var row = 0; row < rows.Length; row++)
            for (var column = 0; column < rows[row].Length; column++)
            {
                var paint = rows[row][column] switch { 'y' => Paint.Gold, 'k' => Paint.Ink, 'o' => Paint.Orange, 'g' => Paint.Brass, 't' => Paint.Teal, 'T' => Paint.LightTeal, _ => Paint.White };
                if (paint == Paint.White) continue;
                var (isWater, isWing) = (row == rows.Length - 1, paint == Paint.Brass);
                var deep = isWater ? 6 : row is > 5 ? 4 : paint == Paint.Orange ? 2 : 3;
                duck.Add(Box(paint, side, side, side * deep + (isWing ? side : 0), 0.006f), (column - rows[0].Length / 2f + 0.5f) * side, (rows.Length - row - 0.5f) * side + 0.02f, 0);
            }
        return duck;
    }

    private static Form Television()
    {
        const float wide = 0.92f, high = 0.66f, deep = 0.46f, up = 0.24f;
        var middle = up + high / 2;
        var whole = new Form().Add(Box(Paint.Orange, wide, high, deep, 0.07f), 0, middle, 0).Add(Box(Paint.Cream, wide - 0.08f, high - 0.08f, 0.05f, 0.022f), 0, middle, deep / 2)
            .Add(Box(Paint.Ink, 0.6f, 0.5f, 0.03f, 0.014f), -0.1f, middle, deep / 2 + 0.018f);
        // The glass bulges, and its picture is on it from nought to one.
        whole.Net("Screen", 13, 17, (row, column) =>
        {
            var (x, y) = (column / 16f * 2 - 1, row / 12f * 2 - 1);
            return new(new(-0.1f + x * 0.275f * (1 - 0.035f * y * y), middle + y * 0.225f * (1 - 0.035f * x * x), deep / 2 + 0.036f + 0.03f * (1 - 0.5f * (x * x + y * y))), new(column / 16f, 1 - row / 12f));
        });
        foreach (var (y, radius) in (ReadOnlySpan<(float, float)>)[(0.17f, 0.052f), (0.02f, 0.052f)])
            whole.Add(Turned(Paint.DarkWood, 24, new(radius, 0), new(radius * 0.96f, 0.03f), new(radius * 0.86f, 0.036f), new(0, 0.036f)), At(0.31f, middle + y, deep / 2 + 0.024f, lean: 0.25f))
                .Add(Box(Paint.Cream, 0.01f, radius * 1.3f, 0.01f, 0.003f), At(0.31f, middle + y, deep / 2 + 0.062f, roll: y));
        for (var slit = 0; slit < 5; slit++) whole.Add(Box(Paint.DarkStone, 0.12f, 0.01f, 0.01f, 0.003f), 0.31f, middle - 0.11f - slit * 0.028f, deep / 2 + 0.025f);
        foreach (var (x, z) in (ReadOnlySpan<(int, int)>)[(-1, -1), (1, -1), (-1, 1), (1, 1)])
            whole.Add(new Form().Tube(Painted, 12, share => 0.014f + 0.012f * share, new(x * 0.4f, 0, z * 0.19f), new(x * 0.32f, up + 0.02f, z * 0.13f)).In(Paint.Wood), Matrix4x4.Identity);
        foreach (var lean in (float[])[-1, 1])
            whole.Add(Rod(Paint.Stone, 0.006f, new(lean * 0.02f, up + high, -0.05f), new(lean * 0.2f, up + high + 0.3f, -0.05f)), Matrix4x4.Identity).Add(Ball(Paint.Stone, 0.014f), lean * 0.2f, up + high + 0.3f, -0.05f);
        return whole.Add(Turned(Paint.DarkStone, 24, new(0.07f, 0), new(0.06f, 0.025f), new(0, 0.035f)), 0, up + high - 0.004f, -0.05f);
    }

    private static Form Lighthouse()
    {
        const float foot = 0.16f, tall = 0.72f;
        var whole = new Form();
        foreach (var (x, z, size, seed) in (ReadOnlySpan<(float, float, float, int)>)[(0, 0, 0.27f, 1), (0.22f, 0.12f, 0.15f, 2), (-0.23f, 0.08f, 0.16f, 3), (0.02f, 0.26f, 0.12f, 4), (-0.08f, -0.24f, 0.17f, 5), (0.26f, -0.12f, 0.12f, 6)])
            whole.Add(new Form().Lump(Painted, 7, way => size * (1 + 0.3f * Uneven.Soft(way * 1.6f, seed)) * (way.Y > 0 ? 0.75f : 1), _ => Vector2.Zero, isFlat: true).In(seed % 2 == 0 ? Paint.Stone : Paint.DarkStone), x, 0.02f, z);
        const int bands = 5;
        static float Radius(float share) => 0.125f - 0.045f * share;
        for (var band = 0; band < bands; band++)
        {
            var (from, to) = ((float)band / bands, (band + 1f) / bands);
            whole.Add(Turned(band % 2 == 0 ? Paint.White : Paint.Red, 32, new(Radius(from), foot + tall * from), new(Radius(to), foot + tall * to)), Matrix4x4.Identity);
        }
        const float top = foot + tall;
        whole.Add(Turned(Paint.DarkStone, 32, new(0.08f, 0), new(0.118f, 0.016f), new(0.12f, 0.03f), new(0, 0.032f)), 0, top, 0);
        for (var post = 0; post < 10; post++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * post / 10);
            whole.Add(Rod(Paint.Ink, 0.003f, new(sine * 0.11f, top + 0.03f, cosine * 0.11f), new(sine * 0.11f, top + 0.085f, cosine * 0.11f)), Matrix4x4.Identity);
        }
        whole.Turned("Lamp", 24, [new(0.052f, top + 0.03f), new(0.052f, top + 0.13f)]);
        return whole.Add(Turned(Paint.Red, 32, new(0.052f, 0), new(0.085f, 0.002f), new(0.075f, 0.02f), new(0.03f, 0.065f), new(0.008f, 0.075f), new(0.006f, 0.11f), new(0, 0.112f)), 0, top + 0.13f, 0)
            .Add(Box(Paint.DarkWood, 0.055f, 0.1f, 0.03f, 0.006f), 0, foot + 0.09f, 0.115f).Add(Box(Paint.Ink, 0.03f, 0.04f, 0.03f, 0.004f), 0, foot + 0.42f, 0.09f);
    }
}
