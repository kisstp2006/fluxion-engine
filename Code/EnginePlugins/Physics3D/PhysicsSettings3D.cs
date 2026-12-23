// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Physics3D;

/// <summary>What every 3D world's physics starts with; a world changes its own on <see cref="PhysicsWorld3D"/>.</summary>
[ProjectSettings("physics_3d", Label = "3D physics")]
public sealed class PhysicsSettings3D
{
    /// <summary>Which way and how hard things fall, in metres a second each second: y is up.</summary>
    public Vector3 Gravity = new(0, -PhysicsWorld3D.DefaultGravity, 0);
    /// <summary>What a body with no damp of its own loses of its speed and its spin a second.</summary>
    public float DefaultLinearDamp = PhysicsWorld3D.DefaultLinearDampValue, DefaultAngularDamp = PhysicsWorld3D.DefaultAngularDampValue;
}

/// <summary>Gives each new world the project's physics.</summary>
internal sealed class StartPhysics3D(PhysicsSettings3D settings) : GameService
{
    protected override void WorldMade(GameWorld world)
    {
        var physics = world.ModuleOrAdd<PhysicsWorld3D>();
        (physics.Gravity, physics.DefaultLinearDamp, physics.DefaultAngularDamp) = (settings.Gravity, settings.DefaultLinearDamp, settings.DefaultAngularDamp);
    }
}
