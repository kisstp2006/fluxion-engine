// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRBody;

/// <summary>Where a hand is to be, in the person's space: its wrist, how it is turned from a T-pose, and how far its
/// fingers are closed, from 0 to 1. <see cref="Fingers"/>, where the headset sees them, says how each is turned.</summary>
internal struct HandGoal
{
    public Vector3 Wrist;
    public Quaternion Turn;
    public float Index, Others;
    /// <summary>A turn from the T-pose for each of <see cref="BodyPose.FingerBones"/> bones; null to close them.</summary>
    public Quaternion[]? Fingers;
}

/// <summary>Where a foot stands, in the person's space: its ankle, and how it is turned from the T-pose.</summary>
internal struct FootGoal
{
    public Vector3 Ankle;
    public Quaternion Turn;
}

/// <summary>
/// Poses a person's skeleton from where the head, the hands and the feet are to be. It works in the person's space, as VRM
/// lays one out: a T-pose facing +z, up +y, the left hand at +x, the floor at nought. The torso hangs from the head, so the
/// head is always exactly where it is asked; the arms and the legs then bend to reach their goals.
/// </summary>
internal sealed class BodyPose
{
    public const int FingerBones = 15, WholeHand = -1;
    private const int BonesPerFinger = 3;

    /// <summary>How far the torso leans forward for each torso's length the head comes down, and the most, in radians.</summary>
    private const float LeanPerDrop = 0.9f, MostLean = 0.9f;
    /// <summary>How much of the torso's lean the hips take, and of the head's turn from the hips the chest and the neck.</summary>
    private const float HipsLean = 0.6f, ChestTurn = 0.35f, NeckTurn = 0.6f;
    /// <summary>How much of an arm's direction the shoulder follows, and of a hand's roll the forearm.</summary>
    private const float ShoulderFollows = 0.15f, ForearmRoll = 0.5f;
    /// <summary>A limb never quite straightens, which would leave its joint no way to bend.</summary>
    private const float Straightest = 0.999f;
    private const float Nearness = 1e-5f;
    /// <summary>From the wrist to the middle of the palm, in the way to the middle finger's root, and out of the palm, in
    /// metres.</summary>
    private const float PalmAlongHand = 0.85f, PalmOut = 0.025f;
    private const float GuessedPalm = 0.08f;

    /// <summary>How far each bone of a finger is bent from the hand's line in a relaxed hand and in a fist, in radians.</summary>
    private static readonly float[] Relaxed = [0.2f, 0.5f, 0.7f], Fist = [1.25f, 2.75f, 3.5f];
    /// <summary>How far the thumb folds under the hand with the other fingers, in radians.</summary>
    private const float ThumbFolds = 0.5f;

    /// <summary>Where a left hand hangs from its shoulder, in arm's lengths.</summary>
    private static readonly Vector3 HangsAt = new(0.15f, -0.95f, 0.1f);

    /// <summary>Where an elbow points, in the person's space, for a left arm: down, out and back; and a knee: ahead, and a
    /// little out.</summary>
    private static readonly Vector3 LeftElbow = new(0.45f, -1, -0.45f), LeftKnee = new(0.12f, 0, 1);

    private readonly SkeletonPose _pose;
    private readonly int[] _bones = new int[HumanBones.Count];
    private readonly BoneTransform[] _rests = new BoneTransform[HumanBones.Count];
    /// <summary>Where the skeleton is in its model, and the turn from the person's space to the model's and to the skeleton's.</summary>
    private readonly BoneTransform _model;
    private readonly Quaternion _facing, _toSkeleton;

    public BodyPose(HumanoidRig rig, SkeletonPose pose, BoneTransform model)
    {
        _pose = pose;
        (_model, _facing) = (model, rig.Facing);
        _toSkeleton = Quaternion.Conjugate(model.Rotation) * rig.Facing;
        var globals = new Matrix4x4[pose.Skeleton.Count];
        pose.Skeleton.RestGlobals(globals);
        for (var bone = 0; bone < _bones.Length; bone++)
        {
            _bones[bone] = rig.PlaceOf((HumanBone)bone) is { } place ? pose.Skeleton.Find(place.Bone) : -1;
            if (_bones[bone] >= 0) _rests[bone] = BoneTransform.FromMatrix(globals[_bones[bone]]);
        }
        Eyes = Has(HumanBone.LeftEye) && Has(HumanBone.RightEye)
            ? (RestOf(HumanBone.LeftEye) + RestOf(HumanBone.RightEye)) / 2
            : RestOf(HumanBone.Head) + Vector3.Transform(Vector3.Transform(rig.LookAt.Offset, _rests[(int)HumanBone.Head].Rotation), Quaternion.Conjugate(_toSkeleton));
    }

