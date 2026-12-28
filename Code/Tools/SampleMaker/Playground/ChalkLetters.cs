// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Playground;

/// <summary>Letters as they are written by hand, each a few lines on a grid that is six high and has y go down.</summary>
internal static class ChalkLetters
{
    private const int Steps = 14;

    public static Vector2[][] Of(char letter) => letter switch
    {
        'A' => [Line(0, 6, 2.1f, 0, 4.2f, 6), Line(0.8f, 4, 3.4f, 4)],
        'B' => [Line(0, 0, 0, 6), [.. Line(0, 0, 1.8f, 0), .. Bow(1.8f, 1.45f, 1.5f, 1.45f, -90, 90), .. Line(1.8f, 2.9f, 0, 2.9f)], [.. Line(0, 2.9f, 2, 2.9f), .. Bow(2, 4.45f, 1.7f, 1.55f, -90, 90), .. Line(2, 6, 0, 6)]],
        'C' => [Bow(2.4f, 3, 2.4f, 3, -50, -310)],
        'D' => [Line(0, 0, 0, 6), [.. Line(0, 0, 1.4f, 0), .. Bow(1.4f, 3, 2.6f, 3, -90, 90), .. Line(1.4f, 6, 0, 6)]],
        'E' => [Line(3.3f, 0, 0, 0, 0, 6, 3.4f, 6), Line(0, 2.9f, 2.7f, 2.9f)],
        'F' => [Line(3.3f, 0, 0, 0, 0, 6), Line(0, 2.9f, 2.6f, 2.9f)],
        'G' => [[.. Bow(2.4f, 3, 2.4f, 3, -50, -345), .. Line(4.7f, 3.3f, 2.9f, 3.3f)]],
        'H' => [Line(0, 0, 0, 6), Line(3.9f, 0, 3.9f, 6), Line(0, 2.9f, 3.9f, 2.9f)],
        'I' => [Line(0.05f, 0, 0.05f, 6)],
        'L' => [Line(0, 0, 0, 6, 3.2f, 6)],
        'M' => [Line(0, 6, 0.35f, 0, 2.5f, 3.9f, 4.65f, 0, 5, 6)],
        'N' => [Line(0, 6, 0, 0, 3.9f, 6, 3.9f, 0)],
        'O' => [Bow(2.5f, 3, 2.5f, 3, 0, 360)],
        'P' => [Line(0, 6, 0, 0), [.. Line(0, 0, 1.8f, 0), .. Bow(1.8f, 1.65f, 1.7f, 1.65f, -90, 90), .. Line(1.8f, 3.3f, 0, 3.3f)]],
        'R' => [Line(0, 6, 0, 0), [.. Line(0, 0, 1.8f, 0), .. Bow(1.8f, 1.6f, 1.6f, 1.6f, -90, 90), .. Line(1.8f, 3.2f, 0, 3.2f)], Line(1.6f, 3.2f, 3.6f, 6)],
        'S' => [[.. Bow(1.8f, 1.5f, 1.65f, 1.5f, -35, -270), .. Bow(1.8f, 4.45f, 1.75f, 1.5f, -90, 145)]],
        'T' => [Line(0, 0, 4, 0), Line(2, 0, 2, 6)],
        'U' => [[.. Line(0, 0, 0, 3.9f), .. Bow(2, 3.9f, 2, 2.1f, 180, 0), .. Line(4, 3.9f, 4, 0)]],
        'W' => [Line(0, 0, 1.4f, 6, 3, 1.2f, 4.6f, 6, 6, 0)],
        'Y' => [Line(0, 0, 2.1f, 3, 4.2f, 0), Line(2.1f, 3, 2.1f, 6)],
        '0' => [Bow(1.8f, 3, 1.8f, 3, 0, 360)],
        '2' => [[.. Bow(1.7f, 1.7f, 1.7f, 1.7f, -165, 30), .. Line(0, 6, 3.6f, 6)]],
        '3' => [[.. Bow(1.6f, 1.45f, 1.6f, 1.45f, -150, 90), .. Bow(1.6f, 4.45f, 1.8f, 1.55f, -90, 150)]],
        '5' => [Line(3.3f, 0, 0.4f, 0, 0.2f, 2.6f), Bow(1.6f, 4.15f, 1.85f, 1.85f, -140, 150)],
        '6' => [[.. Line(2.9f, 0, 0.35f, 3.4f), .. Bow(1.8f, 4.3f, 1.75f, 1.7f, -160, 200)]],
        '8' => [Bow(1.8f, 1.45f, 1.45f, 1.45f, 0, 360), Bow(1.8f, 4.45f, 1.8f, 1.55f, 0, 360)],
        '9' => [[.. Bow(1.8f, 1.7f, 1.75f, 1.7f, 20, 380), .. Line(3.45f, 2.3f, 0.9f, 6)]],
        '.' => [Line(0, 5.95f, 0.02f, 6)],
        _ => throw new ArgumentOutOfRangeException(nameof(letter), letter, "it is not drawn yet"),
    };

    private static Vector2[] Line(params ReadOnlySpan<float> numbers)
    {
        var points = new Vector2[numbers.Length / 2];
        for (var at = 0; at < points.Length; at++) points[at] = new(numbers[2 * at], numbers[2 * at + 1]);
        return points;
    }

    /// <summary>A piece of an oval, from one angle to another in degrees: nought is to the right, and 90 is below.</summary>
    private static Vector2[] Bow(float x, float y, float wide, float high, float from, float to) =>
        [.. Enumerable.Range(0, Steps + 1).Select(step =>
        {
            var (sine, cosine) = MathF.SinCos(float.DegreesToRadians(float.Lerp(from, to, step / (float)Steps)));
            return new Vector2(x + wide * cosine, y + high * sine);
        })];
}
