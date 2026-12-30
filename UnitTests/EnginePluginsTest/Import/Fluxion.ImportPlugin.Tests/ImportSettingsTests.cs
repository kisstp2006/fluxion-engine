// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Animation.Humanoid;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;

/// <summary>How a model is brought in as its <c>.import</c> says: every key there is, a person by Mixamo's names, pictures and
/// materials' light of another kind; and a model that changes, read again under its handles.</summary>
static class ImportSettingsTests
{
    /// <summary>Names a list of <c>.import</c> files, one a line, that are read to see that nothing in them is said to be wrong.</summary>
    private const string FilesVariable = "FLUXION_TEST_IMPORTS";
    private const int PictureSide = 32;

    /// <summary>Every key, as older projects have them.</summary>
    private const string OldKeys = """
        { "scale": 0.5, "lightmap_uvs": true, "loop_animations": true, "texture_compression": "uncompressed", "texture_max_size": 512, "shading": "openpbr",
          "materials": [{ "name": "Rust", "material": "res://rust.mat3d" }], "textures": [{ "name": "Paint", "texture": "res://paint.png" }], "animations": "res://walk.anim",
          "vrm": { "meta_hash": "12ab", "at": "2026-01-02T10:30:00Z", "restrictions": ["allow_redistribution:false"], "name": "Someone", "authors": ["One", "Two"], "license": "https://example.com", "credit": false },
          "first_person_layer": 2, "third_person_layer": 3, "humanoid": "listed", "humanoid_bones": [{ "bone": "hips", "node": "Pelvis" }], "humanoid_animations": true }
        """;

    public static void Run(string folder, Action<bool, string> check)
    {
        Keys(check);
        Persons(check);
        Drawn(Path.Combine(folder, "settings"), check);
        if (Environment.GetEnvironmentVariable(FilesVariable) is { Length: > 0 } list) Trial(File.ReadAllLines(list), check);
    }

    private static void Keys(Action<bool, string> check)
    {
        ModelImportSettings read = null!;
        var said = WarningsOf(() => read = ImportFile.Parse<ModelImportSettings>(Encoding.UTF8.GetBytes(OldKeys)));
        check(said.Count == 0, "every key of older projects is known: " + string.Join(" | ", said));
        check(read is { Scale: 0.5f, LightmapUvs: true, LoopAnimations: true, TextureCompression: PictureCompression.Uncompressed, MaxImageSize: 512, Shading: ModelShading.Openpbr,
                        Animations: "res://walk.anim", FirstPersonLayer: 2, ThirdPersonLayer: 3, Humanoid: ModelHumanoid.Listed, HumanoidAnimations: true, CastShadow: true }
              && read.Materials[0] == new NamedMaterial("Rust", "res://rust.mat3d") && read.Textures[0] == new NamedPicture("Paint", "res://paint.png")
              && read.HumanoidBones.Nodes.Single() == new HumanBoneNode("hips", "Pelvis")
              && read.Vrm is { MetaHash: "12ab", Name: "Someone", Credit: false, Authors: ["One", "Two"], Restrictions: ["allow_redistribution:false"] }, "and read");
        var descriptor = ImportSettingsCatalog.Find(typeof(ModelImportSettings))!;
        var written = descriptor.TextOf(read);
        check(descriptor.TextOf(ImportFile.Parse<ModelImportSettings>(Encoding.UTF8.GetBytes(written))) == written, "written and read, it says the same: " + written);
        read = ImportFile.Parse<ModelImportSettings>("""{ "humanoid_bones": { "hips": "Root", "spine": "Mid" }, "vrm": null }"""u8);
        check(read.HumanoidBones.Nodes.SequenceEqual([new("hips", "Root"), new("spine", "Mid")]) && read.Humanoid == ModelHumanoid.Listed, "bones as an object say who they are too");
        said = WarningsOf(() => read = ImportFile.Parse<ModelImportSettings>("""{ "scale": "large", "shading": "cel", "materials": [{ "name": 4 }], "loop_animations": true }"""u8));
        check(said.Count == 3 && read is { Scale: 1, Shading: ModelShading.Project, Materials.Length: 0, LoopAnimations: true }, "what is wrong is said, and the rest read: " + string.Join(" | ", said));
    }

