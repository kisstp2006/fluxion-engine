// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Animation.Animators;

/// <summary>An animator's operations on the component's handle, for C# scripts and systems: its parameters by the
/// constants the generator writes for its controller, or by name; its states; its layers; its IK goals.
/// <code>
/// var animator = world.Spawn(Animator.Of(controller)).Get&lt;Animator&gt;();
/// animator.SetFloat(GameAnimators.Locomotion.Parameters.Speed, 2.5f);
/// animator.SetTrigger(GameAnimators.Locomotion.Parameters.Jump);
/// if (animator.IsInState(GameAnimators.Locomotion.States.BaseAirborneFall)) { ... }
/// </code>
/// Before the animator's controller is there, what is set is passed over and what is asked is nought.</summary>
public static class AnimatorComponents
{
    private static AnimatorInstance? InstanceOf(Component<Animator> animator) =>
        animator.Entity.World.ModuleOrAdd<AnimatorWorld>().InstanceOf(animator.Entity.Id);

    extension(Component<Animator> animator)
    {
        /// <summary>The runtime it plays by: its parameters, where its layers are, what its last step did.</summary>
        public AnimatorInstance? Runtime => InstanceOf(animator);

        public float GetFloat(AnimatorFloat parameter) => InstanceOf(animator)?.GetFloat(parameter) ?? 0;
        public void SetFloat(AnimatorFloat parameter, float value) => InstanceOf(animator)?.SetFloat(parameter, value);
        public int GetInt(AnimatorInt parameter) => InstanceOf(animator)?.GetInt(parameter) ?? 0;
        public void SetInt(AnimatorInt parameter, int value) => InstanceOf(animator)?.SetInt(parameter, value);
        public bool GetBool(AnimatorBool parameter) => InstanceOf(animator)?.GetBool(parameter) ?? false;
        public void SetBool(AnimatorBool parameter, bool value) => InstanceOf(animator)?.SetBool(parameter, value);
        public void SetTrigger(AnimatorTrigger trigger) => InstanceOf(animator)?.SetTrigger(trigger);
        public void ResetTrigger(AnimatorTrigger trigger) => InstanceOf(animator)?.ResetTrigger(trigger);

        /// <summary>The parameter called <paramref name="name"/>, a number, a whole number, a flag or a trigger, as a
        /// number; nought for none.</summary>
        public float GetValue(string name) => InstanceOf(animator) is { } instance ? instance.ValueAt(instance.ParameterIndex(name)) : 0;

        /// <summary>The parameter called <paramref name="name"/> set: a flag or a trigger on for any number but nought.</summary>
        public void SetValue(string name, float value)
        {
            if (InstanceOf(animator) is { } instance) instance.SetValue(instance.ParameterIndex(name), value);
        }

        public bool IsInState(AnimatorState state, AnimatorLayer layer = default) => InstanceOf(animator)?.IsInState(state, layer) ?? false;
        public AnimatorStateInfo CurrentState(AnimatorLayer layer = default) => InstanceOf(animator)?.CurrentState(layer) ?? AnimatorStateInfo.None;
        public AnimatorStateInfo NextState(AnimatorLayer layer = default) => InstanceOf(animator)?.NextState(layer) ?? AnimatorStateInfo.None;
        public bool IsInTransition(AnimatorLayer layer = default) => InstanceOf(animator)?.IsInTransition(layer) ?? false;
        public float TransitionProgress(AnimatorLayer layer = default) => InstanceOf(animator)?.TransitionProgress(layer) ?? 0;

        public void Play(AnimatorState state, AnimatorLayer layer = default, float normalizedTime = 0) =>
            InstanceOf(animator)?.Play(state, layer, normalizedTime);

        public void CrossFade(AnimatorState state, float seconds, AnimatorLayer layer = default, float normalizedOffset = 0) =>
            InstanceOf(animator)?.CrossFade(state, seconds, layer, normalizedOffset);

        public float LayerWeight(AnimatorLayer layer) => InstanceOf(animator)?.LayerWeight(layer) ?? 0;
        public void SetLayerWeight(AnimatorLayer layer, float weight) => InstanceOf(animator)?.SetLayerWeight(layer, weight);

        public void SetIKPosition(AvatarGoal goal, Vector3 position, float weight) => InstanceOf(animator)?.SetIKPosition(goal, position, weight);
        public void SetIKRotation(AvatarGoal goal, Quaternion rotation, float weight) => InstanceOf(animator)?.SetIKRotation(goal, rotation, weight);
        public void SetLookAt(Vector3 target, float weight) => InstanceOf(animator)?.SetLookAt(target, weight);

        public void AddBehaviour(AnimatorState state, StateBehaviour behaviour) => InstanceOf(animator)?.AddBehaviour(state, behaviour);

        /// <summary>How far the root moved across the ground over the last step, in the entity's space.</summary>
        public Vector3 RootDelta => InstanceOf(animator)?.RootDelta ?? Vector3.Zero;
    }
}

/// <summary>What a script does with an entity's animator: what graphs reach, by names. Its states are named by their
/// path from their layer, <c>Base/Airborne/Fall</c>; its layers by their place, the base layer nought. Its messages,
/// <see cref="Animator.StateEntered"/> and the others, name states by the hash of that path.</summary>
[ScriptApi(Name = "Animator"), GraphNode("", "Animation", Icon = "branch")]
public static class AnimatorEntities
{
    private static AnimatorInstance? InstanceOf(Entity entity) => entity.World.ModuleOrAdd<AnimatorWorld>().InstanceOf(entity.Id);

