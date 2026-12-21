// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Fluxion.Core.Input;

/// <summary>One finger on a touch screen, as this frame has it.</summary>
public struct TouchPoint
{
    /// <summary>Which finger: the same number from the frame it touches to the frame it is lifted. Another may have
    /// the number afterwards.</summary>
    public uint Finger { get; internal set; }
    /// <summary>Where it is, in the game area's pixels.</summary>
    public Vector2 Position { get; internal set; }
    /// <summary>Where it touched.</summary>
    public Vector2 Start { get; internal set; }
    /// <summary>How far it moved this frame.</summary>
    public Vector2 Relative { get; internal set; }
    /// <summary>From nought to one.</summary>
    public float Pressure { get; internal set; }
    /// <summary>It touched this frame.</summary>
    public bool Pressed { get; internal set; }
    /// <summary>It was lifted this frame, its last.</summary>
    public bool Released { get; internal set; }
    /// <summary>Lifted by the system rather than the player.</summary>
    public bool Canceled { get; internal set; }
    /// <summary>It is the mouse as well: the finger that touched when no other was down.</summary>
    public bool IsMouse { get; internal set; }

    public readonly bool IsDown => !Released;
}

/// <summary>What two fingers did this frame: the first two down. The same as this frame's pinch, pan and rotate
/// events, to ask for rather than to hear.</summary>
public readonly record struct TwoFingers
{
    public static readonly TwoFingers None = new() { Factor = 1, Scale = 1 };

    public bool Active { get; init; }
    /// <summary>Halfway between them, in the game area's pixels.</summary>
    public Vector2 Center { get; init; }
    /// <summary>How much farther apart they are than last frame.</summary>
    public float Factor { get; init; }
    /// <summary>How far their middle moved this frame.</summary>
    public Vector2 Relative { get; init; }
    /// <summary>Radians turned this frame, clockwise on the screen positive.</summary>
    public float Rotation { get; init; }
    /// <summary>How much farther apart they are than when the second touched.</summary>
    public float Scale { get; init; }
    /// <summary>Radians turned since the second touched.</summary>
    public float Angle { get; init; }
}

/// <summary>What the fingers make from frame to frame: a tap, a double tap, a long press and a swipe of one finger
/// alone; two fingers' pinch, pan and turn; and the pinch a wheel turned with Ctrl makes. Lengths are in
/// density-independent pixels, so a gesture is the same size under a finger on any screen, and the time is the
/// fingers' own, which the game's pause and time scale do not touch.</summary>
internal sealed class Gestures
{
    /// <summary>How far a finger may drift and still tap or press long.</summary>
    public const float TapSlopDp = 10;
    public const double LongPressSeconds = 0.5;
    /// <summary>How soon after a tap, and how near, a touch makes it a double tap.</summary>
    public const double DoubleTapSeconds = 0.3;
    public const float DoubleTapSlopDp = 100;
    /// <summary>How far a swipe goes, and how fast the finger is going when lifted, a second.</summary>
    public const float SwipeDistanceDp = 30;
    public const float SwipeSpeedDp = 300;
    /// <summary>A notch of the wheel turned with Ctrl makes a pinch this much larger; a rest this long ends one.</summary>
    public const float WheelPinchPerNotch = 1.1f;
    public const double WheelPinchPauseSeconds = 0.3;
    private const int SampleCapacity = 8;
    /// <summary>Two fingers are never taken as nearer than this, so a factor never divides by nought.</summary>
    private const float LeastFingerDistance = 0.001f;
    private const float HalfTurn = MathF.PI;
    private const float FullTurn = 2 * MathF.PI;

    private record struct Sample(Vector2 At, double Time);

    [InlineArray(SampleCapacity)]
    private struct Samples
    {
        private Sample _element;
    }

    /// <summary>One finger down, as the gestures follow it.</summary>
    private struct Track
    {
        public uint Finger;
        public Vector2 Start;
        public double DownAt;
        /// <summary>It went past the tap slop.</summary>
        public bool Wandered;
        /// <summary>No other finger touched while it was down: only such a finger taps, presses long and swipes.</summary>
        public bool Alone;
        public bool LongPressed;
        public Samples Samples;
        public int SampleCount, NextSample;

