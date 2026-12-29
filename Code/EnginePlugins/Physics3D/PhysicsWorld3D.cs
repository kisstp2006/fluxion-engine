// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using PhysicsTransform = Fluxion.Physics3D.Transform;
using PhysicsWorld = Fluxion.Physics3D.World;

namespace Fluxion.Plugins.Physics3D;

/// <summary>A world's 3D physics: a body for every <see cref="RigidBody3D"/>, <see cref="CharacterBody3D"/> and
/// <see cref="Area3D"/>, and for every <see cref="Collider3D"/> with none above it; a shape for every collider and a
/// joint for every <see cref="Joint3D"/>. Kept in step with the entities before each fixed step and written back
/// after it; what touched is sent to the bodies as <see cref="Collider3D.ContactBegan"/> and <see cref="Collider3D.ContactEnded"/>,
/// what came into an area as its messages, and every <see cref="RayCast3D"/> is asked what it hits.</summary>
public sealed partial class PhysicsWorld3D : WorldModule, IScriptCurrent<PhysicsWorld3D>
{
    static PhysicsWorld3D IScriptCurrent<PhysicsWorld3D>.Current => ApiCall.Current<GameWorld>().Module<PhysicsWorld3D>();

    /// <summary>Earth's, in metres a second each second.</summary>
    public const float DefaultGravity = 9.8f;
    public const float DefaultLinearDampValue = 0.1f;
    public const float DefaultAngularDampValue = 0.1f;
    /// <summary>Smaller than this, a shape has no size the solver can divide by.</summary>
    private const float LeastSize = 1e-4f;
    private const int FirstRoom = 256;
    /// <summary>How many links between a collider and its body are kept on the stack: more than most chains have.</summary>
    private const int UsualLinks = 32;
    private const int FirstShapeRoom = 16;

    /// <summary>What made a body.</summary>
    private enum Role : byte { None, Rigid, Character, Area, Static }

    /// <summary>Where an entity is in the world, and how big.</summary>
    private record struct Placed(Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        public static Placed Of(in Transform3D place) => new(place.Position, Quaternion.Normalize(place.Rotation), place.Scale);

        public readonly bool IsFinite => float.IsFinite(Position.X) && float.IsFinite(Position.Y) && float.IsFinite(Position.Z)
            && float.IsFinite(Rotation.X) && float.IsFinite(Rotation.Y) && float.IsFinite(Rotation.Z) && float.IsFinite(Rotation.W)
            && float.IsFinite(Scale.X) && float.IsFinite(Scale.Y) && float.IsFinite(Scale.Z);
    }

    private struct BodyLink
    {
        public EntityId Entity;
        public Body Body;
        public Role Role;
        /// <summary>As last synced either way; a character's, an area's and a collider's own body hold a fixed one.</summary>
        public RigidBody3D Rigid;
        public float LinearDamp, AngularDamp;
        public Transform3D Transform;
        public EntityId Parent;
        public Placed Placed;
    }

    /// <summary>Which making of which mesh a hull or a mesh is, and how it was scaled.</summary>
    private readonly record struct MeshKey(ulong Stamp, uint ScaleX, uint ScaleY, uint ScaleZ);

    /// <summary>Everything a shape is made from: when any of it changes, the shape is made again.</summary>
    private struct Inputs
    {
        public Collider3D Collider;
        /// <summary>The collider's entity in its body's frame, scale and all.</summary>
        public Transform3D Place;
        /// <summary>The making of its mesh, for a convex or mesh collider: nought for none.</summary>
        public ulong Stamp;

        public static bool Same(in Inputs left, in Inputs right)
        {
            ref readonly var a = ref left.Collider;
            ref readonly var b = ref right.Collider;
            ref readonly var placeA = ref left.Place;
            ref readonly var placeB = ref right.Place;
            return left.Stamp == right.Stamp && placeA.Position == placeB.Position && placeA.Rotation == placeB.Rotation && placeA.Scale == placeB.Scale
                && a.Shape == b.Shape && a.Extents == b.Extents && a.Radius == b.Radius && a.Height == b.Height && a.Mesh == b.Mesh
                && a.Offset == b.Offset && a.Rotation == b.Rotation && a.Friction == b.Friction && a.Bounce == b.Bounce && a.Density == b.Density
                && a.Sensor == b.Sensor && a.CollisionLayer == b.CollisionLayer && a.CollisionMask == b.CollisionMask;
        }
    }