    /// <summary>The animator's parameter called <paramref name="name"/> set to a number.</summary>
    [GraphNode("Set animator number", Words = "set parameter float speed", IsCommon = true)]
    public static void SetAnimatorFloat(this Entity entity, string name, float value)
    {
        if (InstanceOf(entity) is { } instance) instance.SetValue(instance.ParameterIndex(name), value);
    }

    /// <summary>The animator's parameter called <paramref name="name"/>, as a number; nought for none.</summary>
    [GraphNode("Animator number", Words = "get parameter float")]
    public static float GetAnimatorFloat(this Entity entity, string name) =>
        InstanceOf(entity) is { } instance ? instance.ValueAt(instance.ParameterIndex(name)) : 0;

    /// <summary>The animator's whole-number parameter called <paramref name="name"/> set.</summary>
    [GraphNode("Set animator integer", Words = "set parameter integer")]
    public static void SetAnimatorInt(this Entity entity, string name, int value) => SetAnimatorFloat(entity, name, value);

    [GraphNode("Animator integer", Words = "get parameter integer")]
    public static int GetAnimatorInt(this Entity entity, string name) => (int)GetAnimatorFloat(entity, name);

    /// <summary>The animator's flag called <paramref name="name"/> set.</summary>
    [GraphNode("Set animator boolean", Words = "set parameter bool", IsCommon = true)]
    public static void SetAnimatorBool(this Entity entity, string name, bool value) => SetAnimatorFloat(entity, name, value ? 1 : 0);

    [GraphNode("Animator boolean", Words = "get parameter bool")]
    public static bool GetAnimatorBool(this Entity entity, string name) => GetAnimatorFloat(entity, name) != 0;

    /// <summary>The animator's trigger called <paramref name="name"/> set: the next transition it lets through turns
    /// it off again.</summary>
    [GraphNode("Set animator trigger", Words = "set parameter once jump attack", IsCommon = true)]
    public static void SetAnimatorTrigger(this Entity entity, string name) => SetAnimatorFloat(entity, name, 1);

    [GraphNode("Reset animator trigger", Words = "reset parameter")]
    public static void ResetAnimatorTrigger(this Entity entity, string name) => SetAnimatorFloat(entity, name, 0);

    /// <summary>The state that a script names: by its path from the layer on, or by the one within the layer, which has its number beside it.</summary>
    private static AnimatorState StateAt(AnimatorInstance instance, string path, int layer)
    {
        var state = AnimatorState.Of(path);
        var layers = instance.Graph.Layers;
        return instance.Graph.StateIndex(state.Hash) >= 0 || (uint)layer >= (uint)layers.Length ? state : new(AnimatorHash.Of(layers[layer].Name, path));
    }

    /// <summary>Whether the animator's layer is in the state at <paramref name="path"/>, <c>Airborne/Fall</c> or with the layer's name <c>Base/Airborne/Fall</c>.</summary>
    [GraphNode("Animator is in state", Words = "playing current")]
    public static bool IsInAnimatorState(this Entity entity, string path, int layer) =>
        InstanceOf(entity) is { } instance && instance.IsInState(StateAt(instance, path, layer), new AnimatorLayer(layer));

    /// <summary>How far the animator's layer is through its state: one a cycle.</summary>
    [GraphNode("Animator state time", Words = "time progress")]
    public static float AnimatorStateTime(this Entity entity, int layer) => InstanceOf(entity)?.CurrentState(new AnimatorLayer(layer)).NormalizedTime ?? 0;

    [GraphNode("Animator is in transition", Words = "transition blending")]
    public static bool IsInAnimatorTransition(this Entity entity, int layer) => InstanceOf(entity)?.IsInTransition(new AnimatorLayer(layer)) ?? false;

    /// <summary>The animator's layer goes into the state at <paramref name="path"/> at once.</summary>
    [GraphNode("Play animator state", Words = "play start animation")]
    public static void PlayAnimatorState(this Entity entity, string path, int layer)
    {
        if (InstanceOf(entity) is { } instance) instance.Play(StateAt(instance, path, layer), new AnimatorLayer(layer));
    }

    /// <summary>The animator's layer fades into the state at <paramref name="path"/> over <paramref name="seconds"/>.</summary>
    [GraphNode("Cross-fade to animator state", Words = "cross fade blend animation")]
    public static void CrossFadeAnimatorState(this Entity entity, string path, float seconds, int layer)
    {
        if (InstanceOf(entity) is { } instance) instance.CrossFade(StateAt(instance, path, layer), seconds, new AnimatorLayer(layer));
    }

    [GraphNode("Set animator layer weight", Words = "weight blend")]
    public static void SetAnimatorLayerWeight(this Entity entity, int layer, float weight) =>
        InstanceOf(entity)?.SetLayerWeight(new AnimatorLayer(layer), weight);

    /// <summary>A hand or a foot pulled toward a place in the world: left foot nought, right foot one, left hand two,
    /// right hand three.</summary>
    [GraphNode("Set IK target position", Icon = "hand", Words = "ik position goal")]
    public static void SetAnimatorIKPosition(this Entity entity, int goal, Vector3 position, float weight) =>
        InstanceOf(entity)?.SetIKPosition((AvatarGoal)goal, position, weight);

    /// <summary>The head turned toward a place in the world.</summary>
    [GraphNode("Set character look target", Icon = "eye", Words = "look at head")]
    public static void SetAnimatorLookAt(this Entity entity, Vector3 target, float weight) => InstanceOf(entity)?.SetLookAt(target, weight);
}
