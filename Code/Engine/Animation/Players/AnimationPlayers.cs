// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Players;

/// <summary>
/// What the players' clips are bound to, and the pass that plays them: every player moved on by the frame's time, then
/// each group, a player and the layers over it, whose pose changed posed on the job threads, its own player's clip,
/// then each layer that plays put on that, the lowest first. What a group put at its last pass and puts no more goes
/// back to its rest.
/// </summary>
public sealed partial class AnimationPlayers : WorldModule
{
    private const int GroupsAtOnce = 8;

    private readonly record struct Turn(EntityId Entity, EntityId Base, int Order, bool Moved);
    private readonly record struct Group(int First, int Count, AnimationRig Rig);
    private readonly record struct Said(EntityId Entity, bool Started, short Animation);

    private static readonly Comparison<Turn> GroupOrder = (first, second) =>
    {
        if (first.Base != second.Base) return first.Base.Value.CompareTo(second.Base.Value);
        var ownFirst = first.Entity == first.Base;
        if (ownFirst != (second.Entity == second.Base)) return ownFirst ? -1 : 1;
        if (first.Order != second.Order) return first.Order.CompareTo(second.Order);
        return first.Entity.Value.CompareTo(second.Entity.Value);
    };

    private readonly Dictionary<EntityId, AnimationRig> _rigs = [];
    private readonly Dictionary<EntityId, MaskCache> _masks = [];
    private readonly List<Turn> _turns = [];
    private readonly List<Group> _groups = [];
    private readonly List<Said> _said = [];
    private readonly List<(EntityId Entity, ClipEvent Passed)> _reached = [];
    private readonly List<EntityId> _gone = [];
    private readonly PoseWork _work;
    private SkeletonPoses _poses = null!;
    private ushort _playerId;

    public AnimationPlayers() => _work = new PoseWork(this);

    /// <summary>What a library's handle is found through: given by the animation plugin's service as the world is
    /// made.</summary>
    public ResourceManager? Resources { get; set; }

    protected override void Initialize()
    {
        _poses = World.ModuleOrAdd<SkeletonPoses>();
        _playerId = World.Entities.Id<AnimationPlayer>();
    }

    private ResourceManager? ResourcesNow => Resources ?? _poses.Resources;

    /// <summary>The library a player plays, or null.</summary>
    public AnimationLibrary? LibraryOf(in AnimationPlayer player) => ResourcesNow?.Get(player.Library);

