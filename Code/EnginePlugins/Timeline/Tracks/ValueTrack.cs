// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>What a track's value does to what is under it: to what the game has there, or a track before it.</summary>
public enum TrackOver : byte
{
    /// <summary>It is there in its place.</summary>
    Set,
    /// <summary>It is added; a rotation is turned by it, about its own axes. Of a colour, how solid it is stays.</summary>
    Add,
    /// <summary>It multiplies it, each part by its own.</summary>
    Times,
}

/// <summary>What becomes of the values of a followed track.</summary>
/// <param name="Times">What they are multiplied by, as the JSON of a number or of one for each part; empty for as they are.</param>
/// <param name="Plus">What is added after that.</param>
public readonly record struct KeyChange(string Times = "", string Plus = "")
{
    public bool IsNone => string.IsNullOrEmpty(Times) && string.IsNullOrEmpty(Plus);

    /// <summary>What each part of a value is multiplied by, and what is added to it then.</summary>
    /// <exception cref="InvalidDataException">One of them is neither a number nor a value of that kind.</exception>
    public (Vector4 Times, Vector4 Plus) NumbersFor(ValueKind kind) => (KeyShape.PartsOf(Times, kind, usual: 1), KeyShape.PartsOf(Plus, kind, usual: 0));
}

/// <summary>A track that gives a field its value, from its keys or from a shake.</summary>
public abstract class ValueTrack : KeyedTrack
{
    /// <summary>By <see cref="TrackOver"/>.</summary>
    private static readonly string[] OverNames = ["set", "add", "times"];
    private const string TimesField = "times", PlusField = "plus", OverField = "over", NoiseField = "noise";

    /// <summary>Of a rotation, whether its keys are pitch, yaw and roll in degrees, each with a curve of its own.</summary>
    public bool Angles { get; set; }

    /// <summary>What the values of the track that it <see cref="KeyedTrack.Follows"/> become for this one.</summary>
    public KeyChange Change { get; set; }

    /// <summary>As it is played: what becomes of the keys that it took from others, that of the one nearest to them first; null for one that plays its own.</summary>
    internal IReadOnlyList<KeyChange>? Changes { get; private set; }

    public TrackOver Over { get; set; }

    /// <summary>The shake that it plays; null for its keys' own values.</summary>
    public TrackNoise? Noise { get; set; }

    protected internal override void Read(TimelineObject json)
    {
        base.Read(json);
        Angles = json.Flag("angles");
        Change = new(json.Has(TimesField) ? json.Json(TimesField) : "", json.Has(PlusField) ? json.Json(PlusField) : "");
        if (!Change.IsNone && Follows.Length == 0) throw json.Wrong(json.Has(TimesField) ? TimesField : PlusField, $"needs '{FollowsField}'");
        if (json.Has(NoiseField)) (Noise, Over) = (TrackNoise.Read(json.Object(NoiseField)), TrackOver.Add);
        if (json.Text(OverField) is not { Length: > 0 } over) return;
        var at = Array.IndexOf(OverNames, over);
        Over = at >= 0 ? (TrackOver)at : throw json.Wrong(OverField, $"must be one of {string.Join(", ", OverNames)}");
        if (Noise is not null && Over == TrackOver.Set) throw json.Wrong(OverField, $"must be '{OverNames[(int)TrackOver.Add]}' or '{OverNames[(int)TrackOver.Times]}' beside '{NoiseField}'");
    }

    protected internal override void Write(TimelineWriter json)
    {
        json.Flag("angles", Angles);
        if (Over != TrackOver.Set) json.Text(OverField, OverNames[(int)Over]);
        if (Noise is { } noise) json.Object(NoiseField, noise.Write);
        if (!string.IsNullOrEmpty(Change.Times)) json.Json(TimesField, Change.Times);
        if (!string.IsNullOrEmpty(Change.Plus)) json.Json(PlusField, Change.Plus);
        base.Write(json);
    }

    private protected override void TakeFrom(KeyedTrack followed)
    {
        base.TakeFrom(followed);
        Changes ??= Change.IsNone ? [] : [Change];
        if (followed is not ValueTrack values) return;
        if (!values.Change.IsNone) Changes = [values.Change, .. Changes];
        Angles |= values.Angles;
        // One that has no shake of its own has that of the other.
        if (Noise is not null || values.Noise is null) return;
        Noise = values.Noise;
        if (Over == TrackOver.Set) Over = values.Over;
    }
}
