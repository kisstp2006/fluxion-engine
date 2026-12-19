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

/// <summary>OpenPBR spheres against MaterialX's own and Cycles': each material a sphere in the middle of the picture,
/// lit by a sun alone, drawn with only the light straight from it and exposed at one, and compared cell by cell, nine
/// cells to a sphere, with what MaterialX's GLSL renderer draws of open_pbr_surface with the same inputs, and with what
/// Cycles draws of Blender's Principled BSDF, which layers as OpenPBR does, given them. MaterialX's pictures are made
/// once by the Python that Blender ships, which has MaterialX and its renderer, Cycles' by Blender, and both are kept
/// beside the tests' files.</summary>
static class MaterialXSpheres
{
    /// <summary>How far a cell's light may be from MaterialX's, of MaterialX's; a cell darker than a fortieth of the
    /// sphere's brightest is held to that fortieth instead.</summary>
    public const float Tolerance = 0.1f;
    /// <summary>The same against Cycles, whose Principled BSDF is near OpenPBR but not it (see
    /// <see cref="CyclesExceptions"/>).</summary>
    public const float CyclesTolerance = 0.1f;
    private const float Darkest = 0.025f;
    private const uint Width = 384, Height = 288;
    private const int GatheredFrames = 48, JitterCycle = 8, Cells = 3;
    private const float Radius = 1.2f, FieldOfView = MathF.PI / 3, SunLux = 3;
    private static readonly Vector3 CameraPlace = new(0, 0, 4);
    private static readonly Vector3 SunTravels = Vector3.Normalize(new Vector3(0.5f, -0.6f, -1));

    /// <summary>A material by the names of open_pbr_surface's inputs, each one number or a colour.</summary>
    private sealed record Sphere(string Name, params (string Input, float[] Value)[] Inputs);

    private static readonly Sphere[] Spheres =
    [
        new("default"),
        new("rough diffuse", ("base_color", [0.8f, 0.5f, 0.3f]), ("base_diffuse_roughness", [1]), ("specular_roughness", [0.5f])),
        new("glossy dielectric", ("base_color", [0.5f, 0.5f, 0.5f]), ("specular_ior", [1.8f]), ("specular_roughness", [0.15f])),
        new("tinted metal", ("base_metalness", [1]), ("base_color", [0.95f, 0.64f, 0.54f]), ("specular_color", [0.9f, 0.7f, 0.6f]),
            ("specular_roughness", [0.3f])),
        new("half metal", ("base_metalness", [0.5f]), ("base_color", [0.7f, 0.3f, 0.2f]), ("specular_roughness", [0.5f]), ("specular_weight", [0.7f])),
        new("anisotropic metal", ("base_metalness", [1]), ("base_color", [0.9f, 0.9f, 0.9f]), ("specular_roughness", [0.4f]),
            ("specular_roughness_anisotropy", [0.8f])),
        new("coated", ("base_color", [0.1f, 0.2f, 0.6f]), ("coat_weight", [1]), ("coat_roughness", [0.2f]), ("coat_color", [0.9f, 0.9f, 0.7f])),
        new("coated metal", ("base_metalness", [1]), ("base_color", [0.9f, 0.5f, 0.2f]), ("specular_roughness", [0.5f]), ("coat_weight", [1]),
            ("coat_roughness", [0.1f])),
        new("fuzz", ("base_color", [0.1f, 0.05f, 0.2f]), ("fuzz_weight", [1]), ("fuzz_color", [0.8f, 0.6f, 1]), ("fuzz_roughness", [0.5f])),
        new("thin film", ("base_color", [0.05f, 0.05f, 0.05f]), ("specular_roughness", [0.2f]), ("thin_film_weight", [1]),
            ("thin_film_thickness", [0.5f]), ("thin_film_ior", [1.4f])),
        new("film over metal", ("base_metalness", [1]), ("base_color", [0.9f, 0.9f, 0.9f]), ("specular_roughness", [0.2f]),
            ("thin_film_weight", [1]), ("thin_film_thickness", [0.3f])),
        new("subsurface", ("subsurface_weight", [1]), ("subsurface_color", [0.9f, 0.5f, 0.4f]), ("subsurface_radius", [0.01f]),
            ("specular_roughness", [0.4f])),
    ];

