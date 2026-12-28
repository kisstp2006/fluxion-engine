using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Makes a thing soft: pressed, it gets flat and wide, or long and thin, and swings back as if on a spring.</summary>
public sealed class Squash : Script
{
    /// <summary>What share of its height it loses when it is pressed as hard as can be.</summary>
    [Range(0, 0.9)] public float Most = 0.26f;
    /// <summary>How many times a second it swings.</summary>
    [Unit("1/s"), Range(0.5, 20)] public float Swings = 4;
    /// <summary>How soon it comes to rest: at 1 it goes back without swinging.</summary>
    [Range(0.05, 1)] public float Damping = 0.45f;

    /// <summary>What is smaller than this is not seen any more.</summary>
    private const float Unseen = 0.001f;

    private Vector2 _size;
    private float _flat, _speed;

    protected override void OnStart()
    {
        ref var transform = ref Entity.Get<Transform2D>().Value;
        _size = new(transform.ScaleX, transform.ScaleY);
    }

    /// <summary>Flattens it: hardly at 0, and as far as it goes at 1. Less than nought draws it long, down to -1.</summary>
    [Connectable]
    public void Press(float strength) => (_flat, _speed) = (Math.Clamp(strength, -1, 1) * Most, 0);

    protected override void OnUpdate(float delta)
    {
        if (_flat == 0 && _speed == 0) return;
        var turn = MathF.Tau * Swings;
        _speed -= (turn * turn * _flat + 2 * Damping * turn * _speed) * delta;
        _flat += _speed * delta;
        if (MathF.Abs(_flat) < Unseen && MathF.Abs(_speed) < Unseen * turn) (_flat, _speed) = (0, 0);
        ref var transform = ref Entity.Get<Transform2D>().Value;
        // What it loses in height it gains in width.
        (transform.ScaleX, transform.ScaleY) = (_size.X * (1 + _flat), _size.Y * (1 - _flat));
    }
}
