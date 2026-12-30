// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Import;
using Fluxion.Plugins.XR;
using Fluxion.Renderer3D;
using Fluxion.Xr;

namespace Fluxion.Plugins.XRBody;

/// <summary>The avatar the player wears: beside the play space's <see cref="XrOrigin3D"/>. It follows the head and the
/// hands while the headset shows the game, and is as tall as the player.</summary>
[Component(Name = "XrBody3D", SnakeCaseFields = true)]
public struct XrBody3D
{
    /// <summary>The game's own avatar, loaded from a <c>.vrm</c>; with none, the player's.</summary>
    public Handle<ModelResource> Avatar;
    /// <summary>Set to measure the player, who then stands upright: turned off once it is done.</summary>
    public bool Calibrate;
    /// <summary>Whether the legs step after the body; without it a game's own animation has them.</summary>
    public bool MoveLegs = true;
    /// <summary>The avatar's root while it is worn.</summary>
    [Result] public EntityId Worn;

    public XrBody3D() { }
}

/// <summary>Where the avatar stands in the world, to take what is in the play space or the world into its person's space.</summary>
internal readonly struct Standing(Transform3D play, Vector3 root, Quaternion turned, float size)
{
    private readonly Quaternion _back = Quaternion.Conjugate(turned);

    /// <summary>A place in the world in the person's space, and one in the play space.</summary>
    public Vector3 FromWorld(Vector3 place) => Vector3.Transform(place - root, _back) / size;
    public Vector3 FromPlay(Vector3 place) => FromWorld(play.Apply(place));

    public Quaternion FromWorld(Quaternion turn) => Quaternion.Normalize(_back * turn);
    public Quaternion FromPlay(Quaternion turn) => FromWorld(play.Rotation * turn);
}

/// <summary>Dresses the player in their avatar, and poses it from what the headset saw, after the game moved the play space
/// and before the avatar's hair swings.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunBefore(typeof(AnimateAvatars))]
internal sealed class WearXrBody(ResourceManager resources, PlayerProfile player) : GameSystem
{
    /// <summary>A standing player's eyes are no lower and no higher than this, in metres: a measure outside is not taken.</summary>
    private const float ShortestEyes = 0.8f, TallestEyes = 2.3f;
    /// <summary>A player who was never measured is, once the headset ran this long, in seconds.</summary>
    private const float MeasuredAfter = 1;
    /// <summary>How far the head turns before the body follows, and how near it comes before it stops, in radians.</summary>
    private const float BodyFollows = 0.6f, BodyStops = 0.08f;
    /// <summary>How quickly the body turns, a hand goes to and from where the headset sees it, and the speed is smoothed,
    /// in parts a second.</summary>
    private const float TurnRate = 6, HandRate = 8, SpeedRate = 12;
    /// <summary>The body turns with the head while it walks faster than this, in metres a second.</summary>
    private const float Walking = 0.4f;
    /// <summary>A body faster than this was not walked but put there, in metres a second.</summary>
    private const float Leaps = 12;
    /// <summary>How far the fingers are closed round a controller that is held and not pressed: the one on the trigger, and
    /// those round the handle.</summary>
    private const float IndexHolds = 0.3f, FingersHold = 0.7f;
    /// <summary>The joints of a finger the headset tells of, and the bones of one the avatar has.</summary>
    private const int JointsPerFinger = 5, BonesPerFinger = 3;

    /// <summary>The turn from a hand in the T-pose, for each side, to a grip: a grip's -y is along the fingers, its -z out
    /// of the thumb's side, and its x out of the left palm and into the right one.</summary>
    private static readonly Quaternion[] HandInGrip =
        [Turning.FromAxes(-Vector3.UnitY, -Vector3.UnitX, -Vector3.UnitZ), Turning.FromAxes(Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ)];

