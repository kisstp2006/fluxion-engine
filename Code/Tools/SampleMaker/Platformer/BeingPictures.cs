// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Platformer;

/// <summary>The runner and the beetles of the platformer, every pose of them drawn of the same parts.</summary>
internal static class BeingPictures
{
    public const int RunnerSide = 176, RunnerAcross = 8, RunnerDown = 3, RunnerFootX = 88, RunnerFootY = 160;
    public const int BeetleWidth = 152, BeetleHeight = 120, BeetleFootX = 76, BeetleFootY = 110, BeetlePoses = 7;
    private const uint White = 0xFFFDF4, Pupil = 0x2B1B33, Cheek = 0xFF8E7E;
    private const float Outline = 4;

    private enum Eyes { Open, Shut, Wide, Happy, Hurt }

    /// <summary>How the runner holds itself. A foot is where it stands, from the middle of the ground below the runner.</summary>
    private sealed record Pose(Vector2 Near, Vector2 Far)
    {
        public float Rise, Flat, Lean, Arm = 0.08f, SproutBack, Look = 2;
        public Eyes Eyes = Eyes.Open;
        public bool IsWhite;
    }

    private static readonly Vector2 NearStands = new(-13, 0), FarStands = new(15, 0);

    /// <summary>In the order that Runner.frames counts them in.</summary>
    private static IEnumerable<Pose> RunnerPoses()
    {
        // Standing: a breath in and out, and a blink.
        yield return new(NearStands, FarStands);
        yield return new(NearStands, FarStands) { Rise = 1.2f, Flat = -0.012f, Arm = 0.07f, SproutBack = 0.01f };
        yield return new(NearStands, FarStands) { Rise = 2, Flat = -0.022f, Arm = 0.06f, SproutBack = 0.02f };
        yield return new(NearStands, FarStands) { Rise = 1, Flat = -0.01f, Eyes = Eyes.Shut };
        // Up, at the top, and falling, twice, as the arms row.
        yield return new(new(-14, 9), new(9, 3)) { Rise = 4, Flat = -0.05f, Arm = 0.4f, SproutBack = -0.09f, Look = 3 };
        yield return new(new(-15, 2), new(17, 0)) { Rise = 5, Arm = 0.27f, SproutBack = 0.02f };
        yield return new(new(-19, 1), new(20, 4)) { Rise = 6, Flat = -0.02f, Arm = 0.42f, SproutBack = 0.1f, Eyes = Eyes.Wide, Look = 1 };
        yield return new(new(-19, 5), new(20, 0)) { Rise = 6, Flat = -0.02f, Arm = 0.34f, SproutBack = 0.12f, Eyes = Eyes.Wide, Look = 1 };
        // Eight steps of a run.
        const int Steps = 8;
        for (var step = 0; step < Steps; step++)
        {
            var turn = step / (float)Steps * MathF.Tau;
            yield return new(Foot(turn), Foot(turn + MathF.PI))
            {
                Rise = 3 + 4 * MathF.Abs(MathF.Sin(turn)), Lean = 0.03f, Arm = 0.13f + 0.12f * MathF.Cos(turn), SproutBack = 0.05f + 0.025f * MathF.Sin(2 * turn), Look = 3,
            };
        }
        // Landed, turning round, hurt as a white flash and then as itself, and glad, twice.
        yield return new(new(-20, 0), new(22, 0)) { Flat = 0.14f, Arm = 0.2f, SproutBack = -0.05f, Eyes = Eyes.Shut };
        yield return new(new(-4, 0), new(27, 0)) { Lean = -0.045f, Arm = 0.3f, SproutBack = -0.08f, Look = -2 };
        yield return new(new(-20, 3), new(18, 7)) { Rise = 6, Lean = -0.05f, Arm = 0.4f, Eyes = Eyes.Hurt, SproutBack = 0.13f, IsWhite = true };
        yield return new(new(-20, 3), new(18, 7)) { Rise = 6, Lean = -0.05f, Arm = 0.4f, Eyes = Eyes.Hurt, SproutBack = 0.13f };
        yield return new(NearStands, FarStands) { Flat = 0.05f, Arm = 0.36f, Eyes = Eyes.Happy };
        yield return new(new(-12, 4), new(14, 4)) { Rise = 9, Flat = -0.05f, Arm = 0.46f, Eyes = Eyes.Happy, SproutBack = 0.03f };
    }

    /// <summary>A foot goes back on the ground and forward through the air.</summary>
    private static Vector2 Foot(float turn) => new(MathF.Cos(turn) * 21, MathF.Max(-MathF.Sin(turn), 0) * 17);

    public static byte[] Runner()
    {
        var canvas = new Canvas(RunnerSide * RunnerAcross, RunnerSide * RunnerDown);
        foreach (var (at, pose) in RunnerPoses().Index())
            Runner(canvas.In(at % RunnerAcross * RunnerSide, at / RunnerAcross * RunnerSide, RunnerSide, RunnerSide, RunnerFootX, RunnerFootY), pose);
        return canvas.ToPng();
    }

