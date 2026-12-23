// SPDX-License-Identifier: MIT OR Apache-2.0
// A room to stand in with a headset on: a floor ten metres across, four walls with a doorway out, and boxes and spheres
// in matte, glossy and unlit materials, under the sky, with the sun's shadow, the light from everywhere and a haze of fog.
//
// The play space's origin is where a seated player's eyes are, 1.2 m over the floor and 3 m back from the middle,
// facing the doorway, and the camera is its head; each hand has a controller where it is held and a thin pointer where it
// aims. With the XR plugin on and a headset found, the head and the hands follow the headset, both eyes are drawn into it
// and the window mirrors the left one; with none, the same camera shows the room on the monitor, and the log says why.
//
// The left stick pushed forward aims a teleport and the right one turns by steps; T walks by the left stick instead, and
// back. A squeezed grip picks up what the hand touches: the crates, the balls, and the small things on the bench. R
// recentres the room on where the head is. A player who chose a VRM avatar wears it and sees it in the mirror; the hands
// may be bare, a pinch for the trigger and a fist for the grip. Everything in the room is made in code.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XRBody;
using Fluxion.Plugins.XRInteraction;
using Fluxion.Renderer2D;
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
    /// <summary>The thin pointer along where a hand aims, in metres.</summary>
    public static readonly Vector3 Pointer = new(0.004f, 0.004f, 0.15f);
    /// <summary>The bench within a seated player's reach, and the small things in a row on it, in metres.</summary>
    public static readonly Vector3 Bench = new(1.2f, 0.75f, 0.4f), BenchPlace = new(0, 0.375f, 2.35f);
    public const float ToySize = 0.09f, ToyGap = 0.2f;
    public const int Toys = 5;
    /// <summary>The mirror beside the bench, turned toward the player's place, its frame's width, and how finely it shows
    /// the room, in pixels up it.</summary>
    public static readonly Vector2 Mirror = new(0.9f, 1.9f);
    public static readonly Vector3 MirrorPlace = new(-1.5f, 1.05f, 1.2f);
    public const float MirrorFrame = 0.05f;
    public const uint MirrorPixels = 1536;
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
        // The picture this game wants: what holds a headset's pace on a card like a GTX 1660 Ti.
        graphics.Renderer?.Use(QualityPreset3D.Vr);
        Handle<Material> Surface(string name, Vector3 colour, float roughness = 1, float metallic = 0, bool unlit = false) =>
            graphics.AddMaterial(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic, Unlit = unlit });
        Handle<Mesh3D> Box(string name, Vector3 size, Handle<Material> material) => graphics.AddMesh(name, Mesh3D.Box(size, material));
        Handle<Mesh3D> Ball(string name, float radius, Handle<Material> material) => graphics.AddMesh(name, Mesh3D.Sphere(radius, material: material));
        // Each thing is solid as it looks. One that is loose falls, and a hand can pick it up.
        void Place(Handle<Mesh3D> mesh, Collider3D solid, Vector3 at, float turn, bool loose)
        {
            var placed = Transform3D.At(at) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) };
            var thing = World.Spawn(placed, MeshInstance3D.Of(mesh), solid);
            if (!loose) return;
            thing.Add(new RigidBody3D());
            thing.Add(new XrGrabbable3D());
        }
        void PlaceBox(string name, Vector3 size, Handle<Material> material, Vector3 at, float turn = 0, bool loose = false) =>
            Place(Box(name, size, material), new Collider3D { Shape = ColliderShape3D.Box, Extents = size / 2 }, at, turn, loose);
        void PlaceBall(string name, float radius, Handle<Material> material, Vector3 at, bool loose = true) =>
            Place(Ball(name, radius, material), new Collider3D { Shape = ColliderShape3D.Sphere, Radius = radius }, at, 0, loose);

        var plaster = Surface("plaster", new Vector3(0.8f, 0.78f, 0.74f));
        PlaceBox("floor", new Vector3(Room.Side, Room.FloorThickness, Room.Side), Surface("boards", new Vector3(0.45f, 0.4f, 0.35f)),
            new Vector3(0, -Room.FloorThickness / 2, 0));
        var (half, middle) = (Room.Side / 2, Room.WallHeight / 2);
        var sideWall = new Vector3(Room.WallThickness, Room.WallHeight, Room.Side);
        PlaceBox("left wall", sideWall, plaster, new Vector3(-half, middle, 0));
        PlaceBox("right wall", sideWall, plaster, new Vector3(half, middle, 0));
        PlaceBox("back wall", new Vector3(Room.Side, Room.WallHeight, Room.WallThickness), plaster, new Vector3(0, middle, half));
        // The front wall: a piece each side of the doorway and one over it.
        var beside = (Room.Side - Room.DoorWidth) / 2;
        var frontWall = new Vector3(beside, Room.WallHeight, Room.WallThickness);
        PlaceBox("front wall, left", frontWall, plaster, new Vector3(-(Room.DoorWidth + beside) / 2, middle, -half));
        PlaceBox("front wall, right", frontWall, plaster, new Vector3((Room.DoorWidth + beside) / 2, middle, -half));
        PlaceBox("lintel", new Vector3(Room.DoorWidth, Room.WallHeight - Room.DoorHeight, Room.WallThickness), plaster,
            new Vector3(0, (Room.WallHeight + Room.DoorHeight) / 2, -half));

        var clay = Surface("clay", new Vector3(0.7f, 0.33f, 0.2f));
        var lacquer = Surface("lacquer", new Vector3(0.75f, 0.05f, 0.05f), roughness: 0.08f);
        var gold = Surface("gold", new Vector3(1, 0.78f, 0.34f), roughness: 0.2f, metallic: 1);
        var glaze = Surface("glaze", new Vector3(0.1f, 0.35f, 0.2f), roughness: 0.12f);
        PlaceBox("crate", new Vector3(0.6f), clay, new Vector3(-1.5f, 0.3f, -1), loose: true);
        PlaceBox("small crate", new Vector3(0.35f), clay, new Vector3(-1.5f, 0.775f, -1), 0.5f, loose: true);
        PlaceBall("chalk ball", 0.4f, Surface("chalk", new Vector3(0.25f, 0.4f, 0.7f)), new Vector3(-0.6f, 0.4f, -2.8f));
        PlaceBall("lacquer ball", 0.35f, lacquer, new Vector3(1.2f, 0.35f, -0.8f));
        PlaceBall("gold ball", 0.3f, gold, new Vector3(0.3f, 0.3f, -2));
        PlaceBox("glazed block", new Vector3(0.8f, 0.5f, 0.5f), glaze, new Vector3(2.4f, 0.25f, 0.6f), -0.4f);
        PlaceBox("light box", new Vector3(0.5f), Surface("glow", new Vector3(0.2f, 0.9f, 1), unlit: true), new Vector3(2.2f, 0.25f, -2.6f), 0.3f);
        PlaceBall("light ball", 0.2f, Surface("ember", new Vector3(1, 0.55f, 0.15f), unlit: true), new Vector3(-3, 1.6f, -3.5f), loose: false);

        // The bench and a row of small things to pick up, balls and boxes by turns.
        PlaceBox("bench", Room.Bench, Surface("bench", new Vector3(0.5f, 0.38f, 0.26f)), Room.BenchPlace);
        Handle<Material>[] colours = [lacquer, gold, glaze];
        var onBench = Room.BenchPlace + Vector3.UnitY * (Room.Bench.Y + Room.ToySize) / 2;
        for (var toy = 0; toy < Room.Toys; toy++)
        {
            var at = onBench + Vector3.UnitX * (toy - (Room.Toys - 1) / 2f) * Room.ToyGap;
            var colour = colours[toy % colours.Length];
            if (toy % 2 == 0) PlaceBall($"toy {toy}", Room.ToySize / 2, colour, at);
            else PlaceBox($"toy {toy}", new Vector3(Room.ToySize), colour, at, loose: true);
        }

        // The mirror: a frame a little behind the glass, and the camera that sees what the glass shows.
        var towardPlayer = Room.Eyes - Room.MirrorPlace;
        var mirrorTurn = MathF.Atan2(towardPlayer.X, towardPlayer.Z);
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, mirrorTurn);
        PlaceBox("mirror frame", new Vector3(Room.Mirror.X + 2 * Room.MirrorFrame, Room.Mirror.Y + 2 * Room.MirrorFrame, Room.MirrorFrame), Surface("frame", new Vector3(0.12f), roughness: 0.4f),
            Room.MirrorPlace - Vector3.Transform(Vector3.UnitZ, facing) * Room.MirrorFrame, mirrorTurn);
        var behind = World.Spawn(new Transform3D(), Camera3D.Perspective(Room.FieldOfView, Room.Near, Room.Far), Exposure3D.At(Room.Ev100),
            RenderView3D.Of((uint)(Room.MirrorPixels * Room.Mirror.X / Room.Mirror.Y), Room.MirrorPixels));
        World.Spawn(Transform3D.At(Room.MirrorPlace) with { Rotation = facing }, new Mirror { Size = Room.Mirror, Camera = behind.Id },
            new Sprite3D { DoubleSided = false }, new ViewTexture { View = behind.Id });
        World.AddSystem(new ReflectMirrors());

        World.Spawn(Sky3D.Clear);
        World.Spawn(new Transform3D { Rotation = Transform3D.Facing(Room.SunWay, Vector3.UnitY) ?? Quaternion.Identity },
            new DirectionalLight3D { Illuminance = Room.SunLux, Body = CelestialBody3D.Sun }, new Shadow3D { MaxDistance = Room.ShadowReach });
        World.Spawn(new Environment3D { Tonemap = Tonemap3D.AgX });
        World.Spawn(new GlobalIllumination3D());
        World.Spawn(Transform3D.At(0, middle, 0), new FogVolume3D { Size = new Vector3(Room.Side, Room.WallHeight, Room.Side), Density = Room.FogDensity });

        // The play space's origin, seated, with the head under it: the camera, which the headset moves while it shows the room.
        // The player wears their own avatar there, once they chose one: the console's avatar FILE.vrm.
        _origin = World.Spawn(Transform3D.At(Room.Eyes), new XrOrigin3D { Floor = XrFloor.Seated }, new XrLocomotion3D(), new XrBody3D());
        World.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(Room.FieldOfView, Room.Near, Room.Far),
            Exposure3D.At(Room.Ev100)).SetParent(_origin);

        // The hands, beside the head: a controller where each is held, which grabs, and a pointer along where it aims.
        var pointer = Box("pointer", Room.Pointer, Surface("pointer", new Vector3(0.2f, 0.9f, 1), unlit: true));
        for (var side = XrHand.Left; side <= XrHand.Right; side++)
        {
            var rest = Transform3D.At(Room.RestingHand with { X = side == XrHand.Left ? -Room.RestingHand.X : Room.RestingHand.X });
            World.Spawn(rest, new XrController3D { Hand = side, Pose = XrHandPose.Grip }, new XrControllerModel3D(), new XrGrabber3D()).SetParent(_origin);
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
        if (keyboard.JustPressed(Key.T))
        {
            ref var moving = ref _origin.Get<XrLocomotion3D>().Value.Moving;
            moving = moving == XrMoving.Teleport ? XrMoving.Walk : XrMoving.Teleport;
        }
    }
}
