// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Renderer3D;

/// <summary>Reflections where they are hard: a glowing box leaving the screen at each edge and going behind the camera
/// while a mirror still shows it, rays that go up to the sky, thin bars, every roughness through the screen's cut-over
/// to the probes, a glowing, a see-through and a bent thing reflected (the figure FLUXION_TEST_VRM names, where it is
/// set), and a fast camera and things moving and uncovering others.</summary>
static partial class GiScenarios
{
    private const float GlowNits = 100, MirrorEv100 = 7, MirrorRoughness = 0.02f;
    /// <summary>The least share of the box's light a mirror must show of it, on the screen or off it, and the most the
    /// reflection may change from one frame to the next as the box moves smoothly.</summary>
    private const float LeastReflected = 0.8f, MostReflectionStep = 0.2f;
    /// <summary>The fewest frames a box leaving the picture must be read in its mirror once off it, and how far down or
    /// up the camera looks for a mirror floor or ceiling to keep it, in radians.</summary>
    private const int LeastOffScreen = 5;
    /// <summary>The roughness steps the screen's fade into the probes is read at, the frames each is averaged over, and
    /// the most of the light where it begins one step may lose: a fade spread evenly loses about a fifth a step, a cut
    /// all of it at once.</summary>
    private const int FadeSteps = 6, FadeFramesAveraged = 8;
    private const float MostFadeStep = 0.4f;
    private const float Pitch = 0.35f;

    private static void Mirrors(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{graphics.Device.Backend} {path}";
        // The box leaves the picture while a mirror still shows it: its reflection must go on without a seam. A box
        // leaving a side is still seen in a mirror wall further ahead; one leaving the top in a mirror floor the
        // camera looks down at, and one leaving the bottom in a mirror ceiling it looks up at.
        var ahead = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        var ceiling = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        var (level, down, up) = (new Vector3(0, -0.15f, -1), new Vector3(0, -MathF.Tan(Pitch), -1), new Vector3(0, MathF.Tan(Pitch), -1));
        Leaving(graphics, files, path, folder, check, $"{what}, the box leaving the screen's left edge, a mirror wall ahead", new Vector3(0, 1.5f, -6), ahead,
            new Vector3(-0.8f, 1, -4), new Vector3(-6, 1, -4), level);
        Leaving(graphics, files, path, folder, check, $"{what}, the box leaving the screen's right edge, a mirror wall ahead", new Vector3(0, 1.5f, -6), ahead,
            new Vector3(0.8f, 1, -4), new Vector3(6, 1, -4), level);
        Leaving(graphics, files, path, folder, check, $"{what}, the box leaving the screen's top edge, a mirror floor", new Vector3(0, 0, -4), Quaternion.Identity,
            new Vector3(0, 1.2f, -4), new Vector3(0, 6, -4), down);
        Leaving(graphics, files, path, folder, check, $"{what}, the box leaving the screen's bottom edge, a mirror ceiling", new Vector3(0, 3.2f, -4), ceiling,
            new Vector3(0, 1.8f, -4), new Vector3(0, -2.5f, -4), up, floor: false);
        Leaving(graphics, files, path, folder, check, $"{what}, the box going behind the camera, a mirror wall ahead", new Vector3(0, 1.5f, -6), ahead,
            new Vector3(0.9f, 1.2f, -3), new Vector3(0.9f, 1.2f, 3), level);
        if (!Skipped("looked away from")) LookedAwayFrom(graphics, files, path, folder, check, what);
        if (Skipped("the others")) return;
        SkyInMirror(graphics, files, path, folder, check, what);
        ClearSky(graphics, files, path, folder, check, what);
        OverGround(graphics, files, path, folder, check, what);
        ThinBars(graphics, files, path, folder, check, what);
        Roughness(graphics, files, path, folder, check, what);
        Kinds(graphics, files, path, folder, check, what);
        FigureInMirror(graphics, files, path, folder, check, what);
        FastCamera(graphics, files, path, folder, check, what);
        Uncovered(graphics, files, path, folder, check, what);
    }

