// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.IconFontMaker;

/// <summary>A part of an outline: a line, or a curve of the second degree, which is what a TrueType font draws with.</summary>
internal readonly record struct Piece(Vector2 From, Vector2 Control, Vector2 To, bool Straight = false)
{
    private const float Nothing = 1e-4f;

    internal bool IsDot => Vector2.Distance(From, To) < Nothing && Vector2.Distance(From, Control) < Nothing;
    internal Piece Reversed => new(To, Control, From, Straight);
    internal Vector2 StartWay => Way(From, Control);
    internal Vector2 EndWay => Way(Control, To);

    private Vector2 Way(Vector2 from, Vector2 to) => Vector2.Normalize(Straight || Vector2.Distance(from, to) < Nothing ? To - From : to - from);

    internal Piece Moved(in Matrix3x2 by) => new(Vector2.Transform(From, by), Vector2.Transform(Control, by), Vector2.Transform(To, by), Straight);
}

/// <summary>A run of parts, each from where the last ended.</summary>
internal sealed record Contour(IReadOnlyList<Piece> Pieces, bool Closed)
{
    /// <summary>Twice the area inside, below zero when it goes round clockwise with y up.</summary>
    private float Turn => Corners().Zip(Corners().Skip(1).Append(Pieces[0].From), Outline.Cross).Sum();

    private IEnumerable<Vector2> Corners() => Pieces.SelectMany(piece => piece.Straight ? [piece.From] : (Vector2[])[piece.From, Outline.Middle(piece)]);

    /// <summary>The same outline, clockwise or not.</summary>
    internal Contour Going(bool clockwise) => Turn < 0 == clockwise ? this : new([.. Pieces.Reverse().Select(piece => piece.Reversed)], Closed);

    internal bool Holds(Vector2 place)
    {
        var inside = false;
        var from = Pieces[^1].To;
        foreach (var to in Corners())
        {
            if (from.Y > place.Y != to.Y > place.Y && place.X < (to.X - from.X) * (place.Y - from.Y) / (to.Y - from.Y) + from.X) inside = !inside;
            from = to;
        }
        return inside;
    }
}

/// <summary>The outline of what a pen with a round tip draws. Every one goes round clockwise with y up, and its holes the
/// other way, so that outlines over each other add up and none takes from another.</summary>
internal sealed class Outline
{
    /// <summary>Two parts that go on this alike have no corner between them.</summary>
    private const float SameWay = 0.9999f;
    private const float HalfTurn = MathF.PI;
    /// <summary>The most one curve turns: it is then within a hundredth of the pen of the circle it stands for.</summary>
    private const float MostTurn = MathF.PI / 4;
    private readonly List<Piece> _pieces = [];
    private readonly float _pen;
    private Vector2 _at;

    private Outline(Vector2 start, float pen) => (_at, _pen) = (start, pen);

    internal static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    internal static Vector2 Middle(in Piece piece) => (piece.From + 2 * piece.Control + piece.To) / 4;
    /// <summary>From an arc's middle to where the lines along its ends meet, given the ways to its ends.</summary>
    internal static Vector2 Meeting(Vector2 a, Vector2 b) => (a + b) / (1 + Vector2.Dot(a, b) / a.LengthSquared());

    internal static IEnumerable<Contour> Of(Contour line, float width)
    {
        var pen = width / 2;
        Piece[] parts = [.. line.Pieces.Where(piece => !piece.IsDot)];
        if (parts.Length == 0)
        {
            var dot = new Outline(line.Pieces[0].From + new Vector2(pen, 0), pen);
            dot.Round(line.Pieces[0].From, new(pen, 0), -2 * HalfTurn);
            return [dot.Closed()];
        }
        Piece[] back = [.. parts.Reverse().Select(piece => piece.Reversed)];
        if (line.Closed) return [Side(parts), Side(back)];
        var outline = Begin(parts);
        outline.Along(parts, closed: false);
        outline.Round(parts[^1].To, outline.Left(parts[^1].EndWay), -HalfTurn);
        outline.Along(back, closed: false);
        outline.Round(back[^1].To, outline.Left(back[^1].EndWay), -HalfTurn);
        return [outline.Closed()];

        Outline Begin(Piece[] pieces) => new(pieces[0].From + pen * new Vector2(-pieces[0].StartWay.Y, pieces[0].StartWay.X), pen);
        Contour Side(Piece[] pieces)
        {
            var side = Begin(pieces);
            side.Along(pieces, closed: true);
            return side.Closed();
        }
    }

    private Contour Closed()
    {
        To(_pieces[0].From);
        return new(_pieces, true);
    }

    private Vector2 Left(Vector2 way) => _pen * new Vector2(-way.Y, way.X);

    private void To(Vector2 place)
    {
        if (place != _at) _pieces.Add(new(_at, (_at + place) / 2, _at = place, Straight: true));
    }

    /// <summary>The left side of a line, corners and all.</summary>
    private void Along(Piece[] pieces, bool closed)
    {
        for (var index = 0; index < pieces.Length; index++)
        {
            var piece = pieces[index];
            var (start, end) = (piece.StartWay, piece.EndWay);
            if (index > 0) Turn(piece.From, pieces[index - 1].EndWay, start);
            To(piece.From + Left(start));
            if (piece.Straight) To(piece.To + Left(end));
            else _pieces.Add(new(_at, piece.Control + Meeting(Left(start), Left(end)), _at = piece.To + Left(end)));
        }
        if (closed) Turn(pieces[0].From, pieces[^1].EndWay, pieces[0].StartWay);
    }

    private void Turn(Vector2 corner, Vector2 before, Vector2 after)
    {
        var alike = Vector2.Dot(before, after);
        if (alike > SameWay) return;
        // Inside the corner it goes by way of the corner itself, which keeps what the two parts share inked.
        if (Cross(before, after) > 0) To(corner);
        else Round(corner, Left(before), -MathF.Acos(Math.Max(alike, -1)));
    }

    private void Round(Vector2 middle, Vector2 from, float angle)
    {
        var steps = (int)MathF.Ceiling(MathF.Abs(angle) / MostTurn - 0.01f);
        var turn = Matrix3x2.CreateRotation(angle / steps);
        for (var step = 0; step < steps; step++)
        {
            var to = Vector2.Transform(from, turn);
            _pieces.Add(new(_at, middle + Meeting(from, to), _at = middle + to));
            from = to;
        }
    }
}
