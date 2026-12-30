// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What the keys of a followed track become for the one that follows it: each times a number and plus another. A curve and its handles stay what they are, so it is done
/// once, as the keys are read, and costs nothing as they are played.</summary>
internal readonly struct KeyShape
{
    private readonly Vector4 _times, _plus;
    /// <summary>Whether the keys are numbers and the field holds several: each part of it has the number then.</summary>
    private readonly bool _isSpread;

    private KeyShape(IReadOnlyList<KeyChange> changes, ValueKind kind, bool isSpread)
    {
        (_isSpread, _times, _plus) = (isSpread, Vector4.One, Vector4.Zero);
        // A number says nothing of how solid a colour is.
        if (isSpread && kind == ValueKind.Color) (_times, _plus) = (new(1, 1, 1, 0), Vector4.UnitW);
        foreach (var change in changes)
        {
            var (times, plus) = change.NumbersFor(kind);
            _times *= times;
            _plus = _plus * times + plus;
        }
    }

    /// <summary>How the keys of a track become values of a kind; null where they are those already, and with <paramref name="wrong"/> where they cannot be.</summary>
    public static KeyShape? Of(ValueTrack track, ValueKind kind, out string wrong)
    {
        wrong = "";
        if (track.Changes is not { } changes) return null;
        var isSpread = kind is ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color && track.Keys.Count > 0 && KeyValues.ValueOf(track.Keys[0].Value, ValueKind.Number) is not null;
        if (!isSpread && changes.All(static change => change.IsNone)) return null;
        if (!KeyValues.HasNumbers(kind))
        {
            wrong = kind == ValueKind.Rotation ? "a rotation can be multiplied or added to only as angles. Set 'angles' on the track that it follows" : "only numbers can be multiplied or added to";
            return null;
        }
        try
        {
            return new(changes, kind, isSpread);
        }
        catch (InvalidDataException fault)
        {
            wrong = fault.Message;
            return null;
        }
    }

    /// <summary>The numbers that a value's parts are multiplied by or have added: one for all of them, or one for each. A colour stays as solid as it is where only one or three are given.</summary>
    /// <exception cref="InvalidDataException">It is neither.</exception>
    public static Vector4 PartsOf(string? json, ValueKind kind, float usual)
    {
        if (string.IsNullOrEmpty(json)) return new(usual);
        var isColor = kind == ValueKind.Color;
        if (KeyValues.ValueOf(json, ValueKind.Number) is { } one) return new(new Vector3(one.Number), isColor ? usual : one.Number);
        if (isColor && KeyValues.ValueOf(json, ValueKind.Vector3) is { } three) return three.Data with { W = usual };
        return KeyValues.ValueOf(json, kind) is { } each ? each.Data : throw new InvalidDataException($"{json} is invalid. Expected a number or {KeyValues.NameOf(kind)}");
    }

    /// <summary>The kind that the keys themselves are of.</summary>
    public ValueKind KindOfKeys(ValueKind kind) => _isSpread ? ValueKind.Number : kind;

    public TrackValue Of(in TrackValue key, ValueKind kind) => TrackValue.Raw(kind, Spread(key.Data) * _times + _plus);

    public KeyHandle? Of(KeyHandle? handle) => handle is { } its ? its with { Value = Spread(its.Value) * _times } : null;

    private Vector4 Spread(Vector4 data) => _isSpread ? new(data.X) : data;
}
