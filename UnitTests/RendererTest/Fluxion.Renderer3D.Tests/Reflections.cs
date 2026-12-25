// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What smooth surfaces reflect with the light from everywhere on: a glowing box in a mirror floor as bright
/// as the box, where the screen shows the box, where the box is above the screen's top and where it is behind the
/// camera and seen in a mirror wall (the distance field's, then); a rough floor reads the probes and shows no sparks;
/// and a still picture stays still from frame to frame.</summary>
static class Reflections
{
    /// <summary>The box's light, in nits, and the camera's exposure, which shows it below white.</summary>
    private const float GlowNits = 100, Ev100 = 7, ScRgbWhite = 80;
    /// <summary>How far a reflection may be from the box, as a share: the screen's from the frame before, the distance
    /// field's from a coarser box.</summary>
    private const float ScreenTolerance = 0.25f, FieldTolerance = 0.35f;
    /// <summary>The most a still picture's reflection may change from one frame to the next, as a share of its light.</summary>
    private const float Flicker = 0.03f;
    private const float Mirror = 0.02f, Rough = 0.8f, HalfRough = 0.42f;
    private const int Settling = 120;
    /// <summary>How far a pixel of a half rough floor may be from its neighbours' mean, and of a board's edge from the next, as a
    /// share of their light; and the pixels across the part of the picture each is looked for in.</summary>
    private const float MostGrain = 0.01f, MostDots = 0.01f;
    private const int GrainSide = 40, StepsSide = 60;
    private static readonly Vector3 Box = new(0, 1, -4);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{graphics.Device.Backend} {path}, reflections";
        var box = Floor(graphics, files, path, folder, Mirror, new Vector3(0, 1, 3), new Vector3(0, 0.5f, -3), "mirror-floor", out var seen, out var stable, out _);
        check(Limit.Below(MathF.Abs(seen / box - 1), ScreenTolerance), $"{what}: a mirror floor shows the box as bright as it is ({seen:0.0} nits, the box {box:0.0})");
        check(Limit.Below(stable, Flicker), $"{what}: the reflection holds still from frame to frame ({stable:0.000} of its light changes)");

        // Looking down steeply: the box is above the screen's top, its reflection near the top.
        Floor(graphics, files, path, folder, Mirror, new Vector3(0, 1, 3), new Vector3(0, 1 - 7 * MathF.Tan(0.7f), -4), "mirror-floor-box-above", out var above, out _, out var boxShown);
        check(!boxShown && Limit.Below(MathF.Abs(above / GlowNits - 1), FieldTolerance),
            $"{what}: with the box above the screen, the floor still shows it through the distance field ({above:0.0} nits, {GlowNits:0} given off{(boxShown ? ", but the box was on screen" : "")})");

        var behind = Wall(graphics, files, path, folder);
        check(Limit.Below(MathF.Abs(behind / GlowNits - 1), FieldTolerance), $"{what}: a mirror wall shows the box behind the camera ({behind:0.0} nits, {GlowNits:0} given off)");

        Floor(graphics, files, path, folder, Rough, new Vector3(0, 1, 3), new Vector3(0, 0.5f, -3), "rough-floor", out var rough, out _, out _, out var brightest);
        check(Limit.Above(rough, 0) && Limit.Below(rough, GlowNits) && Limit.AtMost(brightest, GlowNits * 1.05f),
            $"{what}: a rough floor takes the probes' light, with no sparks ({rough:0.00} nits under the box, the brightest {brightest:0.0})");

        foreach (var roughness in (ReadOnlySpan<float>)[Satin, HalfRough])
            foreach (var way in Enum.GetValues<Leaving>())
            {
                var left = Gone(graphics, files, path, roughness, way);
                check(Limit.AtMost(left, MostLeft), $"{what}: under a still camera nothing trails on a floor of roughness {roughness} when the light is {way} ({left:0.000} of it left after {FramesAfter} frames)");
            }

        var grain = Bars(graphics, files, path, folder);
        check(Limit.AtMost(grain, MostGrain), $"{what}: a half rough floor under bright bars shows no grain ({grain:0.000} of its light between neighbours)");

