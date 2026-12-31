// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Humanoid;

/// <summary>A person's arm or leg, by its bones.</summary>
/// <param name="Upper">Where it begins: the upper arm, the thigh.</param>
/// <param name="Lower">What its elbow or knee bends.</param>
/// <param name="End">The hand or the foot.</param>
public readonly record struct HumanLimb(HumanBone Upper, HumanBone Lower, HumanBone End, bool IsArm)
{
    /// <summary>To which side it bends where it is straight: a knee forward and an elbow back.</summary>
    /// <param name="forward">Where the person looks.</param>
    public Vector3 BendsTo(Vector3 forward) => IsArm ? -forward : forward;
}

/// <summary>A person's arms and legs.</summary>
public static class HumanLimbs
{
    private static readonly HumanLimb[] Limbs =
    [
        new(HumanBone.LeftUpperLeg, HumanBone.LeftLowerLeg, HumanBone.LeftFoot, IsArm: false),
        new(HumanBone.RightUpperLeg, HumanBone.RightLowerLeg, HumanBone.RightFoot, IsArm: false),
        new(HumanBone.LeftUpperArm, HumanBone.LeftLowerArm, HumanBone.LeftHand, IsArm: true),
        new(HumanBone.RightUpperArm, HumanBone.RightLowerArm, HumanBone.RightHand, IsArm: true),
    ];

    /// <summary>The legs, then the arms, the left one of each first.</summary>
    public static ReadOnlySpan<HumanLimb> All => Limbs;

    /// <summary>The limb that ends in a hand or a foot; null for any other bone.</summary>
    public static HumanLimb? EndingIn(HumanBone end)
    {
        foreach (var limb in Limbs)
            if (limb.End == end) return limb;
        return null;
    }
}
