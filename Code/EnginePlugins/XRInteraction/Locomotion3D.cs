// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Messages;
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

/// <summary>Moves the play space by the controllers' sticks: beside an <see cref="XrOrigin3D"/>. The player stops at walls,
/// steps up kerbs and stairs, and never walks off an edge higher than a step.</summary>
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
    public float SnapDegrees = 45, TurnSpeed = 120;
    /// <summary>How much the view's edges darken while the player walks or turns smoothly, from 0 to 1.</summary>
    public float Vignette = 0.5f;
    /// <summary>How fast a teleport's arc leaves the hand, in metres a second: how far it reaches.</summary>
    public float ArcSpeed = 7;
    /// <summary>The steepest floor the player can stand on, in degrees, and the highest step they climb, in metres.</summary>
    public float SteepestFloor = 45, StepHeight = 0.4f;
    /// <summary>How wide the player is to the walls, in metres.</summary>
    public float BodyRadius = 0.2f;
    /// <summary>The layers whose colliders are floors and walls to the player.</summary>
    public uint CollisionMask = 1;

    public XrLocomotion3D() { }
}

/// <summary>Sent to the play space's origin as the player is teleported: where their feet are now, in the world.</summary>
[Message]
public readonly record struct XrTeleported(Vector3 Floor);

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

    internal void Clear() => (_count, Aiming, CanLand) = (0, false, false);

    internal void Add(Vector3 point) => _points[_count++] = point;

    protected override void Initialize() { }
}

/// <summary>Turns the sticks into the player's moves, once the rig is where the headset saw it.</summary>
[RunIn(Phase.Input)]
public sealed class MoveXrPlayer3D : GameSystem
{
    /// <summary>How far a stick is pushed before it turns or aims, how far it must come back before it does so again, and
    /// what of it is ignored when walking.</summary>
    private const float StickPushed = 0.7f, StickLetGo = 0.4f, StickRests = 0.15f;
    /// <summary>How quickly the view's edges darken and clear, in the whole of it a second.</summary>
    private const float VignetteSpeed = 5;
    /// <summary>How far below the head a floor is looked for, in metres.</summary>
    private const float DeepestFloor = 50;
    /// <summary>The least a head is above a floor, for a headset lying on it, in metres.</summary>
    private const float LeastHeight = 0.3f;
    private const int MostSlides = 3;
    /// <summary>How far from a wall the player is stopped, in metres.</summary>
    private const float WallGap = 0.01f;
    private const float TurnBuzz = 0.25f, LandBuzz = 0.4f, BuzzSeconds = 0.03f;

    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;
    private PhysicsWorld3D _physics = null!;
    private TeleportAim3D _aim = null!;
    /// <summary>Whether the turning stick is still out from the last snap.</summary>
    private bool _snapped;

