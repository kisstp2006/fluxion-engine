// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Uuid = Fluxion.Id.Uuid;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The world's mesh instances as the GPU keeps them, one after another: gathered from the entities with a
/// <see cref="Transform3D"/> and a <see cref="MeshInstance3D"/>, and written again only where something changed.
/// An instance keeps its slot for as long as it is drawn, and the slot of one that went is given to another. Bent instances get two copies of their vertices in the pool,
/// the frame's and the last, their bones, their morph weights and their meshlets' bounds. Those whose corners a custom surface shader moves are drawn from
/// copies of theirs too (<see cref="MovedCorners3D"/>).</summary>
internal sealed class GpuScene : IDisposable
{
    private const int FirstInstances = 1024, NoMesh = -1;
    private const float EvenScaleTolerance = 1e-3f;
    /// <summary>The revision of a bent instance none of whose poses are in its vertices.</summary>
    private const int NeverBent = int.MinValue;
    /// <summary>A work item's meshlets: a wave's lanes.</summary>
    internal const uint RunLength = 32;
    /// <summary>Where an instance's flags keep its toon character, plus one (types.fxs's instance_character).</summary>
    internal const int CharacterShift = 24;
    internal const uint CharacterMask = 127u << CharacterShift;

    private struct Slot
    {
        public EntityId Entity;
        public Matrix4x4 World;
        public int Mesh;
        /// <summary>The mesh whose meshlets are counted in <see cref="MeshletRuns"/> and <see cref="Drawable"/>, and those of its corners
        /// that are in <see cref="FullCorners"/>.</summary>
        public GeometryPool.Entry? Counted;
        public long FullCorners;
        public long MovedFrame, RestyledFrame;
        /// <summary>The frame it was last to be placed in.</summary>
        public long DueFrame;
        /// <summary>Whether it was only because it may stand elsewhere: nothing else about it is another then.</summary>
        public bool OnlyMoves;
        public bool Waiting;
        /// <summary>A bent instance's sphere in its mesh's space, from its bones as they last were.</summary>
        public Vector4 LocalSphere;
        /// <summary>And its box there.</summary>
        public (Vector3 Low, Vector3 High) LocalBox;
        /// <summary>How much longer a bent instance's bones make a length of its mesh, at most.</summary>
        public float Stretch;
        // Bent instances only.
        public bool Bent;
        /// <summary>The mesh it bends, and the room it took to.</summary>
        public GeometryPool.Entry? BentMesh;
        public GpuRooms? Rooms;
        public int Revision;
        public int BoneBase, WeightBase, BoundsBase, RegionA, RegionB;
        public bool UsingB;
        /// <summary>The frame its shape was last another in: it was bent, or a shader moved its corners.</summary>
        public long ReshapedFrame;
        /// <summary>How shaders move its corners, where they do; what it was last bent for; and the vertices of it moved where it is not bent.</summary>
        public CornerMovement? Movement;
        public MovedCorners3D.Cause BentFor;
        public MovedCorners3D.Copy? Moved;
        /// <summary>Where it is among those whose corners are moved without being bent, plus one; nought where it is not.</summary>
        public int WavesAt;
        /// <summary>The revision of the lightmap's places it was last written with.</summary>
        public int LightmapRevision;
    }

    private readonly GeometryPool _pool;
    private readonly MaterialTable _materials;
    private readonly ResourceManager _resources;
    private IReadOnlyDictionary<Uuid, Vector4>? _lightmapPlaces;
    private int _lightmapRevision;
    private bool _lightmapsChanged;
    /// <summary><see cref="Deformations3D.Structure"/> as it was last frame.</summary>
    private int _deformed;
    /// <summary>The material each entity's mesh is drawn with in place of its own and its Material3D's, the
    /// engine's while it runs: a 2D world's screen; and those whose changed since the last gather.</summary>
    private readonly Dictionary<EntityId, Handle<Material>> _looks = [];
    private readonly List<EntityId> _looksChanged = [];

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
    private TransformChanges3D? _moves;
    private readonly ComponentChanges<MeshInstance3D> _meshes = new();
    private readonly ComponentChanges<Material3D> _materialsOf = new();
    private readonly ComponentChanges<SurfaceMaterials3D> _dressOf = new();
    private readonly ComponentChanges<MaterialValues3D> _valuesOf = new();
    private readonly OwnMaterials _own;
    /// <summary>The materials of the surfaces of the mesh being placed.</summary>
    private int[] _dress = [];
    /// <summary>The slots to place this frame, and those waiting for a mesh or a material that is still loading.</summary>
    private readonly List<int> _due = [], _waiting = [];
    /// <summary>The slots nothing is in, and those given up this frame: free from the next, so that what follows the slots
    /// sees each stand empty once.</summary>
    private readonly Stack<int> _free = new();
    private readonly List<int> _givenUp = [];
    private readonly List<int> _movedLast = [], _movedNow = [];
    private readonly List<int> _bent = [];
    /// <summary>The slots whose corners shaders move without their being bent.</summary>
    private readonly List<int> _waves = [];
    // One bit per slot. Visit transparent instances in slot order without reading every transform.
    private ulong[] _after = [];
    // One bit per slot whose mesh has toon surfaces.
    private ulong[] _toon = [];
    private GameWorld? _world;
    private long _frame;
    /// <summary>The vertices or meshlets a group of the skinning and bounding passes takes.</summary>
    private const int SlotsPerChunk = 64;
    private int _maxSkinChunks, _maxBoundsChunks;

    public GpuScene(Device device, GeometryPool pool, MaterialTable materials, ResourceManager resources, BufferCopy3D copy)
    {
        (_pool, _materials, _resources, _own) = (pool, materials, resources, new(materials));
        Instances = new(device, "3D instances", FirstInstances, scatters: true, copy: copy);
        Bones = new(device, "3D bones", 1, copy: copy);
        MorphWeights = new(device, "3D morph weights", 1, copy: copy);
        SkinJobs = new(device, "3D skin jobs", 1, copy: copy);
        BoundsJobs = new(device, "3D bounds jobs", 1, copy: copy);
        Bounds = new(device, "3D bent bounds", 1, copy: copy);
        Corners = new(device, pool, materials, Bounds, copy);
    }

