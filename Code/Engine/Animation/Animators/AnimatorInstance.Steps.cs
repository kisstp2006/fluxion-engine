// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;

namespace Fluxion.Animation.Animators;

/// <summary>
/// How an animator's layers go from state to state, on the job threads. Each step a layer's current state, and the one
/// its transition goes to, go on by the step's time at their speeds; a transition that has blended all the way ends;
/// then the first transition that may be taken is: Any State's first, from the machine the state is in out to the
/// layer's, then the state's own in their order. While a transition blends, Any State's may cut into it, and then those
/// its interruption source allows, a snapshot of what the layer showed fading into the state cut to. A transition to a
/// state machine goes in through its entry, and one to an exit out through the transitions from the machine's node,
/// or else through the entry of the machine it is in.
/// </summary>
public sealed partial class AnimatorInstance
{
    /// <summary>No more steps than this in and out of machines to find a transition's state, should they go round.</summary>
    private const int MostHops = 32;
    /// <summary>A cycle lasts no less than this many seconds, nor a time scale is below this.</summary>
    private const float Shortest = 1e-4f;

    /// <summary>Every layer stepped <paramref name="delta"/> seconds on: see the type.</summary>
    internal void Step(float delta)
    {
        _happenings.Clear();
        var layers = Graph.Layers;
        for (var layer = 0; layer < _layers.Length; layer++)
            if (layers[layer].SyncedTo < 0) StepLayer(layer, _layers[layer], delta);
        for (var layer = 0; layer < _layers.Length; layer++)
            if (layers[layer].SyncedTo is var source and >= 0) FollowLayer(layer, _layers[layer], _layers[source]);
        if (RootMode != RootMotionMode.Off) TakeRootMotion();
        else
        {
            RootDelta = Vector3.Zero;
            RootYaw = 0;
        }
    }

    private void StepLayer(int layer, LayerRun run, float delta)
    {
        if (run.Current < 0)
        {
            var first = Resolve(new NodeRef(NodeKind.Machine, Graph.Layers[layer].Machine));
            if (first < 0) return;
            ConsumeHops();
            Enter(layer, run, first, 0);
        }
        TakeRequest(layer, run);
        Collect(layer, run);
        var currentFresh = run.CurrentFresh;
        var nextFresh = run.NextFresh;
        run.CurrentFresh = run.NextFresh = false;
        run.CurrentWas = run.CurrentTime;
        run.CurrentTime = Advanced(run.Current, run.CurrentTime, run.CurrentLength, delta);
        if (run.Next >= 0)
        {
            run.NextWas = run.NextTime;
            run.NextTime = Advanced(run.Next, run.NextTime, run.NextLength, delta);
            run.Elapsed += delta;
        }
        PassEvents(layer, run, currentFresh, nextFresh);
        if (run.Next >= 0 && run.Elapsed >= run.Duration)
        {
            Finish(layer, run);
            currentFresh = nextFresh;
        }
        if (ChooseTransition(layer, run, currentFresh, nextFresh)) Collect(layer, run);
    }

    /// <summary>A synced layer: where its layer is, its own motions played.</summary>
    private void FollowLayer(int layer, LayerRun run, LayerRun source)
    {
        var currentFresh = run.Current != source.Current;
        var nextFresh = run.Next != source.Next;
        run.Current = source.Current;
        run.CurrentTime = source.CurrentTime;
        run.CurrentWas = source.CurrentWas;
        run.Next = source.Next;
        run.NextTime = source.NextTime;
        run.NextWas = source.NextWas;
        run.Transition = source.Transition;
        run.Asked = source.Asked;
        run.Elapsed = source.Elapsed;
        run.Duration = source.Duration;
        run.Frozen = source.Frozen && run.SnapshotTaken;
        if (run.Next < 0) run.SnapshotTaken = false;
        Collect(layer, run);
        PassEvents(layer, run, currentFresh, nextFresh);
    }

