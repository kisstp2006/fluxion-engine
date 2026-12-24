namespace {{Namespace}};

using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer2D;

/// <summary>Moves the square of scenes/main.json.</summary>
public sealed class MainState : GameState
{
    private const float Width = 960, Height = 540, Speed = 260;
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right);
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down);
    private Entity _square;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
        _square = World.FindByName("Square");
    }

    protected override void ProcessInput()
    {
        var input = Application.Input;
        if (input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (!_square.IsAlive) return;

        var direction = new Vector2(input.AxisOf(Horizontal), input.AxisOf(Vertical));
        if (direction.LengthSquared() > 1) direction = Vector2.Normalize(direction);

        ref var square = ref _square.Get<Transform2D>().Value;
        square.Position += direction * Speed * World.Time.Delta;

        // The transform is at the center, so leave half a square at each edge.
        var half = _square.Get<Sprite2D>().Value.Width / 2;
        square.Position = Vector2.Clamp(square.Position, new(half), new(Width - half, Height - half));
    }
}
