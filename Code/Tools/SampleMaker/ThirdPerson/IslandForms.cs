// SPDX-License-Identifier: MIT OR Apache-2.0
using static System.MathF;

namespace Fluxion.SampleMaker.ThirdPerson;

/// <summary>What the island of the starter "third-person" is made of: ground with grass that hangs over its rock, and all that stands
/// on it. Each lies with its foot at nought, or with its top where it is walked on.</summary>
internal static class IslandForms
{
    // The surfaces, which the scene gives materials to by their names.
    private const string Grass = "Grass", Rock = "Rock", Stone = "Stone", Plaster = "Plaster", Roof = "Roof", Wood = "Wood", Glass = "Glass", Gold = "Gold",
        Teal = "Teal", Metal = "Metal", Rope = "Rope", Leaves = "Leaves", Bark = "Bark", Petals = "Petals", Cloth = "Cloth", Glow = "Glow";

    public static IEnumerable<(string Name, Form Form)> All()
    {
        yield return ("Meadow", Land(20, 12, seed: 3, floats: true, hills: 0.22f));
        yield return ("Hill", Land(12, 2.5f, seed: 11, floats: false, hills: 0.12f));
        yield return ("Knoll", Land(6, 2.5f, seed: 23, floats: false, hills: 0));
        yield return ("Islet", Land(4.4f, 6, seed: 31, floats: true, hills: 0.1f));
        yield return ("Ramp", Ramp(3.6f, 6.2f, 2.5f, aside => Ahead(6, aside, seed: 23) - KnollBehindRamp));
        yield return ("Steps", Steps(8, 2.5f, 0.52f, 3));
        yield return ("Boulder", Boulder(14, 0.9f, 5));
        yield return ("Bridge", Bridge(7.6f, 2, 0.55f));
        yield return ("Tree", Tree());
        yield return ("Bush", Bush());
        yield return ("Tufts", Tufts(170, 1.75f).LitAsGround());
        yield return ("Flowers", Flowers(13, 0.9f).LitAsGround());
        yield return ("Tower", Tower());
        yield return ("Mill", Mill());
        yield return ("Sails", Sails(3.4f));
        yield return ("Raft", Raft(2.8f));
        yield return ("Beam", Beam(8.4f, 1.7f));
        yield return ("Ledge", Ledge());
        yield return ("Coil", Coil());
        yield return ("Cushion", new Form().Turned("Coral", 28, Bent(0.09f, (0, 0), (0.62f, 0), (0.7f, 0.12f), (0.5f, 0.27f), (0, 0.29f))).Turned("Cream", 28, Bent(0.02f, (0.2f, 0.24f), (0.34f, 0.31f), (0, 0.325f))));
        yield return ("Foot", new Form().Turned(Stone, 24, Bent(0.06f, (0, -0.3f), (0.82f, -0.3f), (0.76f, 0.18f), (0, 0.18f)), isFlat: false));
        yield return ("Crystal", new Form().Turned(Glow, 6, [new(0, -0.34f), new(0.15f, -0.08f), new(0.17f, 0.04f), new(0, 0.4f)], isFlat: true));
        yield return ("Lantern", Lantern());
        yield return ("Flame", new Form().Lump("Flame", 6, way => 0.1f * (1 + 0.35f * Max(way.Y, 0)), way => new(way.X, way.Y)));
        yield return ("Fence", Fence(2.4f));
        yield return ("Beams", Beams(1.7f, 36, 0.62f, 2.9f));
        yield return ("CloudSea", CloudSea(9000, 176, 184));
        yield return ("Puff", Puff(3, (0, 0.24f, 0, 0.4f), (-0.4f, 0.14f, 0.06f, 0.31f), (0.42f, 0.16f, -0.05f, 0.33f), (0.12f, 0.46f, -0.04f, 0.27f), (-0.72f, 0.03f, -0.02f, 0.19f), (0.76f, 0.05f, 0.05f, 0.2f),
            (0.1f, 0.06f, 0.36f, 0.27f), (-0.12f, 0.08f, -0.36f, 0.28f), (0.44f, 0.02f, 0.3f, 0.19f), (-0.42f, 0.01f, -0.3f, 0.2f)));
        yield return ("LongPuff", Puff(8, (-0.5f, 0.22f, 0, 0.38f), (-0.98f, 0.1f, 0.08f, 0.28f), (-1.38f, 0.02f, 0, 0.17f), (-0.08f, 0.1f, 0.12f, 0.3f), (0.36f, 0.16f, -0.06f, 0.33f), (0.82f, 0.1f, 0.05f, 0.27f),
            (1.24f, 0.03f, -0.03f, 0.19f), (1.55f, 0, 0.02f, 0.12f), (-0.62f, 0.42f, -0.05f, 0.24f), (0.42f, 0.32f, 0.04f, 0.2f), (-0.4f, 0.04f, 0.36f, 0.24f), (0.3f, 0.03f, -0.34f, 0.24f), (0.62f, 0.02f, 0.28f, 0.18f)));
    }

    /// <summary>How far the edge of a piece of ground is from its middle, by the way it is looked at.</summary>
    private static float Edge(float radius, float turn, int seed) =>
        radius * (1 + 0.085f * Sin(2 * turn + seed) + 0.05f * Sin(3 * turn + 1.7f * seed) + 0.03f * Sin(5 * turn + 2.3f * seed));

