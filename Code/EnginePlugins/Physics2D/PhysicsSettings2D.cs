// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Physics;

namespace Fluxion.Plugins.Physics2D;

/// <summary>What every 2D world's physics starts with; a world changes its own on <see cref="PhysicsWorld2D"/>.</summary>
[ProjectSettings("physics_2d", Label = "2D physics")]
public sealed class PhysicsSettings2D
{
    /// <summary>Which way and how hard things fall, in units a second each second: y is down.</summary>
    public Vector2 Gravity = new(0, PhysicsWorld2D.DefaultGravity);
    /// <summary>What a body with no damp of its own loses of its speed and its spin a second.</summary>
    public float DefaultLinearDamp = PhysicsWorld2D.DefaultLinearDampValue, DefaultAngularDamp = PhysicsWorld2D.DefaultAngularDampValue;
    /// <summary>How many of the world's units are a metre: what the speeds and lengths below are measured with, but not
    /// <see cref="Gravity"/>. A game drawn in pixels has about a hundred, a new one says so, and one that says nothing has 1.</summary>
    [Usual(1, 200)] public float UnitsPerMetre = 1;

    /// <summary>How many pieces a fixed step is cut into: more keeps tall stacks and long chains stiffer, and takes longer.</summary>
    [Usual(1, 16)] public uint Substeps = 4;
    /// <summary>How deep things that rest on one another sink in: with none, they flicker between touching and not.</summary>
    [Usual(0.001, 0.05), Unit("m")] public float LinearSlop = 0.005f;
    /// <summary>Slower than this, a hit does not bounce.</summary>
    [Usual(0, 5), Unit("m/s")] public float RestitutionThreshold = 1;
    /// <summary>The fastest bodies that are inside one another are pushed apart.</summary>
    [Usual(0, 20), Unit("m/s")] public float MaxPushSpeed = 3;
    /// <summary>The fastest anything goes.</summary>
    [Usual(1, 1000), Unit("m/s")] public float MaxSpeed = 400;
    /// <summary>How stiff the spring is that takes bodies out of one another, and how much of its swing it swallows: 1 is just
    /// enough for none.</summary>
    [Usual(10, 120), Unit("Hz")] public float ContactHertz = 30;
    [Usual(0, 20)] public float ContactDampingRatio = 10;
    /// <summary>The same of the spring that keeps a joint together.</summary>
    [Usual(10, 240), Unit("Hz")] public float JointHertz = 60;
    [Usual(0, 20)] public float JointDampingRatio = 2;
    /// <summary>Whether fast bodies are kept from passing through still ones.</summary>
    public bool EnableContinuous = true;
    /// <summary>Whether bodies that lie still are let rest until something wakes them.</summary>
    public bool EnableSleep = true;
    /// <summary>Slower than this, a body lies still.</summary>
    [Usual(0, 1), Unit("m/s"), UsedWhen(nameof(EnableSleep), "true")] public float SleepThreshold = 0.05f;
    /// <summary>How long what touches must all lie still before it rests.</summary>
    [Usual(0, 5), Unit("s"), UsedWhen(nameof(EnableSleep), "true")] public float TimeToSleep = 0.5f;
    /// <summary>Whether two things meet when each one's mask has the other's layer, or when either one's does.</summary>
    public FilterRule FilterRule = FilterRule.Either;
    /// <summary>What two surfaces that touch make of their frictions, and of their bounces.</summary>
    public Mix FrictionMix = Mix.Minimum, RestitutionMix = Mix.SumClamped;

    /// <summary>As the physics takes them; the gravity is given to it by itself.</summary>
    internal Settings ToWorld() => Settings.Default with
    {
        UnitsPerMetre = UnitsPerMetre, Substeps = Substeps, LinearSlop = LinearSlop, RestitutionThreshold = RestitutionThreshold,
        MaxPushSpeed = MaxPushSpeed, MaxSpeed = MaxSpeed, ContactHertz = ContactHertz, ContactDampingRatio = ContactDampingRatio,
        JointHertz = JointHertz, JointDampingRatio = JointDampingRatio, EnableContinuous = EnableContinuous,
        EnableSleep = EnableSleep, SleepThreshold = SleepThreshold, TimeToSleep = TimeToSleep,
        FilterRule = FilterRule, FrictionMix = FrictionMix, RestitutionMix = RestitutionMix,
    };
}

/// <summary>Gives each new world the project's physics.</summary>
internal sealed class StartPhysics2D(PhysicsSettings2D settings) : GameService
{
    protected override void WorldMade(GameWorld world)
    {
        var physics = world.ModuleOrAdd<PhysicsWorld2D>();
        physics.Settings = settings.ToWorld();
        (physics.Gravity, physics.DefaultLinearDamp, physics.DefaultAngularDamp) = (settings.Gravity, settings.DefaultLinearDamp, settings.DefaultAngularDamp);
    }
}