        public void Add(Vector2 at, double time)
        {
            Samples[NextSample] = new Sample(at, time);
            NextSample = (NextSample + 1) % SampleCapacity;
            SampleCount = Math.Min(SampleCount + 1, SampleCapacity);
        }

        /// <summary>How fast it went over at least the last <see cref="Mouse.VelocityWindow"/> it has.</summary>
        public readonly Vector2 Velocity()
        {
            if (SampleCount < 2) return Vector2.Zero;
            var newest = Samples[(NextSample + SampleCapacity - 1) % SampleCapacity];
            var oldest = newest;
            for (var back = 1; back < SampleCount; back++)
            {
                oldest = Samples[(NextSample + SampleCapacity - 1 - back) % SampleCapacity];
                if (newest.Time - oldest.Time >= Mouse.VelocityWindow) break;
            }
            var took = newest.Time - oldest.Time;
            return took <= 0 ? Vector2.Zero : (newest.At - oldest.At) / (float)took;
        }
    }

    private struct Pair
    {
        public uint First, Second;
        public Vector2 Center;
        public float Distance, Angle, StartDistance, Turned;
    }

    private readonly Track[] _tracks = new Track[Touch.MaxFingers];
    private int _trackCount;
    private Pair _pair;
    private bool _hasPair;
    private Vector2 _lastTapPosition;
    private double _lastTapTime = double.NegativeInfinity;
    private int _lastTapCount;
    private float _wheelPinchScale = 1;
    private double _wheelPinchTime = double.NegativeInfinity;

    /// <summary>Seconds on the fingers' own clock.</summary>
    public double Time { get; private set; }
    public TwoFingers TwoFingers { get; private set; } = TwoFingers.None;

    /// <summary>What the fingers made this frame, put with the pointer's events.</summary>
    public void Follow(InputManager input, float unscaledDelta)
    {
        Time += unscaledDelta;
        // No finger on the screen and none followed: nothing to make, the common case on a desktop.
        if (input.Touch.Points.IsEmpty && _trackCount == 0)
        {
            if (_hasPair || TwoFingers.Active) ForgetPair();
            return;
        }
        var dp = input.Touch.DensityPixel;
        foreach (ref readonly var finger in input.Touch.Points)
        {
            if (finger.Pressed) StartTrack(finger);
            var index = TrackOf(finger.Finger);
            if (index < 0) continue;
            ref var track = ref _tracks[index];
            track.Add(finger.Position, Time);
            if (Vector2.Distance(finger.Position, track.Start) > TapSlopDp * dp) track.Wandered = true;
            if (finger.Released)
            {
                if (!finger.Canceled && track.Alone) Lifted(input, track, finger);
                DropTrack(index);
                continue;
            }
            if (track.Alone && !track.Wandered && !track.LongPressed && Time - track.DownAt >= LongPressSeconds)
            {
                track.LongPressed = true;
                input.PushPointer(new PointerEvent { Kind = PointerEventKind.LongPress, Finger = finger.Finger, Position = finger.Position });
            }
        }
        FollowPair(input);
    }

    /// <summary>A wheel turned with Ctrl, as a pinch at the pointer. One pinch goes on until the wheel rests.</summary>
    public void WheelPinch(InputManager input, float notches)
    {
        var factor = MathF.Pow(WheelPinchPerNotch, notches);
        if (Time - _wheelPinchTime > WheelPinchPauseSeconds) _wheelPinchScale = 1;
        _wheelPinchScale *= factor;
        _wheelPinchTime = Time;
        input.PushPointer(new PointerEvent
        {
            Kind = PointerEventKind.Pinch, Position = input.Mouse.Position, Factor = factor, Scale = _wheelPinchScale,
        });
    }

    private void StartTrack(in TouchPoint finger)
    {
        if (TrackOf(finger.Finger) >= 0 || _trackCount == _tracks.Length) return;
        // A finger touching while others are down makes them all two fingers'.
        var alone = _trackCount == 0;
        for (var index = 0; index < _trackCount; index++) _tracks[index].Alone = false;
        _tracks[_trackCount++] = new Track { Finger = finger.Finger, Start = finger.Position, DownAt = Time, Alone = alone };
    }

    private int TrackOf(uint finger)
    {
        for (var index = 0; index < _trackCount; index++)
            if (_tracks[index].Finger == finger) return index;
        return -1;
    }