    private struct ShapeLink
    {
        public EntityId Entity;
        public Shape Shape;
        public Body Body;
        /// <summary>The collision object whose body it is on: the entity itself, or the body it hangs from.</summary>
        public EntityId Owner;
        public Inputs MadeFrom;
        /// <summary>The hull or mesh it holds a count on.</summary>
        public MeshKey Key;
        public bool HasKey;
    }

    private struct JointLink
    {
        public EntityId Entity;
        public Joint Joint;
        public Joint3D Held;
        public Body Connected, Own;
        public uint Seen;
    }

    private struct Made<T>
    {
        public T Held;
        public int Users;
    }

    /// <summary>Two entities, the lower first.</summary>
    private readonly record struct EntityPair(EntityId First, EntityId Second)
    {
        public static EntityPair Of(EntityId one, EntityId other) => one.Value < other.Value ? new(one, other) : new(other, one);

        public bool Has(EntityId entity) => First == entity || Second == entity;
    }

    private BodyLink[] _bodies = new BodyLink[FirstRoom];
    private ShapeLink[] _shapes = new ShapeLink[FirstRoom];
    private JointLink[] _joints = new JointLink[FirstRoom];
    private uint[] _bodySeen = new uint[FirstRoom];
    private uint[] _shapeSeen = new uint[FirstRoom];
    private uint _mark;
    /// <summary>The links of a longer chain, while a shape is worked out.</summary>
    private Transform3D[] _longChain = [];
    private readonly List<int> _moving = [];
    private readonly List<(Shape Shape, EntityId Entity)> _departed = [];
    /// <summary>The entity each shape was made for, by the shape's slot: a hit is turned back into its collider without
    /// asking the physics.</summary>
    private (Shape Shape, EntityId Entity)[] _shapeOwners = new (Shape, EntityId)[FirstRoom];
    private readonly List<Contact3D> _begunStep = [], _endedStep = [], _begunFrame = [], _endedFrame = [];
    private readonly Dictionary<EntityPair, int> _exceptions = [];
    private readonly List<EntityPair> _goneExceptions = [];
    private readonly Dictionary<MeshKey, Made<Hull>> _hulls = [];
    private readonly Dictionary<MeshKey, Made<Mesh>> _meshes = [];
    private Shape[] _listed = new Shape[FirstShapeRoom];
    private Vector3[] _corners = [];
    private Body _anchor;
    private bool _anyJoints;

    private Ecs.World _entities = null!;
    private EntityTree _tree = null!;
    private Transforms3D _transforms = null!;
    private CollisionMeshes3D _collisionMeshes = null!;
    private ushort _transformId, _rigidId, _characterId, _areaId, _colliderId, _rayId;

    /// <summary>The physics itself: bodies, joints and queries by their own handles.</summary>
    public PhysicsWorld Physics { get; private set; } = null!;

    /// <summary>What the world steps with: its project's <see cref="PhysicsSettings3D"/> until the game sets others, which hold
    /// from the next step on. Of them all, the gravity alone is not set here, but by <see cref="Gravity"/>.
    /// <code>
    /// physics.Settings = physics.Settings with { Substeps = 8 };
    /// </code></summary>
    public Settings Settings
    {
        get => Physics.Settings;
        set => Physics.Settings = value;
    }

    /// <summary>What a body loses of its speed and its spin a second, when its own damp is below nought.</summary>
    public float DefaultLinearDamp { get; set; } = DefaultLinearDampValue;
    public float DefaultAngularDamp { get; set; } = DefaultAngularDampValue;

    /// <summary>Which way and how hard things fall, in metres a second each second.</summary>
    [ScriptApi, GraphNode("Gravity in 3D", "Physics", Icon = "arrowDown", Words = "fall weight")]
    public Vector3 Gravity
    {
        get => Physics.Gravity;
        set => Physics.Gravity = value;
    }

