// SPDX-License-Identifier: MIT OR Apache-2.0
// Navigation as a library: floors baked from boxes, round pillars, up ramps and under beams; meshes cut along a line;
// a .navmesh written and read back; maps of several meshes joined at their edges and by jumps, and narrowed by
// blockers; agents keeping out of each other's way. Then through a whole application with no window: a region baked
// from the colliders and a geometry source hanging from it, agents walking round a pillar, past each other, over a
// link, through the other doorway and round a cart; the debug view of the floor; a scene that keeps the mesh by its
// UUID; the scripting API; and steps of walking agents that take no memory.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Physics3D;
using Fluxion.Plugins.Navigation;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

const float FixedStep = 1f / 60;
const float Gravity = 9.8f;
const float WalkSpeed = 4;
const float Near = 1e-3f;
// An outline may stray this far from the cells along a wall: 1.3 cells of a quarter metre.
const float Stray = 1.3f * 0.25f;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

static void AddBox(NavigationBakeInput input, Vector3 low, Vector3 high, float degrees = 0)
{
    ReadOnlySpan<uint> faces = [2, 6, 7, 3, 0, 1, 5, 4, 1, 3, 7, 5, 0, 4, 6, 2, 4, 5, 7, 6, 0, 2, 3, 1];
    var angle = degrees * MathF.PI / 180;
    var middle = (low + high) / 2;
    var first = (uint)input.Vertices.Count;
    var firstTriangle = input.TriangleCount;
    for (var corner = 0; corner < 8; corner++)
    {
        var point = new Vector3((corner & 1) != 0 ? high.X : low.X, (corner & 2) != 0 ? high.Y : low.Y, (corner & 4) != 0 ? high.Z : low.Z);
        var away = point - middle;
        input.AddVertex(middle + new Vector3(away.X * MathF.Cos(angle) - away.Y * MathF.Sin(angle), away.X * MathF.Sin(angle) + away.Y * MathF.Cos(angle), away.Z));
    }
    for (var face = 0; face < faces.Length; face += 4)
    {
        input.AddTriangle(first, faces[face], faces[face + 1], faces[face + 2]);
        input.AddTriangle(first, faces[face], faces[face + 2], faces[face + 3]);
    }
    input.CloseSolid(firstTriangle);
}

static NavigationBakeInput Boxes(params ReadOnlySpan<(Vector3 Low, Vector3 High, float Degrees)> boxes)
{
    var input = new NavigationBakeInput();
    foreach (var (low, high, degrees) in boxes) AddBox(input, low, high, degrees);
    return input;
}

static NavigationMesh Bake(NavigationBakeInput input, NavigationBakeSettings settings) => NavigationMeshBaker.Bake(input, settings, out _);

static float PolygonArea(NavigationMesh mesh)
{
    var total = 0f;
    for (var index = 0u; index < mesh.Polygons.Length; index++)
    {
        var first = mesh.Corner(index, 0);
        for (var corner = 1; corner < mesh.Polygons[index].Count - 1; corner++)
        {
            var second = mesh.Corner(index, corner) - first;
            var third = mesh.Corner(index, corner + 1) - first;
            total += MathF.Abs(second.X * third.Z - second.Z * third.X) / 2;
        }
    }
    return total;
}

static bool LegsClear(ReadOnlySpan<Vector3> path, float half)
{
    for (var leg = 0; leg + 1 < path.Length; leg++)
        for (var step = 0; step <= 20; step++)
        {
            var point = Vector3.Lerp(path[leg], path[leg + 1], step / 20f);
            if (MathF.Max(MathF.Abs(point.X), MathF.Abs(point.Z)) <= half) return false;
        }
    return true;
}

static float LengthOf(List<Vector3> path)
{
    var length = 0f;
    for (var leg = 0; leg + 1 < path.Count; leg++) length += Vector3.Distance(path[leg], path[leg + 1]);
    return length;
}

// What its triangles, wound outwards, close.
static float VolumeOf(NavigationBakeInput input)
{
    var volume = 0f;
    for (var triangle = 0; triangle < input.Indices.Count; triangle += 3)
        volume += Vector3.Dot(input.Vertices[(int)input.Indices[triangle]],
                              Vector3.Cross(input.Vertices[(int)input.Indices[triangle + 1]], input.Vertices[(int)input.Indices[triangle + 2]])) / 6;
    return volume;
}

static NavigationMesh Square(Vector3 at, float size)
{
    var polygon = NavigationPolygon.Empty(63);
    for (var corner = 0; corner < 4; corner++) polygon.Corners[corner] = (uint)corner;
    polygon.Count = 4;
    return new NavigationMesh([at, at + new Vector3(0, 0, size), at + new Vector3(size, 0, size), at + new Vector3(size, 0, 0)], [polygon],
                              new NavigationAgentSize(1.5f, 0.5f, 0.25f, MathF.PI / 4));
}

// ---- Baking -------------------------------------------------------------------------------------

{
    // The solids colliders make are wound outwards: what they close has a volume above nought.
    Vector3[] vertices = [];
    uint[] indices = [];
    Geometry[] shapes = [Geometry.Box(new Vector3(1, 0.5f, 2)), Geometry.Sphere(1), Geometry.Capsule(1, 0.5f), Geometry.Cylinder(1, 0.5f)];
    float[] volumes = [8, 4.19f, 2.09f, 1.57f];
    for (var index = 0; index < shapes.Length; index++)
    {
        var input = new NavigationBakeInput();
        NavigationGeometry3D.AddGeometry(shapes[index], Matrix4x4.Identity, input, ref vertices, ref indices);
        var volume = VolumeOf(input);
        Check(input.Solids.Count == 1 && volume > volumes[index] * 0.8f && volume < volumes[index] * 1.01f,
              $"a collider's {shapes[index].Type} is one solid wound outwards: {volume}");
        if (shapes[index].Type == GeometryType.Box) continue;
        // With more sides it is nearer to its true size, with fewer farther from it.
        foreach (var (sides, atLeast, atMost) in ((int, float, float)[])[(3, 0.2f, 0.6f), (64, 0.985f, 1.005f), (1000, 0.985f, 1.005f)])
        {
            var other = new NavigationBakeInput { RoundSides = sides };
            NavigationGeometry3D.AddGeometry(shapes[index], Matrix4x4.Identity, other, ref vertices, ref indices);
            var held = VolumeOf(other);
            Check(held > volumes[index] * atLeast && held < volumes[index] * atMost, $"a {shapes[index].Type} of {sides} sides: {held} of {volumes[index]}");
        }
    }
}

