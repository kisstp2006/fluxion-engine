// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.Showcase;
using static Fluxion.SampleMaker.Showcase.Pictures;

namespace Fluxion.SampleMaker.Booths;

/// <summary>The face of the sundial: where the shadow of its rod falls at each hour, on a wall that looks to the south.</summary>
internal static class DialPictures
{
    /// <summary>Of the place the dial is made for.</summary>
    public const float Latitude = MathF.PI / 3;
    /// <summary>Where its rod comes out of it, as a share of its radius over its middle.</summary>
    public const float RootUp = 0.42f;

    private const int FirstHour = 7, LastHour = 17, Noon = 12;

    public static byte[] Face() => Painted(1024, 1024, at =>
    {
        var place = new Vector2(at.X * 2 - 1, 1 - at.Y * 2);
        var grain = TiledNoise.Clouds(new(at * 6, 3), 6, 5);
        var color = Rgb(0xEFE3CB) * (0.95f + grain * 0.18f);
        void Ink(uint ink, float covers) => color = Vector3.Lerp(color, Rgb(ink), Math.Clamp(covers, 0, 1) * 0.92f);
        static float Line(float far, float thick) => 1 - Smooth(thick - 0.004f, thick + 0.004f, MathF.Abs(far));
        var from = place - new Vector2(0, RootUp);
        var outer = place.Length();
        Ink(0x243B55, Line(outer - 0.965f, 0.022f));
        Ink(0xB4572E, Line(outer - 0.915f, 0.007f));
        Ink(0x243B55, Line(outer - 0.7f, 0.005f));
        for (var half = FirstHour * 2; half <= LastHour * 2; half++)
        {
            // The sun goes round the pole a twenty-fourth in each hour; the wall sees that at a slant.
            var turned = (half / 2f - Noon) * MathF.PI / Noon;
            var angle = MathF.Atan2(MathF.Cos(Latitude) * MathF.Sin(turned), MathF.Cos(turned));
            // In the morning the shadow falls to the west, which is to the left.
            var way = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
            var (along, aside) = (Vector2.Dot(from, way), from.X * way.Y - from.Y * way.X);
            if (along < 0) continue;
            var isHour = half % 2 == 0;
            var isLong = isHour && outer < 0.7f && along > 0.09f;
            if (isLong || outer is > 0.7f and < 0.79f && isHour || outer is > 0.7f and < 0.745f) Ink(half == Noon * 2 ? 0xB4572Eu : 0x243B55u, Line(aside, half == Noon * 2 ? 0.0085f : isHour ? 0.0055f : 0.004f) * (isLong && half != Noon * 2 ? 0.75f : 1));
            // A dot for each hour, and a small sun for noon.
            if (!isHour) continue;
            var end = EndOn(way, 0.85f);
            var far = Vector2.Distance(place, end);
            if (half != Noon * 2) Ink(half % 6 == 0 ? 0xB4572Eu : 0x243B55u, 1 - Smooth(0.021f, 0.027f, far));
            else
            {
                var spokes = 0.044f + 0.017f * MathF.Pow(MathF.Abs(MathF.Cos(MathF.Atan2(place.Y - end.Y, place.X - end.X) * 4)), 3);
                Ink(0xB4572E, 1 - Smooth(spokes - 0.003f, spokes + 0.003f, far));
            }
        }
        return new(color, 1);
    });

    /// <summary>Where a line from the root meets a circle round the dial's middle.</summary>
    private static Vector2 EndOn(Vector2 way, float radius)
    {
        var root = new Vector2(0, RootUp);
        var along = Vector2.Dot(root, way);
        return root + way * (MathF.Sqrt(along * along - root.LengthSquared() + radius * radius) - along);
    }
}
