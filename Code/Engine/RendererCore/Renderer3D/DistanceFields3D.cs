// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A mesh's place in the mesh field atlases, as gi-fields.fxs's MeshField has it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuMeshField
{
    /// <summary>The middle of its first voxel in the mesh's space (xyz) and a voxel's least side (w).</summary>
    public Vector4 Corner;
    /// <summary>Its first texel across the atlases (x and y times 256) and in their depth, its size (width, height times
    /// 256, depth times 65536), and where its surfaces' materials start among the fields'.</summary>
    public uint AtlasAcross, AtlasZ, Size, FirstMaterial;
    /// <summary>A voxel's sides along x, y and z, and how far inside the mesh its deepest voxel is (w, nought where it
    /// has no inside).</summary>
    public Vector4 Voxel;
}

/// <summary>An instance as the distance field composes and shades it, by its slot in the scene: the rows that take a
/// point of the world into its mesh's space, its mesh (<see cref="DistanceFields3D.NoMesh"/> when it is left out), the
/// material it draws every surface with (or none), the least of its scales, which a distance in its mesh's space
/// is at least, and the area of each part of what glows of it the probes ask for (<see cref="Glows3D"/>), nought where they
/// ask for none.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuFieldInstance
{
    public Vector4 InverseX, InverseY, InverseZ;
    public uint Mesh, Material;
    public float Scale;
    public float GlowArea;
}

/// <summary>A brick of a cascade to compose again: its place in the world's grid of that cascade's bricks, and the
/// run of instances near it in the job instances.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuFieldJob
{
    public int BrickX, BrickY, BrickZ;
    public uint Cascade, First, Count, UnusedX, UnusedY;
}

/// <summary>The distance field the light from everywhere is traced through: each unbent mesh's own field, made once on
/// the CPU (<see cref="MeshDistanceField3D"/>) and kept in two 3D atlases (the distances, and each voxel's material and
/// picture place); and the world's, in cascades of voxels round the camera, each twice the last's size, composed from
/// the instances near each brick of eight voxels a side. A cascade is kept wrapped round in its texture, so when the
/// camera moves only the bricks that came into it are composed, and when an instance moves only the bricks round
/// where it was and where it is; a frame composes so many bricks at most, the nearest cascade's first, and leaves the
/// rest for the next. Each voxel holds the distance to the nearest surface (no further than a band of voxels) and
/// which instance that surface is.</summary>
internal sealed class DistanceFields3D : IDisposable
{
    public const int Cascades = 4, Side = 128, Brick = 8, BricksAcross = Side / Brick, BricksPerCascade = BricksAcross * BricksAcross * BricksAcross;
    /// <summary>How far a cascade's distances reach, in its voxels, and the margin round a mesh's own field.</summary>
    public const float Band = Brick, MeshMargin = MeshDistanceField3D.Margin;
    public const uint NoMesh = uint.MaxValue;
    /// <summary>The most bricks composed in a frame.</summary>
    public const int MostJobs = 1024;
    /// <summary>How far, in a cascade's voxels, a thing may move before the cascades after the first are composed again round
    /// it: less than the read between their voxels blurs anyway.</summary>
    private const float UnseenDrift = 0.125f;
    /// <summary>The first cascade whose bricks round what keeps moving wait for their turn, and how many of them a frame
    /// composes in each: thousands of things are near one of its bricks, and nobody sees so far off that it is a few frames
    /// behind. What a frame does not use is saved up to so many, so that what moves once is followed at once.</summary>
    private const int FirstFollowing = 2, MostFollowedAtOnce = 256;
    private static readonly int[] FollowedAFrame = [0, 0, 8, 4];
    private const uint AtlasSide = 256, FirstAtlasDepth = 64, MostAtlasDepth = 2048;
    private const int FirstInstances = 1024, FirstJobInstances = 4096;
    private const uint JobBytes = 32, PassBytes = 256;

    private readonly Device _device;
    private readonly Pipeline _compose, _grow;
    private readonly Sampler _linear;
    private readonly ConcurrentQueue<(GeometryPool.Entry Of, MeshDistanceField3D? Field)> _made = new();
    /// <summary>By their places in the pool, the meshes a field was started for, the fields made, and the box of the
    /// atlases each took.</summary>
    private readonly List<GeometryPool.Entry?> _fieldOf = [];
    private readonly List<MeshDistanceField3D?> _fields = [];
    private readonly List<AtlasBox?> _boxes = [];
    /// <summary>Where each mesh's surfaces' materials are in <see cref="Materials"/>, and how many.</summary>
    private readonly List<(int At, int Count)> _materials = [];
    private readonly SkylinePacker3D _packer = new(AtlasSide, AtlasSide);
    private int _considered = -1, _pending;
    /// <summary>Whether the atlases were made again since the last <see cref="Update"/>.</summary>
    private bool _remadeBetween;
    private uint _atlasDepth = FirstAtlasDepth;
    private bool _warnedFull;

    // What each slot was composed as: its rows, mesh and material, whether it took part, and its box in the world.
    private Vector4[] _keptRows = new Vector4[FirstInstances * 3];
    private uint[] _keptMesh = new uint[FirstInstances], _keptMaterial = new uint[FirstInstances];
    private bool[] _keptIn = new bool[FirstInstances];
    private Vector3[] _keptLow = new Vector3[FirstInstances], _keptHigh = new Vector3[FirstInstances];
    /// <summary>By slot and cascade, the farthest a point of the slot may have moved since it was composed there; by slot, the
    /// <see cref="_follow"/> it last moved so in any, or nought; and the slots that did, until they rest.</summary>
    private float[] _drift = new float[FirstInstances * Cascades];
    private int[] _drifted = new int[FirstInstances];
    private readonly List<int> _drifting = [];
    private int _keptCount, _layout = -1;
    /// <summary>A rise each time the scene is followed, and each time a mesh's field comes or leaves; and up to where of the
    /// fields and of the scene it was followed.</summary>
    private int _follow, _fieldsRevision, _fieldsFollowed;
    private long _sceneFrame;
    private readonly List<int> _moved = [], _restyled = [], _changed = [];
    /// <summary>A bit for each slot that is drawn but left out of the field.</summary>
    private ulong[] _leftOutSlots = new ulong[SlotBits.LongsFor(FirstInstances)];

