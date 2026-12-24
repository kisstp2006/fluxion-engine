// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XRBody;

namespace Fluxion.Plugins.XR.Testing;

/// <summary>The avatar's body on a small skeleton made here: its head, hands and feet where they are asked, its joints
/// bending the way a person's do, and its feet stepping one at a time.</summary>
internal static class BodyTests
{
    private const float Within = 1e-3f;

    /// <summary>A person 1.7 m tall in a T-pose facing +z, one finger a hand. Its bones are turned at rest, as an avatar's
    /// often are, which must not show.</summary>
    private static (HumanoidRig Rig, SkeletonPose Pose) Person()
    {
        var places = Places();
        var order = places.Keys.ToList();
        var bones = new Bone[order.Count];
        var rig = new HumanoidRig { HipsRest = places[HumanBone.Hips].Place };
        BoneTransform AtRest(HumanBone bone) => new(places[bone].Place, Quaternion.CreateFromYawPitchRoll((int)bone, 0.3f * (int)bone, 0.1f), Vector3.One);
        for (var at = 0; at < bones.Length; at++)
        {
            var parent = places[order[at]].Parent;
            var above = parent is { } name ? AtRest(name) : BoneTransform.Identity;
            bones[at] = new Bone(order[at].ToString(), parent is { } known ? order.IndexOf(known) : -1) { Rest = AtRest(order[at]).RelativeTo(above) };
            rig.SetBone(order[at], new BonePlace("", order[at].ToString()));
        }
        return (rig, new SkeletonPose(new Skeleton(bones), default));
    }

    /// <summary>Its bones, each with the one it hangs from and its place at rest.</summary>
    private static Dictionary<HumanBone, (HumanBone? Parent, Vector3 Place)> Places()
    {
        var places = new Dictionary<HumanBone, (HumanBone? Parent, Vector3 Place)>
        {
            [HumanBone.Hips] = (null, new(0, 0.95f, 0)), [HumanBone.Spine] = (HumanBone.Hips, new(0, 1.05f, 0)),
            [HumanBone.Chest] = (HumanBone.Spine, new(0, 1.2f, 0)), [HumanBone.Neck] = (HumanBone.Chest, new(0, 1.45f, 0)),
            [HumanBone.Head] = (HumanBone.Neck, new(0, 1.55f, 0)),
            [HumanBone.LeftShoulder] = (HumanBone.Chest, new(0.03f, 1.4f, 0)), [HumanBone.LeftUpperArm] = (HumanBone.LeftShoulder, new(0.15f, 1.4f, 0)),
            [HumanBone.LeftLowerArm] = (HumanBone.LeftUpperArm, new(0.43f, 1.4f, 0)), [HumanBone.LeftHand] = (HumanBone.LeftLowerArm, new(0.68f, 1.4f, 0)),
            [HumanBone.LeftMiddleProximal] = (HumanBone.LeftHand, new(0.77f, 1.4f, 0)), [HumanBone.LeftMiddleIntermediate] = (HumanBone.LeftMiddleProximal, new(0.81f, 1.4f, 0)),
            [HumanBone.LeftMiddleDistal] = (HumanBone.LeftMiddleIntermediate, new(0.84f, 1.4f, 0)),
            [HumanBone.LeftUpperLeg] = (HumanBone.Hips, new(0.09f, 0.9f, 0)), [HumanBone.LeftLowerLeg] = (HumanBone.LeftUpperLeg, new(0.09f, 0.48f, 0)),
            [HumanBone.LeftFoot] = (HumanBone.LeftLowerLeg, new(0.09f, 0.08f, 0)),
        };
        foreach (var (bone, (parent, place)) in places.ToArray())
            if (HumanBones.MirrorOf(bone) != bone) places[HumanBones.MirrorOf(bone)] = (HumanBones.MirrorOf(parent!.Value), HumanBones.Mirrored(place));
        return places;
    }

