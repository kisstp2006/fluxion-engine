namespace {{Namespace}}.Gameplay;

using System;
using System.Numerics;

/// <summary>Fly over the valley and touch each star with the balloon.</summary>
internal sealed class Flight
{
    public const float Width = 960, Height = 540;
    private const float Speed = 235;
    private static readonly Vector2[] Stars = [
        new(148, 281), new(301, 112), new(457, 349), new(604, 137), new(810, 263)
    ];

    private readonly bool[] _collected = new bool[Stars.Length];
    private Vector2 _position = new(346, 239);
    public Vector2 Velocity { get; private set; }
    public Vector2 Balloon { get; private set; }
    public int Score { get; private set; }
    public int StarCount => Stars.Length;
    public bool Collected(int index) => _collected[index];

    public Vector2 Star(int index, float time) =>
        Stars[index] + new Vector2(0, 6 * MathF.Sin(2 * time + index));

    public void Update(Vector2 input, float delta, float time)
    {
        // Keep diagonals at the same speed. Ease into turns and drift to a stop.
        if (input.LengthSquared() > 1) input = Vector2.Normalize(input);
        Velocity = Vector2.Lerp(Velocity, input * Speed, 1 - MathF.Exp(-8 * delta));
        _position = Vector2.Clamp(_position + Velocity * delta, new(44, 99), new(Width - 44, Height - 98));
        Balloon = _position + new Vector2(0, 4 * MathF.Sin(1.7f * time));

        for (var i = 0; i < StarCount; i++)
        {
            if (_collected[i] || Vector2.Distance(Balloon, Star(i, time)) > 44) continue;
            _collected[i] = true;
            Score++;
        }
    }
}