    private readonly Int3[] _origins = new Int3[Cascades];
    private bool _placed;
    private readonly bool[][] _dirty = new bool[Cascades][];
    private readonly int[] _dirtyCount = new int[Cascades];
    /// <summary>The far cascades' bricks to be composed since something moved in them, in turn from the one after the last.</summary>
    private readonly bool[][] _followed = new bool[Cascades][];
    private readonly int[] _followedCount = new int[Cascades], _followedNext = new int[Cascades], _mayFollow = new int[Cascades];
    private readonly int[][] _jobOf = new int[Cascades][];
    private readonly List<GpuFieldJob> _jobs = [];
    private readonly int[] _cascadeJobs = new int[Cascades], _cascadeFirst = new int[Cascades];
    private readonly Int3[] _jobLow = new Int3[Cascades], _jobHigh = new Int3[Cascades];
    /// <summary>Which instance is near which brick composed this frame, before each brick's are put together.</summary>
    private readonly List<(int Job, int Slot)> _assigned = [];
    private int[] _jobInstances = new int[FirstJobInstances];
    private GpuBuffer _jobBuffer, _jobInstanceBuffer;
    private readonly GpuBuffer _passes;
    private readonly uint[] _passWords = new uint[Cascades * PassBytes / sizeof(uint)];
    private uint _jobCapacity = MostJobs, _jobInstanceCapacity = FirstJobInstances;
    private float _firstVoxel = 0.125f;
    private readonly int[] _composePasses = new int[Cascades];
    private readonly GraphResource[] _gDistances = new GraphResource[Cascades], _gOwners = new GraphResource[Cascades];
    private GraphResource _gMeshDistances, _gMeshSurfaces, _gInstances, _gMeshFields, _gMaterials, _gJobs, _gJobInstances;

    private readonly record struct Int3(int X, int Y, int Z);

    /// <summary>What a voxel not yet composed holds: farther than any window.</summary>
    private static readonly Half Unbuilt = (Half)60000f;

