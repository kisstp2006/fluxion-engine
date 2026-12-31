// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Tells what a track would make of a field that a still world has only as a text, for none of the game's own code runs there: its scripts, and components of
/// its own. Nothing is seen to move; an inspector shows the value.</summary>
internal sealed class KeptPlaying : TrackPlaying
{
    private const string TypeKey = "type";

    private readonly ValueTrack _track;
    private readonly EntityId _entity;
    /// <summary>The keys on their way to each other; null where each is held until the next.</summary>
    private readonly AnimationTrack? _way;
    private readonly bool _isWhole;
    private float _time;
    private bool _isLaid;

    private KeptPlaying(ValueTrack track, EntityId entity, AnimationTrack? way, bool isWhole) => (_track, _entity, _way, _isWhole) = (track, entity, way, isWhole);

    /// <summary>Whether the entity's script of the track is there as a text alone.</summary>
    public static bool IsKept(ScriptTrack track, TrackBinder binder) =>
        binder.IsStill && binder.World.TryGetModule<SceneKept>(out var kept) && kept.UnknownScriptsOf(binder.Entity).Any(text => TypeOf(text) == track.Script);

    /// <summary>Whether the entity's component of the track is there as a text alone.</summary>
    public static bool IsKept(PropertyTrack track, TrackBinder binder) =>
        binder.IsStill && binder.World.TryGetModule<SceneKept>(out var kept) && kept.UnknownOf(binder.Entity).Any(component => track.Field.StartsWith(component.Key + '.', StringComparison.Ordinal));

    public static TrackPlaying? Of(ScriptTrack track, TrackBinder binder)
    {
        var type = ScriptTypes.Find(track.Script)?.Field(track.Field)?.ValueType;
        return Of(track, binder, type is null ? null : ScriptValues.KindOf(type), type is not null && ScriptValues.IsWhole(type));
    }

    public static TrackPlaying? Of(PropertyTrack track, TrackBinder binder) => Of(track, binder, PropertyField.Resolve(track.Field, out _)?.Kind);

    /// <param name="isWhole">Whether the field holds whole numbers only.</param>
    /// <param name="kind">What the field holds; null where the code that has it is not here, and the keys themselves have to tell.</param>
    private static TrackPlaying? Of(ValueTrack track, TrackBinder binder, ValueKind? kind, bool isWhole = false)
    {
        var known = kind ?? KeyValues.KindOf(track);
        if (known is ValueKind.Flag or ValueKind.Name) known = ValueKind.None;
        if (kind is null && track.Over != TrackOver.Set) return new KeptPlaying(track, binder.Entity, null, isWhole);
        if (known == ValueKind.None) return TrackSource.WhyNoSteps(track) is { } none ? binder.Refuse(none) : new KeptPlaying(track, binder.Entity, null, isWhole);
        // What is put over another has none here to be put over: only that it could be is told.
        if (TrackSource.Of(track, known, out var wrong) is null) return binder.Refuse(wrong);
        var way = new AnimationTrack("", "");
        return track.Over != TrackOver.Set || KeyValues.TryRead(track, known, way, out _) ? new KeptPlaying(track, binder.Entity, way, isWhole) : null;
    }

    private static string? TypeOf(string script)
    {
        using var document = JsonDocument.Parse(script, HandWrittenJson.Document);
        return document.RootElement.TryGetProperty(TypeKey, out var type) ? type.GetString() : null;
    }

    /// <summary>Whether a tool's name of a script's field, <c>scripts/Door</c> and <c>speed</c>, is the one that a track moves.</summary>
    public static bool IsOf(ScriptTrack track, string part, string field) =>
        part.StartsWith(TimelinePose.Scripts, StringComparison.Ordinal) && part.AsSpan(TimelinePose.Scripts.Length).SequenceEqual(track.Script) && field == track.Field;

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment) => (_time, _isLaid) = (moment.Time, true);

    public override void Lift() => _isLaid = false;

    public override string? ValueOf(EntityId entity, string part, string field)
    {
        if (!_isLaid || entity != _entity) return null;
        var isIt = _track switch
        {
            ScriptTrack script => IsOf(script, part, field),
            PropertyTrack property => property.Field.Length == part.Length + 1 + field.Length && LaidSlot.IsPartOf(property.Field, part, field),
            _ => false,
        };
        if (!isIt || _track.Over != TrackOver.Set) return null;
        var key = _track.Keys[_track.IndexAt(_time)].Value;
        return _way is null || KeyValues.IsAsKeyed(_track) ? key : KeyValues.TextOf(_way.Sample(_time), key, _isWhole);
    }
}
