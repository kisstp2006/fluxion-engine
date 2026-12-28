// SPDX-License-Identifier: MIT OR Apache-2.0
// Solids as a library: what boxes, cylinders, balls, outlines and meshes hold; joining, cutting and meeting them, at
// random too, always closed and always holding what they should; and triangles that meet corner to corner. Then through
// a whole application with no window: a wall with a door cut from it, drawn, seen through and walked through, made again
// only when it changes, with each shape's material, kept in a scene, and let go with its entity.
// `bench` measures instead.
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

using Fluxion.Plugins.Csg;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

const double Exact = 1e-6;
const float FixedStep = 1f / 60;
var still = Matrix4x4.Identity;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}
void Near(double wanted, double got, double within, string what) => Check(Math.Abs(wanted - got) <= within, $"{what}: {got} is not within {within} of {wanted}");

if (args is ["bench", ..])
{
    Bench.Run();
    return;
}

// What a mesh holds.
static double VolumeOf(Vector3[] positions, uint[] indices)
{
    var sum = 0.0;
    for (var at = 0; at < indices.Length; at += 3)
        sum += Vector3.Dot(positions[indices[at]], Vector3.Cross(positions[indices[at + 1]], positions[indices[at + 2]]));
    return sum / 6;
}

// Whether each edge, by its corners' places, is gone along as often one way as the other: no corner of one triangle in
// the middle of another's edge.
static bool MeetsCornerToCorner(SolidMesh mesh)
{
    var edges = new Dictionary<(Vector3, Vector3), int>();
    for (var at = 0; at < mesh.Indices.Length; at += 3)
        for (var corner = 0; corner < 3; corner++)
        {
            var (from, to) = (mesh.Positions[mesh.Indices[at + corner]], mesh.Positions[mesh.Indices[at + (corner + 1) % 3]]);
            edges[(from, to)] = edges.GetValueOrDefault((from, to)) + 1;
        }
    return edges.All(edge => edges.GetValueOrDefault((edge.Key.Item2, edge.Key.Item1)) == edge.Value);
}

void Whole(Solid solid, string what)
{
    if (!what.StartsWith("random")) Check(solid.IsClosed, what + " is closed");
    var mesh = solid.ToMesh();
    Check(MeetsCornerToCorner(mesh), what + "'s triangles meet corner to corner");
    Near(solid.Volume, VolumeOf(mesh.Positions, mesh.Indices), Math.Max(1e-3, solid.Volume * 1e-3), what + "'s mesh holds what it does");
}

// ---- Shapes

var cube = Solid.Box(new Vector3(2, 3, 4), still);
Near(24, cube.Volume, Exact, "a box");
Near(2 * (6 + 8 + 12), cube.Area, Exact, "a box's surface");
var can = Solid.Cylinder(1, 2, 64, true, still);
Near(Math.Tau, can.Volume, 0.02, "a cylinder");
var ball = Solid.Sphere(1, 48, 24, true, still);
Near(4.0 / 3 * Math.PI, ball.Volume, 0.03, "a ball");
foreach (var (solid, what) in new[] { (cube, "a box"), (can, "a cylinder"), (ball, "a ball") }) Whole(solid, what);
Near(1, Solid.Box(Vector3.One, Matrix4x4.CreateScale(-1, 1, 1)).Volume, Exact, "a mirrored box still faces out");
Check(ball.Holds(new(0.5, 0.5, 0.5)) && !ball.Holds(new(0.8, 0.8, 0.8)), "a ball knows what is in it");

var flatBall = Solid.Sphere(1, 8, 4, false, still);
Near(Solid.Sphere(1, 8, 4, true, still).Volume, flatBall.Volume, Exact, "how a ball is lit does not change it");
var (smoothMesh, flatMesh) = (Solid.Sphere(1, 8, 4, true, still).ToMesh(), flatBall.ToMesh());
for (var at = 0; at < smoothMesh.Positions.Length; at++)
    Check(Vector3.Dot(smoothMesh.Normals[at], smoothMesh.Positions[at]) > 0.999f, "a smooth ball is lit as if round");