    private readonly Footsteps _steps = new();
    private readonly Quaternion[][] _fingers = [new Quaternion[BodyPose.FingerBones], new Quaternion[BodyPose.FingerBones]];
    /// <summary>How much each hand is where the headset sees it, from 0 for hanging to 1.</summary>
    private readonly float[] _seen = new float[2];
    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;
    private SkeletonPoses _poses = null!;
    /// <summary>The player's own avatar, and the file it was loaded from.</summary>
    private Handle<ModelResource> _own;
    private string _ownFile = "";
    /// <summary>The avatar worn, its root, the entity of its skeleton with its pose, and how the wearer sees it.</summary>
    private Handle<ModelResource> _worn;
    private Entity _avatar;
    private EntityId _skeleton;
    private SkeletonPose? _pose;
    private HumanoidRig? _rig;
    private BodyPose? _body;
    private OwnEyesView? _view;
    private bool _shown, _following;
    /// <summary>Which way the body faces in the play space.</summary>
    private float _yaw;
    private Vector3 _hipsWere, _velocity;
    private float _ran;

    protected override void OnAdded()
    {
        _tracking = World.ModuleOrAdd<XrTracking3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _poses = World.ModuleOrAdd<SkeletonPoses>();
    }

    protected override void Update()
    {
        var origin = Entity.None;
        foreach (var chunk in World.Entities.Query<XrBody3D, XrOrigin3D>())
            if (chunk.Length > 0) origin = World.EntityOf(chunk.Entities[0]);
        if (!origin.IsAlive)
        {
            TakeOff();
            return;
        }
        var wanted = origin.Get<XrBody3D>().Value.Avatar;
        if (wanted.IsNone) wanted = PlayersOwn();
        // An avatar read again has another skeleton, and another pose of it.
        if (wanted != _worn || (_pose is not null && _poses.Of(_skeleton) != _pose)) TakeOff();
        if (!_avatar.IsAlive && _tracking.Running) PutOn(wanted);
        ref var body = ref origin.Get<XrBody3D>().Value;
        body.Worn = _avatar.Id;
        if (_body is null) return;
        _view!.Update(World, resources);
        Show(_tracking.Running && _view.IsReady);
        if (!_tracking.Running)
        {
            _ran = 0;
            return;
        }
        Measure(ref body);
        if (_transforms.TryWorldTransform(origin.Id, out var placed)) Pose(placed, body.MoveLegs);
    }

    /// <summary>The player's own avatar, read on a loading thread as they choose one.</summary>
    private Handle<ModelResource> PlayersOwn()
    {
        if (player.Avatar == _ownFile) return _own;
        if (!_own.IsNone) resources.Release(_own);
        _ownFile = player.Avatar;
        _own = _ownFile.Length > 0 ? resources.LoadAsync<ModelResource>(_ownFile) : default;
        return _own;
    }

    private void PutOn(Handle<ModelResource> avatar)
    {
        if (_worn == avatar && _rig is null) return;
        if (resources.StateOf(avatar) == ResourceState.Failed)
        {
            _worn = avatar;
            Log.Warning($"The avatar could not be loaded: {resources.ErrorOf(avatar)}");
            return;
        }
        if (resources.Get(avatar) is not { } model) return;
        _worn = avatar;
        if (model.Rig.Humanoid is not { } rig || rig.PlaceOf(HumanBone.Hips) is not { } hips)
        {
            Log.Warning($"{resources.PathOf(avatar)} cannot be used as an avatar. Its humanoid bones are not assigned.");
            return;
        }
        var root = ModelScenes.Spawn(World, model, "avatar");
        root.IsSaved = false;
        // The body moves by the player, not by a clip of the file's.
        root.Remove<AnimationPlayer>();
        var skeleton = root.FindPath(hips.Path);
        if (_poses.Of(skeleton.Id) is { } pose && _transforms.TryWorldTransform(skeleton.Id, out var inModel) &&
            new BodyPose(rig, pose, new BoneTransform(inModel.Position, inModel.Rotation, inModel.Scale)) is { IsWhole: true } body)
        {
            (_avatar, _skeleton, _pose, _rig, _body) = (root, skeleton.Id, pose, rig, body);
            _view = new OwnEyesView(root, rig, pose, resources);
            _shown = _tracking.HandsDrawn = true;
            _following = false;
            return;
        }
        root.Despawn();
        Log.Warning($"{resources.PathOf(avatar)} cannot be used as an avatar. Its arms, legs, spine and head must belong to one skeleton.");
    }

