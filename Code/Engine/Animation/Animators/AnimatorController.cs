// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;

namespace Fluxion.Animation.Animators;

/// <summary>How a condition compares its parameter: a flag on or off, or a number against its threshold.</summary>
public enum ConditionMode : byte { If, IfNot, Greater, Less, Equals, NotEqual }

/// <summary>Which transitions may cut into a transition while it blends: none, those of the state it leaves, those of
/// the state it goes to, or both, either first.</summary>
public enum InterruptionSource : byte { None, Current, Next, CurrentThenNext, NextThenCurrent }

/// <summary>How a transition goes from one state to the next: both played and faded across, or the next alone with
/// the difference from the last pose dying away.</summary>
public enum TransitionBlend : byte { Crossfade, Inertialize }

/// <summary>What a motion is: a clip, or a blend tree of motions by one parameter, by two, or each by its own.</summary>
public enum MotionKind : byte { None, Clip, Blend1D, SimpleDirectional2D, FreeformDirectional2D, FreeformCartesian2D, Direct }

/// <summary>Where a transition goes: a state, a state machine (through its entry), or out of a state machine.</summary>
public enum NodeKind : byte { State, Machine, Exit }

/// <summary>A place in a run of a controller's array: its first and how many.</summary>
public readonly record struct IndexRange(int First, int Count)
{
    public int End => First + Count;
}

/// <summary>Where a transition goes: a state, a machine, or the exit of the machine <see cref="Index"/>.</summary>
public readonly record struct NodeRef(NodeKind Kind, int Index);

public readonly record struct ParameterDefinition(string Name, AnimatorParameterKind Kind, float Default);

/// <summary>A layer: how far it shows, which mask it moves only what is in (by name, the controller's own or a
/// library's), whether it goes over or adds, whether it runs the IK pass, and its machine; or, synced, another layer's
/// states played with its own motions.</summary>
public readonly record struct LayerDefinition(string Name, float Weight, string Mask, LayerMode Blending, bool IkPass, int SyncedTo, int Machine,
                                              int[]? SyncedMotions);

/// <summary>A state machine: the machine it is in, its default, and its runs of entry transitions, Any State
/// transitions, and transitions out of its own node in the machine it is in.</summary>
public readonly record struct MachineDefinition(string Name, string Path, int Parent, int Layer, NodeRef Default, IndexRange Entry, IndexRange Any,
                                                IndexRange Exits);

/// <summary>A state: what it plays and how, and its transitions.</summary>
public readonly record struct StateDefinition(string Name, string Path, int Hash, int Machine, int Layer, int Motion, float Speed, int SpeedParameter,
                                              float CycleOffset, int CycleOffsetParameter, bool Mirror, int MirrorParameter, int TimeParameter, int Tag,
                                              IndexRange Transitions, string[] Behaviours);

/// <summary>A transition: where it goes, what must hold, when and how long it blends.</summary>
/// <param name="Place">Its place in the list that the file has it in, those counted too that are never taken.</param>
public readonly record struct TransitionDefinition(NodeRef To, IndexRange Conditions, bool HasExitTime, float ExitTime, float Duration, bool FixedDuration,
                                                   float Offset, InterruptionSource Interruption, bool OrderedInterruption, bool CanTransitionToSelf,
                                                   TransitionBlend Blend, int Place = -1);

public readonly record struct ConditionDefinition(int Parameter, ConditionMode Mode, float Threshold);

/// <summary>A motion: a clip of the controller's clip table, or a tree of children by one or two parameters.</summary>
public readonly record struct MotionDefinition(MotionKind Kind, int Clip, int ParameterX, int ParameterY, IndexRange Children);

/// <summary>A child of a blend tree: its motion, where it is played all the way (a threshold along one parameter, a
/// place across two, or a parameter of its own in a direct tree), and how it is played.</summary>
public readonly record struct ChildDefinition(int Motion, float Threshold, Vector2 Position, int DirectParameter, float TimeScale, bool Mirror,
                                              float CycleOffset);

/// <summary>A clip a motion plays: by its name, in the controller's library at <see cref="Library"/>, or the first that
/// has it where that is below nought.</summary>
public readonly record struct ClipReference(int Library, string Name);

/// <summary>An override controller's clip played in place of one of its base's: the base's by name, its own by name in
/// its own library.</summary>
public readonly record struct ClipOverride(string Original, ClipReference With);

/// <summary>
/// A Unity-style animator controller, read from an <c>.animator</c> file and flattened into arrays as it is read:
/// parameters, layers, state machines, states, transitions, conditions, motions and blend-tree children, and the clips
/// they play. Every reference is a place in another array, so an animator steps and plays it with no name looked up.
/// <para>An override controller is one with <see cref="Base"/>: the base's graph, playing <see cref="Overrides"/>'s
/// clips in place of the base's.</para>
/// </summary>
public sealed class AnimatorController
{
    public const string Extension = ".animator";

