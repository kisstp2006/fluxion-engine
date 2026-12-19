// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Clips;

/// <summary>How a track's values change between its keys: smoothly, or each held until the next.</summary>
public enum TrackUpdate : byte { Continuous, Discrete }

/// <summary>What a bone's track moves of it.</summary>
public enum BoneChannel : byte { Position, Rotation, Scale }

/// <summary>A value at a time, and the curve the track takes to it from the key before.</summary>
public record struct AnimationKey(float Time, TrackValue Value, Ease Ease = Ease.Linear);

/// <summary>
/// What one track of a clip moves, and its keys in the order of their times. It moves a property of an entity, which
/// <see cref="Target"/> names from the player's own (empty) by name or path, <c>Panel/Title</c>: a component's field,
/// <c>Transform3D.position</c>, or several of one, <c>Transform2D.x,y</c>. Or, naming one of these, a bone of the
/// target's skeleton (its <c>position</c>, <c>rotation</c> or <c>scale</c>), a morph of its mesh, one of a person's
/// bones by VRM's name, or an avatar's expression (their <c>weight</c>).
/// </summary>
public sealed class AnimationTrack(string target, string property)
{
    /// <summary>Two keys closer together than this are at one time.</summary>
    public const float SameTime = 0.0005f;

    public string Target { get; set; } = target;
    public string Property { get; set; } = property;
    /// <summary>A bone of the target's skeleton, by its name; empty for none.</summary>
    public string Bone { get; set; } = "";
    /// <summary>A morph of the target's mesh, by its name; empty for none.</summary>
    public string Morph { get; set; } = "";
    /// <summary>One of a person's bones by VRM's name, <c>leftUpperArm</c>, of the avatar whose root is the target, in
    /// a person's own space; empty for none.</summary>
    public string Humanoid { get; set; } = "";
    /// <summary>An expression of the avatar whose root is the target: a preset as VRM spells it, <c>blinkLeft</c>, or
    /// one of its own; empty for none.</summary>
    public string Expression { get; set; } = "";
    public TrackUpdate Update { get; set; }
    /// <summary>In the order of their times.</summary>
    public List<AnimationKey> Keys { get; } = [];

    /// <summary>A track of no property: a bone's, a morph's, a person's bone's or an expression's.</summary>
    public bool MovesProperty => Bone.Length == 0 && Morph.Length == 0 && Humanoid.Length == 0 && Expression.Length == 0;

    /// <summary>What it says at <paramref name="time"/>: the first key's value before it, the last's after it, and
    /// between two the way to the later one by its curve, or with <see cref="TrackUpdate.Discrete"/> the earlier one.
    /// None with no keys.</summary>
    public TrackValue Sample(float time)
    {
        var cursor = 0;
        return Sample(time, ref cursor);
    }

    /// <summary><see cref="Sample(float)"/>, starting from the keys <paramref name="cursor"/> was left at: a track
    /// played on looks at one or two keys, and one jumped through halves its way to the right two.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TrackValue Sample(float time, ref int cursor)
    {
        var keys = CollectionsMarshal.AsSpan(Keys);
        if (keys.Length == 0) return default;
        if (time <= keys[0].Time) return keys[0].Value;
        var after = UpperBound(keys, time, cursor);
        cursor = after;
        if (after >= keys.Length) return keys[^1].Value;
        ref readonly var before = ref keys[after - 1];
        ref readonly var key = ref keys[after];
        if (Update == TrackUpdate.Discrete) return before.Value;
        var span = key.Time - before.Time;
        var amount = span > 0 ? (time - before.Time) / span : 1;
        return TrackValue.Lerp(before.Value, key.Value, Easing.Apply(key.Ease, amount));
    }

