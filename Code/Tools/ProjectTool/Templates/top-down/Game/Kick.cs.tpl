using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Jumps back when it is kicked and comes to its place again, as the head of the machine does with each shot.</summary>
public sealed class Kick : Script
{
    /// <summary>How far it jumps.</summary>
    [Unit("px"), Range(0, 200)] public float Far = 7;
    /// <summary>About how long it takes to come back.</summary>
    [Unit("s"), Range(0.01, 2)] public float BackTime = 0.05f;

    private Vector2 _place, _away;

    protected override void OnStart() => _place = Entity.Get<Transform2D>().Value.Position;

    /// <summary>Kicks it against this way.</summary>
    [Connectable]
    public void Against(Vector2 way) => _away = -way * Far;

    protected override void OnUpdate(float delta)
    {
        _away *= MathF.Exp(-delta / BackTime);
        Entity.Get<Transform2D>().Value.Position = _place + _away;
    }
}
