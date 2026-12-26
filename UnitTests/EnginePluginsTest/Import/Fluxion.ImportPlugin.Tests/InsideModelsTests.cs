// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;

/// <summary>What is inside a model as files of their own: its pictures as they are stored, and its materials, each the same as the model is
/// drawn with, gone on from by a material's file that follows the model, also by one the model is given for it.</summary>
static class InsideModelsTests
{
    /// <summary>Names an avatar on this machine, whose materials are compared as well.</summary>
    private const string AvatarVariable = "FLUXION_TEST_VRM";
    private const string Model = "res://sign.gltf", Shiny = "res://shiny.mat3d";
    private const int PictureSide = 32, SmallestCompressed = 16;

    /// <summary>A lacquered material with two pictures beside the model, one smooth and one by its texels and with its edge to the sides, and a
    /// drawn one with a picture in the file.</summary>
    private static string TextOf(byte[] buffer, byte[] picture) => $$$"""
        { "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }], "nodes": [{ "name": "Sign", "mesh": 0 }],
          "extensionsUsed": ["KHR_materials_clearcoat", "KHR_materials_emissive_strength", "KHR_materials_ior", "VRMC_materials_mtoon"],
          "meshes": [{ "name": "Sign", "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }, { "attributes": { "POSITION": 0 }, "material": 1 }] }],
          "materials": [
            { "name": "Painted", "alphaMode": "MASK", "alphaCutoff": 0.25, "doubleSided": true, "emissiveFactor": [1, 0.5, 0],
              "pbrMetallicRoughness": { "baseColorFactor": [1, 0.5, 0, 1], "metallicFactor": 0.25, "roughnessFactor": 0.75, "baseColorTexture": { "index": 0 }, "metallicRoughnessTexture": { "index": 1 } },
              "extensions": { "KHR_materials_clearcoat": { "clearcoatFactor": 0.5 }, "KHR_materials_emissive_strength": { "emissiveStrength": 5 }, "KHR_materials_ior": { "ior": 1.75 } } },
            { "name": "Drawn", "pbrMetallicRoughness": { "baseColorTexture": { "index": 2 } },
              "extensions": { "VRMC_materials_mtoon": { "specVersion": "1.0", "shadeColorFactor": [0.5, 0.25, 0.125], "shadingToonyFactor": 0.75, "outlineWidthMode": "worldCoordinates", "outlineWidthFactor": 0.01,
                              "shadeMultiplyTexture": { "index": 2 } } } }],
          "samplers": [{ "magFilter": 9729 }, { "magFilter": 9728, "wrapS": 33071, "wrapT": 10497 }],
          "textures": [{ "source": 0, "sampler": 0 }, { "source": 2, "sampler": 1 }, { "source": 1 }], "images": [{ "name": "Paint", "uri": "paint.png" }, { "name": "Ink", "uri": "data:image/png;base64,{{{Convert.ToBase64String(picture)}}}" }, { "name": "Numbers", "uri": "numbers.png" }],
          "buffers": [{ "uri": "data:application/octet-stream;base64,{{{Convert.ToBase64String(buffer)}}}", "byteLength": {{{buffer.Length}}} }],
          "bufferViews": [{ "buffer": 0, "byteLength": {{{buffer.Length}}} }],
          "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] }] }
        """;

