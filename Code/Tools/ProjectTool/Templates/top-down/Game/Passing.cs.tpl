using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Is seen for a moment only: smoke, a flash, a number. It grows, goes through the pictures of its sheet and fades, and then it is switched off, ready
/// for the next time.</summary>
public sealed class Passing : Script
{
    /// <summary>How long it is seen.</summary>
    [Unit("s"), Range(0.01, 20)] public float SeenTime = 0.4f;
    /// <summary>How large it is at the beginning.</summary>
    [Range(0, 10)] public float FromSize = 0.5f;
    /// <summary>How large it gets.</summary>
    [Range(0, 10)] public float ToSize = 1;
    /// <summary>How far it goes up the picture.</summary>
    [Unit("px"), Range(-500, 500)] public float Rises;
    /// <summary>How many pictures its sheet has beside each other.</summary>
    [Range(1, 64)] public int Pictures = 1;
    /// <summary>Whether it is turned another way each time.</summary>
    public bool TurnedAnyWay;
    /// <summary>Whether it begins anew each time it is over, such as the waves on water.</summary>
    public bool Again;

    private float _age, _alpha, _start;

    protected override void OnStart() => _alpha = Entity.TryGet<Sprite2D>(out var sprite) ? sprite.Value.Tint.A : Entity.Get<Text2D>().Value.Color.A;

    /// <summary>Is seen again from its beginning, where it is now.</summary>
    public void Begin()
    {
        ref var place = ref Entity.Get<Transform2D>().Value;
        (_age, _start) = (0, place.Y);
        if (TurnedAnyWay) place.Rotation = Randomness.Range(0, MathF.Tau);
    }

    protected override void OnUpdate(float delta)
    {
        _age += delta / SeenTime;
        if (_age >= 1 && !Again)
        {
            var thing = Entity;
            thing.Enabled = false;
            return;
        }
        _age %= 1;
        // Quick at first, and then slower.
        var through = 1 - (1 - _age) * (1 - _age);
        ref var place = ref Entity.Get<Transform2D>().Value;
        place.ScaleX = place.ScaleY = float.Lerp(FromSize, ToSize, through);
        place.Y = _start - Rises * through;
        var alpha = _alpha * (1 - _age * _age);
        if (Entity.TryGet<Text2D>(out var text)) text.Value.Color.A = alpha;
        if (!Entity.TryGet<Sprite2D>(out var sprite)) return;
        sprite.Value.Tint.A = alpha;
        if (Pictures > 1) sprite.Value.Region = Region.Cell((uint)(_age * Pictures), (uint)Pictures, 1);
    }
}