    protected override void OnAdded()
    {
        _tracking = World.ModuleOrAdd<XrTracking3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _physics = World.ModuleOrAdd<PhysicsWorld3D>();
        _aim = World.ModuleOrAdd<TeleportAim3D>();
    }

    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<XrLocomotion3D, XrOrigin3D, Transform3D>())
        {
            if (chunk.Length == 0) continue;
            if (_tracking.Running) Move(chunk.Entities[0], chunk.Column<XrLocomotion3D>(0)[0]);
            else _aim.Clear();
            return;
        }
        _aim.Clear();
    }

    private void Move(EntityId origin, in XrLocomotion3D rules)
    {
        if (!_transforms.TryWorldTransform(origin, out var placed)) return;
        var before = placed;
        var darkened = Turn(rules, ref placed);
        if (rules.Moving == XrMoving.Walk) darkened |= Walk(rules, ref placed);
        if (rules.Moving == XrMoving.Teleport && Aim(rules, placed) is { } floor)
        {
            placed.Position += floor - Feet(rules, placed);
            _tracking.Buzz(rules.MoveHand, LandBuzz, BuzzSeconds);
            World.EntityOf(origin).Send(new XrTeleported(floor));
        }
        if (rules.Moving != XrMoving.Teleport) _aim.Clear();
        if (placed.Position != before.Position || placed.Rotation != before.Rotation) _transforms.TrySetWorld(origin, placed.Position, placed.Rotation);

        var wanted = darkened ? rules.Vignette : 0;
        var change = VignetteSpeed * Time.Delta;
        _tracking.Vignette += Math.Clamp(wanted - _tracking.Vignette, -change, change);
    }

    private PlayerSpace3D Space(in XrLocomotion3D rules) => new(_physics, rules.CollisionMask);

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
            if (MathF.Abs(pushed) < StickLetGo) _snapped = false;
            else if (!_snapped && MathF.Abs(pushed) >= StickPushed)
            {
                _snapped = true;
                degrees = MathF.Sign(pushed) * rules.SnapDegrees;
                _tracking.Buzz(rules.TurnHand, TurnBuzz, BuzzSeconds);
            }
        }
        else if (rules.Turning == XrTurning.Smooth) degrees = Past(pushed) * rules.TurnSpeed * Time.Delta;
        if (degrees == 0) return false;
        var head = HeadIn(origin);
        // To the right is clockwise seen from above.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -float.DegreesToRadians(degrees));
        origin.Position = head + Vector3.Transform(origin.Position - head, turn);
        origin.Rotation = Quaternion.Normalize(turn * origin.Rotation);
        return rules.Turning == XrTurning.Smooth;
    }

    /// <summary>How far a stick is pushed past where it rests, from 0 to 1 either way.</summary>
    private static float Past(float pushed) => MathF.Sign(pushed) * MathF.Max(MathF.Abs(pushed) - StickRests, 0) / (1 - StickRests);

    // ---- Walking ------------------------------------------------------------------------------------

    /// <summary>Moves the play space where the stick is pushed, seen from where the head looks. Whether it moved.</summary>
    private bool Walk(in XrLocomotion3D rules, ref Transform3D origin)
    {
        var stick = _tracking.Hand(rules.MoveHand).Stick;
        var push = Past(MathF.Min(stick.Length(), 1));
        if (push <= 0) return false;
        var looks = origin.Rotation * _tracking.Head.Orientation;
        // Looking straight down, the top of the head points the way forward.
        var forward = Vector3.Transform(-Vector3.UnitZ, looks);
        if (new Vector2(forward.X, forward.Z).LengthSquared() < XrHeadset.LeastLevelFacing) forward = Vector3.Transform(Vector3.UnitY, looks);
        forward = Vector3.Normalize(forward with { Y = 0 });
        var right = Vector3.Cross(forward, Vector3.UnitY);
        var way = Vector3.Normalize(right * stick.X + forward * stick.Y);
        var feet = Feet(rules, origin);
        var step = SlideAlongWalls(rules, feet, HeadIn(origin).Y, way * (push * rules.WalkSpeed * Time.Delta));
        var ahead = Feet(rules, origin with { Position = origin.Position + step });
        var climb = ahead.Y - feet.Y;
        if (step == Vector3.Zero || MathF.Abs(climb) > rules.StepHeight) return false;
        origin.Position += step + Vector3.UnitY * climb;
        return true;
    }

    /// <summary>What of <paramref name="motion"/> the player's body can make, from over a step to the head, sliding along
    /// the walls it meets.</summary>
    private Vector3 SlideAlongWalls(in XrLocomotion3D rules, Vector3 feet, float headHeight, Vector3 motion)
    {
        var height = MathF.Max(headHeight - feet.Y - rules.StepHeight, 2 * rules.BodyRadius);
        var body = new Collider3D { Shape = ColliderShape3D.Capsule, Radius = rules.BodyRadius, Height = height };
        var middle = feet + Vector3.UnitY * (rules.StepHeight + height / 2);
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

    /// <summary>Aims while the stick is pushed forward. As it is let go over a place to stand, that place.</summary>
    private Vector3? Aim(in XrLocomotion3D rules, in Transform3D origin)
    {
        var stick = _tracking.Hand(rules.MoveHand).Stick;
        var held = _aim.Aiming ? stick.Length() >= StickLetGo : stick.Y >= StickPushed && stick.Y > MathF.Abs(stick.X);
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
        var fall = -Vector3.UnitY * PhysicsWorld3D.DefaultGravity;
        _aim.Add(point);
        while (_aim.Arc.Length < TeleportAim3D.MostPoints)
        {
            var next = point + velocity * TeleportAim3D.SecondsApart + fall * (TeleportAim3D.SecondsApart * TeleportAim3D.SecondsApart / 2);
            velocity += fall * TeleportAim3D.SecondsApart;
            if (Space(rules).CastRay(point, next) is { } hit)
            {
                _aim.Add(hit.Point);
                (_aim.Target, _aim.Floor) = (hit.Point, hit.Normal);
                _aim.CanLand = hit.Normal.Y >= MathF.Cos(float.DegreesToRadians(rules.SteepestFloor)) && HasRoom(rules, hit.Point, origin);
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
        var height = MathF.Max(MathF.Max(head.Y - Feet(rules, origin).Y, LeastHeight) - rules.StepHeight, 2 * rules.BodyRadius);
        var body = new Collider3D { Shape = ColliderShape3D.Capsule, Radius = rules.BodyRadius, Height = height };
        return Space(rules).HasRoom(body, floor + Vector3.UnitY * (rules.StepHeight + height / 2));
    }
}
