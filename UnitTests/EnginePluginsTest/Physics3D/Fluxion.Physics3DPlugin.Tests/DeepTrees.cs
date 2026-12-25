// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;

/// <summary>What hangs at the end of a long chain, as a tentacle's tip does, is where it is and is hit there.</summary>
static class DeepTrees
{
    private const int Links = 300;

    public static void Run(GameWorld world, Action<bool, string> check)
    {
        var body = world.Spawn(Transform3D.At(0, 0, 0), new RigidBody3D { Kind = BodyKind3D.Kinematic });
        var tip = Chain(world, body);
        tip.Add(Collider3D.Box(new Vector3(0.25f)));
        tip.Add(new RayCast3D { Target = new Vector3(0, 0, -5), ExcludeParent = true });
        var still = Chain(world, world.Spawn(Transform3D.At(0, 50, 0)));
        still.Add(Collider3D.Box(new Vector3(0.25f)));
        world.Step();
        var physics = world.Module<PhysicsWorld3D>();

        check(world.ModuleOrAdd<Transforms3D>().TryWorldTransform(tip.Id, out var placed) && placed.Position == new Vector3(Links, 0, 0), $"the tip of {Links} links is where they lead: {placed.Position}");
        check(physics.ObjectOf(tip.Id) == body.Id && physics.CastRay(new Vector3(Links, 5, 0), new Vector3(Links, -5, 0)) is { } hit && hit.Body == body.Id && hit.Collider == tip.Id,
              "a ray meets it, and names the body it hangs from");
        check(physics.CastRay(new Vector3(Links, 55, 0), new Vector3(Links, 45, 0)) is { } met && met.Body == still.Id, "and one that hangs from no body is one of its own");
        check(!tip.Get<RayCast3D>().Value.Colliding, "a ray cast from it passes over the body it hangs from");
        body.Get<Transform3D>().Value.Position.Z = 1;
        world.Step();
        var before = GC.GetAllocatedBytesForCurrentThread();
        body.Get<Transform3D>().Value.Position.Z = 2;
        world.Step();
        check(GC.GetAllocatedBytesForCurrentThread() == before, "nor does it take memory each step");
    }

    private static Entity Chain(GameWorld world, Entity from)
    {
        for (var link = 0; link < Links; link++)
        {
            var next = world.Spawn(Transform3D.At(1, 0, 0));
            next.SetParent(from);
            from = next;
        }
        return from;
    }
}
