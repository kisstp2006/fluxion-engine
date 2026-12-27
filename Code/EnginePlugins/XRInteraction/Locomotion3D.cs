// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>How a stick moves the player: not at all, by pointing an arc at where to stand, or by walking there.</summary>
public enum XrMoving : byte { None, Teleport, Walk }

/// <summary>How a stick turns the player: not at all, by steps, or smoothly.</summary>
public enum XrTurning : byte { None, Snap, Smooth }

/// <summary>Which way a stick pushed forward walks: where the head looks, or where the moving hand points.</summary>
public enum XrWalkingWay : byte { Head, Hand }

/// <summary>Moves the play space by the controllers' sticks: beside an <see cref="XrOrigin3D"/>. The player stops at walls,
/// steps up kerbs and stairs, and never walks off an edge higher than a step.
/// <para>With a <see cref="Body"/> the player is that character of the game's own instead, which may fall, jump and ride
/// what moves, and carries the play space with it. Every distance here is then of the play space, whose scale makes it
/// longer or shorter in the world.</para></summary>
[Component(Name = "XrLocomotion3D", SnakeCaseFields = true)]
public struct XrLocomotion3D
{
    public XrMoving Moving = XrMoving.Teleport;
    public XrTurning Turning = XrTurning.Snap;
    /// <summary>Whose stick moves the player, and whose turns them. One hand may do both when it teleports.</summary>
    public XrHand MoveHand = XrHand.Left, TurnHand = XrHand.Right;
    /// <summary>Walking, in metres a second.</summary>
    public float WalkSpeed = 2;
    /// <summary>A step of snap turning, in degrees, and smooth turning, in degrees a second.</summary>
    public float SnapDegrees = 45;
    [SavedAs("turn_speed")] public float TurnDegreesPerSecond = 120;
    /// <summary>How much the view's edges darken while the player walks or turns smoothly, from 0 to 1.</summary>
    public float Vignette = 0.5f;
    /// <summary>Where that dark would be full at 1, in degrees from straight ahead: narrower is easier on the stomach. And its colour.</summary>
    [Range(12, 60), Unit("°")] public float VignetteOpening = XrTracking3D.UsualVignetteOpening;
    public Color VignetteColor = Color.Black;
    /// <summary>How fast a teleport's arc leaves the hand, in metres a second: how far it reaches.</summary>
    public float ArcSpeed = 7;
    /// <summary>The arc's colour where the player can stand, and where they cannot.</summary>
    public Color ArcColor = Color.FromLinear(0.15f, 0.85f, 1), BlockedColor = Color.FromLinear(1, 0.25f, 0.12f);
    /// <summary>Whether the arc and the ring where it lands are drawn; off, the game draws its own by the world's <see cref="TeleportAim3D"/>.</summary>
    public bool ShowArc = true;

    /// <summary>What of a stick's way is ignored when walking or turning smoothly, for sticks that do not rest at their middle.</summary>
    [Range(0, 0.9)] public float StickRest = 0.15f;
    /// <summary>How far a stick is pushed before it aims or snaps, and how far it must come back before it does so again.</summary>
    [Range(0.1, 1)] public float StickPushed = 0.7f, StickLetGo = 0.4f;
    /// <summary>What the hands' buzzes at a turn and a landing are multiplied by: 0 for none.</summary>
    [Usual(0, 2)] public float Buzz = 1;

    /// <summary>The steepest floor the player can stand on, in degrees, and the highest step they climb, in metres.</summary>
    [SavedAs("steepest_floor")] public float MaxFloorDegrees = 45;
    [SavedAs("step_height")] public float MaxStepHeight = 0.4f;
    /// <summary>How wide the player is to the walls, in metres.</summary>
    public float BodyRadius = 0.2f;
    /// <summary>The layers whose colliders are floors and walls to the player.</summary>
    [LayersOf(Core.Project.LayerKind.Physics3D)] public uint CollisionMask = 1;

    /// <summary>Whether walking goes where the head looks or where the moving hand points.</summary>
    public XrWalkingWay WalkingWay;
    /// <summary>The entity with the <see cref="CharacterBody3D"/> that carries the play space; none for a play space that
    /// moves by itself. The stick gives the body its velocity and gravity pulls it, so the game itself only moves it to
    /// jump, by its velocity, or to put it elsewhere; with <see cref="XrMoving.None"/> the game does all the moving. The body
    /// follows the head as the player walks about their room, as far as walls let it, and is as tall as they stand, but no
    /// taller than the game made it. The view goes dark while the head is in a wall. How steep a floor and how high a step
    /// it takes, and how wide it is, are the body's own.</summary>
    public EntityId Body;