Check(flatMesh.Positions.Length > smoothMesh.Positions.Length, "a flat one has corners of its own for each face");

Vector2[] ell = [new(0, 0), new(2, 0), new(2, 1), new(1, 1), new(1, 2), new(0, 2)];
Near(1.5, Solid.Prism(ell, 0.5f, still).Volume, Exact, "an L drawn out");
Whole(Solid.Prism(ell, 0.5f, still), "an L drawn out");
Near(1.5, Solid.Prism([.. ell.Reverse()], 0.5f, still).Volume, Exact, "an L drawn out, its corners the other way round");
Near(1, Solid.Prism([new(0, 0), new(0, 0), new(1, 0), new(1, 1), new(0, 1), new(0, 0)], 1, still).Volume, Exact, "corners on one another are one");
Check(Solid.Prism(ell.AsSpan(0, 2), 1, still).FaceCount == 0, "two corners are no outline");
Check(Solid.Prism([new(0, 0), new(1, 0), new(2, 0)], 1, still).FaceCount == 0, "a line is no outline");
var copied = cube.ToMesh();
Near(24, Solid.Mesh(copied.Positions, copied.Normals, copied.Indices, still).Volume, 1e-4, "a mesh");

// ---- Joined, cut and met

var wall = Solid.Box(new Vector3(4, 3, 0.5f), still);
var holed = wall.Combine(Solid.Box(new Vector3(1, 2, 1), Matrix4x4.CreateTranslation(0, -0.5f, 0), 1), CsgOperation.Subtract);
Near(6 - 1, holed.Volume, Exact, "a wall with a doorway");
Whole(holed, "a wall with a doorway");
Check(holed.Faces.Count(face => face.Material == 1) == 3, "the doorway's sides and top are the door's");

var two = Solid.Box(new Vector3(2), still);
var beside = Solid.Box(new Vector3(2), Matrix4x4.CreateTranslation(1, 0, 0));
Near(12, two.Combine(beside, CsgOperation.Union).Volume, Exact, "two boxes joined");
Near(4, two.Combine(beside, CsgOperation.Intersect).Volume, Exact, "two boxes met");
Near(4, two.Combine(beside, CsgOperation.Subtract).Volume, Exact, "a box cut from a box");
Near(8, two.Combine(Solid.Empty, CsgOperation.Union).Volume, Exact, "joined with nothing");
Check(two.Combine(Solid.Empty, CsgOperation.Subtract) == two && two.Combine(Solid.Empty, CsgOperation.Intersect).FaceCount == 0, "cut by nothing, and met with it");
Check(Solid.Empty.Combine(two, CsgOperation.Subtract).FaceCount == 0 && Solid.Empty.Combine(two, CsgOperation.Union) == two, "nothing cut, and nothing joined");
foreach (var operation in Enum.GetValues<CsgOperation>())
    Near(operation == CsgOperation.Subtract ? 0 : 8, two.Combine(two, operation).Volume, Exact, $"a box and itself, {operation}");

var small = Solid.Box(new Vector3(0.5f), still, 1);
Near(8 - 0.125, two.Combine(small, CsgOperation.Subtract).Volume, Exact, "a room with no door is hollow");
Whole(two.Combine(small, CsgOperation.Subtract), "a room with no door");
Near(8, two.Combine(small, CsgOperation.Union).Volume, Exact, "a box in a box adds nothing");
Check(two.Combine(small, CsgOperation.Union).FaceCount == 6, "a box in a box leaves no face");
Near(0.125, two.Combine(small, CsgOperation.Intersect).Volume, Exact, "a box in a box, met");
Check(small.Combine(two, CsgOperation.Subtract).FaceCount == 0, "a box cut away whole");

