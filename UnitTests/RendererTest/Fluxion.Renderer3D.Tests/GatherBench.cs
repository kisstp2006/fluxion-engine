// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The processor's time over gathering a large world's instances each frame: roots, and the same hung from
/// parents as a map's models are; all of them still, a few of them moving, and a lamp among them switched each
/// frame.</summary>
static class GatherBench
{
    private const int Side = 320, Gathers = 200, WarmGathers = 30, MovingStep = 1000, ChildrenEach = 32;
    private enum Happening { Still, AFewMove, AParentMoves, ALampIsSwitched }

    public static void Run(GraphicsDevice graphics, GameFiles files, string label)
    {
        foreach (var hung in (bool[])[false, true]) Measure(graphics, files, $"{label}: {(hung ? "hung" : "roots")}", hung);
    }

    private static void Measure(GraphicsDevice graphics, GameFiles files, string label, bool hung)
    {
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        var box = stage.Mesh("box", Mesh3D.Box(Vector3.One));
        var lamp = stage.World.Spawn(Transform3D.At(0, 5, 0), new PointLight3D());
        var placed = new List<Entity>();
        for (var x = 0; x < Side; x++)
            for (var z = 0; z < Side; z++)
            {
                placed.Add(stage.World.Spawn(Transform3D.At(x * 2, 0, z * 2), MeshInstance3D.Of(box)));
                if (hung && placed.Count % ChildrenEach != 1) placed[^1].SetParent(placed[(placed.Count - 1) / ChildrenEach * ChildrenEach]);
            }
        stage.Draw();
        foreach (var happening in Enum.GetValues<Happening>())
        {
            var times = new List<double>();
            for (var gather = 0; gather < WarmGathers + Gathers; gather++)
            {
                if (happening == Happening.AFewMove)
                    for (var at = 1; at < placed.Count; at += MovingStep) placed[at].Get<Transform3D>().Value.Position.Y = gather % 2;
                if (happening == Happening.AParentMoves) placed[0].Get<Transform3D>().Value.Position.Y = gather % 2;
                if (happening == Happening.ALampIsSwitched) lamp.Enabled = gather % 2 == 0;
                var from = Stopwatch.GetTimestamp();
                stage.Renderer.Scene.Gather(stage.World, 1);
                if (gather >= WarmGathers) times.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine($"{label}, {happening}: median {times[Gathers / 2]:F3} ms, a tenth over {times[Gathers * 9 / 10]:F3} ms");
        }
    }
}
