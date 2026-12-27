// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>What a ray met: how far along it, where, and the way out of the surface there.</summary>
public readonly record struct Picked3D(Entity Entity, float Distance, Vector3 Point, Vector3 Normal)
{
    /// <summary>What the surface of the mesh it met is called, for a <see cref="SurfaceMaterials3D"/> to give it a material; none for what has no mesh.</summary>
    public SurfaceName Surface { get; init; }
}

/// <summary>The box of a mesh, from its lowest corner to its highest as the mesh has them, and where the mesh stands in the
/// world.</summary>
public readonly record struct Box3D(Vector3 Low, Vector3 High, Transform3D Placed)
{
    /// <summary>A corner in the world: of <paramref name="which"/>'s three lowest bits, each set for the high side of an
    /// axis.</summary>
    public Vector3 Corner(int which) => Placed.Apply(new Vector3((which & 1) != 0 ? High.X : Low.X, (which & 2) != 0 ? High.Y : Low.Y, (which & 4) != 0 ? High.Z : Low.Z));

    /// <summary>The upright box of the world round it.</summary>
    public (Vector3 Low, Vector3 High) Upright
    {
        get
        {
            // From its middle each of its three sides reaches as far along an axis of the world as it leans that way.
            var (middle, half) = (Placed.Apply((Low + High) / 2), (High - Low) / 2 * Placed.Scale);
            var reach = Vector3.Abs(Placed.Turn(new(half.X, 0, 0))) + Vector3.Abs(Placed.Turn(new(0, half.Y, 0))) + Vector3.Abs(Placed.Turn(new(0, 0, half.Z)));
            return (middle - reach, middle + reach);
        }
    }
}

/// <summary>Says which meshes, sprites and labels of a 3D world are under a pointer or on a ray and where things are in it, for a tool or a game that lets its
/// player point. It asks the world, not the picture, so nothing need be drawn. A mesh's triangles are sorted the first time
/// a ray comes near it and kept as long as the mesh is.
/// <code>
/// picker.PickAt(world, camera, pointer, width, height, met);
/// Select(met.Count > 0 ? met[0].Entity : Entity.None);
/// </code></summary>
public sealed class Picker3D(ResourceManager resources)
{
    /// <summary>A triangle this near to edge-on to a ray is not met by it.</summary>
    private const float Edgewise = 1e-12f;
    private const int Corners = 3;

    /// <summary>What is worked out once of a mesh.</summary>
    private sealed class Known
    {
        public Vector3 Low, High;
        public TriangleTree3D? Tree;
    }

    private readonly ConditionalWeakTable<Mesh3D, Known> _known = [];
    private readonly LaidText _laid = new();

    /// <summary>What is drawn at <paramref name="pointer"/>, in pixels from the top left, of the picture of this size that
    /// <paramref name="camera"/> makes of <paramref name="world"/>, into <paramref name="met"/>, the nearest first: its meshes, as
    /// the ray through it meets them, and its sprites and labels, each as a whole. A sprite of what a view draws is left
    /// out.</summary>
    public void PickAt(GameWorld world, ViewCamera3D camera, Vector2 pointer, uint width, uint height, List<Picked3D> met)
    {
        ArgumentNullException.ThrowIfNull(camera);
        met.Clear();
        if (camera.RayThrough(pointer, width, height) is var (from, along)) PickAt(world, CameraView3D.From(camera.Lens, camera.Placed, width, height, 0), from, along, met, camera.Lens.CullMask);
    }

    /// <summary>The same for a ray through the picture of <paramref name="seen"/>.</summary>
    internal void PickAt(GameWorld world, in CameraView3D seen, Vector3 from, Vector3 along, List<Picked3D> met, uint layers)
    {
        PickAt(world, from, along, met, layers);
        PickFlat<Sprite3D>(world, seen, from, along, met, layers);
        PickFlat<Text3D>(world, seen, from, along, met, layers);
        met.Sort(static (one, other) => one.Distance.CompareTo(other.Distance));
    }

