// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Core.Scripting;

// Scripts that are called many at a time.
public sealed partial class Scripts
{
    /// <summary>From how many on scripts of a crowd that stand together are called together: a call for fewer takes longer than one for each.</summary>
    private const int FewestTogether = 4;

    /// <summary>Scripts that stand one after another in a hook's list: of one crowd, or each called by itself.</summary>
    private readonly record struct Group(ScriptCrowd? Crowd, int First, int End);

    /// <summary>How a hook's list is made up of crowds. It stays as it is from frame to frame, so that a walk need not look at the scripts of a crowd at all: who begins or
    /// ceases to run is put in or taken out as it does.</summary>
    /// <param name="isFixed">Of the fixed steps, and not of the frames.</param>
    private sealed class Lineup(bool isFixed)
    {
        public List<Group> Groups { get; } = [];
        /// <summary>For each place of the list the script's <see cref="Script.CrowdMember"/> while it runs, and 0 while not, or where it is in no crowd.</summary>
        public nint[] Members { get; private set; } = [];
        /// <summary>Whether some of the list are of a crowd: one without any is walked as if there were none.</summary>
        public bool HasCrowds { get; private set; }
        /// <summary>Whether the list is another than the one it was made of.</summary>
        private bool _isStale = true;
        private int _allowed;

        public void Added(Script script) => (_isStale, HasCrowds) = (true, HasCrowds || script.ScriptCrowd is not null);
        public void Changed() => _isStale = true;
        public void Cleared() => (_isStale, HasCrowds) = (true, false);

        /// <summary>Made anew where the list is another, or others run than in the frame before.</summary>
        /// <param name="allowed">What <see cref="Script.State"/> says of those that run in a pause, or outside of one.</param>
        public void Make(HookList hook, int allowed)
        {
            if (!_isStale && _allowed == allowed) return;
            (_isStale, _allowed) = (false, allowed);
            if (Members.Length < hook.Items.Length) Members = new nint[hook.Items.Length];
            Groups.Clear();
            var first = 0;
            ScriptCrowd? crowd = null;
            for (var place = 0; place < hook.Count; place++)
            {
                var script = hook.Items[place];
                var its = script.ScriptCrowd;
                if (its != crowd)
                {
                    Close(crowd, first, place);
                    (first, crowd) = (place, its);
                }
                Members[place] = its is not null && Runs(script) ? script.CrowdMember : 0;
                if (its is null) continue;
                if (isFixed) script.PlaceInFixed = place;
                else script.PlaceInUpdate = place;
            }
            Close(crowd, first, hook.Count);
        }

        /// <summary>Few of a crowd are called by themselves, along with those before them that are.</summary>
        private void Close(ScriptCrowd? crowd, int first, int end)
        {
            if (end == first) return;
            if (end - first < FewestTogether) crowd = null;
            if (crowd is null && Groups is [.., { Crowd: null } before])
            {
                first = before.First;
                Groups.RemoveAt(Groups.Count - 1);
            }
            Groups.Add(new Group(crowd, first, end));
        }

        /// <summary>Whether a script runs now is another matter than before; where it was put it may not be any more.</summary>
        public void Follow(HookList hook, Script script)
        {
            var place = isFixed ? script.PlaceInFixed : script.PlaceInUpdate;
            if (!_isStale && place < hook.Count && hook.Items[place] == script) Members[place] = Runs(script) ? script.CrowdMember : 0;
        }

        private bool Runs(Script script) => (script.State & _allowed) != 0 && (script.State & (Script.Blocked | Script.Inactive)) == 0;
    }

    /// <summary>A script of a crowd was switched on or off, or its entity was, or it is taken off.</summary>
    internal void Follow(Script script)
    {
        _update.Lineup!.Follow(_update, script);
        _fixed.Lineup!.Follow(_fixed, script);
        script.ScriptCrowd!.Switched(script);
    }

    /// <summary>An entity was switched on or off, itself or by what it hangs from. Said by the tree, as it is done.</summary>
    internal void Switched(EntityId entity)
    {
        if (ListOn(entity) is not { } all) return;
        foreach (var script in all) MarkActive(script);
    }

    /// <summary>A walk through a list that has crowds in it.</summary>
    private void WalkGroups(HookList hook, Lineup lineup, Walked which, int allowed)
    {
        lineup.Make(hook, allowed);
        var delta = World.Time.Delta;
        foreach (var (crowd, first, end) in lineup.Groups)
        {
            if (crowd is null)
            {
                Walk(hook, which, null, allowed, first, end);
                continue;
            }
            var members = lineup.Members.AsSpan(first..end);
            try
            {
                if (which == Walked.Update) crowd.Update(members, delta);
                else crowd.FixedUpdate(members, delta);
            }
            catch (Exception failure)
            {
                Fail(hook.Items[first], NameOf(which), failure);
            }
        }
    }
}
