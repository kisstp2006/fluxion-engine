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
    private Entity _camera;
    private float _yaw = 0.62f, _elevation = 0.42f;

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
        _yaw += keys.Axis(Key.Left, Key.Right) * World.Time.Delta;
        _elevation = Math.Clamp(_elevation + keys.Axis(Key.Down, Key.Up) * World.Time.Delta, 0.15f, 1.4f);

        ref var camera = ref _camera.Get<Transform3D>().Value;
        camera.Rotation = Quaternion.CreateFromYawPitchRoll(_yaw, -_elevation, 0);
        camera.Position = camera.Back * 5;
    }
}
