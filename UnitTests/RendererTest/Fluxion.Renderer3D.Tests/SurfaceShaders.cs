// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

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
    private static readonly Vector3 Paint = new(0.2f, 0.4f, 0.8f), WallColour = new(0.5f, 0.5f, 0.5f), Red = new(1, 0, 0), Glow = new(0.25f, 0.5f, 0.75f);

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
        var template = SurfaceShader3D.Read("template", SurfaceShader3D.Kind.Template);
        check(template.Problem is null && template.Values is [{ Name: "tint", Type: ShaderType.Vec3 } tint] && tint.Default == new Vector4(1, 1, 1, 0) && tint.Hints.Get<LinearColorAttribute>() is not null,
            $"a new surface shader's tint is its own colour, white at first ({template.Problem})");
        var numbers = SurfaceShader3D.Read("numbers", "uniform Look {\n    float speed = 2.5;\n    vec3 tint = vec3(0.5, -1.0, 2.0);\n    int count = 3;\n" +
                                                      "    vec2 spread = vec2(0.25);\n}\nfragment {\n    ALBEDO = ALBEDO * tint * speed * float(count) + vec3(spread, TIME);\n}\n");
        check(numbers.Problem is null && numbers.Values is [{ Name: "speed", Type: ShaderType.Float, Default.X: 2.5f }, { Name: "tint", Type: ShaderType.Vec3 } second,
                  { Name: "count", Type: ShaderType.Int, Default.X: 3 }, { Name: "spread", Type: ShaderType.Vec2 } last] && second.Default == new Vector4(0.5f, -1, 2, 0)
              && last.Default == new Vector4(0.25f, 0.25f, 0, 0) && numbers.ReadsTime && !numbers.WritesNormalMap && !numbers.WritesAlpha,
            $"a surface shader's own numbers, their kinds and defaults, negatives and one number for a vector's all ({numbers.Problem})");
        check(SurfaceShader3D.Read("early", "fragment {\n    ALBEDO = vec3(1.0, 0.0, 0.0);\n    return;\n}\n").Problem is null,
            "a surface shader's stage may return early");
        check(SurfaceShader3D.Read("older", "uniform Look : 3 {\n    float speed = 1.0;\n}\nfragment {\n    ALBEDO *= speed;\n}\n").Problem is null, "a file that says its block's slot, as they had to, still reads");
        check(SurfaceShader3D.Read("one", Tinted).Number == SurfaceShader3D.Read("other", Tinted).Number && SurfaceShader3D.Read("one", Tinted).Number != SurfaceShader3D.Read("one", Swapped).Number,
            "the same text has the same number, and another has another");
        Said(check, "a mistake", Broken, "2:");
        Said(check, "a mistake on the first line", "fragment { ALBEDO = vec2(1.0, 0.0); }", "1:");
        Said(check, "the engine's output", "fragment {\n    target = vec4(1.0);\n}\n", "2:5: `target`: the engine draws the pixel");
        Said(check, "holes of its own", "fragment {\n    discard;\n}\n", "2:5: `discard`: holes are the material's");
        Said(check, "a second block", "uniform Look { float speed; }\nuniform More { float size; }\nfragment {\n}\n", "2:1: the values of a 3D shader are one uniform block");
        Said(check, "no stage", "uniform Look {\n    float speed = 1.0;\n}\n", "there is no stage");
        Said(check, "a vertex stage that does not say how far it moves", "vertex {\n    VERTEX.y += 1.0;\n}\nfragment {\n}\n", "1:1: say how far the vertex stage moves a point at most");
        Said(check, "a surface's word in the vertex stage", "[[reach(1)]] vertex {\n    VERTEX *= ALBEDO;\n}\n", "2:15: `ALBEDO` is there in the fragment stage alone");
        Said(check, "a corner's word in the fragment stage", "fragment {\n    ALBEDO = VERTEX;\n}\n", "2:14: `VERTEX` is there in the vertex stage alone");
        Said(check, "a picture sampled in the vertex stage", "texture2d high;\n[[reach(1)]] vertex {\n    VERTEX.y += sample(high, UV).r;\n}\n", "3:17: `sample`: a vertex stage reads its pictures with `sample_level");
        var moving = SurfaceShader3D.Read("moving", "[[reach(0.5)]] vertex {\n    VERTEX += NORMAL * sin(TIME + WORLD_POSITION.x) * 0.5;\n}\n");
        check(moving is { Problem: null, MovesCorners: true, SaysSurface: false, Reach: 0.5f, MovesWithTime: true, MovesByPlace: true },
            $"a surface shader may move the corners alone, and tells what by ({moving.Problem})");
        var still = SurfaceShader3D.Read("still", "[[reach(2)]] vertex {\n    VERTEX *= 2.0;\n}\nfragment {\n    ALBEDO *= sin(TIME) + WORLD_POSITION;\n}\n");
        check(still is { Problem: null, MovesCorners: true, SaysSurface: true, MovesWithTime: false, MovesByPlace: false, ReadsTime: true },
            $"what the surface follows its corners need not ({still.Problem})");
        Said(check, "an include", "#include \"view.fxs\"\nfragment {\n}\n", "1:1: a 3D shader is one file, and includes nothing");
        Said(check, "a number of a kind the material cannot keep", "uniform Look {\n    mat4 turned;\n}\nfragment {\n    ALBEDO = (turned * vec4(1.0)).rgb;\n}\n", "2:10: `turned`");
        Said(check, "an engine function", "fragment {\n    ALBEDO = material_colour(0u).rgb;\n}\n", "2:");
        Said(check, "a picture too many", string.Concat(Enumerable.Range(0, 17).Select(index => $"texture2d picture_{index};\n"))
            + $"fragment {{\n    ALBEDO = {string.Join(" + ", Enumerable.Range(0, 17).Select(index => $"sample(picture_{index}, UV).rgb"))};\n}}\n", "17:11: a 3D shader has at most 16 pictures");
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
        OwnPictures(graphics, files, path, check);
        ManyValues(graphics, files, path, check);
        InEveryShading(graphics, files, path, check);
        Side(graphics, files, path, check);
        WhileCompiling(graphics, files, path, check);
        OneRefused(graphics, files, path, check);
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

    /// <summary>A shader with pictures of its own: a quad whose material gives them, and one whose material leaves them to what stands for them.</summary>
    private static void OwnPictures(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Text = """
            texture2d snow;
            [[numbers, black]] texture2d amount;
            [[normal]] texture2d bumps;

            float across(vec2 place) {
                return sample_level(amount, place, 0.0).r;
            }

            fragment {
                ivec2 size = texture_size(snow, 0);
                ALBEDO = vec3(sample(snow, UV).r, across(UV), size.x > 1 ? 0.25 : sample(bumps, UV).b);
            }
            """;
        using var stage = Dark(graphics, files, path);
        var surface = SurfaceShader3D.Read("snowy", Text);
        check(surface.Problem is null, $"{path}: a shader with three pictures of its own ({surface.Problem})");
        var shader = stage.Resources.Add("snowy", surface);
        // Half as bright a light as white is 188 of 255 as a colour, and 128 as a number.
        const byte HalfColour = 188, HalfNumber = 128;
        const int Side = 2;
        byte[] All(byte value) => [.. Enumerable.Repeat(value, Side * Side * 4)];
        var given = new Material { Name = "given", Unlit = true, Surface = shader };
        given.SurfacePictures["snow"] = stage.Resources.Add("snow", Picture.FromRgba(Side, Side, All(HalfColour)));
        given.SurfacePictures["amount"] = stage.Resources.Add("amount", Picture.FromRgba(Side, Side, All(HalfNumber), linear: true));
        var places = new[] { new Vector3(-0.6f, 0, 0), new Vector3(0.6f, 0, 0) };
        Quad(stage, "given", stage.Resources.Add("given", given), places[0]);
        Quad(stage, "left", stage.Resources.Add("left", new Material { Name = "left", Unlit = true, Surface = shader }), places[1]);
        var picture = Draw(stage);
        var (measured, stands) = (Around(stage, picture, places[0]), Around(stage, picture, places[1]));
        check(Close(measured, new Vector3(0.5f, 0.5f, 0.25f)), $"{path}: a shader reads the pictures its material gives, one as a colour, one as numbers, and how large they are ({Said(measured)})");
        check(Close(stands, new Vector3(1, 0, 1)), $"{path}: white, black and flat stand for those it does not give ({Said(stands)})");
        given.SurfacePictures["snow"] = given.SurfacePictures["amount"];
        given.SurfacePictures.Remove("amount");
        given.Changed();
        measured = Around(stage, Draw(stage), places[0]);
        check(measured.Y < Least && Close(measured, new Vector3(measured.X, 0, 0.25f)), $"{path}: and what it gives later ({Said(measured)})");
    }

    /// <summary>As many numbers as a shader may have, more than a material has room for: each material's own, given back when its shader goes.</summary>
    private static void ManyValues(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Count = 64;
        var text = "uniform Look {\n" + string.Concat(Enumerable.Range(0, Count).Select(index => $"    vec4 colour_{index} = vec4(0.0, 0.0, 0.001, 0.0);\n")) + "}\nfragment {\n    ALBEDO = vec3(0.0);\n"
                   + string.Concat(Enumerable.Range(0, Count).Select(index => $"    ALBEDO += colour_{index}.rgb;\n")) + "}\n";
        using var stage = Dark(graphics, files, path);
        var shader = stage.Resources.Add("many", SurfaceShader3D.Read("many", text));
        Material Made(string name, Vector3 first, Vector3 last)
        {
            var material = new Material { Name = name, Unlit = true, Surface = shader };
            (material.SurfaceValues["colour_0"], material.SurfaceValues[$"colour_{Count - 1}"]) = (new Vector4(first, 0), new Vector4(last, 0));
            return material;
        }
        var (one, other) = (Made("one", new(0.5f, 0, 0), new(0, 0.25f, 0)), Made("other", new(0, 0.75f, 0), new(0.125f, 0, 0)));
        var places = new[] { new Vector3(-0.6f, 0, 0), new Vector3(0.6f, 0, 0) };
        Quad(stage, "one", stage.Resources.Add("one", one), places[0]);
        Quad(stage, "other", stage.Resources.Add("other", other), places[1]);
        const float Rest = (Count - 2) * 0.001f;
        var picture = Draw(stage);
        var (first, second) = (Around(stage, picture, places[0]), Around(stage, picture, places[1]));
        check(Close(first, new Vector3(0.5f, 0.25f, Rest)) && Close(second, new Vector3(0.125f, 0.75f, Rest)), $"{path}: {Count} numbers of each of two materials ({Said(first)}, {Said(second)})");
        var before = stage.Renderer.Materials.MaterialCount;
        for (var round = 0; round < 3; round++)
        {
            one.Surface = default;
            Draw(stage);
            one.Surface = shader;
            first = Around(stage, Draw(stage), places[0]);
        }
        check(Close(first, new Vector3(0.5f, 0.25f, Rest)) && stage.Renderer.Materials.MaterialCount == before,
            $"{path}: and they take the same place again after they were let go ({Said(first)}, {before} places, then {stage.Renderer.Materials.MaterialCount})");
    }

    /// <summary>One shader on a surface of each shading: what it says it gives off is what is seen in a room without a light, and how it is lit follows its colour.</summary>
    private static void InEveryShading(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var shader = stage.Resources.Add("glowing", SurfaceShader3D.Read("glowing", Glowing));
        var shadings = Enum.GetValues<Shading3D>().Where(shading => shading != Shading3D.Unlit).ToArray();
        for (var index = 0; index < shadings.Length; index++)
        {
            var name = shadings[index].ToString();
            Quad(stage, name, stage.Resources.Add(name, new Material { Name = name, Shading = shadings[index], Surface = shader }), PlaceOf(index, 0.6f));
            Quad(stage, $"{name} without", stage.Resources.Add($"{name} without", new Material { Name = name, Shading = shadings[index], Color = new Vector4(0, 0, 0, 1), Emission = Glow }), PlaceOf(index, -0.6f));
        }
        // A toon surface is shown through a curve of its own, which takes this much off every colour, however bright the display.
        const float TakenByNeutral = 0.04f;
        var picture = Draw(stage);
        for (var index = 0; index < shadings.Length; index++)
        {
            var expected = Glow - new Vector3(shadings[index] == Shading3D.Toon ? TakenByNeutral : 0);
            var (measured, without) = (Around(stage, picture, PlaceOf(index, 0.6f)), Around(stage, picture, PlaceOf(index, -0.6f)));
            check(Close(measured, expected) && Close(without, expected), $"{path}: a {shadings[index]} surface gives off what its shader says, as one does whose material says it ({Said(measured)}, {Said(without)})");
        }
        Vector3 PlaceOf(int index, float up) => new((index - (shadings.Length - 1) / 2f) * 1.1f, up, 0);
    }

    /// <summary>Many shaders side by side, each drawn as it says; one leaves the picture and what ran it goes, and one changes and takes no more place than before.</summary>
    private static void Side(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Across = 5, Down = 4, Count = Across * Down;
        const float Apart = 0.5f, Size = 0.4f;
        using var stage = Dark(graphics, files, path);
        string TextOf(int index, float blue) => string.Create(CultureInfo.InvariantCulture, $"fragment {{\n    ALBEDO = vec3({(index % Across + 1f) / Across:0.00}, {(index / Across + 1f) / Down:0.00}, {blue:0.0000});\n}}\n");
        Vector3 ColourOf(int index, float blue) => new((index % Across + 1f) / Across, (index / Across + 1f) / Down, blue);
        Vector3 PlaceOf(int index) => new((index % Across - (Across - 1) / 2f) * Apart, (index / Across - (Down - 1) / 2f) * Apart, 0);
        Handle<SurfaceShader3D> ShaderOf(int index, float blue) => stage.Resources.Add($"shader {index} {blue}", SurfaceShader3D.Read($"shader {index}", TextOf(index, blue)));
        var materials = new Material[Count];
        for (var index = 0; index < Count; index++)
        {
            materials[index] = new Material { Name = $"material {index}", Unlit = true, Surface = ShaderOf(index, 0.5f) };
            Quad(stage, $"quad {index}", stage.Resources.Add($"material {index}", materials[index]), PlaceOf(index), Size);
        }
        var clock = Stopwatch.StartNew();
        var picture = Draw(stage);
        Console.WriteLine($"  {path}: the first picture with {Count} shaders after {clock.Elapsed.TotalSeconds:0.0} s");
        var wrong = Enumerable.Range(0, Count).Where(index => !Close(Around(stage, picture, PlaceOf(index)), ColourOf(index, 0.5f))).ToList();
        check(wrong.Count == 0 && stage.Renderer.CustomSurfaces == Count, $"{path}: {Count} shaders side by side, the first picture of them after {clock.Elapsed.TotalSeconds:0.0} s, are each drawn as they say: not {string.Join(", ", wrong)}");

        materials[0].Surface = default;
        const int Changes = 10;
        for (var change = 1; change <= Changes; change++)
        {
            materials[1].Surface = ShaderOf(1, change / (float)Changes);
            picture = Draw(stage);
        }
        var (plain, changed) = (Around(stage, picture, PlaceOf(0)), Around(stage, picture, PlaceOf(1)));
        check(Close(plain, Vector3.One) && Close(changed, ColourOf(1, 1)) && stage.Renderer.CustomSurfaces == Count - 1,
            $"{path}: one without its shader and one changed {Changes} times leave nothing behind ({stage.Renderer.CustomSurfaces} kept, {Said(plain)}, {Said(changed)})");
    }

    /// <summary>A shader the language takes and Direct3D 11 does not, which cannot tell how often its picture is read: it alone is drawn plain and says why, on
    /// a solid surface and on a see-through one beside others.</summary>
    private static void OneRefused(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Endless = """
            texture2d snow;
            fragment {
                float place = UV.x;
                vec3 sum = vec3(0.0);
                while (place < 1000000.0) {
                    sum = max(sum, sample(snow, vec2(place, UV.y)).rgb);
                    place = place * 1.5 + sum.r + 1.0;
                }
                ALBEDO = sum * vec3(0.0, 1.0, 0.0);
            }
            """;
        foreach (var isSolid in (ReadOnlySpan<bool>)[true, false])
        {
            using var stage = Dark(graphics, files, path);
            var (endless, good) = (SurfaceShader3D.Read("endless", Endless), SurfaceShader3D.Read("tinted", Tinted));
            Handle<Material> Made(string name, SurfaceShader3D shader)
            {
                var material = new Material { Name = name, Color = new Vector4(Paint, 1), Unlit = true, AlphaMode = isSolid ? AlphaMode3D.Opaque : AlphaMode3D.Blend, Surface = stage.Resources.Add(name, shader) };
                material.SurfaceValues["tint"] = new Vector4(1, 0, 0, 1);
                return stage.Resources.Add(name, material);
            }
            var places = new[] { new Vector3(-0.6f, 0, 0), new Vector3(0.6f, 0, 0) };
            Quad(stage, "endless", Made("endless", endless), places[0]);
            Quad(stage, "good", Made("good", good), places[1]);
            Draw(stage);
            var picture = Draw(stage);
            var (its, others) = (Around(stage, picture, places[0]), Around(stage, picture, places[1]));
            var what = isSolid ? "solid" : "see-through";
            check(Close(others, Paint * Vector3.UnitX), $"{path}: a {what} surface is drawn by its shader beside one whose shader may be refused ({Said(others)})");
            check(Close(its, endless.Problem is null ? Vector3.UnitY : Paint), $"{path}: which is drawn plain where it is, and as it says elsewhere ({Said(its)}, {endless.Problem?.ReplaceLineEndings(" ")})");
            check((endless.Problem is not null) == (graphics.Device.Backend == Backend.D3D11), $"{path}: only Direct3D 11 refuses it ({endless.Problem?.ReplaceLineEndings(" ")})");
        }
    }

    /// <summary>A shader no run has seen, first met in the middle of a game: the frame does not wait for it, its surface is drawn
    /// plain, and as the shader says once that is compiled.</summary>
    private static void WhileCompiling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const double MostCompileSeconds = 120, MostSeconds = 4;
        using var stage = Dark(graphics, files, path);
        // Ever another shade of green, so that no kept shader fits.
        var green = 0.5f + Random.Shared.NextSingle() / 4;
        var text = string.Create(CultureInfo.InvariantCulture, $"fragment {{\n    ALBEDO = vec3(0.0, {green:0.0000000}, 0.0);\n}}\n");
        SceneRenderer3D.Repeatable = false;
        try
        {
            Draw(stage);
            var material = stage.Resources.Add("late", new Material { Name = "late", Color = new Vector4(Paint, 1), Unlit = true, Surface = stage.Resources.Add("late", SurfaceShader3D.Read("late", text)) });
            Quad(stage, "late", material, Vector3.Zero);
            var plain = Around(stage, Draw(stage), Vector3.Zero);
            check(Close(plain, Paint) && stage.Renderer.IsCompiling, $"{path}: a surface whose shader is still compiled is drawn plain, and that it is compiled is told: {Said(Paint)} ({Said(plain)})");
            var (clock, expected, shown) = (Stopwatch.StartNew(), new Vector3(0, green, 0), plain);
            while (!Close(shown, expected) && clock.Elapsed.TotalSeconds < MostCompileSeconds)
            {
                Thread.Sleep(20);
                shown = Around(stage, Draw(stage), Vector3.Zero);
            }
            check(Close(shown, expected) && TestRun.IsInTime(graphics, clock.Elapsed, MostSeconds), $"{path}: and as its shader says once it is there, {clock.Elapsed.TotalSeconds:0.00} s later: {Said(expected)} ({Said(shown)})");

            var firstSeconds = clock.Elapsed.TotalSeconds;
            for (var frame = 0; frame < 200 && stage.Renderer.IsCompiling; frame++, Thread.Sleep(20)) Draw(stage);
            check(!stage.Renderer.IsCompiling, $"{path}: nothing is told of as compiled once all is there");
            // While another text of it has a mistake, or is still compiled, the last good one is drawn.
            var shader = stage.Resources.Get(material)!;
            var second = string.Create(CultureInfo.InvariantCulture, $"fragment {{\n    ALBEDO = vec3({green:0.0000000}, 0.0, 0.0);\n}}\n");
            shader.Surface = stage.Resources.Add("second", SurfaceShader3D.Read("second", second));
            shown = Around(stage, Draw(stage), Vector3.Zero);
            check(Close(shown, expected), $"{path}: a surface keeps the last shader it had while the next is compiled ({Said(shown)})");
            (clock, expected) = (Stopwatch.StartNew(), new Vector3(green, 0, 0));
            while (!Close(shown, expected) && clock.Elapsed.TotalSeconds < MostCompileSeconds)
            {
                Thread.Sleep(20);
                shown = Around(stage, Draw(stage), Vector3.Zero);
            }
            Console.WriteLine($"  {path}: a new shader is seen after {firstSeconds:0.00} s, and a changed one after {clock.Elapsed.TotalSeconds:0.00} s");
            check(Close(shown, expected) && TestRun.IsInTime(graphics, clock.Elapsed, MostSeconds), $"{path}: and has the next {clock.Elapsed.TotalSeconds:0.00} s later ({Said(shown)})");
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
