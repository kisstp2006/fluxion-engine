// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Animators;

/// <summary>Where a layer of an animator is in one of its states: the state, how far through it (one a cycle, on past
/// one as it goes round), how long a cycle lasts, and its tag.</summary>
public readonly record struct AnimatorStateInfo(int Index, int Hash, string Name, string Path, float NormalizedTime, float Length, float Speed, int Tag)
{
    public static AnimatorStateInfo None => new(-1, 0, "", "", 0, 0, 0, 0);

    public bool IsNone => Index < 0;

    /// <summary>Whether the state is called <paramref name="name"/>, or has the path from its layer.</summary>
    public bool IsName(string name) => Name == name || Path == name;

    public bool IsTag(string tag) => Tag != 0 && Tag == AnimatorHash.Of(tag);
}

/// <summary>Which transition a layer of an animator is in, as its controller's file lists it.</summary>
/// <param name="From">The path of the state whose transition it is, or of the machine where it goes from any state.</param>
/// <param name="Place">Its place in that list, from nought.</param>
public readonly record struct AnimatorTransitionInfo(string From, bool IsFromAny, int Place)
{
    public static AnimatorTransitionInfo None => new("", false, -1);

    public bool IsNone => Place < 0;
}

/// <summary>What a step of an animator did that is told on the game's thread once the pass is done.</summary>
internal enum HappeningKind : byte { Entered, Exited, TransitionStarted, ClipEvent }

internal readonly record struct Happening(HappeningKind Kind, int Layer, int State, int Other, ClipEvent Event);

/// <summary>What a script asked a layer to play, done at its next step.</summary>
internal enum LayerRequest : byte { None, Play, CrossFade }

/// <summary>Where one layer of an animator is: its state and how far through it, the state a transition goes to and
/// how far it has gone, the clips each plays as its trees weigh them now, and what it showed as a transition was cut
/// into.</summary>
internal sealed class LayerRun(int mostLeaves)
{
    public const int NoTransition = -1;
    /// <summary>The transition a script's cross-fade made, kept in <see cref="Asked"/>.</summary>
    public const int AskedTransition = -2;

    public int Current = -1;
    public float CurrentTime;
    public float CurrentWas;
    /// <summary>Seconds a cycle of the current state lasts at its speed of one.</summary>
    public float CurrentLength = 1;
    public bool CurrentFresh;
    public Leaf[] CurrentLeaves = new Leaf[mostLeaves];
    public int CurrentCount;

    public int Next = -1;
    public float NextTime;
    public float NextWas;
    public float NextLength = 1;
    public bool NextFresh;
    public Leaf[] NextLeaves = new Leaf[mostLeaves];
    public int NextCount;

    public int Transition = NoTransition;
    public TransitionDefinition Asked;
    public float Elapsed;
    public float Duration;
    /// <summary>Whether what it goes from is <see cref="Snapshot"/>: what it showed as a transition was cut into.</summary>
    public bool Frozen;
    public bool SnapshotTaken;
    public readonly Pose Snapshot = new();
    public float Weight;

    public LayerRequest Request;
    public int RequestedState;
    public float RequestedTime;
    public float RequestedDuration;
    public bool RequestedFixed;

    public float Progress => Next >= 0 && Duration > 0 ? Math.Clamp(Elapsed / Duration, 0, 1) : 0;

    /// <summary>The next state's place and clips made the current's.</summary>
    public void NextBecomesCurrent()
    {
        Current = Next;
        CurrentTime = NextTime;
        CurrentWas = NextWas;
        CurrentLength = NextLength;
        CurrentFresh = NextFresh;
        (CurrentLeaves, NextLeaves) = (NextLeaves, CurrentLeaves);
        CurrentCount = NextCount;
        Next = -1;
        NextCount = 0;
    }
}

/// <summary>
/// One animator as it plays: its parameters' values, where each layer's state machine is, the clips its rig has bound,
/// and what its last steps did. Made on the game's thread when its animator is first played or asked something; its
/// clips are bound there between passes, and stepped and posed on the job threads, one job an animator.
/// </summary>
public sealed partial class AnimatorInstance
{
    private readonly float[] _values;
    private readonly LayerRun[] _layers;
    private readonly List<Happening> _happenings = [];
    private readonly MaskCache?[] _masks;
    private readonly List<StateBehaviour>?[] _behaviours;
    private readonly int[] _hops = new int[MostHops];
    private int _hopCount;
    private ClipBinding?[] _bindings = [];
    private ClipBinding?[] _mirroredBindings = [];
    private AnimationClip?[] _clips = [];
    private int _boundVersion = -1;
    private int _posesSeen = -1;
    private readonly SkeletonPoses _poses;

