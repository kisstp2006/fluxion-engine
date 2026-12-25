// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;
using Uuid = Fluxion.Id.Uuid;

namespace Fluxion.Plugins.Csg;

/// <summary>A world's CSG shapes, each with the mesh it comes to: made when it, or a shape under it, changes, and kept as
/// it is while none does.</summary>
public sealed class CsgShapes3D : WorldModule
{
    /// <summary>A shape as it was when its mesh was made: how deep it is under the one at the top, and its place there.</summary>
    private readonly record struct Part(EntityId Entity, int Depth, CsgShape3D Shape, Matrix4x4 Place, Mesh3D? Mesh)
    {
        public bool IsLike(in Part other) =>
            Entity == other.Entity && Depth == other.Depth && Place == other.Place && ReferenceEquals(Mesh, other.Mesh) && Shape.IsLike(other.Shape);
    }

    /// <summary>A shape at the top, and what was made of it.</summary>
    private sealed class Made
    {
        public Part[] Parts = [];
        public Handle<Mesh3D> Mesh;
        /// <summary>What its collision mesh is kept under.</summary>
        public readonly AssetId Collision = new(Uuid.Random());
        /// <summary>The last look round the world that found it.</summary>
        public ulong SeenIn;
    }

    private readonly Dictionary<EntityId, Made> _made = [];
    private readonly List<EntityId> _tops = [], _gone = [];
    private readonly List<Part> _parts = [];
    /// <summary>The shapes still to be gathered, the next one last.</summary>
    private readonly List<(EntityId Entity, int Depth, Matrix4x4 Place)> _ahead = [];
    private CollisionMeshes3D _collisions = null!;
    private ulong _look;

    internal ResourceManager Resources { get; set; } = null!;

    /// <summary>How many meshes have been made: one more each time a shape changed.</summary>
    public int MadeCount { get; private set; }

    /// <summary>The mesh <paramref name="top"/> and the shapes under it came to; none for one that is not at the top.</summary>
    public Handle<Mesh3D> MeshOf(EntityId top) => _made.TryGetValue(top, out var made) ? made.Mesh : default;

    protected override void Initialize() => _collisions = World.ModuleOrAdd<CollisionMeshes3D>();

    /// <summary>Makes the mesh of every shape that changed since the last time.</summary>
    internal void MakeChanged()
    {
        _look++;
        foreach (var chunk in World.Entities.Query<CsgShape3D>())
            foreach (var entity in chunk.Entities)
                if (!World.Entities.Has<CsgShape3D>(World.Tree.ParentOf(entity))) _tops.Add(entity);
        foreach (var top in _tops)
        {
            ref var made = ref CollectionsMarshal.GetValueRefOrAddDefault(_made, top, out _);
            made ??= new Made();
            made.SeenIn = _look;
            _parts.Clear();
            Gather(top);
            if (!IsAsMade(made)) Make(made);
            Hand(top, made);
        }
        _tops.Clear();
        ForgetGone();
    }

    /// <summary>Adds a shape and those under it, parents first.</summary>
    private void Gather(EntityId top)
    {
        _ahead.Add((top, 0, Matrix4x4.Identity));
        while (_ahead.Count > 0)
        {
            var (entity, depth, place) = _ahead[^1];
            _ahead.RemoveAt(_ahead.Count - 1);
            var shape = World.Entities.Get<CsgShape3D>(entity);
            _parts.Add(new Part(entity, depth, shape, place, shape.Shape == CsgForm3D.Mesh ? Resources.Get(shape.Mesh) : null));
            var first = _ahead.Count;
            foreach (var under in World.Tree.ChildrenOf(entity))
            {
                var child = under.Id;
                if (!World.Entities.Has<CsgShape3D>(child) || !World.Tree.IsEnabled(child)) continue;
                var local = World.Entities.Has<Transform3D>(child) ? World.Entities.Get<Transform3D>(child).Matrix : Matrix4x4.Identity;
                _ahead.Add((child, depth + 1, local * place));
            }
            _ahead.Reverse(first, _ahead.Count - first);
        }
    }

    private bool IsAsMade(Made made)
    {
        var before = made.Parts;
        var now = CollectionsMarshal.AsSpan(_parts);
        if (before.Length != now.Length) return false;
        for (var at = 0; at < now.Length; at++)
            if (!now[at].IsLike(before[at])) return false;
        return true;
    }