    /// <summary>The normalised time of a state <paramref name="delta"/> seconds on: its time parameter's where it has
    /// one.</summary>
    private float Advanced(int state, float time, float length, float delta)
    {
        ref readonly var held = ref Graph.States[state];
        if (held.TimeParameter >= 0) return _values[held.TimeParameter];
        return time + delta * SpeedOf(held) / MathF.Max(length, Shortest);
    }

    private float SpeedOf(in StateDefinition state) => state.Speed * (state.SpeedParameter >= 0 ? _values[state.SpeedParameter] : 1);

    // What each state plays.

    private void Collect(int layer, LayerRun run)
    {
        run.CurrentCount = CollectState(layer, run.Current, run.CurrentLeaves, out run.CurrentLength);
        run.NextCount = run.Next >= 0 ? CollectState(layer, run.Next, run.NextLeaves, out run.NextLength) : 0;
    }

    /// <summary>The clips a state plays now, as its trees weigh them; and how long a cycle of it lasts, each clip's
    /// length at its time scale as far as it is played.</summary>
    private int CollectState(int layer, int state, Leaf[] leaves, out float length)
    {
        length = 1;
        if (state < 0) return 0;
        ref readonly var held = ref Graph.States[state];
        var mirror = held.Mirror != (held.MirrorParameter >= 0 && _values[held.MirrorParameter] != 0);
        var offset = held.CycleOffset + (held.CycleOffsetParameter >= 0 ? _values[held.CycleOffsetParameter] : 0);
        var count = 0;
        BlendTrees.Collect(Graph, Graph.MotionOf(layer, state), 1, 1, offset, mirror, _values, leaves, ref count);
        float weighed = 0, lasting = 0;
        for (var at = 0; at < count; at++)
        {
            ref readonly var leaf = ref leaves[at];
            if (_clips.Length <= leaf.Clip || _clips[leaf.Clip] is not { } clip) continue;
            weighed += leaf.Weight;
            lasting += leaf.Weight * clip.Length / MathF.Max(leaf.TimeScale, Shortest);
        }
        if (weighed > 0 && lasting > 0) length = MathF.Max(lasting / weighed, Shortest);
        return count;
    }

    // Transitions.

    /// <summary>The first transition that may be taken now taken: see the type. Whether one was.</summary>
    private bool ChooseTransition(int layer, LayerRun run, bool currentFresh, bool nextFresh)
    {
        if (TryAny(layer, run, currentFresh)) return true;
        ref readonly var state = ref Graph.States[run.Current];
        if (run.Next < 0)
        {
            var found = FirstPassing(state.Transitions, state.Transitions.Count, run.CurrentWas, run.CurrentTime, currentFresh, out var destination);
            if (found < 0) return false;
            Begin(layer, run, found, Graph.Transitions[found], destination);
            return true;
        }
        var active = ActiveOf(run);
        return active.Interruption switch
        {
            InterruptionSource.Current => CutFromCurrent(layer, run, active, currentFresh),
            InterruptionSource.Next => CutFromNext(layer, run, nextFresh),
            InterruptionSource.CurrentThenNext => CutFromCurrent(layer, run, active, currentFresh) || CutFromNext(layer, run, nextFresh),
            InterruptionSource.NextThenCurrent => CutFromNext(layer, run, nextFresh) || CutFromCurrent(layer, run, active, currentFresh),
            _ => false,
        };
    }

    private TransitionDefinition ActiveOf(LayerRun run) => run.Transition == LayerRun.AskedTransition ? run.Asked : Graph.Transitions[run.Transition];

