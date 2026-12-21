// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>MaterialX documents read as OpenPBR materials, on no device: an open_pbr_surface by the specification's
/// names, what it does not say being the specification's default; pictures followed through a nodegraph, an extract, a
/// multiply and a normal map, beside the document; a standard_surface by MaterialX's translation of it; a gltf_pbr and a
/// UsdPreviewSurface, what cannot be read said by name; what is not a document refused, a picture outside the project or
/// in tiles said, and a path naming its material; and a document read from disk, each picture kept as its use asks.</summary>
static class MaterialXImport
{
    private const float Close = 0.0001f;
    /// <summary>MaterialX's fuzz roughness for a sheen roughness of a half: a half to the power of 0.4.</summary>
    private const float HalfSheenFuzz = 0.7579f;
    private const float FuzzTolerance = 0.001f;
    private const string Paint = "res://paint";
    private const int PictureSide = 2, BytesPerTexel = 4;

    /// <summary>Pictures followed through a nodegraph: a packed one tiled, its green read; a colour one beside the
    /// document times a half; a normal map at half strength; all under the document's prefix.</summary>
    private const string GraphDocument = """
        <materialx version="1.39" fileprefix="textures/">
          <nodegraph name="graph">
            <tiledimage name="packed" type="color3">
              <input name="file" type="filename" value="orm.png" />
              <input name="uvtiling" type="vector2" value="2, 3" />
            </tiledimage>
            <extract name="rough" type="float">
              <input name="in" type="color3" nodename="packed" />
              <input name="index" type="integer" value="1" />
            </extract>
            <image name="albedo" type="color3">
              <input name="file" type="filename" value="../albedo.png" colorspace="srgb_texture" />
            </image>
            <multiply name="tinted" type="color3">
              <input name="in1" type="color3" nodename="albedo" />
              <input name="in2" type="color3" value="0.5, 0.5, 0.5" />
            </multiply>
            <image name="bumps" type="vector3"><input name="file" type="filename" value="bumps.png" /></image>
            <normalmap name="bent" type="vector3">
              <input name="in" type="vector3" nodename="bumps" />
              <input name="scale" type="float" value="0.5" />
            </normalmap>
            <output name="out_rough" type="float" nodename="rough" />
            <output name="out_color" type="color3" nodename="tinted" />
            <output name="out_normal" type="vector3" nodename="bent" />
          </nodegraph>
          <open_pbr_surface name="shader" type="surfaceshader">
            <input name="base_color" type="color3" nodegraph="graph" output="out_color" />
            <input name="specular_roughness" type="float" nodegraph="graph" output="out_rough" />
            <input name="geometry_normal" type="vector3" nodegraph="graph" output="out_normal" />
          </open_pbr_surface>
        </materialx>
        """;

    public static void Run(GameFiles files, string folder, Action<bool, string> check)
    {
        using var resources = new ResourceManager(files);
        Resources3D.MakeKeepable(resources);
        OpenPbr(resources, check);
        Graphs(resources, check);
        Standard(resources, check);
        GltfAndUsd(resources, check);
        Refused(resources, check);
        FromDisk(resources, folder, check);
    }

    /// <summary>Hands out a picture for each path it is asked for, the same one each time, and keeps what it was asked
    /// first for each.</summary>
    private sealed class Fake(ResourceManager resources)
    {
        private readonly Dictionary<string, Handle<Picture>> _given = [];

        public List<(string Path, PictureUse Use)> Asked { get; } = [];

        public Handle<Picture> Load(string path, PictureUse use)
        {
            if (_given.TryGetValue(path, out var given)) return given;
            Asked.Add((path, use));
            return _given[path] = resources.Add(path, Picture.Solid(255, 255, 255));
        }
    }

    private static bool Near(float value, float expected, float tolerance = Close) => MathF.Abs(value - expected) <= tolerance;

    /// <summary>What a reading said, after a check's words, where it said anything.</summary>
    private static string Told(IEnumerable<string> notes) => notes.Any() ? $" ({string.Join("; ", notes)})" : "";