    /// <summary>Every player moved on <paramref name="delta"/> seconds, and every group whose pose changed posed: see
    /// the type.</summary>
    public void Update(float delta)
    {
        _said.Clear();
        _turns.Clear();
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<AnimationPlayer>())
        {
            var players = chunk.Column<AnimationPlayer>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < players.Length; row++)
            {
                var moved = Advance(entities[row], ref players[row], running.Has(entities[row]) ? delta : 0);
                _turns.Add(new Turn(entities[row], BaseOf(entities[row], players[row]), players[row].Order, moved));
            }
        }
        var turns = CollectionsMarshal.AsSpan(_turns);
        turns.Sort(GroupOrder);
        _groups.Clear();
        for (var first = 0; first < turns.Length;)
        {
            var groupBase = turns[first].Base;
            var end = first + 1;
            var moved = turns[first].Moved;
            for (; end < turns.Length && turns[end].Base == groupBase; end++) moved |= turns[end].Moved;
            if (!groupBase.IsNone && moved && turns[first].Entity == groupBase)
                _groups.Add(new Group(first, end - first, Prepare(turns.Slice(first, end - first))));
            first = end;
        }
        _poses.Jobs.Run(_work, _groups.Count, GroupsAtOnce);
        foreach (var chunk in World.Entities.Query<AnimationPlayer>())
        {
            foreach (ref var player in chunk.Column<AnimationPlayer>(0))
            {
                if (player.FadeLength > 0 && player.Fade >= player.FadeLength) player.FadeLength = 0;
                player.PosedLook = player.Look();
            }
        }
        foreach (var said in _said)
        {
            if (said.Started) World.Messages.Send(said.Entity, new AnimationPlayer.AnimationStarted(said.Animation));
            else World.Messages.Send(said.Entity, new AnimationPlayer.AnimationFinished(said.Animation));
        }
        foreach (var (entity, passed) in _reached) World.Messages.Send(entity, new ClipEventReached(passed.Name, passed.Number, passed.Text));
        _reached.Clear();
        ForgetDead();
    }

    /// <summary>The player whose group the one on <paramref name="entity"/> is in: its own, or the one it plays over;
    /// none for a layer over what is no player, or is a layer.</summary>
    private EntityId BaseOf(EntityId entity, in AnimationPlayer player)
    {
        if (player.Over.IsNone || player.Over == entity) return entity;
        ref var under = ref World.Entities.Find<AnimationPlayer>(player.Over, _playerId);
        if (Unsafe.IsNullRef(ref under) || !(under.Over.IsNone || under.Over == player.Over)) return default;
        return player.Over;
    }

    /// <summary>Moves a player on by the frame's time: what it was asked, its autoplay, where it is and how far its
    /// fade has gone. Whether what it poses changed.</summary>
    private bool Advance(EntityId entity, ref AnimationPlayer player, float delta)
    {
        var flowing = delta > 0;
        var moved = player.PosedLook != 0 && player.PosedLook != player.Look();
        switch (player.Request)
        {
            case PlayerRequest.Stop:
                player.Request = PlayerRequest.None;
                player.Playing = false;
                player.Position = 0;
                player.Next = AnimationPlayer.NoAnimation;
                player.FadeLength = 0;
                // A layer stopped shows no more.
                moved = !player.Over.IsNone;
                break;
            case PlayerRequest.Play when flowing:
                player.Request = PlayerRequest.None;
                Start(entity, ref player, player.Wanted, player.From, player.Blend >= 0 ? player.Blend : player.DefaultBlend);
                moved = true;
                break;
            case PlayerRequest.Seek:
                player.Request = PlayerRequest.None;
                player.Position = player.From;
                moved = true;
                break;
        }
        if (!player.Started && flowing)
        {
            player.Started = true;
            if (player.Autoplay != AnimationPlayer.NoAnimation && !player.Playing)
            {
                Start(entity, ref player, player.Autoplay, 0, 0);
                moved = true;
            }
        }
        if (!player.Playing || player.Paused || !flowing) return moved;
        if (LibraryOf(player) is not { } library) return moved;
        var playing = library.PlayableAt(player.Current);
        if (playing.IsNone)
        {
            player.Playing = false;
            return moved;
        }
        var blend = new Vector2(player.BlendX, player.BlendY);
        var direction = player.Backwards ? -1f : 1f;
        var startedAt = player.Position;
        player.Position += delta * player.Speed * direction * library.RateOf(playing, blend);
        PassEvents(entity, library, playing, blend, startedAt, player.Position, player.Fresh);
        player.Fresh = false;
        var length = playing.Length;
        var ended = false;
        switch (playing.Loop)
        {
            case LoopMode.None:
                // Ended at the end it goes toward, or past either.
                if (player.Position >= length || player.Position < 0 || (player.Backwards && player.Position <= 0))
                {
                    player.Position = Math.Clamp(player.Position, 0, length);
                    ended = true;
                }
                break;
            case LoopMode.Repeat:
                player.Position = length > 0 ? Wrapped(player.Position, length) : 0;
                break;
            default:
                player.Position = length > 0 ? Wrapped(player.Position, length * 2) : 0;
                break;
        }
        // What it fades out of goes on as it was, until the fade is done.
        if (player.FadeLength > 0)
        {
            player.Fade += MathF.Abs(delta * player.Speed);
            var before = library.PlayableAt(player.Fading);
            if (!before.IsNone)
            {
                player.FadingPosition += delta * player.Speed * direction * library.RateOf(before, blend);
                var beforeLength = before.Length;
                player.FadingPosition = before.Loop switch
                {
                    LoopMode.None => Math.Clamp(player.FadingPosition, 0, beforeLength),
                    LoopMode.Repeat => beforeLength > 0 ? Wrapped(player.FadingPosition, beforeLength) : 0,
                    _ => beforeLength > 0 ? Wrapped(player.FadingPosition, beforeLength * 2) : 0,
                };
            }
        }
        if (!ended) return true;
        player.Playing = false;
        _said.Add(new Said(entity, false, player.Current));
        if (player.Next != AnimationPlayer.NoAnimation)
        {
            // Posed at its end, before what follows starts.
            if (BaseOf(entity, player) == entity) PoseAlone(entity, ref player);
            var next = player.Next;
            player.Next = AnimationPlayer.NoAnimation;
            Start(entity, ref player, next, 0, player.DefaultBlend);
        }
        return true;
    }

    /// <summary>Each event passed between two positions of what it plays, kept to be sent once the pass is done: a
    /// clip's own, or a blend space's of the clip it plays the most of, as far through it as through the space.</summary>
    private void PassEvents(EntityId entity, AnimationLibrary library, Playable playing, Vector2 blend, float from, float to, bool fromStart)
    {
        var sink = new EventSink(_reached, entity);
        if (playing.Clip is { } clip)
        {
            clip.EventsPassed(from, to, fromStart, ref sink);
            return;
        }
        var clips = library.PointClips(playing.Space!);
        if (clips.Length == 0) return;
        Span<float> weights = stackalloc float[clips.Length];
        playing.Space!.WeightsAt(blend, weights);
        var most = 0;
        for (var at = 1; at < weights.Length; at++)
            if (weights[at] > weights[most]) most = at;
        if (clips[most] is { } played) played.EventsPassed(from * played.Length, to * played.Length, fromStart, ref sink);
    }

    /// <summary>Keeps each event passed for its entity.</summary>
    private readonly struct EventSink(List<(EntityId Entity, ClipEvent Passed)> reached, EntityId entity) : IClipEventSink
    {
        public void Reached(in ClipEvent passed) => reached.Add((entity, passed));
    }

    /// <summary>The floored remainder: never below nought, where <c>%</c> keeps the sign of the value.</summary>
    private static float Wrapped(float value, float length)
    {
        var left = value % length;
        return left < 0 ? left + length : left;
    }

    private void Start(EntityId entity, ref AnimationPlayer player, short animation, float from, float blend)
    {
        if (LibraryOf(player) is not { } library)
        {
            player.Playing = false;
            return;
        }
        var playing = library.PlayableAt(animation);
        if (playing.IsNone)
        {
            var thing = World.EntityOf(entity);
            Log.Warning($"{thing} has no animation {animation} in {library.Source} to play", thing);
            player.Playing = false;
            return;
        }
        // A change from another fades out of it, from where it was: a layer's only from one it showed, and in over what
        // is under it from none.
        var before = player.Current;
        var layer = !player.Over.IsNone;
        player.FadeLength = 0;
        player.Fading = AnimationPlayer.NoAnimation;
        if (blend > 0)
        {
            var shown = !layer || player.Shown;
            if (shown && before != animation && !library.PlayableAt(before).IsNone)
            {
                player.Fading = before;
                player.FadingPosition = player.Position;
                player.Fade = 0;
                player.FadeLength = blend;
            }
            else if (layer && !player.Shown)
            {
                player.Fade = 0;
                player.FadeLength = blend;
            }
        }
        player.Current = animation;
        player.Position = from == AnimationPlayer.FromTheEnd ? playing.Length : from;
        player.Playing = true;
        player.Fresh = true;
        _said.Add(new Said(entity, true, animation));
    }

    /// <summary>The rig of the group whose players are <paramref name="group"/>, its own first, with every clip each
    /// plays bound and each layer's mask found: what a pass on the job threads only reads.</summary>
    private AnimationRig Prepare(ReadOnlySpan<Turn> group)
    {
        var rig = RigOf(group[0].Entity);
        foreach (var turn in group)
        {
            ref var player = ref World.Entities.Find<AnimationPlayer>(turn.Entity, _playerId);
            if (Unsafe.IsNullRef(ref player) || LibraryOf(player) is not { } library) continue;
            BindPlayable(rig, library, library.PlayableAt(player.Current));
            if (player.FadeLength > 0) BindPlayable(rig, library, library.PlayableAt(player.Fading));
        }
        // Each layer's mask once every slot is known.
        foreach (var turn in group[1..])
        {
            ref var player = ref World.Entities.Find<AnimationPlayer>(turn.Entity, _playerId);
            if (!Unsafe.IsNullRef(ref player) && player.Mask != AnimationPlayer.NoAnimation && LibraryOf(player) is { } library)
                MaskOf(turn.Entity).Prepare(library, player.Mask, rig);
        }
        return rig;
    }

    private static void BindPlayable(AnimationRig rig, AnimationLibrary library, Playable playable)
    {
        if (playable.Clip != null) rig.BindingOf(library, playable.Clip);
        else if (playable.Space != null)
            foreach (var clip in library.PointClips(playable.Space))
                if (clip != null) rig.BindingOf(library, clip);
    }

    private AnimationRig RigOf(EntityId root)
    {
        if (_rigs.TryGetValue(root, out var rig) && rig.StillFits()) return rig;
        rig = new AnimationRig(World, _poses, ResourcesNow, root);
        _rigs[root] = rig;
        return rig;
    }

    private MaskCache MaskOf(EntityId layer)
    {
        if (!_masks.TryGetValue(layer, out var mask)) _masks[layer] = mask = new MaskCache();
        return mask;
    }

    /// <summary>A player posed by itself, at once, with no layers: what a clip ending poses before the next of its
    /// queue starts.</summary>
    private void PoseAlone(EntityId entity, ref AnimationPlayer player)
    {
        var rig = Prepare([new Turn(entity, entity, player.Order, true)]);
        PoseGroup(rig, entity, [], whole: false);
    }

    /// <summary>A group posed: its player's clip, then each layer that plays put on that, the lowest first; then what
    /// the last whole pass put and this one did not back at its rest.</summary>
    private void PoseGroup(AnimationRig rig, EntityId root, ReadOnlySpan<Turn> layers, bool whole)
    {
        ref var player = ref World.Entities.Find<AnimationPlayer>(root, _playerId);
        if (Unsafe.IsNullRef(ref player)) return;
        var posed = rig.Posed;
        posed.Clear();
        SampleInto(rig, posed, player);
        foreach (var turn in layers)
        {
            ref var layer = ref World.Entities.Find<AnimationPlayer>(turn.Entity, _playerId);
            if (Unsafe.IsNullRef(ref layer)) continue;
            layer.Shown = false;
            if (!layer.Playing) continue;
            var weight = Math.Clamp(layer.Weight, 0, 1);
            // One coming in over what is under it, from none.
            if (layer.FadeLength > 0 && layer.Fading == AnimationPlayer.NoAnimation) weight *= Math.Clamp(layer.Fade / layer.FadeLength, 0, 1);
            rig.Layer.Clear();
            if (!SampleInto(rig, rig.Layer, layer)) continue;
            layer.Shown = true;
            if (!(weight > 0)) continue;
            var mask = layer.Mask == AnimationPlayer.NoAnimation ? null : _masks.GetValueOrDefault(turn.Entity);
            posed.LayerOver(rig, rig.Layer, weight, layer.Mode, mask);
        }
        posed.Put(rig);
        if (whole) rig.PutBackWhatWasWorn();
    }

    /// <summary>What a player plays where it is, into <paramref name="into"/>: a blend space's clips each as far as its
    /// blend says, faded in over what it played before while a change fades. False where it plays nothing its library
    /// has.</summary>
    private bool SampleInto(AnimationRig rig, Pose into, in AnimationPlayer player)
    {
        if (LibraryOf(player) is not { } library) return false;
        var now = library.PlayableAt(player.Current);
        if (now.IsNone) return false;
        var blend = new Vector2(player.BlendX, player.BlendY);
        PlayedInto(rig, into, library, now, player.Position, blend);
        if (player.FadeLength <= 0) return true;
        var before = library.PlayableAt(player.Fading);
        if (before.IsNone) return true;
        rig.Faded.Clear();
        PlayedInto(rig, rig.Faded, library, before, player.FadingPosition, blend);
        into.FadeOver(rig, rig.Faded, Math.Clamp(player.Fade / player.FadeLength, 0, 1));
        return true;
    }

    private static void PlayedInto(AnimationRig rig, Pose into, AnimationLibrary library, Playable playable, float position, Vector2 blend)
    {
        if (playable.Clip is { } clip)
        {
            rig.Sample(clip, rig.BindingOf(library, clip), TimeIn(clip.Length, clip.Loop, position), 1, into);
            return;
        }
        var space = playable.Space!;
        // Each as far through as the others: their steps fall together.
        var clips = library.PointClips(space);
        Span<float> weights = stackalloc float[clips.Length];
        space.WeightsAt(blend, weights);
        var through = TimeIn(1, space.Loop, position);
        for (var at = 0; at < clips.Length; at++)
        {
            if (!(weights[at] > 0) || clips[at] is not { } played) continue;
            rig.Sample(played, rig.BindingOf(library, played), through * played.Length, weights[at], into);
        }
        into.Settle(rig);
    }

    /// <summary>Where in something that lasts <paramref name="length"/> a position is: back and forth for one that
    /// goes back and forth.</summary>
    private static float TimeIn(float length, LoopMode loop, float position) =>
        loop == LoopMode.PingPong && position > length ? length * 2 - position : position;

    /// <summary>Poses <paramref name="root"/> and what is under it as <paramref name="clip"/> says they are
    /// <paramref name="time"/> seconds in, with no player: what an editor shows as it scrubs. What a track cannot move
    /// is passed over.</summary>
    public void Pose(EntityId root, AnimationClip clip, float time)
    {
        var rig = new AnimationRig(World, _poses, ResourcesNow, root);
        var binding = rig.BindOnce(clip);
        rig.Posed.Clear();
        rig.Sample(clip, binding, time, 1, rig.Posed);
        rig.Posed.Put(rig);
    }

    /// <summary>The target a track of <paramref name="root"/>'s player names <paramref name="entity"/> by: empty for
    /// the root, otherwise the names down from it, <c>Panel/Title</c>. Null for one not under the root, or under one
    /// with no name.</summary>
    public string? TargetPath(EntityId root, EntityId entity)
    {
        if (entity == root) return "";
        var names = new List<string>();
        for (var at = entity; at != root; at = World.Tree.ParentOf(at))
        {
            if (at.IsNone || World.Tree.NameOf(at) is not { } name) return null;
            names.Add(name);
        }
        names.Reverse();
        return string.Join('/', names);
    }

    private void ForgetDead()
    {
        _gone.Clear();
        foreach (var root in _rigs.Keys)
            if (!World.Entities.IsAlive(root)) _gone.Add(root);
        foreach (var root in _gone) _rigs.Remove(root);
        _gone.Clear();
        foreach (var layer in _masks.Keys)
            if (!World.Entities.IsAlive(layer)) _gone.Add(layer);
        foreach (var layer in _gone) _masks.Remove(layer);
    }

    private sealed class PoseWork(AnimationPlayers players) : IRangeWork
    {
        public void Run(int start, int end)
        {
            var turns = CollectionsMarshal.AsSpan(players._turns);
            for (var at = start; at < end; at++)
            {
                var group = players._groups[at];
                players.PoseGroup(group.Rig, turns[group.First].Entity, turns.Slice(group.First + 1, group.Count - 1), whole: true);
            }
        }
    }
}

/// <summary>Every player moved on and every group whose pose changed posed, before the game's systems.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class AnimatePlayers : AnimatingSystem
{
    private AnimationPlayers _players = null!;

    protected override void OnAdded() => _players = World.ModuleOrAdd<AnimationPlayers>();

    protected override void Update() => _players.Update(Time.Delta);
}
