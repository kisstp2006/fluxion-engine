// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The sky against Blender Cycles' Sky Texture (its multiple scattering sky): a ground, a white sphere and two metal
/// ones under the sun at noon and at golden hour, and under a full moon at night, each drawn as Cycles draws it (the light of
/// the sky, the sun or moon and the ground's bounce, with no shadows from the spheres) and compared with Cycles' picture of the
/// same scene by cells: patches of the sky, of the ground, and nine cells to a sphere. Blender's sky is a model of the same
/// air in its own spectral colours, so its aerosols are set as ours (<see cref="Air"/>), and the sun's own light is set for each
/// scene to what Cycles' sun gives the ground (which Cycles' sky says in its own units, taken as nits): what is compared is
/// what the air does with it. The moon is the sun at a fraction of its strength. Cycles' pictures are made once, where Blender
/// is, and kept beside the tests' files.</summary>
static class SkyCycles
{
    /// <summary>How far a cell's light may be from Cycles', of Cycles'; a cell darker than a twentieth of the brightest is
    /// held to that twentieth instead.</summary>
    public const float Tolerance = 0.15f;
    /// <summary>How far each colour of the light the sky gives the ground may be from Cycles': looser, as Blender's sky is made of
    /// spectra and ours of three colours, which show most in red toward the sun's own colour.</summary>
    public const float ColourTolerance = 0.25f;
    private const float Darkest = 0.05f;
    private const int Samples = 256;
    private const int GatheredFrames = 48;
    private const int JitterCycle = 8;
    private const int Cells = 3;
    private const float FieldOfView = MathF.PI / 3;
    private const float Pitch = 0.15f;
    private const float SunSize = 0.009512f;
    private const float GroundAlbedo = 0.3f;
    private const float Radius = 0.5f, SphereSpacing = 2.4f, SphereHeight = 1.3f;
    private const float EyeHeight = 1.6f;
    private const int Patch = 10;
    private const float CameraFar = 5000;
    private const float GroundSize = 2000, GroundGrey = GroundAlbedo, GroundRoughness = 0.9f;
    /// <summary>The sun about 90 degrees round from -z: toward +x, ahead of the camera.</summary>
    private const float AzimuthDegrees = 90;
    /// <summary>The full moon's light against the sun's in these scenes: about a quarter lux against what the scene's sun
    /// gives, in a night a thousandth as bright as the day, which the pictures' sixteen-bit floats hold.</summary>
    private const float MoonStrength = 1.8e-3f;
    private static readonly Vector3 CameraPlace = new(0, EyeHeight, 0);

    private sealed record Ball(string Name, Vector3 Place, Vector3 Colour, float Metallic, float Roughness);

    private static readonly Ball[] Balls =
    [
        new("white", new(4, SphereHeight, -SphereSpacing), new(0.8f, 0.8f, 0.8f), 0, 0.9f),
        new("copper", new(4, SphereHeight, 0), new(0.95f, 0.64f, 0.54f), 1, 0.45f),
        new("dull mirror", new(4, SphereHeight, SphereSpacing), new(0.95f, 0.95f, 0.95f), 1, 0.25f),
    ];

    /// <summary>A sky to compare: where its light is from, which body it is, and how strong Cycles' sky and sun are.</summary>
    private sealed record Case(string Name, float Elevation, CelestialBody3D Body, float Strength);

    private static readonly Case[] Cases =
    [
        new("noon", 60, CelestialBody3D.Sun, 1), new("golden", 10, CelestialBody3D.Sun, 1), new("moonlit", 30, CelestialBody3D.Moon, MoonStrength),
    ];

    private static readonly (string Name, float X, float Y)[] SkyPatches =
        [("sky left high", 0.15f, 0.12f), ("sky left", 0.15f, 0.3f), ("sky right high", 0.85f, 0.12f), ("sky right", 0.85f, 0.3f), ("sky near the horizon", 0.7f, 0.33f)];

    private static readonly (string Name, float X, float Y)[] GroundPatches = [("ground near", 0.2f, 0.92f), ("ground", 0.5f, 0.85f), ("ground right", 0.8f, 0.92f)];