    public XrLocomotion3D() { }

    /// <summary>Sent to the play space's origin as the player is teleported: where their feet are now, in the world.</summary>
    [Message] public readonly record struct Teleported(Vector3 Floor);
}

/// <summary>Where a teleport is aimed while its stick is held, for <see cref="DrawTeleport3D"/> to show.</summary>
public sealed class TeleportAim3D : WorldModule
{
    /// <summary>The most points an arc has, and the time between two of them, in seconds.</summary>
    internal const int MostPoints = 48;
    internal const float SecondsApart = 0.04f;

    private readonly Vector3[] _points = new Vector3[MostPoints];
    private int _count;

    /// <summary>Whether the player is aiming now, and whether they can stand where the arc lands.</summary>
    public bool Aiming { get; internal set; }
    public bool CanLand { get; internal set; }

    /// <summary>Where the arc lands, and which way the floor faces there.</summary>
    public Vector3 Target { get; internal set; }
    public Vector3 Floor { get; internal set; } = Vector3.UnitY;

    /// <summary>The arc from the hand to where it lands.</summary>
    public ReadOnlySpan<Vector3> Arc => _points.AsSpan(0, _count);

    /// <summary>How the arc is drawn, as the <see cref="XrLocomotion3D"/> that aims it says.</summary>
    internal Color ArcColor { get; private set; }
    internal Color BlockedColor { get; private set; }
    internal bool IsShown { get; private set; }

    internal void LookAs(in XrLocomotion3D rules) => (ArcColor, BlockedColor, IsShown) = (rules.ArcColor, rules.BlockedColor, rules.ShowArc);

    internal void Clear() => (_count, Aiming, CanLand) = (0, false, false);

    internal void Add(Vector3 point) => _points[_count++] = point;

    protected override void Initialize() { }
}

/// <summary>Turns the sticks into the player's moves, once the rig is where the headset saw it.</summary>
[RunIn(Phase.Input)]
public sealed class MoveXrPlayer3D : GameSystem
{
    /// <summary>How quickly the view's edges darken and clear, in the whole of it a second.</summary>
    private const float VignetteSpeed = 5;
    /// <summary>How far below the head a floor is looked for, in metres.</summary>
    private const float DeepestFloor = 50;
    /// <summary>The least a head is above a floor, for a headset lying on it, in metres.</summary>
    private const float LeastHeight = 0.3f;
    private const int MostSlides = 3;
    /// <summary>How far from a wall the player is stopped, in metres.</summary>
    private const float WallGap = 0.01f;
    /// <summary>The least way a stick has left past where it rests.</summary>
    private const float LeastWay = 0.01f;
    private const float TurnBuzz = 0.25f, LandBuzz = 0.4f, BuzzSeconds = 0.03f;

    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;
    private PhysicsWorld3D _physics = null!;
    private TeleportAim3D _aim = null!;
    private XrCarrier3D _carrier = null!;
    /// <summary>Whether the turning stick is still out from the last snap.</summary>
    private bool _snapped;

