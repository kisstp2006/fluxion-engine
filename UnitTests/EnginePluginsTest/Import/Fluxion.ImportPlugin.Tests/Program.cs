// SPDX-License-Identifier: MIT OR Apache-2.0
// Models brought in: an FBX rig with two animation stacks made into an .anim library of named clips, a skinned arm
// with its meshlets and skeleton, and a part's id made from its model's. Then through a whole application with no
// window: a model loaded by its UUID, its parts kept by the asset database at the model's path and a '#', its clips
// loaded by their own UUID as an .anim file's text is, the same ids in another application loading in the background,
// and a .gltf whose buffer is read from beside it; and models as instances in a scene, their materials from files.
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Id;
using Fluxion.Import;
using Fluxion.Plugins.Import;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

const int LoadingWaitMilliseconds = 5;
const int LoadingTries = 2000;
const int NameBasedVersion = 5;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var data = Path.Combine(AppContext.BaseDirectory, "Data");
var rig = File.ReadAllBytes(Path.Combine(data, "animated.fbx"));
var arm = File.ReadAllBytes(Path.Combine(data, "skinned.glb"));

// ---- The importer alone ------------------------------------------------------------------------------

{
    using var model = ModelImporter.Import(rig, new ModelImportSettings { LoopAnimations = true });
    Check(model.Model.Source == ModelSource.FbxBinary && model.Model.Animations.Count == 2, "an FBX rig with two stacks is read");
    var library = model.Animations!;
    Check(library.StartsWith("{\"fluxion_animation\":1", StringComparison.Ordinal), "its clips are an .anim library");
    Check(library.Contains("Wave\"") && library.Contains("Bend\"") && library.Contains("\"bone\":\"Mid\""),
          "each stack a named clip, its bones by name");
    Check(library.Contains("\"loop\":\"repeat\""), "and every clip loops when the import says so");
    Check(model.PartNames().Contains(ModelResource.AnimationsPart) && model.AnimationsId.IsNone, "an .anim part, with no id before the database gives one");
}
{
    using var model = ModelImporter.Import(arm);
    Check(model.Model.Meshes.Count > 0 && model.Model.Skins.Count == 1, "a skinned arm is read");
    foreach (var mesh in model.Model.Meshes)
    {
        var triangles = 0;
        // Meshlets lists every level of detail, the finest first; the finest alone covers the mesh once.
        foreach (var meshlet in mesh.Meshlets)
            if (meshlet.Level == 0) triangles += (int)meshlet.TriangleCount;
        Check(triangles * 3 == mesh.Indices.Length && mesh.OutlineNormals.Length == mesh.VertexCount,
              $"{mesh.Name}: meshlets and outline normals made at import");
    }
    Check(model.PartNames().Contains("skeleton/0") && model.PartNames().Contains("mesh/0"), "a mesh and a skeleton part");
    BodyTests.Run(model, Check);
}
{
    var owner = new AssetId(Uuid.Random());
    var first = owner.Part("mesh/0");
    Check(first == owner.Part("mesh/0") && first != owner.Part("mesh/1") && first != new AssetId(Uuid.Random()).Part("mesh/0"),
          "a part's id is made from its model's and its name, the same every time");
    var bytes = first.Uuid.ToByteArray();
    Check(bytes[6] >> 4 == NameBasedVersion && (bytes[8] & 0xC0) == 0x80, "a name-based UUID, version 5");
    Check(new AssetId(Uuid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8")).Part("python.org").ToString() == "uid://886313e1-3b8a-5372-9b90-0c9aee199e5d",
          "as RFC 9562 makes one: the DNS namespace and python.org");
}

// ---- Through an application --------------------------------------------------------------------------

var folder = Path.Combine(Path.GetTempPath(), "fluxion-import-plugin-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(Path.Combine(folder, "models"));
File.WriteAllBytes(Path.Combine(folder, "models", "rig.fbx"), rig);
File.WriteAllText(Path.Combine(folder, "models", "rig.fbx.import"), "{ \"loop_animations\": true }");
var rigId = new AssetId(Uuid.Random());
File.WriteAllText(Path.Combine(folder, "models", "rig.fbx.uid"), rigId + "\n");

GameApplication Make() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Import"],
});

