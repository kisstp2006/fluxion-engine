// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The dark and bright matrix: a figure (the model FLUXION_TEST_VRM names, where it is set) in ten scenes from
/// noon to a candle in a black room, two of them with lamps' and a flashlight's beams in fog, each exposed automatically,
/// gathered with the camera jittered, and written both for an eight-bit screen and as scRGB. In each: no NaN or infinity
/// and no pixel far brighter than the scene; smooth gradients dithered rather than banded; a still picture still; no
/// trail behind a moving camera or light; and how much is crushed to black or clipped to white, measured.</summary>
static class DarkAndBright
{
    private const float FrameSeconds = 1f / 30;
    /// <summary>Frames for exposure to settle and the gathering to fill.</summary>
    private const int Settling = 60;
    /// <summary>How far above the scene's 99.5th percentile a pixel may be before it is a firefly.</summary>
    private const float FireflyRatio = 64;
    /// <summary>The longest a run of one value may be on average over a smooth gradient, dithered.</summary>
    private const float LongestMeanRun = 2.5f;
    private const float MostCrushed = 0.03f, MostClipped = 0.05f;
    /// <summary>How far past what settles around it a pixel may be just after a move: a tenth of white on an eight-bit
    /// screen, or a tenth of itself in scRGB, and of no less than this much light.</summary>
    private const float EightBitTrail = 25.5f, FloatTrail = 0.1f, LeastFloatTrailed = 0.05f;
    /// <summary>The share of the picture that may be so, past a toon character: a history left unclamped trails over a
    /// few times as much.</summary>
    private const float MostTrailing = 0.002f;
    /// <summary>The share of a toon character's own pixels that may be so, held apart from the rest: its own tone curve
    /// draws its darks darker than the world's, where what a move left shows more. The test avatar leaves at most 0.75 %
    /// on Direct3D 12, 0.82 % on Vulkan, 0.79 % on Direct3D 11 and 0.72 % on WARP, on both GPUs and paths; the plain figure
    /// 1.1 % on all in scRGB, where the flashlight's dust before its red coat is a hundredth of white behind.</summary>
    private const float MostTrailingOnToon = 0.012f;
    /// <summary>The room's inside, in metres, and its walls' colour.</summary>
    private const float RoomWidth = 6, RoomHeight = 3, RoomDepth = 9;
    private static readonly Vector3 WallColour = new(0.6f, 0.58f, 0.55f);
    /// <summary>The rooms' lights: a flashlight's and a candle's lumens, and a window of nits, so many metres across.</summary>
    private const float FlashlightLumens = 300, CandleLumens = 12, WindowNits = 20_000, WindowSide = 1.5f;

    private sealed record Scene(string Name, Action<Stage> Build, float Ambient, Vector3 AmbientColour, Vector4 Background, bool Room = false, bool Street = false,
                                float Fog = 0);

