// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Physics3D;

/// <summary>The triangles a world's convex and mesh colliders, and its navigation bakes, are made from, by the asset
/// they came from: a model's mesh is found by its id, <c>uid://…#mesh/0</c>, and one made in code is put here. A collider
/// made from one is made again when it changes.
/// <code>
/// world.ModuleOrAdd&lt;CollisionMeshes3D&gt;().Set(rockId, corners, triangles);
/// rock.Add(Collider3D.Convex(rockId));
/// </code></summary>
public sealed class CollisionMeshes3D : WorldModule
{
    /// <summary>A mesh as it is held: its corners, three indices a triangle, and which making of it this is.</summary>
    public readonly record struct Held(Vector3[] Vertices, uint[] Indices, ulong Stamp);

    private readonly Dictionary<AssetId, Held> _meshes = [];
    private readonly HashSet<AssetId> _notThere = [];
    private MeshShapes _shapes = null!;
    private ulong _lastStamp;

    protected override void Initialize() => _shapes = World.ModuleOrAdd<MeshShapes>();

    /// <summary>The mesh of <paramref name="asset"/>, copied: what was there before is replaced.</summary>
    public void Set(AssetId asset, ReadOnlySpan<Vector3> vertices, ReadOnlySpan<uint> indices)
    {
        if (asset.IsNone) throw new ArgumentException("a mesh is kept under an asset", nameof(asset));
        if (indices.Length % 3 != 0) throw new ArgumentException("three indices a triangle", nameof(indices));
        foreach (var index in indices)
            if (index >= (uint)vertices.Length) throw new ArgumentException($"index {index} is past the last of {vertices.Length} corners", nameof(indices));
        _meshes[asset] = new Held(vertices.ToArray(), indices.ToArray(), ++_lastStamp);
    }

    public bool Remove(AssetId asset) => _meshes.Remove(asset);

    /// <summary>The mesh of <paramref name="asset"/>, from the file it is a part of the first time it is asked for.</summary>
    public bool TryGet(AssetId asset, out Held mesh)
    {
        if (_meshes.TryGetValue(asset, out mesh)) return true;
        if (asset.IsNone || _shapes.Find is null || !_notThere.Add(asset)) return false;
        if (_shapes.Find(asset) is not { } shape)
        {
            Log.Warning($"no mesh {asset} for a collider");
            return false;
        }
        _meshes[asset] = mesh = new Held(shape.Vertices, shape.Indices, ++_lastStamp);
        return true;
    }

    public int Count => _meshes.Count;
}
