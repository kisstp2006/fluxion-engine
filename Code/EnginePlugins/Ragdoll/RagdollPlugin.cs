// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Animation.Avatars;
using Fluxion.Core.Plugins;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics3D;

namespace Fluxion.Plugins.Ragdoll;

/// <summary>Characters that go limp. Turned on by <c>"Ragdoll"</c> in <c>plugins.enabled</c>: a <see cref="Ragdoll3D"/>
/// beside a skeleton or on an avatar's root hands its bones to the physics while it is active.</summary>
[Plugin("Ragdolls", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "A character's bones as physics bodies on joints while it is limp, and back to its animation after.")]
[DependsOn(typeof(Physics3DPlugin))]
[DependsOn(typeof(AnimationPlugin))]
public sealed class RagdollPlugin : GamePlugin;

/// <summary>A character that can go limp: beside its <c>Skeleton3D</c>, or on the root of an avatar, whose rig says which
/// bones are a person's and so how far each joint turns. Any other skeleton's bones swing alike, as far as it says.</summary>
[Component(Name = "Ragdoll3D", SnakeCaseFields = true)]
public struct Ragdoll3D
{
    /// <summary>Limp: the physics moves the bones. Turned off, they go back to what the animation says.</summary>
    public bool Active;
    /// <summary>How fast it moves as it goes limp, in metres a second: what it ran at, or what hit it.</summary>
    public Vector3 Velocity;
    /// <summary>How many seconds the bones take to go back to the animation.</summary>
    public float Recovery = 0.3f;
    public float Density = 1;
    public float Friction = 0.6f;
    /// <summary>How much of its speed and of its spin a bone loses a second.</summary>
    public float LinearDamp = 0.05f, AngularDamp = 2;
    /// <summary>For a skeleton that is no person's: how far each bone swings about the way it points at rest, and twists about
    /// itself.</summary>
    [Unit("°"), Range(0, MathF.PI)] public float Swing = MathF.PI / 4, Twist = MathF.PI / 6;
    /// <summary>For such a skeleton too: how thick a bone's body is, its radius as a share of its length, and the shortest bone that
    /// gets one, as a share of the skeleton's longest.</summary>
    [Range(0.01, 1)] public float Thickness = 0.2f;
    [Range(0, 1)] public float ShortestBone = 0.15f;
    /// <summary>The layers its bodies are on, and the layers they meet.</summary>
    [LayersOf(Core.Project.LayerKind.Physics3D)] public uint CollisionLayer = 1, CollisionMask = 1;

    public Ragdoll3D() { }
}

/// <summary>On each body of a limp character: whose it is, and which bone.</summary>
[Component(Name = "PhysicalBone3D", SnakeCaseFields = true)]
public struct PhysicalBone3D
{
    /// <summary>The entity with the <see cref="Ragdoll3D"/>.</summary>
    public EntityId Character;
    /// <summary>The bone's place in its skeleton.</summary>
    public int Bone;
}

/// <summary>Puts limp characters' bones where their bodies are, after the animations and the game, and before what swings
/// on an avatar and the frame.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst)]
[RunBefore(typeof(AnimateAvatars))]
public sealed class PoseRagdolls : GameSystem
{
    private Ragdolls3D _ragdolls = null!;

    protected override void OnAdded() => _ragdolls = World.ModuleOrAdd<Ragdolls3D>();

    protected override void Update() => _ragdolls.Update(Time.Delta, Time.Alpha);
}
