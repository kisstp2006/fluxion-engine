// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics3D;

/// <summary>How a 3D body moves: never, as it is told, or as it is pushed.</summary>
public enum BodyKind3D : byte { Static, Kinematic, Dynamic }

/// <summary>What a 3D collider is shaped like. A convex one is the hull round a mesh's corners; a mesh one is the
/// mesh's triangles, for what never moves.</summary>
public enum ColliderShape3D : byte { Box, Sphere, Capsule, Cylinder, Convex, Mesh }

/// <summary>How a joint holds two bodies: at a point, free to turn, or about one axis.</summary>
public enum JointKind3D : byte { Ball, Hinge }

/// <summary>Whether a character walks on floors under gravity or flies, everything it meets a wall.</summary>
public enum MotionMode3D : byte { Grounded, Floating }

/// <summary>A body that the physics moves: on a <c>Transform3D</c>, which it writes back each fixed step, with a
/// <see cref="Collider3D"/> beside it or below it for its shape. Writing a velocity into it moves it.</summary>
[Component(Name = "RigidBody3D", SnakeCaseFields = true)]
[GraphNode("Body in 3D", "Physics", Icon = "boxOpen", Words = "rigid body fall gravity")]
public struct RigidBody3D
{
    [SavedAs("type")] public BodyKind3D Kind = BodyKind3D.Dynamic;
    /// <summary>Metres a second.</summary>
    [Unit("m/s")] public Vector3 LinearVelocity;
    /// <summary>Radians a second about each axis.</summary>
    [Unit("°/s")] public Vector3 AngularVelocity;
    /// <summary>How much of its speed it loses a second; below nought, the world's.</summary>
    public float LinearDamp = -1;
    /// <summary>How much of its spin it loses a second; below nought, the world's.</summary>
    public float AngularDamp = -1;
    /// <summary>Nought floats, minus one rises.</summary>
    public float GravityScale = 1;
    /// <summary>It moves but never turns: a character standing up.</summary>
    public bool LockRotation;
    public bool CanSleep = true;

    public RigidBody3D() { }
}

/// <summary>A shape: of the body on its entity, of the nearest body or area above it, or a static body of its own.
/// Its size is scaled with its entity.</summary>
[Component(Name = "Collider3D", SnakeCaseFields = true)]
[GraphNode("Collider in 3D", "Physics", Icon = "marquee", Words = "shape hit solid sensor trigger")]
public struct Collider3D
{
    public ColliderShape3D Shape;
    /// <summary>Half a box's size each way.</summary>
    [Handle(HandleShape.HalfSize), Unit("m"), UsedWhen(nameof(Shape), nameof(ColliderShape3D.Box))] public Vector3 Extents = new(0.5f);
    /// <summary>A sphere's, a capsule's and a cylinder's.</summary>
    [Handle(HandleShape.Radius), Unit("m"), UsedWhen(nameof(Shape), nameof(ColliderShape3D.Sphere), nameof(ColliderShape3D.Capsule), nameof(ColliderShape3D.Cylinder))] public float Radius = 0.5f;
    /// <summary>A capsule's from end to end, and a cylinder's, along its entity's y.</summary>
    [Handle(HandleShape.Height), Unit("m"), UsedWhen(nameof(Shape), nameof(ColliderShape3D.Capsule), nameof(ColliderShape3D.Cylinder))] public float Height = 2;
    /// <summary>The mesh a convex or mesh collider is made from, as <see cref="CollisionMeshes3D"/> holds it, unless the entity has one of its
    /// own there.</summary>
    [UsedWhen(nameof(Shape), nameof(ColliderShape3D.Convex), nameof(ColliderShape3D.Mesh))] public AssetId Mesh;
    /// <summary>From its entity's place, in the entity's space.</summary>
    [Handle(HandleShape.Offset), Unit("m")] public Vector3 Offset;
    public Quaternion Rotation = Quaternion.Identity;
    public float Friction = 0.6f;
    [Range(0, 1)] public float Bounce;
    [Unit("kg/m³")] public float Density = 1;
    /// <summary>Pushes nothing and is still heard: its contacts begin and end.</summary>
    public bool Sensor;
    /// <summary>The layers it is on, and the layers it meets.</summary>
    [LayersOf(Core.Project.LayerKind.Physics3D)] public uint CollisionLayer = 1, CollisionMask = 1;

    public Collider3D() { }

    public static Collider3D Box(Vector3 half) => new() { Extents = half };
    public static Collider3D Sphere(float radius) => new() { Shape = ColliderShape3D.Sphere, Radius = radius };
    public static Collider3D Capsule(float radius, float height) => new() { Shape = ColliderShape3D.Capsule, Radius = radius, Height = height };
    public static Collider3D Cylinder(float radius, float height) => new() { Shape = ColliderShape3D.Cylinder, Radius = radius, Height = height };
    public static Collider3D Convex(AssetId mesh) => new() { Shape = ColliderShape3D.Convex, Mesh = mesh };
    public static Collider3D Triangles(AssetId mesh) => new() { Shape = ColliderShape3D.Mesh, Mesh = mesh };

