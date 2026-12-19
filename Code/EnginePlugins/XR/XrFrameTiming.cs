// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;

namespace Fluxion.Plugins.XR;

/// <summary>How a headset's frames came since it opened: the frames ended; those the runtime said to draw; of those, the
/// ones that came more than one and a half display periods after a frame to draw before them, which missed a refresh, and
/// the longest such gap; and the GPU's time over the frame, from the first of the left eye's passes to the last of the
/// right eye's, in the median frame timed. <see cref="RefreshRate"/> is the display's in hertz, 0 where the runtime does
/// not say.</summary>
public readonly record struct XrFrameTiming(float RefreshRate, int Ended, int ToRender, int Late, double LongestGapMilliseconds,
                                            int FramesTimed, double MedianFrameMilliseconds)
{
    /// <summary>The timing as one English sentence.</summary>
    public override string ToString()
    {
        var invariant = CultureInfo.InvariantCulture;
        var rate = RefreshRate > 0 ? string.Create(invariant, $" at {RefreshRate:0.#} Hz") : "";
        var gpu = FramesTimed > 0
            ? string.Create(invariant, $"the frame took {MedianFrameMilliseconds:0.0} ms of the GPU in the median of {FramesTimed} frames timed")
            : "the GPU's time over the frame was not read";
        return string.Create(invariant,
            $"The headset ended {Ended} frames{rate}, {ToRender} of them to draw, of which {Late} came a refresh or more late and the longest gap between two was {LongestGapMilliseconds:0.0} ms, and {gpu}.");
    }
}

/// <summary>The running record behind <see cref="XrFrameTiming"/>, which takes no memory once made: the counts, when the
/// last frame to draw was let begin, and the frames' GPU times in a histogram of fixed buckets.</summary>
internal sealed class XrFrameRecord
{
    /// <summary>How many display periods may pass between two frames to draw before the second is late: over one and a
    /// half, it missed a refresh.</summary>
    public const double LatePeriods = 1.5;

    /// <summary>The width of the frames' times' buckets in milliseconds, and how many there are: a second's worth, the
    /// last holding every time past it.</summary>
    public const double BucketMilliseconds = 0.1;
    public const int Buckets = 10_000;

    private const double MillisecondsPerSecond = 1000;

    private readonly int[] _frames = new int[Buckets];
    private int _ended, _toRender, _late, _framesTimed;
    /// <summary>The longest gap between two frames to draw, and when the last of them was let begin, in
    /// <see cref="Stopwatch"/> ticks; the last is nought when the frame before was not one to draw.</summary>
    private long _longestGap, _lastToRender;

    /// <summary>A frame the runtime let begin at <paramref name="now"/>, in <see cref="Stopwatch"/> ticks, with a display
    /// period <paramref name="periodSeconds"/> long: one to draw is late when it came over <see cref="LatePeriods"/> after
    /// a frame to draw just before it.</summary>
    public void Waited(long now, bool toRender, double periodSeconds)
    {
        if (!toRender)
        {
            _lastToRender = 0;
            return;
        }
        _toRender++;
        if (_lastToRender != 0)
        {
            var gap = now - _lastToRender;
            _longestGap = Math.Max(_longestGap, gap);
            if (gap > LatePeriods * periodSeconds * Stopwatch.Frequency) _late++;
        }
        _lastToRender = now;
    }

    /// <summary>No frame was let begin: the next frame to draw has none before it to be late after.</summary>
    public void Paused() => _lastToRender = 0;

    public void Ended() => _ended++;

    public void FrameTook(double milliseconds)
    {
        _frames[Math.Clamp((int)(milliseconds / BucketMilliseconds), 0, Buckets - 1)]++;
        _framesTimed++;
    }

    public XrFrameTiming Read(float refreshRate) =>
        new(refreshRate, _ended, _toRender, _late, _longestGap * MillisecondsPerSecond / Stopwatch.Frequency, _framesTimed, MedianFrame());

    /// <summary>The middle of the bucket the frames' middle time is in; nought with none timed.</summary>
    private double MedianFrame()
    {
        var counted = 0;
        for (var bucket = 0; bucket < Buckets; bucket++)
        {
            counted += _frames[bucket];
            if (2 * counted > _framesTimed) return (bucket + 0.5) * BucketMilliseconds;
        }
        return 0;
    }
}