    protected override void OnAdded()
    {
        _tracking = World.ModuleOrAdd<XrTracking3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _physics = World.ModuleOrAdd<PhysicsWorld3D>();
        _aim = World.ModuleOrAdd<TeleportAim3D>();
        _carrier = World.ModuleOrAdd<XrCarrier3D>();
    }

    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<XrLocomotion3D, XrOrigin3D, Transform3D>())
        {
            if (chunk.Length == 0) continue;
            if (_tracking.Running) Move(chunk.Entities[0], chunk.Column<XrLocomotion3D>(0)[0]);
            else Rest();
            return;
        }
        Rest();
    }

    private void Rest()
    {
        _aim.Clear();
        _carrier.LetGo();
    }

    private void Move(EntityId origin, XrLocomotion3D rules)
    {
        if (!_transforms.TryWorldTransform(origin, out var placed)) return;
        _aim.LookAs(rules);
        var before = placed;
        var carried = _carrier.Carry(origin, rules.Body, ref placed);
        if (carried) rules = _carrier.Fitted(rules);
        var darkened = Turn(rules, ref placed);
        var walking = rules.Moving == XrMoving.Walk ? Walking(rules, placed, carried && _carrier.Floats) : Vector3.Zero;
        if (carried && rules.Moving != XrMoving.None) darkened |= _carrier.Walk(walking, ref placed);
        else if (walking != Vector3.Zero) darkened |= Walk(rules, walking, ref placed);
        if (rules.Moving == XrMoving.Teleport && Aim(rules, placed, carried ? _carrier.Scale : 1) is { } floor)
        {
            if (carried) _carrier.StandAt(floor, ref placed);
            else placed.Position += floor - Feet(rules, placed);
            _tracking.Buzz(rules.MoveHand, LandBuzz * rules.Buzz, BuzzSeconds);
            World.EntityOf(origin).Send(new XrLocomotion3D.Teleported(floor));
        }
        if (rules.Moving != XrMoving.Teleport) _aim.Clear();
        if (carried) _carrier.FollowHead(rules, ref placed);
        if (placed.Position != before.Position || placed.Rotation != before.Rotation) _transforms.TrySetWorld(origin, placed.Position, placed.Rotation);

        (_tracking.VignetteOpening, _tracking.VignetteColor) = (rules.VignetteOpening, rules.VignetteColor);
        var wanted = darkened ? XrComfort.VignetteOver(rules.Vignette) : 0;
        var change = VignetteSpeed * Time.Delta;
        _tracking.Vignette += Math.Clamp(wanted - _tracking.Vignette, -change, change);
    }

    private PlayerSpace3D Space(in XrLocomotion3D rules) => new(_physics, rules.CollisionMask, _carrier.Body);

    /// <summary>Where the head is in the world with the play space at <paramref name="origin"/>.</summary>
    private Vector3 HeadIn(in Transform3D origin) => origin.Apply(_tracking.Head.Position);

    /// <summary>The floor under the head; with none, as far under it as the play space's own floor.</summary>
    private Vector3 Feet(in XrLocomotion3D rules, in Transform3D origin)
    {
        var head = HeadIn(origin);
        if (Space(rules).CastRay(head, head - Vector3.UnitY * DeepestFloor) is { } hit) return hit.Point;
        return head with { Y = _tracking.FloorIn(origin) };
    }

    // ---- Turning ------------------------------------------------------------------------------------

    /// <summary>Turns the play space about the head. Whether it turns smoothly now.</summary>
    private bool Turn(in XrLocomotion3D rules, ref Transform3D origin)
    {
        var stick = _tracking.Hand(rules.TurnHand).Stick;
        // A stick pushed forward to aim a teleport does not turn.
        var pushed = MathF.Abs(stick.X) > MathF.Abs(stick.Y) ? stick.X : 0;
        var degrees = 0f;
        if (rules.Turning == XrTurning.Snap)
        {
            if (MathF.Abs(pushed) < rules.StickLetGo) _snapped = false;
            else if (!_snapped && MathF.Abs(pushed) >= rules.StickPushed)
            {
                _snapped = true;
                degrees = MathF.Sign(pushed) * rules.SnapDegrees;
                _tracking.Buzz(rules.TurnHand, TurnBuzz * rules.Buzz, BuzzSeconds);
            }
        }
        else if (rules.Turning == XrTurning.Smooth) degrees = Past(pushed, rules.StickRest) * rules.TurnDegreesPerSecond * Time.Delta;
        if (degrees == 0) return false;
        var head = HeadIn(origin);
        // To the right is clockwise seen from above.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -float.DegreesToRadians(degrees));
        XrCarrier3D.TurnAbout(head, turn, ref origin);
        return rules.Turning == XrTurning.Smooth;
    }

    /// <summary>How far a stick is pushed past where it rests, from 0 to 1 either way.</summary>
    private static float Past(float pushed, float rest) => MathF.Sign(pushed) * MathF.Max(MathF.Abs(pushed) - rest, 0) / MathF.Max(1 - rest, LeastWay);

    // ---- Walking ------------------------------------------------------------------------------------

    /// <summary>The velocity the stick asks for, seen from where the head looks or the hand points: along the floor, or any
    /// way for a player who <paramref name="floats"/>.</summary>
    private Vector3 Walking(in XrLocomotion3D rules, in Transform3D origin, bool floats)
    {
        var stick = _tracking.Hand(rules.MoveHand).Stick;
        var push = Past(MathF.Min(stick.Length(), 1), rules.StickRest);
        if (push <= 0) return Vector3.Zero;
        var looking = rules.WalkingWay == XrWalkingWay.Hand && _tracking.TryHand(rules.MoveHand, XrHandPose.Aim, out var hand) ? hand : _tracking.Head;
        var facing = origin.Rotation * looking.Orientation;
        return Vector3.Transform(Vector3.Normalize(new Vector3(stick.X, 0, -stick.Y)), floats ? facing : Turning.Level(facing)) * (push * rules.WalkSpeed);
    }

    /// <summary>Moves the play space at <paramref name="velocity"/>. Whether it moved.</summary>
    private bool Walk(in XrLocomotion3D rules, Vector3 velocity, ref Transform3D origin)
    {
        var feet = Feet(rules, origin);
        var step = SlideAlongWalls(rules, feet, HeadIn(origin).Y, velocity * Time.Delta);
        var ahead = Feet(rules, origin with { Position = origin.Position + step });
        var climb = ahead.Y - feet.Y;
        if (step == Vector3.Zero || MathF.Abs(climb) > rules.MaxStepHeight) return false;
        origin.Position += step + Vector3.UnitY * climb;
        return true;
    }

    /// <summary>What of <paramref name="motion"/> the player's body can make, from over a step to the head, sliding along
    /// the walls it meets.</summary>
    private Vector3 SlideAlongWalls(in XrLocomotion3D rules, Vector3 feet, float headHeight, Vector3 motion)
    {
        var height = MathF.Max(headHeight - feet.Y - rules.MaxStepHeight, 2 * rules.BodyRadius);
        var body = new Collider3D { Shape = ColliderShape3D.Capsule, Radius = rules.BodyRadius, Height = height };
        var middle = feet + Vector3.UnitY * (rules.MaxStepHeight + height / 2);
        var moved = Vector3.Zero;
        for (var slide = 0; slide < MostSlides; slide++)
        {
            var length = motion.Length();
            if (length < WallGap * WallGap) break;
            if (Space(rules).CastBody(body, middle + moved, motion) is not { } wall) return moved + motion;
            moved += motion * MathF.Max(wall.Fraction - WallGap / length, 0);
            var normal = wall.Normal with { Y = 0 };
            if (normal.LengthSquared() < XrHeadset.LeastLevelFacing) break;
            normal = Vector3.Normalize(normal);
            var left = motion * (1 - wall.Fraction);
            motion = left - normal * MathF.Min(Vector3.Dot(left, normal), 0);
        }
        return moved;
    }

    // ---- Teleporting --------------------------------------------------------------------------------

    /// <summary>Aims while the stick is pushed forward. As it is let go over a place to stand, that place. The
    /// arc is as many times larger as <paramref name="scale"/> says.</summary>
    private Vector3? Aim(in XrLocomotion3D rules, in Transform3D origin, float scale)
    {
        var stick = _tracking.Hand(rules.MoveHand).Stick;
        var held = _aim.Aiming ? stick.Length() >= rules.StickLetGo : stick.Y >= rules.StickPushed && stick.Y > MathF.Abs(stick.X);
        if (!held)
        {
            Vector3? landed = _aim.Aiming && _aim.CanLand ? _aim.Target : null;
            _aim.Clear();
            return landed;
        }
        _aim.Clear();
        if (!_tracking.TryHand(rules.MoveHand, XrHandPose.Aim, out var hand)) return null;
        _aim.Aiming = true;
        var point = origin.Apply(hand.Position);
        var velocity = Vector3.Transform(-Vector3.UnitZ, origin.Rotation * hand.Orientation) * rules.ArcSpeed;
        var fall = -Vector3.UnitY * (PhysicsWorld3D.DefaultGravity * scale);
        _aim.Add(point);
        while (_aim.Arc.Length < TeleportAim3D.MostPoints)
        {
            var next = point + velocity * TeleportAim3D.SecondsApart + fall * (TeleportAim3D.SecondsApart * TeleportAim3D.SecondsApart / 2);
            velocity += fall * TeleportAim3D.SecondsApart;
            if (Space(rules).CastRay(point, next) is { } hit)
            {
                _aim.Add(hit.Point);
                (_aim.Target, _aim.Floor) = (hit.Point, hit.Normal);
                _aim.CanLand = hit.Normal.Y >= MathF.Cos(float.DegreesToRadians(rules.MaxFloorDegrees)) && HasRoom(rules, hit.Point, origin);
                break;
            }
            _aim.Add(next);
            point = next;
        }
        return null;
    }

    /// <summary>Whether the player's body fits standing at <paramref name="floor"/>, as tall as they are now.</summary>
    private bool HasRoom(in XrLocomotion3D rules, Vector3 floor, in Transform3D origin)
    {
        var head = HeadIn(origin);
        var height = MathF.Max(MathF.Max(head.Y - Feet(rules, origin).Y, LeastHeight) - rules.MaxStepHeight, 2 * rules.BodyRadius);
        var body = new Collider3D { Shape = ColliderShape3D.Capsule, Radius = rules.BodyRadius, Height = height };
        return Space(rules).HasRoom(body, floor + Vector3.UnitY * (rules.MaxStepHeight + height / 2));
    }
}