// Touching boxes lose the wall between them; those apart keep every face.
var touching = two.Combine(Solid.Box(new Vector3(2), Matrix4x4.CreateTranslation(2, 0, 0), 9), CsgOperation.Union);
Near(16, touching.Volume, Exact, "two boxes side by side");
Near(2 * (16 + 4), touching.Area, Exact, "two boxes side by side have no wall between them");
Check(two.Combine(Solid.Box(new Vector3(2), Matrix4x4.CreateTranslation(3, 0, 0), 9), CsgOperation.Union).FaceCount == 12, "boxes apart keep their faces");

// A round arch: half of a lying cylinder's end is in the block.
var arch = Solid.Box(new Vector3(4, 2, 1), still)
    .Combine(Solid.Cylinder(1, 2, 64, true, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, -1, 0), 1), CsgOperation.Subtract);
Near(8 - Math.PI / 2, arch.Volume, 0.02, "an arch");
Whole(arch, "an arch");

// Forty notches in a beam: the faces they do not touch stay as they were.
const int notches = 40;
var beam = Solid.Box(new Vector3(20, 2, 2), still);
for (var at = 0; at < notches; at++)
    beam = beam.Combine(Solid.Box(new Vector3(0.2f, 1, 3), Matrix4x4.CreateTranslation(-9.5f + at * 0.48f, 0.8f, 0), 1), CsgOperation.Subtract);
Near(80 - notches * 0.2 * 0.7 * 2, beam.Volume, 1e-4, "a beam with notches");
Whole(beam, "a beam with notches");

// Turned and moved at random: what two hold together and apart always adds up, and nothing leaks.
var random = new Random(5);
for (var turn = 0; turn < 60; turn++)
{
    Solid AtRandom()
    {
        var place = Matrix4x4.CreateFromYawPitchRoll(random.NextSingle() * 6, random.NextSingle() * 6, random.NextSingle() * 6)
                    * Matrix4x4.CreateTranslation(random.NextSingle(), random.NextSingle(), random.NextSingle());
        return random.Next(4) switch
        {
            0 => Solid.Box(new Vector3(1 + random.NextSingle(), 1, 2), place),
            1 => Solid.Cylinder(0.6f, 2, 5 + random.Next(20), true, place),
            2 => Solid.Sphere(0.9f, 6 + random.Next(12), 4 + random.Next(6), true, place),
            _ => Solid.Prism([new(-1, -1), new(1, -1), new(1, 0), new(0, 0), new(0, 1), new(-1, 1)], 1, place),
        };
    }
    var a = AtRandom().Combine(AtRandom(), CsgOperation.Union);
    var b = AtRandom().Combine(AtRandom(), CsgOperation.Subtract);
    var (joined, cut, met) = (a.Combine(b, CsgOperation.Union), a.Combine(b, CsgOperation.Subtract), a.Combine(b, CsgOperation.Intersect));
    Near(a.Volume + b.Volume, joined.Volume + met.Volume, 1e-3, $"random pair {turn}: joined and met are both");
    Near(a.Volume, cut.Volume + met.Volume, 1e-3, $"random pair {turn}: cut and met are the first");
    foreach (var (pair, what) in new[] { (joined, "joined"), (cut, "cut"), (met, "met") }) Whole(pair, $"random pair {turn}, {what},");
}

// ---- Triangles

var plain = two.ToMesh();
Check(plain is { Positions.Length: 24, Indices.Length: 36, Surfaces.Length: 1 }, "a box has four corners a face");
foreach (var uv in plain.Uvs) Check(Vector2.Abs(uv) == Vector2.One, "a picture is a metre to its width");
var dented = two.Combine(Solid.Box(Vector3.One, Matrix4x4.CreateTranslation(0, 1, 0), 2), CsgOperation.Subtract).ToMesh();
Check(dented.Surfaces is [{ Material: 0, FirstIndex: 0 }, { Material: 2 }], "each material's triangles are together, in order");
Check(dented.Surfaces.Sum(surface => surface.IndexCount) == dented.Indices.Length, "and they are all of them");

// ---- In a game

