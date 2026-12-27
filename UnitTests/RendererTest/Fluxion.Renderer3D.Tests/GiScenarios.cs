// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The light from everywhere and its reflections in many places and from many views: a house with thick
/// walls, a window, a door, a table and a balcony outside, under a sun and a bright sky, looked at from below, along,
/// straight down, rolled, through narrow and wide lenses, against a wall and after a jump; each picture checked for
/// what is not a number, for lone bright pixels, and for holding still from one frame to the next.</summary>
static partial class GiScenarios
{
    /// <summary>The house's inside, its walls' thickness, the window and the door.</summary>
    private const float Width = 6, Height = 3, Depth = 9, Wall = 0.2f;
    private const float WindowLow = 1, WindowHigh = 2, WindowHalf = 1, DoorHalf = 0.6f, DoorHigh = 2.2f;
    private const float SunLux = 100_000, SkyNits = 8000, Reflectance = 0.6f, GroundReflectance = 0.4f;
    private const float ScRgbWhite = 80;
    private const int Settling = 160;

    /// <summary>Whether FLUXION_GI_ONLY names some of the scenarios, a part of each name between bars, and this one is not
    /// among them.</summary>
    private static bool Skipped(string name) =>
        Environment.GetEnvironmentVariable("FLUXION_GI_ONLY") is { Length: > 0 } only
        && !only.Split('|').Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));
    /// <summary>How much brighter than all its neighbours a pixel must be to be a lone bright one, the least it must be
    /// of the picture's 99th percentile to count, and the share of the pixels that may be.</summary>
    private const float SparkRatio = 4, SparkFloor = 0.25f, MostSparks = 0.0002f;
    /// <summary>How far apart, in the normals view's colour, a pixel's surface must face from each of its neighbours' to
    /// be a lone pixel of geometry: about twelve degrees.</summary>
    private const float ApartFacing = 0.1f;
    /// <summary>The pixels whose surface, in the normals view (its own normal, no normal map, unlit), faces apart from all
    /// eight of their neighbours': a part thinner than a pixel, drawn as dots with no antialiasing, a chair's leg or a
    /// rail, whose light stands alone however it is lit.</summary>
    private static bool[] Apart(float[] normals, int width, int height)
    {
        var apart = new bool[width * height];
        for (var y = 1; y < height - 1; y++)
            for (var x = 1; x < width - 1; x++)
            {
                var (at, alone) = ((y * width + x) * 4, true);
                for (var dy = -1; dy <= 1 && alone; dy++)
                    for (var dx = -1; dx <= 1 && alone; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var there = ((y + dy) * width + x + dx) * 4;
                        alone = MathF.Max(MathF.Abs(normals[at] - normals[there]), MathF.Max(MathF.Abs(normals[at + 1] - normals[there + 1]),
                            MathF.Abs(normals[at + 2] - normals[there + 2]))) > ApartFacing;
                    }
                apart[y * width + x] = alone;
            }
        return apart;
    }

    /// <summary>How much of a still picture's light may change from one frame to the next.</summary>
    private const float MostFlicker = 0.015f;
    /// <summary>The steps from frame to frame a still picture is watched over.</summary>
    private const int WatchedSteps = 24;

    /// <summary>What a scenario's house holds that it moves.</summary>
    private sealed record House(Stage Stage, Entity Door, Entity Sun);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string? only)
    {
        if (only is null or "views") Views(graphics, files, path, folder, check);
        if (only is null or "light") Light(graphics, files, path, folder, check);
        if (only is null or "mirrors") Mirrors(graphics, files, path, folder, check);
        if (only is null or "robust") Robust(graphics, files, path, folder, check);
        if (only is null or "moving") Moving(graphics, files, path, folder, check);
        if (only is null or "scenes") Scenes(graphics, files, path, folder, check);
    }

    private static readonly Vector3 WallColour = new(Reflectance), GroundColour = new(GroundReflectance), WoodColour = new(0.45f, 0.3f, 0.2f);
    private static readonly Vector3 SunWay = Vector3.Normalize(new Vector3(-0.6f, -0.55f, -0.25f));

    /// <summary>The house's slabs: the ground, its floor, ceiling and walls round the window and the door, a table, and
    /// a balcony outside the door on two posts; the door itself, shut, last.</summary>
    private static Slab[] HouseSlabs(bool shutters = false)
    {
        var (x, z) = (Width / 2, Depth / 2);
        var slabs = new List<Slab>
        {
            new("ground", new(-20, -0.21f, -20), new(20, -0.01f, 20), GroundColour),
            new("floor", new(-x - Wall, -Wall, -z - Wall), new(x + Wall, 0, z + Wall), WallColour),
            new("ceiling", new(-x - Wall, Height, -z - Wall), new(x + Wall, Height + Wall, z + Wall), WallColour),
            new("left wall", new(-x - Wall, 0, -z - Wall), new(-x, Height, z + Wall), WallColour),
            new("under the window", new(x, 0, -z - Wall), new(x + Wall, WindowLow, z + Wall), WallColour),
            new("over the window", new(x, WindowHigh, -z - Wall), new(x + Wall, Height, z + Wall), WallColour),
            new("before the window", new(x, WindowLow, -z - Wall), new(x + Wall, WindowHigh, -WindowHalf), WallColour),
            new("after the window", new(x, WindowLow, WindowHalf), new(x + Wall, WindowHigh, z + Wall), WallColour),
            new("back wall", new(-x, 0, -z - Wall), new(x, Height, -z), WallColour),
            new("left of the door", new(-x, 0, z), new(-DoorHalf, Height, z + Wall), WallColour),
            new("right of the door", new(DoorHalf, 0, z), new(x, Height, z + Wall), WallColour),
            new("over the door", new(-DoorHalf, DoorHigh, z), new(DoorHalf, Height, z + Wall), WallColour),
            new("table top", new(-0.8f, 0.72f, -1.45f), new(0.8f, 0.78f, -0.55f), WoodColour),
            new("balcony", new(-1.5f, 2.5f, z + Wall), new(1.5f, 2.65f, z + Wall + 2), WallColour),
            new("left post", new(-1.45f, 0, z + Wall + 1.85f), new(-1.35f, 2.5f, z + Wall + 1.95f), WallColour),
            new("right post", new(1.35f, 0, z + Wall + 1.85f), new(1.45f, 2.5f, z + Wall + 1.95f), WallColour),
        };
        foreach (var (legX, legZ) in (ReadOnlySpan<(float, float)>)[(-0.75f, -1.4f), (0.75f, -1.4f), (-0.75f, -0.6f), (0.75f, -0.6f)])
            slabs.Add(new Slab($"leg {legX} {legZ}", new(legX - 0.03f, 0, legZ - 0.03f), new(legX + 0.03f, 0.72f, legZ + 0.03f), WoodColour));
        if (shutters) slabs.Add(new Slab("shutters", new(x + Wall, WindowLow - 0.1f, -WindowHalf - 0.1f), new(x + 2 * Wall, WindowHigh + 0.1f, WindowHalf + 0.1f), WoodColour));
        slabs.Add(new Slab("door", new(-DoorHalf, 0, z), new(DoorHalf, DoorHigh, z + Wall), WoodColour));
        return [.. slabs];
    }

    private static Lamp Sun(float lux) => new("SUN", new(0, 10, 0), SunWay, lux);

    /// <summary>The house in a world of its own: its slabs, the sun and the sky, and the lamps given; the door its own
    /// entity, to be moved.</summary>
    private static House Build(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float ev100, bool sun = true, float sky = SkyNits,
        bool screen = true, bool shutters = false, Lamp[]? lamps = null, float sunLux = SunLux)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = sky;
        var chosen = Environment.GetEnvironmentVariable("FLUXION_GI_SCREEN");
        if (chosen != "none") stage.World.Spawn(new GlobalIllumination3D
        {
            ScreenSpace = screen && chosen is null or "light", Reflections = screen && chosen is null or "reflections",
        });
        var looks = new Dictionary<Vector3, Handle<Material>>();
        Entity door = default;
        foreach (var slab in HouseSlabs(shutters))
        {
            if (!looks.TryGetValue(slab.Colour, out var look))
                looks[slab.Colour] = look = Lighting.Matte(stage, $"matte {looks.Count}", new Vector4(slab.Colour, 1));
            var placed = stage.Place(stage.Mesh(slab.Name, Mesh3D.Box(slab.High - slab.Low, look)), (slab.Low + slab.High) / 2);
            if (slab.Name == "door") door = placed;
        }
        foreach (var lamp in lamps ?? [])
            Light(stage, lamp);
        var sunEntity = stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(SunWay) },
            new DirectionalLight3D { Illuminance = sun ? sunLux : 0 }, new Shadow3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        return new House(stage, door, sunEntity);
    }

    private static Entity Light(Stage stage, Lamp lamp)
    {
        var placed = Transform3D.At(lamp.Place) with { Rotation = DarkAndBright.Facing(lamp.Forward) };
        return lamp.Kind switch
        {
            "SUN" => stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = lamp.Power, AngularSize = lamp.Angle }, new Shadow3D()),
            "POINT" => stage.World.Spawn(placed, new PointLight3D { Intensity = lamp.Power, Radius = lamp.Width, Range = 1000 }, new Shadow3D()),
            _ => stage.World.Spawn(placed, new AreaLight3D { Width = lamp.Width, Height = lamp.Height, Intensity = lamp.Power, Range = 1000 }, new Shadow3D()),
        };
    }

    private static void Look(Stage stage, Vector3 from, Vector3 at, float roll = 0) =>
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with
        {
            Rotation = DarkAndBright.Facing(at - from) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll),
        };

    /// <summary>The views: each settled, then checked.</summary>
    private static void Views(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var z = Depth / 2;
        (string Name, Vector3 From, Vector3 At, float Roll, float Lens, float Ev100)[] views =
        [
            ("from under the table, looking up at it", new(0.1f, 0.25f, -1), new(0.15f, 0.78f, -0.9f), 0, 60, 9),
            ("from under the balcony, looking up at it", new(0, 1.4f, z + 1.2f), new(0.1f, 2.5f, z + 1.6f), 0, 60, 12),
            ("along the floor at a grazing angle", new(2.8f, 0.04f, z - 0.3f), new(-3, 0, -z), 0, 60, 9),
            ("straight down on the floor", new(0.5f, 2.8f, 1), new(0.5f, 0, 1.01f), 0, 60, 9),
            ("rolled a quarter turn", new(0, 1.6f, z - 0.5f), new(0, 1.2f, -z), MathF.PI / 2, 60, 9),
            ("through a narrow lens at the window", new(-2.5f, 1.5f, 3), new(Width / 2, 1.5f, 0), 0, 8, 12),
            ("through a very wide lens", new(-2.5f, 1.5f, z - 0.5f), new(2.5f, 1, -z), 0, 130, 9),
            ("against the back wall", new(0, 1.5f, -z + 0.12f), new(0, 1.5f, -z - 1), 0, 60, 9),
            ("outside, at the house in the sun", new(8, 1.7f, 10), new(0, 1.5f, 0), 0, 60, 14),
        ];
        foreach (var (name, from, at, roll, lens, ev100) in views)
        {
            var house = Build(graphics, files, path, ev100);
            using var stage = house.Stage;
            ref var camera = ref stage.Camera.Get<Camera3D>().Value;
            camera.FieldOfView = lens * MathF.PI / 180;
            camera.Near = 0.05f;
            Look(stage, from, at, roll);
            Inspect(stage, $"{graphics.Device.Backend} {path}, the house {name}", folder, $"view-{Name(name)}", check);
        }
        Teleport(graphics, files, path, folder, check);
    }

    /// <summary>A jump from inside the house to outside it in one frame: the picture is near what it settles to at
    /// once, and nothing changes suddenly later.</summary>
    private static void Teleport(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var house = Build(graphics, files, path, 12);
        using var stage = house.Stage;
        Look(stage, new Vector3(-2, 1.6f, 3), new Vector3(2, 1, -3));
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        Look(stage, new Vector3(9, 1.7f, 9), new Vector3(0, 1.5f, 0));
        var frames = new List<float[]>();
        for (var frame = 0; frame < 90; frame++)
        {
            frames.Add(target.Draw(1));
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "jump" && frame < 12)
                Console.WriteLine($"  drawn {frame}: fields pending {stage.Renderer.Gi!.Fields.Pending}, waiting {stage.Renderer.Gi.Fields.Waiting}");
        }
        var settled = frames[^1];
        var first = Change(frames[1], settled);
        var sudden = 0f;
        for (var frame = 3; frame < frames.Count; frame++) sudden = MathF.Max(sudden, Change(frames[frame], frames[frame - 1]));
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "jump")
            for (var frame = 1; frame < frames.Count; frame++)
            {
                Console.WriteLine($"  frame {frame}: {Change(frames[frame], frames[frame - 1]):P2} from the last, {Change(frames[frame], settled):P2} from the settled");
                if (frame < 12) GlobalIllumination.Save(frames[frame], stage.Graphics.Width, stage.Graphics.Height, Path.Combine(folder, "gi", $"jump-{frame}.png"));
            }
        var what = $"{graphics.Device.Backend} {path}, a jump from inside the house to outside";
        check(Limit.Below(first, 0.25f), $"{what}: the second frame is near what it settles to ({first:P1} away)");
        check(Limit.Below(sudden, 0.05f), $"{what}: nothing changes suddenly after ({sudden:P1} at most between frames)");
    }

    private static string Name(string name) => string.Concat(name.Split(' ', ',').Where(word => word.Length > 0).Take(9).Select(word => word + "-")).TrimEnd('-');

    /// <summary>Draws a still view until it settles, saves it, and checks it.</summary>
    private static float[] Inspect(Stage stage, string what, string folder, string file, Action<bool, string> check, bool sparks = true)
    {
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        var picture = target.Draw(1);
        var next = target.Draw(1);
        GlobalIllumination.Save(picture, stage.Graphics.Width, stage.Graphics.Height, Path.Combine(folder, "gi", file + ".png"));
        check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
        var (count, share) = Sparks(picture, (int)stage.Graphics.Width, (int)stage.Graphics.Height);
        if (sparks) check(Limit.AtMost(share, MostSparks), $"{what}: no lone bright pixels ({count}, {share:P3} of them)");
        var flicker = Flicker(target, next, Change(next, picture));
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "probes" && stage.Renderer.Gi is { Active: true })
            GlobalIllumination.SayProbeStates(stage, what);
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "mean")
        {
            var (sum, frames) = (0.0, 240);
            for (var frame = 0; frame < frames; frame++)
            {
                var drawn = target.Draw(1);
                for (var at = 0; at < drawn.Length; at += 4) sum += GlobalIllumination.Luminance(drawn, at);
            }
            Console.WriteLine($"  {what}: {sum / frames / (picture.Length / 4):F4} on average over {frames} frames");
        }
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "flicker")
        {
            var difference = new float[picture.Length];
            var mean = 0f;
            for (var at = 0; at < picture.Length; at += 4) mean += GlobalIllumination.Luminance(picture, at) / (picture.Length / 4);
            for (var at = 0; at < picture.Length; at += 4)
            {
                var change = MathF.Abs(GlobalIllumination.Luminance(next, at) - GlobalIllumination.Luminance(picture, at)) / Math.Max(mean, 1e-9f) * 4 * ScRgbWhite;
                (difference[at], difference[at + 1], difference[at + 2], difference[at + 3]) = (change, change, change, 1);
            }
            GlobalIllumination.Save(difference, stage.Graphics.Width, stage.Graphics.Height, Path.Combine(folder, "gi", file + "-flicker.png"));
        }
        check(Limit.AtMost(flicker, MostFlicker), $"{what}: holds still from frame to frame ({flicker:P2} of its light changes)");
        return picture;
    }

    /// <summary>The pixels brighter than all eight of their neighbours by <see cref="SparkRatio"/> and not dim against
    /// the picture, or against <paramref name="whole"/> where it is a part of one; less those <paramref name="apart"/>
    /// says are lone pixels of geometry, counted on their own.</summary>
    private static (int Count, float Share) Sparks(float[] picture, int width, int height, float[]? whole = null) =>
        Sparks(picture, width, height, whole, null, out _);

    private static (int Count, float Share) Sparks(float[] picture, int width, int height, float[]? whole, bool[]? apart, out int setAside)
    {
        setAside = 0;
        var lights = new float[width * height];
        for (var at = 0; at < lights.Length; at++) lights[at] = GlobalIllumination.Luminance(picture, at * 4);
        var measured = whole ?? picture;
        var sorted = Enumerable.Range(0, lights.Length).Select(at => GlobalIllumination.Luminance(measured, at * 4)).Where(float.IsFinite).Order().ToArray();
        var floor = sorted.Length == 0 ? 0 : sorted[(int)(sorted.Length * 0.99f)] * SparkFloor;
        var count = 0;
        for (var y = 1; y < height - 1; y++)
            for (var x = 1; x < width - 1; x++)
            {
                var here = lights[y * width + x];
                if (here <= floor) continue;
                var brightest = 0f;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                        if (dx != 0 || dy != 0) brightest = MathF.Max(brightest, lights[(y + dy) * width + x + dx]);
                if (here > brightest * SparkRatio)
                {
                    if (apart is not null && apart[y * width + x])
                    {
                        setAside++;
                        continue;
                    }
                    count++;
                    if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "sparks")
                        Console.WriteLine($"    a lone bright pixel at ({x}, {y}): {here:G3}, its brightest neighbour {brightest:G3}");
                }
            }
        return (count, (float)count / (width * height));
    }

    /// <summary>The mean change of light between two pictures, as a share of the second's mean light.</summary>
    private static float Change(float[] picture, float[] against)
    {
        var (difference, sum) = (0.0, 0.0);
        for (var at = 0; at < picture.Length; at += 4)
        {
            var now = GlobalIllumination.Luminance(picture, at);
            var then = GlobalIllumination.Luminance(against, at);
            if (!float.IsFinite(now) || !float.IsFinite(then)) return float.PositiveInfinity;
            difference += MathF.Abs(now - then);
            sum += then;
        }
        return (float)(difference / Math.Max(sum, 1e-9));
    }

    /// <summary>How much of its light a still picture changes by from frame to frame, on average over
    /// <see cref="WatchedSteps"/>: two frames alone may be the one step a rare bright ray comes in, or miss it.</summary>
    private static float Flicker(Target target, float[] last, float first)
    {
        var sum = first;
        for (var step = 1; step < WatchedSteps; step++)
        {
            var drawn = target.Draw(1);
            sum += Change(drawn, last);
            last = drawn;
        }
        return sum / WatchedSteps;
    }

    /// <summary>A picture the stage draws into, as large as its device's.</summary>
    private sealed class Target : IDisposable
    {
        private readonly Stage _stage;
        private readonly Texture _texture;

        public Target(Stage stage, uint width = 0, uint height = 0)
        {
            _stage = stage;
            _texture = stage.Graphics.Device.CreateTexture(new TextureDesc
            {
                Width = width == 0 ? stage.Graphics.Width : width, Height = height == 0 ? stage.Graphics.Height : height, Format = Format.Rgba16Float,
                Usage = Usage.RenderTarget | Usage.Sampled,
            }, label: "scenario");
        }

        public float[] Draw(int frames) => _stage.DrawInto(_texture, frames);

        public void Dispose() => _stage.Graphics.Device.Destroy(_texture);
    }
}
