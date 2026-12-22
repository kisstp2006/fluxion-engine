// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Uuid = Fluxion.Id.Uuid;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The world's mesh instances as the GPU keeps them, one after another: gathered from the entities with a
/// <see cref="Transform3D"/> and a <see cref="MeshInstance3D"/>, and written again only where something changed.
/// The entity store keeps no change ticks, so each chunk's transforms, instances and materials are compared, bytes at
/// a time, with what they were last frame; a still chunk costs that one comparison. What hangs from a parent, or is
/// drawn between fixed steps, is worked out every frame. Bent instances get two copies of their vertices in the pool,
/// the frame's and the last, their bones, their morph weights and their meshlets' bounds.</summary>
internal sealed class GpuScene : IDisposable
{
    private const int FirstInstances = 1024, NoMesh = -1;
    private const float EvenScaleTolerance = 1e-3f;
    /// <summary>A work item's meshlets: a wave's lanes.</summary>
    internal const uint RunLength = 32;
    /// <summary>Rows compared at once against what they were; a block that differs is compared row by row.</summary>
    private const int CompareBlock = 32;
    /// <summary>Where an instance's flags keep its toon character, plus one (types.fxs's instance_character).</summary>
    internal const int CharacterShift = 24;
    internal const uint CharacterMask = 127u << CharacterShift;

    private struct Slot
    {
        public EntityId Entity;
        public Matrix4x4 World;
        public int Mesh;
        /// <summary>The runs of meshlets its mesh hands culling, counted in <see cref="MeshletRuns"/>.</summary>
        public uint Runs;
        public long MovedFrame;
        public bool EveryFrame;
        public bool Listed;
        public bool Waiting;
        /// <summary>A bent instance's sphere in its mesh's space, from its bones as they last were.</summary>
        public Vector4 LocalSphere;
        // Bent instances only.
        public bool Bent;
        /// <summary>The mesh it bends, and the room it took to.</summary>
        public GeometryPool.Entry? BentMesh;
        public GpuRooms? Rooms;
        public int Revision;
        public int BoneBase, WeightBase, BoundsBase, RegionA, RegionB;
        public bool UsingB;
        public long BentFrame;
        /// <summary>The revision of the lightmap's places it was last written with.</summary>
        public int LightmapRevision;
    }

    private readonly GeometryPool _pool;
    private readonly MaterialTable _materials;
    private readonly ResourceManager _resources;
    private IReadOnlyDictionary<Uuid, Vector4>? _lightmapPlaces;
    private int _lightmapRevision;
    private bool _lightmapsChanged;
    /// <summary>The material each entity's mesh is drawn with in place of its own and its Material3D's, the
    /// engine's while it runs: a 2D world's screen; and whether it changed since the last gather.</summary>
    private readonly Dictionary<EntityId, Handle<Material>> _looks = [];
    private bool _looksChanged;

    /// <summary>Where each lightmapped instance's lightmap UVs go on the world's lightmap (times xy, plus zw), by its
    /// entity's id: a still instance whose mesh has lightmap UVs and is named here is lit by the lightmap. Every instance
    /// is looked at again when these change.</summary>
    internal IReadOnlyDictionary<Uuid, Vector4>? LightmapPlaces
    {
        get => _lightmapPlaces;
        set
        {
            if (ReferenceEquals(value, _lightmapPlaces)) return;
            (_lightmapPlaces, _lightmapsChanged) = (value, true);
            _lightmapRevision++;
        }
    }

    private Slot[] _slots = new Slot[FirstInstances];
    private int[] _slotOf = new int[FirstInstances];
    private byte[] _mirror = [];
    private readonly List<int> _chunkStarts = [];
    private readonly List<int> _everyFrame = [];
    private readonly List<int> _waiting = [];
    private readonly List<int> _movedLast = [], _movedNow = [];
    private readonly List<int> _bent = [];
    // One bit per slot. Visit transparent instances in slot order without reading every transform.
    private ulong[] _after = [];
    // One bit per slot whose mesh has toon surfaces.
    private ulong[] _toon = [];
    private ulong _structure = ulong.MaxValue;
    private GameWorld? _world;
    private long _frame;
    /// <summary>The vertices or meshlets a group of the skinning and bounding passes takes.</summary>
    private const int SlotsPerChunk = 64;
    private int _maxSkinChunks, _maxBoundsChunks;

