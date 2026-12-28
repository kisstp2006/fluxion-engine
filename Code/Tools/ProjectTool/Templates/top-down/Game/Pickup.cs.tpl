using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Lies in the garden for a while, flies to the machine when that comes near, and does it good.</summary>
public sealed class Pickup : Script
{
    /// <summary>How many hearts it brings.</summary>
    [Range(0, 10)] public int Hearts;
    /// <summary>For how long it makes the shots stronger.</summary>
    [Unit("s"), Range(0, 60)] public float StrongTime;
    /// <summary>How long it lies there.</summary>
    [Unit("s"), Range(1, 120)] public float LieTime = 11;
    /// <summary>For how long it blinks before it is gone.</summary>
    [Unit("s"), Range(0, 10)] public float BlinkTime = 3;
    /// <summary>From how far the machine draws it.</summary>
    [Unit("tiles"), Range(0, 10)] public float DrawnFrom = 2.2f;
    /// <summary>How fast it flies then.</summary>
    [Unit("tiles/s"), Range(0, 50)] public float DrawnSpeed = 9;
    /// <summary>What bobs up and down.</summary>
    [PointsAt(typeof(Transform2D))] public Entity Picture;
    /// <summary>How far it bobs.</summary>
    [Unit("px"), Range(0, 50)] public float Bobs = 5;

    private const float BobsASecond = 0.8f, BlinksASecond = 5, TakenAt = 0.45f, PopTime = 0.25f, PopTo = MathF.PI * 0.6f;

    private Machine _machine = null!;
    private Arena _arena = null!;
    private float _age;

    private bool IsBlinkedAway => _age > LieTime - BlinkTime && MathF.Sin(MathF.Tau * BlinksASecond * _age) < 0;

    protected override void OnStart() => (_machine, _arena) = (this.Need<Machine>(), this.Need<Arena>());

    protected override void OnUpdate(float delta)
    {
        _age += delta;
        Bob();
        ref var place = ref Entity.Get<Transform2D>().Value;
        var to = (_machine.Place - place.Position) / _arena.TileSize;
        var isDrawn = to.Length() < DrawnFrom && !_machine.Entity.GetScript<Life>()!.IsOver;
        if (isDrawn) place.Position += Vector2.Normalize(to) * DrawnSpeed * (1 - to.Length() / DrawnFrom) * _arena.TileSize * delta;
        if (isDrawn && to.Length() < TakenAt) BeTaken();
        else if (_age > LieTime) Entity.Despawn();
    }

    private void Bob()
    {
        ref var picture = ref Picture.Get<Transform2D>().Value;
        picture.Y = -Bobs * (1 + MathF.Sin(MathF.Tau * BobsASecond * _age));
        // It pops up to its size, and a little past it.
        picture.ScaleX = picture.ScaleY = IsBlinkedAway ? 0 : MathF.Sin(MathF.Min(_age / PopTime, 1) * PopTo) / MathF.Sin(PopTo);
    }

    private void BeTaken()
    {
        if (Hearts > 0) _machine.Entity.GetScript<Life>()!.Gain(Hearts);
        if (StrongTime > 0) _machine.Entity.GetScript<Gun>()!.Strengthen(StrongTime);
        _machine.Take(Hearts > 0);
        Entity.Despawn();
    }
}
