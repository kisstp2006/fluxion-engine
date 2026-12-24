// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Import;

namespace Fluxion.Plugins.Import;

/// <summary>Which of a person's bones the nodes of a Mixamo rig are, by their names: <c>mixamorig:LeftArm</c>, or
/// <c>mixamorig_LeftArm</c> as Blender may write it.</summary>
internal static class MixamoBones
{
    private const string RigName = "mixamorig";

    /// <summary>Mixamo's names and VRM 1.0's, of the body and of a side's limbs and fingers.</summary>
    private static readonly (string Mixamo, string Bone)[] Body =
        [("Hips", "hips"), ("Spine", "spine"), ("Spine1", "chest"), ("Spine2", "upperChest"), ("Neck", "neck"), ("Head", "head")];

    private static readonly (string Mixamo, string Bone)[] Side =
    [
        ("Shoulder", "Shoulder"), ("Arm", "UpperArm"), ("ForeArm", "LowerArm"), ("Hand", "Hand"),
        ("UpLeg", "UpperLeg"), ("Leg", "LowerLeg"), ("Foot", "Foot"), ("ToeBase", "Toes"),
        ("HandThumb1", "ThumbMetacarpal"), ("HandThumb2", "ThumbProximal"), ("HandThumb3", "ThumbDistal"),
        ("HandIndex1", "IndexProximal"), ("HandIndex2", "IndexIntermediate"), ("HandIndex3", "IndexDistal"),
        ("HandMiddle1", "MiddleProximal"), ("HandMiddle2", "MiddleIntermediate"), ("HandMiddle3", "MiddleDistal"),
        ("HandRing1", "RingProximal"), ("HandRing2", "RingIntermediate"), ("HandRing3", "RingDistal"),
        ("HandPinky1", "LittleProximal"), ("HandPinky2", "LittleIntermediate"), ("HandPinky3", "LittleDistal"),
    ];

    private static readonly Dictionary<string, string> BoneOf = Body
        .Concat(Side.Select(pair => ("Left" + pair.Mixamo, "left" + pair.Bone))).Concat(Side.Select(pair => ("Right" + pair.Mixamo, "right" + pair.Bone)))
        .ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);

    /// <summary>The bones among a model's nodes, the first node of a name being it.</summary>
    public static List<HumanBoneNode> Find(ImportedModel model)
    {
        var found = new List<HumanBoneNode>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            var name = model.Nodes[node].Name;
            if (BoneOf.TryGetValue(OwnNameOf(name), out var bone) && known.Add(bone)) found.Add(new(bone, name));
        }
        return found;
    }

    private static string OwnNameOf(string name)
    {
        var mark = name.LastIndexOf(':');
        if (mark < 0 && name.StartsWith(RigName, StringComparison.Ordinal)) mark = name.IndexOf('_');
        return name[(mark + 1)..];
    }
}