    private void PickFlat<T>(GameWorld world, in CameraView3D camera, Vector3 from, Vector3 along, List<Picked3D> met, uint layers) where T : unmanaged
    {
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, T>())
        {
            var places = chunk.Column<Transform3D>(0);
            for (var row = 0; row < places.Length; row++)
            {
                var entity = world.EntityOf(chunk.Entities[row]);
                if (FlatOf(entity) is not { } flat || (flat.Layers & layers) == 0) continue;
                if (!transforms.TryResolve(entity.Id, places[row], world.Time.Alpha, out var placed)) continue;
                if (!flat.DoubleSided && flat.Billboard == Billboard3D.Disabled && !BillboardRenderer3D.FrontSeen(camera, placed)) continue;
                if (BillboardRenderer3D.CornersOf(camera, placed, flat.Billboard, flat.Box) is not { } corners) continue;
                var normal = Vector3.Normalize(Vector3.Cross(corners.Across, corners.Rise));
                var facing = Vector3.Dot(normal, along);
                var distance = Vector3.Dot(normal, corners.Corner - from) / facing;
                // One seen edge-on has no distance that counts.
                if (!(distance > 0) || !float.IsFinite(distance)) continue;
                var point = from + along * distance;
                var across = Vector3.Dot(point - corners.Corner, corners.Across) / corners.Across.LengthSquared();
                var up = Vector3.Dot(point - corners.Corner, corners.Rise) / corners.Rise.LengthSquared();
                if (across is >= 0 and <= 1 && up is >= 0 and <= 1) met.Add(new Picked3D(entity, distance, point, facing < 0 ? normal : -normal));
            }
        }
    }

    /// <summary>A sprite or a label: its box about its pivot (<see cref="BillboardRenderer3D.BoxOf"/>) and how it is
    /// shown.</summary>
    private readonly record struct Flat(Vector4 Box, Billboard3D Billboard, bool DoubleSided, uint Layers);

    private Flat? FlatOf(Entity entity)
    {
        if (entity.TryGet<Sprite3D>(out var sprite))
        {
            ref readonly var given = ref sprite.Value;
            if (given.Picture.IsNone || entity.Has<ViewTexture>() || resources.Get(given.Picture) is not { } picture) return null;
            var (width, height) = BillboardRenderer3D.SizeOf(given, picture.Width, picture.Height);
            if (!(width > 0 && height > 0)) return null;
            return new Flat(BillboardRenderer3D.BoxOf(width, height, given.PivotX, given.PivotY), given.Billboard, given.DoubleSided, given.RenderLayers);
        }
        if (!entity.TryGet<Text3D>(out var words) || words.Value.Color.A <= 0 || !entity.World.TryGetModule<Texts2D>(out var texts)) return null;
        ref readonly var label = ref words.Value;
        if (texts.Of(entity.Id) is not { IsEmpty: false } text) return null;
        if (!entity.World.TryGetModule<Scene2D>(out var scene) || scene.Library?.Fonts.FaceOf(label.Font) is not { } face) return null;
        _laid.Make(face, BillboardRenderer3D.TextOf(label), text);
        if (!(_laid.Width > 0 && _laid.Height > 0)) return null;
        return new Flat(BillboardRenderer3D.BoxOf(_laid.Width * label.PixelSize, _laid.Height * label.PixelSize, label.PivotX, label.PivotY),
                        label.Billboard, label.DoubleSided, label.RenderLayers);
    }

    /// <summary>What the ray from <paramref name="from"/> along <paramref name="along"/> meets of <paramref name="world"/>'s
    /// meshes, the nearest first, into <paramref name="met"/>, each once where it is met first. Hidden meshes and the backs of
    /// surfaces that are not drawn from behind are left out. A mesh that bends with a skeleton is met where it was made, not as
    /// it is posed.</summary>
    /// <param name="layers">The render layers that count, as a camera's <see cref="Camera3D.CullMask"/>.</param>
    public void PickAt(GameWorld world, Vector3 from, Vector3 along, List<Picked3D> met, uint layers = uint.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(world);
        met.Clear();
        along = Vector3.Normalize(along);
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var meshes = chunk.Column<MeshInstance3D>(1);
            var materials = chunk.Optional<Material3D>();
            var dresses = chunk.Optional<SurfaceMaterials3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < meshes.Length; row++)
            {
                if (transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed)
                    && Meet(world.EntityOf(entities[row]), meshes[row], new Worn(materials.IsEmpty ? default : materials[row].Material, dresses.IsEmpty ? null : dresses[row]), placed, from, along, layers) is { } picked) met.Add(picked);
            }
        }
        met.Sort(static (one, other) => one.Distance.CompareTo(other.Distance));
    }

    /// <summary>Has the triangles of the meshes that <see cref="PickAt(GameWorld, Vector3, Vector3, List{Picked3D}, uint)"/> would look
    /// through for this ray sorted beside the game: the first look into a large mesh takes a while, and once this is done none has to
    /// be waited for.</summary>
    public Task Ready(GameWorld world, Vector3 from, Vector3 along)
    {
        ArgumentNullException.ThrowIfNull(world);
        along = Vector3.Normalize(along);
        var transforms = world.ModuleOrAdd<Transforms3D>();
        var near = new HashSet<Mesh3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var meshes = chunk.Column<MeshInstance3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < meshes.Length; row++)
                if (meshes[row].Visible && !meshes[row].Mesh.IsNone && resources.Get(meshes[row].Mesh) is { } mesh && !IsSorted(mesh)
                    && transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed) && ComesNear(mesh, placed, from, along)) near.Add(mesh);
        }
        return near.Count == 0 ? Task.CompletedTask : BackgroundWork.Run(() => { Parallel.ForEach(near, BackgroundWork.SharedAlike, mesh => Sorted(mesh)); });
    }

    private bool IsSorted(Mesh3D mesh) => _known.TryGetValue(mesh, out var known) && known.Tree is not null;

    private TriangleTree3D Sorted(Mesh3D mesh) => Of(mesh).Tree ??= new TriangleTree3D(Array.ConvertAll(mesh.Indices, index => mesh.Positions[index]));

    /// <summary>Where the ray meets the mesh of one entity alone, seen or hidden by others; null where it does not, or there is no mesh. For one who knows
    /// already which few things of a large world a ray can meet.</summary>
    public Picked3D? PickAt(Entity entity, Vector3 from, Vector3 along)
    {
        if (!entity.IsAlive || !entity.TryGet<Transform3D>(out var local) || !entity.TryGet<MeshInstance3D>(out var instance)) return null;
        if (!entity.World.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, entity.World.Time.Alpha, out var placed)) return null;
        return Meet(entity, instance.Value, new Worn(entity.TryGet<Material3D>(out var own) ? own.Value.Material : default, entity.TryGet<SurfaceMaterials3D>(out var dress) ? dress.Value : null), placed, from, Vector3.Normalize(along), uint.MaxValue);
    }

    /// <summary>What a mesh is drawn with in place of its own materials: one over all of it, and those of single surfaces over that.</summary>
    private readonly record struct Worn(Handle<Material> Over, SurfaceMaterials3D? Surfaces);

    private Picked3D? Meet(Entity entity, in MeshInstance3D instance, in Worn worn, in Transform3D placed, Vector3 from, Vector3 along, uint layers)
    {
        if (!instance.Visible || (instance.RenderLayers & layers) == 0 || instance.Mesh.IsNone || resources.Get(instance.Mesh) is not { } mesh || !ComesNear(mesh, placed, from, along)) return null;
        if (!Matrix4x4.Invert(placed.Matrix, out var inside)) return null;
        // The way is not made one long again: how far along it is stays the world's.
        if (Meet(mesh, worn, Vector3.Transform(from, inside), Vector3.TransformNormal(along, inside)) is not var (distance, normal, triangle)) return null;
        var surface = SurfaceOf(mesh, triangle);
        return new Picked3D(entity, distance, from + along * distance, Vector3.Normalize(Vector3.TransformNormal(normal, Matrix4x4.Transpose(inside))))
        {
            Surface = surface < 0 ? default : mesh.NameOf(surface),
        };
    }

    /// <summary>The first thing the ray meets, or none.</summary>
    public Picked3D? PickAt(GameWorld world, Vector3 from, Vector3 along, uint layers = uint.MaxValue)
    {
        var met = new List<Picked3D>();
        PickAt(world, from, along, met, layers);
        return met.Count > 0 ? met[0] : null;
    }

    private readonly List<Entity> _below = [];

    /// <summary>The upright box of the world round all that <paramref name="entity"/> and what hangs from it have to see; none where that is nothing.</summary>
    /// <param name="most">Of a great many no more than so many are looked at.</param>
    public (Vector3 Low, Vector3 High)? BoundsBelow(Entity entity, int most = int.MaxValue)
    {
        ThingsBelow.Gather(entity, most, _below);
        (Vector3 Low, Vector3 High)? all = null;
        foreach (var below in _below)
            if (BoundsOf(below) is { Upright: var (low, high) }) all = all is var (least, highest) ? (Vector3.Min(least, low), Vector3.Max(highest, high)) : (low, high);
        return all;
    }

    /// <summary>The box <paramref name="entity"/>'s own mesh, sprite or label fills; none for one with none of them. A hidden one
    /// has one all the same; one that turns to the camera has the box it has unturned.</summary>
    public Box3D? BoundsOf(Entity entity)
    {
        if (!entity.IsAlive || !entity.TryGet<Transform3D>(out var local)) return null;
        var world = entity.World;
        if (!world.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, world.Time.Alpha, out var placed)) return null;
        if (entity.TryGet<MeshInstance3D>(out var instance) && !instance.Value.Mesh.IsNone && resources.Get(instance.Value.Mesh) is { } mesh)
        {
            var known = Of(mesh);
            return new Box3D(known.Low, known.High, placed);
        }
        if (FlatOf(entity) is not { Box: var box }) return null;
        return new Box3D(new Vector3(box.X, box.Z, 0), new Vector3(box.Y, box.W, 0), placed);
    }

    private Known Of(Mesh3D mesh) => _known.GetValue(mesh, static mesh =>
    {
        var known = new Known();
        if (mesh.Positions.Length == 0) return known;
        (known.Low, known.High) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var position in mesh.Positions) (known.Low, known.High) = (Vector3.Min(known.Low, position), Vector3.Max(known.High, position));
        return known;
    });

    /// <summary>Whether the ray goes through the ball round the mesh.</summary>
    private static bool ComesNear(Mesh3D mesh, in Transform3D placed, Vector3 from, Vector3 along)
    {
        var ball = mesh.Bounds;
        var scale = Vector3.Abs(placed.Scale);
        var radius = ball.W * MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z));
        var to = placed.Apply(new Vector3(ball.X, ball.Y, ball.Z)) - from;
        var nearest = MathF.Max(Vector3.Dot(to, along), 0);
        return (to - along * nearest).LengthSquared() <= radius * radius;
    }

    /// <summary>Where the ray first meets the mesh, both as the mesh has them.</summary>
    private (float Distance, Vector3 Normal, int Triangle)? Meet(Mesh3D mesh, in Worn worn, Vector3 from, Vector3 along)
    {
        var tree = Sorted(mesh);
        var nodes = tree.Nodes;
        var inverse = Vector3.One / along;
        var (reach, normal, met) = (float.PositiveInfinity, Vector3.Zero, 0);
        Span<uint> waiting = stackalloc uint[TriangleTree3D.MostDepth];
        var count = 0;
        waiting[count++] = 0;
        while (count > 0)
        {
            ref readonly var node = ref nodes[(int)waiting[--count]];
            if (!Meets(node, from, inverse, reach)) continue;
            if (node.Count == 0 && mesh.Indices.Length > 0)
            {
                waiting[count++] = node.First + 1;
                waiting[count++] = node.First;
                continue;
            }
            foreach (var triangle in tree.Order.AsSpan((int)node.First, (int)node.Count))
                if (Meet(mesh, worn, triangle, from, along, ref reach) is { } way) (normal, met) = (way, triangle);
        }
        return float.IsFinite(reach) ? (reach, normal, met) : null;
    }

    private static bool Meets(in TriangleTree3D.Node node, Vector3 from, Vector3 inverse, float reach)
    {
        var (one, other) = ((node.Low - from) * inverse, (node.High - from) * inverse);
        var (near, far) = (Vector3.Min(one, other), Vector3.Max(one, other));
        var enters = MathF.Max(near.X, MathF.Max(near.Y, near.Z));
        var leaves = MathF.Min(far.X, MathF.Min(far.Y, far.Z));
        // Written so that a ray along a box's side, where it divides nought by nought, counts as in it.
        return !(leaves < 0) && !(enters > leaves) && !(enters > reach);
    }

    private Vector3? Meet(Mesh3D mesh, in Worn worn, int triangle, Vector3 from, Vector3 along, ref float reach)
    {
        var indices = mesh.Indices.AsSpan(triangle * Corners, Corners);
        var corner = mesh.Positions[indices[0]];
        var (edge, other) = (mesh.Positions[indices[1]] - corner, mesh.Positions[indices[2]] - corner);
        var side = Vector3.Cross(along, other);
        var determinant = Vector3.Dot(edge, side);
        if (MathF.Abs(determinant) < Edgewise) return null;
        var inverse = 1 / determinant;
        var offset = from - corner;
        var u = Vector3.Dot(offset, side) * inverse;
        if (u is < 0 or > 1) return null;
        var lifted = Vector3.Cross(offset, edge);
        var v = Vector3.Dot(along, lifted) * inverse;
        if (v < 0 || u + v > 1) return null;
        var distance = Vector3.Dot(other, lifted) * inverse;
        if (distance <= 0 || distance >= reach) return null;
        // Counter-clockwise triangles face the ray when it comes against their normal.
        if (CullOf(mesh, worn, triangle) == (determinant < 0 ? Cull3D.Back : Cull3D.Front)) return null;
        reach = distance;
        return Vector3.Cross(edge, other) * MathF.Sign(determinant);
    }

    private Cull3D CullOf(Mesh3D mesh, in Worn worn, int triangle)
    {
        var material = worn.Over;
        if ((material.IsNone || worn.Surfaces is not null) && SurfaceOf(mesh, triangle) is >= 0 and var surface)
        {
            if (material.IsNone) material = mesh.Surfaces[surface].Material;
            if (worn.Surfaces?.Of(mesh.NameOf(surface)) is { IsNone: false } given && resources.Get(given) is not null) material = given;
        }
        return material.IsNone ? default : resources.Get(material)?.Cull ?? default;
    }

    /// <summary>The surface a triangle is of; below nought for one of none.</summary>
    private static int SurfaceOf(Mesh3D mesh, int triangle)
    {
        var index = triangle * Corners;
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
            if (index >= mesh.Surfaces[surface].FirstIndex && index < mesh.Surfaces[surface].FirstIndex + mesh.Surfaces[surface].IndexCount) return surface;
        return -1;
    }
}
