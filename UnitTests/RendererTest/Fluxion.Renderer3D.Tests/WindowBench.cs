// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Whole frames in a window of 1280 by 720 that does not wait for the screen, as a game shows them, beside the
/// graphics card's own time and the thread's: Crytek Sponza under a high sun with bulbs that glow, and a closed room of
/// polished and metal things under shadowed lamps. Each number is a low percentile, which other programs on the card
/// disturb the least, with the median and the late frames beside it. First a frame of each is saved, drawn while frames are
/// repeatable, for two builds to be held against each other.</summary>
static class WindowBench
{
    private const uint Width = 1280, Height = 720;
    private const int SettleFrames = 240, WarmFrames = 60, Frames = 600, CardFrames = 200, PassFrames = 60;
    /// <summary>The first frames after the passes timed are changed still tell of those before.</summary>
    private const int FramesOnTheWay = 6;
    /// <summary>The share of the frames that were faster than what is told: low, in the middle, and late.</summary>
    private const double Low = 0.1, Middle = 0.5, Late = 0.95;
    /// <summary>The passes told: those that take at least this long, in milliseconds.</summary>
    private const double Listed = 0.05;
    private const int BulbRows = 4, BulbsARow = 40;
    private const float SunLux = 100_000, SkyNits = 8000, SunnyEv100 = 12, RoomEv100 = 7, BulbNits = 20_000;
    private static readonly Vector3 RoomSize = new(12, 4, 8);

    public static void Run(GameFiles files, string folder, string? only)
    {
        using var context = Fluxion.Platform.Context.Create();
        var window = context.CreateWindow(new Fluxion.Platform.WindowOptions { Title = "Fluxion frames", Width = (int)Width, Height = (int)Height });
        GraphicsDevice.VerticalSync.Value = false;
        using var graphics = GraphicsDevice.ForWindow((nint)window.NativeHandle, Width, Height, Backend.D3D12);
        var path = (graphics.Device.Caps.Features & Features.MeshShaders) != 0 ? GeometryPath3D.MeshShaders : GeometryPath3D.Compute;
        if (only is null or "hall")
        {
            using var model = GiScenarios.ReadSponza(out var file);
            if (model is null) Console.WriteLine($"windowbench: no Sponza at {file}");
            else
            {
                using var stage = Lighting.Lit(graphics, files, path, out var environment);
                environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
                Hall(stage, model);
                Time(stage, context, "hall", folder);
            }
        }
        if (only is null or "room")
        {
            using var stage = Lighting.Lit(graphics, files, path, out _);
            Room(stage);
            stage.Renderer.Use(QualityPreset3D.Of(Quality3D.High));
            Time(stage, context, "room", folder);
        }
    }

    private static void Hall(Stage stage, Fluxion.Import.ImportedModel model)
    {
        Models.Spawn(stage, model, "sponza", new Models.Spawned());
        Bulbs(stage, new Vector3(0, 1.5f, 0), new Vector3(0.45f, 1, 2));
        stage.World.Spawn(Transform3D.At(0, 30, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.25f, -1, 0.15f)) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        Look(stage, new Vector3(-9, 1.7f, 0), new Vector3(9, 3, 0), SunnyEv100);
    }