    /// <summary>The same person as a model's file, of bones alone.</summary>
    public static string PersonFile()
    {
        var places = Places();
        var order = places.Keys.ToList();
        static string NameOf(HumanBone bone) => char.ToLowerInvariant(bone.ToString()[0]) + bone.ToString()[1..];
        var nodes = order.Select(bone =>
        {
            var (parent, place) = places[bone];
            var at = parent is { } above ? place - places[above].Place : place;
            var children = string.Join(",", order.Where(other => places[other].Parent == bone).Select(other => order.IndexOf(other)));
            var hung = children.Length > 0 ? $",\"children\":[{children}]" : "";
            return FormattableString.Invariant($"{{\"name\":\"{NameOf(bone)}\",\"translation\":[{at.X},{at.Y},{at.Z}]{hung}}}");
        });
        var bones = string.Join(",", order.Select(bone => $"\"{NameOf(bone)}\":{{\"node\":{order.IndexOf(bone)}}}"));
        return """
            { "asset": { "version": "2.0" }, "extensionsUsed": [ "VRMC_vrm" ], "scene": 0, "scenes": [ { "nodes": [ 0 ] } ],
              "nodes": [ NODES ], "skins": [ { "joints": [ JOINTS ] } ],
              "extensions": { "VRMC_vrm": { "specVersion": "1.0", "meta": { "name": "Person", "authors": [ "Test" ], "licenseUrl": "https://vrm.dev/licenses/1.0/" },
                "humanoid": { "humanBones": { BONES } } } } }
            """.Replace("NODES", string.Join(",", nodes)).Replace("JOINTS", string.Join(",", Enumerable.Range(0, order.Count))).Replace("BONES", bones);
    }

    public static void Run(Action<bool, string> check)
    {
        var (rig, pose) = Person();
        var body = new BodyPose(rig, pose, BoneTransform.Identity);
        check(body.IsWhole, "a person's skeleton is whole");

        void Near(Vector3 wanted, Vector3 found, string what) => check(Vector3.Distance(wanted, found) < Within, $"{what}: {found}, wanted {wanted}");

        // Standing, the head turned aside and down.
        var headTurn = Quaternion.CreateFromYawPitchRoll(0.7f, 0.4f, 0);
        var head = new Vector3(0.05f, 1.5f, 0.1f);
        body.PoseTorso(head, headTurn, lean: 0.2f);
        Near(head, body.PlaceOf(HumanBone.Head), "the head is where it is asked");

        // Both hands before the chest, a little below the shoulders: the elbows hang below the line to them.
        foreach (var side in new[] { XrHand.Left, XrHand.Right })
        {
            var out_ = side == XrHand.Left ? 1 : -1;
            var wrist = new Vector3(out_ * 0.15f, 1.2f, 0.4f);
            body.PoseArm(side, new HandGoal { Wrist = wrist, Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -out_ * MathF.PI / 2), Others = 1 });
            var (shoulder, elbow, hand, knuckle, tip) = (body.PlaceOf(BodyPose.On(side, HumanBone.LeftUpperArm)), body.PlaceOf(BodyPose.On(side, HumanBone.LeftLowerArm)),
                body.PlaceOf(BodyPose.On(side, HumanBone.LeftHand)), body.PlaceOf(BodyPose.On(side, HumanBone.LeftMiddleProximal)), body.PlaceOf(BodyPose.On(side, HumanBone.LeftMiddleDistal)));
            Near(wrist, hand, $"the {side} hand is where it is asked");
            check(elbow.Y < (shoulder.Y + hand.Y) / 2 && elbow.X * out_ > 0, $"the {side} elbow hangs outward: {elbow}");
            Near(wrist + Vector3.UnitZ * 0.09f, knuckle, $"the {side} hand's fingers point ahead");
            check(tip.Y < knuckle.Y - 0.02f, $"and close downward, into the palm: {knuckle} to {tip}");
            check(MathF.Abs(Vector3.Distance(shoulder, elbow) - 0.28f) < Within && MathF.Abs(Vector3.Distance(elbow, hand) - 0.25f) < Within, "with no bone longer or shorter");
        }
        body.PoseArm(XrHand.Left, new HandGoal { Wrist = new Vector3(3, 1.4f, 0), Turn = Quaternion.Identity });
        check(Vector3.Distance(body.PlaceOf(HumanBone.LeftUpperArm), body.PlaceOf(HumanBone.LeftHand)) is > 0.52f and < 0.531f, "a hand out of reach stretches the arm and no more");

