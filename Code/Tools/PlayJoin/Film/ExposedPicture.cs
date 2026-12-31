// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.PlayJoin.Film;

/// <summary>What falls on the film while the shutter is open: the light of some pictures, added as light is and not as the screen's numbers are, and given back as one.</summary>
internal sealed class ExposedPicture(int width, int height)
{
    private const int Colours = 3, BytesPerPixel = 4, MostLight = ushort.MaxValue;
    private const byte Opaque = byte.MaxValue;

    /// <summary>The light of each number of a screen, and the number of each light.</summary>
    private static readonly ushort[] LightOf = [.. Enumerable.Range(0, byte.MaxValue + 1).Select(static number => (ushort)Math.Round(Linear(number / (double)byte.MaxValue) * MostLight))];
    private static readonly byte[] NumberOf = [.. Enumerable.Range(0, MostLight + 1).Select(static light => (byte)Math.Round(Screen(light / (double)MostLight) * byte.MaxValue))];

    private readonly uint[] _light = new uint[width * height * Colours];
    private byte[]? _only;
    private int _count;

    public void Expose(ReadOnlyMemory<byte> pixels)
    {
        // Of one alone nothing is lost on the way there and back.
        if (_count++ == 0) pixels.CopyTo(_only ??= new byte[pixels.Length]);
        Parallel.For(0, height, row =>
        {
            var from = pixels.Span.Slice(row * width * BytesPerPixel, width * BytesPerPixel);
            var into = _light.AsSpan(row * width * Colours, width * Colours);
            for (int at = 0, to = 0; to < into.Length; at += BytesPerPixel, to += Colours)
            {
                into[to] += LightOf[from[at]];
                into[to + 1] += LightOf[from[at + 1]];
                into[to + 2] += LightOf[from[at + 2]];
            }
        });
    }

    /// <summary>The picture that came of it; the next begins in the dark.</summary>
    public void Develop(Memory<byte> pixels)
    {
        if (_count == 1)
        {
            _only.CopyTo(pixels);
            for (var at = BytesPerPixel - 1; at < pixels.Length; at += BytesPerPixel) pixels.Span[at] = Opaque;
        }
        else
            Parallel.For(0, height, row =>
            {
                var from = _light.AsSpan(row * width * Colours, width * Colours);
                var into = pixels.Span.Slice(row * width * BytesPerPixel, width * BytesPerPixel);
                var (count, half) = ((uint)_count, (uint)_count / 2);
                for (int at = 0, to = 0; at < from.Length; at += Colours, to += BytesPerPixel)
                {
                    into[to] = NumberOf[(from[at] + half) / count];
                    into[to + 1] = NumberOf[(from[at + 1] + half) / count];
                    into[to + 2] = NumberOf[(from[at + 2] + half) / count];
                    into[to + 3] = Opaque;
                }
            });
        Array.Clear(_light);
        _count = 0;
    }

    // The curve of an sRGB screen.
    private static double Linear(double screen) => screen <= 0.04045 ? screen / 12.92 : Math.Pow((screen + 0.055) / 1.055, 2.4);
    private static double Screen(double linear) => linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
}
