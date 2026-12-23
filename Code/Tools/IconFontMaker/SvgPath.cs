// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.IconFontMaker;

/// <summary>Lines, curves and arcs put one after the other, as an SVG path says them, kept as lines and curves of the
/// second degree.</summary>
internal sealed class SvgPath
{
    /// <summary>The most a curve turns in one part: a circle is then right to a thousandth of its radius.</summary>
    private const float MostTurn = MathF.PI / 6;
    /// <summary>How far, in the drawing's units, a part may be from the curve it stands for.</summary>
    private const float Tolerance = 0.01f;
    private readonly List<Contour> _contours = [];
    private List<Piece> _pieces = [];
    private Vector2 _start, _at;

    internal IReadOnlyList<Contour> Contours
    {
        get
        {
            End(closed: false);
            return _contours;
        }
    }

    internal void Move(Vector2 to)
    {
        End(closed: false);
        _start = _at = to;
    }

    internal void Line(Vector2 to) => _pieces.Add(new(_at, (_at + to) / 2, _at = to, Straight: true));

    internal void Close()
    {
        if (Vector2.Distance(_at, _start) > Tolerance / 10) Line(_start);
        End(closed: true);
        _at = _start;
    }

    private void End(bool closed)
    {
        if (_pieces.Count > 0) _contours.Add(new(_pieces, closed));
        _pieces = [];
    }

    internal void Curve(Vector2 b, Vector2 c, Vector2 d)
    {
        var a = _at;
        var off = MathF.Sqrt(3) / 36 * (d - 3 * c + 3 * b - a).Length();
        float turned = 0;
        const int looks = 16;
        var before = Way(0);
        for (var look = 1; look <= looks; look++)
        {
            var way = Way((float)look / looks);
            turned += MathF.Acos(Math.Clamp(Vector2.Dot(before, way), -1, 1));
            before = way;
        }
        var parts = Math.Max(1, (int)MathF.Ceiling(Math.Max(MathF.Cbrt(off / Tolerance), turned / MostTurn)));
        for (var part = 0; part < parts; part++)
        {
            var (first, last) = ((float)part / parts, (float)(part + 1) / parts);
            var (from, to) = (_at, part + 1 == parts ? d : Place(last));
            _pieces.Add(new(from, Meet(from, Way(first), to, Way(last)), _at = to));
        }

        Vector2 Place(float t) => Vector2.Lerp(Vector2.Lerp(Vector2.Lerp(a, b, t), Vector2.Lerp(b, c, t), t), Vector2.Lerp(Vector2.Lerp(b, c, t), Vector2.Lerp(c, d, t), t), t);
        Vector2 Way(float t)
        {
            var way = Vector2.Lerp(Vector2.Lerp(b - a, c - b, t), Vector2.Lerp(c - b, d - c, t), t);
            // At an end whose control lies on it, the curve goes toward the next one.
            if (way.Length() < Tolerance / 10) way = t < 0.5f ? (c - a).Length() > Tolerance / 10 ? c - a : d - a : (d - b).Length() > Tolerance / 10 ? d - b : d - a;
            return way.Length() > 0 ? Vector2.Normalize(way) : Vector2.UnitX;
        }
    }

    /// <summary>Where the lines along a curve's ends meet; half way when they do not meet between them.</summary>
    private static Vector2 Meet(Vector2 from, Vector2 leaving, Vector2 to, Vector2 arriving)
    {
        var across = Outline.Cross(leaving, arriving);
        if (MathF.Abs(across) > 1e-3f)
        {
            var (ahead, behind) = (Outline.Cross(to - from, arriving) / across, Outline.Cross(to - from, leaving) / across);
            if (ahead > 0 && behind < 0 && ahead < 4 * Vector2.Distance(from, to)) return from + ahead * leaving;
        }
        return (from + to) / 2;
    }

