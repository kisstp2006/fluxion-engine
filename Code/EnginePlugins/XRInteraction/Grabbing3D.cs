// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>A hand that picks things up while its grip is squeezed: beside an <see cref="XrController3D"/> whose pose is
/// <see cref="XrHandPose.Grip"/>.</summary>
[Component(Name = "XrGrabber3D", SnakeCaseFields = true)]
public struct XrGrabber3D
{
    /// <summary>How near a thing must be to the hand, in metres.</summary>
    public float Reach = 0.1f;
    /// <summary>The layers whose things it picks up.</summary>
    [LayersOf(Core.Project.LayerKind.Physics3D)] public uint CollisionMask = uint.MaxValue;
    /// <summary>What the hand's buzz as it takes hold is multiplied by: 0 for none.</summary>
    [Usual(0, 2)] public float Buzz = 1;

    public XrGrabber3D() { }
}

/// <summary>A dynamic <see cref="RigidBody3D"/> a hand can pick up, carry and throw. It keeps its weight against what it
/// meets: a thing held against a wall stays on this side of it, and slips from a hand that goes too far.</summary>
[Component(Name = "XrGrabbable3D", SnakeCaseFields = true)]
public struct XrGrabbable3D
{
    /// <summary>What the hand's speed is multiplied by as it lets go.</summary>
    public float ThrowStrength = 1;
    /// <summary>How far the hand can get from where it holds the thing before it slips, in metres.</summary>
    public float SlipsAt = 0.5f;

    public XrGrabbable3D() { }

    /// <summary>Sent to a thing as a hand picks it up.</summary>
    [Message] public readonly record struct Grabbed(EntityId Controller);

    /// <summary>Sent to a thing as a hand lets go of it, with the speed it was thrown at.</summary>
    [Message] public readonly record struct Released(EntityId Controller, Vector3 Velocity);
}

/// <summary>On a thing while it is held: by which controller, where it is in that hand, and the gravity it gets back.</summary>
[Component(Name = "XrHeld3D", SnakeCaseFields = true)]
public struct XrHeld3D
{
    [Result] public EntityId Controller;
    [Result] public Vector3 Offset;
    [Result] public Quaternion Turn;
    [Result] public float GravityScale;
}

/// <summary>Picks up what a squeezing hand reaches, and throws it with the hand's own speed as the grip opens.</summary>
[RunIn(Phase.Input)]
[RunAfter(typeof(MoveXrPlayer3D))]
public sealed class GrabWithXrHands3D : GameSystem
{
    private const int MostInReach = 16;
    private const float GrabBuzz = 0.5f, BuzzSeconds = 0.04f;

    private readonly bool[] _squeezed = new bool[2];
    private readonly List<(Entity Thing, Vector3 Velocity, Vector3 Spin)> _released = [];
    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;
    private PhysicsWorld3D _physics = null!;
    private readonly List<(Entity Hand, XrGrabber3D Rules, XrHand Side)> _reaching = [];

    protected override void OnAdded()
    {
        _tracking = World.ModuleOrAdd<XrTracking3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _physics = World.ModuleOrAdd<PhysicsWorld3D>();
    }

    protected override void Update()
    {
        LetGo();
        foreach (var chunk in World.Entities.Query<XrGrabber3D, XrController3D>())
            for (var row = 0; row < chunk.Length; row++)
            {
                var side = chunk.Column<XrController3D>(1)[row].Hand;
                var before = _squeezed[(int)side];
                if (IsSqueezed(side, before) && !before) _reaching.Add((World.EntityOf(chunk.Entities[row]), chunk.Column<XrGrabber3D>(0)[row], side));
            }
        for (var side = XrHand.Left; side <= XrHand.Right; side++) _squeezed[(int)side] = IsSqueezed(side, _squeezed[(int)side]);
        foreach (var (hand, rules, side) in _reaching) Reach(hand, rules, side);
        _reaching.Clear();
    }

    private bool IsSqueezed(XrHand side, bool before) => _tracking.Settings.IsPressed(_tracking.Squeeze(side), before);

    /// <summary>Picks up the nearest thing in the hand's reach, out of the other hand if it is there.</summary>
    private void Reach(Entity hand, in XrGrabber3D rules, XrHand side)
    {
        if (!_transforms.TryWorldTransform(hand.Id, out var palm)) return;
        Span<EntityId> found = stackalloc EntityId[MostInReach];
        var ball = new Collider3D { Shape = ColliderShape3D.Sphere, Radius = rules.Reach };
        var count = _physics.OverlapShape(ball, palm.Position, Quaternion.Identity, found, QueryFilter.Default with { Mask = rules.CollisionMask });
        var (nearest, nearestAway) = (Entity.None, float.MaxValue);
        foreach (var collider in found[..count])
        {
            var thing = World.EntityOf(_physics.ObjectOf(collider));
            if (!thing.IsAlive || !thing.Has<XrGrabbable3D>() || !thing.TryGet<RigidBody3D>(out var body) || body.Value.Kind != BodyKind3D.Dynamic) continue;
            if (!_transforms.TryWorldTransform(thing.Id, out var placed)) continue;
            var away = Vector3.DistanceSquared(placed.Position, palm.Position);
            if (away < nearestAway) (nearest, nearestAway) = (thing, away);
        }
        if (!nearest.IsAlive || !_transforms.TryWorldTransform(nearest.Id, out var where)) return;
        var into = Quaternion.Conjugate(palm.Rotation);
        ref var moving = ref nearest.Get<RigidBody3D>().Value;
        var gravity = nearest.TryGet<XrHeld3D>(out var held) ? held.Value.GravityScale : moving.GravityScale;
        moving.GravityScale = 0;
        nearest.Add(new XrHeld3D
        {
            Controller = hand.Id, Offset = Vector3.Transform(where.Position - palm.Position, into), Turn = Quaternion.Normalize(into * where.Rotation), GravityScale = gravity,
        });
        _tracking.Buzz(side, GrabBuzz * rules.Buzz, BuzzSeconds);
        nearest.Send(new XrGrabbable3D.Grabbed(hand.Id));
    }

