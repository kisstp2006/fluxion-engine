// SPDX-License-Identifier: MIT OR Apache-2.0
// A building of many rooms, each full of things, to see how much the renderer takes: floors and walls with doorways,
// crates, shelves, a ball of many triangles that turns, a hundred little things and a lamp a room. The camera walks
// through the middle row, looking round. What a wall hides is not drawn, so most of the building costs little.
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.Stress;

/// <summary>Turns about its own up.</summary>
[Component(Name = "Stress.Spin", SnakeCaseFields = true)]
public struct Spin
{
    /// <summary>Radians a second.</summary>
    public float Speed;
}

internal static class Building
{
    /// <summary>Along each side, unless the command line says otherwise.</summary>
    public const int Rooms = 12;
    /// <summary>A room's side, its walls and its doorways, in metres.</summary>
    public const float RoomSide = 8, WallHeight = 3, WallThickness = 0.2f, Doorway = 1.4f, FloorThickness = 0.2f;
    /// <summary>What is in a room, and how near a wall it stands at most.</summary>
    public const int Crates = 40, Shelves = 5, LittleThings = 100;
    public const float FromWall = 0.6f;
    public static readonly Vector3 Shelf = new(1.2f, 2, 0.4f);
    public const float ShelfGap = 1.6f;
    public const float BallRadius = 0.6f, BallHeight = 0.8f, BallSpin = 0.5f;
    public const int BallSegments = 96, BallRings = 48;
    /// <summary>A bulb over each room, in lumens, against the last light of the day, in lux and nits.</summary>
    public const float LampLumens = 1500, LampRange = 6, LampBelowTop = 0.3f, DuskLux = 40, DuskNits = 3, Ev100 = 6;
    public static readonly Vector3 DuskWay = new(-0.4f, -1, -0.6f);
    /// <summary>The walk: the eyes' height, how fast it goes, in metres a second, and how fast it looks round, in radians.</summary>
    public const float EyeHeight = 1.7f, WalkSpeed = 2, LookSpeed = 0.6f, LookDown = 0.05f;
    public const float FieldOfView = 70 * MathF.PI / 180;
    /// <summary>The same building every run.</summary>
    public const int Seed = 0x5713E55;
}

public sealed class StressGame(int rooms) : GameState
{
    private readonly Random _random = new(Building.Seed);
    private readonly Stopwatch _clock = new();
    private int _frames;

    public int Things { get; private set; }
    public int Lamps { get; private set; }
    /// <summary>From the second frame on: the first one loads everything.</summary>
    public double AverageMilliseconds => _frames > 1 ? _clock.Elapsed.TotalMilliseconds / (_frames - 1) : 0;

    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        // One box of a metre for each colour: every box in the building is one of these, made larger or smaller.
        Handle<Mesh3D> Box(string name, uint color, float roughness = 0.7f, float metallic = 0) => graphics.AddMesh(name, Mesh3D.Box(Vector3.One, Paint(name, color, roughness, metallic)));
        Handle<Material> Paint(string name, uint color, float roughness, float metallic) =>
            graphics.AddMaterial(name, new Material { Color = Color.Hex(color).Linear, Roughness = roughness, Metallic = metallic });
        var look = new RoomLook(Box("floor", 0x6B6F75), Box("wall", 0xC9C2B5), Box("crate", 0x9C6B3E), Box("shelf", 0x3E4A57, 0.4f, 0.6f),
            graphics.AddMesh("ball", Mesh3D.Sphere(Building.BallRadius, Building.BallSegments, Building.BallRings, Paint("ball", 0xD94F4F, 0.3f, 0))),
            [Box("yellow", 0xE0C341), Box("blue", 0x41A0E0), Box("green", 0x6CC46C)]);
        for (var x = 0; x < rooms; x++)
            for (var z = 0; z < rooms; z++) Fill(new Vector3(x, 0, z) * Building.RoomSide, look);

