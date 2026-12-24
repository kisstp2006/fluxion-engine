// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>The cards of the memory game on one sheet: eight faces, then the back. Faces differ in shape and in colour, so that they
/// are told apart by those who see few colours too.</summary>
internal static class CardPictures
{
    private const int Width = 224, Height = 288, Across = 5, Down = 2, Channels = 4;
    private const float Round = 26, Edge = 7;
    private const uint Paper = 0xFFF7E8, PaperEdge = 0xE7D8BC, Night = 0x3B3F8F, NightEdge = 0x2B2E6E, NightMark = 0x5B61C0, Gold = 0xF6B73C;

    public static byte[] Sheet()
    {
        var pixels = new byte[Width * Across * Height * Down * Channels];
        Action<Drawing>[] cards = [Sun, Moon, Star, Heart, Drop, Leaf, Flower, Mushroom, Back];
        for (var at = 0; at < cards.Length; at++) Card(cards[at]).Into(pixels, Width * Across, at % Across * Width, at / Across * Height);
        return Fluxion.Image.Image.EncodePng(pixels, Width * Across, Height * Down, new PngOptions { KeepAlpha = true });
    }

    /// <summary>What the project wizard shows of the game: a card that is open over one that is not.</summary>
    public static byte[] Preview()
    {
        const int Side = 128;
        var pixels = new byte[Side * Side * Channels];
        new Drawing(Side, Side).Add(Card(Back), 0.33f, 0.04f, -20, -4).Add(Card(Heart), 0.33f, -0.03f, 18, 6).Into(pixels, Side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new PngOptions { KeepAlpha = true });
    }

    private static Drawing Card(Action<Drawing> picture)
    {
        var isBack = picture == Back;
        var card = new Drawing(Width, Height).Within(Box(Width / 2f, Height / 2f, Round));
        card.Add(isBack ? NightEdge : PaperEdge, _ => true).Add(isBack ? Night : Paper, Box(Width / 2f - Edge, Height / 2f - Edge, Round - Edge));
        picture(card);
        return card;
    }

    private static void Sun(Drawing card) => card
        .Add(0xF08A24, Around(12, Corners(new(-11, -52), new(0, -84), new(11, -52))))
        .Add(Gold, Circle(0, 0, 50)).Add(0xFFD978, Circle(-10, -12, 28));

    private static void Moon(Drawing card) => card
        .Add(0x5A7BD8, Without(Circle(-6, 0, 74), Circle(28, -16, 62)))
        .Add(0x9DB4F0, Any(Circle(-52, 8, 8), Circle(-40, 38, 5), Circle(-46, -22, 5)))
        .Add(Gold, Moved(Shapes.Star(4, 20, 7), 40, -30)).Add(Gold, Moved(Shapes.Star(4, 13, 5), 58, 16));

    private static void Star(Drawing card) => card
        .Add(0xD9861A, Shapes.Star(5, 86, 40)).Add(Gold, Shapes.Star(5, 70, 32)).Add(0xFFE19A, Shapes.Star(5, 34, 15));

    private static void Heart(Drawing card)
    {
        // Two circles, and a corner below that touches both.
        var heart = Any(Circle(-34, -26, 42), Circle(34, -26, 42), Corners(new(-68, -1), new(0, -40), new(68, -1), new(0, 78)));
        card.Add(0xE0455E, heart).Add(0xF58A9A, Turning(Oval(-34, -28, 11, 20), -0.06f));
    }

    private static void Drop(Drawing card)
    {
        var drop = Any(Circle(0, 26, 54), Corners(new(-50, 8), new(0, -88), new(50, 8)));
        card.Add(0x2A93D5, drop).Add(0x9ADBF7, Both(Without(Circle(0, 26, 40), Circle(9, 19, 40)), drop));
    }

    private static void Leaf(Drawing card)
    {
        var leaf = Turning(Both(Circle(-44, 0, 88), Circle(44, 0, 88)), -0.1f);
        var (stem, tip) = (At(0.6f, 94), At(0.1f, 60));
        card.Add(0x3E8E4B, leaf).Add(0x2F6E3A, Line(stem, tip, 7));
        foreach (var share in (float[])[0.3f, 0.5f, 0.7f])
        {
            var from = Vector2.Lerp(stem, tip, share);
            card.Add(0x2F6E3A, Any(Line(from, from + At(0.98f, 28), 5), Line(from, from + At(0.22f, 28), 5)));
        }
    }

    private static void Flower(Drawing card) => card
        .Add(0x8E4FC2, Around(6, Oval(0, -48, 23, 35))).Add(0xB985E0, Around(6, Oval(0, -48, 11, 22)))
        .Add(Gold, Circle(0, 0, 25)).Add(0xD9861A, Around(6, Circle(0, -13, 4)));

    private static void Mushroom(Drawing card)
    {
        var cap = Both(Oval(0, 6, 84, 80), point => point.Y < 8);
        card.Add(0xDCC6A0, Any(Moved(Box(24, 40, 16), 0, 36), Oval(0, 8, 58, 9))).Add(0xD6452F, cap)
            .Add(0xFFF3E0, Both(Any(Circle(-40, -20, 13), Circle(4, -44, 16), Circle(44, -14, 11), Circle(6, -8, 9)), cap));
    }

    private static void Back(Drawing card)
    {
        for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
                if ((x + y) % 2 == 0 && (x, y) != (0, 0)) card.Add(NightMark, Moved(Shapes.Star(4, 20, 8), x * 42, y * 54));
        card.Add(Gold, Shapes.Star(4, 50, 19)).Add(Night, Shapes.Star(4, 30, 11)).Add(Gold, Circle(0, 0, 5));
    }
}