    private void TakeOff()
    {
        if (_rig is not null) _tracking.HandsDrawn = false;
        if (_avatar.IsAlive) _avatar.Despawn();
        (_avatar, _worn, _skeleton, _pose, _rig, _body, _view) = (default, default, default, null, null, null, null);
    }

    private void Show(bool shown)
    {
        if (shown == _shown) return;
        _shown = _tracking.HandsDrawn = shown;
        Show(_avatar);

        void Show(Entity entity)
        {
            if (entity.TryGet<MeshInstance3D>(out var mesh)) mesh.Value.Visible = shown;
            foreach (var child in entity.Children) Show(child);
        }
    }

    /// <summary>How tall the player is, by how high the headset is as they stand: when asked, and once by itself.</summary>
    private void Measure(ref XrBody3D body)
    {
        _ran += Time.UnscaledDelta;
        if (_tracking.FloorWanted != XrFloor.Standing || (!body.Calibrate && (player.EyeHeight > 0 || _ran < MeasuredAfter))) return;
        body.Calibrate = false;
        var eyes = _tracking.Head.Position.Y;
        if (eyes is < ShortestEyes or > TallestEyes) return;
        player.EyeHeight = eyes;
        player.Write();
    }

    private void Pose(in Transform3D origin, bool moveLegs)
    {
        var body = _body!;
        var seconds = Time.UnscaledDelta;
        var seated = _tracking.FloorWanted == XrFloor.Seated;
        var size = (player.EyeHeight > 0 ? player.EyeHeight : XrHeadset.GuessedEyeHeight) / body.Eyes.Y;
        var floor = _tracking.FloorIn(origin);
        var eyes = origin.Apply(_tracking.Head.Position);
        var speed = _velocity.Length();

        FollowTheHead(speed, seconds);
        // A person faces +z and a headset looks along -z: half a turn between them.
        var facing = Turning.Yaw(origin.Rotation) + _yaw + MathF.PI;
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing);

        // The torso hangs from the head, and the body stands under its hips.
        var headTurn = Quaternion.Normalize(Quaternion.Conjugate(turned) * origin.Rotation * _tracking.Head.Orientation) *
                       Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var lean = body.LeanAt((eyes.Y - floor) / size, seated);
        var head = eyes - Vector3.Transform(Vector3.Transform(body.Eyes - body.RestOf(HumanBone.Head), headTurn), turned) * size;
        var hips = head - Vector3.Transform(body.Torso(lean), turned) * size;
        var rested = body.RestOf(HumanBone.Hips) with { Y = 0 };
        var root = hips - Vector3.Transform(rested, turned) * size;
        root.Y = floor;
        var standing = new Standing(origin, root, turned, size);
        _avatar.Get<Transform3D>().Value = new Transform3D
        {
            Position = root, Rotation = Quaternion.Normalize(turned * Quaternion.Conjugate(_rig!.Facing)), Scale = new Vector3(size),
        };
        SpeedOf(hips with { Y = 0 }, seconds);

