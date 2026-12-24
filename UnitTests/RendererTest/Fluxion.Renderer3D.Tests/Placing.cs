// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

/// <summary>Instances are placed only where something changed, and must then stand exactly where placing all of them
/// would have put them: after every kind of change, at random, each instance is held against its entity's place worked
/// out anew, and the picture against that of a renderer that never saw the changes.</summary>
static class Placing
{
    private const int Things = 48, Rounds = 400, Seed = 11;
    /// <summary>Frames after which every shadow of what stands still is a kept one.</summary>
    private const int Settling = 40;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        var (floor, lamp, meshes, blue) = Furnish(stage);
        var random = new Random(Seed);
        var things = new List<Entity>();
        Vector3 Somewhere() => new(random.NextSingle() * 6 - 3, random.NextSingle() * 4 - 2, random.NextSingle() * -6);
        void Add() => things.Add(stage.World.Spawn(Transform3D.At(Somewhere()), MeshInstance3D.Of(meshes[random.Next(meshes.Length)])));
        while (things.Count < Things) Add();
        stage.Draw();

        var writtenWhenStill = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var one = things[random.Next(things.Count)];
            var other = things[random.Next(things.Count)];
            var still = false;
            switch (random.Next(12))
            {
                case 0: one.Get<Transform3D>().Value.Position = Somewhere(); break;
                case 1: one.Get<Transform3D>().Value.Scale = new Vector3(0.5f + random.NextSingle()); break;
                case 2 when one != other && !other.IsDescendantOf(one): one.SetParent(other); break;
                case 3: one.SetParent(Entity.None); break;
                case 4: one.Enabled = !one.Enabled; break;
                case 5 when one.Has<MeshInstance3D>(): one.Remove<MeshInstance3D>(); break;
                case 5: one.Add(MeshInstance3D.Of(meshes[0])); break;
                case 6:
                    one.Despawn();
                    things.RemoveAll(thing => !thing.IsAlive);
                    while (things.Count < Things) Add();
                    break;
                case 7 when one.Has<Material3D>(): one.Remove<Material3D>(); break;
                case 7: one.Add(new Material3D { Material = blue }); break;
                case 8 when one.Has<MeshInstance3D>(): one.Get<MeshInstance3D>().Value.Visible ^= true; break;
                case 9:
                    lamp.Enabled = !lamp.Enabled;
                    still = true;
                    break;
                default: still = true; break;
            }
            if (round % 8 == 0) stage.Draw();
            else stage.Renderer.Scene.Gather(stage.World, 1);
            if (still) writtenWhenStill += stage.Renderer.Scene.Written;
            Compare(stage, things.Append(floor), $"{path}: round {round}", check);
        }
        check(writtenWhenStill == 0, $"{path}: a lamp switched, or nothing at all, places nothing: {writtenWhenStill} instances written");

        var seen = stage.Draw(Settling);
        var transforms = stage.World.ModuleOrAdd<Transforms3D>();
        // A device has room for one whole renderer: the first goes before the other comes.
        stage.Renderer.Dispose();
        using var fresh = Lighting.Lit(graphics, files, path, out _);
        var (_, sameLamp, sameMeshes, sameBlue) = Furnish(fresh);
        sameLamp.Enabled = lamp.Enabled;
        foreach (var thing in things)
        {
            if (!thing.IsActive || !thing.Has<MeshInstance3D>()) continue;
            transforms.TryWorldTransform(thing.Id, out var placed);
            var instance = thing.Get<MeshInstance3D>().Value;
            var same = fresh.World.Spawn(placed, instance with { Mesh = sameMeshes[Array.IndexOf(meshes, instance.Mesh)] });
            if (thing.Has<Material3D>()) same.Add(new Material3D { Material = sameBlue });
        }
        check(Limit.AtMost(Pictures.Differing(seen, fresh.Draw(Settling)), 0), $"{path}: drawn as by a renderer that never saw the changes");
    }

    /// <summary>What stands in the picture throughout: the floor and two lamps; and the meshes and the material things are
    /// made of.</summary>
    private static (Entity Floor, Entity Lamp, Handle<Mesh3D>[] Meshes, Handle<Material> Blue) Furnish(Stage stage)
    {
        var floor = stage.Place(stage.Mesh("floor", Mesh3D.Plane(14, Lighting.Matte(stage, "floor grey", new(0.6f, 0.6f, 0.6f, 1)))), new Vector3(0, -2.5f, -4));
        stage.World.Spawn(Transform3D.At(3, 4, 3), new PointLight3D { Intensity = 60_000, Range = 30 }, new Shadow3D());
        var lamp = stage.World.Spawn(Transform3D.At(-3, 3, 0), new PointLight3D { Intensity = 30_000, Range = 30 });
        Handle<Mesh3D>[] meshes = [stage.Mesh("box", Mesh3D.Box(new Vector3(0.6f), stage.Colour("red", new(1, 0, 0, 1)))),
            stage.Mesh("ball", Mesh3D.Sphere(0.4f, material: stage.Colour("green", new(0, 1, 0, 1))))];
        return (floor, lamp, meshes, stage.Colour("blue", new(0, 0, 1, 1)));
    }

    private static void Compare(Stage stage, IEnumerable<Entity> things, string when, Action<bool, string> check)
    {
        var scene = stage.Renderer.Scene;
        var transforms = stage.World.ModuleOrAdd<Transforms3D>();
        var slots = new Dictionary<EntityId, int>();
        for (var slot = 0; slot < scene.Count; slot++)
            if (!scene.EntityAt(slot).IsNone) check(slots.TryAdd(scene.EntityAt(slot), slot), $"{when}: an entity has one slot");
        var drawn = 0;
        foreach (var thing in things)
        {
            if (!thing.IsActive || !thing.Has<MeshInstance3D>()) continue;
            drawn++;
            transforms.TryResolve(thing.Id, thing.Get<Transform3D>().Value, 1, out var placed);
            var instance = thing.Get<MeshInstance3D>().Value;
            var right = slots.TryGetValue(thing.Id, out var slot) && scene.WorldAt(slot) == placed.Matrix
                && scene.Instances[slot].Layers == (instance.Visible ? instance.RenderLayers : 0)
                && scene.Instances[slot].Material == (thing.Has<Material3D>() ? (uint)stage.Resources.Get(thing.Get<Material3D>().Value.Material)!.Places.In(stage.Renderer.Materials) : GpuConstants.NoMaterial);
            check(right, $"{when}: {thing} is placed as it stands");
        }
        check(slots.Count == drawn && scene.Taken == drawn, $"{when}: {drawn} are drawn, {slots.Count} have a slot");
    }
}
