// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Custom surface shaders, .shader3d files: read, their own numbers and their
/// defaults found, a mistake said at the file's own line and column and what the engine keeps refused; drawn, each
/// material's own numbers used, two shaders with a helper of the same name each drawn with its own, a shader that cannot
/// be drawn drawn plain, what a lit surface emits and how see-through a blended one is as a shader says, sorted and
/// weighted.</summary>
static class SurfaceShaders
{
    private const float Share = 0.05f, Least = 0.01f;
    private const int Block = 2;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly Vector3 Paint = new(0.2f, 0.4f, 0.8f), WallColour = new(0.5f, 0.5f, 0.5f), Red = new(1, 0, 0);

    private const string Tinted = """
        uniform Look : 3 {
            vec4 tint = vec4(1.0, 1.0, 1.0, 1.0);
        }

        vec3 paint(vec3 colour) {
            return colour * tint.rgb;
        }

        fragment {
            ALBEDO = paint(ALBEDO);
        }
        """;
    private const string Swapped = """
        vec3 paint(vec3 colour) {
            return vec3(colour.b, colour.g, colour.r);
        }

        fragment {
            ALBEDO = paint(ALBEDO);
            if (ALPHA > 0.0) {
                return;
            }
            ALBEDO = vec3(0.0);
        }
        """;
    private const string Glowing = """
        uniform Glow : 3 {
            vec3 glow = vec3(0.25, 0.5, 0.75);
            float pulse = 0.0;
        }

        fragment {
            ALBEDO = vec3(0.0);
            METALLIC = 0.0;
            EMISSION = glow * (1.0 + pulse * sin(TIME));
        }
        """;
    private const string Faded = """
        fragment {
            ALPHA = 0.5;
        }
        """;
    private const string Broken = """
        fragment {
            ALBEDO = vec2(1.0, 0.0);
        }
        """;

    public static void Reading(Action<bool, string> check)
    {
        check(SurfaceShader3D.Read("plain", SurfaceShader3D.Plain).Problem is null, "a plain surface shader reads");
        var template = SurfaceShader3D.Read("template", SurfaceShader3D.Template);
        check(template.Problem is null && template.Values is [{ Name: "tint", Kind: SurfaceValueKind.Vec4 } tint] && tint.Default == Vector4.One,
            $"a new surface shader's tint is its own number, white at first ({template.Problem})");
        var numbers = SurfaceShader3D.Read("numbers", "uniform Look : 3 {\n    float speed = 2.5;\n    vec3 tint = vec3(0.5, -1.0, 2.0);\n    int count = 3;\n" +
                                                      "    vec2 spread = vec2(0.25);\n}\nfragment {\n    ALBEDO = ALBEDO * tint * speed * float(count) + vec3(spread, TIME);\n}\n");
        check(numbers.Problem is null && numbers.Values.Count == 4
              && numbers.Values[0] == new SurfaceValue("speed", SurfaceValueKind.Float, new Vector4(2.5f))
              && numbers.Values[1] == new SurfaceValue("tint", SurfaceValueKind.Vec3, new Vector4(0.5f, -1, 2, 0))
              && numbers.Values[2] == new SurfaceValue("count", SurfaceValueKind.Int, new Vector4(3))
              && numbers.Values[3].Default == new Vector4(0.25f) && numbers.ReadsTime && !numbers.WritesNormalMap,
            $"a surface shader's own numbers, their kinds and defaults, negatives and one number for a vector's all ({numbers.Problem})");
        check(SurfaceShader3D.Read("early", "fragment {\n    ALBEDO = vec3(1.0, 0.0, 0.0);\n    return;\n}\n").Problem is null,
            "a surface shader's stage may return early");
        Said(check, "a mistake", Broken, "2:");
        Said(check, "a mistake on the first line", "fragment { ALBEDO = vec2(1.0, 0.0); }", "1:");
        Said(check, "the engine's output", "fragment {\n    target = vec4(1.0);\n}\n", "2:5: `target` is the engine's");
        Said(check, "a block at another slot", "uniform Look : 4 {\n    float speed = 1.0;\n}\nfragment {\n}\n", "at slot 3: `Look` is at 4");
        Said(check, "no fragment stage", "uniform Look : 3 {\n    float speed = 1.0;\n}\n", "no fragment stage");
        Said(check, "a vertex stage", "vertex {\n}\nfragment {\n}\n", "1:1: `vertex`");
        Said(check, "a picture of its own", "texture2d noise : 0;\nfragment {\n}\n", "1:1: `texture2d`: a 3D shader binds nothing of its own");
        Said(check, "an include", "#include \"view.fxs\"\nfragment {\n}\n", "1:1: `#`");
        Said(check, "a number of a kind the material cannot keep", "uniform Look : 3 {\n    bool on = true;\n}\nfragment {\n}\n", "2:5: `bool on`");
        Said(check, "an engine function", "fragment {\n    ALBEDO = material_colour(0u).rgb;\n}\n", "2:");
    }

