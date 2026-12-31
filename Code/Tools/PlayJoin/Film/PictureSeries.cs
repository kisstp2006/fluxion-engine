// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Fluxion.Image;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Film;

/// <summary>A film as a folder of numbered pictures with the sound beside them, for a program that cuts films: <c>0001.png</c> and on, and <c>sound.wav</c>.</summary>
internal sealed class PictureSeries : IFilmFile
{
    private const int LeastDigits = 4;
    private const string SoundName = "sound.wav";

    private readonly string _folder, _digits;
    private readonly int _width, _height;
    private readonly WaveFile? _sound;
    private int _count;

    public PictureSeries(FilmOrder order)
    {
        (_folder, _width, _height) = (order.Output, order.Width, order.Height);
        _digits = "D" + Math.Max(LeastDigits, order.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
        Directory.CreateDirectory(_folder);
        if (order.HasSound) _sound = new(Path.Combine(_folder, SoundName));
    }

    public void Write(ReadOnlySpan<byte> pixels, ReadOnlySpan<short> sound)
    {
        _count++;
        File.WriteAllBytes(Path.Combine(_folder, _count.ToString(_digits, System.Globalization.CultureInfo.InvariantCulture) + ".png"), Image.Image.EncodePng(pixels, _width, _height));
        _sound?.Write(sound);
    }

    public void Finish() => _sound?.Finish();

    public void Dispose() => _sound?.Dispose();
}

/// <summary>Sound of 16 bits as it is, in a file that every program reads.</summary>
internal sealed class WaveFile : IDisposable
{
    private const int HeaderSize = 44, SampleBytes = sizeof(short), Pcm = 1, FormatSize = 16, BeforeFormat = 8;

    private readonly FileStream _file;

    public WaveFile(string path)
    {
        _file = File.Create(path);
        // Its size is known only at the end.
        _file.Write(stackalloc byte[HeaderSize]);
    }

    public void Write(ReadOnlySpan<short> sound) => _file.Write(MemoryMarshal.AsBytes(sound));

    public void Finish()
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        var samples = (int)Math.Min(_file.Length - HeaderSize, int.MaxValue - HeaderSize);
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], HeaderSize - BeforeFormat + samples);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], FormatSize);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], Pcm);
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], FilmFile.Channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], FilmFile.SoundRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], FilmFile.SoundRate * FilmFile.Channels * SampleBytes);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], FilmFile.Channels * SampleBytes);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], SampleBytes * 8);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], samples);
        _file.Position = 0;
        _file.Write(header);
        _file.Position = _file.Length;
    }

    public void Dispose() => _file.Dispose();
}
