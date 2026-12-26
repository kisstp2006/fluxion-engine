// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>Simple shapes from a scene in a world nobody plays: one mesh for equal ones, another when their numbers change,
/// none left behind; every shape as big as it says; and what a scene view's handles are told of lights and cameras.</summary>
static class Primitives
{
    private const string TwoBoxes = """
        { "fluxion_scene": 3, "entities": [
          { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Wall", "Transform3D": {}, "MeshInstance3D": {}, "PrimitiveMesh3D": { "size": { "x": 2, "y": 1, "z": 1 } } },
          { "uuid": "22222222-2222-4222-8222-222222222222", "name": "Other", "Transform3D": {}, "MeshInstance3D": {}, "PrimitiveMesh3D": { "size": { "x": 2, "y": 1, "z": 1 }, "radius": 7 } } ] }
        """;

    public static void Run(Action<bool, string> check)
    {
        const float Tolerance = 0.001f;
        foreach (var (shape, size) in ((PrimitiveMesh3D, Vector3)[])
        [
            (PrimitiveMesh3D.Box(new(1, 2, 3)), new(1, 2, 3)), (PrimitiveMesh3D.Sphere(2), new(4)), (PrimitiveMesh3D.Plane(3, 5), new(3, 0, 5)),
            (PrimitiveMesh3D.Cylinder(1, 4), new(2, 4, 2)), (PrimitiveMesh3D.Capsule(1, 4), new(2, 4, 2)), (PrimitiveMesh3D.Cone(1, 3), new(2, 3, 2)),
            (PrimitiveMesh3D.Torus(2, 0.5f), new(5, 1, 5)),
        ])
        {
            var mesh = shape.ToMesh();
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            foreach (var corner in mesh.Positions) (low, high) = (Vector3.Min(low, corner), Vector3.Max(high, corner));
            check(Vector3.Distance(high - low, size) < Tolerance && (high + low).Length() < Tolerance, $"a {shape.Shape} is {high - low}, not {size}, about its middle");
            var outward = 0;
            for (var corner = 0; corner < mesh.Indices.Length; corner += 3)
            {
                var (a, b, c) = (mesh.Positions[(int)mesh.Indices[corner]], mesh.Positions[(int)mesh.Indices[corner + 1]], mesh.Positions[(int)mesh.Indices[corner + 2]]);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), mesh.Normals[(int)mesh.Indices[corner]]) >= -Tolerance) outward++;
            }
            check(outward * 3 == mesh.Indices.Length, $"every face of a {shape.Shape} faces the way it is lit");
        }

        var folder = Directory.CreateTempSubdirectory("fluxion-primitives ").FullName;
        using (var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"],
        }))
        using (var world = application.MakeStillWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(TwoBoxes));
            world.Look();
            var (wall, other) = (world.FindByName("Wall"), world.FindByName("Other"));
            var meshes = world.Module<PrimitiveMeshes3D>();
            var shared = wall.Get<MeshInstance3D>().Value.Mesh;
            check(meshes.Count == 1 && !shared.IsNone && other.Get<MeshInstance3D>().Value.Mesh == shared, "two boxes of one size share a mesh, though a number a box has not differs");
            wall.Get<PrimitiveMesh3D>().Value.Shape = PrimitiveShape3D.Sphere;
            world.Look();
            check(meshes.Count == 2 && wall.Get<MeshInstance3D>().Value.Mesh != shared && other.Get<MeshInstance3D>().Value.Mesh == shared, "one made a sphere has a mesh of its own");
            wall.Enabled = false;
            world.Look();
            check(meshes.Count == 1, "one switched off lets its mesh go");
            wall.Enabled = true;
            world.Look();
            check(meshes.Count == 2 && application.Resources.Get(wall.Get<MeshInstance3D>().Value.Mesh) is { VertexCount: > 24 }, "and has one again when it is switched on");
            using (var second = application.MakeStillWorld())
            {
                Scene.Load(second, Encoding.UTF8.GetBytes(TwoBoxes));
                second.Look();
            }
            check(application.Resources.Get(shared) is not null, "a world closed beside it takes only its own meshes along");
            other.Despawn();
            world.Look();
            check(meshes.Count == 1 && application.Resources.Get(shared) is null, "the last one gone, its mesh is let go");
            check(Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources })) is var saved
                  && saved.Contains("\"PrimitiveMesh3D\"") && !saved.Contains("\"mesh\""), "a scene keeps the numbers and not the mesh: " + saved);
            check(application.Resources.EndingsOf(typeof(Material)).Contains(".mat3d") && application.Resources.KindsOf("wall.PNG").Contains(typeof(Picture)), "what a material and a picture are read from");
            // A shadow that a game switched off by its field is one it can switch on again after the scene was saved.
            using (var lit = application.MakeStillWorld())
            using (var read = application.MakeStillWorld())
            {
                var options = new SceneSaveOptions { Resources = application.Resources };
                lit.Spawn(new PointLight3D(), new Shadow3D { Enabled = false }).Name = "lamp";
                var written = Encoding.UTF8.GetString(Scene.Save(lit, options));
                Scene.Load(read, Encoding.UTF8.GetBytes(written));
                check(read.FindByName("lamp").TryGet<Shadow3D>(out var shadow) && !shadow.Value.Enabled, "a shadow off by its own field comes back as it was: " + written);
            }
            File.WriteAllText(Path.Combine(folder, "wall.mat3d"), """
                { // As people write: a comment, and a comma after the last.
                  "metallic": 1, "roughness": 0.25, }
                """);
            check(application.Resources.Get(application.Resources.Load<Material>("res://wall.mat3d")) is { Metallic: 1, Roughness: 0.25f }, "a material's file may have a comment and a last comma");
        }
        Directory.Delete(folder, recursive: true);

        HandleShape? HandleOf(string component, string field) =>
            SceneComponents.Find(component)!.Fields.Single(each => each.Member == field).Hints.Get<HandleAttribute>()?.Shape;
        check(HandleOf("SpotLight3D", "Angle") == HandleShape.Cone && HandleOf("PointLight3D", "Range") == HandleShape.Range && HandleOf("AreaLight3D", "Width") == HandleShape.Width
              && HandleOf("Camera3D", "FieldOfView") == HandleShape.FieldOfView && HandleOf("Camera3D", "Near") is null, "what a handle of a light or a camera drags");
    }
}
