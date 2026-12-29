// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics;
using Fluxion.Renderer2D;
using PhysicsFilter = Fluxion.Physics.Filter;
using PhysicsWorld = Fluxion.Physics.World;

namespace Fluxion.Plugins.Physics2D;

/// <summary>A world's 2D physics: a body for every <see cref="RigidBody2D"/>, and for every <see cref="Collider2D"/>
/// with no body above it, kept in step with the entities before each fixed step and written back after it. What
/// touched comes back as entities; rays stop at whatever crosses them first.</summary>
public sealed partial class PhysicsWorld2D : WorldModule, IScriptCurrent<PhysicsWorld2D>
{
    static PhysicsWorld2D IScriptCurrent<PhysicsWorld2D>.Current => ApiCall.Current<GameWorld>().Module<PhysicsWorld2D>();

    /// <summary>Earth's, where a hundred units are a metre, is 981.</summary>
    public const float DefaultGravity = 98;

    /// <summary>How many shapes there is room for at first where all those near a place are asked for.</summary>
    private const int UsuallyNear = 64;
    public const float DefaultLinearDampValue = 0.1f;
    public const float DefaultAngularDampValue = 1;
    /// <summary>How fast a body goes up, in the world's units a second, before it no longer stands on what is under it.</summary>
    private const float LeastRise = 1;
    /// <summary>The smallest a shape is made: smaller is no shape.</summary>
    private const float LeastSize = 1e-3f;
    private const int FirstRoom = 256;
    /// <summary>How many links between a collider and its body are kept on the stack: more than most chains have.</summary>
    private const int UsualLinks = 16;

