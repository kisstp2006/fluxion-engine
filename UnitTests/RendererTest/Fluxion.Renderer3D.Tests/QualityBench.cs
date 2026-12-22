// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Import;
using Fluxion.Renderer3D;

/// <summary>The GPU's time a whole frame takes at 1080p under each quality preset, in the games' scenes: Crytek Sponza
/// from its court and Lumberyard Bistro along its street, under a high sun, with the light from everywhere, glow and
/// grading on and the camera turning a little each frame, so that nothing is still. The medians of the frames, the
/// longest passes, and the frames themselves saved. High is held to 8.3 ms on the high-performance GPU and Low to 60
/// frames a second on the low-power one; depth of field and motion blur, which a game turns on for a moment, and FSR
/// are timed apart under High.</summary>
static class QualityBench
{
    /// <summary>The budgets, in milliseconds: High's on a GTX 1660 Ti, Low's on a Vega 10.</summary>
    public const double HighBudget = 8.3, LowBudget = 1000.0 / 60;
    private const int SettleFrames = 240, Frames = 96, ListedPasses = 24, FramesOnTheWay = 6;
    internal const float SunLux = 100_000, SkyNits = 8000, Ev100 = 12;
    /// <summary>How far the camera turns each frame, in radians, and back again: enough that every pixel moves.</summary>
    private const float TurnPerFrame = 0.002f;
    private const int TurnFrames = 30;
    private const double Believed = 1000;

    /// <summary>What a timing leaves out of the scene, to see what it costs.</summary>
    [Flags]
    private enum Without { Nothing = 0, Gi = 1, Glow = 2, SunShadow = 4 }

