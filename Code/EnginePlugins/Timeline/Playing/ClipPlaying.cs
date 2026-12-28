// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Resources;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Lays a track's clips over what the role and all under it do, each coming in and going out, or over into the next.</summary>
internal sealed class ClipPlaying : TrackPlaying
{
    /// <summary>One thing that a clip moves.</summary>
    private struct Moved
    {
        public BoundTrack Bound;
        public LaidSlot Laid;
        public int Cursor;
        /// <summary>Whether the clip that this one goes over into moves it too: it goes from one to the other then, and nothing of what is under both
        /// shows between.</summary>
        public bool IsInNext;
    }

    private sealed class Block(ClipBlock given)
    {
        public readonly ClipBlock Given = given;
        public Handle<AnimationLibrary> Handle;
        public AnimationLibrary? Library;
        public int Revision;
        public AnimationClip? Clip;
        public ClipBinding? Binding;
        public Moved[] Moves = [];
        public float End;
        /// <summary>Seconds it takes to come in: all of the time that it shares with the one before.</summary>
        public float In;
        /// <summary>The one that begins before this ends, and goes on after.</summary>
        public Block? Next;

        public float WeightIn(float time) => In > 0 ? Math.Clamp((time - Given.At) / In, 0, 1) : 1;

        public float WeightOut(float time) => Next is not null || Given.FadeOut <= 0 ? 1 : Math.Clamp((End - time) / Given.FadeOut, 0, 1);
    }

    private readonly TimelineStage _stage;
    private readonly AnimationRig _rig;
    private readonly Block[] _blocks;
    /// <summary>What had changed as it was bound, where not all of it could be: tried again with the next change.</summary>
    private readonly int? _missedAt;

    private ClipPlaying(TimelineStage stage, Block[] blocks, bool hasAll) =>
        (_stage, _rig, _blocks, _missedAt) = (stage, stage.Rig, blocks, hasAll ? null : stage.Changes);

    public static TrackPlaying? Of(ClipTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("it has no clip");
        Block[] blocks = [.. track.Blocks.Select(static given => new Block(given))];
        var hasAll = true;
        foreach (var block in blocks)
        {
            if (Find(block, binder) is not { } why)
            {
                hasAll &= block.Binding!.Problems.Count == 0;
                if (block.Binding.Count > 0) continue;
                why = $"the clip {block.Given.Clip} moves nothing here: {(block.Binding.Problems.Count > 0 ? block.Binding.Problems[0].Problem.Reason() : "it has no track")}";
            }
            hasAll = false;
            if (binder.Why is null) binder.Refuse(why);
        }
        Join(blocks);
        return new ClipPlaying(binder.Timeline.Stage, blocks, hasAll);
    }

    /// <summary>Finds a block's clip and what it moves: null, or why there is none.</summary>
    private static string? Find(Block block, TrackBinder binder)
    {
        var given = block.Given;
        block.Handle = binder.Assets.Of<AnimationLibrary>(given.Library);
        block.Library = binder.Application.Resources.Get(block.Handle);
        block.End = given.At + given.Length;
        if (block.Library is not { } library) return binder.Assets.WhyNot<AnimationLibrary>(given.Library);
        block.Revision = library.Revision;
        if (library.Clips.FirstOrDefault(clip => clip.Name == given.Clip) is not { } clip) return $"{given.Library} has no clip called {given.Clip}";
        var binding = binder.Rig.Bind(clip, binder.Entity);
        (block.Clip, block.Binding, block.End) = (clip, binding, given.At + given.LengthOf(clip.Length));
        block.Moves = new Moved[binding.Count];
        for (var at = 0; at < binding.Count; at++)
        {
            var bound = binding.Tracks[at];
            block.Moves[at] = new Moved { Bound = bound, Laid = new LaidSlot(binder.World, binder.Rig, clip.Tracks[bound.Track], bound) };
        }
        return null;
    }

    /// <summary>Finds which goes over into which.</summary>
    private static void Join(Block[] blocks)
    {
        for (var at = 0; at < blocks.Length; at++)
        {
            var block = blocks[at];
            block.In = block.Given.Fade;
            if (block.Clip is null) continue;
            for (var earlier = 0; earlier < at; earlier++)
            {
                var before = blocks[earlier];
                if (before.Clip is null || before.End <= block.Given.At || before.End >= block.End) continue;
                block.In = before.End - block.Given.At;
                before.Next = block;
                for (var move = 0; move < before.Moves.Length; move++)
                {
                    var slot = before.Moves[move].Bound.Slot;
                    before.Moves[move].IsInNext = Array.Exists(block.Moves, moved => moved.Bound.Slot == slot);
                }
            }
        }
    }

    public override bool StillFits
    {
        get
        {
            if (_stage.Rig != _rig || (_missedAt is { } missed && missed != _stage.Changes)) return false;
            foreach (var block in _blocks)
            {
                if (block.Library is not { } library) continue;
                if (_stage.Application.Resources.Get(block.Handle) != library || library.Revision != block.Revision) return false;
                if (block.Binding is { } binding && !_rig.AllAlive(binding)) return false;
            }
            return true;
        }
    }

    public override void Lay(in TimelineMoment moment)
    {
        var time = moment.Time;
        foreach (var block in _blocks)
        {
            if (block.Clip is not { } clip || time < block.Given.At || time > block.End) continue;
            var inClip = clip.TimeAt(block.Given.Inside(time));
            var weight = block.WeightIn(time) * block.WeightOut(time);
            var weightAlone = block.Next is { } next && time >= next.Given.At ? weight * (1 - next.WeightIn(time)) : weight;
            foreach (ref var move in block.Moves.AsSpan())
            {
                var part = move.IsInNext ? weight : weightAlone;
                if (part > 0) move.Laid.Lay(AnimationRig.SampleTrack(clip, move.Bound, inClip, ref move.Cursor), part);
            }
        }
    }

    public override void Lift()
    {
        for (var at = _blocks.Length - 1; at >= 0; at--)
        {
            var moves = _blocks[at].Moves;
            for (var move = moves.Length - 1; move >= 0; move--) moves[move].Laid.Lift();
        }
    }

    public override void Leave()
    {
        foreach (var block in _blocks)
            foreach (ref readonly var move in block.Moves.AsSpan()) move.Laid.Leave();
    }

    public override string? ValueOf(EntityId entity, string part, string field)
    {
        foreach (var block in _blocks)
            foreach (ref readonly var move in block.Moves.AsSpan())
                if (move.Laid.Moves(entity, part, field)) return "";
        return null;
    }
}