    /// <summary>How far the edge is toward +z from its middle, so far aside of it.</summary>
    private static float Ahead(float radius, float aside, int seed)
    {
        var ahead = radius;
        // The way there and how far it is hang on each other: a few times over is near enough.
        for (var again = 0; again < 8; again++)
        {
            var edge = Edge(radius, Atan2(aside, ahead), seed);
            ahead = Sqrt(edge * edge - aside * aside);
        }
        return ahead;
    }

    /// <summary>A piece of ground, its top at nought. One that floats runs out below; another goes straight down, to stand on something.</summary>
    private static Form Land(float radius, float deep, int seed, bool floats, float hills)
    {
        var around = (int)Max(28, Tau * radius / 0.62f);
        Vector3 Out(float turn, float far, float high) => new(far * Sin(turn), high, far * Cos(turn));
        // The grass hangs over the edge like icing, here more and there less. What faces down there is lit as the edge is: where it is nearly
        // seen from the side it would be a thin black line that comes and goes.
        ReadOnlySpan<(float Out, float High)> hanging = [(-0.4f, -0.5f), (-0.03f, -0.62f), (0.14f, -0.5f), (0.2f, -0.32f), (0.17f, -0.15f), (0.06f, -0.035f), (-0.15f, 0)];
        var lip = hanging.ToArray();
        var rings = (int)Ceiling(radius / 1.1f);
        var form = new Form().Net(Grass, lip.Length + rings, around + 1, (row, column) =>
        {
            var turn = Tau * column / around;
            var edge = Edge(radius, turn, seed);
            var place = Out(turn, 0, 0);
            if (row < lip.Length)
            {
                var hangs = 1 + 0.55f * Uneven.Soft(Out(turn, edge * 1.3f, 0), seed);
                place = Out(turn, edge + lip[row].Out, lip[row].High * (row < 4 ? hangs : 1));
            }
            else
            {
                var share = 1 - (row - lip.Length + 1f) / rings;
                place = Out(turn, (edge - 0.15f) * share, 0);
                place.Y = hills * (1 - share * share) * Uneven.Soft(place / 4.5f, seed + 1) * 1.6f;
            }
            return new(place, new(place.X, place.Z));
        }).Faced((place, way) => way.Y < 0 ? place with { Y = 0 } : way);

        var (down, across) = ((int)Max(4, deep / 0.75f), (int)Max(16, Tau * radius / 1.05f));
        return form.Net(Rock, down + 1, across + 1, (row, column) =>
        {
            var turn = Tau * (column % across + (row % 2) * 0.5f) / across;
            var under = 1 - (float)row / down;
            var far = Edge(radius, turn, seed) - 0.18f;
            var place = floats ? Out(turn, far * Pow(1 - Pow(under, 1.7f), 0.85f), -0.35f - deep * under) : Out(turn, far + 0.35f * under, -0.35f - (deep + 0.3f) * under);
            // It breaks off in blocks, the larger the farther below the edge they are.
            var size = floats ? 1.1f + 1.6f * under : 1.2f;
            var broken = Uneven.Blocks(place * new Vector3(1, 0.7f, 1) / size, seed + 2) * 0.24f * size * Min(1, 6 * under + 0.25f);
            var way = Vector3.Normalize(new Vector3(place.X, -deep * under * (floats ? 0.8f : 0), place.Z) + new Vector3(0, -0.001f, 0));
            place += way * broken;
            return new(place, new(turn * radius, place.Y));
        }, isFlat: true);
    }

    /// <summary>How far the middle of the knoll is behind the foot of the ramp that leads up to it, in the scene.</summary>
    private const float KnollBehindRamp = 12.2f;

    /// <summary>A way up with grass on it, along -z: it comes out of the ground at nought, gets high, and goes under the edge of what it leads to.</summary>
    /// <param name="edge">Where that edge is along z, so far aside of the ramp's middle.</param>
    private static Form Ramp(float wide, float length, float high, Func<float, float> edge)
    {
        const int along = 14;
        // Its first and its last row are below the ground there, so that its ends are not seen.
        const float under = 0.4f, ends = 0.5f, overEdge = 0.2f;
        float Height(float share) => high * float.Lerp(share, share * share * (3 - 2 * share), 0.45f);
        ReadOnlySpan<(float Out, float Down)> rim = [(-0.35f, -0.5f), (-0.02f, -0.6f), (0.12f, -0.52f), (0.2f, -0.36f), (0.19f, -0.2f), (0.12f, -0.08f), (-0.02f, -0.02f), (-0.25f, 0), (-0.8f, 0)];
        var left = rim.ToArray();
        var columns = 2 * left.Length;
        var form = new Form().Net(Grass, along + 4, columns, (row, column) =>
        {
            var share = Math.Clamp((row - 1f) / along, 0, 1);
            var isLeft = column < left.Length;
            var (far, down) = left[isLeft ? column : columns - 1 - column];
            var hangs = 1 + 0.4f * Uneven.Soft(new Vector3(isLeft ? 0 : 9, 0, share * length), 7);
            var x = (wide / 2 + far) * (isLeft ? -1 : 1);
            var place = new Vector3(x, Height(share) + (down < -0.3f ? down * hangs : down), -share * length);
            if (row == 0) place += new Vector3(0, -under, ends);
            if (row > along + 1) place.Z = edge(x) - overEdge;
            if (row > along + 2) place += new Vector3(0, -under, -ends);
            return new(place, new(place.X, place.Z));
        }).Faced((place, way) => way.Y < 0 ? place with { Y = 0, Z = 0 } : way);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Net(Rock, 5, along + 2, (row, column) =>
            {
                var at = side > 0 ? column : along + 1 - column;
                var share = Min(at, along) / (float)along;
                var up = row / 4f;
                var place = new Vector3(side * (wide / 2 - 0.16f + 0.2f * (1 - up)), float.Lerp(-0.4f, Height(share) - 0.3f, up), -share * length);
                if (at > along) place.Z = edge(side * wide / 2) - ends;
                place.X += side * 0.22f * Uneven.Blocks(place / 1.1f, 41);
                return new(place, new(place.Z, place.Y));
            }, isFlat: true);
        return form;
    }