    internal AnimatorInstance(GameWorld world, EntityId entity, Handle<AnimatorController> handle, ControllerRuntime runtime, SkeletonPoses poses,
                              ResourceManager? resources)
    {
        Entity = entity;
        Handle = handle;
        Runtime = runtime;
        _poses = poses;
        Rig = new AnimationRig(world, poses, resources, entity);
        var graph = runtime.Graph;
        _values = new float[graph.Parameters.Length];
        for (var at = 0; at < _values.Length; at++) _values[at] = graph.Parameters[at].Default;
        _layers = new LayerRun[graph.Layers.Length];
        for (var at = 0; at < _layers.Length; at++) _layers[at] = new LayerRun(graph.MostLeaves) { Weight = at == 0 ? 1 : graph.Layers[at].Weight };
        _masks = new MaskCache?[graph.Layers.Length];
        _behaviours = new List<StateBehaviour>?[graph.States.Length];
        for (var state = 0; state < graph.States.Length; state++)
            foreach (var name in graph.States[state].Behaviours)
                if (StateBehaviours.Make(name) is { } made) (_behaviours[state] ??= []).Add(made);
                else Core.Diagnostics.Log.Warning($"{graph.Source}: State behaviour '{name}' is not registered.");
        if (graph.UsesInertialization) _inertia = new Inertializer();
        MakeIk();
    }

    /// <summary>The entity it plays on: its tracks' targets are found from it.</summary>
    public EntityId Entity { get; }
    public Handle<AnimatorController> Handle { get; }
    internal ControllerRuntime Runtime { get; }
    internal AnimationRig Rig { get; private set; }
    /// <summary>The controller the animator names.</summary>
    public AnimatorController Controller => Runtime.Asset;
    /// <summary>The graph it plays: the controller's, or an override controller's base's.</summary>
    public AnimatorController Graph => Runtime.Graph;
    internal int Slot { get; set; }
    internal int SeenFrame { get; set; }
    /// <summary>Seconds it has not been stepped yet, while culling steps it less often.</summary>
    internal float Owed { get; set; }
    internal float StepDelta { get; set; }
    /// <summary>Seconds of the game a step covers, at any speed: what root motion turns into a velocity over.</summary>
    internal float FrameSeconds { get; set; }
    internal bool PoseNow { get; set; }
    internal List<Happening> Happenings => _happenings;
    internal ReadOnlySpan<LayerRun> Layers => _layers;

    public int LayerCount => _layers.Length;

    // Parameters.

    public float GetFloat(AnimatorFloat parameter) => ValueAt(parameter.Index);
    public void SetFloat(AnimatorFloat parameter, float value) => SetValue(parameter.Index, value);
    public int GetInt(AnimatorInt parameter) => (int)ValueAt(parameter.Index);
    public void SetInt(AnimatorInt parameter, int value) => SetValue(parameter.Index, value);
    public bool GetBool(AnimatorBool parameter) => ValueAt(parameter.Index) != 0;
    public void SetBool(AnimatorBool parameter, bool value) => SetValue(parameter.Index, value ? 1 : 0);
    /// <summary>The trigger set: the next transition it lets through turns it off again.</summary>
    public void SetTrigger(AnimatorTrigger trigger) => SetValue(trigger.Index, 1);
    public void ResetTrigger(AnimatorTrigger trigger) => SetValue(trigger.Index, 0);
    public bool IsTriggerSet(AnimatorTrigger trigger) => ValueAt(trigger.Index) != 0;

    /// <summary>The parameter's value as a number: a flag's or a trigger's one or nought; nought for none.</summary>
    public float ValueAt(int parameter) => (uint)parameter < (uint)_values.Length ? _values[parameter] : 0;

