namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer3D;

/// <summary>Turns the camera of scenes/main.json round the cube there.</summary>
public sealed class MainState : GameState
{
    private const float Lowest = 0.15f, Highest = 1.4f;
    private Entity _camera;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
        _camera = World.FindByName("Camera");
    }

    protected override void ProcessInput()
    {
        var keys = Application.Input.Keyboard;
        if (keys.JustPressed(Key.Escape)) Application.RequestQuit();
        if (!_camera.IsAlive) return;
        var turn = keys.Axis(Key.Left, Key.Right) * World.Time.Delta;
        var climb = keys.Axis(Key.Down, Key.Up) * World.Time.Delta;
        if (turn == 0 && climb == 0) return;

        // From where the scene has it, and as far from the cube.
        ref var camera = ref _camera.Get<Transform3D>().Value;
        var distance = camera.Position.Length();
        var elevation = MathF.Asin(Math.Clamp(camera.Back.Y, -1, 1));
        camera.RotateY(turn);
        camera.RotateLocal(Vector3.UnitX, elevation - Math.Clamp(elevation + climb, Lowest, Highest));
        camera.Position = camera.Back * distance;
    }
}
