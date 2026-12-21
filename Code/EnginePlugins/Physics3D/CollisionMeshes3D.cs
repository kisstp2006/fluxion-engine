// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Physics3D;

/// <summary>The triangles a world's convex and mesh colliders, and its navigation bakes, are made from, by the asset
/// they came from. What loads a model puts its meshes here; a collider made from one is made again when it changes.
/// <code>
/// world.ModuleOrAdd&lt;CollisionMeshes3D&gt;().Set(rockId, corners, triangles);
/// rock.Add(Collider3D.Convex(rockId));
/// </code></summary>
public sealed class CollisionMeshes3D : WorldModule
{
    /// <summary>A mesh as it is held: its corners, three indices a triangle, and which making of it this is.</summary>
    public readonly record struct Held(Vector3[] Vertices, uint[] Indices, ulong Stamp);

    private readonly Dictionary<AssetId, Held> _meshes = [];
    private ulong _lastStamp;

    protected override void Initialize() { }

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

    public bool TryGet(AssetId asset, out Held mesh) => _meshes.TryGetValue(asset, out mesh);

    public int Count => _meshes.Count;
}
