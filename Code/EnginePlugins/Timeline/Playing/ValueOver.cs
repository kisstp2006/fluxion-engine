// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A value put together with the one that is under it.</summary>
internal static class ValueOver
{
    /// <param name="under">What is there.</param>
    /// <param name="turnsFirst">Whether an added rotation turns what the other one has turned already, about the axes of what both are in, rather than about its own.</param>
    /// <returns>The value itself where the two are of different kinds.</returns>
    public static TrackValue Of(in TrackValue under, in TrackValue value, TrackOver over, bool turnsFirst = false)
    {
        if (over == TrackOver.Set || under.Kind != value.Kind) return value;
        if (over == TrackOver.Times) return TrackValue.Raw(value.Kind, under.Data * value.Data);
        if (value.Kind == ValueKind.Rotation) return TrackValue.Of(Quaternion.Normalize(turnsFirst ? value.Rotation * under.Rotation : under.Rotation * value.Rotation));
        var sum = under.Data + value.Data;
        // A light that is added to a colour does not make it more solid.
        return TrackValue.Raw(value.Kind, value.Kind == ValueKind.Color ? sum with { W = under.Data.W } : sum);
    }
}