    internal void Arc(Vector2 radii, float degrees, bool large, bool sweep, Vector2 to)
    {
        var from = _at;
        radii = Vector2.Abs(radii);
        if (from == to) return;
        if (radii.X == 0 || radii.Y == 0)
        {
            Line(to);
            return;
        }
        // In a space where the ellipse is a circle of one round its middle.
        var turn = Matrix3x2.CreateRotation(degrees * MathF.PI / 180);
        var shape = Matrix3x2.CreateScale(radii) * turn;
        Matrix3x2.Invert(shape, out var back);
        var (a, b) = (Vector2.Transform(from, back), Vector2.Transform(to, back));
        var half = (b - a) / 2;
        var reach = half.Length();
        if (reach > 1)
        {
            // Too small to reach: as large as it has to be.
            shape = Matrix3x2.CreateScale(reach) * shape;
            (a, b, half, reach) = (a / reach, b / reach, half / reach, 1);
        }
        var up = MathF.Sqrt(Math.Max(0, 1 - reach * reach)) / reach;
        var middle = (a + b) / 2 + up * (large == sweep ? new Vector2(half.Y, -half.X) : new Vector2(-half.Y, half.X));
        var spoke = a - middle;
        var angle = MathF.Atan2(Outline.Cross(spoke, b - middle), Vector2.Dot(spoke, b - middle));
        if (sweep && angle < 0) angle += MathF.Tau;
        else if (!sweep && angle > 0) angle -= MathF.Tau;
        var parts = (int)MathF.Ceiling(MathF.Abs(angle) / MostTurn - 0.01f);
        var step = Matrix3x2.CreateRotation(angle / parts);
        for (var part = 1; part <= parts; part++)
        {
            var next = Vector2.Transform(spoke, step);
            _pieces.Add(new(_at, Vector2.Transform(middle + Outline.Meeting(spoke, next), shape), _at = part == parts ? to : Vector2.Transform(middle + next, shape)));
            spoke = next;
        }
    }

    internal void Read(string data)
    {
        var reader = new Reader(data);
        var (command, mirror, before) = ('M', Vector2.Zero, ' ');
        while (reader.More)
        {
            if (reader.Command is { } said) command = said;
            var relative = char.IsLower(command);
            var from = relative ? _at : Vector2.Zero;
            Vector2 Place() => from + new Vector2(reader.Number(), reader.Number());
            var kind = char.ToUpperInvariant(command);
            switch (kind)
            {
                case 'M':
                    Move(Place());
                    // What follows a move without a word of its own is a line.
                    command = relative ? 'l' : 'L';
                    break;
                case 'L': Line(Place()); break;
                case 'H': Line(new(from.X + reader.Number(), _at.Y)); break;
                case 'V': Line(new(_at.X, from.Y + reader.Number())); break;
                case 'Z': Close(); break;
                case 'C' or 'S':
                    var first = kind == 'C' ? Place() : before is 'C' or 'S' ? 2 * _at - mirror : _at;
                    mirror = Place();
                    Curve(first, mirror, Place());
                    break;
                case 'A':
                    var (radii, degrees) = (new Vector2(reader.Number(), reader.Number()), reader.Number());
                    var (large, sweep) = (reader.Flag(), reader.Flag());
                    Arc(radii, degrees, large, sweep, Place());
                    break;
                default: throw new FormatException($"'{command}' in the path {data} is not read");
            }
            before = kind;
        }
    }

    /// <summary>A path's words: commands, numbers with nothing between them where that is clear, and an arc's flags.</summary>
    private struct Reader(string data)
    {
        private int _next;

        internal bool More
        {
            get
            {
                while (_next < data.Length && (char.IsWhiteSpace(data[_next]) || data[_next] == ',')) _next++;
                return _next < data.Length;
            }
        }

        internal char? Command => More && char.IsLetter(data[_next]) ? data[_next++] : null;
        internal bool Flag() => More && data[_next++] == '1';

        internal float Number()
        {
            if (!More) throw new FormatException($"the path {data} ends too soon");
            var start = _next;
            var point = false;
            if (data[_next] is '-' or '+') _next++;
            for (; _next < data.Length; _next++)
            {
                var letter = data[_next];
                if (letter == '.' && !point) point = true;
                else if (letter is 'e' or 'E' && _next + 1 < data.Length) _next++;
                else if (!char.IsAsciiDigit(letter)) break;
            }
            return float.Parse(data.AsSpan(start, _next - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
