namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer3D;

public sealed class MainState : GameState
{
    private Entity _camera, _rotor;
    private float _yaw = 0.5f;
    private bool _turning = true;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);

        World.Spawn(new Background3D { Color = new(0.52f, 0.81f, 0.94f, 1) },
            new Environment3D { AmbientIntensity = 3500, Tonemap = Tonemap3D.Neutral });
        var sun = Transform3D.At(-4, 7, 5);
        sun.LookAt(Vector3.Zero, Vector3.UnitY);
        World.Spawn(sun, DirectionalLight3D.Sun(32_000), new Shadow3D { Cascades = 2, MaxDistance = 25 });

        _rotor = Windmill.Build(World, Application.Plugins.Service<Graphics3D>());
        var lens = Camera3D.Orthographic(7, far: 30) with { Jitter = true };
        _camera = World.Spawn(new Transform3D(), lens, Exposure3D.At(13));
        AimCamera();
        Console.WriteLine({{ControlsLiteral}});
    }

    protected override void ProcessInput()
    {
        var keys = Application.Input.Keyboard;
        if (keys.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keys.JustPressed(Key.Space)) _turning = !_turning;

        var dt = World.Time.Delta;
        if (_turning) _rotor.Get<Transform3D>().Value.RotateZ(-0.7f * dt);
        _yaw += keys.Axis(Key.Left, Key.Right) * dt;
        ref var lens = ref _camera.Get<Camera3D>().Value;
        lens.Size = Math.Clamp(lens.Size + keys.Axis(Key.Up, Key.Down) * 4 * dt, 3, 12);
        AimCamera();
    }

    private void AimCamera()
    {
        var target = new Vector3(0, 0.85f, 0);
        ref var camera = ref _camera.Get<Transform3D>().Value;
        camera.Position = target + new Vector3(10 * MathF.Sin(_yaw), 4.5f, 10 * MathF.Cos(_yaw));
        camera.LookAt(target, Vector3.UnitY);
    }
}
