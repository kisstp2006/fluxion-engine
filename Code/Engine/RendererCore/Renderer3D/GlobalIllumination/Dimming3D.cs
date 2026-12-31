// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Renderer3D;

/// <summary>How much brighter or darker all that shines became since the frame before. Light adds up: where no lamp has more than a
/// share of the light it had, no place has more than that share of its own either, however many walls handed the light on;
/// and where every lamp has at least so many times as much, so has every place. The light from everywhere may stay as it is:
/// it makes no place brighter than itself. So the light the probes keep need not follow slowly: a room is dark in the picture
/// its lamps go out in, and as bright as it was once they are on again.</summary>
internal sealed class Dimming3D
{
    /// <summary>What is left of the lamps' light once they are out: too little to be seen, and enough to bring it back from.</summary>
    private const float LeftInTheDark = 1 / 1024f;
    /// <summary>How many times as large the share left near the eye is held to be a frame later: what is as dark for long is no longer dark of late.</summary>
    private const float Forgotten = 1.005f;

    /// <summary>How many times its light a thing that shines has, in the colour it has the most of, and in that it has the least of.</summary>
    internal readonly record struct Change(float Most, float Least)
    {
        /// <summary>Nothing shone, nor does it now; and nothing is known.</summary>
        public static readonly Change None = new(0, float.PositiveInfinity), Unknown = new(float.PositiveInfinity, 0);
        public static readonly Change Same = new(1, 1);

        public Change With(Change other) => new(MathF.Max(Most, other.Most), MathF.Min(Least, other.Least));

        public static Change Of(Vector3 before, Vector3 now)
        {
            var change = None;
            for (var channel = 0; channel < 3; channel++)
                if (before[channel] > 0) change = change.With(new(now[channel] / before[channel], now[channel] / before[channel]));
                else if (now[channel] > 0) change = change with { Most = float.PositiveInfinity };
            return change;
        }
    }

    private Change _lamps = Change.None;
    private float _nearBefore, _nearNow, _nearLast = 1;
    private bool _areOut = true, _isAnyMissing = true;

    /// <summary>What the lamps' share of the light that is kept is to be taken times in this frame.</summary>
    public float Times { get; private set; } = 1;
    /// <summary>The most of it that may be of the light from everywhere, which stays as it is, in nits.</summary>
    public float Around { get; private set; }
    /// <summary>Whether the lamps are lit again with nothing kept to bring their light back from.</summary>
    public bool BeginsAnew { get; private set; }
    /// <summary>The share of the light near the eye that is left of what shone there of late.</summary>
    public float NearLeft { get; private set; } = 1;

    /// <summary>A lamp that was so bright when any last shone is so bright now; <paramref name="near"/> is how much of it comes to
    /// the eye. Of one that does not stand <paramref name="asItStood"/> nothing is known, unless it is out.</summary>
    public void Shines(Vector3 before, Vector3 now, bool asItStood, float near)
    {
        var change = Change.Of(before, now);
        _lamps = _lamps.With(asItStood || change.Most <= 0 ? change : Change.Unknown);
        ComesToTheEye(before, now, near);
    }

    /// <summary>Things that shine beside the lamps do so many times as brightly.</summary>
    public void Shines(Change change) => _lamps = _lamps.With(change);

    /// <summary>Something that shone is no more: its light is not to come back with that of the others.</summary>
    public void IsGone() => _isAnyMissing = true;

    private void ComesToTheEye(Vector3 before, Vector3 now, float near) =>
        (_nearBefore, _nearNow) = (_nearBefore + Vector3.Dot(before, Vector3.One) * near, _nearNow + Vector3.Dot(now, Vector3.One) * near);

    /// <summary>Every lamp has been told of, and the light from everywhere was and is so bright, in nits. Whether any lamp shines, so
    /// that how bright each is now is what the next frame's is held against.</summary>
    public bool End(Vector3 aroundBefore, Vector3 around)
    {
        ComesToTheEye(aroundBefore, around, MathF.PI);
        var (areLit, everywhere) = (_lamps.Most > 0, Change.Of(aroundBefore, around));
        (Times, Around, BeginsAnew) = (1, 0, false);
        if (!areLit && _areOut) Times = Bounded(everywhere);
        else if (!areLit) (Times, Around) = (LeftInTheDark, Brightest(around));
        else if (_areOut)
        {
            var isKept = !_isAnyMissing && _lamps.Least > 0 && float.IsFinite(_lamps.Least) && everywhere == Change.None;
            if (isKept) Times = Math.Clamp(1, _lamps.Least, _lamps.Most) / LeftInTheDark;
            else BeginsAnew = true;
        }
        else
        {
            Times = Bounded(_lamps);
            // Where the light from everywhere does not go with the lamps, what may be of it is left out.
            if (Times < 1 && everywhere.Most > Times) Around = Brightest(around);
            else if (Times > 1 && everywhere.Least < Times) Around = Brightest(aroundBefore);
        }
        NearLeft = _nearBefore > 0 ? MathF.Min(_nearLast * (_nearNow / _nearBefore), 1) : _nearNow > 0 ? 1 : _nearLast;
        if (areLit) (_isAnyMissing, _nearLast) = (false, Math.Clamp(NearLeft * Forgotten, LeftInTheDark, 1));
        _areOut = !areLit;
        (_lamps, _nearBefore, _nearNow) = (Change.None, 0, 0);
        return areLit;
    }

    /// <summary>How many times as bright any place surely is: one, unless all of it became darker or all of it brighter.</summary>
    private static float Bounded(Change change) => change == Change.None || !float.IsFinite(change.Least) ? 1 : Math.Clamp(1, change.Least, MathF.Max(change.Least, change.Most));

    private static float Brightest(Vector3 light) => MathF.Max(light.X, MathF.Max(light.Y, light.Z));
}
