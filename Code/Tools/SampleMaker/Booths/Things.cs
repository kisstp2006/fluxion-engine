// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static Fluxion.SampleMaker.Showcase.Models;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What the sets are put together from, and what stands in more than one of them.</summary>
internal static class Things
{
    /// <summary>A box round the middle, its edges a little round.</summary>
    public static Form Block(string surface, float width, float height, float depth, float round = 0.008f) => new Form().Box(surface, new(width, height, depth), round);

    /// <summary>An egg round the middle, as far out as said along each axis.</summary>
    public static Form Egg(string surface, float x, float y, float z, int steps = 8) =>
        new Form().Lump(surface, steps, way => 1 / (way / new Vector3(x, y, z)).Length(), _ => Vector2.Zero);

    public static Form Rod(string surface, float radius, params Vector3[] through) => new Form().Tube(surface, 10, _ => radius, through);

    /// <summary>A ring round the y axis.</summary>
    public static Form Ring(string surface, float radius, float thick, int around = 48, int side = 8) =>
        new Form().Tube(surface, side, _ => thick, [.. Enumerable.Range(0, around + 1).Select(at => Round(at / (float)around, radius))]);

    /// <summary>A place on a circle round the y axis, by its share of the way round.</summary>
    public static Vector3 Round(float share, float radius, float height = 0) => new(radius * MathF.Sin(share * MathF.Tau), height, radius * MathF.Cos(share * MathF.Tau));

    /// <summary>A bend through all of these points, with so many more between each two.</summary>
    public static Vector3[] Curve(int between, params Vector3[] through)
    {
        var bend = new List<Vector3>();
        for (var at = 0; at + 1 < through.Length; at++)
            for (var step = 0; step < between; step++)
            {
                var (before, from, to, after, share) = (through[Math.Max(at - 1, 0)], through[at], through[at + 1], through[Math.Min(at + 2, through.Length - 1)], (float)step / between);
                bend.Add(new(Bend(before.X, from.X, to.X, after.X, share), Bend(before.Y, from.Y, to.Y, after.Y, share), Bend(before.Z, from.Z, to.Z, after.Z, share)));
            }
        bend.Add(through[^1]);
        return [.. bend];
    }

    /// <summary>A cloth, a leaf or the like: rows of places from below to above, each row from left to right as it is seen from the front.</summary>
    public static Form Sheet(string surface, int rows, int columns, Func<float, float, Vector3> at) =>
        new Form().Net(surface, rows + 1, columns + 1, (row, column) =>
        {
            var (across, up) = ((float)column / columns, (float)row / rows);
            return new(at(across, up), new(across, 1 - up));
        });

    /// <summary>A long leaf that goes up and out, broadest in its middle, and bends over at its tip.</summary>
    public static Form Blade(string surface, float length, float width, float bend, float rise = 1.2f) => Sheet(surface, 9, 2, (across, up) =>
    {
        var turned = rise - bend * up * up;
        var middle = Vector2.Zero;
        const int steps = 12;
        for (var step = 0; step < steps; step++)
        {
            var angle = rise - bend * MathF.Pow(up * (step + 0.5f) / steps, 2);
            middle += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (up * length / steps);
        }
        var side = across * 2 - 1;
        var broad = width / 2 * MathF.Pow(MathF.Max(MathF.Sin(MathF.PI * (0.12f + up * 0.88f)), 0), 0.7f);
        // Folded a little along its middle.
        var fold = MathF.Abs(side) * broad * 0.35f;
        return new(side * broad, middle.Y + MathF.Cos(turned) * fold, middle.X - MathF.Sin(turned) * fold);
    });

    /// <summary>A pot of clay with a thick rim, and earth in it.</summary>
    public static Form Pot(string surface, float radius, float height)
    {
        var rim = height * 0.2f;
        return new Form()
            .Turned(surface, 40, [new(0, 0), new(radius * 0.7f, 0), new(radius * 0.74f, 0.01f), new(radius * 0.93f, height - rim), new(radius, height - rim), new(radius * 1.03f, height - 0.01f), new(radius, height),
                new(radius * 0.88f, height), new(radius * 0.86f, height * 0.88f)])
            .Turned("Earth", 40, [new(radius * 0.87f, height * 0.88f), new(radius * 0.4f, height * 0.91f), new(0, height * 0.92f)]);
    }

    /// <summary>Four legs under a board.</summary>
    public static Form Table(string surface, float width, float height, float depth, float leg = 0.05f)
    {
        const float board = 0.035f, apron = 0.09f;
        var table = Block(surface, width, board, depth, 0.01f).Add(Block(surface, width - 0.12f, apron, depth - 0.12f), 0, -(board + apron) / 2, 0);
        foreach (var (x, z) in (ReadOnlySpan<(int, int)>)[(-1, -1), (1, -1), (-1, 1), (1, 1)])
            table.Add(new Form().Turned(surface, 16, [new(0, 0), new(leg * 0.3f, 0), new(leg * 0.42f, (height - board) * 0.75f), new(leg * 0.5f, height - board)]), x * (width / 2 - 0.08f), board / 2 - height, z * (depth / 2 - 0.08f));
        return new Form().Add(table, 0, height - board / 2, 0);
    }