    /// <summary>Blender's air as ours has it: its aerosols scatter 2e-5 a metre (five times Hillaire's) and absorb a tenth of that,
    /// forward by 0.76, and its atmosphere is sixty kilometres thick. No stars: Cycles' sky has none.</summary>
    public static readonly Sky3D Air = Sky3D.Clear with
    {
        GroundAlbedo = GroundAlbedo, AtmosphereHeightKm = 60, HazeDensity = 2e-2f / 3.996e-3f, HazeAbsorption = 0.11f, HazeAnisotropy = 0.76f,
        StarBrightness = 0, MilkyWay = 0, AirglowNits = 0,
    };

    public static string Blender => Cycles.Blender;

    public static void PrepareReferences(uint width, uint height, string folder)
    {
        foreach (var sky in Cases)
            if (Reference(width * 2, height * 2, sky, folder) is null)
                throw new FileNotFoundException("Set FLUXION_BLENDER to a Blender executable.", Blender);
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, bool report = false)
    {
        var (width, height) = (graphics.Width * 2, graphics.Height * 2);
        foreach (var sky in Cases)
        {
            var reference = Reference(width, height, sky, folder);
            if (reference is null)
            {
                Console.WriteLine($"Cycles: no Blender at {Blender}, the sky is not compared");
                return;
            }
            var (ours, skyIrradiance) = Draw(graphics, files, path, sky, reference.Sun, width, height);
            var what = $"{path}, {sky.Name} sky";
            if (report) Console.WriteLine($"{what}: the sky's irradiance on the ground, ours {skyIrradiance}, Cycles' {reference.Sky}");
            var worstChannel = MathF.Max(MathF.Abs(skyIrradiance.X / reference.Sky.X - 1), MathF.Max(MathF.Abs(skyIrradiance.Y / reference.Sky.Y - 1), MathF.Abs(skyIrradiance.Z / reference.Sky.Z - 1)));
            check(Limit.AtMost(worstChannel, ColourTolerance), $"{what}: the light the sky gives the ground is within {ColourTolerance:P0} of Cycles' in each colour (at worst {worstChannel:P1})");
            Compare(width, height, ours, reference.Picture, what, check, report);
            if (!report) continue;
            Save(ours, width, height, sky.Strength, Path.Combine(folder, "cycles", $"sky-{sky.Name}-ours.png"));
            Save(reference.Picture, width, height, sky.Strength, Path.Combine(folder, "cycles", $"sky-{sky.Name}-cycles.png"));
        }
    }

    private static Vector3 BodyDirection(float elevation)
    {
        var (up, round) = (elevation * MathF.PI / 180, AzimuthDegrees * MathF.PI / 180);
        return new Vector3(MathF.Sin(round) * MathF.Cos(up), MathF.Sin(up), -MathF.Cos(round) * MathF.Cos(up));
    }

