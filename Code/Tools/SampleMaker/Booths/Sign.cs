// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker.Booths;

/// <summary>What the project wizard shows of the tour of light: a dark little room, and a lamp over a ball in it.</summary>
internal static class Sign
{
    private const int Side = 128, Channels = 4;

    public static byte[] Preview()
    {
        var pixels = new byte[Side * Side * Channels];
        const float floor = 34;
        // The room is a box with round corners; what is in it ends at its walls.
        var room = Moved(Box(47, 50, 13), 0, -4);
        Shape Inside(Shape shape) => Both(room, shape);
        Shape Cone(float top, float bottom) => Corners(new(-top, -20), new(top, -20), new(bottom, 60), new(-bottom, 60));
        Shape onFloor = point => point.Y > floor, onWall = point => point.Y <= floor;
        new Drawing(Side, Side)
            .Add(0x0F1626, Moved(Oval(0, 0, 57, 8), 0, 54))
            .Add(0xF2E3C8, Moved(Box(53, 56, 17), 0, -4))
            .Add(0x24345C, room).Add(0x1A2646, Inside(onFloor))
            // The light comes down in two steps, and lies on the floor.
            .Add(0x3E4C74, Inside(Both(onWall, Cone(17, 62)))).Add(0xE9A03C, Inside(Both(onWall, Cone(12, 43))))
            .Add(0xB5702E, Inside(Both(onFloor, Oval(0, floor, 45, 13)))).Add(0xF6C565, Inside(Both(onFloor, Oval(0, floor, 32, 9))))
            // The ball, its lit side and its shadow.
            .Add(0x7A3B22, Inside(Oval(6, 37, 20, 4.5f)))
            .Add(0x8E2F3E, Circle(0, 20, 17)).Add(0xE4572E, Both(Circle(0, 20, 17), Oval(-3, 12, 18, 15))).Add(0xFFE3B0, Turning(Oval(-9, 9, 5, 2.6f), 0.06f))
            // The lamp on its cord.
            .Add(0x0F1626, Line(new(0, -53), new(0, -34), 1.4f))
            .Add(0xFFF6DC, Circle(0, -19, 6.5f)).Add(0x1E93A6, Both(Oval(0, -19, 21, 19), point => point.Y < -19)).Add(0x2FD0C4, Both(Oval(-3, -19, 15, 16), point => point.Y < -21 && point.X < 2))
            .Add(0x14616F, Moved(Box(4, 3, 1.5f), 0, -37))
            .Into(pixels, Side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new PngOptions { KeepAlpha = true });
    }
}
