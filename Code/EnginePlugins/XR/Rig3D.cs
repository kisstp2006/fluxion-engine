// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.XR;

/// <summary>Where the play space's floor is: seated, the origin where the head started; standing, on the room's floor.</summary>
public enum XrFloor : byte { Seated, Standing }

public enum XrHand : byte { Left, Right }

/// <summary>Which of a hand's poses a controller follows: where it points, or where it is held.</summary>
public enum XrHandPose : byte { Aim, Grip }

/// <summary>The play space in the world: its entity is where the room's origin is, and the head's camera and the
/// controllers are its children. Setting <see cref="Recenter"/> moves the room's origin under the head, turned the way
/// the head faces: <see cref="FollowXrRig3D"/> takes the request in the next frame, and the headset carries it out as
/// the frame after starts.</summary>
[Component(Name = "XrOrigin3D", SnakeCaseFields = true)]
public struct XrOrigin3D
{
    public XrFloor Floor;
    public bool Recenter;
}

/// <summary>The head: a child of the <see cref="XrOrigin3D"/>, with a <c>Camera3D</c> beside it, placed where the
/// headset is in the play space while its session runs.</summary>
[Component(Name = "XrCamera3D", SnakeCaseFields = true)]
public struct XrCamera3D { }

/// <summary>A controller: a child of the <see cref="XrOrigin3D"/>, placed where its hand aims or is held while the
/// game has the focus; <see cref="Tracked"/> says whether it was this frame.</summary>
[Component(Name = "XrController3D", SnakeCaseFields = true)]
public struct XrController3D
{
    public XrHand Hand;
    public XrHandPose Pose;
    public bool Tracked;
}

/// <summary>Places the rig where the headset saw the head and the hands, and passes the origin's floor and recentring on
/// to the headset. A game with no <see cref="XrOrigin3D"/> gets one on its camera once a headset is open, with a head
/// under it that becomes the camera. It runs paused too, for a paused game's camera still follows the head.</summary>
[RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class FollowXrRig3D : GameSystem
{
    private XrTracking3D _tracking = null!;

    protected override void OnAdded() => _tracking = World.ModuleOrAdd<XrTracking3D>();

    protected override void Update()
    {
        if (_tracking.HeadsetOpen) TakeTheOrigin();
        if (_tracking.Running) PlaceTheHead();
        PlaceTheHands();
    }

    /// <summary>The first origin's floor and recentring, for the headset; a game without one gets one on its camera.</summary>
    private void TakeTheOrigin()
    {
        var entities = World.Entities;
        if (entities.Query<XrOrigin3D>().Count() == 0) MakeRig();
        foreach (var chunk in entities.Query<XrOrigin3D>())
        {
            if (chunk.Length == 0) continue;
            ref var origin = ref chunk.Column<XrOrigin3D>(0)[0];
            _tracking.FloorWanted = origin.Floor;
            _tracking.RecenterWanted |= origin.Recenter;
            origin.Recenter = false;
            return;
        }
    }

    /// <summary>A seated origin on the current camera's entity, and the head a child of it that sees as the camera did,
    /// through a copy of its lens a priority above it, exposed, focused and blurred alike.</summary>
    private void MakeRig()
    {
        if (!World.TryGetModule<Scene3D>(out var scene) || !scene.TryFindCamera(out var camera, out var lens, out _) || camera.Has<XrCamera3D>()) return;
        camera.Add(new XrOrigin3D { Floor = XrFloor.Seated });
        var head = World.Spawn(new Transform3D(), new XrCamera3D(), lens with { Current = true, Priority = (short)Math.Min(lens.Priority + 1, short.MaxValue) });
        head.SetParent(camera);
        if (camera.TryGet<Exposure3D>(out var exposure)) head.Add(exposure.Value);
        if (camera.TryGet<DepthOfField3D>(out var focus)) head.Add(focus.Value);
        if (camera.TryGet<MotionBlur3D>(out var blur)) head.Add(blur.Value);
    }

    private void PlaceTheHead()
    {
        var head = _tracking.Head;
        foreach (var chunk in World.Entities.Query<XrCamera3D, Transform3D>())
            foreach (ref var place in chunk.Column<Transform3D>(1))
                (place.Position, place.Rotation) = (head.Position, head.Orientation);
    }

    /// <summary>Each controller where its hand is, when the headset tracked it this frame; where it was, when not.</summary>
    private void PlaceTheHands()
    {
        foreach (var chunk in World.Entities.Query<XrController3D, Transform3D>())
        {
            var controllers = chunk.Column<XrController3D>(0);
            var places = chunk.Column<Transform3D>(1);
            for (var row = 0; row < controllers.Length; row++)
            {
                ref var controller = ref controllers[row];
                controller.Tracked = _tracking.TryHand(controller.Hand, controller.Pose, out var hand);
                if (controller.Tracked) (places[row].Position, places[row].Rotation) = (hand.Position, hand.Orientation);
            }
        }
    }
}
