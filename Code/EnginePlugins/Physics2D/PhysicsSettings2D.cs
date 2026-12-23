// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Physics2D;

/// <summary>What every 2D world's physics starts with; a world changes its own on <see cref="PhysicsWorld2D"/>.</summary>
[ProjectSettings("physics_2d", Label = "2D physics")]
public sealed class PhysicsSettings2D
{
    /// <summary>Which way and how hard things fall, in units a second each second: y is down.</summary>
    public Vector2 Gravity = new(0, PhysicsWorld2D.DefaultGravity);
    /// <summary>What a body with no damp of its own loses of its speed and its spin a second.</summary>
    public float DefaultLinearDamp = PhysicsWorld2D.DefaultLinearDampValue, DefaultAngularDamp = PhysicsWorld2D.DefaultAngularDampValue;
}

/// <summary>Gives each new world the project's physics.</summary>
internal sealed class StartPhysics2D(PhysicsSettings2D settings) : GameService
{
    protected override void WorldMade(GameWorld world)
    {
        var physics = world.ModuleOrAdd<PhysicsWorld2D>();
        (physics.Gravity, physics.DefaultLinearDamp, physics.DefaultAngularDamp) = (settings.Gravity, settings.DefaultLinearDamp, settings.DefaultAngularDamp);
    }
}
