// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

/// <summary>The distance field composed again round what moves: that it holds a thing come to rest as if it had always
/// been there, and the GPU's time of one thing turning among thousands that stand still.</summary>
static class FieldComposing
{
    private const int Things = 16_000, BenchFrames = 160, FirstTold = 20, SettleFrames = 60, FramesPerRun = 40;
    private const int Beside = 300, Steps = 40;
    private const float Reach = 70, Height = 8, Spacing = 1.5f, TurnPerFrame = 0.15f;
    /// <summary>The bricks of the two far cascades a frame may compose while something keeps moving in them, and the turns
    /// after which it is taken to.</summary>
    private const int FarBricksAFrame = 12, KeepsTurning = 100;
    /// <summary>How far apart two compositions of the same may be, in metres: a half's rounding.</summary>
    private const float Same = 0.001f;

    /// <summary>A thing drifts by steps too small for the coarse cascades to follow each, and rests: every voxel is then
    /// as in a world where it was put there at once.</summary>
    public static void Run(GraphicsDevice graphics, GameFiles files, Action<bool, string> check)
    {
        var (from, step) = (new Vector3(0, 2, -3), new Vector3(0.021f, 0.004f, 0));
        var drifted = Fields(graphics, files, from, step);
        var put = Fields(graphics, files, from + step * Steps, Vector3.Zero);
        var untouched = Fields(graphics, files, from, Vector3.Zero);
        for (var cascade = 0; cascade < drifted.Length; cascade++)
        {
            var apart = Apart(drifted[cascade], put[cascade]);
            check(apart == 0 && Apart(untouched[cascade], put[cascade]) > 0,
                $"{graphics.Device.Backend}, a thing that drifted and came to rest is in the distance field's cascade {cascade} where it rests ({apart} voxels otherwise)");
        }
        Turning(graphics, files, check);
    }

