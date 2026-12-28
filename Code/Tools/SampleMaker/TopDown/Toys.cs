// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.TopDown.Solids;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>The little machine and the wind-up critters. All of them look along x, to the right of the picture, and stand on the point nought.</summary>
internal static class Toys
{
    private const uint Cream = 0xE6DDC8, Teal = 0x2B8C93, DeepTeal = 0x1C5B66, Rubber = 0x353A46, Glass = 0x16222C, Brass = 0xD2A14C, Iron = 0x4A505C;
    /// <summary>The lights of the machine, and those of the critters.</summary>
    private const uint Cyan = 0xA5FBFF, Amber = 0xFFCB45, Lime = 0xC8FF4A;

    /// <summary>What the machine rolls on. It looks the same from before and from behind.</summary>
    public static Model Cart() => new Model()
        .Add(point => Model.ColorOf(MathF.Sin(point.X * 1.05f) > 0.35f ? 0x23272Fu : Rubber), OnBothSides(Block(new(0, 23, 10), new(29, 8, 10), 8)), 0.15f)
        .Add(Iron, OnBothSides(Any(Roll(new(15, 0, 0), 0, 0, 0), Post(new(16, 23, 17), 4, 5, 2), Post(new(-16, 23, 17), 4, 5, 2), Post(new(0, 23, 17), 4, 5, 2))), 0.6f)
        .Add(DeepTeal, Block(new(0, 0, 14), new(24, 17, 8), 7), 0.4f)
        .Add(Brass, Any(Block(new(24, 0, 12), new(4, 13, 3), 2), Block(new(-24, 0, 12), new(4, 13, 3), 2)), 0.7f);

    /// <summary>The rest of it, which turns to where it aims. Its lights alone are drawn white, for the game to give them their color.</summary>
    public static Model Machine(uint lights = Cyan)
    {
        var head = Egg(new(-4, 0, 36), new(25, 24, 20));
        return new Model()
            .Add(Iron, Post(new(-2, 0, 18), 15, 10, 3), 0.6f)
            .Add(point => Model.ColorOf(MathF.Abs(point.Y) < 5 || point.Z < 29 ? Teal : MathF.Abs(point.Y) < 6.4f || point.Z < 30.4f ? DeepTeal : Cream), head, 0.4f)
            // Its face looks a little up, or it would not be seen from here.
            .Add(Glass, Both(Egg(new(-3, 0, 36.5f), new(26.4f, 24, 20.6f)), Egg(new(19, 0, 47), new(13, 21, 13))), 0.95f)
            .Add(lights, OnBothSides(Both(Egg(new(-3, 0, 36.5f), new(27.4f, 25, 21.6f)), Egg(new(15, 8.5f, 51), new(6.4f, 4.6f, 12)))), shines: true)
            .Add(Teal, OnBothSides(Egg(new(-5, 23, 35), new(10, 5, 10))), 0.5f)
            .Add(Brass, Any(Rod(new(8, 0, 25), new(40, 0, 25), 6, 6), Ring(new(41, 0, 25), Vector3.UnitX, 5.8f, 2.8f), Ring(new(29, 0, 25), Vector3.UnitX, 5.8f, 1.8f)), 0.85f)
            .Add(Iron, Rod(new(-18, 12, 48), new(-23, 15, 68), 1.5f), 0.5f)
            .Add(lights, Ball(new(-23.5f, 15.2f, 70), 3.8f), shines: true);
    }

    /// <summary>Small and quick.</summary>
    public static Model Mouse()
    {
        var body = Melted(10, Egg(new(-5, 0, 14), new(24, 16, 14)), Rod(new(8, 0, 12), new(25, 0, 9), 9, 3.4f));
        return new Model()
            .Add(point => Model.ColorOf(MathF.Abs(point.Y) < 3.5f && point.X < 14 ? 0xF8DDAEu : MathF.Abs(point.Z - 9) < 1.2f ? 0xA8441Fu : 0xEE7431u), body, 0.5f)
            .Add(0xEE7431, OnBothSides(Egg(new(3, 14, 25), new(4.5f, 10, 10))), 0.4f)
            .Add(0xF7B98F, OnBothSides(Egg(new(6, 14, 25), new(3.2f, 7, 7))), 0.2f)
            .Add(0x3B2420, Ball(new(28, 0, 9.5f), 3.6f), 0.8f)
            .Add(Amber, OnBothSides(Ball(new(16.5f, 6.8f, 17), 3.3f)), shines: true)
            .Add(0x3A3038, OnBothSides(Any(Egg(new(9, 13, 5), new(7, 4, 6)), Egg(new(-14, 14, 5), new(8, 4, 6)))), 0.3f)
            .Add(0x4A3A3A, Any(Rod(new(-27, 0, 9), new(-38, 4, 7), 1.7f), Rod(new(-38, 4, 7), new(-46, -3, 9), 1.7f, 1.2f)), 0.4f)
            .Add(Brass, Post(new(-9, 0, 24), 3.4f, 9, 1), 0.8f);
    }

