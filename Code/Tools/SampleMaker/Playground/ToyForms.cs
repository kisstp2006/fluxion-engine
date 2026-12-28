// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static System.MathF;
using static Fluxion.SampleMaker.ThirdPerson.IslandForms;

namespace Fluxion.SampleMaker.Playground;

/// <summary>What falls, rolls and swings in the starter "physics". Each has nought in its middle, where the physics has it too, but for what
/// turns on a hinge.</summary>
internal static class ToyForms
{
    // The surfaces, which the scenes give materials to by their names. What is one colour as a whole is called Paint.
    internal const string Paint = "Paint", Wood = "Wood", Dark = "Dark", Coral = "Coral", Yellow = "Yellow", Blue = "Blue", Cream = "Cream", Steel = "Steel", Brass = "Brass", Rubber = "Rubber", Ink = "Ink";

    public static IEnumerable<(string Name, Form Form)> All()
    {
        yield return ("Domino", new Form().Box(Paint, new(0.26f, 0.5f, 0.07f), 0.014f));
        yield return ("Brick", new Form().Box(Paint, new(0.5f, 0.25f, 0.25f), 0.022f));
        yield return ("Half brick", new Form().Box(Paint, new(0.25f, 0.25f, 0.25f), 0.022f));
        yield return ("Block", new Form().Box(Paint, new(0.4f, 0.26f, 0.46f), 0.03f));
        yield return ("Cube", new Form().Box(Paint, new(0.4f, 0.4f, 0.4f), 0.035f));
        yield return ("Pillar", new Form().Turned(Paint, 28, Bent(0.02f, (0, -0.25f), (0.14f, -0.25f), (0.14f, -0.19f), (0.115f, -0.17f), (0.115f, 0.17f), (0.14f, 0.19f), (0.14f, 0.25f), (0, 0.25f))));
        yield return ("Plate", new Form().Box(Wood, new(1.4f, 0.1f, 1.4f), 0.025f));
        yield return ("Roof", new Form().Add(new Form().Turned(Paint, 4, Bent(0.05f, (0, -0.2f), (1.06f, -0.2f), (1.06f, -0.12f), (0.06f, 0.5f), (0, 0.5f)), isFlat: true), Matrix4x4.CreateRotationY(PI / 4)));
        yield return ("Ball", Ball());
        yield return ("Crate", Crate(0.6f, 0.075f));
        yield return ("Skittle", new Form()
            .Turned(Wood, 24, Bent(0.03f, (0, -0.28f), (0.07f, -0.28f), (0.105f, -0.12f), (0.045f, 0.1f)))
            .Turned(Coral, 24, Bent(0.004f, (0.04f, 0.075f), (0.062f, 0.085f), (0.055f, 0.13f), (0.036f, 0.135f)))
            .Turned(Wood, 24, Bent(0.03f, (0.045f, 0.1f), (0.042f, 0.15f), (0.064f, 0.215f), (0.045f, 0.28f), (0, 0.28f))));
        yield return ("Link", new Form().Tube(Paint, 10, _ => 0.03f, [.. Enumerable.Range(0, 33).Select(at =>
        {
            var (sine, cosine) = SinCos(Tau * at / 32);
            return new Vector3(0.07f * cosine, 0.07f * sine + 0.085f * Sign(sine) * Min(1, 6 * Abs(sine)), 0);
        })]));
        yield return ("Iron ball", new Form().Lump(Paint, 12, _ => 0.36f, way => new(way.X, way.Y))
            .Turned(Yellow, 40, Bent(0.01f, (0.33f, -0.045f), (0.372f, -0.04f), (0.372f, 0.04f), (0.33f, 0.045f)))
            .Turned(Paint, 20, Bent(0.015f, (0.12f, 0.3f), (0.12f, 0.37f), (0.05f, 0.4f), (0, 0.4f))));
        yield return ("Bell", new Form()
            .Turned(Paint, 32, Bent(0.02f, (0.13f, -0.15f), (0.19f, -0.17f), (0.185f, -0.13f), (0.13f, -0.04f), (0.11f, 0.08f), (0.06f, 0.14f), (0, 0.145f)))
            .Turned(Paint, 32, Bent(0.02f, (0.165f, -0.14f), (0.115f, -0.05f), (0.09f, 0.06f), (0.05f, 0.1f)).Reverse().ToArray())
            .Add(new Form().Lump(Ink, 5, _ => 0.045f, way => new(way.X, way.Y)), 0, -0.17f, 0).Tube(Ink, 8, _ => 0.012f, new(0, 0.1f, 0), new(0, -0.16f, 0))
            .Tube(Ink, 8, _ => 0.01f, new(0, 0.14f, 0), new(0, 0.44f, 0)));
        foreach (var part in Cart()) yield return part;
        foreach (var part in Doll()) yield return part;
        yield return ("Peg", Peg());
        yield return ("Door", Door());
        yield return ("Turnstile", Turnstile());
        yield return ("Arm", Arm());
        yield return ("Blades", Blades());
    }

