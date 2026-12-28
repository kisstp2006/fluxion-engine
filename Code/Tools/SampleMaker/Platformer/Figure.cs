// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Platformer;

/// <summary>A shape that says of each point how far it is from its edge, less than nought inside. By that it can be drawn with soft edges, made
/// larger, melted into another, and lit as if it were round. Y goes down.</summary>
internal sealed class Figure(Func<Vector2, float> distance, Vector2 least, Vector2 most)
{
    private const float Step = 0.5f;

    /// <summary>The corners of the box it is in.</summary>
    public Vector2 Least => least;
    public Vector2 Most => most;

    public float Distance(Vector2 point) => distance(point);

    /// <summary>The way out of it by the shortest way, one long.</summary>
    public Vector2 Outwards(Vector2 point)
    {
        var slope = new Vector2(distance(point + new Vector2(Step, 0)) - distance(point - new Vector2(Step, 0)),
            distance(point + new Vector2(0, Step)) - distance(point - new Vector2(0, Step)));
        return slope.LengthSquared() > 1e-8f ? Vector2.Normalize(slope) : Vector2.Zero;
    }

    public static Figure Ball(float x, float y, float radius) => Egg(x, y, radius, radius);

    public static Figure Egg(float x, float y, float halfWidth, float halfHeight)
    {
        var (middle, half) = (new Vector2(x, y), new Vector2(halfWidth, halfHeight));
        return new(point =>
        {
            if (halfWidth == halfHeight) return Vector2.Distance(point, middle) - halfWidth;
            var near = ((point - middle) / half).Length();
            var steep = ((point - middle) / (half * half)).Length();
            return steep < 1e-6f ? -MathF.Min(halfWidth, halfHeight) : near * (near - 1) / steep;
        }, middle - half, middle + half);
    }

    public static Figure Box(float x, float y, float halfWidth, float halfHeight, float round)
    {
        var (middle, half) = (new Vector2(x, y), new Vector2(halfWidth, halfHeight));
        return new(point =>
        {
            var past = Vector2.Abs(point - middle) - half + new Vector2(round);
            return Vector2.Max(past, Vector2.Zero).Length() + MathF.Min(MathF.Max(past.X, past.Y), 0) - round;
        }, middle - half, middle + half);
    }

    public static Figure Line(Vector2 from, Vector2 to, float thickness) => Horn(from, to, thickness / 2, thickness / 2);

    /// <summary>A line with round ends that is as thick at each end as is said, as a radius.</summary>
    public static Figure Horn(Vector2 from, Vector2 to, float radiusFrom, float radiusTo)
    {
        var (way, most) = (to - from, new Vector2(MathF.Max(radiusFrom, radiusTo)));
        return new(point =>
        {
            var along = Math.Clamp(Vector2.Dot(point - from, way) / way.LengthSquared(), 0, 1);
            return Vector2.Distance(point, from + way * along) - float.Lerp(radiusFrom, radiusTo, along);
        }, Vector2.Min(from, to) - most, Vector2.Max(from, to) + most);
    }

    /// <summary>A bent <see cref="Horn"/>: it sets out towards <paramref name="bend"/>.</summary>
    public static Figure Curl(Vector2 from, Vector2 bend, Vector2 to, float radiusFrom, float radiusTo)
    {
        const int Pieces = 10;
        Vector2 At(float along) => Vector2.Lerp(Vector2.Lerp(from, bend, along), Vector2.Lerp(bend, to, along), along);
        return Any([.. Enumerable.Range(0, Pieces).Select(piece => (Start: piece / (float)Pieces, End: (piece + 1) / (float)Pieces)).Select(piece =>
            Horn(At(piece.Start), At(piece.End), float.Lerp(radiusFrom, radiusTo, piece.Start), float.Lerp(radiusFrom, radiusTo, piece.End)))]);
    }