    protected override void Initialize()
    {
        Physics = new PhysicsWorld(new PhysicsSettings3D().ToWorld()) { Gravity = new Vector3(0, -DefaultGravity, 0) };
        _entities = World.Entities;
        _tree = World.Tree;
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _collisionMeshes = World.ModuleOrAdd<CollisionMeshes3D>();
        _transformId = _entities.Id<Transform3D>();
        _rigidId = _entities.Id<RigidBody3D>();
        _characterId = _entities.Id<CharacterBody3D>();
        _areaId = _entities.Id<Area3D>();
        _colliderId = _entities.Id<Collider3D>();
        _rayId = _entities.Id<RayCast3D>();
    }

    public override void Dispose()
    {
        Physics.Dispose();
        foreach (var made in _hulls.Values) made.Held.Dispose();
        foreach (var made in _meshes.Values) made.Held.Dispose();
        _hulls.Clear();
        _meshes.Clear();
        base.Dispose();
    }

    /// <summary>How many bodies there are, and how many of them are awake.</summary>
    public int BodyCount => Physics.BodyCount;
    public int AwakeCount => Physics.AwakeCount;

    /// <summary>What began and stopped touching this frame: every step's since the frame began.</summary>
    public ReadOnlySpan<Contact3D> ContactsBegun => CollectionsMarshal.AsSpan(_begunFrame);
    public ReadOnlySpan<Contact3D> ContactsEnded => CollectionsMarshal.AsSpan(_endedFrame);

    /// <summary>What began and stopped touching in the last fixed step alone: what a fixed system reads.</summary>
    public ReadOnlySpan<Contact3D> StepContactsBegun => CollectionsMarshal.AsSpan(_begunStep);
    public ReadOnlySpan<Contact3D> StepContactsEnded => CollectionsMarshal.AsSpan(_endedStep);

    // ---- Keeping step -------------------------------------------------------------------------------

    internal void BeginFrame()
    {
        _begunFrame.Clear();
        _endedFrame.Clear();
    }

    /// <summary>Makes, moves and lets go of bodies, shapes and joints to match the entities: before each fixed step,
    /// and at once when something asks for a body it has not made yet.</summary>
    public void Sync()
    {
        if (++_mark == 0) _mark = 1;
        _moving.Clear();
        SyncRigid();
        SyncOwnBodies<CharacterBody3D>(Role.Character, "CharacterBody3D", followsParent: false, moves: false);
        SyncOwnBodies<Area3D>(Role.Area, "Area3D", followsParent: true, moves: true);
        SyncColliders();
        Sweep();
        SyncJoints();
    }

    /// <summary>A fixed step: the entities into the bodies, the bodies on by <paramref name="seconds"/>, where they went
    /// back into the entities, what touched sent, the areas told and the rays cast.</summary>
    internal void Step(float seconds)
    {
        Sync();
        Physics.Step(seconds);
        AfterStep();
        CarryAfterStep();
        UpdateAreas();
        UpdateRayCasts();
    }