    private static readonly Scene[] Scenes =
    [
        new("noon sun", stage => Sun(stage, 100_000, new Vector3(1, 0.97f, 0.92f), 70), 8000, new Vector3(0.6f, 0.75f, 1), new Vector4(0.45f, 0.65f, 1, 1)),
        new("overcast", _ => { }, 3000, new Vector3(0.9f, 0.92f, 1), new Vector4(0.7f, 0.72f, 0.75f, 1)),
        new("golden hour", stage => Sun(stage, 4000, new Vector3(1, 0.6f, 0.3f), 6), 400, new Vector3(0.5f, 0.6f, 0.9f), new Vector4(0.9f, 0.55f, 0.35f, 1)),
        new("moonlit night", stage => Sun(stage, 0.3f, new Vector3(0.7f, 0.8f, 1), 40), 0.02f, new Vector3(0.5f, 0.6f, 1), new Vector4(0.005f, 0.007f, 0.015f, 1)),
        new("night street of lamps", Lamps, 0.01f, new Vector3(0.5f, 0.6f, 1), new Vector4(0.003f, 0.004f, 0.01f, 1), Street: true),
        new("dark room and a flashlight", Flashlight, Bounce(FlashlightLumens), Vector3.One, new Vector4(0, 0, 0, 1), Room: true),
        new("black room and a candle", Candle, Bounce(CandleLumens), new Vector3(1, 0.6f, 0.25f), new Vector4(0, 0, 0, 1), Room: true),
        // A side of a window: a Lambertian emitter sends pi times its nits a square metre.
        new("dark interior, bright window", Window, Bounce(MathF.PI * WindowNits * WindowSide * WindowSide), Vector3.One, new Vector4(0, 0, 0, 1), Room: true),
        new("foggy night", FoggyLamps, 0.05f, new Vector3(0.6f, 0.65f, 0.7f), new Vector4(0.02f, 0.022f, 0.025f, 1), Street: true, Fog: 0.04f),
        new("dusty room and a flashlight", DustyFlashlight, Bounce(FlashlightLumens), Vector3.One, new Vector4(0, 0, 0, 1), Room: true, Fog: 0.02f),
    ];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        using var avatar = Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is { Length: > 0 } model && File.Exists(model)
            ? ImportedModel.Read(File.ReadAllBytes(model)) : null;
        foreach (var scene in Scenes)
            foreach (var output in (Output3D[])[Output3D.Sdr, Output3D.ScRgb])
                Measure(graphics, files, path, folder, scene, output, avatar, check);
    }

    private static void Measure(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Scene scene, Output3D output, ImportedModel? avatar,
                                Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path, FrameSeconds);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D
        {
            AmbientIntensity = scene.Ambient, AmbientColor = new Color(scene.AmbientColour.X, scene.AmbientColour.Y, scene.AmbientColour.Z),
            Fog = scene.Fog > 0, FogDensity = scene.Fog,
        });
        stage.World.Spawn(new Background3D { Color = scene.Background });
        stage.Camera.Add(new Exposure3D { AdaptToBright = 6, AdaptToDark = 6 });
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, 0.05f, 200) with { Jitter = true };
        Look(stage, new Vector3(0.4f, 1.5f, 3.6f), new Vector3(0, 1.05f, 0));
        Set(stage, scene);
        var spawned = new Models.Spawned();
        if (avatar is not null) Models.Spawn(stage, avatar, "avatar", spawned);
        IReadOnlyList<Entity> character = avatar is not null ? spawned.Entities : Figure(stage);
        scene.Build(stage);
        stage.Renderer.Output = output;
        var what = $"{path}, {scene.Name}, {output}";
        var target = output == Output3D.Sdr ? default
            : graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "matrix");
        try
        {
            // The eight-bit picture as bytes, or scRGB's floats as their bits.
            byte[] Draw(int frames = 1) => target.IsNone ? stage.Draw(frames) : MemoryMarshal.AsBytes(stage.DrawInto(target, frames).AsSpan()).ToArray();
            var settled = Draw(Settling);
            var next = Draw();
            if (target.IsNone)
            {
                graphics.SaveCapture(Path.Combine(folder, "matrix", $"{graphics.Device.Backend}-{path}-{scene.Name}.png"));
                Eight(settled, next, graphics.Width, what, check);
            }
            else Floats(MemoryMarshal.Cast<byte, float>(settled).ToArray(), what, check);
            // The camera moves sideways for ten frames and stops; three frames on, the picture is what it settles to.
            var camera = stage.Camera.Get<Transform3D>();
            for (var frame = 0; frame < 10; frame++)
            {
                camera.Value.Position += new Vector3(0.04f, 0, 0);
                Draw();
            }
            var soon = Draw(3);
            var later = Draw(30);
            var toon = Covered(character, Draw, graphics.Width, graphics.Height, stage);
            var toonCount = toon.Count(covered => covered);
            var (trail, toonTrail) = Trailing(soon, later, graphics.Width, target.IsNone, toon);
            check(Limit.Below(trail, graphics.Width * graphics.Height * MostTrailing),
                  $"{what}: a moving camera leaves no trail ({trail} pixels past the toon character unlike three frames after it stops)");
            check(Limit.Below(toonTrail, toonCount * MostTrailingOnToon),
                  $"{what}: a moving camera leaves no trail on the toon character ({toonTrail} of its {toonCount} pixels unlike three frames after it stops)");
        }
        finally
        {
            if (!target.IsNone) graphics.Device.Destroy(target);
        }
    }

    /// <summary>Pixels of a picture whose green lies outside every green around them in the picture settled since,
    /// its pixel and the eight beside it, by more than a tenth of white on an eight-bit screen or a tenth of itself in
    /// scRGB: what a move left behind, and not an edge a little softer than it settles to. Those of the pixels held
    /// apart are counted apart.</summary>
    private static (int Others, int Apart) Trailing(byte[] picture, byte[] settled, uint width, bool eightBit, bool[] apart)
    {
        // Four bytes a pixel on an eight-bit screen, four floats in scRGB.
        var pixels = picture.Length / (eightBit ? 4 : 4 * sizeof(float));
        var height = pixels / (int)width;
        var floats = eightBit ? [] : MemoryMarshal.Cast<byte, float>(picture).ToArray();
        var after = eightBit ? [] : MemoryMarshal.Cast<byte, float>(settled).ToArray();
        Func<int, float> now = eightBit ? pixel => picture[pixel * 4 + 1] : pixel => floats[pixel * 4 + 1];
        Func<int, float> then = eightBit ? pixel => settled[pixel * 4 + 1] : pixel => after[pixel * 4 + 1];
        var (rest, held) = (0, 0);
        for (var at = 0; at < pixels; at++)
        {
            var (low, high) = Around(then, at, (int)width, height);
            var value = now(at);
            var allowed = eightBit ? EightBitTrail : FloatTrail * MathF.Max(MathF.Max(value, high), LeastFloatTrailed);
            if (value >= low - allowed && value <= high + allowed) continue;
            if (apart[at]) held++;
            else rest++;
        }
        return (rest, held);
    }

    /// <summary>A toon character's pixels and those beside them, which the jitter mixes its edges into: where the albedo
    /// view, which neither jitters nor lights, changes once the character is gone. It is gone after.</summary>
    private static bool[] Covered(IReadOnlyList<Entity> character, Func<int, byte[]> draw, uint width, uint height, Stage stage)
    {
        var scene = stage.World.ModuleOrAdd<Scene3D>();
        scene.DebugView = DebugView3D.Albedo;
        var with = draw(2);
        foreach (var entity in character) entity.Despawn();
        var without = draw(2);
        scene.DebugView = DebugView3D.None;
        var (wide, high) = ((int)width, (int)height);
        var size = with.Length / (wide * high);
        var covered = new bool[wide * high];
        for (var at = 0; at < covered.Length; at++)
        {
            if (with.AsSpan(at * size, size).SequenceEqual(without.AsSpan(at * size, size))) continue;
            var (x, y) = (at % wide, at / wide);
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                    if ((uint)(x + dx) < (uint)wide && (uint)(y + dy) < (uint)high) covered[(y + dy) * wide + x + dx] = true;
        }
        return covered;
    }

    /// <summary>The least and most of a value over a pixel and the eight beside it, within the picture.</summary>
    private static (float Low, float High) Around(Func<int, float> value, int at, int width, int height)
    {
        var (x, y) = (at % width, at / width);
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var near = Math.Max(y - 1, 0); near <= Math.Min(y + 1, height - 1); near++)
            for (var across = Math.Max(x - 1, 0); across <= Math.Min(x + 1, width - 1); across++)
            {
                var here = value(near * width + across);
                (low, high) = (MathF.Min(low, here), MathF.Max(high, here));
            }
        return (low, high);
    }

    /// <summary>The eight-bit checks: banding, stillness, black crush and clipping.</summary>
    private static void Eight(byte[] picture, byte[] next, uint width, string what, Action<bool, string> check)
    {
        var height = picture.Length / 4 / (int)width;
        var (runs, runPixels, gradient) = (0, 0, 0);
        for (var y = 0; y < height; y++)
        {
            int Value(int x) => picture[(y * (int)width + x) * 4 + 1];
            float Smoothed(int x)
            {
                var sum = 0f;
                for (var near = x - 4; near <= x + 4; near++) sum += Value(near);
                return sum / 9;
            }
            var runLength = 0;
            for (var x = 8; x < width - 8; x++)
            {
                var slope = MathF.Abs(Smoothed(x + 4) - Smoothed(x - 4)) / 8;
                var (low, high) = (255, 0);
                for (var near = x - 4; near <= x + 4; near++) (low, high) = (Math.Min(low, Value(near)), Math.Max(high, Value(near)));
                var smooth = slope is > 0.03f and < 0.3f && high - low <= 4 && high > 2;
                if (!smooth)
                {
                    if (runLength > 0) (runs, runPixels, runLength) = (runs + 1, runPixels + runLength, 0);
                    continue;
                }
                gradient++;
                if (runLength > 0 && Value(x) == Value(x - 1)) runLength++;
                else
                {
                    if (runLength > 0) (runs, runPixels) = (runs + 1, runPixels + runLength);
                    runLength = 1;
                }
            }
            if (runLength > 0) (runs, runPixels) = (runs + 1, runPixels + runLength);
        }
        var meanRun = runs == 0 ? 0 : (float)runPixels / runs;
        check(gradient < 200 || Limit.AtMost(meanRun, LongestMeanRun), $"{what}: smooth gradients are dithered, not banded (runs of {meanRun:0.00} over {gradient} pixels)");
        var (moved, crushed, clipped, covered) = (0, 0, 0, 0);
        for (var at = 0; at < picture.Length; at += 4)
        {
            if (Math.Abs(picture[at] - next[at]) > 6 || Math.Abs(picture[at + 1] - next[at + 1]) > 6 || Math.Abs(picture[at + 2] - next[at + 2]) > 6) moved++;
            var brightest = Math.Max(picture[at], Math.Max(picture[at + 1], picture[at + 2]));
            covered++;
            if (brightest <= 2) crushed++;
            if (picture[at] >= 253 && picture[at + 1] >= 253 && picture[at + 2] >= 253) clipped++;
        }
        check(Limit.Below(moved, covered / 200), $"{what}: a still picture stays still ({moved} pixels moved)");
        check(Limit.AtMost(crushed, covered * MostCrushed) && Limit.AtMost(clipped, covered * MostClipped),
              $"{what}: {100f * crushed / covered:0.0}% crushed to black and {100f * clipped / covered:0.0}% clipped to white");
    }

    /// <summary>The scRGB checks: every value a number, and none far above the scene's own brightness.</summary>
    private static void Floats(float[] picture, string what, Action<bool, string> check)
    {
        var lights = new float[picture.Length / 4];
        for (var at = 0; at < lights.Length; at++)
            lights[at] = 0.2126f * picture[at * 4] + 0.7152f * picture[at * 4 + 1] + 0.0722f * picture[at * 4 + 2];
        var sorted = lights.Where(float.IsFinite).Order().ToArray();
        var high = sorted[(int)(sorted.Length * 0.995f)];
        var brightest = sorted[^1];
        check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
        check(Limit.AtMost(brightest, MathF.Max(high, 1e-3f) * FireflyRatio), $"{what}: no fireflies (the brightest {brightest}, the 99.5th percentile {high})");
    }

    private static void Look(Stage stage, Vector3 from, Vector3 at)
    {
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = Facing(at - from) };
    }

    /// <summary>The rotation that turns -z toward <paramref name="forward"/>, y kept up.</summary>
    public static Quaternion Facing(Vector3 forward) =>
        Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(forward), MathF.Abs(Vector3.Normalize(forward).Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY));

    private static Handle<Material> Surface(Stage stage, string name, Vector3 colour, float roughness, bool doubleSided = false, float metallic = 0) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic, DoubleSided = doubleSided });

    private static Handle<Material> ToonLook(Stage stage, string name, Vector3 colour) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Toon = new ToonSurface { ShadeColor = colour * 0.6f } });

    /// <summary>The ground, a room around the figure or a street beside it, and a few things to light.</summary>
    private static void Set(Stage stage, Scene scene)
    {
        var ground = Surface(stage, "ground", new Vector3(0.25f, 0.24f, 0.22f), 0.8f);
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(80, ground)), Vector3.Zero);
        if (scene.Room)
        {
            var walls = Surface(stage, "walls", WallColour, 0.9f, doubleSided: true);
            stage.Place(stage.Mesh("room", Mesh3D.Box(new Vector3(RoomWidth, RoomHeight, RoomDepth), walls)), new Vector3(0, 1.49f, 0.5f));
        }
        if (scene.Street)
        {
            var houses = Surface(stage, "houses", new Vector3(0.4f, 0.35f, 0.3f), 0.85f);
            var house = stage.Mesh("house", Mesh3D.Box(new Vector3(4, 6, 6), houses));
            for (var at = -3; at <= 1; at++)
            {
                stage.Place(house, new Vector3(-5.5f, 3, at * 7));
                stage.Place(house, new Vector3(5.5f, 3, at * 7));
            }
        }
        var metal = Surface(stage, "metal", new Vector3(0.9f, 0.9f, 0.92f), 0.25f, metallic: 1);
        var paint = Surface(stage, "paint", new Vector3(0.1f, 0.25f, 0.6f), 0.4f);
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.35f, 48, 24, metal)), new Vector3(-1.2f, 0.35f, -0.5f));
        stage.Place(stage.Mesh("crate", Mesh3D.Box(new Vector3(0.7f), paint)), new Vector3(1.3f, 0.35f, -0.8f));
    }

    /// <summary>A figure of boxes and a ball, where there is no model, drawn in toon as an avatar's MToon is: the jitter
    /// moves its edges over what is behind, which takes the world's tone curve and not the toon one.</summary>
    private static Entity[] Figure(Stage stage)
    {
        var skin = ToonLook(stage, "skin", new Vector3(0.8f, 0.6f, 0.5f));
        var cloth = ToonLook(stage, "cloth", new Vector3(0.5f, 0.12f, 0.15f));
        var leg = stage.Mesh("leg", Mesh3D.Box(new Vector3(0.14f, 0.85f, 0.16f), cloth));
        return
        [
            stage.Place(stage.Mesh("head", Mesh3D.Sphere(0.12f, 32, 16, skin)), new Vector3(0, 1.6f, 0)),
            stage.Place(stage.Mesh("body", Mesh3D.Box(new Vector3(0.4f, 0.6f, 0.25f), cloth)), new Vector3(0, 1.15f, 0)),
            stage.Place(leg, new Vector3(-0.1f, 0.425f, 0)),
            stage.Place(leg, new Vector3(0.1f, 0.425f, 0)),
        ];
    }

    private static void Sun(Stage stage, float lux, Vector3 colour, float elevationDegrees)
    {
        var elevation = elevationDegrees * MathF.PI / 180;
        var forward = new Vector3(0.5f * MathF.Cos(elevation), -MathF.Sin(elevation), -0.85f * MathF.Cos(elevation));
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = Facing(forward) },
            new DirectionalLight3D { Illuminance = lux, Color = new Color(colour.X, colour.Y, colour.Z) });
    }

    private static void Lamps(Stage stage)
    {
        for (var at = -3; at <= 1; at++)
            foreach (var side in (float[])[-3, 3])
                stage.World.Spawn(Transform3D.At(side, 4, at * 7 + 2), new PointLight3D { Intensity = 8000, Color = new Color(1, 0.75f, 0.45f), Range = 25, Radius = 0.15f });
    }

    /// <summary>The street's lamps showing their light in the fog, two of them casting shadows through it.</summary>
    private static void FoggyLamps(Stage stage)
    {
        for (var at = -3; at <= 1; at++)
            foreach (var side in (float[])[-3, 3])
            {
                var lamp = stage.World.Spawn(Transform3D.At(side, 4, at * 7 + 2),
                    new PointLight3D { Intensity = 8000, Color = new Color(1, 0.75f, 0.45f), Range = 25, Radius = 0.15f, Volumetric = 1 });
                if (at >= 0) lamp.Add(new Shadow3D());
            }
    }

    /// <summary>The flashlight with its beam in the room's dust, marked as moving fast as one in a hand does.</summary>
    private static void DustyFlashlight(Stage stage) =>
        stage.World.Spawn(Transform3D.At(0.6f, 1.4f, 3) with { Rotation = Facing(new Vector3(-0.6f, -0.3f, -3)) },
            new SpotLight3D { Intensity = FlashlightLumens, Angle = 0.35f, Blend = 0.3f, Range = 20, Radius = 0.03f, Volumetric = 2, FastMoving = true });

    private static void Flashlight(Stage stage) =>
        stage.World.Spawn(Transform3D.At(0.6f, 1.4f, 3) with { Rotation = Facing(new Vector3(-0.6f, -0.3f, -3)) },
            new SpotLight3D { Intensity = FlashlightLumens, Angle = 0.35f, Blend = 0.3f, Range = 20, Radius = 0.03f });

    private static void Candle(Stage stage) =>
        stage.World.Spawn(Transform3D.At(0.5f, 1.0f, 0.6f), new PointLight3D { Intensity = CandleLumens, Color = new Color(1, 0.6f, 0.25f), Range = 8, Radius = 0.01f });

    /// <summary>A room's walls pass its light about until they soak it up. With no indirect light yet, what an
    /// integrating sphere would give them stands in as ambient light: the lights' flux times the walls' reflectance,
    /// over the room's area and the share of it they absorb.</summary>
    private static float Bounce(float lumens)
    {
        var area = 2 * (RoomWidth * RoomHeight + RoomWidth * RoomDepth + RoomHeight * RoomDepth);
        var reflectance = Vector3.Dot(WallColour, new Vector3(0.2126f, 0.7152f, 0.0722f));
        return lumens * reflectance / (area * (1 - reflectance));
    }

    /// <summary>A window on the back wall: a rectangle of 20 000 nits facing in, and a pane glowing as bright.</summary>
    private static void Window(Stage stage)
    {
        var pane = stage.Resources.Add("pane", new Material { Name = "pane", Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(WindowNits) });
        var place = new Vector3(1.2f, 1.6f, -3.95f);
        stage.Place(stage.Mesh("pane", Mesh3D.Plane(WindowSide, pane)), place, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
        stage.World.Spawn(Transform3D.At(place + new Vector3(0, 0, 0.02f)) with { Rotation = Facing(Vector3.UnitZ) },
            new AreaLight3D { Width = WindowSide, Height = WindowSide, Intensity = WindowNits, Unit = LightUnit3D.Nits, Range = 30 });
    }
}
