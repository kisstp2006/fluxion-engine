namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer3D;

public sealed class MainState : GameState
{
    private Entity _camera;
    private float _yaw = 0.62f, _elevation = 0.42f;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);

        var graphics = Application.Plugins.Service<Graphics3D>();
        var white = graphics.AddMaterial("white", new Material { Color = Vector4.One, Roughness = 0.8f });
        var cube = graphics.AddMesh("cube", Mesh3D.Box(Vector3.One, white));
        World.Spawn(new Transform3D(), MeshInstance3D.Of(cube));

        // The unit cube rests on the floor half a metre below its centre.
        var slate = graphics.AddMaterial("slate", new Material { Color = new(0.055f, 0.065f, 0.09f, 1), Roughness = 1 });
        var floor = graphics.AddMesh("floor", Mesh3D.Plane(24, slate));
        World.Spawn(Transform3D.At(0, -0.5f, 0), MeshInstance3D.Of(floor));
        World.Spawn(new Background3D { Color = new(0.025f, 0.03f, 0.045f, 1) },
            new Environment3D { AmbientIntensity = 3500, Tonemap = Tonemap3D.Neutral });
        var sun = Transform3D.At(-4, 8, 5);
        sun.LookAt(Vector3.Zero, Vector3.UnitY);
        World.Spawn(sun, new DirectionalLight3D { Illuminance = 32_000, AngularSize = 0.15f },
            new Shadow3D { Cascades = 1, MaxDistance = 10 });

        var lens = Camera3D.Orthographic(2.8f, far: 20) with { Jitter = true };
        _camera = World.Spawn(new Transform3D(), lens, Exposure3D.At(13));
        AimCamera();
    }

    protected override void ProcessInput()
    {
        var keys = Application.Input.Keyboard;
        if (keys.JustPressed(Key.Escape)) Application.RequestQuit();
        _yaw += keys.Axis(Key.Left, Key.Right) * World.Time.Delta;
        _elevation = Math.Clamp(_elevation + keys.Axis(Key.Down, Key.Up) * World.Time.Delta, 0.15f, 1.4f);
        AimCamera();
    }

    private void AimCamera()
    {
        ref var camera = ref _camera.Get<Transform3D>().Value;
        camera.Rotation = Quaternion.CreateFromYawPitchRoll(_yaw, -_elevation, 0);
        camera.Position = camera.Back * 5;
    }
}