    private readonly Dictionary<string, int> _parameterByName;
    private readonly Dictionary<string, int> _layerByName;
    private readonly Dictionary<int, int> _stateByHash;

    internal AnimatorController(string source, string name, string[] libraries, ParameterDefinition[] parameters, LayerDefinition[] layers,
                                MachineDefinition[] machines, StateDefinition[] states, TransitionDefinition[] transitions,
                                ConditionDefinition[] conditions, MotionDefinition[] motions, ChildDefinition[] children, ClipReference[] clips,
                                AnimationMask[] masks, string? baseController, ClipOverride[] overrides)
    {
        Source = source;
        Name = name;
        Libraries = libraries;
        Parameters = parameters;
        Layers = layers;
        Machines = machines;
        States = states;
        Transitions = transitions;
        Conditions = conditions;
        Motions = motions;
        Children = children;
        Clips = clips;
        Masks = masks;
        Base = baseController;
        Overrides = overrides;
        _parameterByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var at = parameters.Length - 1; at >= 0; at--) _parameterByName[parameters[at].Name] = at;
        _layerByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var at = layers.Length - 1; at >= 0; at--) _layerByName[layers[at].Name] = at;
        _stateByHash = [];
        for (var at = states.Length - 1; at >= 0; at--) _stateByHash[states[at].Hash] = at;
        UsesMirror = Array.Exists(states, state => state.Mirror || state.MirrorParameter >= 0) || Array.Exists(children, child => child.Mirror);
        UsesInertialization = Array.Exists(transitions, transition => transition.Blend == TransitionBlend.Inertialize);
        MostLeaves = 1;
        for (var at = 0; at < motions.Length; at++) MostLeaves = Math.Max(MostLeaves, LeavesOf(at, 0));
    }

    /// <summary>The file it was read from, or the name it was made under.</summary>
    public string Source { get; }
    public string Name { get; }
    /// <summary>The animation libraries its clips are found in, by their paths or UUIDs.</summary>
    public string[] Libraries { get; }
    public ParameterDefinition[] Parameters { get; }
    public LayerDefinition[] Layers { get; }
    public MachineDefinition[] Machines { get; }
    /// <summary>Every state of every layer, each machine's own before those of the machines in it.</summary>
    public StateDefinition[] States { get; }
    public TransitionDefinition[] Transitions { get; }
    public ConditionDefinition[] Conditions { get; }
    public MotionDefinition[] Motions { get; }
    public ChildDefinition[] Children { get; }
    public ClipReference[] Clips { get; }
    public AnimationMask[] Masks { get; }
    /// <summary>The controller whose graph an override controller plays, by its path or UUID; null for one with its
    /// own.</summary>
    public string? Base { get; }
    public ClipOverride[] Overrides { get; }

    public bool IsOverride => Base != null;
    /// <summary>Whether a state or a tree's child plays a person's clips mirrored.</summary>
    public bool UsesMirror { get; }
    /// <summary>Whether a transition inertialises.</summary>
    public bool UsesInertialization { get; }
    /// <summary>The most clips one motion plays at once.</summary>
    public int MostLeaves { get; }

    /// <summary>The place of the parameter called <paramref name="name"/>, or -1.</summary>
    public int ParameterIndex(string name) => _parameterByName.GetValueOrDefault(name, -1);

    /// <summary>The place of the layer called <paramref name="name"/>, or -1.</summary>
    public int LayerIndex(string name) => _layerByName.GetValueOrDefault(name, -1);

    /// <summary>The place of the state whose path hashes to <paramref name="hash"/>, or -1.</summary>
    public int StateIndex(int hash) => _stateByHash.GetValueOrDefault(hash, -1);

    /// <summary>The machine the layer's states are in: a synced layer's is the one it is synced to's.</summary>
    public int MachineOf(int layer) => Layers[layer].Machine;

    /// <summary>The motion a layer plays for a state: a synced layer's own, or the state's.</summary>
    public int MotionOf(int layer, int state)
    {
        var motions = Layers[layer].SyncedMotions;
        return motions == null ? States[state].Motion : motions[state];
    }

    private int LeavesOf(int motion, int depth)
    {
        if (depth > AnimatorFile.DeepestTree || (uint)motion >= (uint)Motions.Length) return 0;
        ref readonly var held = ref Motions[motion];
        if (held.Kind == MotionKind.Clip) return 1;
        var count = 0;
        for (var at = held.Children.First; at < held.Children.End; at++) count += LeavesOf(Children[at].Motion, depth + 1);
        return count;
    }
}