    /// <summary>Stone steps along -z between two low walls, and a stone at their top that lies on the ground there.</summary>
    private static Form Steps(int count, float high, float deep, float wide)
    {
        var form = new Form();
        var rise = high / count;
        for (var step = 0; step < count; step++)
        {
            var uneven = 0.02f * Uneven.At(step, 0, 0, 1);
            // The last one is a little higher than the ground that it lies on, or the two would be seen through each other.
            var (behind, above) = step == count - 1 ? (0.95f, 0.025f) : (0.35f, 0);
            form.Add(new Form().Box(Stone, new(wide + 0.05f, rise + 0.32f, deep + behind), 0.045f, step),
                Matrix4x4.CreateTranslation(0, (step + 1) * rise + above - (rise + 0.32f) / 2, -(step + 0.5f) * deep - behind / 2 + uneven));
        }
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            for (var at = 0; at < 3; at++)
            {
                var share = (at + 0.5f) / 3;
                form.Add(new Form().Box(Stone, new(0.46f, 1.5f, count * deep / 3 + 0.08f), 0.1f, 20 + at), side * (wide / 2 + 0.2f), high * share + 0.42f - 0.75f + 0.12f, -share * count * deep - 0.1f);
            }
        return form;
    }

    /// <summary>A rock cut by so many planes, flat on top.</summary>
    /// <param name="low">How near to the middle a plane may cut it.</param>
    private static Form Boulder(int cuts, float low, int seed)
    {
        var planes = new List<(Vector3 Way, float Far)> { (Vector3.UnitY, low * 0.92f) };
        for (var at = 0; at < cuts; at++)
        {
            // Spread evenly round a ball by the golden angle, and then not so evenly.
            var climb = 1 - 2 * (at + 0.5f) / cuts;
            var turn = 2.39996f * at + 1.2f * Uneven.At(at, 1, 0, seed);
            var way = new Vector3(Sqrt(1 - climb * climb) * Sin(turn), climb * 0.7f, Sqrt(1 - climb * climb) * Cos(turn));
            planes.Add((Vector3.Normalize(way), float.Lerp(low, 1.05f, Uneven.At(at, 0, 0, seed)) * (Abs(way.Y) > 0.6f ? 0.8f : 1)));
        }
        return new Form().Lump(Rock, 26, way =>
        {
            // The nearest plane, and round where two meet.
            var sum = 0f;
            foreach (var plane in planes)
                if (Vector3.Dot(way, plane.Way) is > 0.05f and var toward) sum += Pow(toward / plane.Far, 20);
            return Pow(sum, -1 / 20f);
        }, way => new(way.X, way.Z));
    }

    /// <summary>A bridge of boards along x between two banks, higher in its middle, with ropes to hold on to.</summary>
    private static Form Bridge(float length, float wide, float high)
    {
        const float board = 0.36f, gap = 0.05f, rail = 0.95f;
        var form = new Form();
        float Height(float x) => high * (1 - Pow(2 * x / length - 1, 2));
        var boards = (int)(length / (board + gap));
        for (var at = 0; at <= boards; at++)
        {
            var x = length * at / boards;
            var slope = Atan2(Height(x + 0.1f) - Height(x - 0.1f), 0.2f);
            form.Add(new Form().Box(Wood, new(board, 0.1f, wide + 0.14f * Uneven.At(at, 0, 0, 5)), 0.025f, at), Matrix4x4.CreateRotationZ(slope) * Matrix4x4.CreateTranslation(x, Height(x) - 0.05f, 0.05f * Uneven.At(at, 1, 0, 5)));
        }
        foreach (var side in (ReadOnlySpan<float>)[-wide / 2 + 0.08f, wide / 2 - 0.08f])
        {
            form.Tube(Bark, 8, _ => 0.07f, [.. Enumerable.Range(0, 13).Select(at => new Vector3(length * at / 12, Height(length * at / 12) - 0.16f, side))]);
            foreach (var share in (ReadOnlySpan<float>)[0, 1 / 3f, 2 / 3f, 1])
                form.Add(new Form().Turned(Bark, 8, Bent(0.03f, (0, -0.5f), (0.075f, -0.5f), (0.065f, rail + 0.1f), (0, rail + 0.13f))), length * share, Height(length * share), side);
            for (var part = 0; part < 3; part++)
                form.Tube(Rope, 6, _ => 0.028f, [.. Enumerable.Range(0, 9).Select(at =>
                {
                    var x = length * (part + at / 8f) / 3;
                    return new Vector3(x, float.Lerp(Height(length * part / 3), Height(length * (part + 1) / 3), at / 8f) + rail - 0.2f * (1 - Pow(at / 4f - 1, 2)), side);
                })]);
        }
        return form;
    }