    /// <summary>The runner at the top of a jump, for the picture of the sample.</summary>
    public static void Jumping(Cell cell) => Runner(cell, RunnerPoses().ElementAt(5));

    private static void Runner(Cell cell, Pose pose)
    {
        Foot(cell, pose.Far, pose.IsWhite, isFar: true);
        var body = cell.Moved(0, -pose.Rise).Turned(pose.Lean).Sized(1 + pose.Flat, 1 - pose.Flat);
        Arm(body.Moved(24, -42).Turned(-0.02f - pose.Arm), pose.IsWhite, isFar: true);
        Sprout(body.Moved(-3, -80).Turned(-pose.SproutBack), pose.IsWhite);

        var shape = Figure.Egg(0, -39, 42, 34).Melted(Figure.Egg(3, -55, 35, 31), 26);
        if (pose.IsWhite) body.Fill(shape.Grown(Outline), White);
        else
        {
            body.Lit(shape, 0xA6F2D2, 0x35BFA9, 0x1C6C86, 34, Outline);
            body.Fill(Figure.Egg(10, -28, 25, 20).Within(shape.Grown(-4)), Paints.Down(-48, 0xFFF6DC, -8, 0xE9CDA6), 3);
            // The light that comes back from the grass, and the sun on its head.
            body.Fill(Figure.Egg(-15, -68, 11, 6), 0xE9FFF0, 0.75f, 5);
            Face(body, pose);
        }
        Foot(cell, pose.Near, pose.IsWhite, isFar: false);
        Arm(body.Moved(-27, -42).Turned(pose.Arm), pose.IsWhite, isFar: false);
    }

    private static void Face(Cell body, Pose pose)
    {
        body.Fill(Figure.Egg(-5, -44, 8, 5), Cheek, 0.55f, 4).Fill(Figure.Egg(34, -44, 5, 5), Cheek, 0.55f, 4);
        foreach (var (x, wide) in ((float, float)[])[(7, 9.5f), (29, 8)])
        {
            var eye = body.Moved(x, -58);
            var high = pose.Eyes == Eyes.Wide ? 14f : 12.5f;
            switch (pose.Eyes)
            {
                case Eyes.Shut:
                    eye.Fill(Figure.Curl(new(-8, 1), new(0, 7), new(8, 1), 2, 2), Pupil);
                    break;
                case Eyes.Happy:
                    eye.Fill(Figure.Curl(new(-8, 3), new(0, -10), new(8, 3), 2.4f, 2.4f), Pupil);
                    break;
                case Eyes.Hurt:
                    var side = x < 20 ? 1 : -1;
                    eye.Fill(Figure.Any(Figure.Line(new(-6 * side, -6), new(6 * side, 0), 4), Figure.Line(new(-6 * side, 6), new(6 * side, 0), 4)), Pupil);
                    break;
                default:
                    eye.Fill(Figure.Egg(0, 0, wide + 1.6f, high + 1.6f), 0x1F5A70, 0.8f).Fill(Figure.Egg(0, 0, wide, high), White);
                    eye.Fill(Figure.Egg(pose.Look, 1.5f, wide * 0.58f, high * 0.62f).Within(Figure.Egg(0, 0, wide, high)), Pupil);
                    eye.Fill(Figure.Ball(pose.Look - 2, -3.5f, 2.6f), White);
                    break;
            }
        }
        if (pose.Eyes is Eyes.Wide or Eyes.Hurt) body.Fill(Figure.Egg(19, -39, 4.5f, 5.5f), 0x7A2A45);
        else if (pose.Eyes == Eyes.Happy) body.Fill(Figure.Egg(19, -43, 8.5f, 9).Without(Figure.Box(19, -53, 20, 10, 0)), 0x7A2A45);
        else body.Fill(Figure.Curl(new(13, -42), new(19, -36), new(25, -42), 1.7f, 1.7f), 0x1F4A60);
    }

    private static void Foot(Cell cell, Vector2 at, bool isWhite, bool isFar)
    {
        // Lifted feet hang by the toes.
        var foot = cell.Moved(at.X, -at.Y).Turned(at.Y * 0.006f);
        var shape = Figure.Egg(4, -8, 16, 9).Above(-1.5f);
        if (isWhite) foot.Fill(shape.Grown(Outline), White);
        else if (isFar) foot.Lit(shape, 0xF08A5E, 0xCB5B4E, 0x8A3350, 9, Outline);
        else foot.Lit(shape, 0xFFD09A, 0xFF8F5C, 0xC24F4E, 9, Outline);
    }

    /// <summary>An arm hangs down, and is turned.</summary>
    private static void Arm(Cell arm, bool isWhite, bool isFar)
    {
        var shape = Figure.Horn(Vector2.Zero, new(0, 21), 6.5f, 8);
        if (isWhite) arm.Fill(shape.Grown(Outline), White);
        else if (isFar) arm.Lit(shape, 0x35BFA9, 0x25909A, 0x1C6078, 8, Outline);
        else arm.Lit(shape, 0xA6F2D2, 0x35BFA9, 0x1C6C86, 9, 3);
    }