    /// <summary>A thing that keeps turning, as a fan: the far cascades follow it a few bricks a frame, without falling
    /// ever farther behind.</summary>
    private static void Turning(GraphicsDevice graphics, GameFiles files, Action<bool, string> check)
    {
        using var stage = Scene(graphics, files, Beside, out var blade);
        Settle(stage);
        var fields = stage.Renderer.Gi!.Fields;
        var (most, taken) = (0, 0);
        for (var frame = 0; frame < BenchFrames; frame++)
        {
            blade.Get<Transform3D>().Value = blade.Get<Transform3D>().Value with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame * TurnPerFrame) };
            stage.Draw();
            var far = fields.ComposedIn(2) + fields.ComposedIn(3);
            if (frame >= KeepsTurning) (most, taken) = (Math.Max(most, far), taken + far);
        }
        stage.Draw(SettleFrames);
        check(taken > 0 && most <= FarBricksAFrame && fields.Following == 0,
            $"{graphics.Device.Backend}, a blade that keeps turning has at most {most} of the far cascades' bricks composed in a frame ({taken} in {BenchFrames - KeepsTurning} frames), and none waits once it rests ({fields.Following})");
    }

    private static int Apart(Vector2[] one, Vector2[] other)
    {
        var apart = 0;
        for (var at = 0; at < one.Length; at++)
            if (MathF.Abs(one[at].X - other[at].X) > Same) apart++;
        return apart;
    }

    /// <summary>Every cascade's voxels among a few hundred things, once one of them has gone so many steps and rested.</summary>
    private static Vector2[][] Fields(GraphicsDevice graphics, GameFiles files, Vector3 from, Vector3 step)
    {
        using var stage = Scene(graphics, files, Beside, out var moved);
        moved.Get<Transform3D>().Value = moved.Get<Transform3D>().Value with { Position = from };
        Settle(stage);
        if (step != Vector3.Zero)
            for (var at = 1; at <= Steps; at++)
            {
                moved.Get<Transform3D>().Value = moved.Get<Transform3D>().Value with { Position = from + step * at };
                stage.Draw();
            }
        stage.Draw(SettleFrames);
        var fields = stage.Renderer.Gi!.Fields;
        return [.. fields.Distances.Select((distances, cascade) => Read(graphics.Device, distances, fields.Owners[cascade]))];
    }

    /// <summary>Boxes and balls strewn over the ground, and a blade among them.</summary>
    private static Stage Scene(GraphicsDevice graphics, GameFiles files, int things, out Entity blade)
    {
        var stage = Lighting.Lit(graphics, files, GeometryPath3D.Compute, out _);
        stage.World.Spawn(new GlobalIllumination3D { ProbeSpacing = Spacing });
        var box = stage.Mesh("box", Mesh3D.Box(Vector3.One, Lighting.Matte(stage, "box", Vector4.One)));
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.5f, material: Lighting.Matte(stage, "ball", Vector4.One)));
        var random = new Random(1);
        for (var at = 0; at < things; at++)
        {
            var place = new Vector3((random.NextSingle() - 0.5f) * Reach * 2, random.NextSingle() * Height, (random.NextSingle() - 0.5f) * Reach * 2);
            var turn = Quaternion.CreateFromYawPitchRoll(random.NextSingle() * MathF.Tau, random.NextSingle(), random.NextSingle());
            var size = new Vector3(0.2f + random.NextSingle() * 2, 0.2f + random.NextSingle(), 0.2f + random.NextSingle() * 2);
            stage.World.Spawn(Transform3D.At(place) with { Rotation = turn, Scale = size }, new MeshInstance3D { Mesh = at % 3 == 0 ? ball : box });
        }
        blade = stage.World.Spawn(Transform3D.At(0, 2, -3) with { Scale = new Vector3(1.2f, 0.05f, 0.2f) }, new MeshInstance3D { Mesh = box });
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 5);
        return stage;
    }

    private static void Settle(Stage stage)
    {
        stage.Draw();
        GlobalIllumination.AwaitFields(stage);
        stage.Draw(SettleFrames);
    }

    /// <summary>Times composing, a pass a cascade, the blade turning.</summary>
    public static void Bench(GraphicsDevice graphics, GameFiles files)
    {
        using var stage = Scene(graphics, files, Things, out var blade);
        Settle(stage);
        var fields = stage.Renderer.Gi!.Fields;
        stage.Renderer.ProfilePasses = true;
        var times = new SortedDictionary<string, List<double>>();
        var (jobs, assigned) = (fields.JobsTotal, fields.AssignedTotal);
        for (var frame = 0; frame < BenchFrames; frame++)
        {
            stage.Renderer.ProfiledPast = frame / FramesPerRun * stage.Renderer.MostProfiledPasses;
            blade.Get<Transform3D>().Value = blade.Get<Transform3D>().Value with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame * TurnPerFrame) };
            stage.Draw();
            _ = stage.Renderer.ReadStats();
            if (frame < FirstTold) continue;
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
            {
                if (!pass.StartsWith("compose", StringComparison.Ordinal)) continue;
                if (!times.TryGetValue(pass, out var list)) times[pass] = list = [];
                list.Add(milliseconds);
            }
        }
        (jobs, assigned) = (fields.JobsTotal - jobs, fields.AssignedTotal - assigned);
        Console.WriteLine($"composebench: {(double)jobs / BenchFrames:F0} bricks a frame, {(double)assigned / Math.Max(jobs, 1):F0} things near each");
        foreach (var (pass, list) in times) Console.WriteLine($"  {pass}: {list.Average():F3} ms the times it was drawn ({list.Count})");
    }

    /// <summary>Times the processor over following a large world's instances into the field, a frame at a time: all of them
    /// still, a dark blade turning, and a bulb that glows moving.</summary>
    public static void Follow(GraphicsDevice graphics, GameFiles files)
    {
        const int things = 21_000, bulbs = 40, frames = 400, warm = 100;
        const float voxel = Spacing / 8, bulbNits = 5000;
        using var stage = Scene(graphics, files, things, out var blade);
        var glow = stage.Resources.Add("bulb", new Material { Name = "bulb", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(bulbNits), Roughness = 1 });
        var bulb = stage.Mesh("bulb", Mesh3D.Box(new Vector3(0.1f), glow));
        var hung = default(Entity);
        for (var at = 0; at < bulbs; at++) hung = stage.Place(bulb, new Vector3(at - bulbs / 2, 3, 0));
        Settle(stage);
        var (renderer, fields) = (stage.Renderer, stage.Renderer.Gi!.Fields);
        foreach (var happening in (string[])["still", "a dark blade turns", "a bulb moves"])
        {
            var times = new List<double>();
            for (var frame = 0; frame < warm + frames; frame++)
            {
                if (happening == "a dark blade turns") blade.Get<Transform3D>().Value = blade.Get<Transform3D>().Value with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame * TurnPerFrame) };
                if (happening == "a bulb moves") hung.Get<Transform3D>().Value.Position.Y = 3 + frame % 2;
                renderer.Scene.Gather(stage.World, 1);
                var from = System.Diagnostics.Stopwatch.GetTimestamp();
                fields.Update(renderer.Scene, renderer.Pool, renderer.Materials, new Vector3(0, 2, 5), voxel);
                if (frame >= warm) times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine($"fieldbench, {happening}: fastest {times[0]:F3} ms, median {times[frames / 2]:F3} ms");
        }
    }

    /// <summary>A field's voxels: how far each is from the nearest surface, and whose that is.</summary>
    private static Vector2[] Read(Device device, Texture distances, Texture owners)
    {
        using var stream = typeof(FieldComposing).Assembly.GetManifestResourceStream("read-field.fxs")!;
        using var reader = new StreamReader(stream);
        var compiled = ShaderCompiler.Compile(reader.ReadToEnd(), new ShaderOptions { Targets = ShaderTargets.Hlsl50 | ShaderTargets.SpirvVulkan });
        if (!compiled.Ok) throw new InvalidOperationException(compiled.Log);
        var shader = device.CreateShader(new ShaderSources { HlslCompute = compiled[ShaderTarget.Hlsl50].Text(ShaderStage.Compute), SpirvCompute = compiled[ShaderTarget.SpirvVulkan].Words(ShaderStage.Compute), Label = "read-field" });
        var pipeline = device.CreateComputePipeline(shader, "read-field");
        device.Destroy(shader);
        const int side = 128, group = 4;
        var voxels = new Vector2[side * side * side];
        var buffer = device.CreateBuffer(BufferKind.Storage, (nuint)(voxels.Length * 8), usage: BufferUsage.Storage);
        var sampler = device.CreateSampler(new SamplerDesc());
        var list = new CommandList();
        list.Barrier(buffer, Access.Storage);
        list.SetPipeline(pipeline);
        list.SetTexture(0, distances, sampler);
        list.SetTexture(1, owners, sampler);
        list.SetStorageBuffer(0, buffer);
        list.Dispatch(side / group, side / group, side / group);
        list.Barrier(buffer, Access.Read);
        device.Submit(list);
        device.ReadBuffer(buffer, 0, voxels.AsSpan());
        device.Destroy(buffer);
        device.Destroy(sampler);
        device.Destroy(pipeline);
        return voxels;
    }
}