    private static (float[] Picture, Vector3 SkyIrradiance) Draw(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Case sky, Vector3 groundLight, uint width, uint height)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D { AmbientIntensity = 0, Tonemap = Tonemap3D.Clip });
        stage.World.Spawn(Air);
        stage.Camera.Add(Exposure3D.At(MathF.Log2(1 / 1.2f)));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(CameraPlace) with { Rotation = Quaternion.CreateFromYawPitchRoll(-MathF.PI / 2, -Pitch, 0) };
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(FieldOfView, 0.05f, CameraFar) with { Jitter = true };
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        Furnish(stage);
        // Above the air, the body gives each colour what Cycles' gives the ground, over what the air lets through.
        var air = new AtmosphereModel(Air);
        var through = air.BodyTransmittance(BodyDirection(sky.Elevation), SunSize / 2, air.Bottom + EyeHeight / 1000);
        var facing = groundLight / MathF.Sin(sky.Elevation * MathF.PI / 180);
        var above = new Vector3(facing.X / through.X, facing.Y / through.Y, facing.Z / through.Z);
        var strongest = MathF.Max(above.X, MathF.Max(above.Y, above.Z));
        var tint = above / strongest;
        SkyTests.Body(stage, sky.Body, strongest, sky.Elevation, SunSize, AzimuthDegrees, new Vector3(Lighting.Encoded(tint.X), Lighting.Encoded(tint.Y), Lighting.Encoded(tint.Z)));
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = width, Height = height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "sky");
        try
        {
            var drawn = stage.DrawInto(target, GatheredFrames, JitterCycle);
            return (drawn, UpwardIrradiance(SkyTests.Read(stage, stage.Renderer.Sky.Atlas)));
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>What the sky's irradiance map gives a surface facing up, times pi: the middle of the map, four texels about it.</summary>
    private static Vector3 UpwardIrradiance(float[] atlas)
    {
        const int side = (int)SkyRenderer3D.SkyBlockSide;
        var (cornerX, cornerY, mapSide) = (side + side * 3 / 8, side / 2, side / 8);
        var total = Vector3.Zero;
        foreach (var (x, y) in ((int, int)[])[(mapSide / 2 - 1, mapSide / 2 - 1), (mapSide / 2, mapSide / 2 - 1), (mapSide / 2 - 1, mapSide / 2), (mapSide / 2, mapSide / 2)])
        {
            var at = ((cornerY + y) * (int)SkyRenderer3D.AtlasWidth + cornerX + x) * 4;
            total += new Vector3(atlas[at], atlas[at + 1], atlas[at + 2]);
        }
        return total / 4 * MathF.PI;
    }

    private static void Furnish(Stage stage)
    {
        Handle<Material> Surface(string name, Vector3 colour, float roughness, float metallic) =>
            stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic });
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(GroundSize, Surface("ground", new Vector3(GroundGrey), GroundRoughness, 0))), Vector3.Zero);
        foreach (var ball in Balls)
            stage.Place(stage.Mesh(ball.Name, Mesh3D.Sphere(Radius, 96, 48, Surface(ball.Name, ball.Colour, ball.Roughness, ball.Metallic))), ball.Place);
    }

    private static string Describe(uint width, uint height, Case sky)
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string Triple(Vector3 value) => $"[{Number(value.X)}, {Number(value.Y)}, {Number(value.Z)}]";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{{\"width\": {width}, \"height\": {height}, \"samples\": {Samples}, \"field_of_view\": {Number(FieldOfView)}, ");
        text.Append($"\"camera\": {Triple(CameraPlace)}, \"pitch\": {Number(Pitch)}, \"elevation\": {Number(sky.Elevation)}, \"rotation\": {Number(AzimuthDegrees * MathF.PI / 180)}, ");
        text.Append($"\"strength\": {Number(sky.Strength)}, \"sun_size\": {Number(SunSize)}, \"altitude\": 0, \"ground_albedo\": {Number(GroundAlbedo)}, \"ground_size\": {Number(GroundSize)}, ");
        text.Append($"\"ground_colour\": {Triple(new Vector3(GroundGrey))}, \"ground_roughness\": {Number(GroundRoughness)}, \"spheres\": [");
        text.AppendJoin(", ", Balls.Select(ball =>
            $"{{\"place\": {Triple(ball.Place)}, \"radius\": {Number(Radius)}, \"colour\": {Triple(ball.Colour)}, \"metallic\": {Number(ball.Metallic)}, \"roughness\": {Number(ball.Roughness)}}}"));
        text.Append("]}");
        return text.ToString();
    }

    /// <summary>Cycles' picture, and what its sun and its sky give a horizontal surface.</summary>
    private sealed record Made(float[] Picture, Vector3 Sun, Vector3 Sky);

    private static Made? Reference(uint width, uint height, Case sky, string folder)
    {
        var scene = Describe(width, height, sky);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scene)))[..16].ToLowerInvariant();
        var picture = Path.Combine(References.Folder, "cycles", $"sky-{sky.Name}-{key}.bin");
        var expected = (long)width * height * 4 * sizeof(float);
        if (!File.Exists(picture) || new FileInfo(picture).Length != expected || !File.Exists(picture + ".json"))
        {
            if (!File.Exists(Blender)) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            var pending = Path.Combine(Path.GetDirectoryName(picture)!, $"{sky.Name}-{Guid.NewGuid():N}.bin");
            var described = Path.ChangeExtension(pending, ".json");
            File.WriteAllText(described, scene);
            var script = Path.Combine(AppContext.BaseDirectory, "cycles-sky.py");
            var started = Stopwatch.StartNew();
            using var blender = Process.Start(new ProcessStartInfo(Blender)
            {
                ArgumentList = { "--background", "--factory-startup", "--python-exit-code", "1", "--python", script, "--", described, pending },
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            var said = blender.StandardOutput.ReadToEndAsync();
            var complained = blender.StandardError.ReadToEndAsync();
            blender.WaitForExit();
            if (blender.ExitCode != 0 || !File.Exists(pending) || new FileInfo(pending).Length != expected || !File.Exists(pending + ".json"))
                throw new Exception($"Cycles could not draw the {sky.Name} sky (exit {blender.ExitCode}, input {described}): {complained.Result}\n{said.Result}");
            File.Move(pending + ".json", picture + ".json", overwrite: true);
            File.Move(pending, picture, overwrite: true);
            File.Delete(described);
            File.Delete(pending + ".exr");
            File.Delete(pending + ".plane.exr");
            Console.WriteLine($"Cycles drew the {sky.Name} sky in {started.Elapsed.TotalSeconds:0} s");
        }
        using var gives = System.Text.Json.JsonDocument.Parse(File.ReadAllText(picture + ".json"));
        Vector3 Triple(string property)
        {
            var values = gives.RootElement.GetProperty(property).EnumerateArray().Select(value => value.GetSingle()).ToArray();
            return new Vector3(values[0], values[1], values[2]);
        }
        return new Made(MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(picture)).ToArray(), Triple("sun"), Triple("sky"));
    }

    /// <summary>A picture to a PNG, its light scaled so that what the sky of <paramref name="strength"/> gives shows.</summary>
    internal static void Save(float[] linear, uint width, uint height, float strength, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes = new byte[width * height * 4];
        for (var at = 0; at < bytes.Length; at++)
            bytes[at] = at % 4 == 3 ? (byte)255 : (byte)(Math.Clamp(Lighting.Encoded(Math.Max(linear[at] * 0.01f / strength, 0)), 0, 1) * 255 + 0.5f);
        File.WriteAllBytes(file, Fluxion.Image.Image.EncodePng(bytes, (int)width, (int)height));
    }

    private static void Compare(uint width, uint height, float[] ours, float[] cycles, string what, Action<bool, string> check, bool report)
    {
        var view = CameraView3D.From(Camera3D.Perspective(FieldOfView, 0.05f, CameraFar), Transform3D.At(CameraPlace) with { Rotation = Quaternion.CreateFromYawPitchRoll(-MathF.PI / 2, -Pitch, 0) }, width, height, 0);
        var cells = new List<(string Group, string Name, float Ours, float Cycles)>();
        foreach (var (name, x, y) in SkyPatches.Concat(GroundPatches))
        {
            var (left, top) = (x * width - Patch / 2f, y * height - Patch / 2f);
            cells.Add((name, name, Mean(ours, left, top, Patch), Mean(cycles, left, top, Patch)));
        }
        foreach (var ball in Balls)
        {
            var middle = Pixel(ball.Place);
            var edge = Pixel(ball.Place + new Vector3(0, 0, Radius));
            var side = MathF.Abs(edge.X - middle.X) * 2 * 0.7f / Cells;
            for (var row = 0; row < Cells; row++)
                for (var column = 0; column < Cells; column++)
                {
                    var (left, top) = (middle.X + (column - Cells / 2f) * side, middle.Y + (row - Cells / 2f) * side);
                    cells.Add((ball.Name, $"{ball.Name} {row}{column}", Mean(ours, left, top, side), Mean(cycles, left, top, side)));
                }
        }
        var brightest = cells.Max(cell => cell.Cycles);
        var groups = cells.GroupBy(cell => cell.Group).Select(group => (Group: group.Key, Error: group.Max(cell =>
            MathF.Abs(cell.Ours - cell.Cycles) / MathF.Max(cell.Cycles, brightest * Darkest)), Cells: group.ToList())).ToList();
        if (report)
        {
            Console.WriteLine($"{what}: " + string.Join(", ", groups.Select(group => $"{group.Group} {group.Error:P0}")));
            foreach (var group in groups)
                Console.WriteLine($"  {group.Group}: " + string.Join("  ", group.Cells.Select(cell => $"{cell.Ours:0.####}/{cell.Cycles:0.####}")));
        }
        foreach (var (group, error, _) in groups)
            check(Limit.AtMost(error, Tolerance), $"{what}: the {group} is within {Tolerance:P0} of Cycles' (at worst {error:P1})");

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
