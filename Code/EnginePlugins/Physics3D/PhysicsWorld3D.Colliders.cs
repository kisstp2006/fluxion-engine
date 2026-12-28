// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using PhysicsTransform = Fluxion.Physics3D.Transform;

namespace Fluxion.Plugins.Physics3D;

// The colliders: whose body each is on, and the shape it is there.
public sealed partial class PhysicsWorld3D
{
    /// <summary>What the colliders hung from one parent share while the world is gone through, as nothing moves then: whose
    /// body they are on, none for their own, and where the parent is.</summary>
    private struct Shared
    {
        public EntityId Parent, Owner;
        /// <summary>Whether no body is above them, and each is one of its own.</summary>
        public bool Alone;
        /// <summary>Whether <see cref="Place"/> says where the parent is: not where it is nowhere.</summary>
        public bool Placed;
        public Transform3D Place;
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
                if (link.Entity != entity || link.Body != bodyLink.Body || !Inputs.Same(link.MadeFrom, inputs)) Reshape(ref link, entity, owner, bodyLink.Body, inputs);
                _shapeSeen[entity.Index] = _mark;
            }
        }
    }

    /// <summary>A collider with no body to be part of is a static body of its own, which goes wherever its transform
    /// does.</summary>
    private void SyncStatic(EntityId entity, in Transform3D place, in Shared shared)
    {
        ref var link = ref _bodies[entity.Index];
        if (link.Entity == entity && link.Role == Role.Static)
        {
            if (Moved(link.Transform, place) || !shared.Parent.IsNone || link.Parent != shared.Parent)
            {
                if (!TryPlace(entity, place, shared, out var at)) return;
                if (at.Position != link.Placed.Position || at.Rotation != link.Placed.Rotation) Physics.SetTransform(link.Body, at.Position, at.Rotation);
                link.Placed = at;
                link.Transform = place;
                link.Parent = shared.Parent;
            }
        }
        else
        {
            if (!TryPlace(entity, place, shared, out var at)) return;
            Make(ref link, entity, place, at, new RigidBody3D { Kind = BodyKind3D.Static }, Role.Static);
        }
        _bodySeen[entity.Index] = _mark;
    }

    /// <summary>Where an entity whose parent is <paramref name="shared"/>'s is in the world.</summary>
    private bool TryPlace(EntityId entity, in Transform3D place, in Shared shared, out Placed at)
    {
        if (!shared.Placed) return TryPlace(entity, place, out at);
        at = Placed.Of(Transform3D.Compose(shared.Place, _transforms.Stepped(entity, place, 1)));
        return at.IsFinite;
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
        for (var above = _tree.ParentOf(entity); !above.IsNone; above = _tree.ParentOf(above))
        {
            if (!_entities.Has<Transform3D>(above)) return _entities.IsAlive(above) ? entity : EntityId.None;
            if (Owns(above)) return above;
        }
        return entity;
    }

    /// <summary>What a shape is made from: the collider, the links from its body down to it composed, and its mesh's
    /// making.</summary>
    [SkipLocalsInit] // Only the links written are read.
    private bool TryInputs(EntityId entity, in Transform3D place, in Collider3D collider, in BodyLink body, out Inputs inputs)
    {
        inputs = default;
        var owner = body.Entity;
        // A still body was placed just now; one that moves may have been scaled by what it hangs from since it was.
        var scale = body.Placed.Scale;
        if (body.Role != Role.Static)
        {
            ref var ownerLocal = ref _entities.Find<Transform3D>(owner, _transformId);
            if (Unsafe.IsNullRef(ref ownerLocal) || !TryPlace(owner, ownerLocal, out var ownerPlaced)) return false;
            scale = ownerPlaced.Scale;
        }
        var frame = new Transform3D { Scale = scale };
        if (owner != entity)
        {
            // The links between the body's entity and the collider's, composed from the body down: the same numbers
            // every time the body moves.
            Span<Transform3D> chain = stackalloc Transform3D[UsualLinks];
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
                ref var aboveLocal = ref _entities.Find<Transform3D>(above, _transformId);
                if (Unsafe.IsNullRef(ref aboveLocal)) return false;
                link = aboveLocal;
                at = above;
            }
            while (depth > 0) frame = Transform3D.Compose(frame, chain[--depth]);
        }
        var shaped = collider;
        if (body.Role == Role.Area) shaped.Sensor = true;
        var stamp = 0UL;
        if (collider.Shape is ColliderShape3D.Convex or ColliderShape3D.Mesh && _collisionMeshes.TryGet(entity, collider, out var mesh)) stamp = mesh.Stamp;
        inputs = new Inputs { Collider = shaped, Place = frame, Stamp = stamp };
        return true;
    }

    /// <summary>What the links up to <paramref name="owner"/> come to in its <paramref name="frame"/>, for a chain of any length:
    /// on from its <paramref name="first"/> links, which end below <paramref name="at"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryFrameLong(in Transform3D frame, ReadOnlySpan<Transform3D> first, EntityId at, EntityId owner, out Transform3D composed)
    {
        composed = frame;
        if (_longChain.Length <= first.Length) _longChain = new Transform3D[2 * first.Length];
        first.CopyTo(_longChain);
        var depth = first.Length;
        for (; at != owner; at = _tree.ParentOf(at))
        {
            ref var link = ref _entities.Find<Transform3D>(at, _transformId);
            if (Unsafe.IsNullRef(ref link)) return false;
            if (depth == _longChain.Length) Array.Resize(ref _longChain, 2 * depth);
            _longChain[depth++] = link;
        }
        while (depth > 0) composed = Transform3D.Compose(composed, _longChain[--depth]);
        return true;
    }

    private void Reshape(ref ShapeLink link, EntityId entity, EntityId owner, Body body, in Inputs inputs)
    {
        if (!link.Entity.IsNone) Take(ref link);
        link = new ShapeLink { Entity = entity, Owner = owner, Body = body, MadeFrom = inputs };
        if (!TryShape(ref link, inputs, entity, out var definition))
        {
            if (WarnsFirst(entity, out var thing)) Log.Warning($"the collider on {thing} makes no shape: it has no size, no mesh to be made from, or a number in it is not finite", thing);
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
            if (WarnsFirst(entity, out var thing)) Log.Warning($"the mesh collider on {thing} is on a body that moves: a mesh has no inside, so only what never moves can be one - use convex", thing);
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
            if (inputs.Stamp == 0 || !_collisionMeshes.TryGet(entity, collider, out var held)) return false;
            var key = new MeshKey(inputs.Stamp, BitConverter.SingleToUInt32Bits(place.Scale.X),
                                  BitConverter.SingleToUInt32Bits(place.Scale.Y), BitConverter.SingleToUInt32Bits(place.Scale.Z));
            if (!(collider.Shape == ColliderShape3D.Convex ? TryHull(entity, key, held, place.Scale, out geometry) : TryMesh(key, held, place.Scale, out geometry))) return false;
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

    private bool TryHull(EntityId entity, MeshKey key, in CollisionMeshes3D.Held held, Vector3 scale, out Geometry geometry)
    {
        geometry = default;
        ref var made = ref CollectionsMarshal.GetValueRefOrNullRef(_hulls, key);
        if (!Unsafe.IsNullRef(ref made))
        {
            made.Users++;
            geometry = Geometry.Of(made.Held);
            return true;
        }
        if (held.Vertices.Length == 0) return false;
        Hull hull;
        try
        {
            hull = new Hull(CornersOf(held, scale));
        }
        catch (PhysicsException failed) when (failed.Status == PhysicsStatus.FlatHull)
        {
            Log.Warning($"the mesh of the convex collider on {World.EntityOf(entity)} is flat: no solid round it");
            return false;
        }
        _hulls[key] = new Made<Hull> { Held = hull, Users = 1 };
        geometry = Geometry.Of(hull);
        return true;
    }

    private bool TryMesh(MeshKey key, in CollisionMeshes3D.Held held, Vector3 scale, out Geometry geometry)
    {
        geometry = default;
        ref var made = ref CollectionsMarshal.GetValueRefOrNullRef(_meshes, key);
        if (!Unsafe.IsNullRef(ref made))
        {
            made.Users++;
            geometry = Geometry.Of(made.Held);
            return true;
        }
        if (held.Vertices.Length == 0) return false;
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
}