var folder = Path.Combine(Path.GetTempPath(), "fluxion-csg-tests");
Directory.CreateDirectory(folder);
using var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Renderer3D", "Physics3D", "Csg"], FixedFrameSeconds = FixedStep,
});
application.SetState(new Empty());
var world = application.State!.World;
var shapes = world.Module<CsgShapes3D>();
var resources = application.Resources;
var physics = world.Module<PhysicsWorld3D>();

// A wall six metres wide, three high and a third thick, standing on the floor, and a doorway in it.
const double wallHolds = 6 * 3 * 0.3, doorTakes = 1 * 2 * 0.3;
// The collider has a mesh that its author gave it, a small tile, which it is made from only while there is no shape beside it.
var tile = new Fluxion.Core.Assets.AssetId(Fluxion.Id.Uuid.FromUInt128(1));
world.ModuleOrAdd<CollisionMeshes3D>().Set(tile, [new(0.5f, 0.5f, 0), new(1.5f, 0.5f, 0), new(1, 1.5f, 0)], [0, 1, 2]);
var wallShape = world.Spawn(Transform3D.At(0, 1.5f, 0), new MeshInstance3D(), new Collider3D { Shape = ColliderShape3D.Mesh, Mesh = tile }, CsgShape3D.Box(new Vector3(6, 3, 0.3f)));
var door = world.Spawn(Transform3D.At(0, -0.5f, 0), CsgShape3D.Box(new Vector3(1, 2, 1)).Cutting());
door.SetParent(wallShape);
Mesh3D Drawn(Entity entity) => resources.Get(entity.Get<MeshInstance3D>().Value.Mesh)!;
double Holds(Entity entity) => VolumeOf(Drawn(entity).Positions, Drawn(entity).Indices);
world.Step();
Near(wallHolds - doorTakes, Holds(wallShape), 1e-3, "the wall is drawn with its doorway");
Check(shapes.MeshOf(door.Id).IsNone && shapes.MadeCount == 1, "the door has no mesh of its own");

bool Blocked(float x) => physics.CastRay(new Vector3(x, 1, -3), new Vector3(x, 1, 3)) is not null;
Check(!Blocked(0) && Blocked(2), "a ray goes through the doorway and not through the wall");
Check(wallShape.Get<Collider3D>().Value.Mesh == tile, "and the mesh that the collider says is as its author has it");
world.Step();
Check(shapes.MadeCount == 1, "a wall that stays as it is is made once");
door.Get<Transform3D>().Value.Position.X = 2;
world.Step();
Check(shapes.MadeCount == 2 && Blocked(0) && !Blocked(2), "the doorway moved, for the eye and for the rays");
door.Get<CsgShape3D>().Value.Size.X = 2;
world.Step();
Near(wallHolds - 2 * doorTakes, Holds(wallShape), 1e-3, "a wider doorway");
world.Tree.SetEnabled(door.Id, false);
world.Step();
Near(wallHolds, Holds(wallShape), 1e-3, "a door switched off leaves the wall whole");
world.Tree.SetEnabled(door.Id, true);
door.Get<CsgShape3D>().Value.Size.X = 1;
door.Get<Transform3D>().Value.Position.X = 0;
world.Step();
var before = GC.GetAllocatedBytesForCurrentThread();
var atRest = shapes.MadeCount;
for (var step = 0; step < 100; step++) shapes.MakeChanged();
Check(GC.GetAllocatedBytesForCurrentThread() == before && shapes.MadeCount == atRest, "looking for changes takes no memory");

// Someone walks through the doorway; someone beside it is stopped.
world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(10, 0.5f, 10)));
var through = world.Spawn(Transform3D.At(0, 0.95f, 3), new CharacterBody3D(), Collider3D.Capsule(0.3f, 1.8f));
var stopped = world.Spawn(Transform3D.At(2, 0.95f, 3), new CharacterBody3D(), Collider3D.Capsule(0.3f, 1.8f));
for (var step = 0; step < 180; step++)
{
    foreach (var walker in new[] { through, stopped })
    {
        ref var body = ref walker.Get<CharacterBody3D>().Value;
        body.Velocity = new Vector3(0, body.Velocity.Y - 9.8f * FixedStep, -2);
    }
    through.MoveAndSlide();
    stopped.MoveAndSlide();
    world.Step();
}
Check(through.Get<Transform3D>().Value.Position.Z < -2, "someone walks through the doorway");
Near(0.45, stopped.Get<Transform3D>().Value.Position.Z, 0.05, "someone is stopped by the wall");

