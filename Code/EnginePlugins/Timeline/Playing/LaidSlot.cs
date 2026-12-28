// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A value laid over a field, a bone, a morph or an expression, and what is under it: what a track of one's own lays with
/// (<see cref="Of"/>). Lifted, it leaves what others wrote there since; what they wrote is what it lies over next.</summary>
public sealed class LaidSlot
{
    private readonly AnimationRig _rig;
    private readonly int _slot;
    private readonly LaidPlace? _place;
    private TrackValue _under, _laid;
    private bool _isLaid;

    internal LaidSlot(AnimationRig rig, int slot, LaidPlace? place) => (_rig, _slot, _place) = (rig, slot, place);

    /// <summary>What lays over a field of the role, <c>Camera3D.field_of_view</c>; null where it has none, which the binder is told.</summary>
    public static LaidSlot? Of(TrackBinder binder, string field)
    {
        var bound = binder.Rig.Bind(new AnimationTrack("", field), binder.Entity, out var problem);
        if (problem != TrackProblem.None) binder.Refuse($"{field}: {problem.Reason()}");
        return bound is { } found ? new LaidSlot(binder.Rig, found.Slot, LaidPlace.Of(binder.World, binder.Rig, found.Slot)) : null;
    }

    /// <summary>The value that is there; none where nothing can hold it now.</summary>
    public TrackValue Now => _rig.TryRead(_slot, out var value) ? value : default;

    /// <summary>Lays <paramref name="value"/> over what is there, part of the way to it with a <paramref name="weight"/> under one. Once between two
    /// lifts.</summary>
    public void Lay(in TrackValue value, float weight = 1)
    {
        if (value.IsNone || !_rig.TryRead(_slot, out var under)) return;
        _under = under;
        _rig.Put(_slot, weight >= 1 ? value : TrackValue.Lerp(under, value, weight));
        _isLaid = _rig.TryRead(_slot, out _laid);
        _place?.IsMoved();
    }

    /// <summary>Takes it off again, unless another has written there since.</summary>
    public void Lift()
    {
        if (!_isLaid) return;
        _isLaid = false;
        if (!_rig.TryRead(_slot, out var now) || now != _laid) return;
        _rig.Put(_slot, _under);
        _place?.IsMoved();
    }

    /// <summary>Leaves the value there, no longer its own.</summary>
    public void Leave() => _isLaid = false;
}
