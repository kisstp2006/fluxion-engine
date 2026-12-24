namespace {{Namespace}};

/// <summary>A lamp that a switch lights.</summary>
public sealed class Lamp : Script
{
    /// <summary>What is there only while it shines: the light, and the bulb that glows.</summary>
    public Entity Glow;

    [Connectable]
    public void Shine(bool isOn)
    {
        if (Glow.IsAlive) Glow.Enabled = isOn;
    }
}