    private static void Said(Action<bool, string> check, string what, string text, string expected)
    {
        var problem = SurfaceShader3D.Read(what, text).Problem;
        check(problem is not null && problem.Contains(expected, StringComparison.Ordinal),
            $"a surface shader with {what} cannot be drawn, and says so where it is: \"{problem}\" has \"{expected}\"");
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Drawn(graphics, files, path, check);
        Emitting(graphics, files, path, check);
        WhileCompiling(graphics, files, path, check);
        foreach (var transparency in (ReadOnlySpan<Transparency3D>)[Transparency3D.Sorted, Transparency3D.WeightedBlended])
            SeeThrough(graphics, files, path, transparency, check);
    }

    /// <summary>A stage lit by nothing, its light read as it is: exposed at one, no curve, scRGB at 80 nits.</summary>
    internal static Stage Dark(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        return stage;
    }

    internal static float[] Draw(Stage stage)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "surface shader test");
        try
        {
            return stage.DrawInto(target, 2);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    internal static Entity Quad(Stage stage, string name, Handle<Material> material, Vector3 at, float size = 0.8f) =>
        stage.Place(stage.Mesh(name, Mesh3D.Plane(size, material)), at, FacingCamera);

    internal static Vector3 Around(Stage stage, float[] picture, Vector3 place)
    {
        var at = stage.PixelOf(place);
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = at.Y - Block; y <= at.Y + Block; y++)
            for (var x = at.X - Block; x <= at.X + Block; x++, count++)
            {
                var index = (y * (int)stage.Graphics.Width + x) * 4;
                sum += new Vector3(picture[index], picture[index + 1], picture[index + 2]);
            }
        return sum / count;
    }

    internal static bool Close(Vector3 measured, Vector3 expected) =>
        Limit.AtMost(Vector3.Abs(measured - expected), Vector3.Max(Vector3.Abs(expected) * Share, new Vector3(Least)));

    internal static string Said(Vector3 colour) => $"({colour.X:0.###}, {colour.Y:0.###}, {colour.Z:0.###})";

    /// <summary>Four unlit quads of one colour: tinted by a shader as their material says, the same shader at its
    /// default, another shader whose helper has the same name, and one that cannot be drawn.</summary>
    private static void Drawn(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var (tinted, swapped, broken) = (SurfaceShader3D.Read("tinted", Tinted), SurfaceShader3D.Read("swapped", Swapped), SurfaceShader3D.Read("broken", Broken));
        Handle<Material> Painted(string name, SurfaceShader3D surface, Vector4? tint = null)
        {
            var material = new Material { Name = name, Color = new Vector4(Paint, 1), Unlit = true, Surface = stage.Resources.Add(name, surface) };
            if (tint is { } given) material.SurfaceValues["tint"] = given;
            return stage.Resources.Add(name, material);
        }
        var places = new[] { new Vector3(-1.5f, 0, 0), new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(1.5f, 0, 0) };
        Quad(stage, "tinted", Painted("tinted", tinted, new Vector4(1, 0.5f, 0, 1)), places[0]);
        Quad(stage, "default", Painted("default", tinted), places[1]);
        Quad(stage, "swapped", Painted("swapped", swapped), places[2]);
        Quad(stage, "broken", Painted("broken", broken), places[3]);
        var picture = Draw(stage);
        var expected = new[] { Paint * new Vector3(1, 0.5f, 0), Paint, new Vector3(Paint.Z, Paint.Y, Paint.X), Paint };
        var what = new[] { "tinted by its material's own number", "at the shader's default", "by another shader with a helper of the same name",
            "plain, its shader not drawable" };
        for (var index = 0; index < places.Length; index++)
        {
            var measured = Around(stage, picture, places[index]);
            check(Close(measured, expected[index]), $"{path}: a surface shader's quad {what[index]}: {Said(expected[index])} ({Said(measured)})");
        }
    }

    /// <summary>A lit ball whose shader makes it black and emitting, in a room lit by nothing: what it emits is what is
    /// seen.</summary>
    private static void Emitting(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var glowing = SurfaceShader3D.Read("glowing", Glowing);
        var material = stage.Resources.Add("glowing", new Material { Name = "glowing", Color = Vector4.One, Roughness = 0.8f, Surface = stage.Resources.Add("glowing", glowing) });
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.8f, 48, 24, material)), Vector3.Zero);
        var picture = Draw(stage);
        var measured = Around(stage, picture, new Vector3(0, 0, 0.8f));
        var expected = new Vector3(0.25f, 0.5f, 0.75f);
        check(Close(measured, expected), $"{path}: a lit surface emits what its shader says: {Said(expected)} ({Said(measured)})");

        // A picture read somewhere else than where the pixel is: the left half shows the right half's colour.
        const string Turned = "fragment {\n    ALBEDO = vec3(0.0);\n    EMISSION = emissionPicture(vec2(1.0 - UV.x, UV.y)) * EMISSION_COLOR;\n}\n";
        var halves = stage.Resources.Add("halves", Picture.FromRgba(2, 1, [255, 0, 0, 255, 0, 0, 255, 255], PictureSampling.Nearest));
        var turned = stage.Resources.Add("turned", new Material
        {
            Name = "turned", Roughness = 1, Emission = new Vector3(0.5f), EmissionPicture = halves, Surface = stage.Resources.Add("turned", SurfaceShader3D.Read("turned", Turned)),
        });
        var left = new Vector3(-0.2f, 0, 1);
        Quad(stage, "turned", turned, new Vector3(0, 0, 1));
        measured = Around(stage, Draw(stage), left);
        check(Close(measured, new Vector3(0, 0, 0.5f)), $"{path}: a surface shader reads its material's emission picture where it likes: blue ({Said(measured)})");
    }

    /// <summary>A shader no run has seen, first met in the middle of a game: the frame does not wait for it, its surface is drawn
    /// plain, and as the shader says once that is compiled.</summary>
    private static void WhileCompiling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const double MostCompileSeconds = 120;
        using var stage = Dark(graphics, files, path);
        // Ever another shade of green, so that no kept shader fits.
        var green = 0.5f + Random.Shared.NextSingle() / 4;
        var text = string.Create(CultureInfo.InvariantCulture, $"fragment {{\n    ALBEDO = vec3(0.0, {green:0.0000000}, 0.0);\n}}\n");
        SceneRenderer3D.Repeatable = false;
        try
        {
            Draw(stage);
            Quad(stage, "late", stage.Resources.Add("late", new Material { Name = "late", Color = new Vector4(Paint, 1), Unlit = true, Surface = stage.Resources.Add("late", SurfaceShader3D.Read("late", text)) }), Vector3.Zero);
            var plain = Around(stage, Draw(stage), Vector3.Zero);
            check(Close(plain, Paint), $"{path}: a surface whose shader is still compiled is drawn plain: {Said(Paint)} ({Said(plain)})");
            var (clock, expected, shown) = (Stopwatch.StartNew(), new Vector3(0, green, 0), plain);
            while (!Close(shown, expected) && clock.Elapsed.TotalSeconds < MostCompileSeconds)
            {
                Thread.Sleep(20);
                shown = Around(stage, Draw(stage), Vector3.Zero);
            }
            check(Close(shown, expected), $"{path}: and as its shader says once it is there, {clock.Elapsed.TotalSeconds:0.0} s later: {Said(expected)} ({Said(shown)})");
        }
        finally
        {
            SceneRenderer3D.Repeatable = true;
        }
    }

    /// <summary>A red sheet, solid as its material says, made half see-through by its shader, over a grey wall.</summary>
    private static void SeeThrough(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Transparency3D transparency, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var wall = stage.Resources.Add("grey", new Material { Name = "grey", Color = new Vector4(WallColour, 1), Unlit = true });
        Quad(stage, "wall", wall, new Vector3(0, 0, -1), 20);
        var sheet = stage.Resources.Add("faded", new Material
        {
            Name = "faded", Color = new Vector4(Red, 1), Unlit = true, AlphaMode = AlphaMode3D.Blend, Transparency = transparency,
            Surface = stage.Resources.Add("faded", SurfaceShader3D.Read("faded", Faded)),
        });
        Quad(stage, "sheet", sheet, Vector3.Zero, 2);
        var picture = Draw(stage);
        var measured = Around(stage, picture, Vector3.Zero);
        var expected = Red * 0.5f + WallColour * 0.5f;
        check(Close(measured, expected), $"{path}: a blended surface as see-through as its shader says, {transparency}: {Said(expected)} ({Said(measured)})");
    }
}