    private static void OpenPbr(ResourceManager resources, Action<bool, string> check)
    {
        var document = MaterialX.Read("""
            <?xml version="1.0"?>
            <!-- a comment > with a bracket -->
            <materialx version="1.39" colorspace="lin_rec709">
              <open_pbr_surface name="shader" type="surfaceshader">
                <input name="base_color" type="color3" value="0.5, 0.25, 0.125" />
                <input name="base_metalness" type="float" value="0.5" />
                <input name="coat_weight" type="float" value="0.75" />
                <input name="geometry_thin_walled" type="boolean" value="true" />
              </open_pbr_surface>
              <surfacematerial name="Painted" type="material">
                <input name="surfaceshader" type="surfaceshader" nodename="shader" />
              </surfacematerial>
            </materialx>
            """, Paint, new Fake(resources).Load);
        check(document.Status == MaterialXStatus.Read && document.Surfaces.Count == 1 && document.Surfaces[0].Name == "Painted",
              "MaterialX: a document's surfacematerial is one material, by its name");
        var surface = document.Surfaces[0];
        var (material, open) = (surface.Material, surface.Material.OpenPbr);
        check(open is not null, "MaterialX: a surface is drawn by OpenPBR");
        if (open is null) return;
        check(material.Metallic == 0.5f && Near(material.Roughness, 0.3f), "MaterialX: base_metalness is the metalness, and the roughness unsaid the specification's 0.3");
        check(open.CoatWeight == 0.75f && Near(open.CoatIor, 1.6f) && open.GeometryThinWalled, "MaterialX: the coat's weight, its IOR unsaid 1.6, and a thin wall");
        check(surface.Notes.Count == 0, "MaterialX: an open_pbr_surface is read whole" + Told(surface.Notes));
        check(Near(material.Color.X, 0.5f) && Near(material.Color.Y, 0.25f) && Near(material.Color.Z, 0.125f), "MaterialX: a linear base colour is kept as it is");
        check(material.Emission == Vector3.Zero, "MaterialX: no light is given off until its luminance says so");
    }

    private static void Graphs(ResourceManager resources, Action<bool, string> check)
    {
        var fake = new Fake(resources);
        var surface = MaterialX.Read(GraphDocument, Paint, fake.Load).Surfaces[0];
        var (material, open) = (surface.Material, surface.Material.OpenPbr!);
        check(surface.Notes.Count == 0, "MaterialX: a nodegraph's images, extract, multiply and normal map are read whole" + Told(surface.Notes));
        (string, PictureUse)[] expected =
        [
            ("res://paint/albedo.png", PictureUse.Colour),
            ("res://paint/textures/orm.png", PictureUse.Data),
            ("res://paint/textures/bumps.png", PictureUse.Normal),
        ];
        check(fake.Asked.SequenceEqual(expected), "MaterialX: pictures are found beside the document under its prefix, each asked for as its use is: "
              + string.Join(", ", fake.Asked));
        check(!material.Picture.IsNone && Near(material.Color.X, 0.5f), "MaterialX: the base colour is its picture times the number it is multiplied by");
        var rough = open[OpenPbrInput.SpecularRoughness];
        check(!rough.IsNone && rough.Channel == PictureChannel.Green, "MaterialX: the roughness is read from the packed picture's green, as extracted");
        check(material.Roughness == 1, "MaterialX: a picture with no number has the number of one, and is read as it is");
        check(!material.NormalPicture.IsNone && material.NormalScale == 0.5f, "MaterialX: the normal map, at the strength its scale says");
        check(material.PictureScale == new Vector2(2, 3), "MaterialX: a tiled picture tiles the material's pictures");
    }