    private static void Persons(Action<bool, string> check)
    {
        var rig = Encoding.UTF8.GetBytes("""
            { "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }],
              "nodes": [{ "name": "Armature", "children": [1] }, { "name": "mixamorig:Hips", "children": [2, 5] }, { "name": "mixamorig:Spine", "children": [3] },
                        { "name": "mixamorig_Spine1", "children": [4] }, { "name": "mixamorig:LeftArm", "translation": [0.2, 0, 0] }, { "name": "RightUpLeg" }] }
            """);
        using (var plain = ModelImporter.Import(rig)) check(plain.Rig.Humanoid is null, "a model that says nothing is no person");
        using var person = ModelImporter.Import(rig, new ModelImportSettings { Humanoid = ModelHumanoid.Mixamo });
        string? PathOf(HumanBone bone) => person.Rig.Humanoid?.PlaceOf(bone)?.Path;
        const string Hips = "Armature/mixamorig:Hips", Chest = Hips + "/mixamorig:Spine/mixamorig_Spine1";
        check(PathOf(HumanBone.Hips) == Hips && PathOf(HumanBone.Chest) == Chest && PathOf(HumanBone.LeftUpperArm) == Chest + "/mixamorig:LeftArm" && PathOf(HumanBone.RightUpperLeg) == Hips + "/RightUpLeg",
              "one of Mixamo's is a person by its nodes' names: " + PathOf(HumanBone.Chest));
        using (var none = ModelImporter.Import(rig, new ModelImportSettings { Humanoid = ModelHumanoid.None, HumanoidBones = new(new HumanBoneNode("hips", "mixamorig:Hips")) }))
            check(none.Rig.Humanoid is null, "and none where that is said, whatever is listed");
        var said = WarningsOf(() => ModelImporter.Import(rig, new ModelImportSettings { HumanoidBones = new(new("hip", "Armature"), new("spine", "Nowhere")) }).Dispose());
        check(said.Count == 3 && said[0].Contains("'hip'") && said[1].Contains("Nowhere") && said[2].Contains("hips"), "a bone, a node and hips there are not are said: " + string.Join(" | ", said));
    }

