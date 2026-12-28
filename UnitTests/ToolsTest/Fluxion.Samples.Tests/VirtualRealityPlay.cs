// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XRInteraction;
using Fluxion.Renderer3D;
using VirtualReality;

namespace Fluxion.Samples.Tests;

/// <summary>The room for a headset, played on the monitor by somebody who has none: they walk about it and up the steps, pick up a cube and
/// throw it, and light the torch. What a headset needs is looked for in the scene.</summary>
[Plays("vr", nameof(VirtualReality))]
internal static class VirtualRealityPlay
{
    private const uint Room = 1, Things = 2;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var player = new Player(game, pictures);
        player.LooksRound();
        player.ThrowsACube();
        player.LightsTheTorch();
        player.WalksUpTheSteps();
        player.PlaysWithTheBall();
        player.IsReadyForAHeadset();
    }

    private sealed class Player(PlayedGame game, string? pictures)
    {
        private const float Reach = 2.4f;

        private Vector2 _mouse;

        private GameWorld World => game.State!.World;
        private Walker Walker => World.FindScript<Walker>()!;
        private Transform3D Eyes => Placed(Walker.Head.Entity);
        private Vector3 Feet => Placed(Walker.Entity).Position;
        private Entity Thing(string name) => World.FindByName("Things").FindByName(name);

        private Transform3D Placed(Entity entity) => World.Module<Transforms3D>().TryWorldTransform(entity.Id, out var placed) ? placed : throw new InvalidOperationException($"{entity} has no place");

        public void LooksRound()
        {
            var lay = Thing("Cube 3").WorldPosition;
            game.Frames(90);
            game.Picture(pictures, "vr-start");
            Check.True(World.FindScript<MonitorScreen>()!.Help.Enabled && Walker.Entity.Get<CharacterBody3D>().Value.OnFloor && Vector3.Distance(lay, Thing("Cube 3").WorldPosition) < 0.01f,
                "the player stands in the room, and the cubes lie on the table as the scene has them");
            var before = Eyes.Forward;
            LookAt(Eyes.Position + Vector3.UnitX);
            Check.True(Vector3.Dot(before, Eyes.Right) < -0.99f, "the mouse turns the head");
            LookAt(Eyes.Position + before);
            game.Hold(90, Key.W);
            Check.True(Feet.Z is < 1.9f and > 1.6f, $"W walks up to the table, which is in the way: {Feet.Z:0.00}");
        }

        public void ThrowsACube()
        {
            var cube = Thing("Cube 4");
            var hand = World.FindScript<MouseHand>()!;
            PickUp(cube);
            var away = Vector3.Distance(cube.WorldPosition, Eyes.Apply(hand.HoldAt));
            Check.True(away < 0.03f, $"a click picks up the cube that is looked at, and it is carried before the eyes: {away:0.000} m from its place");
            game.Picture(pictures, "vr-held");
            game.Hold(40, Key.D);
            away = Vector3.Distance(cube.WorldPosition, Eyes.Apply(hand.HoldAt));
            Check.True(away < 0.15f, $"it comes along as one walks: {away:0.000} m from its place");

            var thrown = Vector3.Zero;
            cube.Connect((Entity _, in XrGrabbable3D.Released released) => thrown = released.Velocity);
            LookAt(new(1.4f, 1.6f, -3));
            var from = cube.WorldPosition;
            Click(MouseButton.Left);
            game.Frames(16);
            game.Picture(pictures, "vr-thrown");
            game.Frames(180);
            var lies = cube.WorldPosition;
            Check.True(MathF.Abs(thrown.Length() - hand.ThrowSpeed) < 0.01f && from.Z - lies.Z > 2, $"another click throws it: {from.Z - lies.Z:0.0} m far");
            Check.True(MathF.Abs(lies.X) < 6 && MathF.Abs(lies.Z) < 6 && lies.Y > 0, $"and it stays in the room: {lies}");
        }

        public void LightsTheTorch()
        {
            var torch = Thing("Torch");
            var glow = torch.GetScript<Torch>()!.Glow;
            Click(MouseButton.Right);
            Check.True(!glow.Enabled, "the torch on the table does not mind the trigger");
            Go((0, 2.4f));
            PickUp(torch);
            Check.True(!glow.Enabled && Vector3.Dot(Placed(torch).Forward, Eyes.Forward) > 0.99f, "the torch is held, and points where one looks");
            Click(MouseButton.Right);
            Check.True(glow.Enabled, "the right button is its trigger: it shines");
            Click(MouseButton.Right);
            Check.True(!glow.Enabled, "and once more puts it out");
            Click(MouseButton.Right);
            Go((2, 2.4f), (3, 0));
            LookAt(new(6, 1.4f, -0.8f));
            game.Frames(30);
            game.Picture(pictures, "vr-torch");
            Click(MouseButton.Left);
            game.Frames(150);
            game.Picture(pictures, "vr-torch-thrown");
            Check.True(glow.Enabled, "it shines on when it is thrown");
            Click(MouseButton.Right);
            Check.True(glow.Enabled, "and no longer minds the trigger");
        }

        public void WalksUpTheSteps()
        {
            Go((3.7f, -1));
            Check.True(Feet.Y < 0.01f, "it walks on the floor");
            Go((3.7f, -4.6f));
            Check.True(MathF.Abs(Feet.Y - 0.6f) < 0.01f, $"the steps lead onto the platform: {Feet.Y:0.00} m up");
            LookAt(new(-2, 0.4f, 2));
            game.Frames(30);
            game.Picture(pictures, "vr-platform");
            Go((-2, -4.6f));
            Check.True(Feet.Y < 0.01f, "and one can step down from it");
        }

        public void PlaysWithTheBall()
        {
            var ball = Thing("Ball");
            Go((-1.4f, -1), (-1.4f, 2.4f), (0, 2.4f));
            PickUp(ball);
            game.Input.Actions["look_up"].Press();
            game.Frames(30);
            game.Input.Actions["look_up"].Release();
            Check.True(Eyes.Forward.Y > 0 && Vector3.Distance(ball.WorldPosition, Eyes.Position) < 0.8f, "the stick of a gamepad turns the head too, and the ball in the hand goes along");
            Click(MouseButton.Left);
            game.Frames(180);
            var lies = ball.WorldPosition;
            Check.True(lies.Z < -1 && MathF.Abs(lies.X) < 6 && MathF.Abs(lies.Z) < 6, $"the ball flies over the table, and stays in the room: {lies}");
        }

        /// <summary>There is no headset here. That the engine finds what it moves by one can still be seen.</summary>
        public void IsReadyForAHeadset()
        {
            var rig = Walker.Entity;
            Check.True(rig.Has<XrOrigin3D>() && rig.Get<XrLocomotion3D>().Value is { Moving: XrMoving.Teleport, Turning: XrTurning.Snap, CollisionMask: Room } && Walker.Head.Entity.Has<XrCamera3D>(),
                "the player is a play space with a head, and teleports onto what belongs to the room alone");
            foreach (var hand in (XrHand[])[XrHand.Left, XrHand.Right])
            {
                var held = rig.FindByName(hand + " hand");
                Check.True(held.Get<XrController3D>().Value is var controller && controller.Hand == hand && controller.Pose == XrHandPose.Grip && held.Has<XrGrabber3D>() && held.Has<XrControllerModel3D>(),
                    $"the {hand.ToString().ToLowerInvariant()} hand is seen, and picks things up");
            }
            var things = World.FindByName("Things").Children;
            foreach (var thing in things)
                Check.True(thing.Has<XrGrabbable3D>() && thing.Has<RigidBody3D>() && thing.Get<Collider3D>().Value.CollisionLayer == Things, $"{thing.Name} can be picked up");
        }

        private void PickUp(Entity thing)
        {
            LookAt(thing.WorldPosition);
            Check.True(Vector3.Distance(Eyes.Position, thing.WorldPosition) < Reach, $"{thing.Name} is in reach");
            Click(MouseButton.Left);
            game.Frames(40);
        }

        /// <summary>Turns the head by the mouse until it looks at a place.</summary>
        private void LookAt(Vector3 place)
        {
            var (now, way) = (Eyes.Forward, Vector3.Normalize(place - Eyes.Position));
            var right = MathF.IEEERemainder(MathF.Atan2(way.X, -way.Z) - MathF.Atan2(now.X, -now.Z), MathF.Tau);
            var down = MathF.Asin(now.Y) - MathF.Asin(way.Y);
            game.Point(_mouse += new Vector2(right, down) / Walker.MouseSpeed);
            game.Frames(1);
        }

        private void Click(MouseButton button)
        {
            foreach (var action in (KeyAction[])[KeyAction.Press, KeyAction.Release])
            {
                game.Send(new Event { Kind = EventKind.MouseButton, Button = new ButtonData { Button = button, Action = action } });
                game.Frames(1);
            }
        }

        /// <summary>Walks from place to place.</summary>
        private void Go(params ReadOnlySpan<(float X, float Z)> places)
        {
            foreach (var (x, z) in places)
            {
                var (place, frame) = (new Vector2(x, z), 0);
                game.Down(Key.W);
                while (Away(place).Length() > 0.15f && frame++ < 500)
                {
                    if (frame % 6 == 1) LookAt(Eyes.Position + new Vector3(Away(place).X, 0, Away(place).Y));
                    game.Frames(1);
                }
                game.Up(Key.W);
                game.Frames(20);
                Check.True(frame < 500, $"one can walk to {place}: {Feet}");
            }
        }

        private Vector2 Away(Vector2 place) => place - new Vector2(Feet.X, Feet.Z);
    }
}
