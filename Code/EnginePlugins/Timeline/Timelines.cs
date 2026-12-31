// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Animation.Clips;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline;

/// <summary>A world's timelines: what each <see cref="TimelinePlayer"/> moves, and the pass that plays them. What they laid is taken off at the start of
/// each pass and laid anew at its end, so that each sees the scene as it is without them, and what no timeline moves any more is as others left it. Of two
/// that move one thing, the one that began last has the last word.</summary>
public sealed class Timelines(GameApplication application, TimelineLive? live = null) : WorldModule
{
    /// <summary>What becomes of a timeline at the end of a pass.</summary>
    private enum Next : byte { GoesOn, IsLeft, IsPutBack }

    /// <summary>One player's.</summary>
    private sealed class Run(EntityId entity, TimelineStage stage)
    {
        public readonly EntityId Entity = entity;
        public readonly TimelineStage Stage = stage;
        /// <summary>What is bound, from the first time that it plays.</summary>
        public TimelineBinding? Binding;
        /// <summary>The timeline whose files are asked for.</summary>
        public Timeline? Timeline;
        public RolesGiven Roles;
        public bool HasRoles;
        /// <summary>Whether it is among those that are laid.</summary>
        public bool IsActive;
        public bool Leapt;
        public TimelineMoment Moment;
        public Next Next;
    }

    /// <summary>The most times that a frame goes round a timeline: a hundredth of a second long, it is passed more often than anyone can tell.</summary>
    private const int MostRounds = 100;

    private readonly Dictionary<EntityId, Run> _runs = [];
    private readonly List<Run> _all = [];
    /// <summary>In the order that they began.</summary>
    private readonly List<Run> _active = [];
    private readonly List<EntityId> _found = [];
    private readonly Dictionary<EntityId, Dictionary<string, EntityId>> _put = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    /// <summary>The clock's seconds since the first pass.</summary>
    private double _now;

    protected override void Initialize() { }

    // ---- For the game ----------------------------------------------------------------------------

    /// <summary>The timeline that a player plays, once it is loaded.</summary>
    public Timeline? Of(EntityId player)
    {
        ref var found = ref World.Entities.FindEvenDisabled<TimelinePlayer>(player);
        return Unsafe.IsNullRef(ref found) ? null : application.Resources.Get(found.Timeline);
    }

    /// <summary>Gives a role of a player's timeline to an entity, over what the player's component and the file say, for as long as the player is there; to
    /// none, and it is again as they say. Any number of them, at any time.</summary>
    public void Put(EntityId player, string role, EntityId entity)
    {
        ArgumentException.ThrowIfNullOrEmpty(role);
        if (!_put.TryGetValue(player, out var given)) _put[player] = given = new Dictionary<string, EntityId>(StringComparer.Ordinal);
        if (entity.IsNone) given.Remove(role);
        else given[role] = entity;
        if (_runs.TryGetValue(player, out var run)) run.HasRoles = false;
    }

    /// <summary>Goes to a marker of a player's timeline, as <see cref="TimelinePlayer.Seek"/> goes to a time: to a place that has a name in the file, wherever somebody moves it to.</summary>
    /// <returns>Whether there is such a player whose timeline is loaded and has that marker.</returns>
    public bool SeekTo(EntityId player, string marker)
    {
        if (Of(player)?.MarkerOf(marker) is not { } found) return false;
        World.Entities.FindEvenDisabled<TimelinePlayer>(player).Seek(found.At);
        return true;
    }

    /// <summary>The tracks of a player's timeline that move nothing, by their ids, each with why; none before it has begun.</summary>
    public IEnumerable<KeyValuePair<string, string>> ProblemsOf(EntityId player) => _runs.GetValueOrDefault(player)?.Binding?.Problems() ?? [];

    /// <summary>How a player is; null where there is none.</summary>
    internal PlayingState? StateOf(EntityId entity)
    {
        ref var player = ref World.Entities.FindEvenDisabled<TimelinePlayer>(entity);
        if (Unsafe.IsNullRef(ref player)) return null;
        var speed = _runs.TryGetValue(entity, out var run) && run.IsActive ? run.Moment.Speed : 0;
        return new PlayingState(player.Time, application.Resources.Get(player.Timeline)?.Length ?? 0, speed, player.Playing, player.Paused);
    }

