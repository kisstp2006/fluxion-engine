// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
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
/// the frame after starts, or once it can find the head.</summary>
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
    [Result] public bool Tracked;
}

/// <summary>Places the rig where the headset saw the head and the hands, and passes the origin's floor and recentring on
/// to the headset. A game with no <see cref="XrCamera3D"/> gets a head once a headset is open, which becomes the camera,
/// under its <see cref="XrOrigin3D"/> or one that is put on its camera, and loses what was made when the headset closes.
/// It runs paused too, for a paused game's camera still follows the head.</summary>
[RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class FollowXrRig3D : GameSystem
{
    private XrTracking3D _tracking = null!;
    /// <summary>The head made for a game without one, and what an origin was put on for it, which go when the headset does.</summary>
    private Entity _madeHead, _madeOrigin;
    /// <summary>Whether a headset was open last frame.</summary>
    private bool _following;

    protected override void OnAdded() => _tracking = World.ModuleOrAdd<XrTracking3D>();

    protected override void Update()
    {
        if (_tracking.HeadsetOpen) TakeTheOrigin();
        else if (_following) LetGoOfTheRig();
        _following = _tracking.HeadsetOpen;
        if (_tracking.Running) PlaceTheHead();
        PlaceTheHands();
        World.ModuleOrAdd<World2DPointers>().HandRay = RayOfTheHand();
    }

    /// <summary>The ray the pointing hand points along in the world, for the 2D worlds shown on meshes; none while the
    /// headset does not track it.</summary>
    private (Vector3 From, Vector3 Way)? RayOfTheHand()
    {
        if (!_tracking.TryHand(_tracking.PointingHand, XrHandPose.Aim, out var aim)) return null;
        foreach (var chunk in World.Entities.Query<XrOrigin3D>())
        {
            if (chunk.Length == 0) continue;
            if (!World.ModuleOrAdd<Transforms3D>().TryWorldTransform(chunk.Entities[0], out var origin)) return null;
            var held = Transform3D.Compose(origin, Transform3D.At(aim.Position) with { Rotation = aim.Orientation });
            return (held.Position, Vector3.Transform(-Vector3.UnitZ, held.Rotation));
        }
        return null;
    }

    /// <summary>The headset is gone: the rig made for the game goes with it, which leaves the game's own camera current
    /// where it always was. A rig the game placed keeps its components, but its heads stop being current where the game
    /// has a camera of its own to show the screen; with none, the head stays the game's camera.</summary>
    private void LetGoOfTheRig()
    {
        if (_madeHead.IsAlive) _madeHead.Despawn();
        if (_madeOrigin.IsAlive) _madeOrigin.Remove<XrOrigin3D>();
        _madeHead = _madeOrigin = default;
        if (!HasOwnCamera()) return;
        foreach (var chunk in World.Entities.Query<XrCamera3D, Camera3D>())
            foreach (ref var lens in chunk.Column<Camera3D>(1))
                lens.Current = false;
    }

    /// <summary>Whether the world has a current camera that is not a head and draws the screen, not a picture of its own.</summary>
    private bool HasOwnCamera()
    {
        var entities = World.Entities;
        foreach (var chunk in entities.Query<Camera3D>())
        {
            if (!chunk.Optional<RenderView3D>().IsEmpty) continue;
            var cameras = chunk.Column<Camera3D>(0);
            for (var row = 0; row < cameras.Length; row++)
                if (cameras[row].Current && !entities.Has<XrCamera3D>(chunk.Entities[row])) return true;
        }
        return false;
    }

    /// <summary>The first origin's floor and recentring, for the headset; a game without a head gets one.</summary>
    private void TakeTheOrigin()
    {
        var entities = World.Entities;
        if (entities.Query<XrCamera3D>().Count() == 0) MakeTheHead();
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

    /// <summary>A head under the world's origin, as a saved game has one that was made for it, or under a seated one on the current
    /// camera's entity. It sees as the camera did, through a copy of its lens a priority above it, exposed, focused and blurred alike.</summary>
    private void MakeTheHead()
    {
        if (!World.TryGetModule<Scene3D>(out var scene) || !scene.TryFindCamera(out var camera, out var lens, out _)) return;
        var origin = Entity.None;
        foreach (var chunk in World.Entities.Query<XrOrigin3D>())
            foreach (var id in chunk.Entities)
            {
                var found = World.EntityOf(id);
                // The game has one, and has switched it off.
                if (HasHead(found)) return;
                if (origin.IsNone) origin = found;
            }
        if (origin.IsNone)
        {
            camera.Add(new XrOrigin3D { Floor = XrFloor.Seated });
            _madeOrigin = origin = camera;
        }
        var head = World.Spawn(new Transform3D(), new XrCamera3D(), lens with { Current = true, Priority = (short)Math.Min(lens.Priority + 1, short.MaxValue) });
        head.IsSaved = false;
        head.SetParent(origin);
        _madeHead = head;
        if (camera.TryGet<Exposure3D>(out var exposure)) head.Add(exposure.Value);
        if (camera.TryGet<DepthOfField3D>(out var focus)) head.Add(focus.Value);
        if (camera.TryGet<MotionBlur3D>(out var blur)) head.Add(blur.Value);
        if (camera.TryGet<Lens3D>(out var effects)) head.Add(effects.Value);
    }

    /// <summary>Whether a head hangs from an entity, however far down: also one that is off, or whose component is.</summary>
    private bool HasHead(Entity above)
    {
        foreach (var child in above.Children)
            if (child.Has<XrCamera3D>() || World.Entities.IsDisabled<XrCamera3D>(child.Id) || HasHead(child)) return true;
        return false;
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
