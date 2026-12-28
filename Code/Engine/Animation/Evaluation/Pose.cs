// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;

namespace Fluxion.Animation.Evaluation;

/// <summary>How a layer is put on what is under it.</summary>
public enum LayerMode : byte
{
    /// <summary>Over it, as far as its weight.</summary>
    Override,
    /// <summary>Added to it, as far as each thing it moves is from its rest (from nought, a property's), times its
    /// weight.</summary>
    Additive,
}

/// <summary>
/// What animations say of each of a rig's slots before it is put, with how much of all that is said of it is said yet.
/// Kept from frame to frame and cleared by a count, so a pass allocates nothing once its slots are known.
/// </summary>
public sealed class Pose
{
    /// <summary>A slot said of with less than this much of all the weight is put from its rest the rest of the way.</summary>
    private const float AllTheWeight = 1 - 1e-4f;

    private TrackValue[] _values = [];
    private float[] _weights = [];
    private int[] _stamps = [];
    private int[] _used = [];
    private int _count;
    private int _stamp = 1;

    /// <summary>The slots said of, in the order they first were; one taken away is still listed: ask <see cref="Has"/>.</summary>
    public ReadOnlySpan<int> Used => _used.AsSpan(0, _count);

    /// <summary>Room for <paramref name="slots"/> slots, kept from now.</summary>
    public void Fit(int slots)
    {
        if (_values.Length >= slots) return;
        var size = Math.Max(slots, _values.Length * 2);
        Array.Resize(ref _values, size);
        Array.Resize(ref _weights, size);
        Array.Resize(ref _stamps, size);
        Array.Resize(ref _used, size);
    }

    /// <summary>Nothing said of any slot.</summary>
    public void Clear()
    {
        _count = 0;
        if (++_stamp != int.MaxValue) return;
        Array.Clear(_stamps);
        _stamp = 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Has(int slot) => _stamps[slot] == _stamp;

    public ref TrackValue ValueOf(int slot) => ref _values[slot];

    /// <summary><paramref name="value"/> said of the slot as <paramref name="weight"/> of all that is: each said of
    /// it as far as its weight.</summary>
    public void Add(int slot, in TrackValue value, float weight)
    {
        if (!(weight > 0)) return;
        if (!Has(slot))
        {
            Put(slot, value, weight);
            return;
        }
        var total = _weights[slot] += weight;
        _values[slot] = TrackValue.Lerp(_values[slot], value, weight / total);
    }

    /// <summary><paramref name="value"/> all that is said of the slot.</summary>
    public void Set(int slot, in TrackValue value)
    {
        if (Has(slot))
        {
            _values[slot] = value;
            _weights[slot] = 1;
            return;
        }
        Put(slot, value, 1);
    }

    /// <summary>Nothing said of the slot any more.</summary>
    public void Remove(int slot) => _stamps[slot] = 0;

    /// <summary>The same values and weights as <paramref name="other"/>, of a rig as large: what an interrupted
    /// transition keeps to fade from.</summary>
    public void CopyFrom(Pose other)
    {
        Fit(other._values.Length);
        Clear();
        foreach (var slot in other.Used)
            if (other.Has(slot)) Put(slot, other._values[slot], other._weights[slot]);
    }

    /// <summary>How much of all the weight is said of the slot yet.</summary>
    public float WeightOf(int slot) => Has(slot) ? _weights[slot] : 0;

    private void Put(int slot, in TrackValue value, float weight)
    {
        _stamps[slot] = _stamp;
        _values[slot] = value;
        _weights[slot] = weight;
        _used[_count++] = slot;
    }

    /// <summary>Each slot said of with less than all the weight, from its rest the rest of the way: what only some of
    /// a blend's clips move. One with no rest, a property, is as they say.</summary>
    public void Settle(AnimationRig rig)
    {
        foreach (var slot in Used)
        {
            if (!Has(slot)) continue;
            ref readonly var target = ref rig.SlotAt(slot);
            if (_weights[slot] < AllTheWeight && target.HasRest) _values[slot] = TrackValue.Lerp(target.Rest, _values[slot], _weights[slot]);
            _weights[slot] = 1;
        }
    }

    /// <summary>This pose faded in over <paramref name="from"/> as far as <paramref name="weight"/>: each both say
    /// between the two; each only this says from its rest (a property at once); each only <paramref name="from"/> says
    /// toward its rest (a property held as it was). What <paramref name="from"/> holds is spent.</summary>
    public void FadeOver(AnimationRig rig, Pose from, float weight)
    {
        var count = _count;
        for (var at = 0; at < count; at++)
        {
            var slot = _used[at];
            if (!Has(slot)) continue;
            ref readonly var target = ref rig.SlotAt(slot);
            if (from.Has(slot))
            {
                _values[slot] = TrackValue.Lerp(from._values[slot], _values[slot], weight);
                from.Remove(slot);
            }
            else if (target.HasRest) _values[slot] = TrackValue.Lerp(target.Rest, _values[slot], weight);
        }
        foreach (var slot in from.Used)
        {
            if (!from.Has(slot)) continue;
            ref readonly var target = ref rig.SlotAt(slot);
            var was = from._values[slot];
            Set(slot, TrackValue.Lerp(was, target.HasRest ? target.Rest : was, weight));
        }
        from.Clear();
    }

    /// <summary>A layer's pose put on this one as far as <paramref name="weight"/>, only what <paramref name="mask"/>
    /// has where there is one: over it, or added to it. What this says nothing of is taken to be at rest.</summary>
    public void LayerOver(AnimationRig rig, Pose layer, float weight, LayerMode mode, MaskCache? mask)
    {
        foreach (var slot in layer.Used)
        {
            if (!layer.Has(slot) || (mask != null && !mask.Has(slot))) continue;
            ref readonly var target = ref rig.SlotAt(slot);
            var value = layer._values[slot];
            if (!Has(slot)) Put(slot, target.HasRest ? target.Rest : value, 1);
            _values[slot] = mode == LayerMode.Override
                ? TrackValue.Lerp(_values[slot], value, weight)
                : Added(_values[slot], value, target.HasRest ? target.Rest : default, weight);
        }
    }

    /// <summary><paramref name="under"/> with <paramref name="layer"/> added as far as <paramref name="weight"/>: as far
    /// as the layer is from <paramref name="rest"/>, or from nought where there is none; a turn on top of the one under
    /// it, a number or a vector more. A flag or a name is put over it.</summary>
    public static TrackValue Added(in TrackValue under, in TrackValue layer, in TrackValue rest, float weight)
    {
        switch (layer.Kind)
        {
            case ValueKind.Rotation:
                if (under.Kind != ValueKind.Rotation) return under;
                var from = rest.Kind == ValueKind.Rotation ? rest.Rotation : Quaternion.Identity;
                var more = Rotations.Slerp(Quaternion.Identity, Quaternion.Normalize(Quaternion.Conjugate(from) * layer.Rotation), weight);
                return TrackValue.Of(Quaternion.Normalize(under.Rotation * more));
            case ValueKind.Number or ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color:
                if (under.Kind != layer.Kind) return under;
                var origin = rest.Kind == layer.Kind ? rest.Data : Vector4.Zero;
                return TrackValue.Raw(layer.Kind, under.Data + (layer.Data - origin) * weight);
            default:
                return TrackValue.Lerp(under, layer, weight);
        }
    }

    /// <summary>Each slot said of put where its target is.</summary>
    public void Put(AnimationRig rig)
    {
        foreach (var slot in Used)
            if (Has(slot)) rig.Put(slot, _values[slot]);
    }
}
