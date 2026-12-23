namespace {{Namespace}};

using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer2D;

public sealed class MainState : GameState
{
    private const float Width = 960, Height = 540;
    private const float Size = 56, Speed = 260;
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right);
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down);
    private Entity _square;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);

        World.Module<Scene2D>().ClearColor = Color.Hex(0x151A24);
        var center = Transform2D.At(Width / 2, Height / 2);
        World.Spawn(center, Camera2D.Fitting(Width, Height));
        _square = World.Spawn(center, Sprite2D.Solid(Color.White, Size, Size));
    }

    protected override void ProcessInput()
    {
        var input = Application.Input;
        if (input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();

        var direction = new Vector2(input.AxisOf(Horizontal), input.AxisOf(Vertical));
        if (direction.LengthSquared() > 1) direction = Vector2.Normalize(direction);

        ref var square = ref _square.Get<Transform2D>().Value;
        square.Position += direction * Speed * World.Time.Delta;

        // The transform is at the center, so leave half a square at each edge.
        const float half = Size / 2;
        square.Position = Vector2.Clamp(square.Position, new(half), new(Width - half, Height - half));
    }
}