AssetId animationsId;
{
    using var application = Make();
    application.SetState(new Empty());
    var assets = application.Files.Assets;
    var handle = application.Resources.Load<ModelResource>(rigId);
    Check(application.Resources.StateOf(handle) == ResourceState.Ready, $"a model loads by its UUID: {application.Resources.StateOf(handle)}");
    var model = application.Resources.Get(handle)!;
    Check(model.Id == rigId && model.Model.Animations.Count == 2, "and is the model the UUID names");
    animationsId = model.AnimationsId;
    Check(animationsId == rigId.Part(ModelResource.AnimationsPart), "its clips' id is made from the model's");
    Check(assets.PathOf(animationsId) == "res://models/rig.fbx#animations" && assets.FileSystemPathOf(animationsId) is null,
          "the asset database keeps its clips at the model's path and a '#', as no file of their own");
    Check(assets.TryFindId("res://models/rig.fbx#mesh/0", out var mesh) && mesh == model.MeshId(0), "and finds a part's id by its path");
    Check(!assets.TryFindId("res://models/rig.fbx#mesh/99", out _), "but not a part the model has not");
    Check(assets.TryGetPart(mesh, out var owner, out var part) && owner == rigId && part == "mesh/0", "a part says what it is part of");
    var clips = application.Resources.Load<TextResource>(animationsId);
    var library = application.Resources.Get(clips)?.Text ?? "";
    Check(library.Contains("Wave\"") && library.Contains("\"loop\":\"repeat\""), "its .anim library loads by its UUID as an .anim file's text does");
    assets.Rescan();
    Check(assets.PathOf(animationsId) == "res://models/rig.fbx#animations", "and is kept through a rescan of the project");
    application.Resources.Release(handle);
    try
    {
        _ = model.Model.Meshes;
        Check(false, "a model let go is freed");
    }
    catch (ObjectDisposedException)
    {
        checks++;
    }
}
{
    using var application = Make();
    application.SetState(new Empty());
    var handle = application.Resources.LoadAsync<ModelResource>("res://models/rig.fbx");
    for (var tries = 0; tries < LoadingTries && application.Resources.StateOf(handle) == ResourceState.Loading; tries++)
    {
        Thread.Sleep(LoadingWaitMilliseconds);
        application.Resources.Update();
    }
    Check(application.Resources.StateOf(handle) == ResourceState.Ready, $"a model loads on a loading thread: {application.Resources.StateOf(handle)}");
    Check(application.Resources.Get(handle)!.AnimationsId == animationsId && application.Files.Assets.PathOf(animationsId) is not null,
          "and its parts have the same ids in another application");
}
{
    var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    var buffer = new byte[positions.Length * sizeof(float)];
    Buffer.BlockCopy(positions, 0, buffer, 0, buffer.Length);
    Directory.CreateDirectory(Path.Combine(folder, "models", "parts"));
    File.WriteAllBytes(Path.Combine(folder, "models", "parts", "tri.bin"), buffer);
    File.WriteAllText(Path.Combine(folder, "models", "tri.gltf"), $$$"""
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"name":"Tri","mesh":0}],
         "meshes":[{"name":"Tri","primitives":[{"attributes":{"POSITION":0}}]}],
         "buffers":[{"uri":"parts/tri.bin","byteLength":{{{buffer.Length}}}}],
         "bufferViews":[{"buffer":0,"byteLength":{{{buffer.Length}}}}],
         "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]}]}
        """, Encoding.UTF8);
    using var application = Make();
    application.SetState(new Empty());
    var id = application.Files.Assets.EnsureId("res://models/tri.gltf");
    var handle = application.Resources.Load<ModelResource>(id);
    var model = application.Resources.Get(handle);
    Check(model is not null && model.Model.Meshes[0].Positions[1] == new Vector3(1, 0, 0), "a .gltf's buffer is read from beside it");
    Check(model!.AnimationsId.IsNone && application.Files.Assets.PathOf(model.MeshId(0)) == "res://models/tri.gltf#mesh/0", "a model with no animations has no library");
}

