// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Renderer3D;

/// <summary>Materials' files, on no device: a key for every field, a base and what is taken away from it, what cannot be said without
/// costing the rest, older files, a shader and a picture read once for all that name them, and a material that follows every file it is made
/// of while it is held.</summary>
static class MaterialFilesRead
{
    private const string Crate = "res://crate.mat3d", Rusty = "res://rusty.mat3d", Shader = "res://rust.shader3d", PictureName = "res://planks.png";
    private const string Paint = "res://paint.mtlx";
    private const float Close = 0.0001f;
    /// <summary>Two materials of one document, one with a picture beside it.</summary>
    private const string PaintDocument = """
        <materialx version="1.39">
          <image name="planks" type="color3"><input name="file" type="filename" value="planks.png" colorspace="srgb_texture" /></image>
          <open_pbr_surface name="red_shader" type="surfaceshader">
            <input name="base_color" type="color3" value="1, 0, 0" />
            <input name="specular_roughness" type="float" value="0.25" />
            <input name="emission_luminance" type="float" value="300" />
            <input name="emission_color" type="color3" value="1, 0.5, 0" />
          </open_pbr_surface>
          <open_pbr_surface name="wood_shader" type="surfaceshader">
            <input name="base_color" type="color3" nodename="planks" />
            <input name="coat_weight" type="float" value="0.5" />
          </open_pbr_surface>
          <surfacematerial name="Red" type="material"><input name="surfaceshader" type="surfaceshader" nodename="red_shader" /></surfacematerial>
          <surfacematerial name="Wood" type="material"><input name="surfaceshader" type="surfaceshader" nodename="wood_shader" /></surfacematerial>
        </materialx>
        """;
    private const string RustShader = """
        uniform Look {
            float rust = 0.4;
            vec3 tint = vec3(1.0, 0.5, 0.2);
        }

        fragment {
            ALBEDO = mix(ALBEDO, tint, rust);
        }
        """;

    /// <summary>What a class has that no key says by its own name, and what says it instead.</summary>
    private static readonly Dictionary<string, string> SaidOtherwise = new()
    {
        [nameof(Material.Name)] = "the file's own name", [nameof(Material.Emission)] = "emission", [nameof(Material.AlphaMode)] = "transparency",
        [nameof(Material.Transparency)] = "transparency", [nameof(Material.DoubleSided)] = "cull", [nameof(Material.OpenPbr)] = "openpbr", [nameof(Material.Toon)] = "toon",
        [nameof(Material.Unlit)] = "shading", [nameof(Material.SurfacePictures)] = Material.ShaderValuesKey,
    };

    private sealed class Heard : LogWriter
    {
        public readonly List<string> Said = [];
        public override void Write(in LogEntry entry)
        {
            if (entry.Level is LogLevel.Error or LogLevel.Warning or LogLevel.SeriousWarning) Said.Add(entry.Text);
        }
    }

    public static void Run(GameFiles files, Action<bool, string> check)
    {
        var heard = new Heard();
        Log.AddWriter(heard);
        try
        {
            EveryFieldHasAKey(files, check);
            All(files, heard.Said, check);
            Followed(files, heard.Said, check);
            InADocument(files, heard.Said, check);
        }
        finally
        {
            Log.RemoveWriter(heard);
            foreach (var name in (string[])[Crate, Rusty, Shader, PictureName, "res://a.mat3d", "res://b.mat3d", Paint]) files.Lay(name, null);
        }
    }

