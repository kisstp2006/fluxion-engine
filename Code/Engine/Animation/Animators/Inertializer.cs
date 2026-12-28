// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;

namespace Fluxion.Animation.Animators;

/// <summary>
/// What an inertialising transition leaves of the last pose: at once in the next state, each slot starts where it was
/// and its difference from the new pose dies away over the transition's time, as a quintic that starts with the speed
/// it had and ends at rest, never past nought (Bollo's inertialisation). Turns die away about one axis, numbers and
/// vectors along one direction.
/// </summary>
internal sealed class Inertializer
{
    /// <summary>The longest the curve may take, as so many times the time it would at the speed it starts with, before it
    /// would pass nought and come back.</summary>
    private const float LongestStop = 5;
    private const float Nearness = 1e-5f;

    private struct Offset
    {
        public int Slot;
        public bool Turn;
        /// <summary>The axis a turn dies away about, or the direction a vector does along.</summary>
        public Vector4 Direction;
        public float Start, Speed, Pull, Fifth, Fourth, Third, Length;
    }

    private Offset[] _offsets = [];
    private int _count;
    private float _elapsed;

    /// <summary>The differences between <paramref name="last"/>, what was put at the last pass, and
    /// <paramref name="now"/>, to die away over <paramref name="duration"/> seconds; their speeds from
    /// <paramref name="beforeLast"/>, <paramref name="lastDelta"/> seconds before.</summary>
    public void Start(Pose now, Pose last, Pose beforeLast, float lastDelta, float duration)
    {
        _count = 0;
        _elapsed = 0;
        foreach (var slot in now.Used)
        {
            if (!now.Has(slot) || !last.Has(slot)) continue;
            var target = now.ValueOf(slot);
            var was = last.ValueOf(slot);
            if (target.Kind != was.Kind) continue;
            var hasBefore = beforeLast.Has(slot) && beforeLast.ValueOf(slot).Kind == was.Kind && lastDelta > 0;
            Offset offset;
            if (was.Kind == ValueKind.Rotation)
            {
                var difference = Quaternion.Normalize(Near(was.Rotation, target.Rotation) * Quaternion.Conjugate(target.Rotation));
                var start = 2 * MathF.Acos(Math.Clamp(difference.W, -1, 1));
                if (start < Nearness) continue;
                var axis = Vector3.Normalize(new Vector3(difference.X, difference.Y, difference.Z));
                var speed = 0f;
                if (hasBefore)
                {
                    var before = Quaternion.Normalize(Near(beforeLast.ValueOf(slot).Rotation, target.Rotation) * Quaternion.Conjugate(target.Rotation));
                    var beforeAngle = 2 * MathF.Atan2(Vector3.Dot(new Vector3(before.X, before.Y, before.Z), axis), before.W);
                    speed = (start - beforeAngle) / lastDelta;
                }
                offset = new Offset { Slot = slot, Turn = true, Direction = new Vector4(axis, 0), Start = start, Speed = speed };
            }
            else if (was.Kind is ValueKind.Number or ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color)
            {
                var difference = was.Data - target.Data;
                var start = difference.Length();
                if (start < Nearness) continue;
                var direction = difference / start;
                var speed = hasBefore ? Vector4.Dot(was.Data - beforeLast.ValueOf(slot).Data, direction) / lastDelta : 0;
                offset = new Offset { Slot = slot, Direction = direction, Start = start, Speed = speed };
            }
            else continue;
            Shape(ref offset, duration);
            if (_count == _offsets.Length) Array.Resize(ref _offsets, Math.Max(16, _count * 2));
            _offsets[_count++] = offset;
        }
    }

    /// <summary>The curve that takes a difference from where it starts, at the speed it had, to rest at nought.</summary>
    private static void Shape(ref Offset offset, float duration)
    {
        // Moving away from nought it is held instead; toward it, it gets there no sooner than it would overshoot.
        var speed = MathF.Min(offset.Speed, 0);
        var length = duration;
        if (speed < 0) length = MathF.Min(length, -LongestStop * offset.Start / speed);
        length = MathF.Max(length, Nearness);
        var start = offset.Start;
        var pull = (-8 * speed * length - 20 * start) / (length * length);
        offset.Speed = speed;
        offset.Pull = pull;
        offset.Length = length;
        offset.Fifth = -(pull * length * length + 6 * speed * length + 12 * start) / (2 * MathF.Pow(length, 5));
        offset.Fourth = (3 * pull * length * length + 16 * speed * length + 30 * start) / (2 * MathF.Pow(length, 4));
        offset.Third = -(3 * pull * length * length + 12 * speed * length + 20 * start) / (2 * MathF.Pow(length, 3));
    }

    /// <summary>What is left of each difference added to <paramref name="pose"/>; then on by
    /// <paramref name="delta"/> seconds.</summary>
    public void Apply(Pose pose, float delta)
    {
        if (_count == 0) return;
        var going = 0;
        for (var at = 0; at < _count; at++)
        {
            ref readonly var offset = ref _offsets[at];
            if (_elapsed >= offset.Length) continue;
            going++;
            if (!pose.Has(offset.Slot)) continue;
            var time = _elapsed;
            var left = ((((offset.Fifth * time + offset.Fourth) * time + offset.Third) * time + offset.Pull / 2) * time + offset.Speed) * time + offset.Start;
            ref var value = ref pose.ValueOf(offset.Slot);
            if (offset.Turn)
            {
                if (value.Kind != ValueKind.Rotation) continue;
                var axis = new Vector3(offset.Direction.X, offset.Direction.Y, offset.Direction.Z);
                value = TrackValue.Of(Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, left) * value.Rotation));
            }
            else value = TrackValue.Raw(value.Kind, value.Data + offset.Direction * left);
        }
        if (going == 0) _count = 0;
        _elapsed += delta;
    }

    /// <summary><paramref name="rotation"/>, or the same turn the other way round, whichever is nearer
    /// <paramref name="to"/>.</summary>
    private static Quaternion Near(Quaternion rotation, Quaternion to) => Quaternion.Dot(rotation, to) < 0 ? -rotation : rotation;
}