    /// <summary>What custom surface shaders move.</summary>
    public MovedCorners3D Corners { get; }

    /// <summary>How far from <see cref="Eye"/> a thing is still moved whose shader asks where it is, in metres; nought for any distance.</summary>
    internal float MovementDistance { get; set; }
    /// <summary>How many times as far as they say things are seen.</summary>
    internal float DrawDistance
    {
        get => _drawDistance;
        set
        {
            if (value == _drawDistance) return;
            _drawDistance = value;
            for (var slot = 0; slot < Count; slot++)
                if (Instances[slot].SeenWithin != default) _reachesChanged = true;
        }
    }
    private float _drawDistance = 1;
    private bool _reachesChanged;

    /// <summary>Where the world was last seen from.</summary>
    internal Vector3 Eye { get; set; }

    public GpuList<GpuInstance> Instances { get; }
    public GpuList<GpuBone> Bones { get; }
    public GpuList<float> MorphWeights { get; }
    public GpuList<GpuSkinJob> SkinJobs { get; }
    public GpuList<GpuBoundsJob> BoundsJobs { get; }
    public GpuList<Vector4> Bounds { get; }
    public int Count => Instances.Count;
    /// <summary>The slots an instance is in.</summary>
    public int Taken => Instances.Count - _free.Count - _givenUp.Count;
    /// <summary>The groups across the skinning and bounding dispatches: the most any job has.</summary>
    public int SkinChunks => _maxSkinChunks;
    public int BoundsChunks => _maxBoundsChunks;
    /// <summary>Instances written this frame, for the stats.</summary>
    public int Written { get; private set; }
    /// <summary>Runs of <see cref="RunLength"/> meshlets of one kind over every instance's mesh: the most work items
    /// culling hands on.</summary>
    public long MeshletRuns { get; private set; }
    /// <summary>The most the instances would draw together, each at its finest.</summary>
    public GeometryPool.DrawnMost Drawable { get; private set; }
    /// <summary>The corners among those of what moves, bends or is lightmapped (<see cref="InstanceFlags.FullCorners"/>).</summary>
    public long FullCorners { get; private set; }

    /// <summary>The toon character an entity's instance belongs to, plus one, or nought: set by the toon renderer.</summary>
    internal Func<GameWorld, EntityId, uint>? CharacterOf { get; set; }

    /// <summary>Whether large meshes that come together are taken in over several frames, each unseen until its turn: in a
    /// headset, where a frame that is late is felt.</summary>
    internal bool SpreadsNewMeshes { get; set; }
    /// <summary>Once so many vertices are new in a frame, a spread mesh waits for the next.</summary>
    private const int NewVerticesAFrame = 20_000;
    private int _newVertices;
    /// <summary>Of a scene that is looked at ahead so many are placed before the window may have its turn.</summary>
    private const int InOneTurn = 64;

    /// <summary>A rise each time the slots are laid out again: what was kept by slot is stale.</summary>
    internal int Layout { get; private set; }
    /// <summary>The frame the instances were last gathered in.</summary>
    internal long Frame => _frame;
    /// <summary>Once the frame is gathered, the slots whose instance moved or came this frame, and those that bend.</summary>
    internal List<int> MovedThisFrame => _movedLast;
    /// <summary>The slots whose instance was shown, hidden, given another material or shadow this frame without moving.</summary>
    internal List<int> RestyledThisFrame { get; } = [];
    internal List<int> BentSlots => _bent;
    /// <summary>Lists the slots whose instance moved, came or took another shape after the frame <paramref name="since"/>, and those
    /// restyled where they stand: for what follows the scene without drawing every frame of it.</summary>
    internal void ChangedSince(long since, List<int> moved, List<int> restyled)
    {
        moved.Clear();
        restyled.Clear();
        if (since == _frame - 1)
        {
            moved.AddRange(MovedThisFrame);
            foreach (var slot in _bent)
                if (_slots[slot].ReshapedFrame == _frame) moved.Add(slot);
            foreach (var slot in _waves)
                if (_slots[slot].ReshapedFrame == _frame) moved.Add(slot);
            restyled.AddRange(RestyledThisFrame);
            return;
        }
        for (var slot = 0; slot < Count; slot++)
        {
            if (ChangedFrame(slot) > since) moved.Add(slot);
            if (_slots[slot].RestyledFrame > since) restyled.Add(slot);
        }
    }

    /// <summary>The last frame a slot's instance moved, came or took another shape.</summary>
    internal long ChangedFrame(int slot) => Math.Max(_slots[slot].MovedFrame, _slots[slot].ReshapedFrame);
    /// <summary>The frame it last got another shape or material, wherever it stands.</summary>
    internal long LooksChangedFrame(int slot) => Math.Max(_slots[slot].ReshapedFrame, _slots[slot].RestyledFrame);
    internal EntityId EntityAt(int slot) => _slots[slot].Entity;
    internal Matrix4x4 WorldAt(int slot) => _slots[slot].World;
    /// <summary>The box round what a slot draws, where it stands.</summary>
    internal PlacedBox BoxAt(int slot)
    {
        ref readonly var kept = ref _slots[slot];
        return PlacedBox.Of(kept.Bent ? kept.LocalBox : _pool.Entries[kept.Mesh]!.Mesh.LocalBox, kept.Movement?.Reach ?? 0, kept.World);
    }
    /// <summary>The mesh a slot draws; null while it has none.</summary>
    internal Mesh3D? MeshOf(int slot) => _slots[slot].Mesh < 0 ? null : _pool.Entries[_slots[slot].Mesh]!.Mesh;
    /// <summary>The place of the material a surface of a slot's mesh is drawn with.</summary>
    internal uint MaterialAt(int slot, int surface) =>
        Instances[slot].Material is not GpuConstants.NoMaterial and var worn ? worn : (uint)_pool.Entries[_slots[slot].Mesh]!.Materials[surface];
    /// <summary>Whether anything of it is another than last frame: an instance came, went, moved, took another shape or looks otherwise.</summary>
    internal bool ChangedThisFrame => Written > 0 || RestyledThisFrame.Count > 0 || BendsThisFrame || Corners.ChangedThisFrame;
    /// <summary>Whether an instance was bent this frame.</summary>
    internal bool BendsThisFrame => SkinJobs.Count > 0;
    /// <summary>The place of a slot's mesh in the pool, or below nought while it has none.</summary>
    internal int MeshAt(int slot) => _slots[slot].Mesh;