{
    var floor = Bake(Boxes((new Vector3(-5, -0.5f, -5), new Vector3(5, 0, 5), 0)), new NavigationBakeSettings());
    Check(floor.Polygons.Length >= 1 && floor.ConnectedFrom(0) == floor.Polygons.Length, "an open floor is one piece");
    var area = PolygonArea(floor);
    Check(area > 7.5f * 7.5f && area < 9.2f * 9.2f, $"worn back from its edges by the agent's radius: {area}");
    Check(floor.Vertices.All(vertex => MathF.Abs(vertex.X) <= 4.6f && MathF.Abs(vertex.Z) <= 4.6f && MathF.Abs(vertex.Y) <= 0.3f), "and on its top");
    Check(floor.Closest(new Vector3(0, 0.1f, 0)) is { } middle && MathF.Abs(middle.Point.X) < 1e-4f, "its middle is on it");
}

{
    var mesh = Bake(Boxes((new Vector3(-6, -0.5f, -6), new Vector3(6, 0, 6), 0), (new Vector3(-1, 0, -1), new Vector3(1, 3, 1), 0)), new NavigationBakeSettings());
    Check(mesh.ConnectedFrom(0) == mesh.Polygons.Length, "a floor round a pillar is one piece");
    var at = mesh.Closest(Vector3.Zero)!.Value.Point;
    Check(MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Z)) >= 1.5f - Stray, $"with a hole where the pillar is, worn wider by the radius: {at}");
    var path = new NavigationPath();
    mesh.FindPath(new Vector3(0, 0, -4), new Vector3(0, 0, 4), path);
    Check(!path.Partial && path.Points.Count >= 3 && LegsClear(CollectionsMarshal.AsSpan(path.Points), 1.5f - Stray), "and a way goes round it");
    Check(LengthOf(path.Points) < 9.5f, $"pulled tight round its worn corners: {LengthOf(path.Points)}");
}

{
    var ramp = Boxes((new Vector3(-10, -0.5f, -3), new Vector3(10, 0, 3), 0), (new Vector3(4, 0, -3), new Vector3(10, 1, 3), 0),
                     (new Vector3(0.5f, 0.3f, -2), new Vector3(4.5f, 0.6f, 2), 17));
    var mesh = Bake(ramp, new NavigationBakeSettings { CellSize = 0.2f, CellHeight = 0.1f });
    var path = new NavigationPath();
    mesh.FindPath(new Vector3(-6, 0, 0), new Vector3(7, 1, 0), path);
    Check(!path.Partial && MathF.Abs(path.Points[^1].Y - 1) < 0.25f, "a gentle ramp is walked up to a platform");
    var up = mesh.Closest(new Vector3(7, 0, 0.5f))!.Value.Point;
    Check(MathF.Abs(up.X - 7) < 1e-4f && MathF.Abs(up.Z - 0.5f) < 1e-4f && up.Y > 0.7f, $"a point under the platform is on it, where it is: {up}");
    var steep = Boxes((new Vector3(-10, -0.5f, -3), new Vector3(10, 0, 3), 0), (new Vector3(4, 0, -3), new Vector3(10, 1, 3), 0),
                      (new Vector3(2.6f, -0.2f, -2), new Vector3(4.6f, 0.1f, 2), 60));
    Bake(steep, new NavigationBakeSettings { CellSize = 0.2f, CellHeight = 0.1f }).FindPath(new Vector3(-6, 0, 0), new Vector3(7, 1, 0), path);
    Check(path.Partial, "a steep one is not");
}

{
    var beam = Boxes((new Vector3(-6, -0.5f, -2), new Vector3(6, 0, 2), 0), (new Vector3(-0.25f, 0, -2), new Vector3(0.25f, 3, -1), 0),
                     (new Vector3(-0.25f, 0, 1), new Vector3(0.25f, 3, 2), 0), (new Vector3(-0.25f, 1.2f, -1), new Vector3(0.25f, 3, 1), 0));
    var path = new NavigationPath();
    Bake(beam, new NavigationBakeSettings { AgentRadius = 0.3f, CellSize = 0.1f, CellHeight = 0.1f }).FindPath(new Vector3(-4, 0, 0), new Vector3(4, 0, 0), path);
    Check(path.Partial, "a doorway under a low beam is not walked through by a tall agent");
    Bake(beam, new NavigationBakeSettings { AgentRadius = 0.3f, AgentHeight = 1, CellSize = 0.1f, CellHeight = 0.1f })
        .FindPath(new Vector3(-4, 0, 0), new Vector3(4, 0, 0), path);
    Check(!path.Partial, "but is by a short one");
}

{
    var slope = Boxes((new Vector3(-10, -0.5f, -3), new Vector3(10, 0, 3), 0), (new Vector3(4, 0, -3), new Vector3(10, 1, 3), 0),
                      (new Vector3(1.3f, 0.25f, -2), new Vector3(4.3f, 0.55f, 2), 25));
    var path = new NavigationPath();
    foreach (var settings in (NavigationBakeSettings[])[new() { AgentMaxClimb = 0.1f }, new() { AgentMaxClimb = 0.1f, CellSize = 0.2f, CellHeight = 0.05f }])
    {
        Bake(slope, settings).FindPath(new Vector3(-6, 0, 0), new Vector3(7, 1, 0), path);
        Check(!path.Partial, $"a slope is walked up with coarse cells and a low climb ({settings.CellSize}, {settings.CellHeight})");
    }
    var kerb = Boxes((new Vector3(-10, -0.5f, -3), new Vector3(10, 0, 3), 0), (new Vector3(2, 0, -3), new Vector3(10, 0.6f, 3), 0));
    Bake(kerb, new NavigationBakeSettings { AgentMaxClimb = 0.1f }).FindPath(new Vector3(-6, 0, 0), new Vector3(6, 0.6f, 0), path);
    Check(path.Partial, "and a kerb higher than the slope's steps is not stepped onto");
}

{
    var ramp = Boxes((new Vector3(-10, -0.5f, -3), new Vector3(10, 0, 3), 0), (new Vector3(4, 0, -3), new Vector3(10, 1, 3), 0),
                     (new Vector3(0.5f, 0.3f, -2), new Vector3(4.5f, 0.6f, 2), 17));
    var mesh = Bake(ramp, new NavigationBakeSettings { CellSize = 0.2f, CellHeight = 0.05f });
    Check(mesh.Details.Length == mesh.Polygons.Length, "every polygon has its heights sampled");
    var slope = MathF.Tan(17 * MathF.PI / 180);
    foreach (var x in (float[])[-5, -2, 2.5f, 7])
    {
        var found = mesh.Closest(new Vector3(x, 3, 0))!.Value.Point;
        var expected = x < 0.5f ? 0 : x > 4.3f ? 1 : 0.45f + (x - 2.5f) * slope + 0.15f / MathF.Cos(17 * MathF.PI / 180);
        Check(MathF.Abs(found.Y - expected) < 0.12f, $"the height at {x} is the floor's, the ramp's or the platform's: {found.Y}, not {expected}");
    }
    var back = NavigationMesh.Read(mesh.Write());
    Check(back.DetailHeights.Length == mesh.DetailHeights.Length
          && MathF.Abs(back.Closest(new Vector3(2.5f, 3, 0))!.Value.Point.Y - mesh.Closest(new Vector3(2.5f, 3, 0))!.Value.Point.Y) < 1e-6f,
          "and written and read back, they are still there");
}

