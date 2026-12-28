// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static Fluxion.SampleMaker.Booths.Things;
using static Fluxion.SampleMaker.Showcase.Models;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What stands on the middle floor, whose sets are about what light falls on: a white stair, paper lanterns, a wet street, a dressing table, a
/// painted wall.</summary>
internal static class SurfaceForms
{
    public static IEnumerable<(string Name, Func<Form> Form)> All() =>
    [
        ("Stair", Stair), ("Arch", () => Arch("Plaster", 1.7f, 2.3f, 0.3f, 1f, 1.85f)), ("Cactus", Cactus),
        ("Round lantern", () => Lantern(0.24f, 0.4f, 9)), ("Long lantern", () => Lantern(0.16f, 0.52f, 12)), ("Bamboo", Bamboo), ("Rocks", Rocks),
        ("Neon cup", NeonCup), ("Awning", Awning), ("Cafe door", CafeDoor), ("Hydrant", Hydrant), ("Cafe table", CafeTable), ("Kerb", Kerb),
        ("Dressing table", DressingTable), ("Mirror frame", MirrorFrame), ("Two faces", TwoFaces), ("Bottles", Bottles), ("Tulips", Tulips),
        ("Ladder", Ladder), ("Paint pots", PaintPots), ("Spray cans", SprayCans),
    ];

    /// <summary>Seven white steps up to the right, and a landing.</summary>
    private static Form Stair()
    {
        const int steps = 7;
        const float run = 0.2f, rise = 0.17f, depth = 0.85f;
        var stair = new Form();
        for (var step = 0; step < steps; step++) stair.Add(Block("Plaster", run + 0.004f, rise * (step + 1), depth, 0.006f), step * run, rise * (step + 1) / 2, 0);
        return stair.Add(Block("Plaster", 0.75f, rise * steps, depth, 0.006f), (steps - 0.5f) * run + 0.375f, rise * steps / 2, 0);
    }

