namespace {{Namespace}};

public sealed class MainState : GameState
{
    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
    }
}