    /// <summary>Between the eyes of the person standing at rest.</summary>
    public Vector3 Eyes { get; }

    /// <summary>Whether the skeleton has every bone a body needs.</summary>
    public bool IsWhole => Has(HumanBone.Hips) && Has(HumanBone.Spine) && Has(HumanBone.Head) &&
                           Has(HumanBone.LeftUpperArm) && Has(HumanBone.LeftLowerArm) && Has(HumanBone.LeftHand) &&
                           Has(HumanBone.RightUpperArm) && Has(HumanBone.RightLowerArm) && Has(HumanBone.RightHand) &&
                           Has(HumanBone.LeftUpperLeg) && Has(HumanBone.LeftLowerLeg) && Has(HumanBone.LeftFoot) &&
                           Has(HumanBone.RightUpperLeg) && Has(HumanBone.RightLowerLeg) && Has(HumanBone.RightFoot);

    public bool Has(HumanBone bone) => _bones[(int)bone] >= 0;

    /// <summary>Where a bone is at rest, in the person's space.</summary>
    public Vector3 RestOf(HumanBone bone) => ToPerson(_rests[(int)bone].Translation);

    /// <summary>Where a bone is now, in the person's space.</summary>
    public Vector3 PlaceOf(HumanBone bone) => ToPerson(_pose.PlaceOf(_bones[(int)bone]).Translation);

    private Vector3 ToPerson(Vector3 inSkeleton) => Vector3.Transform(_model.Apply(inSkeleton), Quaternion.Conjugate(_facing));
    private Vector3 ToSkeleton(Vector3 inPerson) => _model.ApplyInverse(Vector3.Transform(inPerson, _facing));

    /// <summary>The bone of the right side for a bone of the left one, on the right side; else the bone itself.</summary>
    public static HumanBone On(XrHand side, HumanBone left) => side == XrHand.Left ? left : HumanBones.MirrorOf(left);

    /// <summary>A direction given for the left side, as the side has it.</summary>
    private static Vector3 On(XrHand side, Vector3 left) => side == XrHand.Left ? left : HumanBones.Mirrored(left);

    /// <summary>From the wrist to the middle of what the hand holds, at rest, in the person's space.</summary>
    public Vector3 PalmOf(XrHand side)
    {
        var finger = On(side, HumanBone.LeftMiddleProximal);
        var along = Has(finger) ? (RestOf(finger) - RestOf(On(side, HumanBone.LeftHand))) * PalmAlongHand : On(side, Vector3.UnitX * GuessedPalm);
        return along - Vector3.UnitY * PalmOut;
    }

    /// <summary>How far the torso leans with the eyes at <paramref name="eyes"/> high.</summary>
    public float LeanAt(float eyes, bool seated)
    {
        var torso = RestOf(HumanBone.Head).Y - RestOf(HumanBone.Hips).Y;
        return seated ? 0 : Math.Clamp((Eyes.Y - eyes) / torso * LeanPerDrop, 0, MostLean);
    }

