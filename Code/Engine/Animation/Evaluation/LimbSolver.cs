// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;

namespace Fluxion.Animation.Evaluation;

/// <summary>How far two bones of a limb turn, in the space in which it was asked.</summary>
/// <param name="Whole">The upper bone, with all that hangs from it.</param>
/// <param name="Middle">The lower bone about its own beginning, before that.</param>
public readonly record struct LimbTurns(Quaternion Whole, Quaternion Middle)
{
    public static readonly LimbTurns None = new(Quaternion.Identity, Quaternion.Identity);

    /// <summary>A bone's own rotation once it is turned.</summary>
    /// <param name="own">As its parent has it, before.</param>
    /// <param name="placed">The same in the space of the turn.</param>
    public static Quaternion Turned(Quaternion own, Quaternion placed, Quaternion turn) => Quaternion.Normalize(own * Quaternion.Conjugate(placed) * turn * placed);
}

/// <summary>
/// Bends a limb so that its end comes to a place: an arm or a leg at its elbow or knee, or a bone alone, which is turned to it. It knows places only, all in one space, and so works for any figure.
/// <code>
/// var turns = LimbSolver.Bend(shoulder, elbow, hand, cup, straight: back);
/// upper = LimbTurns.Turned(upper, upperInWorld, turns.Whole);
/// lower = LimbTurns.Turned(lower, lowerInWorld, turns.Middle);
/// </code>
/// </summary>
public static class LimbSolver
{
    /// <summary>So much of its whole length a limb reaches at most, for it never to lock.</summary>
    private const float Reach = 0.9995f;
    private const float Nearness = 1e-6f;

    /// <summary>By two bones. Out of reach the end comes as near as it can.</summary>
    /// <param name="top">Where the upper bone begins, as the limb is now.</param>
    /// <param name="middle">Where the lower one does.</param>
    /// <param name="goal">Where the end is to be.</param>
    /// <param name="straight">To which side a limb bends that is straight now.</param>
    public static LimbTurns Bend(Vector3 top, Vector3 middle, Vector3 end, Vector3 goal, Vector3 straight)
    {
        var (upper, lower, along) = (middle - top, end - middle, end - top);
        var (upperLength, lowerLength) = (upper.Length(), lower.Length());
        if (upperLength < Nearness || lowerLength < Nearness || along.LengthSquared() < Nearness * Nearness) return LimbTurns.None;
        var way = goal - top;
        var far = Math.Clamp(way.Length(), MathF.Abs(upperLength - lowerLength) / Reach + Nearness, (upperLength + lowerLength) * Reach);
        // Seen from this side the way from the middle to the end goes on clockwise.
        var side = Vector3.Cross(along, upper);
        if (side.LengthSquared() < Nearness * along.LengthSquared() * upperLength * upperLength) side = Vector3.Cross(along, straight);
        // One that lies in the very direction in which it should bend bends to any side.
        if (side.LengthSquared() < Nearness * along.LengthSquared()) side = Vector3.Cross(along, MathF.Abs(along.Y) < MathF.Abs(along.X) ? Vector3.UnitY : Vector3.UnitX);
        side = Vector3.Normalize(side);
        var atTop = Corner(upperLength, far, lowerLength) - Angle(along, upper);
        var atMiddle = Corner(upperLength, lowerLength, far) - Angle(-upper, lower);
        // Bent, the end lies where it did as seen from the top, as far away as the goal is. Then all of it is turned to that.
        var turned = way.LengthSquared() < Nearness * Nearness ? Quaternion.Identity : Rotations.FromTo(Vector3.Normalize(along), Vector3.Normalize(way));
        return new(Quaternion.Normalize(turned * Quaternion.CreateFromAxisAngle(side, atTop)), Quaternion.CreateFromAxisAngle(side, atMiddle));
    }

    /// <summary>The same limb turned about the way from its top to its end, for its elbow or knee to point somewhere.</summary>
    /// <param name="turns">What <see cref="Bend"/> said of the same places.</param>
    /// <param name="toward">Where the middle is to point: a way, not a place.</param>
    /// <param name="weight">How much of that turn is done.</param>
    public static LimbTurns Pointed(in LimbTurns turns, Vector3 top, Vector3 middle, Vector3 end, Vector3 toward, float weight = 1)
    {
        var elbow = Vector3.Transform(middle - top, turns.Whole);
        var along = elbow + Vector3.Transform(Vector3.Transform(end - middle, turns.Middle), turns.Whole);
        if (along.LengthSquared() < Nearness * Nearness) return turns;
        along = Vector3.Normalize(along);
        var (from, to) = (elbow - along * Vector3.Dot(elbow, along), toward - along * Vector3.Dot(toward, along));
        if (from.LengthSquared() < Nearness * elbow.LengthSquared() || to.LengthSquared() < Nearness * toward.LengthSquared()) return turns;
        var angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(from, to), along), Vector3.Dot(from, to));
        return turns with { Whole = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(along, angle * weight) * turns.Whole) };
    }

    /// <summary>By one bone, which can only be turned to the place.</summary>
    public static Quaternion Aim(Vector3 top, Vector3 end, Vector3 goal)
    {
        var (along, way) = (end - top, goal - top);
        return along.LengthSquared() < Nearness * Nearness || way.LengthSquared() < Nearness * Nearness ? Quaternion.Identity : Rotations.FromTo(Vector3.Normalize(along), Vector3.Normalize(way));
    }

    /// <summary>The angle between two sides of a triangle, from their lengths and that of the third.</summary>
    private static float Corner(float one, float other, float across) => MathF.Acos(Math.Clamp((one * one + other * other - across * across) / (2 * one * other), -1, 1));

    private static float Angle(Vector3 first, Vector3 second) => MathF.Atan2(Vector3.Cross(first, second).Length(), Vector3.Dot(first, second));
}
