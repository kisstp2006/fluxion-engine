namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>A sheet over the whole picture that gets dark and clear again. In the scene it is clear, so that it hides nothing in the editor;
/// the game begins dark.</summary>
public sealed class Fade : Script
{
    /// <summary>How long it takes from clear to dark.</summary>
    [Range(0.05, 5), Unit("s")] public float Takes = 0.4f;

    private float _dark = 1, _wanted;

    /// <summary>Hides the picture.</summary>
    [Connectable] public void Darken() => _wanted = 1;

    /// <summary>Lets it be seen again.</summary>
    [Connectable] public void Clear() => _wanted = 0;

    protected override void OnUpdate(float delta)
    {
        var step = delta / Takes;
        _dark += Math.Clamp(_wanted - _dark, -step, step);
        Entity.Get<ColorRect>().Value.Color.A = Smooth.Step(_dark);
    }
}
