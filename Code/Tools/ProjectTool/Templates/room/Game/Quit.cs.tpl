namespace {{Namespace}};

/// <summary>Ends the game when an action's key is pressed.</summary>
public sealed class Quit : Script
{
    /// <summary>The action that ends it, by its name in the project's settings.</summary>
    public string Action = "quit";

    protected override void OnUpdate(float delta)
    {
        if (Input.Actions[Action].JustPressed) GameState.Running?.Application.RequestQuit();
    }
}
