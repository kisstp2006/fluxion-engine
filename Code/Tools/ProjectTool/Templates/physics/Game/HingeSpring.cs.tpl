namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>A spring in a hinge: the farther the body is turned from where it wants to be, the harder it is pushed back. A door closes
/// with it, and an arm throws.</summary>
public sealed class HingeSpring : Script
{
    /// <summary>Where it wants to be.</summary>
    [Range(-3.14159, 3.14159), Unit("°")] public float Rest;
    /// <summary>Where it wants to be once it is let loose.</summary>
    [Range(-3.14159, 3.14159), Unit("°")] public float Loose;
    /// <summary>How hard it pushes for each radian it is away.</summary>
    [Range(0, 1000), Unit("N·m")] public float Stiffness = 20;
    /// <summary>How much of its swing it loses: with none it swings on and on.</summary>
    [Range(0, 200)] public float Damping = 4;

    private bool _isLoose;

    [Connectable] public void LetLoose() => _isLoose = true;
    [Connectable] public void Hold() => _isLoose = false;

    protected override void OnFixedUpdate(float delta)
    {
        var hinge = Entity.Get<Joint3D>();
        hinge.Push(((_isLoose ? Loose : Rest) - hinge.Angle) * Stiffness - hinge.Spin * Damping);
    }
}
