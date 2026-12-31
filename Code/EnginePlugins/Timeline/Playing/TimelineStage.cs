// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What a timeline and all those inside it share while one player or one tool plays them.</summary>
internal sealed class TimelineStage
{
    /// <summary>The least seconds between two tries to find what is missing where things only came and went: a game may make something each frame.</summary>
    private const double BetweenTries = 0.5;

    private readonly Action<string>? _say;
    private readonly SkeletonPoses _poses;
    private readonly AnimationPlayers _players;
    private readonly Dictionary<string, EntityId> _given = new(StringComparer.Ordinal);
    private AnimationRig? _rig;
    private ulong _structureSeen;
    private int _posesSeen, _readSeen;
    private long _scriptsSeen;
    private double _nextTry;

    /// <param name="say">Tells of a problem while the game runs; null for a tool that shows a still world, and asks for the problems itself.</param>
    /// <param name="instead">What is played in place of files, by the names that blocks have for them.</param>
    public TimelineStage(GameApplication application, GameWorld world, EntityId player, Action<string>? say, Dictionary<string, object>? instead = null)
    {
        (Application, World, Player, _say) = (application, world, player, say);
        Assets = new TimelineAssets(application, readsAtOnce: IsStill) { Instead = instead };
        _poses = world.ModuleOrAdd<SkeletonPoses>();
        _players = world.ModuleOrAdd<AnimationPlayers>();
    }

    public GameApplication Application { get; }
    public GameWorld World { get; }
    public EntityId Player { get; }
    public bool IsStill => _say is null;
    public TimelineAssets Assets { get; }

    public AnimationRig Rig => _rig ??= _players.NewRig(Player);

    /// <summary>Counts up when the scene, the skeletons or what is read of the files changed: what could not be bound before may be now. For things that came and went at most
    /// every half second, so that what comes after a while is found at once.</summary>
    public int Changes { get; private set; }

    /// <summary>Counts up when a role was given to another.</summary>
    public int Givings { get; private set; }

    /// <summary>Looks at what changed since the last time: once a frame, before anything is bound.</summary>
    /// <param name="now">Seconds by a clock of the caller's.</param>
    public void Look(double now)
    {
        if (_rig is { } rig && !rig.StillFits()) _rig = null;
        var scripts = World.TryGetModule<Scripts>(out var all) ? all.Added : 0;
        if (_posesSeen == _poses.Generation && _readSeen == Assets.Changes)
        {
            if (_structureSeen == World.Entities.Structure && _scriptsSeen == scripts) return;
            if (now < _nextTry && !IsStill) return;
        }
        (_structureSeen, _scriptsSeen, _posesSeen, _readSeen, _nextTry) = (World.Entities.Structure, scripts, _poses.Generation, Assets.Changes, now + BetweenTries);
        Changes++;
    }

    /// <summary>Does something that makes and takes away things of its own, which is no change of the scene.</summary>
    public T Unnoticed<T>(Func<T> work)
    {
        var before = World.Entities.Structure;
        try
        {
            return work();
        }
        finally
        {
            if (_structureSeen == before) _structureSeen = World.Entities.Structure;
        }
    }

    /// <summary>Leaves a value in a field of the scene, which has what the value holds from now on.</summary>
    /// <param name="field">Its name with its component's or its script's.</param>
    public void Leave(EntityId entity, string field, HeldResources value)
    {
        Assets.HandOver(value);
        World.ModuleOrAdd<LeftResources>().Leave(entity, field, value);
    }

    /// <summary>Tells what is wrong with a timeline, once all of its files were looked at.</summary>
    public void Say(string problem, Timeline timeline)
    {
        if (Assets.AreRead) _say?.Invoke($"{timeline.Source}: {problem}");
    }

    /// <summary>Who is given a role in place of the one that the file names; none where nobody is.</summary>
    public EntityId GivenTo(string role) => _given.GetValueOrDefault(role);

    /// <summary>Gives the roles that a player's component says, and over them those of <paramref name="more"/>.</summary>
    public void Give(in RolesGiven roles, IReadOnlyDictionary<string, EntityId>? more)
    {
        _given.Clear();
        foreach (ref readonly var given in (ReadOnlySpan<RoleGiven>)roles)
            if (given.Role.Number != 0 && !given.Entity.IsNone) _given[given.Role.ToString()] = given.Entity;
        if (more is not null)
            foreach (var (role, entity) in more) _given[role] = entity;
        Givings++;
        Changes++;
    }
}
