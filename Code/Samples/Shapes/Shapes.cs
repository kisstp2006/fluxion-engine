// SPDX-License-Identifier: MIT OR Apache-2.0
// The first things to know of a 3D game: meshes made in code and their materials, a see-through one, the sun and the
// sky, a camera going round them, words over the picture, and which thing the mouse clicked.
//
// Behind the row are two shapes made of other shapes (constructive solid geometry): a die-like box rounded by a ball and
// drilled through along each axis, and a block that a ball moving through it bites into, cut anew every frame.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Plugins.Csg;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.Shapes;

/// <summary>Turns about its own up.</summary>
[Component(Name = "Shapes.Spin", SnakeCaseFields = true)]
public struct Spin
{
    /// <summary>Radians a second.</summary>
    public float Speed;
}

/// <summary>Can be clicked: a ball round it stands for its shape.</summary>
[Component(Name = "Shapes.Clickable", SnakeCaseFields = true)]
public struct Clickable
{
    /// <summary>The ball's radius, in metres.</summary>
    public float Reach;
}

/// <summary>Moves from side to side about its parent's middle.</summary>
[Component(Name = "Shapes.Sway", SnakeCaseFields = true)]
public struct Sway
{
    /// <summary>How far to each side, in metres, and how fast, in radians of the swing a second.</summary>
    public float Distance, Speed;
}

internal static class Look
{
    public const float FloorSize = 14, FloorHeight = -0.7f;
    /// <summary>How far apart the row's shapes stand, how big they are, and how much faster each turns than the last.</summary>
    public const float Apart = 2, ShapeWidth = 1.1f, ShapeRadius = 0.6f, ShapeHeight = 1.4f, SlowestSpin = 0.4f, FasterEach = 0.2f;
    /// <summary>The pane before the row: its size, and how much of what is behind it hides.</summary>
    public static readonly Vector3 Pane = new(3, 1.6f, 0.03f), PanePlace = new(0, 0.4f, 2.2f);
    public const float PaneOpacity = 0.35f;
    /// <summary>The two cut shapes behind the row: the box's side, the ball that rounds it and the drill's radius.</summary>
    public static readonly Vector3 DrilledPlace = new(-2.2f, 0.5f, -3), BittenPlace = new(2.2f, 0.2f, -3);
    public const float DrilledSide = 1.6f, RoundingRadius = 1.05f, DrillRadius = 0.45f;
    public static readonly Vector3 BittenSize = new(3, 1.4f, 1);
    public const float BiteRadius = 0.7f, BiteDistance = 1.3f, BiteSpeed = 0.8f;
    public const uint RoundSides = 48, RoundRings = 24;
    /// <summary>The camera's way round the middle: how far out, how high, and how fast in radians a second.</summary>
    public const float OrbitRadius = 9, OrbitHeight = 3.5f, OrbitSpeed = 0.15f;
    public const float FieldOfView = 55 * MathF.PI / 180;
    /// <summary>A sunny day's light above the air, in lux, where it goes, and the exposure for it.</summary>
    public const float SunLux = 128_000, Ev100 = 15;
    public static readonly Vector3 SunWay = new(-0.4f, -1, -0.6f);
    public const float WordsPlace = 20, WordsSize = 22;
}

public sealed class ShapesGame : GameState
{
    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        Handle<Material> Paint(string name, Color color, float roughness = 0.4f, float opacity = 1, bool unlit = false) => graphics.AddMaterial(name, new Material
        {
            Color = color.Linear with { W = opacity }, Roughness = roughness, Unlit = unlit, AlphaMode = opacity < 1 ? AlphaMode3D.Blend : AlphaMode3D.Opaque,
        });

        var floor = graphics.AddMesh("floor", Mesh3D.Plane(Look.FloorSize, Paint("floor", Color.Hex(0x56606E), roughness: 0.9f)));
        World.Spawn(Transform3D.At(0, Look.FloorHeight, 0), MeshInstance3D.Of(floor));

