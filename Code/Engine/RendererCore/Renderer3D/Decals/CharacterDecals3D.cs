// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The decals laid on bent meshes, which a box or mesh decal would slide over as they move. A decal meant for
/// characters (<see cref="Decal3D.OnCharacters"/>) is stamped once, the first frame it is gathered, onto each bent
/// instance its box reaches: into a sheet for each material it falls on, three layers of a texture array in the space
/// of the material's pictures (decal-stamp-draw.fxs lays them out), which the lit passes read wherever the mesh bends
/// after. The instance's flags, and so its material words, name its sheets' slot; rows of the lights texture after the
/// box decals' list each slot's sheets and each stamp's fade (decals.fxs reads them). A stamp fades as its decal does
/// and goes with it; a sheet whose stamps are all gone, or whose instance is, is given back. A decal moved after it was
/// stamped is not stamped again. Nothing is allocated a frame once the lists are as long as the most a frame has
/// had.</summary>
internal sealed class CharacterDecals3D : IDisposable
{
    public const int UsualSide = 512, LeastSide = 64, MostSide = 4096;
    private const int LayersPerSheet = 3;
    public const Format SheetFormat = Format.Rgba8Unorm;
    /// <summary>Where a bent instance's flags, and so its material words, say it takes no decals laid over the frame,
    /// and name its sheets' slot plus one (types.fxs).</summary>
    public const uint NoLaidDecals = 1u << 16;
    private const int SlotShift = 17;
    /// <summary>The most slots (seven bits, nought for none) and sheets a slot: a slot's sixteen texels in the lights
    /// texture hold how many it has, then each one's material and sheet.</summary>
    private const int MostSlots = 127, SlotTexels = 16, SheetsPerSlot = SlotTexels - 1;
    private const uint SlotBits = NoLaidDecals | ((uint)MostSlots << SlotShift);
    /// <summary>The most sheets: an array has at most 2048 layers.</summary>
    private const int MostSheets = 2048 / LayersPerSheet;
    /// <summary>Stamps a sheet numbers before it is full; a texel numbered nought has none.</summary>
    private const int StampsPerSheet = 256, MostStampNumber = StampsPerSheet - 1;
    private const int FloatsPerTexel = 4, RowTexels = DecalList3D.DecalsPerRow * DecalList3D.TexelsPerDecal;
    private const int SlotRowTexels = (MostSlots + 1) * SlotTexels;
    private const int FadesPerRow = RowTexels * FloatsPerTexel, SheetsPerRow = FadesPerRow / StampsPerSheet;
    private const uint DrawSlot = 3, DrawBytes = 256, CopySlot = 0;
    private static readonly uint VertexStride = (uint)Unsafe.SizeOf<GpuVertex>();
    private const int BlocksPerStamp = 3, FirstSheets = 4, FirstStamps = 16, FirstEntities = 64;
    private const float NoPicture = -1;
    /// <summary>The pool's vertices as the bend leaves them: the place, the folded normal and the picture's place.</summary>
    private static readonly VertexAttribute[] Attributes =
        [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.UInt, 12), new(2, VertexFormat.Float2, 16)];
    /// <summary>Each layer as no stamp has touched it: no colour laid, all of it left; nothing laid, no stamp; all of
    /// the surface left.</summary>
    private static readonly Color4[] Untouched = [new(0, 0, 0, 1), new(0, 0, 0, 0), new(1, 1, 1, 1)];
    /// <summary>The colour laid over layer 0; layers 1 and 2 scaled by what the stamp leaves, keeping their alpha; what
    /// it lays added to layer 1, its number written over the alpha.</summary>
    private static readonly BlendState LaysColour = new(true, BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOp.Add, BlendFactor.Zero,
        BlendFactor.OneMinusSrcAlpha, BlendOp.Add);
    private static readonly BlendState Scales = new(true, BlendFactor.Zero, BlendFactor.SrcColor, BlendOp.Add, BlendFactor.Zero, BlendFactor.One,
        BlendOp.Add);
    private static readonly BlendState Adds = new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.One, BlendFactor.Zero, BlendOp.Add);

    /// <summary>A stamp's draws, as decal-stamp-draw.fxs numbers them.</summary>
    private enum Kind { LaysColour, Scales, Adds }

    [StructLayout(LayoutKind.Sequential)]
    private struct StampBlock
    {
        public Vector4 WorldX, WorldY, WorldZ, BoxX, BoxY, BoxZ, Colour, Pictures, Numbers, Blends, Fades;
    }

    /// <summary>A stamp drawn this frame: the sheet, one surface of a bent instance, and where its blocks are.</summary>
    private struct Stamp
    {
        public int Sheet, Sequence, FirstIndex, IndexCount, VertexBase;
        public GpuBuffer Indices;
    }

    /// <summary>Stamps by their sheet, then in the order they were made.</summary>
    private sealed class BySheet : IComparer<Stamp>
    {
        public static readonly BySheet Instance = new();

        public int Compare(Stamp first, Stamp second) =>
            first.Sheet != second.Sheet ? first.Sheet.CompareTo(second.Sheet) : first.Sequence.CompareTo(second.Sequence);
    }

    /// <summary>A bent instance's sheets: one for each material a stamp fell on.</summary>
    private sealed class Owner
    {
        public EntityId Entity;
        public int Count;
        public readonly int[] Materials = new int[SheetsPerSlot];
        public readonly int[] Sheets = new int[SheetsPerSlot];
        public long SeenFrame;
    }

    /// <summary>A mesh's indices on the GPU, and the joints each of its surfaces hangs from.</summary>
    private sealed class MeshFacts(GpuBuffer indices, int[][] surfaceJoints)
    {
        public readonly GpuBuffer Indices = indices;
        public readonly int[][] SurfaceJoints = surfaceJoints;
    }

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly MaterialTable _materials;
    private readonly Sampler _point;
    private readonly Owner[] _owners = new Owner[MostSlots + 1];
    private int[] _slotOfEntity = new int[FirstEntities];
    // Each decal for characters, by its entity's index: the entity, whether it was stamped, the frame it was last
    // gathered and its fade then.
    private EntityId[] _decalOf = new EntityId[FirstEntities];
    private bool[] _stamped = new bool[FirstEntities];
    private long[] _decalSeen = new long[FirstEntities];
    private float[] _decalFade = new float[FirstEntities];
    // Each sheet's slot (nought: free), the decal of each stamp it numbered and the next number, whether it is yet to be
    // cleared, and its stamps' fades as the lights texture holds them.
    private int[] _sheetSlot = new int[FirstSheets];
    private EntityId[] _stampDecals = new EntityId[FirstSheets * StampsPerSheet];
    private int[] _nextNumber = new int[FirstSheets];
    private bool[] _fresh = new bool[FirstSheets];
    private float[] _fades = new float[SheetsPerRow * StampsPerSheet];
    private readonly float[] _slotRow = new float[SlotRowTexels * FloatsPerTexel];
    private int _sheetCapacity = FirstSheets;
    private Stamp[] _stamps = new Stamp[FirstStamps];
    private byte[] _blocks = new byte[FirstStamps * BlocksPerStamp * DrawBytes];
    private GpuBuffer _uniforms;
    private int _uniformCapacity = FirstStamps;
    private readonly Dictionary<Mesh3D, MeshFacts> _meshes = new(ReferenceEqualityComparer.Instance);
    private readonly bool[] _hangs = new bool[ushort.MaxValue + 1];
    private readonly List<int> _joints = [];
    private readonly Pipeline[] _pipelines = new Pipeline[BlocksPerStamp];
    private Pipeline _copy;
    private bool _bindless;
    private Texture _sheets, _previous;
    private int _sheetsLayers, _previousLayers;
    private GpuBuffer _copyUniforms;
    private bool _copied, _tableDirty = true, _fadesDirty = true;
    private int _writtenRow = -1;
    private long _frame;
    private bool _warnedFull;

    public CharacterDecals3D(Device device, ShaderLibrary3D shaders, MaterialTable materials)
    {
        (_device, _shaders, _materials) = (device, shaders, materials);
        _uniforms = device.CreateBuffer(BufferKind.Uniform, (nuint)(FirstStamps * BlocksPerStamp * DrawBytes), true, "3D decal stamps");
        _point = device.CreateSampler(Samplers3D.Nearest);
        var untouched = new byte[LayersPerSheet * FloatsPerTexel];
        for (var layer = 0; layer < LayersPerSheet; layer++)
        {
            var colour = Untouched[layer];
            (untouched[layer * 4], untouched[layer * 4 + 1], untouched[layer * 4 + 2], untouched[layer * 4 + 3]) =
                ((byte)(colour.R * 255), (byte)(colour.G * 255), (byte)(colour.B * 255), (byte)(colour.A * 255));
        }
        Untouched1x1 = device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2Array, Width = 1, Height = 1, DepthOrLayers = LayersPerSheet, Format = SheetFormat, Usage = Usage.Sampled,
        }, untouched, "3D no decal sheets");
        for (var slot = 0; slot <= MostSlots; slot++) _owners[slot] = new Owner();
    }

    /// <summary>Sheets a texel across with nothing stamped on them: what is read before a stamp is made, and by the
    /// passes no stamp is read in.</summary>
    public Texture Untouched1x1 { get; }
    /// <summary>The sheets once a stamp was made; until then <see cref="Untouched1x1"/>.</summary>
    public Texture Sheets => _sheets.IsNone ? Untouched1x1 : _sheets;
    /// <summary>The texels across a sheet, from when the first is made.</summary>
    public int SheetSide { get; set; } = UsualSide;
    private int _side = UsualSide;
    /// <summary>Whether a stamp was ever made: the lights texture keeps rows for the sheets from then on.</summary>
    public bool Used { get; private set; }
    /// <summary>The rows of the lights texture the sheets take: their slots', then their stamps' fades.</summary>
    public int Rows => Used ? 1 + FadeRows : 0;
    /// <summary>Whether the frame's pass has anything to draw: stamps, or the sheets copied into a larger array.</summary>
    public bool Drawing => StampCount > 0 || (!_previous.IsNone && !_copied);
    public int StampCount { get; private set; }
    private int FadeRows => ThreadGroups.For(_sheetCapacity, SheetsPerRow);

    /// <summary>The decals for characters in <paramref name="world"/> stamped onto the bent instances of
    /// <paramref name="scene"/> their boxes reach, the first frame each is gathered; those instances marked to take no
    /// laid decals and to name their sheets; every stamp's fade; and the sheets of stamps all gone, or of instances
    /// gone, given back. Run once the scene is gathered and before it is uploaded.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, float alpha, GpuScene scene, GeometryPool pool)
    {
        _frame++;
        StampCount = 0;
        world.TryGetModule<Deformations3D>(out var deformations);
        foreach (var chunk in world.Entities.Query<Transform3D, Decal3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var decals = chunk.Column<Decal3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < decals.Length; row++)
            {
                ref readonly var decal = ref decals[row];
                if (!decal.OnCharacters) continue;
                var entity = entities[row];
                var index = (int)entity.Index;
                if (index >= _decalOf.Length) GrowDecals(index + 1);
                if (_decalOf[index] != entity) (_decalOf[index], _stamped[index]) = (entity, false);
                (_decalSeen[index], _decalFade[index]) = (_frame, decal.Fading);
                if (_stamped[index] || !transforms.TryResolve(entity, places[row], alpha, out var placed)) continue;
                _stamped[index] = true;
                if (_decalFade[index] > 0) StampOnto(entity, placed, decal, scene, pool, deformations);
            }
        }
        Mark(scene);
        FreeUnseen();
        WriteFades();
        if (StampCount == 0) return;
        Array.Sort(_stamps, 0, StampCount, BySheet.Instance);
        _device.UpdateBuffer<byte>(_uniforms, 0, _blocks.AsSpan(0, StampCount * BlocksPerStamp * (int)DrawBytes));
    }

    /// <summary>The slots' sheets and the stamps' fades, where they changed or all of them where the lights texture was
    /// made again, into the rows of <paramref name="lights"/> from <paramref name="firstRow"/> on.</summary>
    public void Upload(LightList lights, int firstRow)
    {
        if (!Used) return;
        var rewrite = lights.TextureRemade || firstRow != _writtenRow;
        _writtenRow = firstRow;
        if (_tableDirty || rewrite)
        {
            _tableDirty = false;
            WriteSlotRow();
            _device.WriteTexture(lights.Texture, MemoryMarshal.AsBytes(_slotRow.AsSpan()),
                new TextureRegion(0, 0, (uint)firstRow, 0, SlotRowTexels, 1, 1));
        }
        if (_fadesDirty || rewrite)
        {
            _fadesDirty = false;
            _device.WriteTexture(lights.Texture, MemoryMarshal.AsBytes(_fades.AsSpan(0, FadeRows * FadesPerRow)),
                new TextureRegion(0, 0, (uint)(firstRow + 1), 0, RowTexels, (uint)FadeRows, 1));
        }
    }

    /// <summary>The pipelines for pictures from the table or from the array, made the first time they are asked for.</summary>
    public void MakePipelines(bool bindless)
    {
        if (!_pipelines[0].IsNone && bindless == _bindless) return;
        DestroyPipelines();
        _bindless = bindless;
        var name = bindless ? "decal-stamp" : "decal-stamp-array";
        var (shader, _) = _shaders.Create(name);
        _pipelines[(int)Kind.LaysColour] = MakePipeline(shader, LaysColour, name);
        _pipelines[(int)Kind.Scales] = MakePipeline(shader, Scales, name);
        _pipelines[(int)Kind.Adds] = MakePipeline(shader, Adds, name);
        _device.Destroy(shader);
        if (!_copy.IsNone) return;
        var (copy, _) = _shaders.Create("decal-sheet-copy");
        _copy = _device.CreatePipeline(new PipelineSetup { Shader = copy, ColorFormats = [SheetFormat], Label = "decal-sheet-copy" });
        _device.Destroy(copy);
    }

    /// <summary>The array made large enough for every sheet, the last one kept to be copied into it by the next
    /// <see cref="Draw"/>; whether it was made again.</summary>
    public bool Fit()
    {
        if (!_previous.IsNone && _copied)
        {
            _device.Destroy(_previous);
            _device.Destroy(_copyUniforms);
            (_previous, _copyUniforms, _previousLayers, _copied) = (default, default, 0, false);
        }
        var layers = _sheetCapacity * LayersPerSheet;
        if (!Used || layers == _sheetsLayers) return false;
        // Those there are keep their size: what is on them cannot be stamped again.
        if (_sheets.IsNone) _side = SheetSide;
        if (!_sheets.IsNone)
        {
            (_previous, _previousLayers) = (_sheets, _sheetsLayers);
            var blocks = new byte[_previousLayers * DrawBytes];
            for (var layer = 0; layer < _previousLayers; layer++)
                MemoryMarshal.Write(blocks.AsSpan(layer * (int)DrawBytes), new Vector4(layer, _side, 0, 0));
            _copyUniforms = _device.CreateBuffer<byte>(BufferKind.Uniform, blocks, label: "3D decal sheets copied");
        }
        _sheets = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2Array, Width = (uint)_side, Height = (uint)_side, DepthOrLayers = (uint)layers, Format = SheetFormat,
            Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D decal sheets");
        _sheetsLayers = layers;
        return true;
    }

    /// <summary>The sheets copied into the larger array where it was made again, then the frame's stamps: for each
    /// sheet stamped, a pass a layer, each cleared first where the sheet is new. <paramref name="bindPictures"/> binds the
    /// materials' pictures; <paramref name="vertices"/> are the pool's.</summary>
    public void Draw(CommandList list, Action<CommandList> bindPictures, GpuBuffer vertices)
    {
        if (!_previous.IsNone && !_copied) CopyPrevious(list);
        for (var at = 0; at < StampCount;)
        {
            var sheet = _stamps[at].Sheet;
            var end = at;
            while (end < StampCount && _stamps[end].Sheet == sheet) end++;
            for (var layer = 0; layer < LayersPerSheet; layer++)
            {
                var pass = new PassDesc { ColorCount = 1 };
                pass.Colors[0] = new ColorAttachment
                {
                    Texture = _sheets, Layer = (uint)(sheet * LayersPerSheet + layer), Load = _fresh[sheet] ? LoadOp.Clear : LoadOp.Keep,
                    ClearColor = Untouched[layer],
                };
                list.BeginPass(pass);
                list.SetViewport(new Viewport(0, 0, _side, _side));
                for (var stamp = at; stamp < end; stamp++)
                {
                    if (layer == 0) DrawStamp(list, _stamps[stamp], Kind.LaysColour, bindPictures, vertices);
                    else DrawStamp(list, _stamps[stamp], Kind.Scales, bindPictures, vertices);
                    if (layer == 1) DrawStamp(list, _stamps[stamp], Kind.Adds, bindPictures, vertices);
                }
                list.EndPass();
            }
            _fresh[sheet] = false;
            at = end;
        }
    }

    private void DrawStamp(CommandList list, in Stamp stamp, Kind kind, Action<CommandList> bindPictures, GpuBuffer vertices)
    {
        list.SetPipeline(_pipelines[(int)kind]);
        bindPictures(list);
        list.SetUniformBuffer(DrawSlot, _uniforms, (uint)((stamp.Sequence * BlocksPerStamp + (int)kind) * DrawBytes), (uint)Unsafe.SizeOf<StampBlock>());
        list.SetVertexBuffer(0, vertices);
        list.SetIndexBuffer(stamp.Indices, IndexFormat.U32);
        list.DrawIndexed((uint)stamp.IndexCount, 1, (uint)stamp.FirstIndex, stamp.VertexBase);
    }

    private void CopyPrevious(CommandList list)
    {
        for (var layer = 0; layer < _previousLayers; layer++)
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _sheets, Layer = (uint)layer, Load = LoadOp.Keep };
            list.BeginPass(pass);
            list.SetViewport(new Viewport(0, 0, _side, _side));
            list.SetPipeline(_copy);
            list.SetTexture(CopySlot, _previous, _point);
            list.SetUniformBuffer(CopySlot, _copyUniforms, (uint)(layer * DrawBytes), (uint)Unsafe.SizeOf<Vector4>());
            list.Draw(3);
            list.EndPass();
        }
        _copied = true;
    }

    /// <summary>The decal stamped onto every surface of a bent instance its box may reach: the instance's sphere, then
    /// the spheres of the joints the surface hangs from, where they are bent to now.</summary>
    private void StampOnto(EntityId decalEntity, in Transform3D placed, in Decal3D decal, GpuScene scene, GeometryPool pool, Deformations3D? deformations)
    {
        var box = Matrix4x4.CreateScale(decal.Size * 0.5f) * placed.Matrix;
        if (!Matrix4x4.Invert(box, out var inverse)) return;
        var (middle, reach) = (box.Translation, DecalList3D.Reach(box));
        var block = new StampBlock();
        GpuScene.Rows(inverse, out block.BoxX, out block.BoxY, out block.BoxZ);
        var colour = decal.Tint.LinearRgb;
        block.Colour = new Vector4(colour, Math.Clamp(decal.Tint.A, 0, 1));
        block.Pictures = new Vector4(_materials.CodeOf(decal.Texture), _materials.CodeOf(decal.SurfaceTexture), NoPicture, NoPicture);
        block.Blends = new Vector4(Math.Clamp(decal.RoughnessBlend, 0, 1), Math.Clamp(decal.MetallicBlend, 0, 1), Math.Clamp(decal.OcclusionBlend, 0, 1), 0);
        block.Fades = new Vector4(Math.Clamp(decal.AngleFade, 0, 1), Math.Clamp(decal.DepthFade, 0, 1), 0, 0);
        foreach (var slot in scene.BentSlots)
        {
            ref readonly var gpu = ref scene.Instances[slot];
            if (scene.MeshAt(slot) < 0 || Vector3.Distance(new Vector3(gpu.Sphere.X, gpu.Sphere.Y, gpu.Sphere.Z), middle) > gpu.Sphere.W + reach) continue;
            var entity = scene.EntityAt(slot);
            var entry = pool.Entries[(int)gpu.Mesh]!;
            var mesh = entry.Mesh;
            var facts = FactsOf(mesh, entry.JointCount);
            var bent = deformations?.Find(entity);
            var world = new Matrix4x4(gpu.WorldX.X, gpu.WorldY.X, gpu.WorldZ.X, 0, gpu.WorldX.Y, gpu.WorldY.Y, gpu.WorldZ.Y, 0,
                gpu.WorldX.Z, gpu.WorldY.Z, gpu.WorldZ.Z, 0, gpu.WorldX.W, gpu.WorldY.W, gpu.WorldZ.W, 1);
            (block.WorldX, block.WorldY, block.WorldZ) = (gpu.WorldX, gpu.WorldY, gpu.WorldZ);
            for (var surfaceAt = 0; surfaceAt < mesh.Surfaces.Length; surfaceAt++)
            {
                var surface = mesh.Surfaces[surfaceAt];
                var material = gpu.Material != GpuConstants.NoMaterial ? (int)gpu.Material : _materials.Resolve(surface.Material).Index;
                if (_materials.At(material).AlphaMode == AlphaMode3D.Blend) continue;
                if (!Reaches(entry, facts.SurfaceJoints[surfaceAt], bent, world, middle, reach)) continue;
                var sheet = SheetFor(entity, material);
                if (sheet < 0 || _nextNumber[sheet] > MostStampNumber)
                {
                    if (!_warnedFull) Log.Warning("the 3D renderer stamps no more decals on a bent mesh whose sheets are full");
                    _warnedFull = true;
                    continue;
                }
                var number = _nextNumber[sheet]++;
                _stampDecals[sheet * StampsPerSheet + number] = decalEntity;
                block.Numbers = new Vector4(Math.Clamp(decal.Roughness, 0, 1), Math.Clamp(decal.Metallic, 0, 1), (float)number / MostStampNumber, 0);
                AddStamp(sheet, surface, facts.Indices, (int)gpu.VertexBase, ref block);
            }
        }
    }

    /// <summary>Whether any joint a surface hangs from, bent to where it is now, is within reach of the decal's
    /// middle; any surface of a mesh without joints is.</summary>
    private static bool Reaches(GeometryPool.Entry entry, int[] joints, Deformations3D.Entry? bent, in Matrix4x4 world, Vector3 middle, float reach)
    {
        if (joints.Length == 0 || bent is null) return true;
        var scale = MathF.Sqrt(MathF.Max(new Vector3(world.M11, world.M12, world.M13).LengthSquared(),
            MathF.Max(new Vector3(world.M21, world.M22, world.M23).LengthSquared(), new Vector3(world.M31, world.M32, world.M33).LengthSquared())));
        foreach (var joint in joints)
        {
            var sphere = entry.JointSpheres[joint];
            if (sphere.W < 0) continue;
            var bone = joint < bent.BoneCount ? bent.Bones[joint] : Matrix4x4.Identity;
            var now = Vector3.Transform(Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), bone), world);
            if (Vector3.Distance(now, middle) <= sphere.W * scale + reach) return true;
        }
        return false;
    }

    private void AddStamp(int sheet, in MeshSurface3D surface, GpuBuffer indices, int vertexBase, ref StampBlock block)
    {
        if (StampCount == _stamps.Length) Array.Resize(ref _stamps, _stamps.Length * 2);
        if (StampCount == _uniformCapacity)
        {
            _uniformCapacity *= 2;
            _device.Destroy(_uniforms);
            _uniforms = _device.CreateBuffer(BufferKind.Uniform, (nuint)(_uniformCapacity * BlocksPerStamp * DrawBytes), true, "3D decal stamps");
            Array.Resize(ref _blocks, _uniformCapacity * BlocksPerStamp * (int)DrawBytes);
        }
        for (var kind = 0; kind < BlocksPerStamp; kind++)
        {
            block.Numbers.W = kind;
            MemoryMarshal.Write(_blocks.AsSpan((StampCount * BlocksPerStamp + kind) * (int)DrawBytes), in block);
        }
        _stamps[StampCount] = new Stamp
        {
            Sheet = sheet, Sequence = StampCount, FirstIndex = surface.FirstIndex, IndexCount = surface.IndexCount, VertexBase = vertexBase,
            Indices = indices,
        };
        StampCount++;
    }

    /// <summary>The sheet of <paramref name="entity"/>'s instance for <paramref name="material"/>, made if it has none
    /// yet; below nought where its slot or the array is full.</summary>
    private int SheetFor(EntityId entity, int material)
    {
        var slot = SlotOf(entity);
        if (slot == 0) return -1;
        var owner = _owners[slot];
        for (var at = 0; at < owner.Count; at++)
            if (owner.Materials[at] == material) return owner.Sheets[at];
        if (owner.Count == SheetsPerSlot) return -1;
        var sheet = NewSheet(slot);
        if (sheet < 0) return -1;
        (owner.Materials[owner.Count], owner.Sheets[owner.Count]) = (material, sheet);
        owner.Count++;
        _tableDirty = true;
        return sheet;
    }

    /// <summary>The slot of <paramref name="entity"/>'s sheets, given one if it has none; nought where every slot is
    /// taken.</summary>
    private int SlotOf(EntityId entity)
    {
        var index = (int)entity.Index;
        if (index >= _slotOfEntity.Length) Array.Resize(ref _slotOfEntity, Math.Max(index + 1, _slotOfEntity.Length * 2));
        var slot = _slotOfEntity[index];
        if (slot != 0 && _owners[slot].Entity == entity) return slot;
        for (slot = 1; slot <= MostSlots; slot++)
        {
            var owner = _owners[slot];
            if (!owner.Entity.IsNone) continue;
            (owner.Entity, owner.Count, owner.SeenFrame) = (entity, 0, _frame);
            _slotOfEntity[index] = slot;
            Used = true;
            return slot;
        }
        return 0;
    }

    private int NewSheet(int slot)
    {
        var sheet = Array.IndexOf(_sheetSlot, 0, 0, _sheetCapacity);
        if (sheet < 0)
        {
            if (_sheetCapacity == MostSheets) return -1;
            sheet = _sheetCapacity;
            GrowSheets(Math.Min(_sheetCapacity * 2, MostSheets));
        }
        (_sheetSlot[sheet], _nextNumber[sheet], _fresh[sheet]) = (slot, 1, true);
        Array.Fill(_stampDecals, default, sheet * StampsPerSheet, StampsPerSheet);
        return sheet;
    }

    private void GrowSheets(int capacity)
    {
        _sheetCapacity = capacity;
        Array.Resize(ref _sheetSlot, capacity);
        Array.Resize(ref _nextNumber, capacity);
        Array.Resize(ref _fresh, capacity);
        Array.Resize(ref _stampDecals, capacity * StampsPerSheet);
        Array.Resize(ref _fades, FadeRows * FadesPerRow);
        _fadesDirty = true;
    }

    private void GrowDecals(int needed)
    {
        var size = Math.Max(needed, _decalOf.Length * 2);
        Array.Resize(ref _decalOf, size);
        Array.Resize(ref _stamped, size);
        Array.Resize(ref _decalSeen, size);
        Array.Resize(ref _decalFade, size);
    }

    /// <summary>Every bent instance's flags: no laid decals, and its sheets' slot where it has one.</summary>
    private void Mark(GpuScene scene)
    {
        foreach (var slot in scene.BentSlots)
        {
            var entity = scene.EntityAt(slot);
            var index = (int)entity.Index;
            var owned = index < _slotOfEntity.Length ? _slotOfEntity[index] : 0;
            if (owned != 0 && _owners[owned].Entity != entity) owned = 0;
            if (owned != 0) _owners[owned].SeenFrame = _frame;
            var bits = NoLaidDecals | ((uint)owned << SlotShift);
            ref var gpu = ref scene.Instances[slot];
            if ((gpu.Flags & SlotBits) == bits) continue;
            gpu.Flags = (gpu.Flags & ~SlotBits) | bits;
            scene.Instances.Changed(slot, 1);
        }
    }

    /// <summary>The slots of instances no longer bent or gone given back, with their sheets.</summary>
    private void FreeUnseen()
    {
        for (var slot = 1; slot <= MostSlots; slot++)
        {
            var owner = _owners[slot];
            if (owner.Entity.IsNone || owner.SeenFrame == _frame) continue;
            for (var at = 0; at < owner.Count; at++) _sheetSlot[owner.Sheets[at]] = 0;
            FreeSlot(slot);
        }
    }

    private void FreeSlot(int slot)
    {
        var owner = _owners[slot];
        var index = (int)owner.Entity.Index;
        if (index < _slotOfEntity.Length && _slotOfEntity[index] == slot) _slotOfEntity[index] = 0;
        (owner.Entity, owner.Count) = (default, 0);
        _tableDirty = true;
    }

    /// <summary>Each stamp's fade, its decal's while it lives and nought once it is gone; a sheet whose stamps' decals
    /// are all gone given back, and a slot left without sheets.</summary>
    private void WriteFades()
    {
        for (var sheet = 0; sheet < _sheetCapacity; sheet++)
        {
            var slot = _sheetSlot[sheet];
            if (slot == 0) continue;
            var living = false;
            for (var number = 1; number < _nextNumber[sheet]; number++)
            {
                var decal = _stampDecals[sheet * StampsPerSheet + number];
                var index = (int)decal.Index;
                var lives = index < _decalOf.Length && _decalOf[index] == decal && _decalSeen[index] == _frame;
                var fade = lives ? _decalFade[index] : 0;
                living |= lives;
                ref var kept = ref _fades[sheet * StampsPerSheet + number];
                if (kept == fade) continue;
                kept = fade;
                _fadesDirty = true;
            }
            if (!living) FreeSheet(sheet, slot);
        }
    }

    private void FreeSheet(int sheet, int slot)
    {
        _sheetSlot[sheet] = 0;
        var owner = _owners[slot];
        var at = Array.IndexOf(owner.Sheets, sheet, 0, owner.Count);
        if (at >= 0)
        {
            owner.Count--;
            (owner.Materials[at], owner.Sheets[at]) = (owner.Materials[owner.Count], owner.Sheets[owner.Count]);
        }
        _tableDirty = true;
        if (owner.Count == 0) FreeSlot(slot);
    }

    /// <summary>Each slot's sixteen texels: how many sheets it has, then each one's material and sheet.</summary>
    private void WriteSlotRow()
    {
        Array.Clear(_slotRow);
        for (var slot = 1; slot <= MostSlots; slot++)
        {
            var owner = _owners[slot];
            if (owner.Entity.IsNone) continue;
            var first = slot * SlotTexels * FloatsPerTexel;
            _slotRow[first] = owner.Count;
            for (var at = 0; at < owner.Count; at++)
            {
                _slotRow[first + (at + 1) * FloatsPerTexel] = owner.Materials[at];
                _slotRow[first + (at + 1) * FloatsPerTexel + 1] = owner.Sheets[at];
            }
        }
    }

    /// <summary>A mesh's indices on the GPU and the joints each surface hangs from, made the first time it is
    /// stamped.</summary>
    private MeshFacts FactsOf(Mesh3D mesh, int jointCount)
    {
        if (_meshes.TryGetValue(mesh, out var kept)) return kept;
        var joints = new int[mesh.Surfaces.Length][];
        for (var at = 0; at < mesh.Surfaces.Length; at++)
        {
            var surface = mesh.Surfaces[at];
            if (mesh.Joints is { } named && mesh.Weights is { } weights)
                for (var corner = surface.FirstIndex; corner < surface.FirstIndex + surface.IndexCount; corner++)
                {
                    var vertex = (int)mesh.Indices[corner];
                    var weight = weights[vertex];
                    if (weight.X > 0) _hangs[named[vertex * 4]] = true;
                    if (weight.Y > 0) _hangs[named[vertex * 4 + 1]] = true;
                    if (weight.Z > 0) _hangs[named[vertex * 4 + 2]] = true;
                    if (weight.W > 0) _hangs[named[vertex * 4 + 3]] = true;
                }
            _joints.Clear();
            for (var joint = 0; joint < _hangs.Length; joint++)
            {
                if (!_hangs[joint]) continue;
                _hangs[joint] = false;
                if (joint < jointCount) _joints.Add(joint);
            }
            joints[at] = [.. _joints];
        }
        var made = new MeshFacts(_device.CreateBuffer<uint>(BufferKind.Index, mesh.Indices, label: $"3D decal stamps {mesh.Name} indices"), joints);
        _meshes.Add(mesh, made);
        mesh.LetGo += Forget;
        return made;
    }

    private void Forget(Mesh3D mesh)
    {
        mesh.LetGo -= Forget;
        if (_meshes.Remove(mesh, out var facts)) _device.Destroy(facts.Indices);
    }

    private Pipeline MakePipeline(Shader shader, BlendState blend, string name) => _device.CreatePipeline(new PipelineSetup
    {
        Shader = shader,
        Attributes = Attributes,
        Buffers = [new VertexBufferLayout(VertexStride)],
        Blend = blend,
        Cull = Cull.None,
        ColorFormats = [SheetFormat],
        Label = name,
    });

    private void DestroyPipelines()
    {
        for (var at = 0; at < _pipelines.Length; at++)
        {
            if (!_pipelines[at].IsNone) _device.Destroy(_pipelines[at]);
            _pipelines[at] = default;
        }
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes.Keys.ToArray()) Forget(mesh);
        DestroyPipelines();
        if (!_copy.IsNone) _device.Destroy(_copy);
        if (!_sheets.IsNone) _device.Destroy(_sheets);
        if (!_previous.IsNone) _device.Destroy(_previous);
        if (!_copyUniforms.IsNone) _device.Destroy(_copyUniforms);
        _device.Destroy(_uniforms);
        _device.Destroy(_point);
        _device.Destroy(Untouched1x1);
    }
}