    /// <summary>Points of a circle, the last where the first is.</summary>
    internal static IEnumerable<Vector2> Around(float radius, int steps) => Enumerable.Range(0, steps + 1).Select(at => new Vector2(radius * Cos(Tau * at / steps), radius * Sin(Tau * at / steps)));

    /// <summary>A ball with a stripe round it, so that one sees how it rolls.</summary>
    private static Form Ball()
    {
        const int steps = 9;
        const float half = 0.16f, stripe = 0.34f;
        Vector2[] Part(float from, float to) => [.. Enumerable.Range(0, steps + 1).Select(step =>
        {
            var (sine, cosine) = SinCos(float.Lerp(from, to, (float)step / steps));
            return new Vector2(Max(half * cosine, 0), half * sine);
        })];
        return new Form().Turned(Paint, 40, Part(-PI / 2, -stripe)).Turned("Stripe", 40, Part(-stripe, stripe)).Turned(Paint, 40, Part(stripe, PI / 2));
    }

    /// <summary>A box of boards in a frame.</summary>
    private static Form Crate(float side, float beam)
    {
        var form = new Form();
        const int boards = 4;
        var (inner, wide) = (side - 0.05f, (side - 0.05f) / boards);
        for (var at = 0; at < boards; at++) form.Add(new Form().Box(Wood, new(inner, wide - 0.012f, inner), 0.012f, at), 0, (at - (boards - 1) / 2f) * wide, 0);
        var far = (side - beam) / 2;
        foreach (var one in (ReadOnlySpan<int>)[-1, 1])
            foreach (var other in (ReadOnlySpan<int>)[-1, 1])
            {
                form.Add(new Form().Box(Paint, new(side, beam, beam), 0.014f, one), 0, one * far, other * far);
                form.Add(new Form().Box(Paint, new(beam, side, beam), 0.014f, other), one * far, 0, other * far);
                form.Add(new Form().Box(Paint, new(beam, beam, side), 0.014f, one), one * far, other * far, 0);
            }
        return form;
    }

    /// <summary>A little car that goes along -z, and one of its wheels, which turns about x.</summary>
    private static IEnumerable<(string, Form)> Cart()
    {
        yield return ("Cart", new Form()
            .Add(new Form().Box(Coral, new(0.5f, 0.17f, 1.16f), 0.06f), 0, 0, 0)
            .Add(new Form().Box(Coral, new(0.46f, 0.17f, 0.42f), 0.07f), 0, 0.13f, -0.32f)
            .Add(new Form().Box(Coral, new(0.46f, 0.26f, 0.12f), 0.05f), 0, 0.17f, 0.42f)
            .Add(new Form().Box(Cream, new(0.12f, 0.02f, 0.44f), 0.009f), 0, 0.212f, -0.32f)
            .Add(new Form().Box(Dark, new(0.54f, 0.08f, 0.06f), 0.025f), 0, -0.05f, -0.6f).Add(new Form().Box(Dark, new(0.54f, 0.08f, 0.06f), 0.025f), 0, -0.05f, 0.6f)
            .Add(Lamp(), new Vector3(0.15f, 0.12f, -0.52f).To()).Add(Lamp(), new Vector3(-0.15f, 0.12f, -0.52f).To())
            // Who drives, and what they hold on to.
            .Turned(Blue, 24, Bent(0.06f, (0, 0.05f), (0.13f, 0.05f), (0.1f, 0.34f), (0, 0.36f)))
            .Add(new Form().Lump(Wood, 8, _ => 0.12f, way => new(way.X, way.Y)), 0, 0.44f, 0)
            .Turned(Yellow, 24, Bent(0.02f, (0.05f, 0.455f), (0.135f, 0.46f), (0.12f, 0.53f), (0.06f, 0.58f), (0, 0.585f)))
            .Add(new Form().Lump(Ink, 4, _ => 0.016f, _ => default), 0.045f, 0.435f, -0.112f).Add(new Form().Lump(Ink, 4, _ => 0.016f, _ => default), -0.045f, 0.435f, -0.112f)
            .Add(new Form().Tube(Ink, 8, _ => 0.016f, [.. Around(0.085f, 24).Select(at => new Vector3(at.X, at.Y, 0))]), Matrix4x4.CreateRotationX(-0.9f) * Matrix4x4.CreateTranslation(0, 0.27f, -0.16f)));
        yield return ("Wheel", new Form().Add(new Form()
                .Turned(Rubber, WheelSides, Bent(0.03f, (0.13f, -0.065f), (0.19f, -0.065f), (0.21f, -0.03f), (0.21f, 0.03f), (0.19f, 0.065f), (0.13f, 0.065f)))
                .Turned(Yellow, 32, Bent(0.02f, (0, -0.05f), (0.135f, -0.05f), (0.135f, 0.05f), (0, 0.05f)))
                .Turned(Cream, 24, Bent(0.01f, (0, -0.07f), (0.045f, -0.07f), (0.045f, 0.07f), (0, 0.07f)))
                .Add(Spokes(0.055f), Matrix4x4.Identity).Add(Spokes(-0.055f), Matrix4x4.Identity),
            OnItsAxle));
        yield return ("Wheel wall", new Form().Add(StandParts.Wall(WheelSides, (0, -0.06f), (0.21f, -0.06f), (0.21f, 0.06f), (0, 0.06f)), OnItsAxle));
    }

