// SPDX-License-Identifier: MIT OR Apache-2.0
using static System.MathF;

namespace Fluxion.SampleMaker.ThirdPerson;

/// <summary>The figure of the starter "third-person" in parts, each with nought where it hangs from another. It looks along -z.</summary>
internal static class HeroForms
{
    private const string Shell = "Shell", Joints = "Joints", Face = "Face", Eyes = "Eyes", Coral = "Coral", Glow = "Glow";
    /// <summary>Half the head's width, height and depth, and how high its middle is over the neck.</summary>
    private static readonly Vector3 Head = new(0.285f, 0.235f, 0.25f);
    private const float HeadMiddle = 0.2f;

    public static IEnumerable<(string Name, Form Form)> All()
    {
        yield return ("HeroHead", new Form().Add(Lump(Shell, Head, 3.2f), 0, HeadMiddle, 0)
            .Add(OnHead(Face, new(0, 0.015f), new(0.72f, 0.44f), 0.008f, 0.95f), 0, HeadMiddle, 0)
            .Add(Lump(Coral, new(0.045f, 0.085f, 0.085f), 2.4f), 0.285f, HeadMiddle, 0).Add(Lump(Coral, new(0.045f, 0.085f, 0.085f), 2.4f), -0.285f, HeadMiddle, 0)
            .Tube(Joints, 7, _ => 0.013f, new(0.29f, HeadMiddle, 0.01f), new(0.315f, 0.4f, 0.03f), new(0.335f, 0.53f, 0.065f))
            .Add(Lump(Glow, new(0.034f), 2), 0.337f, 0.545f, 0.068f));
        yield return ("HeroEyes", new Form().Add(OnHead(Eyes, new(-0.27f, 0), new(0.085f, 0.155f), 0.013f, 0.5f), Matrix4x4.Identity)
            .Add(OnHead(Eyes, new(0.27f, 0), new(0.085f, 0.155f), 0.013f, 0.5f), Matrix4x4.Identity));
        yield return ("HeroBody", new Form().Turned(Joints, 28, IslandForms.Bent(0.03f, (0, -0.045f), (0.12f, -0.03f), (0.15f, 0.06f), (0, 0.08f)))
            .Turned(Shell, 32, IslandForms.Bent(0.05f, (0.1f, 0.035f), (0.175f, 0.055f), (0.195f, 0.15f), (0.155f, 0.33f), (0.09f, 0.4f), (0, 0.41f)))
            .Tube(Coral, 12, _ => 0.055f, [.. Enumerable.Range(0, 33).Select(at => new Vector3(0.125f * Sin(Tau * at / 32), 0.385f + 0.012f * Cos(Tau * at / 32), 0.115f * Cos(Tau * at / 32)))])
            .Add(Lump(Glow, new(0.034f, 0.034f, 0.016f), 2), 0, 0.23f, -0.182f));
        // Two ends of the scarf, which hang from the back of the neck.
        yield return ("HeroScarf", new Form().Add(End(0.3f), Matrix4x4.CreateRotationZ(0.16f) * Matrix4x4.CreateTranslation(0.03f, 0, 0))
            .Add(End(0.23f), Matrix4x4.CreateRotationX(0.12f) * Matrix4x4.CreateRotationZ(-0.24f) * Matrix4x4.CreateTranslation(-0.03f, 0, 0.012f)));
        yield return ("HeroArm", new Form().Add(Lump(Shell, new(0.056f), 2), 0, 0, 0).Tube(Joints, 9, _ => 0.032f, new(0, 0, 0), new(0, -0.13f, -0.004f), new(0, -0.21f, -0.02f))
            .Add(Lump(Shell, new(0.058f, 0.066f, 0.06f), 2.3f), 0, -0.245f, -0.026f).Add(Lump(Shell, new(0.022f, 0.032f, 0.022f), 2), 0, -0.225f, -0.085f));
        yield return ("HeroLeg", new Form().Tube(Joints, 9, _ => 0.042f, new(0, 0.01f, 0), new(0, -0.16f, 0.006f), new(0, -0.31f, 0))
            .Turned(Coral, 18, IslandForms.Bent(0.02f, (0.05f, -0.29f), (0.082f, -0.28f), (0.078f, -0.21f), (0.04f, -0.2f)))
            .Add(Lump(Coral, new(0.083f, 0.066f, 0.125f), 2.7f), 0, -0.326f, -0.032f).Add(Lump(Joints, new(0.09f, 0.022f, 0.135f), 3.5f), 0, -0.378f, -0.034f));
    }

    private static Form End(float length) => new Form().Slab(Coral, 0.016f, 0.006f, [new(-0.032f, 0), new(-0.055f, -length), new(0, -length + 0.035f), new(0.055f, -length), new(0.032f, 0)]);

    /// <summary>How far out a box as round as a ball is each way: two is a ball, and more is more of a box.</summary>
    private static float Far(Vector3 way, Vector3 half, float square) =>
        Pow(Pow(Abs(way.X) / half.X, square) + Pow(Abs(way.Y) / half.Y, square) + Pow(Abs(way.Z) / half.Z, square), -1 / square);

    private static Form Lump(string surface, Vector3 half, float square) => new Form().Lump(surface, 10, way => Far(way, half, square), way => new(way.X, way.Y));

    /// <summary>A piece with round corners that lies on the front of the head.</summary>
    /// <param name="middle">Where it lies, as it is seen from the head's middle: to the figure's right and up, for each metre ahead.</param>
    /// <param name="lift">How far out of the head it stands.</param>
    /// <param name="flat">How much of it is even before it goes into the head at its rim.</param>
    private static Form OnHead(string surface, Vector2 middle, Vector2 half, float lift, float flat)
    {
        ReadOnlySpan<(float Out, float Lift)> rim = [(1, -0.012f), (1, 0.4f * lift), (float.Lerp(1, flat, 0.4f), 0.85f * lift), (flat, lift), (0.66f * flat, lift), (0.33f * flat, lift), (0, lift)];
        var rows = rim.ToArray();
        const int around = 40;
        return new Form().Net(surface, rows.Length, around + 1, (row, column) =>
        {
            // Seen from ahead, it goes round to the left: the figure's left is on the right then.
            var (sine, cosine) = SinCos(Tau * column / around);
            var corner = Pow(Pow(Abs(cosine), 3.2f) + Pow(Abs(sine), 3.2f), -1 / 3.2f);
            var at = middle + half * new Vector2(-cosine, sine) * corner * rows[row].Out;
            var way = Vector3.Normalize(new Vector3(at.X, at.Y, -1));
            return new(way * (Far(way, Head, 3.2f) + rows[row].Lift), new(at.X, at.Y));
        });
    }
}
