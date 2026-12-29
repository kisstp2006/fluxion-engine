// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>What the project wizard shows of the starter that is made of graphs: two nodes and the wire between them, and the star that they collect.</summary>
internal static class GraphPicture
{
    private const int Side = 128, Channels = 4, WireParts = 24;
    private const uint Card = 0x2C3440, Event = 0xF2705E, Call = 0x3FA7F5, Quiet = 0x7F8DA3, Wire = 0xFFF3DC, Gold = 0xFFC64A, Light = 0xFFE3A0;

    public static byte[] Preview()
    {
        var drawing = new Drawing(Side, Side)
            .Add(Card, Any(Node(-30, -26), Node(28, 26)))
            .Add(Event, Head(-30, -26)).Add(Call, Head(28, 26))
            .Add(Quiet, Any(Bar(-50, -14, 20), Bar(8, 38, 24), Bar(8, 48, 15)))
            .Add(Wire, Any(Bend(new(2, -14), new(-8, 26)), Circle(2, -14, 5), Circle(-8, 26, 5)))
            .Add(Gold, Moved(Star(5, 24, 11), 38, -36)).Add(Light, Moved(Star(5, 13, 6), 38, -36));
        var pixels = new byte[Side * Side * Channels];
        drawing.Into(pixels, Side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new PngOptions { KeepAlpha = true });
    }

    private static Shape Node(float x, float y) => Moved(Box(32, 28, 7), x, y);

    /// <summary>The upper part of a node, in its family's colour.</summary>
    private static Shape Head(float x, float y) => Both(Node(x, y), point => point.Y < y - 10);

    private static Shape Bar(float x, float y, float width) => Line(new(x, y), new(x + width, y), 5);

    /// <summary>A wire, which leaves its first end to the right and comes to the other from the left.</summary>
    private static Shape Bend(Vector2 from, Vector2 to)
    {
        var reach = new Vector2(30, 0);
        Vector2 Place(int part)
        {
            var share = part / (float)WireParts;
            var (one, two, three) = (Vector2.Lerp(from, from + reach, share), Vector2.Lerp(from + reach, to - reach, share), Vector2.Lerp(to - reach, to, share));
            return Vector2.Lerp(Vector2.Lerp(one, two, share), Vector2.Lerp(two, three, share), share);
        }
        return Any([.. Enumerable.Range(0, WireParts).Select(part => Line(Place(part), Place(part + 1), 5))]);
    }
}
