// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>The character body that carries the play space (<see cref="XrLocomotion3D.Body"/>). Wherever the body goes,
/// the play space goes: by the stick, by a floor that moves, or put there by the game. The other way round, the body goes
/// after the head by its own sliding, which leaves the play space where it is, so a wall holds the body back and not the
/// head: the view then goes dark.</summary>
internal sealed class XrCarrier3D : WorldModule
{
    // These are distances of the play space, before its scale.

    /// <summary>How near the head's middle a wall begins to darken the view: it is dark as the wall reaches the middle.</summary>
    private const float HeadRadius = 0.1f;
    /// <summary>How far the top of the head is above the eyes, and by how much the player crouches or rises before the body's
    /// collider, which is made again each time, does too.</summary>
    private const float EyesToCrown = 0.1f, LeastCrouch = 0.05f;
    /// <summary>How far the head is from the body before that follows.</summary>
    private const float LeastFollowed = 0.001f;
    /// <summary>The farthest a head goes in a frame and the fastest, in metres a second: one that goes farther was
    /// recentred or found again, and the play space moves instead of the body.</summary>
    private const float FarthestLeap = 0.3f, FastestHead = 10;

    /// <summary>How much of the body's width a shape inside it has, so that it does not touch what the body touches.</summary>
    private const float Inside = 0.9f;
    /// <summary>How quickly the view clears again, in the whole of it a second.</summary>
    private const float ClearingSpeed = 5;

    private readonly List<EntityId> _held = [];
    private XrTracking3D _tracking = null!;
    private Transforms3D _transforms = null!;
    private PhysicsWorld3D _physics = null!;
    private EntityId _origin;
    /// <summary>Where the play space and the body were left, and the head in the play space.</summary>
    private Transform3D _rig, _bodyAt;
    private Vector3 _headAt;
    /// <summary>The body's collider, and how the game made it.</summary>
    private EntityId _collider;
    private Collider3D _made;

    /// <summary>The body that carries the play space now, or none.</summary>
    public EntityId Body { get; private set; }

    /// <summary>How much larger the play space is than the player's room.</summary>
    public float Scale => MathF.Abs(_rig.Scale.Y);

    /// <summary>Whether the body has no floor to walk on, and goes any way.</summary>
    public bool Floats => Character.MotionMode == MotionMode3D.Floating;

    private ref CharacterBody3D Character => ref World.EntityOf(Body).Get<CharacterBody3D>().Value;

    protected override void Initialize() =>
        (_tracking, _transforms, _physics) = (World.ModuleOrAdd<XrTracking3D>(), World.ModuleOrAdd<Transforms3D>(), World.ModuleOrAdd<PhysicsWorld3D>());

    // ---- The play space after the body --------------------------------------------------------------

    /// <summary>Puts the play space where <paramref name="body"/> has taken it, or under the head of a player it begins to
    /// carry. False for no body, which carries nothing.</summary>
    public bool Carry(EntityId origin, EntityId body, ref Transform3D rig)
    {
        if (body != Body || origin != _origin) LetGo();
        if (!World.EntityOf(body).IsAlive || !World.EntityOf(body).Has<CharacterBody3D>() || !_transforms.TryWorldTransform(body, out var now))
        {
            LetGo();
            return false;
        }
        if (Body.IsNone)
        {
            (Body, _origin, _rig, _bodyAt, _headAt) = (body, origin, rig, now, _tracking.Head.Position);
            FindCollider(World.EntityOf(body));
            PutHeadOverBody(ref rig);
        }
        else
        {
            var scale = rig.Scale;
            rig = CarriedTo(now) with { Scale = scale };
        }
        Keep(rig);
        return true;
    }

    /// <summary>The play space after what moved the body since: the physics' step and the game.</summary>
    public void CarryOn()
    {
        if (Body.IsNone || !World.EntityOf(_origin).IsAlive || !_transforms.TryWorldTransform(Body, out var now)) return;
        var rig = CarriedTo(now);
        _transforms.TrySetWorld(_origin, rig.Position, rig.Rotation);
        Keep(rig);
    }

    /// <summary>The play space as far on, and turned as far about the body, as the body went to get to
    /// <paramref name="now"/>.</summary>
    private Transform3D CarriedTo(in Transform3D now)
    {
        var rig = _rig;
        rig.Position += now.Position - _bodyAt.Position;
        var turned = now.Rotation * Quaternion.Conjugate(_bodyAt.Rotation);
        // Only the turn about the upright: a player is never tipped over.
        if (turned.Y != 0) TurnAbout(now.Position, Quaternion.Normalize(new Quaternion(0, turned.Y, 0, turned.W)), ref rig);
        return rig;
    }

    private void Keep(in Transform3D rig)
    {
        _rig = rig;
        if (_transforms.TryWorldTransform(Body, out var now)) _bodyAt = now;
    }

    public static void TurnAbout(Vector3 middle, Quaternion turn, ref Transform3D rig)
    {
        rig.Position = middle + Vector3.Transform(rig.Position - middle, turn);
        rig.Rotation = Quaternion.Normalize(turn * rig.Rotation);
    }

