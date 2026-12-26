// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>How custom surface shaders move the corners of one mesh: which of its vertices each of them moves, and what that follows.</summary>
internal sealed class CornerMovement(GeometryPool.Entry entry, uint worn, CornerMovement.Part[] parts)
{
    /// <summary>Vertices one after another that the shader of one material moves.</summary>
    public readonly record struct Part(int FirstVertex, int VertexCount, int Material, SurfaceShader3D Shader);

    public GeometryPool.Entry Entry => entry;
    public Part[] Parts => parts;
    /// <summary>How far a corner goes at most, in the mesh's space.</summary>
    public float Reach { get; } = parts.Max(part => part.Shader.Reach);
    public bool FollowsTime { get; } = Array.Exists(parts, part => part.Shader.MovesWithTime);
    /// <summary>Whether it is another wherever the thing is: each has a copy of its own then, and all share one where it is not.</summary>
    public bool FollowsPlace { get; } = Array.Exists(parts, part => part.Shader.MovesByPlace);

    /// <summary>Whether it is of a material among <paramref name="materials"/>.</summary>
    public bool IsOf(HashSet<int> materials) => worn != GpuConstants.NoMaterial ? materials.Contains((int)worn) : Array.Exists(entry.Materials, materials.Contains);
}

/// <summary>
/// The meshes whose corners custom surface shaders move. Each is moved in a copy of its vertices in the pool, by a compute pass before anything reads them
/// (move-vertices.fxs), so that its depth, shadow, outline and motion are of the same shape; where they were a frame before is in a second copy. Things
/// alike share one unless the shader asks where in the world it is. A copy is written only when what it depends on changes.
/// </summary>
internal sealed class MovedCorners3D(Device device, GeometryPool pool, MaterialTable materials, GpuList<Vector4> bounds, BufferCopy3D bufferCopy) : IDisposable
{
    /// <summary>The vertices a group of the pass takes.</summary>
    private const int VerticesPerGroup = 64;

    /// <summary>What a shape depends on, besides where the thing is.</summary>
    /// <param name="Revisions">How often its materials were written.</param>
    /// <param name="Strength">How much of the way the corners go, nought to one.</param>
    internal readonly record struct Cause(float Seconds, int Revisions, float Strength);

    /// <summary>A mesh's moved vertices, and its meshlets' bounds with room for the movement.</summary>
    internal sealed class Copy(CornerMovement movement, int slot, int vertices, int before, int boundsBase, GpuRooms rooms)
    {
        public CornerMovement Movement => movement;
        /// <summary>The instance it is of where it is one's own, for where in the world that is; any other where many share it.</summary>
        public int Slot => slot;
        public int Vertices => vertices;
        public int Before => before;
        /// <summary>Where the bounds are, less the mesh's first meshlet.</summary>
        public uint BoundsBase => unchecked((uint)(boundsBase - movement.Entry.FirstMeshlet));
        public GpuRooms Rooms => rooms;
        public int Users;
        /// <summary>Said each frame: whether something that has it is shown, and whether that moved.</summary>
        public bool IsShown, HasMoved;
        public float Strength = 1;
        public Cause Last;
        /// <summary>Whether nothing of now is in it: it was made, or what has it was not shown.</summary>
        public bool IsStale = true;
        /// <summary>The frame it last became another in.</summary>
        public long ChangedFrame = long.MinValue;
    }

    /// <summary>What one shader moves this frame.</summary>
    internal sealed class Batch(GpuList<GpuMoveJob> jobs)
    {
        public GpuList<GpuMoveJob> Jobs => jobs;
        /// <summary>The groups the largest of them takes.</summary>
        public int Groups;
    }

    private readonly Dictionary<(GeometryPool.Entry Entry, uint Worn), CornerMovement?> _movements = [];
    private readonly Dictionary<CornerMovement, Copy> _shared = [];
    private readonly List<Copy> _copies = [];
    private readonly Dictionary<int, Batch> _batches = [];

    /// <summary>What each shader moves this frame, by its number.</summary>
    public IReadOnlyDictionary<int, Batch> Batches => _batches;
    public int Copies => _copies.Count;
    /// <summary>Whether a shape is another than last frame, and whether there is anything for the pass to do.</summary>
    public bool ChangedThisFrame { get; private set; }
    public bool HasJobs { get; private set; }

