// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Curves;
using Fluxion.Core.Spatial;

namespace Fluxion.Animation.Clips;

/// <summary>
/// Few keys with curves in place of many: what was recorded, imported or made by code has a key for each frame, which nobody can change by hand.
/// <code>
/// var few = KeyReduction.Reduce(track, new KeyAllowances().Of(track), rate: 30);
/// </code>
/// No value is further off than it may be, neither at an old key nor on the way between two. What leaps goes on leaping: two keys at one time, a key that
/// holds, and a track that steps.
/// </summary>
public static class KeyReduction
{
    /// <summary>The way from one key to the next is looked at in so many parts: a curve that meets all keys can still swing out between them.</summary>
    private const int StraightParts = 4, BentParts = 16;
    /// <summary>How far a rotation goes between two keys at most, in degrees: at half a turn it could go either way round.</summary>
    private const float MostTurn = 120;
    /// <summary>The degrees after which a rotation is looked at again as it becomes angles, or angles a rotation.</summary>
    private const float FineTurn = 5;
    /// <summary>Two keys that are nearer to each other than this frame's part are on the same frame.</summary>
    private const float OnFrame = 0.001f;

    /// <summary>The same movement with as few keys as an allowance lets it have.</summary>
    /// <param name="rate">The frames of a second that keys are to be on where that costs few more; nought for wherever the old ones are.</param>
    /// <param name="isSeenAtKeys">The keys are what was seen of a movement now and then, as in the frames of a game: nobody knows how it went between two, and so it may go there in a bow
    /// as well as straight on.</param>
    /// <returns>Another track; the given one stays as it is.</returns>
    public static AnimationTrack Reduce(AnimationTrack track, KeyAllowance allowance, float rate = 0, bool isSeenAtKeys = false)
    {
        if (track.Keys.Count < 2) return track.Copy();
        if (track.Update == TrackUpdate.Discrete || !HasWay(track.Keys[0].Value.Kind)) return OnlyChanges(track, allowance);
        var (keys, made) = (track.Keys, new List<Made> { new(track.Keys[0]) });
        for (var first = 0; first < keys.Count - 1;)
        {
            var last = first;
            while (last < keys.Count - 1 && IsSmooth(keys[last], keys[last + 1])) last++;
            if (last > first) new Stretch(track, first, last, allowance, isSeenAtKeys).Follow(made, rate);
            else made.Add(new(keys[last = first + 1]));
            first = last;
        }
        // One hold after another of the same value is one.
        for (var at = made.Count - 2; at > 0; at--)
            if (made[at].Key.Ease == Ease.Hold && made[at + 1].Key.Ease == Ease.Hold && made[at].Key.Value == made[at - 1].Key.Value) made.RemoveAt(at);
        if (made.Count == 2 && TrackValue.Apart(made[0].Key.Value, made[1].Key.Value) == 0 && made[0].Out is null && made[1].In is null) made.RemoveAt(1);

        var few = track.CopyWithoutKeys();
        foreach (var each in made) few.Keys.Add(each.Key with { Handles = 0 });
        for (var at = 0; at < made.Count; at++) few.SetHandles(at, new KeyHandles(made[at].In, made[at].Out));
        return few;
    }

    /// <summary>How far two tracks are apart where they are furthest, of rotations in degrees, and when that is: for few keys beside the many that they were made of.</summary>
    public static (float Apart, float Time) FurthestApart(AnimationTrack many, AnimationTrack few)
    {
        var (most, at, ofMany, ofFew) = (0f, 0f, 0, 0);
        for (var key = 0; key < many.Keys.Count; key++)
        {
            var (from, to) = (many.Keys[Math.Max(key - 1, 0)].Time, many.Keys[key].Time);
            for (var part = 1; part <= StraightParts; part++)
            {
                var time = from + (to - from) * part / StraightParts;
                if (Stretch.Apart(many.Sample(time, ref ofMany), few.Sample(time, ref ofFew)) is var apart && apart > most) (most, at) = (apart, time);
            }
        }
        return (most, at);
    }

