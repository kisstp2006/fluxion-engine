// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The world as a graphics card's own ray tracing meets it: a structure for each mesh, shared by its instances and
/// made smaller once the card has said how small it can be; one for each thing that bends, refitted as it does; and one of
/// all the instances. Beside them, what a shader reads of a triangle that was met (path-trace-rays.fxs).</summary>
internal sealed class RayScene3D(Device device) : IDisposable
{
    /// <summary>A mesh's vertex in its own space, the normal folded.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector3 Position;
        public uint Normal;
        public Vector2 Uv;
    }

    /// <summary>One surface of an instance: where its corners begin among the indices, and what it is drawn with.</summary>
    private record struct Surface(uint FirstIndex, uint Material, uint Flags);

    /// <summary>An instance's place in the world, in rows, and where its surfaces and its vertices begin.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Instance
    {
        public Vector4 X, Y, Z;
        public uint FirstSurface, FirstVertex;
        private readonly ulong _unused;
    }

    /// <summary>A mesh's triangles, or those of a thing that bends, and their structure.</summary>
    private sealed class Shape
    {
        public required Mesh3D Mesh;
        public RayMesh Structure;
        public int FirstVertex, FirstIndex, VertexCount, IndexCount;
        public bool Bends, Built, Small;
        /// <summary>The gathering it was last met in.</summary>
        public int Met;
    }

    private const uint InstancesSlot = 0, SurfacesSlot = 1, VerticesSlot = 2, IndicesSlot = 3;
    /// <summary>A surface seen from both sides (path-trace-rays.fxs's ray_both_sides).</summary>
    private const uint BackSeen = 1, FrontHidden = 2;
    private const byte Everything = byte.MaxValue;
    private const uint LeastCapacity = 256;

    private readonly GpuList<Vertex> _vertices = new(device, "ray vertices", 1, usage: BufferUsage.Rays);
    private readonly GpuList<uint> _indices = new(device, "ray indices", 1, usage: BufferUsage.Rays);
    private readonly GpuList<Surface> _surfaces = new(device, "ray surfaces", 1);
    private readonly GpuList<Instance> _instances = new(device, "ray instances", 1);
    private readonly GpuList<RayInstance> _records = new(device, "ray instance records", 1, usage: BufferUsage.Rays);
    private readonly Dictionary<Mesh3D, Shape> _still = [];
    private readonly Dictionary<EntityId, Shape> _bent = [];
    /// <summary>Each record's shape: a structure's address changes when it is made smaller.</summary>
    private readonly List<Shape> _shapeOf = [];
    private readonly List<Shape> _toBuild = [], _toShrink = [];
    private RayScene _scene;
    private uint _capacity;
    private int _gathering;
    private bool _sceneStale;

    /// <summary>The card's memory the structures take.</summary>
    public ulong Bytes
    {
        get
        {
            var sum = _scene.IsNone ? 0 : device.InfoOf(_scene).Bytes;
            foreach (var shape in _still.Values.Concat(_bent.Values)) sum += device.InfoOf(shape.Structure).Bytes;
            return sum;
        }
    }

    /// <summary>Takes every instance that is drawn, as it is now.</summary>
    public void Gather(GameWorld world, GpuScene scene, MaterialTable materials)
    {
        world.TryGetModule<Deformations3D>(out var deformations);
        _gathering++;
        _surfaces.Clear();
        _instances.Clear();
        _records.Clear();
        _shapeOf.Clear();
        for (var slot = 0; slot < scene.Count; slot++)
        {
            if (scene.MeshOf(slot) is not { } mesh || scene.Instances[slot].Layers == 0 || !mesh.Surfaces.Any(HasTriangles)) continue;
            var entity = scene.EntityAt(slot);
            var shape = deformations?.Find(entity) is { } bent ? Bent(entity, mesh, bent) : Still(mesh);
            var toWorld = scene.WorldAt(slot);
            var instance = new Instance
            {
                X = new(toWorld.M11, toWorld.M21, toWorld.M31, toWorld.M41), Y = new(toWorld.M12, toWorld.M22, toWorld.M32, toWorld.M42),
                Z = new(toWorld.M13, toWorld.M23, toWorld.M33, toWorld.M43), FirstSurface = (uint)_surfaces.Count, FirstVertex = (uint)shape.FirstVertex,
            };
            var flags = AddSurfaces(mesh, shape, scene.Instances[slot].Material, materials);
            _records.Add(new RayInstance { X = instance.X, Y = instance.Y, Z = instance.Z, Number = (uint)_instances.Add(instance), Mask = Everything, Flags = flags });
            _shapeOf.Add(shape);
        }
        LetGo(_still);
        LetGo(_bent);
        _vertices.Upload();
        _indices.Upload();
        _surfaces.Upload();
        _instances.Upload();
        _sceneStale = true;
    }

    /// <summary>A structure takes no range without triangles, so its ranges and an instance's surfaces both leave those out.</summary>
    private static bool HasTriangles(MeshSurface3D surface) => surface.IndexCount > 0;

    /// <summary>Adds an instance's surfaces, and says how the card treats its triangles: it asks the shader of each it meets
    /// only where one may let a ray by, or where some of them are seen from behind and others are not.</summary>
    private RayInstanceFlags AddSurfaces(Mesh3D mesh, Shape shape, uint material, MaterialTable materials)
    {
        var (asks, oneSided, twoSided) = (false, false, false);
        foreach (var surface in mesh.Surfaces)
        {
            if (!HasTriangles(surface)) continue;
            var number = material != GpuConstants.NoMaterial ? material : (uint)materials.Resolve(surface.Material).Index;
            var drawn = materials.At((int)number);
            asks |= drawn.AlphaMode != AlphaMode3D.Opaque;
            // An eye's ray goes on past a front that is not drawn.
            asks |= !drawn.ShowsFront;
            oneSided |= !drawn.ShowsBack;
            twoSided |= drawn.ShowsBack;
            _surfaces.Add(new Surface((uint)(shape.FirstIndex + surface.FirstIndex), number, (drawn.ShowsBack ? BackSeen : 0) | (drawn.ShowsFront ? 0 : FrontHidden)));
        }
        asks |= oneSided && twoSided;
        return (asks ? RayInstanceFlags.CutOut : RayInstanceFlags.Solid) | (twoSided ? RayInstanceFlags.BothSides : RayInstanceFlags.None);
    }

    private Shape Still(Mesh3D mesh)
    {
        ref var shape = ref CollectionsMarshal.GetValueRefOrAddDefault(_still, mesh, out _);
        if (shape is null)
        {
            shape = Make(mesh, false);
            Place(shape, mesh, mesh.Positions, mesh.Normals);
        }
        shape.Met = _gathering;
        return shape;
    }

    private Shape Bent(EntityId entity, Mesh3D mesh, Deformations3D.Entry bent)
    {
        if (_bent.TryGetValue(entity, out var shape) && shape.Mesh != mesh)
        {
            Drop(shape);
            shape = null;
        }
        _bent[entity] = shape ??= Make(mesh, true);
        var (positions, normals) = PathTracer3D.InWorld(mesh, Matrix4x4.Identity, bent);
        Place(shape, mesh, positions, normals);
        shape.Met = _gathering;
        return shape;
    }

    private Shape Make(Mesh3D mesh, bool bends)
    {
        var shape = new Shape { Mesh = mesh, Bends = bends, VertexCount = mesh.VertexCount, IndexCount = mesh.Indices.Length };
        (shape.FirstVertex, shape.FirstIndex) = (_vertices.Reserve(shape.VertexCount), _indices.Reserve(shape.IndexCount));
        mesh.Indices.CopyTo(_indices.Items[shape.FirstIndex..]);
        // Each may be asked about, at most once a ray; an instance with nothing to ask says so (AddSurfaces).
        var ranges = mesh.Surfaces.Where(HasTriangles).Select(surface => new RayRange((uint)surface.FirstIndex, (uint)surface.IndexCount, CutOut: true)).ToArray();
        shape.Structure = device.CreateRayMesh(ranges, (uint)shape.VertexCount, (uint)Marshal.SizeOf<Vertex>(), IndexFormat.U32,
            bends ? RayFlags.Refittable : RayFlags.Compactable, "ray mesh");
        return shape;
    }

    /// <summary>Puts a shape's vertices where they are, for its structure to be built or refitted from.</summary>
    private void Place(Shape shape, Mesh3D mesh, Vector3[] positions, Vector3[] normals)
    {
        var vertices = _vertices.Items.Slice(shape.FirstVertex, shape.VertexCount);
        for (var at = 0; at < vertices.Length; at++)
            vertices[at] = new Vertex { Position = positions[at], Normal = GeometryPool.PackedNormal(normals[at]), Uv = mesh.Uvs[at] };
        _vertices.Changed(shape.FirstVertex, shape.VertexCount);
        if (!_toBuild.Contains(shape)) _toBuild.Add(shape);
    }

    /// <summary>Lets go of the shapes the last gathering did not meet.</summary>
    private void LetGo<TKey>(Dictionary<TKey, Shape> shapes) where TKey : notnull
    {
        foreach (var (key, shape) in shapes)
        {
            if (shape.Met == _gathering) continue;
            Drop(shape);
            shapes.Remove(key);
        }
    }

    private void Drop(Shape shape)
    {
        _toBuild.Remove(shape);
        device.Destroy(shape.Structure);
        _vertices.GiveBack(shape.FirstVertex, shape.VertexCount);
        _indices.GiveBack(shape.FirstIndex, shape.IndexCount);
    }

    /// <summary>Has the records say where the structures are, before a frame that follows rays is recorded.</summary>
    public void Ready()
    {
        foreach (var shape in _still.Values)
        {
            if (!shape.Built || shape.Small || device.InfoOf(shape.Structure).CompactedBytes == 0) continue;
            shape.Small = true;
            _toShrink.Add(shape);
        }
        if (!_sceneStale) return;
        for (var at = 0; at < _records.Count; at++)
        {
            _records[at].Mesh = device.InfoOf(_shapeOf[at].Structure).Address;
            _records.Changed(at, 1);
        }
        _records.Upload();
        if (!_scene.IsNone && _records.Count <= _capacity) return;
        if (!_scene.IsNone) device.Destroy(_scene);
        _capacity = Math.Max(BitOperations.RoundUpToPowerOf2((uint)_records.Count), LeastCapacity);
        _scene = device.CreateRayScene(_capacity, label: "ray scene");
    }

    /// <summary>Builds what changed since the last frame.</summary>
    public void Build(CommandList list)
    {
        // Read by the builds, and then by the shaders as storage.
        if (_toBuild.Count > 0) foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_vertices.Buffer, _indices.Buffer]) list.Barrier(buffer, Access.Read);
        foreach (var shape in _toBuild)
        {
            list.BuildRayMesh(shape.Structure, _vertices.Buffer, _indices.Buffer, shape.Bends && shape.Built ? RayBuild.Refit : RayBuild.Build,
                (uint)(shape.FirstVertex * Marshal.SizeOf<Vertex>()), (uint)(shape.FirstIndex * sizeof(uint)));
            shape.Built = true;
        }
        _toBuild.Clear();
        if (_sceneStale) list.BuildRayScene(_scene, _records.Buffer, (uint)_records.Count);
        _sceneStale = false;
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_vertices.Buffer, _indices.Buffer, _surfaces.Buffer, _instances.Buffer]) list.Barrier(buffer, Access.Storage);
    }

    /// <summary>What path-trace-rays.fxs reads, for the dispatches after.</summary>
    public void Bind(CommandList list)
    {
        list.SetRayScene(_scene);
        list.SetStorageBuffer(InstancesSlot, _instances.Buffer);
        list.SetStorageBuffer(SurfacesSlot, _surfaces.Buffer);
        list.SetStorageBuffer(VerticesSlot, _vertices.Buffer);
        list.SetStorageBuffer(IndicesSlot, _indices.Buffer);
    }

    /// <summary>Makes structures smaller after the frame's rays: they move, and the next frame's scene is built of where
    /// they are then.</summary>
    public void Shrink(CommandList list)
    {
        foreach (var shape in _toShrink) list.CompactRayMesh(shape.Structure);
        _sceneStale |= _toShrink.Count > 0;
        _toShrink.Clear();
    }

    public void Dispose()
    {
        foreach (var shape in _still.Values.Concat(_bent.Values)) device.Destroy(shape.Structure);
        if (!_scene.IsNone) device.Destroy(_scene);
        foreach (var list in (IDisposable[])[_vertices, _indices, _surfaces, _instances, _records]) list.Dispose();
    }
}
