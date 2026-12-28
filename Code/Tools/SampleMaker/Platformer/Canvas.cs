// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;

namespace Fluxion.SampleMaker.Platformer;

/// <summary>The colour of each point, from nought to one, and how much it covers.</summary>
internal delegate Vector4 Paint(Vector2 point);

internal static class Paints
{
    /// <summary>Where the light of all the pictures comes from: the upper left, and a little from the front.</summary>
    private static readonly Vector3 Sun = Vector3.Normalize(new(-0.5f, -0.74f, 0.6f));

    public static Vector4 Color(uint color, float covers = 1) =>
        new(((color >> 16) & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, (color & 0xFF) / 255f, covers);

    public static Paint Plain(uint color, float covers = 1)
    {
        var plain = Color(color, covers);
        return _ => plain;
    }

    /// <summary>From one colour to another on the way from one point to the other.</summary>
    public static Paint Between(Vector2 from, uint one, Vector2 to, uint other, float coversFrom = 1, float coversTo = 1)
    {
        var (start, end, way) = (Color(one, coversFrom), Color(other, coversTo), to - from);
        return point => Vector4.Lerp(start, end, Smooth(Vector2.Dot(point - from, way) / way.LengthSquared()));
    }

    public static Paint Down(float top, uint one, float bottom, uint other) => Between(new(0, top), one, new(0, bottom), other);

    /// <summary>As if the figure were round to its edge: light where it looks to the sun, dark where it looks away.</summary>
    /// <param name="round">How far in from the edge it is flat.</param>
    public static Paint Lit(Figure figure, uint light, uint own, uint shade, float round)
    {
        var (bright, plain, dark) = (Color(light), Color(own), Color(shade));
        return point =>
        {
            var toEdge = 1 - Math.Clamp(-figure.Distance(point) / round, 0, 1);
            var slope = figure.Outwards(point) * toEdge;
            var facing = Vector3.Dot(new(slope, MathF.Sqrt(MathF.Max(1 - slope.LengthSquared(), 0))), Sun) - Sun.Z;
            return facing > 0 ? Vector4.Lerp(plain, bright, Smooth(facing / (1 - Sun.Z))) : Vector4.Lerp(plain, dark, Smooth(-facing / (0.75f + Sun.Z)));
        };
    }

    public static float Smooth(float share)
    {
        share = Math.Clamp(share, 0, 1);
        return share * share * (3 - 2 * share);
    }
}

/// <summary>A picture that is being painted: what is painted later is over what was before.</summary>
internal sealed class Canvas(int width, int height)
{
    private readonly Vector4[] _pixels = new Vector4[width * height];

    public int Width => width;
    public int Height => height;

    /// <summary>A part of it to paint in, whose point nought is somewhere in it. Nothing is painted past its edges.</summary>
    public Cell In(int left, int top, int across, int down, float x, float y) => new(this, left, top, left + across, top + down, Matrix3x2.CreateTranslation(left + x, top + y));

    public Cell Whole => In(0, 0, width, height, 0, 0);

    internal void Lay(int x, int y, Vector4 color)
    {
        ref var under = ref _pixels[y * width + x];
        under = new Vector4(color.X, color.Y, color.Z, 1) * color.W + under * (1 - color.W);
    }

    public byte[] ToPng()
    {
        const int Channels = 4;
        var bytes = new byte[_pixels.Length * Channels];
        for (var at = 0; at < _pixels.Length; at++)
        {
            var pixel = _pixels[at].W > 0 ? _pixels[at] : Beside(at);
            for (var channel = 0; channel < 3 && pixel.W > 0; channel++) bytes[at * Channels + channel] = ByteOf(pixel[channel] / pixel.W);
            bytes[at * Channels + 3] = ByteOf(_pixels[at].W);
        }
        return Fluxion.Image.Image.EncodePng(bytes, width, height, new PngOptions { KeepAlpha = true, Level = 9 });
    }

    /// <summary>What nothing is painted on has the colour of what is beside it, unseen: no dark edge is seen then where the picture is drawn smaller.</summary>
    private Vector4 Beside(int at)
    {
        var sum = Vector4.Zero;
        for (var y = Math.Max(at / width - 1, 0); y <= Math.Min(at / width + 1, height - 1); y++)
            for (var x = Math.Max(at % width - 1, 0); x <= Math.Min(at % width + 1, width - 1); x++) sum += _pixels[y * width + x];
        return sum;
    }

    private static byte ByteOf(float share) => (byte)MathF.Round(Math.Clamp(share, 0, 1) * 255);
}

/// <summary>A part of a <see cref="Canvas"/>, in which points are counted from a place, a size and a turn of its own.</summary>
internal sealed class Cell(Canvas canvas, int left, int top, int right, int bottom, Matrix3x2 place)
{
    private readonly float _size = MathF.Sqrt(MathF.Abs(place.GetDeterminant()));

    public Cell Moved(float x, float y) => new(canvas, left, top, right, bottom, Matrix3x2.CreateTranslation(x, y) * place);
    public Cell Sized(float across, float down) => new(canvas, left, top, right, bottom, Matrix3x2.CreateScale(across, down) * place);
    public Cell Sized(float size) => Sized(size, size);
    /// <summary>Turned by a share of a whole turn, clockwise.</summary>
    public Cell Turned(float share) => new(canvas, left, top, right, bottom, Matrix3x2.CreateRotation(share * MathF.Tau) * place);

    /// <param name="softness">Over how wide an edge it fades: a pixel at the least.</param>
    public Cell Fill(Figure figure, Paint paint, float softness = 0)
    {
        Matrix3x2.Invert(place, out var back);
        var fades = MathF.Max(softness * _size, 1);
        var room = new Vector2(softness / 2 + 1 / _size);
        var (least, most) = (figure.Least - room, figure.Most + room);
        var corners = ((Vector2[])[least, most, new(least.X, most.Y), new(most.X, least.Y)]).Select(corner => Vector2.Transform(corner, place)).ToArray();
        var (from, to) = (corners.Aggregate(Vector2.Min), corners.Aggregate(Vector2.Max));
        var (first, last) = (Math.Clamp((int)from.X, left, right), Math.Clamp((int)to.X + 1, left, right));
        Parallel.For(Math.Clamp((int)from.Y, top, bottom), Math.Clamp((int)to.Y + 1, top, bottom), y =>
        {
            for (var x = first; x < last; x++)
            {
                var point = Vector2.Transform(new(x + 0.5f, y + 0.5f), back);
                var covers = Math.Clamp(0.5f - figure.Distance(point) * _size / fades, 0, 1);
                if (covers <= 0) continue;
                var color = paint(point);
                color.W *= covers;
                canvas.Lay(x, y, color);
            }
        });
        return this;
    }

    public Cell Fill(Figure figure, uint color, float covers = 1, float softness = 0) => Fill(figure, Paints.Plain(color, covers), softness);

    /// <summary>A round thing, with a dark line around it where one is asked for.</summary>
    public Cell Lit(Figure figure, uint light, uint own, uint shade, float round, float line = 0, uint lineColor = Ink)
    {
        if (line > 0) Fill(figure.Grown(line), lineColor);
        return Fill(figure, Paints.Lit(figure, light, own, shade, round));
    }

    /// <summary>What the lines around the figures of the game are drawn in: a dark plum, warmer than black.</summary>
    public const uint Ink = 0x43263F;
}
