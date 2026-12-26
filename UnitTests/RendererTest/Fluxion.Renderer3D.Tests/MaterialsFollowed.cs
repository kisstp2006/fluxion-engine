// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>Materials changed while they are drawn: made see-through, cut out and solid again, seen from behind, toon and outlined, on the
/// mesh's own surfaces and on an entity that wears one; the shadow of what stands still as its holes grow; and pictures, a shader and a
/// material that come only after what is drawn with them.</summary>
static class MaterialsFollowed
{
    private static readonly Vector3 Red = new(1, 0, 0), Green = new(0, 1, 0), Blue = new(0, 0, 1);
    private const string PictureName = "res://late.png", ShaderName = "res://late.shader3d", MaterialName = "res://late.mat3d";
    /// <summary>Frames after which what stands still has its shadow kept.</summary>
    private const int StillFrames = 45;
    /// <summary>The most light a shadow lets through.</summary>
    private const float Shadowed = 0.15f;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var worn in (bool[])[false, true])
        {
            Manners(graphics, files, path, worn, check);
            Outlined(graphics, files, path, worn, check);
        }
        Holes(graphics, files, path, check);
        PicturedHoles(graphics, files, path, check);
        Late(graphics, files, path, check);
    }

    /// <param name="worn">Whether the entity wears the material over its mesh's own.</param>
    private static void Manners(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool worn, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        SurfaceShaders.Quad(stage, "wall", stage.Resources.Add("wall", new Material { Color = new Vector4(Red, 1), Unlit = true }), new Vector3(0, 0, -1), 20);
        var handle = stage.Resources.Add("sheet", new Material { Color = new Vector4(Green, 0.5f), Unlit = true });
        var material = stage.Resources.Get(handle)!;
        var own = stage.Resources.Add("own", new Material { Color = new Vector4(Blue, 1), Unlit = true });
        var sheet = SurfaceShaders.Quad(stage, "sheet", worn ? own : handle, Vector3.Zero, 2);
        if (worn) sheet.Add(new Material3D { Material = handle });
        void Shows(Vector3 expected, string what)
        {
            var measured = SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Vector3.Zero);
            check(SurfaceShaders.Close(measured, expected), $"{path}: a material {(worn ? "worn" : "of a mesh")} {what}: {SurfaceShaders.Said(expected)} ({SurfaceShaders.Said(measured)})");
        }
        void Change(Action change)
        {
            change();
            material.Changed();
        }
        var halfway = (Red + Green) * 0.5f;
        Shows(Green, "is solid at first");
        Change(() => material.AlphaMode = AlphaMode3D.Blend);
        Shows(halfway, "made see-through while it is drawn");
        Change(() => material.Transparency = Transparency3D.WeightedBlended);
        Shows(halfway, "and in no order");
        Change(() => (material.AlphaMode, material.AlphaCutoff) = (AlphaMode3D.Mask, 0.6f));
        Shows(Red, "cut out where its alpha is less");
        Change(() => material.AlphaCutoff = 0.4f);
        Shows(Green, "and where it is enough");
        Change(() => material.AlphaMode = AlphaMode3D.Opaque);
        Shows(Green, "solid again");
        sheet.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);
        Shows(Red, "is not seen from behind");
        Change(() => material.DoubleSided = true);
        Shows(Green, "until it has two sides");
        Change(() => material.DoubleSided = false);
        Shows(Red, "and not once it has one again");
    }

    /// <summary>A ball made toon and given an outline: a ring is drawn round it, and gone with it.</summary>
    private static void Outlined(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool worn, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        SurfaceShaders.Quad(stage, "wall", stage.Resources.Add("wall", new Material { Color = new Vector4(Red, 1), Unlit = true }), new Vector3(0, 0, -3), 40);
        var handle = stage.Resources.Add("ball", new Material { Color = new Vector4(Blue, 1), Unlit = true });
        var material = stage.Resources.Get(handle)!;
        const float Radius = 1, Width = 0.3f;
        var ball = stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, 48, 24, worn ? default : handle)), Vector3.Zero);
        if (worn) ball.Add(new Material3D { Material = handle });
        var ring = new Vector3(Radius + Width / 2, 0, 0);
        Vector3 Ring() => SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), ring);
        var before = Ring();
        material.Toon = new ToonSurface { OutlineWidthMode = OutlineWidth3D.World, OutlineWidth = Width, OutlineColor = Green, OutlineLightingMix = 0 };
        material.Changed();
        var outlined = Ring();
        material.Toon.OutlineWidthMode = OutlineWidth3D.None;
        material.Changed();
        var after = Ring();
        check(SurfaceShaders.Close(before, Red) && SurfaceShaders.Close(outlined, Green) && SurfaceShaders.Close(after, Red),
            $"{path}: a ball whose {(worn ? "worn" : "own")} material is made toon while it is drawn has its outline, and loses it with it ({SurfaceShaders.Said(before)}, {SurfaceShaders.Said(outlined)}, {SurfaceShaders.Said(after)})");
    }

    /// <summary>A sheet that stands still over a floor: its shadow goes once it is all hole, and comes back.</summary>
    private static void Holes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Lux = 100_000, Grey = 0.8f;
        using var stage = Shadows.Lit(graphics, files, path, new Vector3(0, 4, 6), new Vector3(0, 0, 0.5f), Lux * Grey / MathF.PI);
        Shadows.Sun(stage, Lux, -Vector3.UnitY).Add(new Shadow3D());
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(20, Lighting.Matte(stage, "floor", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero);
        var handle = stage.Resources.Add("sheet", new Material { Color = new Vector4(1, 1, 1, 0.5f), AlphaMode = AlphaMode3D.Mask, AlphaCutoff = 0.4f, DoubleSided = true });
        var material = stage.Resources.Get(handle)!;
        stage.Place(stage.Mesh("sheet", Mesh3D.Plane(2, handle)), new Vector3(0, 3, 0));
        float Floor(int frames) => Shadows.At(stage, stage.Draw(frames), Vector3.Zero);
        var shaded = Floor(StillFrames);
        material.AlphaCutoff = 0.6f;
        material.Changed();
        var lit = Floor(3);
        material.AlphaCutoff = 0.4f;
        material.Changed();
        var again = Floor(3);
        check(Limit.AtMost(shaded, lit * Shadowed) && Limit.AtMost(again, lit * Shadowed), $"{path}: what stands still casts the shadow of the holes it has now ({shaded}, {lit}, {again})");
    }

    /// <summary>A sheet that stands still over a floor, cut out by a picture that comes late and changes: its shadow is that of the picture there is.</summary>
    private static void PicturedHoles(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string HolesName = "res://holes.png";
        const float Lux = 100_000, Grey = 0.8f;
        const int Side = 4;
        static byte[] OfAlpha(byte alpha)
        {
            var pixels = new byte[Side * Side * 4];
            Array.Fill(pixels, alpha);
            return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new Fluxion.Image.PngOptions { KeepAlpha = true });
        }
        using var stage = Shadows.Lit(graphics, files, path, new Vector3(0, 4, 6), new Vector3(0, 0, 0.5f), Lux * Grey / MathF.PI);
        stage.Resources.AddLoader(new PictureLoader(new PictureFiles(files) { ForArray = !stage.Renderer.Materials.Bindless }));
        files.Lay(HolesName, OfAlpha(0));
        try
        {
            Shadows.Sun(stage, Lux, -Vector3.UnitY).Add(new Shadow3D());
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(20, Lighting.Matte(stage, "floor", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero);
            var picture = stage.Resources.LoadAsync<Picture>(HolesName);
            stage.Place(stage.Mesh("sheet", Mesh3D.Plane(2, stage.Resources.Add("sheet", new Material { Picture = picture, AlphaMode = AlphaMode3D.Mask, DoubleSided = true }))), new Vector3(0, 3, 0));
            float Floor(int frames) => Shadows.At(stage, stage.Draw(frames), Vector3.Zero);
            var before = Floor(StillFrames);
            stage.Resources.FinishAll();
            var clear = Floor(3);
            files.Lay(HolesName, OfAlpha(byte.MaxValue));
            stage.Resources.Reload([HolesName]);
            stage.Resources.FinishAll();
            var whole = Floor(3);
            check(Limit.AtMost(before, clear * Shadowed) && Limit.AtMost(whole, clear * Shadowed),
                $"{path}: what stands still casts the shadow of the picture it is cut out by, come late and changed ({before}, {clear}, {whole})");
        }
        finally
        {
            files.Lay(HolesName, null);
        }
    }

    /// <summary>What is drawn before its picture, its shader or its material is there is drawn as those say once they are, with nobody telling it.</summary>
    private static void Late(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var materials = new MaterialFiles(files, new PictureFiles(files) { ForArray = !stage.Renderer.Materials.Bindless });
        stage.Resources.AddLoader(new PictureLoader(materials.Pictures));
        stage.Resources.AddLoader(new SurfaceShaderLoader(materials.Shaders));
        stage.Resources.AddLoader(new MaterialLoader(materials, stage.Resources));
        const int Side = 4;
        var pixels = new byte[Side * Side * 4];
        for (var at = 0; at < pixels.Length; at += 4) (pixels[at + 1], pixels[at + 3]) = (255, 255);
        files.Lay(PictureName, Fluxion.Image.Image.EncodePng(pixels, Side, Side));
        files.Lay(ShaderName, "fragment {\n    ALBEDO = vec3(0.0, 0.0, 1.0);\n}\n"u8.ToArray());
        files.Lay(MaterialName, """{ "shading": "unlit", "albedo_color": [0, 1, 0, 0.5], "transparency": "alpha" }"""u8.ToArray());
        try
        {
            SurfaceShaders.Quad(stage, "wall", stage.Resources.Add("wall", new Material { Color = new Vector4(Red, 1), Unlit = true }), new Vector3(0, 0, -1), 20);
            var places = new[] { new Vector3(-1.2f, 0, 0), Vector3.Zero, new Vector3(1.2f, 0, 0) };
            var pictured = stage.Resources.Add("pictured", new Material { Unlit = true, Picture = stage.Resources.LoadAsync<Picture>(PictureName) });
            var shaded = stage.Resources.Add("shaded", new Material { Unlit = true, Surface = stage.Resources.LoadAsync<SurfaceShader3D>(ShaderName) });
            var late = stage.Resources.LoadAsync<Material>(MaterialName);
            SurfaceShaders.Quad(stage, "pictured", pictured, places[0], 1);
            SurfaceShaders.Quad(stage, "shaded", shaded, places[1], 1);
            SurfaceShaders.Quad(stage, "late", late, places[2], 1);
            check(stage.Resources.StateOf(late) == ResourceState.Loading, $"{path}: a material that is still on its way ({stage.Resources.StateOf(late)}, {stage.Resources.ErrorOf(late)})");
            Vector3[] Seen()
            {
                var picture = SurfaceShaders.Draw(stage);
                return [.. places.Select(place => SurfaceShaders.Around(stage, picture, place))];
            }
            var before = Seen();
            check(SurfaceShaders.Close(before[0], Vector3.One) && SurfaceShaders.Close(before[1], Vector3.One), $"{path}: plain before they are there ({string.Join(", ", before.Select(SurfaceShaders.Said))})");
            stage.Resources.FinishAll();
            var after = Seen();
            check(SurfaceShaders.Close(after[0], Green) && SurfaceShaders.Close(after[1], Blue) && SurfaceShaders.Close(after[2], (Red + Green) * 0.5f),
                $"{path}: a picture, a shader and a see-through material that came after what is drawn with them ({string.Join(", ", after.Select(SurfaceShaders.Said))})");

            // The files change, and what is drawn with them.
            void Change(string name, string text)
            {
                files.Lay(name, Encoding.UTF8.GetBytes(text));
                stage.Resources.Reload([name]);
                stage.Resources.FinishAll();
            }
            Change(ShaderName, "fragment {\n    ALBEDO = vec3(0.0, 1.0, 0.0);\n}\n");
            Change(MaterialName, """{ "shading": "unlit", "albedo_color": [0, 0, 1, 0.5] }""");
            after = Seen();
            check(SurfaceShaders.Close(after[1], Green) && SurfaceShaders.Close(after[2], Blue), $"{path}: a shader's file and a material's, changed while they are drawn ({string.Join(", ", after.Select(SurfaceShaders.Said))})");

            // A mistake in the file keeps the last good one on the surface; another file with a mistake does not.
            Change(ShaderName, "fragment {\n    ALBEDO = nothing;\n}\n");
            check(SurfaceShaders.Close(Seen()[1], Green), $"{path}: the last good shader is drawn while its file has a mistake ({stage.Resources.Get(stage.Resources.Get(shaded)!.Surface)?.Problem})");
            Change(ShaderName, "fragment {\n    ALBEDO = vec3(1.0, 0.0, 0.0);\n}\n");
            check(SurfaceShaders.Close(Seen()[1], Red), $"{path}: and the mended one once it is");
            stage.Resources.Get(shaded)!.Surface = stage.Resources.Add("wrong", SurfaceShader3D.Read("wrong", "fragment {\n    ALBEDO = nothing;\n}\n"));
            check(SurfaceShaders.Close(Seen()[1], Vector3.One), $"{path}: a surface given a shader that never was good is plain");
        }
        finally
        {
            foreach (var name in (string[])[PictureName, ShaderName, MaterialName]) files.Lay(name, null);
        }
    }
}
