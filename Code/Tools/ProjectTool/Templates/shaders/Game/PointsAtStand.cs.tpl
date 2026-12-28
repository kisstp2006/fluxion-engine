namespace {{Namespace}};

using Fluxion.Platform;
using Fluxion.Renderer3D;

/// <summary>Lets the mouse choose while all of the stands are seen: a ring of light lies round the one that is pointed at, the words tell of
/// it, and a click goes there. It is on the tour's camera.</summary>
public sealed class PointsAtStand : Script
{
    /// <summary>The ring of light.</summary>
    public Component<Transform3D> Ring;
    /// <summary>How far from a stand's middle the mouse may be.</summary>
    [Range(0.1, 5), Unit("m")] public float Reach = 0.8f;
    /// <summary>How high over its foot that middle is.</summary>
    [Range(0, 3), Unit("m")] public float Middle = 0.3f;
    /// <summary>How soon the ring opens: how much of it is missing after a second is e to the minus this.</summary>
    [Range(1, 40)] public float Quickness = 14;

    // A ring of no size at all has no way up, so a little is always left.
    private const float Closed = 0.001f;

    private TourCamera? _tour;
    private IReadOnlyList<Stand> _stands = [];
    private Stand? _at;
    private bool _hasMoved;
    private float _open = Closed;

    protected override void OnStart() => (_tour, _stands) = (Entity.GetScript<TourCamera>(), World.AllScripts<Stand>());

    protected override void OnUpdate(float delta)
    {
        var at = _tour?.Seen is null && _hasMoved ? PointedAt() : null;
        if (at != _at && _tour?.Seen is null) _tour?.Tell(at);
        _at = at;
        _open = float.Lerp(_open, at is null ? Closed : 1, 1 - MathF.Exp(-Quickness * delta));
        ref var ring = ref Ring.Value;
        ring.Scale = new Vector3(_open);
        if (at is not null) ring.Position = at.Entity.WorldPosition with { Y = ring.Position.Y };
    }

    protected override void OnUnhandledInput(InputEvent input)
    {
        _hasMoved |= input is MouseMotionEvent;
        if (_at is not null && input is MouseButtonEvent { Button: MouseButton.Left, Pressed: true }) _tour?.See(_at);
    }

    /// <summary>The stand that the look through the mouse passes nearest by, if any.</summary>
    private Stand? PointedAt()
    {
        if (World.Module<Scene3D>().RayThrough(Input.Mouse.Position) is not var (from, along)) return null;
        var (nearest, least) = (default(Stand), Reach);
        foreach (var stand in _stands)
        {
            var to = stand.Entity.WorldPosition + Vector3.UnitY * Middle - from;
            var aside = (to - along * Vector3.Dot(to, along)).Length();
            if (aside < least) (nearest, least) = (stand, aside);
        }
        return nearest;
    }
}
