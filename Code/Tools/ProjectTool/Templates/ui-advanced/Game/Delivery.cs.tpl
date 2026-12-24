namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>On a button: a way of delivery, called what the button says. Copy one of the buttons in the editor for one more. One made
/// by code, with <c>World.Spawn</c>, inherits the theme of the controls it is put among as well.</summary>
public sealed class Delivery : Script
{
    /// <summary>What it costs.</summary>
    [Range(0, 100, Step = 0.5), Unit("$")] public float Cost;

    public string Name => Entity.UiText();
}