{
    var floor = Boxes((new Vector3(-10, -0.5f, -4), new Vector3(10, 0, 4), 0));
    var left = Bake(floor, new NavigationBakeSettings { Bounds = new NavigationBakeBounds(new Vector3(-10, 0, -10), new Vector3(0, 0, 10)) });
    var right = Bake(floor, new NavigationBakeSettings { Bounds = new NavigationBakeBounds(new Vector3(0, 0, -10), new Vector3(10, 0, 10)) });
    Check(MathF.Abs(left.Vertices.Max(vertex => vertex.X)) < Near && MathF.Abs(right.Vertices.Min(vertex => vertex.X)) < Near,
          "two meshes baked from one floor cut along a line meet on it");
    Check(left.Vertices.All(vertex => vertex.X >= -9.6f), "worn back at the floor's own edges");
    Check(left.ConnectedFrom(0) == left.Polygons.Length && right.ConnectedFrom(0) == right.Polygons.Length, "each still one piece");
}

// ---- Files --------------------------------------------------------------------------------------

{
    var mesh = Square(Vector3.Zero, 1);
    var bytes = mesh.Write();
    var back = NavigationMesh.Read(bytes);
    Check(back.Vertices.Length == 4 && back.Agent.Radius == 0.5f && back.Polygons[0].Count == 4, "a navigation mesh is written and read back the same");
    var refused = 0;
    foreach (var bad in (byte[][])[bytes[..^3], Encoding.ASCII.GetBytes("FXNAV000")])
    {
        try { NavigationMesh.Read(bad); }
        catch (InvalidDataException) { refused++; }
    }
    Check(refused == 2, "and a cut-off or unknown one is refused");
    Check(mesh.Closest(new Vector3(0.5f, 2, 0.25f))!.Value.Point == new Vector3(0.5f, 0, 0.25f), "a point over it is straight below");
    Check(MathF.Abs(mesh.Closest(new Vector3(3, 0, 0.5f))!.Value.Point.X - 1) < 1e-6f, "one off it at the nearest edge");
}

// ---- Maps ---------------------------------------------------------------------------------------

{
    var left = Square(Vector3.Zero, 4);
    var right = Square(Vector3.Zero, 4);
    var moved = Matrix4x4.CreateTranslation(4.1f, 0, 1);
    Matrix4x4.Invert(moved, out var back);
    var map = new NavigationMap([new NavigationMapPart(left), new NavigationMapPart(right, moved, back)], [], new NavigationMapSettings());
    Check(map.PolygonCount == 2 && map.LinksOf(0).Length == 1 && map.LinksOf(1).Length == 1, "two meshes side by side are one map");
    var door = map.LinksOf(0)[0];
    Check(MathF.Abs(MathF.Min(door.Start.Z, door.End.Z) - 1) < 1e-4f, "joined where they overlap");
    var path = new NavigationPath();
    map.FindPath(new Vector3(1, 0, 0.5f), new Vector3(7, 0, 4.5f), path);
    Check(!path.Partial && path.Corridor.Count == 2 && path.Points.Count == 2, "a way goes straight through the doorway where it fits");
    map.FindPath(new Vector3(3, 0, 0.2f), new Vector3(7.5f, 0, 1.4f), path);
    Check(path.Points.Count == 3 && MathF.Abs(path.Points[1].X - 4) < Near && MathF.Abs(path.Points[1].Z - 1) < Near, "and round its end where it does not");
    var apart = Matrix4x4.CreateTranslation(5, 0, 0);
    Matrix4x4.Invert(apart, out var apartBack);
    new NavigationMap([new NavigationMapPart(left), new NavigationMapPart(right, apart, apartBack)], [], new NavigationMapSettings())
        .FindPath(new Vector3(1, 0, 0.5f), new Vector3(7, 0, 3), path);
    Check(path.Partial, "too far apart, they do not meet");
}

{
    var map = new NavigationMap([new NavigationMapPart(Square(Vector3.Zero, 4)), new NavigationMapPart(Square(new Vector3(8, 2, 0), 4))],
                                [new NavigationJump(new Vector3(3.8f, 0, 2), new Vector3(8.2f, 2, 2), Bidirectional: false, Id: 7)], new NavigationMapSettings());
    var path = new NavigationPath();
    map.FindPath(new Vector3(1, 0, 1), new Vector3(10, 2, 3), path);
    var at = path.Marks.FindIndex(mark => mark.Kind == PathMarkKind.LinkStart);
    Check(!path.Partial && at >= 0 && path.Marks[at].Link == 7 && path.Marks[at + 1].Kind == PathMarkKind.LinkEnd, "a jump joins two floors apart");
    Check(MathF.Abs(path.Points[at].X - 3.8f) < Near && MathF.Abs(path.Points[at + 1].X - 8.2f) < Near, "its ends are marked corners of the way");
    map.FindPath(new Vector3(10, 2, 3), new Vector3(1, 0, 1), path);
    Check(path.Partial, "and one that goes one way only is not taken back");
}

{
    var map = new NavigationMap([new NavigationMapPart(Square(Vector3.Zero, 4)), new NavigationMapPart(Square(new Vector3(4, 0, 0), 4))], [], new NavigationMapSettings());
    var path = new NavigationPath();
    NavigationBlocker[] standing = [new(new Vector3(4, 0, 2), 1)];
    map.FindPath(new Vector3(1, 0, 2), new Vector3(7, 0, 2), path, new NavigationQuery(standing, 0.2f));
    Check(!path.Partial && path.Points.Exists(point => MathF.Abs(point.X - 4) < Near && MathF.Abs(point.Z - 2) >= 1.2f - Near),
          "a blocker in a doorway narrows it, and the way goes past it");
    NavigationBlocker[] across = [new(new Vector3(4, 0, 2), 2.5f)];
    map.FindPath(new Vector3(1, 0, 2), new Vector3(7, 0, 2), path, new NavigationQuery(across, 0));
    Check(path.Partial, "one wider than the doorway closes it");
}

// ---- Avoidance ----------------------------------------------------------------------------------

