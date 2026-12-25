// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>Moving and grabbing in a headset. Turned on by <c>"XRInteraction"</c> in <c>plugins.enabled</c>: the play space
/// moves by an <see cref="XrLocomotion3D"/> beside its <see cref="XrOrigin3D"/>, and a controller with an
/// <see cref="XrGrabber3D"/> picks up bodies that have an <see cref="XrGrabbable3D"/>.</summary>
[Plugin("VR moving and grabbing", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Walking, teleporting and turning with a headset's controllers, and grabbing and throwing things with 3D physics bodies.")]
[DependsOn(typeof(XRPlugin))]
[DependsOn(typeof(Physics3DPlugin))]
public sealed class XRInteractionPlugin : GamePlugin;

/// <summary>Gives each world the arc a teleport is aimed with, whose meshes are the game's resources.</summary>
public sealed class XrInteractionService(GameApplication application) : GameService
{
    protected override void WorldMade(GameWorld world) => world.AddSystem(new DrawTeleport3D(application.Resources));
}