    /// <summary>A track of rotations as one whose keys are three angles in degrees, each with a curve of its own (<see cref="AnimationTrack.Angles"/>), so that it can nod while it turns and go
    /// round more than once between two keys. Keys that somebody has set stay where they are, unless fewer do.</summary>
    public static AnimationTrack InAngles(AnimationTrack track, KeyAllowance allowance, float rate = 0)
    {
        if (track.Angles || track.Keys.Count == 0 || track.Keys[0].Value.Kind != ValueKind.Rotation) return track.Copy();
        var angles = track.CopyWithoutKeys();
        angles.Angles = true;
        var (near, last) = (Vector3.Zero, Vector3.Zero);
        foreach (var key in FinelyIn(track, static (from, to) => float.RadiansToDegrees(2 * MathF.Acos(MathF.Min(MathF.Abs(Vector4.Dot(from.Data, to.Data)), 1)))))
            angles.Keys.Add(key with { Value = TrackValue.Of(near = RotationAngles.ToDegrees(key.Value.Rotation, near)) });
        return FewerOf(track, Same(track, angles.CopyWithoutKeys(), key => TrackValue.Of(last = RotationAngles.ToDegrees(key.Value.Rotation, last))), Reduce(angles, allowance, rate), allowance);
    }

    /// <summary>A track of angles as one whose keys are rotations again.</summary>
    public static AnimationTrack InRotations(AnimationTrack track, KeyAllowance allowance, float rate = 0)
    {
        if (!track.Angles) return track.Copy();
        var turns = track.CopyWithoutKeys();
        turns.Angles = false;
        foreach (var key in FinelyIn(track, static (from, to) => (to.Vector3 - from.Vector3).Length()))
            turns.Keys.Add(key with { Value = Turned(key) });
        return FewerOf(track, Same(track, turns.CopyWithoutKeys(), Turned), Reduce(turns, allowance, rate), allowance);

        static TrackValue Turned(AnimationKey key) => key.Value.Kind == ValueKind.Vector3 ? TrackValue.Of(RotationAngles.ToRotation(key.Value.Vector3)) : key.Value;
    }

    /// <summary>The same keys with other values, each reached in the same way.</summary>
    private static AnimationTrack Same(AnimationTrack track, AnimationTrack into, Func<AnimationKey, TrackValue> valueOf)
    {
        foreach (var key in track.Keys) into.Keys.Add(key with { Value = valueOf(key), Handles = 0 });
        return into;
    }

    /// <summary>The same keys as before where they do as well and are no more than the new ones.</summary>
    private static AnimationTrack FewerOf(AnimationTrack track, AnimationTrack same, AnimationTrack few, KeyAllowance allowance) =>
        same.Keys.Count <= few.Keys.Count && FurthestApart(track, same).Apart <= allowance.Least ? same : few;

    private static bool HasWay(ValueKind kind) => kind is not (ValueKind.None or ValueKind.Flag or ValueKind.Name);

    /// <summary>Whether there is a way from one key to the next, and no leap.</summary>
    private static bool IsSmooth(in AnimationKey from, in AnimationKey to) =>
        to.Ease != Ease.Hold && to.Time - from.Time >= AnimationTrack.SameTime && from.Value.Kind == to.Value.Kind && HasWay(to.Value.Kind);

    private static bool IsBent(in AnimationKey from, in AnimationKey to) => to.Ease != Ease.Linear || (from.Handles | to.Handles) != 0;

    /// <summary>A track that goes from value to value at once with those of its keys that change something.</summary>
    private static AnimationTrack OnlyChanges(AnimationTrack track, KeyAllowance allowance)
    {
        var few = track.CopyWithoutKeys();
        foreach (var key in track.Keys)
            if (few.Keys.Count == 0 || Stretch.Apart(few.Keys[^1].Value, key.Value) > Stretch.AllowedAt(key.Value, allowance)) few.Keys.Add(key with { Handles = 0 });
        return few;
    }

