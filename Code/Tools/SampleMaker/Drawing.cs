// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>A shape says of each point whether it is inside. The middle of a drawing is (0, 0), and y goes down.</summary>
internal delegate bool Shape(Vector2 point);

/// <summary>Shapes put together from circles, boxes and leaves.</summary>
internal static class Shapes
{
    public static Shape Circle(float x, float y, float radius) => point => Vector2.DistanceSquared(point, new(x, y)) <= radius * radius;

    public static Shape Oval(float x, float y, float width, float height) => point => ((point - new Vector2(x, y)) / new Vector2(width, height)).LengthSquared() <= 1;

    /// <summary>A box around the middle with round corners.</summary>
    public static Shape Box(float halfWidth, float halfHeight, float round) => point =>
        Vector2.Max(Vector2.Abs(point) - new Vector2(halfWidth - round, halfHeight - round), Vector2.Zero).LengthSquared() <= round * round;

    /// <summary>A line with round ends.</summary>
    public static Shape Line(Vector2 from, Vector2 to, float thickness) => point =>
    {
        var along = Math.Clamp(Vector2.Dot(point - from, to - from) / (to - from).LengthSquared(), 0, 1);
        return Vector2.DistanceSquared(point, from + (to - from) * along) <= thickness * thickness / 4;
    };

    /// <summary>Inside all of these corners, which go around once.</summary>
    public static Shape Corners(params Vector2[] corners) => point =>
    {
        var isInside = false;
        for (int at = 0, before = corners.Length - 1; at < corners.Length; before = at++)
        {
            var (one, other) = (corners[at], corners[before]);
            if (one.Y > point.Y != other.Y > point.Y && point.X < (other.X - one.X) * (point.Y - one.Y) / (other.Y - one.Y) + one.X) isInside = !isInside;
        }
        return isInside;
    };

    public static Shape Star(int points, float outer, float inner) => Corners([.. Enumerable.Range(0, points * 2).Select(at => At(at / (points * 2f), at % 2 == 0 ? outer : inner))]);

    /// <summary>The same shape so many times around the middle.</summary>
    public static Shape Around(int times, Shape shape) => point => Enumerable.Range(0, times).Any(at => shape(Turned(point, at / (float)times)));

    public static Shape Any(params Shape[] shapes) => point => shapes.Any(shape => shape(point));
    public static Shape Both(Shape one, Shape other) => point => one(point) && other(point);
    public static Shape Without(Shape shape, Shape hole) => point => shape(point) && !hole(point);
    public static Shape Moved(Shape shape, float x, float y) => point => shape(point - new Vector2(x, y));
    public static Shape Turning(Shape shape, float share) => point => shape(Turned(point, share));

    public static Shape Sized(Shape shape, float size) => point => shape(point / size);

    /// <summary>A point of a circle: a share of the way around it, from its top.</summary>
    public static Vector2 At(float share, float radius) => new(MathF.Sin(share * MathF.Tau) * radius, -MathF.Cos(share * MathF.Tau) * radius);

    private static Vector2 Turned(Vector2 point, float share)
    {
        var (sine, cosine) = MathF.SinCos(share * MathF.Tau);
        return new(point.X * cosine - point.Y * sine, point.X * sine + point.Y * cosine);
    }
}

/// <summary>Shapes over each other, each of one colour, drawn with soft edges.</summary>
internal sealed class Drawing(int width, int height)
{
    private const int Samples = 4, Channels = 4;
    private readonly List<(Shape Shape, Vector3 Color)> _layers = [];
    private Shape _cut = _ => true;

    public Drawing Add(uint color, Shape shape)
    {
        _layers.Add((shape, new((color >> 16) & 0xFF, (color >> 8) & 0xFF, color & 0xFF)));
        return this;
    }

    /// <summary>Puts all of another drawing over this one, made smaller, turned by a share of a turn, and moved.</summary>
    public Drawing Add(Drawing other, float size, float share, float x, float y)
    {
        foreach (var (shape, color) in other._layers) _layers.Add((Moved(Turning(Sized(Both(other._cut, shape), size), share), x, y), color));
        return this;
    }

    /// <summary>What is outside of this shape is left out, whatever is drawn there.</summary>
    public Drawing Within(Shape shape)
    {
        _cut = shape;
        return this;
    }

    /// <summary>Draws it into a picture of four bytes a pixel, its upper left corner at a pixel of that.</summary>
    public void Into(byte[] pixels, int across, int left, int top) => Parallel.For(0, height, y =>
    {
        for (var x = 0; x < width; x++)
        {
            var (sum, covered) = (Vector3.Zero, 0);
            for (var sample = 0; sample < Samples * Samples; sample++)
            {
                var point = new Vector2(x + (sample % Samples + 0.5f) / Samples - width / 2f, y + (sample / Samples + 0.5f) / Samples - height / 2f);
                if (!_cut(point) || _layers.FindLast(layer => layer.Shape(point)) is not { Shape: not null } layer) continue;
                sum += layer.Color;
                covered++;
            }
            if (covered == 0) continue;
            var color = sum / covered;
            var at = ((top + y) * across + left + x) * Channels;
            for (var channel = 0; channel < 3; channel++) pixels[at + channel] = (byte)MathF.Round(color[channel]);
            pixels[at + 3] = (byte)(covered * 255 / (Samples * Samples));
        }
    });
}
