// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Csg;

/// <summary>Solids joined, cut and met in the scene. Turned on by <c>"Csg"</c> in <c>plugins.enabled</c>: a
/// <see cref="CsgShape3D"/> and those under it are one mesh.</summary>
[Plugin("CSG shapes", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Boxes, cylinders, balls, outlines and closed meshes joined, cut and met in the scene: walls with doors, arches, pillars.")]
[DependsOn(typeof(Renderer3DPlugin))]
[DependsOn(typeof(Physics3DPlugin))]
public sealed class CsgPlugin : GamePlugin;

/// <summary>Gives each world its <see cref="CsgShapes3D"/>.</summary>
public sealed class CsgService(GameApplication application) : GameService
{
    protected override void WorldMade(GameWorld world) => world.ModuleOrAdd<CsgShapes3D>().Resources = application.Resources;
}

/// <summary>Makes the shapes' meshes before physics steps, so that the first step already finds them.</summary>
[RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunBefore(typeof(BeginPhysicsFrame3D))]
public sealed class MakeCsgShapesToCollide3D : GameSystem
{
    protected override void Update() => World.Module<CsgShapes3D>().MakeChanged();
}

/// <summary>Makes again what the game changed this frame, so that it is drawn as it now is.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
[RunsStill]
public sealed class MakeCsgShapesToDraw3D : GameSystem
{
    protected override void Update() => World.Module<CsgShapes3D>().MakeChanged();
}