{
    var solver = new AvoidanceSolver();
    var velocity = new Vector2[2];
    solver.Solve([new AvoidanceAgent(Vector2.Zero, Vector2.Zero, new Vector2(3, 4), 0.5f, 10)], 0.1f, velocity);
    Check(velocity[0] == new Vector2(3, 4), "an agent alone goes as it wants");
    solver.Solve([new AvoidanceAgent(Vector2.Zero, Vector2.Zero, new Vector2(30, 40), 0.5f, 5)], 0.1f, velocity);
    Check(MathF.Abs(velocity[0].Length() - 5) < 1e-4f, "no faster than it can");

    const float Step = 0.05f;
    AvoidanceAgent[] walkers = [new(new Vector2(-5, 0.05f), new Vector2(1, 0), new Vector2(1, 0), 0.5f, 1.5f, TimeHorizon: 3),
                                new(new Vector2(5, -0.05f), new Vector2(-1, 0), new Vector2(-1, 0), 0.5f, 1.5f, TimeHorizon: 3)];
    var closest = float.PositiveInfinity;
    for (var step = 0; step < 400; step++)
    {
        solver.Solve(walkers, Step, velocity);
        for (var index = 0; index < walkers.Length; index++)
            walkers[index] = walkers[index] with { Velocity = velocity[index], Position = walkers[index].Position + velocity[index] * Step };
        closest = MathF.Min(closest, Vector2.Distance(walkers[0].Position, walkers[1].Position));
    }
    Check(closest > 0.95f && walkers[0].Position.X > 4 && walkers[1].Position.X < -4, $"two agents walking at each other pass without touching: {closest}");

    AvoidanceAgent[] crossing = [new(new Vector2(-5, 0), new Vector2(1.5f, 0), new Vector2(1.5f, 0), 0.4f, 2, TimeHorizon: 2),
                                 new(new Vector2(0, -4.5f), new Vector2(0, 1.4f), new Vector2(0, 1.4f), 0.8f, 1.4f, Avoids: false)];
    closest = float.PositiveInfinity;
    for (var step = 0; step < 300; step++)
    {
        solver.Solve(crossing, Step, velocity);
        for (var index = 0; index < crossing.Length; index++)
            crossing[index] = crossing[index] with { Velocity = velocity[index], Position = crossing[index].Position + velocity[index] * Step };
        closest = MathF.Min(closest, Vector2.Distance(crossing[0].Position, crossing[1].Position));
    }
    Check(MathF.Abs(crossing[1].Position.X) < 1e-6f && closest > 1.15f && crossing[0].Position.X > 5,
          $"an agent crossing the way of an obstacle that does not turn goes round it alone: {closest}");
}

// ---- Through an application ---------------------------------------------------------------------

var folder = Path.Combine(Path.GetTempPath(), "fluxion-navigation-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Physics3D", "Navigation"], FixedFrameSeconds = FixedStep,
});

GameWorld Fresh(GameApplication application)
{
    application.SetState(new Empty());
    return application.State!.World;
}

Entity Under(Entity region, Entity child)
{
    child.SetParent(region);
    return child;
}

// A region with a floor twenty across hanging from it, a collider, and a pillar two across in the middle, from a
// geometry source as a renderer's box mesh would be.
Entity Level(GameWorld world)
{
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(10, 0.5f, 10))));
    var pillars = new Pillars();
    pillars.Placed.Add(Under(region, world.Spawn(Transform3D.At(0, 1.5f, 0))).Id);
    world.Module<NavigationWorld3D>().AddGeometrySource(pillars);
    return region;
}

// What hangs from a region, or from what moves, however deep.
{
    using var application = Make();
    var world = Fresh(application);
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    var cart = world.Spawn(new Transform3D(), new RigidBody3D());
    var (inRegion, onCart) = (region, cart);
    for (var link = 0; link < 100; link++)
    {
        inRegion = Under(inRegion, world.Spawn(new Transform3D()));
        onCart = Under(onCart, world.Spawn(new Transform3D()));
    }
    Check(NavigationGeometry3D.InScope(world.Tree, inRegion.Id, region.Id, NavigationScope3D.Children) && !NavigationGeometry3D.InScope(world.Tree, onCart.Id, region.Id, NavigationScope3D.Children),
          "a floor a hundred links under a region is baked with it");
    Check(NavigationGeometry3D.Moves(world, onCart.Id) && !NavigationGeometry3D.Moves(world, inRegion.Id), "and what is so deep on a cart moves with it");
}

Entity Walker(GameWorld world, Vector3 at, NavigationAgent3D agent) =>
    world.Spawn(Transform3D.At(at.X, at.Y + 0.9f, at.Z), new CharacterBody3D(), Collider3D.Capsule(0.4f, 1.8f), agent);

// Walks the agent towards where it should head, falling, for so long or until it has finished: how long it took.
float Walk(GameWorld world, Entity walker, float seconds, Action<Vector3>? each = null)
{
    var character = walker.Get<CharacterBody3D>();
    var time = 0f;
    for (; time < seconds && !walker.IsNavigationFinished(); time += FixedStep)
    {
        var toward = walker.NextPathPosition() - walker.Get<Transform3D>().Value.Position;
        toward.Y = 0;
        var flat = toward.Length() > 1e-4f ? toward * (WalkSpeed / toward.Length()) : Vector3.Zero;
        character.Value.Velocity = new Vector3(flat.X, character.Value.Velocity.Y - Gravity * FixedStep, flat.Z);
        character.MoveAndSlide();
        world.Step();
        each?.Invoke(walker.Get<Transform3D>().Value.Position);
    }
    return time;
}

// Each agent with avoidance moves by the velocity that comes back.
void MovesBySafeVelocity(Entity agent, Action? heard = null) =>
    agent.Connect((Entity self, in NavigationAgent3D.VelocityComputed computed) =>
    {
        heard?.Invoke();
        var body = self.Get<CharacterBody3D>();
        body.Value.Velocity = computed.SafeVelocity;
        body.MoveAndSlide();
    });

void WantTowardNext(Entity agent, float speed)
{
    var toward = agent.NextPathPosition() - agent.Get<Transform3D>().Value.Position;
    toward.Y = 0;
    agent.SetVelocity(toward.Length() > 1e-4f ? toward * (speed / toward.Length()) : Vector3.Zero);
}

{
    using var application = Make();
    var world = Fresh(application);
    var navigation = world.Module<NavigationWorld3D>();
    var region = Level(world);
    // Nothing outside the region is baked.
    world.Spawn(Transform3D.At(0, 5, 0), Collider3D.Box(new Vector3(30, 0.5f, 30)));
    region.BakeNavigationMesh();
    var mesh = region.Get<NavigationRegion3D>().Mesh!;
    Check(mesh.Polygons.Length > 0 && mesh.Vertices.All(vertex => vertex.Y < 1), "a region is baked from the colliders and the source hanging from it");
    var way = navigation.FindPath(new Vector3(0, 0, -7), new Vector3(0, 0, 7));
    Check(way.Length >= 3 && Vector3.Distance(way[0], new Vector3(0, 0, -7)) < 0.3f && Vector3.Distance(way[^1], new Vector3(0, 0, 7)) < 0.3f,
          "a way goes from one end to the other");
    Check(LegsClear(way, 1.1f), "round the pillar");
    var near = navigation.ClosestPoint(new Vector3(20, 3, 0));
    Check(near.X > 8 && near.X < 9.6f, $"off the floor, the nearest point of it: {near}");
    region.Get<Transform3D>().Value.Position = new Vector3(100, 0, 0);
    Check(MathF.Abs(navigation.ClosestPoint(new Vector3(100, 1, -7)).X - 100) < 0.01f, "moved, a region carries its floor with it");
}

