// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Play;

/// <summary>What is played, and how.</summary>
public sealed class PlayOptions
{
    /// <summary>The project's folder. Nothing in it is written but what a build makes (<c>bin</c> and <c>obj</c>).</summary>
    public required string ProjectFolder { get; init; }

    /// <summary>The project of the game, from the project's folder.</summary>
    public string GameProject { get; init; } = "Game/Game.csproj";

    /// <summary>The scene it starts in, <c>res://levels/two.json</c> or <c>uid://…</c>; null is the project's main one.</summary>
    public string? Scene { get; init; }

    /// <summary>A folder laid over the project's, with what is changed and not saved: <c>levels/two.json</c> in it is
    /// played instead of the project's. Null for none.</summary>
    public string? OverlayFolder { get; init; }

    /// <summary>Where the player is to begin, <c>X,Y[,Z[,TURN]]</c> with the turn in degrees; null as the game says.</summary>
    public string? At { get; init; }

    /// <summary>It stands still once its first frame is drawn, until it is told <c>game.pause off</c>.</summary>
    public bool StartsHeld { get; init; }

    /// <summary>Which player it is for, where several games are played at once: <c>GameApplication.Player</c>.</summary>
    public int Player { get; init; } = 1;

    /// <summary>The folder for what the game saves (<c>user://</c>), so that two at once do not write the same files; null for the game's own.</summary>
    public string? UserFolder { get; init; }

    /// <summary>The graphics card, by its LUID, of who shows the game's picture itself (<see cref="LiveGame.ShowInAsync"/>): the game draws on that one, and
    /// its window does not come up unless it is told to, or gets no pictures within a few seconds. Null has it in its own window.</summary>
    public ulong? ShownOnCard { get; init; }

    /// <summary>The film to be made of the scene, instead of the game being played: it has no window, and ends with the film. <see cref="PlaySession.FilmGoesOn"/> tells how
    /// far it is. Null to play it.</summary>
    public FilmOrder? Film { get; init; }

    /// <summary>Release runs at the game's full speed, and leaves the Debug build to the programmer's own tools.</summary>
    public string Configuration { get; init; } = "Release";

    /// <summary>The game's assembly, whole, as one that follows its code has built it already: it is started as it is, and nothing is
    /// built. Null to build the project.</summary>
    public string? Program { get; init; }

    /// <summary>Whether the game is built first; without it the last build is played.</summary>
    public bool Build { get; init; } = true;

    /// <summary>Further arguments of the game: <c>--size 1280x720</c>, <c>--headless</c>.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Set for the build and for the game over what this program has.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>How long a game asked to stop has before it is ended by force.</summary>
    public TimeSpan StopTime { get; init; } = TimeSpan.FromSeconds(3);
}