    private const int WheelSides = 36;
    // With one of its flats below, so that it stands still.
    private static readonly Matrix4x4 OnItsAxle = Matrix4x4.CreateRotationY(PI / WheelSides) * Matrix4x4.CreateRotationZ(PI / 2);

    private static Form Lamp() => new Form().Add(new Form().Turned(Yellow, 16, Bent(0.015f, (0, -0.02f), (0.055f, -0.02f), (0.05f, 0.03f), (0, 0.035f))), Matrix4x4.CreateRotationX(-PI / 2));

    private static Form Spokes(float high)
    {
        const int count = 5;
        var form = new Form();
        for (var at = 0; at < count; at++) form.Add(new Form().Turned(Cream, 12, [new(0, -0.012f), new(0.02f, -0.012f), new(0.02f, 0.012f), new(0, 0.012f)]), 0.09f * Cos(Tau * at / count), high, 0.09f * Sin(Tau * at / count));
        return form;
    }

    /// <summary>A figure of turned wood in eleven parts, as painters pose them. Limbs go up from below, their middle at nought; it looks along +z.</summary>
    private static IEnumerable<(string, Form)> Doll()
    {
        yield return ("Doll hips", new Form().Add(Egg(Wood, new(0.135f, 0.095f, 0.1f)), 0, 0, 0));
        yield return ("Doll chest", new Form().Add(Egg(Wood, new(0.165f, 0.18f, 0.115f)), 0, 0, 0).Add(Egg(Dark, new(0.07f)), 0, -0.19f, 0).Add(Egg(Dark, new(0.045f)), 0, 0.2f, 0)
            .Turned(Coral, 32, Bent(0.008f, (0.13f, 0.04f), (0.168f, 0.045f), (0.166f, 0.085f), (0.13f, 0.09f))));
        yield return ("Doll head", new Form().Add(Egg(Wood, new(0.105f, 0.135f, 0.115f)), 0, 0, 0));
        yield return ("Doll upper arm", Limb(0.25f, 0.05f, 0.04f));
        yield return ("Doll lower arm", Limb(0.24f, 0.034f, 0.044f).Add(Egg(Wood, new(0.04f, 0.062f, 0.03f)), 0, -0.165f, 0));
        yield return ("Doll upper leg", Limb(0.32f, 0.056f, 0.072f));
        yield return ("Doll lower leg", Limb(0.32f, 0.036f, 0.056f).Add(Egg(Wood, new(0.05f, 0.04f, 0.105f)), 0, -0.19f, 0.045f));
    }

    private static Form Egg(string surface, Vector3 half) => new Form().Lump(surface, 9, way => 1 / (way / half).Length(), way => new(1.4f * way.Y, 0.3f * way.X));

    /// <summary>A turned stick that swells in its upper half, with a ball at its upper end, where it hangs from the next.</summary>
    private static Form Limb(float length, float below, float above) => new Form()
        .Turned(Wood, 20, Bent(0.03f, (0, -length / 2), (below, -length / 2 + 0.02f), (above, length / 5), (0.5f * above, length / 2 - 0.02f), (0, length / 2 - 0.02f)))
        .Add(Egg(Dark, new(0.042f)), 0, length / 2, 0);

