// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>The GPU's time over 100 000 particles at 1080p, against the share of the frame's budget the see-through
/// surfaces and the particles have: sparks thrown up and falling, added and unsorted; and smoke rising, mixed by alpha,
/// so sorted and lit, under a sun casting its shadow on a floor. The particles' compute pass (moved, lit, sorted and
/// made into quads) and their drawing in the transparent pass, each the median over frames.</summary>
static class ParticlesBench
{
    /// <summary>The share of the budget, in milliseconds, the see-through surfaces and the particles have.</summary>
    public const double Share = 0.4;
    private const uint Particles = 100_000;
    private const int WarmFrames = 32, Frames = 64;
    private const float FrameSeconds = 1 / 60f, SunLux = 20_000, Ambient = 3000, Exposure = 12;
    private const string ComputePass = "particles", DrawPass = "transparent";

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        foreach (var smoke in (ReadOnlySpan<bool>)[false, true])
        {
            var (compute, drawn) = Time(graphics, files, path, smoke);
            Console.WriteLine($"{label}, {Particles:N0} particles as {(smoke ? "lit, sorted smoke" : "added sparks")}: moved{(smoke ? ", lit, sorted" : "")} " +
                              $"and made into quads {compute:F3} ms, drawn {drawn:F3} ms, together {compute + drawn:F3} ms (share {Share} ms)");
        }
    }

    private static (double Compute, double Drawn) Time(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool smoke)
    {
        using var stage = new Stage(graphics, files, path, FrameSeconds);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D { AmbientIntensity = Ambient });
        stage.Camera.Add(Exposure3D.At(Exposure));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 6);
        var floor = stage.Mesh("floor", Mesh3D.Plane(20, stage.Colour("floor", new Vector4(0.5f, 0.5f, 0.5f, 1))));
        stage.Place(floor, new Vector3(0, -1, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2));
        var toward = Vector3.Normalize(new Vector3(0.6f, 0.7f, 0.5f));
        stage.World.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = SunLux });
        var settings = smoke
            ? new Particles3D
            {
                Amount = Particles, Lifetime = 4, Preprocess = 4, EmissionShape = EmissionShape3D.Box, EmissionExtents = new Vector3(2, 0.2f, 1),
                SpeedMin = 0.2f, SpeedMax = 0.6f, Gravity = new Vector3(0, 0.3f, 0), Size = 0.15f, Color = new Color(0.7f, 0.7f, 0.7f, 0.3f),
                Blend = SpriteBlend.Alpha, Seed = 3,
            }
            : new Particles3D
            {
                Amount = Particles, Lifetime = 2, Preprocess = 2, EmissionShape = EmissionShape3D.Sphere, EmissionRadius = 0.3f, SpeedMin = 2,
                SpeedMax = 5, Spread = 0.6f, Size = 0.03f, Color = new Color(1, 0.6f, 0.2f, 1), Blend = SpriteBlend.Additive, Unshaded = true, Seed = 5,
            };
        stage.World.Spawn(Transform3D.At(0, -0.8f, 0), settings);
        for (var frame = 0; frame < WarmFrames; frame++) stage.Draw();
        stage.Renderer.ProfilePasses = true;
        var (computed, drawn) = (new List<double>(), new List<double>());
        for (var frame = 0; frame < Frames; frame++)
        {
            stage.Draw();
            stage.Renderer.ReadStats();
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
            {
                if (pass == ComputePass) computed.Add(milliseconds);
                if (pass == DrawPass) drawn.Add(milliseconds);
            }
        }
        if (Environment.GetEnvironmentVariable("FLUXION_BENCH_PASSES") == "1")
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings()) Console.WriteLine($"    {path} {(smoke ? "smoke" : "sparks")} {pass}: {milliseconds:F3} ms");
        stage.Renderer.ProfilePasses = false;
        return (Median(computed), Median(drawn));
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }
}
