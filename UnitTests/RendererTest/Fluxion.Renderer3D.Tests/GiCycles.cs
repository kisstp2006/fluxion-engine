// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Rooms against Blender Cycles: matte boxes lit by a sun, a sky of one radiance, rectangles and what the boxes
/// give off, drawn by both exposed at one, and their light compared cell by cell. Cycles' pictures are made once, where
/// Blender is, and kept beside the tests' files by what the scene is.</summary>
static partial class GiScenarios
{
    private const int CyclesSamples = 1024, CyclesBounces = 16;
    /// <summary>The cells a picture is cut into across and down for the comparison.</summary>
    private const int CellsAcross = 8, CellsDown = 6;
    /// <summary>A cell is held to its light's share of the picture's mean light, no less than this share of it: a dim
    /// corner is measured against the room, not against itself.</summary>
    private const float CellFloor = 0.25f;

    private sealed record Slab(string Name, Vector3 Low, Vector3 High, Vector3 Colour, Vector3 Emission = default);

    /// <summary>A sun (lux), a point light (lumens, its radius as width) or a rectangle (lumens, one side).</summary>
    private sealed record Lamp(string Kind, Vector3 Place, Vector3 Forward, float Power, float Angle = 0.00935f, float Width = 0, float Height = 0);

    /// <summary>A room: its boxes and lights, the sky's radiance, where the camera is and looks, and the probes'
    /// spacing.</summary>
    private sealed record Room(string Name, Slab[] Slabs, Lamp[] Lamps, float Sky, Vector3 Camera, Vector3 At, float FieldOfView, float Spacing = 1,
        int Bounces = CyclesBounces);