    /// <summary>Between these corners, which go around once, themselves rounded off.</summary>
    public static Figure Corners(float round, params Vector2[] corners)
    {
        var (least, most) = (corners.Aggregate(Vector2.Min), corners.Aggregate(Vector2.Max));
        return new Figure(point =>
        {
            var (nearest, isInside) = (float.MaxValue, false);
            for (int at = 0, before = corners.Length - 1; at < corners.Length; before = at++)
            {
                var (one, other) = (corners[at], corners[before]);
                var along = Math.Clamp(Vector2.Dot(point - one, other - one) / (other - one).LengthSquared(), 0, 1);
                nearest = MathF.Min(nearest, Vector2.DistanceSquared(point, Vector2.Lerp(one, other, along)));
                if (one.Y > point.Y != other.Y > point.Y && point.X < (other.X - one.X) * (point.Y - one.Y) / (other.Y - one.Y) + one.X) isInside = !isInside;
            }
            return isInside ? -MathF.Sqrt(nearest) : MathF.Sqrt(nearest);
        }, least, most).Grown(round);
    }

    /// <summary>A leaf from its stalk to its tip.</summary>
    public static Figure Leaf(Vector2 from, Vector2 to, float width)
    {
        // Where two large circles are over each other.
        var (middle, way) = ((from + to) / 2, to - from);
        var (half, side) = (way.Length() / 2, Vector2.Normalize(new Vector2(-way.Y, way.X)));
        var radius = (half * half + width * width / 4) / width;
        var (one, other) = (middle + side * (radius - width / 2), middle - side * (radius - width / 2));
        var most = new Vector2(half + width);
        return new(point => MathF.Max(Vector2.Distance(point, one), Vector2.Distance(point, other)) - radius, middle - most, middle + most);
    }

    /// <summary>All that is below a line that goes up and down, between two places across and down to a depth.</summary>
    public static Figure Under(Func<float, float> line, float left, float right, float bottom, float highest) => new(point =>
    {
        var steepness = (line(point.X + 1) - line(point.X - 1)) / 2;
        return (line(point.X) - point.Y) / MathF.Sqrt(1 + steepness * steepness);
    }, new(left, highest), new(right, bottom));

    /// <summary>All of a drawing's cell.</summary>
    public static Figure Everything(float halfWidth, float halfHeight) => new(_ => float.MinValue, new(-halfWidth, -halfHeight), new(halfWidth, halfHeight));

    public static Figure Any(params Figure[] figures) => new(point =>
    {
        var nearest = float.MaxValue;
        foreach (var figure in figures) nearest = MathF.Min(nearest, figure.Distance(point));
        return nearest;
    }, figures.Select(figure => figure.Least).Aggregate(Vector2.Min), figures.Select(figure => figure.Most).Aggregate(Vector2.Max));

    /// <summary>Both in one, with the corner between them filled as by a drop of water.</summary>
    public Figure Melted(Figure other, float softness) => new(point =>
    {
        var (one, two) = (Distance(point), other.Distance(point));
        var mix = MathF.Max(softness - MathF.Abs(one - two), 0) / softness;
        return MathF.Min(one, two) - mix * mix * softness / 4;
    }, Vector2.Min(Least, other.Least) - new Vector2(softness / 4), Vector2.Max(Most, other.Most) + new Vector2(softness / 4));

    public Figure Within(Figure other) => new(point => MathF.Max(Distance(point), other.Distance(point)), Vector2.Max(Least, other.Least), Vector2.Min(Most, other.Most));
    public Figure Without(Figure other) => new(point => MathF.Max(Distance(point), -other.Distance(point)), Least, Most);
    public Figure Grown(float by) => by == 0 ? this : new(point => Distance(point) - by, Least - new Vector2(by), Most + new Vector2(by));
    public Figure Moved(float x, float y) => new(point => Distance(point - new Vector2(x, y)), Least + new Vector2(x, y), Most + new Vector2(x, y));
    /// <summary>Only what is above a height.</summary>
    public Figure Above(float height) => new(point => MathF.Max(Distance(point), point.Y - height), Least, Most with { Y = MathF.Min(Most.Y, height) });
}
