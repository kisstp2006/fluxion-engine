// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Fluxion.Ecs;
using Fluxion.Plugins.DebugDraw;

namespace Fluxion.Plugins.Navigation;

/// <summary>The navigation's debug view: each region's polygons where its entity is, their edges a little above the
/// floor so the floor does not hide them. Nothing without the DebugDraw plugin.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
public sealed class DrawNavigationViews3D : GameSystem
{
    /// <summary>How far above the floor the edges are drawn, in metres.</summary>
    private const float Lift = 0.02f;
    private static readonly Color EdgeColour = Color.Rgba(0.2f, 0.75f, 1, 0.9f);

    private NavigationWorld3D _navigation = null!;
    private Transforms3D _transforms = null!;
    private DebugDrawing? _debug;
    private readonly Vector3[] _corners = new Vector3[NavigationMesh.MaxVertices];

    protected override void OnAdded()
    {
        _navigation = World.ModuleOrAdd<NavigationWorld3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
    }

    protected override void Update()
    {
        if (_debug is null)
        {
            // Made with the world by the DebugDraw plugin, when it is on: looked for until it is there.
            if (!World.TryGetModule<DebugDrawing>(out var found)) return;
            _debug = found;
        }
        if (!_debug.Visible || !_debug.Views.Navigation) return;
        var pen = _debug.World3D;
        foreach (var chunk in World.Entities.Query<NavigationRegion3D>())
        {
            var regions = chunk.Column<NavigationRegion3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < regions.Length; row++)
            {
                if (_navigation.MeshOf(regions[row]) is not { } mesh) continue;
                var matrix = _transforms.TryWorldTransform(entities[row], out var placed) ? placed.Matrix : Matrix4x4.Identity;
                for (var polygon = 0u; polygon < mesh.Polygons.Length; polygon++)
                {
                    var count = mesh.Polygons[polygon].Count;
                    for (var corner = 0; corner < count; corner++)
                        _corners[corner] = Vector3.Transform(mesh.Corner(polygon, corner), matrix) + Vector3.UnitY * Lift;
                    pen.Polygon(_corners.AsSpan(0, count), EdgeColour);
                }
            }
        }
    }
}
