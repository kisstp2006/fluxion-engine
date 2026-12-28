// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static System.MathF;
using static Fluxion.SampleMaker.Playground.ToyForms;
using static Fluxion.SampleMaker.ThirdPerson.IslandForms;

namespace Fluxion.SampleMaker.Playground;

/// <summary>What the stands of the starter "physics" are built of and does not move. Each has nought where its stand has it, on the floor.</summary>
internal static class StandParts
{
    public static IEnumerable<(string Name, Form Form)> All()
    {
        yield return ("Domino stair", DominoStair());
        yield return ("Kerbs", Kerbs(5.7f, 4.2f));
        yield return ("Bump", new Form().Add(new Form().Turned(Paint, 24, Bent(0.02f, (0, -0.55f), (0.14f, -0.55f), (0.14f, 0.55f), (0, 0.55f))), Matrix4x4.CreateRotationX(PI / 2)));
        yield return ("Plate for crates", new Form().Turned(Steel, 40, Bent(0.01f, (0, 0), (0.5f, 0), (0.485f, 0.012f), (0.42f, 0.012f))).Turned(Paint, 40, Bent(0.004f, (0.425f, 0.008f), (0.42f, 0.018f), (0, 0.018f))));
        yield return ("Lamp", new Form().Turned(Dark, 20, Bent(0.02f, (0, 0), (0.13f, 0), (0.11f, 0.06f), (0.035f, 0.07f), (0.035f, 0.86f), (0.09f, 0.9f), (0, 0.9f))));
        yield return ("Bulb", new Form().Lump(Paint, 8, _ => 0.13f, way => new(way.X, way.Y)));
        yield return ("Cannon", Cannon());
        yield return ("Thin wall", ThinWall());
        yield return ("Catcher", Tray(1.5f, 0.9f, 0.62f, Blue, Rubber));
        yield return ("Door frame", DoorFrame());
        yield return ("Ring", Ring(1.32f, 0.2f));
        yield return ("Ring wall", Wall(40, (1.37f, 0), (1.37f, 0.2f), (1.27f, 0.2f), (1.27f, 0)));
        yield return ("Post", new Form().Turned(Blue, 24, Bent(0.02f, (0, 0), (0.17f, 0), (0.15f, 0.07f), (0.055f, 0.1f), (0.055f, 0.62f), (0, 0.62f))));
        yield return ("Eye", new Form().Add(new Form().Box(Blue, new(0.24f, 0.24f, 0.34f), 0.05f), Matrix4x4.Identity)
            .Add(new Form().Turned(Steel, 20, Bent(0.01f, (0, 0), (0.08f, 0), (0.08f, 0.05f), (0.045f, 0.05f), (0.045f, 0.02f), (0, 0.02f))), Matrix4x4.CreateRotationX(-PI / 2) * Matrix4x4.CreateTranslation(0, 0, -0.16f)));
        yield return ("Laser post", new Form().Add(new Form().Box(Dark, new(0.16f, 0.82f, 0.16f), 0.03f), 0, 0.41f, 0).Add(new Form().Box(Yellow, new(0.17f, 0.1f, 0.17f), 0.02f), 0, 0.64f, 0));
        yield return ("Chute", Chute());
        yield return ("Gate", new Form().Box(Paint, new(1.46f, 0.36f, 0.06f), 0.02f));
        yield return ("Trough", Tray(2.5f, 0.75f, 0.3f, Yellow, Wood));
        yield return ("Catapult frame", CatapultFrame());
        yield return ("Basket", Basket());
        yield return ("Basket wall", Wall(20, (0.45f, 0), (0.51f, 0.62f), (0.47f, 0.62f), (0.41f, 0.03f), (0, 0.03f)));
        yield return ("Height board", HeightBoard());
        yield return ("Landing", new Form().Add(new Form().Box(Wood, new(2.8f, 0.08f, 0.7f), 0.02f), 0, 0.04f, 0));
        yield return ("Buffer", new Form().Box(Coral, new(2.6f, 0.18f, 0.14f), 0.05f));
        yield return ("Bar", new Form().Box(Paint, new(2.8f, 0.09f, 0.5f), 0.03f));
        yield return ("Slide", Slide());
        yield return ("Swing frame", SwingFrame());
        yield return ("Stairs", Stairs());
        yield return ("Zone frame", ZoneFrame());
        yield return ("Fan housing", FanHousing());
        yield return ("Lanes", Lanes());
        yield return ("Flag", new Form().Add(new Form().Slab(Yellow, 0.02f, 0.006f, new(0.02f, 0), new(0.62f, 0.2f), new(0.02f, 0.4f)), 0, 0, -0.01f));
        yield return ("Flag pole", new Form().Turned(Dark, 20, Bent(0.02f, (0, 0), (0.15f, 0), (0.13f, 0.06f), (0.03f, 0.08f), (0.03f, 1.7f), (0, 1.7f))).Add(new Form().Lump(Coral, 6, _ => 0.06f, way => new(way.X, way.Y)), 0, 1.72f, 0));
        yield return ("Rod", new Form().Tube(Paint, 8, _ => 0.012f, new(0, 0, 0), new(0, 0, -1)));
        yield return ("Ball rack", Rack());
    }