    private void SyncRigid()
    {
        foreach (var chunk in _entities.Query<Transform3D, RigidBody3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var rigids = chunk.Column<RigidBody3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < rigids.Length; row++)
            {
                var entity = entities[row];
                var index = (int)entity.Index;
                Reserve(index);
                ref var link = ref _bodies[index];
                ref readonly var rigid = ref rigids[row];
                if (link.Entity == entity && link.Role == Role.Rigid && link.Rigid.Kind == rigid.Kind) Update(ref link, places[row], rigid, followsParent: false);
                else
                {
                    if (!TryPlace(entity, places[row], out var at)) continue;
                    Make(ref link, entity, places[row], at, rigid, Role.Rigid);
                }
                _bodySeen[index] = _mark;
                if (rigid.Kind != BodyKind3D.Static) _moving.Add(index);
            }
        }
    }

    /// <summary>A character or an area: a kinematic body that goes where its transform goes. One with a
    /// <see cref="RigidBody3D"/> as well is a rigid body, and this is passed over.</summary>
    private void SyncOwnBodies<TComponent>(Role role, string name, bool followsParent, bool moves) where TComponent : unmanaged
    {
        var kinematic = new RigidBody3D { Kind = BodyKind3D.Kinematic };
        foreach (var chunk in _entities.Query<Transform3D, TComponent>())
        {
            var entities = chunk.Entities;
            if (entities.Length == 0) continue;
            if (_entities.Has<RigidBody3D>(entities[0]))
            {
                foreach (var entity in entities)
                    if (WarnsFirst(entity, out var thing)) Log.Warning($"{thing} has a {name} and a RigidBody3D: it is a rigid body, and the {name} does nothing", thing);
                continue;
            }
            var places = chunk.Column<Transform3D>(0);
            for (var row = 0; row < entities.Length; row++)
            {
                var entity = entities[row];
                var index = (int)entity.Index;
                Reserve(index);
                ref var link = ref _bodies[index];
                if (link.Entity == entity && link.Role == role) Update(ref link, places[row], kinematic, followsParent);
                else
                {
                    if (!TryPlace(entity, places[row], out var at)) continue;
                    Make(ref link, entity, places[row], at, kinematic, role);
                }
                _bodySeen[index] = _mark;
                if (moves) _moving.Add(index);
            }
        }
    }

    /// <summary>What changed in the entity written into its body: a move, a velocity, a damping.</summary>
    private void Update(ref BodyLink link, in Transform3D place, in RigidBody3D rigid, bool followsParent)
    {
        var parent = _tree.ParentOf(link.Entity);
        if (Moved(link.Transform, place) || link.Parent != parent || ((rigid.Kind == BodyKind3D.Static || followsParent) && !parent.IsNone))
        {
            if (TryPlace(link.Entity, place, out var at))
            {
                if (at.Position != link.Placed.Position || at.Rotation != link.Placed.Rotation) Physics.SetTransform(link.Body, at.Position, at.Rotation);
                link.Placed = at;
            }
            link.Transform = place;
            link.Parent = parent;
        }
        ref readonly var was = ref link.Rigid;
        if (rigid.LinearVelocity != was.LinearVelocity || rigid.AngularVelocity != was.AngularVelocity)
        {
            Physics.SetLinearVelocity(link.Body, rigid.LinearVelocity);
            Physics.SetAngularVelocity(link.Body, rigid.LockRotation ? Vector3.Zero : rigid.AngularVelocity);
            Physics.Wake(link.Body);
        }
        var linear = LinearDampOf(rigid);
        var angular = AngularDampOf(rigid);
        if (linear != link.LinearDamp || angular != link.AngularDamp)
        {
            Physics.SetDamping(link.Body, linear, angular);
            (link.LinearDamp, link.AngularDamp) = (linear, angular);
        }
        if (rigid.GravityScale != was.GravityScale) Physics.SetGravityScale(link.Body, rigid.GravityScale);
        if (rigid.CanSleep != was.CanSleep) Physics.SetAllowSleep(link.Body, rigid.CanSleep);
        if (rigid.LockRotation != was.LockRotation) Physics.SetLockRotation(link.Body, rigid.LockRotation);
        link.Rigid = rigid;
    }

    private float LinearDampOf(in RigidBody3D rigid) => rigid.LinearDamp >= 0 ? rigid.LinearDamp : DefaultLinearDamp;

    private float AngularDampOf(in RigidBody3D rigid) => rigid.AngularDamp >= 0 ? rigid.AngularDamp : DefaultAngularDamp;

    private void Make(ref BodyLink link, EntityId entity, in Transform3D place, Placed at, in RigidBody3D rigid, Role role)
    {
        if (!link.Entity.IsNone) Destroy(link.Body);
        var definition = BodyDef.Of((BodyType)rigid.Kind, at.Position);
        definition.Rotation = at.Rotation;
        definition.LinearVelocity = rigid.LinearVelocity;
        definition.AngularVelocity = rigid.AngularVelocity;
        definition.LinearDamping = LinearDampOf(rigid);
        definition.AngularDamping = AngularDampOf(rigid);
        definition.GravityScale = rigid.GravityScale;
        definition.LockRotation = rigid.LockRotation;
        definition.AllowSleep = rigid.CanSleep;
        definition.UserData = entity.Value;
        var body = Physics.CreateBody(definition);
        link = new BodyLink
        {
            Entity = entity, Body = body, Role = role, Rigid = rigid, LinearDamp = definition.LinearDamping, AngularDamp = definition.AngularDamping,
            Transform = place, Parent = _tree.ParentOf(entity), Placed = at,
        };
        if (_exceptions.Count == 0) return;
        foreach (var pair in _exceptions.Keys)
        {
            if (!pair.Has(entity)) continue;
            var theirs = BodyOfObject(pair.First == entity ? pair.Second : pair.First);
            if (!theirs.IsNone) Physics.AddException(body, theirs);
        }
    }

    /// <summary>The shapes on a body, into a list kept for it: good until the next call.</summary>
    private Span<Shape> ShapesOnBody(Body body)
    {
        while (true)
        {
            var listed = Physics.ShapesOf(body, _listed);
            if (listed.Length < _listed.Length) return listed;
            _listed = new Shape[_listed.Length * 2];
        }
    }

    private void Destroy(Body body)
    {
        foreach (var shape in ShapesOnBody(body))
        {
            if (!Physics.TryGet(shape, out var definition, out _, out _)) continue;
            var entity = new EntityId(definition.UserData);
            _departed.Add((shape, entity));
            var index = entity.Index;
            if (index < (uint)_shapes.Length && _shapes[index].Shape == shape) Release(ref _shapes[index]);
        }
        Physics.DestroyBody(body);
    }

    /// <summary>Each <see cref="Joint3D"/> a joint between its body and the one it names, made again when either
    /// changed - a body made anew takes its joints with it - and taken away with its component.</summary>
    private void SyncJoints()
    {
        var any = false;
        foreach (var chunk in _entities.Query<Joint3D>())
        {
            var held = chunk.Column<Joint3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < held.Length; row++)
            {
                any = true;
                var entity = entities[row];
                var index = (int)entity.Index;
                Reserve(index);
                ref var link = ref _joints[index];
                ref readonly var joint = ref held[row];
                if (link.Entity != entity)
                {
                    if (!link.Entity.IsNone) Physics.DestroyJoint(link.Joint);
                    link = new JointLink { Entity = entity };
                }
                link.Seen = _mark;
                var own = BodyOf(entity);
                var connected = joint.Connected.IsNone ? Anchor() : BodyOf(joint.Connected);
                var wanted = !own.IsNone && !connected.IsNone && own != connected;
                if (wanted && !link.Joint.IsNone && link.Connected == connected && link.Own == own && Same(link.Held, joint)) continue;
                if (!link.Joint.IsNone) Physics.DestroyJoint(link.Joint);
                link = new JointLink { Entity = entity, Held = joint, Seen = _mark };
                if (!wanted) continue;
                var definition = JointDef.Of(connected, own);
                definition.FrameA = new PhysicsTransform(joint.ConnectedPosition, Quaternion.Normalize(joint.ConnectedRotation));
                definition.FrameB = new PhysicsTransform(joint.Position, Quaternion.Normalize(joint.Rotation));
                definition.Kind = (JointKind)joint.Kind;
                definition.LimitSwing = joint.LimitSwing;
                definition.Swing = joint.Swing;
                definition.LimitTwist = joint.LimitTwist;
                definition.Twist = new Fluxion.Physics3D.Range(joint.TwistLower, joint.TwistUpper);
                definition.Collide = joint.CollideConnected;
                try
                {
                    link.Joint = Physics.CreateJoint(definition);
                }
                catch (PhysicsException failed) when (failed.Status is PhysicsStatus.NoSuchBody or PhysicsStatus.SameBody)
                {
                    continue;
                }
                (link.Connected, link.Own) = (connected, own);
            }
        }
        if (!any && !_anyJoints) return;
        _anyJoints = any;
        for (var index = 0; index < _joints.Length; index++)
        {
            ref var link = ref _joints[index];
            if (link.Entity.IsNone || link.Seen == _mark) continue;
            if (!link.Joint.IsNone) Physics.DestroyJoint(link.Joint);
            link = default;
        }
    }

    private static bool Same(in Joint3D a, in Joint3D b) =>
        a.Connected == b.Connected && a.Kind == b.Kind && a.Position == b.Position && a.Rotation == b.Rotation && a.ConnectedPosition == b.ConnectedPosition
        && a.ConnectedRotation == b.ConnectedRotation && a.LimitSwing == b.LimitSwing && a.Swing == b.Swing && a.LimitTwist == b.LimitTwist
        && a.TwistLower == b.TwistLower && a.TwistUpper == b.TwistUpper && a.CollideConnected == b.CollideConnected;

    /// <summary>What a joint with no connected body holds to: a static body at the world's origin.</summary>
    private Body Anchor()
    {
        if (_anchor.IsNone || !Physics.TryGet(_anchor, out _)) _anchor = Physics.CreateBody(BodyDef.Of(BodyType.Static, Vector3.Zero));
        return _anchor;
    }

    private static bool Moved(in Transform3D was, in Transform3D now) =>
        was.Position != now.Position || was.Rotation != now.Rotation || was.Scale != now.Scale
        || was.InheritRotation != now.InheritRotation || was.InheritScale != now.InheritScale;

    /// <summary>Where an entity is in the world as its transforms stand.</summary>
    private bool TryPlace(EntityId entity, in Transform3D place, out Placed at)
    {
        at = default;
        if (!_transforms.TryResolve(entity, place, 1, out var placed)) return false;
        at = Placed.Of(placed);
        return at.IsFinite;
    }

    /// <summary>Where the moving bodies went, written back into their transforms and velocities, and what touched.</summary>
    private void AfterStep()
    {
        foreach (var index in _moving)
        {
            ref var link = ref _bodies[index];
            if (!Physics.TryGet(link.Body, out var state)) continue;
            var at = state.Transform;
            // What lies still under no parent has it written already.
            if (link.Parent.IsNone && at.Position == link.Transform.Position && at.Rotation == link.Transform.Rotation
                && state.LinearVelocity == link.Rigid.LinearVelocity && state.AngularVelocity == link.Rigid.AngularVelocity) continue;
            ref var place = ref _entities.Find<Transform3D>(link.Entity, _transformId);
            if (Unsafe.IsNullRef(ref place)) continue;
            if (!TryLocal(link.Entity, ref place, at.Position, at.Rotation)) continue;
            link.Transform = place;
            link.Placed = link.Placed with { Position = at.Position, Rotation = at.Rotation };
            if (link.Role != Role.Rigid) continue;
            ref var written = ref _entities.Find<RigidBody3D>(link.Entity, _rigidId);
            if (Unsafe.IsNullRef(ref written)) continue;
            written.LinearVelocity = state.LinearVelocity;
            written.AngularVelocity = state.AngularVelocity;
            link.Rigid = written;
        }
        Hear();
    }

    /// <summary>A body's place and turn into its entity's transform, in its parent's space; false when there is no
    /// parent's place to be in.</summary>
    private bool TryLocal(EntityId entity, ref Transform3D place, Vector3 position, Quaternion rotation)
    {
        var above = _tree.ParentOf(entity);
        if (above.IsNone)
        {
            place.Position = position;
            place.Rotation = rotation;
            return true;
        }
        if (!_transforms.TryParentTransform(entity, out var parent)) return false;
        place = Transform3D.Within(parent, place, position, rotation);
        return true;
    }

    private void Reserve(int index)
    {
        if (index < _bodies.Length) return;
        var room = Math.Max(index + 1, _bodies.Length * 2);
        Array.Resize(ref _bodies, room);
        Array.Resize(ref _shapes, room);
        Array.Resize(ref _joints, room);
        Array.Resize(ref _bodySeen, room);
        Array.Resize(ref _shapeSeen, room);
    }
}