    private void PutHeadOverBody(ref Transform3D rig)
    {
        var apart = _bodyAt.Position - rig.Apply(_tracking.Head.Position);
        rig.Position += apart with { Y = 0 };
        PutFloorAtFeet(ref rig);
    }

    private void PutFloorAtFeet(ref Transform3D rig) => rig.Position.Y += Feet() - _tracking.FloorIn(rig);

    /// <summary>Carries nothing any more: the body is as the game made it again, and the view is clear.</summary>
    public void LetGo()
    {
        if (Body.IsNone) return;
        if (World.EntityOf(_collider).TryGet<Collider3D>(out var collider)) SetHeight(ref collider.Value, _made.Height, _made.Extents.Y, _made.Offset.Y);
        foreach (var thing in _held) _physics.RemoveException(Body, thing);
        _held.Clear();
        (Body, _origin, _collider, _tracking.Fade) = (EntityId.None, EntityId.None, EntityId.None, 0);
    }

    // ---- The body after the player ------------------------------------------------------------------

    /// <summary>The rules in the world's metres, with the body's own width, step and steepest floor.</summary>
    public XrLocomotion3D Fitted(in XrLocomotion3D rules)
    {
        ref var character = ref Character;
        return rules with
        {
            WalkSpeed = rules.WalkSpeed * Scale, ArcSpeed = rules.ArcSpeed * Scale, BodyRadius = Radius(rules.BodyRadius * Scale),
            MaxStepHeight = character.MaxStepHeight, MaxFloorDegrees = float.RadiansToDegrees(character.MaxFloorAngle),
        };
    }

    /// <summary>Moves the body at <paramref name="walking"/>, falling, with the play space. Whether the stick moved it.</summary>
    public bool Walk(Vector3 walking, ref Transform3D rig)
    {
        ref var character = ref Character;
        PassHeldThings();
        if (Floats) character.Velocity = walking;
        else
        {
            // One in the air keeps the speed it left the floor with until the stick says otherwise.
            if (character.OnFloor || walking != Vector3.Zero) character.Velocity = walking with { Y = character.Velocity.Y };
            character.Velocity += _physics.Gravity * World.Time.Delta;
        }
        var before = _bodyAt.Position;
        _rig = rig;
        _physics.MoveAndSlide(Body);
        if (_transforms.TryWorldTransform(Body, out var now)) rig = CarriedTo(now);
        Keep(rig);
        var went = (_bodyAt.Position - before) with { Y = 0 };
        return walking != Vector3.Zero && went.Length() > LeastFollowed * Scale;
    }

    /// <summary>What the player holds is in nobody's way but the world's.</summary>
    private void PassHeldThings()
    {
        for (var index = _held.Count - 1; index >= 0; index--)
        {
            if (World.EntityOf(_held[index]).IsAlive && World.Entities.Has<XrHeld3D>(_held[index])) continue;
            _physics.RemoveException(Body, _held[index]);
            _held.RemoveAt(index);
        }
        foreach (var chunk in World.Entities.Query<XrHeld3D>())
            foreach (var thing in chunk.Entities)
                if (!_held.Contains(thing))
                {
                    _physics.AddException(Body, thing);
                    _held.Add(thing);
                }
    }

    /// <summary>Puts the body on <paramref name="floor"/>, with the head over it.</summary>
    public void StandAt(Vector3 floor, ref Transform3D rig)
    {
        var to = floor with { Y = floor.Y + _bodyAt.Position.Y - Feet() };
        _transforms.TrySetWorld(Body, to, _bodyAt.Rotation);
        ref var character = ref Character;
        (character.Velocity, character.OnFloor) = (Vector3.Zero, false);
        Keep(rig);
        PutHeadOverBody(ref rig);
        Keep(rig);
    }

    /// <summary>The body slides under the head and is as tall as the player stands, and the view darkens for a head the body
    /// cannot follow into a wall.</summary>
    public void FollowHead(in XrLocomotion3D rules, ref Transform3D rig)
    {
        var headAt = _tracking.Head.Position;
        var leap = MathF.Max(FastestHead * World.Time.Delta, FarthestLeap);
        if (Vector3.Distance(headAt, _headAt) > leap) PutHeadOverBody(ref rig);
        _headAt = headAt;
        PassHeldThings();
        var apart = (rig.Apply(headAt) - _bodyAt.Position) with { Y = 0 };
        if (apart.Length() > LeastFollowed * Scale) _physics.SlideBy(Body, apart);
        PutFloorAtFeet(ref rig);
        Keep(rig);
        var space = new PlayerSpace3D(_physics, rules.CollisionMask, Body);
        var head = rig.Apply(headAt);
        CrouchTo(head.Y + EyesToCrown * Scale, rules.BodyRadius, space);
        var wanted = Darkness(head, rules.BodyRadius, space);
        _tracking.Fade = MathF.Max(wanted, _tracking.Fade - ClearingSpeed * World.Time.Delta);
    }

