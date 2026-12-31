// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A mesh's corners on the card, and which of them make its triangles.</summary>
internal readonly record struct MeshShape3D(GpuBuffer Corners, GpuBuffer Indices, uint Count);

/// <summary>The meshes that a tool draws, on the card once each, until the last of a mesh is let go of.</summary>
internal sealed class MeshShapes3D(Device device, string label) : IDisposable
{
    private readonly Dictionary<Mesh3D, MeshShape3D> _shapes = [];

    /// <summary>A mesh went, and what was gathered of it is of no use.</summary>
    public event Action<MeshShape3D>? Gone;

    public MeshShape3D Of(Mesh3D mesh)
    {
        if (_shapes.TryGetValue(mesh, out var shape)) return shape;
        shape = new MeshShape3D(device.CreateBuffer<Vector3>(BufferKind.Vertex, mesh.Positions, false, 0, label),
                                device.CreateBuffer<uint>(BufferKind.Index, mesh.Indices, false, 0, label), (uint)mesh.Indices.Length);
        mesh.LetGo += Forget;
        return _shapes[mesh] = shape;
    }

    private void Forget(Mesh3D mesh)
    {
        mesh.LetGo -= Forget;
        if (!_shapes.Remove(mesh, out var shape)) return;
        Gone?.Invoke(shape);
        device.Destroy(shape.Corners);
        device.Destroy(shape.Indices);
    }

    public void Dispose()
    {
        foreach (var mesh in _shapes.Keys.ToArray()) Forget(mesh);
    }
}

/// <summary>Where the meshes of chosen things, and of all that hangs from them, stood when they were gathered, each bent as it was then.</summary>
internal sealed class StoodMeshes3D : IDisposable
{
    /// <summary>One that bends: its corners are in the world already.</summary>
    private sealed class Bent
    {
        public required Mesh3D Mesh { get; init; }
        public required MeshShape3D Shape { get; init; }
        public Matrix4x4 Place;
        public int Revision;
        public bool IsMet;
    }

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly MeshShapes3D _shapes;
    private readonly string _label;
    private readonly Dictionary<MeshShape3D, List<Matrix4x4>> _placed = [];
    private readonly Dictionary<EntityId, Bent> _bent = [];
    private readonly HashSet<EntityId> _met = [];
    private Vector3[] _corners = [];

    public StoodMeshes3D(Device device, ResourceManager resources, MeshShapes3D shapes, string label)
    {
        (_device, _resources, _shapes, _label) = (device, resources, shapes, label);
        shapes.Gone += Forget;
    }

    /// <summary>Those of one shape, by where each is in the world.</summary>
    public IReadOnlyDictionary<MeshShape3D, List<Matrix4x4>> Placed => _placed;

    /// <summary>How many meshes there are.</summary>
    public int Count { get; private set; }

    /// <summary>Whether all were there as they were gathered, and still are.</summary>
    public bool IsWhole { get; private set; }

    /// <summary>Those that are not visible are not among them.</summary>
    public void Gather(IReadOnlyList<Entity> chosen)
    {
        foreach (var places in _placed.Values) places.Clear();
        foreach (var bent in _bent.Values) bent.IsMet = false;
        _met.Clear();
        (Count, IsWhole) = (0, true);
        foreach (var entity in chosen) Gather(entity);
        foreach (var (entity, bent) in _bent)
            if (!bent.IsMet) LetGo(entity, bent);
    }

    private void Gather(Entity entity)
    {
        // One that is chosen itself and hangs from another chosen one is there once.
        if (!entity.IsAlive || !_met.Add(entity.Id)) return;
        if (entity.TryGet<MeshInstance3D>(out var instance) && instance.Value.Visible && !instance.Value.Mesh.IsNone)
        {
            var mesh = _resources.Get(instance.Value.Mesh);
            if (mesh is null) IsWhole = false;
            else if (mesh.Indices.Length > 0 && entity.TryGet<Transform3D>(out var local)
                && entity.World.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, entity.World.Time.Alpha, out var placed))
            {
                var deformed = entity.World.TryGetModule<Deformations3D>(out var deformations) ? deformations.Find(entity.Id) : null;
                if (BentMesh3D.IsBent(mesh, deformed)) Place(ShapeOf(entity.Id, mesh, deformed!, placed.Matrix), Matrix4x4.Identity);
                else Place(_shapes.Of(mesh), placed.Matrix);
            }
        }
        foreach (var child in entity.Children) Gather(child);
    }

    private void Place(in MeshShape3D shape, in Matrix4x4 inWorld)
    {
        if (!_placed.TryGetValue(shape, out var places)) _placed[shape] = places = [];
        places.Add(inWorld);
        Count++;
    }

    private MeshShape3D ShapeOf(EntityId entity, Mesh3D mesh, Deformations3D.Entry deformed, in Matrix4x4 place)
    {
        if (_bent.TryGetValue(entity, out var bent) && bent.Mesh != mesh)
        {
            LetGo(entity, bent);
            bent = null;
        }
        var isNew = bent is null;
        if (bent is null)
        {
            var made = _shapes.Of(mesh);
            var corners = _device.CreateBuffer(BufferKind.Vertex, (nuint)(mesh.VertexCount * Marshal.SizeOf<Vector3>()), true, _label);
            _bent[entity] = bent = new Bent { Mesh = mesh, Shape = made with { Corners = corners } };
        }
        bent.IsMet = true;
        if (!isNew && bent.Revision == deformed.Revision && bent.Place == place) return bent.Shape;
        (bent.Revision, bent.Place) = (deformed.Revision, place);
        if (_corners.Length < mesh.VertexCount) _corners = new Vector3[mesh.VertexCount];
        BentMesh3D.Place(mesh, place, deformed, _corners);
        _device.UpdateBuffer<Vector3>(bent.Shape.Corners, 0, _corners.AsSpan(0, mesh.VertexCount));
        return bent.Shape;
    }

    private void LetGo(EntityId entity, Bent bent)
    {
        _bent.Remove(entity);
        _placed.Remove(bent.Shape);
        _device.Destroy(bent.Shape.Corners);
    }

    /// <summary>The indices of a bent one are those of its mesh.</summary>
    private void Forget(MeshShape3D gone)
    {
        if (_placed.Remove(gone, out var places) && places.Count > 0) IsWhole = false;
        foreach (var (entity, bent) in _bent)
            if (bent.Shape.Indices == gone.Indices)
            {
                IsWhole = false;
                LetGo(entity, bent);
            }
    }

    public void Dispose()
    {
        _shapes.Gone -= Forget;
        foreach (var (entity, bent) in _bent) LetGo(entity, bent);
        _placed.Clear();
        Count = 0;
    }
}
