// SPDX-License-Identifier: MIT OR Apache-2.0
// Models brought in: an FBX rig with two animation stacks made into an .anim library of named clips, a skinned arm
// with its meshlets and skeleton, and a part's id made from its model's. Then through a whole application with no
// window: a model loaded by its UUID, its parts kept by the asset database at the model's path and a '#', its clips
// loaded by their own UUID as an .anim file's text is, the same ids in another application loading in the background,
// and a .gltf whose buffer is read from beside it.
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Id;
using Fluxion.Import;
using Fluxion.Plugins.Import;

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

Directory.Delete(folder, recursive: true);
Console.WriteLine($"Fluxion.ImportPlugin: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;