    private static void Room(Stage stage)
    {
        const float WallThickness = 0.3f;
        Handle<Material> Of(string name, Vector3 colour, float roughness, float metallic) =>
            stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic });
        var (paint, tiles, steel) = (Of("paint", new Vector3(0.7f, 0.65f, 0.6f), 0.7f, 0), Of("tiles", new Vector3(0.1f, 0.1f, 0.12f), 0.15f, 0), Of("steel", new Vector3(0.8f), 0.2f, 1));
        void Box(string name, Vector3 size, Handle<Material> material, Vector3 at) => stage.Place(stage.Mesh(name, Mesh3D.Box(size, material)), at);
        Box("floor", new Vector3(RoomSize.X, WallThickness, RoomSize.Z), tiles, new Vector3(0, -WallThickness / 2, 0));
        Box("ceiling", new Vector3(RoomSize.X, WallThickness, RoomSize.Z), paint, new Vector3(0, RoomSize.Y + WallThickness / 2, 0));
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            Box($"long wall {side}", new Vector3(RoomSize.X, RoomSize.Y, WallThickness), steel, new Vector3(0, RoomSize.Y / 2, side * (RoomSize.Z + WallThickness) / 2));
            Box($"short wall {side}", new Vector3(WallThickness, RoomSize.Y, RoomSize.Z), paint, new Vector3(side * (RoomSize.X + WallThickness) / 2, RoomSize.Y / 2, 0));
        }
        const int Across = 8, Deep = 5, Lamps = 6;
        const float LampLumens = 2000, LampReach = 12, BallSize = 0.35f;
        var ball = stage.Mesh("ball", Mesh3D.Sphere(BallSize, 64, 32, steel));
        for (var at = 0; at < Across * Deep; at++) stage.Place(ball, new Vector3((at % Across - Across / 2 + 0.5f) * 1.3f, BallSize + at % 3 * 0.8f, (at / Across - Deep / 2) * 1.4f));
        for (var lamp = 0; lamp < Lamps; lamp++)
            stage.World.Spawn(Transform3D.At((lamp - (Lamps - 1) / 2f) * 1.8f, RoomSize.Y - 0.3f, lamp % 2 * 2 - 1) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                SpotLight3D.Of(LampLumens, MathF.PI / 3, LampReach), new Shadow3D());
        Bulbs(stage, new Vector3(0, 0.6f, 0), new Vector3(0.28f, 0.9f, 3.6f));
        Look(stage, new Vector3(-5.5f, 1.7f, 0.4f), new Vector3(4, 1, 0), RoomEv100);
    }

    /// <summary>Small glowing bulbs, in rows on both sides of the way through the middle.</summary>
    private static void Bulbs(Stage stage, Vector3 lowest, Vector3 apart)
    {
        const float Size = 0.06f;
        var glow = stage.Resources.Add("bulb", new Material { Name = "bulb", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(BulbNits), Specular = 0, Roughness = 1 });
        var bulb = stage.Mesh("bulb", Mesh3D.Box(new Vector3(Size), glow));
        for (var row = 0; row < BulbRows; row++)
            for (var one = 0; one < BulbsARow; one++)
                stage.Place(bulb, lowest + new Vector3((one - BulbsARow / 2) * apart.X, row * apart.Y, (row % 2 == 0 ? 1 : -1) * apart.Z));
    }

    private static void Look(Stage stage, Vector3 from, Vector3 at, float ev100)
    {
        stage.World.Spawn(new GlobalIllumination3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(ev100);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
        stage.Camera.Get<Camera3D>().Value = stage.Lens with { Jitter = true };
    }

    private static void Time(Stage stage, Fluxion.Platform.Context context, string name, string folder)
    {
        var layer = new Clocked(stage.Renderer);
        void Frame()
        {
            context.Pump();
            stage.Graphics.DrawOnly(layer);
        }
        Frame();
        GlobalIllumination.AwaitFields(stage, Frame);
        for (var frame = 0; frame < SettleFrames; frame++) Frame();
        Save(stage, Path.Combine(folder, "window", $"{name}.png"));

        SceneRenderer3D.Repeatable = false;
        var (whole, card, thread) = (new List<double>(), new List<double>(), new List<double>());
        for (var frame = -WarmFrames; frame < Frames; frame++)
        {
            var started = Stopwatch.GetTimestamp();
            Frame();
            if (frame < 0) continue;
            thread.Add(layer.Milliseconds);
            whole.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        // Reading a frame's timings waits for the card, so the frames above are timed without it.
        for (var frame = 0; frame < CardFrames; frame++)
        {
            Frame();
            if (stage.Renderer.ReadStats().FrameMilliseconds is > 0 and var timed) card.Add(timed);
        }
        Console.WriteLine($"{name}: whole frame {Told(whole)}; card {Told(card)}; recording {Told(thread)}");

        stage.Renderer.ProfilePasses = true;
        var passes = new Dictionary<string, List<double>>();
        int most;
        do
        {
            most = 0;
            for (var frame = 0; frame < PassFrames; frame++)
            {
                Frame();
                stage.Renderer.ReadStats();
                if (frame < FramesOnTheWay) continue;
                var timed = stage.Renderer.ReadPassTimings();
                most = Math.Max(most, timed.Count);
                foreach (var (pass, milliseconds) in timed)
                {
                    if (!passes.TryGetValue(pass, out var list)) passes[pass] = list = [];
                    list.Add(milliseconds);
                }
            }
            stage.Renderer.ProfiledPast += most;
        }
        while (most == stage.Renderer.MostProfiledPasses);
        (stage.Renderer.ProfilePasses, stage.Renderer.ProfiledPast) = (false, 0);
        foreach (var (pass, times) in passes.OrderByDescending(pair => At(pair.Value, Low)))
            if (At(times, Low) >= Listed) Console.WriteLine($"    {name} {pass}: {At(times, Low):F3} ms");
        SceneRenderer3D.Repeatable = true;
    }

    /// <summary>A layer, and how long the thread took over its last frame.</summary>
    private sealed class Clocked(RenderLayer drawn) : RenderLayer
    {
        public double Milliseconds { get; private set; }
        public override int Order => drawn.Order;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            var started = Stopwatch.GetTimestamp();
            drawn.Render(graphics, target);
            Milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }

    private static string Told(List<double> times) => $"{At(times, Low):F2} ms (median {At(times, Middle):F2}, late {At(times, Late):F2})";

    private static double At(List<double> times, double share)
    {
        times.Sort();
        return times.Count == 0 ? 0 : times[(int)((times.Count - 1) * share)];
    }

    private static void Save(Stage stage, string path)
    {
        var target = stage.Graphics.Device.CreateTexture(new TextureDesc { Width = Width, Height = Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled });
        var picture = stage.DrawInto(target);
        stage.Graphics.Device.Destroy(target);
        Console.WriteLine($"{Path.GetFileNameWithoutExtension(path)}: the picture's bits {Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<float>(picture)))[..16]}");
        File.WriteAllBytes(Path.ChangeExtension(path, ".floats"), MemoryMarshal.AsBytes<float>(picture));
        GlobalIllumination.Save(picture, Width, Height, path, GlobalIllumination.White(picture));
    }
}
