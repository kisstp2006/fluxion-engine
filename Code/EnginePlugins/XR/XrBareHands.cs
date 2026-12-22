// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>The player's bare hands, where the runtime follows their joints: read once a frame, and where a hand holds no
/// controller its joints stand in for one. A pinch of the thumb and the index finger pulls the trigger, a closed hand
/// squeezes the grip, and it points from the shoulder past the index finger's root, which shakes less than the finger.</summary>
internal sealed class XrBareHands : IDisposable
{
    /// <summary>The gap between the skins of the thumb's and the index finger's tips at which the trigger is fully pulled,
    /// and at which it is let go, in metres.</summary>
    private const float Pinched = 0.002f, PinchOpen = 0.03f;
    /// <summary>How far a finger is bent from its root to its tip in an open and in a closed hand, in radians.</summary>
    private const float OpenBend = 1, ClosedBend = 2.6f;
    /// <summary>From the palm's joint, in the middle of the hand, to the middle of what it holds, in metres.</summary>
    private const float PalmToGrip = 0.025f;
    /// <summary>A shoulder from between the eyes: how far to its side, below and behind, in metres.</summary>
    private const float ShoulderAside = 0.17f, ShoulderDown = 0.25f, ShoulderBehind = 0.05f;

    private const SpaceLocationFlags Placed = SpaceLocationFlags.OrientationValid | SpaceLocationFlags.PositionValid;
    private const double NanosecondsPerSecond = 1e9;

    /// <summary>The fingers that close on what is held, from their roots.</summary>
    private static readonly HandJoint[] Holding = [HandJoint.MiddleProximal, HandJoint.RingProximal, HandJoint.LittleProximal];
    /// <summary>From a finger's root to its last joint, and to its tip.</summary>
    private const int ToDistal = 2, ToTip = 3;

    /// <summary>The turn from a held grip to the palm's joint, for each hand: a grip's -y is along the fingers, the joint's
    /// -z, and its x is out of the left palm and into the right one, where the joint's y is out of the hand's back.</summary>
    private static readonly Quaternion[] GripInPalm =
        [Turning.FromAxes(-Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX), Turning.FromAxes(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX)];

    private readonly XrHandTracker?[] _trackers = new XrHandTracker?[XrControllers.HandCount];
    private readonly HandJointPlace[][] _joints = [new HandJointPlace[XrHandTracker.JointCount], new HandJointPlace[XrHandTracker.JointCount]];
    private readonly bool[] _seen = new bool[XrControllers.HandCount];
    private readonly Vector3[] _palmWas = new Vector3[XrControllers.HandCount];
    private long _timeWas;

    private XrBareHands() { }

    /// <summary>Follows both hands of <paramref name="session"/>; null where the headset cannot.</summary>
    public static XrBareHands? TryMake(XrSession session)
    {
        var hands = new XrBareHands();
        for (var hand = XrHand.Left; hand <= XrHand.Right; hand++)
            if (session.TryCreateHandTracker(hand == XrHand.Left, out var tracker)) hands._trackers[(int)hand] = tracker;
        if (hands._trackers.Any(tracker => tracker is not null)) return hands;
        return null;
    }

    /// <summary>A hand's joints in the play space, by <see cref="HandJoint"/>; empty while it is not seen.</summary>
    public ReadOnlySpan<HandJointPlace> Joints(XrHand hand) => _seen[(int)hand] ? _joints[(int)hand] : default;

    /// <summary>Reads the joints at <paramref name="time"/>, and stands a seen hand in for a controller that is not held.
    /// <paramref name="head"/> is where the head was last seen, which the shoulders hang from.</summary>
    public void Read(XrSpace play, long time, in Posef head, XrHandInput[] held)
    {
        var seconds = (float)((time - _timeWas) / NanosecondsPerSecond);
        _timeWas = time;
        for (var hand = 0; hand < _trackers.Length; hand++)
        {
            var before = _seen[hand];
            var joints = _joints[hand];
            _seen[hand] = _trackers[hand] is { } tracker && tracker.Locate(play, time, joints, out var active) >= 0 && active &&
                          Array.TrueForAll(joints, joint => (joint.Flags & Placed) == Placed);
            if (!_seen[hand]) continue;
            var palm = joints[(int)HandJoint.Palm].Pose.Position;
            var velocity = before && seconds > 0 ? (palm - _palmWas[hand]) / seconds : Vector3.Zero;
            _palmWas[hand] = palm;
            if (!held[hand].GripTracked) held[hand] = AsController((XrHand)hand, joints, head) with { Velocity = velocity };
        }
    }

    public void LetGo() => Array.Clear(_seen);

    private static XrHandInput AsController(XrHand hand, HandJointPlace[] joints, in Posef head)
    {
        ref readonly var palm = ref joints[(int)HandJoint.Palm].Pose;
        var side = hand == XrHand.Left ? -1 : 1;
        var looks = Turning.Level(head.Orientation);
        var shoulder = head.Position + Vector3.Transform(new Vector3(side * ShoulderAside, 0, ShoulderBehind), looks) - Vector3.UnitY * ShoulderDown;
        var knuckle = joints[(int)HandJoint.IndexProximal].Pose.Position;
        return new XrHandInput
        {
            Bare = true, AimTracked = true, GripTracked = true,
            Aim = new Posef { Position = knuckle, Orientation = Turning.Facing(knuckle - shoulder) },
            Grip = new Posef
            {
                Position = palm.Position - Vector3.Transform(Vector3.UnitY, palm.Orientation) * PalmToGrip,
                Orientation = Quaternion.Normalize(palm.Orientation * GripInPalm[(int)hand]),
            },
            Trigger = PinchOf(joints), Squeeze = CloseOf(joints),
        };
    }

    private static float PinchOf(HandJointPlace[] joints)
    {
        ref readonly var thumb = ref joints[(int)HandJoint.ThumbTip];
        ref readonly var index = ref joints[(int)HandJoint.IndexTip];
        var gap = Vector3.Distance(thumb.Pose.Position, index.Pose.Position) - thumb.Radius - index.Radius;
        return Math.Clamp((PinchOpen - gap) / (PinchOpen - Pinched), 0, 1);
    }

    /// <summary>How closed the hand is, by the finger that is bent least.</summary>
    private static float CloseOf(HandJointPlace[] joints)
    {
        var palm = joints[(int)HandJoint.Palm].Pose.Orientation;
        var closed = 1f;
        foreach (var root in Holding)
        {
            var last = joints[(int)root + ToTip].Pose.Position - joints[(int)root + ToDistal].Pose.Position;
            if (last == Vector3.Zero) return 0;
            var bend = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(last), Vector3.Transform(-Vector3.UnitZ, palm)), -1, 1));
            closed = MathF.Min(closed, Math.Clamp((bend - OpenBend) / (ClosedBend - OpenBend), 0, 1));
        }
        return closed;
    }

    public void Dispose()
    {
        foreach (var tracker in _trackers) tracker?.Dispose();
    }
}