    /// <summary>From the hips to the head's bone in a torso that leans so far.</summary>
    public Vector3 Torso(float lean) =>
        Vector3.Transform(RestOf(HumanBone.Head) - RestOf(HumanBone.Hips), Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean));

    /// <summary>The torso hung from the head: its bone at <paramref name="head"/>, turned <paramref name="turn"/> from the
    /// T-pose, the back leaning <paramref name="lean"/> forward and turning part of the way after the head.</summary>
    public void PoseTorso(Vector3 head, Quaternion turn, float lean)
    {
        Quaternion Leaning(float share) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * share);
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2 * MathF.Atan2(turn.Y, turn.W));
        var chest = Quaternion.Slerp(Quaternion.Identity, yaw, ChestTurn) * Leaning(1);
        Turn(HumanBone.Hips, Leaning(HipsLean));
        Turn(HumanBone.Spine, Leaning(1));
        Turn(HumanBone.Chest, Quaternion.Slerp(Leaning(1), chest, 0.5f));
        Turn(HumanBone.UpperChest, chest);
        Turn(HumanBone.Neck, Quaternion.Slerp(chest, turn, NeckTurn));
        Turn(HumanBone.Head, turn);
        _pose.MoveTo(_bones[(int)HumanBone.Hips], ToSkeleton(PlaceOf(HumanBone.Hips) + head - PlaceOf(HumanBone.Head)));
    }

    public void PoseArm(XrHand side, in HandGoal goal)
    {
        var (shoulder, upper) = (On(side, HumanBone.LeftShoulder), On(side, HumanBone.LeftUpperArm));
        var chest = TurnOf(Has(HumanBone.UpperChest) ? HumanBone.UpperChest : Has(HumanBone.Chest) ? HumanBone.Chest : HumanBone.Spine);
        var outward = Vector3.Transform(On(side, Vector3.UnitX), chest);
        if (Has(shoulder)) Turn(shoulder, Quaternion.Slerp(Quaternion.Identity, Between(outward, goal.Wrist - PlaceOf(shoulder)), ShoulderFollows) * chest);
        Bend(upper, On(side, HumanBone.LeftLowerArm), On(side, HumanBone.LeftHand), goal.Wrist, Vector3.Transform(On(side, LeftElbow), chest),
             On(side, -Vector3.UnitZ), goal.Turn, ForearmRoll);
        PoseFingers(side, goal);
    }

    /// <summary>How far ahead of the hips a sitting player's foot is, its shin upright under a knee as high as hips at
    /// <paramref name="hips"/> let it be.</summary>
    public float SittingReach(XrHand side, float hips)
    {
        var (upper, lower, foot) = (RestOf(On(side, HumanBone.LeftUpperLeg)), RestOf(On(side, HumanBone.LeftLowerLeg)), RestOf(On(side, HumanBone.LeftFoot)));
        var thigh = Vector3.Distance(upper, lower);
        var drop = hips + upper.Y - RestOf(HumanBone.Hips).Y - lower.Y;
        return MathF.Sqrt(MathF.Max(thigh * thigh - drop * drop, 0));
    }

    public void PoseLeg(XrHand side, in FootGoal goal) =>
        Bend(On(side, HumanBone.LeftUpperLeg), On(side, HumanBone.LeftLowerLeg), On(side, HumanBone.LeftFoot), goal.Ankle,
             Vector3.Transform(On(side, LeftKnee), goal.Turn), Vector3.UnitZ, goal.Turn, 0);

    /// <summary>A hand hanging beside the hip, for one the headset does not see.</summary>
    public HandGoal Hanging(XrHand side)
    {
        var (upper, wrist) = (On(side, HumanBone.LeftUpperArm), On(side, HumanBone.LeftHand));
        return new HandGoal
        {
            Wrist = PlaceOf(upper) + On(side, HangsAt) * Vector3.Distance(RestOf(upper), RestOf(wrist)),
            Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side == XrHand.Left ? -MathF.PI / 2 : MathF.PI / 2),
        };
    }

    /// <summary>The bones moved: the skeleton works out where they are.</summary>
    public void Moved() => _pose.Moved();

    /// <summary>Bends a limb of two bones so that its end is at <paramref name="goal"/>, or as near as it reaches, its
    /// joint toward <paramref name="toward"/>; at rest the joint would give toward <paramref name="restToward"/>.</summary>
    private void Bend(HumanBone upper, HumanBone lower, HumanBone end, Vector3 goal, Vector3 toward, Vector3 restToward, Quaternion endTurn, float roll)
    {
        var (restUpper, restLower) = (RestOf(lower) - RestOf(upper), RestOf(end) - RestOf(lower));
        var (upperLength, lowerLength) = (restUpper.Length(), restLower.Length());
        var top = PlaceOf(upper);
        var way = goal - top;
        var reach = Math.Clamp(way.Length(), MathF.Abs(upperLength - lowerLength) + Nearness, (upperLength + lowerLength) * Straightest);
        way = way.LengthSquared() < Nearness * Nearness ? Vector3.Normalize(restUpper) : Vector3.Normalize(way);
        var aside = toward - way * Vector3.Dot(toward, way);
        aside = aside.LengthSquared() < Nearness ? AnyAcross(way) : Vector3.Normalize(aside);

        // The triangle of both bones and the way to the goal.
        var cosine = Math.Clamp((upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2 * upperLength * reach), -1, 1);
        var upperWay = way * cosine + aside * MathF.Sqrt(1 - cosine * cosine);
        var lowerWay = (way * reach - upperWay * upperLength) / lowerLength;
        var hinge = Vector3.Cross(aside, way);
        var restHinge = Vector3.Normalize(Vector3.Cross(restToward, Vector3.Normalize(restUpper + restLower)));

        var lowerTurn = FromTo(restLower, restHinge, lowerWay, hinge);
        Turn(upper, FromTo(restUpper, restHinge, upperWay, hinge));
        if (roll > 0) lowerTurn *= Quaternion.CreateFromAxisAngle(Vector3.Normalize(restLower), roll * RollAbout(Vector3.Normalize(restLower), Quaternion.Conjugate(lowerTurn) * endTurn));
        Turn(lower, lowerTurn);
        Turn(end, endTurn);
    }

    /// <summary>The thumb, then the other fingers from the index on, each from its root.</summary>
    private static HumanBone FingerBone(XrHand side, int at) => On(side, (HumanBone)((int)HumanBone.LeftThumbMetacarpal + at));

    private void PoseFingers(XrHand side, in HandGoal goal)
    {
        // A left hand's fingers lie along +x: closing turns them down about z, and the right hand's the other way.
        var closing = side == XrHand.Left ? -1 : 1;
        for (var at = 0; at < FingerBones; at++)
        {
            var bone = FingerBone(side, at);
            if (!Has(bone)) continue;
            if (goal.Fingers is { } seen)
            {
                Turn(bone, seen[at]);
                continue;
            }
            var (finger, joint) = Math.DivRem(at, BonesPerFinger);
            var bent = finger == 0
                ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, ThumbFolds * goal.Others)
                : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, closing * float.Lerp(Relaxed[joint], Fist[joint], finger == 1 ? goal.Index : goal.Others));
            Turn(bone, goal.Turn * bent);
        }
    }

    /// <summary>The turn from the T-pose of the <paramref name="at"/>th finger bone, or of the <see cref="WholeHand"/>, for a
    /// joint the headset sees turned so: its -z along the bone and its y out of the hand's back.</summary>
    public Quaternion TurnOfJoint(XrHand side, int at, Quaternion joint)
    {
        var rest = at == WholeHand ? RestWay(On(side, HumanBone.LeftHand), On(side, HumanBone.LeftMiddleProximal), side) : FingerRest(side, at);
        return FromTo(rest, Vector3.UnitY, Vector3.Transform(-Vector3.UnitZ, joint), Vector3.Transform(Vector3.UnitY, joint));
    }

    /// <summary>Which way a finger's bone lies at rest: toward the next one, its last along the one before.</summary>
    private Vector3 FingerRest(XrHand side, int at)
    {
        var from = at % BonesPerFinger == BonesPerFinger - 1 ? at - 1 : at;
        return RestWay(FingerBone(side, from), FingerBone(side, from + 1), side);
    }

    private Vector3 RestWay(HumanBone from, HumanBone to, XrHand side) =>
        Has(from) && Has(to) && RestOf(to) - RestOf(from) is var way && way.LengthSquared() > Nearness * Nearness ? way : On(side, Vector3.UnitX);

    private void Turn(HumanBone bone, Quaternion turn)
    {
        var at = _bones[(int)bone];
        if (at >= 0) _pose.TurnTo(at, _toSkeleton * turn * Quaternion.Conjugate(_toSkeleton) * _rests[(int)bone].Rotation);
    }

    /// <summary>How a bone is turned from the T-pose now.</summary>
    private Quaternion TurnOf(HumanBone bone) =>
        Quaternion.Normalize(Quaternion.Conjugate(_toSkeleton) * _pose.PlaceOf(_bones[(int)bone]).Rotation * Quaternion.Conjugate(_rests[(int)bone].Rotation) * _toSkeleton);

    /// <summary>The turn that takes one direction to another, and what is across the first to across the second.</summary>
    private static Quaternion FromTo(Vector3 way, Vector3 across, Vector3 newWay, Vector3 newAcross) =>
        Quaternion.Normalize(Axes(newWay, newAcross) * Quaternion.Conjugate(Axes(way, across)));

    private static Quaternion Axes(Vector3 way, Vector3 across)
    {
        way = Vector3.Normalize(way);
        across -= way * Vector3.Dot(across, way);
        across = across.LengthSquared() < Nearness ? AnyAcross(way) : Vector3.Normalize(across);
        return Turning.FromAxes(way, across, Vector3.Cross(way, across));
    }

    private static Vector3 AnyAcross(Vector3 way) =>
        Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < MathF.Abs(way.X) ? Vector3.UnitY : Vector3.UnitX));

    private static Quaternion Between(Vector3 from, Vector3 to)
    {
        if (to.LengthSquared() < Nearness * Nearness) return Quaternion.Identity;
        to = Vector3.Normalize(to);
        var axis = Vector3.Cross(from, to);
        return axis.LengthSquared() < Nearness ? Quaternion.Identity
            : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(Vector3.Dot(from, to), -1, 1)));
    }

    /// <summary>How much of a turn is a roll about an axis, in radians, the shorter way.</summary>
    private static float RollAbout(Vector3 axis, Quaternion turn) =>
        MathF.IEEERemainder(2 * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W), MathF.Tau);
}
