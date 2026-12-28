// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using Fluxion.SampleMaker.ThirdPerson;

namespace Fluxion.SampleMaker.Playground;

/// <summary>What is drawn with chalk on the floor of the starter "physics": white, with gaps where the floor is rough.</summary>
internal static class ChalkPictures
{
    /// <summary>What is written on the floor, by the name of its picture.</summary>
    private static readonly (string Name, string Words)[] Words =
    [
        ("Dominoes", "DOMINOES"), ("Cart", "CART"), ("Pusher", "PUSHER"), ("Fast balls", "FAST BALLS"), ("Hinges", "HINGES"), ("Rays", "RAYS"), ("Spring", "SPRING"),
        ("Bounce and grip", "BOUNCE AND GRIP"), ("Chain", "CHAIN"), ("Tower", "TOWER"), ("Doll", "DOLL"), ("Fields", "FIELDS"), ("Without", "WITHOUT"), ("With", "WITH"),
        .. ((string[])["0", "0.05", "0.2", "0.3", "0.5", "0.6", "0.8", "0.9"]).Select(number => (number, number)),
    ];

    private const int Channels = 4;
    /// <summary>A letter is drawn on a grid six high; so many pixels are one of it.</summary>
    private const int Grid = 14;
    private const float LetterHigh = 6, Margin = 1.2f, Gap = 1.35f, Space = 2.2f, Thick = 0.85f;

    public static IEnumerable<(string Name, byte[] Png)> All()
    {
        foreach (var (name, words) in Words) yield return (name, Written(words));
        yield return ("Frame", Frame());
        yield return ("Round track", Track());
        yield return ("Ring", Ring());
    }

    private static byte[] Written(string words)
    {
        var strokes = new List<Vector2[]>();
        var x = Margin;
        foreach (var letter in words)
        {
            if (letter == ' ')
            {
                x += Space;
                continue;
            }
            var lines = ChalkLetters.Of(letter);
            var place = new Vector2(x, Margin);
            strokes.AddRange(lines.Select(line => line.Select(point => point + place).ToArray()));
            x += lines.Max(line => line.Max(point => point.X)) + Gap;
        }
        // As high as it is wide, with the letters in the middle: a decal reckons how finely it is drawn by its width alone.
        var wide = x - Gap + Margin;
        foreach (var line in strokes)
            for (var at = 0; at < line.Length; at++) line[at].Y += (wide - LetterHigh) / 2 - Margin;
        return Drawn(strokes, (int)(wide * Grid), (int)(wide * Grid), Grid, Thick, words.Length);
    }

    /// <summary>The line round a stand, 6.2 metres by 5.2 on the floor, drawn twice as a hand does it.</summary>
    private static byte[] Frame()
    {
        const int pixels = 150;
        const float wide = 6.2f, deep = 5.2f, edge = 0.09f, round = 0.55f;
        return Drawn([Rounded(wide, deep, edge, round), Rounded(wide, deep, edge + 0.028f, round * 0.9f)], (int)(wide * pixels), (int)(deep * pixels), pixels, 0.04f, 3);
    }

    /// <summary>Where the cart is to go: a round course with arrows, 5.2 metres by 3.7.</summary>
    private static byte[] Track()
    {
        const int pixels = 110;
        const float wide = 5.2f, deep = 3.7f, dash = 0.32f;
        var middle = new Vector2(wide, deep) / 2;
        var course = Rounded(wide, deep, 0.72f, 1.1f);
        var strokes = new List<Vector2[]>();
        var (piece, length) = (new List<Vector2>(), 0f);
        for (var at = 1; at < course.Length; at++)
        {
            piece.Add(course[at - 1]);
            length += Vector2.Distance(course[at - 1], course[at]);
            if (length < dash) continue;
            if (strokes.Count % 2 == 0) strokes.Add([.. piece, course[at]]);
            else strokes.Add([new(-10), new(-10.01f)]);
            piece.Clear();
            length = 0;
        }
        foreach (var way in (ReadOnlySpan<int>)[-1, 1])
        {
            var tip = middle + new Vector2(way * 0.35f, way * (deep / 2 - 0.72f));
            strokes.Add([tip + new Vector2(-way * 0.24f, 0.17f), tip, tip + new Vector2(-way * 0.24f, -0.17f)]);
        }
        return Drawn(strokes, (int)(wide * pixels), (int)(deep * pixels), pixels, 0.05f, 5);
    }

    /// <summary>The mark of what one aims at: a ring with a dot in it.</summary>
    private static byte[] Ring() => Drawn([Rounded(1, 1, 0.12f, 0.379f), [new(0.5f, 0.5f), new(0.501f, 0.5f)]], 128, 128, 128, 0.13f, 8);

    private static Vector2[] Rounded(float wide, float deep, float edge, float round)
    {
        const int steps = 40;
        ReadOnlySpan<Vector2> middles = [new(wide - edge - round, deep - edge - round), new(edge + round, deep - edge - round), new(edge + round, edge + round), new(wide - edge - round, edge + round)];
        var line = new List<Vector2>();
        for (var corner = 0; corner < 4; corner++)
        {
            for (var step = 0; step <= steps; step++)
            {
                var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * (corner + step / (float)steps));
                line.Add(middles[corner] + new Vector2(cosine, sine) * round);
            }
            // The straight side in pieces, so that a dashed line can stop on it.
            var (from, to) = (line[^1], middles[(corner + 1) % 4] + Side((corner + 1) % 4) * round);
            for (var step = 1; step < steps; step++) line.Add(Vector2.Lerp(from, to, step / (float)steps));
        }
        line.Add(line[0]);
        return [.. line];

        static Vector2 Side(int corner) => corner switch { 0 => Vector2.UnitX, 1 => Vector2.UnitY, 2 => -Vector2.UnitX, _ => -Vector2.UnitY };
    }

    /// <summary>Lines of chalk in a picture whose one is so many pixels.</summary>
    private static byte[] Drawn(List<Vector2[]> strokes, int width, int height, int pixelsOfOne, float thick, int seed)
    {
        const float wobble = 0.16f, soft = 0.35f;
        var pixels = new byte[width * height * Channels];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = new Vector2(x + 0.5f, y + 0.5f);
                var rough = Uneven.Soft(new(pixel / 9, 0), seed) * 0.5f + Uneven.Soft(new(pixel / 2.2f, 1), seed) * 0.5f;
                var place = pixel / pixelsOfOne + new Vector2(Uneven.Soft(new(pixel / 40, 2), seed), Uneven.Soft(new(pixel / 40, 3), seed)) * thick * wobble;
                var far = float.MaxValue;
                foreach (var line in strokes)
                    for (var at = 1; at < line.Length; at++) far = MathF.Min(far, ToLine(place, line[at - 1], line[at]));
                var inside = Math.Clamp((thick / 2 * (1 + 0.25f * rough) - far) / (thick / 2 * soft), 0, 1);
                var chalk = Math.Clamp(0.78f + 0.62f * rough, 0.12f, 1);
                pixels.AsSpan((y * width + x) * Channels, Channels - 1).Fill(255);
                pixels[(y * width + x) * Channels + Channels - 1] = (byte)MathF.Round(255 * inside * chalk);
            }
        });
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }

    private static float ToLine(Vector2 point, Vector2 from, Vector2 to)
    {
        var along = Math.Clamp(Vector2.Dot(point - from, to - from) / MathF.Max((to - from).LengthSquared(), 1e-6f), 0, 1);
        return Vector2.Distance(point, Vector2.Lerp(from, to, along));
    }
}
