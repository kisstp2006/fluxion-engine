// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.PlayJoin.Film;

/// <summary>Turns a picture of a screen into what a video keeps: how bright each pixel is, and the colour of each four together (NV12, as BT.709 has it).</summary>
internal static class VideoColours
{
    private const int BytesPerPixel = 4, Shift = 16, Half = 1 << (Shift - 1);
    private const int Darkest = 16, NoColour = 128;
    private const double RedShare = 0.2126, BlueShare = 0.0722, GreenShare = 1 - RedShare - BlueShare;
    /// <summary>How far brightness and colour go in a video, where a screen's numbers go to 255.</summary>
    private const double Brightness = 219.0 / 255, Colour = 224.0 / 255;

    private static readonly int YRed = Fixed(RedShare * Brightness), YGreen = Fixed(GreenShare * Brightness), YBlue = Fixed(BlueShare * Brightness);
    private static readonly int URed = Fixed(-RedShare / (2 * (1 - BlueShare)) * Colour), UGreen = Fixed(-GreenShare / (2 * (1 - BlueShare)) * Colour), UBlue = Fixed(0.5 * Colour);
    private static readonly int VRed = Fixed(0.5 * Colour), VGreen = Fixed(-GreenShare / (2 * (1 - RedShare)) * Colour), VBlue = Fixed(-BlueShare / (2 * (1 - RedShare)) * Colour);

    private static int Fixed(double share) => (int)Math.Round(share * (1 << Shift));

    public static int SizeOf(int width, int height) => width * height * 3 / 2;

    /// <summary>Of a picture whose sides are even.</summary>
    public static unsafe void Write(ReadOnlySpan<byte> pixels, int width, int height, Span<byte> into)
    {
        if (into.Length < SizeOf(width, height) || pixels.Length < width * height * BytesPerPixel) throw new ArgumentException("the picture is smaller than its size says");
        fixed (byte* seen = pixels, kept = into)
        {
            var (from, to) = ((nint)seen, (nint)kept);
            Parallel.For(0, height / 2, pair => WritePair((byte*)from, (byte*)to, width, height, pair));
        }
    }

    /// <summary>Two rows, which share the colours of their pixels.</summary>
    private static unsafe void WritePair(byte* seen, byte* kept, int width, int height, int pair)
    {
        var stride = width * BytesPerPixel;
        byte* upper = seen + 2 * pair * stride, lower = upper + stride;
        byte* bright = kept + 2 * pair * width, colours = kept + (height + pair) * width;
        for (var at = 0; at < width; at += 2, upper += 2 * BytesPerPixel, lower += 2 * BytesPerPixel)
        {
            bright[at] = Bright(upper);
            bright[at + 1] = Bright(upper + BytesPerPixel);
            bright[at + width] = Bright(lower);
            bright[at + width + 1] = Bright(lower + BytesPerPixel);
            int red = Four(upper, lower, 0), green = Four(upper, lower, 1), blue = Four(upper, lower, 2);
            colours[at] = OfFour(URed * red + UGreen * green + UBlue * blue);
            colours[at + 1] = OfFour(VRed * red + VGreen * green + VBlue * blue);
        }
    }

    private static unsafe byte Bright(byte* pixel) => (byte)(Darkest + ((YRed * pixel[0] + YGreen * pixel[1] + YBlue * pixel[2] + Half) >> Shift));
    private static unsafe int Four(byte* upper, byte* lower, int colour) => upper[colour] + upper[colour + BytesPerPixel] + lower[colour] + lower[colour + BytesPerPixel];
    private static byte OfFour(int colour) => (byte)(NoColour + ((colour + 2 * Half * 2) >> (Shift + 2)));
}