    internal sealed record Scene(string Name, ImportedModel Model, string File, Vector3 SunWay, Func<Models.Spawned, (Vector3 From, Vector3 At)> PlaceOf);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, string label, bool lowPower, bool tuning = false)
    {
        var target = lowPower ? Quality3D.Low : Quality3D.High;
        var budget = lowPower ? LowBudget : HighBudget;
        if (tuning)
        {
            // Every change is tried in each scene round after round, so both are held at once.
            using var sponza = ReadSponza(label);
            using var bistro = ReadBistro(label);
            Tune(graphics, files, path, [.. Scenes(sponza, bistro)], label, target, budget);
            return;
        }
        // Each scene is read as it is timed and let go after, so that one is held at a time.
        using (var sponza = ReadSponza(label))
            foreach (var scene in Scenes(sponza, null)) TimeScene(graphics, files, path, folder, label, scene, lowPower, target, budget);
        using (var bistro = ReadBistro(label))
            foreach (var scene in Scenes(null, bistro)) TimeScene(graphics, files, path, folder, label, scene, lowPower, target, budget);
    }

    internal static ImportedModel? ReadSponza(string label)
    {
        var sponza = GiScenarios.ReadSponza(out var file);
        if (sponza is null) Console.WriteLine($"{label}: no Sponza at {file}");
        return sponza;
    }

    internal static ImportedModel? ReadBistro(string label)
    {
        var folder = Environment.GetEnvironmentVariable("FLUXION_BISTRO") is { Length: > 0 } given ? given : GiScenarios.BistroFolder;
        var bistro = Bistro.ReadIfThere(folder);
        if (bistro is null) Console.WriteLine($"{label}: no Bistro in {folder}");
        return bistro;
    }

    /// <summary>The scenes of the models there are: Sponza from its court, Bistro along its street.</summary>
    internal static IEnumerable<Scene> Scenes(ImportedModel? sponza, ImportedModel? bistro)
    {
        if (sponza is not null)
            yield return new Scene("Sponza", sponza, "sponza", new Vector3(0.25f, -1, 0.15f), _ => (new Vector3(-9, 1.7f, 0), new Vector3(9, 3, 0)));
        if (bistro is not null) yield return new Scene("Bistro", bistro, "bistro", new Vector3(0.3f, -1, 0.5f), StreetOf);
    }

    /// <summary>Every preset timed in one scene; under High, with depth of field and motion blur, and through FSR.</summary>
    private static void TimeScene(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, string label, Scene scene, bool lowPower,
                                  Quality3D target, double budget)
    {
        // FLUXION_BENCH_PRESETS names the presets to time, all of them where it is not given.
        var only = Environment.GetEnvironmentVariable("FLUXION_BENCH_PRESETS")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var quality in Enum.GetValues<Quality3D>())
        {
            if (only is not null && !only.Contains(quality.ToString(), StringComparer.OrdinalIgnoreCase)) continue;
            var (frame, passes, left) = Time(graphics, files, path, scene, QualityPreset3D.Of(quality), extras: false, Path.Combine(folder, "quality", $"{scene.File}-{quality}-{graphics.Device.Backend}-{path}.png".ToLowerInvariant()));
            var held = quality != target ? "" : frame <= budget ? $", within its {budget:0.#} ms" : $", OVER its {budget:0.#} ms";
            Console.WriteLine($"{label}, {scene.Name}, {quality}: {frame:F3} ms a frame{held} (frames left out, the clock jumping: {left})");
            foreach (var (pass, milliseconds) in passes.OrderByDescending(pair => pair.Value).Take(ListedPasses))
                Console.WriteLine($"    {pass}: {milliseconds:F3} ms");
        }
        if (lowPower || only is not null) return;
        var (withExtras, extraPasses, _) = Time(graphics, files, path, scene, QualityPreset3D.Of(Quality3D.High), extras: true, null);
        Console.WriteLine($"{label}, {scene.Name}, High with depth of field and motion blur: {withExtras:F3} ms a frame");
        foreach (var (pass, milliseconds) in extraPasses.Where(pair => pair.Key.Contains("depth of field") || pair.Key.Contains("motion blur")))
            Console.WriteLine($"    {pass}: {milliseconds:F3} ms");
        var (throughFsr, fsrPasses, _) = Time(graphics, files, path, scene, QualityPreset3D.Of(Quality3D.High), extras: false,
            Path.Combine(folder, "quality", $"{scene.File}-high-fsr-{graphics.Device.Backend}-{path}.png".ToLowerInvariant()), antialiasing: Antialiasing3D.Fsr);
        Console.WriteLine($"{label}, {scene.Name}, High gathered by FSR beside the temporal antialiasing: {throughFsr:F3} ms a frame");
        foreach (var (pass, milliseconds) in fsrPasses.Where(pair => pair.Key.Contains("FSR")))
            Console.WriteLine($"    {pass}: {milliseconds:F3} ms");
    }

    /// <summary>Along the longer side of where most of Bistro's instances are, at a person's eye, looking down the
    /// street, as the GI scenarios see it.</summary>
    private static (Vector3 From, Vector3 At) StreetOf(Models.Spawned spawned)
    {
        const float EyeHeight = 1.7f;
        var (low, high) = Bistro.Middling(spawned.Middles);
        var middle = (low + high) / 2;
        var (start, end) = high.X - low.X >= high.Z - low.Z
            ? (new Vector3(low.X, low.Y + EyeHeight, middle.Z), new Vector3(high.X, low.Y + EyeHeight, middle.Z))
            : (new Vector3(middle.X, low.Y + EyeHeight, low.Z), new Vector3(middle.X, low.Y + EyeHeight, high.Z));
        return (Vector3.Lerp(start, end, 0.8f), end);
    }

    /// <summary>The target preset and each of a few changes to it, frame times alone, taken in turn over a few rounds so
    /// that a GPU whose clock wanders over minutes moves every one of them alike; each one's median over the rounds.</summary>
    private static void Tune(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, List<Scene> scenes, string label, Quality3D quality, double budget)
    {
        const int Rounds = 3;
        var preset = QualityPreset3D.Of(quality);
        // Low's: its contact shadows, its shadows' softness and its glow; High's: its GI, shadows and drawn size.
        (string Name, QualityPreset3D Preset, Without Without)[] tries = quality == Quality3D.Low
            ?
            [
                ("as it is", preset, Without.Nothing),
                ("with contact shadows", preset with { ContactShadows = true }, Without.Nothing),
                ("hard shadows", preset with { ShadowFilter = ShadowFilter3D.Hard }, Without.Nothing),
                ("without glow", preset, Without.Glow),
            ]
            :
            [
                ("as it is", preset, Without.Nothing),
                ("probes over 4 frames", preset with { ProbeSpread = 4 }, Without.Nothing),
                ("no screen light", preset with { ScreenLight = false }, Without.Nothing),
                ("no screen reflections", preset with { ScreenReflections = false }, Without.Nothing),
                ("8 shadowed lights", preset with { MostShadowedLights = 8 }, Without.Nothing),
                ("drawn whole", preset with { RenderScale = 1 }, Without.Nothing),
                ("drawn at 0.9", preset with { RenderScale = 0.9f }, Without.Nothing),
            ];
        var times = new List<double>[scenes.Count, tries.Length];
        for (var round = 0; round < Rounds; round++)
            for (var at = 0; at < scenes.Count; at++)
                for (var tried = 0; tried < tries.Length; tried++)
                {
                    var (name, changed, without) = tries[tried];
                    var (frame, _, left) = Time(graphics, files, path, scenes[at], changed, extras: false, null, profiled: false, without);
                    (times[at, tried] ??= []).Add(frame);
                    Console.WriteLine($"{label}, round {round + 1}, {scenes[at].Name}, {quality} {name}: {frame:F3} ms a frame (left out: {left})");
                }
        for (var at = 0; at < scenes.Count; at++)
            for (var tried = 0; tried < tries.Length; tried++)
            {
                var median = Median(times[at, tried]);
                Console.WriteLine($"{label}, {scenes[at].Name}, {quality} {tries[tried].Name}: {median:F3} ms a frame over {Rounds} rounds{(median <= budget ? "" : ", over")}");
            }
    }

    private static (double Frame, Dictionary<string, double> Passes, int LeftOut) Time(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Scene scene,
        QualityPreset3D preset, bool extras, string? saved, bool profiled = true, Without without = Without.Nothing,
        Antialiasing3D antialiasing = Antialiasing3D.Temporal)
    {
        const float NearPlane = 0.05f, FarPlane = 1000, FrameSeconds = 1f / 60;
        // What the timing before made of its scene is let go first, and the GC gives back the memory it held, which
        // the meshes' distance fields made on the CPU swelled to gigabytes: so that two scenes are never held at once.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        using var stage = Lighting.Lit(graphics, files, path, out var environment, FrameSeconds);
        environment.Get<Environment3D>().Value = environment.Get<Environment3D>().Value with
        {
            AmbientIntensity = SkyNits, Tonemap = Tonemap3D.AgX, Glow = !without.HasFlag(Without.Glow), Temperature = 0.1f, Contrast = 1.05f,
        };
        if (!without.HasFlag(Without.Gi)) stage.World.Spawn(new GlobalIllumination3D());
        var spawned = new Models.Spawned();
        Models.Spawn(stage, scene.Model, scene.File, spawned);
        var (sunPlace, sun) = (Transform3D.At(0, 30, 0) with { Rotation = DarkAndBright.Facing(scene.SunWay) }, new DirectionalLight3D { Illuminance = SunLux });
        if (without.HasFlag(Without.SunShadow)) stage.World.Spawn(sunPlace, sun);
        else stage.World.Spawn(sunPlace, sun, new Shadow3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, NearPlane, FarPlane) with { Jitter = true };
        if (extras)
        {
            stage.Camera.Add(new DepthOfField3D { FocusDistance = 8 });
            stage.Camera.Add(new MotionBlur3D());
        }
        stage.Renderer.Use(preset);
        stage.Renderer.Antialiasing = antialiasing;
        var (from, at) = scene.PlaceOf(spawned);
        var facing = DarkAndBright.Facing(at - from);
        void Turned(int frame)
        {
            var angle = TurnPerFrame * (frame % (2 * TurnFrames) < TurnFrames ? frame % TurnFrames : TurnFrames - frame % TurnFrames);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle) * facing };
        }
        Turned(0);
        stage.Draw();
        if (!without.HasFlag(Without.Gi)) GlobalIllumination.AwaitFields(stage);
        for (var frame = 0; frame < SettleFrames; frame++)
        {
            Turned(frame);
            stage.Draw();
        }
        // The whole frame timed alone, then its passes in frames of their own: a mark between every two passes keeps
        // the GPU from running one into the next, and the frame from being timed as it is.
        var (frames, leftOut) = (new List<double>(Frames), 0);
        for (var frame = 0; frame < Frames; frame++)
        {
            Turned(SettleFrames + frame);
            stage.Draw();
            var whole = stage.Renderer.ReadStats().FrameMilliseconds;
            if (frame == 0) continue;
            if (whole <= 0 || whole > Believed) leftOut++;
            else frames.Add(whole);
        }
        var timings = new Dictionary<string, List<double>>();
        if (profiled)
        {
            // A frame has marks for so many passes: the later ones are timed in the frames after.
            stage.Renderer.ProfilePasses = true;
            int most;
            do
            {
                most = 0;
                for (var frame = 0; frame < Frames; frame++)
                {
                    Turned(SettleFrames + Frames + frame);
                    stage.Draw();
                    stage.Renderer.ReadStats();
                    if (frame < FramesOnTheWay) continue;
                    var passes = stage.Renderer.ReadPassTimings();
                    most = Math.Max(most, passes.Count);
                    if (passes.Any(pass => pass.Milliseconds < 0 || pass.Milliseconds > Believed)) continue;
                    foreach (var (pass, milliseconds) in passes)
                    {
                        if (!timings.TryGetValue(pass, out var list)) timings[pass] = list = [];
                        list.Add(milliseconds);
                    }
                }
                stage.Renderer.ProfiledPast += most;
            }
            while (most == stage.Renderer.MostProfiledPasses);
            (stage.Renderer.ProfilePasses, stage.Renderer.ProfiledPast) = (false, 0);
        }
        if (saved is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
            stage.Draw();
            graphics.SaveCapture(saved);
        }
        return (Median(frames), timings.ToDictionary(pair => pair.Key, pair => Median(pair.Value)), leftOut);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values.Count == 0 ? 0 : values[values.Count / 2];
    }
}