    public static string Python => Environment.GetEnvironmentVariable("FLUXION_MATERIALX_PYTHON") is { Length: > 0 } given
        ? given : Path.Combine(Path.GetDirectoryName(Cycles.Blender)!, "5.3", "python", "bin", "python.exe");

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, bool report = false)
    {
        var materialX = Reference(folder, Python, ["-I", Path.Combine(AppContext.BaseDirectory, "materialx-spheres.py")], "materialx");
        if (materialX is null) Console.WriteLine($"MaterialX: no Python with MaterialX at {Python}, the OpenPBR spheres are not compared with it");
        var cycles = Reference(folder, Cycles.Blender,
            ["--background", "--factory-startup", "--python", Path.Combine(AppContext.BaseDirectory, "openpbr-cycles.py"), "--"], "cycles");
        if (cycles is null) Console.WriteLine($"Cycles: no Blender at {Cycles.Blender}, the OpenPBR spheres are not compared with it");
        if (materialX is null && cycles is null) return;
        var size = (int)(Width * Height * 4);
        for (var at = 0; at < Spheres.Length; at++)
        {
            var sphere = Spheres[at];
            var ours = Draw(graphics, files, path, sphere);
            if (sphere.Name == "anisotropic metal")
            {
                var ripple = HighlightRipple(ours);
                check(Limit.Below(ripple, 1.3), $"{path}: smooth anisotropic highlight ({ripple:F3} levels RMS)");
            }
            if (report) Save(ours, Path.Combine(folder, "materialx", $"{sphere.Name}-ours.png"));
            if (materialX is not null && MaterialXExceptions.TryGetValue(sphere.Name, out var why))
                Console.WriteLine($"{path}, {sphere.Name}: held to Cycles alone, {why}");
            else if (materialX is not null)
            {
                var theirs = materialX.AsSpan(at * size, size).ToArray();
                Compare(ours, theirs, $"{path}, {sphere.Name}", "MaterialX's", Tolerance, check, report);
                if (report) Save(theirs, Path.Combine(folder, "materialx", $"{sphere.Name}-materialx.png"));
            }
            if (cycles is not null)
            {
                var theirs = cycles.AsSpan(at * size, size).ToArray();
                var tolerance = CyclesExceptions.TryGetValue(sphere.Name, out var allowed) ? allowed.Tolerance : CyclesTolerance;
                var undarkened = sphere.Inputs.Any(input => input.Input == "coat_weight")
                    ? Draw(graphics, files, path, sphere with { Inputs = [.. sphere.Inputs, ("coat_darkening", [0f])] }) : ours;
                Compare(undarkened, theirs, $"{path}, {sphere.Name}", "Cycles'", tolerance, check, report);
                if (report)
                {
                    Save(theirs, Path.Combine(folder, "materialx", $"{sphere.Name}-cycles.png"));
                    if (!ReferenceEquals(ours, undarkened))
                        Save(undarkened, Path.Combine(folder, "materialx", $"{sphere.Name}-ours-cycles.png"));
                }
            }
        }
    }

    /// <summary>The spheres Cycles' Principled BSDF draws otherwise than OpenPBR says, how far, and why. Its coat
    /// does not darken what is under it, so the coated spheres are drawn without OpenPBR's coat_darkening against
    /// it.</summary>
    public static readonly Dictionary<string, (float Tolerance, string Why)> CyclesExceptions = new(StringComparer.Ordinal);

    /// <summary>The spheres MaterialX draws otherwise than OpenPBR says, and why; they are held to Cycles
    /// alone.</summary>
    public static readonly Dictionary<string, string> MaterialXExceptions = new(StringComparer.Ordinal)
    {
        ["film over metal"] = "as MaterialX 1.39's Airy sum gives each polarization half a Schlick metal's reflectance, which halves a metal under a film",
    };

    /// <summary>The material open_pbr_surface's inputs say, as Renderer3D has it.</summary>
    public static Material MaterialOf(string name, IEnumerable<(string Input, float[] Value)> inputs)
    {
        var open = new OpenPbrSurface();
        var material = new Material { Name = name, Color = new Vector4(0.8f, 0.8f, 0.8f, 1), Roughness = 0.3f, Ior = 1.5f, Specular = 1, OpenPbr = open };
        var (emissionColour, emissionLuminance) = (Vector3.One, 0f);
        foreach (var (input, value) in inputs)
        {
            var colour = value.Length >= 3 ? new Vector3(value[0], value[1], value[2]) : new Vector3(value[0]);
            var number = value[0];
            switch (input)
            {
                case "base_weight": open.BaseWeight = number; break;
                case "base_color": material.Color = new Vector4(colour, 1); break;
                case "base_diffuse_roughness": open.BaseDiffuseRoughness = number; break;
                case "base_metalness": material.Metallic = number; break;
                case "specular_weight": open.SpecularWeight = number; break;
                case "specular_color": open.SpecularColor = colour; break;
                case "specular_roughness": material.Roughness = number; break;
                case "specular_ior": material.Ior = number; break;
                case "specular_roughness_anisotropy": open.SpecularRoughnessAnisotropy = number; break;
                case "transmission_weight": open.TransmissionWeight = number; break;
                case "transmission_color": open.TransmissionColor = colour; break;
                case "transmission_depth": open.TransmissionDepth = number; break;
                case "subsurface_weight": open.SubsurfaceWeight = number; break;
                case "subsurface_color": open.SubsurfaceColor = colour; break;
                case "subsurface_radius": open.SubsurfaceRadius = number; break;
                case "subsurface_radius_scale": open.SubsurfaceRadiusScale = colour; break;
                case "coat_weight": open.CoatWeight = number; break;
                case "coat_color": open.CoatColor = colour; break;
                case "coat_roughness": open.CoatRoughness = number; break;
                case "coat_roughness_anisotropy": open.CoatRoughnessAnisotropy = number; break;
                case "coat_ior": open.CoatIor = number; break;
                case "coat_darkening": open.CoatDarkening = number; break;
                case "fuzz_weight": open.FuzzWeight = number; break;
                case "fuzz_color": open.FuzzColor = colour; break;
                case "fuzz_roughness": open.FuzzRoughness = number; break;
                case "thin_film_weight": open.ThinFilmWeight = number; break;
                case "thin_film_thickness": open.ThinFilmThickness = number; break;
                case "thin_film_ior": open.ThinFilmIor = number; break;
                case "emission_luminance": emissionLuminance = number; break;
                case "emission_color": emissionColour = colour; break;
                case "geometry_thin_walled": open.GeometryThinWalled = number != 0; break;
                default: throw new ArgumentException($"{name}: no input {input}");
            }
        }
        material.Emission = emissionColour * emissionLuminance;
        return material;
    }

    /// <summary>The sphere lit by the sun, exposed at one, as linear floats.</summary>
    private static float[] Draw(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Sphere sphere)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value.Position = CameraPlace;
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(FieldOfView, 0.1f, 100) with { Jitter = true };
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        var material = stage.Resources.Add(sphere.Name, MaterialOf(sphere.Name, sphere.Inputs));
        stage.Place(stage.Mesh(sphere.Name, Mesh3D.Sphere(Radius, 192, 96, material)), Vector3.Zero);
        var placed = Transform3D.At(Vector3.Zero) with
        {
            Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, SunTravels, Vector3.UnitY)),
        };
        stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = SunLux });
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = Width, Height = Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "openpbr sphere");
        try
        {
            return stage.DrawInto(target, GatheredFrames, JitterCycle);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A renderer's pictures of every sphere, one after another, made the first time by
    /// <paramref name="program"/> run with <paramref name="arguments"/>, the scene and the picture, and kept by what
    /// the scene and the script that draws it are, and who drew it; none where the program is not there.</summary>
    private static float[]? Reference(string folder, string program, string[] arguments, string by)
    {
        var scene = Describe();
        var script = arguments.FirstOrDefault(argument => argument.EndsWith(".py", StringComparison.Ordinal)) is { } file && File.Exists(file)
            ? File.ReadAllText(file) : "";
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scene + script)))[..16].ToLowerInvariant();
        var picture = Path.Combine(References.Folder, "materialx", by == "materialx" ? $"spheres-{key}.bin" : $"spheres-{by}-{key}.bin");
        if (!File.Exists(picture))
        {
            if (!File.Exists(program)) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            // Runs side by side must never read a half-written picture.
            var pending = $"{picture}.{Guid.NewGuid():N}.part";
            var described = Path.ChangeExtension(pending, ".json");
            File.WriteAllText(described, scene);
            var started = Stopwatch.StartNew();
            var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.ArgumentList.Add(described);
            start.ArgumentList.Add(pending);
            using var drawing = Process.Start(start)!;
            var said = drawing.StandardOutput.ReadToEndAsync();
            var complained = drawing.StandardError.ReadToEndAsync();
            drawing.WaitForExit();
            if (drawing.ExitCode != 0 || !File.Exists(pending))
                throw new Exception($"{by} could not draw the OpenPBR spheres: {complained.Result}\n{said.Result}");
            File.Move(described, Path.ChangeExtension(picture, ".json"), overwrite: true);
            File.Move(pending, picture, overwrite: true);
            Console.WriteLine($"{by} drew the OpenPBR spheres in {started.Elapsed.TotalSeconds:0} s");
        }
        return MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(picture)).ToArray();
    }

    private static string Describe()
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string Numbers(IEnumerable<float> values) => "[" + string.Join(", ", values.Select(Number)) + "]";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{{\"width\": {Width}, \"height\": {Height}, \"field_of_view\": {Number(FieldOfView)}, ");
        text.Append($"\"camera\": {Numbers([CameraPlace.X, CameraPlace.Y, CameraPlace.Z])}, \"radius\": {Number(Radius)}, ");
        text.Append($"\"light\": {{\"direction\": {Numbers([SunTravels.X, SunTravels.Y, SunTravels.Z])}, \"intensity\": {Number(SunLux)}, \"colour\": [1, 1, 1]}}, ");
        text.Append("\"materials\": [");
        text.AppendJoin(", ", Spheres.Select(sphere => $"{{\"name\": \"{sphere.Name}\", \"inputs\": {{" +
            string.Join(", ", sphere.Inputs.Select(input => $"\"{input.Input}\": {(input.Value.Length == 1 ? Number(input.Value[0]) : Numbers(input.Value))}")) + "}}"));
        text.Append("]}");
        return text.ToString();
    }

    // Across the long axis of the highlight, measure sudden changes in slope in the saved
    // picture's 8-bit levels. The nine cell averages miss grain between adjacent triangles.
    private static double HighlightRipple(float[] linear)
    {
        int Red(int x, int y) => (int)(Math.Clamp(Lighting.Encoded(Math.Max(linear[(y * (int)Width + x) * 4], 0)), 0, 1) * 255 + 0.5f);
        double squares = 0;
        var count = 0;
        for (var y = 102; y <= 139; y++)
            for (var x = 139; x <= 230; x++)
            {
                var change = 2 * Red(x, y) - Red(x - 1, y) - Red(x + 1, y);
                squares += change * change;
                count++;
            }
        return Math.Sqrt(squares / count);
    }

    private static void Save(float[] linear, string file)
    {
        var bytes = new byte[Width * Height * 4];
        for (var at = 0; at < bytes.Length; at++)
            bytes[at] = at % 4 == 3 ? (byte)255 : (byte)(Math.Clamp(Lighting.Encoded(Math.Max(linear[at], 0)), 0, 1) * 255 + 0.5f);
        File.WriteAllBytes(file, Fluxion.Image.Image.EncodePng(bytes, (int)Width, (int)Height));
    }

    /// <summary>The sphere's nine cells, inside the square its outline holds, ours against another renderer's.</summary>
    private static void Compare(float[] ours, float[] theirs, string what, string whose, float tolerance, Action<bool, string> check, bool report)
    {
        var view = CameraView3D.From(Camera3D.Perspective(FieldOfView, 0.1f, 100), Transform3D.At(CameraPlace), Width, Height, 0);
        var middle = Pixel(Vector3.Zero);
        var side = (Pixel(new Vector3(Radius, 0, 0)).X - middle.X) * 2 * 0.7f / Cells;
        var cells = new List<(float Ours, float Theirs)>();
        for (var row = 0; row < Cells; row++)
            for (var column = 0; column < Cells; column++)
            {
                var (left, top) = (middle.X + (column - Cells / 2f) * side, middle.Y + (row - Cells / 2f) * side);
                cells.Add((Mean(ours, left, top, side), Mean(theirs, left, top, side)));
            }
        var brightest = cells.Max(cell => cell.Theirs);
        var worst = cells.Max(cell => MathF.Abs(cell.Ours - cell.Theirs) / MathF.Max(cell.Theirs, brightest * Darkest));
        if (report)
            Console.WriteLine($"{what}, against {whose}: at worst {worst:P1}  " + string.Join("  ", cells.Select(cell => $"{cell.Ours:0.####}/{cell.Theirs:0.####}")));
        check(Limit.AtMost(worst, tolerance), $"{what}: the sphere's cells are within {tolerance:P0} of {whose} (at worst {worst:P1})");

        Vector2 Pixel(Vector3 place)
        {
            var clip = Vector4.Transform(new Vector4(place, 1), view.PlainViewProjection);
            return new Vector2((clip.X / clip.W + 1) / 2 * Width, (1 - clip.Y / clip.W) / 2 * Height);
        }

        static float Mean(float[] picture, float left, float top, float side)
        {
            var (sum, count) = (0f, 0);
            for (var y = (int)MathF.Ceiling(top); y < (int)(top + side); y++)
                for (var x = (int)MathF.Ceiling(left); x < (int)(left + side); x++, count++)
                {
                    var at = (y * (int)Width + x) * 4;
                    sum += 0.2126f * picture[at] + 0.7152f * picture[at + 1] + 0.0722f * picture[at + 2];
                }
            return sum / Math.Max(count, 1);
        }
    }
}