    /// <summary>Any State's transitions, from the machine the current state is in out: one to the state the layer is
    /// in is taken only where it may go to itself, and one to where it goes already never.</summary>
    private bool TryAny(int layer, LayerRun run, bool currentFresh)
    {
        for (var machine = Graph.States[run.Current].Machine; machine >= 0; machine = Graph.Machines[machine].Parent)
        {
            var any = Graph.Machines[machine].Any;
            for (var at = any.First; at < any.End; at++)
            {
                ref readonly var transition = ref Graph.Transitions[at];
                if (!Passes(transition, run.CurrentWas, run.CurrentTime, currentFresh)) continue;
                var destination = Resolve(transition.To);
                if (destination < 0 || destination == run.Next || (destination == run.Current && run.Next < 0 && !transition.CanTransitionToSelf)) continue;
                var cutting = run.Next >= 0;
                if (cutting) CutKeepingNext(layer, run);
                Begin(layer, run, at, transition, destination, cutting);
                return true;
            }
        }
        return false;
    }

    /// <summary>The current state's transitions cutting into the one it is in: with ordered interruption, only those
    /// before it.</summary>
    private bool CutFromCurrent(int layer, LayerRun run, in TransitionDefinition active, bool currentFresh)
    {
        var transitions = Graph.States[run.Current].Transitions;
        var count = transitions.Count;
        if (active.OrderedInterruption && run.Transition >= transitions.First && run.Transition < transitions.End) count = run.Transition - transitions.First;
        var found = FirstPassing(transitions, count, run.CurrentWas, run.CurrentTime, currentFresh, out var destination);
        if (found < 0 || found == run.Transition) return false;
        Say(HappeningKind.Exited, layer, run.Next);
        run.Next = -1;
        run.NextCount = 0;
        run.Frozen = run.SnapshotTaken;
        Begin(layer, run, found, Graph.Transitions[found], destination, cutting: true);
        return true;
    }

    /// <summary>The next state's transitions cutting in: the next state becomes the current, what the layer showed
    /// fading out.</summary>
    private bool CutFromNext(int layer, LayerRun run, bool nextFresh)
    {
        var transitions = Graph.States[run.Next].Transitions;
        var found = FirstPassing(transitions, transitions.Count, run.NextWas, run.NextTime, nextFresh, out var destination);
        if (found < 0) return false;
        CutKeepingNext(layer, run);
        Begin(layer, run, found, Graph.Transitions[found], destination, cutting: true);
        return true;
    }

    /// <summary>A transition cut into: the current state left, the next one the current, what the layer showed what
    /// the transition cutting in fades from.</summary>
    private void CutKeepingNext(int layer, LayerRun run)
    {
        Say(HappeningKind.Exited, layer, run.Current);
        run.NextBecomesCurrent();
        run.Frozen = run.SnapshotTaken;
    }

    /// <summary>The first of the <paramref name="count"/> transitions from <paramref name="range"/>'s first that may
    /// be taken, and the state it goes to; -1 for none.</summary>
    private int FirstPassing(IndexRange range, int count, float was, float now, bool fresh, out int destination)
    {
        for (var at = range.First; at < range.First + count; at++)
        {
            ref readonly var transition = ref Graph.Transitions[at];
            if (!Passes(transition, was, now, fresh)) continue;
            destination = Resolve(transition.To);
            if (destination >= 0) return at;
        }
        destination = -1;
        return -1;
    }

    private bool Passes(in TransitionDefinition transition, float was, float now, bool fresh) =>
        (!transition.HasExitTime || Crossed(was, now, transition.ExitTime, fresh)) && Holds(transition.Conditions);

    /// <summary>Whether a state's time went through its exit time this step: below one, through it in any cycle; at
    /// one or more, through it once. Through where it starts counts on the step it was entered.</summary>
    private static bool Crossed(float was, float now, float exitTime, bool fresh)
    {
        if (!(now > was) && !(fresh && now >= was)) return false;
        var from = was - exitTime;
        var to = now - exitTime;
        var lap = fresh ? MathF.Ceiling(from) : MathF.Floor(from) + 1;
        return lap <= to && (exitTime >= 1 ? lap == 0 : lap >= 0);
    }