    private record struct Pose(float X, float Y, float Rotation, float ScaleX, float ScaleY)
    {
        public static Pose Of(in Transform2D place) => new(place.X, place.Y, place.Rotation, place.ScaleX, place.ScaleY);
        public readonly bool IsFinite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Rotation) && float.IsFinite(ScaleX) && float.IsFinite(ScaleY);
    }

    /// <summary>What a shape was made from: a change to any makes it again.</summary>
    private struct Inputs
    {
        public Collider2D Collider;
        public Pose Place;
        /// <summary>The sprite's width and height, and how far its middle is from its pivot.</summary>
        public Vector4 Sprite;

        public static bool Same(in Inputs left, in Inputs right)
        {
            ref readonly var a = ref left.Collider;
            ref readonly var b = ref right.Collider;
            return left.Place == right.Place && left.Sprite == right.Sprite && a.Shape == b.Shape && a.Extents == b.Extents && a.Radius == b.Radius
                && a.Offset == b.Offset && a.Rotation == b.Rotation && a.Friction == b.Friction && a.Bounce == b.Bounce && a.Density == b.Density
                && a.Sensor == b.Sensor && a.OneWayCollision == b.OneWayCollision && a.RollingResistance == b.RollingResistance
                && a.SurfaceSpeed == b.SurfaceSpeed && a.CollisionLayer == b.CollisionLayer && a.CollisionMask == b.CollisionMask;
        }
    }

    private struct BodyLink
    {
        public EntityId Entity;
        public Body Body;
        public bool HasRigid;
        public RigidBody2D Rigid;
        public Transform2D Transform;
        public EntityId Parent;
        public Pose Placed;
    }

    private struct ShapeLink
    {
        public EntityId Entity;
        public Shape Shape;
        public Body Body;
        public Inputs MadeFrom;
    }

    private BodyLink[] _bodies = new BodyLink[FirstRoom];
    private ShapeLink[] _shapes = new ShapeLink[FirstRoom];
    private uint[] _bodySeen = new uint[FirstRoom];
    private uint[] _shapeSeen = new uint[FirstRoom];
    private uint _mark;
    /// <summary>The links of a longer chain, while a shape is worked out.</summary>
    private Transform2D[] _longChain = [];
    private readonly List<int> _moving = [];
    private readonly List<(Shape Shape, EntityId Entity)> _departed = [];
    private readonly List<Contact2D> _begunStep = [], _endedStep = [], _begunFrame = [], _endedFrame = [];

    private Ecs.World _entities = null!;
    private EntityTree _tree = null!;
    private Transforms2D _transforms = null!;
    /// <summary>The 2D renderer's side of the world, once there is one: without it a collider has no picture to take its size from, and
    /// the world no solid tiles.</summary>
    private Scene2D? _scene;
    private Graphics2D? Drawings => (_scene ??= World.TryGetModule<Scene2D>(out var found) ? found : null)?.Library;
    private ushort _transformId, _rigidId, _spriteId;

    /// <summary>The physics itself: bodies, joints and queries by their own handles.</summary>
    public PhysicsWorld Physics { get; private set; } = null!;

    /// <summary>What the world steps with: its project's <see cref="PhysicsSettings2D"/> until the game sets others, which hold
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

    /// <summary>Which way and how hard things fall, in units a second each second.</summary>
    [ScriptApi, GraphNode("Gravity in 2D", "Physics", Icon = "arrowDown", Words = "fall weight")]
    public Vector2 Gravity
    {
        get => Physics.Gravity;
        set => Physics.Gravity = value;
    }

    protected override void Initialize()
    {
        Physics = new PhysicsWorld(new PhysicsSettings2D().ToWorld()) { Gravity = new Vector2(0, DefaultGravity) };
        _entities = World.Entities;
        _tree = World.Tree;
        _transforms = World.ModuleOrAdd<Transforms2D>();
        _transformId = _entities.Id<Transform2D>();
        _rigidId = _entities.Id<RigidBody2D>();
        _spriteId = _entities.Id<Sprite2D>();
    }

    public override void Dispose()
    {
        Physics.Dispose();
        base.Dispose();
    }

    /// <summary>How many bodies there are, and how many of them are awake.</summary>
    public int BodyCount => Physics.BodyCount;
    public int AwakeCount => Physics.AwakeCount;

    /// <summary>What began and stopped touching this frame: every step's since the frame began.</summary>
    public ReadOnlySpan<Contact2D> ContactsBegun => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_begunFrame);
    public ReadOnlySpan<Contact2D> ContactsEnded => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_endedFrame);

    /// <summary>What began and stopped touching in the last fixed step alone: what a fixed system reads.</summary>
    public ReadOnlySpan<Contact2D> StepContactsBegun => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_begunStep);
    public ReadOnlySpan<Contact2D> StepContactsEnded => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_endedStep);

    /// <summary>The body of an entity: its own, or the one its collider is a shape of; none for neither.</summary>
    public Body BodyOf(EntityId entity)
    {
        var index = entity.Index;
        if (index < (uint)_bodies.Length && _bodies[index].Entity == entity) return _bodies[index].Body;
        if (index < (uint)_shapes.Length && _shapes[index].Entity == entity) return _shapes[index].Body;
        return default;
    }

    /// <summary>The first collider from <paramref name="from"/> to <paramref name="to"/> on a layer of
    /// <paramref name="mask"/>, sensors too with <paramref name="sensors"/>. A script is given a hit of no collider
    /// for none.</summary>
    [ScriptApi, GraphNode("What a ray hits in 2D", "Physics", Icon = "arrowRight", Words = "raycast line see shoot")]
    public RayHit2D? CastRay(Vector2 from, Vector2 to, uint mask = uint.MaxValue, bool sensors = false)
    {
        var options = QueryOptions.Default;
        options.Filter = new PhysicsFilter { Category = uint.MaxValue, Mask = mask };
        options.Sensors = sensors;
        if (Physics.CastRay(from, to - from, options) is not { } hit) return null;
        var shape = EntityOf(hit.Shape);
        var collider = shape.IsNone ? EntityId.None : ObjectOf(shape) is { IsNone: false } owner ? owner : shape;
        return new RayHit2D(collider, shape, hit.Point, hit.Normal, hit.Fraction);
    }

    /// <summary>The collider under <paramref name="point"/>, or none.</summary>
    public EntityId OverlapPoint(Vector2 point) => EntityOf(Physics.OverlapPoint(point));

    /// <summary>The entity of the collider under <paramref name="point"/>, or none.</summary>
    [ScriptApi, GraphNode("Thing at a place in 2D", "Physics", Icon = "location", Words = "collider point under mouse")]
    public Entity ColliderAt(Vector2 point) => World.EntityOf(OverlapPoint(point));

    /// <summary>The entity of the first collider from <paramref name="from"/> to <paramref name="to"/> on a layer of
    /// <paramref name="mask"/>, sensors left out; none for nothing.</summary>
    [ScriptApi, GraphNode("First thing between two places in 2D", "Physics", Icon = "eye", Words = "raycast line of sight see", IsCommon = true)]
    public Entity FirstCollider(Vector2 from, Vector2 to, uint mask) =>
        World.EntityOf(CastRay(from, to, mask) is { } hit ? hit.Body : EntityId.None);

    /// <summary>The bodies and colliders that a circle about <paramref name="place"/> touches on a layer of <paramref name="mask"/>, each once,
    /// sensors left out.</summary>
    [ScriptApi, Pure, GraphNode("Things near a place in 2D", "Physics", Icon = "list", Words = "all every each overlap circle around bodies loop", IsCommon = true)]
    public ScriptList<Entity> ThingsNear(Vector2 place, float reach, uint mask = uint.MaxValue)
    {
        var near = World.Lists.Pass<Entity>();
        if (!(reach > 0)) return near;
        var options = QueryOptions.Default;
        options.Filter = new PhysicsFilter { Category = uint.MaxValue, Mask = mask };
        var room = ArrayPool<Overlap>.Shared.Rent(UsuallyNear);
        int count;
        while ((count = Physics.OverlapShape(Geometry.CircleAt(place, reach), new Transform(Vector2.Zero, 0f), room, options)) >= room.Length)
        {
            ArrayPool<Overlap>.Shared.Return(room);
            room = ArrayPool<Overlap>.Shared.Rent(room.Length * 2);
        }
        foreach (ref readonly var overlap in room.AsSpan(0, count))
        {
            var collider = EntityOf(overlap.Shape);
            var thing = World.EntityOf(ObjectOf(collider) is { IsNone: false } owner ? owner : collider);
            if (thing.IsAlive && !near.Contains(thing)) near.Add(thing);
        }
        ArrayPool<Overlap>.Shared.Return(room);
        return near;
    }

    /// <summary>Whether <paramref name="entity"/> stands on something: a collider that its own collider, or that of a child of its, comes
    /// upon within <paramref name="reach"/> along the pull of gravity, and that is no steeper than <paramref name="steepest"/> degrees. A
    /// body that goes up, as in a jump, stands on nothing.</summary>
    public bool IsOnGround(EntityId entity, float steepest, float reach)
    {
        var body = BodyOf(entity);
        ref var data = ref Physics.Get(body);
        if (body.IsNone || Unsafe.IsNullRef(ref data) || Gravity == Vector2.Zero) return false;
        var down = Vector2.Normalize(Gravity);
        if (Vector2.Dot(data.LinearVelocity, down) < -LeastRise) return false;
        var flattest = MathF.Cos(float.DegreesToRadians(steepest));
        if (Stands(entity)) return true;
        foreach (var child in World.EntityOf(entity).Children)
            if (BodyOf(child.Id) == body && Stands(child.Id)) return true;
        return false;

        bool Stands(EntityId collider)
        {
            var index = collider.Index;
            if (index >= (uint)_shapes.Length || _shapes[index].Entity != collider) return false;
            ref var shape = ref Physics.Get(_shapes[index].Shape);
            if (Unsafe.IsNullRef(ref shape) || shape.Sensor) return false;
            var options = QueryOptions.Default;
            (options.Filter, options.Ignore) = (shape.Filter, body);
            return Physics.CastShape(shape.Geometry, Physics.Get(body).Transform, down * reach, options) is { } hit && Vector2.Dot(hit.Normal, -down) >= flattest;
        }
    }

    /// <summary>The entity whose collider a shape is, or was until this step removed it.</summary>
    public EntityId EntityOf(Shape shape)
    {
        if (shape.IsNone) return EntityId.None;
        ref var held = ref Physics.Get(shape);
        if (!Unsafe.IsNullRef(ref held))
        {
            var entity = new EntityId(held.UserData);
            if (_tileMapOfBody.Count > 0 && _tileMapOfBody.TryGetValue(Physics.BodyOf(shape), out var map)) return map;
            var index = entity.Index;
            if (index >= (uint)_shapes.Length) return EntityId.None;
            ref readonly var link = ref _shapes[index];
            return link.Entity == entity && link.Shape == shape ? entity : EntityId.None;
        }
        foreach (var (gone, entity) in _departed)
            if (gone == shape) return entity;
        return EntityId.None;
    }

    /// <summary>How many entity indices the links have room for: what <see cref="TryShapeAt"/> and
    /// <see cref="TryBodyAt"/> are asked up to.</summary>
    internal int Room => _bodies.Length;

    /// <summary>The shape made for the collider of the entity at <paramref name="index"/>, and its body.</summary>
    internal bool TryShapeAt(int index, out Shape shape, out Body body)
    {
        ref readonly var link = ref _shapes[index];
        (shape, body) = (link.Shape, link.Body);
        return _shapeSeen[index] != 0 && !link.Shape.IsNone;
    }

    /// <summary>The body made for the entity at <paramref name="index"/>.</summary>
    internal bool TryBodyAt(int index, out EntityId entity, out Body body)
    {
        ref readonly var link = ref _bodies[index];
        (entity, body) = (link.Entity, link.Body);
        return _bodySeen[index] != 0;
    }

    // ---- Keeping step -------------------------------------------------------------------------------

    /// <summary>Starts a frame's contacts afresh.</summary>
    internal void BeginFrame()
    {
        _begunFrame.Clear();
        _endedFrame.Clear();
    }

    /// <summary>Makes, moves and lets go of bodies and shapes to match the entities: before each fixed step, and at
    /// once after spawning what a joint is to be made between.</summary>
    public void Sync()
    {
        if (++_mark == 0) _mark = 1;
        _moving.Clear();
        SyncRigid();
        SyncColliders();
        SyncTiles();
        Sweep();
    }

    /// <summary>A fixed step: the entities into the bodies, the bodies on by <paramref name="seconds"/>, and where
    /// they went back into the entities.</summary>
    internal void Step(float seconds)
    {
        Sync();
        Physics.Step(seconds);
        AfterStep();
    }

    private void SyncRigid()
    {
        foreach (var chunk in _entities.Query<Transform2D, RigidBody2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var rigids = chunk.Column<RigidBody2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < rigids.Length; row++)
            {
                var entity = entities[row];
                var index = (int)entity.Index;
                Reserve(index);
                ref var link = ref _bodies[index];
                ref readonly var rigid = ref rigids[row];
                if (link.Entity == entity && link.HasRigid && link.Rigid.Kind == rigid.Kind) Update(ref link, places[row], rigid);
                else
                {
                    if (!TryPlace(entity, places[row], out var at)) continue;
                    Make(ref link, entity, places[row], at, rigid, hasRigid: true);
                }
                _bodySeen[index] = _mark;
                if (rigid.Kind != BodyKind2D.Static) _moving.Add(index);
            }
        }
    }

    /// <summary>What changed in the entity written into its body: a move, a velocity, a damping.</summary>
    private void Update(ref BodyLink link, in Transform2D place, in RigidBody2D rigid)
    {
        ref var body = ref Physics.Get(link.Body);
        if (Unsafe.IsNullRef(ref body)) return;
        var was = link.Rigid;
        var parent = _tree.ParentOf(link.Entity);
        if (Moved(link.Transform, place) || link.Parent != parent || (rigid.Kind == BodyKind2D.Static && !parent.IsNone))
        {
            if (TryPlace(link.Entity, place, out var at))
            {
                if (at != link.Placed) body.SetTransform(new Vector2(at.X, at.Y), at.Rotation);
                link.Placed = at;
            }
            link.Transform = place;
            link.Parent = parent;
        }
        if (rigid.LinearVelocity != was.LinearVelocity || rigid.AngularVelocity != was.AngularVelocity)
        {
            body.LinearVelocity = rigid.LinearVelocity;
            body.AngularVelocity = rigid.AngularVelocity;
            body.Wake();
        }
        body.LinearDamping = LinearDampOf(rigid);
        body.AngularDamping = AngularDampOf(rigid);
        body.Bullet = rigid.ContinuousDetection != ContinuousDetection.Disabled;
        if (rigid.GravityScale != was.GravityScale)
        {
            body.GravityScale = rigid.GravityScale;
            body.Wake();
        }
        if (rigid.CanSleep != was.CanSleep)
        {
            body.AllowSleep = rigid.CanSleep;
            body.Wake();
        }
        if (rigid.LockRotation != was.LockRotation)
        {
            body.FixedRotation = rigid.LockRotation;
            Physics.UpdateMass(link.Body);
        }
        link.Rigid = rigid;
    }

    private float LinearDampOf(in RigidBody2D rigid) => rigid.LinearDamp >= 0 ? rigid.LinearDamp : DefaultLinearDamp;

    private float AngularDampOf(in RigidBody2D rigid) => rigid.AngularDamp >= 0 ? rigid.AngularDamp : DefaultAngularDamp;

    private void Make(ref BodyLink link, EntityId entity, in Transform2D place, Pose at, in RigidBody2D rigid, bool hasRigid)
    {
        if (!link.Entity.IsNone) Destroy(link.Body);
        var made = hasRigid ? rigid : new RigidBody2D { Kind = BodyKind2D.Static };
        var definition = BodyDef.Of((BodyType)made.Kind, new Vector2(at.X, at.Y));
        definition.Angle = at.Rotation;
        definition.LinearVelocity = made.LinearVelocity;
        definition.AngularVelocity = made.AngularVelocity;
        definition.LinearDamping = LinearDampOf(made);
        definition.AngularDamping = AngularDampOf(made);
        definition.GravityScale = made.GravityScale;
        definition.FixedRotation = made.LockRotation;
        definition.AllowSleep = made.CanSleep;
        definition.Bullet = made.ContinuousDetection != ContinuousDetection.Disabled;
        definition.UserData = entity.Value;
        link = new BodyLink
        {
            Entity = entity, Body = Physics.CreateBody(definition), HasRigid = hasRigid, Rigid = rigid, Transform = place,
            Parent = _tree.ParentOf(entity), Placed = at,
        };
    }

    private void Destroy(Body body)
    {
        if (!Physics.Exists(body)) return;
        for (var shape = Physics.Get(body).FirstShape; !shape.IsNone; shape = Physics.NextShapeOnBody(shape))
            _departed.Add((shape, new EntityId(Physics.Get(shape).UserData)));
        Physics.DestroyBody(body);
    }

    /// <summary>What the colliders hung from one parent share while the world is gone through, as nothing moves then: whose
    /// body they are on, none for their own, and where the parent is.</summary>
    private struct Shared
    {
        public EntityId Parent, Owner;
        /// <summary>Whether no body is above them, and each is one of its own.</summary>
        public bool Alone;
        /// <summary>Whether <see cref="Place"/> says where the parent is: not where it is nowhere.</summary>
        public bool Placed;
        public Transform2D Place;
    }

    private Shared SharedUnder(EntityId parent, EntityId child)
    {
        var owner = OwnerOf(child);
        var shared = new Shared { Parent = parent, Owner = owner, Alone = owner == child };
        if (shared.Alone) shared.Placed = _transforms.TryWorldTransform(parent, out shared.Place);
        return shared;
    }

    private void SyncColliders()
    {
        var shared = new Shared { Alone = true };
        foreach (var chunk in _entities.Query<Transform2D, Collider2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var colliders = chunk.Column<Collider2D>(1);
            var entities = chunk.Entities;
            if (entities.Length == 0) continue;
            // One archetype: every row has a body of its own, or none does.
            var ownBody = Owns(entities[0]);
            for (var row = 0; row < colliders.Length; row++)
            {
                var entity = entities[row];
                var parent = ownBody ? EntityId.None : _tree.ParentOf(entity);
                if (parent != shared.Parent) shared = parent.IsNone ? new Shared { Alone = true } : SharedUnder(parent, entity);
                var owner = ownBody || shared.Alone ? entity : shared.Owner;
                if (owner.IsNone) continue;
                Reserve((int)entity.Index);
                Reserve((int)owner.Index);
                if (!ownBody && owner == entity) SyncStatic(entity, places[row], shared);
                ref readonly var bodyLink = ref _bodies[owner.Index];
                if (bodyLink.Entity != owner || _bodySeen[owner.Index] != _mark) continue;
                if (!TryInputs(entity, places[row], colliders[row], bodyLink, out var inputs)) continue;
                ref var link = ref _shapes[entity.Index];
                if (link.Entity != entity || link.Body != bodyLink.Body || !Inputs.Same(link.MadeFrom, inputs)) Reshape(ref link, entity, bodyLink.Body, inputs);
                _shapeSeen[entity.Index] = _mark;
            }
        }
    }

    /// <summary>A collider with no body above it is a static body of its own.</summary>
    private void SyncStatic(EntityId entity, in Transform2D place, in Shared shared)
    {
        ref var link = ref _bodies[entity.Index];
        if (link.Entity == entity && !link.HasRigid)
        {
            if (Moved(link.Transform, place) || !shared.Parent.IsNone || link.Parent != shared.Parent)
            {
                if (!TryPlace(entity, place, shared, out var at)) return;
                if (at != link.Placed)
                {
                    ref var body = ref Physics.Get(link.Body);
                    if (!Unsafe.IsNullRef(ref body)) body.SetTransform(new Vector2(at.X, at.Y), at.Rotation);
                    link.Placed = at;
                }
                link.Transform = place;
                link.Parent = shared.Parent;
            }
        }
        else
        {
            if (!TryPlace(entity, place, shared, out var at)) return;
            Make(ref link, entity, place, at, default, hasRigid: false);
        }
        _bodySeen[entity.Index] = _mark;
    }

    /// <summary>Where an entity whose parent is <paramref name="shared"/>'s is in the world.</summary>
    private bool TryPlace(EntityId entity, in Transform2D place, in Shared shared, out Pose at)
    {
        if (!shared.Placed) return TryPlace(entity, place, out at);
        at = Pose.Of(Transform2D.Compose(shared.Place, _transforms.Stepped(entity, place, 1)));
        return at.IsFinite;
    }

    private bool Owns(EntityId entity) => _entities.Has<RigidBody2D>(entity);

    /// <summary>The object a collider's entity belongs to: itself with a body, or the body above it.</summary>
    public EntityId ObjectOf(EntityId entity)
    {
        if (!_entities.Has<Transform2D>(entity)) return EntityId.None;
        if (!_entities.Has<Collider2D>(entity)) return Owns(entity) ? entity : EntityId.None;
        return OwnerOf(entity);
    }

    /// <summary>The entity whose body a collider is a shape of: the nearest above it with one, or itself when there
    /// is none; none when its chain is broken.</summary>
    private EntityId OwnerOf(EntityId entity)
    {
        if (Owns(entity)) return entity;
        for (var above = _tree.ParentOf(entity); !above.IsNone; above = _tree.ParentOf(above))
        {
            if (!_entities.Has<Transform2D>(above)) return _entities.IsAlive(above) ? entity : EntityId.None;
            if (Owns(above)) return above;
        }
        return entity;
    }

    /// <summary>What a shape is made from: the collider, the links from its body down to it composed, and its sprite.</summary>
    [SkipLocalsInit] // Only the links written are read.
    private bool TryInputs(EntityId entity, in Transform2D place, in Collider2D collider, in BodyLink body, out Inputs inputs)
    {
        inputs = default;
        var owner = body.Entity;
        // A still body was placed just now; one that moves may have been scaled by what it hangs from since it was.
        var scale = new Vector2(body.Placed.ScaleX, body.Placed.ScaleY);
        if (body.HasRigid && !TryWorldScale(owner, out scale)) return false;
        var frame = new Transform2D { ScaleX = scale.X, ScaleY = scale.Y };
        if (owner != entity)
        {
            // The same numbers every time the body moves, so a moving body does not make its shapes again.
            Span<Transform2D> chain = stackalloc Transform2D[UsualLinks];
            var depth = 0;
            var at = entity;
            var link = place;
            while (true)
            {
                if (depth == chain.Length)
                {
                    if (!TryFrameLong(frame, chain, at, owner, out frame)) return false;
                    depth = 0;
                    break;
                }
                chain[depth++] = link;
                var above = _tree.ParentOf(at);
                if (above == owner) break;
                ref var aboveLocal = ref _entities.Find<Transform2D>(above, _transformId);
                if (Unsafe.IsNullRef(ref aboveLocal)) return false;
                link = aboveLocal;
                at = above;
            }
            while (depth > 0) frame = Transform2D.Compose(frame, chain[--depth]);
        }
        inputs = new Inputs { Collider = collider, Place = Pose.Of(frame), Sprite = SpriteOf(entity, collider) };
        return true;
    }

    /// <summary>What the links up to <paramref name="owner"/> come to in its <paramref name="frame"/>, for a chain of any length:
    /// on from its <paramref name="first"/> links, which end below <paramref name="at"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryFrameLong(in Transform2D frame, ReadOnlySpan<Transform2D> first, EntityId at, EntityId owner, out Transform2D composed)
    {
        composed = frame;
        if (_longChain.Length <= first.Length) _longChain = new Transform2D[2 * first.Length];
        first.CopyTo(_longChain);
        var depth = first.Length;
        for (; at != owner; at = _tree.ParentOf(at))
        {
            ref var link = ref _entities.Find<Transform2D>(at, _transformId);
            if (Unsafe.IsNullRef(ref link)) return false;
            if (depth == _longChain.Length) Array.Resize(ref _longChain, 2 * depth);
            _longChain[depth++] = link;
        }
        while (depth > 0) composed = Transform2D.Compose(composed, _longChain[--depth]);
        return true;
    }

    private bool TryWorldScale(EntityId entity, out Vector2 scale)
    {
        scale = default;
        ref var place = ref _entities.Find<Transform2D>(entity, _transformId);
        if (Unsafe.IsNullRef(ref place)) return false;
        if (_tree.ParentOf(entity).IsNone)
        {
            scale = new Vector2(place.ScaleX, place.ScaleY);
            return true;
        }
        if (!_transforms.TryResolve(entity, place, 1, out var placed)) return false;
        scale = new Vector2(placed.ScaleX, placed.ScaleY);
        return true;
    }

    /// <summary>The sprite's size and how far its middle is from its pivot, for a collider with no size of its own.</summary>
    private Vector4 SpriteOf(EntityId entity, in Collider2D collider)
    {
        var wanted = collider.Shape switch
        {
            ColliderShape2D.Rectangle => collider.Extents.X == 0 || collider.Extents.Y == 0,
            ColliderShape2D.Circle => collider.Radius == 0,
            _ => collider.Radius == 0 || collider.Extents.Y == 0,
        };
        if (!wanted) return Vector4.Zero;
        ref var drawn = ref _entities.Find<Sprite2D>(entity, _spriteId);
        if (Unsafe.IsNullRef(ref drawn)) return Vector4.Zero;
        var (textureWidth, textureHeight) = Drawings?.Textures.SizeOf(drawn.Texture) ?? (1u, 1u);
        var size = drawn.SizeOn(textureWidth, textureHeight);
        return new Vector4(size.X, size.Y, (0.5f - drawn.PivotX) * size.X, (0.5f - drawn.PivotY) * size.Y);
    }

    private void Reshape(ref ShapeLink link, EntityId entity, Body body, in Inputs inputs)
    {
        if (!link.Entity.IsNone) Take(link.Shape, link.Entity);
        link = new ShapeLink { Entity = entity, Body = body, MadeFrom = inputs };
        if (!TryShape(inputs, entity, out var definition))
        {
            if (WarnsFirst(entity, out var thing)) Log.Warning($"the collider on {thing} makes no shape: it has no size and no sprite to take one from, or a number in it is not finite", thing);
            return;
        }
        link.Shape = Physics.AddShape(body, definition);
    }

    private static bool TryShape(in Inputs inputs, EntityId entity, out ShapeDef definition)
    {
        definition = default;
        ref readonly var collider = ref inputs.Collider;
        var place = inputs.Place;
        var offset = collider.Offset;
        var fromSprite = new Vector2(inputs.Sprite.Z, inputs.Sprite.W);
        Geometry geometry;
        switch (collider.Shape)
        {
            case ColliderShape2D.Rectangle:
            {
                if (collider.Extents.X == 0 || collider.Extents.Y == 0) offset += fromSprite;
                var halfWidth = MathF.Abs(collider.Extents.X != 0 ? collider.Extents.X * place.ScaleX : inputs.Sprite.X * place.ScaleX / 2);
                var halfHeight = MathF.Abs(collider.Extents.Y != 0 ? collider.Extents.Y * place.ScaleY : inputs.Sprite.Y * place.ScaleY / 2);
                var centre = CentreOf(place, offset);
                var turn = place.Rotation + collider.Rotation;
                if (!(halfWidth > LeastSize && halfHeight > LeastSize) || !AllFinite(halfWidth, halfHeight, centre.X, centre.Y, turn)) return false;
                geometry = Geometry.OffsetBox(halfWidth, halfHeight, centre, turn);
                break;
            }
            case ColliderShape2D.Circle:
            {
                if (collider.Radius == 0) offset += fromSprite;
                var radius = MathF.Abs(collider.Radius != 0 ? collider.Radius : inputs.Sprite.X / 2) * MathF.Max(MathF.Abs(place.ScaleX), MathF.Abs(place.ScaleY));
                var centre = CentreOf(place, offset);
                if (!(radius > LeastSize) || !AllFinite(radius, centre.X, centre.Y, 0, 0)) return false;
                geometry = Geometry.CircleAt(centre, radius);
                break;
            }
            default:
            {
                if (collider.Radius == 0 || collider.Extents.Y == 0) offset += fromSprite;
                var radius = MathF.Abs(collider.Radius != 0 ? collider.Radius : inputs.Sprite.X / 2) * MathF.Abs(place.ScaleX);
                var halfHeight = MathF.Abs(collider.Extents.Y != 0 ? collider.Extents.Y : inputs.Sprite.Y / 2) * MathF.Abs(place.ScaleY);
                var centre = CentreOf(place, offset);
                var turn = place.Rotation + collider.Rotation;
                if (!(radius > LeastSize) || !AllFinite(radius, halfHeight, centre.X, centre.Y, turn)) return false;
                // From the middle to each end's centre, along the entity's y; no longer than it is round is a circle.
                var reach = halfHeight - radius;
                if (!(reach > LeastSize)) geometry = Geometry.CircleAt(centre, radius);
                else
                {
                    var along = new Vector2(-MathF.Sin(turn) * reach, MathF.Cos(turn) * reach);
                    geometry = Geometry.CapsuleOf(centre - along, centre + along, radius);
                }
                break;
            }
        }
        definition = ShapeDef.Of(geometry);
        definition.Material = new Material
        {
            Friction = collider.Friction, Restitution = collider.Bounce, Density = collider.Density,
            RollingResistance = collider.RollingResistance, TangentSpeed = collider.SurfaceSpeed,
        };
        definition.Filter = new PhysicsFilter { Category = collider.CollisionLayer, Mask = collider.CollisionMask };
        definition.Sensor = collider.Sensor;
        if (collider.OneWayCollision)
        {
            // The entity's down the screen, turned and flipped into the body's frame: the way something is held going.
            var turn = place.Rotation + collider.Rotation;
            var flip = place.ScaleY < 0 ? -1 : 1;
            definition.OneWay = true;
            definition.OneWayDirection = new Vector2(-MathF.Sin(turn) * flip, MathF.Cos(turn) * flip);
        }
        definition.UserData = entity.Value;
        return true;
    }

    private static bool AllFinite(float a, float b, float c, float d, float e) =>
        float.IsFinite(a) && float.IsFinite(b) && float.IsFinite(c) && float.IsFinite(d) && float.IsFinite(e);

    private static Vector2 CentreOf(Pose place, Vector2 offset) =>
        new Transform2D { X = place.X, Y = place.Y, Rotation = place.Rotation, ScaleX = place.ScaleX, ScaleY = place.ScaleY }.Apply(offset.X, offset.Y);

    /// <summary>A shape let go of, kept a step so the contacts it ends still name its entity.</summary>
    private void Take(Shape shape, EntityId entity)
    {
        if (shape.IsNone || Unsafe.IsNullRef(ref Physics.Get(shape))) return;
        _departed.Add((shape, entity));
        Physics.RemoveShape(shape);
    }

    /// <summary>What was not seen this time is gone: its shape, then its body.</summary>
    private void Sweep()
    {
        for (var index = 0; index < _shapeSeen.Length; index++)
        {
            ref var seen = ref _shapeSeen[index];
            if (seen == 0 || seen == _mark) continue;
            Take(_shapes[index].Shape, _shapes[index].Entity);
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

    private static bool Moved(in Transform2D was, in Transform2D now) =>
        was.X != now.X || was.Y != now.Y || was.Rotation != now.Rotation || was.ScaleX != now.ScaleX || was.ScaleY != now.ScaleY
        || was.InheritRotation != now.InheritRotation || was.InheritScale != now.InheritScale;

    /// <summary>Where an entity is in the world as its transforms stand.</summary>
    private bool TryPlace(EntityId entity, in Transform2D place, out Pose at)
    {
        at = default;
        if (!_transforms.TryResolve(entity, place, 1, out var placed)) return false;
        at = Pose.Of(placed);
        return at.IsFinite;
    }

    /// <summary>Where the moving bodies went, written back into their transforms and velocities, and what touched.</summary>
    private void AfterStep()
    {
        foreach (var index in _moving)
        {
            ref var link = ref _bodies[index];
            ref var body = ref Physics.Get(link.Body);
            if (Unsafe.IsNullRef(ref body)) continue;
            var at = body.Transform.P;
            // What lies still under no parent has it written already.
            if (link.Parent.IsNone && at.X == link.Transform.X && at.Y == link.Transform.Y && body.Angle == link.Transform.Rotation
                && body.LinearVelocity == link.Rigid.LinearVelocity && body.AngularVelocity == link.Rigid.AngularVelocity) continue;
            ref var place = ref _entities.Find<Transform2D>(link.Entity, _transformId);
            if (Unsafe.IsNullRef(ref place)) continue;
            if (!TryLocal(link.Entity, place, at, body.Angle, out var local)) continue;
            place.X = local.X;
            place.Y = local.Y;
            place.Rotation = local.Rotation;
            link.Transform = place;
            link.Placed = link.Placed with { X = at.X, Y = at.Y, Rotation = body.Angle };
            ref var written = ref _entities.Find<RigidBody2D>(link.Entity, _rigidId);
            if (Unsafe.IsNullRef(ref written)) continue;
            written.LinearVelocity = body.LinearVelocity;
            written.AngularVelocity = body.AngularVelocity;
            link.Rigid = written;
        }
        Hear();
    }

    /// <summary>A body's place in the world, in its entity's parent's space.</summary>
    private bool TryLocal(EntityId entity, in Transform2D place, Vector2 at, float angle, out (float X, float Y, float Rotation) local)
    {
        local = (at.X, at.Y, angle);
        var above = _tree.ParentOf(entity);
        if (above.IsNone) return true;
        ref var parentLocal = ref _entities.Find<Transform2D>(above, _transformId);
        if (Unsafe.IsNullRef(ref parentLocal)) return _entities.IsAlive(above);
        if (!_transforms.TryResolve(above, parentLocal, 1, out var parent)) return false;
        var inside = parent.Unapply(at.X, at.Y);
        local = (inside.X, inside.Y, place.InheritRotation ? angle - parent.Rotation : angle);
        return true;
    }

    private void Reserve(int index)
    {
        if (index < _bodies.Length) return;
        var room = Math.Max(index + 1, _bodies.Length * 2);
        Array.Resize(ref _bodies, room);
        Array.Resize(ref _shapes, room);
        Array.Resize(ref _bodySeen, room);
        Array.Resize(ref _shapeSeen, room);
    }
}
