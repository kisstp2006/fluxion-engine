// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Physics2D;

/// <summary>Rigid bodies for the 2D world. Turned on by <c>"Physics2D"</c> in <c>plugins.enabled</c>; a world's
/// <see cref="PhysicsWorld2D"/> is its gravity, its queries and what touched.</summary>
[Plugin("2D physics", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Rigid bodies, colliders, joints, contacts and rays for the 2D world, stepped at the fixed rate.")]
[DependsOn(typeof(Fluxion.Renderer2D.Renderer2DPlugin))]
public sealed class Physics2DPlugin : GamePlugin;

/// <summary>Starts the frame's contacts afresh, and keeps the bodies where the entities are while no step runs.</summary>
[RunIn(Phase.Input, Band = SystemBand.EngineFirst)]
public sealed class BeginPhysicsFrame2D : GameSystem
{
    private PhysicsWorld2D _physics = null!;

    protected override void OnAdded() => _physics = World.ModuleOrAdd<PhysicsWorld2D>();

    protected override void Update()
    {
        _physics.BeginFrame();
        if (Time.Delta == 0 || World.Paused) _physics.Sync();
    }
}

/// <summary>A fixed step of the bodies, after the game's own fixed systems have pushed them.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineLast)]
public sealed class StepPhysics2D : GameSystem
{
    private PhysicsWorld2D _physics = null!;

    protected override void OnAdded() => _physics = World.ModuleOrAdd<PhysicsWorld2D>();

    protected override void Update() => _physics.Step(Time.Delta);
}
