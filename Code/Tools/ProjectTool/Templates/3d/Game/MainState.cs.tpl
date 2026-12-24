namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer3D;

/// <summary>What moves in scenes/main.json, where the mill, its valley, the light and the camera stand.</summary>
public sealed class MainState : GameState
{
    private Entity _camera, _sails;
    private float _yaw = 0.5f;
    private bool _turning = true;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
        _camera = World.FindByName("Camera");
        _sails = World.FindPath("Mill/Sails");
        Console.WriteLine({{ControlsLiteral}});
    }

    protected override void ProcessInput()
    {
        var keys = Application.Input.Keyboard;
        if (keys.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keys.JustPressed(Key.Space)) _turning = !_turning;

        // The sails hang from the hub, so only it needs to turn.
        var dt = World.Time.Delta;
        if (_turning && _sails.IsAlive) _sails.Get<Transform3D>().Value.RotateZ(-0.7f * dt);
        if (!_camera.IsAlive) return;
        _yaw += keys.Axis(Key.Left, Key.Right) * dt;
        ref var lens = ref _camera.Get<Camera3D>().Value;
        lens.Size = Math.Clamp(lens.Size + keys.Axis(Key.Up, Key.Down) * 4 * dt, 3, 12);

        var target = new Vector3(0, 0.85f, 0);
        ref var camera = ref _camera.Get<Transform3D>().Value;
        camera.Position = target + new Vector3(10 * MathF.Sin(_yaw), 4.5f, 10 * MathF.Cos(_yaw));
        camera.LookAt(target, Vector3.UnitY);
    }
}
