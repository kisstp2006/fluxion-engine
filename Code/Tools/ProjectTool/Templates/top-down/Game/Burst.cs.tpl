using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The bits that a critter falls into, all that are under it. They fly off, bounce, lie there for a while and fade.</summary>
public sealed class Burst : Script
{
    /// <summary>How fast the quickest bit flies.</summary>
    [Unit("px/s"), Range(0, 3000)] public float Speed = 330;
    /// <summary>How much of that goes where the shot went.</summary>
    [Range(0, 1)] public float Along = 0.45f;
    /// <summary>How fast the bits fly up.</summary>
    [Unit("px/s"), Range(0, 3000)] public float SpeedUp = 330;
    /// <summary>How quickly they fall.</summary>
    [Unit("px/s²"), Range(1, 5000)] public float Fall = 900;
    /// <summary>How long they lie there.</summary>
    [Unit("s"), Range(0, 60)] public float LieTime = 5;
    /// <summary>How long they take to fade.</summary>
    [Unit("s"), Range(0.05, 10)] public float FadeTime = 1.5f;

    /// <summary>How the sheet is divided: the first bits are of brass and steel, the others of tin that has the color of the critter.</summary>
    private const int Kinds = 8, MetalKinds = 4;
    /// <summary>How much of its speed a bit keeps when it bounces.</summary>
    private const float Bounce = 0.42f;
    /// <summary>What is higher is seen farther up the picture, by so much.</summary>
    private const float Lean = 0.5f;

    private struct Bit
    {
        public Component<Transform2D> Place;
        public Component<Sprite2D> Picture;
        public Vector2 Ground, Speed;
        public float Height, SpeedUp, Spin;
    }

    private Bit[] _bits = [];
    private Arena _arena = null!;
    private float _age;

    private void Collect()
    {
        _arena = this.Need<Arena>();
        Entity[] children = [.. Entity.Children];
        _bits = [.. children.Select(child => new Bit { Place = child.Get<Transform2D>(), Picture = child.Get<Sprite2D>() })];
    }

    public void Throw(Vector2 at, Vector2 way, Color tin)
    {
        if (_bits.Length == 0) Collect();
        _age = 0;
        foreach (ref var bit in _bits.AsSpan())
        {
            var (sine, cosine) = MathF.SinCos(Randomness.Range(0, MathF.Tau));
            bit.Speed = (new Vector2(cosine, sine) * Randomness.Range(0.2f, 1) * (1 - Along) + way * Randomness.Range(0, Along)) * Speed;
            (bit.Ground, bit.Height, bit.SpeedUp, bit.Spin) = (at, 0, SpeedUp * Randomness.Range(0.4f, 1), Randomness.Range(-15, 15));
            var kind = Randomness.Int(0, Kinds);
            bit.Picture.Value.Region = Region.Cell((uint)kind, Kinds, 1);
            bit.Picture.Value.Tint = kind < MetalKinds ? Color.White : tin;
        }
    }

    protected override void OnUpdate(float delta)
    {
        _age += delta;
        if (_age > LieTime + FadeTime) TurnOff();
        var alpha = Math.Clamp((LieTime + FadeTime - _age) / FadeTime, 0, 1);
        foreach (ref var bit in _bits.AsSpan())
        {
            Move(ref bit, delta);
            ref var place = ref bit.Place.Value;
            place.Position = bit.Ground - new Vector2(0, bit.Height * Lean);
            place.Rotation += bit.Spin * delta;
            (bit.Picture.Value.Tint.A, bit.Picture.Value.SortOrder) = (alpha, bit.Ground.Y);
        }
    }

    private void TurnOff()
    {
        var burst = Entity;
        burst.Enabled = false;
    }

    private void Move(ref Bit bit, float delta)
    {
        var next = bit.Ground + bit.Speed * delta;
        var (column, row) = _arena.CellOf(next);
        if (_arena.IsWall(column, row)) bit.Speed *= -Bounce;
        else bit.Ground = next;
        bit.SpeedUp -= Fall * delta;
        bit.Height += bit.SpeedUp * delta;
        if (bit.Height > 0) return;
        // It is on the ground: up again, but less each time.
        (bit.Height, bit.SpeedUp) = (0, bit.SpeedUp < -Fall * 0.1f ? -bit.SpeedUp * Bounce : 0);
        (bit.Speed, bit.Spin) = (bit.Speed * Bounce, bit.Spin * Bounce);
    }
}