        // Crouched, the knees go ahead over the feet.
        body.PoseTorso(new Vector3(0, 1.1f, 0.2f), Quaternion.Identity, 0.5f);
        foreach (var side in new[] { XrHand.Left, XrHand.Right })
        {
            var ankle = new Vector3(side == XrHand.Left ? 0.1f : -0.1f, 0.08f, 0);
            body.PoseLeg(side, new FootGoal { Ankle = ankle, Turn = Quaternion.Identity });
            var (hip, knee) = (body.PlaceOf(BodyPose.On(side, HumanBone.LeftUpperLeg)), body.PlaceOf(BodyPose.On(side, HumanBone.LeftLowerLeg)));
            Near(ankle, body.PlaceOf(BodyPose.On(side, HumanBone.LeftFoot)), $"the {side} foot stands where it is put");
            check(knee.Z > ankle.Z + 0.1f && knee.Z > hip.Z + 0.1f, $"the {side} knee bends ahead: hip {hip}, knee {knee}");
        }

        Steps(check);
        Profile(check);
    }

    /// <summary>A body walking at 1.4 m/s for two seconds, then standing.</summary>
    private static void Steps(Action<bool, string> check)
    {
        const float seconds = 1f / 72, speed = 1.4f;
        var steps = new Footsteps();
        var (hips, bothUp, taken, farthest, left, right) = (Vector3.Zero, 0, 0, 0f, true, true);
        void Frame(Vector3 velocity)
        {
            hips += velocity * seconds;
            var (homeLeft, homeRight) = (hips + Vector3.UnitX * 0.09f, hips - Vector3.UnitX * 0.09f);
            steps.Update(homeLeft, homeRight, 0, velocity, 1, seconds);
            var (leftDown, rightDown) = (steps[XrHand.Left].Place.Y < 0.02f, steps[XrHand.Right].Place.Y < 0.02f);
            if (!leftDown && !rightDown) bothUp++;
            if ((left && !leftDown) || (right && !rightDown)) taken++;
            (left, right) = (leftDown, rightDown);
            farthest = MathF.Max(farthest, MathF.Max(Vector3.Distance(steps[XrHand.Left].Place, homeLeft), Vector3.Distance(steps[XrHand.Right].Place, homeRight)));
        }
        for (var frame = 0; frame < 144; frame++) Frame(Vector3.UnitZ * speed);
        check(taken is >= 5 and <= 14 && bothUp == 0, $"walking takes a step after another, a foot always down: {taken} steps, {bothUp} frames with both up");
        check(farthest < 0.6f, $"and leaves no foot behind: {farthest} m");
        for (var frame = 0; frame < 144; frame++) Frame(Vector3.Zero);
        check(Vector3.Distance(steps[XrHand.Left].Place, hips + Vector3.UnitX * 0.09f) < 0.06f && Vector3.Distance(steps[XrHand.Right].Place, hips - Vector3.UnitX * 0.09f) < 0.06f,
              "and both end under a body that stands");
    }

    private static void Profile(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-xr-profile-test");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        var player = PlayerProfile.Read(folder);
        check(player is { Avatar: "", EyeHeight: 0 }, "a new player has no avatar and no height");
        (player.Avatar, player.EyeHeight) = ("C:/me.vrm", 1.62f);
        player.Write();
        check(PlayerProfile.Read(folder) is { Avatar: "C:/me.vrm", EyeHeight: 1.62f }, "and what they choose is there in the next game");
        File.WriteAllText(Path.Combine(folder, "vr-player.json"), "{ broken");
        check(PlayerProfile.Read(folder) is { Avatar: "", EyeHeight: 0 }, "a file that cannot be read is an empty one");
        Directory.Delete(folder, recursive: true);
    }
}
