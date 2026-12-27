// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Animators;

// A controller whose file was read again while animators play it: each is made anew and goes on from where it was.
public sealed partial class AnimatorInstance
{
    /// <summary>What code gave its states to do, by the hash of the state's path.</summary>
    private List<(int State, StateBehaviour Behaviour)>? _added;

    /// <summary>Goes on where <paramref name="before"/> was: each parameter that was set has its value, each layer is in the state it was in, or
    /// was on its way to, as far through it, all of them found by their names. A layer whose state is there no more begins in its first. A handle a script keeps of
    /// a parameter names its place, and is to be found again if the parameters changed their order.</summary>
    internal void GoOnFrom(AnimatorInstance before)
    {
        if (before.Rig.StillFits()) Rig = before.Rig;
        Owed = before.Owed;
        var was = before.Graph;
        for (var at = 0; at < _values.Length; at++)
        {
            ref readonly var parameter = ref Graph.Parameters[at];
            var place = was.ParameterIndex(parameter.Name);
            if (place < 0 || was.Parameters[place].Kind != parameter.Kind) continue;
            // One that nobody set is as the file has it now.
            if (before._values[place] != was.Parameters[place].Default) _values[at] = before._values[place];
        }
        for (var layer = 0; layer < _layers.Length; layer++)
        {
            var place = was.LayerIndex(Graph.Layers[layer].Name);
            if (place < 0) continue;
            GoOnFrom(_layers[layer], before._layers[place], was);
            if (layer > 0 && place > 0 && before._layers[place].Weight != was.Layers[place].Weight) _layers[layer].Weight = before._layers[place].Weight;
        }
        for (var state = 0; state < Graph.States.Length; state++)
        {
            var place = was.StateIndex(Graph.States[state].Hash);
            if (place >= 0 && before._behaviours[place] is { } running && was.States[place].Behaviours.AsSpan().SequenceEqual(Graph.States[state].Behaviours)) _behaviours[state] = running;
            else if (before._added is { } added)
                foreach (var (hash, behaviour) in added)
                    if (hash == Graph.States[state].Hash) (_behaviours[state] ??= []).Add(behaviour);
        }
        _added = before._added;
        if (_ik is null || before._ik is not { } ik) return;
        ik.Goals.CopyTo(_ik.Goals, 0);
        (_ik.LookAt, _ik.LookWeight, _ik.MaxHeadTurn) = (ik.LookAt, ik.LookWeight, ik.MaxHeadTurn);
    }

    private void GoOnFrom(LayerRun run, LayerRun before, AnimatorController was)
    {
        int PlaceOf(int state) => state < 0 ? -1 : Graph.StateIndex(was.States[state].Hash);
        // Where a transition goes to stands for both: the trigger that began it was spent on it.
        if (before.Next >= 0) before.NextBecomesCurrent();
        if (PlaceOf(before.Current) is var current and >= 0)
            (run.Current, run.CurrentTime, run.CurrentWas, run.CurrentLength, run.CurrentFresh) = (current, before.CurrentTime, before.CurrentWas, before.CurrentLength, before.CurrentFresh);
        if (before.Request == LayerRequest.None || PlaceOf(before.RequestedState) is not (var requested and >= 0)) return;
        (run.Request, run.RequestedState, run.RequestedTime, run.RequestedDuration, run.RequestedFixed) =
            (before.Request, requested, before.RequestedTime, before.RequestedDuration, before.RequestedFixed);
    }
}