// Each face has the material of the shape it came from.
var graphics = application.Plugins.Service<Graphics3D>();
var plaster = graphics.AddMaterial("plaster", new Material());
var wood = graphics.AddMaterial("wood", new Material());
wallShape.Get<CsgShape3D>().Value.Material = plaster;
world.Step();
Check(Drawn(wallShape).Surfaces is [var only] && only.Material == plaster, "a door with no material has the wall's");
door.Get<CsgShape3D>().Value.Material = wood;
world.Step();
Check(Drawn(wallShape).Surfaces is [var ofWall, var ofDoor] && ofWall.Material == plaster && ofDoor.Material == wood, "a doorway's sides are the door's");
wallShape.Get<CsgShape3D>().Value.LightmapTexels = 4;
world.Step();
Check(Drawn(wallShape).LightmapUvs is not null, "a shape is given a lightmap's UVs when asked");

// Groups, meeting, and a mesh.
var group = world.Spawn(new Transform3D(), new MeshInstance3D(), CsgShape3D.Group());
foreach (var x in new[] { -1f, 1f }) world.Spawn(Transform3D.At(x, 0, 0), CsgShape3D.Box(new Vector3(2))).SetParent(group);
var pillar = world.Spawn(new Transform3D(), new MeshInstance3D(), CsgShape3D.Cylinder(1, 2) with { Sides = 64 });
world.Spawn(new Transform3D(), CsgShape3D.Box(new Vector3(4, 0.5f, 4)).Meeting()).SetParent(pillar);
world.Step();
Near(16, Holds(group), 1e-3, "a group joins what is under it");
Near(Math.PI * 0.5, Holds(pillar), 0.01, "a pillar met with a slab is a disc");
var copy = world.Spawn(new Transform3D(), new MeshInstance3D(), CsgShape3D.Of(group.Get<MeshInstance3D>().Value.Mesh));
world.Step();
Near(16, Holds(copy), 1e-3, "a mesh is a shape");

// Groups in groups, and a box at the end of them.
var holder = world.Spawn(new Transform3D(), new MeshInstance3D(), CsgShape3D.Group());
var inner = holder;
for (var depth = 0; depth < 100; depth++)
{
    var next = world.Spawn(new Transform3D(), CsgShape3D.Group());
    next.SetParent(inner);
    inner = next;
}
world.Spawn(new Transform3D(), CsgShape3D.Box(new Vector3(2))).SetParent(inner);
world.Step();
Near(8, Holds(holder), 1e-3, "a shape under a hundred groups is drawn with them");
holder.Despawn();

// Kept in a scene, and made again from it.
var outline = world.Spawn(new Transform3D(), new MeshInstance3D(), CsgShape3D.Polygon(ell, 0.5f));
world.Step();
Near(1.5, Holds(outline), 1e-3, "an outline");
var scene = Scene.Save(world, new SceneSaveOptions { Resources = resources });
Check(Encoding.UTF8.GetString(scene).Contains("CSGShape3D"), "a scene holds shapes");
var made = shapes.MadeCount;
application.SetState(new Empty());
application.RunFrame();
var again = application.State!.World;
Scene.Load(again, scene, new SceneLoadOptions { Resources = resources });
again.Step();
var volumes = new List<double>();
foreach (var chunk in again.Entities.Query<CsgShape3D, MeshInstance3D>())
    foreach (var instance in chunk.Column<MeshInstance3D>(1))
        volumes.Add(VolumeOf(resources.Get(instance.Mesh)!.Positions, resources.Get(instance.Mesh)!.Indices));
