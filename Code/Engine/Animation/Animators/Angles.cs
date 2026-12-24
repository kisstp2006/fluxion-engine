// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Animators;

internal static class Angles
{
    /// <summary>The angle in radians without its whole turns: between minus and plus half a turn.</summary>
    public static float Wrapped(float radians) => radians - MathF.Round(radians / MathF.Tau) * MathF.Tau;
}