    /// <summary>A crown of round clumps on a bent trunk. The picture's second number says how freely the wind moves it.</summary>
    private static Form Tree()
    {
        var form = new Form()
            .Tube(Bark, 9, share => float.Lerp(0.26f, 0.13f, Sqrt(share)) + 0.16f * Pow(1 - share, 8), new(0, -0.3f, 0), new(0.02f, 0.2f, 0), new(0.1f, 0.8f, 0.04f), new(0.12f, 1.5f, 0.05f), new(0.02f, 2.2f, 0), new(-0.05f, 3, 0))
            .Tube(Bark, 6, share => float.Lerp(0.11f, 0.05f, share), new(0.08f, 1.4f, 0.03f), new(0.5f, 1.95f, 0.15f), new(0.85f, 2.5f, 0.25f));
        ReadOnlySpan<(float X, float Y, float Z, float Radius)> clumps =
            [(0, 3.5f, 0, 1.15f), (0.95f, 2.85f, 0.35f, 0.82f), (-0.85f, 2.9f, 0.45f, 0.86f), (-0.35f, 2.75f, -0.85f, 0.85f), (0.6f, 3.1f, -0.65f, 0.74f), (0.1f, 2.7f, 0.85f, 0.72f)];
        for (var at = 0; at < clumps.Length; at++) form.Add(Clump(clumps[at].Radius, at), clumps[at].X, clumps[at].Y, clumps[at].Z, at);
        return form;
    }

    private static Form Bush() => new Form().Add(Clump(0.55f, 8), 0, 0.3f, 0).Add(Clump(0.42f, 9), 0.52f, 0.22f, 0.12f).Add(Clump(0.38f, 10), -0.42f, 0.2f, 0.25f);

    /// <summary>A round clump of leaves with smaller ones all over it.</summary>
    private static Form Clump(float radius, int seed) => new Form().Lump(Leaves, 11,
        way => radius * (1 + 0.17f * Uneven.Soft(way * 2.6f + new Vector3(seed * 7), seed) + 0.09f * Uneven.Soft(way * 5.5f, seed + 1)) * (way.Y < 0 ? 1 + 0.25f * way.Y : 1),
        way => new((seed * 0.37f) % 1, 0.5f + 0.5f * way.Y));

    /// <summary>Blades of grass, in tufts. The picture's second number goes from the foot of a blade to its tip.</summary>
    private static Form Tufts(int blades, float radius)
    {
        var form = new Form();
        for (var at = 0; at < blades; at++)
        {
            float Any(int which) => Uneven.At(at, which, 0, 51);
            var tuft = at / 7;
            var middle = Spread(tuft, blades / 7, radius);
            var root = middle + new Vector3(0.13f * (2 * Any(0) - 1), 0, 0.13f * (2 * Any(1) - 1));
            var (high, wide) = (float.Lerp(0.1f, 0.27f, Any(2)), float.Lerp(0.022f, 0.036f, Any(3)));
            var (turn, bends) = (Tau * Any(4), float.Lerp(0.05f, 0.2f, Any(5)));
            var (across, over) = (new Vector3(Cos(turn), 0, -Sin(turn)), new Vector3(Sin(turn), 0, Cos(turn)));
            // It is seen from both sides, which are a hair apart, or they would be taken for one.
            foreach (var side in (ReadOnlySpan<int>)[-1, 1])
                form.Net("Blades", 3, 2, (row, column) =>
                {
                    var up = row / 2f;
                    return new(root + new Vector3(0, high * up - 0.03f, 0) + over * (bends * up * up - 0.004f * side) + across * wide * (1 - up) * side * (2 * column - 1), new(Any(6), up));
                });
        }
        return form;
    }

    private static Form Flowers(int count, float radius)
    {
        var form = new Form();
        for (var at = 0; at < count; at++)
        {
            var root = Spread(at, count, radius);
            var high = float.Lerp(0.16f, 0.34f, Uneven.At(at, 0, 0, 61));
            var head = root + new Vector3(0.05f * Uneven.Soft(root * 5, 3), high, 0.05f * Uneven.Soft(root * 5, 4));
            form.Net("Blades", 3, 2, (row, column) => new(Vector3.Lerp(root, head, row / 2f) + new Vector3(0.014f * (2 * column - 1), 0, 0), new(0.3f, row / 2f)));
            const int petals = 5;
            var size = float.Lerp(0.055f, 0.085f, Uneven.At(at, 1, 0, 61));
            // Each petal is two spots of the rim far out and one between them near the middle.
            form.Net(Petals, 3, 4 * petals + 1, (row, column) =>
            {
                var far = row == 0 ? size * (column % 4 == 0 ? 0.35f : column % 4 == 2 ? 1.1f : 0.95f) : row == 1 ? size * 0.3f : 0;
                var (sine, cosine) = SinCos(Tau * column / (4 * petals) + at);
                return new(head + new Vector3(far * sine, row == 0 ? 0.012f : -0.004f, far * cosine), new(Uneven.At(at, 2, 0, 61), 1));
            });
            form.Add(new Form().Turned("Hearts", 6, [new(0, 0.002f), new(0.35f * size, 0.004f), new(0.22f * size, 0.022f), new(0, 0.028f)]), Matrix4x4.CreateTranslation(head));
        }
        return form;
    }