{
    // The same floor and pillar with no collider, only drawn; a hidden mesh over them and one on a body that moves count for nothing.
    using var application = Make();
    Resources3D.MakeKeepable(application.Resources);
    var world = Fresh(application);
    MeshInstance3D Drawn(Vector3 size) => MeshInstance3D.Of(application.Resources.Add(new AssetId(Uuid.Random()).ToString(), Mesh3D.Box(size)));
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Drawn(new Vector3(20, 1, 20))));
    Under(region, world.Spawn(Transform3D.At(0, 1.5f, 0), Drawn(new Vector3(2, 3, 2))));
    Under(region, world.Spawn(Transform3D.At(0, 1, 0), Drawn(new Vector3(30, 0.5f, 30)) with { Visible = false }));
    Under(region, world.Spawn(Transform3D.At(5, 0.5f, 5), Drawn(new Vector3(2, 1, 2)), new RigidBody3D { Kind = BodyKind3D.Dynamic }));
    region.BakeNavigationMesh();
    var way = world.Module<NavigationWorld3D>().FindPath(new Vector3(0, 0, -7), new Vector3(0, 0, 7));
    Check(way.Length >= 3 && LegsClear(way, 1.1f) && Vector3.Distance(way[^1], new Vector3(0, 0, 7)) < 0.3f, "a region is baked from the meshes that are drawn too");
    Check(Vector3.Distance(world.Module<NavigationWorld3D>().ClosestPoint(new Vector3(5, 0, 5)), new Vector3(5, 0, 5)) < 0.3f, "but not from one that moves");
    region.Get<NavigationRegion3D>().Value.Source = NavigationSource3D.Colliders;
    region.BakeNavigationMesh();
    Check(region.Get<NavigationRegion3D>().Mesh is not { Polygons.Length: > 0 }, "nor from any where only colliders are asked for");
}

{
    using var application = Make();
    var world = Fresh(application);
    Level(world).BakeNavigationMesh();
    var walker = Walker(world, new Vector3(0, 0, -7), NavigationAgent3D.To(new Vector3(0.5f, 0, 7)));
    int reached = 0, finished = 0;
    walker.Connect((Entity _, in NavigationAgent3D.TargetReached _) => reached++);
    walker.Connect((Entity _, in NavigationAgent3D.NavigationFinished _) => finished++);
    world.Step();
    var throughPillar = false;
    var seconds = Walk(world, walker, 10, position => throughPillar |= MathF.Max(MathF.Abs(position.X), MathF.Abs(position.Z)) <= 1.2f);
    Check(!throughPillar && seconds < 7 && walker.IsTargetReached() && walker.DistanceToTarget() < 1.1f,
          $"an agent walks round the pillar to its target: {seconds} s, {walker.DistanceToTarget()} m short");
    walker.NextPathPosition();
    world.Step();
    Check(reached == 1 && finished == 1, $"says it got there once, and finishes once: {reached}, {finished}");
    walker.Get<NavigationAgent3D>().Value.TargetPosition = new Vector3(-6, 0, 6);
    walker.NextPathPosition();
    Check(!walker.IsNavigationFinished(), "a new target sets it off again");
}

{
    using var application = Make();
    var world = Fresh(application);
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(10, 0.5f, 4))));
    region.BakeNavigationMesh();
    var safe = 0;
    Entity Facing(float x, float z) =>
        Walker(world, new Vector3(x, 0, z), new NavigationAgent3D { TargetPosition = new Vector3(-x, 0, z), AvoidanceEnabled = true, Radius = 0.5f, MaxSpeed = 3, TimeHorizon = 2 });
    Entity[] agents = [Facing(-5, 0.05f), Facing(5, -0.05f)];
    foreach (var agent in agents) MovesBySafeVelocity(agent, () => safe++);
    world.Step();
    var nearest = float.PositiveInfinity;
    for (var step = 0; step < 360; step++)
    {
        foreach (var agent in agents)
            if (!(agent.IsNavigationFinished() && agent.IsTargetReached())) WantTowardNext(agent, 2.5f);
        world.Step();
        var first = agents[0].Get<Transform3D>().Value.Position;
        var second = agents[1].Get<Transform3D>().Value.Position;
        nearest = MathF.Min(nearest, new Vector2(first.X - second.X, first.Z - second.Z).Length());
    }
    Check(safe > 100, $"agents with avoidance are given velocities: {safe}");
    Check(nearest > 0.75f && agents[0].Get<Transform3D>().Value.Position.X > 3 && agents[1].Get<Transform3D>().Value.Position.X < -3,
          $"two walking at each other never run into each other, and both get past: {nearest}");
}

{
    string text;
    string uid;
    {
        using var application = Make();
        var world = Fresh(application);
        var region = Level(world);
        region.Name = "Region";
        // As an editor does, with files that write the project.
        using var editing = new GameFiles(folder, Path.Combine(folder, "user"), projectWritable: true);
        world.Module<NavigationWorld3D>().Files = editing;
        region.BakeNavigationMeshInto("res://level.navmesh");
        var handle = region.Get<NavigationRegion3D>().Value.NavigationMesh;
        uid = application.Resources.IdOf(handle).ToString();
        Check(File.Exists(Path.Combine(folder, "level.navmesh")) && File.ReadAllText(Path.Combine(folder, "level.navmesh.uid")).Trim() == uid,
              "a navigation mesh is baked into a file with an id beside it, which its handle has");
        var guard = world.Spawn(Transform3D.At(5, 0, 5), new NavigationObstacle3D { Radius = 0.75f, AffectPaths = true });
        guard.Name = "Guard";
        var ladder = world.Spawn(Transform3D.At(-8, 0, -8), NavigationLink3D.Between(Vector3.Zero, new Vector3(0, 0, 1), bidirectional: false) with { TravelCost = 5 });
        ladder.Name = "Ladder";
        var walker = Walker(world, new Vector3(0, 0, -7), new NavigationAgent3D { TargetPosition = new Vector3(1, 0, 7), AvoidanceEnabled = true, MaxSpeed = 3 });
        walker.Name = "Walker";
        text = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
        Check(text.Contains(uid) && text.Contains("\"navigation_mesh\""), "a scene keeps a region's mesh by its UUID");
    }
    using var other = Make();
    var copy = Fresh(other);
    Scene.Load(copy, Encoding.UTF8.GetBytes(text), new SceneLoadOptions { Resources = other.Resources });
    var way = copy.Module<NavigationWorld3D>().FindPath(new Vector3(0, 0, -7), new Vector3(0, 0, 7));
    Check(way.Length >= 3 && LegsClear(way, 1.1f), "and another application reads it back from the file, a way round the pillar on it");
    // Baked again without the pillar, by an editor: the game that has it goes straight.
    other.Files.Lay("res://level.navmesh", Bake(Boxes((new Vector3(-10, -0.5f, -10), new Vector3(10, 0, 10), 0)), new NavigationBakeSettings()).Write());
    other.Resources.Reload(["res://level.navmesh"]);
    other.Resources.FinishAll();
    Check(copy.Module<NavigationWorld3D>().FindPath(new Vector3(0, 0, -7), new Vector3(0, 0, 7)).Length == 2, "a mesh that is baked again is the one ways are found on");
    other.Files.Lay("res://level.navmesh", null);
    var agent = copy.FindByName("Walker").Get<NavigationAgent3D>().Value;
    var link = copy.FindByName("Ladder").Get<NavigationLink3D>().Value;
    var obstacle = copy.FindByName("Guard").Get<NavigationObstacle3D>().Value;
    Check(agent.TargetPosition == new Vector3(1, 0, 7) && agent.AvoidanceEnabled && agent.MaxSpeed == 3 && agent.Radius == NavigationAgent3D.DefaultRadius,
          "an agent is read back as it was saved");
    Check(!link.Bidirectional && link.TravelCost == 5 && link.EndPosition == new Vector3(0, 0, 1) && obstacle.AffectPaths && obstacle.Radius == 0.75f,
          "and a link and an obstacle");
}