    /// <summary>The parameter set, as its kind takes it: a whole number rounded down, a flag or a trigger on for any
    /// but nought. A place it has not is passed over.</summary>
    public void SetValue(int parameter, float value)
    {
        if ((uint)parameter >= (uint)_values.Length) return;
        _values[parameter] = Graph.Parameters[parameter].Kind switch
        {
            AnimatorParameterKind.Int => MathF.Floor(value),
            AnimatorParameterKind.Bool or AnimatorParameterKind.Trigger => value != 0 ? 1 : 0,
            _ => value,
        };
    }

    /// <summary>The parameter called <paramref name="name"/>'s place, or -1.</summary>
    public int ParameterIndex(string name) => Graph.ParameterIndex(name);

    // Layers and states.

    public float LayerWeight(AnimatorLayer layer) => (uint)layer.Index < (uint)_layers.Length ? _layers[layer.Index].Weight : 0;

    /// <summary>How far the layer shows over those under it, from nought to one: the base layer always all the way.</summary>
    public void SetLayerWeight(AnimatorLayer layer, float weight)
    {
        if ((uint)layer.Index < (uint)_layers.Length && layer.Index > 0) _layers[layer.Index].Weight = Math.Clamp(weight, 0, 1);
    }

    /// <summary>The state the layer is in, or none before its first step.</summary>
    public AnimatorStateInfo CurrentState(AnimatorLayer layer = default)
    {
        if ((uint)layer.Index >= (uint)_layers.Length) return AnimatorStateInfo.None;
        var run = _layers[layer.Index];
        return InfoOf(run.Current, run.CurrentTime, run.CurrentLength);
    }

    /// <summary>The state a transition of the layer goes to, or none while it is in none.</summary>
    public AnimatorStateInfo NextState(AnimatorLayer layer = default)
    {
        if ((uint)layer.Index >= (uint)_layers.Length) return AnimatorStateInfo.None;
        var run = _layers[layer.Index];
        return InfoOf(run.Next, run.NextTime, run.NextLength);
    }

    public bool IsInTransition(AnimatorLayer layer = default) => (uint)layer.Index < (uint)_layers.Length && _layers[layer.Index].Next >= 0;

    /// <summary>How far the layer's transition has gone, from nought to one; nought while it is in none.</summary>
    public float TransitionProgress(AnimatorLayer layer = default) => (uint)layer.Index < (uint)_layers.Length ? _layers[layer.Index].Progress : 0;

    /// <summary>The transition the layer is in, as its file lists it; none while it is in none, or in one a script asked for.</summary>
    public AnimatorTransitionInfo CurrentTransition(AnimatorLayer layer = default)
    {
        if (!IsInTransition(layer) || _layers[layer.Index].Transition is not (>= 0 and var taken)) return AnimatorTransitionInfo.None;
        bool Has(IndexRange listed) => taken >= listed.First && taken < listed.End;
        foreach (ref readonly var state in Graph.States.AsSpan())
            if (Has(state.Transitions)) return new AnimatorTransitionInfo(state.Path, false, Graph.Transitions[taken].Place);
        foreach (ref readonly var machine in Graph.Machines.AsSpan())
            if (Has(machine.Any)) return new AnimatorTransitionInfo(machine.Path.TrimEnd('/'), true, Graph.Transitions[taken].Place);
        return AnimatorTransitionInfo.None;
    }

    /// <summary>Whether the layer is in the state: as its current state, not one a transition goes to.</summary>
    public bool IsInState(AnimatorState state, AnimatorLayer layer = default)
    {
        if ((uint)layer.Index >= (uint)_layers.Length) return false;
        var current = _layers[layer.Index].Current;
        return current >= 0 && Graph.States[current].Hash == state.Hash;
    }

    private AnimatorStateInfo InfoOf(int state, float time, float length)
    {
        if (state < 0) return AnimatorStateInfo.None;
        ref readonly var held = ref Graph.States[state];
        return new AnimatorStateInfo(state, held.Hash, held.Name, held.Path, time, length, SpeedOf(held), held.Tag);
    }

    /// <summary>The layer goes into the state at once, <paramref name="normalizedTime"/> through it, at its next step.
    /// A state it has not is passed over.</summary>
    public void Play(AnimatorState state, AnimatorLayer layer = default, float normalizedTime = 0) =>
        Ask(state, layer, LayerRequest.Play, normalizedTime, 0, fixedDuration: true);

