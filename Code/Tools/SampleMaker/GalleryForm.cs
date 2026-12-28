// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker;

/// <summary>What the materials of the gallery are shown on: a ball a metre across with a groove round it, so that a
/// material is seen on a round surface, on narrow edges and in a shade, and a foot with a material of its own. As a
/// <c>.glb</c> file.</summary>
internal static class GalleryForm
{
    private const float Radius = 0.5f, FootHeight = 0.1f, NeckRadius = 0.15f;
    /// <summary>The groove: how far from the south pole its middle is, how wide and how deep it is, and how wide its edges are.</summary>
    private const float GrooveAt = 62 * MathF.PI / 180, GrooveHalf = 2.6f * MathF.PI / 180, GrooveDepth = 0.035f, GrooveEdge = 0.9f * MathF.PI / 180;
    private const int Around = 80, BallSteps = 44, GrooveSteps = 6;
    /// <summary>How often a picture goes round the ball: whole, so that it has no seam. One is then about a metre.</summary>
    private const float PicturesAround = 3;

    public static byte[] Make() => ModelFile.Write("Form", [Turned("Form", Ball()), Turned("Foot", Foot())]);

    /// <summary>The ball's outline from its neck to its north pole: how far from the axis, and how high.</summary>
    private static List<Vector2> Ball()
    {
        var from = MathF.Asin(NeckRadius / Radius);
        var (low, high) = (GrooveAt - GrooveHalf - GrooveEdge, GrooveAt + GrooveHalf + GrooveEdge);
        var angles = new List<float>();
        void Go(float start, float end, int steps)
        {
            for (var step = 0; step < steps; step++) angles.Add(float.Lerp(start, end, (float)step / steps));
        }
        var below = (int)MathF.Round(BallSteps * (low - from) / (MathF.PI - from));
        Go(from, low, below);
        Go(low, high, GrooveSteps * 2);
        Go(high, MathF.PI, BallSteps - below);
        angles.Add(MathF.PI);
        return [.. angles.Select(angle =>
        {
            var away = MathF.Abs(angle - GrooveAt) - GrooveHalf;
            var inside = 1 - Math.Clamp(away / GrooveEdge, 0, 1);
            var radius = Radius - GrooveDepth * inside * inside * (3 - 2 * inside);
            return new Vector2(radius * MathF.Sin(angle), Middle - radius * MathF.Cos(angle));
        })];
    }

    private static float Middle => FootHeight + MathF.Sqrt(Radius * Radius - NeckRadius * NeckRadius);

    /// <summary>The foot's outline: a flat disc with a round edge, hollowed up to the neck.</summary>
    private static List<Vector2> Foot()
    {
        const float wide = 0.3f, edge = 0.018f;
        List<Vector2> outline = [new(0, 0), new(wide - edge, 0)];
        for (var step = 1; step <= 12; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * step / 12);
            outline.Add(new(wide - edge + edge * sine, edge - edge * cosine));
        }
        for (var step = 1; step <= 10; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * step / 10);
            outline.Add(new(NeckRadius + (wide - edge - NeckRadius) * (1 - sine), 2 * edge + (FootHeight + 0.01f - 2 * edge) * (1 - cosine)));
        }
        return outline;
    }

    /// <summary>An outline turned round the y axis.</summary>
    private static ModelPart Turned(string name, List<Vector2> outline)
    {
        var part = new ModelPart(name);
        var along = 0f;
        for (var at = 0; at < outline.Count; at++)
        {
            if (at > 0) along += Vector2.Distance(outline[at - 1], outline[at]);
            var way = Vector2.Normalize(outline[Math.Min(at + 1, outline.Count - 1)] - outline[Math.Max(at - 1, 0)]);
            for (var step = 0; step <= Around; step++)
            {
                var (sine, cosine) = MathF.SinCos(MathF.Tau * step / Around);
                part.Places.Add(new(outline[at].X * sine, outline[at].Y, outline[at].X * cosine));
                part.Normals.Add(Vector3.Normalize(new(way.Y * sine, -way.X, way.Y * cosine)));
                part.Pictures.Add(new(PicturesAround * step / Around, -along * PicturesAround / (MathF.Tau * Radius)));
            }
        }
        for (var at = 0; at + 1 < outline.Count; at++)
        {
            for (var step = 0; step < Around; step++)
            {
                var here = at * (Around + 1) + step;
                var above = here + Around + 1;
                if (outline[at].X > 0) part.Corners.AddRange([here, here + 1, above + 1]);
                if (outline[at + 1].X > 1e-5f) part.Corners.AddRange([here, above + 1, above]);
            }
        }
        return part;
    }
}
