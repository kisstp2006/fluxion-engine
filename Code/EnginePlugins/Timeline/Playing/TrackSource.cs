// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What a track says at each time: the way between its keys, or a shake of which these are the strength.</summary>
internal sealed class TrackSource
{
    private const string NoKeys = "the track has no keys", OnlyNumbers = "only numbers can be multiplied or added to";

    private readonly AnimationTrack _keys;
    private readonly NoiseWave? _noise;
    /// <summary>How strong a shake is where the track has no keys to tell.</summary>
    private readonly float _usual;
    private int _cursor;

    private TrackSource(AnimationTrack keys, NoiseWave? noise, float usual) => (_keys, _noise, _usual) = (keys, noise, usual);

    /// <summary>Of a track whose field holds <paramref name="kind"/>; null where it cannot be, said in <paramref name="wrong"/>.</summary>
    public static TrackSource? Of(ValueTrack track, ValueKind kind, out string wrong)
    {
        wrong = WhyNot(track, kind) ?? "";
        if (wrong.Length > 0) return null;
        var keys = new AnimationTrack("", "");
        if (track.Noise is null) return KeyValues.TryRead(track, kind, keys, out wrong) ? new(keys, null, 0) : null;
        if (NoiseWave.Of(track.Noise, kind, track.Over, out wrong) is not { } noise || !KeyValues.TryRead(track, ValueKind.Number, keys, out wrong)) return null;
        var shape = KeyShape.Of(track, ValueKind.Number, out wrong);
        return wrong.Length > 0 ? null : new(keys, noise, shape?.Of(TrackValue.Of(1f), ValueKind.Number).Number ?? 1);
    }

    private static string? WhyNot(ValueTrack track, ValueKind kind)
    {
        var isRotation = kind == ValueKind.Rotation;
        if (track.Noise is null && track.Keys.Count == 0) return NoKeys;
        if (track.Angles && !isRotation && track.Changes is null) return "'angles' is only for rotations";
        if (track.Over == TrackOver.Set) return null;
        if (!isRotation && !KeyValues.HasNumbers(kind)) return OnlyNumbers;
        return isRotation && track.Over == TrackOver.Times ? "a rotation can be added to, but not multiplied" : null;
    }

    /// <summary>Why a field that goes from one value to the next at once cannot be moved by a track; null where it can.</summary>
    public static string? WhyNoSteps(ValueTrack track) =>
        track.Over != TrackOver.Set || track.Changes?.Count > 0 ? OnlyNumbers : track.Keys.Count == 0 ? NoKeys : null;

    /// <summary>What it says at a time.</summary>
    public TrackValue At(float time)
    {
        var value = _keys.Sample(time, ref _cursor);
        return _noise is null ? value : _noise.At(time, value.IsNone ? _usual : value.Number);
    }
}
