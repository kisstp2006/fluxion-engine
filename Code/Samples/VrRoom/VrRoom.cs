// SPDX-License-Identifier: MIT OR Apache-2.0
// A room to stand in with a headset on: a floor ten metres across, four walls with a doorway out, and boxes and spheres
// in matte, glossy and unlit materials, under the sky, with the sun's shadow, the light from everywhere and a haze of fog.
//
// The play space's origin is where a seated player's eyes are, 1.2 m over the floor and 3 m back from the middle,
// facing the doorway, and the camera is its head; each hand has a small box where it is held and a thin pointer where it
// aims. With the XR plugin on and a headset found, the head and the hands follow the headset, both eyes are drawn into it
// and the window mirrors the left one; with none, the same camera shows the room on the monitor, and the log says why.
// R recentres the room on where the head is. Everything is made in code.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.XR;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.VrRoom;

internal static class Room
{
    public const float Side = 10, WallHeight = 3, WallThickness = 0.2f, FloorThickness = 0.1f;
    public const float DoorWidth = 1.2f, DoorHeight = 2.2f;
    public static readonly Vector3 Eyes = new(0, 1.2f, 3);
    public const float FieldOfView = 70 * MathF.PI / 180, Near = 0.05f, Far = 500;
    /// <summary>The sun above the air, as the sky takes it, and the exposure a sunny day's is.</summary>
    public const float SunLux = 128_000, Ev100 = 15;
    /// <summary>Where the sunlight goes: down, toward the doorway and a little left.</summary>
    public static readonly Vector3 SunWay = new(-0.3f, -0.8f, -0.5f);
    /// <summary>How far from the eyes the sun's shadow reaches, in metres: past every wall, so that its nearest view
    /// covers the room near the player finely.</summary>
    public const float ShadowReach = 2 * Side;
    public const float FogDensity = 0.015f;
    /// <summary>A controller's box, a few centimetres across and as long as a grip, and the thin pointer along where it
    /// aims, in metres.</summary>
    public static readonly Vector3 HandBox = new(0.04f, 0.04f, 0.1f), Pointer = new(0.004f, 0.004f, 0.15f);
    /// <summary>Where the right hand rests about the eyes until the headset finds it, the left mirrored: low and ahead.</summary>
    public static readonly Vector3 RestingHand = new(0.2f, -0.45f, -0.3f);
}