    /// <summary>The frame's instances from <paramref name="world"/>, as they stand <paramref name="alpha"/> of the way
    /// through the fixed step.</summary>
    /// <param name="seconds">The time the shaders go by.</param>
    public void Gather(GameWorld world, float alpha, float seconds = 0)
    {
        _frame++;
        (Written, _newVertices) = (0, 0);
        RestyledThisFrame.Clear();
        SkinJobs.Clear();
        BoundsJobs.Clear();
        (_maxSkinChunks, _maxBoundsChunks) = (0, 0);
        Corners.Begin();
        var transforms = world.ModuleOrAdd<Transforms3D>();
        world.TryGetModule<Deformations3D>(out var deformations);
        if (!ReferenceEquals(world, _world)) Enter(world);
        WorkInTurns.MayPause();
        foreach (var slot in _givenUp) _free.Push(slot);
        _givenUp.Clear();
        _own.Follow();
        _materials.WriteMovers();
        FindDue(world.Entities, alpha);
        FindDueBent(deformations);
        FollowMaterials();
        foreach (var slot in _waiting) Due(slot);
        for (var at = 0; at < _due.Count; at++)
        {
            if (at % InOneTurn == 0) WorkInTurns.MayPause();
            PlaceDue(_due[at], world.Entities, transforms, alpha, deformations);
        }
        _due.Clear();
        for (var at = _waiting.Count - 1; at >= 0; at--)
            if (!_slots[_waiting[at]].Waiting) _waiting.RemoveAt(at);
        Bend(deformations, HasDecals(world.Entities), seconds);
        MoveCorners(seconds);
        // By time and by where the camera stands they go; while neither does, their shadows are as they were.
        if (_materials.CutOutsMove && (seconds, Eye) != _cutOutsAt) RestyleMovingCutOuts();
        _cutOutsAt = (seconds, Eye);
        Settle();
    }

    /// <summary>The time and the camera's place that moving holes were last cut by.</summary>
    private (float Seconds, Vector3 Eye) _cutOutsAt = (float.NaN, default);

