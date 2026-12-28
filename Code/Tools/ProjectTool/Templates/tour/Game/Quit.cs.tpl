namespace {{Namespace}};

/// <summary>Ends the game by the action quit.</summary>
public sealed class Quit : Script
{
    protected override void OnUpdate(float delta)
    {
        if (Input.Actions["quit"].JustPressed) Application.RequestQuit();
    }
}
