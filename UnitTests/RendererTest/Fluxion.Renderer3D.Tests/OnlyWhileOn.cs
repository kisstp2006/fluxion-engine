// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What an effect takes of a frame and of the card's memory, it takes only while it is on.</summary>
static class OnlyWhileOn
{
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        ExposurePasses(graphics, files, path, check);
        Textures(graphics, files, path, check);
        TimesOfPasses(graphics.Device, path, check);
    }

    /// <summary>The card tells of a frame a few frames late, when others with other passes were sent after it: what it tells is still said of the
    /// passes that frame had. A few frames are sent together before they are waited for.</summary>
    private static void TimesOfPasses(Device device, GeometryPath3D path, Action<bool, string> check)
    {
        const int Frames = 60, Side = 2048, Levels = 12, Heavy = 2, FirstMark = 1, Together = 4;
        const string Seldom = "seldom";
        var graph = new RenderGraph(device);
        var picture = device.CreateTexture(new TextureDesc { Width = Side, Height = Side, MipLevels = Levels, Format = Format.Rgba8Unorm, Usage = Usage.RenderTarget | Usage.Sampled });
        void Work(CommandList list) { for (var time = 0; time < Heavy; time++) list.GenerateMips(picture); }
        graph.AddPass("first", Work);
        var seldom = graph.AddPass(Seldom, static _ => { }).Index;
        graph.AddPass("last", Work);
        graph.Profile(FirstMark);
        graph.Compile();
        Span<byte> pixel = stackalloc byte[4];
        var (told, late, wrong) = (0, 0u, new List<string>());
        for (var frame = 0; frame < Frames; frame++)
        {
            graph.MarksAskedFor();
            if (device.TryGetTimings(out var timings) && graph.PassTimings(timings) is { Count: > 0 } passes)
            {
                told++;
                late = Math.Max(late, timings.FramesSince);
                var of = frame - 1 - (int)timings.FramesSince;
                string[] wanted = IsThere(of) ? ["first", Seldom, "last"] : ["first", "last"];
                var names = passes.Select(static pass => pass.Pass).ToArray();
                if (!names.SequenceEqual(wanted)) wrong.Add($"frame {of} as of {string.Join(", ", names)}");
            }
            graph.SetEnabled(seldom, IsThere(frame));
            graph.Execute();
            if (frame % Together == Together - 1) device.ReadTexture(picture, pixel, new Subresource(Levels - 1, 0));
        }
        graph.Dispose();
        device.Destroy(picture);
        check(wrong.Count == 0 && told > 0, $"{path}: the card's times are said of the passes of the frame they are from, {told} frames told of, up to {late} frames late{string.Concat(wrong.Select(static one => "; " + one))}");

        static bool IsThere(int frame) => frame % 3 == 0;
    }

    /// <summary>Everything that takes textures of its own, by name, and how a stage has it on and off.</summary>
    private static readonly (string Name, Action<Stage, Entity> TurnOn, Action<Stage, Entity> TurnOff)[] Effects =
    [
        ("nothing", (_, _) => { }, (_, _) => { }),
        ("temporal antialiasing", (stage, _) => stage.Camera.Get<Camera3D>().Value.Jitter = true, (stage, _) => stage.Camera.Get<Camera3D>().Value.Jitter = false),
        ("SMAA", (stage, _) => stage.Renderer.Antialiasing = Antialiasing3D.Smaa, (stage, _) => stage.Renderer.Antialiasing = Antialiasing3D.Temporal),
        ("glow", (_, environment) => environment.Get<Environment3D>().Value.Glow = true, (_, environment) => environment.Get<Environment3D>().Value.Glow = false),
        ("depth of field", (stage, _) => stage.Camera.Add(new DepthOfField3D { FocusDistance = 1 }), (stage, _) => stage.Camera.Remove<DepthOfField3D>()),
        ("motion blur", (stage, _) => stage.Camera.Add(new MotionBlur3D()), (stage, _) => stage.Camera.Remove<MotionBlur3D>()),
        ("picture passes", (stage, _) => stage.Camera.Add(PicturePassesOver.Inverting(stage.Resources)), (stage, _) => stage.Camera.Remove<PicturePasses3D>()),
    ];

    /// <summary>An effect turned on in a world being drawn has its textures made beside the frames, which go on without it until then, and
    /// shows what it shows where they are waited for; turned off, it has none.</summary>
    private static void Textures(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Frames = 8, MostFrames = 2000;
        using var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: 1 / 60f);
        environment.Get<Environment3D>().Value.Glow = false;
        var glow = stage.Resources.Add("glow", new Material { Name = "glow", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(5000), Specular = 0 });
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, glow)), Vector3.Zero, Quaternion.CreateFromYawPitchRoll(0.4f, 0.3f, 0.2f));
        var plain = stage.Draw(Frames);
        check(!stage.Renderer.EffectsHeld.Any(), $"{path}: with no effect on there are textures for none: {string.Join(", ", stage.Renderer.EffectsHeld)}");
        foreach (var (name, turnOn, turnOff) in Effects.Skip(1))
        {
            turnOn(stage, environment);
            var waited = stage.Draw(Frames);
            check(stage.Renderer.EffectsHeld.SequenceEqual([name]), $"{path}: with {name} on there are its textures alone: {string.Join(", ", stage.Renderer.EffectsHeld)}");
            turnOff(stage, environment);
            var after = stage.Draw(Frames);
            check(!stage.Renderer.EffectsHeld.Any() && Limit.AtMost(Pictures.Differing(after, plain), 0), $"{path}: with {name} off again there are none, and the picture is as before");
            SceneRenderer3D.Repeatable = false;
            try
            {
                turnOn(stage, environment);
                var frames = 0;
                while (!stage.Renderer.EffectsHeld.Contains(name) && frames++ < MostFrames) stage.Draw();
                var beside = stage.Draw(Frames);
                check(frames < MostFrames && Limit.AtMost(Pictures.Differing(beside, waited), MostApart), $"{path}: {name} made beside the frames shows the same, after {frames} without it");
                turnOff(stage, environment);
                stage.Draw();
            }
            finally
            {
                SceneRenderer3D.Repeatable = true;
            }
        }
    }

    /// <summary>How many pixels may differ where an effect begins at another frame of the jitter's cycle.</summary>
    private const int MostApart = 40;

    /// <summary>What a stage takes of the graphics cards' memory with each effect on, beyond what is there without one.</summary>
    public static void Memory(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        const int Frames = 8, Megabyte = 1 << 20;
        // The first is only there to have the device's own things made.
        foreach (var (name, turnOn, _) in Effects.Prepend(Effects[0]))
        {
            var before = GraphicsMemory.Used();
            using var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: 1 / 60f);
            environment.Get<Environment3D>().Value.Glow = false;
            stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("grey", new Vector4(0.5f, 0.5f, 0.5f, 1)))), Vector3.Zero);
            turnOn(stage, environment);
            for (var frame = 0; frame < Frames; frame++) stage.Draw();
            Console.WriteLine($"effectmemory {name}: {(GraphicsMemory.Used() - before) / (double)Megabyte:F0} MB");
        }
    }

    /// <summary>The meter runs where the exposure is metered, and local exposure's passes where it is on.</summary>
    private static void ExposurePasses(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        string[] passes = ["exposure histogram", "local exposure grid", "local exposure blur"];
        using var stage = Lighting.Lit(graphics, files, path, out _);
        foreach (var (name, exposure, wanted) in ((string, Exposure3D, bool[])[])
                 [("set by hand", Exposure3D.At(10), [false, false, false]), ("metered", new Exposure3D { Local = false }, [true, false, false]),
                  ("metered with local exposure", new Exposure3D(), [true, true, true]), ("set by hand with local exposure", Exposure3D.At(10) with { Local = true }, [false, true, true])])
        {
            stage.Camera.Get<Exposure3D>().Value = exposure;
            stage.Draw();
            var on = stage.Renderer.PassesOn.ToHashSet();
            for (var pass = 0; pass < passes.Length; pass++)
                check(on.Contains(passes[pass]) == wanted[pass], $"{path}: exposure {name}: the pass \"{passes[pass]}\" {(wanted[pass] ? "runs" : "does not run")}");
            check(on.Contains("adapt exposure"), $"{path}: exposure {name}: it is handed to the next frame");
        }
    }
}
