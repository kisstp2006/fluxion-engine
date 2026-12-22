// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Navigation;

/// <summary>What the 3D renderer draws, for regions to bake from: the triangles of every visible
/// <see cref="MeshInstance3D"/> in a region's reach. A mesh is a surface, not a solid, however closed it is. What moves is
/// left out, and so is what bones bend.</summary>
public sealed class NavigationMeshSource3D(ResourceManager resources) : INavigationGeometrySource
{
    private const int Corners = 3;

    public void Gather(GameWorld world, EntityId region, NavigationScope3D scope, Matrix4x4 toRegion, NavigationBakeInput input)
    {
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var instances = chunk.Column<MeshInstance3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < instances.Length; row++)
            {
                var entity = entities[row];
                if (!instances[row].Visible || !NavigationGeometry3D.InScope(world.Tree, entity, region, scope) || NavigationGeometry3D.Moves(world, entity)) continue;
                if (resources.Get(instances[row].Mesh) is not { Skinned: false } mesh || !transforms.TryWorldTransform(entity, out var placed)) continue;
                Add(mesh, placed.Matrix * toRegion, input);
            }
        }
    }

    private static void Add(Mesh3D mesh, Matrix4x4 toRegion, NavigationBakeInput input)
    {
        var mirrored = toRegion.GetDeterminant() < 0;
        var first = (uint)input.Vertices.Count;
        foreach (var position in mesh.Positions) input.AddVertex(Vector3.Transform(position, toRegion));
        var indices = mesh.Indices;
        for (var at = 0; at + Corners <= indices.Length; at += Corners) input.AddTriangle(first, indices[at], indices[at + 1], indices[at + 2], mirrored);
    }
}
