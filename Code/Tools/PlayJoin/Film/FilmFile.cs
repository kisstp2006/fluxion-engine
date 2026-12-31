// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Play;

namespace Fluxion.PlayJoin.Film;

/// <summary>What a film is written into, picture by picture. It is worked with on one thread.</summary>
internal interface IFilmFile : IDisposable
{
    /// <summary>Writes the next picture and what sounds while it is seen.</summary>
    /// <param name="pixels">Red, green, blue and alpha, the top row first.</param>
    /// <param name="sound">Left and right by turns; none where the film has no sound.</param>
    void Write(ReadOnlySpan<byte> pixels, ReadOnlySpan<short> sound);

    /// <summary>Closes it, so that what was written can be seen. What is not finished is left as it is.</summary>
    void Finish();
}

internal static class FilmFile
{
    /// <summary>What sounds of a film, in whichever form: two channels at the rate of films.</summary>
    public const int SoundRate = 48_000, Channels = 2;

    public static IFilmFile Of(FilmOrder order) => order.Form switch
    {
        FilmForm.Mp4 => new Mp4File(order),
        _ => new PictureSeries(order),
    };
}