    /// <summary>Boards on edge round a rectangle.</summary>
    private static Form Kerbs(float wide, float deep)
    {
        const float high = 0.24f, thick = 0.09f;
        var form = new Form();
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            form.Add(new Form().Box(Wood, new(wide, high, thick), 0.025f, side), 0, high / 2 - 0.02f, side * deep / 2);
            form.Add(new Form().Box(Wood, new(thick, high, deep), 0.025f, 3 * side), side * wide / 2, high / 2 - 0.02f, 0);
            foreach (var end in (ReadOnlySpan<int>)[-1, 1]) form.Add(new Form().Turned(Coral, 20, Bent(0.03f, (0, 0), (0.085f, 0), (0.085f, 0.3f), (0, 0.32f))), side * wide / 2, 0, end * deep / 2);
        }
        return form;
    }

    /// <summary>Four steps up to the left, and the bows the bell hangs from.</summary>
    private static Form DominoStair()
    {
        const float rise = 0.09f, tread = 0.52f, right = 0.48f, deep = 0.62f, back = -1.1f, beam = 1.26f;
        const int steps = 4;
        var form = new Form();
        for (var step = 0; step < steps; step++)
        {
            var length = step == steps - 1 ? 0.95f : tread;
            form.Add(new Form().Box(step % 2 == 0 ? Yellow : Cream, new(length, rise * (step + 1), deep), 0.012f), right - tread * step - length / 2, rise * (step + 1) / 2, back);
        }
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Add(new Form().Turned(Dark, 18, Bent(0.02f, (0, 0), (0.12f, 0), (0.1f, 0.05f), (0.035f, 0.07f), (0.035f, beam), (0, beam))), -2.32f, 0, back + side * 0.42f);
        return form.Add(new Form().Tube(Dark, 12, _ => 0.04f, new(0, 0, -0.5f), new(0, 0, 0.5f)), -2.32f, beam, back);
    }

    /// <summary>A barrel on a block that shoots to +x, its mouth at 0.45 beyond nought and 0.4 high.</summary>
    private static Form Cannon()
    {
        var barrel = new Form().Turned(Blue, 32, Bent(0.03f, (0, -0.5f), (0.15f, -0.48f), (0.2f, -0.3f), (0.18f, 0.3f), (0.17f, 0.36f)))
            .Turned(Yellow, 32, Bent(0.02f, (0.16f, 0.3f), (0.22f, 0.31f), (0.22f, 0.44f), (0.14f, 0.45f)))
            .Turned(Rubber, 32, [new(0.15f, 0.45f), new(0.13f, 0.2f), new(0, 0.2f)]);
        return new Form().Add(barrel, Matrix4x4.CreateRotationZ(-PI / 2) * Matrix4x4.CreateTranslation(0, 0.4f, 0))
            .Add(new Form().Box(Wood, new(0.6f, 0.2f, 0.5f), 0.03f), 0, 0.1f, 0).Add(new Form().Box(Dark, new(0.4f, 0.12f, 0.36f), 0.03f), 0, 0.23f, 0);
    }

    /// <summary>A thin board on two feet that stands across x.</summary>
    private static Form ThinWall()
    {
        var form = new Form().Add(new Form().Box(Paint, new(0.04f, 0.86f, 0.96f), 0.012f), 0, 0.48f, 0);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Add(new Form().Box(Dark, new(0.5f, 0.07f, 0.09f), 0.025f), 0, 0.035f, side * 0.38f).Add(new Form().Box(Dark, new(0.075f, 0.96f, 0.05f), 0.018f), 0, 0.5f, side * 0.5f);
        return form;
    }

    /// <summary>A low box without a lid.</summary>
    private static Form Tray(float wide, float deep, float high, string sides, string floor)
    {
        const float thick = 0.07f;
        var form = new Form().Add(new Form().Box(floor, new(wide, 0.05f, deep), 0.015f), 0, 0.03f, 0);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Add(new Form().Box(sides, new(wide + thick, high, thick), 0.025f), 0, high / 2, side * deep / 2).Add(new Form().Box(sides, new(thick, high, deep), 0.025f), side * wide / 2, high / 2, 0);
        return form;
    }

    /// <summary>Two posts and a beam for a door that is a metre wide, whose hinge is at nought.</summary>
    private static Form DoorFrame()
    {
        const float high = 1.78f;
        var form = new Form();
        foreach (var at in (ReadOnlySpan<float>)[-0.13f, 1.12f])
            form.Add(new Form().Box(Wood, new(0.16f, high, 0.2f), 0.025f, at), at, high / 2, 0).Add(new Form().Box(Dark, new(0.3f, 0.09f, 0.62f), 0.03f), at, 0.045f, 0);
        return form.Add(new Form().Box(Wood, new(1.56f, 0.17f, 0.24f), 0.03f, 2), 0.495f, high + 0.06f, 0);
    }

    /// <summary>A round kerb.</summary>
    private static Form Ring(float radius, float high)
    {
        const float half = 0.05f;
        return new Form().Turned(Wood, 56, Bent(0.02f, (radius + half, -0.02f), (radius + half, high), (radius - half, high), (radius - half, -0.02f)))
            .Turned(Yellow, 56, Bent(0.004f, (radius + half - 0.01f, high * 0.4f), (radius + half + 0.006f, high * 0.4f), (radius + half + 0.006f, high * 0.7f), (radius + half - 0.01f, high * 0.7f)));
    }

    /// <summary>Two lanes beside each other that go down to +z: a narrow one on the left, a wide one on the right.</summary>
    private static Form Chute()
    {
        var form = new Form().Add(new Form().Box(Wood, new(2.4f, 0.08f, ChuteLength), 0.02f), OnChute(0, -0.04f, 0));
        foreach (var (at, thick) in (ReadOnlySpan<(float, float)>)[(-1.2f, 0.07f), (-0.46f, 0.07f), (1.2f, 0.07f)])
            form.Add(new Form().Box(Coral, new(thick, 0.26f, ChuteLength), 0.025f), OnChute(at, 0.06f, 0));
        form.Add(new Form().Box(Coral, new(2.47f, 0.42f, 0.07f), 0.025f), OnChute(0, 0.13f, -ChuteLength / 2));
        foreach (var (x, z) in (ReadOnlySpan<(float, float)>)[(-1.05f, -1.4f), (1.05f, -1.4f), (-1.05f, 0.2f), (1.05f, 0.2f)])
        {
            var high = ChuteMiddle - z * Tan(ChuteLean) - 0.08f;
            form.Add(new Form().Box(Dark, new(0.1f, high, 0.1f), 0.02f), x, high / 2, z);
        }
        return form;
    }

    private const float ChuteLength = 3.7f, ChuteLean = 0.2f, ChuteMiddle = 0.52f;

    private static Matrix4x4 OnChute(float x, float y, float z) => Matrix4x4.CreateTranslation(x, y, z) * Matrix4x4.CreateRotationX(ChuteLean) * Matrix4x4.CreateTranslation(0, ChuteMiddle, 0);

    /// <summary>Two legs with the axle of the arm 0.62 high, and a block that the arm lies on.</summary>
    private static Form CatapultFrame()
    {
        const float axle = 0.62f;
        var form = new Form();
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            foreach (var lean in (ReadOnlySpan<int>)[-1, 1])
                form.Add(new Form().Box(Coral, new(0.11f, 0.86f, 0.09f), 0.025f), Matrix4x4.CreateRotationZ(0.42f * lean) * Matrix4x4.CreateTranslation(0.17f * lean, axle / 2 + 0.02f, side * 0.34f));
            form.Add(new Form().Turned(Yellow, 24, Bent(0.02f, (0, -0.06f), (0.12f, -0.06f), (0.12f, 0.06f), (0, 0.06f))), Matrix4x4.CreateRotationX(PI / 2) * Matrix4x4.CreateTranslation(0, axle, side * 0.36f));
            form.Add(new Form().Box(Dark, new(2.6f, 0.09f, 0.12f), 0.03f), -0.6f, 0.045f, side * 0.34f);
        }
        return form.Add(new Form().Box(Dark, new(0.14f, 0.1f, 0.8f), 0.03f), -1.8f, 0.05f, 0);
    }

    /// <summary>What the physics has of something round: no more corners than it needs, for it asks every one of them.</summary>
    internal static Form Wall(int sides, params ReadOnlySpan<(float Radius, float High)> outline) => new Form().Turned(Wood, sides, [.. outline.ToArray().Select(point => new Vector2(point.Radius, point.High))]);

    /// <summary>A round basket of staves, open above.</summary>
    private static Form Basket()
    {
        const int staves = 14;
        const float radius = 0.46f, high = 0.62f;
        var form = new Form().Turned(Dark, 32, [new(0, 0.03f), new(radius, 0.03f)]);
        for (var at = 0; at < staves; at++)
        {
            var (sine, cosine) = SinCos(Tau * at / staves);
            form.Add(new Form().Box(Wood, new(0.19f, high, 0.04f), 0.014f, at), Matrix4x4.CreateRotationX(0.1f) * Matrix4x4.CreateRotationY(Tau * at / staves) * Matrix4x4.CreateTranslation(radius * sine, high / 2, radius * cosine));
        }
        foreach (var (at, wide) in (ReadOnlySpan<(float, float)>)[(0.14f, 0.46f), (0.5f, 0.495f)])
            form.Tube(Coral, 10, _ => 0.03f, [.. Around(wide + 0.02f, 40).Select(each => new Vector3(each.X, at, each.Y))]);
        return form;
    }

    /// <summary>A board with a line for each half metre, on which one sees how high the balls come back.</summary>
    private static Form HeightBoard()
    {
        const float wide = 2.8f, high = 2.5f;
        var form = new Form().Add(new Form().Box(Cream, new(wide, high, 0.06f), 0.02f), 0, high / 2 + 0.04f, 0);
        for (var at = 1; at <= 4; at++) form.Add(new Form().Box(at % 2 == 0 ? Coral : Blue, new(wide - 0.2f, at % 2 == 0 ? 0.035f : 0.02f, 0.012f), 0.004f), 0, 0.5f * at + 0.08f, 0.034f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            form.Add(new Form().Box(Wood, new(0.1f, high + 0.14f, 0.12f), 0.025f, side), side * wide / 2, high / 2 + 0.07f, 0).Add(new Form().Box(Dark, new(0.12f, 0.08f, 0.6f), 0.025f), side * wide / 2, 0.04f, 0);
        return form;
    }

    /// <summary>A slope down to +z with four lanes.</summary>
    private static Form Slide()
    {
        const float lean = 0.36f, length = 2.9f, wide = 2.5f, middle = 0.6f;
        const int lanes = 4;
        var form = new Form();
        var place = Matrix4x4.CreateRotationX(lean) * Matrix4x4.CreateTranslation(0, middle, 0);
        form.Add(new Form().Box(Wood, new(wide, 0.08f, length), 0.02f), Matrix4x4.CreateTranslation(0, -0.04f, 0) * place);
        for (var at = 0; at <= lanes; at++) form.Add(new Form().Box(Blue, new(0.045f, 0.12f, length), 0.016f), Matrix4x4.CreateTranslation((at / (float)lanes - 0.5f) * (wide - 0.05f), 0.03f, 0) * place);
        foreach (var x in (ReadOnlySpan<float>)[-1.1f, 1.1f])
            foreach (var z in (ReadOnlySpan<float>)[-1.15f, -0.1f])
            {
                var high = middle - z * Tan(lean) - 0.08f;
                form.Add(new Form().Box(Dark, new(0.1f, high, 0.1f), 0.02f), x, high / 2, z);
            }
        return form;
    }

    /// <summary>Four legs and a beam along z, as a swing hangs from, the beam 3.3 high.</summary>
    private static Form SwingFrame()
    {
        const float beam = 3.3f, foot = 0.8f, side = 1.35f;
        var form = new Form().Add(new Form().Turned(Yellow, 24, Bent(0.03f, (0, -side - 0.25f), (0.09f, -side - 0.25f), (0.09f, side + 0.25f), (0, side + 0.25f))), Matrix4x4.CreateRotationX(PI / 2) * Matrix4x4.CreateTranslation(0, beam, 0));
        foreach (var end in (ReadOnlySpan<int>)[-1, 1])
        {
            foreach (var way in (ReadOnlySpan<int>)[-1, 1])
                form.Tube(Coral, 16, _ => 0.075f, new(way * foot, 0, end * (side + 0.12f)), new(0, beam, end * side))
                    .Add(new Form().Turned(Dark, 20, Bent(0.02f, (0, 0), (0.15f, 0), (0.13f, 0.06f), (0, 0.06f))), way * foot, 0, end * (side + 0.12f));
            form.Tube(Coral, 12, _ => 0.045f, new(-0.52f * foot, 0.48f * beam, end * (side + 0.06f)), new(0.52f * foot, 0.48f * beam, end * (side + 0.06f)));
        }
        return form.Add(new Form().Turned(Steel, 20, Bent(0.01f, (0.08f, -0.06f), (0.12f, -0.06f), (0.12f, 0.06f), (0.08f, 0.06f))), Matrix4x4.CreateRotationX(PI / 2) * Matrix4x4.CreateTranslation(0, beam, 0));
    }

    /// <summary>Five steps down to +x from a landing 1.2 high.</summary>
    private static Form Stairs()
    {
        const int steps = 5;
        const float rise = 0.24f, tread = 0.44f, deep = 1.7f, landing = 1.35f, left = -2.5f;
        var form = new Form();
        for (var step = 0; step < steps; step++)
        {
            var (high, wide) = (rise * (steps - step), step == 0 ? landing : tread);
            var from = left + (step == 0 ? 0 : landing + tread * (step - 1));
            form.Add(new Form().Box(step % 2 == 0 ? Blue : Cream, new(wide, high - 0.05f, deep), 0.012f), from + wide / 2, (high - 0.05f) / 2, 0)
                .Add(new Form().Box(Wood, new(wide + 0.05f, 0.06f, deep + 0.06f), 0.02f, step), from + wide / 2 + 0.025f, high - 0.03f, 0);
        }
        return form;
    }

    /// <summary>The edges of a box that is 2.4 wide, 2.4 high and 2.2 deep.</summary>
    private static Form ZoneFrame()
    {
        const float thick = 0.05f;
        var half = new Vector3(1.2f, 1.2f, 1.1f);
        var form = new Form();
        foreach (var one in (ReadOnlySpan<int>)[-1, 1])
            foreach (var other in (ReadOnlySpan<int>)[-1, 1])
                form.Add(new Form().Box(Yellow, new(2 * half.X + thick, thick, thick), 0.015f), 0, half.Y * (1 + one), other * half.Z).Add(new Form().Box(Yellow, new(thick, 2 * half.Y, thick), 0.015f), one * half.X, half.Y, other * half.Z)
                    .Add(new Form().Box(Yellow, new(thick, thick, 2 * half.Z + thick), 0.015f), one * half.X, half.Y * (1 + other), 0);
        return form;
    }

    /// <summary>A round housing with a grille that blows to +x, its middle 0.85 high.</summary>
    private static Form FanHousing()
    {
        const float middle = 0.85f, radius = 0.72f, half = 0.17f;
        var turned = Matrix4x4.CreateRotationZ(-PI / 2) * Matrix4x4.CreateTranslation(0, middle, 0);
        var form = new Form().Add(new Form().Turned(Blue, 48, Bent(0.05f, (radius - 0.05f, -half), (radius + 0.05f, -half), (radius + 0.05f, half), (radius - 0.05f, half))), turned)
            .Add(new Form().Turned(Blue, 48, Bent(0.01f, (radius - 0.05f, half), (radius - 0.06f, -half))), turned)
            .Add(new Form().Turned(Dark, 28, Bent(0.05f, (0, -half - 0.12f), (0.16f, -half - 0.1f), (0.16f, half - 0.12f), (0, half - 0.1f))), turned)
            .Add(new Form().Box(Dark, new(0.5f, 0.12f, 1.1f), 0.04f), 0, 0.06f, 0);
        const int bars = 6;
        for (var at = 0; at < bars; at++)
            foreach (var x in (ReadOnlySpan<float>)[-half + 0.02f, half - 0.02f])
            {
                var (sine, cosine) = SinCos(Tau * at / bars + 0.3f);
                form.Tube(Steel, 8, _ => 0.014f, new(x, middle, 0), new(x, middle + cosine * radius, sine * radius));
            }
        foreach (var ring in (ReadOnlySpan<float>)[0.25f, 0.48f])
            form.Tube(Steel, 8, _ => 0.012f, [.. Around(ring, 36).Select(at => new Vector3(half - 0.02f, middle + at.X, at.Y))]);
        return form;
    }

    /// <summary>Three lanes that go up to +x.</summary>
    private static Form Lanes()
    {
        const float lean = 0.1f, length = 2.6f, wide = 0.46f;
        var place = Matrix4x4.CreateRotationZ(lean) * Matrix4x4.CreateTranslation(0, 0.22f, 0);
        var form = new Form().Add(new Form().Box(Wood, new(length, 0.06f, 3 * wide + 0.1f), 0.02f), Matrix4x4.CreateTranslation(0, -0.03f, 0) * place);
        for (var at = 0; at <= 3; at++) form.Add(new Form().Box(Coral, new(length, 0.13f, 0.045f), 0.016f), Matrix4x4.CreateTranslation(0, 0.035f, (at - 1.5f) * wide) * place);
        foreach (var end in (ReadOnlySpan<int>)[-1, 1]) form.Add(new Form().Box(Coral, new(0.05f, end < 0 ? 0.13f : 0.3f, 3 * wide + 0.045f), 0.016f), Matrix4x4.CreateTranslation(end * length / 2, end < 0 ? 0.035f : 0.12f, 0) * place);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1]) form.Add(new Form().Box(Dark, new(0.1f, 0.3f, 0.1f), 0.02f), length / 2 - 0.2f, 0.15f, side * 0.55f);
        return form;
    }

    /// <summary>A shelf on which the balls lie that one throws.</summary>
    private static Form Rack()
    {
        const float length = 3.9f;
        var form = new Form();
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            form.Add(new Form().Box(Wood, new(length, 0.05f, 0.06f), 0.015f, side), 0, 0.5f, side * 0.1f);
            form.Add(new Form().Box(Dark, new(0.07f, 0.62f, 0.42f), 0.025f), side * length / 2, 0.31f, 0);
        }
        return form.Add(new Form().Box(Wood, new(length, 0.06f, 0.3f), 0.02f, 5), 0, 0.14f, 0);
    }
}