{
    // Models as instances in a scene, their material from a file, with the 3D renderer on and nothing to draw with.
    const int PictureSide = 32;
    File.WriteAllBytes(Path.Combine(folder, "models", "arm.glb"), arm);
    var texels = new byte[PictureSide * PictureSide * 4];
    Array.Fill(texels, (byte)200);
    File.WriteAllBytes(Path.Combine(folder, "models", "paint.png"), Fluxion.Image.Image.EncodePng(texels, PictureSide, PictureSide));
    using var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        Plugins = ["Import", "Animation", "Renderer3D"],
    });
    var assets = application.Files.Assets;
    var paint = assets.EnsureId("res://models/paint.png");
    File.WriteAllText(Path.Combine(folder, "models", "shared.mat3d"), $$"""
        { "shading": "openpbr", "albedo_color": [0.5, 0.25, 0.125, 1], "albedo_texture": "{{paint}}", "normal_texture": "{{paint}}", "metallic": 1,
          "emission": { "r": 1, "g": 0.5, "b": 0 }, "emission_luminance": 300, "transparency": "soft_scissor", "cull": "disabled", "uv_scale": [2, 3],
          "height_texture": { "picture": "{{paint}}", "channel": "green" }, "relief_depth": 0.05,
          "openpbr": { "coat_weight": 0.5, "coat_roughness_texture": "{{paint}}" }, "shader_values": { "glow": 4 } }
        """);
    var shared = assets.EnsureId("res://models/shared.mat3d");
    // As the renderer does once it has a device to draw with.
    Resources3D.MakeKeepable(application.Resources);
    var armId = assets.EnsureId("res://models/arm.glb");
    string materialName;
    using (var alone = ModelImporter.Import(arm)) materialName = alone.Model.Materials[0].Name;
    File.WriteAllText(Path.Combine(folder, "models", "arm.glb.import"),
                      $$"""{ "cast_shadow": false, "cull_margin": 3, "distance_field_detail": 2, "materials": [{ "name": "{{materialName}}", "material": "{{shared}}" }] }""");
    var instanceUuid = Uuid.Random();
    var scene = $$"""
        { "fluxion_scene": 3, "entities": [
          { "uuid": "{{instanceUuid}}", "name": "Arm", "instance": "{{armId}}", "Transform3D": { "position": { "x": 1, "y": 2, "z": 3 } } },
          { "uuid": "{{Uuid.Random()}}", "name": "Other", "instance": "{{armId}}" }] }
        """;
    File.WriteAllText(Path.Combine(folder, "arms.scene"), scene);
    application.SetState(new Empty());
    var world = application.State!.World;
    var roots = application.State.LoadScene("res://arms.scene");
    Check(roots.Count == 2 && roots[0].Name == "Arm" && roots[0].Get<Transform3D>().Value.Position == new Vector3(1, 2, 3),
          "a scene's entity is an instance of a model, called and placed as the scene says");
    var drawn = Drawn(roots[0]);
    Check(drawn.Count > 0 && drawn.TrueForAll(entity => !entity.Get<MeshInstance3D>().Value.CastShadow), "its meshes cast no shadow, as its import says");
    Check(roots[0].Get<ModelBounds3D>().Value is { CullMargin: 3, Radius: > 0 }, "and its animations are taken to reach as far as its import says");
    var mesh = application.Resources.Get(drawn[0].Get<MeshInstance3D>().Value.Mesh)!;
    Check(mesh.DistanceFieldDetail == 2, "its distance field is as fine as its import says");
    var material = application.Resources.Get(mesh.Surfaces[0].Material)!;
    Check(application.Resources.IdOf(mesh.Surfaces[0].Material) == shared && material is { Metallic: 1, DoubleSided: true, AlphaMode: AlphaMode3D.Mask, SoftEdges: true },
          "its material is the file its import gives");
    Check(!material.HeightPicture.IsNone && material is { HeightChannel: PictureChannel.Green, ReliefDepth: 0.05f }, "with the relief its height picture gives it");
    Check(material.Emission == new Vector3(300, 150, 0) && material.PictureScale == new Vector2(2, 3) && material.OpenPbr!.CoatWeight == 0.5f
          && !material.OpenPbr[OpenPbrInput.CoatRoughness].IsNone && material.SurfaceValues["glow"].X == 4, "with its emission in nits, its layers and its shader's numbers");
    var (colour, normal) = (application.Resources.Get(material.Picture)!, application.Resources.Get(material.NormalPicture)!);
    Check(colour.Format == Fluxion.Rhi.Format.Bc7RgbaUnormSrgb && normal.Format == Fluxion.Rhi.Format.Bc5RgUnorm && colour.Levels.Length == 6,
          "and one file's picture read as a colour and as a normal map, compressed with its levels");
    Check(application.Resources.Get(application.Resources.Load<Picture>(paint)) == colour, "the picture a scene names by its id is that one");
    var child = drawn[0];
    Check(child.Uuid != Drawn(roots[1])[0].Uuid && world.FindUuid(child.Uuid) == child, "an entity inside each instance has a UUID of its own");
    var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
    Check(saved.Contains($"\"instance\":\"{armId}\"", StringComparison.Ordinal) || saved.Contains($"\"instance\": \"{armId}\"", StringComparison.Ordinal),
          "a saved scene names the model again");
    Check(!saved.Contains("MeshInstance3D", StringComparison.Ordinal), "and not what is inside it");
    var childUuid = child.Uuid;
    foreach (var root in roots) world.Tree.Destroy(root.Id);
    File.WriteAllText(Path.Combine(folder, "arms.scene"), scene.Replace("}] }", $$"""
        }, { "uuid": "{{Uuid.Random()}}", "name": "Held", "parent": "{{childUuid}}" }] }
        """, StringComparison.Ordinal));
    application.State.LoadScene("res://arms.scene");
    Check(world.FindUuid(childUuid) is { IsNone: false } again && again.FindPath("Held") is { IsNone: false },
          "the same UUID the next time, so that a scene hangs an entity from one inside a model");
    try
    {
        File.WriteAllText(Path.Combine(folder, "arms.scene"), scene.Replace(armId.ToString(), "res://models/none.glb", StringComparison.Ordinal));
        application.State.LoadScene("res://arms.scene");
        Check(false, "a model that is not there is an error");
    }
    catch (SceneException wrong)
    {
        Check(wrong.Message.Contains("none.glb", StringComparison.Ordinal), "a model that is not there is a scene's mistake, which names it");
    }

    // A model as a layer: made step by step when a viewpoint is near, as its scene changes it, and freed when it is far.
    var farUuid = Uuid.Random();
    var farScene = $$"""
        { "fluxion_scene": 3, "entities": [
          { "uuid": "{{farUuid}}", "name": "Far arm", "instance": "{{armId}}", "Transform3D": { "position": { "x": 100 } }, "SceneLayer": { "within": 10 } }] }
        """;
    var whole = NewWorld();
    var tool = new SceneLoadOptions { Files = application.Files, Resources = application.Resources };
    var hand = Drawn(Scene.Load(whole, Encoding.UTF8.GetBytes(farScene), tool)[0])[0];
    var partUuid = hand.Uuid;
    hand.Get<MeshInstance3D>().Value.CastShadow = true;
    var changed = Encoding.UTF8.GetString(Scene.Save(whole, new SceneSaveOptions { Resources = application.Resources }));
    using (var written = System.Text.Json.JsonDocument.Parse(changed))
    {
        var change = written.RootElement.GetProperty("entities")[0].GetProperty("changes").EnumerateArray().Single();
        Check(change.GetProperty("uuid").GetString() == partUuid.ToString() && change.GetProperty("path").GetString() is { Length: > 0 }
              && change.GetProperty("MeshInstance3D").EnumerateObject().Count() == 1, "what a scene changes in a model is written as the changed field alone: " + changed);
    }
    // A model of its own, which no scene before this holds.
    foreach (var extension in (string[])["", ".import"])
        File.Copy(Path.Combine(folder, "models", "arm.glb" + extension), Path.Combine(folder, "models", "far.glb" + extension), overwrite: true);
    var farId = assets.EnsureId("res://models/far.glb");
    File.WriteAllText(Path.Combine(folder, "far.scene"), changed.Replace(armId.ToString(), farId.ToString(), StringComparison.Ordinal));
    world = NewWorld();
    var far = application.State!.LoadScene("res://far.scene")[0];
    var layers = world.Module<SceneLayers>();
    var layer = layers.Of(far)!;
    var walker = world.Spawn(Transform3D.At(0, 0, 0));
    layers.AddViewpoint(walker);
    application.RunFrame();
    Check(!layer.IsHere && Drawn(far).Count == 0, "a model that is far is not there");
    for (var round = 0; round < 2; round++)
    {
        walker.Get<Transform3D>().Value.Position = new Vector3(95, 0, 0);
        RunUntil(() => layer.IsHere);
        var part = world.FindUuid(partUuid);
        Check(layer.IsHere && !part.IsNone && part.Get<MeshInstance3D>().Value.CastShadow, $"a model comes when a viewpoint is near, changed as the scene says: {layer.State} {layer.Error}");
        var shape = part.Get<MeshInstance3D>().Value.Mesh;
        Check(application.Resources.Get(shape) is not null, "with its meshes");
        walker.Get<Transform3D>().Value.Position = default;
        RunUntil(() => layer.State == LayerState.Away);
        Check(layer.State == LayerState.Away && !part.IsAlive && application.Resources.Get(shape) is null, "and its meshes are freed when it goes, as nothing else holds them");
    }

    GameWorld NewWorld()
    {
        application.SetState(new Empty());
        application.RunFrame();
        return application.State!.World;
    }

    void RunUntil(Func<bool> isSo)
    {
        for (var tries = 0; tries < LoadingTries && !isSo(); tries++)
        {
            application.RunFrame();
            Thread.Sleep(1);
        }
    }

    static List<Entity> Drawn(Entity root)
    {
        var found = new List<Entity>();
        if (root.Has<MeshInstance3D>()) found.Add(root);
        foreach (var child in root.Children) found.AddRange(Drawn(child));
        return found;
    }
}

