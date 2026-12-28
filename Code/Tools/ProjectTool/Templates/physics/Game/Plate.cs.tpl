namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>A plate on the floor that knows whether something stands on it. What counts is what its area can see: in the scene, only crates
/// are on that layer.</summary>
public sealed class Plate : Script
{
    /// <summary>What is there only while something stands on it.</summary>
    public Entity Shine;

    /// <summary>Something came onto it.</summary>
    [Message] public readonly record struct Pressed;
    /// <summary>Nothing is on it any more.</summary>
    [Message] public readonly record struct Released;

    public bool IsPressed { get; private set; }

    protected override void OnStart() => Shine.Enabled = false;

    protected override void OnFixedUpdate(float delta)
    {
        if (Entity.HasOverlappingBodies() == IsPressed) return;
        IsPressed = !IsPressed;
        Shine.Enabled = IsPressed;
        if (IsPressed) Send(new Pressed());
        else Send(new Released());
    }
}
