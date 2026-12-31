// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Application;

/// <summary>A part of the game that does otherwise while a film is made of it than while it is played: what draws then waits for all that a picture needs, and what sounds
/// gives its sound to the film instead of the loudspeakers. It adds itself to <see cref="GameApplication.Filmed"/>.</summary>
public interface IFilmed
{
    /// <summary>Once the first scene stands and its scripts have begun, before anything of it is filmed.</summary>
    /// <param name="quality">The name of the preset that the film is drawn with, <c>ultra</c>; empty for the game's own settings.</param>
    void BeginFilm(string quality) { }

    /// <summary>Whether the picture that was drawn last is all that it can be: what it shows is read and compiled, and its light has gathered. Asked while the game stands
    /// still, before the film's first picture.</summary>
    bool IsReadyForFilm => true;

    /// <summary>Before each frame of the film.</summary>
    /// <param name="step">Which of a picture's steps it is, from nought on. Those after the shutter has closed are run and not seen.</param>
    /// <param name="steps">How many steps are seen in one picture: it is their mean.</param>
    void BeginStep(int step, int steps) { }

    /// <summary>Adds what sounds from where it was asked last on.</summary>
    /// <param name="into">The channels of a moment, then those of the next.</param>
    void AddSound(int channels, int rate, Span<float> into) { }
}