{
    using var application = Make();
    var world = Fresh(application);
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(8, 0.5f, 3)));
    var settings = new NavigationRegion3D { Scope = NavigationScope3D.Scene, BakeBoundsSize = new Vector3(8, 4, 8) };
    var left = world.Spawn(new Transform3D(), settings with { BakeBoundsCenter = new Vector3(-4, 0, 0) });
    var right = world.Spawn(new Transform3D(), settings with { BakeBoundsCenter = new Vector3(4, 0, 0) });
    left.BakeNavigationMesh();
    right.BakeNavigationMesh();
    foreach (var (region, side) in ((Entity, float)[])[(left, 1), (right, -1)])
    {
        var vertices = region.Get<NavigationRegion3D>().Mesh!.Vertices;
        Check(MathF.Abs(vertices.Min(vertex => MathF.Abs(vertex.X))) < Near && vertices.All(vertex => vertex.X * side <= Near),
              "two regions cut along one line each reach it");
    }
    var navigation = world.Module<NavigationWorld3D>();
    var way = navigation.FindPath(new Vector3(-6, 0, 1), new Vector3(6, 0, -1));
    Check(way.Length >= 2 && Vector3.Distance(way[^1], new Vector3(6, 0, -1)) < 0.3f, "and a way crosses from one into the other");
    var doors = 0;
    foreach (var joined in navigation.Map!.Links) doors += joined.Kind == NavigationLinkKind.Doorway ? 1 : 0;
    Check(doors >= 2, $"the map knows where they meet: {doors}");
}

{
    using var application = Make();
    var world = Fresh(application);
    var navigation = world.Module<NavigationWorld3D>();
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(-4.5f, -0.5f, 0), Collider3D.Box(new Vector3(3.5f, 0.5f, 3))));
    Under(region, world.Spawn(Transform3D.At(4.5f, -0.5f, 0), Collider3D.Box(new Vector3(3.5f, 0.5f, 3))));
    region.BakeNavigationMesh();
    Check(navigation.FindPath(new Vector3(-6, 0, 0), new Vector3(6, 0, 0))[^1].X < 0, "no way over a trench the mesh does not cross");
    world.Spawn(new Transform3D(), NavigationLink3D.Between(new Vector3(-1.6f, 0, 0), new Vector3(1.6f, 0, 0)));
    Check(Vector3.Distance(navigation.FindPath(new Vector3(-6, 0, 0), new Vector3(6, 0, 0))[^1], new Vector3(6, 0, 0)) < 0.3f, "a link takes a way over it");
    var walker = Walker(world, new Vector3(-6, 0, 0.5f), NavigationAgent3D.To(new Vector3(6, 0, -0.5f)));
    var links = 0;
    // At the link's start: over it at once, as a jump would take it.
    walker.Connect((Entity self, in NavigationAgent3D.LinkReached reached) =>
    {
        links++;
        self.Get<Transform3D>().Value.Position = reached.End + new Vector3(0, 0.9f, 0);
    });
    world.Step();
    Walk(world, walker, 10);
    Check(links == 1 && walker.IsTargetReached(), $"an agent hears the link's start once and gets there: {links}, {walker.Get<Transform3D>().Value.Position}");
}

{
    using var application = Make();
    var world = Fresh(application);
    var navigation = world.Module<NavigationWorld3D>();
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D { AgentRadius = 0.4f });
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(7, 0.5f, 6))));
    // A wall across, with a doorway at each side of the middle.
    foreach (var (x, half) in ((float, float)[])[(-5.5f, 1.5f), (0, 2), (5.5f, 1.5f)])
        Under(region, world.Spawn(Transform3D.At(x, 1, 0), Collider3D.Box(new Vector3(half, 1, 0.25f))));
    region.BakeNavigationMesh();
    var walker = Walker(world, new Vector3(0, 0, -4), NavigationAgent3D.To(new Vector3(0, 0, 4)));
    var changed = 0;
    walker.Connect((Entity _, in NavigationAgent3D.PathChanged _) => changed++);
    world.Step();
    walker.NextPathPosition();
    float Doorway()
    {
        var through = 0f;
        foreach (var point in navigation.PathOf(walker.Id))
            if (MathF.Abs(point.Z) < 1) through = point.X;
        return through;
    }
    var side = Doorway();
    Check(MathF.Abs(side) > 1.5f, $"an agent's way goes through one of two doorways: {side}");
    world.Spawn(Transform3D.At(side > 0 ? 3 : -3, 0, 0), new NavigationObstacle3D { Radius = 1, AffectPaths = true });
    world.Step();
    walker.NextPathPosition();
    world.Step();
    var other = Doorway();
    Check(changed == 2 && other * side < 0, $"an obstacle standing in it has it find the other: {changed}, {other}");
    var debug = world.ModuleOrAdd<Fluxion.Plugins.DebugDraw.DebugDrawing>();
    debug.Views.Navigation = true;
    world.Step();
    var edges = debug.Frame.Count(Fluxion.DebugDraw.Space.World).Lines;
    var mesh = navigation.MeshOf(region.Get<NavigationRegion3D>().Value)!;
    var corners = mesh.Polygons.Sum(polygon => (int)polygon.Count);
    Check(edges == corners, $"and the navigation view draws each of its polygons' edges: {edges} of {corners}");
}