    /// <summary>Sent to a body, an area or a collider's own static body as one of its colliders begins touching another
    /// object's: the other object, the two colliders, and whether either is a sensor.</summary>
    [GraphNode("Something touches it in 3D", "Physics", Icon = "marquee", Words = "contact collision hit enter", IsCommon = true)]
    [Message] public readonly record struct ContactBegan(EntityId Body, EntityId OwnCollider, EntityId Collider, bool Sensor);

    /// <summary>Sent as two colliders stop touching, the other side already gone or not.</summary>
    [GraphNode("Something no longer touches it in 3D", "Physics", Icon = "marquee", Words = "contact collision leave exit")]
    [Message] public readonly record struct ContactEnded(EntityId Body, EntityId OwnCollider, EntityId Collider, bool Sensor);
}

/// <summary>A joint between this entity's body and <see cref="Connected"/>'s, or the world when that is none. Each
/// side's frame is where the joint is on it, in its own space: at rest where the two are one. Made again whenever it
/// or either body changes.</summary>
[Component(Name = "Joint3D", SnakeCaseFields = true)]
[GraphNode("Joint", "Physics", Icon = "link", Words = "hinge connect")]
public struct Joint3D
{
    /// <summary>The other body, saved by its UUID.</summary>
    public EntityId Connected;
    public JointKind3D Kind;
    /// <summary>The joint on this entity's body.</summary>
    [Unit("m")] public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    /// <summary>The joint on the connected body, or in the world.</summary>
    [Unit("m")] public Vector3 ConnectedPosition;
    public Quaternion ConnectedRotation = Quaternion.Identity;
    /// <summary>A ball's cone its x axes swing in, in radians.</summary>
    public bool LimitSwing;
    [Unit("°")] public float Swing = MathF.PI / 4;
    /// <summary>A ball's turn about x, or a hinge's about z, in radians.</summary>
    public bool LimitTwist;
    [Unit("°")] public float TwistLower = -MathF.PI / 4, TwistUpper = MathF.PI / 4;
    /// <summary>Whether the two bodies still collide.</summary>
    public bool CollideConnected;

    public Joint3D() { }
}

/// <summary>A body the game moves: stopped by what it meets and sliding along it, never pushed. Its shapes are its
/// <see cref="Collider3D"/>s; it is moved with <c>MoveAndSlide</c>, which says what it stands on. A floor that
/// moves, a lift or a turning platform, carries it along and turns it: <see cref="FollowFloor"/>.</summary>
[Component(Name = "CharacterBody3D", SnakeCaseFields = true)]
[GraphNode("Character", "Physics", Icon = "user", Words = "body walk player")]
public struct CharacterBody3D
{
    /// <summary>Metres a second: what <c>MoveAndSlide</c> moves it by, and changes where it is stopped.</summary>
    [Unit("m/s")] public Vector3 Velocity;
    public Vector3 UpDirection = Vector3.UnitY;
    public MotionMode3D MotionMode;
    /// <summary>How steep a floor may be, in radians: steeper is a wall.</summary>
    [Unit("°"), Range(0, MathF.PI / 2)] [SavedAs("floor_max_angle")] public float MaxFloorAngle = MathF.PI / 4;
    /// <summary>How far down it looks for the floor it walked off, to keep to it.</summary>
    [Unit("m")] public float FloorSnapLength = 0.1f;
    /// <summary>Stands still on a slope rather than sliding down it.</summary>
    public bool FloorStopOnSlope = true;
    /// <summary>How high a kerb or a stair it walks up onto.</summary>
    [Unit("m")] public float MaxStepHeight = 0.3f;
    /// <summary>How far short of what it meets it stops.</summary>
    [Unit("m")] public float SafeMargin = 0.001f;
    /// <summary>How many pieces a move is cut into as it slides.</summary>
    public uint MaxSlides = 4;
    /// <summary>Goes where the floor it stands on goes, and turns with it, whatever moves the floor: its own transform, one
    /// above it, a clip or a kinematic body's velocity.</summary>
    public bool FollowFloor = true;
    /// <summary>Goes on with the floor's speed as it jumps or walks off one that moves; otherwise the floor's speed ends with
    /// the floor.</summary>
    public bool KeepFloorVelocity = true;
    [Result] public bool OnFloor, OnWall, OnCeiling;
    /// <summary>The collider it stands on, or none, and how fast that carries it.</summary>
    [Result] public EntityId Floor;
    [Result, Unit("m/s")] public Vector3 FloorVelocity;
    [Result] public Vector3 FloorNormal, WallNormal;

