// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>What a frame full of small triangles costs where nothing draws them but the corners written for each: a crowd of balls, of one
/// kind of material and of three, standing and moving. The graphics card's time over the frame and over the passes that write and read the
/// corners, the fastest and the median, and the cards' memory the renderer takes; and that of an empty world.</summary>
static class CornersBench
{
    private const int Across = 30, Down = 18, Deep = 1, SettleFrames = 30, Frames = 60;
    private const float Apart = 1.1f;
    private static readonly string[] Passes = ["cull meshlets", "emit clusters", "emit the hidden clusters", "prepass", "prepass of the hidden", "shade"];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        // The first is only there to have the device's own things made.
        Empty(graphics, files, path);
        Console.WriteLine($"{label}: an empty world takes {Empty(graphics, files, path):F0} MB of the cards' memory");
        foreach (var (name, kinds, moves) in ((string, int, bool)[])[("one kind standing", 1, false), ("three kinds standing", 3, false), ("three kinds moving", 3, true)])
            Crowd(graphics, files, path, $"{label}, {name}", kinds, moves);
    }

    private static double Megabytes(long before) => (GraphicsMemory.Used() - before) / (double)(1 << 20);

    private static double Empty(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var before = GraphicsMemory.Used();
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Draw(SettleFrames);
        return Megabytes(before);
    }

    private static void Crowd(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label, int kinds, bool moves)
    {
        var before = GraphicsMemory.Used();
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Scene.LodErrorPixels = 0.1f;
        stage.World.Spawn(new Transform3D { Rotation = Quaternion.CreateFromYawPitchRoll(0.5f, -0.7f, 0) }, new DirectionalLight3D { Illuminance = 5000 });
        Material[] looks =
        [
            new() { Name = "plain", Color = new Vector4(0.8f, 0.4f, 0.3f, 1) },
            new() { Name = "open", Color = new Vector4(0.3f, 0.8f, 0.4f, 1), OpenPbr = new OpenPbrSurface() },
            new() { Name = "coated", Color = new Vector4(0.3f, 0.4f, 0.8f, 1), Clearcoat = 1 },
        ];
        var balls = looks.Take(kinds).Select(look => stage.Mesh(look.Name, Mesh3D.Sphere(0.5f, 64, 32, stage.Resources.Add(look.Name, look)))).ToArray();
        var placed = new List<Entity>();
        for (var at = 0; at < Across * Down * Deep; at++)
        {
            var (across, down, deep) = (at % Across, at / Across % Down, at / (Across * Down));
            placed.Add(stage.Place(balls[(across + down + deep) % kinds], new Vector3((across - (Across - 1) / 2f) * Apart, (down - (Down - 1) / 2f) * Apart, -deep * 2 * Apart)));
        }
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, 18);
        void Draw(int frame)
        {
            if (moves)
                foreach (var ball in placed) ball.Get<Transform3D>().Value.Position.Y += frame % 2 == 0 ? 0.02f : -0.02f;
            stage.Draw();
        }
        for (var frame = 0; frame < SettleFrames; frame++) Draw(frame);
        var memory = Megabytes(before);
        var frames = new List<double>();
        for (var frame = 0; frame < Frames; frame++)
        {
            Draw(frame);
            if (stage.Renderer.ReadStats().FrameMilliseconds is > 0 and var whole) frames.Add(whole);
        }
        stage.Renderer.ProfilePasses = true;
        var times = Passes.ToDictionary(pass => pass, _ => new List<double>());
        for (var frame = 0; frame < Frames; frame++)
        {
            Draw(frame);
            stage.Renderer.ReadStats();
            if (frame < SettleFrames / 2) continue;
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
                if (times.TryGetValue(pass, out var of)) of.Add(milliseconds);
        }
        var stats = stage.Renderer.ReadStats();
        Console.WriteLine($"{label}: {Said(frames)} ms a frame, {memory:F0} MB; {stats.Clusters} meshlets, {stats.Triangles} triangles, overflow {stats.Overflow}");
        foreach (var pass in Passes) Console.WriteLine($"    {pass}: {Said(times[pass])} ms");
        graphics.SaveCapture(Path.Combine(Path.GetTempPath(), "fluxion-renderer3d-tests", $"corners-{kinds}-{(moves ? "moving" : "standing")}-{graphics.Device.Backend}.png"));
    }

    private static string Said(List<double> times)
    {
        times.Sort();
        return times.Count == 0 ? "none" : $"{times[0]:F3} ({times[times.Count / 2]:F3})";
    }
}
