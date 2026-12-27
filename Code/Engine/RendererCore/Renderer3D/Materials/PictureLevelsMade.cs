// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Threading;
using Fluxion.Import;

namespace Fluxion.Renderer3D;

/// <summary>How the smaller levels of a picture are made of its texels, and all of them the blocks that the graphics card reads: shared out among the
/// threads by rows, as one large picture is most of the work.</summary>
internal static class PictureLevelsMade
{
    private const int Channels = 4;

    // ---- Smaller

    /// <summary>How finely light is told apart on its way back to a byte.</summary>
    private const int LightSteps = 4096;
    /// <summary>Fewer texels than these are sooner made than shared out.</summary>
    private const int WorthSharing = 64 * 64;

    private static readonly float[] LightOf = [.. Enumerable.Range(0, byte.MaxValue + 1).Select(static value => Color.Decode(value / (float)byte.MaxValue))];
    private static readonly byte[] ByteOf = [.. Enumerable.Range(0, LightSteps + 1).Select(static step => (byte)(Color.Encode(step / (float)LightSteps) * byte.MaxValue + 0.5f))];

    /// <summary>RGBA8 texels <paramref name="width"/> by <paramref name="height"/> as <paramref name="toWidth"/> by <paramref name="toHeight"/>, each the average
    /// of the texels under it: of colours that of their light, as the eye sees them from afar, and of normals one that is a whole one again.</summary>
    public static byte[] Shrunk(byte[] texels, int width, int height, int toWidth, int toHeight, PictureUse use)
    {
        var result = new byte[toWidth * toHeight * Channels];
        if (toWidth * toHeight < WorthSharing) for (var y = 0; y < toHeight; y++) Row(y);
        else Parallel.For(0, toHeight, BackgroundWork.SharedAlike, Row);
        return result;

        void Row(int y)
        {
            var (top, bottom) = Under(y, height, toHeight);
            var into = MemoryMarshal.Cast<byte, uint>(result.AsSpan(y * toWidth * Channels, toWidth * Channels));
            var from = MemoryMarshal.Cast<byte, uint>(texels.AsSpan());
            for (var x = 0; x < toWidth; x++)
            {
                var (left, right) = Under(x, width, toWidth);
                var sum = Vector4.Zero;
                for (var row = top; row < bottom; row++)
                    foreach (var texel in from[(row * width + left)..(row * width + right)]) sum += NumbersOf(texel, use);
                into[x] = TexelOf(sum / ((bottom - top) * (right - left)), use);
            }
        }
    }

    /// <summary>The texels of a side that one of a smaller side is made of: one at least.</summary>
    private static (int First, int End) Under(int at, int side, int toSide) =>
        ((int)((long)at * side / toSide), Math.Max((int)((long)(at + 1) * side / toSide), (int)((long)at * side / toSide) + 1));

    private static Vector4 NumbersOf(uint texel, PictureUse use)
    {
        var (red, green, blue, alpha) = ((byte)texel, (byte)(texel >> 8), (byte)(texel >> 16), (byte)(texel >> 24));
        return use == PictureUse.Colour ? new(LightOf[red], LightOf[green], LightOf[blue], alpha) : new(red, green, blue, alpha);
    }

    private static uint TexelOf(Vector4 average, PictureUse use)
    {
        const float Middle = byte.MaxValue / 2f;
        if (use == PictureUse.Colour)
        {
            var steps = average * LightSteps + new Vector4(0.5f);
            return Packed(ByteOf[(int)steps.X], ByteOf[(int)steps.Y], ByteOf[(int)steps.Z], (byte)(average.W + 0.5f));
        }
        if (use == PictureUse.Normal)
        {
            var normal = average.AsVector3() / Middle - Vector3.One;
            // Those that cancel each other out stand straight up.
            normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.UnitZ;
            average = new Vector4((normal + Vector3.One) * Middle, average.W);
        }
        average += new Vector4(0.5f);
        return Packed((byte)average.X, (byte)average.Y, (byte)average.Z, (byte)average.W);
    }

    private static uint Packed(byte red, byte green, byte blue, byte alpha) => red | (uint)green << 8 | (uint)blue << 16 | (uint)alpha << 24;

    // ---- Compressed

    /// <summary>The texels a side of a block, and how many rows of them are compressed as one piece of the work.</summary>
    private const int BlockSide = 4, RowsAtOnce = 8 * BlockSide;

    /// <summary>Every level as blocks of <paramref name="format"/>.</summary>
    public static byte[][] Blocks<TNumber>(TextureFormat format, IReadOnlyList<TNumber[]> levels, int width, int height) where TNumber : unmanaged
    {
        var made = new byte[levels.Count][];
        var pieces = new List<(int Level, int Row)>();
        for (var level = 0; level < made.Length; level++)
        {
            var (across, down) = SidesOf(level);
            made[level] = new byte[ImportedModel.CompressedSize(format, across, down)];
            for (var row = 0; row < down; row += RowsAtOnce) pieces.Add((level, row));
        }
        Parallel.For(0, pieces.Count, BackgroundWork.SharedAlike, piece =>
        {
            var (level, row) = pieces[piece];
            var (across, down) = SidesOf(level);
            var rows = Math.Min(RowsAtOnce, down - row);
            var blocksBefore = row == 0 ? 0 : (int)ImportedModel.CompressedSize(format, across, row);
            ImportedModel.Compress<TNumber>(format, levels[level].AsSpan(row * across * Channels, rows * across * Channels), across, rows, made[level].AsSpan(blocksBefore));
        });
        return made;

        (int Across, int Down) SidesOf(int level) => (Math.Max(width >> level, 1), Math.Max(height >> level, 1));
    }
}