    /// <summary>Has the shadows of what is still, but whose holes move with its pictures, drawn again.</summary>
    private void RestyleMovingCutOuts()
    {
        for (var slot = 0; slot < Count; slot++)
        {
            ref readonly var gpu = ref Instances[slot];
            if (gpu.Layers == 0 || _slots[slot].Mesh < 0) continue;
            var moves = false;
            if (gpu.Material != GpuConstants.NoMaterial) moves = _materials.MovesCutOut((int)gpu.Material);
            else foreach (var material in _pool.Entries[_slots[slot].Mesh]!.Materials) moves |= _materials.MovesCutOut(material);
            if (moves) Restyle(slot);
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
    internal void OfferDrawnAfter(ITakesDrawnAfter draws)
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
        _looksChanged.Add(entity);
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

    private void Tally(ref Slot kept, GeometryPool.Entry? entry, uint flags)
    {
        if (kept.Counted != entry)
        {
            MeshletRuns += (long)(entry?.Runs ?? 0) - (kept.Counted?.Runs ?? 0);
            Drawable += (entry?.Most ?? default) - (kept.Counted?.Most ?? default);
            if (kept.Counted is { } before) _pool.Drop(before);
            if (entry is not null) entry.Users++;
            kept.Counted = entry;
        }
        var full = entry is not null && (flags & (uint)InstanceFlags.FullCorners) != 0 ? entry.Most.Vertices : 0;
        FullCorners += full - kept.FullCorners;
        kept.FullCorners = full;
    }

    /// <summary>Another world's instances from here on: every slot is laid out again.</summary>
    private void Enter(GameWorld world)
    {
        for (var slot = 0; slot < Count; slot++)
        {
            _slots[slot].Rooms?.GiveBack();
            if (_slots[slot].Counted is { } counted) _pool.Drop(counted);
        }
        Array.Clear(_slots, 0, Count);
        Array.Clear(_after);
        Array.Clear(_toon);
        Instances.Clear();
        _free.Clear();
        _givenUp.Clear();
        _waiting.Clear();
        _movedLast.Clear();
        _bent.Clear();
        _waves.Clear();
        _own.Clear();
        Corners.Clear();
        (MeshletRuns, Drawable, FullCorners) = (0, default, 0);
        Layout++;
        _world = world;
        _deformed = 0;
        _moves?.Dispose();
        _moves = new TransformChanges3D(world);
    }

    /// <summary>Lists the slots whose instance may look or stand otherwise than last frame, gives one to each instance
    /// that came, and takes back those of the instances that went.</summary>
    private void FindDue(Ecs.World entities, float alpha)
    {
        _moves!.Follow(alpha);
        WorkInTurns.MayPause();
        _meshes.Follow(entities);
        WorkInTurns.MayPause();
        _materialsOf.Follow(entities);
        _dressOf.Follow(entities);
        _valuesOf.Follow(entities);
        WorkInTurns.MayPause();
        foreach (var gone in _meshes.Gone) GiveUp(gone);
        foreach (var gone in _moves.Gone) GiveUp(gone);
        foreach (var entity in _meshes.Changed)
        {
            if (Unsafe.IsNullRef(ref entities.Find<Transform3D>(entity))) continue;
            if (SlotOf(entity) < 0) Take(entity);
            Due(SlotOf(entity));
        }
        foreach (var entity in _moves.Moved)
        {
            var slot = SlotOf(entity);
            if (slot < 0 && _meshes.Has(entity)) Due(SlotOf(Take(entity)));
            else if (slot >= 0 && _slots[slot].DueFrame != _frame)
            {
                Due(slot);
                _slots[slot].OnlyMoves = true;
            }
        }
        foreach (var entity in _materialsOf.Changed) Due(SlotOf(entity));
        foreach (var entity in _materialsOf.Gone) Due(SlotOf(entity));
        foreach (var entity in _dressOf.Changed) Due(SlotOf(entity));
        foreach (var entity in _dressOf.Gone) Due(SlotOf(entity));
        foreach (var entity in _valuesOf.Changed) Due(SlotOf(entity));
        foreach (var entity in _valuesOf.Gone) Due(SlotOf(entity));
        foreach (var entity in _looksChanged) Due(SlotOf(entity));
        _looksChanged.Clear();
        if (_lightmapsChanged || _reachesChanged)
            for (var slot = 0; slot < Count; slot++) Due(slot);
        _lightmapsChanged = _reachesChanged = false;
        FindDueCharacters();
    }

    private readonly HashSet<int> _laidOut = [], _cut = [], _movedOtherwise = [];

    /// <summary>What is drawn with a material that is drawn otherwise since last frame is placed again, and what has its holes elsewhere casts its
    /// shadow again.</summary>
    private void FollowMaterials()
    {
        _materials.FindChangedLayouts(_laidOut, _cut, _movedOtherwise);
        if (_movedOtherwise.Count > 0) Corners.Forget(_movedOtherwise);
        _pool.Leave(this, _materials, _laidOut, _movedOtherwise);
        if (_laidOut.Count + _cut.Count + _movedOtherwise.Count == 0) return;
        for (var slot = 0; slot < Count; slot++)
        {
            if (_slots[slot].Mesh < 0) continue;
            var own = Instances[slot].Material;
            if (own != GpuConstants.NoMaterial && _laidOut.Contains((int)own)) Due(slot);
            if (_movedOtherwise.Count > 0 && (own != GpuConstants.NoMaterial ? _movedOtherwise.Contains((int)own) : Array.Exists(_pool.Entries[_slots[slot].Mesh]!.Materials, _movedOtherwise.Contains))) Due(slot);
            if (own != GpuConstants.NoMaterial ? _cut.Contains((int)own) : Array.Exists(_pool.Entries[_slots[slot].Mesh]!.Materials, _cut.Contains)) Restyle(slot);
        }
    }

    /// <summary>What was first bent since last frame, or no longer is: it may have stood still all along.</summary>
    private void FindDueBent(Deformations3D? deformations)
    {
        if (deformations is null || deformations.Structure == _deformed) return;
        _deformed = deformations.Structure;
        foreach (var slot in _bent) Due(slot);
        foreach (var owner in deformations.Owners)
            if (!owner.IsNone) Due(SlotOf(owner));
    }

    /// <summary>A toon mesh that now belongs to another character: one was put on an entity above it, or taken off.</summary>
    private void FindDueCharacters()
    {
        if (CharacterOf is null) return;
        for (var word = 0; word < _toon.Length; word++)
        {
            for (var bits = _toon[word]; bits != 0; bits &= bits - 1)
            {
                var slot = word * 64 + BitOperations.TrailingZeroCount(bits);
                if ((Instances[slot].Flags & CharacterMask) != CharacterOf(_world!, _slots[slot].Entity) << CharacterShift) Due(slot);
            }
        }
    }

    private void Restyle(int slot)
    {
        _slots[slot].RestyledFrame = _frame;
        RestyledThisFrame.Add(slot);
    }

    private void Due(int slot)
    {
        if (slot < 0) return;
        ref var kept = ref _slots[slot];
        kept.OnlyMoves = false;
        if (kept.DueFrame == _frame) return;
        kept.DueFrame = _frame;
        _due.Add(slot);
    }

    /// <summary>The slot of an entity's instance; below nought while it has none.</summary>
    private int SlotOf(EntityId entity)
    {
        if (entity.Index >= (uint)_slotOf.Length) return -1;
        var slot = _slotOf[entity.Index];
        return slot < Count && _slots[slot].Entity == entity ? slot : -1;
    }

    private EntityId Take(EntityId entity)
    {
        if (!_free.TryPop(out var slot))
        {
            slot = Instances.Add(new GpuInstance());
            if (slot >= _slots.Length) Array.Resize(ref _slots, _slots.Length * 2);
            if (SlotBits.LongsFor(Count) > _after.Length)
            {
                Array.Resize(ref _after, SlotBits.LongsFor(_slots.Length));
                Array.Resize(ref _toon, SlotBits.LongsFor(_slots.Length));
            }
        }
        _slots[slot] = new Slot { Entity = entity, Mesh = NoMesh, RestyledFrame = _slots[slot].RestyledFrame };
        if (entity.Index >= (uint)_slotOf.Length) Array.Resize(ref _slotOf, (int)Math.Max(entity.Index + 1, _slotOf.Length * 2));
        _slotOf[entity.Index] = slot;
        return entity;
    }

    private void GiveUp(EntityId entity)
    {
        var slot = SlotOf(entity);
        if (slot < 0) return;
        if (_slots[slot].Bent) StopBending(slot);
        _own.LetGo(entity);
        Hide(slot, waiting: false);
        _slots[slot] = new Slot { Mesh = NoMesh, MovedFrame = _slots[slot].MovedFrame, RestyledFrame = _slots[slot].RestyledFrame };
        _givenUp.Add(slot);
    }

    private void PlaceDue(int slot, Ecs.World entities, Transforms3D transforms, float alpha, Deformations3D? deformations)
    {
        var entity = _slots[slot].Entity;
        ref var local = ref entities.Find<Transform3D>(entity);
        if (Unsafe.IsNullRef(ref local) || _slots[slot].OnlyMoves && TryMove(slot, local, transforms, alpha)) return;
        ref var instance = ref entities.Find<MeshInstance3D>(entity);
        if (Unsafe.IsNullRef(ref instance)) return;
        ref var look = ref entities.Find<Material3D>(entity);
        Place(slot, local, instance, Unsafe.IsNullRef(ref look) ? default : look.Material, ref entities.Find<SurfaceMaterials3D>(entity), ref entities.Find<MaterialValues3D>(entity), transforms, alpha,
            deformations);
    }

    /// <summary>The place of the material of each surface of a mesh where single ones are given another than the rest, all of them once they have loaded:
    /// <paramref name="given"/>'s, and else the one over the whole mesh or its own. Empty where one is over all of them, which <paramref name="over"/> then
    /// is, or none.</summary>
    private ReadOnlySpan<int> Dress(Mesh3D mesh, in SurfaceMaterials3D given, ref uint over, out bool waits)
    {
        var surfaces = mesh.Surfaces;
        if (_dress.Length < surfaces.Length) _dress = new int[surfaces.Length];
        waits = false;
        var (isDressed, isOne) = (false, true);
        for (var surface = 0; surface < surfaces.Length; surface++)
        {
            var named = given.Of(mesh.NameOf(surface));
            waits |= !named.IsNone && _resources.StateOf(named) == ResourceState.Loading;
            if (named.IsNone || _resources.Get(named) is null) _dress[surface] = over == GpuConstants.NoMaterial ? _materials.Resolve(surfaces[surface].Material).Index : (int)over;
            else (_dress[surface], isDressed) = (_materials.Resolve(named).Index, true);
            isOne &= _dress[surface] == _dress[0];
        }
        if (waits || !isDressed) return default;
        if (!isOne)
        {
            over = GpuConstants.NoMaterial;
            return _dress.AsSpan(0, surfaces.Length);
        }
        over = (uint)_dress[0];
        return default;
    }

    /// <summary>The same for a thing with values of its own: in place of each material that it wears the copy that is its own.</summary>
    /// <param name="dress">As <see cref="Dress"/> has it, with <paramref name="over"/>.</param>
    private ReadOnlySpan<int> DressOwn(EntityId thing, Mesh3D mesh, in MaterialValues3D values, ReadOnlySpan<int> dress, ref uint over, ref bool waits)
    {
        _own.Begin(thing);
        var surfaces = mesh.Surfaces;
        if (over != GpuConstants.NoMaterial) over = (uint)_own.Of(thing, (int)over, values);
        else if (surfaces.Length > 0)
        {
            if (_dress.Length < surfaces.Length) _dress = new int[surfaces.Length];
            var isOne = true;
            for (var surface = 0; surface < surfaces.Length; surface++)
            {
                // As the mesh wears no copy of what is still on its way, it is looked at again.
                waits |= dress.IsEmpty && _resources.StateOf(surfaces[surface].Material) == ResourceState.Loading;
                _dress[surface] = _own.Of(thing, dress.IsEmpty ? _materials.Resolve(surfaces[surface].Material).Index : dress[surface], values);
                isOne &= _dress[surface] == _dress[0];
            }
            dress = isOne ? default : _dress.AsSpan(0, surfaces.Length);
            if (isOne) over = (uint)_dress[0];
        }
        _own.End(thing);
        return dress;
    }

    /// <summary>Puts an instance that only moves where it is now, without looking up again what it is made of. Not for one that is not shown yet, nor
    /// for one whose shape goes by more than its place.</summary>
    private bool TryMove(int slot, in Transform3D local, Transforms3D transforms, float alpha)
    {
        ref var kept = ref _slots[slot];
        if (kept.Mesh < 0 || kept.Waiting || kept.Bent || kept.Movement is not null || !transforms.TryResolve(kept.Entity, local, alpha, out var placed)) return false;
        var matrix = placed.Matrix;
        if (matrix == kept.World) return true;
        ref var gpu = ref Instances[slot];
        const uint OfPlace = (uint)(InstanceFlags.Mirrored | InstanceFlags.EvenScale | InstanceFlags.Moves);
        (gpu.Scale, var flags) = Stand(slot, matrix, kept.World);
        gpu.Flags = gpu.Flags & ~OfPlace | (uint)flags;
        Tally(ref kept, kept.Counted, gpu.Flags);
        gpu.Sphere = WorldSphere(_pool.Entries[kept.Mesh]!.Mesh.Bounds, matrix, gpu.Scale);
        Instances.Changed(slot, 1);
        Written++;
        return true;
    }

    /// <summary>Writes where an instance that moved stands and stood, and says how its place scales it.</summary>
    private (float Scale, InstanceFlags Flags) Stand(int slot, in Matrix4x4 matrix, in Matrix4x4 previous)
    {
        ref var kept = ref _slots[slot];
        ref var gpu = ref Instances[slot];
        kept.MovedFrame = _frame;
        _movedNow.Add(slot);
        Rows(matrix, out gpu.WorldX, out gpu.WorldY, out gpu.WorldZ);
        Rows(previous, out gpu.PreviousX, out gpu.PreviousY, out gpu.PreviousZ);
        var (scale, flags) = Shape(matrix);
        if (previous != matrix) flags |= InstanceFlags.Moves;
        kept.World = matrix;
        return (scale, flags);
    }

    /// <summary>Writes a slot's instance where it is, or leaves it unseen while its mesh is not ready.</summary>
    /// <param name="surfaces">The materials given to single surfaces; a null reference where there are none.</param>
    /// <param name="values">What it alone has otherwise than its materials; a null reference for nothing.</param>
    private void Place(int slot, in Transform3D local, in MeshInstance3D instance, Handle<Material> look, ref SurfaceMaterials3D surfaces, ref MaterialValues3D values, Transforms3D transforms,
                       float alpha, Deformations3D? deformations)
    {
        ref var kept = ref _slots[slot];
        var entity = kept.Entity;
        var isGiven = false;
        if (_looks.Count > 0 && _looks.TryGetValue(entity, out var given)) (look, isGiven) = (given, true);
        ref var gpu = ref Instances[slot];
        var mesh = instance.Mesh.IsNone ? null : _resources.Get(instance.Mesh);
        if (mesh is null || !transforms.TryResolve(entity, local, alpha, out var placed))
        {
            Hide(slot, waiting: mesh is null && !instance.Mesh.IsNone);
            return;
        }
        var drawnWith = MaterialOf(look);
        var waits = false;
        var dress = isGiven || Unsafe.IsNullRef(ref surfaces) ? default : Dress(mesh, surfaces, ref drawnWith, out waits);
        if (Unsafe.IsNullRef(ref values)) _own.LetGo(entity);
        else dress = DressOwn(entity, mesh, values, dress, ref drawnWith, ref waits);
        var worn = drawnWith == GpuConstants.NoMaterial ? null : _materials.At((int)drawnWith);
        if (_pool.Find(mesh, _materials, worn, dress) is not { } entry)
        {
            if (SpreadsNewMeshes && _newVertices >= NewVerticesAFrame)
            {
                Hide(slot, waiting: true);
                return;
            }
            _newVertices += mesh.VertexCount;
            entry = _pool.Add(mesh, _materials, worn, dress);
        }
        // Until its material is loaded it shows the default one, and is looked at again.
        Wait(slot, waits || !look.IsNone && _resources.Get(look) is null);
        _after.Set(slot, entry.After.Length != 0);
        _toon.Set(slot, entry.Toon.Length != 0);
        var character = entry.Toon.Length != 0 && CharacterOf is { } characterOf ? characterOf(_world!, entity) << CharacterShift : 0;
        var matrix = placed.Matrix;
        var bent = entry.Bendable && deformations?.Find(entity) is not null;
        var moved = kept.Mesh != entry.Index || matrix != kept.World || bent != kept.Bent;
        var previous = kept.Mesh < 0 ? matrix : kept.World;
        var movement = Corners.Of(entry, drawnWith);
        InstanceFlags styled = 0;
        if (worn is { AlphaMode: AlphaMode3D.Mask }) styled |= InstanceFlags.Masked;
        if (worn is { ShowsBack: true }) styled |= InstanceFlags.BackDrawn;
        if (worn is { ShowsFront: false }) styled |= InstanceFlags.FrontHidden;
        var casts = (instance.CastShadow ? (uint)InstanceFlags.CastsShadow : 0) | (instance.GiMode == GiMode3D.Off ? (uint)InstanceFlags.NoGi : 0);
        var within = new Vector4(instance.VisibleFrom, instance.VisibleTo, 0, 0) * DrawDistance;
        if (!moved && gpu.SeenWithin == within && gpu.Layers == (instance.Visible ? instance.RenderLayers : 0) && gpu.Material == drawnWith
            && (gpu.Flags & (uint)(InstanceFlags.CastsShadow | InstanceFlags.NoGi | InstanceFlags.Masked | InstanceFlags.BackDrawn | InstanceFlags.FrontHidden)) == (casts | (uint)styled) && (gpu.Flags & CharacterMask) == character
            && kept.LightmapRevision == _lightmapRevision && kept.Movement == movement) return;
        if (!moved) Restyle(slot);
        kept.Mesh = entry.Index;
        var (scale, flags) = moved ? Stand(slot, matrix, previous) : Shape(matrix);
        flags |= styled;
        gpu.Mesh = (uint)entry.Index;
        gpu.Material = drawnWith;
        if (instance.CastShadow) flags |= InstanceFlags.CastsShadow;
        if (instance.GiMode == GiMode3D.Off) flags |= InstanceFlags.NoGi;
        gpu.Scale = scale;
        gpu.Layers = instance.Visible ? instance.RenderLayers : 0;
        gpu.SeenWithin = within;
        if (kept.Bent && (!bent || kept.BentMesh != entry)) StopBending(slot);
        if (kept.Movement != movement || bent)
        {
            StopWaving(slot);
            // It is bent anew for what moves it now.
            if (kept.Movement != movement) kept.Revision = NeverBent;
            kept.Movement = movement;
        }
        if (bent)
        {
            if (!kept.Bent) StartBending(slot, entry);
            flags |= InstanceFlags.Bent;
            gpu.Sphere = WorldSphere(Grown(kept.LocalSphere, movement), matrix, scale);
            gpu.Scale = scale * kept.Stretch;
        }
        else
        {
            gpu.Sphere = WorldSphere(Grown(mesh.Bounds, movement), matrix, scale);
            if (movement is not null) flags |= Wave(slot, movement);
            else gpu.VertexBase = gpu.PreviousVertexBase = (uint)entry.VertexBase;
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
        Tally(ref kept, entry, gpu.Flags);
        Instances.Changed(slot, 1);
        Written++;
    }

    private static Vector4 Grown(Vector4 sphere, CornerMovement? movement) => movement is null ? sphere : sphere with { W = sphere.W + movement.Reach };
    private static (Vector3 Low, Vector3 High) Grown((Vector3 Low, Vector3 High) box, float more) => (box.Low - new Vector3(more), box.High + new Vector3(more));

    /// <summary>Has a slot whose corners shaders move drawn from its copy, taken the first time, or from its mesh while it rests farther off than things
    /// are moved.</summary>
    private InstanceFlags Wave(int slot, CornerMovement movement)
    {
        ref var kept = ref _slots[slot];
        ref var gpu = ref Instances[slot];
        if (kept.WavesAt == 0)
        {
            _waves.Add(slot);
            kept.WavesAt = _waves.Count;
        }
        if (StrengthAt(movement, gpu.Sphere) <= 0)
        {
            Rest(ref kept, ref gpu);
            return 0;
        }
        kept.Moved ??= Corners.Take(movement, slot);
        (gpu.VertexBase, gpu.PreviousVertexBase, gpu.BoundsBase) = ((uint)kept.Moved.Vertices, (uint)kept.Moved.Before, kept.Moved.BoundsBase);
        return InstanceFlags.Waves;
    }

    private void Rest(ref Slot kept, ref GpuInstance gpu)
    {
        if (kept.Moved is not null) Corners.GiveBack(kept.Moved);
        kept.Moved = null;
        gpu.VertexBase = gpu.PreviousVertexBase = (uint)kept.Movement!.Entry.VertexBase;
    }

    private void StopWaving(int slot)
    {
        ref var kept = ref _slots[slot];
        if (kept.Moved is not null) Corners.GiveBack(kept.Moved);
        kept.Moved = null;
        if (kept.WavesAt == 0) return;
        // The last of them takes its place.
        var last = _waves[^1];
        _waves[kept.WavesAt - 1] = last;
        _slots[last].WavesAt = kept.WavesAt;
        _waves.RemoveAt(_waves.Count - 1);
        kept.WavesAt = 0;
    }

    /// <summary>From this share of <see cref="MovementDistance"/> on things move less and less.</summary>
    private const float FadesFrom = 0.8f;

    /// <summary>How much of the way a thing's corners go. Things that share a copy all go all of it: one more of them costs nothing.</summary>
    private float StrengthAt(CornerMovement movement, Vector4 sphere)
    {
        if (MovementDistance <= 0 || !movement.FollowsPlace) return 1;
        var share = MathF.Max(Vector3.Distance(Eye, new Vector3(sphere.X, sphere.Y, sphere.Z)) - sphere.W, 0) / MovementDistance;
        return Math.Clamp((1 - share) / (1 - FadesFrom), 0, 1);
    }

    /// <summary>Has the corners moved of what is shown and not bent.</summary>
    private void MoveCorners(float seconds)
    {
        if (_waves.Count == 0) return;
        foreach (var slot in _waves)
        {
            ref var kept = ref _slots[slot];
            ref var gpu = ref Instances[slot];
            var strength = StrengthAt(kept.Movement!, gpu.Sphere);
            if (strength <= 0 != kept.Moved is null)
            {
                gpu.Flags = gpu.Flags & ~(uint)InstanceFlags.Waves | (uint)Wave(slot, kept.Movement!);
                Tally(ref kept, kept.Counted, gpu.Flags);
                Instances.Changed(slot, 1);
            }
            if (kept.Moved is not { } copy || gpu.Layers == 0) continue;
            (copy.IsShown, copy.Strength) = (true, strength);
            copy.HasMoved |= kept.Movement!.FollowsPlace && kept.MovedFrame == _frame;
        }
        Corners.Move(_frame, seconds);
        if (!Corners.ChangedThisFrame) return;
        foreach (var slot in _waves)
            if (_slots[slot].Moved?.ChangedFrame == _frame) _slots[slot].ReshapedFrame = _frame;
    }

    private uint MaterialOf(Handle<Material> look) => look.IsNone ? GpuConstants.NoMaterial : (uint)_materials.Resolve(look).Index;

    /// <summary>Has a slot looked at again every frame, or no longer.</summary>
    private void Wait(int slot, bool waiting)
    {
        ref var kept = ref _slots[slot];
        if (waiting && !kept.Waiting) _waiting.Add(slot);
        kept.Waiting = waiting;
    }

    /// <summary>Leaves a slot unseen, looked at again every frame where it is <paramref name="waiting"/> for its
    /// mesh.</summary>
    private void Hide(int slot, bool waiting)
    {
        ref var kept = ref _slots[slot];
        Wait(slot, waiting);
        StopWaving(slot);
        kept.Movement = null;
        kept.Mesh = NoMesh;
        ref var gpu = ref Instances[slot];
        if (gpu.Layers != 0) Restyle(slot);
        _after.Set(slot, false);
        _toon.Set(slot, false);
        (gpu.Layers, gpu.Mesh) = (0, 0);
        Tally(ref kept, null, 0);
        Instances.Changed(slot, 1);
    }

    /// <summary>No slot draws or bends a mesh that leaves the pool any more.</summary>
    internal void Forget(List<GeometryPool.Entry> entries)
    {
        if (entries.Exists(entry => entry.Users > 0 || entry.Bendable))
            for (var slot = 0; slot < Count; slot++)
            {
                if (_slots[slot].BentMesh is { IsLeaving: true }) StopBending(slot);
                if (_slots[slot].Mesh >= 0 && _pool.Entries[_slots[slot].Mesh]!.IsLeaving) Hide(slot, waiting: true);
            }
        foreach (var entry in entries) Corners.Forget(entry);
    }

    /// <summary>A bent instance's own room: two copies of its vertices, its bones, its weights and its meshlets' bounds.</summary>
    private void StartBending(int slot, GeometryPool.Entry entry)
    {
        ref var kept = ref _slots[slot];
        (kept.Bent, kept.BentMesh) = (true, entry);
        var rooms = kept.Rooms ??= new GpuRooms();
        kept.Revision = NeverBent;
        kept.RegionA = rooms.Take(_pool.Vertices, entry.Mesh.VertexCount);
        kept.RegionB = rooms.Take(_pool.Vertices, entry.Mesh.VertexCount);
        kept.BoneBase = rooms.Take(Bones, Math.Max(entry.JointCount, 1));
        kept.WeightBase = rooms.Take(MorphWeights, Math.Max(entry.Mesh.MorphCount, 1));
        kept.BoundsBase = rooms.Take(Bounds, entry.MeshletCount);
        kept.LocalSphere = entry.Mesh.Bounds with { W = entry.Mesh.Bounds.W + entry.MorphReach };
        kept.LocalBox = Grown(entry.Mesh.LocalBox, entry.MorphReach);
        kept.Stretch = 1;
        _bent.Add(slot);
    }

    private void StopBending(int slot)
    {
        ref var kept = ref _slots[slot];
        (kept.Bent, kept.BentMesh) = (false, null);
        kept.Rooms!.GiveBack();
        _bent.Remove(slot);
    }

    /// <summary>The bent instances whose bones or weights were written since, or whose corners a shader moves otherwise by now: their vertices bent into the other copy,
    /// their bounds worked out again; those that stopped, their last copy made their previous too. Hidden ones are left as
    /// they are, but where a decal may be <paramref name="stamped"/> on them as they are bent.</summary>
    private void Bend(Deformations3D? deformations, bool stamped, float seconds)
    {
        foreach (var slot in _bent)
        {
            ref var kept = ref _slots[slot];
            if (kept.Mesh < 0) continue;
            var entry = _pool.Entries[kept.Mesh]!;
            var deformation = deformations?.Find(kept.Entity);
            ref var gpu = ref Instances[slot];
            var cause = kept.Movement is { } moving ? Corners.CauseOf(moving, seconds, strength: 1) : default;
            var waves = cause != kept.BentFor || kept.Movement is { FollowsPlace: true } && kept.MovedFrame == _frame;
            if (deformation is null || deformation.Revision == kept.Revision && !waves)
            {
                if (kept.ReshapedFrame == _frame - 1)
                {
                    gpu.PreviousVertexBase = gpu.VertexBase;
                    Instances.Changed(slot, 1);
                }
                continue;
            }
            if (gpu.Layers == 0 && !stamped)
            {
                // Nothing reads the vertices of what is hidden: it is bent as if for the first time once it is shown.
                kept.Revision = NeverBent;
                continue;
            }
            var first = kept.Revision == NeverBent;
            (kept.Revision, kept.BentFor) = (deformation.Revision, cause);
            kept.ReshapedFrame = _frame;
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
            _pool.Vertices.WrittenByPass(target, mesh.VertexCount);
            if (kept.Movement is { } movement) Corners.Move(movement, target, target, slot, strength: 1);
            Bounds.WrittenByPass(kept.BoundsBase, entry.MeshletCount);
            kept.LocalSphere = BentSphere(entry, deformation, boneCount, heaviest, out kept.Stretch, out kept.LocalBox);
            BoundsJobs.Add(new GpuBoundsJob
            {
                BoundsBase = unchecked((uint)(kept.BoundsBase - entry.FirstMeshlet)), FirstMeshlet = (uint)entry.FirstMeshlet,
                MeshletCount = (uint)entry.MeshletCount, BoneBase = (uint)kept.BoneBase, MorphWeight = heaviest, Reach = kept.Movement?.Reach ?? 0,
                Stretch = kept.Stretch,
            });
            _maxSkinChunks = Math.Max(_maxSkinChunks, ThreadGroups.For(mesh.VertexCount, SlotsPerChunk));
            _maxBoundsChunks = Math.Max(_maxBoundsChunks, ThreadGroups.For(entry.MeshletCount, SlotsPerChunk));
            gpu.VertexBase = (uint)target;
            gpu.PreviousVertexBase = first ? (uint)target : (uint)other;
            gpu.BoundsBase = unchecked((uint)(kept.BoundsBase - entry.FirstMeshlet));
            var (scale, _) = Shape(kept.World);
            gpu.Sphere = WorldSphere(Grown(kept.LocalSphere, kept.Movement), kept.World, scale);
            // A model's mesh may have units of its own: its node scales them and its bones, which undo the node, scale them otherwise. What is drawn
            // is as large as both together make it, and so are the errors of its levels and the texels of its pictures.
            gpu.Scale = scale * kept.Stretch;
            Instances.Changed(slot, 1);
        }
    }

    private static bool HasDecals(Ecs.World entities)
    {
        foreach (var chunk in entities.Query<Decal3D>())
            if (chunk.Entities.Length > 0) return true;
        return false;
    }

    /// <summary>A bent mesh's sphere in its own space: around each joint's vertices where the joint carries them, or the
    /// mesh's own grown by its morphs.</summary>
    /// <param name="stretch">How much longer a joint that carries vertices makes a length of the mesh, at most.</param>
    private static Vector4 BentSphere(GeometryPool.Entry entry, Deformations3D.Entry deformation, int boneCount, float heaviest, out float stretch, out (Vector3 Low, Vector3 High) box)
    {
        stretch = 1;
        box = Grown(entry.Mesh.LocalBox, entry.MorphReach * heaviest);
        if (!entry.Mesh.Skinned) return entry.Mesh.Bounds with { W = entry.Mesh.Bounds.W + entry.MorphReach * heaviest };
        var longest = 0f;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        Span<Vector4> carried = entry.JointSpheres.Length <= 256 ? stackalloc Vector4[entry.JointSpheres.Length] : new Vector4[entry.JointSpheres.Length];
        for (var joint = 0; joint < entry.JointSpheres.Length; joint++)
        {
            var sphere = entry.JointSpheres[joint];
            if (sphere.W < 0) continue;
            var bone = joint < boneCount ? deformation.Bones[joint] : Matrix4x4.Identity;
            var center = Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), bone);
            var longer = MathF.Sqrt(MathF.Max(MathF.Max(RowLength(bone, 0), RowLength(bone, 1)), RowLength(bone, 2)));
            longest = MathF.Max(longest, longer);
            var radius = sphere.W * longer;
            carried[joint] = new Vector4(center, radius);
            (low, high) = (Vector3.Min(low, center - new Vector3(radius)), Vector3.Max(high, center + new Vector3(radius)));
        }
        // Bones that leave it no size are none to divide its meshlets' radii by.
        if (longest > Least.Length) stretch = longest;
        if (low.X > high.X) return entry.Mesh.Bounds;
        box = (low, high);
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
            gpu.Flags &= ~(uint)InstanceFlags.Moves;
            Tally(ref _slots[slot], _slots[slot].Counted, gpu.Flags);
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
        Corners.Upload();
        return remade;
    }

    public void Dispose()
    {
        _moves?.Dispose();
        Instances.Dispose();
        Bones.Dispose();
        MorphWeights.Dispose();
        SkinJobs.Dispose();
        BoundsJobs.Dispose();
        Bounds.Dispose();
        Corners.Dispose();
    }
}
