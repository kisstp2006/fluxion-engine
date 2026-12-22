// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The GPU's time the light from everywhere costs a frame at 1080p: Crytek Sponza under a high sun, from its
/// court, drawn with the probes, the field, the screen's light and its reflections, and drawn without them under the
/// sky's ambient light; the frames' medians apart, from the frame's first pass to its tone pass, against the budget,
/// and the median of each pass the GI adds or makes longer. A frame times only so many passes, so they are timed some at
/// a time, over runs of frames. Also how long each first frame takes, which makes its
/// pipelines: the one with the GI after the one without, so that only the GI's own are new (Direct3D 11's HLSL
/// compiler is slow).</summary>
static class GiBench
{
    /// <summary>The budget, in milliseconds.</summary>
    public const double Budget = 1.8;
    private const int SettleFrames = 240, Frames = 192, FramesPerRun = 48;
    private const int FirstTold = 4;
    private const float SunLux = 100_000, SkyNits = 8000, Ev100 = 12;
    /// <summary>The least a pass must lengthen by, in milliseconds, to be listed as the GI's.</summary>
    private const double Listed = 0.01;
    /// <summary>The longest a pass or a frame is believed to take, in milliseconds: past it the device's clock jumped
    /// (a Vega 10 on Direct3D 11 once gave a pass 1.8e13 ms), and the frame's sample is left out.</summary>
    private const double Believed = 1000;

    /// <summary>Times the GI and saves the frames timed, without it and with it, under <paramref name="folder"/>'s
    /// "gi" as "bench-{backend}-{path}-off.png" and "-on.png", the frame with it setting the white of both.</summary>
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, string label)
    {
        using var model = GiScenarios.ReadSponza(out var file);
        if (model is null)
        {
            Console.WriteLine($"{label}: no Sponza at {file}, the GI not timed");
            return;
        }
        var (off, frameOff, timedOff, leftOff) = Time(graphics, files, path, model, gi: false, out var firstOff, out var pictureOff);
        var (on, frameOn, timedOn, leftOn) = Time(graphics, files, path, model, gi: true, out var firstOn, out var pictureOn);
        var white = GlobalIllumination.White(pictureOn);
        foreach (var (picture, which) in (ReadOnlySpan<(float[], string)>)[(pictureOff, "off"), (pictureOn, "on")])
            GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", $"bench-{graphics.Device.Backend}-{path}-{which}.png".ToLowerInvariant()), white);
        Console.WriteLine($"{label}, the light from everywhere in Sponza: {frameOn - frameOff:F3} ms a frame (budget {Budget} ms; the frame {frameOn:F3} ms with it, {frameOff:F3} without)");
        Console.WriteLine($"    its passes timed: {Total(on) - Total(off):F3} ms ({timedOn} passes with it, {timedOff} without; frames left out, the clock jumping: {leftOn} and {leftOff})");
        Console.WriteLine($"    the first frame, its pipelines made: {firstOff:F1} s without it, then {firstOn:F1} s with it");
        foreach (var (pass, milliseconds) in on.OrderByDescending(pair => pair.Value))
        {
            var longer = milliseconds - off.GetValueOrDefault(pass);
            if (Math.Abs(longer) >= Listed) Console.WriteLine($"    {pass}: {milliseconds:F3} ms{(off.ContainsKey(pass) ? $" ({longer:F3} ms longer)" : "")}");
        }
    }

    private static double Total(Dictionary<string, double> passes) => passes.Values.Sum();

    /// <summary>Each pass's median over the frames, once the probes and the field have settled, the frame's, how many
    /// passes were timed and how many frames were left out; how long the first frame took in seconds, and a frame drawn
    /// after them.</summary>
    private static (Dictionary<string, double> Passes, double Frame, int Timed, int LeftOut) Time(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Fluxion.Import.ImportedModel model, bool gi, out double firstSeconds,
        out float[] picture)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        using var _ = stage;
        environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
        if (gi) stage.World.Spawn(new GlobalIllumination3D());
        Models.Spawn(stage, model, "sponza", new Models.Spawned());
        stage.World.Spawn(Transform3D.At(0, 30, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.25f, -1, 0.15f)) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        var (from, at) = (new Vector3(-9, 1.7f, 0), new Vector3(9, 3, 0));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        stage.Draw();
        firstSeconds = clock.Elapsed.TotalSeconds;
        if (gi) GlobalIllumination.AwaitFields(stage);
        for (var frame = 0; frame < SettleFrames; frame++) stage.Draw();
        stage.Renderer.ProfilePasses = true;
        var timings = new Dictionary<string, List<double>>();
        var (frames, leftOut) = (new List<double>(Frames), 0);
        for (var frame = 0; frame < Frames; frame++)
        {
            var run = frame / FramesPerRun;
            if (frame % FramesPerRun == 0) stage.Renderer.ProfiledPast = run * stage.Renderer.MostProfiledPasses;
            stage.Draw();
            var whole = stage.Renderer.ReadStats().FrameMilliseconds;
            // The first frames of a run may still tell of the passes timed before it.
            if (frame % FramesPerRun < FirstTold) continue;
            var passes = stage.Renderer.ReadPassTimings();
            if (whole <= 0 || whole > Believed || passes.Any(pass => pass.Milliseconds < 0 || pass.Milliseconds > Believed))
            {
                leftOut++;
                continue;
            }
            frames.Add(whole);
            foreach (var (pass, milliseconds) in passes)
            {
                if (!timings.TryGetValue(pass, out var list)) timings[pass] = list = [];
                list.Add(milliseconds);
            }
        }
        (stage.Renderer.ProfilePasses, stage.Renderer.ProfiledPast) = (false, 0);
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "the GI bench's picture");
        try
        {
            picture = stage.DrawInto(target);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
        return (timings.ToDictionary(pair => pair.Key, pair => Median(pair.Value)), Median(frames), timings.Count, leftOut);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values.Count == 0 ? 0 : values[values.Count / 2];
    }
}
