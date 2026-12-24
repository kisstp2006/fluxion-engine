namespace {{Namespace}};

/// <summary>Something that hands can use. What comes of it is connected in the scene: a door to open, a switch to flip.</summary>
public sealed class Usable : Script
{
    /// <summary>Hands used it.</summary>
    [Message] public readonly record struct Used;

    /// <summary>What using it does, as the player reads it after the key.</summary>
    public string Text = "Use";

    [Connectable]
    public void Use() => Send(new Used());
}