    private static void Standard(ResourceManager resources, Action<bool, string> check)
    {
        var surface = MaterialX.Read("""
            <materialx version="1.39">
              <standard_surface name="shader" type="surfaceshader">
                <input name="metalness" type="float" value="1" />
                <input name="specular" type="float" value="0.25" />
                <input name="sheen" type="float" value="0.5" />
                <input name="sheen_roughness" type="float" value="0.5" />
                <input name="thin_film_thickness" type="float" value="500" />
                <input name="emission" type="float" value="2" />
                <input name="subsurface_scale" type="float" value="3" />
              </standard_surface>
            </materialx>
            """, Paint, new Fake(resources).Load).Surfaces[0];
        var (material, open) = (surface.Material, surface.Material.OpenPbr!);
        check(material.Metallic == 1 && Near(material.Roughness, 0.2f), "MaterialX: a standard_surface's metalness, and its roughness unsaid 0.2");
        check(open.SpecularWeight == 1, "MaterialX: a metal's specular weight is one, as Standard Surface's specular does not scale its metal");
        check(open.FuzzWeight == 0.5f && Near(open.FuzzRoughness, HalfSheenFuzz, FuzzTolerance), "MaterialX: the sheen is the fuzz, its roughness to the power of 0.4");
        check(Near(open.ThinFilmThickness, 0.5f) && open.ThinFilmWeight == 1, "MaterialX: a thin film in nanometres is in micrometres, and covers the surface");
        check(Vector3.Distance(material.Emission, new Vector3(2)) <= Close, "MaterialX: an emission of two is two nits");
        check(open.SubsurfaceRadius == 3, "MaterialX: the subsurface scale is OpenPBR's radius");
    }

    private static void GltfAndUsd(ResourceManager resources, Action<bool, string> check)
    {
        var document = MaterialX.Read("""
            <materialx version="1.39">
              <gltf_pbr name="metal" type="surfaceshader">
                <input name="roughness" type="float" value="0.25" />
                <input name="sheen_color" type="color3" value="1, 0, 0" />
                <input name="iridescence_thickness" type="float" value="400" />
              </gltf_pbr>
              <UsdPreviewSurface name="usd" type="surfaceshader">
                <input name="diffuseColor" type="color3" nodename="noisy" />
                <input name="surprise" type="float" value="1" />
              </UsdPreviewSurface>
              <fractal3d name="noisy" type="color3" />
              <surfacematerial name="M" type="material"><input name="surfaceshader" type="surfaceshader" nodename="metal" /></surfacematerial>
              <surfacematerial name="U" type="material"><input name="surfaceshader" type="surfaceshader" nodename="usd" /></surfacematerial>
            </materialx>
            """, Paint, new Fake(resources).Load);
        check(document.Surfaces.Count == 2, "MaterialX: each surfacematerial is a material");
        if (document.Surfaces.Count != 2) return;
        var (gltf, usd) = (document.Surfaces[0], document.Surfaces[1]);
        check(gltf.Material.Metallic == 1 && gltf.Material.Roughness == 0.25f, "MaterialX: a gltf_pbr is metal unless it says otherwise, and as rough as it says");
        check(gltf.Material.OpenPbr!.FuzzWeight == 1 && Near(gltf.Material.OpenPbr.ThinFilmThickness, 0.4f), "MaterialX: a glTF sheen is a whole fuzz, its iridescence a thin film");
        check(usd.Notes.Count == 2 && usd.Notes[0].Contains("fractal3d") && usd.Notes[1].Contains("surprise"),
              "MaterialX: what cannot be read is said by name" + Told(usd.Notes));
        check(document.MaterialOf("res://a/paint.mtlx#U")?.Name == "U" && document.MaterialOf("res://a/paint.mtlx")?.Name == "M"
              && document.MaterialOf("res://a/paint.mtlx#Nothing") is null, "MaterialX: a path names its material after a #, or the first without one");
    }