    /// <summary>A model with a painted triangle and a plain one, drawn as its <c>.import</c> says.</summary>
    private static void Drawn(string folder, Action<bool, string> check)
    {
        Directory.CreateDirectory(folder);
        void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(folder, name), bytes);
        var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
        var buffer = new byte[positions.Length * sizeof(float)];
        Buffer.BlockCopy(positions, 0, buffer, 0, buffer.Length);
        Write("own.png", PictureOf(255));
        Write("other.png", PictureOf(100));
        var model = $$$"""
            { "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "name": "Sign", "mesh": 0 }],
              "meshes": [{ "name": "Sign", "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "materials": [{ "name": "Painted", "pbrMetallicRoughness": { "baseColorFactor": [1, 0.5, 0, 1], "metallicFactor": 0, "baseColorTexture": { "index": 0 } } }],
              "textures": [{ "source": 0 }], "images": [{ "name": "Paint", "uri": "own.png" }],
              "buffers": [{ "uri": "data:application/octet-stream;base64,{{{Convert.ToBase64String(buffer)}}}", "byteLength": {{{buffer.Length}}} }],
              "bufferViews": [{ "buffer": 0, "byteLength": {{{buffer.Length}}} }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }] }
            """;
        Write("sign.gltf", Encoding.UTF8.GetBytes(model));
        // Nothing an earlier run of the test kept.
        var kept = Path.Combine(folder, "kept");
        if (Directory.Exists(kept)) Directory.Delete(kept, recursive: true);
        string[] KeptPictures() => Directory.Exists(Path.Combine(kept, "PictureCache")) ? Directory.GetFiles(Path.Combine(kept, "PictureCache")) : [];
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
            CacheRoot = kept,
            Plugins = ["Import", "Animation", "Renderer3D"],
        });
        Resources3D.MakeKeepable(application.Resources);
        var (files, resources) = (application.Files, application.Resources);
        application.SetState(new Empty());
        var world = application.State!.World;
        files.Assets.EnsureId("res://sign.gltf");
        var other = files.Assets.EnsureId("res://other.png");
        const string Name = "res://sign.gltf";
        var handle = resources.Load<ModelResource>(Name);
        check(resources.StateOf(handle) == ResourceState.Ready, $"a model is read: {resources.ErrorOf(handle)}");
        var before = resources.Get(handle)!;
        var root = ModelScenes.Spawn(world, before, "Sign");
        var shown = root.FindPath("Sign");
        var mesh = before.DrawnMeshes[0];
        Material Material() => resources.Get(resources.Get(mesh)!.Surfaces[0].Material)!;
        Picture Picture() => resources.Get(Material().Picture)!;
        List<string> Bring(string? import) => WarningsOf(() =>
        {
            files.Lay(Name + ImportFile.Extension, import is null ? null : Encoding.UTF8.GetBytes(import));
            resources.Reload([Name + ImportFile.Extension]);
            resources.FinishAll();
        });
        // The picture that is shown still holds the file it was read from.
        void Exchange(string file, byte[] bytes)
        {
            File.Move(file, Path.Combine(folder, Guid.NewGuid() + ".aside"));
            File.WriteAllBytes(file, bytes);
        }
        check(Picture() is { Format: Fluxion.Rhi.Format.Bc7RgbaUnormSrgb, Width: PictureSide } && Material() is { Toon: null, OpenPbr: null, Metallic: 0 }, "at first it is as its file has it");
        var usualLevels = Picture().Levels.Select(level => level.Length).ToArray();
        var usualTexels = Picture().Levels[0];
        check(KeptPictures().Length == 1, $"its picture is kept for the next run: {KeptPictures().Length}");
        // Other blocks in the kept file show that it is read, and the picture not compressed again.
        var marked = File.ReadAllBytes(KeptPictures()[0]);
        marked[^1] ^= 1;
        Exchange(KeptPictures()[0], marked);
        Bring("{}");
        check(Picture() is { Format: Fluxion.Rhi.Format.Bc7RgbaUnormSrgb, Width: PictureSide, Name: "Paint" } && Picture().Levels[0].AsSpan().SequenceEqual(usualTexels) && Picture().Levels[^1][^1] == marked[^1],
              "and read again the model has the kept one");
        check(resources.Get(handle)!.Model.Images[0].Width == 0 && KeptPictures().Length == 1, "with nothing decoded, and nothing kept twice");
        Exchange(KeptPictures()[0], marked[..^1]);
        Bring(null);
        check(Picture().Levels.Select(level => level.Length).SequenceEqual(usualLevels) && Picture().Levels[0].AsSpan().SequenceEqual(usualTexels), "a kept one cut short is made again");

        var said = Bring("""{ "scale": 2, "texture_compression": "uncompressed", "max_image_size": 16 }""");
        check(said.Count == 0 && resources.Get(mesh)!.Positions[1] == new Vector3(2, 0, 0) && resources.Get(handle)!.DrawnMeshes[0] == mesh, "read again it is larger, under the handles it had");
        check(Picture() is { Format: Fluxion.Rhi.Format.Rgba8UnormSrgb, Width: 16 }, $"its picture smaller and not compressed: {Picture().Format} {Picture().Width}");
        check(KeptPictures().Length == 1, "and what is not compressed is not kept");
        check(shown.IsAlive && shown.Get<MeshInstance3D>().Value.Mesh == mesh && resources.Get(resources.Get(handle)!.DrawnMeshes[0]) is not null, "what stands in the world stays");
        try
        {
            _ = before.Model.Meshes;
            check(false, "the model read before is freed");
        }
        catch (ObjectDisposedException)
        {
            check(true, "the model read before is freed");
        }

        Bring($$"""{ "textures": [{ "name": "Paint", "texture": "{{other}}" }], "shading": "toon" }""");
        check(resources.PathOf(Material().Picture) == "res://other.png" && Picture().Levels[0].AsSpan().SequenceEqual(resources.Get(resources.Load<Picture>("res://other.png"))!.Levels[0]), "a picture file is drawn instead of its own");
        check(Material().Toon is { } toon && toon.ShadeColor == new Vector3(0.5f, 0.25f, 0) && toon.ShadeMultiplyPicture == Material().Picture, "in steps of light, its shade half as bright");
        files.Lay("res://other.png", PictureOf(7));
        resources.Reload(["res://other.png"]);
        resources.FinishAll();
        check(resources.Get(Material().Picture)!.Levels[0].AsSpan().SequenceEqual(new PictureFiles(files).Read("res://other.png", PictureUse.Colour).Levels[0]), "and that file read again is seen on the model");
        said = Bring("""{ "textures": [{ "name": "Paint", "texture": "res://nowhere.png" }], "shading": "openpbr" }""");
        check(said.Count == 1 && said[0].Contains("nowhere.png") && Picture().Width == PictureSide && Material() is { Toon: null, OpenPbr: not null }, "one that is not there leaves its own, and is said: " + string.Join(" | ", said));

        Write("walk.anim", """{ "fluxion_animation": 1, "clips": [] }"""u8.ToArray());
        Bring("""{ "animations": "res://walk.anim" }""");
        check(resources.Get(handle)!.Animations!.Contains("\"clips\": []"), "its animations are the file's its import names");

        files.Lay(Name, "no model"u8.ToArray());
        said = Bring(null);
        check(said.Count == 1 && said[0].Contains("The previous version is kept") && resources.StateOf(handle) == ResourceState.Ready && resources.Get(mesh) is not null, "a file that is no model leaves the one before: " + string.Join(" | ", said));
        files.Lay(Name, null);
        Bring(null);
        check(Picture().Levels.Select(level => level.Length).SequenceEqual(usualLevels) && Material() is { Toon: null, OpenPbr: null } && resources.Get(mesh)!.Positions[1] == Vector3.UnitX, "with nothing said it is as at first");

        // Freed only once nothing makes entities of it any more.
        var making = ModelScenes.SpawnInSteps(world, resources.Get(handle)!, "Another");
        making.Continue(TimeSpan.Zero);
        Bring("""{ "scale": 3 }""");
        while (!making.Continue(TimeSpan.FromMilliseconds(1))) { }
        check(making.Root.IsAlive && world.FindByName("Another").Id == making.Root.Id, "one on its way into a world is made whole though the model changes");
        resources.Release(handle);
        check(resources.Get(mesh) is null, "and all of it goes with the last who holds it");

        // One that has made nothing yet holds it too, and one broken off does not hold it any more.
        handle = resources.Load<ModelResource>(Name);
        mesh = resources.Get(handle)!.DrawnMeshes[0];
        var waiting = ModelScenes.SpawnInSteps(world, resources.Get(handle)!, "Waiting");
        Bring("""{ "scale": 2 }""");
        while (!waiting.Continue(TimeSpan.FromMilliseconds(1))) { }
        check(waiting.Root.Children.Count > 0, "one not begun yet is made whole though the model changes");
        resources.Release(handle);
        foreach (var isBegun in new[] { false, true })
            foreach (var isDisposed in new[] { false, true })
            {
                handle = resources.Load<ModelResource>(Name);
                mesh = resources.Get(handle)!.DrawnMeshes[0];
                var read = resources.Get(handle)!.Model;
                var broken = ModelScenes.SpawnInSteps(world, resources.Get(handle)!, "Broken off");
                if (isBegun)
                    while (broken.Root.Children.Count == 0) broken.Continue(TimeSpan.Zero);
                resources.Release(handle);
                if (isDisposed) broken.Dispose();
                broken.Root.Despawn();
                check(broken.Continue(TimeSpan.Zero) && broken.Finished, "one whose root is gone is done with");
                broken.Dispose();
                var isFreed = false;
                try
                {
                    _ = read.Meshes;
                }
                catch (ObjectDisposedException)
                {
                    isFreed = true;
                }
                check(isFreed && resources.Get(mesh) is null, $"a model whose spawn was broken off is freed: begun {isBegun}, disposed {isDisposed}");
            }
    }

    private static void Trial(string[] files, Action<bool, string> check)
    {
        var (read, wrong) = (0, 0);
        foreach (var file in files.Where(file => file.Length > 0))
            foreach (var kind in ImportSettingsCatalog.For(file[..^ImportFile.Extension.Length]))
            {
                read++;
                var bytes = File.ReadAllBytes(file);
                foreach (var said in WarningsOf(() =>
                {
                    if (kind.Type == typeof(ModelImportSettings)) ImportFile.Parse<ModelImportSettings>(bytes, file);
                    else ImportFile.Parse<PictureImport>(bytes, file);
                }))
                {
                    wrong++;
                    Console.WriteLine(said);
                }
            }
        Console.WriteLine($"{read} of {files.Length} import files read, {wrong} warnings");
        check(wrong == 0, "nothing in them is wrong");
    }

    private static byte[] PictureOf(byte grey)
    {
        var texels = new byte[PictureSide * PictureSide * 4];
        Array.Fill(texels, grey);
        for (var at = 3; at < texels.Length; at += 4) texels[at] = 255;
        return Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide);
    }

    private sealed class Warnings : LogWriter
    {
        public readonly List<string> Said = [];

        public override void Write(in LogEntry entry)
        {
            if (entry.Level == LogLevel.Warning) Said.Add(entry.Text);
        }
    }

    internal static List<string> WarningsOf(Action act)
    {
        var log = new Warnings();
        Log.AddWriter(log);
        try
        {
            act();
        }
        finally
        {
            Log.RemoveWriter(log);
        }
        return log.Said;
    }
}
