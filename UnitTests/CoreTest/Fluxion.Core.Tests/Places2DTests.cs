// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Renderer2D;

internal static partial class Program
{
    /// <summary>Where 2D things are in a world of the core alone, that nothing draws.</summary>
    private static void PlacesInAFlatWorld()
    {
        using var world = TestWorld();
        world.AddSystem(new SnapshotTransforms2D());
        var transforms = world.ModuleOrAdd<Transforms2D>();
        var parent = world.Spawn(Transform2D.At(100, 0) with { Rotation = MathF.PI / 2, ScaleX = 2, ScaleY = 2 });
        var child = world.Spawn(Transform2D.At(10, 0).Interpolated());
        child.SetParent(parent);
        Check(transforms.TryWorldTransform(child.Id, out var placed) && Vector2.Distance(placed.Position, new(100, 20)) < 1e-4f && placed.ScaleX == 2, $"a 2D thing hangs from its parent: {placed.Position}");
        world.Step();
        ref var local = ref child.Get<Transform2D>().Value;
        local.X = 20;
        Check(transforms.TryResolve(child.Id, local, 0.5f, out placed) && Vector2.Distance(placed.Position, new(100, 30)) < 1e-4f, $"and is half way between two steps: {placed.Position}");
        transforms.Jumped(child.Id);
        Check(transforms.TryResolve(child.Id, local, 0.5f, out placed) && Vector2.Distance(placed.Position, new(100, 40)) < 1e-4f, $"one that jumped is where it is, not on its way: {placed.Position}");
        world.Step();
        local.X = 30;
        Check(transforms.TryResolve(child.Id, local, 0.5f, out placed) && Vector2.Distance(placed.Position, new(100, 50)) < 1e-4f, $"until the next step: {placed.Position}");
        local.X = 20;

        world.Paused = true;
        world.Step();
        world.Step();
        Check(transforms.TryResolve(child.Id, local, 0, out placed) && Vector2.Distance(placed.Position, new(100, 40)) < 1e-4f, $"in a paused world it stands where it was last put, and does not swing between two steps: {placed.Position}");
        world.Paused = false;

        var seen = world.ModuleOrAdd<Viewpoint2D>();
        Check(seen.MiddleShown is null && !seen.TryFind(out _), "a world that nothing draws is seen from nowhere");

        // A layer of a scene that stands in 2D comes when something in 2D is near.
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var flat = new GameWorld();
        Scene.Load(flat, """{ "fluxion_scene": 3, "entities": [ { "name": "Far", "instance": "res://hut.json", "Transform2D": { "x": 500 }, "SceneLayer": { "within": 20 } } ] }"""u8.ToArray(),
            new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true });
        var layers = flat.Module<SceneLayers>();
        var layer = layers.Of(flat.FindByName("Far"))!;
        var walker = flat.Spawn(Transform2D.At(0, 0));
        layers.AddViewpoint(walker);
        void Until(LayerState state)
        {
            for (var from = Stopwatch.StartNew(); layer.State != state && from.Elapsed.TotalSeconds < 5; Thread.Sleep(1)) flat.Step();
        }
        flat.Step();
        Check(layer.State == LayerState.Away, "far away in 2D it is not there");
        walker.Get<Transform2D>().Value.X = 495;
        Until(LayerState.Here);
        Check(layer.State == LayerState.Here, $"and near it is: {layer.State} {layer.Error}");
        walker.Get<Transform2D>().Value.X = 0;
        Until(LayerState.Away);
        Check(layer.State == LayerState.Away, "until it is far again");
    }
}
