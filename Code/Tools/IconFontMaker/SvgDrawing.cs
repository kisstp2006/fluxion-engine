// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fluxion.IconFontMaker;

/// <summary>Reads a drawing of lines and filled shapes in one colour, and gives the outlines of all it inks.</summary>
internal static partial class SvgDrawing
{
    private const string None = "none";

    /// <summary>What an element draws with, unless it says otherwise what the one around it does.</summary>
    private readonly record struct Ink(bool Fills, bool Strokes, float Width, Matrix3x2 Place)
    {
        internal Ink Of(XElement element) => new(
            element.Attribute("fill") is { } fill ? fill.Value != None : Fills,
            element.Attribute("stroke") is { } stroke ? stroke.Value != None : Strokes,
            Number(element, "stroke-width", Width),
            element.Attribute("transform") is { } transform ? Transform(transform.Value) * Place : Place);
    }

    /// <summary>The outlines, in the drawing's own places, all going the same way round, with holes the other way.</summary>
    /// <param name="side">How wide and high the drawing is without its margin.</param>
    /// <param name="margin">What is left out around it, in its own units.</param>
    /// <param name="pen">How many times as wide its lines are drawn.</param>
    internal static List<Contour> Read(string svg, out float side, float margin = 0, float pen = 1)
    {
        var root = XElement.Parse(svg);
        side = Number(root, "width") - 2 * margin;
        List<Contour> outlines = [];
        Walk(root, new(Fills: true, Strokes: false, Width: 1, Matrix3x2.CreateTranslation(-margin, -margin)), pen, outlines);
        return outlines;
    }

    private static void Walk(XElement element, Ink around, float pen, List<Contour> outlines)
    {
        var ink = around.Of(element);
        if (element.Name.LocalName is "svg" or "g")
        {
            foreach (var part in element.Elements()) Walk(part, ink, pen, outlines);
            return;
        }
        Contour[] shapes = [.. Shape(element).Contours.Select(contour => new Contour([.. contour.Pieces.Select(piece => piece.Moved(ink.Place))], contour.Closed))];
        if (ink.Fills) outlines.AddRange(Filled(shapes));
        // A pen's width grows with what it draws; no drawing here stretches one way alone.
        if (ink.Strokes) outlines.AddRange(shapes.SelectMany(shape => Outline.Of(shape, pen * ink.Width * MathF.Sqrt(MathF.Abs(ink.Place.GetDeterminant())))));
    }

    /// <summary>A shape within a shape is a hole in it, and one within that is filled again.</summary>
    private static IEnumerable<Contour> Filled(Contour[] shapes)
    {
        Contour[] whole = [.. shapes.Where(shape => shape.Pieces.Count > 1).Select(shape =>
            shape.Pieces[^1].To == shape.Pieces[0].From ? shape : new([.. shape.Pieces, new(shape.Pieces[^1].To, shape.Pieces[0].From, shape.Pieces[0].From, Straight: true)], true))];
        return whole.Select(shape => shape.Going(clockwise: whole.Count(other => other != shape && other.Holds(shape.Pieces[0].From)) % 2 == 0));
    }

    private static SvgPath Shape(XElement element)
    {
        var path = new SvgPath();
        switch (element.Name.LocalName)
        {
            case "path": path.Read(element.Attribute("d")!.Value); break;
            case "line":
                path.Move(new(Number(element, "x1"), Number(element, "y1")));
                path.Line(new(Number(element, "x2"), Number(element, "y2")));
                break;
            case "polyline": path.Read("M" + element.Attribute("points")!.Value); break;
            case "circle":
                var (middle, radius) = (new Vector2(Number(element, "cx"), Number(element, "cy")), new Vector2(Number(element, "r")));
                path.Move(middle - new Vector2(radius.X, 0));
                path.Arc(radius, 0, false, true, middle + new Vector2(radius.X, 0));
                path.Arc(radius, 0, false, true, middle - new Vector2(radius.X, 0));
                path.Close();
                break;
            case "rect":
                var (from, to) = (new Vector2(Number(element, "x"), Number(element, "y")), new Vector2(Number(element, "width"), Number(element, "height")));
                to += from;
                var corner = new Vector2(Number(element, "rx"));
                path.Move(new(from.X + corner.X, from.Y));
                path.Line(new(to.X - corner.X, from.Y));
                path.Arc(corner, 0, false, true, new(to.X, from.Y + corner.Y));
                path.Line(new(to.X, to.Y - corner.Y));
                path.Arc(corner, 0, false, true, new(to.X - corner.X, to.Y));
                path.Line(new(from.X + corner.X, to.Y));
                path.Arc(corner, 0, false, true, new(from.X, to.Y - corner.Y));
                path.Line(new(from.X, from.Y + corner.Y));
                path.Arc(corner, 0, false, true, new(from.X + corner.X, from.Y));
                path.Close();
                break;
            default: throw new FormatException($"<{element.Name.LocalName}> is not read");
        }
        return path;
    }

    private static float Number(XElement element, string name, float otherwise = 0) =>
        element.Attribute(name) is { } said ? float.Parse(said.Value, CultureInfo.InvariantCulture) : otherwise;

    [GeneratedRegex(@"(\w+)\(([^)]*)\)")]
    private static partial Regex Step();

    private static Matrix3x2 Transform(string text)
    {
        var whole = Matrix3x2.Identity;
        foreach (Match step in Step().Matches(text))
        {
            float[] by = [.. step.Groups[2].Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(number => float.Parse(number, CultureInfo.InvariantCulture))];
            // The last named is done first.
            whole = (step.Groups[1].Value switch
            {
                "translate" => Matrix3x2.CreateTranslation(by[0], by.ElementAtOrDefault(1)),
                "scale" => Matrix3x2.CreateScale(by[0], by.Length > 1 ? by[1] : by[0]),
                "rotate" => Matrix3x2.CreateRotation(by[0] * MathF.PI / 180, new(by.ElementAtOrDefault(1), by.ElementAtOrDefault(2))),
                "matrix" => new Matrix3x2(by[0], by[1], by[2], by[3], by[4], by[5]),
                var other => throw new FormatException($"the transform {other} is not read"),
            }) * whole;
        }
        return whole;
    }
}
