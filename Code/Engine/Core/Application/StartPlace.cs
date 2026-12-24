// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace Fluxion.Core.Application;

/// <summary>Where a developer wants the player to begin: where they pointed in an editor, or <c>--at</c> on the command line.
/// An editor has already put a player who stands in the scene there; a game that makes its player in code reads it from
/// <see cref="GameApplication.StartPlace"/>.</summary>
/// <param name="Position">In the scene's units; its Z is nought in a flat game.</param>
/// <param name="Turn">Which way to face, in degrees: about the axis that points up, or in the picture's plane in a flat game.</param>
public readonly record struct StartPlace(Vector3 Position, float Turn = 0)
{
    /// <summary>Two numbers for a flat game, three for a place in space, and one more for the turn.</summary>
    private const int LeastNumbers = 2, MostNumbers = 4;

    /// <summary>Reads <c>X,Y</c>, <c>X,Y,Z</c> or <c>X,Y,Z,TURN</c>, with a decimal point whatever the computer's language.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out StartPlace place)
    {
        place = default;
        var words = text?.Split(',') ?? [];
        if (words.Length is < LeastNumbers or > MostNumbers) return false;
        Span<float> numbers = stackalloc float[MostNumbers];
        numbers.Clear();
        for (var at = 0; at < words.Length; at++)
            if (!float.TryParse(words[at], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[at]) || !float.IsFinite(numbers[at])) return false;
        place = new StartPlace(new Vector3(numbers[0], numbers[1], numbers[2]), numbers[3]);
        return true;
    }

    /// <summary>As <see cref="TryParse"/> reads it back.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Position.X},{Position.Y},{Position.Z},{Turn}");
}
