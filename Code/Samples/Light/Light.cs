// SPDX-License-Identifier: MIT OR Apache-2.0
// A closed room lit by one lamp, to see what bounced light does. The lamp lights the walls, and the walls light the
// room: red at its left, green at its right. A white ball takes the colour of the wall it is near, and a chrome one
// reflects the room, which a reflection probe in the middle saw.
//
// The bounced light is found again every frame, so it follows the lamp as C lets it change colour. B bakes it instead:
// every wall's light is worked out once, kept in a lightmap, and costs nearly nothing to draw from then on.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.Light;

internal static class Room
{
    /// <summary>The room's inside, in metres, its middle at the world's; its walls are as thick outside it.</summary>
    public static readonly Vector3 Size = new(8, 4, 8);
    public const float Wall = 0.2f;
    /// <summary>A ceiling lamp of a large room, in lumens, its light's colour, and how far it reaches.</summary>
    public const float LampLumens = 2500, LampRange = 12;
    public static readonly Vector3 LampPlace = new(0, 1.5f, -1);
    public static readonly Color WarmLight = Color.Hex(0xFFD8A0), ColdLight = Color.Hex(0x4C8CFF);
    /// <summary>How fast the lamp goes from warm to cold and back, in radians of its swing a second.</summary>
    public const float ColourSpeed = 0.8f;
    /// <summary>The two balls: on the floor, near the red wall and near the green one.</summary>
    public const float WhiteRadius = 0.7f, ChromeRadius = 0.6f;
    public static readonly Vector2 WhitePlace = new(-1.6f, -0.5f), ChromePlace = new(1.4f, 0.3f);
    public static readonly Vector3 Eyes = new(0, 0.4f, 3.7f), LookingAt = new(0, -0.4f, 0);
    public const float FieldOfView = 65 * MathF.PI / 180;
    /// <summary>The exposure of a lamplit room.</summary>
    public const float Ev100 = 5;
    public const float ProbeSpacing = 0.8f, ReflectionFade = 0.3f;
    public const float LightmapTexelsPerMetre = 8;
}

public sealed class LightGame : GameState
{
    private Entity _lamp, _environment;
    private bool _changing;
    private float _swing;
    private LightmapBake3D? _bake;

    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        Handle<Material> Paint(string name, uint color, float roughness = 0.9f, float metallic = 0) =>
            graphics.AddMaterial(name, new Material { Color = Color.Hex(color).Linear, Roughness = roughness, Metallic = metallic });
        // A wall never moves, so a lightmap can hold its light: its mesh is unwrapped flat for that.
        void Wall(string name, Vector3 at, Vector3 size, Handle<Material> paint) =>
            World.Spawn(Transform3D.At(at), MeshInstance3D.Of(graphics.AddMesh(name, Mesh3D.Box(size, paint).Unwrapped(Room.LightmapTexelsPerMetre)))).Name = name;
        void Ball(string name, float radius, Vector2 place, Handle<Material> paint) =>
            World.Spawn(Transform3D.At(place.X, radius - Room.Size.Y / 2, place.Y),
                MeshInstance3D.Of(graphics.AddMesh(name, Mesh3D.Sphere(radius, 64, 32, paint))) with { GiMode = GiMode3D.Dynamic });

        Handle<Material> white = Paint("white", 0xD8D8D8), red = Paint("red", 0xC02818), green = Paint("green", 0x28A830);
        var reach = (Room.Size + new Vector3(Room.Wall)) / 2;
        var (level, side, end) = (Room.Size with { Y = Room.Wall }, Room.Size with { X = Room.Wall }, Room.Size with { Z = Room.Wall });
        Wall("floor", -Vector3.UnitY * reach, level, white);
        Wall("ceiling", Vector3.UnitY * reach, level, white);
        Wall("left wall", -Vector3.UnitX * reach, side, red);
        Wall("right wall", Vector3.UnitX * reach, side, green);
        Wall("back wall", -Vector3.UnitZ * reach, end, white);
        Wall("front wall", Vector3.UnitZ * reach, end, white);
        Ball("white ball", Room.WhiteRadius, Room.WhitePlace, Paint("chalk", 0xF0F0F0));
        Ball("chrome ball", Room.ChromeRadius, Room.ChromePlace, Paint("chrome", 0xF2F2F2, roughness: 0.08f, metallic: 1));

        _lamp = World.Spawn(Transform3D.At(Room.LampPlace), PointLight3D.Of(Room.LampLumens, Room.LampRange) with { Color = Room.WarmLight }, new Shadow3D());
        // No light comes from anywhere but the lamp.
        _environment = World.Spawn(new Environment3D { AmbientIntensity = 0 }, new GlobalIllumination3D { ProbeSpacing = Room.ProbeSpacing });
        World.Spawn(new Transform3D(), new ReflectionProbe3D { Extents = Room.Size / 2, BlendDistance = Room.ReflectionFade, Update = ProbeUpdate3D.Realtime });

        var eyes = Transform3D.At(Room.Eyes);
        eyes.LookAt(Room.LookingAt, Vector3.UnitY);
        World.Spawn(eyes, Camera3D.Perspective(Room.FieldOfView) with { Jitter = true }, Exposure3D.At(Room.Ev100));
    }

    protected override void ProcessInput()
    {
        var keyboard = Application.Input.Keyboard;
        if (keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keyboard.JustPressed(Key.C)) _changing = !_changing;
        if (keyboard.JustPressed(Key.Space))
        {
            ref var bounced = ref _environment.Get<GlobalIllumination3D>().Value.Intensity;
            bounced = bounced > 0 ? 0 : 1;
        }
        if (_changing)
        {
            _swing += World.Time.Delta * Room.ColourSpeed;
            _lamp.Get<PointLight3D>().Value.Color = Color.Mix(Room.WarmLight, Room.ColdLight, (1 - MathF.Cos(_swing)) / 2);
        }
        Bake(asked: keyboard.JustPressed(Key.B));
    }

    /// <summary>Starts a bake when it is <paramref name="asked"/> for; the frames drawn after take it further, and once
    /// it is done the world is given the lightmap.</summary>
    private void Bake(bool asked)
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        if (asked && _bake is null && graphics.Renderer is { } renderer)
        {
            Console.WriteLine("Baking the room's light");
            _bake = renderer.BakeLightmap(World, new LightmapGI3D { TexelsPerUnit = Room.LightmapTexelsPerMetre });
        }
        if (_bake?.Result is not { } lightmap) return;
        World.Spawn(new LightmapGI3D { Data = graphics.Resources.Add("room's light", lightmap) });
        Console.WriteLine($"Baked: {_bake.Texels} places on the walls, in a {lightmap.Width}x{lightmap.Height} lightmap");
        _bake = null;
    }
}
