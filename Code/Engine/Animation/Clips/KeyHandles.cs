// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Clips;

/// <summary>Where a curve is drawn to beside a key, from the key itself.</summary>
/// <param name="Time">Seconds from the key: after it for one that leaves it, before it, below nought, for one that comes to it.</param>
/// <param name="Value">How much more than the key's value, a number for each of its parts. A rotation's is one number, in x: how much more of the way between the two keys.</param>
public readonly record struct KeyHandle(float Time, Vector4 Value)
{
    /// <summary>One for a number, or for a rotation's share of the way.</summary>
    public KeyHandle(float time, float value) : this(time, new Vector4(value, 0, 0, 0)) { }
}

/// <summary>The free handles of a key: how the curve comes to it and how it leaves it. Between two keys the curve is free when the one before has <paramref name="Out"/> or
/// the one after has <paramref name="In"/>, and the other is then a third of the straight way; else it is the later key's <see cref="AnimationKey.Ease"/>.</summary>
public readonly record struct KeyHandles(KeyHandle? In, KeyHandle? Out)
{
    public bool IsNone => In is null && Out is null;
}
