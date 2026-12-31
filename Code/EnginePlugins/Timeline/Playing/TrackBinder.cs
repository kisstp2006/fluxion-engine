// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What a track is bound with: the world, who has its role, and the files that are read.</summary>
public sealed class TrackBinder
{
    internal TrackBinder(TimelineBinding timeline) => Timeline = timeline;

    internal TimelineBinding Timeline { get; }

    /// <summary>Why the track moves nothing, as it said itself; null where it did not.</summary>
    internal string? Why { get; set; }

    /// <summary>What holds the values that the track's keys were read as.</summary>
    internal List<HeldResources> Held { get; } = [];

    /// <summary>The entities that keys name and that are not here.</summary>
    internal List<Uuid> Missing { get; } = [];

    /// <summary>The tracks that the one that is bound follows, and that its parts do.</summary>
    internal List<KeyedTrack> Followed { get; } = [];

    /// <summary>Who had each other role that the track asked for.</summary>
    internal Dictionary<string, EntityId> Named { get; } = [];

    /// <summary>Makes ready for the next track.</summary>
    internal void Begin(EntityId entity)
    {
        (Entity, Why) = (entity, null);
        Followed.Clear();
        Held.Clear();
        Missing.Clear();
        Named.Clear();
    }

    public GameApplication Application => Timeline.Stage.Application;
    public GameWorld World => Timeline.Stage.World;

    /// <summary>What the timeline's files are asked for from.</summary>
    public TimelineAssets Assets => Timeline.Stage.Assets;

    /// <summary>The entity that plays the timeline; none where a tool shows one that nothing plays.</summary>
    public EntityId Player => Timeline.Stage.Player;

    /// <summary>Who has the track's role.</summary>
    public EntityId Entity { get; internal set; }

    /// <summary>Whether a tool shows a time of the timeline in a world that does not run: nothing is to be made then, no sound is to start, and
    /// all that is changed must be given back to the byte.</summary>
    public bool IsStill => Timeline.Stage.IsStill;

    /// <summary>What finds a field, a bone, a morph or an expression by a track's words, and writes it. Another once a skeleton is another: what
    /// is bound with it does not fit then (<see cref="TrackPlaying.StillFits"/>).</summary>
    public AnimationRig Rig => Timeline.Stage.Rig;

    /// <summary>Who has another role; none for one that nobody has.</summary>
    public EntityId RoleOf(string name) => Named[name] = Timeline.RoleOf(name);

    /// <summary>Reads each key's value, as a scene reads it, with the options and the holder of resources that it needs. A file or an entity that a key names and that is not
    /// there is told of: the field has nothing then, as in a scene. An entity is named as the file of the player's scene does, and means that of its instance.</summary>
    internal T[] ValuesOf<T>(IReadOnlyList<TimelineKey> keys, Func<TimelineKey, SceneLoadOptions, HeldResources, T> read)
    {
        foreach (var key in keys)
            if (TimelineAssets.FileIn(key) is { } file && file.StartsWith(AssetId.Scheme, StringComparison.Ordinal) && Application.Files.Assets.PathOf(file) is null) Refuse($"{file} does not exist");
        var options = new SceneLoadOptions { Files = Application.Files, Resources = Application.Resources, Near = Player, Missing = Missing };
        var values = Timeline.Stage.Unnoticed<T[]>(() => [.. keys.Select(Read)]);
        if (Missing.Count > 0) Refuse($"entity {Missing[0]} of a key does not exist");
        return values;

        T Read(TimelineKey key)
        {
            var held = Assets.ForValue();
            Held.Add(held);
            return read(key, options, held);
        }
    }

    /// <summary>A track as it is played: with the keys of the one that it follows, if any. Null where there are none to be had, which is told of.</summary>
    internal T? WithKeys<T>(T track) where T : KeyedTrack
    {
        var played = (T)Timeline.Timeline.AsPlayed(track, out var followed, out var wrong);
        Followed.AddRange(followed);
        if (wrong.Length == 0) return played;
        Refuse(wrong);
        return null;
    }

    /// <summary>Says why the track moves nothing. It is tried again once the scene has changed.</summary>
    /// <returns>Null, to be given back at once.</returns>
    public TrackPlaying? Refuse(string why)
    {
        Why = why;
        return null;
    }
}
