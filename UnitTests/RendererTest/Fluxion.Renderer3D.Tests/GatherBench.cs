// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The processor's time over gathering a large world's instances each frame: all of them still, and a few of
/// them moving.</summary>
static class GatherBench
{
    private const int Side = 320, Gathers = 400, WarmGathers = 50, MovingStep = 1000;

    public static void Run(GraphicsDevice graphics, GameFiles files, string label)
    {
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        var box = stage.Mesh("box", Mesh3D.Box(Vector3.One));
        var placed = new List<Entity>();
        for (var x = 0; x < Side; x++)
            for (var z = 0; z < Side; z++) placed.Add(stage.World.Spawn(Transform3D.At(x * 2, 0, z * 2), MeshInstance3D.Of(box)));
        stage.Draw();
        foreach (var moving in (bool[])[false, true])
        {
            var times = new List<double>();
            for (var gather = 0; gather < WarmGathers + Gathers; gather++)
            {
                if (moving) for (var at = 0; at < placed.Count; at += MovingStep) placed[at].Get<Transform3D>().Value.Position.Y = gather % 2;
                var from = Stopwatch.GetTimestamp();
                stage.Renderer.Scene.Gather(stage.World, 1);
                if (gather >= WarmGathers) times.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine($"{label}: {placed.Count} instances, {(moving ? $"one in {MovingStep} moving" : "all still")}: median {times[Gathers / 2]:F3} ms, a tenth over {times[Gathers * 9 / 10]:F3} ms");
        }
    }
}
