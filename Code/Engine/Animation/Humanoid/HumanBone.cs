// SPDX-License-Identifier: BSD-3-Clause
namespace Fluxion.Animation.Humanoid;

/// <summary>A person's bones as VRM 1.0 names them, in its order: what a person's track and a mask name.</summary>
public enum HumanBone : byte
{
    Hips, Spine, Chest, UpperChest, Neck, Head, LeftEye, RightEye, Jaw,
    LeftUpperLeg, LeftLowerLeg, LeftFoot, LeftToes, RightUpperLeg, RightLowerLeg, RightFoot, RightToes,
    LeftShoulder, LeftUpperArm, LeftLowerArm, LeftHand, RightShoulder, RightUpperArm, RightLowerArm, RightHand,
    LeftThumbMetacarpal, LeftThumbProximal, LeftThumbDistal, LeftIndexProximal, LeftIndexIntermediate, LeftIndexDistal,
    LeftMiddleProximal, LeftMiddleIntermediate, LeftMiddleDistal, LeftRingProximal, LeftRingIntermediate, LeftRingDistal,
    LeftLittleProximal, LeftLittleIntermediate, LeftLittleDistal,
    RightThumbMetacarpal, RightThumbProximal, RightThumbDistal, RightIndexProximal, RightIndexIntermediate, RightIndexDistal,
    RightMiddleProximal, RightMiddleIntermediate, RightMiddleDistal, RightRingProximal, RightRingIntermediate, RightRingDistal,
    RightLittleProximal, RightLittleIntermediate, RightLittleDistal,
}

/// <summary>The names of a person's bones: VRM's, <c>leftUpperArm</c>, and the snake case a field takes,
/// <c>left_upper_arm</c>.</summary>
public static class HumanBones
{
    /// <summary>How many bones a person has.</summary>
    public const int Count = (int)HumanBone.RightLittleDistal + 1;

    private static readonly string[] Names = BuildNames();
    private static readonly Dictionary<string, HumanBone> ByName = BuildLookup();

    /// <summary>The bone's name as VRM spells it.</summary>
    public static string NameOf(HumanBone bone) => Names[(int)bone];

    /// <summary>The bone a name names, VRM's spelling or snake case; false for none.</summary>
    public static bool TryParse(string name, out HumanBone bone) => ByName.TryGetValue(name, out bone);

    private static string[] BuildNames()
    {
        var names = new string[Count];
        for (var at = 0; at < Count; at++)
        {
            var name = ((HumanBone)at).ToString();
            names[at] = char.ToLowerInvariant(name[0]) + name[1..];
        }
        return names;
    }

    private static Dictionary<string, HumanBone> BuildLookup()
    {
        var lookup = new Dictionary<string, HumanBone>(StringComparer.Ordinal);
        for (var at = 0; at < Count; at++)
        {
            lookup[Names[at]] = (HumanBone)at;
            lookup[SnakeCase(Names[at])] = (HumanBone)at;
        }
        return lookup;
    }

    private static string SnakeCase(string name)
    {
        var text = new System.Text.StringBuilder(name.Length + 4);
        foreach (var letter in name)
        {
            if (char.IsUpper(letter)) text.Append('_').Append(char.ToLowerInvariant(letter));
            else text.Append(letter);
        }
        return text.ToString();
    }
}