    public CharacterBody3D() { }
}

/// <summary>A space that says what comes into it and goes out: a kinematic body of sensors that goes where its
/// transform goes, its shapes its colliders.</summary>
[Component(Name = "Area3D", SnakeCaseFields = true)]
[GraphNode("Area", "Physics", Icon = "marquee", Words = "trigger zone sensor")]
public struct Area3D
{
    /// <summary>Says what enters and leaves it.</summary>
    public bool Monitoring = true;
    /// <summary>Is seen by other areas.</summary>
    public bool Monitorable = true;

    public Area3D() { }

    /// <summary>A body came into an <see cref="Area3D"/>: sent at its first collider in.</summary>
    [GraphNode("Something comes into the area", "Physics", Icon = "enter", Words = "body entered trigger zone door", IsCommon = true)]
    [Message] public readonly record struct BodyEntered(EntityId Body);

    /// <summary>A body left an <see cref="Area3D"/>: sent at its last collider out.</summary>
    [GraphNode("Something leaves the area", "Physics", Icon = "exitRight", Words = "body exited trigger zone door", IsCommon = true)]
    [Message] public readonly record struct BodyExited(EntityId Body);

    /// <summary>One collider of a body came into one of an area's: the body, its collider and the area's.</summary>
    [GraphNode("A collider comes into the area", "Physics", Icon = "enter", Words = "shape entered")]
    [Message] public readonly record struct BodyColliderEntered(EntityId Body, EntityId Collider, EntityId OwnCollider);

    [GraphNode("A collider leaves the area", "Physics", Icon = "exitRight", Words = "shape exited")]
    [Message] public readonly record struct BodyColliderExited(EntityId Body, EntityId Collider, EntityId OwnCollider);

    /// <summary>A monitorable area came into this one.</summary>
    [GraphNode("Another area comes into the area", "Physics", Icon = "enter", Words = "area entered overlap")]
    [Message] public readonly record struct AreaEntered(EntityId Area);

    [GraphNode("Another area leaves the area", "Physics", Icon = "exitRight", Words = "area exited overlap")]
    [Message] public readonly record struct AreaExited(EntityId Area);

    [GraphNode("Another area's collider comes into the area", "Physics", Icon = "enter", Words = "shape entered")]
    [Message] public readonly record struct AreaColliderEntered(EntityId Area, EntityId Collider, EntityId OwnCollider);

    [GraphNode("Another area's collider leaves the area", "Physics", Icon = "exitRight", Words = "shape exited")]
    [Message] public readonly record struct AreaColliderExited(EntityId Area, EntityId Collider, EntityId OwnCollider);
}

/// <summary>A ray from its entity to <see cref="Target"/>, in the entity's space, asked what it hits after every
/// physics step.</summary>
[Component(Name = "RayCast3D", SnakeCaseFields = true)]
[GraphNode("Ray", "Physics", Icon = "arrowRight", Words = "cast look aim")]
public struct RayCast3D
{
    [Handle(HandleShape.Offset), Unit("m")] public Vector3 Target = -Vector3.UnitY;
    /// <summary>The layers it meets.</summary>
    [LayersOf(Core.Project.LayerKind.Physics3D)] public uint CollisionMask = uint.MaxValue;
    /// <summary>Areas and sensors stop it too.</summary>
    public bool HitAreas;
    /// <summary>Looks through the body it is on.</summary>
    public bool ExcludeParent = true;
    [Result] public bool Colliding;
    /// <summary>What it hit: the body or area, and the collider.</summary>
    [Result, SavedAs("collider")] public EntityId Body;
    [Result, SavedAs("shape")] public EntityId Collider;
    [Result] public Vector3 Point, Normal;

    public RayCast3D() { }
}

/// <summary>Two colliders that began or stopped touching, by their entities.</summary>
public readonly record struct Contact3D(EntityId A, EntityId B, bool Sensor)
{
    /// <summary>The other side of the contact from <paramref name="entity"/>, or none when it is not in it.</summary>
    public EntityId Other(EntityId entity) => A == entity ? B : B == entity ? A : EntityId.None;

    public bool Involves(EntityId entity) => A == entity || B == entity;
}

/// <summary>What a ray met first: the body or area its collider belongs to, the collider, where, the way the
/// surface faces, and how far along the ray.</summary>
public readonly record struct RayHit3D(EntityId Body, EntityId Collider, Vector3 Point, Vector3 Normal, float Fraction);

/// <summary>What stopped a character's move: the body it hit, the collider, where the two touch, the way out of what
/// it hit, how far it went and how far it had still to go, in metres along the motion.</summary>
public readonly record struct Collision3D(EntityId Body, EntityId Collider, Vector3 Point, Vector3 Normal, float Travel, float Remainder);

