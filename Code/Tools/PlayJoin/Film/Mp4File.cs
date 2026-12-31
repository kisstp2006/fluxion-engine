// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Film;

/// <summary>A film as an MP4 with H.264 and AAC, made by Windows' own encoders.</summary>
internal sealed class Mp4File : IFilmFile
{
    private const long TimesPerSecond = 10_000_000;
    /// <summary>The bits that a pixel of a picture takes, at the least and at the best quality.</summary>
    private const double LeastBits = 0.03, MostBits = 0.45;
    private const uint LeastBitRate = 500_000, MostBitRate = 240_000_000, SoundBytesPerSecond = 24_000, SampleBits = 16;
    private const uint Progressive = 2, HighProfile = 100, Bt709 = 1, ScreenRange = 2;
    /// <summary>Of an edition of Windows without media: the library or an encoder is not there.</summary>
    private const int NoEncoder = unchecked((int)0xC00D5212), NoType = unchecked((int)0xC00D36B4), NotRegistered = unchecked((int)0x80040154);

    private readonly MediaObject _writer;
    private readonly uint _pictures, _sounds;
    private readonly bool _hasSound;
    private readonly string _output;
    private readonly int _width, _height;
    private readonly (uint Count, uint Seconds) _rate;
    private long _count, _samples;
    private bool _isDisposed;

    public Mp4File(FilmOrder order)
    {
        (_width, _height, _hasSound, _rate, _output) = (order.Width, order.Height, order.HasSound, RateOf(order.Rate), Path.GetFullPath(order.Output));
        if (Path.GetDirectoryName(_output) is { } folder) Directory.CreateDirectory(folder);
        try
        {
            MediaLibrary.Start();
            _writer = MediaLibrary.NewWriter(FilmWire.UnfinishedOf(_output));
            _pictures = AddPictures(order);
            if (_hasSound) _sounds = AddSound();
            _writer.BeginWriting();
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException || missing.HResult is NoEncoder or NoType or NotRegistered)
        {
            throw new NotSupportedException("Windows has no video encoder for this film. Save the film as a PNG sequence, or install the Media Feature Pack of Windows.", missing);
        }
    }

    /// <summary>A rate as the video has it, a number of pictures in a number of seconds: 23.976 is 24,000 in 1001.</summary>
    internal static (uint Count, uint Seconds) RateOf(double rate)
    {
        const uint Thousand = 1000, Television = 1001;
        const double Near = 0.002;
        var whole = Math.Round(rate);
        if (Math.Abs(rate - whole) < Near) return ((uint)whole, 1);
        return Math.Abs(rate - whole * Thousand / Television) < Near ? ((uint)whole * Thousand, Television) : ((uint)Math.Round(rate * Thousand), Thousand);
    }

    private uint AddPictures(FilmOrder order)
    {
        var bits = LeastBits * Math.Pow(MostBits / LeastBits, Math.Clamp(order.VideoQuality, 0, 1));
        using var kept = Picture(MediaKeys.H264).With(MediaKeys.BitRate, (uint)Math.Clamp(bits * _width * _height * order.Rate, LeastBitRate, MostBitRate)).With(MediaKeys.Profile, HighProfile);
        using var given = Picture(MediaKeys.Nv12);
        var stream = _writer.AddStream(kept);
        _writer.SetInput(stream, given);
        return stream;
    }

    private MediaObject Picture(in Guid form) => MediaLibrary.NewType().With(MediaKeys.Major, MediaKeys.Video).With(MediaKeys.Form, form).With(MediaKeys.Size, (uint)_width, (uint)_height)
        .With(MediaKeys.Rate, _rate.Count, _rate.Seconds).With(MediaKeys.PixelShape, 1, 1).With(MediaKeys.Interlacing, Progressive).With(MediaKeys.Matrix, Bt709).With(MediaKeys.Curve, MediaKeys.Bt709Curve)
        .With(MediaKeys.Primaries, MediaKeys.Bt709Primaries).With(MediaKeys.Range, ScreenRange);

    private uint AddSound()
    {
        using var kept = Sound(MediaKeys.Aac).With(MediaKeys.BytesPerSecond, SoundBytesPerSecond);
        using var given = Sound(MediaKeys.Pcm).With(MediaKeys.BlockSize, FilmFile.Channels * sizeof(short)).With(MediaKeys.BytesPerSecond, FilmFile.SoundRate * FilmFile.Channels * sizeof(short));
        var stream = _writer.AddStream(kept);
        _writer.SetInput(stream, given);
        return stream;
    }

    private static MediaObject Sound(in Guid form) => MediaLibrary.NewType().With(MediaKeys.Major, MediaKeys.Audio).With(MediaKeys.Form, form).With(MediaKeys.SampleBits, SampleBits)
        .With(MediaKeys.SampleRate, FilmFile.SoundRate).With(MediaKeys.Channels, FilmFile.Channels);

    public void Write(ReadOnlySpan<byte> pixels, ReadOnlySpan<short> sound)
    {
        var (from, to) = (TimeOf(_count, _rate.Seconds, _rate.Count), TimeOf(++_count, _rate.Seconds, _rate.Count));
        _writer.Write(_pictures, from, to - from, VideoColours.SizeOf(_width, _height), new Seen(pixels, _width, _height), static (into, seen) => VideoColours.Write(seen.Pixels, seen.Width, seen.Height, into));
        if (!_hasSound || sound.IsEmpty) return;
        var starts = TimeOf(_samples, 1, FilmFile.SoundRate);
        _samples += sound.Length / FilmFile.Channels;
        var bytes = MemoryMarshal.AsBytes(sound);
        _writer.Write(_sounds, starts, TimeOf(_samples, 1, FilmFile.SoundRate) - starts, bytes.Length, bytes, static (into, from) => from.CopyTo(into));
    }

    private readonly ref struct Seen(ReadOnlySpan<byte> pixels, int width, int height)
    {
        public readonly ReadOnlySpan<byte> Pixels = pixels;
        public readonly int Width = width, Height = height;
    }

    private static long TimeOf(long count, uint seconds, uint of) => count * TimesPerSecond * seconds / of;

    public void Finish()
    {
        if (_count == 0) return;
        _writer.Finish();
        // It holds the file until it is let go of.
        Dispose();
        File.Move(FilmWire.UnfinishedOf(_output), _output, overwrite: true);
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _writer.Dispose();
        MediaLibrary.Stop();
    }
}

/// <summary>What the media library calls what a film says of its streams.</summary>
internal static class MediaKeys
{
    public const uint Bt709Curve = 5, Bt709Primaries = 2;
    public static readonly Guid Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Form = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), BitRate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        Size = new("1652c33d-d6b2-4012-b834-72030849a37d"), Rate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), PixelShape = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),
        Interlacing = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036"), Matrix = new("3e23d450-2c75-4d25-a00e-b91670d12327"),
        Curve = new("5fb0fce9-be5c-4935-a811-ec838f8eed93"), Primaries = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935"), Range = new("c21b8ee5-b956-4071-8daf-325edf5cab11"),
        SampleBits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), SampleRate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"),
        BlockSize = new("322de230-9eeb-43bd-ab7a-ff412251541d"), BytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    public static readonly Guid Video = Of("vids"), Audio = Of("auds"), H264 = Of("H264"), Nv12 = Of("NV12"), Pcm = Of(1), Aac = Of(0x1610);

    private static Guid Of(string letters) => Of(BitConverter.ToUInt32(System.Text.Encoding.ASCII.GetBytes(letters)));
    private static Guid Of(uint number) => new(number, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
}