    /// <summary>A round board on one foot with three toes.</summary>
    public static Form RoundTable(string surface, float radius, float height)
    {
        var table = new Form().Turned(surface, 48, Bent(4, new(0.028f, 0.16f), new(0.05f, 0.24f), new(0.022f, 0.34f), new(0.03f, height - 0.09f), new(0.07f, height - 0.03f)))
            .Turned(surface, 56, [new(0, height - 0.035f), new(radius - 0.012f, height - 0.035f), new(radius, height - 0.024f), new(radius, height - 0.01f), new(radius - 0.01f, height), new(0, height)]);
        for (var toe = 0; toe < 3; toe++)
        {
            var share = toe / 3f + 1 / 6f;
            table.Add(new Form().Tube(surface, 10, part => 0.026f - 0.008f * part, Curve(5, new Vector3(0, 0.22f, 0), Round(share, radius * 0.3f, 0.2f), Round(share, radius * 0.62f, 0.07f), Round(share, radius * 0.85f, 0.018f))), Matrix4x4.Identity);
        }
        return table;
    }

    /// <summary>A cat that sits and looks along +z, its tail round its feet.</summary>
    public static Form Cat()
    {
        var cat = Egg("Fur", 0.105f, 0.17f, 0.12f, 12).Add(Egg("Fur", 0.115f, 0.1f, 0.13f, 10), 0, -0.09f, -0.02f).Add(Egg("Fur", 0.078f, 0.12f, 0.075f, 10), At(0, 0.1f, 0.045f, lean: -0.02f));
        var whole = new Form().Add(cat, At(0, 0.17f, 0, lean: 0.01f));
        whole.Add(Egg("Fur", 0.082f, 0.07f, 0.075f, 12), 0, 0.375f, 0.075f).Add(Egg("Light fur", 0.036f, 0.026f, 0.03f), 0, 0.352f, 0.133f).Add(Egg("Nose", 0.009f, 0.007f, 0.006f, 4), 0, 0.364f, 0.163f);
        whole.Add(Egg("Light fur", 0.05f, 0.09f, 0.04f), 0, 0.23f, 0.09f);
        foreach (var side in (int[])[-1, 1])
        {
            whole.Add(new Form().Turned("Fur", 8, Bent(3, new(0.034f, 0), new(0.022f, 0.035f), new(0.002f, 0.07f))), At(side * 0.05f, 0.42f, 0.065f, roll: -side * 0.045f));
            whole.Add(Egg("Eye", 0.013f, 0.016f, 0.008f, 5), side * 0.032f, 0.388f, 0.141f);
            whole.Add(new Form().Tube("Fur", 10, part => 0.026f + 0.006f * MathF.Sin(part * MathF.PI), new(side * 0.038f, 0.2f, 0.085f), new(side * 0.042f, 0.09f, 0.115f), new(side * 0.042f, 0.022f, 0.125f)), Matrix4x4.Identity);
            whole.Add(Egg("Light fur", 0.028f, 0.02f, 0.04f, 6), side * 0.042f, 0.02f, 0.145f).Add(Egg("Fur", 0.055f, 0.075f, 0.09f, 8), side * 0.085f, 0.075f, 0);
        }
        return whole.Add(new Form().Tube("Fur", 10, part => 0.024f - 0.008f * part, Curve(6, new Vector3(0, 0.04f, -0.12f), new(0.13f, 0.03f, -0.13f), new(0.2f, 0.026f, 0), new(0.15f, 0.026f, 0.13f), new(0.06f, 0.026f, 0.19f))), Matrix4x4.Identity);
    }

    /// <summary>Branches that part into branches: from a place, a way, so long and so thick.</summary>
    /// <param name="ends">Is given where each of the last ones ends, and which way it goes.</param>
    public static void Grow(Form tree, string surface, Vector3 from, Vector3 way, float length, float thick, int left, int seed, Action<Vector3, Vector3>? ends = null)
    {
        const float thinner = 0.68f, shorter = 0.78f;
        float Random(int number) => Uneven.At(left, number, 0, seed);
        var aside = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var other = Vector3.Cross(way, aside);
        var bow = (aside * (Random(1) - 0.5f) + other * (Random(2) - 0.5f)) * (length * 0.28f);
        var end = from + way * length + Vector3.UnitY * (length * 0.06f);
        tree.Tube(surface, left > 2 ? 9 : 6, part => float.Lerp(thick, thick * thinner, part), Curve(3, from, from + way * (length * 0.5f) + bow, end));
        if (left == 0)
        {
            ends?.Invoke(end, way);
            return;
        }
        var branches = 2 + (Random(3) > 0.45f ? 1 : 0);
        for (var branch = 0; branch < branches; branch++)
        {
            var (sine, cosine) = MathF.SinCos((branch + Random(10 + branch) * 0.55f) * MathF.Tau / branches + left);
            var spread = 0.42f + Random(20 + branch) * 0.42f;
            var next = Vector3.Normalize(way * MathF.Cos(spread) + (aside * cosine + other * sine) * MathF.Sin(spread) + Vector3.UnitY * 0.12f);
            Grow(tree, surface, end - way * (thick * 0.4f), next, length * shorter * (0.8f + 0.35f * Random(30 + branch)), thick * thinner, left - 1, seed * 7 + branch + 1, ends);
        }
    }
}