    public GpuScene(Device device, GeometryPool pool, MaterialTable materials, ResourceManager resources)
    {
        (_pool, _materials, _resources) = (pool, materials, resources);
        Instances = new(device, "3D instances", FirstInstances, scatters: true);
        Bones = new(device, "3D bones", 1);
        MorphWeights = new(device, "3D morph weights", 1);
        SkinJobs = new(device, "3D skin jobs", 1);
        BoundsJobs = new(device, "3D bounds jobs", 1);
        Bounds = new(device, "3D bent bounds", 1);
    }

    public GpuList<GpuInstance> Instances { get; }
    public GpuList<GpuBone> Bones { get; }
    public GpuList<float> MorphWeights { get; }
    public GpuList<GpuSkinJob> SkinJobs { get; }
    public GpuList<GpuBoundsJob> BoundsJobs { get; }
    public GpuList<Vector4> Bounds { get; }
    public int Count => Instances.Count;
    /// <summary>The groups across the skinning and bounding dispatches: the most any job has.</summary>
    public int SkinChunks => _maxSkinChunks;
    public int BoundsChunks => _maxBoundsChunks;
    /// <summary>Instances written this frame, for the stats.</summary>
    public int Written { get; private set; }
    /// <summary>Runs of <see cref="RunLength"/> meshlets of one kind over every instance's mesh: the most work items
    /// culling hands on.</summary>
    public long MeshletRuns { get; private set; }

    /// <summary>The toon character an entity's instance belongs to, plus one, or nought: set by the toon renderer.</summary>
    internal Func<GameWorld, EntityId, uint>? CharacterOf { get; set; }

    /// <summary>Whether large meshes that come together are taken in over several frames, each unseen until its turn: in a
    /// headset, where a frame that is late is felt.</summary>
    internal bool SpreadsNewMeshes { get; set; }
    /// <summary>Once so many vertices are new in a frame, a spread mesh waits for the next.</summary>
    private const int NewVerticesAFrame = 20_000;
    private int _newVertices;

    /// <summary>A rise each time the slots are laid out again: what was kept by slot is stale.</summary>
    internal int Layout { get; private set; }
    /// <summary>The frame the instances were last gathered in.</summary>
    internal long Frame => _frame;
    /// <summary>Once the frame is gathered, the slots whose instance moved or came this frame, and those that bend.</summary>
    internal List<int> MovedThisFrame => _movedLast;
    /// <summary>The slots whose instance was shown, hidden, given another material or shadow this frame without moving.</summary>
    internal List<int> RestyledThisFrame { get; } = [];
    internal List<int> BentSlots => _bent;
    /// <summary>The last frame a slot's instance moved, came or was bent.</summary>
    internal long ChangedFrame(int slot) => Math.Max(_slots[slot].MovedFrame, _slots[slot].BentFrame);
    internal EntityId EntityAt(int slot) => _slots[slot].Entity;
    internal Matrix4x4 WorldAt(int slot) => _slots[slot].World;
    /// <summary>The mesh a slot draws; null while it has none.</summary>
    internal Mesh3D? MeshOf(int slot) => _slots[slot].Mesh < 0 ? null : _pool.Entries[_slots[slot].Mesh]!.Mesh;
    /// <summary>Whether an instance was bent this frame.</summary>
    internal bool BendsThisFrame => SkinJobs.Count > 0;
    /// <summary>The place of a slot's mesh in the pool, or below nought while it has none.</summary>
    internal int MeshAt(int slot) => _slots[slot].Mesh;