    /// <summary>A track's keys, and between two that are further apart than <see cref="FineTurn"/> what it says there: all with a straight way to the next.</summary>
    private static List<AnimationKey> FinelyIn(AnimationTrack track, Func<TrackValue, TrackValue, float> degrees)
    {
        var fine = new List<AnimationKey> { track.Keys[0] with { Ease = Ease.Linear, Handles = 0 } };
        for (var (at, cursor) = (1, 0); at < track.Keys.Count; at++)
        {
            var (from, to) = (track.Keys[at - 1], track.Keys[at]);
            var isSmooth = track.Update == TrackUpdate.Continuous && IsSmooth(from, to);
            var parts = isSmooth ? Math.Max((int)MathF.Ceiling(degrees(from.Value, to.Value) / FineTurn), IsBent(from, to) ? BentParts : 1) : 1;
            for (var part = 1; part < parts; part++)
            {
                var time = from.Time + (to.Time - from.Time) * part / parts;
                fine.Add(new(time, track.SampleKeys(time, ref cursor)));
            }
            fine.Add(to with { Ease = to.Ease == Ease.Hold ? Ease.Hold : Ease.Linear, Handles = 0 });
        }
        return fine;
    }

    /// <summary>A key that stays, with its handles.</summary>
    private readonly record struct Made(AnimationKey Key, KeyHandle? In = null, KeyHandle? Out = null);

    /// <summary>A part of a track without a leap in it, looked at closely: what it says at its keys and between them.</summary>
    private sealed class Stretch
    {
        /// <summary>A curve in place of some of the old ones.</summary>
        /// <param name="Off">How far the furthest value is off, as a share of what it may be.</param>
        /// <param name="First">Where the handles stand: as values, or for a rotation as shares of the way in x.</param>
        private readonly record struct Curve(float Off, Vector4 First, Vector4 Second);

        private static readonly Curve None = new(float.PositiveInfinity, default, default);
        private static readonly float LeastCosine = MathF.Cos(float.DegreesToRadians(MostTurn / 2));

        private readonly AnimationTrack _track;
        private readonly int _first, _last;
        private readonly bool _isTurn;
        /// <summary>Where each of its keys is among what was looked at.</summary>
        private readonly int[] _placeOf;
        private readonly List<float> _times = [], _allowed = [];
        private readonly List<Vector4> _values = [];

        public Stretch(AnimationTrack track, int first, int last, KeyAllowance allowance, bool isSeenAtKeys)
        {
            var bendBefore = 0f;
            (_track, _first, _last, _isTurn, _placeOf) = (track, first, last, track.Keys[first].Value.Kind == ValueKind.Rotation, new int[last - first + 1]);
            Add(track.Keys[first].Time, track.Keys[first].Value, allowance);
            for (var (at, cursor) = (first + 1, 0); at <= last; at++)
            {
                var (from, to) = (track.Keys[at - 1], track.Keys[at]);
                var (parts, seconds) = (IsBent(from, to) ? BentParts : StraightParts, to.Time - from.Time);
                var bend = isSeenAtKeys && at < last ? BendAt(at) : 0;
                // How far a bow is off the straight way between two values in its middle.
                var bow = MathF.Max(bendBefore, bend) * seconds * seconds / 4;
                for (var part = 1; part < parts; part++)
                {
                    var time = from.Time + seconds * part / parts;
                    Add(time, track.SampleKeys(time, ref cursor), allowance);
                    _allowed[^1] += bow;
                }
                bendBefore = bend;
                _placeOf[at - first] = _times.Count;
                Add(to.Time, to.Value, allowance);
            }
        }

        /// <summary>How much the way bends at a key: how far that is off the straight way from the one before it to the one after, for the seconds to both.</summary>
        private float BendAt(int key)
        {
            var (before, now, after) = (_track.Keys[key - 1], _track.Keys[key], _track.Keys[key + 1]);
            var (since, until) = (now.Time - before.Time, after.Time - now.Time);
            return Apart(now.Value, TrackValue.Lerp(before.Value, after.Value, since / (since + until))) / (since * until);
        }

        private void Add(float time, in TrackValue value, KeyAllowance allowance)
        {
            // A rotation is written in two ways: all here in that of the one before.
            var data = value.Data;
            if (_isTurn && _values.Count > 0 && Vector4.Dot(data, _values[^1]) < 0) data = -data;
            _times.Add(time);
            _values.Add(data);
            _allowed.Add(AllowedAt(value, allowance));
        }

        /// <summary>Never less than what the numbers of a float are apart there.</summary>
        public static float AllowedAt(in TrackValue value, KeyAllowance allowance)
        {
            const float LeastShare = 1e-6f, LeastOfAll = 1e-9f;
            var size = value.Kind == ValueKind.Rotation ? 0 : value.Data.Length();
            return MathF.Max(allowance.Least + allowance.Share * size, LeastShare * size + LeastOfAll);
        }

