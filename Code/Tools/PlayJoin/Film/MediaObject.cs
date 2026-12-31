// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.PlayJoin.Film;

/// <summary>An object of Windows' media library. Its methods are called by their place among those of its interface, as the documentation of each lists them: only those that a film
/// needs are here.</summary>
internal unsafe readonly struct MediaObject(void* at) : IDisposable
{
    // Of every object.
    private const int Release = 2;
    // Of what has attributes, as a type of media.
    private const int SetNumber = 21, SetLongNumber = 22, SetName = 24;
    // Of a sample, after those.
    private const int SetTime = 36, SetDuration = 38, AddBuffer = 42;
    // Of a buffer.
    private const int Lock = 3, Unlock = 4, SetLength = 6;
    // Of a writer.
    private const int AddStreamOf = 3, SetInputType = 4, Begin = 5, WriteSample = 6, FinalizeFile = 11;

    public void* At => at;

    private void* Method(int place) => (*(void***)at)[place];

    public void Dispose()
    {
        if (at != null) ((delegate* unmanaged<void*, uint>)Method(Release))(at);
    }

    public MediaObject With(in Guid key, uint value)
    {
        fixed (Guid* its = &key) MediaLibrary.Check(((delegate* unmanaged<void*, Guid*, uint, int>)Method(SetNumber))(at, its, value));
        return this;
    }

    /// <summary>Two numbers as one, as of a size or a rate.</summary>
    public MediaObject With(in Guid key, uint high, uint low)
    {
        fixed (Guid* its = &key) MediaLibrary.Check(((delegate* unmanaged<void*, Guid*, ulong, int>)Method(SetLongNumber))(at, its, (ulong)high << 32 | low));
        return this;
    }

    public MediaObject With(in Guid key, in Guid value)
    {
        fixed (Guid* its = &key, of = &value) MediaLibrary.Check(((delegate* unmanaged<void*, Guid*, Guid*, int>)Method(SetName))(at, its, of));
        return this;
    }

    public uint AddStream(MediaObject type)
    {
        uint stream;
        MediaLibrary.Check(((delegate* unmanaged<void*, void*, uint*, int>)Method(AddStreamOf))(at, type.At, &stream));
        return stream;
    }

    public void SetInput(uint stream, MediaObject type) => MediaLibrary.Check(((delegate* unmanaged<void*, uint, void*, void*, int>)Method(SetInputType))(at, stream, type.At, null));
    public void BeginWriting() => MediaLibrary.Check(((delegate* unmanaged<void*, int>)Method(Begin))(at));
    public void Finish() => MediaLibrary.Check(((delegate* unmanaged<void*, int>)Method(FinalizeFile))(at));

    /// <summary>Writes a sample of a stream, whose bytes <paramref name="fill"/> puts in place.</summary>
    /// <param name="time">In ten millionths of a second, as is <paramref name="duration"/>.</param>
    public void Write<T>(uint stream, long time, long duration, int bytes, T from, MediaFill<T> fill) where T : allows ref struct
    {
        using var buffer = MediaLibrary.NewBuffer(bytes);
        byte* into;
        MediaLibrary.Check(((delegate* unmanaged<void*, byte**, uint*, uint*, int>)buffer.Method(Lock))(buffer.At, &into, null, null));
        fill(new Span<byte>(into, bytes), from);
        MediaLibrary.Check(((delegate* unmanaged<void*, int>)buffer.Method(Unlock))(buffer.At));
        MediaLibrary.Check(((delegate* unmanaged<void*, uint, int>)buffer.Method(SetLength))(buffer.At, (uint)bytes));
        using var sample = MediaLibrary.NewSample();
        MediaLibrary.Check(((delegate* unmanaged<void*, void*, int>)sample.Method(AddBuffer))(sample.At, buffer.At));
        MediaLibrary.Check(((delegate* unmanaged<void*, long, int>)sample.Method(SetTime))(sample.At, time));
        MediaLibrary.Check(((delegate* unmanaged<void*, long, int>)sample.Method(SetDuration))(sample.At, duration));
        MediaLibrary.Check(((delegate* unmanaged<void*, uint, void*, int>)Method(WriteSample))(at, stream, sample.At));
    }
}

internal delegate void MediaFill<T>(Span<byte> into, T from) where T : allows ref struct;

/// <summary>Windows' own media library, which has an encoder for video and one for sound.</summary>
internal static unsafe partial class MediaLibrary
{
    private const uint Version = 0x00020070;

    public static void Start() => Check(MFStartup(Version, 0));
    public static void Stop() => _ = MFShutdown();

    public static MediaObject NewType() { void* made; Check(MFCreateMediaType(&made)); return new(made); }
    public static MediaObject NewSample() { void* made; Check(MFCreateSample(&made)); return new(made); }
    public static MediaObject NewBuffer(int bytes) { void* made; Check(MFCreateMemoryBuffer((uint)bytes, &made)); return new(made); }
    public static MediaObject NewWriter(string path) { void* made; Check(MFCreateSinkWriterFromURL(path, null, null, &made)); return new(made); }

    public static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LibraryImport("mfplat.dll")] private static partial int MFStartup(uint version, uint flags);
    [LibraryImport("mfplat.dll")] private static partial int MFShutdown();
    [LibraryImport("mfplat.dll")] private static partial int MFCreateMediaType(void** type);
    [LibraryImport("mfplat.dll")] private static partial int MFCreateSample(void** sample);
    [LibraryImport("mfplat.dll")] private static partial int MFCreateMemoryBuffer(uint bytes, void** buffer);
    [LibraryImport("mfreadwrite.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int MFCreateSinkWriterFromURL(string path, void* stream, void* attributes, void** writer);
}
