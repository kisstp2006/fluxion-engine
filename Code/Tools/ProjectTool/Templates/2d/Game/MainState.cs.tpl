namespace {{Namespace}};

using System;
using System.Linq;
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer2D;
using Gameplay;

/// <summary>What moves in scenes/main.json, where the valley, the balloon and the stars stand.</summary>
public sealed class MainState : GameState
{
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right).WithPadX();
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down).WithPadY();

    private Flight _flight = null!;
    private Vector2 _start;
    private Vector2[] _places = [];
    private Entity _balloon, _hint;
    private Entity[] _stars = [], _slots = [];

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
        _balloon = World.FindByName("Balloon");
        _hint = World.FindByName("Hint");
        _slots = Under("Slots");
        // A star needs a slot to fly to.
        _stars = [.. Under("Stars").Take(_slots.Length)];
        _places = [.. _stars.Select(star => star.Get<Transform2D>().Value.Position)];
        if (_balloon.IsAlive) _start = _balloon.Get<Transform2D>().Value.Position;
        _flight = new Flight(_start, _places);
    }

    private Entity[] Under(string name)
    {
        var parent = World.FindByName(name);
        return parent.IsAlive ? [.. parent.Children] : [];
    }

    protected override void ProcessInput()
    {
        var input = Application.Input;
        if (input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (input.Keyboard.JustPressed(Key.R)) _flight = new Flight(_start, _places);
        if (!_balloon.IsAlive) return;

        var time = (float)World.Time.Elapsed;
        _flight.Update(new Vector2(input.AxisOf(Horizontal), input.AxisOf(Vertical)), World.Time.Delta, time);
        ref var balloon = ref _balloon.Get<Transform2D>().Value;
        balloon.Position = _flight.Balloon;
        balloon.Rotation = _flight.Velocity.X * 0.00055f + 0.025f * MathF.Sin(time);

        // A collected star flies to its slot instead of disappearing.
        for (var i = 0; i < _stars.Length; i++)
        {
            ref var star = ref _stars[i].Get<Transform2D>().Value;
            if (_flight.Collected(i))
            {
                var slot = _slots[i].Get<Transform2D>().Value;
                star.Position = Vector2.Lerp(star.Position, slot.Position, 1 - MathF.Exp(-12 * World.Time.Delta));
                star.ScaleX = star.ScaleY = slot.ScaleX;
            }
            else
            {
                star.Position = _flight.Star(i, time);
                star.ScaleX = star.ScaleY = 1 + 0.09f * MathF.Sin(3 * time + i);
            }
        }
        if (_hint.IsAlive)
            _hint.SetText(_flight.Score == _flight.StarCount
                ? "All stars collected!     Press R to fly again"
                : "Collect the stars     •     WASD or arrows to fly     •     R to restart");
    }
}