    /// <summary>A lantern on a post beside a path. Its flame is a form by itself, 1.98 above its foot.</summary>
    private static Form Lantern()
    {
        var form = new Form().Turned(Stone, 16, Bent(0.03f, (0, -0.2f), (0.17f, -0.2f), (0.15f, 0.14f), (0, 0.14f)))
            .Turned(Bark, 10, Bent(0.02f, (0.062f, 0.1f), (0.05f, 1.72f), (0.15f, 1.76f), (0.15f, 1.81f), (0, 1.81f)))
            .Turned(Glass, 12, [new(0.115f, 1.81f), new(0.14f, 2.14f)])
            .Turned(Roof, 16, Bent(0.03f, (0.1f, 2.13f), (0.22f, 2.13f), (0.2f, 2.19f), (0.05f, 2.36f), (0, 2.37f)));
        for (var at = 0; at < 4; at++)
        {
            var (sine, cosine) = SinCos(Tau * (at + 0.5f) / 4);
            form.Tube(Bark, 5, _ => 0.014f, new(0.125f * sine, 1.8f, 0.125f * cosine), new(0.15f * sine, 2.14f, 0.15f * cosine));
        }
        return form;
    }

    /// <summary>A piece of fence along x, from one post to the next.</summary>
    private static Form Fence(float length)
    {
        var form = new Form();
        foreach (var end in (ReadOnlySpan<int>)[0, 1])
            form.Add(new Form().Turned(Bark, 9, Bent(0.03f, (0, -0.4f), (0.085f, -0.4f), (0.07f, 0.92f), (0, 0.96f))), end * length, 0, 0);
        foreach (var (high, bent) in (ReadOnlySpan<(float, float)>)[(0.4f, 0.03f), (0.74f, -0.03f)])
            form.Tube(Wood, 8, _ => 0.045f, new(-0.16f, high + bent, 0.02f), new(length / 2, high - bent, 0), new(length + 0.16f, high + bent, -0.02f));
        return form;
    }

    /// <summary>Two beams of light along x, each the wider the farther. The picture goes from the lamp to their ends.</summary>
    /// <param name="from">How far from the middle they begin: outside the lamp's room, whose glass they would be seen through twice.</param>
    private static Form Beams(float from, float length, float narrow, float wide)
    {
        var form = new Form();
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Net("Beam", 13, 33, (row, column) =>
            {
                var share = row / 12f;
                var (sine, cosine) = SinCos(Tau * column / 32);
                var radius = float.Lerp(narrow, wide, share);
                return new(new(side * (from + length * share), radius * cosine, -side * radius * sine), new((float)column / 32, share));
            });
        return form;
    }

    /// <summary>A disc for the sea of clouds: the farther out, the wider its pieces are. Its shader has it billow; the hills it is made with are
    /// never seen, and only keep its pieces small, as those of what is flat are put together where it is looked at from afar.</summary>
    private static Form CloudSea(float radius, int rings, int around)
    {
        const float nearest = 4, hills = 24, apart = 30;
        return new Form().Net("Cloud", rings + 1, around + 1, (row, column) =>
        {
            var far = row == rings ? 0 : nearest * Pow(radius / nearest, 1 - row / (rings - 1f));
            var (sine, cosine) = SinCos(Tau * column / around);
            var place = new Vector3(far * sine, 0, far * cosine);
            return new(place with { Y = hills * Uneven.Soft(place / apart, 7) }, new(sine, cosine));
        });
    }

