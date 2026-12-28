// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Import;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XR.Testing;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

/// <summary>The GPU's time both eyes take through the simulated headset at the VR preset, at a Quest 2's and a Quest 3's
/// eye size, in the games' scenes: Sponza from its court and Bistro along its street, lit as the quality bench lights them,
/// with a thin fog round the whole scene and the head turning a little each frame. Each eye's median and both eyes'
/// together, one markdown line a scene and size, held to the time a frame has at 80 Hz. The left eye's time holds the
/// work done once a frame for both, such as the light from everywhere.</summary>
static class XrBench
{
    /// <summary>What both eyes may take together, in milliseconds.</summary>
    public const double Budget = 12.5;
    private const int SettleFrames = 60, TimedFrames = 60;
    private static readonly (string Name, uint Width, uint Height)[] Sizes = [("Quest 2", 1832, 1920), ("Quest 3", 2064, 2208)];
    private const float NearPlane = 0.05f, FarPlane = 1000, FogDensity = 0.02f;
    /// <summary>How far the head turns each frame, in radians: enough that every pixel moves.</summary>
    private const float TurnPerFrame = 0.002f;
    private const double Believed = 1000, NanosecondsPerMillisecond = 1e6;
    /// <summary>The marks put down before the left eye and after the right one, above those the renderer writes. Both eyes
    /// write the renderer's own marks, the right eye last, so a frame keeps where the right eye starts: the left eye is
    /// timed from the first mark to there, the right eye from there to the second. Profiling the passes would put its
    /// marks over these, so it stays off.</summary>
    private const uint BeforeEyes = Rhi.MaxTimestamps - 2, AfterEyes = Rhi.MaxTimestamps - 1;
    private const uint Needed = 1u << (int)BeforeEyes | 1u << (int)AfterEyes | 1u << (int)SceneRenderer3D.MarkStart;

