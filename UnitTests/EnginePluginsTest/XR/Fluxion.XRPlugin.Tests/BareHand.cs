// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR.Testing;

/// <summary>A bare hand as a headset sees it, for the simulated runtime: made in the palm's space, where the fingers lie
/// along -z and the hand's back is +y.</summary>
internal static class BareHand
{
    private const int Fingers = 5, JointsPerFinger = 5;
    private const float FingerWidth = 0.02f, Radius = 0.008f, PalmRadius = 0.015f, PalmLength = 0.04f;
    private static readonly float[] Lengths = [0.06f, 0.04f, 0.025f, 0.02f];

    /// <summary>A hand whose palm is at <paramref name="palm"/>, each joint of its fingers bent <paramref name="bent"/>
    /// radians; pinching, the thumb's tip touches the index finger's.</summary>
    public static HandJointPlace[] At(bool left, Posef palm, float bent, bool pinching = false)
    {
        var joints = new HandJointPlace[XrHandTracker.JointCount];
        var thumbSide = left ? 1 : -1;
        void Put(int joint, Vector3 place, Quaternion turn, float radius) => joints[joint] = new HandJointPlace
        {
            Flags = SpaceLocationFlags.OrientationValid | SpaceLocationFlags.PositionValid | SpaceLocationFlags.OrientationTracked | SpaceLocationFlags.PositionTracked,
            Pose = new Posef { Position = palm.Position + Vector3.Transform(place, palm.Orientation), Orientation = palm.Orientation * turn }, Radius = radius,
        };
        Put((int)HandJoint.Palm, default, Quaternion.Identity, PalmRadius);
        Put((int)HandJoint.Wrist, new Vector3(0, 0, PalmLength), Quaternion.Identity, PalmRadius);
        for (var finger = 0; finger < Fingers; finger++)
        {
            // The thumb has a joint less, and lies out to its side.
            var thumb = finger == 0;
            var turn = thumb ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, -thumbSide * 0.7f) : Quaternion.Identity;
            var place = new Vector3(thumbSide * FingerWidth * (thumb ? 1.2f : 2.5f - finger), 0, PalmLength / 2);
            var first = thumb ? (int)HandJoint.ThumbMetacarpal : (int)HandJoint.IndexMetacarpal + (finger - 1) * JointsPerFinger;
            for (var joint = 0; joint < (thumb ? JointsPerFinger - 1 : JointsPerFinger); joint++)
            {
                if (joint > 0)
                {
                    place += Vector3.Transform(-Vector3.UnitZ * Lengths[joint - 1], turn);
                    if (!thumb) turn *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, -bent);
                }
                Put(first + joint, place, turn, Radius);
            }
        }
        if (pinching) joints[(int)HandJoint.ThumbTip].Pose.Position = joints[(int)HandJoint.IndexTip].Pose.Position + new Vector3(0, 0, 2 * Radius);
        return joints;
    }
}