    /// <summary>A cloud by itself: one skin round some balls with smaller ones all over them, pressed flat underneath.</summary>
    private static Form Puff(int seed, params (float X, float Y, float Z, float Radius)[] balls)
    {
        const int bulges = 7;
        // How round the hollows between the balls are, how far its foot is below its middle, and how round it is there.
        const float hollows = 0.03f, foot = 0.1f, footRound = 0.05f, step = 0.035f;
        // How much it is lit as what faces up: light goes a long way into a cloud, so that it has no hard shade.
        const float litFromAbove = 0.55f;
        var all = new List<(Vector3 Place, float Radius)>();
        foreach (var (x, y, z, radius) in balls)
        {
            var middle = new Vector3(x, y, z);
            all.Add((middle, radius));
            for (var at = 0; at < bulges; at++)
            {
                var climb = float.Lerp(0.05f, 0.95f, (at + 0.5f) / bulges);
                var (sine, cosine) = SinCos(2.39996f * at + 5 * Uneven.At(all.Count, 0, 0, seed));
                var way = new Vector3(Sqrt(1 - climb * climb) * sine, climb, Sqrt(1 - climb * climb) * cosine);
                all.Add((middle + way * radius * 0.7f, radius * float.Lerp(0.36f, 0.5f, Uneven.At(all.Count, 1, 0, seed))));
            }
        }
        float Far(Vector3 place)
        {
            var near = 0f;
            foreach (var (middle, radius) in all) near += Exp((radius - Vector3.Distance(place, middle)) / hollows);
            // So far away that there is nothing left of it, it is outside.
            var outside = near > 0 ? -hollows * Log(near) : 1;
            return footRound * Log(Exp(outside / footRound) + Exp((-foot - place.Y) / footRound));
        }
        var rim = new Vector3(all.Max(ball => Abs(ball.Place.X) + ball.Radius), all.Max(ball => ball.Place.Y + ball.Radius), all.Max(ball => Abs(ball.Place.Z) + ball.Radius)) + new Vector3(3 * step);
        return new Form().Skin("Cloud", -rim with { Y = -foot - 0.1f }, rim, step, Far, place => new(place.X, place.Y)).Faced((_, way) => way + litFromAbove * Vector3.UnitY);
    }
    /// <summary>One of so many places that are spread over a disc without a pattern.</summary>
    private static Vector3 Spread(int at, int count, float radius)
    {
        var (sine, cosine) = SinCos(2.39996f * at);
        return new Vector3(sine, 0, cosine) * radius * Sqrt((at + 0.5f) / count) + new Vector3(0.1f * Uneven.At(at, 7, 0, 71), 0, 0.1f * Uneven.At(at, 8, 0, 71));
    }

    /// <summary>The lamp tower: a stone foot, a wall that gets narrower, a gallery and a room of glass under a round roof.</summary>
    private static Form Tower()
    {
        const float wall = 0.5f, gallery = 7.8f;
        float Radius(float high) => float.Lerp(1.95f, 1.4f, (high - wall) / (gallery - wall));
        var form = new Form()
            .Turned(Stone, 40, Bent(0.12f, (0, -0.5f), (2.55f, -0.5f), (2.45f, 0.26f), (2.2f, 0.26f), (2.15f, 0.56f), (1.9f, 0.56f)))
            .Turned(Plaster, 40, [new(Radius(wall), wall), new(Radius(3.1f), 3.1f)])
            .Turned(Roof, 40, Bent(0.04f, (Radius(3) - 0.02f, 3), (Radius(3) + 0.05f, 3), (Radius(4.5f) + 0.05f, 4.5f), (Radius(4.5f) - 0.02f, 4.5f)))
            .Turned(Plaster, 40, [new(Radius(4.4f), 4.4f), new(Radius(6.8f), 6.8f)])
            .Turned(Stone, 40, Bent(0.1f, (Radius(6.6f), 6.6f), (Radius(6.6f) + 0.12f, 6.75f), (2.1f, 7.5f), (2.55f, 7.5f), (2.55f, gallery), (0, gallery)))
            .Turned(Plaster, 32, Bent(0.06f, (1.16f, gallery - 0.05f), (1.16f, 8.35f), (1.0f, 8.4f)))
            .Turned(Glass, 24, [new(1.02f, 8.35f), new(1.02f, 9.95f)])
            .Turned(Roof, 40, Bent(0.09f, (0.9f, 9.9f), (1.5f, 9.86f), (1.44f, 10.05f), (1.2f, 10.65f), (0.72f, 11.15f), (0.16f, 11.4f), (0.1f, 11.55f)))
            .Add(new Form().Lump(Gold, 6, _ => 0.17f, way => new(way.X, way.Y)), 0, 11.68f, 0)
            .Turned(Roof, 32, Bent(0.03f, (1.1f, 8.33f), (1.2f, 8.33f), (1.2f, 8.45f), (1.02f, 8.45f)));
        // The rail does not go all the way round: it is open where the last ledge comes up.
        const int bars = 8, posts = 16, railPosts = 14, turnsOfRail = 40;
        Vector3 OnRail(float share, float high) => new(2.38f * Sin(Tau * share), high, 2.38f * Cos(Tau * share));
        for (var at = 0; at < bars; at++)
        {
            var (sine, cosine) = SinCos(Tau * (at + 0.5f) / bars);
            form.Tube(Roof, 6, _ => 0.05f, new(1.03f * sine, 8.4f, 1.03f * cosine), new(1.03f * sine, 9.95f, 1.03f * cosine));
        }
        for (var at = 0; at < railPosts; at++) form.Tube(Metal, 6, _ => 0.035f, OnRail((float)at / posts, gallery), OnRail((float)at / posts, gallery + 0.72f));
        const float railEnds = (railPosts - 1f) / posts;
        form.Tube(Metal, 6, _ => 0.04f, [.. Enumerable.Range(0, turnsOfRail + 1).Select(at => OnRail(railEnds * at / turnsOfRail, gallery + 0.72f))]);
        // A door to the south, and windows round it.
        form.Add(new Form().Slab(Stone, 0.2f, 0.05f, Arch(1.24f, 1.95f)).Add(new Form().Slab(Wood, 0.06f, 0.02f, Arch(0.88f, 1.72f)), 0, 0, 0.19f)
            .Add(new Form().Lump(Gold, 4, _ => 0.045f, _ => default), 0.27f, 0.8f, 0.28f), 0, 0.5f, 1.8f);
        foreach (var (turn, high) in (ReadOnlySpan<(float, float)>)[(0.35f, 2.55f), (-0.5f, 5.4f), (1.9f, 5.1f), (3.4f, 2.2f), (4.3f, 5.6f)])
        {
            var tilt = Atan((1.95f - 1.4f) / (gallery - wall));
            form.Add(new Form().Slab(Stone, 0.14f, 0.04f, Arch(0.62f, 0.95f)).Add(new Form().Slab("Window", 0.03f, 0.01f, Arch(0.4f, 0.72f)), 0, 0.09f, 0.135f),
                Matrix4x4.CreateRotationX(-tilt) * Matrix4x4.CreateTranslation(0, high, Radius(high + 0.4f) - 0.03f) * Matrix4x4.CreateRotationY(turn));
        }
        return form;
    }