        /// <summary>How far apart two values are: of a rotation in degrees.</summary>
        public static float Apart(in TrackValue first, in TrackValue second)
        {
            if (first.Kind != second.Kind) return float.PositiveInfinity;
            return first.Kind switch
            {
                ValueKind.Rotation => DegreesBetween(first.Data, second.Data),
                ValueKind.Flag or ValueKind.Name => first == second ? 0 : float.PositiveInfinity,
                _ => (first.Data - second.Data).Length(),
            };
        }

        /// <summary>By the way between their ends and not by a cosine, which says nothing of small angles.</summary>
        private static float DegreesBetween(Vector4 first, Vector4 second) =>
            float.RadiansToDegrees(4 * MathF.Asin(MathF.Min(MathF.Min((first - second).Length(), (first + second).Length()) / 2, 1)));

        /// <summary>Goes along it with curves that each reach as far as they can, and adds the keys that they end at. The key at its beginning is there.</summary>
        public void Follow(List<Made> made, float rate)
        {
            for (var from = _first; from < _last;)
            {
                var (to, curve) = Furthest(from);
                if (rate > 0 && to < _last && OnFrameBefore(from, to, rate) is { } onFrame && CurveOf(from, onFrame) is { Off: <= 1 } its) (to, curve) = (onFrame, its);
                Add(made, from, to, curve);
                from = to;
            }
        }

        /// <summary>The furthest key that one curve reaches: found in steps that double, and then by halving. The next one is always reached, by the way that is there.</summary>
        private (int To, Curve Curve) Furthest(int from)
        {
            var (good, best, bad) = (from + 1, None, _last + 1);
            for (var step = 1; good < _last || best == None; step *= 2)
            {
                var to = Math.Min(from + step, _last);
                if (CurveOf(from, to) is not { Off: <= 1 } curve)
                {
                    bad = to;
                    break;
                }
                (good, best) = (to, curve);
            }
            while (bad - good > 1 && best != None)
            {
                var middle = (good + bad) / 2;
                if (CurveOf(from, middle) is { Off: <= 1 } curve) (good, best) = (middle, curve);
                else bad = middle;
            }
            return (good, best);
        }

        /// <summary>The last key on a whole frame, if one is in the further half of the way.</summary>
        private int? OnFrameBefore(int from, int to, float rate)
        {
            var (start, end) = (_track.Keys[from].Time, _track.Keys[to].Time);
            for (var at = to; at > from && _track.Keys[at].Time - start >= (end - start) / 2; at--)
                if (MathF.Abs(_track.Keys[at].Time * rate - MathF.Round(_track.Keys[at].Time * rate)) < OnFrame * rate) return at;
            return null;
        }

        private void Add(List<Made> made, int from, int to, Curve curve)
        {
            var key = _track.Keys[to];
            if (curve == None)
            {
                // No curve does what the way between these two does: it stays.
                made[^1] = made[^1] with { Out = _track.HandlesOf(_track.Keys[from]).Out };
                made.Add(new(key, In: _track.HandlesOf(key).In));
                return;
            }
            key.Ease = Ease.Linear;
            if (IsStraight(from, to))
            {
                made.Add(new(key));
                return;
            }
            var third = (key.Time - _track.Keys[from].Time) * CubicCurve.StraightHandle;
            var (first, second) = _isTurn ? (Vector4.Zero, Vector4.UnitX) : (_values[PlaceOf(from)], _values[PlaceOf(to)]);
            made[^1] = made[^1] with { Out = new KeyHandle(third, curve.First - first) };
            made.Add(new(key, In: new KeyHandle(-third, curve.Second - second)));
        }

        private int PlaceOf(int key) => _placeOf[key - _first];

        private bool IsStraight(int from, int to) => Off(PlaceOf(from), PlaceOf(to), Straight(PlaceOf(from), PlaceOf(to))) <= 1;

        /// <summary>The handles of the straight way.</summary>
        private (Vector4 First, Vector4 Second) Straight(int start, int end)
        {
            var (first, second) = _isTurn ? (Vector4.Zero, Vector4.UnitX) : (_values[start], _values[end]);
            var third = (second - first) * CubicCurve.StraightHandle;
            return (first + third, second - third);
        }