    /// <summary>How deep the head is in what is between it and the body, from 0 to 1.</summary>
    private float Darkness(Vector3 head, float bodyRadius, in PlayerSpace3D space)
    {
        var radius = MathF.Min(HeadRadius * Scale, bodyRadius * Inside);
        var top = TryPlacedCollider(out _, out var middle, out var height) ? middle.Y + height / 2 - radius : head.Y;
        var from = _bodyAt.Position with { Y = MathF.Min(head.Y, top) };
        var way = head - from;
        if (way.Length() < LeastFollowed * Scale || space.CastBody(Collider3D.Sphere(radius), from, way) is not { } wall) return 0;
        return Math.Clamp(Vector3.Dot(way * (1 - wall.Fraction), -wall.Normal) / radius, 0, 1);
    }

    // ---- The body's collider ------------------------------------------------------------------------

    /// <summary>The first solid collider of the body: its own, or one of its children's.</summary>
    private void FindCollider(Entity body)
    {
        _collider = EntityId.None;
        if (IsSolid(body)) _collider = body.Id;
        else
            foreach (var child in body.Children)
                if (_collider.IsNone && IsSolid(child)) _collider = child.Id;
        if (!_collider.IsNone) _made = World.EntityOf(_collider).Get<Collider3D>().Value;
    }

    private static bool IsSolid(Entity entity) => entity.TryGet<Collider3D>(out var collider) && !collider.Value.Sensor;

    /// <summary>Where the body's collider is, its middle in the world and its height there; false for none, or for one made
    /// of a mesh, whose height is not known.</summary>
    private bool TryPlacedCollider(out Transform3D placed, out Vector3 middle, out float height)
    {
        (placed, middle, height) = (default, default, 0);
        if (!World.EntityOf(_collider).TryGet<Collider3D>(out var collider) || !_transforms.TryWorldTransform(_collider, out placed)) return false;
        middle = placed.Apply(collider.Value.Offset);
        height = MathF.Abs(placed.Scale.Y) * HeightOf(collider.Value);
        return height > 0;
    }

    private static float HeightOf(in Collider3D collider) => collider.Shape switch
    {
        ColliderShape3D.Box => 2 * collider.Extents.Y,
        ColliderShape3D.Sphere => 2 * collider.Radius,
        ColliderShape3D.Capsule or ColliderShape3D.Cylinder => collider.Height,
        _ => 0,
    };

    /// <summary>How high the body's lowest point is in the world.</summary>
    private float Feet() => TryPlacedCollider(out _, out var middle, out var height) ? middle.Y - height / 2 : _bodyAt.Position.Y;

    /// <summary>How wide the body is from its middle, in the world.</summary>
    private float Radius(float unknown)
    {
        if (!TryPlacedCollider(out var placed, out _, out _)) return unknown;
        var collider = World.EntityOf(_collider).Get<Collider3D>().Value;
        var (across, deep) = (MathF.Abs(placed.Scale.X), MathF.Abs(placed.Scale.Z));
        return collider.Shape == ColliderShape3D.Box ? MathF.Min(collider.Extents.X * across, collider.Extents.Z * deep) : collider.Radius * MathF.Max(across, deep);
    }

    /// <summary>Makes the body reach up to <paramref name="crown"/>, its feet staying where they are: no taller than the game
    /// made it, no lower than it is wide, and rising only as far as there is room.</summary>
    private void CrouchTo(float crown, float radius, in PlayerSpace3D space)
    {
        if (!TryPlacedCollider(out var placed, out var middle, out var height) || _made.Shape == ColliderShape3D.Sphere) return;
        var size = MathF.Abs(placed.Scale.Y);
        var tallest = HeightOf(_made) * size;
        var wanted = Math.Clamp(crown - (middle.Y - height / 2), MathF.Min(2 * radius, tallest), tallest);
        if (MathF.Abs(wanted - height) < (wanted == tallest ? LeastFollowed : LeastCrouch) * Scale) return;
        if (wanted > height)
        {
            var ball = radius * Inside;
            var top = middle + Vector3.UnitY * (height / 2 - ball);
            if (space.CastBody(Collider3D.Sphere(ball), top, Vector3.UnitY * (wanted - height)) is { } ceiling) wanted = height + (wanted - height) * ceiling.Fraction;
            if (wanted - height < LeastFollowed * Scale) return;
        }
        ref var collider = ref World.EntityOf(_collider).Get<Collider3D>().Value;
        var tall = wanted / size;
        SetHeight(ref collider, tall, tall / 2, collider.Offset.Y + (tall - HeightOf(collider)) / 2);
    }

    private static void SetHeight(ref Collider3D collider, float height, float halfBox, float offset)
    {
        if (collider.Shape == ColliderShape3D.Box) collider.Extents.Y = halfBox;
        else collider.Height = height;
        collider.Offset.Y = offset;
    }
}

/// <summary>Takes the play space along with the body that carries it, after the physics and the game have moved that, so that
/// the player's eyes ride a lift with no frame's delay.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineLast)]
public sealed class CarryXrPlayer3D : GameSystem
{
    private XrCarrier3D _carrier = null!;

    protected override void OnAdded() => _carrier = World.ModuleOrAdd<XrCarrier3D>();

    protected override void Update() => _carrier.CarryOn();
}