    /// <summary>The windmill without its sails: they turn in front of it, about a point 8.8 above its foot and 2.15 before its middle.</summary>
    private static Form Mill()
    {
        float Radius(float high) => float.Lerp(1.9f, 1.25f, high / 7.9f);
        var form = new Form()
            .Turned(Stone, 36, Bent(0.12f, (0, -0.5f), (2.3f, -0.5f), (2.2f, 0.5f), (1.8f, 0.55f)))
            .Turned(Plaster, 36, [new(Radius(0.4f), 0.4f), new(Radius(7.9f), 7.9f)])
            .Add(new Form().Turned(Wood, 36, Bent(0.05f, (1.5f, 3.62f), (2.95f, 3.62f), (3, 3.9f), (1.5f, 3.9f))).Pictured(AsBoards), 0, 0, 0)
            .Turned(Roof, 36, Bent(0.09f, (1.1f, 7.85f), (1.52f, 7.8f), (1.5f, 8.05f), (1.42f, 8.9f), (1.05f, 9.6f), (0.5f, 10), (0, 10.1f)))
            .Tube(Bark, 10, _ => 0.13f, new(0, 8.8f, 1), new(0, 8.8f, 2.1f));
        const int struts = 10;
        for (var at = 0; at < struts; at++)
        {
            var (sine, cosine) = SinCos(Tau * at / struts);
            form.Tube(Bark, 6, _ => 0.06f, new(1.68f * sine, 2.6f, 1.68f * cosine), new(2.75f * sine, 3.66f, 2.75f * cosine));
        }
        form.Add(new Form().Slab(Stone, 0.2f, 0.05f, Arch(1.16f, 1.9f)).Add(new Form().Slab(Wood, 0.06f, 0.02f, Arch(0.82f, 1.68f)), 0, 0, 0.19f), 0, 0.45f, 1.7f);
        foreach (var (turn, high) in (ReadOnlySpan<(float, float)>)[(0, 5.3f), (1.8f, 2), (-1.7f, 5.2f), (3, 5.5f)])
            form.Add(new Form().Slab(Stone, 0.14f, 0.04f, Arch(0.6f, 0.9f)).Add(new Form().Slab("Window", 0.03f, 0.01f, Arch(0.38f, 0.68f)), 0, 0.09f, 0.135f),
                Matrix4x4.CreateRotationX(-Atan(0.65f / 7.9f)) * Matrix4x4.CreateTranslation(0, high, Radius(high + 0.4f) - 0.03f) * Matrix4x4.CreateRotationY(turn));
        return form;
    }

    /// <summary>Four sails round the z axis: a frame of laths with cloth on it.</summary>
    private static Form Sails(float length)
    {
        const float wide = 0.95f, from = 0.75f;
        var one = new Form().Add(new Form().Box(Bark, new(0.13f, length, 0.13f), 0.03f), 0, length / 2, 0)
            .Add(new Form().Box(Bark, new(0.06f, length - from, 0.06f), 0.015f), wide, (length + from) / 2, 0);
        for (var at = 0; at <= 5; at++) one.Add(new Form().Box(Bark, new(wide, 0.06f, 0.06f), 0.015f), wide / 2, from + 0.03f + (length - from - 0.06f) * at / 5, 0);
        one.Add(new Form().Net(Cloth, 9, 5, (row, column) =>
        {
            var (across, up) = (column / 4f, row / 8f);
            // The wind bellies it.
            return new(new(wide * across, from + (length - from) * up, 0.05f + 0.13f * Sin(PI * across) * (0.6f + 0.4f * Sin(PI * up))), new(across, up));
        }), 0, 0, 0);
        var form = new Form().Add(new Form().Lump(Roof, 6, _ => 0.27f, way => new(way.X, way.Y)), 0, 0, 0.06f);
        for (var at = 0; at < 4; at++) form.Add(one, Matrix4x4.CreateRotationY(0.22f) * Matrix4x4.CreateRotationZ(PI / 2 * at + 0.35f));
        return form;
    }