        World.Spawn(new Transform3D { Rotation = Transform3D.Facing(Building.DuskWay, Vector3.UnitY) ?? Quaternion.Identity },
            new DirectionalLight3D { Illuminance = Building.DuskLux }, new Shadow3D());
        World.Spawn(new Environment3D { AmbientIntensity = Building.DuskNits });
        var camera = World.Spawn(new Transform3D(), Camera3D.Perspective(Building.FieldOfView, far: rooms * Building.RoomSide * 2) with { Jitter = true }, Exposure3D.At(Building.Ev100));
        World.AddSystem(new Turn());
        World.AddSystem(new Walk(camera, rooms));
    }

    /// <summary>What rooms are made of.</summary>
    private sealed record RoomLook(Handle<Mesh3D> Floor, Handle<Mesh3D> Wall, Handle<Mesh3D> Crate, Handle<Mesh3D> Shelf, Handle<Mesh3D> Ball, Handle<Mesh3D>[] Little);

    private float Between(float low, float high) => low + _random.NextSingle() * (high - low);

    /// <summary>A place on a room's floor, <paramref name="fromWall"/> from its walls at least.</summary>
    private Vector3 Somewhere(float fromWall) => new(Between(fromWall, Building.RoomSide - fromWall), 0, Between(fromWall, Building.RoomSide - fromWall));

    private void Fill(Vector3 corner, RoomLook look)
    {
        void Put(Handle<Mesh3D> mesh, Vector3 at, Vector3 size)
        {
            World.Spawn(Transform3D.At(corner + at) with { Scale = size }, MeshInstance3D.Of(mesh));
            Things++;
        }
        const float side = Building.RoomSide, middle = side / 2, halfWall = (side - Building.Doorway) / 2;
        Put(look.Floor, new Vector3(middle, -Building.FloorThickness / 2, middle), new Vector3(side, Building.FloorThickness, side));
        // Two of its walls, each in two halves with a doorway between them: the rooms beside it have the others.
        foreach (var along in (ReadOnlySpan<float>)[halfWall / 2, side - halfWall / 2])
        {
            Put(look.Wall, new Vector3(along, Building.WallHeight / 2, 0), new Vector3(halfWall, Building.WallHeight, Building.WallThickness));
            Put(look.Wall, new Vector3(0, Building.WallHeight / 2, along), new Vector3(Building.WallThickness, Building.WallHeight, halfWall));
        }
        for (var crate = 0; crate < Building.Crates; crate++)
        {
            var size = Between(0.25f, 0.6f);
            Put(look.Crate, Somewhere(Building.FromWall) + Vector3.UnitY * size / 2, new Vector3(size));
        }
        for (var shelf = 0; shelf < Building.Shelves; shelf++)
            Put(look.Shelf, new Vector3(Building.FromWall + shelf * Building.ShelfGap, Building.Shelf.Y / 2, side - Building.Shelf.Z), Building.Shelf);
        for (var little = 0; little < Building.LittleThings; little++)
        {
            // Every other one on the floor, the rest in the air, as if on shelves.
            var size = Between(0.03f, 0.08f);
            var height = little % 2 == 0 ? size / 2 : Between(0.3f, 1.9f);
            Put(look.Little[little % look.Little.Length], Somewhere(Building.FromWall / 2) + Vector3.UnitY * height, new Vector3(size));
        }
        World.Spawn(Transform3D.At(corner + new Vector3(middle, Building.BallHeight, middle)), MeshInstance3D.Of(look.Ball), new Spin { Speed = Building.BallSpin });
        World.Spawn(Transform3D.At(corner + new Vector3(middle, Building.WallHeight - Building.LampBelowTop, middle)), PointLight3D.Of(Building.LampLumens, Building.LampRange));
        Things++;
        Lamps++;
    }

    protected override void ProcessInput()
    {
        if (_frames++ == 1) _clock.Start();
        if (Application.Input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
    }

    [RunIn(Phase.Update)]
    internal sealed class Turn : GameSystem
    {
        protected override void Update()
        {
            foreach (var chunk in World.Entities.Query<Transform3D, Spin>())
            {
                var places = chunk.Column<Transform3D>(0);
                var spins = chunk.Column<Spin>(1);
                for (var row = 0; row < places.Length; row++) places[row].RotateY(spins[row].Speed * Time.Delta);
            }
        }
    }

    /// <summary>Along the middle row of rooms, through its doorways, looking all round on the way.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Walk(Entity camera, int rooms) : GameSystem
    {
        protected override void Update()
        {
            var time = (float)Time.Elapsed;
            var length = rooms * Building.RoomSide - 2 * Building.FromWall;
            ref var place = ref camera.Get<Transform3D>().Value;
            place.Position = new Vector3(Building.FromWall + time * Building.WalkSpeed % length, Building.EyeHeight, (rooms / 2 + 0.5f) * Building.RoomSide);
            var (sin, cos) = MathF.SinCos(time * Building.LookSpeed);
            place.LookAt(place.Position + new Vector3(cos, -Building.LookDown, sin), Vector3.UnitY);
        }
    }
}
