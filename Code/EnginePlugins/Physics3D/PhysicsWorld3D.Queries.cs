// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using PhysicsTransform = Fluxion.Physics3D.Transform;

namespace Fluxion.Plugins.Physics3D;

// What a game asks: whose a shape is, and what a ray or a shape meets.
public sealed partial class PhysicsWorld3D
{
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
    [ScriptApi, GraphNode("What a ray hits in 3D", "Physics", Icon = "arrowRight", Words = "raycast line see shoot")]
    public RayHit3D? CastRay(Vector3 from, Vector3 to, uint mask = uint.MaxValue, bool sensors = false) =>
        CastRay(from, to, QueryFilter.Default with { Mask = mask, Sensors = sensors });

    /// <summary>The entity of the first collider from <paramref name="from"/> to <paramref name="to"/> on a layer of
    /// <paramref name="mask"/>, sensors left out; none for nothing.</summary>
    [ScriptApi, GraphNode("First thing between two places in 3D", "Physics", Icon = "eye", Words = "raycast line of sight see", IsCommon = true)]
    public Entity FirstCollider(Vector3 from, Vector3 to, uint mask) => World.EntityOf(CastRay(from, to, mask) is { } hit ? hit.Body : EntityId.None);

    /// <summary>A collider under <paramref name="point"/>, or none.</summary>
    [ScriptApi, GraphNode("Thing at a place in 3D", "Physics", Icon = "location", Words = "collider point")]
    public Entity ColliderAt(Vector3 point)
    {
        Span<Shape> found = stackalloc Shape[1];
        var under = Physics.OverlapPoint(point, found);
        return World.EntityOf(under.Length == 0 ? EntityId.None : EntityOf(under[0]));
    }

    /// <summary>Where <paramref name="shape"/>, at <paramref name="position"/> turned by <paramref name="rotation"/>
    /// and carried along <paramref name="motion"/>, first touches a collider on a layer of <paramref name="mask"/>,
    /// sensors too with <paramref name="sensors"/>; none for nothing, or a shape of no size.</summary>
    [ScriptApi, GraphNode("What a shape hits on its way", "Physics", Icon = "marquee", Words = "shapecast sweep")]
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
    [ScriptApi, GraphNode("First thing in a shape", "Physics", Icon = "marquee", Words = "overlap inside around near")]
    public Entity FirstOverlap(Collider3D shape, Vector3 position, Quaternion rotation, uint mask = uint.MaxValue)
    {
        Span<EntityId> found = stackalloc EntityId[1];
        return World.EntityOf(OverlapShape(shape, position, rotation, found, QueryFilter.Default with { Mask = mask }) == 0 ? EntityId.None : found[0]);
    }

    /// <summary>The bodies and colliders that a ball about <paramref name="place"/> touches on a layer of <paramref name="mask"/>, each once,
    /// sensors left out.</summary>
    [ScriptApi, Pure, GraphNode("Things near a place in 3D", "Physics", Icon = "list", Words = "all every each overlap sphere around bodies loop", IsCommon = true)]
    public ScriptList<Entity> ThingsNear(Vector3 place, float reach, uint mask = uint.MaxValue)
    {
        var near = World.Lists.Pass<Entity>();
        if (!(reach > 0)) return near;
        var ball = Geometry.Sphere(reach);
        var filter = QueryFilter.Default with { Mask = mask };
        var room = ArrayPool<Shape>.Shared.Rent(UsuallyNear);
        Span<Shape> touched;
        while ((touched = Physics.OverlapShape(ball, new PhysicsTransform(place, Quaternion.Identity), room, filter)).Length == room.Length)
        {
            ArrayPool<Shape>.Shared.Return(room);
            room = ArrayPool<Shape>.Shared.Rent(room.Length * 2);
        }
        foreach (var shape in touched)
        {
            var collider = EntityOf(shape);
            var thing = World.EntityOf(ObjectOf(collider) is { IsNone: false } owner ? owner : collider);
            if (thing.IsAlive && !near.Contains(thing)) near.Add(thing);
        }
        ArrayPool<Shape>.Shared.Return(room);
        return near;
    }

    /// <summary>How many shapes there is room for at first where all those near a place are asked for.</summary>
    private const int UsuallyNear = 64;

    /// <summary>A query's shape: a collider's, unscaled, where its offset puts it from <paramref name="position"/>.</summary>
    private static bool TryQueryShape(in Collider3D shape, Vector3 position, Quaternion rotation, out Geometry geometry, out PhysicsTransform placed)
    {
        placed = default;
        if (!TryGeometry(shape, Vector3.One, out geometry)) return false;
        rotation = Quaternion.Normalize(rotation);
        placed = new PhysicsTransform(position + Vector3.Transform(shape.Offset, rotation), Quaternion.Normalize(Quaternion.Concatenate(shape.Rotation, rotation)));
        return true;
    }
}