    public DistanceFields3D(Device device, ShaderLibrary3D shaders)
    {
        _device = device;
        _compose = shaders.CreateCompute("gi-field-compose");
        _grow = shaders.CreateCompute("gi-mesh-field-grow");
        _linear = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp });
        // Far and no one's until composed: a ray through a brick not yet composed goes on as through empty air.
        var far = new Half[Side * Side * Side];
        Array.Fill(far, Unbuilt);
        var noOne = new float[Side * Side * Side];
        Array.Fill(noOne, -1f);
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            WorkInTurns.MayPause();
            Distances[cascade] = device.CreateTexture(new TextureDesc
            {
                Dimension = Dimension.D3, Width = Side, Height = Side, DepthOrLayers = Side, MipLevels = 1, Format = Format.R16Float, Usage = Usage.Sampled | Usage.Storage,
            }, MemoryMarshal.AsBytes(far.AsSpan()), $"3D distance field {cascade}");
            WorkInTurns.MayPause();
            Owners[cascade] = device.CreateTexture(new TextureDesc
            {
                Dimension = Dimension.D3, Width = Side, Height = Side, DepthOrLayers = Side, MipLevels = 1, Format = Format.R32Float, Usage = Usage.Sampled | Usage.Storage,
            }, MemoryMarshal.AsBytes(noOne.AsSpan()), $"3D distance field owners {cascade}");
            _dirty[cascade] = new bool[BricksPerCascade];
            _followed[cascade] = new bool[BricksPerCascade];
            _jobOf[cascade] = new int[BricksPerCascade];
            Array.Fill(_jobOf[cascade], -1);
        }
        WorkInTurns.MayPause();
        (MeshDistances, MeshSurfaces) = MakeAtlases(_atlasDepth);
        Instances = new GpuList<GpuFieldInstance>(device, "3D field instances", FirstInstances);
        MeshFields = new GpuList<GpuMeshField>(device, "3D mesh fields", 256);
        Materials = new GpuList<uint>(device, "3D mesh fields' materials", 256);
        Glows = new Glows3D(device);
        _jobBuffer = device.CreateBuffer(BufferKind.Storage, _jobCapacity * JobBytes, false, "3D field jobs");
        _jobInstanceBuffer = device.CreateBuffer(BufferKind.Storage, _jobInstanceCapacity * sizeof(uint), false, "3D field job instances");
        _passes = device.CreateBuffer(BufferKind.Uniform, Cascades * PassBytes, true, "3D field passes");
    }

    public Texture[] Distances { get; } = new Texture[Cascades];
    public Texture[] Owners { get; } = new Texture[Cascades];
    public Texture MeshDistances { get; private set; }
    public Texture MeshSurfaces { get; private set; }
    public Sampler Linear => _linear;
    public GpuList<GpuFieldInstance> Instances { get; }
    public GpuList<GpuMeshField> MeshFields { get; }
    /// <summary>The place in the material table of each surface's material, a mesh's one after another.</summary>
    public GpuList<uint> Materials { get; }
    /// <summary>What glows of the instances in the field.</summary>
    public Glows3D Glows { get; }
    /// <summary>Mesh fields still being made on the CPU.</summary>
    public int Pending => _pending;
    /// <summary>How many meshes' fields are not made yet: the rest of the pending ones only wait for the next frame.</summary>
    internal int BeingMade => _pending - _made.Count;
    /// <summary>Bricks composed this frame, and those still waiting.</summary>
    public int Composed => _jobs.Count;
    public int Waiting => _dirtyCount.Sum();
    /// <summary>Of those composed the ones in a cascade, and the far bricks round what moved that wait for their turn.</summary>
    internal int ComposedIn(int cascade) => _cascadeJobs[cascade];
    internal int Following => _followedCount.Sum();

    /// <summary>The box of the world round what moved, changed, came or went in the field this frame, where it was and
    /// where it is: low above high if nothing did.</summary>
    public Vector3 MovedLow { get; private set; }
    public Vector3 MovedHigh { get; private set; }

    /// <summary>The spheres in the world of what is drawn but left out of the field this frame (bent, left out of the
    /// GI, or with no field made yet), whose surfaces read the probes as the field's do.</summary>
    public ReadOnlySpan<Vector4> LeftOut => CollectionsMarshal.AsSpan(_leftOut);
    private readonly List<Vector4> _leftOut = [];

    private void Moved(Vector3 low, Vector3 high)
    {
        MovedLow = Vector3.Min(MovedLow, low);
        MovedHigh = Vector3.Max(MovedHigh, high);
    }
    /// <summary>Meshes with a field, and instances in the field, for the tests to look into; and how many times a field
    /// was halved to fit the atlas, and the fields that could not be.</summary>
    internal int MadeCount => _fields.Count(made => made is not null);
    internal int HalvedCount { get; private set; }
    internal int LeftOutCount { get; private set; }
    internal long AskedVoxels { get; private set; }
    internal long PlacedVoxels { get; private set; }
    internal long AtlasVoxels => (long)AtlasSide * AtlasSide * _atlasDepth;
    internal long PackedVoxels => _packer.Voxels;
    internal int TakenCount => _keptIn.Take(_keptCount).Count(taken => taken);
    internal long AssignedTotal, JobsTotal;
    internal ReadOnlySpan<GpuFieldJob> Jobs => CollectionsMarshal.AsSpan(_jobs);
    internal ReadOnlySpan<int> JobInstances => _jobInstances.AsSpan(0, _jobs.Count == 0 ? 0 : _assigned.Count);
    /// <summary>Whether the instance in <paramref name="slot"/> is in the field; and the place in the material table of a
    /// surface's own material, of a mesh by its place in the pool.</summary>
    internal bool Takes(int slot) => _keptIn[slot];
    internal int MaterialOf(int mesh, int surface) => _fields[mesh]!.SurfaceMaterials[surface];
    internal (Vector3 Low, Vector3 High) KeptBox(int slot) => (_keptLow[slot], _keptHigh[slot]);
    /// <summary>One over the mesh atlases' width, height and depth.</summary>
    public Vector4 AtlasScale => new(1f / AtlasSide, 1f / AtlasSide, 1f / _atlasDepth, 0);
    public GraphResource DistancesResource(int cascade) => _gDistances[cascade];
    public GraphResource OwnersResource(int cascade) => _gOwners[cascade];
    public GraphResource InstancesResource => _gInstances;
    public GraphResource MeshFieldsResource => _gMeshFields;
    public GraphResource MaterialsResource => _gMaterials;
    public GraphResource MeshSurfacesResource => _gMeshSurfaces;
    public GraphResource MeshDistancesResource => _gMeshDistances;

    /// <summary>Binds the GI block for the compose passes: set by the renderer that owns this.</summary>
    public Action<CommandList>? BindBlock;

    /// <summary>The side of a voxel of <paramref name="cascade"/>.</summary>
    public float VoxelOf(int cascade) => _firstVoxel * (1 << cascade);

    /// <summary>Where <paramref name="cascade"/>'s window of voxels begins in the world (xyz) and its voxels' side (w).</summary>
    public Vector4 CascadeCorner(int cascade)
    {
        var voxel = VoxelOf(cascade);
        var origin = _origins[cascade];
        return new Vector4(new Vector3(origin.X, origin.Y, origin.Z) * (voxel * Brick), voxel);
    }

    private (Texture Distances, Texture Surfaces) MakeAtlases(uint depth) =>
        (_device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = AtlasSide, Height = AtlasSide, DepthOrLayers = depth, MipLevels = 1, Format = Format.R16Float,
            Usage = Usage.Sampled | Usage.Storage,
        }, label: "3D mesh distance fields"),
        _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = AtlasSide, Height = AtlasSide, DepthOrLayers = depth, MipLevels = 1, Format = Format.Rgba8Unorm,
            Usage = Usage.Sampled | Usage.Storage,
        }, label: "3D mesh field surfaces"));

    /// <summary>The atlases as they were, copied on the GPU into the deeper ones made in their place, then let go.</summary>
    private void Deepen(Texture earlierDistances, Texture earlierSurfaces, uint earlierDepth)
    {
        const uint Group = 4;
        var list = new CommandList(capacity: 12);
        list.Barrier(MeshDistances, Access.Storage);
        list.Barrier(MeshSurfaces, Access.Storage);
        list.SetPipeline(_grow);
        list.SetTexture(0, earlierDistances, _linear);
        list.SetTexture(1, earlierSurfaces, _linear);
        list.SetStorageTexture(0, MeshDistances);
        list.SetStorageTexture(1, MeshSurfaces);
        list.Dispatch(AtlasSide / Group, AtlasSide / Group, earlierDepth / Group);
        list.Barrier(MeshDistances, Access.Read);
        list.Barrier(MeshSurfaces, Access.Read);
        _device.Submit(list);
        _device.Destroy(earlierDistances);
        _device.Destroy(earlierSurfaces);
    }

    /// <summary>Starts the fields of meshes new to the pool, puts in those made since, follows the instances that moved
    /// or changed, and chooses the bricks composed this frame round <paramref name="eye"/>, whose first cascade's
    /// voxels are <paramref name="firstVoxel"/> across. Returns whether a texture or buffer was made again.</summary>
    public bool Update(GpuScene scene, GeometryPool pool, MaterialTable materials, Vector3 eye, float firstVoxel)
    {
        // In this order a new mesh in the place of one that left is without a field for a frame, and so is composed anew.
        var remade = PutMadeFields(pool, Stopwatch.GetTimestamp() + PuttingTicks) | _remadeBetween;
        _remadeBetween = false;
        StartFields(pool, materials);
        var everything = scene.Layout != _layout || MathF.Abs(firstVoxel - _firstVoxel) > Least.Length;
        if (everything) (_layout, _firstVoxel, _placed) = (scene.Layout, firstVoxel, false);
        (MovedLow, MovedHigh) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        _leftOut.Clear();
        foreach (var job in _jobs) _jobOf[job.Cascade][SlotOf(new Int3(job.BrickX, job.BrickY, job.BrickZ))] = -1;
        _jobs.Clear();
        Place(eye);
        Follow(scene, everything);
        Glows.Update(this, scene, pool, materials, eye, _changed, everything: everything || WalksAll && _changed.Count > 0);
        TakeJobs();
        remade |= Instances.Upload();
        remade |= MeshFields.Upload();
        remade |= Materials.Upload();
        remade |= Glows.Parts.Upload();
        remade |= WriteJobs();
        return remade;
    }

    /// <summary>The fields of the pool's meshes, for a scene not open yet: started, and those made put in the atlases until
    /// the time <paramref name="until"/>. How many are not in yet.</summary>
    public int Ready(GeometryPool pool, MaterialTable materials, long until)
    {
        _remadeBetween |= PutMadeFields(pool, until);
        StartFields(pool, materials);
        return _pending;
    }

    private void StartFields(GeometryPool pool, MaterialTable materials)
    {
        if (_considered == pool.Revision) return;
        _considered = pool.Revision;
        for (var at = 0; at < pool.Entries.Count; at++)
        {
            if (at == _fields.Count)
            {
                _fieldOf.Add(null);
                _fields.Add(null);
                _boxes.Add(null);
                _materials.Add((0, 0));
                MeshFields.Add(new GpuMeshField());
            }
            var entry = pool.Entries[at];
            if (_fieldOf[at] == entry) continue;
            if (_boxes[at] is { } box) _packer.GiveBack(box);
            if (_fields[at] is not null) _fieldsRevision++;
            if (_materials[at].Count > 0) Materials.GiveBack(_materials[at].At, _materials[at].Count);
            (_fieldOf[at], _fields[at], _boxes[at], _materials[at]) = (entry, null, null, (0, 0));
            if (entry is null || entry.Bendable) continue;
            var mesh = entry.Mesh;
            var surfaceMaterials = new int[mesh.Surfaces.Length];
            var surfaceTwoSided = new bool[mesh.Surfaces.Length];
            for (var surface = 0; surface < surfaceMaterials.Length; surface++)
            {
                var (index, material) = materials.Resolve(mesh.Surfaces[surface].Material);
                (surfaceMaterials[surface], surfaceTwoSided[surface]) = (index, material.DoubleSided);
            }
            _pending++;
            BackgroundWork.Run(() =>
            {
                MeshDistanceField3D? field = null;
                try
                {
                    field = MeshFieldCache.FieldOf(mesh, surfaceTwoSided);
                    if (field is not null) field.SurfaceMaterials = surfaceMaterials;
                }
                finally
                {
                    _made.Enqueue((entry, field));
                }
            });
        }
    }

    /// <summary>For the tests: while set, the fields made are kept out of the atlas, as if making them were
    /// slow.</summary>
    internal bool HoldMade { get; set; }
    /// <summary>For the tests: while set, every slot is looked at each frame, as if the scene did not say which changed.</summary>
    internal bool WalksAll { get; set; }

    /// <summary>How long a frame puts fields made since into the atlases: one at least, and the rest in the next.</summary>
    private static readonly long PuttingTicks = Stopwatch.Frequency / 500;

    private bool PutMadeFields(GeometryPool pool, long until)
    {
        var remade = false;
        if (HoldMade) return remade;
        if (SceneRenderer3D.Repeatable && !_made.IsEmpty)
        {
            // Threads end in any order, and a field's place in the atlas is the order it came in: all together, by their meshes.
            if (_made.Count < _pending) return remade;
            var inOrder = _made.OrderBy(made => made.Of.Index).ToArray();
            _made.Clear();
            foreach (var made in inOrder) _made.Enqueue(made);
        }
        while (_made.TryDequeue(out var made))
        {
            _pending--;
            // The mesh may have left while its field was made.
            var mesh = made.Of.Index;
            if (made.Field is not { } field || _fieldOf[mesh] != made.Of || pool.Entries[mesh] != made.Of) continue;
            _fields[mesh] = field;
            _fieldsRevision++;
            AskedVoxels += (long)field.Width * field.Height * field.Depth;
            remade |= Allot(mesh);
            if (Stopwatch.GetTimestamp() >= until && !SceneRenderer3D.Repeatable) break;
        }
        return remade;
    }

    /// <summary>A place in the atlases for mesh <paramref name="mesh"/>'s field, and its texels written there, after
    /// which the atlas alone holds them; the atlases made deeper when it does not fit, what they hold copied on the GPU
    /// with every field where it was, and the field made coarser when they are as deep as they go.</summary>
    private bool Allot(int mesh)
    {
        MeshDistanceField3D? field = _fields[mesh]!;
        var remade = false;
        AtlasBox box;
        while (!_packer.TryPlace((uint)field.Width, (uint)field.Height, (uint)field.Depth, _atlasDepth, out box))
        {
            if (_atlasDepth >= MostAtlasDepth)
            {
                // Full as deep as it goes: the field is made coarser until it fits, and left out only where it cannot be.
                if (!_warnedFull) Log.Warning("the 3D renderer's mesh distance field atlas is full: later meshes' fields are made coarser to fit");
                _warnedFull = true;
                _fields[mesh] = field = field.Halved();
                if (field is null)
                {
                    LeftOutCount++;
                    return remade;
                }
                HalvedCount++;
                continue;
            }
            var (earlierDistances, earlierSurfaces, earlierDepth) = (MeshDistances, MeshSurfaces, _atlasDepth);
            _atlasDepth *= 2;
            (MeshDistances, MeshSurfaces) = MakeAtlases(_atlasDepth);
            Deepen(earlierDistances, earlierSurfaces, earlierDepth);
            remade = true;
        }
        _boxes[mesh] = box;
        Write(mesh, box);
        return remade;
    }

    private void Write(int mesh, in AtlasBox place)
    {
        var field = _fields[mesh]!;
        PlacedVoxels += (long)field.Width * field.Height * field.Depth;
        var region = new TextureRegion(0, place.X, place.Y, place.Z, (uint)field.Width, (uint)field.Height, (uint)field.Depth);
        _device.WriteTexture(MeshDistances, MemoryMarshal.AsBytes(field.Distances.AsSpan()), region);
        _device.WriteTexture(MeshSurfaces, MemoryMarshal.AsBytes(field.Surfaces.AsSpan()), region);
        var count = Math.Min(field.SurfaceMaterials.Length, MeshDistanceField3D.MostSurfaces);
        var first = Materials.Reserve(count);
        for (var surface = 0; surface < count; surface++) Materials[first + surface] = (uint)field.SurfaceMaterials[surface];
        _materials[mesh] = (first, count);
        MeshFields.Set(mesh, new GpuMeshField
        {
            Corner = new Vector4(field.Corner, MathF.Min(field.Voxel.X, MathF.Min(field.Voxel.Y, field.Voxel.Z))),
            AtlasAcross = place.X | place.Y << 8, AtlasZ = place.Z, FirstMaterial = (uint)first,
            Size = (uint)field.Width | (uint)field.Height << 8 | (uint)field.Depth << 16, Voxel = new Vector4(field.Voxel, field.Deepest),
        });
        field.LetGo();
    }

    /// <summary>Each cascade's window of bricks round the eye; the bricks that came into a window since last frame are
    /// to be composed.</summary>
    private void Place(Vector3 eye)
    {
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            var brick = VoxelOf(cascade) * Brick;
            var origin = new Int3((int)MathF.Floor(eye.X / brick) - BricksAcross / 2, (int)MathF.Floor(eye.Y / brick) - BricksAcross / 2,
                (int)MathF.Floor(eye.Z / brick) - BricksAcross / 2);
            var before = _origins[cascade];
            _origins[cascade] = origin;
            if (_placed && origin == before) continue;
            for (var z = 0; z < BricksAcross; z++)
                for (var y = 0; y < BricksAcross; y++)
                    for (var x = 0; x < BricksAcross; x++)
                    {
                        var world = new Int3(origin.X + x, origin.Y + y, origin.Z + z);
                        if (!_placed || !Inside(world, before)) Dirty(cascade, world);
                    }
        }
        _placed = true;
    }

    private static bool Inside(Int3 brick, Int3 origin) =>
        brick.X >= origin.X && brick.Y >= origin.Y && brick.Z >= origin.Z
        && brick.X < origin.X + BricksAcross && brick.Y < origin.Y + BricksAcross && brick.Z < origin.Z + BricksAcross;

    private static int SlotOf(Int3 brick) => ((brick.Z & (BricksAcross - 1)) * BricksAcross + (brick.Y & (BricksAcross - 1))) * BricksAcross + (brick.X & (BricksAcross - 1));

    /// <summary>The brick of the cascade's window whose wrapped place is <paramref name="slot"/>.</summary>
    private Int3 BrickAt(int cascade, int slot)
    {
        var origin = _origins[cascade];
        static int Along(int origin, int wrapped) => origin + ((wrapped - origin) & (BricksAcross - 1));
        return new Int3(Along(origin.X, slot % BricksAcross), Along(origin.Y, slot / BricksAcross % BricksAcross), Along(origin.Z, slot / (BricksAcross * BricksAcross)));
    }

    private void Dirty(int cascade, Int3 brick)
    {
        ref var dirty = ref _dirty[cascade][SlotOf(brick)];
        if (dirty) return;
        dirty = true;
        _dirtyCount[cascade]++;
    }

    /// <summary>The bricks of a cascade's window within a band of a box of the world: at once, or in their turn in a far
    /// cascade where something only moved.</summary>
    private void DirtyBox(int cascade, Vector3 low, Vector3 high, bool moved = false)
    {
        moved &= cascade >= FirstFollowing;
        ref var count = ref (moved ? _followedCount : _dirtyCount)[cascade];
        if (count == BricksPerCascade) return;
        var (from, to) = BricksOver(cascade, low, high);
        // A level opened brings hundreds of boxes over most of the window, so its rows are gone along.
        var dirty = (moved ? _followed : _dirty)[cascade];
        var added = 0;
        for (var z = from.Z; z <= to.Z; z++)
            for (var y = from.Y; y <= to.Y; y++)
            {
                var row = dirty.AsSpan(SlotOf(new Int3(0, y, z)), BricksAcross);
                for (var x = from.X; x <= to.X; x++)
                {
                    ref var brick = ref row[x & (BricksAcross - 1)];
                    if (brick) continue;
                    brick = true;
                    added++;
                }
            }
        count += added;
    }

    /// <summary>The bricks round where an instance is composed, in every cascade: no farther from where it was last than
    /// it drifted since.</summary>
    private void DirtyKept(int slot, bool moved = false)
    {
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            ref var drift = ref _drift[slot * Cascades + cascade];
            DirtyBox(cascade, _keptLow[slot] - new Vector3(drift), _keptHigh[slot] + new Vector3(drift), moved);
            drift = 0;
        }
        _drifted[slot] = 0;
    }

    /// <summary>An instance that moved from its kept box to another, no point of it farther than
    /// <paramref name="moved"/>: composed again in the cascades it has moved far enough to be seen in.</summary>
    private void DirtyMoved(int slot, Vector3 low, Vector3 high, float moved)
    {
        var drifted = _drifted[slot] != 0;
        _drifted[slot] = 0;
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            ref var drift = ref _drift[slot * Cascades + cascade];
            if (cascade > 0 && drift + moved <= UnseenDrift * VoxelOf(cascade))
            {
                drift += moved;
                _drifted[slot] = _follow;
                continue;
            }
            DirtyBox(cascade, _keptLow[slot] - new Vector3(drift), _keptHigh[slot] + new Vector3(drift), moved: true);
            DirtyBox(cascade, low, high, moved: true);
            drift = 0;
        }
        if (_drifted[slot] != 0 && !drifted) _drifting.Add(slot);
    }

    /// <summary>The bricks of a cascade's window a box reaches, its band round it and all.</summary>
    private (Int3 From, Int3 To) BricksOver(int cascade, Vector3 low, Vector3 high)
    {
        var voxel = VoxelOf(cascade);
        var brick = voxel * Brick;
        var band = voxel * Band;
        var origin = _origins[cascade];
        static int Floor(float value) => (int)MathF.Max(MathF.Min(MathF.Floor(value), int.MaxValue / 2), int.MinValue / 2);
        var from = new Int3(Math.Max(Floor((low.X - band) / brick), origin.X), Math.Max(Floor((low.Y - band) / brick), origin.Y),
            Math.Max(Floor((low.Z - band) / brick), origin.Z));
        var to = new Int3(Math.Min(Floor((high.X + band) / brick), origin.X + BricksAcross - 1),
            Math.Min(Floor((high.Y + band) / brick), origin.Y + BricksAcross - 1), Math.Min(Floor((high.Z + band) / brick), origin.Z + BricksAcross - 1));
        return (from, to);
    }

    /// <summary>Has the bricks round what moved, changed, came or went composed again, where it was and where it is. Only the
    /// slots the scene says changed are looked at, but for all of them once meshes' fields came or left, as nothing of the
    /// scene tells of that.</summary>
    private void Follow(GpuScene scene, bool everything)
    {
        _follow++;
        _changed.Clear();
        var count = scene.Count;
        Grow(count);
        if (everything || _fieldsFollowed != _fieldsRevision || WalksAll)
        {
            // Fewer than before only comes with everything.
            for (var slot = count; slot < _keptCount; slot++) Leave(slot);
            for (var slot = 0; slot < count; slot++) FollowSlot(scene, slot, everything);
        }
        else
        {
            scene.ChangedSince(_sceneFrame, _moved, _restyled);
            foreach (var slot in _moved) FollowSlot(scene, slot, everything: false);
            foreach (var slot in _restyled) FollowSlot(scene, slot, everything: false);
        }
        (_keptCount, _fieldsFollowed, _sceneFrame) = (count, _fieldsRevision, scene.Frame);
        // Come to rest, a thing is composed where it is.
        for (var at = _drifting.Count - 1; at >= 0; at--)
        {
            var slot = _drifting[at];
            if (_drifted[slot] == _follow) continue;
            if (_drifted[slot] != 0) DirtyKept(slot, moved: true);
            _drifting.RemoveAt(at);
        }
        foreach (var slot in _leftOutSlots.On()) _leftOut.Add(scene.Instances[slot].Sphere);
    }

    /// <summary>A slot nothing is in any more.</summary>
    private void Leave(int slot)
    {
        _leftOutSlots.Set(slot, false);
        if (_keptIn[slot]) DirtyKept(slot);
        _keptIn[slot] = false;
    }

    /// <summary>A slot against what it was composed as. Looked at a second time it is as it was left the first.</summary>
    private void FollowSlot(GpuScene scene, int slot, bool everything)
    {
        ref var gpu = ref scene.Instances[slot];
        var mesh = gpu.Mesh;
        var taking = gpu.Layers != 0 && (gpu.Flags & (uint)(InstanceFlags.Bent | InstanceFlags.NoGi)) == 0 && mesh < _fields.Count && _fields[(int)mesh] is not null;
        _leftOutSlots.Set(slot, gpu.Layers != 0 && !taking);
        if (!taking && !_keptIn[slot]) return;
        var onlyMoved = !everything && taking && _keptIn[slot] && mesh == _keptMesh[slot] && gpu.Material == _keptMaterial[slot];
        if (onlyMoved && gpu.WorldX == _keptRows[slot * 3] && gpu.WorldY == _keptRows[slot * 3 + 1] && gpu.WorldZ == _keptRows[slot * 3 + 2]) return;
        _changed.Add(slot);
        var was = MatrixOf(_keptRows[slot * 3], _keptRows[slot * 3 + 1], _keptRows[slot * 3 + 2]);
        if (_keptIn[slot] && !onlyMoved) DirtyKept(slot);
        // All of it placed again is no move: what was there is where it was.
        if (_keptIn[slot] && !everything) Moved(_keptLow[slot], _keptHigh[slot]);
        (_keptRows[slot * 3], _keptRows[slot * 3 + 1], _keptRows[slot * 3 + 2]) = (gpu.WorldX, gpu.WorldY, gpu.WorldZ);
        (_keptMesh[slot], _keptMaterial[slot], _keptIn[slot]) = (mesh, gpu.Material, taking);
        if (!taking)
        {
            Instances.Set(slot, new GpuFieldInstance { Mesh = NoMesh });
            return;
        }
        var world = MatrixOf(gpu.WorldX, gpu.WorldY, gpu.WorldZ);
        Matrix4x4.Invert(world, out var inverse);
        GpuScene.Rows(inverse, out var inverseX, out var inverseY, out var inverseZ);
        var least = MathF.Min(new Vector3(world.M11, world.M12, world.M13).Length(),
            MathF.Min(new Vector3(world.M21, world.M22, world.M23).Length(), new Vector3(world.M31, world.M32, world.M33).Length()));
        Instances.Set(slot, new GpuFieldInstance { InverseX = inverseX, InverseY = inverseY, InverseZ = inverseZ, Mesh = mesh, Material = gpu.Material, Scale = least });
        var field = _fields[(int)mesh]!;
        var size = new Vector3(field.Width - 1, field.Height - 1, field.Depth - 1) * field.Voxel;
        var (low, high) = WorldBox(world, field.Corner, field.Corner + size);
        if (onlyMoved)
        {
            // How far its points moved is as a box of the mesh's space placed by the difference of the two.
            var (from, to) = WorldBox(world - was, field.Corner, field.Corner + size);
            DirtyMoved(slot, low, high, Vector3.Max(Vector3.Abs(from), Vector3.Abs(to)).Length());
        }
        (_keptLow[slot], _keptHigh[slot]) = (low, high);
        if (!onlyMoved) DirtyKept(slot);
        if (!everything) Moved(low, high);
    }

    private void Grow(int count)
    {
        if (count > _keptIn.Length)
        {
            var size = Math.Max(count, _keptIn.Length * 2);
            Array.Resize(ref _keptRows, size * 3);
            Array.Resize(ref _keptMesh, size);
            Array.Resize(ref _keptMaterial, size);
            Array.Resize(ref _keptIn, size);
            Array.Resize(ref _keptLow, size);
            Array.Resize(ref _keptHigh, size);
            Array.Resize(ref _drift, size * Cascades);
            Array.Resize(ref _drifted, size);
            Array.Resize(ref _leftOutSlots, SlotBits.LongsFor(size));
        }
        if (Instances.Count < count) Instances.Reserve(count - Instances.Count);
    }

    /// <summary>A row-vector matrix whose x, y and z rows (as the shaders read them) are these.</summary>
    internal static Matrix4x4 MatrixOf(Vector4 x, Vector4 y, Vector4 z) =>
        new(x.X, y.X, z.X, 0, x.Y, y.Y, z.Y, 0, x.Z, y.Z, z.Z, 0, x.W, y.W, z.W, 1);

    /// <summary>A box of a mesh's space, from <paramref name="low"/> to <paramref name="high"/>, as a box of the world.</summary>
    internal static (Vector3 Low, Vector3 High) WorldBox(in Matrix4x4 world, Vector3 low, Vector3 high)
    {
        var middle = Vector3.Transform((low + high) / 2, world);
        var half = (high - low) / 2;
        var reach = new Vector3(
            MathF.Abs(world.M11) * half.X + MathF.Abs(world.M21) * half.Y + MathF.Abs(world.M31) * half.Z,
            MathF.Abs(world.M12) * half.X + MathF.Abs(world.M22) * half.Y + MathF.Abs(world.M32) * half.Z,
            MathF.Abs(world.M13) * half.X + MathF.Abs(world.M23) * half.Y + MathF.Abs(world.M33) * half.Z);
        return (middle - reach, middle + reach);
    }

    /// <summary>This frame's bricks: the waiting ones, the nearest cascade's first, so many at most, and a few of the far
    /// ones round what moves.</summary>
    private void TakeJobs()
    {
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            _cascadeFirst[cascade] = _jobs.Count;
            _jobLow[cascade] = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
            _jobHigh[cascade] = new Int3(int.MinValue, int.MinValue, int.MinValue);
            var dirty = _dirty[cascade];
            for (var slot = 0; slot < BricksPerCascade && _dirtyCount[cascade] > 0 && _jobs.Count < MostJobs; slot++)
            {
                if (!dirty[slot]) continue;
                dirty[slot] = false;
                _dirtyCount[cascade]--;
                TakeJob(cascade, slot);
            }
            var followed = _followed[cascade];
            _mayFollow[cascade] = Math.Min(_mayFollow[cascade] + FollowedAFrame[cascade], MostFollowedAtOnce);
            var last = Math.Min(_jobs.Count + _mayFollow[cascade], MostJobs);
            for (var step = 0; step < BricksPerCascade && _followedCount[cascade] > 0 && _jobs.Count < last; step++)
            {
                var slot = _followedNext[cascade];
                _followedNext[cascade] = (slot + 1) % BricksPerCascade;
                if (!followed[slot]) continue;
                TakeJob(cascade, slot);
                _mayFollow[cascade]--;
            }
            _cascadeJobs[cascade] = _jobs.Count - _cascadeFirst[cascade];
        }
    }

    private void TakeJob(int cascade, int slot)
    {
        if (_followed[cascade][slot])
        {
            _followed[cascade][slot] = false;
            _followedCount[cascade]--;
        }
        var brick = BrickAt(cascade, slot);
        _jobOf[cascade][slot] = _jobs.Count;
        _jobs.Add(new GpuFieldJob { BrickX = brick.X, BrickY = brick.Y, BrickZ = brick.Z, Cascade = (uint)cascade });
        _jobLow[cascade] = new Int3(Math.Min(_jobLow[cascade].X, brick.X), Math.Min(_jobLow[cascade].Y, brick.Y), Math.Min(_jobLow[cascade].Z, brick.Z));
        _jobHigh[cascade] = new Int3(Math.Max(_jobHigh[cascade].X, brick.X), Math.Max(_jobHigh[cascade].Y, brick.Y), Math.Max(_jobHigh[cascade].Z, brick.Z));
    }

    /// <summary>Each brick's instances, those whose box and band reach it, in runs: found once, then placed. An instance
    /// covering fewer bricks than its cascade has jobs looks its bricks up; else it tests each job.</summary>
    private bool WriteJobs()
    {
        if (_jobs.Count == 0) return false;
        var jobs = CollectionsMarshal.AsSpan(_jobs);
        _assigned.Clear();
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            if (_cascadeJobs[cascade] == 0) continue;
            var (reachLow, reachHigh) = JobsReach(cascade);
            for (var slot = 0; slot < _keptCount; slot++)
            {
                // Nearly every instance is far from the bricks composed: that costs less to see than which bricks it is in.
                if (!_keptIn[slot] || Vector3.GreaterThanAny(_keptLow[slot], reachHigh) || Vector3.LessThanAny(_keptHigh[slot], reachLow)) continue;
                var (from, to) = BricksOver(cascade, _keptLow[slot], _keptHigh[slot]);
                from = new Int3(Math.Max(from.X, _jobLow[cascade].X), Math.Max(from.Y, _jobLow[cascade].Y), Math.Max(from.Z, _jobLow[cascade].Z));
                to = new Int3(Math.Min(to.X, _jobHigh[cascade].X), Math.Min(to.Y, _jobHigh[cascade].Y), Math.Min(to.Z, _jobHigh[cascade].Z));
                if (from.X > to.X || from.Y > to.Y || from.Z > to.Z) continue;
                var covered = (long)(to.X - from.X + 1) * (to.Y - from.Y + 1) * (to.Z - from.Z + 1);
                if (covered <= _cascadeJobs[cascade])
                {
                    for (var z = from.Z; z <= to.Z; z++)
                        for (var y = from.Y; y <= to.Y; y++)
                            for (var x = from.X; x <= to.X; x++)
                            {
                                var job = _jobOf[cascade][SlotOf(new Int3(x, y, z))];
                                if (job >= 0) Assign(jobs, job, slot);
                            }
                    continue;
                }
                for (var job = _cascadeFirst[cascade]; job < _cascadeFirst[cascade] + _cascadeJobs[cascade]; job++)
                {
                    ref var brick = ref jobs[job];
                    if (brick.BrickX >= from.X && brick.BrickX <= to.X && brick.BrickY >= from.Y && brick.BrickY <= to.Y
                        && brick.BrickZ >= from.Z && brick.BrickZ <= to.Z) Assign(jobs, job, slot);
                }
            }
        }
        if (_assigned.Count > _jobInstances.Length) Array.Resize(ref _jobInstances, Math.Max(_assigned.Count, _jobInstances.Length * 2));
        var total = 0u;
        foreach (ref var job in jobs) (job.First, total, job.Count) = (total, total + job.Count, 0);
        foreach (var (job, slot) in _assigned) _jobInstances[jobs[job].First + jobs[job].Count++] = slot;
        var remade = false;
        var instanceCount = _assigned.Count;
        AssignedTotal += instanceCount;
        JobsTotal += jobs.Length;
        if ((uint)instanceCount > _jobInstanceCapacity)
        {
            _device.Destroy(_jobInstanceBuffer);
            _jobInstanceCapacity = Math.Max((uint)instanceCount, _jobInstanceCapacity * 2);
            _jobInstanceBuffer = _device.CreateBuffer(BufferKind.Storage, _jobInstanceCapacity * sizeof(uint), false, "3D field job instances");
            remade = true;
        }
        _device.UpdateBuffer<GpuFieldJob>(_jobBuffer, 0, jobs);
        if (instanceCount > 0) _device.UpdateBuffer<int>(_jobInstanceBuffer, 0, _jobInstances.AsSpan(0, instanceCount));
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            var at = cascade * (int)PassBytes / sizeof(uint);
            (_passWords[at], _passWords[at + 1], _passWords[at + 2]) = ((uint)_cascadeFirst[cascade], (uint)_cascadeJobs[cascade], (uint)cascade);
        }
        _device.UpdateBuffer<uint>(_passes, 0, _passWords);
        return remade;
    }

    private void Assign(Span<GpuFieldJob> jobs, int job, int slot)
    {
        jobs[job].Count++;
        _assigned.Add((job, slot));
    }

    /// <summary>The box of the world an instance's own must meet to be in or beside any brick composed of a cascade, a voxel
    /// wider than it need be, for the rounding.</summary>
    private (Vector3 Low, Vector3 High) JobsReach(int cascade)
    {
        var (low, high) = (_jobLow[cascade], _jobHigh[cascade]);
        var voxel = VoxelOf(cascade);
        var beside = new Vector3(voxel * (Band + 1));
        return (new Vector3(low.X, low.Y, low.Z) * (voxel * Brick) - beside, new Vector3(high.X + 1, high.Y + 1, high.Z + 1) * (voxel * Brick) + beside);
    }

    public void Build(RenderGraph graph)
    {
        _gMeshDistances = graph.Import(MeshDistances, "mesh distance fields");
        _gMeshSurfaces = graph.Import(MeshSurfaces, "mesh field surfaces");
        _gInstances = graph.Import(Instances.Buffer, "field instances");
        _gMeshFields = graph.Import(MeshFields.Buffer, "mesh fields");
        _gMaterials = graph.Import(Materials.Buffer, "mesh fields' materials");
        _gJobs = graph.Import(_jobBuffer, "field jobs");
        _gJobInstances = graph.Import(_jobInstanceBuffer, "field job instances");
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            _gDistances[cascade] = graph.Import(Distances[cascade], $"distance field {cascade}", storage: true);
            _gOwners[cascade] = graph.Import(Owners[cascade], $"distance field owners {cascade}", storage: true);
            var at = cascade;
            _composePasses[cascade] = graph.AddPass($"compose distance field {cascade}", list => Compose(list, at))
                .Binds(_gJobs).Binds(_gJobInstances).Binds(_gInstances).Binds(_gMeshFields).Reads(_gMeshDistances)
                .Writes(_gDistances[cascade]).Writes(_gOwners[cascade]).Index;
        }
    }

    /// <summary>The buffers and atlases made again this frame, put in the graph's place of the old.</summary>
    public void Reimport(RenderGraph graph)
    {
        graph.Replace(_gMeshDistances, MeshDistances);
        graph.Replace(_gMeshSurfaces, MeshSurfaces);
        graph.Replace(_gInstances, Instances.Buffer);
        graph.Replace(_gMeshFields, MeshFields.Buffer);
        graph.Replace(_gMaterials, Materials.Buffer);
        graph.Replace(_gJobs, _jobBuffer);
        graph.Replace(_gJobInstances, _jobInstanceBuffer);
    }

    public void Enable(RenderGraph graph, bool on)
    {
        for (var cascade = 0; cascade < Cascades; cascade++) graph.SetEnabled(_composePasses[cascade], on && _cascadeJobs[cascade] > 0);
    }

    private void Compose(CommandList list, int cascade)
    {
        list.SetPipeline(_compose);
        BindBlock?.Invoke(list);
        list.SetUniformBuffer(1, _passes, (uint)cascade * PassBytes, PassBytes);
        list.SetStorageBuffer(0, _jobBuffer);
        list.SetStorageBuffer(1, _jobInstanceBuffer);
        list.SetStorageBuffer(2, Instances.Buffer);
        list.SetStorageBuffer(3, MeshFields.Buffer);
        list.SetTexture(0, MeshDistances, _linear);
        list.SetStorageTexture(0, Distances[cascade]);
        list.SetStorageTexture(1, Owners[cascade]);
        list.Dispatch((uint)_cascadeJobs[cascade]);
    }

    public void Dispose()
    {
        _device.Destroy(_compose);
        _device.Destroy(_grow);
        _device.Destroy(_linear);
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            _device.Destroy(Distances[cascade]);
            _device.Destroy(Owners[cascade]);
        }
        _device.Destroy(MeshDistances);
        _device.Destroy(MeshSurfaces);
        _device.Destroy(_jobBuffer);
        _device.Destroy(_jobInstanceBuffer);
        _device.Destroy(_passes);
        Instances.Dispose();
        MeshFields.Dispose();
        Materials.Dispose();
        Glows.Dispose();
    }

    /// <summary>Boxes placed in a 3D atlas of a fixed width and height over a grid of columns, each box where the
    /// columns under its footprint are lowest and those columns then as deep as its back: a shallow box beside deep
    /// ones leaves no slab of room behind it unused, as rows and slabs would.</summary>
    /// <summary>A box of the atlases a field was given, in texels.</summary>
    private readonly record struct AtlasBox(uint X, uint Y, uint Z, uint Width, uint Height, uint Depth);

    private sealed class SkylinePacker3D(uint width, uint height)
    {
        /// <summary>A column's side, in texels.</summary>
        private const uint Cell = 4;
        private readonly uint _across = width / Cell, _down = height / Cell;
        private readonly uint[] _backs = new uint[width / Cell * (height / Cell)];
        /// <summary>Boxes given back that others still lie in front of.</summary>
        private readonly List<AtlasBox> _free = [];
        /// <summary>What lies before the columns' ends, taken or not.</summary>
        public long Voxels => _backs.Sum(back => (long)back) * Cell * Cell;

        /// <summary>The box is free again: its columns end where it began if nothing lies in front of it, and so do
        /// those of the free boxes behind it.</summary>
        public void GiveBack(AtlasBox box)
        {
            _free.Add(box);
            for (var at = _free.Count - 1; at >= 0; at--)
            {
                var free = _free[at];
                if (Farthest(free) > free.Z + free.Depth) continue;
                SetBacks(free, free.Z);
                _free.RemoveAt(at);
                at = _free.Count;
            }
        }

        private uint Farthest(in AtlasBox box)
        {
            var farthest = 0u;
            for (var row = box.Y / Cell; row * Cell < box.Y + box.Height; row++)
                for (var column = box.X / Cell; column * Cell < box.X + box.Width; column++)
                    farthest = Math.Max(farthest, _backs[row * _across + column]);
            return farthest;
        }

        private void SetBacks(in AtlasBox box, uint back)
        {
            for (var row = box.Y / Cell; row * Cell < box.Y + box.Height; row++)
                for (var column = box.X / Cell; column * Cell < box.X + box.Width; column++)
                    _backs[row * _across + column] = back;
        }

        public bool TryPlace(uint boxWidth, uint boxHeight, uint boxDepth, uint depth, out AtlasBox place)
        {
            var free = _free.FindIndex(box => box.Width >= boxWidth && box.Height >= boxHeight && box.Depth >= boxDepth);
            place = free < 0 ? default : _free[free];
            if (free >= 0)
            {
                _free.RemoveAt(free);
                return true;
            }
            var (cellsAcross, cellsDown) = (ThreadGroups.For(boxWidth, Cell), ThreadGroups.For(boxHeight, Cell));
            if (cellsAcross > _across || cellsDown > _down) return false;
            var (lowest, lowestX, lowestY) = (uint.MaxValue, 0u, 0u);
            for (var y = 0u; y + cellsDown <= _down; y++)
                for (var x = 0u; x + cellsAcross <= _across; x++)
                {
                    var back = 0u;
                    for (var row = y; row < y + cellsDown && back < lowest; row++)
                        for (var column = x; column < x + cellsAcross && back < lowest; column++)
                            back = Math.Max(back, _backs[row * _across + column]);
                    if (back < lowest) (lowest, lowestX, lowestY) = (back, x, y);
                }
            if (lowest + boxDepth > depth) return false;
            place = new AtlasBox(lowestX * Cell, lowestY * Cell, lowest, boxWidth, boxHeight, boxDepth);
            SetBacks(place, lowest + boxDepth);
            return true;
        }
    }
}