    /// <summary>A peg with a hat, whose peak shows where it looks: along -z. Its foot is at nought.</summary>
    private static Form Peg() => new Form()
        .Turned(Blue, 32, Bent(0.05f, (0, 0), (0.21f, 0), (0.2f, 0.12f), (0.12f, 0.56f), (0, 0.6f)))
        .Turned(Cream, 32, Bent(0.01f, (0.15f, 0.2f), (0.198f, 0.2f), (0.186f, 0.26f), (0.15f, 0.26f)))
        .Add(new Form().Lump(Wood, 10, _ => 0.175f, way => new(way.X, 0.4f * way.Y)), 0, 0.72f, 0)
        .Turned(Coral, 32, Bent(0.03f, (0.1f, 0.755f), (0.188f, 0.76f), (0.17f, 0.86f), (0.08f, 0.93f), (0, 0.935f)))
        .Add(new Form().Lump(Coral, 7, way => 1 / (way / new Vector3(0.13f, 0.018f, 0.13f)).Length(), way => new(way.X, way.Y)), 0, 0.768f, -0.14f)
        .Add(new Form().Lump(Yellow, 5, _ => 0.032f, _ => default), 0, 0.94f, 0)
        .Add(new Form().Lump(Ink, 5, _ => 0.023f, _ => default), 0.06f, 0.71f, -0.158f).Add(new Form().Lump(Ink, 5, _ => 0.023f, _ => default), -0.06f, 0.71f, -0.158f);

    /// <summary>A door with two panels: its hinge is at nought, and it reaches to +x.</summary>
    private static Form Door()
    {
        var form = new Form().Add(new Form().Box(Coral, new(0.96f, 1.6f, 0.06f), 0.016f), 0.5f, 0.82f, 0);
        foreach (var (high, tall) in (ReadOnlySpan<(float, float)>)[(0.46f, 0.6f), (1.2f, 0.62f)])
            foreach (var side in (ReadOnlySpan<int>)[-1, 1]) form.Add(new Form().Box(Cream, new(0.7f, tall, 0.02f), 0.008f), 0.5f, high, side * 0.032f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Add(new Form().Lump(Brass, 6, _ => 0.05f, way => new(way.X, way.Y)), 0.88f, 0.83f, side * 0.075f);
        foreach (var high in (ReadOnlySpan<float>)[0.25f, 1.4f]) form.Tube(Brass, 10, _ => 0.03f, new(0, high - 0.08f, 0), new(0, high + 0.08f, 0));
        return form;
    }

    /// <summary>A post with four paddles that turns about y, its foot at nought.</summary>
    private static Form Turnstile()
    {
        var form = new Form().Turned(Blue, 28, Bent(0.03f, (0, 0.1f), (0.13f, 0.1f), (0.11f, 0.66f), (0, 0.66f)))
            .Turned(Yellow, 24, Bent(0.04f, (0.03f, 0.64f), (0.14f, 0.66f), (0.12f, 0.76f), (0, 0.8f)));
        for (var at = 0; at < 4; at++)
            form.Add(new Form().Add(new Form().Box(Blue, new(1, 0.07f, 0.07f), 0.02f), 0.55f, 0.52f, 0).Add(new Form().Box(at % 2 == 0 ? Yellow : Cream, new(0.86f, 0.3f, 0.045f), 0.018f), 0.62f, 0.32f, 0), 0, 0, 0, PI / 2 * at);
        return form;
    }

    /// <summary>The arm of the catapult: its hinge at nought, its long end with the cup to -x.</summary>
    private static Form Arm()
    {
        var form = new Form().Add(new Form().Box(Wood, new(2.3f, 0.09f, 0.26f), 0.025f), -0.75f, 0, 0)
            .Add(new Form().Tube(Dark, 14, _ => 0.05f, new(0, 0, -0.34f), new(0, 0, 0.34f)), Matrix4x4.Identity)
            .Add(new Form().Box(Steel, new(0.3f, 0.3f, 0.36f), 0.05f), 0.3f, -0.08f, 0);
        return form.Add(new Form().Turned(Yellow, 32, Bent(0.02f, (0, -0.02f), (0.23f, -0.02f), (0.25f, 0.14f), (0.21f, 0.14f), (0.19f, 0.03f), (0, 0.03f))), -1.62f, 0.05f, 0);
    }

    /// <summary>What moves the air: six blades about z.</summary>
    private static Form Blades()
    {
        var form = new Form().Add(new Form().Turned(Yellow, 24, Bent(0.04f, (0, -0.06f), (0.12f, -0.06f), (0.1f, 0.08f), (0, 0.12f))), Matrix4x4.CreateRotationX(PI / 2));
        const int count = 6;
        for (var at = 0; at < count; at++)
            form.Add(new Form().Box(Cream, new(0.2f, 0.42f, 0.018f), 0.008f), Matrix4x4.CreateRotationY(0.6f) * Matrix4x4.CreateTranslation(0, 0.31f, 0) * Matrix4x4.CreateRotationZ(Tau * at / count));
        return form;
    }

    internal static Matrix4x4 To(this Vector3 place) => Matrix4x4.CreateTranslation(place);
}
