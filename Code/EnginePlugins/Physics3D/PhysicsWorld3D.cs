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
    private const int FirstShapeRoom = 16;

    /// <summary>What made a body.</summary>
    private enum Role : byte { None, Rigid, Character, Area, Static }

    /// <summary>Where an entity is in the world, and how big.</summary>
    private record struct Placed(Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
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
    private readonly record struct MeshKey(AssetId Mesh, ulong Stamp, uint ScaleX, uint ScaleY, uint ScaleZ);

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
    private readonly List<int> _moving = [];
    private readonly List<(Shape Shape, EntityId Entity)> _departed = [];
    /// <summary>The entity each shape was made for, by the shape's slot: a hit is turned back into its collider without
    /// asking the physics.</summary>
    private (Shape Shape, EntityId Entity)[] _shapeOwners = new (Shape, EntityId)[FirstRoom];
    private readonly List<Contact3D> _begunStep = [], _endedStep = [], _begunFrame = [], _endedFrame = [];
    private readonly HashSet<EntityId> _warned = [];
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

    /// <summary>The settings the world was made with: the engine's filter and mixing rules.</summary>
    public Settings Settings { get; private set; }

    /// <summary>What a body loses of its speed and its spin a second, when its own damp is below nought.</summary>
    public float DefaultLinearDamp { get; set; } = DefaultLinearDampValue;
    public float DefaultAngularDamp { get; set; } = DefaultAngularDampValue;

    /// <summary>Which way and how hard things fall, in metres a second each second.</summary>
    [ScriptApi]
    public Vector3 Gravity
    {
        get => Physics.Gravity;
        set => Physics.Gravity = value;
    }

    /// <summary>The physics' settings with the engine's rules, whatever a game passed: either side's filter lets a
    /// pair meet, the slipperier surface wins, and bounces add up - the same rules as in 2D.</summary>
    public static Settings WithEngineRules(Settings settings)
    {
        settings.FilterRule = FilterRule.Either;
        settings.FrictionMix = Mix.Minimum;
        settings.RestitutionMix = Mix.SumClamped;
        return settings;
    }

    protected override void Initialize()
    {
        Settings = WithEngineRules(Settings.Default with { Gravity = new Vector3(0, -DefaultGravity, 0) });
        Physics = new PhysicsWorld(Settings);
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
                    if (_warned.Add(entity)) Log.Warning($"{entity} has a {name} and a RigidBody3D: it is a rigid body, and the {name} does nothing");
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

    private void SyncColliders()
    {
        foreach (var chunk in _entities.Query<Transform3D, Collider3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var colliders = chunk.Column<Collider3D>(1);
            var entities = chunk.Entities;
            if (entities.Length == 0) continue;
            // One archetype: every row is a body of its own, or none is.
            var ownBody = Owns(entities[0]);
            for (var row = 0; row < colliders.Length; row++)
            {
                var entity = entities[row];
                var owner = ownBody || _tree.ParentOf(entity).IsNone ? entity : OwnerOf(entity);
                if (owner.IsNone) continue;
                Reserve((int)entity.Index);
                Reserve((int)owner.Index);
                if (!ownBody && owner == entity) SyncStatic(entity, places[row]);
                ref readonly var bodyLink = ref _bodies[owner.Index];
                if (bodyLink.Entity != owner || _bodySeen[owner.Index] != _mark) continue;
                if (!TryInputs(entity, places[row], colliders[row], owner, out var inputs)) continue;
                ref var link = ref _shapes[entity.Index];
                if (link.Entity != entity || link.Body != bodyLink.Body || !Inputs.Same(link.MadeFrom, inputs)) Reshape(ref link, entity, owner, bodyLink.Body, inputs);
                _shapeSeen[entity.Index] = _mark;
            }
        }
    }

    /// <summary>A collider with no body to be part of is a static body of its own, which goes wherever its transform
    /// does.</summary>
    private void SyncStatic(EntityId entity, in Transform3D place)
    {
        ref var link = ref _bodies[entity.Index];
        if (link.Entity == entity && link.Role == Role.Static)
        {
            var parent = _tree.ParentOf(entity);
            if (Moved(link.Transform, place) || !parent.IsNone || link.Parent != parent)
            {
                if (!TryPlace(entity, place, out var at)) return;
                if (at.Position != link.Placed.Position || at.Rotation != link.Placed.Rotation) Physics.SetTransform(link.Body, at.Position, at.Rotation);
                link.Placed = at;
                link.Transform = place;
                link.Parent = parent;
            }
        }
        else
        {
            if (!TryPlace(entity, place, out var at)) return;
            Make(ref link, entity, place, at, new RigidBody3D { Kind = BodyKind3D.Static }, Role.Static);
        }
        _bodySeen[entity.Index] = _mark;
    }

    /// <summary>Whether an entity is an area: one that is a rigid body as well is a body.</summary>
    public bool IsArea(EntityId entity) => _entities.Has<Area3D>(entity) && !_entities.Has<RigidBody3D>(entity);

    /// <summary>Whether an entity is a collision object of its own.</summary>
    private bool Owns(EntityId entity) => _entities.Has<RigidBody3D>(entity) || _entities.Has<CharacterBody3D>(entity) || _entities.Has<Area3D>(entity);

    /// <summary>The collision object a collider belongs to: the body or area that owns its shape - its own entity, or
    /// the nearest above it that is one - else its own entity, a static body of its own; none for neither.</summary>
    public EntityId ObjectOf(EntityId entity)
    {
        if (!_entities.Has<Transform3D>(entity)) return EntityId.None;
        if (!_entities.Has<Collider3D>(entity)) return Owns(entity) ? entity : EntityId.None;
        return OwnerOf(entity);
    }

    private EntityId OwnerOf(EntityId entity)
    {
        if (Owns(entity)) return entity;
        var above = _tree.ParentOf(entity);
        for (var depth = 0; !above.IsNone; depth++)
        {
            if (depth == Transform3D.MaxDepth) return EntityId.None;
            if (!_entities.Has<Transform3D>(above)) return _entities.IsAlive(above) ? entity : EntityId.None;
            if (Owns(above)) return above;
            above = _tree.ParentOf(above);
        }
        return entity;
    }

    /// <summary>What a shape is made from: the collider, the links from its body down to it composed, and its mesh's
    /// making.</summary>
    [SkipLocalsInit] // Only the links written are read.
    private bool TryInputs(EntityId entity, in Transform3D place, in Collider3D collider, EntityId owner, out Inputs inputs)
    {
        inputs = default;
        ref var ownerLocal = ref _entities.Find<Transform3D>(owner, _transformId);
        if (Unsafe.IsNullRef(ref ownerLocal) || !TryPlace(owner, ownerLocal, out var ownerPlaced)) return false;
        var frame = new Transform3D { Scale = ownerPlaced.Scale };
        if (owner != entity)
        {
            // The links between the body's entity and the collider's, composed from the body down: the same numbers
            // every time the body moves.
            Span<Transform3D> chain = stackalloc Transform3D[Transform3D.MaxDepth];
            var depth = 0;
            var at = entity;
            var link = place;
            while (true)
            {
                if (depth == chain.Length) return false;
                chain[depth++] = link;
                var above = _tree.ParentOf(at);
                if (above == owner) break;
                ref var aboveLocal = ref _entities.Find<Transform3D>(above, _transformId);
                if (Unsafe.IsNullRef(ref aboveLocal)) return false;
                link = aboveLocal;
                at = above;
            }
            while (depth > 0) frame = Transform3D.Compose(frame, chain[--depth]);
        }
        var shaped = collider;
        if (IsArea(owner)) shaped.Sensor = true;
        var stamp = 0UL;
        if (collider.Shape is ColliderShape3D.Convex or ColliderShape3D.Mesh && _collisionMeshes.TryGet(collider.Mesh, out var mesh)) stamp = mesh.Stamp;
        inputs = new Inputs { Collider = shaped, Place = frame, Stamp = stamp };
        return true;
    }

    private void Reshape(ref ShapeLink link, EntityId entity, EntityId owner, Body body, in Inputs inputs)
    {
        if (!link.Entity.IsNone) Take(ref link);
        link = new ShapeLink { Entity = entity, Owner = owner, Body = body, MadeFrom = inputs };
        if (!TryShape(ref link, inputs, entity, out var definition))
        {
            if (_warned.Add(entity))
                Log.Warning($"the collider on {entity} makes no shape: it has no size, no mesh to be made from, or a number in it is not finite");
            return;
        }
        try
        {
            link.Shape = Physics.AddShape(body, definition);
            var slot = (int)link.Shape.Index;
            if (slot >= _shapeOwners.Length) Array.Resize(ref _shapeOwners, Math.Max(slot + 1, _shapeOwners.Length * 2));
            _shapeOwners[slot] = (link.Shape, entity);
        }
        catch (PhysicsException failed) when (failed.Status == PhysicsStatus.MeshOnMovingBody)
        {
            if (_warned.Add(entity))
                Log.Warning($"the mesh collider on {entity} is on a body that moves: a mesh has no inside, so only what never moves can be one - use convex");
            Release(ref link);
        }
    }

    private bool TryShape(ref ShapeLink link, in Inputs inputs, EntityId entity, out ShapeDef definition)
    {
        definition = default;
        ref readonly var collider = ref inputs.Collider;
        ref readonly var place = ref inputs.Place;
        Geometry geometry;
        if (collider.Shape is ColliderShape3D.Convex or ColliderShape3D.Mesh)
        {
            if (inputs.Stamp == 0) return false;
            var key = new MeshKey(collider.Mesh, inputs.Stamp, BitConverter.SingleToUInt32Bits(place.Scale.X),
                                  BitConverter.SingleToUInt32Bits(place.Scale.Y), BitConverter.SingleToUInt32Bits(place.Scale.Z));
            if (!(collider.Shape == ColliderShape3D.Convex ? TryHull(key, place.Scale, out geometry) : TryMesh(key, place.Scale, out geometry))) return false;
            link.Key = key;
            link.HasKey = true;
        }
        else if (!TryGeometry(collider, place.Scale, out geometry)) return false;
        // The collider's offset turned and scaled with its entity, from where the entity is on the body.
        var position = place.Position + Vector3.Transform(collider.Offset * place.Scale, place.Rotation);
        var rotation = Quaternion.Normalize(Quaternion.Concatenate(collider.Rotation, place.Rotation));
        if (!float.IsFinite(position.X + position.Y + position.Z) || !float.IsFinite(rotation.X + rotation.Y + rotation.Z + rotation.W)) return false;
        definition = ShapeDef.Of(geometry);
        definition.Offset = new PhysicsTransform(position, rotation);
        definition.Material = new Material { Friction = collider.Friction, Restitution = collider.Bounce, Density = collider.Density };
        definition.Filter = new Filter { Layer = collider.CollisionLayer, Mask = collider.CollisionMask };
        definition.Sensor = collider.Sensor;
        definition.UserData = entity.Value;
        return true;
    }

    /// <summary>A box, a sphere, a capsule or a cylinder, as <paramref name="collider"/> says, scaled.</summary>
    private static bool TryGeometry(in Collider3D collider, Vector3 scale, out Geometry geometry)
    {
        geometry = default;
        var size = Vector3.Abs(scale);
        var across = MathF.Max(size.X, size.Z);
        switch (collider.Shape)
        {
            case ColliderShape3D.Box:
            {
                var half = Vector3.Abs(collider.Extents * size);
                if (!(half.X > LeastSize && half.Y > LeastSize && half.Z > LeastSize)) return false;
                geometry = Geometry.Box(half);
                return true;
            }
            case ColliderShape3D.Sphere:
            {
                var radius = MathF.Abs(collider.Radius) * MathF.Max(across, size.Y);
                if (!(radius > LeastSize) || !float.IsFinite(radius)) return false;
                geometry = Geometry.Sphere(radius);
                return true;
            }
            case ColliderShape3D.Capsule:
            {
                var radius = MathF.Abs(collider.Radius) * across;
                var halfHeight = MathF.Abs(collider.Height) * size.Y / 2 - radius;
                if (!(radius > LeastSize) || !float.IsFinite(radius)) return false;
                geometry = halfHeight > LeastSize && float.IsFinite(halfHeight) ? Geometry.Capsule(halfHeight, radius) : Geometry.Sphere(radius);
                return true;
            }
            case ColliderShape3D.Cylinder:
            {
                var radius = MathF.Abs(collider.Radius) * across;
                var halfHeight = MathF.Abs(collider.Height) * size.Y / 2;
                if (!(radius > LeastSize && halfHeight > LeastSize) || !float.IsFinite(radius + halfHeight)) return false;
                geometry = Geometry.Cylinder(halfHeight, radius);
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>The corners of a held mesh, scaled, into a list kept for it: good until the next call.</summary>
    private ReadOnlySpan<Vector3> CornersOf(in CollisionMeshes3D.Held mesh, Vector3 scale)
    {
        if (_corners.Length < mesh.Vertices.Length) _corners = new Vector3[mesh.Vertices.Length];
        var corners = _corners.AsSpan(0, mesh.Vertices.Length);
        for (var index = 0; index < corners.Length; index++) corners[index] = mesh.Vertices[index] * scale;
        return corners;
    }

    private bool TryHull(MeshKey key, Vector3 scale, out Geometry geometry)
    {
        geometry = default;
        ref var made = ref CollectionsMarshal.GetValueRefOrNullRef(_hulls, key);
        if (!Unsafe.IsNullRef(ref made))
        {
            made.Users++;
            geometry = Geometry.Of(made.Held);
            return true;
        }
        if (!_collisionMeshes.TryGet(key.Mesh, out var mesh) || mesh.Vertices.Length == 0) return false;
        Hull hull;
        try
        {
            hull = new Hull(CornersOf(mesh, scale));
        }
        catch (PhysicsException failed) when (failed.Status == PhysicsStatus.FlatHull)
        {
            Log.Warning($"the mesh of a convex collider, {key.Mesh}, is flat: no solid round it");
            return false;
        }
        _hulls[key] = new Made<Hull> { Held = hull, Users = 1 };
        geometry = Geometry.Of(hull);
        return true;
    }

    private bool TryMesh(MeshKey key, Vector3 scale, out Geometry geometry)
    {
        geometry = default;
        ref var made = ref CollectionsMarshal.GetValueRefOrNullRef(_meshes, key);
        if (!Unsafe.IsNullRef(ref made))
        {
            made.Users++;
            geometry = Geometry.Of(made.Held);
            return true;
        }
        if (!_collisionMeshes.TryGet(key.Mesh, out var held) || held.Vertices.Length == 0) return false;
        Mesh mesh;
        try
        {
            mesh = new Mesh(CornersOf(held, scale), held.Indices);
        }
        catch (PhysicsException failed) when (failed.Status == PhysicsStatus.BadMesh)
        {
            return false;
        }
        _meshes[key] = new Made<Mesh> { Held = mesh, Users = 1 };
        geometry = Geometry.Of(mesh);
        return true;
    }

    /// <summary>A shape's count on its hull or mesh given back, and the hull or mesh let go of with the last.</summary>
    private void Release(ref ShapeLink link)
    {
        if (!link.HasKey) return;
        link.HasKey = false;
        if (link.MadeFrom.Collider.Shape == ColliderShape3D.Convex) Release(_hulls, link.Key);
        else Release(_meshes, link.Key);
    }

    private static void Release<T>(Dictionary<MeshKey, Made<T>> made, MeshKey key) where T : IDisposable
    {
        ref var held = ref CollectionsMarshal.GetValueRefOrNullRef(made, key);
        if (Unsafe.IsNullRef(ref held) || --held.Users > 0) return;
        held.Held.Dispose();
        made.Remove(key);
    }

    /// <summary>A shape let go of, kept a step so the contacts it ends still name its entity.</summary>
    private void Take(ref ShapeLink link)
    {
        if (!link.Shape.IsNone && Physics.TryGet(link.Shape, out _, out _, out _))
        {
            _departed.Add((link.Shape, link.Entity));
            Physics.RemoveShape(link.Shape);
        }
        Release(ref link);
    }

    /// <summary>What was not seen this time is gone: its shape, then its body.</summary>
    private void Sweep()
    {
        if (_exceptions.Count > 0)
        {
            foreach (var pair in _exceptions.Keys)
                if (!_entities.IsAlive(pair.First) || !_entities.IsAlive(pair.Second)) _goneExceptions.Add(pair);
            foreach (var pair in _goneExceptions) _exceptions.Remove(pair);
            _goneExceptions.Clear();
        }
        for (var index = 0; index < _shapeSeen.Length; index++)
        {
            ref var seen = ref _shapeSeen[index];
            if (seen == 0 || seen == _mark) continue;
            Take(ref _shapes[index]);
            _shapes[index] = default;
            seen = 0;
        }
        for (var index = 0; index < _bodySeen.Length; index++)
        {
            ref var seen = ref _bodySeen[index];
            if (seen == 0 || seen == _mark) continue;
            Destroy(_bodies[index].Body);
            _bodies[index] = default;
            seen = 0;
        }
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
        at = new Placed(placed.Position, Quaternion.Normalize(placed.Rotation), placed.Scale);
        return at.IsFinite;
    }

    /// <summary>Where the moving bodies went, written back into their transforms and velocities, and what touched.</summary>
    private void AfterStep()
    {
        foreach (var index in _moving)
        {
            ref var link = ref _bodies[index];
            if (!Physics.TryGet(link.Body, out var state)) continue;
            ref var place = ref _entities.Find<Transform3D>(link.Entity, _transformId);
            if (Unsafe.IsNullRef(ref place)) continue;
            var at = state.Transform;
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

    private void Hear()
    {
        _begunStep.Clear();
        _endedStep.Clear();
        Collect(Physics.BeginEvents, _begunStep);
        Collect(Physics.EndEvents, _endedStep);
        _begunFrame.AddRange(_begunStep);
        _endedFrame.AddRange(_endedStep);
        _departed.Clear();
        foreach (var contact in _begunStep) Tell(contact, began: true);
        foreach (var contact in _endedStep) Tell(contact, began: false);
    }

    private void Collect(ReadOnlySpan<ContactEvent> events, List<Contact3D> into)
    {
        foreach (ref readonly var happened in events)
        {
            var first = EntityOf(happened.ShapeA);
            var second = EntityOf(happened.ShapeB);
            if (!first.IsNone && !second.IsNone) into.Add(new Contact3D(first, second, happened.Sensor));
        }
    }

    /// <summary>A contact sent to the objects on both sides of it that are still alive.</summary>
    private void Tell(Contact3D contact, bool began)
    {
        var first = ObjectOf(contact.A) is { IsNone: false } owner ? owner : contact.A;
        var second = ObjectOf(contact.B) is { IsNone: false } other ? other : contact.B;
        var messages = World.Messages;
        if (_entities.IsAlive(first))
        {
            if (began) messages.Send(first, new Collider3D.ContactBegan(second, contact.A, contact.B, contact.Sensor));
            else messages.Send(first, new Collider3D.ContactEnded(second, contact.A, contact.B, contact.Sensor));
        }
        if (_entities.IsAlive(second))
        {
            if (began) messages.Send(second, new Collider3D.ContactBegan(first, contact.B, contact.A, contact.Sensor));
            else messages.Send(second, new Collider3D.ContactEnded(first, contact.B, contact.A, contact.Sensor));
        }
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

    // ---- Asking -------------------------------------------------------------------------------------

    /// <summary>The body an entity is, or is a shape of; none for neither.</summary>
    public Body BodyOf(EntityId entity)
    {
        var index = entity.Index;
        if (index < (uint)_bodies.Length && _bodies[index].Entity == entity) return _bodies[index].Body;
        if (index < (uint)_shapes.Length && _shapes[index].Entity == entity) return _shapes[index].Body;
        return default;
    }

    /// <summary>The body of an entity that is a collision object of its own.</summary>
    private Body BodyOfObject(EntityId entity)
    {
        var index = entity.Index;
        return index < (uint)_bodies.Length && _bodies[index].Entity == entity ? _bodies[index].Body : default;
    }

    /// <summary>The shape a collider is now, or none.</summary>
    public Shape ShapeOf(EntityId entity)
    {
        var index = entity.Index;
        return index < (uint)_shapes.Length && _shapes[index].Entity == entity ? _shapes[index].Shape : default;
    }

    /// <summary>The entity whose collider a shape is, or was until this step removed it.</summary>
    public EntityId EntityOf(Shape shape)
    {
        ref readonly var link = ref LinkOf(shape);
        return Unsafe.IsNullRef(in link) ? DepartedEntityOf(shape) : link.Entity;
    }

    /// <summary>The link of a shape still on its collider, or none: every shape the physics has is one, as each is let
    /// go of with its collider.</summary>
    private ref readonly ShapeLink LinkOf(Shape shape)
    {
        var slot = shape.Index;
        if (shape.IsNone || slot >= (uint)_shapeOwners.Length || _shapeOwners[slot].Shape != shape) return ref Unsafe.NullRef<ShapeLink>();
        var index = _shapeOwners[slot].Entity.Index;
        if (index >= (uint)_shapes.Length) return ref Unsafe.NullRef<ShapeLink>();
        ref readonly var link = ref _shapes[index];
        return ref link.Entity == _shapeOwners[slot].Entity && link.Shape == shape ? ref link : ref Unsafe.NullRef<ShapeLink>();
    }

    private EntityId DepartedEntityOf(Shape shape)
    {
        if (shape.IsNone) return EntityId.None;
        foreach (var (gone, entity) in _departed)
            if (gone == shape) return entity;
        return EntityId.None;
    }

    private RayHit3D HitOf(Shape shape, Vector3 point, Vector3 normal, float fraction)
    {
        ref readonly var link = ref LinkOf(shape);
        if (!Unsafe.IsNullRef(in link)) return new RayHit3D(link.Owner, link.Entity, point, normal, fraction);
        var collider = DepartedEntityOf(shape);
        var owner = collider.IsNone ? EntityId.None : ObjectOf(collider) is { IsNone: false } found ? found : collider;
        return new RayHit3D(owner, collider, point, normal, fraction);
    }

    /// <summary>The first collider from <paramref name="from"/> to <paramref name="to"/> that <paramref name="filter"/>
    /// lets through.</summary>
    public RayHit3D? CastRay(Vector3 from, Vector3 to, in QueryFilter filter) =>
        Physics.CastRay(from, to - from, out var hit, filter) ? HitOf(hit.Shape, hit.Point, hit.Normal, hit.Fraction) : null;

    /// <summary>The first collider from <paramref name="from"/> to <paramref name="to"/> on a layer of
    /// <paramref name="mask"/>, sensors too with <paramref name="sensors"/>. A script is given a hit of no collider
    /// for none.</summary>
    [ScriptApi]
    public RayHit3D? CastRay(Vector3 from, Vector3 to, uint mask = uint.MaxValue, bool sensors = false) =>
        CastRay(from, to, QueryFilter.Default with { Mask = mask, Sensors = sensors });

    /// <summary>The entity of the first collider from <paramref name="from"/> to <paramref name="to"/> on a layer of
    /// <paramref name="mask"/>, sensors left out; none for nothing.</summary>
    [ScriptApi]
    public Entity FirstCollider(Vector3 from, Vector3 to, uint mask) => World.EntityOf(CastRay(from, to, mask) is { } hit ? hit.Body : EntityId.None);

    /// <summary>A collider under <paramref name="point"/>, or none.</summary>
    [ScriptApi]
    public Entity ColliderAt(Vector3 point)
    {
        Span<Shape> found = stackalloc Shape[1];
        var under = Physics.OverlapPoint(point, found);
        return World.EntityOf(under.Length == 0 ? EntityId.None : EntityOf(under[0]));
    }

    /// <summary>Where <paramref name="shape"/>, at <paramref name="position"/> turned by <paramref name="rotation"/>
    /// and carried along <paramref name="motion"/>, first touches a collider on a layer of <paramref name="mask"/>,
    /// sensors too with <paramref name="sensors"/>; none for nothing, or a shape of no size.</summary>
    [ScriptApi]
    public RayHit3D? CastShape(Collider3D shape, Vector3 position, Quaternion rotation, Vector3 motion, uint mask = uint.MaxValue, bool sensors = false) =>
        CastShape(shape, position, rotation, motion, QueryFilter.Default with { Mask = mask, Sensors = sensors });

    /// <summary>The first collider <paramref name="shape"/> meets on its way that <paramref name="filter"/> lets through.</summary>
    public RayHit3D? CastShape(in Collider3D shape, Vector3 position, Quaternion rotation, Vector3 motion, in QueryFilter filter)
    {
        if (!TryQueryShape(shape, position, rotation, out var geometry, out var placed)) return null;
        return Physics.CastShape(geometry, placed, motion, out var hit, filter) ? HitOf(hit.Shape, hit.Point, hit.Normal, hit.Fraction) : null;
    }

    /// <summary>The colliders <paramref name="shape"/> overlaps there, as many as <paramref name="found"/> holds.</summary>
    public int OverlapShape(in Collider3D shape, Vector3 position, Quaternion rotation, Span<EntityId> found, in QueryFilter filter)
    {
        if (!TryQueryShape(shape, position, rotation, out var geometry, out var placed)) return 0;
        Span<Shape> shapes = stackalloc Shape[Math.Min(found.Length, 64)];
        var overlapped = Physics.OverlapShape(geometry, placed, shapes, filter);
        for (var index = 0; index < overlapped.Length; index++) found[index] = EntityOf(overlapped[index]);
        return overlapped.Length;
    }

    /// <summary>A collider <paramref name="shape"/> overlaps there, on a layer of <paramref name="mask"/>; none for
    /// none.</summary>
    [ScriptApi]
    public Entity FirstOverlap(Collider3D shape, Vector3 position, Quaternion rotation, uint mask = uint.MaxValue)
    {
        Span<EntityId> found = stackalloc EntityId[1];
        return World.EntityOf(OverlapShape(shape, position, rotation, found, QueryFilter.Default with { Mask = mask }) == 0 ? EntityId.None : found[0]);
    }

    /// <summary>A query's shape: a collider's, unscaled, where its offset puts it from <paramref name="position"/>.</summary>
    private static bool TryQueryShape(in Collider3D shape, Vector3 position, Quaternion rotation, out Geometry geometry, out PhysicsTransform placed)
    {
        placed = default;
        if (!TryGeometry(shape, Vector3.One, out geometry)) return false;
        rotation = Quaternion.Normalize(rotation);
        placed = new PhysicsTransform(position + Vector3.Transform(shape.Offset, rotation), Quaternion.Normalize(Quaternion.Concatenate(shape.Rotation, rotation)));
        return true;
    }

    // ---- Pushing ------------------------------------------------------------------------------------

    /// <summary>A rigid body's body in the physics, made now if the physics has not seen it yet, and woken to move.</summary>
    private Body AwakeBody(EntityId entity)
    {
        if (!_entities.Has<RigidBody3D>(entity)) throw new InvalidOperationException($"{entity} has no RigidBody3D to push");
        var body = BodyOfObject(entity);
        if (body.IsNone)
        {
            Sync();
            body = BodyOfObject(entity);
            if (body.IsNone) throw new InvalidOperationException($"{entity} has no body: no Transform3D, or a chain above it that cannot be placed");
        }
        Physics.Wake(body);
        return body;
    }

    /// <summary>A kick: the velocity changed at once by <paramref name="impulse"/> over the mass. At
    /// <paramref name="offset"/> from its centre of mass, in the world's directions, it turns too.</summary>
    public void ApplyImpulse(EntityId entity, Vector3 impulse, Vector3 offset)
    {
        var body = AwakeBody(entity);
        if (offset == Vector3.Zero) Physics.ApplyImpulse(body, impulse);
        else Physics.ApplyImpulse(body, impulse, Physics.Get(body).Center + offset);
    }

    /// <summary>A push for the next physics step, at <paramref name="offset"/> from its centre of mass.</summary>
    public void ApplyForce(EntityId entity, Vector3 force, Vector3 offset)
    {
        var body = AwakeBody(entity);
        if (offset == Vector3.Zero) Physics.ApplyForce(body, force);
        else Physics.ApplyForce(body, force, Physics.Get(body).Center + offset);
    }

    /// <summary>A turning push for the next physics step, about the axis it points along, as hard as it is long.</summary>
    public void ApplyTorque(EntityId entity, Vector3 torque) => Physics.ApplyTorque(AwakeBody(entity), torque);

    /// <summary>A turning kick: the spin changed at once.</summary>
    public void ApplyTorqueImpulse(EntityId entity, Vector3 impulse) => Physics.ApplyAngularImpulse(AwakeBody(entity), impulse);

    // ---- Collision exceptions -----------------------------------------------------------------------

    /// <summary>Two collision objects that never collide, whatever their layers, counted: as many removes as adds
    /// let them collide again.</summary>
    public void AddException(EntityId one, EntityId other)
    {
        if (!Owns(one) && !_entities.Has<Collider3D>(one)) throw new InvalidOperationException($"{one} is no body");
        if (!Owns(other) && !_entities.Has<Collider3D>(other)) throw new InvalidOperationException($"{other} is no body");
        var pair = EntityPair.Of(one, other);
        ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(_exceptions, pair, out var existed);
        count++;
        if (existed) return;
        var first = BodyOfObject(one);
        var second = BodyOfObject(other);
        if (!first.IsNone && !second.IsNone) Physics.AddException(first, second);
    }

    public void RemoveException(EntityId one, EntityId other)
    {
        var pair = EntityPair.Of(one, other);
        ref var count = ref CollectionsMarshal.GetValueRefOrNullRef(_exceptions, pair);
        if (Unsafe.IsNullRef(ref count) || --count > 0) return;
        _exceptions.Remove(pair);
        var first = BodyOfObject(one);
        var second = BodyOfObject(other);
        if (!first.IsNone && !second.IsNone) Physics.RemoveException(first, second);
    }
}
