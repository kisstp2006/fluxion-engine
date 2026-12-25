// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;

/// <summary>A character built from more shapes than a person has, as a walking machine is: each of them stops it.</summary>
static class CharacterOfManyShapes
{
    private const int ShapeCount = 20;
    private const float Half = 0.4f, WallAt = 3;

    public static void Run(GameWorld world, Action<bool, string> check)
    {
        var tower = world.Spawn(Transform3D.At(0, 0, 0), new CharacterBody3D());
        for (var storey = 0; storey < ShapeCount; storey++)
            world.Spawn(Transform3D.At(0, storey, 0), Collider3D.Box(new Vector3(Half))).SetParent(tower);
        var wall = world.Spawn(Transform3D.At(WallAt, 0, 0), Collider3D.Box(new Vector3(Half)));
        var stopped = 0;
        for (var storey = 0; storey < ShapeCount; storey++)
        {
            tower.Get<Transform3D>().Value.Position = Vector3.Zero;
            wall.Get<Transform3D>().Value.Position = new Vector3(WallAt, storey, 0);
            world.Step();
            if (tower.MoveAndCollide(new Vector3(2 * WallAt, 0, 0)) is { } hit && hit.Body == wall.Id) stopped++;
        }
        check(stopped == ShapeCount, $"every shape of a character stops it, however many it has: {stopped} of {ShapeCount}");

        // Two characters by turns: neither moves with the other's shapes.
        var ball = world.Spawn(Transform3D.At(0, 0, 10), new CharacterBody3D(), Collider3D.Sphere(Half));
        world.Step();
        check(ball.MoveAndCollide(new Vector3(2 * WallAt, ShapeCount, 0)) is null && tower.Get<Transform3D>().Value.Position.X < WallAt, "and one of one shape beside it goes on alone");
        tower.MoveAndSlide();
        ball.MoveAndSlide();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 60; step++)
        {
            tower.MoveAndSlide();
            ball.MoveAndSlide();
        }
        check(GC.GetAllocatedBytesForCurrentThread() == before, "nor do their moves take memory");
    }
}
