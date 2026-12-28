// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker.Playground;

/// <summary>All that is made for the starter "physics".</summary>
internal static class PlaygroundFiles
{
    public static IEnumerable<(string File, byte[] Bytes)> All() =>
    [
        ("template.png", Preview()),
        .. ChalkPictures.All().Select(each => ($"Assets/Chalk/{each.Name}.png", each.Png)),
        .. ToyForms.All().Concat(YardForms.All()).Select(each => ($"Assets/Forms/{each.Name}.glb", each.Form.ToGlb(each.Name))),
        .. PlaygroundSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
    ];

    /// <summary>A tower of blocks that a ball hits.</summary>
    private static byte[] Preview()
    {
        const int side = 128;
        const uint wood = 0xE3B27A, coral = 0xE9604A, yellow = 0xFFC23C, blue = 0x2F5FA8, cream = 0xFBF0DA, dark = 0x173A44, teal = 0x4FA3A0;
        var pixels = new byte[side * side * 4];
        new Drawing(side, side).Add(dark, Box(62, 62, 26)).Add(teal, Both(Box(62, 62, 26), point => point.Y > 34))
            .Add(0x8CC4BF, Moved(Box(50, 1.6f, 1.6f), 0, 50))
            .Add(coral, Any(Moved(Box(5, 11, 3), 2, 24), Moved(Box(5, 11, 3), 36, 24))).Add(wood, Moved(Box(26, 4, 3), 19, 9))
            .Add(blue, Any(Moved(Turning(Box(5, 11, 3), 0.02f), 5, -7), Moved(Turning(Box(5, 11, 3), 0.03f), 38, -5))).Add(wood, Moved(Turning(Box(26, 4, 3), 0.018f), 23, -20))
            .Add(yellow, Moved(Turning(Corners(new(-24, 8), new(24, 8), new(0, -20)), 0.06f), 34, -36))
            .Add(cream, Any(Line(new(-56, 18), new(-44, 12), 3), Line(new(-54, 4), new(-42, 1), 3), Line(new(-52, -10), new(-41, -9), 3)))
            .Add(coral, Circle(-20, 2, 17)).Add(cream, Both(Circle(-20, 2, 17), Turning(point => MathF.Abs(point.Y + 6) < 5, 0.06f)))
            .Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }
}