        body.PoseTorso(standing.FromWorld(head), headTurn, lean);
        for (var side = XrHand.Left; side <= XrHand.Right; side++)
        {
            var hanging = body.Hanging(side);
            var tracked = TryHand(side, body, standing, out var goal);
            _seen[(int)side] = Math.Clamp(_seen[(int)side] + (tracked ? seconds : -seconds) * HandRate, 0, 1);
            if (!tracked) goal = hanging;
            else if (_seen[(int)side] < 1)
                goal = goal with { Wrist = Vector3.Lerp(hanging.Wrist, goal.Wrist, _seen[(int)side]), Turn = Quaternion.Slerp(hanging.Turn, goal.Turn, _seen[(int)side]) };
            body.PoseArm(side, goal);
        }
        if (moveLegs) Step(body, standing, root, facing, size, seated ? standing.FromWorld(hips).Y : null, seconds);
        body.Moved();
    }

    /// <summary>The body turns after a head that turned far from it, and with one that walks.</summary>
    private void FollowTheHead(float speed, float seconds)
    {
        var head = Turning.Yaw(_tracking.Head.Orientation);
        if (_ran <= seconds) _yaw = head;
        var apart = Footsteps.Shortest(head - _yaw);
        _following = MathF.Abs(apart) > (_following ? BodyStops : BodyFollows) || speed > Walking;
        if (_following) _yaw += apart * (1 - MathF.Exp(-TurnRate * seconds));
    }

    /// <summary>How fast the hips go over the floor, smoothed; a body put elsewhere stands still.</summary>
    private void SpeedOf(Vector3 hips, float seconds)
    {
        var velocity = seconds > 0 ? (hips - _hipsWere) / seconds : Vector3.Zero;
        _hipsWere = hips;
        if (velocity.Length() > Leaps) velocity = Vector3.Zero;
        _velocity = Vector3.Lerp(_velocity, velocity, 1 - MathF.Exp(-SpeedRate * seconds));
    }

    /// <summary>Where the headset sees a hand, by its joints or by the controller it holds.</summary>
    private bool TryHand(XrHand side, BodyPose body, in Standing standing, out HandGoal goal)
    {
        var held = _tracking.Hand(side);
        goal = new HandGoal { Index = float.Lerp(IndexHolds, 1, held.Trigger), Others = float.Lerp(FingersHold, 1, held.Squeeze) };
        if (_tracking.Joints(side) is { IsEmpty: false } joints)
        {
            ref readonly var wrist = ref joints[(int)HandJoint.Wrist].Pose;
            (goal.Wrist, goal.Turn) = (standing.FromPlay(wrist.Position), body.TurnOfJoint(side, BodyPose.WholeHand, standing.FromPlay(wrist.Orientation)));
            goal.Fingers = _fingers[(int)side];
            for (var bone = 0; bone < BodyPose.FingerBones; bone++)
            {
                var (finger, at) = Math.DivRem(bone, BonesPerFinger);
                var joint = finger == 0 ? (int)HandJoint.ThumbMetacarpal + at : (int)HandJoint.IndexProximal + (finger - 1) * JointsPerFinger + at;
                goal.Fingers[bone] = body.TurnOfJoint(side, bone, standing.FromPlay(joints[joint].Pose.Orientation));
            }
            return true;
        }
        if (!held.GripTracked) return false;
        goal.Turn = standing.FromPlay(held.Grip.Orientation) * HandInGrip[(int)side];
        goal.Wrist = standing.FromPlay(held.Grip.Position) - Vector3.Transform(body.PalmOf(side), goal.Turn);
        return true;
    }

    /// <summary>The legs stand where the feet stepped; <paramref name="sitting"/> is how high a seated player's hips are.</summary>
    private void Step(BodyPose body, in Standing standing, Vector3 root, float facing, float size, float? sitting, float seconds)
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing);
        Vector3 Home(XrHand side)
        {
            var foot = body.RestOf(BodyPose.On(side, HumanBone.LeftFoot));
            var ahead = sitting is { } hips && _velocity.Length() < Walking ? body.SittingReach(side, hips) : 0;
            return root + Vector3.Transform(new Vector3(foot.X, 0, foot.Z + ahead), turned) * size;
        }
        _steps.Update(Home(XrHand.Left), Home(XrHand.Right), facing, _velocity, size, seconds);
        for (var side = XrHand.Left; side <= XrHand.Right; side++)
        {
            var (place, turn) = _steps[side];
            var ankle = Vector3.UnitY * body.RestOf(BodyPose.On(side, HumanBone.LeftFoot)).Y;
            body.PoseLeg(side, new FootGoal { Ankle = standing.FromWorld(place) + ankle, Turn = standing.FromWorld(turn) });
        }
    }
}