{
    // A scene opened in the background, its files read on the loading threads while frames go by.
    using var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        Plugins = ["Import", "Animation", "Renderer3D"],
    });
    var armId = application.Files.Assets.EnsureId("res://models/arm.glb");
    File.WriteAllText(Path.Combine(folder, "inner.scene"), $$"""
        { "fluxion_scene": 3, "entities": [{ "uuid": "{{Uuid.Random()}}", "name": "Inner", "instance": "{{armId}}" }] }
        """);
    var inner = application.Files.Assets.EnsureId("res://inner.scene");
    File.WriteAllText(Path.Combine(folder, "outer.scene"), $$"""
        { "fluxion_scene": 3, "entities": [{ "uuid": "{{Uuid.Random()}}", "name": "Outer", "instance": "{{inner}}" }] }
        """);
    application.SetState(new Empty());
    var loading = application.State!.LoadSceneAsync("res://outer.scene");
    Check(!loading.Finished && loading.Progress == 0 && loading.CurrentFile == "res://models/arm.glb" && loading.Roots.Count == 0,
          $"a scene on its way says which file it waits for, one that a scene inside it names: {loading.CurrentFile}");
    for (var tries = 0; tries < LoadingTries && !loading.Finished; tries++)
    {
        application.RunFrame();
        Thread.Sleep(LoadingWaitMilliseconds);
    }
    Check(loading is { Finished: true, Error: null, Progress: 1, CurrentFile: null, Roots: [{ Name: "Outer" }] }, $"and is opened once it is here: {loading.Error}");
    SceneLoading[] both = [application.State.LoadSceneAsync("res://outer.scene"), application.State.LoadSceneAsync("res://inner.scene")];
    // One frame is enough for both, but on a machine that is busy: a frame gives them only so much of its time.
    for (var tries = 0; tries < LoadingTries && !both.All(scene => scene.Finished); tries++) application.RunFrame();
    var opened = new List<string?>();
    foreach (var root in application.State.World.Roots) opened.Add(root.Name);
    Check(both.All(scene => scene is { Finished: true, Error: null, Roots.Count: 1 }) && opened.TakeLast(2).SequenceEqual(["Outer 2", "Inner"]),
          $"two whose files are here open in the order they were asked for: {string.Join(", ", opened)}");
    var gone = application.State.LoadSceneAsync("res://none.scene");
    Check(gone is { Finished: true, Error: not null, Roots.Count: 0 }, "a scene that is not there is finished, and says why");
    var left = application.State.LoadSceneAsync("res://outer.scene");
    application.SetState(new Empty());
    application.RunFrame();
    application.RunFrame();
    Check(!left.Finished && left.Roots.Count == 0, "a scene of a state that was left is not opened");
}

