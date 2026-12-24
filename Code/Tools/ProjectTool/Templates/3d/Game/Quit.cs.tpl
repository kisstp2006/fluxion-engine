namespace {{Namespace}};

using Fluxion.Platform;

/// <summary>Ends the game when a key is pressed.</summary>
public sealed class Quit : Script
{
    /// <summary>The key that ends it.</summary>
    public Key Key = Key.Escape;

    protected override void OnUpdate(float delta)
    {
        if (Input.Keyboard.JustPressed(Key)) Application.RequestQuit();
    }
}
