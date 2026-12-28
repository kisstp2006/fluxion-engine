// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>Takes pictures of models from above and a little from the front, for a game whose ground is a plan: what lies on the ground is seen as it
/// is, square and undistorted, and what stands up from it leans up the picture, half as long as it is high. So the game reckons in the picture's own
/// places, and still a wall shows its front.</summary>
internal sealed class Photo(int width, int height)
{
    /// <summary>How far up the picture a thing is seen for each step it is above the ground.</summary>
    public const float Lean = 0.5f;

    private const int SamplesAcross = 3, MostSteps = 90, Channels = 4;
    private const float Near = 0.05f, Highest = 145, Lowest = -8;
    /// <summary>How the eye's numbers and the light's belong together.</summary>
    private const float Gamma = 2.2f;

    /// <summary>To the light of the evening sky, which comes from the upper left, and to who looks.</summary>
    private static readonly Vector3 ToSun = Vector3.Normalize(new(-0.55f, -0.5f, 0.95f)), ToEye = Vector3.Normalize(new(0, Lean, 1));
    private static readonly Vector3 Sun = new(1.02f, 0.97f, 0.9f), Sky = new(0.30f, 0.34f, 0.42f), Floor = new(0.15f, 0.13f, 0.13f);

    private readonly byte[] _pixels = new byte[width * height * Channels];

    /// <summary>Takes a picture into a part of the sheet.</summary>
    /// <param name="middle">Where in that part the point nought of the model is.</param>
    /// <param name="onlyLights">Whether only what shines by itself is seen, for a picture that is laid over the other in the dark.</param>
    public Photo Take(Model model, int left, int top, int across, int down, Vector2 middle, bool onlyLights = false)
    {
        Parallel.For(0, across * down, at =>
        {
            var (x, y) = (at % across, at / across);
            var (sum, covered) = (Vector3.Zero, 0);
            for (var sample = 0; sample < SamplesAcross * SamplesAcross; sample++)
            {
                var place = new Vector2(x + (sample % SamplesAcross + 0.5f) / SamplesAcross, y + (sample / SamplesAcross + 0.5f) / SamplesAcross) - middle;
                if (ColorAt(model, place, onlyLights) is not { } color) continue;
                sum += color;
                covered++;
            }
            if (covered > 0) Put(left + x, top + y, sum / covered, covered / (float)(SamplesAcross * SamplesAcross));
        });
        return this;
    }

    /// <summary>Paints a part of the sheet by a rule: the colour at each place, and how much it covers.</summary>
    public Photo Paint(int left, int top, int across, int down, Vector2 middle, Func<Vector2, Vector4> color)
    {
        Parallel.For(0, across * down, at =>
        {
            var painted = color(new Vector2(at % across + 0.5f, at / across + 0.5f) - middle);
            if (painted.W > 0) Put(left + at % across, top + at / across, new(painted.X, painted.Y, painted.Z), painted.W);
        });
        return this;
    }

    public byte[] ToPng()
    {
        for (var at = 0; at < _pixels.Length; at += Channels)
            if (_pixels[at + 3] == 0) TakeColorBeside(at / Channels);
        return Fluxion.Image.Image.EncodePng(_pixels, width, height, new PngOptions { KeepAlpha = true, Level = 9 });
    }