    /// <summary>The frame's instances from <paramref name="world"/>, as they stand <paramref name="alpha"/> of the way
    /// through the fixed step.</summary>
    public void Gather(GameWorld world, float alpha)
    {
        _frame++;
        (Written, _newVertices) = (0, 0);
        RestyledThisFrame.Clear();
        SkinJobs.Clear();
        BoundsJobs.Clear();
        (_maxSkinChunks, _maxBoundsChunks) = (0, 0);
        var transforms = world.ModuleOrAdd<Transforms3D>();
        world.TryGetModule<Deformations3D>(out var deformations);
        var remapped = !ReferenceEquals(world, _world) || world.Entities.Structure != _structure;
        if (remapped) Remap(world);
        var everything = remapped || _lightmapsChanged || _looksChanged;
        (_lightmapsChanged, _looksChanged) = (false, false);
        var mirrorAt = 0;
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var meshes = chunk.Column<MeshInstance3D>(1);
            var looks = chunk.Optional<Material3D>();
            var bytes = MemoryMarshal.AsBytes(places);
            var meshBytes = MemoryMarshal.AsBytes(meshes);
            var lookBytes = MemoryMarshal.AsBytes(looks);
            var length = bytes.Length + meshBytes.Length + lookBytes.Length;
            var kept = _mirror.AsSpan(mirrorAt, length);
            var keptPlaces = MemoryMarshal.Cast<byte, Transform3D>(kept[..bytes.Length]);
            var keptMeshes = MemoryMarshal.Cast<byte, MeshInstance3D>(kept.Slice(bytes.Length, meshBytes.Length));
            var keptLooks = MemoryMarshal.Cast<byte, Material3D>(kept[(bytes.Length + meshBytes.Length)..]);
            var entities = chunk.Entities;
            // A block against what it was, and only the rows of one that differs, each against what it was.
            for (var block = 0; block < entities.Length; block += CompareBlock)
            {
                var rows = Math.Min(CompareBlock, entities.Length - block);
                if (!everything && Same<Transform3D>(places, keptPlaces, block, rows) && Same<MeshInstance3D>(meshes, keptMeshes, block, rows)
                    && (looks.IsEmpty || Same<Material3D>(looks, keptLooks, block, rows)))
                    continue;
                for (var row = block; row < block + rows; row++)
                {
                    if (!everything && Same<Transform3D>(places, keptPlaces, row, 1) && Same<MeshInstance3D>(meshes, keptMeshes, row, 1)
                        && (looks.IsEmpty || Same<Material3D>(looks, keptLooks, row, 1)))
                        continue;
                    Place(_slotOf[entities[row].Index], places[row], meshes[row], looks.IsEmpty ? default : looks[row].Material, transforms, alpha, deformations);
                }
                places.Slice(block, rows).CopyTo(keptPlaces.Slice(block, rows));
                meshes.Slice(block, rows).CopyTo(keptMeshes.Slice(block, rows));
                if (!looks.IsEmpty) looks.Slice(block, rows).CopyTo(keptLooks.Slice(block, rows));
            }
            mirrorAt += length;
        }
        foreach (var slot in _everyFrame)
        {
            if (!world.Entities.IsAlive(_slots[slot].Entity)) continue;
            ref var local = ref world.Entities.Find<Transform3D>(_slots[slot].Entity);
            ref var instance = ref world.Entities.Find<MeshInstance3D>(_slots[slot].Entity);
            ref var look = ref world.Entities.Find<Material3D>(_slots[slot].Entity);
            var material = System.Runtime.CompilerServices.Unsafe.IsNullRef(ref look) ? default : look.Material;
            Place(slot, local, instance, material, transforms, alpha, deformations);
        }
        _pool.Leave(this);
        for (var at = _waiting.Count - 1; at >= 0; at--)
        {
            var slot = _waiting[at];
            if (!world.Entities.IsAlive(_slots[slot].Entity)) continue;
            ref var local = ref world.Entities.Find<Transform3D>(_slots[slot].Entity);
            ref var instance = ref world.Entities.Find<MeshInstance3D>(_slots[slot].Entity);
            ref var look = ref world.Entities.Find<Material3D>(_slots[slot].Entity);
            Place(slot, local, instance, System.Runtime.CompilerServices.Unsafe.IsNullRef(ref look) ? default : look.Material, transforms, alpha, deformations);
        }
        for (var at = _waiting.Count - 1; at >= 0; at--)
            if (!_slots[_waiting[at]].Waiting) _waiting.RemoveAt(at);
        Bend(deformations);
        if (_materials.CutOutsMove) RestyleMovingCutOuts();
        Settle();
    }

    /// <summary>Has the shadows of what is still, but whose holes move with its pictures, drawn again.</summary>
    private void RestyleMovingCutOuts()
    {
        for (var slot = 0; slot < Count; slot++)
        {
            ref readonly var gpu = ref Instances[slot];
            if (gpu.Layers == 0 || _slots[slot].Mesh < 0) continue;
            var moves = false;
            if (gpu.Material != GpuConstants.NoMaterial) moves = _materials.MovesCutOut((int)gpu.Material);
            else foreach (var surface in _pool.Entries[_slots[slot].Mesh]!.Mesh.Surfaces) moves |= _materials.MovesCutOut(_materials.Resolve(surface.Material).Index);
            if (moves) RestyledThisFrame.Add(slot);
        }
    }

    /// <summary>Hands <paramref name="streaming"/> each unbent instance of a streamed mesh that is drawn: what asks for
    /// its pages.</summary>
    internal void AskForPages(ClusterStreaming streaming)
    {
        for (var slot = 0; slot < Count; slot++)
        {
            ref readonly var kept = ref _slots[slot];
            if (kept.Mesh < 0 || kept.Bent) continue;
            var entry = _pool.Entries[kept.Mesh]!;
            ref readonly var gpu = ref Instances[slot];
            if (entry.PageCount > 0 && gpu.Layers != 0) streaming.Ask(entry, kept.World, gpu.Scale);
        }
    }

    /// <summary>Hands <paramref name="draws"/> each instance whose mesh has surfaces drawn after the opaque ones.</summary>
    internal void OfferDrawnAfter(TransparentDraws3D draws)
    {
        for (var word = 0; word < _after.Length; word++)
        {
            for (var bits = _after[word]; bits != 0; bits &= bits - 1)
            {
                var slot = word * 64 + BitOperations.TrailingZeroCount(bits);
                ref readonly var kept = ref _slots[slot];
                draws.Offer(_pool.Entries[kept.Mesh]!.After, kept.World, Instances[slot]);
            }
        }
    }

    /// <summary>Draws <paramref name="entity"/>'s mesh with <paramref name="look"/> from the next gather, in place of
    /// what its components say; none for what they say again.</summary>
    internal void SetLook(EntityId entity, Handle<Material> look)
    {
        if (look.IsNone ? !_looks.Remove(entity) : _looks.TryGetValue(entity, out var kept) && kept == look) return;
        if (!look.IsNone) _looks[entity] = look;
        _looksChanged = true;
    }

    /// <summary>Hands <paramref name="draws"/> each instance whose mesh has toon surfaces.</summary>
    internal void OfferToon(ToonRenderer3D draws)
    {
        for (var word = 0; word < _toon.Length; word++)
        {
            for (var bits = _toon[word]; bits != 0; bits &= bits - 1)
            {
                var slot = word * 64 + BitOperations.TrailingZeroCount(bits);
                draws.Offer(_pool.Entries[_slots[slot].Mesh]!.Toon, Instances[slot]);
            }
        }
    }

    /// <summary>Whether rows' bytes are as they were kept.</summary>
    private static bool Same<T>(ReadOnlySpan<T> now, ReadOnlySpan<T> kept, int from, int rows) where T : unmanaged =>
        MemoryMarshal.AsBytes(now.Slice(from, rows)).SequenceEqual(MemoryMarshal.AsBytes(kept.Slice(from, rows)));

    private void CountRuns(ref Slot kept, uint runs)
    {
        MeshletRuns += (long)runs - kept.Runs;
        kept.Runs = runs;
    }

    /// <summary>Gives every entity drawn a slot, the slots kept one after another, and the comparison's room.</summary>
    private void Remap(GameWorld world)
    {
        _world = world;
        _structure = world.Entities.Structure;
        Layout++;
        var mirrorBytes = 0;
        var count = 0;
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            mirrorBytes += chunk.Length * (Marshal.SizeOf<Transform3D>() + Marshal.SizeOf<MeshInstance3D>()) + chunk.Optional<Material3D>().Length * Marshal.SizeOf<Material3D>();
            count += chunk.Length;
        }
        if (_mirror.Length < mirrorBytes) _mirror = new byte[mirrorBytes * 2];
        var previous = _slots;
        var previousCount = Instances.Count;
        var previousInstances = Instances.Items.ToArray();
        var lookup = new Dictionary<EntityId, int>(previousCount);
        for (var slot = 0; slot < previousCount; slot++) lookup[previous[slot].Entity] = slot;
        var slots = new Slot[Math.Max(count, FirstInstances)];
        Instances.Clear();
        Instances.Reserve(count);
        var next = 0;
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            foreach (var entity in chunk.Entities)
            {
                if (entity.Index >= _slotOf.Length) Array.Resize(ref _slotOf, (int)Math.Max(entity.Index + 1, _slotOf.Length * 2));
                if (lookup.Remove(entity, out var was))
                {
                    slots[next] = previous[was];
                    Instances[next] = previousInstances[was];
                }
                else slots[next] = new Slot { Entity = entity, Mesh = NoMesh };
                _slotOf[entity.Index] = next++;
            }
        }
        foreach (var gone in lookup.Values) previous[gone].Rooms?.GiveBack();
        _slots = slots;
        _after = new ulong[SlotBits.LongsFor(count)];
        _toon = new ulong[SlotBits.LongsFor(count)];
        _everyFrame.Clear();
        _waiting.Clear();
        _movedLast.Clear();
        _movedNow.Clear();
        _bent.Clear();
        MeshletRuns = 0;
        for (var slot = 0; slot < count; slot++)
        {
            _slots[slot].Listed = _slots[slot].Waiting = false;
            if (_slots[slot].Bent) _bent.Add(slot);
            // One that moved last frame is still to be settled where it now is, under its new number.
            if (_slots[slot].Mesh >= 0 && _slots[slot].MovedFrame == _frame - 1) _movedLast.Add(slot);
            MeshletRuns += _slots[slot].Runs;
        }
        Instances.Changed(0, count);
    }

    /// <summary>Writes a slot's instance where it is, or leaves it unseen while its mesh is not ready.</summary>
    private void Place(int slot, in Transform3D local, in MeshInstance3D instance, Handle<Material> look, Transforms3D transforms, float alpha,
                       Deformations3D? deformations)
    {
        ref var kept = ref _slots[slot];
        var entity = kept.Entity;
        if (_looks.Count > 0 && _looks.TryGetValue(entity, out var given)) look = given;
        kept.EveryFrame = local.Interpolate || !_world!.Tree.ParentOf(entity).IsNone;
        if (kept.EveryFrame && !kept.Listed)
        {
            kept.Listed = true;
            _everyFrame.Add(slot);
        }
        ref var gpu = ref Instances[slot];
        var mesh = instance.Mesh.IsNone ? null : _resources.Get(instance.Mesh);
        if (mesh is null || !transforms.TryResolve(entity, local, alpha, out var placed))
        {
            Hide(slot, waiting: mesh is null && !instance.Mesh.IsNone);
            return;
        }
        if (!_pool.Holds(mesh))
        {
            if (SpreadsNewMeshes && _newVertices >= NewVerticesAFrame)
            {
                Hide(slot, waiting: true);
                return;
            }
            _newVertices += mesh.VertexCount;
        }
        kept.Waiting = false;
        var entry = _pool.Add(mesh, _materials);
        _after.Set(slot, entry.After.Length != 0);
        _toon.Set(slot, entry.Toon.Length != 0);
        var character = entry.Toon.Length != 0 && CharacterOf is { } characterOf ? characterOf(_world!, entity) << CharacterShift : 0;
        var matrix = placed.Matrix;
        var moved = kept.Mesh != entry.Index || matrix != kept.World;
        var previous = kept.Mesh < 0 ? matrix : kept.World;
        var casts = (instance.CastShadow ? (uint)InstanceFlags.CastsShadow : 0) | (instance.GiMode == GiMode3D.Off ? (uint)InstanceFlags.NoGi : 0);
        if (!moved && gpu.Layers == (instance.Visible ? instance.Layers : 0) && gpu.Material == MaterialOf(look)
            && (gpu.Flags & (uint)(InstanceFlags.CastsShadow | InstanceFlags.NoGi)) == casts && (gpu.Flags & CharacterMask) == character
            && kept.LightmapRevision == _lightmapRevision) return;
        if (moved)
        {
            kept.MovedFrame = _frame;
            _movedNow.Add(slot);
        }
        else RestyledThisFrame.Add(slot);
        kept.World = matrix;
        kept.Mesh = entry.Index;
        Rows(matrix, out gpu.WorldX, out gpu.WorldY, out gpu.WorldZ);
        if (moved) Rows(previous, out gpu.PreviousX, out gpu.PreviousY, out gpu.PreviousZ);
        var (scale, flags) = Shape(matrix);
        gpu.Mesh = (uint)entry.Index;
        CountRuns(ref kept, entry.Runs);
        gpu.Material = MaterialOf(look);
        if (gpu.Material != GpuConstants.NoMaterial)
        {
            var material = _materials.At((int)gpu.Material);
            if (material.AlphaMode == AlphaMode3D.Mask) flags |= InstanceFlags.Masked;
            if (material.DoubleSided) flags |= InstanceFlags.DoubleSided;
        }
        if (instance.CastShadow) flags |= InstanceFlags.CastsShadow;
        if (instance.GiMode == GiMode3D.Off) flags |= InstanceFlags.NoGi;
        gpu.Scale = scale;
        gpu.Layers = instance.Visible ? instance.Layers : 0;
        var bent = entry.Bendable && deformations?.Find(entity) is not null;
        if (kept.Bent && kept.BentMesh != entry) StopBending(slot);
        if (bent)
        {
            if (!kept.Bent) StartBending(slot, entry);
            flags |= InstanceFlags.Bent;
            gpu.Sphere = WorldSphere(kept.LocalSphere, matrix, scale);
        }
        else
        {
            gpu.VertexBase = gpu.PreviousVertexBase = (uint)entry.VertexBase;
            gpu.Sphere = WorldSphere(mesh.Bounds, matrix, scale);
        }
        kept.LightmapRevision = _lightmapRevision;
        gpu.Lightmap = default;
        if (_lightmapPlaces is { } lightmapPlaces && mesh.LightmapUvs is not null && instance.GiMode == GiMode3D.Static && !bent
            && lightmapPlaces.TryGetValue(_world!.Tree.UuidOf(entity), out var lightmapPlace))
        {
            flags |= InstanceFlags.Lightmapped;
            gpu.Lightmap = lightmapPlace;
        }
        gpu.Flags = (uint)flags | character;
        Instances.Changed(slot, 1);
        Written++;
    }

    private uint MaterialOf(Handle<Material> look) => look.IsNone ? GpuConstants.NoMaterial : (uint)_materials.Resolve(look).Index;

    /// <summary>Leaves a slot unseen, looked at again every frame where it is <paramref name="waiting"/> for its
    /// mesh.</summary>
    private void Hide(int slot, bool waiting)
    {
        ref var kept = ref _slots[slot];
        if (waiting && !kept.Waiting) _waiting.Add(slot);
        (kept.Waiting, kept.Mesh) = (waiting, NoMesh);
        ref var gpu = ref Instances[slot];
        if (gpu.Layers != 0) RestyledThisFrame.Add(slot);
        _after.Set(slot, false);
        _toon.Set(slot, false);
        (gpu.Layers, gpu.Mesh) = (0, 0);
        CountRuns(ref kept, 0);
        Instances.Changed(slot, 1);
    }

    /// <summary>No slot draws or bends a mesh that leaves the pool any more.</summary>
    internal void Forget(GeometryPool.Entry entry)
    {
        for (var slot = 0; slot < Count; slot++)
        {
            if (_slots[slot].BentMesh == entry) StopBending(slot);
            if (_slots[slot].Mesh == entry.Index) Hide(slot, waiting: true);
        }
    }

    /// <summary>A bent instance's own room: two copies of its vertices, its bones, its weights and its meshlets' bounds.</summary>
    private void StartBending(int slot, GeometryPool.Entry entry)
    {
        ref var kept = ref _slots[slot];
        (kept.Bent, kept.BentMesh) = (true, entry);
        var rooms = kept.Rooms ??= new GpuRooms();
        kept.Revision = int.MinValue;
        kept.RegionA = rooms.Take(_pool.Vertices, entry.Mesh.VertexCount);
        kept.RegionB = rooms.Take(_pool.Vertices, entry.Mesh.VertexCount);
        kept.BoneBase = rooms.Take(Bones, Math.Max(entry.JointCount, 1));
        kept.WeightBase = rooms.Take(MorphWeights, Math.Max(entry.Mesh.MorphCount, 1));
        kept.BoundsBase = rooms.Take(Bounds, entry.MeshletCount);
        kept.LocalSphere = entry.Mesh.Bounds with { W = entry.Mesh.Bounds.W + entry.MorphReach };
        _bent.Add(slot);
    }

    private void StopBending(int slot)
    {
        ref var kept = ref _slots[slot];
        (kept.Bent, kept.BentMesh) = (false, null);
        kept.Rooms!.GiveBack();
        _bent.Remove(slot);
    }

    /// <summary>The bent instances whose bones or weights were written since: their vertices bent into the other copy,
    /// their bounds worked out again; those that stopped, their last copy made their previous too.</summary>
    private void Bend(Deformations3D? deformations)
    {
        foreach (var slot in _bent)
        {
            ref var kept = ref _slots[slot];
            if (kept.Mesh < 0) continue;
            var entry = _pool.Entries[kept.Mesh]!;
            var deformation = deformations?.Find(kept.Entity);
            ref var gpu = ref Instances[slot];
            if (deformation is null || deformation.Revision == kept.Revision)
            {
                if (kept.BentFrame == _frame - 1)
                {
                    gpu.PreviousVertexBase = gpu.VertexBase;
                    Instances.Changed(slot, 1);
                }
                continue;
            }
            var first = kept.Revision == int.MinValue;
            kept.Revision = deformation.Revision;
            kept.BentFrame = _frame;
            kept.UsingB = !kept.UsingB;
            var target = kept.UsingB ? kept.RegionB : kept.RegionA;
            var other = kept.UsingB ? kept.RegionA : kept.RegionB;
            var mesh = entry.Mesh;
            var boneCount = Math.Min(deformation.BoneCount, entry.JointCount);
            for (var bone = 0; bone < boneCount; bone++) Bones[kept.BoneBase + bone] = GpuBone.From(deformation.Bones[bone]);
            for (var bone = boneCount; bone < entry.JointCount; bone++) Bones[kept.BoneBase + bone] = GpuBone.From(Matrix4x4.Identity);
            Bones.Changed(kept.BoneBase, entry.JointCount);
            var weightCount = Math.Min(deformation.WeightCount, mesh.MorphCount);
            var heaviest = 0f;
            for (var morph = 0; morph < mesh.MorphCount; morph++)
            {
                var weight = morph < weightCount ? deformation.Weights[morph] : 0;
                MorphWeights[kept.WeightBase + morph] = weight;
                heaviest = MathF.Max(heaviest, MathF.Abs(weight));
            }
            MorphWeights.Changed(kept.WeightBase, mesh.MorphCount);
            SkinJobs.Add(new GpuSkinJob
            {
                SourceBase = (uint)entry.VertexBase, TargetBase = (uint)target, VertexCount = (uint)mesh.VertexCount,
                SkinBase = mesh.Skinned ? _pool.Meshes[entry.Index].SkinBase : GpuConstants.NoSkin,
                BoneBase = (uint)kept.BoneBase,
                MorphBase = mesh.MorphCount > 0 ? _pool.Meshes[entry.Index].MorphBase : GpuConstants.NoMorphs,
                WeightBase = (uint)kept.WeightBase,
            });
            BoundsJobs.Add(new GpuBoundsJob
            {
                BoundsBase = unchecked((uint)(kept.BoundsBase - entry.FirstMeshlet)), FirstMeshlet = (uint)entry.FirstMeshlet,
                MeshletCount = (uint)entry.MeshletCount, BoneBase = (uint)kept.BoneBase, MorphWeight = heaviest,
            });
            _maxSkinChunks = Math.Max(_maxSkinChunks, ThreadGroups.For(mesh.VertexCount, SlotsPerChunk));
            _maxBoundsChunks = Math.Max(_maxBoundsChunks, ThreadGroups.For(entry.MeshletCount, SlotsPerChunk));
            gpu.VertexBase = (uint)target;
            gpu.PreviousVertexBase = first ? (uint)target : (uint)other;
            gpu.BoundsBase = unchecked((uint)(kept.BoundsBase - entry.FirstMeshlet));
            var (scale, _) = Shape(kept.World);
            kept.LocalSphere = BentSphere(entry, deformation, boneCount, heaviest);
            gpu.Sphere = WorldSphere(kept.LocalSphere, kept.World, scale);
            Instances.Changed(slot, 1);
        }
    }

    /// <summary>A bent mesh's sphere in its own space: around each joint's vertices where the joint carries them, or the
    /// mesh's own grown by its morphs.</summary>
    private static Vector4 BentSphere(GeometryPool.Entry entry, Deformations3D.Entry deformation, int boneCount, float heaviest)
    {
        if (!entry.Mesh.Skinned) return entry.Mesh.Bounds with { W = entry.Mesh.Bounds.W + entry.MorphReach * heaviest };
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        Span<Vector4> carried = entry.JointSpheres.Length <= 256 ? stackalloc Vector4[entry.JointSpheres.Length] : new Vector4[entry.JointSpheres.Length];
        for (var joint = 0; joint < entry.JointSpheres.Length; joint++)
        {
            var sphere = entry.JointSpheres[joint];
            if (sphere.W < 0) continue;
            var bone = joint < boneCount ? deformation.Bones[joint] : Matrix4x4.Identity;
            var center = Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), bone);
            var radius = sphere.W * MathF.Sqrt(MathF.Max(MathF.Max(RowLength(bone, 0), RowLength(bone, 1)), RowLength(bone, 2)));
            carried[joint] = new Vector4(center, radius);
            (low, high) = (Vector3.Min(low, center - new Vector3(radius)), Vector3.Max(high, center + new Vector3(radius)));
        }
        if (low.X > high.X) return entry.Mesh.Bounds;
        var middle = (low + high) / 2;
        var reach = 0f;
        for (var joint = 0; joint < entry.JointSpheres.Length; joint++)
            if (entry.JointSpheres[joint].W >= 0)
                reach = MathF.Max(reach, Vector3.Distance(middle, new Vector3(carried[joint].X, carried[joint].Y, carried[joint].Z)) + carried[joint].W);
        return new Vector4(middle, reach);
    }

    private static float RowLength(in Matrix4x4 matrix, int row) => row switch
    {
        0 => matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12 + matrix.M13 * matrix.M13,
        1 => matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22 + matrix.M23 * matrix.M23,
        _ => matrix.M31 * matrix.M31 + matrix.M32 * matrix.M32 + matrix.M33 * matrix.M33,
    };

    /// <summary>The instances that moved last frame and not this one: their previous place is where they are now.</summary>
    private void Settle()
    {
        foreach (var slot in _movedLast)
        {
            if (slot >= Instances.Count || _slots[slot].MovedFrame == _frame) continue;
            ref var gpu = ref Instances[slot];
            (gpu.PreviousX, gpu.PreviousY, gpu.PreviousZ) = (gpu.WorldX, gpu.WorldY, gpu.WorldZ);
            Instances.Changed(slot, 1);
        }
        _movedLast.Clear();
        _movedLast.AddRange(_movedNow);
        _movedNow.Clear();
    }

    /// <summary>A row-vector matrix's three rows as the shaders read them: a point's x is dot(x, (point, 1)).</summary>
    internal static void Rows(in Matrix4x4 matrix, out Vector4 x, out Vector4 y, out Vector4 z)
    {
        x = new Vector4(matrix.M11, matrix.M21, matrix.M31, matrix.M41);
        y = new Vector4(matrix.M12, matrix.M22, matrix.M32, matrix.M42);
        z = new Vector4(matrix.M13, matrix.M23, matrix.M33, matrix.M43);
    }

    /// <summary>A matrix's largest scale, whether it scales evenly, and whether it mirrors.</summary>
    private static (float Scale, InstanceFlags Flags) Shape(in Matrix4x4 matrix)
    {
        var (x, y, z) = (MathF.Sqrt(RowLength(matrix, 0)), MathF.Sqrt(RowLength(matrix, 1)), MathF.Sqrt(RowLength(matrix, 2)));
        var largest = MathF.Max(x, MathF.Max(y, z));
        var smallest = MathF.Min(x, MathF.Min(y, z));
        var flags = InstanceFlags.None;
        var mirrored = matrix.GetDeterminant() < 0;
        if (mirrored) flags |= InstanceFlags.Mirrored;
        if (!mirrored && largest - smallest <= largest * EvenScaleTolerance) flags |= InstanceFlags.EvenScale;
        return (largest, flags);
    }

    private static Vector4 WorldSphere(Vector4 sphere, in Matrix4x4 matrix, float scale) =>
        new(Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), matrix), sphere.W * scale);

    /// <summary>Writes what changed; true when a buffer was made again.</summary>
    public bool Upload()
    {
        var remade = Instances.Upload();
        remade |= Bones.Upload();
        remade |= MorphWeights.Upload();
        remade |= SkinJobs.Upload();
        remade |= BoundsJobs.Upload();
        remade |= Bounds.Upload();
        return remade;
    }

    public void Dispose()
    {
        Instances.Dispose();
        Bones.Dispose();
        MorphWeights.Dispose();
        SkinJobs.Dispose();
        BoundsJobs.Dispose();
        Bounds.Dispose();
    }
}
