namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>Shows how far the ray it is on goes until it hits something: as a rod of light, as a dot and as a number. It says so too when
/// something comes in its way.</summary>
public sealed class Beam : Script
{
    /// <summary>A rod one metre long, which goes from here to -z.</summary>
    public Component<Transform3D> Rod;
    /// <summary>What lies where the ray ends. With none its end is not marked.</summary>
    public Component<Transform3D> Dot;
    /// <summary>The words that say how far it is. With none it is not said.</summary>
    public Component<Text3D> Distance;

    /// <summary>Something came in the way.</summary>
    [Message] public readonly record struct Cut;
    /// <summary>Nothing is in the way any more.</summary>
    [Message] public readonly record struct Whole;

    private bool _isCut;

    protected override void OnUpdate(float delta)
    {
        var ray = Entity.Get<RayCast3D>().Value;
        var end = ray.Colliding ? ray.Point : Entity.ToWorld(ray.Target);
        var far = Vector3.Distance(end, Entity.WorldPosition);
        if (Rod.Exists) Rod.Value.Scale = new(1, 1, far);
        if (Dot.Exists) Dot.Entity.SetWorldPlace(end, Quaternion.Identity);
        if (Distance.Exists) Distance.Entity.SetText($"{far:0.00} m");
        if (ray.Colliding == _isCut) return;
        _isCut = ray.Colliding;
        if (_isCut) Send(new Cut());
        else Send(new Whole());
    }
}
