// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>What the shadows of still things cost the graphics card while they are drawn anew: a yard of boxes under a sun, walked through and with
/// the sun turning, each pass of the shadows the fastest and the median, and the whole frame.</summary>
static class ShadowSteps
{
    private const int Side = 24, SettleFrames = 60, Frames = 150, FramesPerRun = 30, FirstTold = 8;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        foreach (var turning in (bool[])[false, true]) Walk(graphics, files, path, $"{label}, {(turning ? "the sun turning" : "walking")}", turning);
    }

    private static void Walk(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label, bool turning)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        var grey = Lighting.Matte(stage, "yard", new Vector4(0.6f, 0.6f, 0.6f, 1));
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(200, 0.2f, 200), grey)), new Vector3(0, -0.1f, 0));
        var box = stage.Mesh("box", Mesh3D.Box(new Vector3(1, 2, 1), grey));
        for (var at = 0; at < Side * Side; at++) stage.Place(box, new Vector3((at % Side - Side / 2) * 4 + 2, 1, (at / Side - Side / 2) * 4));
        var sun = stage.World.Spawn(new Transform3D { Rotation = DarkAndBright.Facing(new Vector3(0.3f, -0.8f, -0.4f)) }, new DirectionalLight3D { Illuminance = 20_000 }, new Shadow3D());
        var (frames, times) = (new List<double>(), new Dictionary<string, List<double>>());
        for (var frame = 0; frame < SettleFrames + Frames * 2; frame++)
        {
            var timed = frame - SettleFrames;
            stage.Renderer.ProfilePasses = timed >= Frames;
            // Only so many passes are timed in a frame: the later ones in later runs of frames.
            if (timed >= Frames) stage.Renderer.ProfiledPast = (timed - Frames) / FramesPerRun * stage.Renderer.MostProfiledPasses;
            if (turning) sun.Get<Transform3D>().Value.Rotation = DarkAndBright.Facing(new Vector3(0.3f + frame * 0.0005f, -0.8f, -0.4f));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.7f, 30 - frame * 0.1f);
            stage.Draw();
            var whole = stage.Renderer.ReadStats().FrameMilliseconds;
            if (timed is >= 0 and < Frames && whole > 0) frames.Add(whole);
            if (timed < Frames || timed % FramesPerRun < FirstTold) continue;
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
                if (pass.Contains("shadow", StringComparison.Ordinal))
                    (times.TryGetValue(pass, out var list) ? list : times[pass] = []).Add(milliseconds);
        }
        Console.WriteLine($"{label}: {Said(frames)} ms a frame, 0 MB");
        foreach (var (pass, list) in times) Console.WriteLine($"    {pass}: {Said(list)} ms");
        graphics.SaveCapture(Path.Combine(Path.GetTempPath(), "fluxion-renderer3d-tests", $"shadow-steps-{(turning ? "turning" : "walking")}-{graphics.Device.Backend}.png"));
    }

    private static string Said(List<double> times)
    {
        times.Sort();
        return times.Count == 0 ? "none" : $"{times[0]:F3} ({times[times.Count / 2]:F3})";
    }
}