    private void Make(Made made)
    {
        made.Parts = [.. _parts];
        var materials = new List<Handle<Material>>();
        var solid = SolidOf(made.Parts, materials).ToMesh();
        var surfaces = Array.ConvertAll(solid.Surfaces, surface => new MeshSurface3D(surface.FirstIndex, surface.IndexCount, materials[surface.Material]));
        var mesh = new Mesh3D(solid.Positions, solid.Normals, solid.Uvs, solid.Indices, surfaces) { Name = "CSG shape" };
        var texels = made.Parts[0].Shape.LightmapTexels;
        if (texels > 0 && solid.Indices.Length > 0) mesh = mesh.Unwrapped(texels);

        var old = made.Mesh;
        made.Mesh = Resources.Add($"csg/{made.Collision}/{MadeCount}", mesh);
        Resources.Release(old);
        _collisions.Set(made.Collision, solid.Positions, solid.Indices);
        MadeCount++;
    }

    /// <summary>What the parts come to, each with those under it before it meets the one above it.</summary>
    private static Solid SolidOf(Part[] parts, List<Handle<Material>> materials)
    {
        // From the top down to the part now read, one at each depth: what each has come to so far.
        var open = new Stack<(Solid Solid, Handle<Material> Material, CsgOperation Operation)>();
        void CloseDownTo(int depth)
        {
            while (open.Count > depth)
            {
                var under = open.Pop();
                var above = open.Pop();
                open.Push(above with { Solid = above.Solid.Combine(under.Solid, under.Operation) });
            }
        }
        foreach (ref readonly var part in parts.AsSpan())
        {
            CloseDownTo(Math.Max(part.Depth, 1));
            var material = part.Shape.Material.IsNone && open.Count > 0 ? open.Peek().Material : part.Shape.Material;
            var number = materials.IndexOf(material);
            if (number < 0)
            {
                number = materials.Count;
                materials.Add(material);
            }
            open.Push((OwnSolid(part, number), material, part.Shape.Operation));
        }
        CloseDownTo(1);
        return open.Pop().Solid;
    }

    private static Solid OwnSolid(in Part part, int material)
    {
        var shape = part.Shape;
        var (radius, height) = (MathF.Abs(shape.Radius), MathF.Abs(shape.Height));
        var (sides, rings) = ((int)Math.Min(shape.Sides, CsgShape3D.MaxSides), (int)Math.Min(shape.Rings, CsgShape3D.MaxRings));
        ReadOnlySpan<Vector2> points = shape.Points.Corners;
        return shape.Shape switch
        {
            CsgForm3D.Box => Solid.Box(Vector3.Abs(shape.Size), part.Place, material),
            CsgForm3D.Cylinder => Solid.Cylinder(radius, height, sides, shape.Smooth, part.Place, material),
            CsgForm3D.Sphere => Solid.Sphere(radius, sides, rings, shape.Smooth, part.Place, material),
            CsgForm3D.Polygon => Solid.Prism(points[..(int)Math.Min(shape.PointCount, CsgShape3D.MaxPoints)], height, part.Place, material),
            CsgForm3D.Mesh when part.Mesh is { } mesh => Solid.Mesh(mesh.Positions, mesh.Normals, mesh.Indices, part.Place, material),
            _ => Solid.Empty,
        };
    }

    /// <summary>Gives what is drawn and collided with beside <paramref name="top"/> its mesh.</summary>
    private void Hand(EntityId top, Made made)
    {
        var entities = World.Entities;
        if (entities.Has<MeshInstance3D>(top)) entities.Get<MeshInstance3D>(top).Mesh = made.Mesh;
        if (!entities.Has<Collider3D>(top)) return;
        ref var collider = ref entities.Get<Collider3D>(top);
        if (collider.Shape is ColliderShape3D.Mesh or ColliderShape3D.Convex) collider.Mesh = made.Collision;
    }

    /// <summary>Lets go of the meshes of shapes that died or went under another.</summary>
    private void ForgetGone()
    {
        foreach (var (top, made) in _made)
            if (made.SeenIn != _look && !IsOnlyOff(top)) _gone.Add(top);
        foreach (var top in _gone)
        {
            _made.Remove(top, out var made);
            Resources.Release(made!.Mesh);
            _collisions.Remove(made.Collision);
        }
        _gone.Clear();
    }

    /// <summary>Whether a shape is still at the top and only switched off.</summary>
    private bool IsOnlyOff(EntityId top) =>
        World.Entities.IsAlive(top) && World.Entities.Has<CsgShape3D>(top) && !World.Entities.Has<CsgShape3D>(World.Tree.ParentOf(top));

    public override void Dispose()
    {
        foreach (var made in _made.Values) Resources.Release(made.Mesh);
        _made.Clear();
        base.Dispose();
    }
}
