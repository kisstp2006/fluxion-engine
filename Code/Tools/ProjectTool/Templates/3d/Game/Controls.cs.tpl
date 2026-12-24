namespace {{Namespace}};

using Fluxion.Core.Diagnostics;

/// <summary>Says in the log which keys there are, as this game has no text on its screen.</summary>
public sealed class Controls : Script
{
    /// <summary>What it says as the game starts.</summary>
    [Multiline] public string Text = "";

    protected override void OnStart() => Log.Info(Text);
}
