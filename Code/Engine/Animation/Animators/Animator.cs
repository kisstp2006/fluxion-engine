// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Animators;

/// <summary>When an animator off screen or far away is updated.</summary>
public enum AnimatorCulling : byte
{
    /// <summary>Every frame, wherever it is.</summary>
    AlwaysAnimate,
    /// <summary>Off screen its states go on but nothing is posed; far away, it is updated every second or fourth frame.</summary>
    CullUpdateTransforms,
    /// <summary>Off screen nothing goes on at all; far away, it is updated every second or fourth frame.</summary>
    CullCompletely,
}

/// <summary>What is done with how the base layer's clips move the character's root: its hips, or its
/// <see cref="Animator.RootBone"/>.</summary>
public enum RootMotionMode : byte
{
    /// <summary>The root moves as the clips say, the entity stays.</summary>
    Off,
    /// <summary>The root's way across the ground moves the entity's <c>Transform3D</c>; the root keeps its place.</summary>
    Transform,
    /// <summary>The root's way across the ground is the velocity of the entity's <c>CharacterBody3D</c>, which a
    /// move and slide then takes, colliding; its turn turns the entity.</summary>
    Character,
}

/// <summary>The four ends of a person's limbs an IK goal moves.</summary>
public enum AvatarGoal : byte { LeftFoot, RightFoot, LeftHand, RightHand }

/// <summary>
/// Plays an <see cref="AnimatorController"/> on its entity and the ones under it, as a Unity animator does: its
/// parameters, set by scripts and graphs, take its layers' state machines from state to state, and each frame every
/// layer's states are posed on the job threads, each over those before it. Its tracks are found from its entity as an
/// <see cref="Players.AnimationPlayer"/>'s are; set parameters, play states and read where it is through the
/// operations on <c>Component&lt;Animator&gt;</c>.
/// <para>A frame each layer advances its state, then takes at most one transition, so a state it goes to plays from
/// the next frame; a <c>Play</c> or <c>CrossFade</c> asked for is taken as the next frame starts. A bone that no state
/// moves any more goes back to its rest, but a component's field has no rest: it keeps what was last put in it, as Unity
/// does with Write Defaults off, so the states that should put it back key it.</para>
/// </summary>
[Component(Name = "Animator", SnakeCaseFields = true)]
[GraphNode("Animations by states", "Animation", Icon = "branch", Words = "animator")]
public struct Animator
{
    /// <summary>What it plays: an <c>.animator</c> controller, or an override controller.</summary>
    public Handle<AnimatorController> Controller;
    /// <summary>Faster above one, slower below.</summary>
    public float Speed = 1;
    /// <summary>Held where it is while on.</summary>
    public bool Paused;
    public AnimatorCulling Culling;
    /// <summary>Whether it is on screen: what a renderer, or the game, says; off screen it is culled as
    /// <see cref="Culling"/> says.</summary>
    public bool Visible = true;
    public RootMotionMode RootMotion;
    /// <summary>Whether the root's turn about the up axis turns the entity too, with root motion on.</summary>
    public bool RootRotation;
    /// <summary>The bone root motion is taken from, by its name's number in <see cref="Clips.AnimationNames"/>: none
    /// for a person's hips.</summary>
    public int RootBone;
    /// <summary>How far its head turns at most toward where it looks, in radians: 80 degrees, about as far as a person's.</summary>
    [Unit("°"), Range(0, MathF.PI)] public float MaxHeadTurn = MathF.PI * 4 / 9;
    /// <summary>Its place among the animators' runtimes, kept by them: none before its first frame.</summary>
    [Browsable(false)] public int Slot;

    public Animator() { }

    /// <summary>An animator of <paramref name="controller"/>.</summary>
    public static Animator Of(Handle<AnimatorController> controller) => new() { Controller = controller };

    /// <summary>A layer of an animator went into a state, as a transition to it began, or as it started.</summary>
    [GraphNode("The animator comes into a state", "Animation", Icon = "branch", Words = "entered")]
    [Message] public readonly record struct StateEntered(int Layer, int State);

    /// <summary>A layer of an animator left a state, as a transition from it ended.</summary>
    [GraphNode("The animator leaves a state", "Animation", Icon = "branch", Words = "exited")]
    [Message] public readonly record struct StateExited(int Layer, int State);

    /// <summary>A layer of an animator began a transition from one state to another.</summary>
    [GraphNode("The animator goes over to a state", "Animation", Icon = "branch", Words = "transition started blend")]
    [Message] public readonly record struct TransitionStarted(int Layer, int From, int To);

    /// <summary>A layer with the IK pass on was posed: goals set now are reached at the next pass.</summary>
    [GraphNode("Hands and feet are placed", "Animation", Icon = "hand", Words = "ik pass")]
    [Message] public readonly record struct IKPass(int Layer);
}

/// <summary>Where a state behaviour's state is, as it is called.</summary>
public readonly record struct AnimatorStateContext(Entity Entity, AnimatorLayer Layer, AnimatorState State, float NormalizedTime);

/// <summary>
/// C# that runs as a state is entered, played and left, on the game's thread after the frame's pass, as a Unity state
/// machine behaviour does. One is made for each animator: by name, for the names a state's <c>behaviours</c> list,
/// from what <see cref="StateBehaviours.Register"/> was given; or added to one animator's state in code.
/// </summary>
public abstract class StateBehaviour
{
    public virtual void OnStateEnter(in AnimatorStateContext context) { }
    public virtual void OnStateUpdate(in AnimatorStateContext context) { }
    public virtual void OnStateExit(in AnimatorStateContext context) { }
}

/// <summary>What makes the state behaviours a controller names: registered by the game as it starts, so they are made
/// with no reflection.</summary>
public static class StateBehaviours
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, Func<StateBehaviour>> Makers = new(StringComparer.Ordinal);

    /// <summary>What a state's <c>behaviours</c> make for <paramref name="name"/>.</summary>
    public static void Register(string name, Func<StateBehaviour> make)
    {
        lock (Guard) Makers[name] = make;
    }

    /// <summary>A new behaviour of the name, or null for one never registered.</summary>
    public static StateBehaviour? Make(string name)
    {
        Func<StateBehaviour>? make;
        lock (Guard) Makers.TryGetValue(name, out make);
        return make?.Invoke();
    }
}