    private void DropTrack(int index) => _tracks[index] = _tracks[--_trackCount];

    /// <summary>A finger alone lifted: a tap where it touched, or a swipe far from it.</summary>
    private void Lifted(InputManager input, in Track track, in TouchPoint finger)
    {
        if (track.LongPressed) return;
        var dp = input.Touch.DensityPixel;
        if (!track.Wandered)
        {
            var count = 1;
            if (track.DownAt - _lastTapTime <= DoubleTapSeconds && Vector2.Distance(track.Start, _lastTapPosition) <= DoubleTapSlopDp * dp)
                count = _lastTapCount + 1;
            _lastTapPosition = finger.Position;
            _lastTapTime = Time;
            _lastTapCount = count;
            input.PushPointer(new PointerEvent { Kind = PointerEventKind.Tap, Finger = finger.Finger, Position = finger.Position, TapCount = count });
            return;
        }
        var velocity = track.Velocity();
        if (Vector2.Distance(finger.Position, track.Start) < SwipeDistanceDp * dp || velocity.Length() < SwipeSpeedDp * dp) return;
        var direction = MathF.Abs(velocity.X) >= MathF.Abs(velocity.Y)
            ? velocity.X < 0 ? SwipeDirection.Left : SwipeDirection.Right
            : velocity.Y < 0 ? SwipeDirection.Up : SwipeDirection.Down;
        input.PushPointer(new PointerEvent
        {
            Kind = PointerEventKind.Swipe, Finger = finger.Finger, Start = track.Start, Position = finger.Position,
            Velocity = velocity, SwipeDirection = direction,
        });
    }

    /// <summary>The first two fingers down: how much they spread, moved and turned since last frame. A new pair starts
    /// from where it is and says nothing on its first frame.</summary>
    private void FollowPair(InputManager input)
    {
        TwoFingers = TwoFingers.None;
        int firstIndex = -1, secondIndex = -1;
        var touches = input.Touch.Points;
        for (var index = 0; index < touches.Length && secondIndex < 0; index++)
        {
            if (!touches[index].IsDown) continue;
            if (firstIndex < 0) firstIndex = index;
            else secondIndex = index;
        }
        if (secondIndex < 0)
        {
            ForgetPair();
            return;
        }
        ref readonly var first = ref touches[firstIndex];
        ref readonly var second = ref touches[secondIndex];
        var center = (first.Position + second.Position) / 2;
        var span = second.Position - first.Position;
        var distance = MathF.Max(span.Length(), LeastFingerDistance);
        var angle = MathF.Atan2(span.Y, span.X);
        if (!_hasPair || _pair.First != first.Finger || _pair.Second != second.Finger)
        {
            _hasPair = true;
            _pair = new Pair { First = first.Finger, Second = second.Finger, Center = center, Distance = distance, Angle = angle, StartDistance = distance };
            TwoFingers = TwoFingers.None with { Active = true, Center = center };
            return;
        }
        var factor = distance / _pair.Distance;
        var rotation = WrapAngle(angle - _pair.Angle);
        var relative = center - _pair.Center;
        _pair.Turned += rotation;
        _pair.Center = center;
        _pair.Distance = distance;
        _pair.Angle = angle;
        var scale = distance / _pair.StartDistance;
        TwoFingers = new TwoFingers
        {
            Active = true, Center = center, Factor = factor, Relative = relative, Rotation = rotation, Scale = scale, Angle = _pair.Turned,
        };
        if (factor != 1) input.PushPointer(new PointerEvent { Kind = PointerEventKind.Pinch, Position = center, Factor = factor, Scale = scale });
        if (relative != Vector2.Zero) input.PushPointer(new PointerEvent { Kind = PointerEventKind.Pan, Position = center, Relative = relative });
        if (rotation != 0)
            input.PushPointer(new PointerEvent { Kind = PointerEventKind.Rotate, Position = center, Angle = rotation, TotalAngle = _pair.Turned });
    }

    private void ForgetPair()
    {
        _hasPair = false;
        TwoFingers = TwoFingers.None;
    }

    /// <summary>An angle between minus and plus half a turn.</summary>
    private static float WrapAngle(float angle)
    {
        while (angle > HalfTurn) angle -= FullTurn;
        while (angle < -HalfTurn) angle += FullTurn;
        return angle;
    }
}
