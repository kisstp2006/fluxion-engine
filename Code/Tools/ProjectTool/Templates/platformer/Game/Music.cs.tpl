using Fluxion.Plugins.Audio;

namespace {{Namespace}};

/// <summary>Holds the tune beside it, or lets it go on, when an action's key is pressed.</summary>
public sealed class Music : Script
{
    /// <summary>The action that does it, by its name in the project's settings.</summary>
    public string Action = "music";

    protected override void OnUpdate(float delta)
    {
        ref var player = ref Entity.Get<AudioPlayer>().Value;
        if (Input.Actions[Action].JustPressed) player.Paused = !player.Paused;
    }
}
