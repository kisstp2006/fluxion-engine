// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics2D;

/// <summary>How a body moves: never, as it is told, or as it is pushed.</summary>
public enum BodyKind2D : byte { Static, Kinematic, Dynamic }

/// <summary>How a fast body is kept from passing through a thin one.</summary>
public enum ContinuousDetection : byte { Disabled, CastRay, CastShape }

/// <summary>A body that the physics moves: on a <c>Transform2D</c>, which it writes back each fixed step, with a
/// <see cref="Collider2D"/> beside it or below it for its shape. Writing a velocity into it moves it.</summary>
[Component(Name = "RigidBody2D", SnakeCaseFields = true)]
[GraphNode("Body in 2D", "Physics", Icon = "boxOpen", Words = "rigid body fall gravity")]
public struct RigidBody2D
{
    [SavedAs("type")] public BodyKind2D Kind = BodyKind2D.Dynamic;
    /// <summary>Units a second.</summary>
    public Vector2 LinearVelocity;
    /// <summary>Radians a second, clockwise on screen.</summary>
    [Unit("°/s")] public float AngularVelocity;
    /// <summary>How much of its speed it loses a second; below nought, the world's.</summary>
    public float LinearDamp = -1;
    /// <summary>How much of its spin it loses a second; below nought, the world's.</summary>
    public float AngularDamp = -1;
    public float GravityScale = 1;
    [SavedAs("fixed_rotation")] public bool LockRotation;
    public bool CanSleep = true;
    [SavedAs("continuous_cd")] public ContinuousDetection ContinuousDetection;

    public RigidBody2D() { }
}

/// <summary>What a collider is shaped like.</summary>
public enum ColliderShape2D : byte { Rectangle, Circle, Capsule }

/// <summary>A shape: of the body on its entity, of the nearest body above it, or a static body of its own. A size of
/// nought is its sprite's.</summary>
[Component(Name = "Collider2D", SnakeCaseFields = true)]
[GraphNode("Collider in 2D", "Physics", Icon = "marquee", Words = "shape hit solid sensor trigger")]
public struct Collider2D
{
    public ColliderShape2D Shape;
    /// <summary>Half its width and height: a rectangle's, and a capsule's height.</summary>
    [Handle(HandleShape.HalfSize), UsedWhen(nameof(Shape), nameof(ColliderShape2D.Rectangle), nameof(ColliderShape2D.Capsule))] public Vector2 Extents;
    /// <summary>A circle's, and a capsule's.</summary>
    [Handle(HandleShape.Radius), UsedWhen(nameof(Shape), nameof(ColliderShape2D.Circle), nameof(ColliderShape2D.Capsule))] public float Radius;
    /// <summary>From its entity's place, in the entity's space.</summary>
    [Handle(HandleShape.Offset)] public Vector2 Offset;
    [Handle(HandleShape.Angle), Unit("°")] public float Rotation;
    public float Friction = 1;
    [Range(0, 1)] public float Bounce;
    public float Density = 1;
    /// <summary>What stops a ball that rolls on it, and it when it is one: of two that touch, the larger counts. Nought lets it
    /// roll on; with 0.1 it lies still on a slope of one in ten.</summary>
    [Usual(0, 1)] public float RollingResistance;
    /// <summary>How fast its surface runs along its outline, clockwise on screen, in units a second: a conveyor belt that itself
    /// stands still.</summary>
    public float SurfaceSpeed;
    /// <summary>Pushes nothing and is still heard: its contacts begin and end.</summary>
    public bool Sensor;
    /// <summary>Held only from above: what comes from below passes through.</summary>
    public bool OneWayCollision;
    /// <summary>The layers it is on, and the layers it meets.</summary>
    [LayersOf(Core.Project.LayerKind.Physics2D)] public uint CollisionLayer = 1, CollisionMask = 1;

    public Collider2D() { }

    /// <summary>Sent to a body, a collider's own static body or a tile map as one of its colliders begins touching another
    /// object's: the other object, the two colliders, and whether either is a sensor.</summary>
    [GraphNode("Something touches it in 2D", "Physics", Icon = "marquee", Words = "contact collision hit enter overlap coin", IsCommon = true)]
    [Message] public readonly record struct ContactBegan(EntityId Body, EntityId OwnCollider, EntityId Collider, bool Sensor);

    /// <summary>Sent as two colliders stop touching, the other side already gone or not.</summary>
    [GraphNode("Something no longer touches it in 2D", "Physics", Icon = "marquee", Words = "contact collision leave exit", IsCommon = true)]
    [Message] public readonly record struct ContactEnded(EntityId Body, EntityId OwnCollider, EntityId Collider, bool Sensor);
}

/// <summary>Two colliders that began or stopped touching, by their entities.</summary>
public readonly record struct Contact2D(EntityId A, EntityId B, bool Sensor)
{
    /// <summary>The other side of the contact from <paramref name="entity"/>, or none when it is not in it.</summary>
    public EntityId Other(EntityId entity) => A == entity ? B : B == entity ? A : EntityId.None;

    public bool Involves(EntityId entity) => A == entity || B == entity;
}

/// <summary>What a ray met first: the object its collider belongs to, the collider, where, the way the surface faces,
/// and how far along the ray.</summary>
public readonly record struct RayHit2D(EntityId Body, EntityId Collider, Vector2 Point, Vector2 Normal, float Fraction);
