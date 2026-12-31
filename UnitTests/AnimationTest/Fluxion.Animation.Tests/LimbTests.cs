// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Limbs of two bones bent for their end to be at a place, by places alone.</summary>
internal static class LimbTests
{
    private const float Within = 1e-4f;

    public static void Run()
    {
        ReachesAnywhere();
        StretchesAndFolds();
        PointsItsJoint();
        BendsWhereItIsStraight();
        TurnsBones();
    }

    private static (Vector3 Middle, Vector3 End) Bent(in LimbTurns turns, Vector3 top, Vector3 middle, Vector3 end)
    {
        var elbow = top + Vector3.Transform(middle - top, turns.Whole);
        return (elbow, elbow + Vector3.Transform(Vector3.Transform(end - middle, turns.Middle), turns.Whole));
    }

    private static void ReachesAnywhere()
    {
        var random = new Random(5);
        Vector3 Somewhere(float far) => new((random.NextSingle() - 0.5f) * far, (random.NextSingle() - 0.5f) * far, (random.NextSingle() - 0.5f) * far);
        var worst = 0f;
        for (var turn = 0; turn < 2000; turn++)
        {
            var top = Somewhere(10);
            var (middle, end) = (top + Somewhere(2), top + Somewhere(3));
            var (upper, lower) = (Vector3.Distance(top, middle), Vector3.Distance(middle, end));
            var way = Vector3.Normalize(Somewhere(2) + new Vector3(0, 0, 0.001f));
            // Anywhere between folded and stretched.
            var goal = top + way * float.Lerp(MathF.Abs(upper - lower) + 0.01f, (upper + lower) * 0.999f, random.NextSingle());
            var turns = LimbSolver.Bend(top, middle, end, goal, Vector3.UnitZ);
            var (elbow, reached) = Bent(turns, top, middle, end);
            worst = MathF.Max(worst, Vector3.Distance(reached, goal));
            Check(MathF.Abs(Vector3.Distance(top, elbow) - upper) < 1e-3f && MathF.Abs(Vector3.Distance(elbow, reached) - lower) < 1e-3f, "bones stay as long as they are");
        }
        Check(worst < 0.003f, $"the end comes to any place within reach, by {worst} m at worst");
    }

    private static void StretchesAndFolds()
    {
        var (top, middle, end) = (Vector3.Zero, new Vector3(1, 0.2f, 0), new Vector3(2, 0, 0));
        var (_, reached) = Bent(LimbSolver.Bend(top, middle, end, new Vector3(0, 50, 0), Vector3.UnitZ), top, middle, end);
        Check(reached.Y is > 2.03f and < 2.04f && MathF.Abs(reached.X) < Within, $"out of reach it is stretched toward the place: {reached}");
        (_, reached) = Bent(LimbSolver.Bend(top, middle, end, new Vector3(1e-5f, 0, 0), Vector3.UnitZ), top, middle, end);
        Check(reached.Length() < 0.01f, $"and folded where that is at its beginning: {reached}");
        Check(LimbSolver.Bend(top, top, end, Vector3.One, Vector3.UnitZ) == LimbTurns.None, "one that has no length is left");
    }

    private static void PointsItsJoint()
    {
        var (top, middle, end) = (new Vector3(0, 2, 0), new Vector3(0, 1, 0.1f), Vector3.Zero);
        var goal = new Vector3(0.2f, 0.5f, 0);
        var bent = LimbSolver.Bend(top, middle, end, goal, Vector3.UnitZ);
        foreach (var side in (Vector3[])[Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ, new(1, 0, 1)])
        {
            var (elbow, reached) = Bent(LimbSolver.Pointed(bent, top, middle, end, side), top, middle, end);
            Check(Vector3.Distance(reached, goal) < Within, "with its joint pointed somewhere the end stays");
            var along = Vector3.Normalize(goal - top);
            var (points, asked) = (elbow - top - along * Vector3.Dot(elbow - top, along), side - along * Vector3.Dot(side, along));
            Check(Vector3.Dot(Vector3.Normalize(points), Vector3.Normalize(asked)) > 0.9999f, $"and the joint points to {side}");
        }
        var (half, _) = Bent(LimbSolver.Pointed(bent, top, middle, end, Vector3.UnitX, 0), top, middle, end);
        Check(Vector3.Distance(half, Bent(bent, top, middle, end).Middle) < Within, "with no weight it points where it did");
    }

    private static void BendsWhereItIsStraight()
    {
        var (top, middle, end) = (new Vector3(0, 2, 0), new Vector3(0, 1, 0), Vector3.Zero);
        var (knee, reached) = Bent(LimbSolver.Bend(top, middle, end, new Vector3(0, 1, 0), Vector3.UnitZ), top, middle, end);
        Check(knee.Z > 0.5f && Vector3.Distance(reached, new Vector3(0, 1, 0)) < Within, $"a straight knee bends to the side that is asked: {knee}");
        (_, reached) = Bent(LimbSolver.Bend(top, middle, end, new Vector3(0, 1, 0), -Vector3.UnitY), top, middle, end);
        Check(Vector3.Distance(reached, new Vector3(0, 1, 0)) < Within, "and one that lies in that very direction bends all the same");
    }

    private static void TurnsBones()
    {
        var (parent, own) = (Quaternion.CreateFromYawPitchRoll(0.4f, -1, 2), Quaternion.CreateFromYawPitchRoll(1, 0.3f, -0.2f));
        var turn = Quaternion.CreateFromYawPitchRoll(-0.7f, 0.1f, 0.9f);
        var after = parent * LimbTurns.Turned(own, parent * own, turn);
        Check(MathF.Abs(Quaternion.Dot(after, turn * (parent * own))) > 0.99999f, "a bone's own rotation is what turns it so in the space of the turn");
        Check(MathF.Abs(Vector3.Transform(Vector3.UnitX, LimbSolver.Aim(Vector3.Zero, Vector3.UnitX, new Vector3(0, 3, 0))).Y - 1) < Within, "a bone alone is turned to the place");
    }
}
