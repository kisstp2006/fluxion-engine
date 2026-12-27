// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;

// The bake clips polygons on the stack for every cell, and writes every corner before it reads it.
[module: SkipLocalsInit]

namespace Fluxion.Plugins.Navigation;

/// <summary>Agents finding their way in the 3D world. Turned on by <c>"Navigation"</c> in <c>plugins.enabled</c>; a
/// world's <see cref="NavigationWorld3D"/> is its map, its agents and its bakes.</summary>
[Plugin("Navigation", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Navigation meshes baked from the 3D world's colliders, paths across them and agents that follow them and keep out of each other's way.")]
[DependsOn(typeof(Physics3DPlugin))]
public sealed class NavigationPlugin : GamePlugin;

/// <summary>Reads <c>.navmesh</c> files: what a region's mesh handle loads.</summary>
public sealed class NavigationMeshLoader : ResourceLoader<NavigationMesh, NavigationMesh>
{
    public override IReadOnlyList<string> Endings => [NavigationMesh.Extension];
    public override bool Reloads(string part) => part.Length == 0;

    protected override NavigationMesh Decode(byte[] bytes, string path) => NavigationMesh.Read(bytes);

    protected override NavigationMesh Create(NavigationMesh decoded, string path) => decoded;
}

/// <summary>Makes navigation meshes loadable and gives each world's navigation the resources and files it bakes into, and the
/// project's <see cref="NavigationSettings"/>.</summary>
public sealed class NavigationMeshes : GameService
{
    private readonly GameApplication _application;
    private readonly NavigationSettings _settings;

    public NavigationMeshes(GameApplication application, NavigationSettings settings)
    {
        _application = application;
        _settings = settings;
        application.Resources.AddLoader(new NavigationMeshLoader());
    }

    protected override void WorldMade(GameWorld world)
    {
        var navigation = world.ModuleOrAdd<NavigationWorld3D>();
        navigation.Resources = _application.Resources;
        navigation.Files = _application.Files;
        navigation.Settings = new NavigationMapSettings { EdgeMargin = _settings.EdgeMargin, EdgeHeightMargin = _settings.EdgeHeightMargin, JumpSearch = _settings.JumpSearch };
        navigation.RefindSeconds = _settings.RefindSeconds;
        navigation.ObstacleMoveDistance = _settings.ObstacleMoveDistance;
        navigation.RoundSides = _settings.RoundSides;
        navigation.AddGeometrySource(new NavigationMeshSource3D(_application.Resources));
    }
}

/// <summary>Each agent with avoidance given the velocity that keeps out of the others' way, after the game's own fixed
/// systems said what they want and before the physics moves them.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineLast)]
[RunBefore(typeof(StepPhysics3D))]
public sealed class AvoidNavigation3D : GameSystem
{
    private NavigationWorld3D _navigation = null!;

    protected override void OnAdded() => _navigation = World.ModuleOrAdd<NavigationWorld3D>();

    protected override void Update()
    {
        if (!World.Paused) _navigation.Avoid(Time.Delta);
    }
}
