// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphGames.Tests;

internal static class DoorTests
{
    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("door", "Physics3D", "Animation");
        var world = game.World;
        var creak = game.Sound("creak.wav", 0.3f);
        var door = game.Graph("door.fxgraph", PlayedGraphs.Door());

        var leaf = world.Spawn(Transform3D.At(0, 1, 0));
        leaf.Name = "Leaf";
        var opens = world.Spawn(Transform3D.At(0, 1, 0), new Area3D(), Collider3D.Box(new Vector3(1, 1, 1))).AddGraph(door);
        Entity Walker(string name)
        {
            var walker = world.Spawn(Transform3D.At(5, 1, 0), new RigidBody3D { Kind = BodyKind3D.Kinematic }, Collider3D.Sphere(0.3f));
            walker.Name = name;
            return walker;
        }
        var (player, cat) = (Walker("Player"), Walker("Cat"));
        player.Groups.Add("player");
        game.Frames(3);
        opens.The<AssetId>("sound") = creak;

        float Angle() => leaf.AnglesIn3D().Y;
        void Go(Entity walker, float x)
        {
            walker.PutAt(new Vector3(x, 1, 0));
            game.Frames(2);
        }

        Go(cat, 0);
        game.Seconds(0.2f);
        check(MathF.Abs(Angle()) < 0.01f && !opens.The<bool>("open"), $"a door stays closed for who is not the player: {game.Said(door)}");
        Go(cat, 5);
        Go(player, 0);
        check(opens.The<bool>("open") && game.Playing == 1, $"for the player it begins to open, and is heard: {game.Playing} sounds; {game.Said(door)}");
        game.Seconds(0.25f);
        check(Angle() is > 20 and < 70, $"half way it is about half open: {Angle()}");
        game.Seconds(0.4f);
        check(MathF.Abs(Angle() - 90) < 0.1f, $"then it is open: {Angle()}");
        game.Seconds(1);
        check(MathF.Abs(Angle() - 90) < 0.1f && game.Playing == 0, "and stays so while the player stands there");
        Go(player, 5);
        game.Seconds(0.25f);
        check(Angle() is > 20 and < 70, $"behind him it closes: {Angle()}");
        game.Seconds(0.5f);
        check(MathF.Abs(Angle()) < 0.1f && !opens.The<bool>("open"), $"and is closed: {Angle()}; {game.Said(door)}");
        Go(player, 0);
        game.Seconds(0.7f);
        check(MathF.Abs(Angle() - 90) < 0.1f, "and it opens again");
    }
}