        var dots = Steps(graphics, files, path, folder);
        check(Limit.AtMost(dots, MostDots), $"{what}: the edges of boards standing a little before each other are even along their length ({dots:0.000} of their light from pixel to pixel)");
    }

    /// <summary>How rough a satin floor is; the frames after which what is gone is looked for; and the most of it that may be left.</summary>
    private const float Satin = 0.25f, MostLeft = 0.05f;
    private const int FramesAfter = 4;

    private enum Leaving { MovedAway, PutOut, TakenOut }

    /// <summary>The share of a glowing box's reflection that is left a few frames after it is gone, seen by a camera that never moved.</summary>
    private static float Gone(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float roughness, Leaving way)
    {
        using var stage = Scene(graphics, files, path);
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Smooth(stage, roughness))), Vector3.Zero);
        var glow = Glow(stage);
        var box = stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, glow)), Box);
        Vector3 eye = new(0, 1, 3), seen = new(0, 0.5f, -3);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(seen - eye) };
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "reflections");
        try
        {
            GlobalIllumination.AwaitFields(stage);
            var mirrored = stage.PixelOf(Box with { Y = -Box.Y });
            var before = Around(stage, stage.DrawInto(target, Settling), mirrored);
            if (way == Leaving.MovedAway) box.Get<Transform3D>().Value.Position = new Vector3(0, 1, 100);
            else if (way == Leaving.TakenOut) box.Despawn();
            else
            {
                var material = stage.Resources.Get(glow)!;
                material.Emission = Vector3.Zero;
                material.Changed();
            }
            return Around(stage, stage.DrawInto(target, FramesAfter), mirrored) / before;
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A half rough floor that reflects bars in the sun before a wall in the dark: how far its pixels are from
    /// their neighbours' mean, as a share of their light.</summary>
    private static float Bars(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder)
    {
        using var stage = Scene(graphics, files, path);
        Sun(stage);
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Smooth(stage, HalfRough))), Vector3.Zero);
        var bar = stage.Mesh("bar", Mesh3D.Box(new Vector3(0.3f, 2, 0.3f), Lighting.Matte(stage, "white", Vector4.One)));
        for (var at = -3; at <= 3; at++) stage.Place(bar, new Vector3(at, 1.2f, -3));
        Vector3 eye = new(0, 1.2f, 2), seen = new(0, 0, -1);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(seen - eye) };
        var picture = Draw(stage, folder, "half-rough-floor").First;
        var (width, middle) = ((int)stage.Graphics.Width, stage.PixelOf(seen));
        var (apart, light) = (0f, 0f);
        for (var y = middle.Y - GrainSide / 2; y < middle.Y + GrainSide / 2; y++)
            for (var x = middle.X - GrainSide / 2; x < middle.X + GrainSide / 2; x++)
            {
                float Lit(int across, int down) => GlobalIllumination.Luminance(picture, ((y + down) * width + x + across) * 4);
                (apart, light) = (apart + MathF.Abs(Lit(0, 0) - (Lit(-1, 0) + Lit(1, 0) + Lit(0, -1) + Lit(0, 1)) / 4), light + Lit(0, 0));
            }
        return apart / light;
    }

    /// <summary>Boards side by side, each second one a finger's breadth before the rest, as books stand on a shelf: the most
    /// a column of pixels along them changes from one to the next, as a share of its light.</summary>
    private static float Steps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder)
    {
        const float across = 0.2f, before = 0.015f;
        using var stage = Scene(graphics, files, path, GlowNits);
        var boards = new[] { 0.8f, 0.2f }.Select((grey, at) => stage.Mesh($"board {at}", Mesh3D.Box(new Vector3(across, 2, 0.2f), Lighting.Matte(stage, $"grey {at}", new Vector4(grey, grey, grey, 1))))).ToArray();
        for (var at = -6; at <= 6; at++) stage.Place(boards[at & 1], new Vector3(at * across, 1, (at & 1) * before));
        Vector3 eye = new(0.3f, 1, 2.2f), seen = new(0, 1, 0.1f);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(new Vector3(0, 0, -1)) };
        var picture = Draw(stage, folder, "steps").First;
        var (width, middle, most) = ((int)stage.Graphics.Width, stage.PixelOf(seen), 0f);
        for (var x = middle.X - StepsSide; x < middle.X + StepsSide; x++)
        {
            var (apart, light) = (0f, 0f);
            for (var y = middle.Y - StepsSide / 2; y < middle.Y + StepsSide / 2; y++)
            {
                var here = GlobalIllumination.Luminance(picture, (y * width + x) * 4);
                (apart, light) = (apart + MathF.Abs(here - GlobalIllumination.Luminance(picture, ((y + 1) * width + x) * 4)), light + here);
            }
            most = MathF.Max(most, apart / light);
        }
        return most;
    }

    private static void Sun(Stage stage) =>
        stage.World.Spawn(Transform3D.At(0, 5, 0) with { Rotation = DarkAndBright.Facing(new Vector3(-0.5f, -1, -1)) }, new DirectionalLight3D { Illuminance = GlowNits * MathF.PI });

    /// <summary>The box over a floor as rough as given, seen from <paramref name="from"/> toward <paramref name="at"/>:
    /// the box's nits (or nought where it is off screen), those of its reflection's middle, how much that changes over
    /// the next frame, and whether any of the box shows.</summary>
    private static float Floor(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, float roughness, Vector3 from, Vector3 at,
        string name, out float reflected, out float flicker, out bool boxShown) =>
        Floor(graphics, files, path, folder, roughness, from, at, name, out reflected, out flicker, out boxShown, out _);

    private static float Floor(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, float roughness, Vector3 from, Vector3 at,
        string name, out float reflected, out float flicker, out bool boxShown, out float brightest)
    {
        using var stage = Scene(graphics, files, path);
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Smooth(stage, roughness))), Vector3.Zero);
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Glow(stage))), Box);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
        var (first, second) = Draw(stage, folder, name);
        var mirrored = stage.PixelOf(Box with { Y = -Box.Y });
        reflected = Around(stage, first, mirrored);
        var top = stage.PixelOf(Box + new Vector3(0, -0.5f, 0.5f));
        boxShown = top.Y >= 0;
        flicker = Change(stage, first, second, mirrored);
        brightest = Percentile(stage, first, 0.999f);
        return boxShown ? Around(stage, first, stage.PixelOf(Box)) : 0;
    }

    /// <summary>A mirror wall ahead, the box behind the camera: its reflection's nits.</summary>
    private static float Wall(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder)
    {
        using var stage = Scene(graphics, files, path);
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, Lighting.Matte(stage, "floor", new Vector4(0.2f, 0.2f, 0.2f, 1)))), Vector3.Zero);
        const float WallAt = -5;
        stage.Place(stage.Mesh("mirror", Mesh3D.Plane(8, Smooth(stage, Mirror))), new Vector3(0, 2, WallAt), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
        var box = new Vector3(0, 1, 2);
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Glow(stage))), box);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitZ) };
        var (first, _) = Draw(stage, folder, "mirror-wall-box-behind");
        return Around(stage, first, stage.PixelOf(box with { Z = 2 * WallAt - box.Z }));
    }

    private static Stage Scene(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float ambient = 0)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        stage.World.Spawn(new GlobalIllumination3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        return stage;
    }

    private static Handle<Material> Glow(Stage stage) =>
        stage.Resources.Add("glow", new Material { Name = "glow", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(GlowNits), Specular = 0, Roughness = 1 });

    private static Handle<Material> Smooth(Stage stage, float roughness) =>
        stage.Resources.Add($"metal {roughness}", new Material { Name = $"metal {roughness}", Color = Vector4.One, Metallic = 1, Roughness = roughness });

    /// <summary>The picture once settled, and the one after it.</summary>
    private static (float[] First, float[] Second) Draw(Stage stage, string folder, string name)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "reflections");
        try
        {
            GlobalIllumination.AwaitFields(stage);
            var first = stage.DrawInto(target, Settling);
            var second = stage.DrawInto(target);
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "1") GlobalIllumination.Debug(stage);
            GlobalIllumination.Save(first, graphics.Width, graphics.Height, Path.Combine(folder, "gi", name + ".png"));
            return (first, second);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>The nits round a pixel, five by five; nought for one off the picture.</summary>
    private static float Around(Stage stage, float[] picture, (int X, int Y) at)
    {
        var (width, height) = ((int)stage.Graphics.Width, (int)stage.Graphics.Height);
        if (at.X < 0 || at.Y < 0 || at.X >= width || at.Y >= height) return 0;
        var (sum, count) = (0f, 0);
        for (var y = Math.Max(at.Y - 2, 0); y <= Math.Min(at.Y + 2, height - 1); y++)
            for (var x = Math.Max(at.X - 2, 0); x <= Math.Min(at.X + 2, width - 1); x++)
                (sum, count) = (sum + GlobalIllumination.Luminance(picture, (y * width + x) * 4), count + 1);
        return Nits(stage, sum / count);
    }

    /// <summary>How much the light round a pixel, sixteen by sixteen, changed between two pictures, as a share of it.</summary>
    private static float Change(Stage stage, float[] first, float[] second, (int X, int Y) at)
    {
        var (width, height) = ((int)stage.Graphics.Width, (int)stage.Graphics.Height);
        var (changed, light) = (0f, 0f);
        for (var y = Math.Clamp(at.Y - 8, 0, height - 1); y < Math.Clamp(at.Y + 8, 0, height); y++)
            for (var x = Math.Clamp(at.X - 8, 0, width - 1); x < Math.Clamp(at.X + 8, 0, width); x++)
            {
                var (before, after) = (GlobalIllumination.Luminance(first, (y * width + x) * 4), GlobalIllumination.Luminance(second, (y * width + x) * 4));
                (changed, light) = (changed + MathF.Abs(after - before), light + before);
            }
        return light > 0 ? changed / light : 0;
    }

    private static float Percentile(Stage stage, float[] picture, float share)
    {
        var lights = new float[picture.Length / 4];
        for (var at = 0; at < lights.Length; at++) lights[at] = GlobalIllumination.Luminance(picture, at * 4);
        Array.Sort(lights);
        return Nits(stage, lights[Math.Clamp((int)(share * lights.Length), 0, lights.Length - 1)]);
    }

    /// <summary>scRGB shows paper white as its nits over 80, and the camera shows 1.2 times two to the EV100 as white.</summary>
    private static float Nits(Stage stage, float value) => value * ScRgbWhite / stage.Renderer.PaperWhite * 1.2f * MathF.Pow(2, Ev100);
}
