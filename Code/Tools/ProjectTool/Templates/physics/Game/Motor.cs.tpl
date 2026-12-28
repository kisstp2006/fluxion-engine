namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Turns the body it is on about its hinge, as fast as it is told and with no more strength than it has.</summary>
public sealed class Motor : Script
{
    public bool IsOn = true;
    /// <summary>How fast it is to turn; the other way round below 0.</summary>
    [Range(-40, 40), Unit("rad/s")] public float Speed = 2;
    /// <summary>The hardest it can push. What is heavier than that stops it.</summary>
    [Range(0, 500), Unit("N·m")] public float Strength = 40;
    /// <summary>How hard it pushes for each radian a second that is missing.</summary>
    [Range(0, 200)] public float Eagerness = 20;

    private const float Still = 0.01f;

    [Connectable] public void TurnOn() => IsOn = true;
    [Connectable] public void TurnOff() => IsOn = false;
    [Connectable] public void Switch() => IsOn = !IsOn;

    protected override void OnFixedUpdate(float delta)
    {
        if (!IsOn) return;
        var hinge = Entity.Get<Joint3D>();
        var missing = Speed - hinge.Spin;
        // What is pushed stays awake. What stands, and is to, may sleep.
        if (Speed == 0 && MathF.Abs(missing) < Still) return;
        hinge.Push(Math.Clamp(missing * Eagerness, -Strength, Strength));
    }
}