{
    // What a project says of its navigation is what each world's starts with, and how often an agent looks for a shorter way as
    // an obstacle beside its way moves.
    using (var application = Make())
        Check(Fresh(application).Module<NavigationWorld3D>() is { RefindSeconds: 0.5f, ObstacleMoveDistance: 0.25f, RoundSides: 12 } usual && usual.Settings == new NavigationMapSettings(),
              "a project that says nothing has what there always was");
    var says = Path.Combine(folder, "says");
    Directory.CreateDirectory(says);
    File.WriteAllText(Path.Combine(says, "project.fluxion"), """
        { "fluxion_project": 2, "navigation": { "edge_margin": 0.5, "jump_search": 2, "refind_seconds": 0.1, "obstacle_move_distance": 1, "round_sides": 20 } }
        """);
    using var other = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = says, UserRoot = Path.Combine(says, "user"),
        Plugins = ["Physics3D", "Navigation"], FixedFrameSeconds = FixedStep,
    });
    var world = Fresh(other);
    var navigation = world.Module<NavigationWorld3D>();
    Check(navigation is { RefindSeconds: 0.1f, ObstacleMoveDistance: 1, RoundSides: 20 } && navigation.Settings is { EdgeMargin: 0.5f, EdgeHeightMargin: 0.5f, JumpSearch: 2 },
          "one that says them has its own");
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(8, 0.5f, 8))));
    region.BakeNavigationMesh();
    var walker = Walker(world, new Vector3(0, 0, -6), NavigationAgent3D.To(new Vector3(0, 0, 6)));
    var cart = world.Spawn(Transform3D.At(6, 0, -6), new NavigationObstacle3D { Radius = 0.5f, AffectPaths = true });
    var found = 0;
    walker.Connect((Entity _, in NavigationAgent3D.PathChanged _) => found++);
    int FoundInASecond(float cartSpeed)
    {
        cart.Get<Transform3D>().Value.Position.Z = -6;
        world.Step();
        walker.NextPathPosition();
        found = 0;
        for (var step = 0; step < 60; step++)
        {
            cart.Get<Transform3D>().Value.Position.Z += cartSpeed * FixedStep;
            world.Step();
            walker.NextPathPosition();
        }
        return found;
    }
    navigation.ObstacleMoveDistance = 100;
    // It is told of the cart as it comes into the world, too.
    FoundInASecond(cartSpeed: 5);
    var never = FoundInASecond(cartSpeed: 5);
    navigation.ObstacleMoveDistance = 0.01f;
    var often = FoundInASecond(cartSpeed: 5);
    navigation.RefindSeconds = 0.5f;
    var seldom = FoundInASecond(cartSpeed: 5);
    Check(often is >= 7 and <= 10 && seldom is 1 or 2 && never == 0, $"found again a tenth of a second apart, half a second apart, and not for so small a move: {often}, {seldom}, {never}");
}

{
    // The floor beyond a door goes and comes back under agents on their way over it.
    using var application = Make();
    var world = Fresh(application);
    var navigation = world.Module<NavigationWorld3D>();
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(8, 0.5f, 3)));
    var settings = new NavigationRegion3D { Scope = NavigationScope3D.Scene, BakeBoundsSize = new Vector3(8, 4, 8) };
    var near = world.Spawn(new Transform3D(), settings with { BakeBoundsCenter = new Vector3(-4, 0, 0) });
    var beyond = world.Spawn(new Transform3D(), settings with { BakeBoundsCenter = new Vector3(4, 0, 0) });
    near.BakeNavigationMesh();
    beyond.BakeNavigationMesh();
    var walker = Walker(world, new Vector3(-6, 0, 0), NavigationAgent3D.To(new Vector3(6, 0, 0)));
    var staying = Walker(world, new Vector3(-6, 0, 2), NavigationAgent3D.To(new Vector3(-2, 0, 2)));
    int changed = 0, unmoved = 0;
    walker.Connect((Entity _, in NavigationAgent3D.PathChanged _) => changed++);
    staying.Connect((Entity _, in NavigationAgent3D.PathChanged _) => unmoved++);
    void Ask()
    {
        world.Step();
        walker.NextPathPosition();
        staying.NextPathPosition();
        world.Step();
    }
    float Ends() => navigation.PathOf(walker.Id)[^1].X;
    Ask();
    Check(changed == 1 && unmoved == 1 && MathF.Abs(Ends() - 6) < 0.3f, "both have a way, one of them through the door");

    ref var floor = ref beyond.Get<NavigationRegion3D>().Value;
    var held = floor.NavigationMesh;
    floor.NavigationMesh = default;
    Ask();
    Check(changed == 2 && unmoved == 1 && Ends() < 0.1f, $"the floor gone, the way over it is found again at once, and the other left as it is: {changed}, {unmoved}, {Ends()}");
    Walk(world, walker, 10);
    Check(walker.IsNavigationFinished() && !walker.IsTargetReached(), "it ends short, at the door");
    var elsewhere = world.Spawn(Transform3D.At(0, 0, 50), settings with { NavigationMesh = held });
    world.Step();
    Check(!walker.IsNavigationFinished(), "any change may let it on");
    Ask();
    Check(changed == 3 && unmoved == 1 && walker.IsNavigationFinished(), $"one that does not leaves it there: {changed}");
    beyond.Get<NavigationRegion3D>().Value.NavigationMesh = held;
    world.Step();
    Walk(world, walker, 10);
    Check(walker.IsTargetReached() && unmoved == 1, $"the floor back, it goes on to its target: {walker.Get<Transform3D>().Value.Position}");

    // Many at once are done a few a frame.
    navigation.MostRefindsPerFrame = 2;
    var crowd = Enumerable.Range(0, 5).Select(index => Walker(world, new Vector3(-6, 0, index - 2), NavigationAgent3D.To(new Vector3(6, 0, 0)))).ToArray();
    foreach (var agent in crowd) agent.NextPathPosition();
    beyond.Get<NavigationRegion3D>().Value.NavigationMesh = default;
    foreach (var done in (int[])[2, 4, 5])
    {
        world.Step();
        foreach (var agent in crowd) agent.NextPathPosition();
        var stopped = crowd.Count(agent => navigation.PathOf(agent.Id)[^1].X < 0.1f);
        Check(stopped == done, $"{done} of five have found their way again: {stopped}");
    }
}

{
    using var application = Make();
    var world = Fresh(application);
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    Under(region, world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(10, 0.5f, 6))));
    region.BakeNavigationMesh();
    var agent = Walker(world, new Vector3(-7, 0, 0),
                       new NavigationAgent3D { TargetPosition = new Vector3(7, 0, 0), AvoidanceEnabled = true, Radius = 0.4f, MaxSpeed = 3, TimeHorizon = 2 });
    MovesBySafeVelocity(agent);
    var cart = world.Spawn(Transform3D.At(0, 0, -4.5f), new NavigationObstacle3D { Radius = 0.8f });
    world.Step();
    var nearest = float.PositiveInfinity;
    for (var step = 0; step < 420; step++)
    {
        if (!agent.IsTargetReached()) WantTowardNext(agent, 2.5f);
        // The cart rolls across at its own pace.
        cart.Get<Transform3D>().Value.Position.Z += 1.4f * FixedStep;
        world.Step();
        var at = agent.Get<Transform3D>().Value.Position;
        var rolling = cart.Get<Transform3D>().Value.Position;
        nearest = MathF.Min(nearest, new Vector2(at.X - rolling.X, at.Z - rolling.Z).Length());
    }
    Check(cart.Get<NavigationObstacle3D>().Value.Velocity.Z > 1.3f, "an obstacle's velocity is where it went");
    Check(nearest > 1.1f && agent.IsTargetReached(), $"an agent with avoidance goes round an obstacle that crosses its way: {nearest}");
}