    /// <summary>Lets go of what a hand no longer squeezes, no longer reaches or that is gone.</summary>
    private void LetGo()
    {
        foreach (var chunk in World.Entities.Query<XrHeld3D, RigidBody3D, Transform3D>())
            for (var row = 0; row < chunk.Length; row++)
            {
                var thing = World.EntityOf(chunk.Entities[row]);
                var held = chunk.Column<XrHeld3D>(0)[row];
                var hand = World.EntityOf(held.Controller);
                if (!hand.IsAlive || !hand.TryGet<XrController3D>(out var controller) || !_transforms.TryWorldTransform(hand.Id, out var palm) ||
                    !_transforms.TryWorldTransform(thing.Id, out var placed))
                {
                    _released.Add((thing, Vector3.Zero, Vector3.Zero));
                    continue;
                }
                var rules = thing.TryGet<XrGrabbable3D>(out var grabbable) ? grabbable.Value : new XrGrabbable3D();
                var arm = placed.Position - palm.Position;
                if (Vector3.Distance(palm.Position + Vector3.Transform(held.Offset, palm.Rotation), placed.Position) > rules.SlipsAt)
                    _released.Add((thing, Vector3.Zero, Vector3.Zero));
                else if (!IsSqueezed(controller.Value.Hand, before: true))
                {
                    // The hand's own space is the play space, which the world may have turned.
                    var play = hand.Parent.IsAlive && _transforms.TryWorldTransform(hand.Parent.Id, out var origin) ? origin.Rotation : Quaternion.Identity;
                    var moving = _tracking.Hand(controller.Value.Hand);
                    var spin = Vector3.Transform(moving.Spin, play);
                    _released.Add((thing, (Vector3.Transform(moving.Velocity, play) + Vector3.Cross(spin, arm)) * rules.ThrowStrength, spin));
                }
            }
        foreach (var (thing, velocity, spin) in _released)
        {
            var held = thing.Get<XrHeld3D>().Value;
            ref var body = ref thing.Get<RigidBody3D>().Value;
            (body.GravityScale, body.LinearVelocity, body.AngularVelocity) = (held.GravityScale, velocity, spin);
            thing.Remove<XrHeld3D>();
            thing.Send(new XrGrabbable3D.Released(held.Controller, velocity));
        }
        _released.Clear();
    }
}

/// <summary>Carries held things: each fixed step gives them the speed that brings them to where the hand will be at its
/// end, so that they stop at what they meet and push it.</summary>
[RunIn(Phase.Fixed)]
public sealed class CarryHeldThings3D : GameSystem
{
    /// <summary>The fastest a held thing is moved, in metres a second, and turned, in radians a second.</summary>
    private const float FastestMove = 25, FastestTurn = 40;

    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;

    protected override void OnAdded() => (_tracking, _transforms) = (World.ModuleOrAdd<XrTracking3D>(), World.ModuleOrAdd<Transforms3D>());

    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<XrHeld3D, RigidBody3D, Transform3D>())
            for (var row = 0; row < chunk.Length; row++)
            {
                var held = chunk.Column<XrHeld3D>(0)[row];
                if (!World.EntityOf(held.Controller).IsAlive || !_transforms.TryWorldTransform(held.Controller, out var palm) ||
                    !_transforms.TryWorldTransform(chunk.Entities[row], out var placed)) continue;
                ref var body = ref chunk.Column<RigidBody3D>(1)[row];
                body.LinearVelocity = Limited((palm.Position + Vector3.Transform(held.Offset, palm.Rotation) - placed.Position) / Time.Delta, FastestMove);
                body.AngularVelocity = Limited(TurnBetween(placed.Rotation, palm.Rotation * held.Turn) / Time.Delta, FastestTurn);
            }
    }

    private static Vector3 Limited(Vector3 speed, float most) => speed.LengthSquared() > most * most ? Vector3.Normalize(speed) * most : speed;

    /// <summary>The shortest turn from one way of lying to another, along its axis, as long as its angle.</summary>
    internal static Vector3 TurnBetween(Quaternion from, Quaternion to)
    {
        var turn = Quaternion.Normalize(to * Quaternion.Conjugate(from));
        if (turn.W < 0) turn = -turn;
        var axis = new Vector3(turn.X, turn.Y, turn.Z);
        var sine = axis.Length();
        return sine < 1e-6f ? Vector3.Zero : axis / sine * (2 * MathF.Atan2(sine, turn.W));
    }
}
