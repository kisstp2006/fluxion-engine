// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>Materials made of nodes, as they are drawn: a picture that goes through nodes lies as one that a material has itself, relief too; what is worked
/// out at each place; corners that move; a number that somebody drags compiles nothing; and a function of the project's own, changed while it is worn.</summary>
static class DrawnGraphs
{
    private const string Paint = "res://paint.mtlx", Plain = "res://plain.mat3d", Quarters = "res://quarters.png", Bumps = "res://bumps.png", Functions = "res://functions.fxs";
    private const float Side = 1.6f;
    private const int PictureSide = 64;
    /// <summary>Of eight bits: what is rounded otherwise on another way.</summary>
    private const int Rounding = 2;
    private static readonly Vector3 Middle = Vector3.Zero;

    /// <summary>One, but nobody can say so before it is drawn: what goes through it needs a shader.</summary>
    private const string One = """
        <noise2d name="spots" type="float" />
        <clamp name="one" type="float"><input name="in" type="float" nodename="spots" /><input name="low" type="float" value="1" /></clamp>
        """;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var laid = new[] { Paint, Plain, Quarters, Bumps, Functions };
        try
        {
            Lies(graphics, files, path, check);
            StandsOut(graphics, files, path, check);
            FacesAsItDoes(graphics, files, path, check);
            Looks(graphics, files, path, check);
            AtEachPlace(graphics, files, path, check);
            Moves(graphics, files, path, check);
            Dragged(graphics, files, path, check);
            OwnFunctions(graphics, files, path, check);
        }
        finally
        {
            foreach (var one in laid) files.Lay(one, null);
        }
    }

    private static void Lay(GameFiles files, string path, string text) => files.Lay(path, Encoding.UTF8.GetBytes(text));

    private static string Document(string inside) => $"<materialx version=\"1.39\">\n{inside}\n</materialx>";

    private static Handle<Material> Worn(Stage stage, string path)
    {
        var material = stage.Resources.Load<Material>(path);
        stage.Resources.FinishAll();
        return material;
    }

    private static void Read(Stage stage, GameFiles files)
    {
        var materials = new MaterialFiles(files, new PictureFiles(files) { ForArray = !stage.Renderer.Materials.Bindless });
        stage.Resources.AddLoader(new PictureLoader(materials.Pictures));
        stage.Resources.AddLoader(new SurfaceShaderLoader(materials.Shaders));
        stage.Resources.AddLoader(new MaterialLoader(materials, stage.Resources));
    }

    /// <summary>The most that two pictures differ by anywhere, of 255.</summary>
    private static int Apart(byte[] first, byte[] second)
    {
        var most = 0;
        for (var at = 0; at < first.Length; at++) most = Math.Max(most, Math.Abs(first[at] - second[at]));
        return most;
    }

    /// <summary>The same thing under the same light, once in a material's file and once in a graph.</summary>
    private static (byte[] Plain, byte[] Graph) Both(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string plain, string graph, Action<bool, string> check, float? squeezed = null)
    {
        Lay(files, Plain, plain);
        Lay(files, Paint, Document(graph));
        var pictures = new List<byte[]>();
        foreach (var worn in (string[])[Plain, Paint])
        {
            using var stage = Lighting.Lit(graphics, files, path, out _);
            stage.Camera.Get<Camera3D>().Value.Jitter = false;
            Read(stage, files);
            stage.World.Spawn(new Transform3D { Rotation = Quaternion.CreateFromYawPitchRoll(0.6f, -0.7f, 0), Scale = Vector3.One }, new DirectionalLight3D { Illuminance = 3000 });
            var material = Worn(stage, worn);
            check(worn == Plain || !stage.Resources.Get(material)!.Surface.IsNone, $"{path}: what goes through nodes is worked out by a shader");
            // A turned one too, whose own axes are not the world's.
            SurfaceShaders.Quad(stage, "flat", material, new Vector3(-0.9f, 0, 0), Side);
            stage.Place(stage.Mesh("turned", squeezed is { } size ? Squeezed(Mesh3D.Sphere(0.6f, 48, 24, material), size) : Mesh3D.Box(new Vector3(1), material)), new Vector3(1, 0.1f, 0), Quaternion.CreateFromYawPitchRoll(0.7f, 0.5f, 0.4f));
            pictures.Add(stage.Draw(3));
        }
        return (pictures[0], pictures[1]);
    }

    /// <summary>Four colours, so that a picture that is turned or upside down is another.</summary>
    private static void Lies(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var texels = new byte[PictureSide * PictureSide * 4];
        for (var y = 0; y < PictureSide; y++)
            for (var x = 0; x < PictureSide; x++)
            {
                var (right, low) = (x >= PictureSide / 2, y >= PictureSide / 2);
                ReadOnlySpan<byte> colour = right ? low ? [230, 220, 40, 255] : [40, 200, 60, 255] : low ? [50, 80, 220, 255] : [220, 40, 40, 255];
                colour.CopyTo(texels.AsSpan((y * PictureSide + x) * 4));
            }
        files.Lay(Quarters, Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide));
        var (plain, graph) = Both(graphics, files, path, $$"""{ "albedo_texture": "{{Quarters}}", "roughness": 0.6 }""", One + """
            <image name="quarters" type="color3"><input name="file" type="filename" value="quarters.png" colorspace="srgb_texture" /></image>
            <multiply name="both" type="color3"><input name="in1" type="color3" nodename="quarters" /><input name="in2" type="float" nodename="one" /></multiply>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="base_color" type="color3" nodename="both" /><input name="specular_roughness" type="float" value="0.6" /></open_pbr_surface>
            """, check);
        check(Apart(plain, graph) <= Rounding, $"{path}: a picture that goes through nodes lies as a material's own ({Apart(plain, graph)} of 255 apart)");
    }

    private static void StandsOut(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var texels = new byte[PictureSide * PictureSide * 4];
        for (var y = 0; y < PictureSide; y++)
            for (var x = 0; x < PictureSide; x++)
            {
                var (across, down) = (0.5f * MathF.Sin(x * MathF.Tau / PictureSide), 0.35f * MathF.Cos(y * MathF.Tau / PictureSide));
                var at = (y * PictureSide + x) * 4;
                (texels[at], texels[at + 1], texels[at + 2], texels[at + 3]) = (Byte(across), Byte(down), Byte(MathF.Sqrt(1 - across * across - down * down)), 255);
            }
        files.Lay(Bumps, Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide));
        var (plain, graph) = Both(graphics, files, path, $$"""{ "normal_texture": "{{Bumps}}", "normal_scale": 0.8, "roughness": 0.5 }""", One + """
            <image name="bumps" type="vector3"><input name="file" type="filename" value="bumps.png" /></image>
            <multiply name="strength" type="float"><input name="in1" type="float" nodename="one" /><input name="in2" type="float" value="0.8" /></multiply>
            <normalmap name="relief" type="vector3"><input name="in" type="vector3" nodename="bumps" /><input name="scale" type="float" nodename="strength" /></normalmap>
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" value="1, 1, 1" /><input name="specular_roughness" type="float" value="0.5" /><input name="geometry_normal" type="vector3" nodename="relief" />
            </open_pbr_surface>
            """, check);
        check(Apart(plain, graph) <= Rounding, $"{path}: relief that goes through nodes stands out as a material's own ({Apart(plain, graph)} of 255 apart)");

        static byte Byte(float value) => (byte)MathF.Round((value / 2 + 0.5f) * 255);
    }

    /// <summary>A graph that gives the surface the way it faces already changes nothing, also where the picture's places are squeezed to a line.</summary>
    private static void FacesAsItDoes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Own = """
            <normal name="own" type="vector3"><input name="space" type="string" value="world" /></normal>
            <multiply name="kept" type="vector3"><input name="in1" type="vector3" nodename="own" /><input name="in2" type="float" nodename="one" /></multiply>
            """, LeansNowhere = """
            <constant name="up" type="vector3"><input name="value" type="vector3" value="0.5, 0.5, 1" /></constant>
            <normalmap name="kept" type="vector3"><input name="in" type="vector3" nodename="up" /><input name="scale" type="float" nodename="one" /></normalmap>
            """;
        foreach (var (what, normal) in ((string, string)[])[("the way it faces, given back by a graph,", Own), ("relief that leans nowhere", LeansNowhere)])
            foreach (var (where, size) in ((string, float)[])[("a line", 1), ("a speck", 1e-4f)])
            {
                var (plain, graph) = Both(graphics, files, path, """{ "roughness": 0.5 }""", One + normal + """
                    <open_pbr_surface name="skin" type="surfaceshader">
                      <input name="base_color" type="color3" value="1, 1, 1" /><input name="specular_roughness" type="float" value="0.5" /><input name="geometry_normal" type="vector3" nodename="kept" />
                    </open_pbr_surface>
                    """, check, squeezed: size);
                check(Apart(plain, graph) <= Rounding, $"{path}: {what} changes nothing where the picture is squeezed to {where} ({Apart(plain, graph)} of 255 apart)");
            }
    }

    /// <summary>The picture squeezed more and more round the thing, from a tenth of its height to a hundred thousandth, and all of it so
    /// large as <paramref name="size"/> of a picture.</summary>
    private static Mesh3D Squeezed(Mesh3D mesh, float size)
    {
        const float Least = -5, Most = -1, Middle = 0.5f;
        static float Left(float round) => MathF.Pow(10, float.Lerp(Most, Least, round));
        return new Mesh3D(mesh.Positions, mesh.Normals, [.. mesh.Uvs.Select(uv => new Vector2(Middle) + new Vector2(uv.X, uv.X + uv.Y * Left(uv.X)) * size)], mesh.Indices, mesh.Surfaces);
    }

    /// <summary>What only the material's file says, and no shader: the shade and the outline of a drawn one, and the coat of a real one.</summary>
    private static void Looks(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Coloured = One + """<multiply name="both" type="color3"><input name="in1" type="color3" value="0.8, 0.3, 0.2" /><input name="in2" type="float" nodename="one" /></multiply>""";
        var (plain, graph) = Both(graphics, files, path, """
            { "shading": "toon", "albedo_color": [0.8, 0.3, 0.2, 1], "toon": { "shade_color": [0.1, 0.1, 0.6], "shading_toony": 0.95, "outline_width_mode": "world", "outline_width": 0.03, "outline_color": [0, 0.5, 0], "outline_lighting_mix": 0 } }
            """, Coloured + """
            <toon_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" nodename="both" /><input name="shade_color" type="color3" value="0.1, 0.1, 0.6" /><input name="shading_toony" type="float" value="0.95" />
              <input name="outline" type="string" value="world" /><input name="outline_width" type="float" value="0.03" /><input name="outline_color" type="color3" value="0, 0.5, 0" /><input name="outline_lighting_mix" type="float" value="0" />
            </toon_surface>
            """, check);
        check(Apart(plain, graph) <= Rounding, $"{path}: a drawn surface has the shade and the outline that the graph says ({Apart(plain, graph)} of 255 apart)");
        // The shade is worked out too, and the colour is not.
        (plain, graph) = Both(graphics, files, path, """
            { "shading": "toon", "albedo_color": [0.9, 0.9, 0.2, 1], "toon": { "shade_color": [0.4, 0.15, 0.1], "shading_toony": 0.95 } }
            """, Coloured + """
            <multiply name="darker" type="color3"><input name="in1" type="color3" nodename="both" /><input name="in2" type="float" value="0.5" /></multiply>
            <toon_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" value="0.9, 0.9, 0.2" /><input name="shade_color" type="color3" nodename="darker" /><input name="shading_toony" type="float" value="0.95" />
            </toon_surface>
            """, check);
        check(Apart(plain, graph) <= Rounding, $"{path}: the colour in the shade is worked out as well ({Apart(plain, graph)} of 255 apart)");
        (plain, graph) = Both(graphics, files, path, """
            { "shading": "openpbr", "albedo_color": [0.8, 0.3, 0.2, 1], "roughness": 0.7, "openpbr": { "coat_weight": 1, "coat_color": [0.4, 0.9, 0.4], "coat_roughness": 0.3 } }
            """, Coloured + """
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" nodename="both" /><input name="specular_roughness" type="float" value="0.7" />
              <input name="coat_weight" type="float" value="1" /><input name="coat_color" type="color3" value="0.4, 0.9, 0.4" /><input name="coat_roughness" type="float" value="0.3" />
            </open_pbr_surface>
            """, check);
        check(Apart(plain, graph) <= Rounding, $"{path}: a coat lies over what nodes work out ({Apart(plain, graph)} of 255 apart)");
    }

    private static void AtEachPlace(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Lay(files, Paint, Document("""
            <ramp4 name="ramp" type="color3">
              <input name="valuetl" type="color3" value="1, 0, 0" /><input name="valuetr" type="color3" value="0, 1, 0" />
              <input name="valuebl" type="color3" value="0, 0, 1" /><input name="valuebr" type="color3" value="0, 0, 0" />
            </ramp4>
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_weight" type="float" value="0" /><input name="specular_weight" type="float" value="0" />
              <input name="emission_color" type="color3" nodename="ramp" /><input name="emission_luminance" type="float" value="1" />
            </open_pbr_surface>
            """));
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Read(stage, files);
        SurfaceShaders.Quad(stage, "ramp", Worn(stage, Paint), Middle, Side);
        var picture = SurfaceShaders.Draw(stage);
        foreach (var (across, up) in ((float, float)[])[(0.25f, 0.75f), (0.75f, 0.75f), (0.25f, 0.25f), (0.5f, 0.5f)])
        {
            var measured = SurfaceShaders.Around(stage, picture, new Vector3((across - 0.5f) * Side, (up - 0.5f) * Side, 0));
            var expected = new Vector3((1 - across) * up, across * up, (1 - across) * (1 - up));
            check(SurfaceShaders.Close(measured, expected), $"{path}: a ramp is worked out at each place, its top the top: {SurfaceShaders.Said(measured)} for {SurfaceShaders.Said(expected)}");
        }
    }

    private static void Moves(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Lay(files, Paint, Document("""
            <surface_unlit name="skin" type="surfaceshader"><input name="emission_color" type="color3" value="0, 1, 0" /></surface_unlit>
            <displacement name="moved" type="displacementshader" fluxion_reach="3"><input name="offset" type="vector3" value="2, 0, 0" /></displacement>
            <surfacematerial name="M" type="material"><input name="surfaceshader" type="surfaceshader" nodename="skin" /><input name="displacementshader" type="displacementshader" nodename="moved" /></surfacematerial>
            """));
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Read(stage, files);
        stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(1), Worn(stage, Paint))), Middle);
        var picture = SurfaceShaders.Draw(stage);
        var (before, after) = (SurfaceShaders.Around(stage, picture, new Vector3(0, 0, 0.5f)), SurfaceShaders.Around(stage, picture, new Vector3(2, 0, 0.5f)));
        check(before.Length() < 0.01f && after.Y > 0.5f, $"{path}: corners go where a graph has them: {SurfaceShaders.Said(before)} where it was, {SurfaceShaders.Said(after)} where it is");
    }

    private static void Dragged(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        static string Glowing(string red, string more = "") => Document($"""
            {One}
            <multiply name="glow" type="color3"><input name="in1" type="color3" value="{red}, 0.5, 0.25" /><input name="in2" type="float" nodename="one" /></multiply>
            {more}
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_weight" type="float" value="0" /><input name="specular_weight" type="float" value="0" />
              <input name="emission_color" type="color3" nodename="{(more.Length > 0 ? "less" : "glow")}" /><input name="emission_luminance" type="float" value="1" />
            </open_pbr_surface>
            """);
        Lay(files, Paint, Glowing("0.1"));
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Read(stage, files);
        var handle = Worn(stage, Paint);
        var material = stage.Resources.Get(handle)!;
        SurfaceShaders.Quad(stage, "glow", handle, Middle, Side);
        Vector3 Seen() => SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Middle);
        var first = Seen();
        check(SurfaceShaders.Close(first, new Vector3(0.1f, 0.5f, 0.25f)), $"{path}: a number of a graph that is open to be changed: {SurfaceShaders.Said(first)}");
        var shader = stage.Resources.Get(material.Surface);
        foreach (var red in (string[])["0.3", "0.625", "0.9"])
        {
            Lay(files, Paint, Glowing(red));
            stage.Resources.Reload([Paint]);
            stage.Resources.FinishAll();
            var measured = Seen();
            check(ReferenceEquals(stage.Resources.Get(material.Surface), shader) && SurfaceShaders.Close(measured, new Vector3(float.Parse(red, System.Globalization.CultureInfo.InvariantCulture), 0.5f, 0.25f)),
                $"{path}: dragged to {red} it is seen by the very same shader: {SurfaceShaders.Said(measured)}");
        }
        Lay(files, Paint, Glowing("0.9", "<multiply name=\"less\" type=\"color3\"><input name=\"in1\" type=\"color3\" nodename=\"glow\" /><input name=\"in2\" type=\"float\" value=\"0.5\" /></multiply>"));
        stage.Resources.Reload([Paint]);
        stage.Resources.FinishAll();
        var more = Seen();
        check(ReferenceEquals(stage.Resources.Get(handle), material) && !ReferenceEquals(stage.Resources.Get(material.Surface), shader) && SurfaceShaders.Close(more, new Vector3(0.45f, 0.25f, 0.125f)),
            $"{path}: one node more is another shader for the same material: {SurfaceShaders.Said(more)}");
    }

    private static void OwnFunctions(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        static string Halved(string by) => $"// Less of it.\nvec3 less([[colour]] vec3 colour, [[value(0.5)]] float much) {{\n    return colour * much * {by};\n}}\n";
        Lay(files, Functions, Halved("1.0"));
        Lay(files, Paint, Document($"""
            {One}
            <multiply name="glow" type="color3"><input name="in1" type="color3" value="0.8, 0.4, 0.2" /><input name="in2" type="float" nodename="one" /></multiply>
            <fluxion_code name="own" type="color3" fluxion_file="{Functions}" fluxion_function="less"><input name="colour" type="color3" nodename="glow" /></fluxion_code>
            <surface_unlit name="skin" type="surfaceshader"><input name="emission_color" type="color3" nodename="own" /></surface_unlit>
            """));
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Read(stage, files);
        SurfaceShaders.Quad(stage, "own", Worn(stage, Paint), Middle, Side);
        var (white, half) = (SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Middle), new Vector3(0.4f, 0.2f, 0.1f));
        check(SurfaceShaders.Close(white, half), $"{path}: a function of the project's own is a node: {SurfaceShaders.Said(white)}");
        Lay(files, Functions, Halved("0.5"));
        stage.Resources.Reload([Functions]);
        stage.Resources.FinishAll();
        var after = SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Middle);
        check(SurfaceShaders.Close(after, half / 2), $"{path}: and changed it is another for all that have it: {SurfaceShaders.Said(after)}");
        Lay(files, Functions, Halved("mistaken"));
        stage.Resources.Reload([Functions]);
        stage.Resources.FinishAll();
        var mistaken = SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Middle);
        check(SurfaceShaders.Close(mistaken, half / 2), $"{path}: with a mistake in it the last good one is drawn: {SurfaceShaders.Said(mistaken)}");
    }
}