// ---- The scripting API --------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var region = Level(world);
    region.Name = "Region";
    var api = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Navigation");
    string[] functions = ["NavigationWorld3D.ClosestPoint", "NavigationWorld3D.FindPathPoints", "NavigationWorld3D.FoundPathPoint", "Navigation3D.NextPathPosition",
                          "Navigation3D.SetVelocity", "Navigation3D.IsNavigationFinished", "Navigation3D.IsTargetReached", "Navigation3D.BakeNavigationMesh"];
    Check(functions.All(name => api.Functions.Any(function => function.Name == name)), "navigation's operations are in the scripting API");
    string[] components = ["NavigationRegion3D", "NavigationAgent3D", "NavigationLink3D", "NavigationObstacle3D"];
    Check(components.All(name => api.Components.Any(component => component.Name == name)), "and its components");
    string[] events = ["NavigationAgent3D.PathChanged", "NavigationAgent3D.TargetReached", "NavigationAgent3D.NavigationFinished", "NavigationAgent3D.VelocityComputed",
                       "NavigationAgent3D.LinkReached"];
    Check(events.All(name => api.Events.Any(heard => heard.Name == name)), "and its messages, as events a graph hears");
    var steepest = SceneComponents.Find("NavigationRegion3D")!.Fields.Single(field => field.Member == nameof(NavigationRegion3D.MaxFloorAngle)).Hints;
    Check(steepest.Get<UnitAttribute>()?.Unit == "\u00b0" && steepest.Get<RangeAttribute>() is { Minimum: 0, Maximum: > 1.57 and < 1.58 }, "a region's steepest floor is an angle, up to upright");
    var walker = Walker(world, new Vector3(0, 0, -7), NavigationAgent3D.To(new Vector3(0, 0, 7)));
    var script = world.AddSystem(new WalkerScript(walker, region));
    var probe = world.AddSystem(new ClosestProbe(api.Functions.Single(function => function.Name == "NavigationWorld3D.ClosestPoint"), new Vector3(20, 3, 0)));
    for (var step = 0; step < 420; step++) world.Step();
    Check(script.Corners >= 3 && script.Moves > 60 && walker.IsTargetReached(),
          $"a script bakes the region, walks its agent by the velocity that comes back, and asks for a way: {script.Corners}, {script.Moves}");
    Check(probe.Point.X > 8 && probe.Point.X < 9.6f, $"and a graph's call finds the nearest point of the floor: {probe.Point}");
}

// ---- No memory taken by a step --------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    Level(world).BakeNavigationMesh();
    var agents = new Entity[8];
    for (var index = 0; index < agents.Length; index++)
    {
        var x = index * 2 - 7f;
        agents[index] = Walker(world, new Vector3(x, 0, -9 + index % 2), new NavigationAgent3D
        {
            TargetPosition = new Vector3(-x, 0, 9), AvoidanceEnabled = true, Radius = 0.4f, MaxSpeed = 3,
        });
        MovesBySafeVelocity(agents[index]);
    }
    world.Spawn(Transform3D.At(4, 0, 4), new NavigationObstacle3D { Radius = 0.5f });
    world.Step();
    void Steps(int count)
    {
        for (var step = 0; step < count; step++)
        {
            foreach (var agent in agents) WantTowardNext(agent, 2.5f);
            world.Step();
        }
    }
    Steps(120);
    var before = GC.GetAllocatedBytesForCurrentThread();
    Steps(60);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(allocated == 0, $"a second of eight agents walking with avoidance takes no memory: {allocated} bytes");
    Check(agents.All(agent => !agent.IsNavigationFinished()), "while they are still on their way");
}

Console.WriteLine($"Fluxion.Navigation: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

/// <summary>Box pillars, two across and three high, where their entities are: what a renderer's meshes would add.</summary>
internal sealed class Pillars : INavigationGeometrySource
{
    public readonly List<EntityId> Placed = [];
    private Vector3[] _vertices = [];
    private uint[] _indices = [];

    public void Gather(GameWorld world, EntityId region, NavigationScope3D scope, Matrix4x4 toRegion, NavigationBakeInput input)
    {
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var pillar in Placed)
        {
            if (!NavigationGeometry3D.InScope(world.Tree, pillar, region, scope) || !transforms.TryWorldTransform(pillar, out var placed)) continue;
            NavigationGeometry3D.AddGeometry(Geometry.Box(new Vector3(1, 1.5f, 1)), placed.Matrix * toRegion, input, ref _vertices, ref _indices);
        }
    }
}

/// <summary>What a game's script does: bakes the region on its first step, then walks its agent at the fixed rate by
/// the velocity that comes back, asking for a way now and then.</summary>
[RunIn(Phase.Fixed)]
internal sealed class WalkerScript(Entity walker, Entity region) : GameSystem
{
    private const float Speed = 4;
    private bool _ready;
    public int Corners, Moves;

    protected override void Update()
    {
        if (!_ready)
        {
            _ready = true;
            region.BakeNavigationMesh();
            walker.Connect((Entity self, in NavigationAgent3D.VelocityComputed computed) =>
            {
                Moves++;
                var body = self.Get<CharacterBody3D>();
                body.Value.Velocity = new Vector3(computed.SafeVelocity.X, body.Value.Velocity.Y - 9.8f * Time.Delta, computed.SafeVelocity.Z);
                body.MoveAndSlide();
            });
        }
        if (walker.IsNavigationFinished()) return;
        var toward = walker.NextPathPosition() - walker.Get<Transform3D>().Value.Position;
        toward.Y = 0;
        if (toward.Length() > 1e-3f) walker.SetVelocity(Vector3.Normalize(toward) * Speed);
        Corners = World.Module<NavigationWorld3D>().FindPathPoints(new Vector3(0, 0, -7), new Vector3(0, 0, 7));
    }
}

/// <summary>A graph's call of <c>NavigationWorld3D.ClosestPoint</c>.</summary>
internal sealed unsafe class ClosestProbe(ApiFunction closestPoint, Vector3 from) : GameSystem
{
    public Vector3 Point;

    protected override void Update()
    {
        var asked = from;
        Vector3 found;
        void** args = stackalloc void*[] { &asked };
        closestPoint.Invoke(new ApiArgs(args), new ApiResult(&found));
        Point = found;
    }
}
