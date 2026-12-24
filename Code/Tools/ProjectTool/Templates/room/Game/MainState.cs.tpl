namespace {{Namespace}};

/// <summary>Opens the main scene and adds nothing to it: what happens there is done by the scripts on the things in it.</summary>
public sealed class MainState : GameState
{
    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
    }
}