    /// <summary>How the corners of a mesh are moved, by its own materials or by the one <paramref name="worn"/> over them; null where no shader does.</summary>
    public CornerMovement? Of(GeometryPool.Entry entry, uint worn)
    {
        if (!materials.MoveCorners) return null;
        if (_movements.TryGetValue((entry, worn), out var known)) return known;
        var parts = PartsOf(entry, worn);
        return _movements[(entry, worn)] = parts.Length > 0 ? new CornerMovement(entry, worn, parts) : null;
    }

    private CornerMovement.Part[] PartsOf(GeometryPool.Entry entry, uint worn)
    {
        var mesh = entry.Mesh;
        if (worn != GpuConstants.NoMaterial) return materials.MoverOf((int)worn) is { } mover ? [new(0, mesh.VertexCount, (int)worn, mover)] : [];
        if (!Array.Exists(entry.Materials, material => materials.MoverOf(material) is not null)) return [];
        // A corner that several surfaces share is moved once, by the first of them that moves at all: there is no gap between them.
        const int Nobody = -1;
        var moverOf = new int[mesh.VertexCount];
        Array.Fill(moverOf, Nobody);
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            if (materials.MoverOf(entry.Materials[surface]) is null) continue;
            foreach (var vertex in mesh.Indices.AsSpan(mesh.Surfaces[surface].FirstIndex, mesh.Surfaces[surface].IndexCount))
                if (moverOf[vertex] == Nobody) moverOf[vertex] = entry.Materials[surface];
        }
        var parts = new List<CornerMovement.Part>();
        for (var first = 0; first < moverOf.Length;)
        {
            var (material, end) = (moverOf[first], first + 1);
            while (end < moverOf.Length && moverOf[end] == material) end++;
            if (material != Nobody) parts.Add(new(first, end - first, material, materials.MoverOf(material)!));
            first = end;
        }
        return [.. parts];
    }

    /// <summary>Has the meshes with these materials looked at again: other shaders move them, or none.</summary>
    public void Forget(HashSet<int> changed)
    {
        foreach (var (key, movement) in _movements)
            if (movement?.IsOf(changed) ?? (key.Worn != GpuConstants.NoMaterial ? changed.Contains((int)key.Worn) : Array.Exists(key.Entry.Materials, changed.Contains))) _movements.Remove(key);
        foreach (var number in _batches.Keys)
        {
            if (materials.Movers.Any(shader => shader.Number == number)) continue;
            _batches[number].Jobs.Dispose();
            _batches.Remove(number);
        }
    }

    /// <summary>A mesh that leaves the pool.</summary>
    public void Forget(GeometryPool.Entry entry)
    {
        foreach (var key in _movements.Keys)
            if (key.Entry == entry) _movements.Remove(key);
    }

    /// <summary>A copy for the instance in <paramref name="slot"/> to be drawn from, its own or the one things alike share.</summary>
    public Copy Take(CornerMovement movement, int slot)
    {
        if (movement.FollowsPlace || !_shared.TryGetValue(movement, out var copy))
        {
            var (entry, rooms) = (movement.Entry, new GpuRooms());
            var (vertices, meshlets) = (entry.Mesh.VertexCount, entry.MeshletCount);
            // What no shader moves stays as it is put here.
            var moved = rooms.Take(pool.Vertices, vertices);
            var before = rooms.Take(pool.Vertices, vertices);
            var still = pool.Vertices.Items.Slice(entry.VertexBase, vertices);
            still.CopyTo(pool.Vertices.Items[moved..]);
            still.CopyTo(pool.Vertices.Items[before..]);
            var boundsBase = rooms.Take(bounds, meshlets);
            for (var meshlet = 0; meshlet < meshlets; meshlet++)
            {
                var sphere = pool.Meshlets[entry.FirstMeshlet + meshlet].Sphere;
                bounds[boundsBase + meshlet] = sphere with { W = sphere.W + movement.Reach };
            }
            copy = new Copy(movement, slot, moved, before, boundsBase, rooms);
            _copies.Add(copy);
            if (!movement.FollowsPlace) _shared.Add(movement, copy);
        }
        copy.Users++;
        return copy;
    }

    public void GiveBack(Copy copy)
    {
        if (--copy.Users > 0) return;
        copy.Rooms.GiveBack();
        _copies.Remove(copy);
        if (_shared.TryGetValue(copy.Movement, out var shared) && shared == copy) _shared.Remove(copy.Movement);
    }

    public void Begin()
    {
        (ChangedThisFrame, HasJobs) = (false, false);
        foreach (var batch in _batches.Values)
        {
            batch.Jobs.Clear();
            batch.Groups = 0;
        }
        foreach (var copy in _copies) (copy.IsShown, copy.HasMoved) = (false, false);
    }

    /// <summary>What the shape a movement gives a mesh depends on now.</summary>
    public Cause CauseOf(CornerMovement movement, float seconds, float strength)
    {
        var revisions = 0;
        foreach (var part in movement.Parts) revisions += materials.CornersWrittenOf(part.Material);
        return new Cause(movement.FollowsTime ? seconds : 0, revisions, strength);
    }

    /// <summary>Has the copies written whose shape is another now, and once more the frame after, for what they were a frame before to be the same.</summary>
    public void Move(long frame, float seconds)
    {
        foreach (var copy in _copies)
        {
            if (!copy.IsShown)
            {
                copy.IsStale = true;
                continue;
            }
            var cause = CauseOf(copy.Movement, seconds, copy.Strength);
            var changed = copy.IsStale || copy.HasMoved || cause != copy.Last;
            if (!changed && copy.ChangedFrame != frame - 1) continue;
            if (copy.IsStale) Move(copy.Movement, copy.Movement.Entry.VertexBase, copy.Before, copy.Slot, copy.Strength);
            Move(copy.Movement, copy.Movement.Entry.VertexBase, copy.Vertices, copy.Slot, copy.Strength, copy.IsStale ? null : copy.Before);
            (copy.Last, copy.IsStale) = (cause, false);
            if (!changed) continue;
            copy.ChangedFrame = frame;
            ChangedThisFrame = true;
        }
    }

    /// <summary>Has a mesh's vertices moved from <paramref name="source"/> on into those from <paramref name="target"/> on, which may be the same.</summary>
    /// <param name="before">Where what is there now goes first; none for nowhere.</param>
    public void Move(CornerMovement movement, int source, int target, int slot, float strength, int? before = null)
    {
        foreach (var part in movement.Parts)
        {
            if (!_batches.TryGetValue(part.Shader.Number, out var batch))
                _batches[part.Shader.Number] = batch = new Batch(new GpuList<GpuMoveJob>(device, "3D moved corners", 1, copy: bufferCopy));
            batch.Jobs.Add(new GpuMoveJob
            {
                SourceBase = (uint)(source + part.FirstVertex), TargetBase = (uint)(target + part.FirstVertex),
                PreviousBase = before is { } first ? (uint)(first + part.FirstVertex) : GpuConstants.NoPrevious,
                VertexCount = (uint)part.VertexCount, Material = (uint)part.Material, Instance = (uint)slot, Strength = strength, Reach = part.Shader.Reach,
            });
            batch.Groups = Math.Max(batch.Groups, ThreadGroups.For(part.VertexCount, VerticesPerGroup));
        }
        HasJobs = true;
        pool.Vertices.WrittenByPass(target, movement.Entry.Mesh.VertexCount);
        if (before is { } copied) pool.Vertices.WrittenByPass(copied, movement.Entry.Mesh.VertexCount);
    }

    /// <summary>Another world's instances from here on: none of the copies is anyone's.</summary>
    public void Clear()
    {
        foreach (var copy in _copies) copy.Rooms.GiveBack();
        _copies.Clear();
        _shared.Clear();
    }

    /// <summary>Writes the frame's jobs. No pass keeps their buffers from one frame to the next, so nobody is told of one made again.</summary>
    public void Upload()
    {
        foreach (var batch in _batches.Values) batch.Jobs.Upload();
    }

    public void Dispose()
    {
        foreach (var batch in _batches.Values) batch.Jobs.Dispose();
    }
}