    private static Stage MirrorStage(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float sky = 0)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = sky;
        stage.World.Spawn(new GlobalIllumination3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MirrorEv100);
        stage.Renderer.Output = Output3D.ScRgb;
        return stage;
    }

    private static Handle<Material> Glow(Stage stage, float alpha = 1) => stage.Resources.Add($"glow {alpha}", new Material
    {
        Name = $"glow {alpha}", Color = new Vector4(0, 0, 0, alpha), Emission = new Vector3(GlowNits), Specular = 0, Roughness = 1,
        AlphaMode = alpha < 1 ? AlphaMode3D.Blend : AlphaMode3D.Opaque,
    });

    private static Handle<Material> Metal(Stage stage, float roughness) =>
        stage.Resources.Add($"metal {roughness}", new Material { Name = $"metal {roughness}", Color = Vector4.One, Metallic = 1, Roughness = roughness });

    /// <summary>The mean nits round a pixel, three each way, or nought off the picture.</summary>
    private static float Around(Stage stage, float[] picture, (int X, int Y) pixel, int reach = 3)
    {
        var (width, height) = ((int)stage.Graphics.Width, (int)stage.Graphics.Height);
        var (sum, count) = (0f, 0);
        for (var y = pixel.Y - reach; y <= pixel.Y + reach; y++)
            for (var x = pixel.X - reach; x <= pixel.X + reach; x++)
                if (x >= 0 && y >= 0 && x < width && y < height)
                {
                    sum += GlobalIllumination.Luminance(picture, (y * width + x) * 4);
                    count++;
                }
        return count == 0 ? 0 : sum / count * ScRgbWhite / stage.Renderer.PaperWhite * 1.2f * MathF.Pow(2, MirrorEv100);
    }

    /// <summary>The brightest pixel's nits within two pixels of one: a bar a pixel wide, or its reflection, is in it
    /// wherever it rounds to.</summary>
    private static float Brightest(Stage stage, float[] picture, (int X, int Y) pixel)
    {
        const int Reach = 2;
        var brightest = 0f;
        for (var y = pixel.Y - Reach; y <= pixel.Y + Reach; y++)
            for (var x = pixel.X - Reach; x <= pixel.X + Reach; x++) brightest = MathF.Max(brightest, Around(stage, picture, (x, y), 0));
        return brightest;
    }

    private static bool OnPicture(Stage stage, (int X, int Y) pixel, int margin = 4) =>
        pixel.X >= margin && pixel.Y >= margin && pixel.X < stage.Graphics.Width - margin && pixel.Y < stage.Graphics.Height - margin;

    /// <summary>Where a point is seen in a mirror plane through <paramref name="place"/> facing <paramref name="facing"/>.</summary>
    private static Vector3 Mirrored(Vector3 point, Vector3 place, Quaternion facing)
    {
        var normal = Vector3.Transform(Vector3.UnitY, facing);
        return point - 2 * Vector3.Dot(point - place, normal) * normal;
    }

    /// <summary>The box glides from <paramref name="from"/> to <paramref name="to"/>, off the picture, a frame a step,
    /// a mirror at <paramref name="mirror"/> showing it all the way, the camera looking along <paramref name="look"/>:
    /// its reflection, read where it is on the picture, never fades below the least share of the box's light, nor
    /// jumps from one frame to the next, and is read for some frames with the box itself off the picture.</summary>
    private static void Leaving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what,
        Vector3 mirror, Quaternion facing, Vector3 from, Vector3 to, Vector3 look, bool floor = true)
    {
        const int Steps = 90;
        if (Skipped(what)) return;
        using var stage = MirrorStage(graphics, files, path);
        stage.Place(stage.Mesh("mirror", Mesh3D.Plane(12, Metal(stage, MirrorRoughness))), mirror, facing);
        if (floor && mirror.Y != 0) stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Lighting.Matte(stage, "floor", new Vector4(0.2f, 0.2f, 0.2f, 1)))), Vector3.Zero);
        var box = stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(0.6f), Glow(stage))), from);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.5f, 1) with { Rotation = DarkAndBright.Facing(look) };
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        var (least, step, offScreen, read) = (float.MaxValue, 0f, 0, 0);
        var last = float.NaN;
        var finite = true;
        for (var frame = 0; frame <= Steps; frame++)
        {
            var place = Vector3.Lerp(from, to, frame / (float)Steps);
            box.Get<Transform3D>().Value.Position = place;
            var picture = target.Draw(1);
            finite &= Lighting.Finite(picture);
            var seen = stage.PixelOf(Mirrored(place, mirror, facing));
            if (!OnPicture(stage, seen) || !InFront(stage, Mirrored(place, mirror, facing)))
            {
                last = float.NaN;
                continue;
            }
            if (!InFront(stage, place) || !OnPicture(stage, stage.PixelOf(place), -8)) offScreen++;
            var reflected = Around(stage, picture, seen, 2) / GlowNits;
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "leaving")
            {
                Console.WriteLine($"    frame {frame}: {reflected:P0} at {seen}, the box {(OnPicture(stage, stage.PixelOf(place), -8) ? "on" : "off")} the picture at {stage.PixelOf(place)}");
                if (frame < 10) GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", $"leaving-frame-{frame}.png"));
            }
            least = MathF.Min(least, reflected);
            if (!float.IsNaN(last)) step = MathF.Max(step, MathF.Abs(reflected - last));
            last = reflected;
            read++;
            if (frame == Steps / 2) GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", $"leaving-{Name(what[(what.IndexOf(", ") + 2)..])}.png"));
        }
        check(finite, $"{what}: no NaN and nothing infinite");
        check(Limit.Above(read, Steps / 3) && Limit.AtLeast(offScreen, LeastOffScreen) && Limit.AtLeast(least, LeastReflected) && Limit.AtMost(step, MostReflectionStep),
            $"{what}: the mirror shows it all the way, at least {least:P0} of its light, at most {step:P0} of it changing in a frame ({read} frames read, {offScreen} of them with the box off the picture)");
    }

    /// <summary>A small thing that glows over a rough floor, looked at and then away from: its glow in the floor, which hangs on where
    /// the eye is and not on where it looks, is the same with the thing out of the picture.</summary>
    private static void LookedAwayFrom(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float Nits = 3000, MostLost = 0.12f, MostLostAtOnePlace = 0.3f, MostNoise = 0.06f;
        const int Frames = 24, Paths = 1024;
        var (eye, bulb) = (new Vector3(0, 1.5f, 1), new Vector3(0, 0.4f, -3));
        Vector3[] places = [.. from x in (float[])[-0.3f, 0, 0.3f] from z in (float[])[-1.8f, -1.4f, -1, -0.6f] select new Vector3(x, 0, z)];
        foreach (var roughness in (ReadOnlySpan<float>)[0.25f, 0.4f])
        {
            using var stage = MirrorStage(graphics, files, path);
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(12, Metal(stage, roughness))), Vector3.Zero);
            stage.Place(stage.Mesh("bulb", Mesh3D.Box(new Vector3(0.08f), Glowing(stage, "bulb", new Vector3(Nits)))), bulb);
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            (float[] Light, float Noise) Seen(float lookedAt, string file)
            {
                Look(stage, eye, new Vector3(0, 0, lookedAt));
                target.Draw(Settling);
                var (light, noise) = (new float[places.Length], 0f);
                float[]? before = null;
                for (var frame = 0; frame < Frames; frame++)
                {
                    var picture = target.Draw(1);
                    var now = Array.ConvertAll(places, place => Around(stage, picture, stage.PixelOf(place)));
                    for (var at = 0; at < places.Length; at++) light[at] += now[at] / Frames;
                    if (before is not null) noise += now.Zip(before, (one, other) => MathF.Abs(one - other)).Sum() / (now.Sum() * (Frames - 1));
                    before = now;
                    if (frame == 0) GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", $"{file}-{roughness}.png"));
                }
                return (light, noise);
            }
            var (at, _) = Seen(-2.7f, "bulb-looked-at");
            check(OnPicture(stage, stage.PixelOf(bulb)), $"{what}, a bulb looked at is on the picture");
            var (away, unsteady) = Seen(-0.15f, "bulb-looked-away-from");
            check(!OnPicture(stage, stage.PixelOf(bulb), -8), $"{what}, a bulb looked away from is not");
            stage.Camera.Add(new PathTracing3D { Samples = Paths, Bounces = 4, PathsAFrame = int.MaxValue });
            var traced = target.Draw(1);
            while (stage.Scene.PathsTraced < Paths) traced = target.Draw(1);
            var truth = Array.ConvertAll(places, place => Around(stage, traced, stage.PixelOf(place)));
            stage.Camera.Remove<PathTracing3D>();
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "ratio")
                for (var place = 0; place < places.Length; place++) Console.WriteLine($"    {places[place]}: {at[place]:0.00} nits looked at, {away[place]:0.00} away, {truth[place]:0.00} by paths");
            var lost = MathF.Abs(1 - away.Sum() / at.Sum());
            var most = at.Zip(away, (one, other) => MathF.Abs(one - other)).Max() / at.Max();
            check(Limit.AtMost(lost, MostLost) && Limit.AtMost(most, MostLostAtOnePlace),
                $"{what}, a bulb's glow in a floor of roughness {roughness}: looked away from, it is within {lost:P0} of what it was, {most:P0} at worst ({away.Sum() / places.Length:0.00} nits to {at.Sum() / places.Length:0.00})");
            check(Limit.AtMost(unsteady, MostNoise), $"{what}, a bulb's glow in a floor of roughness {roughness}, looked away from: it holds still ({unsteady:P1} of it changes in a frame)");
        }
    }

    private static bool InFront(Stage stage, Vector3 point)
    {
        var camera = stage.Camera.Get<Transform3D>().Value;
        return Vector3.Dot(point - camera.Position, Vector3.Transform(-Vector3.UnitZ, camera.Rotation)) > 0.1f;
    }

    /// <summary>A mirror floor seen at a grazing angle reflects rays that go up, to the sky: it shows the sky.</summary>
    private static void SkyInMirror(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float Sky = 50;
        using var stage = MirrorStage(graphics, files, path, Sky);
        stage.Place(stage.Mesh("mirror", Mesh3D.Plane(200, Metal(stage, MirrorRoughness))), Vector3.Zero);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0.3f, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.08f, -1)) };
        var picture = Inspect(stage, $"{what}, a mirror floor at a grazing angle", folder, "mirror-grazing", check);
        var floor = Around(stage, picture, ((int)graphics.Width / 2, (int)(graphics.Height * 0.8f)), 6);
        check(Limit.Below(MathF.Abs(floor / Sky - 1), 0.25f), $"{what}, a mirror floor at a grazing angle: it shows the sky its rays go up to ({floor:F1} nits, the sky {Sky})");
    }

    /// <summary>A sun as dim as the mirrors' exposure takes, with the sky it lights, in lux, and the way it shines.</summary>
    private const float DimSunLux = 1000;
    private static readonly Vector3 HighSun = new(0.25f, -1, 0.15f);

    private static Stage SunlitStage(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = MirrorStage(graphics, files, path);
        stage.World.Spawn(Sky3D.Clear);
        stage.World.Spawn(new Transform3D { Rotation = DarkAndBright.Facing(HighSun) },
            new DirectionalLight3D { Illuminance = DimSunLux, Body = CelestialBody3D.Sun }, new Shadow3D { MaxDistance = 20 });
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(40, Lighting.Matte(stage, "ground", new Vector4(GroundColour, 1)))), Vector3.Zero);
        return stage;
    }

    /// <summary>A mirror lying on a sunlit ground under a clear sky shows the sky its rays go up to, as it does without
    /// following its rays, and not the ground they leave: they go as far as reflections go and meet nothing.</summary>
    private static void ClearSky(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float Apart = 0.1f;
        var named = $"{what}, a mirror lying under a clear sky";
        if (Skipped(named)) return;
        var shown = new float[2];
        for (var lit = 0; lit < shown.Length; lit++)
        {
            using var stage = SunlitStage(graphics, files, path);
            if (lit == 0) foreach (var chunk in stage.World.Entities.Query<GlobalIllumination3D>()) chunk.Column<GlobalIllumination3D>(0)[0].Reflections = false;
            var place = new Vector3(0, 0.5f, -1);
            stage.Place(stage.Mesh("mirror", Mesh3D.Box(new Vector3(1, 0.1f, 1), Metal(stage, MirrorRoughness))), place);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.5f, 0.5f) with { Rotation = DarkAndBright.Facing(new Vector3(0, -1, -1.5f)) };
            var picture = Inspect(stage, named, folder, $"mirror-clear-sky-{lit}", check);
            shown[lit] = Around(stage, picture, stage.PixelOf(place + Vector3.UnitY * 0.05f));
        }
        Console.WriteLine($"  {named}: {shown[1]:F1} nits followed, {shown[0]:F1} from the probes and the sky");
        check(shown[0] > 0 && Limit.Below(MathF.Abs(shown[1] / shown[0] - 1), Apart), $"{named}: it shows the sky ({shown[1]:F1} nits, {shown[0]:F1} without following its rays)");
    }

    /// <summary>A shiny ball just over a ground in a wide roof's shade: from under it comes the shaded ground's light,
    /// not that of the planet's sunlit ground, which the probes under the ground would see below them.</summary>
    private static void OverGround(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float Radius = 0.3f, Gap = 0.02f, MostOverGround = 2;
        var named = $"{what}, a shiny ball over the ground in the shade";
        if (Skipped(named)) return;
        using var stage = SunlitStage(graphics, files, path);
        foreach (var chunk in stage.World.Entities.Query<GlobalIllumination3D>()) chunk.Column<GlobalIllumination3D>(0)[0].Reflections = false;
        stage.Place(stage.Mesh("roof", Mesh3D.Box(new Vector3(14, 0.2f, 14), Lighting.Matte(stage, "roof", new Vector4(WallColour, 1)))), new Vector3(0, 3, -2));
        var place = new Vector3(0, Radius + Gap, -2);
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, material: Metal(stage, 0.3f))), place);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0.3f, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.05f, -1)) };
        var picture = Inspect(stage, named, folder, "mirror-over-ground", check);
        var under = place + Vector3.Normalize(new Vector3(0, -1, 0.6f)) * Radius;
        var ball = Around(stage, picture, stage.PixelOf(under), 1);
        var ground = Around(stage, picture, stage.PixelOf(new Vector3(0.6f, 0, -1.6f)), 1);
        check(ground > 0 && Limit.Below(ball / ground, MostOverGround), $"{named}: under it, it is no brighter than what it is over ({ball:F1} nits, the ground {ground:F1})");
    }

    /// <summary>Glowing bars over a mirror floor, two half-sized texels thick and a pixel thick: they are drawn steady
    /// and whole, and how much of each shows in the mirror is said, not checked. The screen traces its reflections at
    /// half size, and a bar under a few of its texels thick shows in the mirror in pieces, the field too coarse to fill
    /// them.</summary>
    private static void ThinBars(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        foreach (var thickness in (ReadOnlySpan<float>)[0.08f, 0.03f])
        {
            using var stage = MirrorStage(graphics, files, path);
            stage.Place(stage.Mesh("mirror", Mesh3D.Plane(40, Metal(stage, MirrorRoughness))), Vector3.Zero);
            var bars = new List<Vector3>();
            for (var bar = -3; bar <= 3; bar++)
            {
                var place = new Vector3(bar * 0.4f, 0.8f, -4);
                stage.Place(stage.Mesh("bar", Mesh3D.Box(new Vector3(thickness, 1.2f, thickness), Glow(stage))), place);
                bars.Add(place);
            }
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.2f, 1) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.25f, -1)) };
            var named = $"{what}, glowing bars {thickness * 100:0} cm thick over a mirror floor";
            var picture = Inspect(stage, named, folder, $"mirror-bars-{thickness * 100:0}", check);
            var shown = bars.Select(bar => Brightest(stage, picture, stage.PixelOf(bar with { Y = -bar.Y }))).ToArray();
            var direct = bars.Select(bar => Brightest(stage, picture, stage.PixelOf(bar))).ToArray();
            var ratio = shown.Zip(direct, (mirrored, seen) => mirrored / MathF.Max(seen, 1e-3f)).Min();
            Console.WriteLine($"  {named}: each shows in it in pieces, {ratio:P0} of its light at the least where it is read");
        }
    }

    /// <summary>The floor's roughness from a mirror's to fully rough, through the screen's cut-over to the probes: the
    /// box's reflection only spreads and dims as it grows, and fades from the screen's to the probes' over the
    /// roughness the screen lets go of, no step of roughness across it losing more than a share of what the screen
    /// showed where the fade began. Past the cut-over the probes hold the box's light weighed by the cosine, far less
    /// than a glossy highlight of it: said, not checked.</summary>
    private static void Roughness(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        var settings = new GlobalIllumination3D();
        var (roughest, fadeFrom) = (settings.MaxReflectionRoughness, settings.MaxReflectionRoughness * 0.75f);
        var roughness = new List<float> { 0.02f, 0.1f, 0.2f, 0.3f };
        for (var step = 0; step <= FadeSteps + 1; step++) roughness.Add(fadeFrom + (roughest - fadeFrom) * step / FadeSteps);
        roughness.AddRange([0.8f, 1]);
        var light = new float[roughness.Count];
        for (var at = 0; at < roughness.Count; at++)
        {
            using var stage = MirrorStage(graphics, files, path);
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Metal(stage, roughness[at]))), Vector3.Zero);
            stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Glow(stage))), new Vector3(0, 1, -4));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 3) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -6)) };
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            // A few frames' light: a frame's alone holds the glossy lobe's noise, which the steps would be read off.
            var reflected = stage.PixelOf(new Vector3(0, -1, -4));
            for (var frame = 0; frame < FadeFramesAveraged; frame++) light[at] += Around(stage, target.Draw(1), reflected, 8) / FadeFramesAveraged;
        }
        Console.WriteLine($"  {what}, the box in a floor of each roughness: {string.Join(", ", roughness.Select((rough, at) => $"{rough:0.000} {light[at]:0.0}"))} nits");
        var first = roughness.IndexOf(fadeFrom);
        var worstStep = 0f;
        for (var at = first + 1; at <= first + FadeSteps + 1; at++) worstStep = MathF.Max(worstStep, MathF.Abs(light[at] - light[at - 1]) / MathF.Max(light[first], 1e-3f));
        check(Limit.AtMost(worstStep, MostFadeStep),
            $"{what}, the box in a floor of each roughness: the screen's reflection fades into the probes' with no step ({worstStep:P0} of the light where the fade begins, at most, in a {FadeSteps}th of the fade)");
    }

    /// <summary>A see-through glowing box and a glowing one over a mirror floor: the glowing one shows as bright as it
    /// is; the see-through one's reflection is said, whatever it is.</summary>
    private static void Kinds(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        using var stage = MirrorStage(graphics, files, path);
        stage.Place(stage.Mesh("mirror", Mesh3D.Plane(40, Metal(stage, MirrorRoughness))), Vector3.Zero);
        var (solid, clear) = (new Vector3(-1, 1, -4), new Vector3(1, 1, -4));
        stage.Place(stage.Mesh("solid", Mesh3D.Box(new Vector3(0.8f), Glow(stage))), solid);
        stage.Place(stage.Mesh("clear", Mesh3D.Box(new Vector3(0.8f), Glow(stage, 0.5f))), clear);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 3) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -6)) };
        var picture = Inspect(stage, $"{what}, a glowing and a see-through box over a mirror floor", folder, "mirror-kinds", check);
        var solidShown = Around(stage, picture, stage.PixelOf(solid with { Y = -solid.Y }), 2);
        var clearSeen = Around(stage, picture, stage.PixelOf(clear), 2);
        var clearShown = Around(stage, picture, stage.PixelOf(clear with { Y = -clear.Y }), 2);
        check(Limit.AtLeast(solidShown, LeastReflected * GlowNits), $"{what}, a glowing box over a mirror floor: it shows as bright as it is ({solidShown:F1} nits of {GlowNits})");
        Console.WriteLine($"  {what}, a see-through glowing box over a mirror floor: {clearSeen:F1} nits seen, {clearShown:F1} in the mirror");
    }

    /// <summary>The figure FLUXION_TEST_VRM names, bent by its bones at rest, standing on a mirror floor lit by a sun from
    /// the camera's side, with no sky, seen whole with its reflection: whole and still, drawn by its toon materials and
    /// lit as plain ones; lit as plain ones, the mirror brings as much of the light the figure brings above the floor as
    /// a mirror keeps (both stand against black). A toon surface takes its own tone curve where it is seen and the
    /// mirror's where it is reflected, so drawn by its toon materials the two are only told. A bent mesh is not in the
    /// distance field, so the screen alone reflects it.</summary>
    private static void FigureInMirror(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float SunLux = 300;
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } file || !File.Exists(file))
        {
            Console.WriteLine($"  {what}: no figure named by FLUXION_TEST_VRM, none stood on the mirror");
            return;
        }
        using var model = ImportedModel.Read(File.ReadAllBytes(file));
        var floorRow = 0;
        float[] Drawn(bool figure, bool toon)
        {
            using var stage = MirrorStage(graphics, files, path);
            stage.Place(stage.Mesh("mirror", Mesh3D.Plane(40, Metal(stage, MirrorRoughness))), Vector3.Zero);
            stage.World.Spawn(Transform3D.At(0, 10, 10) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -1)) }, new DirectionalLight3D { Illuminance = SunLux });
            if (figure)
            {
                var spawned = new Models.Spawned();
                Models.Spawn(stage, model, "figure", spawned);
                foreach (var (entity, rest) in spawned.Skinned) rest.CopyTo(stage.Deformations.Bones(entity.Id, rest.Length));
                if (!toon)
                    foreach (var handle in spawned.Meshes)
                        foreach (var surface in stage.Resources.Get(handle)!.Surfaces)
                            if (stage.Resources.Get(surface.Material) is { } material)
                            {
                                material.Unlit = false;
                                material.Toon = null;
                                material.Changed();
                            }
            }
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0.5f, 6) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -6)) };
            floorRow = stage.PixelOf(Vector3.Zero).Y;
            if (figure)
                return Inspect(stage, $"{what}, a bent figure standing on a mirror floor, {(toon ? "as its toon materials say" : "lit as plain materials")}", folder,
                    $"mirror-figure-{(toon ? "toon" : "plain")}", check);
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            return target.Draw(1);
        }
        var bare = Drawn(false, false);
        var width = (int)graphics.Width;
        foreach (var toon in (ReadOnlySpan<bool>)[false, true])
        {
            var standing = Drawn(true, toon);
            var (above, below) = (0.0, 0.0);
            for (var at = 0; at < standing.Length / 4; at++)
            {
                var change = Math.Abs(GlobalIllumination.Luminance(standing, at * 4) - GlobalIllumination.Luminance(bare, at * 4));
                if (at / width < floorRow) above += change;
                else below += change;
            }
            var share = below / Math.Max(above, 1e-9);
            if (toon)
                Console.WriteLine($"  {what}, a bent figure standing on a mirror floor, as its toon materials say: {share:P0} of the light it brings above the floor is in the mirror");
            else
                check(Limit.AtLeast(share, LeastReflected), $"{what}, a bent figure standing on a mirror floor, lit as plain materials: it shows in the mirror ({share:P0} of the light it brings above the floor is in the mirror)");
        }
    }

    /// <summary>The camera sweeps fast across a mirror floor with boxes over it: every frame is whole, and the boxes'
    /// reflections hold their light as they cross the picture.</summary>
    private static void FastCamera(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        using var stage = MirrorStage(graphics, files, path);
        stage.Place(stage.Mesh("mirror", Mesh3D.Plane(80, Metal(stage, MirrorRoughness))), Vector3.Zero);
        var boxes = new List<Vector3>();
        for (var box = -6; box <= 6; box++)
        {
            boxes.Add(new Vector3(box * 1.5f, 0.8f, -5));
            stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(0.5f), Glow(stage))), boxes[^1]);
        }
        Look(stage, new Vector3(-6, 1.2f, 1), new Vector3(-6, 0.4f, -5));
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        var (least, finite, sparks) = (float.MaxValue, true, 0);
        for (var frame = 0; frame < 60; frame++)
        {
            var x = -6 + frame * 0.2f;
            Look(stage, new Vector3(x, 1.2f, 1), new Vector3(x, 0.4f, -5));
            var picture = target.Draw(1);
            finite &= Lighting.Finite(picture);
            sparks = Math.Max(sparks, Sparks(picture, (int)graphics.Width, (int)graphics.Height).Count);
            if (frame < 4) continue;
            foreach (var box in boxes)
            {
                var seen = stage.PixelOf(box with { Y = -box.Y });
                if (OnPicture(stage, seen, 16)) least = MathF.Min(least, Around(stage, picture, seen, 1) / GlowNits);
            }
        }
        check(finite, $"{what}, the camera sweeping fast over a mirror floor: no NaN and nothing infinite");
        check(Limit.AtLeast(least, LeastReflected) && Limit.AtMost(sparks, 2), $"{what}, the camera sweeping fast over a mirror floor: the boxes' reflections keep {least:P0} of their light at the least, {sparks} lone bright pixels");
    }

    /// <summary>A wall in front of the box over a mirror floor slides away: what it uncovers in the mirror comes within
    /// a few frames, as if the wall had never been there.</summary>
    private static void Uncovered(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        float[] Steady(bool covered, out Stage kept, out Entity wall)
        {
            var stage = MirrorStage(graphics, files, path);
            stage.Place(stage.Mesh("mirror", Mesh3D.Plane(40, Metal(stage, MirrorRoughness))), Vector3.Zero);
            stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Glow(stage))), new Vector3(0, 1, -5));
            wall = stage.Place(stage.Mesh("cover", Mesh3D.Box(new Vector3(3, 2.5f, 0.2f), Lighting.Matte(stage, "cover", new Vector4(0.3f, 0.3f, 0.3f, 1)))),
                new Vector3(covered ? 0 : 8, 1.25f, -3));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 3) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -6)) };
            kept = stage;
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            return target.Draw(1);
        }
        var goal = Steady(false, out var open, out _);
        open.Dispose();
        Steady(true, out var stage, out var cover);
        using (stage)
        {
            using var target = new Target(stage);
            cover.Get<Transform3D>().Value.Position = new Vector3(8, 1.25f, -3);
            var frames = 0;
            float[] last;
            do last = target.Draw(1);
            while (++frames < MostSettleFrames && Change(last, goal) > Settled);
            check(Limit.Below(frames, MostSettleFrames), $"{what}, a wall slid from before the box over a mirror floor: what it uncovers comes within {frames} frames ({Change(last, goal):P1} off)");
        }
    }
}
