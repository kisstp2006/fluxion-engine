// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fluxion.Play;

/// <summary>What a film is written as.</summary>
#if FLUXION_PLAY
public
#endif
enum FilmForm { Mp4, Pictures }

/// <summary>A film to be made of a scene.</summary>
#if FLUXION_PLAY
public
#endif
sealed partial record FilmOrder
{
    /// <summary>The file of a video; the folder of a series of pictures.</summary>
    public required string Output { get; init; }
    public FilmForm Form { get; init; }
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1080;
    /// <summary>Pictures a second.</summary>
    public double Rate { get; init; } = 24;
    /// <summary>How many times the game steps on for each picture: more give a smoother blur of what moves and less noise, and take longer.</summary>
    public int Steps { get; init; } = 1;
    /// <summary>For how much of a picture's time the shutter is open, in degrees of its turn: at 180 half of the steps are seen.</summary>
    public double Shutter { get; init; } = FullTurn;
    /// <summary>The stretch that is saved, in seconds since the film's time began.</summary>
    public double From { get; init; }
    public double To { get; init; }
    /// <summary>The preset it is drawn with; empty for the game's own settings.</summary>
    public string Quality { get; init; } = "";
    /// <summary>How close a video comes to its pictures, from 0, a small file, to 1.</summary>
    public double VideoQuality { get; init; } = 0.75;
    public bool HasSound { get; init; } = true;
    /// <summary>Commands for the game's console as the film's time begins: <c>timeline.play …</c>.</summary>
    public IReadOnlyList<string> Begin { get; init; } = [];
    /// <summary>A PNG that shows the last picture now and then, small; null for none.</summary>
    public string? Preview { get; init; }

    public const double FullTurn = 360;

    /// <summary>How many pictures the film has.</summary>
    [JsonIgnore] public int Count => Math.Max(1, (int)Math.Round((To - From) * Rate));
}

/// <summary>What a film that is being made is at.</summary>
#if FLUXION_PLAY
public
#endif
enum FilmPhase { Preparing, Rendering, Finishing, Done, Failed }

/// <summary>How far a film is.</summary>
/// <param name="Picture">The picture that is being made, from one on.</param>
/// <param name="Step">Its step, from one on.</param>
/// <param name="Previews">How many times <see cref="FilmOrder.Preview"/> was written.</param>
/// <param name="Fault">Why there is no film, in words; null where it goes well.</param>
#if FLUXION_PLAY
public
#endif
sealed partial record FilmState(FilmPhase Phase, int Picture, int Count, int Step, int Steps, int Previews, string? Fault = null);

/// <summary>What the program that has a film made and the game that makes it say to each other: the order stands in <see cref="Variable"/> of the game's environment, and how
/// far it is comes as lines of the output. Both are compiled with this file.</summary>
static class FilmWire
{
    /// <summary>Has the order.</summary>
    public const string Variable = "FLUXION_FILM";
    /// <summary>Has the film stand still, or go on: <c>film.pause on|off</c>. <c>film.stop</c> ends it where it is, and what there is of it can be seen.</summary>
    public const string Pause = "film.pause", Stop = "film.stop";
    private const string Mark = "{\"film\":";

    /// <summary>What a video is called until all of it is there: a file of its own name can be played.</summary>
    public static string UnfinishedOf(string output) => Path.ChangeExtension(output, ".unfinished" + Path.GetExtension(output));

    public static string Write(FilmOrder order) => JsonSerializer.Serialize(order, FilmJson.Default.FilmOrder);
    public static FilmOrder Read(string text) => JsonSerializer.Deserialize(text, FilmJson.Default.FilmOrder) ?? throw new JsonException("the film's order is empty");

    /// <summary>A line of the output.</summary>
    public static string Write(FilmState state) => $"{Mark}{JsonSerializer.Serialize(state, FilmJson.Default.FilmState)}}}";

    /// <summary>Null for any other line.</summary>
    public static FilmState? ReadState(string line)
    {
        if (!line.StartsWith(Mark, StringComparison.Ordinal)) return null;
        try
        {
            return JsonSerializer.Deserialize(line.AsSpan(Mark.Length, line.Length - Mark.Length - 1), FilmJson.Default.FilmState);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(FilmOrder)), JsonSerializable(typeof(FilmState))]
sealed partial class FilmJson : JsonSerializerContext;