    /// <summary>The first key after <paramref name="time"/>, which is past the first: at <paramref name="hint"/> or the
    /// one after it when the time has not jumped, and found by halving when it has.</summary>
    private static int UpperBound(ReadOnlySpan<AnimationKey> keys, float time, int hint)
    {
        for (var near = hint; near <= hint + 1; near++)
            if (near >= 1 && near <= keys.Length && keys[near - 1].Time <= time && (near == keys.Length || keys[near].Time > time)) return near;
        int low = 0, high = keys.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (keys[middle].Time <= time) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>The keys a straight way between their neighbours gives to within <paramref name="tolerance"/> left
    /// out, and one key left of a track that never moves: what a track sampled a key a frame is thinned to, for
    /// someone to edit. Keys between are left out only of a track that goes straight from key to key.</summary>
    public void Thin(float tolerance)
    {
        var keys = CollectionsMarshal.AsSpan(Keys);
        if (keys.Length < 2) return;
        var still = true;
        foreach (ref readonly var key in keys[1..])
            if (TrackValue.Apart(keys[0].Value, key.Value) > tolerance)
            {
                still = false;
                break;
            }
        if (still)
        {
            Keys.RemoveRange(1, keys.Length - 1);
            return;
        }
        if (Update != TrackUpdate.Continuous) return;
        foreach (ref readonly var key in keys)
            if (key.Ease != Ease.Linear) return;
        int kept = 1, anchor = 0;
        for (var at = 2; at < keys.Length; at++)
        {
            if (Straight(keys, anchor, at, tolerance)) continue;
            anchor = at - 1;
            keys[kept++] = keys[anchor];
        }
        keys[kept++] = keys[^1];
        Keys.RemoveRange(kept, keys.Length - kept);
        if (kept == 2 && TrackValue.Apart(Keys[0].Value, Keys[1].Value) <= tolerance) Keys.RemoveAt(1);
    }

    /// <summary>Whether every key between <paramref name="anchor"/> and <paramref name="end"/> lies on the way from one
    /// to the other.</summary>
    private static bool Straight(ReadOnlySpan<AnimationKey> keys, int anchor, int end, float tolerance)
    {
        for (var between = anchor + 1; between < end; between++)
        {
            var amount = (keys[between].Time - keys[anchor].Time) / (keys[end].Time - keys[anchor].Time);
            if (TrackValue.Apart(TrackValue.Lerp(keys[anchor].Value, keys[end].Value, amount), keys[between].Value) > tolerance) return false;
        }
        return true;
    }

    /// <summary>Puts <paramref name="key"/> in its place among the others, or in place of the one already at its time,
    /// which keeps its time. Where it went.</summary>
    public int SetKey(AnimationKey key)
    {
        for (var at = 0; at < Keys.Count; at++)
        {
            var held = Keys[at];
            if (MathF.Abs(held.Time - key.Time) < SameTime)
            {
                Keys[at] = key with { Time = held.Time };
                return at;
            }
            if (held.Time > key.Time)
            {
                Keys.Insert(at, key);
                return at;
            }
        }
        Keys.Add(key);
        return Keys.Count - 1;
    }

    /// <summary>The key at <paramref name="time"/>, or -1.</summary>
    public int KeyAt(float time)
    {
        for (var at = 0; at < Keys.Count; at++)
            if (MathF.Abs(Keys[at].Time - time) < SameTime) return at;
        return -1;
    }

    /// <summary>Keeps the keys in the order of their times after one moved, those of one time in the order they were.</summary>
    public void SortKeys()
    {
        var keys = CollectionsMarshal.AsSpan(Keys);
        for (var at = 1; at < keys.Length; at++)
        {
            var moving = keys[at];
            var into = at;
            while (into > 0 && keys[into - 1].Time > moving.Time)
            {
                keys[into] = keys[into - 1];
                into--;
            }
            keys[into] = moving;
        }
    }

    /// <summary>A copy, its keys its own.</summary>
    public AnimationTrack Copy()
    {
        var copy = new AnimationTrack(Target, Property) { Bone = Bone, Morph = Morph, Humanoid = Humanoid, Expression = Expression, Update = Update };
        copy.Keys.AddRange(Keys);
        return copy;
    }
}