    public static void Run(string folder, Action<bool, string> check)
    {
        folder = Path.Combine(folder, "insides");
        Directory.CreateDirectory(folder);
        var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
        var buffer = new byte[positions.Length * sizeof(float)];
        Buffer.BlockCopy(positions, 0, buffer, 0, buffer.Length);
        var (paint, ink) = (PictureOf(200), PictureOf(40));
        var text = TextOf(buffer, ink);
        File.WriteAllBytes(Path.Combine(folder, "paint.png"), paint);
        File.WriteAllBytes(Path.Combine(folder, "numbers.png"), paint);
        File.WriteAllText(Path.Combine(folder, "sign.gltf"), text);
        File.WriteAllText(Path.Combine(folder, "shiny.mat3d"), """{ "base": "res://sign.gltf#material/0", "roughness": 0.125 }""");
        File.WriteAllText(Path.Combine(folder, "paint.mtlx"), """
            <materialx version="1.39"><open_pbr_surface name="Red" type="surfaceshader"><input name="specular_roughness" type="float" value="0.5" /><input name="coat_weight" type="float" value="1" /></open_pbr_surface></materialx>
            """);
        InAScene(folder, check);
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), CacheRoot = Path.Combine(folder, "kept"),
            Plugins = ["Import", "Animation", "Renderer3D"],
        });
        Resources3D.MakeKeepable(application.Resources);
        var (files, resources) = (application.Files, application.Resources);
        check(application.Plugins.TryGetService<Graphics3D>(out var graphics), "the 3D renderer is on");
        var materials = graphics!.Materials;
        var id = files.Assets.EnsureId(Model);
        files.Assets.EnsureId("res://paint.png");
        var shinyId = files.Assets.EnsureId(Shiny);

        check(files.ReadBytes($"{id}#image/0").AsSpan().SequenceEqual(paint) && files.ReadBytes(Model + "#image/1").AsSpan().SequenceEqual(ink), "a model's pictures are read as they are stored, in it or beside it");
        check(!files.TryReadBytes(Model + "#image/3", out _) && !files.TryReadBytes(Model + "#material/2", out _) && !files.TryReadBytes(Model + "#mesh/0", out _) && !files.TryReadBytes(Model + "#material/one", out _), "and nothing that is not one");
        PictureImport ink3 = null!;
        var said = WarningsOf(() => ink3 = ImportFile.Read<PictureImport>(files, $"{Model}#image/1/{(int)(PictureSampling.Nearest | PictureSampling.ClampU)}"));
        check(said.Count == 0 && ink3 is { Filter: PictureFilter.Nearest, Wrap: PictureWrap.ClampU }, $"one that is sampled in a way of its own says how: {string.Join(" | ", said)}");

        // As the model is drawn with them.
        void AsDrawn(string path, string when)
        {
            var handle = resources.Load<ModelResource>(path);
            check(resources.StateOf(handle) == ResourceState.Ready, $"a model is read: {resources.ErrorOf(handle)}");
            var model = resources.Get(handle)!;
            var other = new List<string>();
            var warned = WarningsOf(() =>
            {
                for (var material = 0; material < model.Model.Materials.Count; material++)
                {
                    var part = $"{path}#material/{material}";
                    var drawn = resources.Get(resources.Load<Material>(part))!;
                    var inner = materials.Read(part).Make(resources);
                    other.AddRange(OtherThan(drawn, inner, resources).Select(what => $"{model.Model.Materials[material].Name}, {what}"));
                }
            });
            check(other.Count == 0 && warned.Count == 0, $"{when}, the {model.Model.Materials.Count} materials of a model are read as it is drawn with them: {string.Join("; ", other.Take(8).Concat(warned.Take(8)))}");
            resources.Release(handle);
        }
        void Lay(string path, string? json) => files.Lay(path, json is null ? null : Encoding.UTF8.GetBytes(json));
        List<string> Change(string path, string? json) => WarningsOf(() =>
        {
            Lay(path, json);
            resources.Reload([path]);
            resources.FinishAll();
        });
        AsDrawn(Model, "at first");
        foreach (var shading in (string[])["toon", "openpbr"])
        {
            Lay(Model + ImportFile.Extension, $$"""{ "shading": "{{shading}}" }""");
            files.Lay(Model, null);
            AsDrawn(Model, $"brought in as {shading}");
        }
        Lay(Model + ImportFile.Extension, """{ "textures": [{ "name": "Ink", "texture": "res://paint.png" }] }""");
        files.Lay(Model, null);
        var given = materials.Read(Model + "#material/1").Make(resources);
        check(resources.PathOf(given.Picture) == "res://paint.png", $"with the picture its import gives it: {resources.PathOf(given.Picture)}");
        Lay(Model + ImportFile.Extension, null);
        files.Lay(Model, null);

        // Gone on from, and followed.
        Lay(Shiny, $$"""{ "base": "{{id}}#material/0", "roughness": 0.125 }""");
        var shinyHandle = resources.Load<Material>(shinyId.ToString());
        resources.FinishAll();
        var shiny = resources.Get(shinyHandle)!;
        check(shiny is { Roughness: 0.125f, Metallic: 0.25f, Clearcoat: 0.5f, AlphaCutoff: 0.25f, DoubleSided: true, Ior: 1.75f, Picture.IsNone: false } && shiny.Emission.X == 5, "a material's file goes on from a model's");
        Change(Model, text.Replace("\"metallicFactor\": 0.25", "\"metallicFactor\": 1", StringComparison.Ordinal));
        check(ReferenceEquals(resources.Get(shinyHandle), shiny) && shiny is { Metallic: 1, Roughness: 0.125f }, "and is as the model says once that changes");
        Change(Model + ImportFile.Extension, """{ "shading": "openpbr" }""");
        check(shiny.Shading == Shading3D.Openpbr, "or how it is brought in");
        said = Change(Model, "no model");
        check(shiny is { Metallic: 0, Roughness: 0.125f } && said.Count == 2 && said.TrueForAll(line => line.Contains("sign.gltf cannot be looked into")), $"a model that is none any more is said, and what goes on from it is what it says itself: {string.Join(" | ", said)}");
        Change(Model + ImportFile.Extension, null);
        Change(Model, null);
        check(shiny is { Metallic: 0.25f, Shading: Shading3D.Standard }, "until it is one again");

        // The model is given it for the very material it goes on from.
        var model = resources.Load<ModelResource>(Model);
        said = Change(Model + ImportFile.Extension, $$"""{ "materials": [{ "name": "Painted", "material": "{{shinyId}}" }] }""");
        Material Worn() => resources.Get(resources.Get(resources.Get(model)!.DrawnMeshes[0])!.Surfaces[0].Material)!;
        check(said.Count == 0 && ReferenceEquals(Worn(), shiny) && shiny is { Metallic: 0.25f, Roughness: 0.125f }, $"a model wears a material that goes on from its own: {string.Join(" | ", said)}");
        said = Change(Model + ImportFile.Extension, """{ "materials": [{ "name": "Painted", "material": "res://gone.mat3d" }] }""");
        check(Worn() is { Roughness: 0.75f } && said.Exists(line => line.Contains("gone.mat3d") && line.Contains("Painted")), $"and its own where that is not there: {string.Join(" | ", said)}");
        said = Change(Model + ImportFile.Extension, """{ "materials": [{ "name": "Painted", "material": "res://paint.mtlx#Red" }] }""");
        check(said.Count == 0 && Worn() is { Roughness: 0.5f, OpenPbr.CoatWeight: 1 }, $"or one of a MaterialX document: {string.Join(" | ", said)}");
        Lay(Model + ImportFile.Extension, null);

        if (Environment.GetEnvironmentVariable(AvatarVariable) is { Length: > 0 } avatar && File.Exists(avatar))
        {
            files.Lay("res://avatar.vrm", File.ReadAllBytes(avatar));
            AsDrawn("res://avatar.vrm", "of an avatar");
        }
    }

    /// <summary>A scene that wears a document's material and one that goes on from a model's, read by another run of the game.</summary>
    private static void InAScene(string folder, Action<bool, string> check)
    {
        GameApplication Start() => new(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), CacheRoot = Path.Combine(folder, "kept"),
            Plugins = ["Import", "Animation", "Renderer3D"],
        });
        byte[] saved;
        string document;
        using (var application = Start())
        {
            Resources3D.MakeKeepable(application.Resources);
            document = application.Files.Assets.EnsureId("res://paint.mtlx").ToString();
            application.Files.Assets.EnsureId(Shiny);
            using var world = new GameWorld(new FrameTime(1f / 60));
            application.Plugins.AddSystemsTo(world);
            world.Spawn(Transform3D.At(0, 0, 0), new Material3D { Material = application.Resources.Load<Material>("res://paint.mtlx#Red") }).Name = "red";
            world.Spawn(Transform3D.At(1, 0, 0), new Material3D { Material = application.Resources.Load<Material>(Shiny) }).Name = "shiny";
            saved = Scene.Save(world, new SceneSaveOptions { Resources = application.Resources });
        }
        check(Encoding.UTF8.GetString(saved).Contains($"{document}#Red"), $"a scene names a material by its document and its name: {Encoding.UTF8.GetString(saved)}");
        using var second = Start();
        Resources3D.MakeKeepable(second.Resources);
        using var again = new GameWorld(new FrameTime(1f / 60));
        second.Plugins.AddSystemsTo(again);
        var said = WarningsOf(() =>
        {
            Scene.Load(again, saved, new SceneLoadOptions { Files = second.Files, Resources = second.Resources });
            second.Resources.FinishAll();
        });
        Material? Of(string name) => second.Resources.Get(again.FindByName(name).Get<Material3D>().Value.Material);
        check(said.Count == 0 && Of("red") is { Roughness: 0.5f, OpenPbr.CoatWeight: 1 } && Of("shiny") is { Roughness: 0.125f, Metallic: 0.25f }, $"and another run of the game wears it: {string.Join(" | ", said)}");
    }

    /// <summary>What is otherwise in one material than in another; of a picture its size, its format unless it is too small to be compressed from a
    /// file, and how it is sampled.</summary>
    private static IEnumerable<string> OtherThan(Material one, Material other, ResourceManager resources)
    {
        IEnumerable<string> Of([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type, object? first, object? second) =>
            (first is null) != (second is null) ? [type.Name]
            : first is null ? []
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(each => each.SetMethod is { IsPublic: true } && each.GetIndexParameters().Length == 0 && each.Name != nameof(Material.Name) && each.PropertyType != typeof(ToonSurface) && each.PropertyType != typeof(OpenPbrSurface))
                .Where(each => !Alike(each.GetValue(first), each.GetValue(second))).Select(each => $"{type.Name}.{each.Name}: {Said(each.GetValue(first))} is {Said(each.GetValue(second))}");
        (int, int, Fluxion.Rhi.Format?, PictureSampling)? WhatIs(Handle<Picture> picture) =>
            resources.Get(picture) is { } kept ? (kept.Width, kept.Height, Math.Min(kept.Width, kept.Height) < SmallestCompressed ? null : kept.Format, kept.Sampling) : null;
        string? Said(object? value) => value is Handle<Picture> picture ? WhatIs(picture).ToString() : value?.ToString();
        bool Alike(object? first, object? second) => (first, second) switch
        {
            (Handle<Picture> picture, Handle<Picture> next) => WhatIs(picture) == WhatIs(next),
            (System.Collections.ICollection values, System.Collections.ICollection others) => values.Count == others.Count,
            _ => Equals(first, second),
        };
        return [.. Of(typeof(Material), one, other), .. Of(typeof(ToonSurface), one.Toon, other.Toon), .. Of(typeof(OpenPbrSurface), one.OpenPbr, other.OpenPbr)];
    }

    private static byte[] PictureOf(byte grey)
    {
        var texels = new byte[PictureSide * PictureSide * 4];
        Array.Fill(texels, grey);
        for (var at = 3; at < texels.Length; at += 4) texels[at] = 255;
        return Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide);
    }

    private static List<string> WarningsOf(Action action) => ImportSettingsTests.WarningsOf(action);
}