    /// <summary>What nothing is on has the color of what is beside it, unseen: no dark edge is seen then where the picture is drawn smaller or between two pixels.</summary>
    private void TakeColorBeside(int at)
    {
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = Math.Max(at / width - 1, 0); y <= Math.Min(at / width + 1, height - 1); y++)
            for (var x = Math.Max(at % width - 1, 0); x <= Math.Min(at % width + 1, width - 1); x++)
            {
                var beside = (y * width + x) * Channels;
                if (_pixels[beside + 3] == 0) continue;
                sum += new Vector3(_pixels[beside], _pixels[beside + 1], _pixels[beside + 2]);
                count++;
            }
        for (var channel = 0; channel < 3 && count > 0; channel++) _pixels[at * Channels + channel] = (byte)(sum[channel] / count);
    }

    private void Put(int x, int y, Vector3 color, float covers)
    {
        var at = (y * width + x) * Channels;
        for (var channel = 0; channel < 3; channel++) _pixels[at + channel] = (byte)MathF.Round(Math.Clamp(color[channel], 0, 1) * 255);
        _pixels[at + 3] = (byte)MathF.Round(Math.Clamp(covers, 0, 1) * 255);
    }

    private static Vector3? ColorAt(Model model, Vector2 place, bool onlyLights)
    {
        // From high above down to the ground: as it gets lower, it gets up the picture's way.
        var way = Vector3.Normalize(new(0, -Lean, -1));
        var point = new Vector3(place.X, place.Y + Lean * Highest, Highest);
        for (var step = 0; step < MostSteps; step++)
        {
            var distance = model.Distance(point);
            if (distance < Near) return Lit(model, point, onlyLights);
            point += way * distance;
            if (point.Z < Lowest) return null;
        }
        return null;
    }

    private static Vector3? Lit(Model model, Vector3 point, bool onlyLights)
    {
        var coat = model.CoatAt(point);
        if (onlyLights && !coat.Shines) return null;
        if (coat.Shines) return coat.Color(point);
        var normal = NormalAt(model, point);
        var facing = MathF.Max(Vector3.Dot(normal, ToSun), 0);
        var open = Openness(model, point, normal);
        var light = Sun * facing * SunSeen(model, point + normal * 0.6f) + Vector3.Lerp(Floor, Sky, normal.Z * 0.5f + 0.5f) * 1.55f * open;
        var own = coat.Color(point);
        var color = new Vector3(MathF.Pow(own.X, Gamma), MathF.Pow(own.Y, Gamma), MathF.Pow(own.Z, Gamma)) * light;
        // What is polished shows the sun as a spot, and the sky at its edges.
        var half = Vector3.Normalize(ToSun + ToEye);
        var sharp = 8 + 90 * coat.Gloss * coat.Gloss;
        color += Sun * coat.Gloss * 0.9f * MathF.Pow(MathF.Max(Vector3.Dot(normal, half), 0), sharp);
        color += Sky * (0.12f + coat.Gloss * 0.8f) * MathF.Pow(1 - MathF.Max(Vector3.Dot(normal, ToEye), 0), 3) * open;
        return new(MathF.Pow(color.X, 1 / Gamma), MathF.Pow(color.Y, 1 / Gamma), MathF.Pow(color.Z, 1 / Gamma));
    }

    private static Vector3 NormalAt(Model model, Vector3 point)
    {
        const float step = 0.35f;
        var normal = Vector3.Zero;
        foreach (var corner in (ReadOnlySpan<Vector3>)[new(1, -1, -1), new(-1, -1, 1), new(-1, 1, -1), new(1, 1, 1)]) normal += corner * model.Distance(point + corner * step);
        return Vector3.Normalize(normal);
    }

    /// <summary>How much of the sky a point sees: less in a corner.</summary>
    private static float Openness(Model model, Vector3 point, Vector3 normal)
    {
        var (hidden, weight) = (0f, 1f);
        for (var step = 1; step <= 5; step++, weight *= 0.75f)
        {
            var away = step * step * 0.9f;
            hidden += weight * MathF.Max(away - model.Distance(point + normal * away), 0) / away;
        }
        return MathF.Exp(-0.75f * hidden);
    }

    /// <summary>From 1 in the sun to 0 in the shadow of the model itself, softly.</summary>
    private static float SunSeen(Model model, Vector3 from)
    {
        var (seen, away) = (1f, 1f);
        for (var step = 0; step < 28 && away < 90; step++)
        {
            var distance = model.Distance(from + ToSun * away);
            if (distance < 0.02f) return 0;
            seen = MathF.Min(seen, 6 * distance / away);
            away += Math.Clamp(distance, 0.6f, 8);
        }
        return seen;
    }
}