    /// <summary>Who has the timeline of a file, <c>uid://…</c> or <c>res://…</c>: one that plays it, if any does; none for nobody.</summary>
    internal EntityId WhoPlays(string file)
    {
        var (found, assets) = (default(EntityId), application.Files.Assets);
        var path = assets.PathOf(file) ?? file;
        foreach (var chunk in World.Entities.Query<TimelinePlayer>())
        {
            var players = chunk.Column<TimelinePlayer>(0);
            for (var row = 0; row < players.Length; row++)
            {
                if (application.Resources.PathOf(players[row].Timeline) is not { } played || (assets.PathOf(played) ?? played) != path) continue;
                if (players[row].Playing) return chunk.Entities[row];
                if (found.IsNone) found = chunk.Entities[row];
            }
        }
        return found;
    }

    // ---- The pass --------------------------------------------------------------------------------

    /// <summary>Every player moved on.</summary>
    /// <param name="delta">The frame's seconds, as fast as the game goes.</param>
    /// <param name="clockDelta">The same by the clock, for the players that ignore how fast it goes.</param>
    internal void Update(float delta, float clockDelta)
    {
        _now += clockDelta;
        Gather();
        LiftLast(World);
        for (var at = _active.Count - 1; at >= 0; at--) _active[at].Binding!.Lift();
        var running = new RunningEntities(World);
        for (var at = 0; at < _all.Count; at++)
            if (!Step(_all[at], running, delta, clockDelta)) _all.RemoveAt(at--);
        foreach (var run in _active)
            if (run.IsActive) Lay(run);
        Settle(World);
        _active.RemoveAll(static run => !run.IsActive);
        live?.Tell(this);
    }

    /// <summary>Gives what several timelines may ask for at once to the one that was laid last, once all were.</summary>
    internal static void Settle(GameWorld world)
    {
        if (world.TryGetModule<SwitchedEntities>(out var switched)) switched.Settle();
        if (world.TryGetModule<LaidScriptFields>(out var scripts)) scripts.Settle();
        if (world.TryGetModule<LaidCuts>(out var cuts)) cuts.Settle();
        if (world.TryGetModule<LaidLast>(out var last)) last.Settle();
    }

    /// <summary>Takes off what goes by the others, before any of them is.</summary>
    internal static void LiftLast(GameWorld world)
    {
        if (world.TryGetModule<LaidLast>(out var last)) last.Lift();
    }