    /// <summary>A piece of wall with a round arch through it.</summary>
    private static Form Arch(string surface, float width, float height, float depth, float open, float openHeight)
    {
        const int around = 28;
        var radius = open / 2;
        var spring = openHeight - radius;
        // Along the opening from its left foot over the top to its right one, and where the wall ends beyond each place.
        List<(Vector2 Inner, Vector2 Outer)> way = [(new(-radius, 0), new(-width / 2, 0))];
        for (var step = 0; step <= around; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * step / around);
            var out_ = new Vector2(-cosine, sine);
            var far = MathF.Min(MathF.Abs(out_.X) < 1e-4f ? float.MaxValue : width / 2 / MathF.Abs(out_.X), out_.Y < 1e-4f ? float.MaxValue : (height - spring) / out_.Y);
            way.Add((new Vector2(0, spring) + out_ * radius, new Vector2(0, spring) + out_ * far));
        }
        way.Add((new(radius, 0), new(width / 2, 0)));
        var half = depth / 2;
        Form Face(bool isFront) => new Form().Net(surface, 2, way.Count, (row, column) =>
        {
            var (inner, outer) = way[isFront ? column : way.Count - 1 - column];
            return new(new(row == 0 ? inner : outer, isFront ? half : -half), row == 0 ? inner : outer);
        });
        Form Side(bool isInner) => new Form().Net(surface, 2, way.Count, (row, column) =>
        {
            var place = isInner ? way[column].Inner : way[column].Outer;
            return new(new(place, row == 0 == isInner ? -half : half), new(column * 0.1f, row));
        });
        return Face(true).Add(Face(false), Matrix4x4.Identity).Add(Side(true), Matrix4x4.Identity).Add(Side(false), Matrix4x4.Identity);
    }

    private static Form Cactus()
    {
        const int ribs = 11;
        Form Limb(float radius, float height) => new Form().Net("Cactus", 15, ribs * 4 + 1, (row, column) =>
        {
            var up = row / 14f;
            var round = MathF.Sqrt(MathF.Max(1 - MathF.Pow(MathF.Max(up * height - (height - radius), 0) / radius, 2), 0));
            var share = (column % (ribs * 4)) / (ribs * 4f);
            var rib = 0.86f + 0.14f * MathF.Abs(MathF.Cos(share * MathF.PI * ribs));
            return new(Round(share, radius * round * rib, up * height), new(share, up));
        });
        var cactus = Pot("Clay", 0.16f, 0.22f).Add(Limb(0.09f, 0.95f), 0, 0.18f, 0);
        foreach (var (side, height, up) in (ReadOnlySpan<(int, float, float)>)[(-1, 0.52f, 0.34f), (1, 0.62f, 0.24f)])
        {
            cactus.Tube("Cactus", 14, _ => 0.05f, Curve(5, new(side * 0.05f, height, 0), new(side * 0.15f, height + 0.01f, 0), new(side * 0.19f, height + 0.08f, 0)));
            cactus.Add(Limb(0.056f, up), side * 0.19f, height + 0.05f, 0);
        }
        return cactus;
    }

    /// <summary>A lantern of paper over rings, that hangs from nought.</summary>
    private static Form Lantern(float radius, float height, int rings)
    {
        const float cord = 0.05f;
        const int steps = 4;
        var outline = Enumerable.Range(0, rings * steps + 1).Select(at =>
        {
            var up = at / (float)(rings * steps);
            // The paper sinks in a little between one ring and the next.
            var sunk = 1 - 0.045f * MathF.Sin(MathF.PI * (at % steps) / steps);
            return new Vector2(radius * MathF.Pow(MathF.Sin(MathF.PI * (0.13f + up * 0.74f)), 0.62f) * sunk, (up - 1) * height - cord);
        }).ToArray();
        var ends = outline[0].X;
        var lantern = new Form().Turned("Paper", 48, outline).Pictured((place, at) => new(at.X, (-cord - place.Y) / height));
        foreach (var y in (float[])[-cord, -cord - height]) lantern.Turned("Rim", 40, [new(ends * 0.7f, y - 0.018f), new(ends * 1.04f, y - 0.018f), new(ends * 1.04f, y + 0.018f), new(ends * 0.7f, y + 0.018f), new(ends * 0.7f, y - 0.018f)]);
        lantern.Add(Rod("Rim", 0.003f, new(-ends, -cord, 0), new(0, 0, 0), new(ends, -cord, 0)), Matrix4x4.Identity);
        return lantern.Add(Egg("Tassel", 0.018f, 0.02f, 0.018f, 6), 0, -cord - height - 0.05f, 0).Turned("Tassel", 14, [new(0, -cord - height - 0.24f), new(0.02f, -cord - height - 0.24f), new(0.013f, -cord - height - 0.075f), new(0, -cord - height - 0.06f)]);
    }

    /// <summary>Five stalks of bamboo with their leaves, 2.5 m high.</summary>
    private static Form Bamboo()
    {
        var bamboo = new Form();
        const float height = 2.5f, joint = 0.27f;
        for (var stalk = 0; stalk < 5; stalk++)
        {
            float Random(int number) => Uneven.At(stalk, number, 0, 11);
            var radius = 0.018f + 0.014f * Random(1);
            List<Vector2> outline = [new(radius, 0)];
            for (var up = joint * (0.4f + 0.6f * Random(2)); up < height; up += joint) outline.AddRange([new(radius * 0.96f, up - 0.012f), new(radius * 1.16f, up - 0.004f), new(radius * 1.16f, up + 0.004f), new(radius * 0.96f, up + 0.012f)]);
            outline.Add(new(radius * 0.9f, height));
            var foot = new Vector3(-0.24f + 0.13f * stalk, 0, 0.12f * MathF.Sin(stalk * 2.4f));
            var place = At(foot.X, 0, foot.Z, lean: 0.006f * MathF.Sin(stalk * 1.3f), roll: 0.007f * (Random(3) - 0.5f));
            bamboo.Add(new Form().Turned("Stalk", 14, [.. outline]), place);
            for (var leaf = 0; leaf < 11; leaf++)
            {
                var up = 0.75f + 1.7f * Uneven.At(stalk, leaf, 1, 5);
                bamboo.Add(Blade("Leaf", 0.2f + 0.14f * Uneven.At(stalk, leaf, 2, 5), 0.028f, 1.5f, 0.75f), At(0, up, 0, turn: Uneven.At(stalk, leaf, 3, 5)) * place);
            }
        }
        return bamboo;
    }

    /// <summary>Stones that lie in the water, and flat ones to step on.</summary>
    private static Form Rocks()
    {
        var rocks = new Form();
        foreach (var (x, z, wide, high, seed) in (ReadOnlySpan<(float, float, float, float, int)>)
                 [(-1.55f, -1.1f, 0.42f, 0.36f, 1), (-1.05f, -1.32f, 0.26f, 0.2f, 2), (1.6f, -1.05f, 0.38f, 0.44f, 3), (1.12f, -1.3f, 0.22f, 0.16f, 4), (1.75f, -0.35f, 0.24f, 0.15f, 5), (-1.8f, -0.3f, 0.22f, 0.13f, 6)])
            rocks.Add(new Form().Lump("Stone", 10, way => (0.86f + 0.26f * Uneven.Soft(way * 1.7f + new Vector3(seed * 9), seed)) / (way / new Vector3(wide, high, wide * 0.85f)).Length(), way => new(way.X, way.Y)), x, high * 0.2f, z, seed);
        foreach (var (x, z, radius, seed) in (ReadOnlySpan<(float, float, float, int)>)[(-0.75f, 0.95f, 0.3f, 7), (-0.2f, 0.35f, 0.27f, 8), (0.42f, -0.12f, 0.25f, 9)])
            rocks.Add(new Form().Lump("Stone", 12, way => (0.92f + 0.12f * Uneven.Soft(way * 1.5f + new Vector3(seed * 5), seed)) / MathF.Pow(MathF.Pow(new Vector2(way.X, way.Z).Length() / radius, 6) + MathF.Pow(MathF.Abs(way.Y) / 0.055f, 6), 1 / 6f), way => new(way.X, way.Z)), x, 0.015f, z, seed);
        return rocks;
    }

    /// <summary>A cup of glass pipes that glow, and what steams out of it, on a dark board; 1.1 m wide.</summary>
    private static Form NeonCup()
    {
        const float pipe = 0.016f, before = 0.075f;
        var sign = Block("Board", 1.2f, 1.25f, 0.03f, 0.012f);
        Vector3 On(float x, float y) => new(x, y, before);
        sign.Tube("Cup", 10, _ => pipe, Curve(8, On(-0.36f, 0.06f), On(-0.35f, -0.12f), On(-0.24f, -0.3f), On(-0.1f, -0.35f), On(0.1f, -0.35f), On(0.22f, -0.28f), On(0.31f, -0.12f), On(0.32f, 0.06f)));
        sign.Tube("Cup", 10, _ => pipe, On(-0.36f, 0.06f), On(0.32f, 0.06f));
        sign.Tube("Cup", 10, _ => pipe, Curve(8, On(0.32f, 0), On(0.45f, 0.02f), On(0.49f, -0.09f), On(0.4f, -0.2f), On(0.27f, -0.2f)));
        sign.Tube("Saucer", 10, _ => pipe, Curve(8, On(-0.45f, -0.4f), On(-0.3f, -0.46f), On(0.26f, -0.46f), On(0.41f, -0.4f)));
        foreach (var x in (float[])[-0.2f, -0.02f, 0.16f])
            sign.Tube("Steam", 10, _ => pipe * 0.9f, Curve(8, On(x, 0.15f), On(x + 0.055f, 0.23f), On(x - 0.045f, 0.35f), On(x + 0.045f, 0.46f), On(x, 0.53f)));
        foreach (var (x, y) in (ReadOnlySpan<(float, float)>)[(-0.36f, 0.06f), (0.32f, 0.06f), (0, -0.35f), (-0.3f, -0.455f), (0.26f, -0.455f), (-0.2f, 0.15f), (-0.02f, 0.15f), (0.16f, 0.15f)])
            sign.Add(Rod("Board", 0.007f, new(x, y, 0.01f), new(x, y, before)), Matrix4x4.Identity);
        return sign;
    }

    /// <summary>Striped cloth over a door, 1.5 m wide; it hangs on the wall at nought.</summary>
    private static Form Awning()
    {
        const int stripes = 9;
        const float width = 1.5f, out_ = 0.62f, down = 0.34f, flap = 0.13f;
        var awning = new Form();
        for (var stripe = 0; stripe < stripes; stripe++)
        {
            var surface = stripe % 2 == 0 ? "Red stripe" : "White stripe";
            var (left, wide) = ((stripe / (float)stripes - 0.5f) * width, width / stripes);
            awning.Add(Things.Sheet(surface, 6, 6, (across, up) => new(left + across * wide, -down * (1 - up) - 0.02f * MathF.Sin(up * MathF.PI), out_ * (1 - up))), Matrix4x4.Identity);
            awning.Add(Things.Sheet(surface, 4, 8, (across, up) => new(left + across * wide, -down - flap * (1 - up) * (0.55f + 0.45f * MathF.Sin(across * MathF.PI)), out_ + 0.004f)), Matrix4x4.Identity);
        }
        foreach (var side in (int[])[-1, 1]) awning.Add(Rod("Iron", 0.01f, new(side * width / 2, 0, 0), new(side * width / 2, -down, out_), new(side * width / 2, -down, 0)), Matrix4x4.Identity);
        return awning.Add(Rod("Iron", 0.01f, new(-width / 2, -down, out_), new(width / 2, -down, out_)), Matrix4x4.Identity);
    }

    /// <summary>A door of 0.95 by 2.05 m with panes that light shines through, and its frame.</summary>
    private static Form CafeDoor()
    {
        const float width = 0.95f, height = 2.05f;
        var door = Block("Door", width, height, 0.05f, 0.008f);
        door.Add(Block("Pane", 0.33f, 1.1f, 0.012f, 0.003f), -0.2f, 0.3f, 0.024f).Add(Block("Pane", 0.33f, 1.1f, 0.012f, 0.003f), 0.2f, 0.3f, 0.024f);
        foreach (var y in (float[])[0.12f, 0.48f]) door.Add(Block("Door", 0.8f, 0.03f, 0.03f, 0.006f), 0, y, 0.026f);
        door.Add(Block("Door", 0.72f, 0.45f, 0.025f, 0.01f), 0, -0.66f, 0.022f);
        door.Add(Rod("Brass", 0.012f, new(0.4f, -0.2f, 0.07f), new(0.4f, 0.12f, 0.07f)), Matrix4x4.Identity).Add(Rod("Brass", 0.008f, new(0.4f, -0.17f, 0.02f), new(0.4f, -0.17f, 0.07f)), Matrix4x4.Identity).Add(Rod("Brass", 0.008f, new(0.4f, 0.09f, 0.02f), new(0.4f, 0.09f, 0.07f)), Matrix4x4.Identity);
        foreach (var side in (int[])[-1, 1]) door.Add(Block("Stone", 0.12f, height + 0.12f, 0.12f), side * (width / 2 + 0.06f), 0.06f, 0.02f);
        door.Add(Block("Stone", width + 0.24f, 0.14f, 0.14f), 0, height / 2 + 0.07f, 0.02f);
        return new Form().Add(door, 0, height / 2, 0);
    }

    private static Form Hydrant()
    {
        var hydrant = new Form().Turned("Red", 32, [new(0, 0), new(0.13f, 0), new(0.13f, 0.035f), new(0.095f, 0.045f), new(0.088f, 0.07f), new(0.088f, 0.43f), new(0.115f, 0.44f), new(0.115f, 0.475f), new(0.095f, 0.485f),
            new(0.085f, 0.54f), new(0.055f, 0.59f), new(0.03f, 0.61f), new(0.03f, 0.65f), new(0, 0.652f)]);
        Form Outlet(float radius, float length) => new Form().Turned("Red", 20, [new(radius, 0), new(radius, length * 0.6f), new(radius * 1.25f, length * 0.62f), new(radius * 1.25f, length * 0.95f), new(radius * 0.5f, length), new(radius * 0.5f, length * 1.15f), new(0, length * 1.16f)]);
        hydrant.Add(Outlet(0.045f, 0.17f), At(0, 0.36f, 0, roll: 0.25f)).Add(Outlet(0.045f, 0.17f), At(0, 0.36f, 0, roll: -0.25f)).Add(Outlet(0.06f, 0.16f), At(0, 0.3f, 0, lean: 0.25f));
        return hydrant.Add(Ring("White", 0.0895f, 0.004f, 32, 6), 0, 0.09f, 0).Add(Ring("White", 0.0895f, 0.004f, 32, 6), 0, 0.41f, 0);
    }

    /// <summary>A round table of iron with two cups on it, and a stool.</summary>
    private static Form CafeTable()
    {
        var table = new Form().Turned("Iron", 40, [new(0, 0), new(0.2f, 0), new(0.2f, 0.015f), new(0.03f, 0.035f), new(0.02f, 0.06f), new(0.02f, 0.69f), new(0.06f, 0.7f), new(0.27f, 0.7f), new(0.28f, 0.71f), new(0.28f, 0.725f), new(0, 0.727f)]);
        Form Cup() => new Form().Turned("White", 24, [new(0, 0), new(0.055f, 0.004f), new(0.058f, 0.01f), new(0.02f, 0.008f), new(0.02f, 0.012f), new(0.036f, 0.04f), new(0.039f, 0.06f), new(0.036f, 0.06f), new(0.032f, 0.045f), new(0, 0.044f)])
            .Add(Ring("White", 0.014f, 0.004f, 16, 6), At(0.045f, 0.038f, 0, lean: 0.25f));
        table.Add(Cup(), At(-0.1f, 0.727f, 0.06f, turn: 0.1f)).Add(Cup(), At(0.12f, 0.727f, -0.05f, turn: 0.55f));
        var stool = new Form().Turned("Red", 32, [new(0, 0.44f), new(0.16f, 0.44f), new(0.17f, 0.455f), new(0.165f, 0.48f), new(0, 0.49f)]);
        for (var leg = 0; leg < 4; leg++) stool.Add(Rod("Iron", 0.01f, Round(leg / 4f + 0.12f, 0.17f), Round(leg / 4f + 0.12f, 0.12f, 0.44f)), Matrix4x4.Identity);
        return table.Add(stool.Add(Ring("Iron", 0.15f, 0.007f, 32, 6), 0, 0.17f, 0), 0.52f, 0, 0.16f);
    }

    /// <summary>The pavement before a house, 4.2 m long and 0.95 deep, its top at 0.12 m.</summary>
    private static Form Kerb()
    {
        var kerb = new Form();
        const int slabs = 6, stones = 5;
        for (var slab = 0; slab < slabs; slab++) for (var row = 0; row < 2; row++) kerb.Add(Block("Slab", 0.692f, 0.12f, 0.392f, 0.008f), (slab - (slabs - 1) / 2f) * 0.7f, 0.06f, row * 0.4f - 0.28f);
        for (var stone = 0; stone < stones; stone++) kerb.Add(Block("Kerb", 0.832f, 0.13f, 0.142f, 0.018f), (stone - (stones - 1) / 2f) * 0.84f, 0.062f, 0.4f);
        return kerb;
    }

    private static Form DressingTable()
    {
        var table = Table("Paint", 1.5f, 0.74f, 0.5f, 0.06f);
        foreach (var side in (int[])[-1, 1])
        {
            table.Add(Block("Paint", 0.4f, 0.16f, 0.46f, 0.01f), side * 0.52f, 0.63f, 0).Add(Block("Paint", 0.35f, 0.115f, 0.02f, 0.008f), side * 0.52f, 0.63f, 0.232f);
            table.Add(Egg("Brass", 0.014f, 0.014f, 0.014f, 5), side * 0.52f, 0.63f, 0.255f);
        }
        return table;
    }

    /// <summary>A frame round a glass of 1.1 by 1.0 m, with a socket for each of its sixteen bulbs; its middle is at nought.</summary>
    private static Form MirrorFrame()
    {
        const float width = 1.1f, height = 1f, frame = 0.12f;
        var framed = Block("Frame", width + 2 * frame, height + 2 * frame, 0.04f, 0.012f);
        var whole = new Form().Add(framed, 0, 0, -0.035f);
        foreach (var side in (int[])[-1, 1])
            whole.Add(Block("Frame", frame, height + 2 * frame, 0.06f, 0.012f), side * (width + frame) / 2, 0, 0).Add(Block("Frame", width + 0.01f, frame, 0.06f, 0.012f), 0, side * (height + frame) / 2, 0);
        foreach (var bulb in BulbPlaces()) whole.Add(new Form().Turned("Brass", 16, [new(0.026f, 0), new(0.026f, 0.014f), new(0.018f, 0.018f), new(0, 0.018f)]), At(bulb.X, bulb.Y, 0.028f, lean: 0.25f));
        return whole;
    }

    /// <summary>Where the bulbs of the mirror sit, five to each side and four between them above and below, but for the corners.</summary>
    private static IEnumerable<Vector2> BulbPlaces()
    {
        for (var at = 0; at < 5; at++) foreach (var side in (int[])[-1, 1]) yield return new(side * 0.61f, (at - 2) * 0.28f);
        for (var at = 0; at < 3; at++) yield return new((at - 1) * 0.305f, 0.56f);
    }

    /// <summary>A head on a stand that laughs to the front and weeps to the back.</summary>
    private static Form TwoFaces()
    {
        var heads = new Form();
        foreach (var isGay in (bool[])[true, false])
        {
            var (face, paint) = isGay ? ("White face", "Rose") : ("Blue face", "Tear");
            // Half of a head: what would lie behind its middle is drawn in to it.
            var half = new Form().Lump(face, 18, way => 1 / (way / new Vector3(0.125f, 0.172f, way.Z > 0 ? 0.12f : 0.004f)).Length(), _ => Vector2.Zero);
            half.Add(Egg(face, 0.02f, 0.042f, 0.026f), At(0, -0.012f, 0.118f, lean: -0.03f)).Add(Egg(face, 0.026f, 0.018f, 0.022f, 6), 0, -0.042f, 0.124f);
            foreach (var side in (int[])[-1, 1])
            {
                float Up(float middle, float outer, float share) => middle + (outer - middle) * share;
                Vector3 On(float x, float y) => new(x, y, 0.12f * MathF.Sqrt(MathF.Max(1 - x * x / (0.125f * 0.125f) - y * y / (0.172f * 0.172f), 0)) + 0.002f);
                Vector3[] eye = [.. Enumerable.Range(0, 7).Select(at => at / 6f).Select(share => On(side * (0.026f + 0.05f * share), 0.03f + (isGay ? 0.022f : -0.014f) * MathF.Sin(share * MathF.PI)))];
                half.Tube("Ink", 8, part => 0.0035f + 0.007f * MathF.Sin(part * MathF.PI), eye);
                Vector3[] brow = [.. Enumerable.Range(0, 7).Select(at => at / 6f).Select(share => On(side * (0.02f + 0.062f * share), Up(isGay ? 0.066f : 0.092f, isGay ? 0.07f : 0.05f, share) + (isGay ? 0.02f : 0.006f) * MathF.Sin(share * MathF.PI)))];
                half.Tube("Ink", 8, part => 0.002f + 0.005f * MathF.Sin(part * MathF.PI), brow);
                var spot = On(side * (isGay ? 0.072f : 0.055f), isGay ? -0.038f : -0.018f);
                half.Add(Egg(paint, isGay ? 0.022f : 0.008f, isGay ? 0.02f : 0.014f, 0.007f, 6), At(spot.X, spot.Y, spot.Z, turn: side * 0.1f));
            }
            Vector3 Mouth(float share)
            {
                var x = (share * 2 - 1) * (isGay ? 0.062f : 0.044f);
                var y = -0.092f + (isGay ? 1 : -1) * 0.034f * (MathF.Pow(share * 2 - 1, 2) - 0.5f);
                return new(x, y, 0.12f * MathF.Sqrt(1 - x * x / (0.125f * 0.125f) - y * y / (0.172f * 0.172f)) + 0.001f);
            }
            half.Tube("Lips", 10, part => 0.003f + 0.0095f * MathF.Sin(part * MathF.PI), [.. Enumerable.Range(0, 11).Select(at => Mouth(at / 10f))]);
            heads.Add(half, At(0, 0, 0, turn: isGay ? 0 : 0.5f));
        }
        // A collar in points, and a cap with a bell to each side.
        var whole = new Form().Add(heads, 0, 0.5f, 0);
        whole.Add(new Form().Net("Collar", 3, 41, (row, column) =>
        {
            var isTip = column % 4 is 1 or 2;
            var (far, high) = row switch { 0 => (isTip ? 0.19f : 0.13f, isTip ? 0.255f : 0.3f), 1 => (0.1f, 0.335f), _ => (0.045f, 0.345f) };
            return new(Round(column / 40f, far, high), Vector2.Zero);
        }), Matrix4x4.Identity);
        foreach (var (surface, turn) in (ReadOnlySpan<(string, float)>)[("Red horn", 0), ("Gold horn", 0.5f)])
        {
            var horn = new Form().Tube(surface, 14, part => 0.088f * (1 - part) + 0.012f, Curve(6, new Vector3(0.03f, 0.05f, 0), new(0.1f, 0.13f, 0), new(0.2f, 0.17f, 0), new(0.26f, 0.09f, 0)));
            whole.Add(horn.Add(Egg("Brass", 0.024f, 0.024f, 0.024f), 0.265f, 0.066f, 0), At(0, 0.535f, 0, turn: turn));
        }
        whole.Add(Ring("Brass", 0.1235f, 0.011f, 40), At(0, 0.565f, 0));
        return whole.Turned("Wood", 32, Bent(4, new(0, 0), new(0.11f, 0), new(0.112f, 0.018f), new(0.035f, 0.035f), new(0.02f, 0.08f), new(0.028f, 0.16f), new(0.018f, 0.26f), new(0.03f, 0.35f)));
    }

    private static Form Bottles()
    {
        var bottles = new Form().Turned("Rose glass", 32, Bent(4, new(0, 0), new(0.045f, 0), new(0.052f, 0.02f), new(0.046f, 0.075f), new(0.014f, 0.1f), new(0.012f, 0.125f), new(0, 0.126f)));
        bottles.Add(Egg("Brass", 0.02f, 0.02f, 0.02f), 0, 0.143f, 0);
        bottles.Add(Block("Green glass", 0.075f, 0.115f, 0.035f, 0.012f), At(0.13f, 0.058f, 0.03f, turn: 0.05f)).Add(new Form().Turned("Brass", 16, [new(0.013f, 0), new(0.013f, 0.035f), new(0, 0.036f)]), 0.13f, 0.114f, 0.03f);
        bottles.Add(new Form().Turned("Ivory", 32, [new(0, 0), new(0.055f, 0), new(0.057f, 0.004f), new(0.057f, 0.03f), new(0.059f, 0.033f), new(0.057f, 0.048f), new(0.012f, 0.055f), new(0.012f, 0.066f), new(0, 0.07f)]), 0.03f, 0, 0.12f);
        return bottles.Add(new Form().Turned("Brass", 16, [new(0, 0), new(0.011f, 0), new(0.011f, 0.045f), new(0.009f, 0.046f), new(0.009f, 0.05f)]).Turned("Lips", 16, [new(0.0085f, 0.045f), new(0.0085f, 0.068f), new(0.003f, 0.078f), new(0, 0.078f)]), 0.16f, 0, 0.12f);
    }

    /// <summary>Seven tulips in a glass.</summary>
    private static Form Tulips()
    {
        var bunch = new Form().Turned("Rose glass", 32, Bent(4, new(0, 0), new(0.05f, 0), new(0.055f, 0.012f), new(0.045f, 0.09f), new(0.062f, 0.2f), new(0.058f, 0.2f), new(0.041f, 0.09f), new(0.045f, 0.016f), new(0, 0.014f)));
        for (var flower = 0; flower < 7; flower++)
        {
            var share = flower * 0.381966f;
            var lean = 0.03f + 0.09f * Uneven.At(flower, 1, 0, 3) + flower * 0.012f;
            var height = 0.42f - flower * 0.018f + 0.05f * Uneven.At(flower, 2, 0, 3);
            var tip = Round(share, lean * 1.5f, height);
            bunch.Add(Rod("Leaf", 0.0045f, Curve(4, Round(share + 0.4f, 0.025f, 0.03f), Round(share, lean * 0.4f, height * 0.55f), tip)), Matrix4x4.Identity);
            var head = new Form().Turned(flower % 3 == 0 ? "White petal" : "Rose petal", 18, Bent(4, new(0, -0.004f), new(0.02f, 0.002f), new(0.031f, 0.028f), new(0.026f, 0.055f), new(0.012f, 0.074f), new(0.018f, 0.05f), new(0, 0.03f)));
            bunch.Add(head, Matrix4x4.CreateRotationX(lean * 2) * Matrix4x4.CreateRotationY(share * MathF.Tau) * Matrix4x4.CreateTranslation(tip));
            if (flower < 5) bunch.Add(Blade("Leaf", 0.32f, 0.04f, 1.1f, 1.45f), At(0, 0.06f, 0, turn: share + 0.2f));
        }
        return bunch;
    }

    /// <summary>A ladder of 1.9 m that leans on the wall behind it.</summary>
    private static Form Ladder()
    {
        const float height = 1.95f, half = 0.2f;
        var ladder = new Form();
        foreach (var side in (int[])[-1, 1]) ladder.Add(Block("Wood", 0.032f, height, 0.055f, 0.006f), side * half, height / 2, 0);
        for (var rung = 0; rung < 6; rung++) ladder.Add(Rod("Wood", 0.014f, new(-half, 0.24f + rung * 0.3f, 0), new(half, 0.24f + rung * 0.3f, 0)), Matrix4x4.Identity);
        return new Form().Add(ladder, At(0, 0, 0, lean: -0.035f));
    }

    private static Form PaintPots()
    {
        var pots = new Form();
        foreach (var (surface, x, z, size) in (ReadOnlySpan<(string, float, float, float)>)[("Orange paint", 0, 0, 1), ("Blue paint", 0.25f, 0.09f, 0.9f), ("Cream paint", 0.06f, 0.24f, 0.8f)])
        {
            var pot = new Form().Turned("Tin", 32, [new(0, 0), new(0.085f, 0), new(0.088f, 0.004f), new(0.088f, 0.165f), new(0.092f, 0.168f), new(0.092f, 0.176f), new(0.078f, 0.176f), new(0.078f, 0.15f)]).Turned(surface, 32, [new(0.08f, 0.152f), new(0, 0.152f)]);
            pot.Add(Block(surface, 0.03f, 0.075f, 0.005f, 0.002f), 0.03f, 0.135f, 0.0885f).Add(Rod("Tin", 0.003f, Curve(6, new(-0.09f, 0.15f, 0), new(-0.06f, 0.06f, 0.09f), new(0.06f, 0.06f, 0.09f), new(0.09f, 0.15f, 0))), Matrix4x4.Identity);
            pots.Add(pot, At(x, 0, z, turn: x * 2, size: size));
        }
        var brush = Block("Wood", 0.02f, 0.19f, 0.012f, 0.005f).Add(Block("Tin", 0.055f, 0.04f, 0.014f, 0.003f), 0, -0.11f, 0).Add(Block("Orange paint", 0.052f, 0.065f, 0.012f, 0.004f), 0, -0.16f, 0);
        return pots.Add(brush, At(-0.02f, 0.25f, -0.01f, roll: 0.06f, lean: 0.03f));
    }

    private static Form SprayCans()
    {
        var cans = new Form();
        Form Can(string surface) => new Form().Turned(surface, 24, [new(0, 0), new(0.031f, 0), new(0.033f, 0.004f), new(0.033f, 0.15f)]).Turned("Tin", 24, [new(0.033f, 0.15f), new(0.024f, 0.168f), new(0.012f, 0.174f), new(0.012f, 0.18f)])
            .Turned(surface, 16, [new(0.012f, 0.178f), new(0.012f, 0.196f), new(0, 0.198f)]);
        return cans.Add(Can("Orange paint"), 0, 0, 0).Add(Can("Blue paint"), 0.09f, 0, 0.05f).Add(Can("Cream paint"), At(0.03f, 0.033f, 0.17f, lean: 0.25f, turn: 0.18f));
    }
}