{
    // A model's mesh named by a scene before anything has read the model.
    using var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        Plugins = ["Import", "Animation", "Renderer3D"],
    });
    var armId = application.Files.Assets.EnsureId("res://models/arm.glb");
    var part = armId + "#mesh/0";
    File.WriteAllText(Path.Combine(folder, "part.scene"), $$"""
        { "fluxion_scene": 3, "entities": [{ "uuid": "{{Uuid.Random()}}", "name": "Hand", "MeshInstance3D": { "mesh": "{{part}}" } }] }
        """);
    application.SetState(new Empty());
    var world = application.State!.World;
    var hand = application.State.LoadScene("res://part.scene")[0].Get<MeshInstance3D>().Value.Mesh;
    Check(application.Resources.Get(hand) is { } && application.Resources.IdOf(hand) == armId.Part("mesh/0"),
          $"a scene names a mesh inside a model no one has read: {application.Resources.ErrorOf(hand)}");
    var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
    Check(saved.Contains(part, StringComparison.Ordinal), "and is saved naming the model and the part, for the next time it is read");
    var find = world.Module<MeshShapes>().Find!;
    Check(find(armId.Part("mesh/0")) is { Vertices.Length: > 0, Indices.Length: > 0 } && find(armId) is null, "a collider finds the mesh's triangles by the same id");
    var none = application.Resources.Load<Mesh3D>(armId + "#mesh/99");
    Check(application.Resources.StateOf(none) == ResourceState.Failed, "a mesh the model has not is a load that failed");

    // A label over a door says in the next game what it said in this one.
    var label = world.Spawn(Transform3D.At(0, 2, 0), new Text3D());
    label.Name = "Door";
    label.SetText("Exit");
    var labelled = Scene.Save(world, new SceneSaveOptions { Resources = application.Resources });
    application.SetState(new Empty());
    Scene.Load(application.State!.World, labelled, new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
    Check(application.State.World.FindByName("Door").Text() is "Exit", "a label is saved with its words");
}

ImportSettingsTests.Run(folder, Check);
InsideModelsTests.Run(folder, Check);
Directory.Delete(folder, recursive: true);
{
    // However they are added: an animation's word on a sprite's frame is the last.
    var world = new GameWorld();
    world.AddSystem(new Fluxion.Animation.Animators.AnimateAnimators());
    world.AddSystem(new Fluxion.Animation.Players.AnimatePlayers());
    world.AddSystem(new Fluxion.Renderer2D.AnimateSprites2D());
    Check(world.Schedule.SystemsIn(Phase.Update)[0] is Fluxion.Renderer2D.AnimateSprites2D, "sprites play their frames before the animations that set them");
}

Console.WriteLine($"Fluxion.ImportPlugin: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;
