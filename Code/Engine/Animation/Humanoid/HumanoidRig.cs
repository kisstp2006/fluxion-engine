// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Skeletons;

namespace Fluxion.Animation.Humanoid;

/// <summary>What a track of a person's bone moves of it: its turn, or the hips' place.</summary>
public enum HumanChannel : byte { Rotation, Position }

/// <summary>
/// How a person's animation is put on one of an avatar's bones. A person's track keys a bone in a person's own
/// space, as VRM lays one out: a T-pose facing +Z, up +Y, its left +X, every bone turned nought at rest; the hips'
/// place over how high they stand at rest. So a clip made on one person plays on every other.
/// <para>A bone turned <c>q</c> in the person's space is turned <c>P⁻¹ · F q F⁻¹ · R</c> from what it turns from:
/// <c>R</c> how it is turned at rest in its model's space, <c>P</c> how what it turns from is, <c>F</c> the turn to the
/// way the avatar faces (half a turn for a VRM 0.x). Its hips go to <c>H⁻¹ · F (p h)</c>: <c>p</c> their place,
/// <c>h</c> how high they are at rest, <c>H</c> where what they hang from is at rest.</para>
/// </summary>
public readonly record struct HumanoidFit(HumanChannel Channel, Quaternion Rest, Quaternion ParentRest, Quaternion Facing,
                                          BoneTransform HipsParent, Vector3 HipsRest)
{
    /// <summary>How high hips this far below one stand is taken as one: hips at the floor are kept as they are.</summary>
    private const float LeastHeight = 0.01f;

    public static HumanoidFit Turn(Quaternion rest, Quaternion parentRest, Quaternion facing) =>
        new(HumanChannel.Rotation, rest, parentRest, facing, BoneTransform.Identity, Vector3.UnitY);

    public static HumanoidFit Place(BoneTransform parent, Vector3 atRest, Quaternion facing) =>
        new(HumanChannel.Position, Quaternion.Identity, Quaternion.Identity, facing, parent, atRest);

    /// <summary>The bone's turn from what it turns from, for one turned <paramref name="turn"/> from rest in the
    /// person's space.</summary>
    public Quaternion Onto(Quaternion turn) =>
        Quaternion.Normalize(Quaternion.Conjugate(ParentRest) * (Facing * turn * Quaternion.Conjugate(Facing)) * Rest);

    /// <summary>The hips' place from what they hang from, for <paramref name="place"/> in the person's space.</summary>
    public Vector3 Onto(Vector3 place) => HipsParent.ApplyInverse(Vector3.Transform(place * HeightOf(HipsRest), Facing));

    /// <summary>What turns the bone further, after its own turn, for a person's bone that is turned further by <paramref name="turn"/> in the person's space.</summary>
    public Quaternion OntoFurther(Quaternion turn) => Quaternion.Normalize(Onto(turn) * Quaternion.Conjugate(Rest) * ParentRest);

    /// <summary>How far the hips go on from what they hang from, for a way of <paramref name="by"/> in the person's space.</summary>
    public Vector3 OntoFurther(Vector3 by) => Onto(by) - Onto(Vector3.Zero);

    /// <summary>Where it is at rest in the person's space: nothing turned, or the hips at rest over their height.</summary>
    public Vector3 RestPlace => Vector3.Transform(HipsRest, Quaternion.Conjugate(Facing)) / HeightOf(HipsRest);

    /// <summary>How high hips at <paramref name="atRest"/> stand: their height, or one for hips at the floor.</summary>
    public static float HeightOf(Vector3 atRest) => atRest.Y > LeastHeight ? atRest.Y : 1;

    /// <summary>A file's bone turned <paramref name="local"/> from its parent node, as a turn in the person's space,
    /// where in the file's space it is turned <paramref name="rest"/> at rest, its parent <paramref name="parentRest"/>,
    /// and the file faces <paramref name="facing"/>.</summary>
    public static Quaternion TurnFromFile(Quaternion parentRest, Quaternion rest, Quaternion facing, Quaternion local) =>
        Quaternion.Normalize(Quaternion.Conjugate(facing) * (parentRest * local * Quaternion.Conjugate(rest)) * facing);

    /// <summary>A file's hips at <paramref name="local"/> from their parent node as a place in the person's space.</summary>
    public static Vector3 PlaceFromFile(BoneTransform parent, Vector3 atRest, Quaternion facing, Vector3 local) =>
        Vector3.Transform(parent.Apply(local), Quaternion.Conjugate(facing)) / HeightOf(atRest);
}

/// <summary>Where one of a person's bones is from the avatar's root: the entity at <see cref="Path"/> (empty for the
/// root) and its skeleton's bone called <see cref="Bone"/>, or the entity itself where that is empty.</summary>
public readonly record struct BonePlace(string Path, string Bone = "");

/// <summary>How a bone is turned at rest, and what it turns from, both in its model's space.</summary>
public readonly record struct BoneRest(Quaternion Turn, Quaternion ParentTurn)
{
    public static BoneRest Identity => new(Quaternion.Identity, Quaternion.Identity);
}

/// <summary>An eye a look turns: where it is, and how it and what it turns from are turned at rest.</summary>
public readonly record struct EyeBone(BonePlace Place, Quaternion Rest, Quaternion ParentRest);

/// <summary>How far eyes go for what is so many degrees off: up to <see cref="InputMax"/>, as far as
/// <see cref="OutputScale"/>.</summary>
public readonly record struct RangeMap(float InputMax = 90, float OutputScale = 10)
{
    public float Map(float degrees) => OutputScale * Math.Clamp(degrees / InputMax, 0, 1);
}

/// <summary>Whether a look turns eye bones or makes look expressions.</summary>
public enum LookAtKind : byte { Bone, Expression }