        // The row: a mesh of each kind, each turning a little faster than the one before.
        var box = new Vector3(Look.ShapeWidth);
        (string Name, Mesh3D Mesh)[] row =
        [
            ("box", Mesh3D.Box(box, Paint("red", Color.Oklch(0.72f, 0.14f, 25)))),
            ("ball", Mesh3D.Sphere(Look.ShapeRadius, material: Paint("yellow", Color.Oklch(0.78f, 0.13f, 85)))),
            ("cylinder", Mesh3D.Cylinder(Look.ShapeRadius, Look.ShapeHeight, material: Paint("green", Color.Oklch(0.74f, 0.13f, 150)))),
            ("capsule", Mesh3D.Capsule(Look.ShapeRadius, Look.ShapeHeight, material: Paint("blue", Color.Oklch(0.72f, 0.12f, 235)))),
            ("box that no light touches", Mesh3D.Box(box, Paint("violet", Color.Oklch(0.7f, 0.14f, 310), unlit: true))),
        ];
        for (var at = 0; at < row.Length; at++)
        {
            var shape = World.Spawn(Transform3D.At((at - (row.Length - 1) / 2f) * Look.Apart, 0.3f, 0), MeshInstance3D.Of(graphics.AddMesh(row[at].Name, row[at].Mesh)),
                new Spin { Speed = Look.SlowestSpin + at * Look.FasterEach }, new Clickable { Reach = Look.ShapeHeight / 2 });
            shape.Name = row[at].Name;
        }
        var pane = graphics.AddMesh("pane", Mesh3D.Box(Look.Pane, Paint("glass", Color.Hex(0x9FD3FF), roughness: 0.1f, opacity: Look.PaneOpacity)));
        World.Spawn(Transform3D.At(Look.PanePlace), MeshInstance3D.Of(pane));

        AddDrilledBox(Paint("ivory", Color.Hex(0xE8DFC8)), Paint("drilled", Color.Hex(0xC8502E)));
        AddBittenBlock(Paint("cheese", Color.Hex(0xE8B93E)), Paint("bite", Color.Hex(0xF6E3A0)));

        World.Spawn(Sky3D.Clear);
        World.Spawn(new Transform3D { Rotation = Transform3D.Facing(Look.SunWay, Vector3.UnitY) ?? Quaternion.Identity },
            new DirectionalLight3D { Illuminance = Look.SunLux, Body = CelestialBody3D.Sun }, new Shadow3D { MaxDistance = 2 * Look.FloorSize });
        World.Spawn(new Environment3D());
        World.Spawn(new GlobalIllumination3D());
        var camera = World.Spawn(new Transform3D(), Camera3D.Perspective(Look.FieldOfView) with { Jitter = true }, Exposure3D.At(Look.Ev100));

        var words = World.Spawn(Transform2D.At(Look.WordsPlace, Look.WordsPlace), new Text2D { Font = LoadFont(), Size = Look.WordsSize });
        words.SetText("Click a shape");