    /// <summary>The room drawn by ours, with the light from everywhere or without, its light in nits, four floats a pixel;
    /// exposed at <paramref name="exposure"/>, for a dim room's light to be drawn as brightly as a lit one's; or found by
    /// following so many <paramref name="paths"/> from each pixel.</summary>
    private static float[] Ours(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Room room, bool gi, string folder, string file, float exposure,
        out float flicker, out int sparks, int paths = 0)
    {
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = room.Sky;
        var screen = Environment.GetEnvironmentVariable("FLUXION_GI_SCREEN") is null or "light";
        if (gi) stage.World.Spawn(new GlobalIllumination3D { ProbeSpacing = room.Spacing, Bounce = room.Bounces > 0, ScreenSpace = screen });
        foreach (var slab in room.Slabs)
        {
            var look = stage.Resources.Add(slab.Name, new Material
            {
                Name = slab.Name, Color = new Vector4(slab.Colour, 1), Emission = slab.Emission, Specular = 0, Roughness = 1,
            });
            stage.Place(stage.Mesh(slab.Name, Mesh3D.Box(slab.High - slab.Low, look)), (slab.Low + slab.High) / 2);
        }
        foreach (var lamp in room.Lamps) Light(stage, lamp);
        ref var camera = ref stage.Camera.Get<Camera3D>().Value;
        camera.FieldOfView = room.FieldOfView;
        Look(stage, room.Camera, room.At);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / (1.2f * exposure)));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = ScRgbWhite;
        stage.Renderer.Peak = 1_000_000;
        using var target = new Target(stage);
        if (gi) GlobalIllumination.AwaitFields(stage);
        if (paths > 0) stage.Camera.Add(new PathTracing3D { Samples = paths, Bounces = room.Bounces, PathsAFrame = int.MaxValue });
        target.Draw(paths > 0 ? 1 : Settling);
        while (stage.Scene.PathsTraced < paths) target.Draw(1);
        var picture = target.Draw(1);
        flicker = Change(target.Draw(1), picture);
        sparks = Sparks(picture, (int)graphics.Width, (int)graphics.Height).Count;
        for (var at = 0; at < picture.Length; at++) picture[at] *= at % 4 == 3 ? 1 : ScRgbWhite / stage.Renderer.PaperWhite / exposure;
        GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", file + ".png"));
        return picture;
    }

    /// <summary>Cycles' picture of the room with as many bounces as given, in nits, made the first time and kept by what
    /// the scene is; none where there is no Blender.</summary>
    private static float[]? Theirs(Room room, int bounces, uint width, uint height, string folder, string file)
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string Triple(Vector3 value) => $"[{Number(value.X)}, {Number(value.Y)}, {Number(value.Z)}]";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{{\"width\": {width}, \"height\": {height}, \"samples\": {CyclesSamples}, \"bounces\": {bounces}, ");
        text.Append($"\"field_of_view\": {Number(room.FieldOfView)}, \"sky\": {Number(room.Sky)}, ");
        text.Append($"\"camera\": {Triple(room.Camera)}, \"forward\": {Triple(Vector3.Normalize(room.At - room.Camera))}, \"boxes\": [");
        text.AppendJoin(", ", room.Slabs.Select(slab =>
            $"{{\"low\": {Triple(slab.Low)}, \"high\": {Triple(slab.High)}, \"colour\": {Triple(slab.Colour)}, \"emission\": {Triple(slab.Emission)}}}"));
        text.Append("], \"lights\": [");
        text.AppendJoin(", ", room.Lamps.Select(lamp =>
            $"{{\"kind\": \"{lamp.Kind}\", \"place\": {Triple(lamp.Place)}, \"forward\": {Triple(Vector3.Normalize(lamp.Forward))}, \"power\": {Number(lamp.Power)}, " +
            $"\"angle\": {Number(lamp.Angle)}, \"width\": {Number(lamp.Width)}, \"height\": {Number(lamp.Height)}}}"));
        text.Append("]}");
        var scene = text.ToString();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scene)))[..16].ToLowerInvariant();
        var picture = Path.Combine(References.Folder, "cycles", $"room-{key}.bin");
        long expected = (long)width * height * 4 * sizeof(float);
        if (!File.Exists(picture) || new FileInfo(picture).Length != expected)
        {
            if (!File.Exists(Cycles.Blender)) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            var pending = Path.Combine(Path.GetDirectoryName(picture)!, $"room-{key}-{Guid.NewGuid():N}.bin");
            var described = Path.ChangeExtension(pending, ".json");
            File.WriteAllText(described, scene);
            var started = Stopwatch.StartNew();
            using var blender = Process.Start(new ProcessStartInfo(Cycles.Blender)
            {
                ArgumentList = { "--background", "--factory-startup", "--python-exit-code", "1", "--python", Path.Combine(AppContext.BaseDirectory, "cycles-rooms.py"), "--", described, pending },
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            var said = blender.StandardOutput.ReadToEndAsync();
            var complained = blender.StandardError.ReadToEndAsync();
            blender.WaitForExit();
            if (blender.ExitCode != 0 || !File.Exists(pending) || new FileInfo(pending).Length != expected)
                throw new Exception($"Cycles could not draw {room.Name} (exit {blender.ExitCode}, input {described}): {complained.Result}\n{said.Result}");
            File.Move(pending, picture, overwrite: true);
            File.Delete(described);
            File.Delete(pending + ".exr");
            Console.WriteLine($"Cycles drew {room.Name} with {bounces} bounces in {started.Elapsed.TotalSeconds:0} s");
        }
        var read = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(picture)).ToArray();
        GlobalIllumination.Save(read, width, height, Path.Combine(folder, "gi", file + ".png"));
        return read;
    }

    /// <summary>Two pictures' light cell by cell: each cell's difference as a share of the larger of its light and a
    /// share of the whole picture's; the mean of those, and the worst. Pixels where Cycles shows the sky are left out
    /// (ours draws a black background), and cells with none of the room in them.</summary>
    private static (float Mean, float Worst, float OursLight, float TheirLight) Cells(float[] ours, float[] theirs, uint width, uint height, float sky = -1)
    {
        var sums = new double[CellsAcross * CellsDown * 2];
        var counts = new int[CellsAcross * CellsDown];
        var (allOurs, allTheirs) = (0.0, 0.0);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var at = (y * (int)width + x) * 4;
                var cell = (int)(y * CellsDown / height) * CellsAcross + (int)(x * CellsAcross / width);
                var (mine, other) = (GlobalIllumination.Luminance(ours, at), GlobalIllumination.Luminance(theirs, at));
                if (sky > 0 && MathF.Abs(other - sky) <= sky * 1e-3f) continue;
                sums[cell * 2] += mine;
                sums[cell * 2 + 1] += other;
                counts[cell]++;
                (allOurs, allTheirs) = (allOurs + mine, allTheirs + other);
            }
        var pixels = Math.Max(counts.Sum(), 1);
        var floor = CellFloor * allTheirs / pixels;
        var (sum, worst, cells) = (0.0, 0.0, 0);
        for (var cell = 0; cell < counts.Length; cell++)
        {
            if (counts[cell] < width * height / counts.Length / 4) continue;
            var (mine, other) = (sums[cell * 2] / counts[cell], sums[cell * 2 + 1] / counts[cell]);
            var off = Math.Abs(mine - other) / Math.Max(other, floor);
            sum += off;
            worst = Math.Max(worst, off);
            cells++;
        }
        return ((float)(sum / Math.Max(cells, 1)), (float)worst, (float)(allOurs / pixels), (float)(allTheirs / pixels));
    }

    private static float[] Minus(float[] picture, float[] less)
    {
        var left = new float[picture.Length];
        for (var at = 0; at < picture.Length; at++) left[at] = at % 4 == 3 ? 1 : picture[at] - less[at];
        return left;
    }
}
