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

/// <summary>Material spheres against Blender Cycles: eight spheres, dielectric and metal, smooth and rough, coated and
/// with sheen, lit by a sun, a point light of some size and a rectangle in turn, each drawn with only the light straight
/// from the light and exposed at one, written as linear scRGB, and compared with Cycles' picture of the same scene cell
/// by cell, nine cells to a sphere. Cycles' pictures are made once, where Blender is, and kept beside the tests'
/// files.</summary>
static class Cycles
{
    /// <summary>How far a cell's light may be from Cycles', of Cycles'; a cell darker than a fortieth of the brightest
    /// is held to that fortieth instead: beside a highlight smaller than a pixel, a dim cell's light is as much the
    /// pixel's filter as the surface, and ours spreads such a highlight over the pixel's footprint, to keep it from
    /// flickering, as well as gathering the pixel by its jitter.</summary>
    public const float Tolerance = 0.1f;
    /// <summary>Area lights' gloss is a cosine bent by four numbers (Heitz et al. 2016), which holds a rough lobe seen
    /// near grazing, the bottom of a rough metal sphere under a rectangle, to within about a seventh of GGX.</summary>
    public const float AreaTolerance = 0.15f;
    private const float Darkest = 0.025f;
    private const int Samples = 1024;
    /// <summary>The pictures are this many times the tests' size each way: a sphere as large as on a screen, so that a
    /// highlight smaller than a pixel of the tests' pictures is not compared as one.</summary>
    private const uint Scale = 3;
    /// <summary>Frames drawn, the camera jittered, before the picture is read: as many as temporal antialiasing
    /// gathers a still picture in, so that ours is a pixel's light as Cycles' is, not its middle's.</summary>
    private const int GatheredFrames = 48;
    /// <summary>The last frames, as many as the camera's jitter goes through before it repeats, are averaged: a highlight
    /// smaller than a pixel is gathered toward where the last few jitters put it.</summary>
    private const int JitterCycle = 8;
    private const int Cells = 3;
    private const float Radius = 0.6f;
    private static readonly Vector3 CameraPlace = new(0, 0, 4);
    private const float FieldOfView = MathF.PI / 3;

    private sealed record Ball(string Name, Vector3 Place, Vector3 Colour, float Metallic, float Roughness, float Coat = 0, float CoatRoughness = 0,
                               Vector3 Sheen = default, float SheenRoughness = 0);

    private sealed record Lamp(string Kind, Vector3 Place, Vector3 Forward, float Power, float Angle = 0, float Radius = 0, float Width = 0, float Height = 0);

    private static readonly Ball[] Balls =
    [
        new("smooth grey", new(-2.1f, 0.7f, 0), new(0.5f, 0.5f, 0.5f), 0, 0.2f),
        new("grey", new(-0.7f, 0.7f, 0), new(0.5f, 0.5f, 0.5f), 0, 0.6f),
        new("rough red", new(0.7f, 0.7f, 0), new(0.7f, 0.08f, 0.06f), 0, 0.95f),
        new("gold", new(2.1f, 0.7f, 0), new(1, 0.78f, 0.34f), 1, 0.3f),
        new("copper", new(-2.1f, -0.7f, 0), new(0.95f, 0.64f, 0.54f), 1, 0.7f),
        new("silver", new(-0.7f, -0.7f, 0), new(0.97f, 0.96f, 0.91f), 1, 0.1f),
        new("coated blue", new(0.7f, -0.7f, 0), new(0.05f, 0.1f, 0.6f), 0, 0.6f, Coat: 1, CoatRoughness: 0.05f),
        new("velvet", new(2.1f, -0.7f, 0), new(0.05f, 0.02f, 0.1f), 0, 0.8f, Sheen: new(0.8f, 0.6f, 1), SheenRoughness: 0.4f),
    ];

    private static readonly (string Name, Lamp Light)[] Lights =
    [
        ("sun", new("SUN", new(0, 3, 3), Vector3.Normalize(new(0.5f, -0.6f, -1)), 3, Angle: 0.00935f)),
        ("point", new("POINT", new(1.5f, 1.5f, 2.5f), -Vector3.UnitZ, 300, Radius: 0.1f)),
        ("bare point", new("POINT", new(1.5f, 1.5f, 2.5f), -Vector3.UnitZ, 300)),
        ("rectangle", new("AREA", new(-1, 2, 2), Vector3.Normalize(new(1, -2, -2)), 200, Width: 2, Height: 1)),
    ];

