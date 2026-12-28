namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Turns the camera's lens to what is looked at: the stand the camera is at is sharp, and the hall behind it is not. It is on the
/// tour's camera.</summary>
public sealed class KeepsSharp : Script
{
    /// <summary>How far away it is sharp on the way to where all of the stands are seen. There all is sharp, and the lens costs nothing.</summary>
    [Range(1, 100), Unit("m")] public float Overview = 18;
    /// <summary>How soon the lens is turned: how much of the way is left after a second is e to the minus this.</summary>
    [Range(1, 20)] public float Quickness = 5;

    private const float AsGoodAsThere = 0.97f;

    private TourCamera? _tour;
    private Component<DepthOfField3D> _lens;
    private float _focus;

    protected override void OnStart()
    {
        (_tour, _lens) = (Entity.GetScript<TourCamera>(), Entity.Get<DepthOfField3D>());
        _focus = Overview;
    }

    protected override void OnUpdate(float delta)
    {
        var stand = _tour?.Seen;
        var wanted = stand is null ? Overview : Vector3.Distance(Entity.WorldPosition, stand.Entity.WorldPosition + Vector3.UnitY * stand.Middle);
        _focus = float.Lerp(_focus, wanted, 1 - MathF.Exp(-Quickness * delta));
        var isUsed = stand is not null || _focus < Overview * AsGoodAsThere;
        if (_lens.Enabled != isUsed) _lens.Enabled = isUsed;
        if (isUsed) _lens.Value.FocusDistance = _focus;
    }
}