    /// <summary>Takes in the players that are new.</summary>
    private void Gather()
    {
        foreach (var chunk in World.Entities.Query<TimelinePlayer>())
        {
            var players = chunk.Column<TimelinePlayer>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < players.Length; row++)
                if (!players[row].Timeline.IsNone && !_runs.ContainsKey(entities[row])) _found.Add(entities[row]);
        }
        foreach (var entity in _found)
        {
            var run = new Run(entity, new TimelineStage(application, World, entity, Say));
            _runs.Add(entity, run);
            _all.Add(run);
        }
        _found.Clear();
    }

    /// <summary>What a player was asked for, and the frame's way along its timeline: whether it is still there.</summary>
    private bool Step(Run run, RunningEntities running, float delta, float clockDelta)
    {
        run.Next = Next.GoesOn;
        ref var found = ref World.Entities.FindEvenDisabled<TimelinePlayer>(run.Entity);
        if (Unsafe.IsNullRef(ref found))
        {
            Finish(run);
            if (run.IsActive) Lay(run);
            run.Stage.Assets.LetGo();
            _runs.Remove(run.Entity);
            _put.Remove(run.Entity);
            return false;
        }
        // Binding may move the component to another place, so a copy is worked on.
        var player = found;
        Step(run, ref player, running, delta, clockDelta);
        World.Entities.FindEvenDisabled<TimelinePlayer>(run.Entity) = player;
        return true;
    }

    private void Step(Run run, ref TimelinePlayer player, RunningEntities running, float delta, float clockDelta)
    {
        if (application.Resources.Get(player.Timeline) is not { } timeline)
        {
            if (run.IsActive) Finish(run);
            var isOnItsWay = application.Resources.StateOf(player.Timeline) == Core.Resources.ResourceState.Loading;
            if (isOnItsWay) return;
            if (application.Resources.ErrorOf(player.Timeline) is { } wrong && (player.Playing || player.Autoplay || player.Request != TimelineRequest.None)) Say($"A timeline could not be loaded and is not played: {wrong}");
            (player.Playing, player.Request) = (false, TimelineRequest.None);
            return;
        }
        Take(run, timeline, player.Roles);
        var isReady = run.Stage.Assets.Read();
        var runs = running.Has(run.Entity) && !World.Entities.IsDisabled<TimelinePlayer>(run.Entity) && World.Entities.IsActive(run.Entity);
        var seconds = !runs ? 0 : player.IgnoresTimeScale ? clockDelta : delta;
        if (seconds > 0 && !player.Started)
        {
            player.Started = true;
            if (player.Autoplay && !player.Playing) player.Play();
        }
        if (player.Request == TimelineRequest.Stop)
        {
            (player.Request, player.Position, player.Time) = (TimelineRequest.None, 0, 0);
            Finish(run);
            return;
        }
        if (!isReady || !Begin(run, ref player, timeline, isFlowing: seconds > 0)) return;
        if (player.Playing && !player.Paused && seconds > 0) Move(run, ref player, timeline, seconds * player.Speed);
        var isMoving = player.Playing && !player.Paused && runs;
        run.Moment = new TimelineMoment(player.Time, isMoving ? player.Speed * (player.IgnoresTimeScale ? 1 : World.Time.Scale) : 0, run.Leapt);
    }

    /// <summary>Has the run play the timeline that its player has now, with the roles that it gives.</summary>
    private void Take(Run run, Timeline timeline, in RolesGiven roles)
    {
        if (run.Timeline != timeline)
        {
            run.Timeline = timeline;
            run.Stage.Assets.Take(timeline);
            run.Binding?.Take(timeline);
        }
        if (!run.HasRoles || !AreSame(run.Roles, roles))
        {
            (run.HasRoles, run.Roles) = (true, roles);
            run.Stage.Give(roles, _put.GetValueOrDefault(run.Entity));
        }
        run.Stage.Look(_now);
    }

    private static bool AreSame(in RolesGiven first, in RolesGiven second) =>
        MemoryMarshal.AsBytes((ReadOnlySpan<RoleGiven>)first).SequenceEqual(MemoryMarshal.AsBytes((ReadOnlySpan<RoleGiven>)second));

    /// <summary>Does what the player was asked for, where its files are read: whether it is laid from now on, or as before.</summary>
    private bool Begin(Run run, ref TimelinePlayer player, Timeline timeline, bool isFlowing)
    {
        switch (player.Request)
        {
            case TimelineRequest.Play when !isFlowing:
                return run.IsActive;
            case TimelineRequest.Play:
                player.Position = player.From >= 0 ? MathF.Min(player.From, timeline.Length) : player.Speed < 0 ? timeline.Length : 0;
                // Begun again, it lies over those that began before.
                Leap(run, ref player);
                _active.Remove(run);
                _active.Add(run);
                run.IsActive = true;
                break;
            case TimelineRequest.Seek:
                player.Position = MathF.Min(player.From, timeline.Length);
                Leap(run, ref player);
                break;
            case TimelineRequest.Skip:
                if (!run.IsActive) player.Position = player.From >= 0 ? MathF.Min(player.From, timeline.Length) : player.Speed < 0 ? timeline.Length : 0;
                Activate(run, timeline);
                Skip(run, ref player, timeline);
                return true;
        }
        player.Request = TimelineRequest.None;
        // One that plays though it never began here was loaded with its world, or copied from another.
        if (player.Playing && !run.IsActive) Activate(run, timeline);
        if (run.IsActive) run.Binding ??= new TimelineBinding(run.Stage, timeline);
        player.Time = player.Loop.TimeShown(player.Position, timeline.Length);
        return run.IsActive;
    }

    private static void Leap(Run run, ref TimelinePlayer player) => (run.Leapt, player.Fresh) = (true, true);

    private void Activate(Run run, Timeline timeline)
    {
        run.Binding ??= new TimelineBinding(run.Stage, timeline);
        if (run.IsActive) return;
        (run.IsActive, run.Leapt) = (true, true);
        _active.Add(run);
    }

    /// <summary>Goes some of the timeline's seconds on, says the marks on the way, and ends it at its end.</summary>
    private void Move(Run run, ref TimelinePlayer player, Timeline timeline, float seconds)
    {
        var (length, loop) = (timeline.Length, player.Loop);
        var to = player.Position + seconds;
        run.Binding!.Fit();
        PassAll(run.Binding, loop, length, player.Position, to, player.Fresh);
        // Come to just where it goes round again, it has the other end still before it.
        player.Fresh = loop == LoopMode.Repeat && to != player.Position && length > 0 && to % length == 0;
        // Ended at the end it goes toward, or past either.
        var isOver = loop == LoopMode.None && (to >= length || to < 0 || (seconds < 0 && to <= 0));
        player.Position = loop.InRound(to, length);
        player.Time = loop.TimeShown(player.Position, length);
        if (isOver) End(run, ref player, timeline);
    }

    /// <summary>Tells a timeline's tracks each straight way of a frame: one, or as many as it turned round in it.</summary>
    /// <param name="from">Where it was in its round, there and back again being one.</param>
    /// <param name="to">Where it is, counted on from there.</param>
    private static void PassAll(TimelineBinding binding, LoopMode loop, float length, float from, float to, bool withStart)
    {
        if (loop == LoopMode.None || !(length > 0))
        {
            binding.Pass(new TimelineLeg(Math.Clamp(from, 0, length), Math.Clamp(to, 0, length), withStart, IsSkipped: false));
            return;
        }
        var isBackwards = to < from;
        // Which time along the timeline, there or back, it is: a turn stands between one and the next.
        var way = isBackwards ? (int)MathF.Ceiling(from / length) - 1 : (int)MathF.Floor(from / length);
        for (var turns = 0; turns < MostRounds; turns++, way += isBackwards ? -1 : 1)
        {
            var (start, end) = (way * length, (way + 1) * length);
            var till = isBackwards ? MathF.Max(to, start) : MathF.Min(to, end);
            var isBack = loop == LoopMode.PingPong && (way & 1) != 0;
            binding.Pass(new TimelineLeg(In(from), In(till), withStart, IsSkipped: false));
            if (till == to) return;
            from = till;
            // Round again begins at the other end, which is not passed yet; at a turn back the end was.
            withStart = loop == LoopMode.Repeat;

            float In(float place) => isBack ? end - place : place - start;
        }
    }

    private void Skip(Run run, ref TimelinePlayer player, Timeline timeline)
    {
        player.Request = TimelineRequest.None;
        var end = player.Speed < 0 ? 0 : timeline.Length;
        run.Binding!.Fit();
        run.Binding.Pass(new TimelineLeg(player.Loop.TimeShown(player.Position, timeline.Length), end, player.Fresh || run.Leapt, IsSkipped: true));
        (player.Position, player.Time, player.Fresh, run.Leapt) = (end, end, false, true);
        End(run, ref player, timeline);
        run.Moment = new TimelineMoment(end, 0, Leapt: true);
    }

    /// <summary>It came to its end.</summary>
    private void End(Run run, ref TimelinePlayer player, Timeline timeline)
    {
        player.Playing = false;
        World.Messages.Send(run.Entity, new TimelinePlayer.Finished());
        run.Next = timeline.AtEnd switch { TimelineEnd.Keep => Next.IsLeft, TimelineEnd.PutBack => Next.IsPutBack, _ => Next.GoesOn };
    }

    /// <summary>It is over before its end: stopped, or its player gone.</summary>
    private static void Finish(Run run) => run.Next = run.Timeline?.AtEnd == TimelineEnd.Keep ? Next.IsLeft : Next.IsPutBack;

    private static void Lay(Run run)
    {
        var binding = run.Binding!;
        if (run.Next == Next.IsPutBack) binding.PutBack();
        else
        {
            binding.Fit();
            binding.Lay(run.Moment);
            if (run.Next == Next.IsLeft) binding.Leave();
        }
        run.Leapt = false;
        run.IsActive = run.Next == Next.GoesOn;
    }

    private void Say(string problem)
    {
        if (_said.Add(problem)) Log.Warning(problem);
    }

    /// <summary>Lets go of the files; what is laid goes with the world.</summary>
    public override void Dispose()
    {
        foreach (var run in _all) run.Stage.Assets.LetGo();
        _all.Clear();
        _active.Clear();
        _runs.Clear();
        base.Dispose();
    }
}