        World.AddSystem(new Turn());
        World.AddSystem(new Orbit(camera));
        World.AddSystem(new Pick(words));
    }

    /// <summary>A box, only as much of it as is in a ball too, with a hole drilled through it along each axis.</summary>
    private void AddDrilledBox(Handle<Material> outside, Handle<Material> inside)
    {
        var top = World.Spawn(Transform3D.At(Look.DrilledPlace), new MeshInstance3D(), CsgShape3D.Box(new Vector3(Look.DrilledSide)) with { Material = outside },
            new Spin { Speed = Look.SlowestSpin }, new Clickable { Reach = Look.RoundingRadius });
        top.Name = "drilled box";
        World.Spawn(new Transform3D(), Round(CsgShape3D.Sphere(Look.RoundingRadius)).Meeting() with { Material = outside }).SetParent(top);
        var drill = Round(CsgShape3D.Cylinder(Look.DrillRadius, 2 * Look.DrilledSide)).Cutting() with { Material = inside };
        foreach (var axis in (ReadOnlySpan<Vector3>)[Vector3.Zero, Vector3.UnitX, Vector3.UnitZ])
        {
            var place = new Transform3D();
            if (axis != Vector3.Zero) place.RotateAbout(axis, MathF.PI / 2);
            World.Spawn(place, drill).SetParent(top);
        }
    }

    /// <summary>A block, and a ball that goes to and fro in it, cutting it.</summary>
    private void AddBittenBlock(Handle<Material> outside, Handle<Material> inside)
    {
        var block = World.Spawn(Transform3D.At(Look.BittenPlace), new MeshInstance3D(), CsgShape3D.Box(Look.BittenSize) with { Material = outside },
            new Clickable { Reach = Look.BittenSize.Y });
        block.Name = "bitten block";
        World.Spawn(Transform3D.At(0, Look.BittenSize.Y / 2, Look.BittenSize.Z / 2), Round(CsgShape3D.Sphere(Look.BiteRadius)).Cutting() with { Material = inside },
            new Sway { Distance = Look.BiteDistance, Speed = Look.BiteSpeed }).SetParent(block);
    }

    private static CsgShape3D Round(CsgShape3D shape) => shape with { Sides = Look.RoundSides, Rings = Look.RoundRings };

    private FontId LoadFont()
    {
        try
        {
            return World.Module<Scene2D>().Fonts.LoadSystemFont();
        }
        catch (IOException failed)
        {
            Console.Error.WriteLine($"no font ({failed.Message}); the words will not draw");
            return default;
        }
    }

    protected override void ProcessInput()
    {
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
            foreach (var chunk in World.Entities.Query<Transform3D, Sway>())
            {
                var places = chunk.Column<Transform3D>(0);
                var sways = chunk.Column<Sway>(1);
                for (var row = 0; row < places.Length; row++)
                    places[row].Position.X = sways[row].Distance * MathF.Sin((float)Time.Elapsed * sways[row].Speed);
            }
        }
    }

    /// <summary>Takes the camera slowly round the middle.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Orbit(Entity camera) : GameSystem
    {
        protected override void Update()
        {
            var (sin, cos) = MathF.SinCos((float)Time.Elapsed * Look.OrbitSpeed);
            ref var place = ref camera.Get<Transform3D>().Value;
            place.Position = new Vector3(Look.OrbitRadius * sin, Look.OrbitHeight, Look.OrbitRadius * cos);
            place.LookAt(Vector3.Zero, Vector3.UnitY);
        }
    }

    /// <summary>Says what a click is on: the nearest shape whose ball the ray through the pointer meets.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Pick(Entity words) : GameSystem
    {
        protected override void Update()
        {
            var mouse = Input.Mouse;
            if (!mouse.JustPressed(MouseButton.Left) || World.Module<Scene3D>().RayThrough(mouse.Position) is not var (from, along)) return;
            var (nearest, distance) = (default(EntityId), float.PositiveInfinity);
            foreach (var chunk in World.Entities.Query<Transform3D, Clickable>())
            {
                var places = chunk.Column<Transform3D>(0);
                var balls = chunk.Column<Clickable>(1);
                var entities = chunk.Entities;
                for (var row = 0; row < places.Length; row++)
                {
                    // Where along the ray it is nearest the ball's middle, and how near that is.
                    var toMiddle = places[row].Position - from;
                    var ahead = Vector3.Dot(toMiddle, along);
                    var aside = (toMiddle - along * ahead).Length();
                    if (ahead > 0 && ahead < distance && aside <= balls[row].Reach) (nearest, distance) = (entities[row], ahead);
                }
            }
            words.SetText(nearest.IsNone ? "Nothing there" : $"That is the {World.EntityOf(nearest).Name}");
        }
    }
}