    private static void EveryFieldHasAKey(GameFiles files, Action<bool, string> check)
    {
        using var resources = Resources(files, new MaterialFiles(files, new PictureFiles(files)));
        var (picture, shader) = (resources.Add("any", Picture.FromRgba(1, 1, [1, 2, 3, 4])), resources.Add("any", SurfaceShader3D.Read("any", SurfaceShader3D.Plain)));
        static IEnumerable<PropertyInfo> Settable([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type) =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(each => each.SetMethod is { IsPublic: true } && each.GetIndexParameters().Length == 0);
        void Known([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type, IReadOnlyList<AssetField> fields)
        {
            var known = fields.Concat(fields.Where(field => field.Type == typeof(Handle<Picture>)).SelectMany(field => field.Fields)).Select(field => field.Name).ToHashSet();
            var missed = Settable(type).Select(each => each.Name).Where(name => !known.Contains(name) && !SaidOtherwise.ContainsKey(name)).ToList();
            check(missed.Count == 0, $"a material's file has a key for all of {type.Name}: not for {string.Join(", ", missed)}");
        }
        Known(typeof(Material), Material.Fields.Fields);
        Known(typeof(OpenPbrSurface), Material.Fields.Find("openpbr")!.Fields);
        Known(typeof(ToonSurface), Material.Fields.Find("toon")!.Fields);

        // Every field given another value, and all of them taken over.
        var given = new Material { SurfaceValues = { ["rust"] = new Vector4(0.7f) } };
        var (toon, layers) = (new ToonSurface(), new OpenPbrSurface());
        void Fill(object target, IEnumerable<PropertyInfo> properties)
        {
            foreach (var property in properties)
                if ((property.PropertyType == typeof(Handle<Picture>) ? picture : property.PropertyType == typeof(Handle<SurfaceShader3D>) ? shader : Another(property.PropertyType, property.GetValue(target))) is { } value && property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Length == 0)
                    property.SetValue(target, value);
        }
        Fill(given, Settable(typeof(Material)));
        Fill(toon, Settable(typeof(ToonSurface)));
        Fill(layers, Settable(typeof(OpenPbrSurface)));
        (given.OpenPbr, given.Toon) = (layers, toon);
        var copy = given.Copy();
        var lost = Settable(typeof(Material)).Where(each => !Same(each.GetValue(given), each.GetValue(copy))).Select(each => each.Name)
            .Concat(Settable(typeof(ToonSurface)).Where(each => !Same(each.GetValue(toon), each.GetValue(copy.Toon))).Select(each => each.Name))
            .Concat(Settable(typeof(OpenPbrSurface)).Where(each => !Same(each.GetValue(layers), each.GetValue(copy.OpenPbrKept))).Select(each => each.Name)).ToList();
        check(lost.Count == 0 && !ReferenceEquals(copy.Toon, toon) && copy.SurfaceValues["rust"].X == 0.7f, $"a copy of a material has all it has: not {string.Join(", ", lost)}");

        // Written down, and read again.
        files.Lay(PictureName, Fluxion.Image.Image.EncodePng([200, 100, 50, 255], 1, 1));
        files.Lay(Shader, Encoding.UTF8.GetBytes(RustShader));
        var names = new AssetNames();
        (picture, shader) = (names.Give<Picture>(PictureName), names.Give<SurfaceShader3D>(Shader));
        Fill(toon, Settable(typeof(ToonSurface)));
        Fill(layers, Settable(typeof(OpenPbrSurface)));
        foreach (var input in Enum.GetValues<OpenPbrInput>()) layers[input] = new(picture, input < OpenPbrInput.SpecularColor ? PictureChannel.Alpha : PictureChannel.Red);
        foreach (var shading in Enum.GetValues<Shading3D>())
        {
            var written = new Material();
            Fill(written, Settable(typeof(Material)));
            (written.OpenPbr, written.Toon, written.Shading, written.AlphaMode) = (layers, toon, shading, AlphaMode3D.Blend);
            var text = MaterialFile.Written(written, names);
            var read = new MaterialFiles(files, new PictureFiles(files)).Read(text, Rusty).Make(resources);
            var other = OtherThan(written, read);
            check(other.Count == 0, $"a material that was written reads as it was, {shading}: not {string.Join(", ", other)}\n{Encoding.UTF8.GetString(text)}");
        }
        check(Encoding.UTF8.GetString(MaterialFile.Written(new Material(), names)) == """{"shading":"standard"}""", "and a plain one says no more than how it is lit");
        foreach (var name in (string[])[PictureName, Shader]) files.Lay(name, null);
    }

    /// <summary>What is otherwise in one material than in another, by its names: of a picture and a shader whether there is one.</summary>
    private static List<string> OtherThan(Material one, Material other)
    {
        static IEnumerable<string> Of([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type, object? one, object? other) =>
            (one is null) != (other is null) ? [type.Name]
            : one is null ? []
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(each => each.SetMethod is { IsPublic: true } && each.GetIndexParameters().Length == 0 && each.Name != nameof(Material.Name))
                .Where(each => !Alike(each.GetValue(one), each.GetValue(other))).Select(each => $"{type.Name}.{each.Name}: {each.GetValue(one)} is {each.GetValue(other)}");
        static bool Alike(object? one, object? other) => (one, other) switch
        {
            (Handle<Picture> picture, Handle<Picture> second) => picture.IsNone == second.IsNone,
            (Handle<SurfaceShader3D> shader, Handle<SurfaceShader3D> second) => shader.IsNone == second.IsNone,
            _ => Same(one, other),
        };
        return [.. Of(typeof(Material), one, other), .. Of(typeof(ToonSurface), one.ToonKept, other.ToonKept), .. Of(typeof(OpenPbrSurface), one.OpenPbrKept, other.OpenPbrKept),
                .. Enum.GetValues<OpenPbrInput>().Where(input => one.OpenPbrKept is { } layers && other.OpenPbrKept is { } second
                    && (layers[input].Picture.IsNone != second[input].Picture.IsNone || layers[input].Channel != second[input].Channel)).Select(input => $"the map of {input}")];
    }

    private static bool Same(object? one, object? other) => one is ToonSurface or OpenPbrSurface or Dictionary<string, Vector4> or Dictionary<string, Handle<Picture>> || Equals(one, other);

    private static object? Another(Type type, object? now) => now switch
    {
        float number => number + 0.25f,
        bool flag => !flag,
        Vector2 vector => vector + new Vector2(0.25f, 0.5f),
        Vector3 vector => vector + new Vector3(0.25f, 0.5f, 0.75f),
        Vector4 vector => vector + new Vector4(0.25f, 0.5f, 0.75f, -0.25f),
        Enum => Enum.ToObject(type, 1),
        _ => null,
    };

    private static void All(GameFiles files, List<string> said, Action<bool, string> check)
    {
        var materials = new MaterialFiles(files, new PictureFiles(files));
        using var resources = Resources(files, materials);
        files.Lay(Shader, Encoding.UTF8.GetBytes(RustShader));
        files.Lay(PictureName, Fluxion.Image.Image.EncodePng([200, 100, 50, 255], 1, 1));
        Material Read(string json, string path = Rusty)
        {
            said.Clear();
            return materials.Read(Encoding.UTF8.GetBytes(json), path).Make(resources);
        }

        // All that a material says itself, as a file says it, is a file that reads without a word.
        var text = Material.Fields.TextOf(new Material());
        var plain = Read(text);
        check(said.Count == 0 && plain.Shading == Shading3D.Standard && plain.Roughness == 0.5f && plain.Emission == Vector3.Zero, $"the text of a new material reads as one: {string.Join("; ", said)}\n{text}");

        var toon = Read("""
            { "shading": "toon", "cull": "front", "normal_scale": 0.5,
              "toon": { "part": "face", "shade_color": [0.78, 0.5, 0.48], "shading_toony": 0.95, "ramp_texture": "res://planks.png", "outline_width_mode": "world", "outline_width": 0.002 },
              "openpbr": { "coat_weight": 0.5 },
              "shader": "res://rust.shader3d", "shader_values": { "rust": 0.8, "tint": [1, 0.9, 0.8] } }
            """);
        check(said.Count == 0 && toon is { Shading: Shading3D.Toon, Cull: Cull3D.Front, DoubleSided: false, NormalScale: 0.5f, OpenPbr: null, OpenPbrKept.CoatWeight: 0.5f }
              && toon.Toon is { Part: ToonPart3D.Face, ShadingToony: 0.95f, OutlineWidthMode: OutlineWidth3D.World, OutlineWidth: 0.002f } face
              && resources.Get(face.RampPicture) is not null && face.ShadeColor == new Vector3(0.78f, 0.5f, 0.48f), $"a toon surface with a face, a ramp and an outline: {string.Join("; ", said)}");
        check(resources.Get(toon.Surface) is { Problem: null } shader && shader.Values.Count == 2 && toon.SurfaceValues["rust"].X == 0.8f
              && toon.SurfaceValues["tint"] == new Vector4(1, 0.9f, 0.8f, 1), "and a shader with its own numbers");

        var layered = Read("""
            { "specular": 0.4, "specular_color": [1, 0.5, 0.25], "sheen_color": [0.1, 0.2, 0.3], "sheen_roughness": 0.7, "dispersion": 0.3, "transmission": 1, "thickness": 0.02,
              "attenuation_color": [0.5, 1, 1], "attenuation_distance": 0.1, "iridescence": 0.6, "iridescence_ior": 1.8, "iridescence_thickness_max": 650,
              "subsurface": 0.5, "subsurface_radius": [0.01, 0.02, 0.03], "diffuse_transmission": 0.25, "clearcoat_texture": "res://planks.png", "clearcoat_normal_scale": 2,
              "transparency": "weighted", "emission": [1, 0.5, 0], "emission_luminance": 300, "uv_scale": [2, 3], "reactive": 0.5 }
            """);
        check(said.Count == 0 && layered is { Specular: 0.4f, SheenRoughness: 0.7f, Dispersion: 0.3f, Thickness: 0.02f, AttenuationDistance: 0.1f, Iridescence: 0.6f, IridescenceIor: 1.8f,
                  IridescenceThicknessMaximum: 650, Subsurface: 0.5f, DiffuseTransmission: 0.25f, ClearcoatNormalScale: 2, AlphaMode: AlphaMode3D.Blend, Transparency: Transparency3D.WeightedBlended, Reactive: 0.5f }
              && layered.SpecularColor == new Vector3(1, 0.5f, 0.25f) && layered.SubsurfaceRadius == new Vector3(0.01f, 0.02f, 0.03f) && !layered.ClearcoatPicture.IsNone
              && Vector3.Distance(layered.Emission, new Vector3(300, 150, 0)) < Close && layered.PictureScale == new Vector2(2, 3), $"every layer of the standard surface: {string.Join("; ", said)}");

        // A picture that is multiplied with a number says with which, for the two to be shown in one row.
        var described = AssetFieldsCatalog.All.First(asset => asset.Type == typeof(Material)).Fields;
        var tied = described.Append(new AssetField("", "", typeof(Material), FieldHints.None) { Fields = described }).Where(field => field.Fields.Count > 0)
            .SelectMany(group => group.Fields.Select(field => (Group: group, By: field.Hints.Get<MultipliesAttribute>()))).Where(field => field.By is not null).ToArray();
        check(tied.Length >= 40 && tied.All(field => field.Group.Fields.Any(other => other.Name == field.By!.Member)), $"{tied.Length} pictures say the number they are multiplied with");
        // One number of a picture, in the channel that is said, or in the one it is most often in.
        var channels = Read("""
            { "metallic_texture": { "picture": "res://planks.png", "channel": "alpha" }, "roughness_texture": "res://planks.png", "occlusion_texture": { "picture": "res://planks.png", "channel": "blue" },
              "clearcoat_roughness_texture": { "picture": "res://planks.png" }, "toon": { "outline_width_texture": { "picture": "res://planks.png", "channel": "red" } } }
            """);
        check(said.Count == 0 && channels is { MetallicPicture.IsNone: false, MetallicChannel: PictureChannel.Alpha, RoughnessPicture.IsNone: false, RoughnessChannel: PictureChannel.Red, OcclusionPicture.IsNone: false,
                  OcclusionChannel: PictureChannel.Blue, ClearcoatRoughnessPicture.IsNone: false, ClearcoatRoughnessChannel: PictureChannel.Green, SheenRoughnessChannel: PictureChannel.Alpha,
                  ToonKept.OutlineWidthChannel: PictureChannel.Red }, $"the channels that numbers are read from: {string.Join("; ", said)}");
        Read("""{ "occlusion_texture": { "picture": "res://planks.png", "channel": "purple" }, "albedo_texture": { "picture": "res://planks.png", "channel": "red" } }""");
        check(said.Count == 2, $"a channel there is none of, and one of a colour, are told: {string.Join("; ", said)}");

        // Older files.
        check(Read("""{ "unshaded": true }""").Unlit && !Read("""{ "unshaded": false }""").Unlit && said.Count == 0, "an older file that is not shaded");
        check(Read("""{ "openpbr": { "coat_weight": 1 } }""") is { OpenPbr.CoatWeight: 1 } && Read("""{ "shading": "standard", "openpbr": { "coat_weight": 1 } }""") is { OpenPbr: null },
            "OpenPBR's layers alone turn it on, unless the file says what it is lit by");

        // One wrong value costs itself.
        var wrong = Read("""{ "roughness": "0.4", "metallic": 1, "shading": "cartoon", "toon": { "part": 3, "shading_toony": 0.2 }, "colour": 3, "shader_values": { "rust": "much", "snow": 2 } }""");
        check(wrong is { Roughness: 0.5f, Metallic: 1, Shading: Shading3D.Standard, ToonKept.ShadingToony: 0.2f } && wrong.SurfaceValues is { Count: 1 } && said.Count == 5
              && ((string[])["roughness", "shading", "toon/part", "colour", "shader_values/rust"]).All(key => said.Exists(line => line.StartsWith(Rusty, StringComparison.Ordinal) && line.Contains(key))),
            $"a wrong value is said by its file and key and costs no other: {string.Join("; ", said)}");

        // Made from another.
        files.Lay(Crate, """
            { "albedo_color": [0.5, 0.4, 0.3, 1], "albedo_texture": "res://planks.png", "roughness": 0.9, "unshaded": true,
              "toon": { "shade_color": [1, 0, 0], "shading_toony": 0.3 }, "shader": "res://rust.shader3d", "shader_values": { "rust": 0.1, "tint": [1, 1, 1] } }
            """u8.ToArray());
        var made = Read("""{ "base": "res://crate.mat3d", "shading": "toon", "roughness": 0.2, "toon": { "shading_toony": 0.8 }, "shader_values": { "rust": 0.6 } }""");
        check(said.Count == 0 && made is { Shading: Shading3D.Toon, Roughness: 0.2f, Toon.ShadingToony: 0.8f } && made.Toon.ShadeColor == Vector3.UnitX && made.Color.X == 0.5f && !made.Picture.IsNone
              && !made.Surface.IsNone && made.SurfaceValues["rust"].X == 0.6f && made.SurfaceValues["tint"] == Vector4.One, $"a material is as its base but for what it says, value by value: {string.Join("; ", said)}");
        var without = Read("""{ "base": "res://crate.mat3d", "albedo_texture": null, "shader": null, "shader_values": { "rust": null } }""");
        check(said.Count == 0 && without.Picture.IsNone && without.Surface.IsNone && without.Unlit && !without.SurfaceValues.ContainsKey("rust"), $"what a base has is taken away by none: {string.Join("; ", said)}");
        files.Lay("res://a.mat3d", """{ "base": "res://b.mat3d", "roughness": 0.1 }"""u8.ToArray());
        files.Lay("res://b.mat3d", """{ "base": "res://a.mat3d", "metallic": 0.4 }"""u8.ToArray());
        check(Read("""{ "base": "res://b.mat3d", "roughness": 0.1 }""", "res://a.mat3d") is { Roughness: 0.1f } && said is [var ring] && ring.Contains("goes round in a circle"), $"a ring of bases is said, and what the file says itself counts: {string.Join("; ", said)}");
        var alone = Read("""{ "base": "res://gone.mat3d", "roughness": 0.1, "normal_texture": "res://gone.png", "shader": "res://gone.shader3d" }""");
        check(alone.Roughness == 0.1f && alone.NormalPicture.IsNone && alone.Surface.IsNone && said.Count == 3, $"what is not there is said, and costs no other: {string.Join("; ", said)}");

        // A shader's own pictures, by the names it has, read as it says.
        files.Lay(Shader, """
            texture2d snow;
            [[numbers]] texture2d amount;
            fragment { ALBEDO = sample(snow, UV).rgb * sample(amount, UV).r; }
            """u8.ToArray());
        materials.Shaders.Forget(Shader);
        files.Lay(Crate, """{ "shader": "res://rust.shader3d", "shader_values": { "snow": "res://planks.png", "amount": "res://planks.png" } }"""u8.ToArray());
        var pictured = Read("""{ "base": "res://crate.mat3d", "shader_values": { "snow": null, "rust": 0.5 } }""");
        var both = Read("""{ "base": "res://crate.mat3d" }""");
        check(said.Count == 0 && both.SurfacePictures.Count == 2 && resources.Get(both.SurfacePictures["snow"])?.Format == Fluxion.Rhi.Format.Rgba8UnormSrgb
              && resources.Get(both.SurfacePictures["amount"])?.Format == Fluxion.Rhi.Format.Rgba8Unorm, $"a shader's own pictures, one of colours and one of numbers: {string.Join("; ", said)}");
        check(pictured.SurfacePictures.Keys.SequenceEqual(["amount"]) && pictured.SurfaceValues["rust"].X == 0.5f, "one taken away again by a material made from it");
        check(both.Copy().SurfacePictures.Count == 2, "and taken over by a copy");
        files.Lay(Shader, Encoding.UTF8.GetBytes(RustShader));
        materials.Shaders.Forget(Shader);

        // Shared.
        var others = Enumerable.Range(0, 100).Select(_ => Read("""{ "shader": "res://rust.shader3d", "albedo_texture": "res://planks.png" }""")).ToList();
        check(others.TrueForAll(each => ReferenceEquals(resources.Get(each.Surface), resources.Get(made.Surface)) && ReferenceEquals(resources.Get(each.Picture), resources.Get(made.Picture))),
            "a hundred materials of one shader and one picture share them");
        foreach (var one in (Material[])[plain, toon, layered, wrong, made, without, alone, pictured, both, .. others]) one.Assets.LetGo();
    }

    private static ResourceManager Resources(GameFiles files, MaterialFiles materials)
    {
        var resources = new ResourceManager(files);
        resources.AddLoader(new PictureLoader(materials.Pictures));
        resources.AddLoader(new SurfaceShaderLoader(materials.Shaders));
        resources.AddLoader(new MaterialLoader(materials, resources));
        return resources;
    }

    /// <summary>The materials of a MaterialX document: read as every other material's file, gone on from, and followed.</summary>
    private static void InADocument(GameFiles files, List<string> said, Action<bool, string> check)
    {
        files.Lay(PictureName, Fluxion.Image.Image.EncodePng([200, 100, 50, 255], 1, 1));
        files.Lay(Paint, Encoding.UTF8.GetBytes(PaintDocument));
        var materials = new MaterialFiles(files, new PictureFiles(files));
        using var resources = Resources(files, materials);
        void Change(string path, string text)
        {
            said.Clear();
            files.Lay(path, Encoding.UTF8.GetBytes(text));
            resources.Reload([path]);
            resources.FinishAll();
        }
        Material Get(string path, out Handle<Material> handle)
        {
            handle = resources.Load<Material>(path);
            resources.FinishAll();
            check(resources.StateOf(handle) == ResourceState.Ready, $"{path} is read: {resources.ErrorOf(handle)}");
            return resources.Get(handle)!;
        }
        said.Clear();
        var document = MaterialX.Read(PaintDocument, "res://", (path, use) => resources.Load<Picture>(PictureFiles.NameOf(path, use)));
        var (red, wood) = (Get(Paint + "#Red", out _), Get(Paint + "#Wood", out var woodHandle));
        check(said.Count == 0 && red is { Name: "Red", Shading: Shading3D.Openpbr, Color.X: 1, Color.Y: 0 } && Vector3.Distance(red.Emission, new Vector3(300, 150, 0)) < Close && !wood.Picture.IsNone && wood.OpenPbr!.CoatWeight == 0.5f,
              $"a document's materials by their names: {string.Join("; ", said)}");
        foreach (var (read, name) in ((Material, string)[])[(red, "Red"), (wood, "Wood")])
            check(OtherThan(document.Find(name)!.Material, read) is { Count: 0 } none, $"and each is as the document's reader makes it: {string.Join(", ", OtherThan(document.Find(name)!.Material, read))}");
        check(resources.PathOf(wood.Picture) is { } picture && picture.StartsWith(PictureName, StringComparison.Ordinal), $"with the pictures beside it: {resources.PathOf(wood.Picture)}");
        check(OtherThan(Get(Paint, out _), red).Count == 0, "the document alone is its first");
        var missing = resources.Load<Material>(Paint + "#Green");
        resources.FinishAll();
        check(resources.StateOf(missing) == ResourceState.Failed, "one that is not in it is not there");

        // Gone on from.
        files.Lay(Rusty, """{ "base": "res://paint.mtlx#Wood", "roughness": 0.9 }"""u8.ToArray());
        files.Lay(Crate, """{ "base": "res://paint.mtlx", "albedo_color": [0, 1, 0, 1] }"""u8.ToArray());
        said.Clear();
        var (rusty, crate) = (Get(Rusty, out _), Get(Crate, out _));
        check(said.Count == 0 && rusty is { Roughness: 0.9f, Picture.IsNone: false, OpenPbr.CoatWeight: 0.5f } && crate is { Color.Y: 1, Roughness: 0.25f }, $"a material's file goes on from one: {string.Join("; ", said)}");

        // Followed.
        var isTold = new List<string>();
        resources.Reloaded += paths => isTold.AddRange(paths);
        Change(Paint, PaintDocument.Replace("0.5\" />\n  </open", "0.75\" />\n  </open", StringComparison.Ordinal).Replace("0.25", "0.125", StringComparison.Ordinal));
        check(ReferenceEquals(resources.Get(woodHandle), wood) && wood.OpenPbr!.CoatWeight == 0.75f && red.Roughness == 0.125f && rusty is { Roughness: 0.9f, OpenPbr.CoatWeight: 0.75f } && crate.Roughness == 0.125f
              && ((string[])[Paint, Rusty, Crate]).All(isTold.Contains), $"the document changed: all that is of it is as it says now, {wood.OpenPbr!.CoatWeight} {red.Roughness} {crate.Roughness}: {string.Join(", ", isTold)}");
        Change(Paint, "<materialx version=");
        check(wood.OpenPbr!.CoatWeight == 0.75f && resources.StateOf(woodHandle) == ResourceState.Ready && said.Count > 0 && said.TrueForAll(line => line.Contains("paint.mtlx")), $"and one that is none any more leaves them: {string.Join("; ", said)}");
        Change(Paint, PaintDocument);
        check(wood.OpenPbr!.CoatWeight == 0.5f && crate.Roughness == 0.25f, "until it is one again");
    }

    private static void Followed(GameFiles files, List<string> said, Action<bool, string> check)
    {
        var materials = new MaterialFiles(files, new PictureFiles(files));
        using var resources = Resources(files, materials);
        void Lay(string path, string? text) => files.Lay(path, text is null ? null : Encoding.UTF8.GetBytes(text));
        void Change(string path, string? text)
        {
            said.Clear();
            Lay(path, text);
            resources.Reload([path]);
            resources.FinishAll();
        }
        foreach (var name in (string[])[Shader, PictureName]) files.Lay(name, null);
        Lay(Crate, """{ "roughness": 0.9, "metallic": 0.1 }""");
        Lay(Rusty, """{ "base": "res://crate.mat3d", "metallic": 0.8, "shader": "res://rust.shader3d", "albedo_texture": "res://planks.png" }""");
        var handle = resources.Load<Material>(Rusty);
        resources.FinishAll();
        var material = resources.Get(handle)!;
        check(material is { Roughness: 0.9f, Metallic: 0.8f } && material.Surface.IsNone && material.Picture.IsNone, "a material made from another, its shader and its picture not there yet");

        var (revision, reloaded) = (material.Revision, new List<string>());
        resources.Reloaded += paths => reloaded.AddRange(paths);
        Change(Crate, """{ "roughness": 0.3 }""");
        check(ReferenceEquals(resources.Get(handle), material) && material is { Roughness: 0.3f, Metallic: 0.8f } && material.Revision > revision && reloaded.Contains(Rusty),
            "its base changed: it is as that says now, and the same material whoever has it");
        Change(Rusty, """{ "base": "res://crate.mat3d", "shader": "res://rust.shader3d", "albedo_texture": "res://planks.png" }""");
        check(ReferenceEquals(resources.Get(handle), material) && material.Metallic == 0, "what it no longer says is as in its base");
        Change(Shader, RustShader);
        check(ReferenceEquals(resources.Get(handle), material) && resources.Get(material.Surface) is { Problem: null, Values.Count: 2 }, $"the shader it names is there now: {string.Join("; ", said)}");
        files.Lay(PictureName, Fluxion.Image.Image.EncodePng([200, 100, 50, 255], 1, 1));
        resources.Reload([PictureName]);
        resources.FinishAll();
        check(resources.Get(material.Picture) is { Width: 1 }, "and the picture");
        var (shader, before) = (material.Surface, resources.Get(material.Surface));
        Change(Shader, "fragment {\n    ALBEDO = vec3(1.0);\n}\n");
        check(material.Surface == shader && !ReferenceEquals(resources.Get(shader), before) && resources.Get(shader) is { Values.Count: 0 }, "its shader changed: another under the same handle");
        Change(Shader, "fragment {\n    ALBEDO = vec2(1.0);\n}\n");
        check(resources.Get(shader) is { Problem: { } } && said is [var fault] && fault.StartsWith(Shader + ":2:", StringComparison.Ordinal), $"a mistake in it is said once, by its file and line: {string.Join("; ", said)}");
        Change(Crate, "{ \"roughness\": ");
        check(material.Roughness is 0.3f or 0.5f && resources.Get(handle) == material && said.Count > 0, $"a base that is no text any more is said: {string.Join("; ", said)}");
        Change(Rusty, "no text");
        check(resources.Get(handle) == material && !material.Surface.IsNone && said.Count > 0, $"and a material that is none stays as it was: {string.Join("; ", said)}");

        // Whoever takes a material last holds what is in it.
        Lay(Crate, """{ "albedo_texture": "res://planks.png" }""");
        var (first, second) = (new HeldResources(), new HeldResources());
        var one = first.While(resources, () => resources.Load<Material>(Crate));
        resources.FinishAll();
        second.While(resources, () => resources.Load<Material>(Crate));
        var picture = resources.Get(one)!.Picture;
        resources.Release(handle);
        first.LetGo();
        check(resources.Get(one) is not null && resources.Get(picture) is not null, "a material two scenes have keeps its picture when the first goes");
        second.LetGo();
        check(resources.Get(one) is null && resources.Get(picture) is null, "and lets go of it with the last");
    }
}