    /// <summary>The layer fades over <paramref name="seconds"/> into the state, from <paramref name="normalizedOffset"/>
    /// through it, at its next step.</summary>
    public void CrossFade(AnimatorState state, float seconds, AnimatorLayer layer = default, float normalizedOffset = 0) =>
        Ask(state, layer, LayerRequest.CrossFade, normalizedOffset, seconds, fixedDuration: true);

    /// <summary>As <see cref="CrossFade"/>, over <paramref name="duration"/> of a cycle of the state it leaves.</summary>
    public void CrossFadeNormalized(AnimatorState state, float duration, AnimatorLayer layer = default, float normalizedOffset = 0) =>
        Ask(state, layer, LayerRequest.CrossFade, normalizedOffset, duration, fixedDuration: false);

    private void Ask(AnimatorState state, AnimatorLayer layer, LayerRequest request, float time, float duration, bool fixedDuration)
    {
        var index = Graph.StateIndex(state.Hash);
        if ((uint)layer.Index >= (uint)_layers.Length || index < 0 || Graph.States[index].Layer != layer.Index) return;
        var run = _layers[layer.Index];
        run.Request = request;
        run.RequestedState = index;
        run.RequestedTime = time;
        run.RequestedDuration = duration;
        run.RequestedFixed = fixedDuration;
    }

    /// <summary><paramref name="behaviour"/> run as the state is entered, played and left, after any its controller
    /// names.</summary>
    public void AddBehaviour(AnimatorState state, StateBehaviour behaviour)
    {
        var index = Graph.StateIndex(state.Hash);
        if (index < 0) return;
        (_behaviours[index] ??= []).Add(behaviour);
        (_added ??= []).Add((state.Hash, behaviour));
    }

    internal List<StateBehaviour>? BehavioursOf(int state) => (uint)state < (uint)_behaviours.Length ? _behaviours[state] : null;

    // Binding, on the game's thread.

    /// <summary>Its clips bound again where its controller's clips were found again, a skeleton was made or let go, or
    /// an entity a clip moves is gone; then each layer's mask found on what it moves.</summary>
    internal void Prepare(int frame, AvatarBones bones)
    {
        Runtime.Check(frame);
        if (_boundVersion != Runtime.Version || _posesSeen != _poses.Generation || !BindingsAlive()) Bind(bones);
        else if (_rootBoneBound != RootBone) BindRoot(bones);
        var masks = Runtime.LayerMasks;
        for (var layer = 1; layer < _masks.Length; layer++)
            if (masks[layer] is { } mask) (_masks[layer] ??= new MaskCache()).Prepare(mask, Runtime.Version, Rig);
        if (_ik != null) ReadGoals(bones);
    }

    private ClipBinding Bound(AnimationLibrary library, AnimationClip clip, bool mirrored, bool again) =>
        again ? Rig.BindAgain(library, clip, mirrored) : Rig.BindingOf(library, clip, mirrored);

    private bool BindingsAlive()
    {
        foreach (var binding in _bindings)
            if (binding != null && !Rig.AllAlive(binding)) return false;
        foreach (var binding in _mirroredBindings)
            if (binding != null && !Rig.AllAlive(binding)) return false;
        return true;
    }

    private void Bind(AvatarBones bones)
    {
        // A rig kept keeps what it put, to put back what is moved no more; one whose skeletons were made again is new.
        if (!Rig.StillFits()) Rig = new AnimationRig(Rig.World, _poses, Rig.Resources, Entity);
        var again = _posesSeen != _poses.Generation;
        _posesSeen = _poses.Generation;
        _boundVersion = Runtime.Version;
        var count = Runtime.Clips.Length;
        _clips = Runtime.Clips;
        if (_bindings.Length != count) _bindings = new ClipBinding?[count];
        if (_mirroredBindings.Length != count && Graph.UsesMirror) _mirroredBindings = new ClipBinding?[count];
        for (var clip = 0; clip < count; clip++)
        {
            var found = _clips[clip];
            var library = Runtime.ClipLibraries[clip];
            _bindings[clip] = found != null && library != null ? Bound(library, found, mirrored: false, again) : null;
            if (Graph.UsesMirror) _mirroredBindings[clip] = found != null && library != null ? Bound(library, found, mirrored: true, again) : null;
        }
        Rig.KeepOnly(_clips);
        foreach (var run in _layers) run.SnapshotTaken = false;
        BindRoot(bones);
        BindIk(bones);
    }
}
