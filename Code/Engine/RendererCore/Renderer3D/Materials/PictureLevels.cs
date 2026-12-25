// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;

namespace Fluxion.Renderer3D;

/// <summary>A picture's levels, finest first: in the program's own memory, or where the picture is kept on disk
/// (<see cref="PictureCache"/>). There the system reads them as they are looked at and takes their memory back when something else
/// needs it, so that a picture the graphics card has does not stay in the computer's memory as well.</summary>
internal sealed unsafe class PictureLevels
{
    /// <summary>The system brings a file in by parts of so many bytes, or more.</summary>
    private const int PageBytes = 4096;

    private readonly byte[][]? _own;
    private readonly MappedFile? _file;
    private readonly long[] _starts = [];
    private readonly int[] _lengths;

    public PictureLevels(byte[][] levels)
    {
        (_own, _lengths) = (levels, Array.ConvertAll(levels, static level => level.Length));
        GC.SuppressFinalize(this);
    }

    /// <summary>The levels one after another at the end of <paramref name="file"/>, which is this one's from now on.</summary>
    public PictureLevels(MappedFile file, int[] lengths)
    {
        (_file, _lengths, _starts) = (file, lengths, new long[lengths.Length]);
        var start = file.Length;
        for (var level = lengths.Length - 1; level >= 0; level--) _starts[level] = start -= lengths[level];
    }

    // Pictures that are read otherwise between their texels share it, and none knows when the last lets go.
    ~PictureLevels() => _file?.Dispose();

    public int Count => _lengths.Length;
    public int LengthOf(int level) => _lengths[level];
    /// <summary>What it takes of the program's own memory.</summary>
    public long OwnBytes => _own is null ? 0 : _lengths.Sum(static length => (long)length);

    /// <summary>A level's texels or blocks, to be read while this one is held.</summary>
    public ReadOnlySpan<byte> this[int level] => _own is not null ? _own[level] : new ReadOnlySpan<byte>(_file!.Start + _starts[level], _lengths[level]);

    /// <summary>The levels as arrays: copies, where they are not in the program's memory.</summary>
    public byte[][] ToArrays()
    {
        if (_own is not null) return _own;
        var copies = new byte[Count][];
        for (var level = 0; level < copies.Length; level++) copies[level] = this[level].ToArray();
        GC.KeepAlive(this);
        return copies;
    }

    /// <summary>Has the system bring them in now, on a thread that may wait for the disk.</summary>
    public void BringIn()
    {
        if (_file is null) return;
        for (var at = _starts[0]; at < _file.Length; at += PageBytes) _ = Volatile.Read(ref _file.Start[at]);
        GC.KeepAlive(this);
    }
}