    private bool Holds(IndexRange conditions)
    {
        for (var at = conditions.First; at < conditions.End; at++)
        {
            ref readonly var condition = ref Graph.Conditions[at];
            var value = _values[condition.Parameter];
            var holds = condition.Mode switch
            {
                ConditionMode.If => value != 0,
                ConditionMode.IfNot => value == 0,
                ConditionMode.Greater => value > condition.Threshold,
                ConditionMode.Less => value < condition.Threshold,
                ConditionMode.Equals => value == condition.Threshold,
                _ => value != condition.Threshold,
            };
            if (!holds) return false;
        }
        return true;
    }

    /// <summary>The state a transition to <paramref name="node"/> goes to, through machines' entries and exits; each
    /// transition stepped through kept, so its triggers are spent once it is taken. -1 for none.</summary>
    private int Resolve(NodeRef node)
    {
        _hopCount = 0;
        return ResolveFrom(node, 0);
    }

    private int ResolveFrom(NodeRef node, int depth)
    {
        if (depth > MostHops) return -1;
        switch (node.Kind)
        {
            case NodeKind.State:
                return node.Index;
            case NodeKind.Machine:
            {
                ref readonly var machine = ref Graph.Machines[node.Index];
                for (var at = machine.Entry.First; at < machine.Entry.End; at++)
                    if (Holds(Graph.Transitions[at].Conditions)) return Hop(at, depth);
                return ResolveFrom(machine.Default, depth + 1);
            }
            default:
            {
                ref readonly var machine = ref Graph.Machines[node.Index];
                for (var at = machine.Exits.First; at < machine.Exits.End; at++)
                    if (Holds(Graph.Transitions[at].Conditions)) return Hop(at, depth);
                return ResolveFrom(new NodeRef(NodeKind.Machine, machine.Parent >= 0 ? machine.Parent : node.Index), depth + 1);
            }
        }
    }

    private int Hop(int transition, int depth)
    {
        if (_hopCount < _hops.Length) _hops[_hopCount++] = transition;
        return ResolveFrom(Graph.Transitions[transition].To, depth + 1);
    }

    /// <summary>Each trigger a transition, and those it stepped through, let through off again.</summary>
    private void Consume(IndexRange conditions)
    {
        for (var at = conditions.First; at < conditions.End; at++)
        {
            ref readonly var condition = ref Graph.Conditions[at];
            if (condition.Mode == ConditionMode.If && Graph.Parameters[condition.Parameter].Kind == AnimatorParameterKind.Trigger)
                _values[condition.Parameter] = 0;
        }
    }

    private void ConsumeHops()
    {
        for (var at = 0; at < _hopCount; at++) Consume(Graph.Transitions[_hops[at]].Conditions);
        _hopCount = 0;
    }

    /// <summary>A transition begun to <paramref name="destination"/>: blending over its duration, or at once for none
    /// or one that inertialises.</summary>
    private void Begin(int layer, LayerRun run, int index, in TransitionDefinition transition, int destination, bool cutting = false)
    {
        Consume(transition.Conditions);
        ConsumeHops();
        var from = run.Current;
        var duration = transition.FixedDuration ? transition.Duration : transition.Duration * run.CurrentLength;
        Say(HappeningKind.TransitionStarted, layer, from, destination);
        if (transition.Blend == TransitionBlend.Inertialize || !(duration > 0))
        {
            if (run.Next >= 0) Say(HappeningKind.Exited, layer, run.Next);
            Say(HappeningKind.Exited, layer, from);
            run.Next = -1;
            run.NextCount = 0;
            run.Transition = LayerRun.NoTransition;
            run.Frozen = false;
            run.SnapshotTaken = false;
            Enter(layer, run, destination, transition.Offset);
            if (transition.Blend == TransitionBlend.Inertialize && duration > 0 && _inertia != null) _inertiaAsked = MathF.Max(_inertiaAsked, duration);
            return;
        }
        if (!cutting) run.Frozen = false;
        run.Next = destination;
        run.NextTime = transition.Offset;
        run.NextWas = transition.Offset;
        run.NextFresh = true;
        run.Elapsed = 0;
        run.Duration = duration;
        run.Transition = index;
        Say(HappeningKind.Entered, layer, destination);
    }

