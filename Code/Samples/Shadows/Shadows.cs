// SPDX-License-Identifier: MIT OR Apache-2.0
// The things that are hard for a shadow, on one floor: a box whose shadow must start at its foot, a can twelve
// centimetres high, a pole two centimetres thick, a ball that touches the floor at a point, a thin plate held aslant, a
// box on its corner, small boxes where two of a lamp's shadow pictures meet, and one that moves. A lamp, a spot lamp
// or the sun lights them, each as bright as such a light is, with the exposure a photographer would set for it.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.Shadows;

public enum ShownLight : byte { Lamp, Spot, Sun }

/// <summary>Goes round the middle of the floor.</summary>
[Component(Name = "Shadows.Round", SnakeCaseFields = true)]
public struct Round
{
    /// <summary>How far out, in metres, and how fast, in radians a second.</summary>
    public float Radius, Speed;
}

internal static class Look
{
    public const float FloorSize = 30;
    public static readonly Vector3 LampPlace = new(0, 2.5f, 0.5f);
    public const float LampLumens = 1500, LampRange = 8;
    public static readonly Vector3 SpotPlace = new(-1.5f, 3.5f, 2.5f), SpotAim = new(0.3f, 0, 0);
    public const float SpotLumens = 2500, SpotRange = 9, SpotAngle = 40 * MathF.PI / 180;
    public static readonly Vector3 SunWay = new(-0.5f, -1, -0.35f);
    public const float SunLux = 100_000;
    /// <summary>Light from everywhere, in nits: a dim room's, and the open sky's.</summary>
    public const float RoomNits = 0.4f, SkyNits = 4000;
    /// <summary>The exposure for a lamplit room, and for a sunny day.</summary>
    public const float LampEv100 = 5, SunEv100 = 15;
    /// <summary>The camera as a player sees the floor, and from the top as a plan shows it, that many metres high.</summary>
    public static readonly Vector3 Eyes = new(0.3f, 2.2f, 4.5f), LookingAt = new(0.4f, 0, 0), Top = new(0.4f, 8, 0.2f);
    public const float FieldOfView = 60 * MathF.PI / 180, PlanHeight = 5, Near = 0.05f, Far = 60;
}

public sealed class ShadowsGame(ShownLight first) : GameState
{
    private ShownLight _light = first;
    private Entity _lit, _camera, _environment;
    private bool _fromTop;

    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        Handle<Material> Paint(string name, uint color, float roughness) =>
            graphics.AddMaterial(name, new Material { Color = Color.Hex(color).Linear, Roughness = roughness });
        Entity Place(string name, Mesh3D mesh, Transform3D at)
        {
            var thing = World.Spawn(at, MeshInstance3D.Of(graphics.AddMesh(name, mesh)));
            thing.Name = name;
            return thing;
        }
        // Turned about x and then about z, by radians.
        static Transform3D Turned(Vector3 at, float x, float z = 0)
        {
            var place = Transform3D.At(at);
            place.RotateX(x);
            place.RotateZ(z);
            return place;
        }

