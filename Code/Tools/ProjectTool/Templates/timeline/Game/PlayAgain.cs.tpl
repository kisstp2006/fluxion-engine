namespace {{Namespace}};

using Fluxion.Platform;
using Fluxion.Plugins.Timeline;

/// <summary>Plays the timeline beside it again when a key is pressed, and ends the game with another.</summary>
public sealed class PlayAgain : Script
{
    /// <summary>The key that plays it from its start.</summary>
    public Key Again = Key.Space;
    /// <summary>The key that ends the game.</summary>
    public Key Quit = Key.Escape;

    protected override void OnUpdate(float delta)
    {
        if (Input.Keyboard.JustPressed(Again)) Entity.Get<TimelinePlayer>().Value.Play();
        if (Input.Keyboard.JustPressed(Quit)) Application.RequestQuit();
    }
}
