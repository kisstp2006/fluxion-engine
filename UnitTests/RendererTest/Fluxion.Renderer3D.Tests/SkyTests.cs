// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The sky: the atmosphere's lookups against the CPU's own integral of the same air, the sun and moon's light
/// as the air leaves it, and the sky drawn against Blender Cycles' Sky Texture.</summary>
static class SkyTests
{
    /// <summary>The light above the air of the sun, in lux, and of a full moon.</summary>
    public const float SunLux = 128_000, MoonLux = 0.3f;
    private const int Tolerated = 16;
    /// <summary>The frames the sky bench lets the GPU's clock settle over, and the ones it times.</summary>
    private const int TurnFrames = 30;
    /// <summary>A turn of about a pixel and a half a frame, as radians of yaw a frame.</summary>
    private const float TurnPerFrame = 0.016f;
    private const int WarmFrames = 120, MeasuredFrames = 60, BenchRuns = 3;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        Lookups(graphics, files, path, check);
        Environment(graphics, files, path, check);
        StandingStill(graphics, files, path, check);
        Pictures(graphics, files, path, folder, check);
        Night(graphics, files, path, folder, check);
        Clouds(graphics, files, path, folder, check);
        Probes(graphics, files, path, folder, check);
        Things(graphics, files, path, folder, check);
        SkyCycles.Run(graphics, files, path, folder, check, report: true);
    }

    /// <summary>A ground, a mirror ball, a rough one and a white one, under the sky, from the side.</summary>
    private static void Furnish(Stage stage)
    {
        Handle<Material> Surface(string name, Vector3 colour, float roughness, float metallic) =>
            stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic });
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(400, Surface("ground", new Vector3(0.25f, 0.24f, 0.22f), 0.85f, 0))), Vector3.Zero);
        stage.Place(stage.Mesh("mirror", Mesh3D.Sphere(0.5f, 48, 24, Surface("mirror", new Vector3(0.95f), 0.05f, 1))), new Vector3(-1.2f, 0.5f, -4));
        stage.Place(stage.Mesh("rough", Mesh3D.Sphere(0.5f, 48, 24, Surface("rough", new Vector3(0.9f, 0.35f, 0.1f), 0.6f, 1))), new Vector3(0, 0.5f, -4));
        stage.Place(stage.Mesh("white", Mesh3D.Sphere(0.5f, 48, 24, Surface("white", new Vector3(0.8f), 0.9f, 0))), new Vector3(1.2f, 0.5f, -4));
        stage.Place(stage.Mesh("far", Mesh3D.Box(new Vector3(30, 60, 30), Surface("far", new Vector3(0.5f, 0.5f, 0.55f), 0.9f, 0))), new Vector3(0, 30, -9000));
    }

    private static void Things(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        foreach (var (name, elevation) in (ReadOnlySpan<(string, float)>)[("things-noon", 60), ("things-golden", 6)])
        {
            using var stage = Sky(graphics, files, path, elevation);
            Furnish(stage);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.4f, 2) with { Rotation = Quaternion.CreateFromYawPitchRoll(0, -0.12f, 0) };
            var picture = stage.Draw(8);
            graphics.SaveCapture(Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-{name}.png"));
            var brightest = 0;
            for (var at = 0; at < picture.Length; at += 4) brightest = Math.Max(brightest, picture[at + 1]);
            check(Limit.Above(brightest, 40), $"{path} on {graphics.Device.Backend}: the {name} scene is lit ({brightest} of 255 at its brightest)");
        }
    }

    /// <summary>The sky drawn, looking toward the sun and away from it, at noon, at golden hour and at night.</summary>
    private static void Pictures(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        Directory.CreateDirectory(Path.Combine(folder, "sky"));
        foreach (var (name, elevation, turn, tilt) in (ReadOnlySpan<(string, float, float, float)>)[("noon", 60, 0, 25), ("golden", 5, 0, 5), ("golden-away", 5, MathF.PI, 20), ("sunset-low", 1, 0, 0)])
        {
            using var stage = Sky(graphics, files, path, elevation);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = Quaternion.CreateFromYawPitchRoll(turn, tilt * MathF.PI / 180, 0) };
            var picture = stage.Draw(6);
            graphics.SaveCapture(Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-{name}.png"));
            var brightest = 0;
            for (var at = 0; at < picture.Length; at += 4) brightest = Math.Max(brightest, Math.Max(picture[at], Math.Max(picture[at + 1], picture[at + 2])));
            check(Limit.Above(brightest, 20), $"{path} on {graphics.Device.Backend}: the {name} sky is lit ({brightest} of 255 at its brightest)");
        }
    }

    /// <summary>The night sky without a moon: the stars, as many as the real ones to a magnitude, as points far brighter than the glow
    /// between them; the Milky Way along its band; and the air's glow brighter toward the horizon than overhead.</summary>
    private static void Night(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{path} on {graphics.Device.Backend}";
        var overhead = Vector3.Normalize(new Vector3(-0.2f, 0.9f, -0.5f));
        var bare = Sky3D.Clear with { StarBrightness = 0, MilkyWay = 0 };
        float[] Picture(Sky3D sky, Vector3 forward, string name, Vector3 at = default)
        {
            using var stage = new Stage(graphics, files, path);
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn(sky);
            stage.Camera.Add(Exposure3D.At(-5));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(at.X, at.Y + 2, at.Z) with { Rotation = DarkAndBrightFacing(forward) };
            stage.Renderer.Output = Output3D.ScRgb;
            var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "night");
            try
            {
                var linear = stage.DrawInto(target, 6, 1);
                SkyCycles.Save(linear, graphics.Width, graphics.Height, 0.01f, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-{name}.png"));
                return linear;
            }
            finally
            {
                graphics.Device.Destroy(target);
            }
        }

        float Median(float[] picture)
        {
            var values = new float[picture.Length / 4];
            for (var at = 0; at < values.Length; at++) values[at] = picture[at * 4] + picture[at * 4 + 1] + picture[at * 4 + 2];
            Array.Sort(values);
            return values[values.Length / 2] / 3;
        }

        float CentreMean(float[] picture)
        {
            var (sum, count) = (0f, 0);
            for (var y = (int)graphics.Height * 2 / 5; y < (int)graphics.Height * 3 / 5; y++)
                for (var x = (int)graphics.Width * 2 / 5; x < (int)graphics.Width * 3 / 5; x++, count++) sum += picture[(y * (int)graphics.Width + x) * 4 + 1];
            return sum / count;
        }

        int PointsBrighterThan(float[] picture, float level)
        {
            var count = 0;
            for (var at = 0; at < picture.Length; at += 4) count += picture[at + 1] > level ? 1 : 0;
            return count;
        }

        var glow = Picture(bare, overhead, "night-glow");
        var stars = Picture(Sky3D.Clear with { MilkyWay = 0 }, overhead, "night-stars");
        var baseline = Median(glow);
        check(baseline > 0, $"{what}: the night air glows ({baseline:0.#####} exposed)");
        var brightestGlow = 0f;
        for (var at = 1; at < glow.Length; at += 4) brightestGlow = MathF.Max(brightestGlow, glow[at]);
        var (without, with) = (PointsBrighterThan(glow, brightestGlow * 1.5f), PointsBrighterThan(stars, brightestGlow * 1.5f));
        check(without == 0 && Limit.Above(with, 12), $"{what}: stars are points far brighter than the glow, {with} of them against {without} with none");

        // Far from the world's middle a pixel's way has as many digits as near it: every star is where it was.
        var fromFar = Picture(Sky3D.Clear with { MilkyWay = 0 }, overhead, "night-stars-far", new Vector3(90_000, 0, -70_000));
        var (strayed, starlight) = (0.0, 0.0);
        for (var value = 0; value < stars.Length; value++)
        {
            var (light, lightFromFar) = (MathF.Max(stars[value] - brightestGlow, 0), MathF.Max(fromFar[value] - brightestGlow, 0));
            strayed += MathF.Abs(lightFromFar - light);
            starlight += light;
        }
        check(Limit.Below((float)(strayed / starlight), 0.05f), $"{what}: the stars stand where they did, 114 km from the world's middle ({strayed / starlight * 100:0.0}% of their light strays)");

        // Along the galaxy's plane the band is brighter than the glow alone.
        var pole = Vector3.Normalize(new Vector3(0.3f, 0.88f, 0.36f));
        var along = Vector3.Normalize(Vector3.Cross(pole, Vector3.UnitY));
        var inPlane = Vector3.Normalize(along * 0.8f + Vector3.Cross(along, pole) * (Vector3.Cross(along, pole).Y > 0 ? 0.6f : -0.6f));
        var band = Picture(Sky3D.Clear with { StarBrightness = 0 }, inPlane, "night-milky-way");
        var bandless = Picture(bare, inPlane, "night-no-milky-way");
        check(Limit.Above(CentreMean(band), CentreMean(bandless) * 1.2f), $"{what}: the Milky Way brightens its band ({CentreMean(band) / CentreMean(bandless):0.00} of the glow alone)");

        // The stars of a camera that turned to look where it looks are as many as those of one that held still: temporal
        // antialiasing carries the sky along with the turn.
        float[] Turned(bool turning)
        {
            using var stage = new Stage(graphics, files, path);
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn(Sky3D.Clear with { MilkyWay = 0 });
            stage.Camera.Add(Exposure3D.At(-5));
            stage.Camera.Get<Camera3D>().Value = stage.Lens with { Jitter = true };
            stage.Renderer.Output = Output3D.ScRgb;
            var texture = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "night");
            try
            {
                float[] last = [];
                for (var frame = 0; frame < TurnFrames; frame++)
                {
                    var yaw = turning ? TurnPerFrame * (frame - TurnFrames + 1) : 0;
                    stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = DarkAndBrightFacing(Vector3.Transform(overhead, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw))) };
                    last = stage.DrawInto(texture, 1, 1);
                }
                return last;
            }
            finally
            {
                graphics.Device.Destroy(texture);
            }
        }

        // The light the stars give over the glow: a smeared trail spreads it thin, and a lost star has none.
        float StarLight(float[] picture)
        {
            var sum = 0f;
            for (var at = 1; at < picture.Length; at += 4) sum += MathF.Max(picture[at] - brightestGlow * 1.5f, 0);
            return sum;
        }
        var held = StarLight(Turned(false));
        var turned = StarLight(Turned(true));
        check(Limit.Above(turned, held * 0.7f) && Limit.Below(turned, held * 1.5f), $"{what}: the stars hold while the camera turns ({turned / held * 100:0}% of the light a still camera sees)");

        // The glow is seen through more of itself toward the horizon.
        var low = Picture(bare, Vector3.Normalize(new Vector3(0, 0.05f, -1)), "night-glow-horizon");
        check(Limit.Above(Median(low), baseline * 1.5f), $"{what}: the air's glow is brighter toward the horizon ({Median(low) / baseline:0.0} times overhead's)");
    }

    /// <summary>What the sky costs the GPU at 1080p: the median run by total time spent in the sky passes, for a clear sky and for the clouds
    /// at each quality, with a ground in view so that the picture is lit as a game's is.</summary>
    public static void Bench(GameFiles files, Backend backend, Adapter adapter, string? only)
    {
        using var graphics = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: adapter);
        var (medium, high) = (Sky3D.Clear with { CloudCoverage = 0.5f, CloudQuality = CloudQuality3D.Medium }, Sky3D.Clear with { CloudCoverage = 0.5f, CloudQuality = CloudQuality3D.High });
        foreach (var (name, sky, fog) in (ReadOnlySpan<(string, Sky3D, bool)>)[
            ("clear sky", Sky3D.Clear, false),
            ("low clouds", Sky3D.Clear with { CloudCoverage = 0.5f, CloudQuality = CloudQuality3D.Low }, false),
            ("medium clouds", medium, false),
            ("high clouds", high, false),
            ("overcast, high", Sky3D.Clear with { CloudCoverage = 1, CloudDensity = 3, CloudQuality = CloudQuality3D.High }, false),
            ("clear sky, fog", Sky3D.Clear, true),
            ("medium clouds, fog", medium, true),
            ("high clouds, fog", high, true)])
        {
            if (only is not null && name != only) continue;
            var runs = new List<(double Total, string Line)>();
            for (var run = 0; run < BenchRuns; run++)
            {
                using var stage = Sky(graphics, files, GeometryPath3D.Compute, 35, sky);
                Furnish(stage);
                if (fog) Fogged(stage);
                stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.4f, 2) with { Rotation = DarkAndBrightFacing(Vector3.Normalize(new Vector3(0, 0.25f, -1))) };
                stage.Renderer.ProfilePasses = true;
                var times = new Dictionary<string, List<double>>();
                var whole = new List<double>();
                var (named, steady) = ("", 0);
                for (var frame = 0; frame < WarmFrames + MeasuredFrames; frame++)
                {
                    graphics.DrawOnly(stage.Renderer);
                    var stats = stage.Renderer.ReadStats();
                    var timings = stage.Renderer.ReadPassTimings();
                    // The marks read are an earlier frame's, named by this one's passes: right only where both ran
                    // the same passes, as on the frames between the sky's environment updates.
                    var names = string.Join("|", timings.Select(timing => timing.Pass));
                    var same = names == named;
                    named = names;
                    if (frame < WarmFrames) continue;
                    whole.Add(stats.FrameMilliseconds);
                    if (!same) continue;
                    steady++;
                    foreach (var (pass, milliseconds) in timings)
                    {
                        // A pass whose neighbours were skipped can read a mark from before it: not a time.
                        if (milliseconds < 0 || milliseconds > 100) continue;
                        if (!times.TryGetValue(pass, out var list)) times[pass] = list = [];
                        list.Add(milliseconds);
                    }
                }
                // A pass that is off on some frames counts as nothing on them: the mean over the frames timed.
                double Mean(List<double> values) => values.Sum() / Math.Max(steady, 1);
                var skyPasses = times.Where(pass => pass.Key.StartsWith("sky") || pass.Key.StartsWith("aerial") || pass.Key.StartsWith("cloud")
                                                    || pass.Key.StartsWith("fog")).ToList();
                var total = skyPasses.Sum(pass => Mean(pass.Value));
                if (total <= 0 || !double.IsFinite(total)) throw new InvalidOperationException("No valid GPU timings for the sky");
                runs.Add((total, $"{backend}, {name}, sky passes {total:F3} ms, whole frame {whole.Average():F3} ms " +
                    string.Join(", ", skyPasses.Select(pass => $"{pass.Key} {Mean(pass.Value):F3}"))));
                stage.Renderer.ProfilePasses = false;
                if (run == 0 && System.Environment.GetEnvironmentVariable("FLUXION_SKY_BENCH_PICTURES") is { Length: > 0 } pictures)
                {
                    Directory.CreateDirectory(pictures);
                    graphics.SaveCapture(Path.Combine(pictures, $"{backend}-{name}.png"));
                }
            }
            Console.WriteLine(runs.OrderBy(run => run.Total).ElementAt(BenchRuns / 2).Line);
        }
    }

    /// <summary>The bench's fog: thicker low down, four clumped volumes, the sun's dust through its shadows, and eight lamps'
    /// dust, two of them shadowed.</summary>
    private static void Fogged(Stage stage)
    {
        stage.World.Spawn(new Environment3D { Fog = true, FogDensity = 0.01f, FogHeight = 2, FogHeightDensity = 0.05f });
        var suns = new List<Fluxion.Ecs.EntityId>();
        foreach (var chunk in stage.World.Entities.Query<DirectionalLight3D>()) suns.AddRange(chunk.Entities.ToArray());
        foreach (var id in suns)
        {
            var sun = stage.World.EntityOf(id);
            sun.Get<DirectionalLight3D>().Value.Volumetric = 0.5f;
            sun.Add(new Shadow3D());
        }
        for (var at = 0; at < 4; at++)
            stage.World.Spawn(Transform3D.At(at * 6 - 9, 1.5f, -12), new FogVolume3D { Size = new Vector3(5, 3, 5), Density = 0.3f, NoiseStrength = 0.6f, Wind = new Vector3(0.5f, 0, 0) });
        for (var at = 0; at < 8; at++)
        {
            var lamp = stage.World.Spawn(Transform3D.At(at % 2 == 0 ? -4 : 4, 4, -3 - at * 3),
                new PointLight3D { Intensity = 4000, Color = new Color(1, 0.8f, 0.6f), Range = 15, Radius = 0.1f, Volumetric = 1 });
            if (at < 2) lamp.Add(new Shadow3D());
        }
    }

    /// <summary>The clouds: they cover part of the sky, hold still from frame to frame once the history gathers, are lit more
    /// toward the sun than away from it, and take the light the sky gives the ground down with them when they cover it.</summary>
    private static void Clouds(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{path} on {graphics.Device.Backend}";
        var forward = Vector3.Normalize(new Vector3(0, 0.55f, -1));
        var still = Sky3D.Clear with { CloudCoverage = 0.5f, CloudWindSpeed = 0 };

        float[] Picture(Sky3D sky, float elevation, Vector3 facing, string name, int frames = 24, float strength = 0.6f)
        {
            using var stage = Sky(graphics, files, path, elevation, sky);
            stage.Renderer.Output = Output3D.ScRgb;
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = DarkAndBrightFacing(facing) };
            var texture = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "clouds");
            try
            {
                var result = stage.DrawInto(texture, frames, 1);
                SkyCycles.Save(result, graphics.Width, graphics.Height, strength, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-{name}.png"));
                return result;
            }
            finally
            {
                graphics.Device.Destroy(texture);
            }
        }

        float Luminance(float[] picture, int pixel) => picture[pixel * 4] * 0.2126f + picture[pixel * 4 + 1] * 0.7152f + picture[pixel * 4 + 2] * 0.0722f;

        var clear = Picture(Sky3D.Clear, 45, forward, "clouds-clear");
        var cloudy = Picture(still, 45, forward, "clouds-noon");
        var (changed, total) = (0, clear.Length / 4);
        for (var pixel = 0; pixel < total; pixel++)
            if (MathF.Abs(Luminance(cloudy, pixel) - Luminance(clear, pixel)) > Luminance(clear, pixel) * 0.25f) changed++;
        check(Limit.Above(changed, total / 20) && Limit.Below(changed, total * 19 / 20), $"{what}: clouds cover part of the sky ({changed * 100f / total:0}% of the picture differs from the clear sky's)");

        // Still, once gathered: each of the next frames matches the one before it, whichever way its rays are jittered.
        const int FramesCompared = 8;
        using (var stage = Sky(graphics, files, path, 45, still))
        {
            stage.Camera.Get<Camera3D>().Value = stage.Lens with { Jitter = true };
            stage.Renderer.Output = Output3D.ScRgb;
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = DarkAndBrightFacing(forward) };
            var texture = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "clouds");
            var before = stage.DrawInto(texture, 40, 1);
            var worst = 0.0;
            for (var frame = 0; frame < FramesCompared; frame++)
            {
                var after = stage.DrawInto(texture, 1, 1);
                var (difference, mean) = (0.0, 0.0);
                for (var pixel = 0; pixel < total; pixel++)
                {
                    difference += MathF.Abs(Luminance(after, pixel) - Luminance(before, pixel));
                    mean += Luminance(before, pixel);
                }
                worst = Math.Max(worst, difference / mean);
                before = after;
            }
            graphics.Device.Destroy(texture);
            check(Limit.Below(worst, 0.003), $"{what}: the clouds hold still from frame to frame ({worst * 100:0.00}% apart at the most)");
        }

        // Toward the sun the clouds' edges shine; away from it they are dull.
        var sunward = Picture(still, 25, Vector3.Normalize(new Vector3(0, 0.6f, -1)), "clouds-sunward");
        var awayward = Picture(still, 25, Vector3.Normalize(new Vector3(0, 0.6f, 1)), "clouds-awayward");
        var (sunBright, awayBright) = (0f, 0f);
        for (var pixel = 0; pixel < total; pixel++) (sunBright, awayBright) = (MathF.Max(sunBright, Luminance(sunward, pixel)), MathF.Max(awayBright, Luminance(awayward, pixel)));
        check(Limit.Above(sunBright, awayBright * 1.5f), $"{what}: clouds are brighter toward the sun ({sunBright / awayBright:0.0} times as bright as away from it)");

        // Under an overcast sky the ground is lit by what the clouds let through, not the whole sun.
        float GroundLight(Sky3D sky, string name)
        {
            using var stage = Sky(graphics, files, path, 50, sky);
            Furnish(stage);
            stage.Renderer.Output = Output3D.ScRgb;
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.4f, 2) with { Rotation = DarkAndBrightFacing(Vector3.Normalize(new Vector3(0, -0.6f, -1))) };
            var texture = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "clouds");
            var result = stage.DrawInto(texture, 30, 1);
            graphics.Device.Destroy(texture);
            SkyCycles.Save(result, graphics.Width, graphics.Height, 0.6f, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-{name}.png"));
            var sum = 0f;
            for (var pixel = 0; pixel < total; pixel++) sum += Luminance(result, pixel);
            return sum / total;
        }

        var open = GroundLight(Sky3D.Clear, "ground-open");
        var covered = GroundLight(Sky3D.Clear with { CloudCoverage = 1, CloudDensity = 3, CloudWindSpeed = 0 }, "ground-overcast");
        check(Limit.Below(covered, open * 0.7f) && Limit.Above(covered, open * 0.03f), $"{what}: an overcast sky shades the ground ({covered / open:0.00} of the open sky's light, not dark)");
        // The world's middle, where a scene is built, starts out in the sun.
        var usual = GroundLight(new Sky3D(), "ground-usual");
        check(Limit.Above(usual, open * 0.75f), $"{what}: the usual clouds leave the world's middle in the sun ({usual / open:0.00} of the open sky's light)");
    }

    /// <summary>The room the probes see: a green box seen from inside, a red patch on its -x wall behind the camera, and a mirror ball
    /// before the camera whose middle mirrors that patch.</summary>
    private static readonly Vector3 RoomMiddle = new(0, 3, 0), RoomHalf = new(6, 3, 6), BallPlace = new(3, 1.2f, -2), CameraPlace = new(-1, 1.4f, -2);
    private const float BallRadius = 0.8f;

    /// <summary>A stage with the room, the ball and a camera looking at the ball, and the probes <paramref name="probes"/> makes.</summary>
    private static Stage Room(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Func<Stage, IEnumerable<(Vector3 At, ReflectionProbe3D Probe)>> probes, out Entity ball)
    {
        var stage = Sky(graphics, files, path, 45);
        stage.Renderer.Output = Output3D.ScRgb;
        Handle<Material> Surface(string name, Vector3 colour, float roughness, float metallic, bool both = false) =>
            stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic, DoubleSided = both });
        stage.Place(stage.Mesh("room", Mesh3D.Box(RoomHalf * 2, Surface("room", new Vector3(0.1f, 0.7f, 0.1f), 0.9f, 0, both: true))), RoomMiddle);
        stage.Place(stage.Mesh("patch", Mesh3D.Box(new Vector3(0.1f, 1.5f, 2), Surface("patch", new Vector3(0.8f, 0.05f, 0.05f), 0.9f, 0))), new Vector3(-5.95f, 1.3f, -2));
        ball = stage.Place(stage.Mesh("ball", Mesh3D.Sphere(BallRadius, 64, 32, Surface("ball", new Vector3(0.95f), 0.02f, 1))), BallPlace);
        var forward = BallPlace - CameraPlace;
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(CameraPlace) with { Rotation = DarkAndBrightFacing(forward) };
        foreach (var (at, probe) in probes(stage)) stage.World.Spawn(Transform3D.At(at), probe);
        return stage;
    }

    private static (Vector3, ReflectionProbe3D) RoomProbe(ProbeUpdate3D update = ProbeUpdate3D.Once, float intensity = 1, short priority = 0, bool box = true) =>
        (RoomMiddle, new() { Extents = RoomHalf, CaptureOffset = new Vector3(0, -0.5f, 0), Update = update, Intensity = intensity, Priority = priority, BoxProjection = box, BlendDistance = 1 });

    /// <summary>A probe of a small box round the ball.</summary>
    private static (Vector3, ReflectionProbe3D) BallProbe(float intensity) =>
        (BallPlace, new() { Extents = new Vector3(1.5f), CaptureOffset = new Vector3(0, 1, 0), Intensity = intensity, BlendDistance = 1 });

    /// <summary>The mean colour of a window of pixels round <paramref name="at"/>.</summary>
    private static Vector3 Mean(float[] picture, uint width, (int X, int Y) at, int reach = 2)
    {
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = at.Y - reach; y <= at.Y + reach; y++)
            for (var x = at.X - reach; x <= at.X + reach; x++)
            {
                var pixel = (int)(y * width + x) * 4;
                sum += new Vector3(picture[pixel], picture[pixel + 1], picture[pixel + 2]);
                count++;
            }
        return sum / count;
    }

    public static void Probes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var texture = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "probes");
        try
        {
            SunOnce(graphics, files, path, check, texture);
            ProbeChecks(graphics, files, path, folder, check, texture);
        }
        finally
        {
            graphics.Device.Destroy(texture);
        }
    }

    /// <summary>The sun lights what a probe is round once, as its own light: the disc that is drawn of it is not in what the probe takes.</summary>
    private static void SunOnce(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, Texture texture)
    {
        float Floor(bool hasProbe)
        {
            using var stage = Sky(graphics, files, path, elevation: 60);
            stage.Camera.Get<Camera3D>().Value.Jitter = false;
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, stage.Resources.Add("floor", new Material { Color = new Vector4(0.2f, 0.2f, 0.2f, 1), Roughness = 1, Specular = 0 }))), Vector3.Zero);
            if (hasProbe) stage.World.Spawn(Transform3D.At(0, 2, 0), new ReflectionProbe3D { Extents = new Vector3(30, 10, 30), BoxProjection = false });
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = DarkAndBrightFacing(-Vector3.UnitY) };
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(15);
            stage.Renderer.Output = Output3D.ScRgb;
            return Mean(stage.DrawInto(texture, 24, 1), graphics.Width, ((int)graphics.Width / 2, (int)graphics.Height / 2)).Y;
        }

        var (open, probed) = (Floor(hasProbe: false), Floor(hasProbe: true));
        check(MathF.Abs(probed / open - 1) < 0.03f, $"{path} on {graphics.Device.Backend}: in the open a floor is as bright with a probe round it as without ({probed:0.####} for {open:0.####})");
    }

    private static void ProbeChecks(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, Texture texture)
    {
        var what = $"{path} on {graphics.Device.Backend}";
        float Brightness(Vector3 colour) => colour.X * 0.2126f + colour.Y * 0.7152f + colour.Z * 0.0722f;
        // How green a colour is: the green over the stronger of the other two.
        float Greenness(Vector3 colour) => colour.Y / MathF.Max(MathF.Max(colour.X, colour.Z), 1e-6f);

        (Vector3 Top, Vector3 Centre) Seen(Func<Stage, IEnumerable<(Vector3, ReflectionProbe3D)>> probes, int frames, string name)
        {
            using var stage = Room(graphics, files, path, probes, out _);
            var picture = stage.DrawInto(texture, frames, 1);
            SkyCycles.Save(picture, graphics.Width, graphics.Height, 0.6f, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-probes-{name}.png"));
            // The ball's upper part mirrors the ceiling and walls; its middle the wall behind the camera, with the patch.
            var (top, centre) = (stage.PixelOf(BallPlace + new Vector3(0, 0.6f * BallRadius, 0)), stage.PixelOf(BallPlace));
            return (Mean(picture, graphics.Width, top), Mean(picture, graphics.Width, centre, 1));
        }

        if (System.Environment.GetEnvironmentVariable("FLUXION_PROBE_DEBUG") == "1")
        {
            using var stage = Room(graphics, files, path, _ => [RoomProbe()], out _);
            stage.DrawInto(texture, 4, 1);
            var strip = Read(stage, stage.Renderer.Probes!.Strip);
            var stripWidth = (int)(ProbeRenderer3D.UsualSide * 2 * 6);
            for (var face = 0; face < 6; face++)
            {
                var (x, y) = ((int)ProbeRenderer3D.UsualSide * 2 * face + 64, 64);
                var at = (y * stripWidth + x) * 4;
                Console.WriteLine($"face {face}: {strip[at]:0.0} {strip[at + 1]:0.0} {strip[at + 2]:0.0} {strip[at + 3]:0.0}");
            }
            var scratch = Read(stage, stage.Renderer.Sky.Scratch);
            var scratchWidth = (int)(SkyRenderer3D.SkyBlockSide * 3 / 2);
            foreach (var (x, y) in new[] { (10, 10), (32, 32), (50, 20), (20, 50) })
            {
                var at = (y * scratchWidth + x) * 4;
                Console.WriteLine($"scratch {x},{y}: {scratch[at]:0.0} {scratch[at + 1]:0.0} {scratch[at + 2]:0.0}");
            }
            var atlas = Read(stage, stage.Renderer.Sky.Atlas);
            var atlasWidth = 2048;
            foreach (var (x, y) in new[] { (10, 138), (32, 160), (50, 150), (20, 180) })
            {
                var at = (y * atlasWidth + x) * 4;
                Console.WriteLine($"atlas {x},{y}: {atlas[at]:0.0} {atlas[at + 1]:0.0} {atlas[at + 2]:0.0}");
            }
        }

        IEnumerable<(Vector3, ReflectionProbe3D)> None(Stage stage) => [];
        IEnumerable<(Vector3, ReflectionProbe3D)> One(Stage stage) => [RoomProbe()];

        var without = Seen(None, 8, "none");
        var with = Seen(One, 8, "once");
        check(Limit.Above(Greenness(with.Top), 2.5f) && Limit.Below(Greenness(without.Top), 1.5f),
            $"{what}: a probe shows the room in the mirror ball where the sky stood in ({Greenness(without.Top):0.0} green without it, {Greenness(with.Top):0.0} with)");

        // A larger map shows a sharper picture: the patch's edge in the mirror ball is steeper; and a map's size and the probes' number change
        // while the game runs, which takes every probe's light anew.
        using (var stage = Room(graphics, files, path, One, out _))
        {
            var renderer = stage.Renderer;
            // The ball fills the picture: a texel of its map is many pixels wide.
            stage.Camera.Get<Camera3D>().Value.FieldOfView = 0.2f;
            float Steepest(string name)
            {
                var picture = stage.DrawInto(texture, 12, 1);
                SkyCycles.Save(picture, graphics.Width, graphics.Height, 0.6f, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-probes-{name}.png"));
                var (from, to) = (stage.PixelOf(BallPlace - new Vector3(0, 0, 0.4f * BallRadius)), stage.PixelOf(BallPlace + new Vector3(0, 0, 0.4f * BallRadius)));
                var steepest = 0f;
                for (var x = Math.Min(from.X, to.X); x < Math.Max(from.X, to.X); x++)
                {
                    var at = (int)(from.Y * graphics.Width + x) * 4;
                    steepest = MathF.Max(steepest, MathF.Abs(picture[at + 4] - picture[at]));
                }
                return steepest;
            }
            var usual = Steepest("side-64");
            renderer.ReflectionProbeSize = 256;
            var sharp = Steepest("side-256");
            check(renderer.ReflectionProbeSize == 256 && Limit.Above(sharp / usual, 1.5f),
                $"{what}: a reflection probe four times as wide shows an edge sharper ({usual:0.000} a pixel at its steepest, {sharp:0.000} with 256 texels)");
            renderer.ReflectionProbeSize = 32;
            renderer.MostReflectionProbes = 3;
            var coarse = Steepest("side-32");
            check(renderer.MostReflectionProbes == 3 && Limit.Below(coarse / usual, 1) && coarse > 0, $"{what}: one half as wide shows it softer ({coarse:0.000})");
            (renderer.ReflectionProbeSize, renderer.MostReflectionProbes) = (64, 160);
            var again = Steepest("side-64-again");
            check(MathF.Abs(again / usual - 1) < 0.02f, $"{what}: and the usual size gives the usual picture again ({again:0.000})");
            renderer.ReflectionProbeSize = 200;
            renderer.MostReflectionProbes = 100_000;
            check(renderer.ReflectionProbeSize == 256 && renderer.MostReflectionProbes == SkyRenderer3D.MostProbes(256),
                $"{what}: a size between two powers of two is the larger, and there are as many probes as the atlas holds ({renderer.MostReflectionProbes})");
        }

        // The ball's middle mirrors the patch on the wall behind the camera, where the reflection is bent to the box.
        var bent = Seen(One, 8, "bent");
        var straight = Seen(_ => [RoomProbe(box: false)], 8, "straight");
        float Redness(Vector3 colour) => colour.X / MathF.Max(MathF.Max(colour.Y, colour.Z), 1e-6f);
        check(Limit.Above(Redness(bent.Centre), 0.8f) && Limit.Above(Redness(bent.Centre), Redness(straight.Centre) * 3), $"{what}: bending reflections to the box puts the patch on the wall where it stands ({Redness(bent.Centre):0.0} red bent to the box, {Redness(straight.Centre):0.0} not)");

        // A probe whose box does not hold the ball leaves it to the sky.
        var away = Seen(_ => [(new Vector3(100, 3, 0), RoomProbe().Item2)], 8, "away");
        check(Limit.Below(MathF.Abs(Brightness(away.Top) - Brightness(without.Top)), Brightness(without.Top) * 0.02f) && Limit.Below(Greenness(away.Top), 1.5f),
            $"{what}: a probe's box that is elsewhere changes nothing ({Brightness(away.Top) / Brightness(without.Top):0.00} of the light without it)");

        // A probe of no strength darkens the ball; the higher priority and the smaller box take the ball from the other.
        var dark = Seen(_ => [RoomProbe(intensity: 0)], 8, "dark");
        check(Limit.Below(Brightness(dark.Top), Brightness(with.Top) * 0.05f), $"{what}: a probe's intensity scales its light ({Brightness(dark.Top) / Brightness(with.Top):0.000} of the light at none)");
        var higher = Seen(_ => [RoomProbe(), RoomProbe(intensity: 0, priority: 1)], 8, "priority");
        var lower = Seen(_ => [RoomProbe(), RoomProbe(intensity: 0, priority: -1)], 8, "unlikely");
        check(Limit.Below(Brightness(higher.Top), Brightness(with.Top) * 0.1f) && Limit.Above(Brightness(lower.Top), Brightness(with.Top) * 0.8f),
            $"{what}: of two probes the one of the higher priority weighs more ({Brightness(higher.Top) / Brightness(with.Top):0.00} of one probe's light with a dark one above, {Brightness(lower.Top) / Brightness(with.Top):0.00} with it below)");
        var smaller = Seen(_ => [RoomProbe(), BallProbe(0)], 8, "smaller");
        check(Limit.Below(Brightness(smaller.Top), Brightness(with.Top) * 0.2f), $"{what}: of two probes of one priority the smaller box weighs more ({Brightness(smaller.Top) / Brightness(with.Top):0.00} of one probe's light)");

        // The probe can omit live shadows without changing those of the main camera.
        using (var stage = Sky(graphics, files, path, 35))
        {
            Furnish(stage);
            Body(stage, CelestialBody3D.Moon, 0.3f, 60, 0.009f).Add(new Shadow3D());
            // The moon's cascades, and the one view that holds all of what is seen.
            var moonViews = new Shadow3D().Cascades + 1;
            var probe = stage.World.Spawn(Transform3D.At(0, 1, 0), new ReflectionProbe3D { Shadows = false });
            stage.Draw(2);
            check(stage.Renderer.Probes!.ShadowViews == 0 && stage.Renderer.ShadowStatistics.Views == moonViews,
                $"{what}: the probe can skip shadows independently of the camera (its shadow views {stage.Renderer.Probes.ShadowViews}, the camera's {stage.Renderer.ShadowStatistics.Views})");
            probe.Get<ReflectionProbe3D>().Value.Shadows = true;
            stage.Renderer.CaptureProbesAgain();
            stage.Draw(2);
            check(stage.Renderer.Probes.ShadowViews == moonViews && stage.Renderer.ShadowStatistics.Views == moonViews,
                $"{what}: recapturing a probe honours its shadow setting (its shadow views {stage.Renderer.Probes.ShadowViews}, the camera's {stage.Renderer.ShadowStatistics.Views})");
        }

        ComesLater(graphics, files, path, what, check, texture);

        // A realtime probe takes a face a frame: the sky stands in until its six are in.
        var early = Seen(_ => [RoomProbe(ProbeUpdate3D.Realtime)], 3, "realtime-early");
        var late = Seen(_ => [RoomProbe(ProbeUpdate3D.Realtime)], 12, "realtime-late");
        check(Limit.Below(Greenness(early.Top), 1.5f) && Limit.Above(Greenness(late.Top), 2.5f), $"{what}: a realtime probe gathers over frames ({Greenness(early.Top):0.0} green after three, {Greenness(late.Top):0.0} after twelve)");
    }

    /// <summary>A probe that comes into a world that is shown already is captured over frames, none of which waits for what captures it, and shows
    /// the same in the end as one that was there from the start.</summary>
    private static void ComesLater(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string what, Action<bool, string> check, Texture texture)
    {
        const int MostFrames = 2000, Tolerated = 60;
        using var stage = Room(graphics, files, path, _ => [], out _);
        SceneRenderer3D.Repeatable = false;
        try
        {
            stage.DrawInto(texture, 4, 1);
            var (at, probe) = RoomProbe();
            stage.World.Spawn(Transform3D.At(at), probe);
            var (frames, longest) = (0, 0.0);
            do
            {
                var began = Stopwatch.GetTimestamp();
                stage.Draw(1);
                longest = Math.Max(longest, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                if (frames == 0) check(!stage.Renderer.Probes!.Capturing, $"{what}: what captures probes is not made within a frame of a world that is shown");
            }
            while (++frames < MostFrames && (stage.Renderer.Probes!.CapturingOnce || !stage.Renderer.Probes.Capturing));
            check(frames < MostFrames, $"{what}: a probe that came later is captured, in {frames} frames");
            Console.WriteLine($"  {what}: a probe that came later took {frames} frames, the longest {longest:0.0} ms");
            check(Limit.AtMost(longest, Tolerated), $"{what}: and none of the frames meanwhile was long ({longest:0.0} ms)");
            var top = Mean(stage.DrawInto(texture, 8, 1), graphics.Width, stage.PixelOf(BallPlace + new Vector3(0, 0.6f * BallRadius, 0)));
            check(Limit.Above(top.Y / MathF.Max(MathF.Max(top.X, top.Z), 1e-6f), 2.5f), $"{what}: and is mirrored in the end");
        }
        finally
        {
            SceneRenderer3D.Repeatable = true;
        }
    }

    /// <summary>A stage with the Earth's clear sky, the sun <paramref name="elevation"/> degrees up toward -z, and the
    /// camera two metres up, looking along -z.</summary>
    public static Stage Sky(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float elevation, Sky3D? sky = null, float? frameSeconds = null)
    {
        var stage = new Stage(graphics, files, path, frameSeconds);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(sky ?? Sky3D.Clear);
        Body(stage, CelestialBody3D.Sun, SunLux, elevation, 0.00935f);
        stage.Camera.Add(Exposure3D.At(12));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0);
        return stage;
    }

    /// <summary>A directional light that is the sun or the moon, <paramref name="elevation"/> degrees over the horizon
    /// and <paramref name="azimuth"/> round from -z toward +x.</summary>
    public static Entity Body(Stage stage, CelestialBody3D body, float lux, float elevation, float angularSize, float azimuth = 0, Vector3? colour = null)
    {
        var (up, round) = (elevation * MathF.PI / 180, azimuth * MathF.PI / 180);
        var toward = new Vector3(MathF.Sin(round) * MathF.Cos(up), MathF.Sin(up), -MathF.Cos(round) * MathF.Cos(up));
        var tint = colour ?? Vector3.One;
        return stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBrightFacing(-toward) },
            new DirectionalLight3D { Illuminance = lux, Color = new Color(tint.X, tint.Y, tint.Z), AngularSize = angularSize, Body = body });
    }

    private static Quaternion DarkAndBrightFacing(Vector3 forward) =>
        Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(forward), MathF.Abs(Vector3.Normalize(forward).Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY));

    internal static float[] Read(Stage stage, Texture texture)
    {
        var info = stage.Graphics.Device.InfoOf(texture);
        // What the frame's last pass left in storage is read as it is: nothing draws on, so the graph's idea of it stays.
        var barrier = new CommandList(capacity: 4);
        barrier.Barrier(texture, Access.Read);
        stage.Graphics.Device.Submit(barrier);
        var floats = new float[info.Width * info.Height * 4];
        stage.Renderer.ReadLinear(texture, floats);
        return floats;
    }

    /// <summary>The transmittance lookup's coordinates back to a height and a steepness, as sky.fxs's own do it.</summary>
    private static (float Height, float Cosine) TransmittanceParams(AtmosphereModel air, float x, float y)
    {
        var horizon = MathF.Sqrt(air.Top * air.Top - air.Bottom * air.Bottom);
        var rho = horizon * y;
        var height = MathF.Sqrt(rho * rho + air.Bottom * air.Bottom);
        var least = air.Top - height;
        var most = rho + horizon;
        var length = least + x * (most - least);
        var cosine = length == 0 ? 1 : Math.Clamp((horizon * horizon - rho * rho - length * length) / (2 * height * length), -1, 1);
        return (height, cosine);
    }

    /// <summary>The mean of a block's level over the sphere, a texel weighted by how much of it the octahedral map gives it,
    /// as a luminance.</summary>
    private static float MeanLuminance(float[] atlas, int cornerX, int cornerY, int side)
    {
        var (total, weights) = (0.0, 0.0);
        for (var row = 0; row < side; row++)
            for (var column = 0; column < side; column++)
            {
                var across = new Vector2((column + 0.5f) / side * 2 - 1, (row + 0.5f) / side * 2 - 1);
                var height = 1 - MathF.Abs(across.X) - MathF.Abs(across.Y);
                var planar = height < 0 ? new Vector2(MathF.CopySign(1 - MathF.Abs(across.Y), across.X), MathF.CopySign(1 - MathF.Abs(across.X), across.Y)) : across;
                var farOut = new Vector3(planar.X, height, planar.Y).Length();
                var weight = 1.0 / (farOut * farOut * farOut);
                var at = ((cornerY + row) * (int)SkyRenderer3D.AtlasWidth + cornerX + column) * 4;
                total += weight * (0.2126 * atlas[at] + 0.7152 * atlas[at + 1] + 0.0722 * atlas[at + 2]);
                weights += weight;
            }
        return (float)(total / weights);
    }

    /// <summary>The sky's environment: every roughness level holds as much light as the sky does (a lobe only moves it), and the
    /// irradiance map's mean is the sky's, since a surface facing each way is lit with what its half of the sky gives.</summary>
    private static void Environment(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Sky(graphics, files, path, 25);
        stage.Draw(2);
        var atlas = Read(stage, stage.Renderer.Sky.Atlas);
        var what = $"{path} on {graphics.Device.Backend}";
        const int side = (int)SkyRenderer3D.SkyBlockSide;
        var corners = new (int X, int Y, int Side)[]
        {
            (0, 0, side), (side, 0, side / 2), (side, side / 2, side / 4), (side + side / 4, side / 2, side / 8), (side + side / 4, side / 2 + side / 8, side / 16),
            (side + side * 3 / 8, side / 2, side / 8),
        };
        var means = corners.Select(corner => MeanLuminance(atlas, corner.X, corner.Y, corner.Side)).ToArray();
        check(Limit.Above(means[0], 1), $"{what}: the sky's environment holds light ({means[0]:0.0} nits)");
        for (var level = 1; level < means.Length; level++)
        {
            var kept = means[level] / means[0];
            check(Limit.Above(kept, 0.85f) && Limit.Below(kept, 1.15f), $"{what}: the environment's {(level == 5 ? "irradiance map" : $"roughness level {level}")} keeps the sky's light ({kept:0.000} of it)");
        }
        check(atlas.All(float.IsFinite), $"{what}: the atlas is finite");
    }

    /// <summary>Under a sky where nothing changes its passes stop, and what they left is what they would make again to the last bit; whatever
    /// changes has them make it again.</summary>
    private static void StandingStill(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int UntilStill = 48;
        var what = $"{path} on {graphics.Device.Backend}";
        using var stage = Sky(graphics, files, path, 25);
        bool Makes(string pass, int frames)
        {
            var made = false;
            for (var frame = 0; frame < frames; frame++)
            {
                stage.Draw();
                made |= stage.Renderer.PassesOn.Contains(pass);
            }
            return made;
        }
        bool MakesBoth(int frames)
        {
            var made = (View: false, Environment: false);
            for (var frame = 0; frame < frames; frame++)
            {
                stage.Draw();
                made = (made.View | stage.Renderer.PassesOn.Contains("sky view"), made.Environment | stage.Renderer.PassesOn.Contains("sky environment"));
            }
            return made is { View: true, Environment: true };
        }
        stage.Draw(UntilStill);
        check(!Makes("sky view", UntilStill) && !Makes("sky environment", UntilStill) && Makes("aerial perspective", 1), $"{what}: a sky that stands still is not made again");
        var (atlas, view) = (Read(stage, stage.Renderer.Sky.Atlas), Read(stage, stage.Renderer.Sky.SkyViewLut));
        stage.Renderer.Sky.MakeEnvironmentAgain();
        check(Makes("sky environment", UntilStill) && SkyBlockOf(Read(stage, stage.Renderer.Sky.Atlas)).SequenceEqual(SkyBlockOf(atlas)), $"{what}: and its environment made on is the same");

        var moon = Body(stage, CelestialBody3D.Moon, 0.2f, 40, 0.009f);
        check(MakesBoth(1), $"{what}: a moon that comes has it made again");
        stage.Draw(UntilStill);
        moon.Get<Transform3D>().Value.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1e-4f);
        check(MakesBoth(1), $"{what}: and so does one that goes on by a hair");
        stage.Draw(UntilStill);
        stage.Camera.Get<Transform3D>().Value.Position.Y += 1;
        check(MakesBoth(16), $"{what}: and an eye a metre higher");
        stage.Draw(UntilStill);
        foreach (var chunk in stage.World.Entities.Query<Sky3D>()) chunk.Column<Sky3D>(0)[0].GroundAlbedo = 0.6f;
        check(MakesBoth(1), $"{what}: and another ground");
        stage.Draw(UntilStill);
        check(!Read(stage, stage.Renderer.Sky.SkyViewLut).SequenceEqual(view), $"{what}: which shows");
        foreach (var chunk in stage.World.Entities.Query<Sky3D>()) chunk.Column<Sky3D>(0)[0].CloudCoverage = 0.5f;
        stage.Draw(UntilStill);
        check(Makes("sky environment", 16), $"{what}: clouds go on being followed");
    }

    /// <summary>The sky's own block of its atlas: the aerial perspective beside it is made each frame.</summary>
    private static IEnumerable<float> SkyBlockOf(float[] atlas)
    {
        const int side = (int)SkyRenderer3D.SkyBlockSide;
        for (var row = 0; row < side; row++)
            for (var at = 0; at < side * 3 / 2 * 4; at++) yield return atlas[row * (int)SkyRenderer3D.AtlasWidth * 4 + at];
    }

    private static void Lookups(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Sky(graphics, files, path, 30);
        stage.Draw(2);
        var sky = stage.Renderer.Sky;
        var air = sky.Model;
        var what = $"{path} on {graphics.Device.Backend}";
        // The transmittance lookup: every texel the CPU's own integral of the air agrees with, where the ray leaves the planet.
        var transmittance = Read(stage, sky.TransmittanceLut);
        var (compared, worst) = (0, 0f);
        for (var y = 2; y < 64; y += 7)
            for (var x = 3; x < 256; x += 17)
            {
                var (height, cosine) = TransmittanceParams(air, (x + 0.5f) / 256, (y + 0.5f) / 64);
                var expected = air.TransmittanceToTop(height, cosine);
                if (expected == Vector3.Zero) continue;
                var at = (y * 256 + x) * 4;
                var found = new Vector3(transmittance[at], transmittance[at + 1], transmittance[at + 2]);
                worst = MathF.Max(worst, MathF.Max(MathF.Abs(found.X - expected.X) / MathF.Max(expected.X, 0.01f),
                    MathF.Max(MathF.Abs(found.Y - expected.Y) / MathF.Max(expected.Y, 0.01f), MathF.Abs(found.Z - expected.Z) / MathF.Max(expected.Z, 0.01f))));
                compared++;
            }
        check(Limit.Above(compared, Tolerated) && Limit.Below(worst, 0.03f), $"{what}: the transmittance lookup is the air's own integral ({compared} texels, worst {worst:0.0000} off)");
        // Up through the whole air from the ground, blue is let through least and red most (about a tenth lost to red).
        var overhead = new Vector3(transmittance[0], transmittance[1], transmittance[2]);
        var zenith = air.TransmittanceToTop(air.Bottom, 1);
        check(zenith.X > zenith.Y && zenith.Y > zenith.Z && Limit.Above(zenith.X, 0.8f) && Limit.Below(zenith.X, 1), $"{what}: straight up, red gets through most ({zenith.X:0.000} {zenith.Y:0.000} {zenith.Z:0.000})");
        _ = overhead;
        var multiple = Read(stage, sky.MultiscatterLut);
        check(multiple.All(float.IsFinite) && multiple.Where((_, at) => at % 4 < 3).All(value => value >= 0 && value < 1),
            $"{what}: the multiple scattering lookup is finite and between nothing and the light that came in");
        var view = Read(stage, sky.SkyViewLut);
        check(view.All(float.IsFinite) && view.Where((_, at) => at % 4 < 3).Max() > 100, $"{what}: the sky-view lookup holds the sky's light in nits");
        var moon = view.Skip(192 * 108 * 4).Where((_, at) => at % 4 < 3).Max();
        check(moon == 0, $"{what}: no moon, none of its rows lit");
    }
}
