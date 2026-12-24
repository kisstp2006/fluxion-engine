namespace {{Namespace}};

using System.Numerics;
using Fluxion.Renderer2D;

/// <summary>Floats in the air until the balloon touches it, and then flies to its slot. Copy one in the editor for one more star:
/// what it is linked to is copied with it.</summary>
public sealed class Star : Script
{
    private const float BobsPerSecond = 2, PulsesPerSecond = 3, Pulse = 0.09f, FlySpeed = 12;

    /// <summary>Sent when the balloon touches it. In the scene this is connected to the round, which counts it.</summary>
    [Message] public readonly record struct Collected;

    /// <summary>What collects it.</summary>
    [PointsAt(typeof(Balloon))] public Entity Balloon;
    /// <summary>Where it flies once it is collected. With none it stays where it was.</summary>
    public Component<Transform2D> Slot;
    /// <summary>How near the balloon has to come.</summary>
    [Range(0, 200), Unit("px")] public float Reach = 44;
    /// <summary>How far it rises and sinks.</summary>
    [Range(0, 50), Unit("px")] public float Bob = 6;
    /// <summary>Where in its bobbing it begins. Stars with different numbers do not move in step.</summary>
    [Range(0, 6)] public float Phase;

    private Vector2 _place;
    private bool _isCollected;

    protected override void OnStart() => _place = Entity.Get<Transform2D>().Value.Position;

    /// <summary>Puts it back into the air.</summary>
    [Connectable]
    public void Restart() => _isCollected = false;

    protected override void OnUpdate(float delta)
    {
        var time = (float)Time.Elapsed;
        var floating = _place + new Vector2(0, Bob * MathF.Sin(BobsPerSecond * time + Phase));
        if (!_isCollected && Balloon.IsAlive && Vector2.Distance(Balloon.Get<Transform2D>().Value.Position, floating) <= Reach)
        {
            _isCollected = true;
            Send(new Collected());
        }

        ref var star = ref Entity.Get<Transform2D>().Value;
        if (!_isCollected)
        {
            star.Position = floating;
            star.ScaleX = star.ScaleY = 1 + Pulse * MathF.Sin(PulsesPerSecond * time + Phase);
        }
        else if (Slot.Exists)
        {
            // A collected star flies to its slot instead of disappearing.
            star.Position = Vector2.Lerp(star.Position, Slot.Value.Position, 1 - MathF.Exp(-FlySpeed * delta));
            star.ScaleX = star.ScaleY = Slot.Value.ScaleX;
        }
    }
}