    /// <summary>Slow, and hard to break.</summary>
    public static Model Tortoise()
    {
        var shell = Both(Egg(new(-2, 0, 8), new(41, 37, 36)), Above(9));
        return new Model()
            .Add(point => Model.ColorOf(IsSeam(new(point.X + 2, point.Y)) ? 0xE0A748u : 0xC5312Eu), shell, 0.55f)
            .Add(0x8C5A30, Both(Egg(new(-2, 0, 8), new(45, 41, 9)), Any(Above(2))), 0.4f)
            .Add(0xD9824A, Any(Egg(new(47, 0, 17), new(14, 12, 11)), Rod(new(34, 0, 12), new(46, 0, 16), 7)), 0.3f)
            .Add(Amber, OnBothSides(Ball(new(54, 7, 22), 3.8f)), shines: true)
            .Add(0xD9824A, OnBothSides(Any(Egg(new(25, 34, 6), new(12, 10, 7)), Egg(new(-27, 33, 6), new(12, 10, 7)), Egg(new(-46, 0, 7), new(8, 5, 5)))), 0.3f)
            .Add(Brass, Post(new(-2, 0, 40), 4.5f, 12, 1.5f), 0.8f);

        // A ring of plates around one in the middle.
        static bool IsSeam(Vector2 at)
        {
            const int plates = 6;
            var (away, turn) = (at.Length(), MathF.Atan2(at.Y, at.X) / MathF.Tau * plates);
            return MathF.Abs(away - 17) < 1.8f || away > 17 && MathF.Abs(turn - MathF.Round(turn)) * MathF.Tau / plates * away < 1.6f;
        }
    }

    /// <summary>Keeps away and spits. Its throat swells before it does.</summary>
    public static Model Toad()
    {
        var spots = (ReadOnlySpan<Vector3>)[new(-14, 4, 6), new(-4, -12, 5), new(-20, -10, 4), new(2, 6, 4), new(-8, 17, 4)];
        var places = spots.ToArray();
        return new Model()
            .Add(point => Model.ColorOf(Array.Exists(places, spot => Vector2.Distance(new(point.X, point.Y), new(spot.X, spot.Y)) < spot.Z) ? 0x7E2350u : 0xC2427Bu),
                Melted(8, Egg(new(-6, 0, 16), new(25, 25, 17)), Egg(new(10, 0, 15), new(18, 21, 12))), 0.4f)
            .Add(Lime, Egg(new(19, 0, 9), new(12, 13, 8)), shines: true)
            .Add(0xC2427B, OnBothSides(Ball(new(11, 14, 27), 8.4f)), 0.4f)
            .Add(Amber, OnBothSides(Egg(new(15.5f, 15, 30), new(5.6f, 5.6f, 6))), shines: true)
            .Add(0x2A1420, OnBothSides(Egg(new(19.4f, 15.6f, 32.4f), new(2.4f, 1.8f, 4))), 0.9f)
            .Add(0xA83268, OnBothSides(Any(Egg(new(-15, 25, 8), new(16, 9, 9)), Egg(new(-2, 31, 3.5f), new(10, 5, 3.5f)), Egg(new(20, 23, 4), new(9, 6, 4)))), 0.35f)
            .Add(Brass, Post(new(-14, 0, 29), 3.8f, 10, 1), 0.8f);
    }

    /// <summary>The key in the back of each of them, lying flat, as it is seen from above. It turns by itself.</summary>
    public static Model Key()
    {
        var loops = Any(Ring(new(11, 0, 6), Vector3.UnitZ, 7.4f, 2.9f), Ring(new(-11, 0, 6), Vector3.UnitZ, 7.4f, 2.9f));
        return new Model().Add(0xE8B452, Any(loops, Post(new(0, 0, 0), 4.6f, 11, 2)), 0.9f);
    }
}