    /// <summary>A transition that blended all the way ended: the state it went to the current.</summary>
    private void Finish(int layer, LayerRun run)
    {
        Say(HappeningKind.Exited, layer, run.Current);
        run.NextBecomesCurrent();
        run.Transition = LayerRun.NoTransition;
        run.Frozen = false;
        run.SnapshotTaken = false;
    }

    /// <summary>The layer in <paramref name="state"/> at once, <paramref name="time"/> through it.</summary>
    private void Enter(int layer, LayerRun run, int state, float time)
    {
        run.Current = state;
        run.CurrentTime = time;
        run.CurrentWas = time;
        run.CurrentFresh = true;
        Say(HappeningKind.Entered, layer, state);
    }

    /// <summary>What a script asked the layer to play since its last step, done.</summary>
    private void TakeRequest(int layer, LayerRun run)
    {
        var request = run.Request;
        if (request == LayerRequest.None) return;
        run.Request = LayerRequest.None;
        var state = run.RequestedState;
        if (request == LayerRequest.Play)
        {
            if (run.Next >= 0) Say(HappeningKind.Exited, layer, run.Next);
            if (run.Current >= 0) Say(HappeningKind.Exited, layer, run.Current);
            run.Next = -1;
            run.NextCount = 0;
            run.Transition = LayerRun.NoTransition;
            run.Frozen = false;
            run.SnapshotTaken = false;
            Enter(layer, run, state, run.RequestedTime);
            return;
        }
        run.Asked = new TransitionDefinition(new NodeRef(NodeKind.State, state), default, false, 0, run.RequestedDuration, run.RequestedFixed,
                                             run.RequestedTime, InterruptionSource.None, true, true, TransitionBlend.Crossfade);
        if (run.Next >= 0) CutKeepingNext(layer, run);
        _hopCount = 0;
        Begin(layer, run, LayerRun.AskedTransition, run.Asked, state, cutting: run.Frozen);
    }

    // What is told after the pass.

    private void Say(HappeningKind kind, int layer, int state, int other = -1) => _happenings.Add(new Happening(kind, layer, state, other, default));

    /// <summary>The events passed this step of the clip each state plays the most of.</summary>
    private void PassEvents(int layer, LayerRun run, bool currentFresh, bool nextFresh)
    {
        if (!run.Frozen) PassEventsOf(layer, run.CurrentLeaves.AsSpan(0, run.CurrentCount), run.CurrentWas, run.CurrentTime, currentFresh);
        if (run.Next >= 0) PassEventsOf(layer, run.NextLeaves.AsSpan(0, run.NextCount), run.NextWas, run.NextTime, nextFresh);
    }

    private void PassEventsOf(int layer, ReadOnlySpan<Leaf> leaves, float was, float now, bool fresh)
    {
        if (leaves.Length == 0) return;
        var most = 0;
        for (var at = 1; at < leaves.Length; at++)
            if (leaves[at].Weight > leaves[most].Weight) most = at;
        ref readonly var leaf = ref leaves[most];
        if (_clips.Length <= leaf.Clip || _clips[leaf.Clip] is not { } clip || clip.Events.Count == 0) return;
        var sink = new HappeningSink(_happenings, layer);
        clip.EventsPassed((was + leaf.CycleOffset) * clip.Length, (now + leaf.CycleOffset) * clip.Length, fresh, ref sink);
    }

    /// <summary>Keeps each event passed for the layer.</summary>
    private readonly struct HappeningSink(List<Happening> happenings, int layer) : IClipEventSink
    {
        public void Reached(in ClipEvent passed) => happenings.Add(new Happening(HappeningKind.ClipEvent, layer, -1, -1, passed));
    }
}
