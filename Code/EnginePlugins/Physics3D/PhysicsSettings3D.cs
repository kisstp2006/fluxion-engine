// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Physics3D;

namespace Fluxion.Plugins.Physics3D;

/// <summary>What every 3D world's physics starts with; a world changes its own on <see cref="PhysicsWorld3D"/>.</summary>
[ProjectSettings("physics_3d", Label = "3D physics")]
public sealed class PhysicsSettings3D
{
    /// <summary>Which way and how hard things fall, in metres a second each second: y is up.</summary>
    public Vector3 Gravity = new(0, -PhysicsWorld3D.DefaultGravity, 0);
    /// <summary>What a body with no damp of its own loses of its speed and its spin a second.</summary>
    public float DefaultLinearDamp = PhysicsWorld3D.DefaultLinearDampValue, DefaultAngularDamp = PhysicsWorld3D.DefaultAngularDampValue;

    /// <summary>How many pieces a fixed step is cut into: more keeps tall stacks and long chains stiffer, and takes longer.</summary>
    [Usual(1, 16)] public uint Substeps = 4;
    /// <summary>How deep things that rest on one another sink in: with none, they flicker between touching and not.</summary>
    [Usual(0.001, 0.05), Unit("m")] public float LinearSlop = 0.005f;
    /// <summary>How far apart two things may be and still be seen to touch by the next step: what stops a fast one at a surface.</summary>
    [Usual(0.01, 0.5), Unit("m")] public float SpeculativeDistance = 0.04f;
    /// <summary>How far a moving thing's box reaches past it while things near one another are looked for: more has fewer boxes
    /// moved each step, and more pairs looked at.</summary>
    [Usual(0.01, 1), Unit("m")] public float AabbMargin = 0.1f;
    /// <summary>Slower than this, a hit does not bounce.</summary>
    [Usual(0, 5), Unit("m/s")] public float RestitutionThreshold = 1;
    /// <summary>The fastest bodies that are inside one another are pushed apart.</summary>
    [Usual(0, 20), Unit("m/s")] public float MaxPushSpeed = 3;
    /// <summary>The fastest anything goes.</summary>
    [Usual(1, 1000), Unit("m/s")] public float MaxSpeed = 100;
    /// <summary>How stiff the spring is that takes bodies out of one another, and how much of its swing it swallows: 1 is just
    /// enough for none.</summary>
    [Usual(10, 120), Unit("Hz")] public float ContactHertz = 30;
    [Usual(0, 20)] public float ContactDampingRatio = 10;
    /// <summary>The same of the spring that keeps a joint together.</summary>
    [Usual(10, 240), Unit("Hz")] public float JointHertz = 60;
    [Usual(0, 20)] public float JointDampingRatio = 2;
    /// <summary>The fastest a joint past its limit is turned back.</summary>
    [Unit("°/s")] public float MaxLimitTurn = 4;
    /// <summary>Whether bodies that lie still are let rest until something wakes them.</summary>
    public bool EnableSleep = true;
    /// <summary>Slower than both, a body lies still.</summary>
    [Usual(0, 1), Unit("m/s"), UsedWhen(nameof(EnableSleep), "true")] public float SleepThreshold = 0.05f;
    [Unit("°/s"), UsedWhen(nameof(EnableSleep), "true")] public float AngularSleepThreshold = 0.05f;
    /// <summary>How long what touches must all lie still before it rests.</summary>
    [Usual(0, 5), Unit("s"), UsedWhen(nameof(EnableSleep), "true")] public float TimeToSleep = 0.5f;
    /// <summary>Whether two things meet when each one's mask has the other's layer, or when either one's does.</summary>
    public FilterRule FilterRule = FilterRule.Either;
    /// <summary>What two surfaces that touch make of their frictions, and of their bounces.</summary>
    public Mix FrictionMix = Mix.Minimum, RestitutionMix = Mix.SumClamped;

    /// <summary>As the physics takes them; the gravity is given to it by itself.</summary>
    internal Settings ToWorld() => Settings.Default with
    {
        Substeps = Substeps, LinearSlop = LinearSlop, SpeculativeDistance = SpeculativeDistance, AabbMargin = AabbMargin,
        RestitutionThreshold = RestitutionThreshold, MaxPushSpeed = MaxPushSpeed, MaxSpeed = MaxSpeed, ContactHertz = ContactHertz,
        ContactDampingRatio = ContactDampingRatio, JointHertz = JointHertz, JointDampingRatio = JointDampingRatio, MaxLimitTurn = MaxLimitTurn,
        EnableSleep = EnableSleep, SleepThreshold = SleepThreshold, AngularSleepThreshold = AngularSleepThreshold, TimeToSleep = TimeToSleep,
        FilterRule = FilterRule, FrictionMix = FrictionMix, RestitutionMix = RestitutionMix,
    };
}

/// <summary>Gives each new world the project's physics.</summary>
internal sealed class StartPhysics3D(PhysicsSettings3D settings) : GameService
{
    protected override void WorldMade(GameWorld world)
    {
        var physics = world.ModuleOrAdd<PhysicsWorld3D>();
        physics.Settings = settings.ToWorld();
        (physics.Gravity, physics.DefaultLinearDamp, physics.DefaultAngularDamp) = (settings.Gravity, settings.DefaultLinearDamp, settings.DefaultAngularDamp);
    }
}