/// <summary>How an avatar looks at things: its eyes <see cref="Offset"/> from its head bone, each eye outward by the
/// outer map, inward by the inner, down and up by those.</summary>
public sealed record LookAtMaps
{
    public LookAtKind Kind { get; init; }
    public Vector3 Offset { get; init; } = new(0, 0.06f, 0);
    public RangeMap HorizontalInner { get; init; } = new();
    public RangeMap HorizontalOuter { get; init; } = new();
    public RangeMap VerticalDown { get; init; } = new();
    public RangeMap VerticalUp { get; init; } = new();
}

/// <summary>Who may wear an avatar.</summary>
public enum AllowedUsers : byte { OnlyAuthor, OnlySeparatelyLicensed, Everyone }

/// <summary>What an avatar may be used for: each what those before it are, and more.</summary>
public enum AllowedCommerce : byte { PersonalNonProfit, PersonalProfit, Corporation }

/// <summary>Whether an avatar may be changed, and the changed one given on.</summary>
public enum AllowedModification : byte { Prohibited, Allowed, AllowedAndRedistributed }

/// <summary>What a VRM says of itself: who made it, and what may be done with it. Where it says something its VRM version
/// has not, the least is allowed.</summary>
public sealed record AvatarMeta
{
    public string Name { get; init; } = "";
    /// <summary>The avatar's own version, as its author counts them.</summary>
    public string Version { get; init; } = "";
    /// <summary>The version of VRM it is written in.</summary>
    public string SpecVersion { get; init; } = "";
    public IReadOnlyList<string> Authors { get; init; } = [];
    public string Copyright { get; init; } = "";
    public string Contact { get; init; } = "";
    /// <summary>What it was made after.</summary>
    public IReadOnlyList<string> References { get; init; } = [];
    public string ThirdPartyLicenses { get; init; } = "";
    /// <summary>A VRM 0.x's licence by name, <c>CC_BY</c> say; empty for a VRM 1.0, which has its address.</summary>
    public string LicenseName { get; init; } = "";
    public string LicenseUrl { get; init; } = "";
    public string OtherLicenseUrl { get; init; } = "";
    public string OtherPermissionUrl { get; init; } = "";

    public AllowedUsers Users { get; init; }
    public AllowedCommerce Commerce { get; init; }
    public AllowedModification Modification { get; init; }
    public bool Redistribution { get; init; }
    /// <summary>Whether who made it has to be named where it is shown.</summary>
    public bool CreditNeeded { get; init; } = true;
    /// <summary>Whether it may do violent things; null where the file does not say, as for each below.</summary>
    public bool? ViolentUse { get; init; }
    public bool? SexualUse { get; init; }
    public bool? PoliticalOrReligiousUse { get; init; }
    public bool? AntisocialOrHatefulUse { get; init; }
}

/// <summary>
/// A model's person: where each of its bones is and how it is turned at rest, how it faces and looks, what it says of
/// itself, and what swings on it. Kept by an <see cref="Avatars.Avatar3D"/> on the avatar's root.
/// </summary>
public sealed class HumanoidRig
{
    private readonly BonePlace?[] _bones = new BonePlace?[HumanBones.Count];
    private readonly BoneRest[] _rests = new BoneRest[HumanBones.Count];

    public HumanoidRig() => Array.Fill(_rests, BoneRest.Identity);

    /// <summary>Where its hips are at rest in its model's space: how high a person's hips are put.</summary>
    public Vector3 HipsRest { get; set; } = Vector3.UnitY;
    /// <summary>Where what its hips hang from is at rest, in its model's space.</summary>
    public BoneTransform HipsParent { get; set; } = BoneTransform.Identity;
    /// <summary>The turn from facing +Z to the way it faces: half a turn for a VRM 0.x.</summary>
    public Quaternion Facing { get; set; } = Quaternion.Identity;
    /// <summary>How its head is turned at rest, in its model's space.</summary>
    public Quaternion HeadRest { get; set; } = Quaternion.Identity;
    public LookAtMaps LookAt { get; set; } = new();
    public EyeBone? LeftEye { get; set; }
    public EyeBone? RightEye { get; set; }
    public AvatarMeta Meta { get; set; } = new();
    /// <summary>What swings on it, each spring before those it carries, and what keeps them out.</summary>
    public List<Avatars.Spring> Springs { get; } = [];
    public List<Avatars.SpringCollider> Colliders { get; } = [];
    /// <summary>Nodes turned by others, in the order they are worked out.</summary>
    public List<Avatars.NodeConstraint> Constraints { get; } = [];
    /// <summary>Who sees each of its meshes: from its own eyes, from elsewhere, or both.</summary>
    public List<Avatars.FirstPersonMesh> FirstPerson { get; } = [];

    public BonePlace? PlaceOf(HumanBone bone) => _bones[(int)bone];
    public BoneRest RestOf(HumanBone bone) => _rests[(int)bone];

    public void SetBone(HumanBone bone, BonePlace place, BoneRest rest)
    {
        _bones[(int)bone] = place;
        _rests[(int)bone] = rest;
    }

    public void SetBone(HumanBone bone, BonePlace place) => _bones[(int)bone] = place;

    /// <summary>How <paramref name="bone"/> is fitted for <paramref name="channel"/>: none for a bone it has not, or a
    /// place of any but its hips.</summary>
    public HumanoidFit? FitOf(HumanBone bone, HumanChannel channel)
    {
        if (_bones[(int)bone] == null) return null;
        if (channel == HumanChannel.Rotation) return HumanoidFit.Turn(_rests[(int)bone].Turn, _rests[(int)bone].ParentTurn, Facing);
        return bone == HumanBone.Hips ? HumanoidFit.Place(HipsParent, HipsRest, Facing) : null;
    }
}