        /// <summary>The curve from one key to another that comes nearest to all between them. Its handles stand at a third of the time, so that time goes evenly along it.</summary>
        private Curve CurveOf(int from, int to)
        {
            var (start, end) = (PlaceOf(from), PlaceOf(to));
            if (_isTurn && Vector4.Dot(_values[start], _values[end]) < LeastCosine) return None;
            var handles = Nearest(start, end) ?? Straight(start, end);
            return Off(start, end, handles) is <= 1 and var off ? new(off, handles.First, handles.Second) : None;
        }

        /// <summary>The handles with the least squares of what is off, each value weighed by what it may be; null where there is too little between the two.</summary>
        private (Vector4 First, Vector4 Second)? Nearest(int start, int end)
        {
            double firstFirst = 0, firstSecond = 0, secondSecond = 0;
            Vector4 withFirst = default, withSecond = default;
            var arc = _isTurn ? new Arc(_values[start], _values[end]) : default;
            // Counted from the first value: what is far from nought loses nothing.
            var whole = _isTurn ? Vector4.UnitX : _values[end] - _values[start];
            for (var at = start + 1; at < end; at++)
            {
                var (ofFirst, ofSecond, ofEnd) = PartsAt(start, end, at);
                var weight = 1 / (_allowed[at] * _allowed[at]);
                var left = (_isTurn ? new Vector4(arc.ShareOf(_values[at]), 0, 0, 0) : _values[at] - _values[start]) - whole * ofEnd;
                firstFirst += (double)weight * ofFirst * ofFirst;
                firstSecond += (double)weight * ofFirst * ofSecond;
                secondSecond += (double)weight * ofSecond * ofSecond;
                withFirst += left * (weight * ofFirst);
                withSecond += left * (weight * ofSecond);
            }
            var by = firstFirst * secondSecond - firstSecond * firstSecond;
            const double Nothing = 1e-9;
            if (!(by > Nothing * firstFirst * secondSecond)) return null;
            var from = _isTurn ? Vector4.Zero : _values[start];
            return (from + withFirst * (float)(secondSecond / by) - withSecond * (float)(firstSecond / by), from + withSecond * (float)(firstFirst / by) - withFirst * (float)(firstSecond / by));
        }

        /// <summary>How much of each handle and of the end a curve has at a time.</summary>
        private (float First, float Second, float End) PartsAt(int start, int end, int at)
        {
            var along = (_times[at] - _times[start]) / (_times[end] - _times[start]);
            var left = 1 - along;
            return (3 * left * left * along, 3 * left * along * along, along * along * along);
        }

        /// <summary>How far the furthest value of a curve is off, as a share of what it may be: no more is looked at once that is too far.</summary>
        private float Off(int start, int end, (Vector4 First, Vector4 Second) handles)
        {
            var most = 0f;
            for (var at = start + 1; at < end && most <= 1; at++)
            {
                var along = (_times[at] - _times[start]) / (_times[end] - _times[start]);
                var off = _isTurn
                    ? DegreesBetween(Rotations.Slerp(_values[start], _values[end], CubicCurve.Value(along, Vector4.Zero, handles.First, handles.Second, Vector4.UnitX).X), _values[at])
                    : (CubicCurve.Value(along, _values[start], handles.First, handles.Second, _values[end]) - _values[at]).Length();
                most = MathF.Max(most, off / _allowed[at]);
            }
            return most;
        }
    }

    /// <summary>The way that a rotation goes from one to another.</summary>
    private readonly struct Arc
    {
        private readonly Vector4 _from, _across;
        private readonly float _whole;

        public Arc(Vector4 from, Vector4 to)
        {
            const float Nothing = 1e-7f;
            _from = from;
            var across = to - from * Vector4.Dot(from, to);
            var length = across.Length();
            (_across, _whole) = length > Nothing ? (across / length, MathF.Atan2(length, Vector4.Dot(from, to))) : (default, 0);
        }

        /// <summary>The share of the way that comes nearest to a rotation.</summary>
        public float ShareOf(Vector4 value) => _whole > 0 ? MathF.Atan2(Vector4.Dot(value, _across), Vector4.Dot(value, _from)) / _whole : 0;
    }
}