    private static void Refused(ResourceManager resources, Action<bool, string> check)
    {
        var fake = new Fake(resources);
        foreach (var bad in (string[])["<scene></scene>", "<materialx><open_pbr_surface name=\"a\"", "just words"])
        {
            var refused = MaterialX.Read(bad, Paint, fake.Load);
            check(refused.Status == MaterialXStatus.BadDocument && refused.Notes.Count > 0, $"MaterialX: {bad} is refused, and why is said");
        }
        var empty = MaterialX.Read("<materialx version=\"1.39\"></materialx>", Paint, fake.Load);
        check(empty.Status == MaterialXStatus.NoMaterial && empty.Notes.Count > 0, "MaterialX: a document with no surface has no material");

        var surface = MaterialX.Read("""
            <materialx version="1.39">
              <image name="far" type="color3"><input name="file" type="filename" value="../../far.png" /></image>
              <image name="tiled" type="float"><input name="file" type="filename" value="a.&lt;UDIM&gt;.png" /></image>
              <open_pbr_surface name="shader" type="surfaceshader">
                <input name="base_color" type="color3" nodename="far" />
                <input name="specular_roughness" type="float" nodename="tiled" />
              </open_pbr_surface>
            </materialx>
            """, Paint, fake.Load).Surfaces[0];
        check(surface.Notes.Count == 2 && fake.Asked.Count == 0, "MaterialX: a picture outside the project or in tiles is said and not loaded" + Told(surface.Notes));

        check(MaterialX.IsFile("res://a/paint.MTLX#Red") && !MaterialX.IsFile("res://a/paint.mat3d"), "MaterialX: a document is known by its extension, whatever its case");
        check(MaterialX.FileOf("res://a/paint.mtlx#Red") == "res://a/paint.mtlx" && MaterialX.NameOf("res://a/paint.mtlx#Red") == "Red"
              && MaterialX.NameOf("res://a/paint.mtlx") is null, "MaterialX: a path's file and the material it names");
        check(MaterialX.FolderOf("res://a/paint.mtlx#Red") == "res://a" && MaterialX.FolderOf("res://paint.mtlx") == "res://", "MaterialX: a document's folder");
    }

    /// <summary>The graph's document read from disk, its pictures written beside it first: the colour kept sRGB, the
    /// packed numbers and the normal map linear; and a document that is not there said, not thrown.</summary>
    private static void FromDisk(ResourceManager resources, string folder, Action<bool, string> check)
    {
        var paint = Path.Combine(folder, "materialx-import", "paint");
        Directory.CreateDirectory(Path.Combine(paint, "textures"));
        var texels = new byte[PictureSide * PictureSide * BytesPerTexel];
        Array.Fill(texels, (byte)200);
        var png = Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide);
        foreach (var picture in (string[])["albedo.png", "textures/orm.png", "textures/bumps.png"]) File.WriteAllBytes(Path.Combine(paint, picture), png);
        var file = Path.Combine(paint, "paint.mtlx");
        File.WriteAllText(file, GraphDocument);

        var document = MaterialX.Load(file + "#shader", resources);
        var surface = document.MaterialOf(file + "#shader");
        check(document.Status == MaterialXStatus.Read && surface is { Notes.Count: 0 },
              "MaterialX: a document is read from disk with its pictures" + Told(document.Notes.Concat(surface?.Notes ?? [])));
        if (surface?.Material.OpenPbr is not { } open) return;
        var material = surface.Material;
        Format? FormatOf(Handle<Picture> handle) => resources.Get(handle)?.Format;
        check(FormatOf(material.Picture) == Format.Rgba8UnormSrgb, "MaterialX: a colour picture from disk is kept sRGB");
        check(FormatOf(open[OpenPbrInput.SpecularRoughness].Picture) == Format.Rgba8Unorm && FormatOf(material.NormalPicture) == Format.Rgba8Unorm,
              "MaterialX: a picture of numbers and a normal map from disk are kept linear");

        var missing = MaterialX.Load(Path.Combine(paint, "missing.mtlx"), resources);
        check(missing.Status == MaterialXStatus.BadDocument && missing.Notes.Count == 1, "MaterialX: a document that is not there is said, not thrown");
    }
}