volumes.Sort();
Check(volumes.Any(volume => Math.Abs(volume - 1.5) < 1e-3) && volumes.Any(volume => Math.Abs(volume - (wallHolds - doorTakes)) < 1e-3), "a scene's shapes come back as they were");

// A collider that the shape was taken from is made from what it says again.
{
    var bare = again.Spawn(Transform3D.At(0, 50, 0), new Collider3D { Shape = ColliderShape3D.Mesh }, CsgShape3D.Box(Vector3.One));
    again.Step();
    var other = again.Module<PhysicsWorld3D>();
    Check(!other.ShapeOf(bare.Id).IsNone && bare.Get<Collider3D>().Value.Mesh.IsNone, "a collider that names no mesh has the shape's");
    bare.Remove<CsgShape3D>();
    again.Step();
    again.Step();
    Check(other.ShapeOf(bare.Id).IsNone, "and none without it");
}

// Gone with its entity.
var temporary = again.Spawn(new Transform3D(), new MeshInstance3D(), new CsgShape3D());
again.Step();
var letGo = again.Module<CsgShapes3D>().MeshOf(temporary.Id);
Check(resources.Get(letGo) is not null, "a mesh is kept while its shape is there");
temporary.Despawn();
again.Step();
again.Step();
Check(resources.Get(letGo) is null, "a mesh goes with its shape");

Console.WriteLine($"{checks} checks passed");

internal sealed class Empty : GameState;

/// <summary>How long shapes take to make, each the median of many.</summary>
internal static class Bench
{
    public static void Run()
    {
        var still = Matrix4x4.Identity;
        Measure("a wall with a doorway", () => Solid.Box(new Vector3(6, 3, 0.3f), still)
            .Combine(Solid.Box(new Vector3(1, 2, 1), Matrix4x4.CreateTranslation(0, -0.5f, 0), 1), CsgOperation.Subtract));
        Measure("a beam with 40 notches", () =>
        {
            var beam = Solid.Box(new Vector3(20, 2, 2), still);
            for (var at = 0; at < 40; at++)
                beam = beam.Combine(Solid.Box(new Vector3(0.2f, 1, 3), Matrix4x4.CreateTranslation(-9.5f + at * 0.48f, 0.8f, 0), 1), CsgOperation.Subtract);
            return beam;
        });
        Measure("a house front of 200 windows", () =>
        {
            var front = Solid.Box(new Vector3(60, 30, 0.4f), still);
            for (var at = 0; at < 200; at++)
                front = front.Combine(Solid.Box(new Vector3(1.2f, 1.6f, 1), Matrix4x4.CreateTranslation(-28 + at % 20 * 2.9f, -13 + at / 20 * 2.8f, 0), 1), CsgOperation.Subtract);
            return front;
        });
        Measure("a ball of 128 by 64 cut from another", () => Solid.Sphere(1, 128, 64, true, still)
            .Combine(Solid.Sphere(0.8f, 128, 64, true, Matrix4x4.CreateTranslation(0.5f, 0.4f, 0.3f), 1), CsgOperation.Subtract));
    }

    private static void Measure(string what, Func<Solid> make)
    {
        const double seconds = 1.5;
        var (cutting, meshing) = (new List<double>(), new List<double>());
        var whole = Stopwatch.StartNew();
        Solid solid;
        SolidMesh mesh;
        do
        {
            var start = Stopwatch.GetTimestamp();
            solid = make();
            var made = Stopwatch.GetTimestamp();
            mesh = solid.ToMesh();
            cutting.Add(Stopwatch.GetElapsedTime(start, made).TotalMicroseconds);
            meshing.Add(Stopwatch.GetElapsedTime(made).TotalMicroseconds);
        }
        while (whole.Elapsed.TotalSeconds < seconds || cutting.Count < 5);
        cutting.Sort();
        meshing.Sort();
        Console.WriteLine($"{what,-40} cut {cutting[cutting.Count / 2],10:F1} us   mesh {meshing[meshing.Count / 2],10:F1} us   {solid.FaceCount,6} faces {mesh.Indices.Length / 3,7} triangles");
    }
}
