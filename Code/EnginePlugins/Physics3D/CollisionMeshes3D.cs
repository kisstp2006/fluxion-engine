// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics3D;

/// <summary>The triangles a world's convex and mesh colliders, and its navigation bakes, are made from, by the asset
/// they came from: a model's mesh is found by its id, <c>uid://…#mesh/0</c>, and one made in code is put here. A collider
/// made from one is made again when it changes. What is worked out for one entity while the game runs, as a shape that is
/// cut or a ground that is dug in, is put here for that entity, and its collider names none.
/// <code>
/// var meshes = world.ModuleOrAdd&lt;CollisionMeshes3D&gt;();
/// meshes.Set(rockId, corners, triangles);
/// rock.Add(Collider3D.Convex(rockId));
/// meshes.Set(ground.Id, dugCorners, dugTriangles);
/// </code></summary>
public sealed class CollisionMeshes3D : WorldModule
{
    /// <summary>A mesh as it is held: its corners, three indices a triangle, and which making of it this is.</summary>
    public readonly record struct Held(Vector3[] Vertices, uint[] Indices, ulong Stamp);

    private readonly Dictionary<AssetId, Held> _meshes = [];
    private readonly HashSet<AssetId> _notThere = [];
    /// <summary>The meshes of single entities' colliders.</summary>
    private readonly Dictionary<EntityId, Held> _own = [];
    private readonly List<EntityId> _dead = [];
    /// <summary>What the world looked like when the dead were last let go of.</summary>
    private ulong _sweptAt;
    private MeshShapes _shapes = null!;
    private ulong _lastStamp;

    protected override void Initialize() => _shapes = World.ModuleOrAdd<MeshShapes>();

    /// <summary>The mesh of <paramref name="asset"/>, copied: what was there before is replaced.</summary>
    public void Set(AssetId asset, ReadOnlySpan<Vector3> vertices, ReadOnlySpan<uint> indices)
    {
        if (asset.IsNone) throw new ArgumentException("a mesh is kept under an asset", nameof(asset));
        _meshes[asset] = Copied(vertices, indices);
    }

    /// <summary>The mesh of <paramref name="entity"/>'s collider, copied, whatever <see cref="Collider3D.Mesh"/> says, which stays as it is:
    /// for a shape that is worked out while the game runs, and is no part of a saved scene. It is let go of with the entity.</summary>
    public void Set(EntityId entity, ReadOnlySpan<Vector3> vertices, ReadOnlySpan<uint> indices)
    {
        if (!World.Entities.IsAlive(entity)) throw new ArgumentException("a mesh is kept for a living entity", nameof(entity));
        _own[entity] = Copied(vertices, indices);
    }

    private Held Copied(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<uint> indices)
    {
        if (indices.Length % 3 != 0) throw new ArgumentException("three indices a triangle", nameof(indices));
        foreach (var index in indices)
            if (index >= (uint)vertices.Length) throw new ArgumentException($"index {index} is past the last of {vertices.Length} corners", nameof(indices));
        return new Held(vertices.ToArray(), indices.ToArray(), ++_lastStamp);
    }

    public bool Remove(AssetId asset) => _meshes.Remove(asset);

    /// <summary>Lets go of the entity's own mesh: its collider is made from what it says again.</summary>
    public bool Remove(EntityId entity) => _own.Remove(entity);

    /// <summary>The mesh a collider on <paramref name="entity"/> is made from: the entity's own, and else the one it says.</summary>
    public bool TryGet(EntityId entity, in Collider3D collider, out Held mesh) =>
        (_own.Count > 0 && _own.TryGetValue(entity, out mesh)) || TryGet(collider.Mesh, out mesh);

    /// <summary>The mesh of <paramref name="asset"/>, from the file it is a part of the first time it is asked for.</summary>
    public bool TryGet(AssetId asset, out Held mesh)
    {
        if (_meshes.TryGetValue(asset, out mesh)) return true;
        if (asset.IsNone || _shapes.Find is null || !_notThere.Add(asset)) return false;
        if (_shapes.Find(asset) is not { } shape)
        {
            Log.Warning($"Mesh '{asset}' of a collider does not exist.");
            return false;
        }
        _meshes[asset] = mesh = new Held(shape.Vertices, shape.Indices, ++_lastStamp);
        return true;
    }

    public int Count => _meshes.Count + _own.Count;

    protected override void OnFrameEnd()
    {
        if (_own.Count == 0 || _sweptAt == World.Entities.Structure) return;
        _sweptAt = World.Entities.Structure;
        foreach (var entity in _own.Keys)
            if (!World.Entities.IsAlive(entity)) _dead.Add(entity);
        foreach (var entity in _dead) _own.Remove(entity);
        _dead.Clear();
    }
}