    /// <param name="screen">Whether the light and the reflections the screen shows are on over the preset.</param>
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label, bool screen)
    {
        // The table is printed once every scene is timed, apart from what reading a scene says.
        var (rows, reads) = (new List<string>(), new List<string>());
        void TimeScenes(ImportedModel? sponza, ImportedModel? bistro, long started)
        {
            foreach (var scene in QualityBench.Scenes(sponza, bistro))
            {
                reads.Add($"{scene.Name} in {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
                foreach (var size in Sizes)
                {
                    var (left, right, both, timed) = Time(graphics, files, path, scene, size, screen);
                    var held = timed == 0 ? "no GPU timings" : both <= Budget ? $"within {Budget} ms" : "OVER";
                    rows.Add($"| {scene.Name} | {size.Name} | {size.Width}x{size.Height} | {label} | {left:F2} | {right:F2} | {both:F2} | {held} |");
                }
            }
        }
        // Each scene is read as it is timed and let go after, so that one is held at a time.
        var started = Stopwatch.GetTimestamp();
        using (var sponza = QualityBench.ReadSponza(label)) TimeScenes(sponza, null, started);
        started = Stopwatch.GetTimestamp();
        using (var bistro = QualityBench.ReadBistro(label)) TimeScenes(null, bistro, started);
        if (rows.Count == 0) return;
        Console.WriteLine($"| scene | size | WxH | GPU | left ms | right ms | both ms | within {Budget} ms or OVER |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|");
        foreach (var row in rows) Console.WriteLine(row);
        Console.WriteLine($"{label}: read {string.Join(", ", reads)}");
    }

    /// <summary>Both eyes of <paramref name="scene"/> drawn through a simulated headset of <paramref name="size"/>, settled,
    /// then timed: the medians of each eye's milliseconds and of both, and how many frames were timed.</summary>
    private static (double Left, double Right, double Both, int Timed) Time(GraphicsDevice graphics, GameFiles files, GeometryPath3D path,
        QualityBench.Scene scene, (string Name, uint Width, uint Height) size, bool screen)
    {
        // What the timing before made of its scene is let go first, as the quality bench does.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        using var stage = Lighting.Lit(graphics, files, path, out var environment, 1f / new XrSettings().RefreshRate);
        environment.Get<Environment3D>().Value = environment.Get<Environment3D>().Value with
        {
            AmbientIntensity = QualityBench.SkyNits, Tonemap = Tonemap3D.AgX, Glow = true, Temperature = 0.1f, Contrast = 1.05f,
        };
        stage.World.Spawn(new GlobalIllumination3D());
        var spawned = new Models.Spawned();
        Models.Spawn(stage, scene.Model, scene.File, spawned);
        stage.World.Spawn(Transform3D.At(0, 30, 0) with { Rotation = DarkAndBright.Facing(scene.SunWay) },
            new DirectionalLight3D { Illuminance = QualityBench.SunLux }, new Shadow3D());
        stage.World.Spawn(Transform3D.At((spawned.Low + spawned.High) / 2), new FogVolume3D { Size = spawned.High - spawned.Low, Density = FogDensity });
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(QualityBench.Ev100);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, NearPlane, FarPlane) with { Jitter = true };
        stage.Renderer.Use(QualityPreset3D.Vr with { ScreenLight = screen, ScreenReflections = screen });
        stage.Renderer.Antialiasing = Antialiasing3D.Temporal;
        // The play space's origin at the scene's place, the head in it as a rig would carry it.
        var (from, at) = scene.PlaceOf(spawned);
        var origin = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
        stage.Camera.Get<Transform3D>().Value = origin;
        GlobalIllumination.AwaitFields(stage);

        var device = graphics.Device;
        using var simulated = new SimulatedRuntime(SimulatedHeadset.Default with
        {
            RecommendedWidth = size.Width, RecommendedHeight = size.Height, MaxWidth = size.Width, MaxHeight = size.Height,
        }, new RhiSwapchainImages(device));
        using var headset = XrHeadset.TryOpen(graphics, simulated.Runtime, new XrSettings(), out var why, out _, sameCard: false) ??
                            throw new InvalidOperationException($"The simulated headset does not open: {why}");
        var marks = new CommandList();
        var frame = 0;
        // A frame as the plugin runs it, the eyes between two marks, then waited for: whether the eyes were drawn, and the
        // newest timings the GPU has finished.
        bool Frame(out Timings timings)
        {
            simulated.Head = new Posef { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, TurnPerFrame * frame++) };
            headset.BeginFrame();
            var head = headset.Head;
            stage.Camera.Get<Transform3D>().Value = Transform3D.Compose(origin, Transform3D.At(head.Position) with { Rotation = head.Orientation });
            stage.Step();
            marks.Clear();
            marks.Timestamp(BeforeEyes);
            device.Submit(marks);
            var (near, far) = (0f, 0f);
            var drawn = headset.IsDrawing &&
                        stage.Renderer.RenderEyes(graphics, headset.Eye(XrHeadset.Left), headset.Eye(XrHeadset.Right), out near, out far);
            headset.EndFrame(drawn, near, far);
            marks.Clear();
            marks.Timestamp(AfterEyes);
            device.Wait(device.SubmitTo(Queue.Graphics, marks));
            if (!device.TryGetTimings(out timings)) timings = default;
            return drawn;
        }
        for (var settling = 0; settling < SettleFrames; settling++) Frame(out _);

        // The timings read after a frame are the last frame's, so the first is the settling's and one frame more is drawn.
        var (left, right, both) = (new List<double>(TimedFrames), new List<double>(TimedFrames), new List<double>(TimedFrames));
        for (var timed = 0; timed <= TimedFrames; timed++)
        {
            if (!Frame(out var timings)) throw new InvalidOperationException($"The simulated headset drew no eyes in timed frame {timed}.");
            if (timed == 0 || (timings.Kept & Needed) != Needed) continue;
            var (before, start, after) = (timings.Marks[(int)BeforeEyes], timings.Marks[(int)SceneRenderer3D.MarkStart], timings.Marks[(int)AfterEyes]);
            if (start < before || after < start) continue;
            var (leftEye, rightEye) = ((start - before) / NanosecondsPerMillisecond, (after - start) / NanosecondsPerMillisecond);
            if (leftEye + rightEye > Believed) continue;
            left.Add(leftEye);
            right.Add(rightEye);
            both.Add(leftEye + rightEye);
        }
        return (Median(left), Median(right), Median(both), both.Count);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values.Count == 0 ? 0 : values[values.Count / 2];
    }
}