/// <summary>The room, its things, its light and the seated player's place.</summary>
public sealed class VrRoomGame : GameState
{
    private Entity _origin;

    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        Handle<Material> Surface(string name, Vector3 colour, float roughness = 1, float metallic = 0, bool unlit = false) =>
            graphics.AddMaterial(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic, Unlit = unlit });
        Handle<Mesh3D> Box(string name, Vector3 size, Handle<Material> material) => graphics.AddMesh(name, Mesh3D.Box(size, material));
        Handle<Mesh3D> Ball(string name, float radius, Handle<Material> material) => graphics.AddMesh(name, Mesh3D.Sphere(radius, material: material));
        void Place(Handle<Mesh3D> mesh, Vector3 at, float turn = 0) =>
            World.Spawn(Transform3D.At(at) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) }, MeshInstance3D.Of(mesh));

        var plaster = Surface("plaster", new Vector3(0.8f, 0.78f, 0.74f));
        Place(Box("floor", new Vector3(Room.Side, Room.FloorThickness, Room.Side), Surface("boards", new Vector3(0.45f, 0.4f, 0.35f))),
            new Vector3(0, -Room.FloorThickness / 2, 0));
        var (half, middle) = (Room.Side / 2, Room.WallHeight / 2);
        var sideWall = Box("side wall", new Vector3(Room.WallThickness, Room.WallHeight, Room.Side), plaster);
        Place(sideWall, new Vector3(-half, middle, 0));
        Place(sideWall, new Vector3(half, middle, 0));
        Place(Box("back wall", new Vector3(Room.Side, Room.WallHeight, Room.WallThickness), plaster), new Vector3(0, middle, half));
        // The front wall: a piece each side of the doorway and one over it.
        var beside = (Room.Side - Room.DoorWidth) / 2;
        var frontWall = Box("front wall", new Vector3(beside, Room.WallHeight, Room.WallThickness), plaster);
        Place(frontWall, new Vector3(-(Room.DoorWidth + beside) / 2, middle, -half));
        Place(frontWall, new Vector3((Room.DoorWidth + beside) / 2, middle, -half));
        Place(Box("lintel", new Vector3(Room.DoorWidth, Room.WallHeight - Room.DoorHeight, Room.WallThickness), plaster),
            new Vector3(0, (Room.WallHeight + Room.DoorHeight) / 2, -half));

        var clay = Surface("clay", new Vector3(0.7f, 0.33f, 0.2f));
        Place(Box("crate", new Vector3(0.6f), clay), new Vector3(-1.5f, 0.3f, -1));
        Place(Box("small crate", new Vector3(0.35f), clay), new Vector3(-1.5f, 0.775f, -1), 0.5f);
        Place(Ball("chalk ball", 0.4f, Surface("chalk", new Vector3(0.25f, 0.4f, 0.7f))), new Vector3(-0.6f, 0.4f, -2.8f));
        Place(Ball("lacquer ball", 0.35f, Surface("lacquer", new Vector3(0.75f, 0.05f, 0.05f), roughness: 0.08f)), new Vector3(1.2f, 0.35f, -0.8f));
        Place(Ball("gold ball", 0.3f, Surface("gold", new Vector3(1, 0.78f, 0.34f), roughness: 0.2f, metallic: 1)), new Vector3(0.3f, 0.3f, -2));
        Place(Box("glazed block", new Vector3(0.8f, 0.5f, 0.5f), Surface("glaze", new Vector3(0.1f, 0.35f, 0.2f), roughness: 0.12f)),
            new Vector3(2.4f, 0.25f, 0.6f), -0.4f);
        Place(Box("light box", new Vector3(0.5f), Surface("glow", new Vector3(0.2f, 0.9f, 1), unlit: true)), new Vector3(2.2f, 0.25f, -2.6f), 0.3f);
        Place(Ball("light ball", 0.2f, Surface("ember", new Vector3(1, 0.55f, 0.15f), unlit: true)), new Vector3(-3, 1.6f, -3.5f));

        World.Spawn(Sky3D.Clear);
        World.Spawn(new Transform3D { Rotation = Transform3D.Facing(Room.SunWay, Vector3.UnitY) ?? Quaternion.Identity },
            new DirectionalLight3D { Illuminance = Room.SunLux, Body = CelestialBody3D.Sun }, new Shadow3D { MaxDistance = Room.ShadowReach });
        World.Spawn(new Environment3D { Tonemap = Tonemap3D.AgX });
        World.Spawn(new GlobalIllumination3D());
        World.Spawn(Transform3D.At(0, middle, 0), new FogVolume { Size = new Vector3(Room.Side, Room.WallHeight, Room.Side), Density = Room.FogDensity });

        // The play space's origin, seated, with the head under it: the camera, which the headset moves while it shows the room.
        _origin = World.Spawn(Transform3D.At(Room.Eyes), new XrOrigin3D { Floor = XrFloor.Seated });
        World.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(Room.FieldOfView, Room.Near, Room.Far),
            Exposure3D.At(Room.Ev100)).SetParent(_origin);

        // The hands, beside the head: a box where each is held, and a pointer along where it aims.
        var hand = Box("hand", Room.HandBox, Surface("controller", new Vector3(0.6f, 0.62f, 0.66f)));
        var pointer = Box("pointer", Room.Pointer, Surface("pointer", new Vector3(0.2f, 0.9f, 1), unlit: true));
        for (var side = XrHand.Left; side <= XrHand.Right; side++)
        {
            var rest = Transform3D.At(Room.RestingHand with { X = side == XrHand.Left ? -Room.RestingHand.X : Room.RestingHand.X });
            World.Spawn(rest, new XrController3D { Hand = side, Pose = XrHandPose.Grip }, MeshInstance3D.Of(hand)).SetParent(_origin);
            var aim = World.Spawn(rest, new XrController3D { Hand = side, Pose = XrHandPose.Aim });
            aim.SetParent(_origin);
            World.Spawn(Transform3D.At(0, 0, -Room.Pointer.Z / 2), MeshInstance3D.Of(pointer)).SetParent(aim);
        }
    }

    protected override void ProcessInput()
    {
        var keyboard = Application.Input.Keyboard;
        if (keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keyboard.JustPressed(Key.R)) _origin.Get<XrOrigin3D>().Value.Recenter = true;
    }
}
