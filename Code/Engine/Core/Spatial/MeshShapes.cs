// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>A mesh's triangles alone: its corners, and three indices a triangle.</summary>
public readonly record struct MeshShape(Vector3[] Vertices, uint[] Indices);

/// <summary>Where a world's meshes are found by their ids by what needs their shape and not their look, a collider: the
/// plugin that reads models says how.</summary>
public sealed class MeshShapes : WorldModule
{
    /// <summary>The shape of the mesh an id names; null for one that is no mesh, or not there.</summary>
    public Func<AssetId, MeshShape?>? Find { get; set; }

    protected override void Initialize() { }
}