        Handle<Material> white = Paint("white", 0xE8E8E8, 0.6f), red = Paint("red", 0xC84040, 0.5f), green = Paint("green", 0x40A050, 0.4f);
        Place("floor", Mesh3D.Plane(Look.FloorSize, Paint("floor", 0x9A9A9A, 0.9f)), new Transform3D());
        Place("standing box", Mesh3D.Box(new Vector3(0.5f), white), Transform3D.At(1, 0.25f, 0));
        Place("can", Mesh3D.Cylinder(0.033f, 0.12f, material: green), Transform3D.At(-0.5f, 0.06f, 0.3f));
        Place("pole", Mesh3D.Cylinder(0.01f, 1.5f, material: white), Transform3D.At(-1.2f, 0.75f, -0.6f));
        Place("ball", Mesh3D.Sphere(0.3f, material: red), Transform3D.At(0.2f, 0.3f, -1.2f));
        Place("turned box", Mesh3D.Box(new Vector3(0.4f), white), Transform3D.At(-1.4f, 0.2f, 0.9f) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4) });
        Place("box on its corner", Mesh3D.Box(new Vector3(0.3f), red), Turned(new Vector3(-0.2f, 0.9f, 1.4f), 0.6f, 0.6f));
        Place("plate", Mesh3D.Box(new Vector3(0.6f, 0.01f, 0.6f), Paint("plate", 0x4070C8, 0.5f)), Turned(new Vector3(0.6f, 0.6f, 1.2f), 0.5f));
        // Where the lamp's shadow picture looking down meets the one looking along x: some of them in each.
        var small = graphics.AddMesh("small box", Mesh3D.Box(new Vector3(0.08f), white));
        for (var at = 0; at < 7; at++) World.Spawn(Transform3D.At(2.1f + at * 0.12f, 0.04f, 0.5f), MeshInstance3D.Of(small));
        Place("moving box", Mesh3D.Box(new Vector3(0.25f), red), Transform3D.At(1.6f, 0.2f, 0)).Add(new Round { Radius = 1.6f, Speed = 0.6f });

        _environment = World.Spawn(new Environment3D());
        _camera = World.Spawn(new Transform3D(), new Camera3D(), new Exposure3D());
        ShowLight();
        Aim();
        World.AddSystem(new GoRound());
    }

    /// <summary>The chosen light in place of the one there was, with what light there is from everywhere and the
    /// exposure for it.</summary>
    private void ShowLight()
    {
        if (_lit.IsAlive) _lit.Despawn();
        var aim = Transform3D.At(Look.SpotPlace);
        aim.LookAt(Look.SpotAim, Vector3.UnitY);
        _lit = _light switch
        {
            ShownLight.Lamp => World.Spawn(Transform3D.At(Look.LampPlace), PointLight3D.Of(Look.LampLumens, Look.LampRange), new Shadow3D()),
            ShownLight.Spot => World.Spawn(aim, SpotLight3D.Of(Look.SpotLumens, Look.SpotAngle, Look.SpotRange), new Shadow3D()),
            _ => World.Spawn(new Transform3D { Rotation = Transform3D.Facing(Look.SunWay, Vector3.UnitY) ?? Quaternion.Identity },
                DirectionalLight3D.Sun(Look.SunLux), new Shadow3D { MaxDistance = Look.FloorSize }),
        };
        var sunny = _light == ShownLight.Sun;
        _environment.Get<Environment3D>().Value.AmbientIntensity = sunny ? Look.SkyNits : Look.RoomNits;
        _camera.Get<Exposure3D>().Value = Exposure3D.At(sunny ? Look.SunEv100 : Look.LampEv100);
    }

    private void Aim()
    {
        ref var place = ref _camera.Get<Transform3D>().Value;
        place.Position = _fromTop ? Look.Top : Look.Eyes;
        if (_fromTop) place.LookAt(Look.Top with { Y = 0 }, -Vector3.UnitZ);
        else place.LookAt(Look.LookingAt, Vector3.UnitY);
        var lens = _fromTop ? Camera3D.Orthographic(Look.PlanHeight, Look.Near, Look.Far) : Camera3D.Perspective(Look.FieldOfView, Look.Near, Look.Far);
        _camera.Get<Camera3D>().Value = lens with { Jitter = true };
    }

    /// <summary>The value after this one in its enumeration, and after the last the first.</summary>
    private static T Next<T>(T value) where T : struct, Enum
    {
        var all = Enum.GetValues<T>();
        return all[(Array.IndexOf(all, value) + 1) % all.Length];
    }

    protected override void ProcessInput()
    {
        var keyboard = Application.Input.Keyboard;
        if (keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keyboard.JustPressed(Key.L))
        {
            _light = Next(_light);
            ShowLight();
        }
        if (keyboard.JustPressed(Key.T))
        {
            _fromTop = !_fromTop;
            Aim();
        }
        if (keyboard.JustPressed(Key.F) && Application.Plugins.Service<Graphics3D>().Renderer is { } renderer)
        {
            renderer.ShadowFilter = Next(renderer.ShadowFilter);
            Console.WriteLine($"{renderer.ShadowFilter} shadows");
        }
        if (keyboard.JustPressed(Key.V))
        {
            var scene = World.Module<Scene3D>();
            scene.DebugView = Next(scene.DebugView);
            Console.WriteLine($"View: {scene.DebugView}");
        }
    }

    [RunIn(Phase.Update)]
    internal sealed class GoRound : GameSystem
    {
        protected override void Update()
        {
            foreach (var chunk in World.Entities.Query<Transform3D, Round>())
            {
                var places = chunk.Column<Transform3D>(0);
                var ways = chunk.Column<Round>(1);
                for (var row = 0; row < places.Length; row++)
                {
                    var (sin, cos) = MathF.SinCos((float)Time.Elapsed * ways[row].Speed);
                    places[row].Position = new Vector3(cos * ways[row].Radius, places[row].Position.Y, sin * ways[row].Radius);
                }
            }
        }
    }
}