    /// <summary>A raft that floats in the air: boards in a frame over a glowing keel. Its top is at nought.</summary>
    private static Form Raft(float side)
    {
        const int boards = 5;
        var form = new Form().Add(new Form().Box(Teal, new(side, 0.34f, side), 0.11f), 0, -0.2f, 0);
        var wide = (side - 0.36f) / boards;
        for (var at = 0; at < boards; at++) form.Add(new Form().Box(Wood, new(wide - 0.03f, 0.1f, side - 0.36f), 0.025f, at), (at - 2) * wide, -0.05f, 0);
        return form.Add(Keel(0.62f), 0, -0.34f, 0);
    }

    private static Form Keel(float radius) => new Form()
        .Turned(Teal, 24, Bent(0.05f, (0, -0.62f), (0.12f * radius, -0.6f), (0.45f * radius, -0.36f), (0.6f * radius, -0.2f)))
        .Turned(Glow, 24, Bent(0.03f, (0.55f * radius, -0.22f), (0.82f * radius, -0.2f), (0.86f * radius, -0.1f), (0.6f * radius, -0.08f)))
        .Turned(Teal, 24, Bent(0.05f, (0.6f * radius, -0.1f), (radius, -0.08f), (1.15f * radius, 0.05f), (0, 0.05f)));

    /// <summary>A long beam to walk on that turns about its middle. Its top is at nought.</summary>
    private static Form Beam(float length, float wide)
    {
        const int boards = 19;
        var form = new Form().Add(new Form().Box(Teal, new(length, 0.34f, wide), 0.12f), 0, -0.2f, 0)
            .Turned(Teal, 32, Bent(0.09f, (0, -0.42f), (1.15f, -0.42f), (1.3f, -0.2f), (1.24f, -0.035f), (0, -0.035f)));
        var step = (length - 0.3f) / boards;
        for (var at = 0; at < boards; at++)
        {
            var x = (at - (boards - 1) / 2f) * step;
            if (Abs(x) > 0.95f) form.Add(new Form().Box(Wood, new(step - 0.03f, 0.1f, wide - 0.32f), 0.025f, at), x, -0.05f, 0);
        }
        form.Add(new Form().Turned(Wood, 32, Bent(0.03f, (0, -0.1f), (1.02f, -0.1f), (1.02f, 0.005f), (0, 0.005f))).Pictured(AsBoards), 0, 0, 0);
        return form.Add(Keel(1), 0, -0.4f, 0);
    }

    /// <summary>A board that sticks out of a wall along z, with a strut below it. Its top is at nought.</summary>
    private static Form Ledge() => new Form()
        .Add(new Form().Box(Wood, new(0.7f, 0.15f, 2), 0.035f, 1), -0.36f, -0.075f, 0.95f).Add(new Form().Box(Wood, new(0.7f, 0.15f, 2.06f), 0.035f, 4), 0.36f, -0.075f, 0.95f)
        .Add(new Form().Box(Bark, new(1.36f, 0.11f, 0.14f), 0.03f, 2), 0, -0.2f, 1.6f)
        .Tube(Bark, 7, _ => 0.07f, new(0.45f, -1.1f, 0), new(0.45f, -0.2f, 1.6f)).Tube(Bark, 7, _ => 0.07f, new(-0.45f, -1.1f, 0), new(-0.45f, -0.2f, 1.6f));

    /// <summary>A spring as high as one.</summary>
    private static Form Coil()
    {
        const float turns = 4.5f;
        return new Form().Tube(Metal, 8, _ => 0.055f, [.. Enumerable.Range(0, 73).Select(at => new Vector3(0.42f * Sin(Tau * turns * at / 72), at / 72f, 0.42f * Cos(Tau * turns * at / 72)))]);
    }

    /// <summary>Wood that is sawn out of boards lying beside each other, whatever shape it has: their picture goes through it from above.</summary>
    private static Vector2 AsBoards(Vector3 place, Vector2 picture) => new(place.X, place.Z + place.Y);

    /// <summary>The outline of a door or a window with a round top, its foot at nought.</summary>
    private static Vector2[] Arch(float wide, float high)
    {
        const int steps = 10;
        var radius = wide / 2;
        return [new(-radius, 0), new(radius, 0), .. Enumerable.Range(0, steps + 1).Select(step => new Vector2(radius * Cos(PI * step / steps), high - radius + radius * Sin(PI * step / steps)))];
    }

    /// <summary>An outline whose corners are round.</summary>
    internal static Vector2[] Bent(float round, params ReadOnlySpan<(float X, float Y)> corners)
    {
        const int steps = 4;
        var outline = new List<Vector2> { new(corners[0].X, corners[0].Y) };
        for (var at = 1; at + 1 < corners.Length; at++)
        {
            var (here, before, after) = (Point(corners[at]), Point(corners[at - 1]), Point(corners[at + 1]));
            var from = here + Vector2.Normalize(before - here) * Min(round, Vector2.Distance(before, here) * 0.45f);
            var to = here + Vector2.Normalize(after - here) * Min(round, Vector2.Distance(after, here) * 0.45f);
            for (var step = 0; step <= steps; step++)
            {
                var share = (float)step / steps;
                outline.Add(Vector2.Lerp(Vector2.Lerp(from, here, share), Vector2.Lerp(here, to, share), share));
            }
        }
        outline.Add(Point(corners[^1]));
        return [.. outline];

        static Vector2 Point((float X, float Y) corner) => new(corner.X, corner.Y);
    }
}
