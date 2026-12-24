namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Platform;

/// <summary>Turns the sails of the mill, and holds them when a key is pressed.</summary>
public sealed class Sails : Script
{
    /// <summary>How fast they turn. Less than nought turns them the other way.</summary>
    [Range(-2 * MathF.PI, 2 * MathF.PI), Unit("°/s")] public float Speed = float.DegreesToRadians(40);
    /// <summary>Whether they turn from the start.</summary>
    public bool IsTurning = true;
    /// <summary>The key that holds them and lets them go.</summary>
    public Key HoldKey = Key.Space;

    /// <summary>Holds them, or lets them go again. A button or an area of the scene may be connected to this too.</summary>
    [Connectable]
    public void Toggle() => IsTurning = !IsTurning;

    protected override void OnUpdate(float delta)
    {
        if (Input.Keyboard.JustPressed(HoldKey)) Toggle();

        // The sails hang from the hub, so only it needs to turn.
        if (IsTurning) Entity.Get<Transform3D>().Value.RotateZ(-Speed * delta);
    }
}
