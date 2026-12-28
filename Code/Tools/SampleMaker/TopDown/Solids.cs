// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.TopDown;

/// <summary>How far a point is from the surface of a solid thing, and less than nought inside it. A step is a pixel: x goes right and y down in the
/// picture, as in the game, and z goes up from the ground.</summary>
internal delegate float Solid(Vector3 point);

/// <summary>Solid things put together from balls, blocks and rods.</summary>
internal static class Solids
{
    public static Solid Ball(Vector3 middle, float radius) => point => Vector3.Distance(point, middle) - radius;

    /// <summary>A ball that is pressed or drawn out: half as large as is said each way.</summary>
    public static Solid Egg(Vector3 middle, Vector3 half) => point =>
    {
        point -= middle;
        var near = (point / half).Length();
        return near * (near - 1) / MathF.Max((point / (half * half)).Length(), 1e-6f);
    };

    public static Solid Block(Vector3 middle, Vector3 half, float round) => point =>
    {
        var past = Vector3.Abs(point - middle) - half + new Vector3(round);
        return Vector3.Max(past, Vector3.Zero).Length() + MathF.Min(MathF.Max(past.X, MathF.Max(past.Y, past.Z)), 0) - round;
    };

    /// <summary>A rod with round ends, which may be thinner at its end than where it begins.</summary>
    public static Solid Rod(Vector3 from, Vector3 to, float radius, float endRadius) => point =>
    {
        var along = Math.Clamp(Vector3.Dot(point - from, to - from) / (to - from).LengthSquared(), 0, 1);
        return Vector3.Distance(point, Vector3.Lerp(from, to, along)) - (radius + (endRadius - radius) * along);
    };

    public static Solid Rod(Vector3 from, Vector3 to, float radius) => Rod(from, to, radius, radius);

    /// <summary>A round post on its foot, with round edges.</summary>
    public static Solid Post(Vector3 foot, float radius, float height, float round) => point =>
    {
        point -= foot + new Vector3(0, 0, height / 2);
        var past = new Vector2(MathF.Sqrt(point.X * point.X + point.Y * point.Y) - radius + round, MathF.Abs(point.Z) - height / 2 + round);
        return Vector2.Max(past, Vector2.Zero).Length() + MathF.Min(MathF.Max(past.X, past.Y), 0) - round;
    };

    /// <summary>A round post that lies along the x axis: a wheel's, or a pipe's.</summary>
    public static Solid Roll(Vector3 middle, float radius, float halfLength, float round)
    {
        var upright = Post(new(0, 0, -halfLength), radius, 2 * halfLength, round);
        return point => upright(new(point.Y - middle.Y, point.Z - middle.Z, point.X - middle.X));
    }

    /// <summary>A ring round an axis.</summary>
    public static Solid Ring(Vector3 middle, Vector3 axis, float radius, float thickness)
    {
        axis = Vector3.Normalize(axis);
        return point =>
        {
            point -= middle;
            var along = Vector3.Dot(point, axis);
            var out_ = (point - axis * along).Length() - radius;
            return MathF.Sqrt(out_ * out_ + along * along) - thickness;
        };
    }

    public static Solid Any(params Solid[] solids) => point =>
    {
        var nearest = float.MaxValue;
        foreach (var solid in solids) nearest = MathF.Min(nearest, solid(point));
        return nearest;
    };

    /// <summary>Two that flow into each other where they are nearer than so much.</summary>
    public static Solid Melted(float width, Solid one, Solid other) => point =>
    {
        var (first, second) = (one(point), other(point));
        var share = MathF.Max(width - MathF.Abs(first - second), 0) / width;
        return MathF.Min(first, second) - share * share * width / 4;
    };

    public static Solid Both(Solid one, Solid other) => point => MathF.Max(one(point), other(point));

    public static Solid Without(Solid solid, Solid hole) => point => MathF.Max(solid(point), -hole(point));

    public static Solid Above(float height) => point => height - point.Z;

    /// <summary>The same on both sides of the way it looks, which is along x.</summary>
    public static Solid OnBothSides(Solid solid) => point => solid(new(point.X, MathF.Abs(point.Y), point.Z));

    public static Solid Moved(Solid solid, Vector3 by) => point => solid(point - by);
    public static Solid Sized(Solid solid, float factor) => point => solid(point / factor) * factor;

    /// <summary>Turned upon the ground, clockwise as it is seen.</summary>
    public static Solid Turned(Solid solid, float angle)
    {
        var (sine, cosine) = MathF.SinCos(-angle);
        return point => solid(new(point.X * cosine - point.Y * sine, point.X * sine + point.Y * cosine, point.Z));
    }

    /// <summary>The same so many times round the middle.</summary>
    public static Solid Around(int times, Solid solid) => Any([.. Enumerable.Range(0, times).Select(at => Turned(solid, (at + 0.5f) * MathF.Tau / times))]);

    /// <summary>With bumps and hollows, so deep at most.</summary>
    public static Solid Rough(Solid solid, float depth, Func<Vector3, float> noise) => point =>
    {
        var distance = solid(point);
        // Far off it makes no difference.
        return distance > 4 * depth ? distance - depth : distance - depth * noise(point);
    };
}