    public static string Blender => Environment.GetEnvironmentVariable("FLUXION_BLENDER") is { Length: > 0 } given ? given : @"C:\Tools\blender\blender.exe";

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, bool report = false)
    {
        var (width, height) = (graphics.Width * Scale, graphics.Height * Scale);
        foreach (var (name, light) in Lights)
        {
            var reference = Reference(width, height, name, light, folder);
            if (reference is null)
            {
                Console.WriteLine($"Cycles: no Blender at {Blender}, the spheres are not compared");
                return;
            }
            var ours = Draw(graphics, files, path, light, width, height);
            Compare(width, height, ours, reference, $"{path}, {name}", light.Kind == "AREA" ? AreaTolerance : Tolerance, check, report);
            if (!report) continue;
            Save(ours, width, height, Path.Combine(folder, "cycles", $"{name}-ours.png"));
            Save(reference, width, height, Path.Combine(folder, "cycles", $"{name}-cycles.png"));
        }
    }

    /// <summary>The spheres lit by <paramref name="light"/>, exposed at one, as linear floats.</summary>
    private static float[] Draw(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Lamp light, uint width, uint height)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value.Position = CameraPlace;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Camera.Get<Camera3D>().Value.Jitter = true;
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        foreach (var ball in Balls)
        {
            var material = stage.Resources.Add(ball.Name, new Material
            {
                Name = ball.Name, Color = new Vector4(ball.Colour, 1), Metallic = ball.Metallic, Roughness = ball.Roughness,
                Clearcoat = ball.Coat, ClearcoatRoughness = ball.CoatRoughness, SheenColor = ball.Sheen, SheenRoughness = ball.SheenRoughness,
            });
            stage.Place(stage.Mesh(ball.Name, Mesh3D.Sphere(Radius, 128, 64, material)), ball.Place);
        }
        var placed = Transform3D.At(light.Place) with
        {
            Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, light.Forward, MathF.Abs(light.Forward.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY)),
        };
        _ = light.Kind switch
        {
            "SUN" => stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = light.Power, AngularSize = light.Angle }),
            "POINT" => stage.World.Spawn(placed, new PointLight3D { Intensity = light.Power, Radius = light.Radius, Range = 1000 }),
            _ => stage.World.Spawn(placed, new AreaLight3D { Width = light.Width, Height = light.Height, Intensity = light.Power, Range = 1000 }),
        };
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = width, Height = height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "spheres");
        try
        {
            return stage.DrawInto(target, GatheredFrames, JitterCycle);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>Cycles' picture of the spheres lit by <paramref name="light"/>, made the first time and kept by what
    /// the scene is; none where there is no Blender.</summary>
    private static float[]? Reference(uint width, uint height, string name, Lamp light, string folder)
    {
        var scene = Describe(width, height, light);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scene)))[..16].ToLowerInvariant();
        var picture = Path.Combine(References.Folder, "cycles", $"{name}-{key}.bin");
        long expected = (long)width * height * 4 * sizeof(float);
        if (!File.Exists(picture) || new FileInfo(picture).Length != expected)
        {
            if (!File.Exists(Blender)) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            // Concurrent JIT and AOT runs must never read a half-written frame.
            var pending = Path.Combine(Path.GetDirectoryName(picture)!, $"{name}-{key}-{Guid.NewGuid():N}.bin");
            var described = Path.ChangeExtension(pending, ".json");
            File.WriteAllText(described, scene);
            var script = Path.Combine(AppContext.BaseDirectory, "cycles-spheres.py");
            var started = Stopwatch.StartNew();
            using var blender = Process.Start(new ProcessStartInfo(Blender)
            {
                ArgumentList = { "--background", "--factory-startup", "--python-exit-code", "1", "--python", script, "--", described, pending },
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            var said = blender.StandardOutput.ReadToEndAsync();
            var complained = blender.StandardError.ReadToEndAsync();
            blender.WaitForExit();
            if (blender.ExitCode != 0 || !File.Exists(pending) || new FileInfo(pending).Length != expected)
                throw new Exception($"Cycles could not draw the {name} spheres (exit {blender.ExitCode}, input {described}): {complained.Result}\n{said.Result}");
            File.Move(pending, picture, overwrite: true);
            File.Delete(described);
            File.Delete(pending + ".exr");
            Console.WriteLine($"Cycles drew the {name} spheres in {started.Elapsed.TotalSeconds:0} s");
        }
        var bytes = File.ReadAllBytes(picture);
        return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }

    /// <summary>Linear floats as an sRGB picture, clipped at one.</summary>
    private static void Save(float[] linear, uint width, uint height, string file)
    {
        var bytes = new byte[width * height * 4];
        for (var at = 0; at < bytes.Length; at++)
            bytes[at] = at % 4 == 3 ? (byte)255 : (byte)(Math.Clamp(Lighting.Encoded(Math.Max(linear[at], 0)), 0, 1) * 255 + 0.5f);
        File.WriteAllBytes(file, Fluxion.Image.Image.EncodePng(bytes, (int)width, (int)height));
    }

    private static string Describe(uint width, uint height, Lamp light)
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string Triple(Vector3 value) => $"[{Number(value.X)}, {Number(value.Y)}, {Number(value.Z)}]";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{{\"width\": {width}, \"height\": {height}, \"samples\": {Samples}, \"field_of_view\": {Number(FieldOfView)}, ");
        text.Append($"\"camera\": {Triple(CameraPlace)}, \"spheres\": [");
        text.AppendJoin(", ", Balls.Select(ball =>
            $"{{\"place\": {Triple(ball.Place)}, \"radius\": {Number(Radius)}, \"colour\": {Triple(ball.Colour)}, \"metallic\": {Number(ball.Metallic)}, " +
            $"\"roughness\": {Number(ball.Roughness)}, \"ior\": 1.5, \"coat\": {Number(ball.Coat)}, \"coat_roughness\": {Number(ball.CoatRoughness)}, " +
            $"\"sheen\": {Triple(ball.Sheen)}, \"sheen_roughness\": {Number(ball.SheenRoughness)}}}"));
        text.Append($"], \"lights\": [{{\"kind\": \"{light.Kind}\", \"place\": {Triple(light.Place)}, \"forward\": {Triple(light.Forward)}, ");
        text.Append($"\"power\": {Number(light.Power)}, \"colour\": [1, 1, 1], \"angle\": {Number(light.Angle)}, \"radius\": {Number(light.Radius)}, ");
        text.Append($"\"width\": {Number(light.Width)}, \"height\": {Number(light.Height)}}}]}}");
        return text.ToString();
    }

    /// <summary>Each sphere's nine cells, inside the square its outline holds, ours against Cycles'.</summary>
    private static void Compare(uint width, uint height, float[] ours, float[] cycles, string what, float allowed, Action<bool, string> check, bool report)
    {
        var view = CameraView3D.From(Camera3D.Perspective(FieldOfView, 0.1f, 100), Transform3D.At(CameraPlace), width, height, 0);
        var cells = new List<(string Ball, float Ours, float Cycles)>();
        foreach (var ball in Balls)
        {
            var middle = Pixel(ball.Place);
            var edge = Pixel(ball.Place + new Vector3(Radius, 0, 0));
            var side = (edge.X - middle.X) * 2 * 0.7f / Cells;
            for (var row = 0; row < Cells; row++)
                for (var column = 0; column < Cells; column++)
                {
                    var (left, top) = (middle.X + (column - Cells / 2f) * side, middle.Y + (row - Cells / 2f) * side);
                    cells.Add((ball.Name, Mean(ours, left, top, side), Mean(cycles, left, top, side)));
                }
        }
        var brightest = cells.Max(cell => cell.Cycles);
        var worst = cells.GroupBy(cell => cell.Ball).Select(group => (Ball: group.Key, Error: group.Max(cell =>
            MathF.Abs(cell.Ours - cell.Cycles) / MathF.Max(cell.Cycles, brightest * Darkest)))).ToList();
        if (report)
        {
            Console.WriteLine($"{what}: " + string.Join(", ", worst.Select(ball => $"{ball.Ball} {ball.Error:P0}")));
            foreach (var group in cells.GroupBy(cell => cell.Ball).Where(group => worst.First(ball => ball.Ball == group.Key).Error > allowed))
                Console.WriteLine($"  {group.Key}: " + string.Join("  ", group.Select(cell => $"{cell.Ours:0.###}/{cell.Cycles:0.###}")));
        }
        foreach (var (ball, error) in worst)
            check(Limit.AtMost(error, allowed), $"{what}: the {ball} sphere's cells are within {allowed:P0} of Cycles' (at worst {error:P1})");

        Vector2 Pixel(Vector3 place)
        {
            var clip = Vector4.Transform(new Vector4(place, 1), view.PlainViewProjection);
            return new Vector2((clip.X / clip.W + 1) / 2 * width, (1 - clip.Y / clip.W) / 2 * height);
        }

        float Mean(float[] picture, float left, float top, float side)
        {
            var (sum, count) = (0f, 0);
            for (var y = (int)MathF.Ceiling(top); y < (int)(top + side); y++)
                for (var x = (int)MathF.Ceiling(left); x < (int)(left + side); x++, count++)
                {
                    var at = (y * (int)width + x) * 4;
                    sum += 0.2126f * picture[at] + 0.7152f * picture[at + 1] + 0.0722f * picture[at + 2];
                }
            return sum / Math.Max(count, 1);
        }
    }
}