    /// <summary>The two leaves on its head.</summary>
    private static void Sprout(Cell sprout, bool isWhite)
    {
        var stalk = Figure.Curl(new(0, 6), new(-1, -8), new(-5, -20), 3.6f, 2.6f);
        var (back, front) = (Figure.Leaf(new(-4, -17), new(-36, -29), 17), Figure.Leaf(new(-5, -18), new(17, -39), 16));
        if (isWhite)
        {
            sprout.Fill(Figure.Any(stalk, back, front).Grown(Outline), White);
            return;
        }
        sprout.Fill(Figure.Any(stalk, back, front).Grown(Outline), Cell.Ink).Fill(stalk, 0x5B9A3E);
        sprout.Lit(back, 0xE3F48C, 0x9CCF44, 0x4C8C42, 9).Lit(front, 0xF2FBA6, 0xB4DD50, 0x5C9C44, 9);
        sprout.Fill(Figure.Line(new(-8, -19), new(-29, -27), 1.8f), 0x5B9A3E, 0.8f).Fill(Figure.Line(new(-3, -21), new(12, -34), 1.8f), 0x6BAA44, 0.8f);
    }

    /// <summary>Six steps of a beetle, and one that was jumped on.</summary>
    public static byte[] Beetle()
    {
        var canvas = new Canvas(BeetleWidth * BeetlePoses, BeetleHeight);
        for (var pose = 0; pose < BeetlePoses; pose++)
        {
            var cell = canvas.In(pose * BeetleWidth, 0, BeetleWidth, BeetleHeight, BeetleFootX, BeetleFootY);
            var isFlat = pose == BeetlePoses - 1;
            Beetle(isFlat ? cell.Sized(1.22f, 0.36f) : cell, pose / (BeetlePoses - 1f) * MathF.Tau, isFlat);
        }
        return canvas.ToPng();
    }

    private static void Beetle(Cell cell, float turn, bool isFlat)
    {
        cell.Fill(Figure.Egg(0, -1, 48, 6), Cell.Ink, 0.35f, 7);
        // Three legs on each side; those of the far one are darker and half a step behind.
        for (var leg = 0; leg < 6; leg++)
        {
            var (isFar, at) = (leg < 3, turn + leg % 3 * MathF.Tau / 3 + (leg < 3 ? MathF.PI : 0));
            var hip = new Vector2(-28 + leg % 3 * 26, -20);
            var toe = new Vector2(hip.X + 4 + MathF.Cos(at) * 11, -4 - MathF.Max(-MathF.Sin(at), 0) * 10);
            cell.Fill(Figure.Curl(hip, new(toe.X + 5, hip.Y), toe, 5, 4.4f).Grown(3), Cell.Ink);
            cell.Fill(Figure.Curl(hip, new(toe.X + 5, hip.Y), toe, 5, 4.4f), isFar ? 0x6A3B5Eu : 0x9A5470u);
        }
        var body = cell.Moved(0, -2 - 2 * MathF.Abs(MathF.Sin(turn * 1.5f)));
        var head = Figure.Egg(39, -29, 22, 20);
        body.Lit(head, 0x9A6286, 0x5E3560, 0x36204A, 18, Outline);
        // Feelers.
        foreach (var x in (float[])[36, 50])
            body.Fill(Figure.Curl(new(x, -46), new(x + 3, -62), new(x + 15, -66), 2.4f, 1.8f), Cell.Ink).Fill(Figure.Ball(x + 16, -66, 4.4f), Cell.Ink).Fill(Figure.Ball(x + 15.5f, -66.5f, 2.6f), 0xFFC46A);

        var shell = Figure.Egg(-8, -22, 50, 52).Above(-14);
        body.Lit(shell, 0xFFB07E, 0xD9485A, 0x742653, 38, Outline);
        foreach (var (x, y, size) in ((float, float, float)[])[(-34, -34, 9), (-14, -56, 10), (14, -44, 9), (-8, -29, 7)])
            body.Fill(Figure.Egg(x, y, size, size * 0.92f).Within(shell.Grown(-3)), 0x8A2A55, 0.75f, 1.5f);
        body.Fill(Figure.Curl(new(-37, -48), new(-26, -66), new(-7, -69), 3, 2), 0xFFE9C4, 0.7f, 3);
        body.Fill(Figure.Box(-8, -14, 50, 4, 4), 0x5A2048);

        // Grumpy eyes, or dizzy ones.
        foreach (var x in (float[])[36, 50])
        {
            var eye = body.Moved(x, -32);
            if (isFlat)
            {
                eye.Fill(Figure.Any(Figure.Line(new(-4, -7), new(4, 7), 3), Figure.Line(new(-4, 7), new(4, -7), 3)), White);
                continue;
            }
            var ball = Figure.Egg(0, 0, 6.6f, 8.6f);
            var lid = Figure.Line(new(-10, x < 40 ? -11 : -4), new(10, x < 40 ? -4 : -11), 9);
            eye.Fill(ball, White).Fill(Figure.Ball(2, 1.5f, 3.4f), Pupil).Fill(lid.Within(ball.Grown(1)), 0x4A2A54);
        }
    }
}
