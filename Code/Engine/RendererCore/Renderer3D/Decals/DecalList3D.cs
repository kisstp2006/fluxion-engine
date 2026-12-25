// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The world's box decals as the lit passes read them: eight texels a decal in rows of the lights texture past
/// the lights' own (decals.fxs lists them), each decal keeping its row while it lives, so that only those that changed
/// are written again; the frame's visible ones, nearest first, as an order of their places in a row after those, and
/// buffers for the bounds the GPU finds from their boxes (bound-decals.fxs) for the binning passes, which bin them with
/// the lights. Nothing is allocated once the lists are as long as the most decals a frame has had.</summary>
internal sealed class DecalList3D : IDisposable
{
    public const int TexelsPerDecal = 8, DecalsPerRow = 512;
    /// <summary>Decals the order keeps in a row of the lights texture: four a texel.</summary>
    public const int OrderPerRow = DecalsPerRow * TexelsPerDecal * OrderPerTexel;
    /// <summary>The most box decals a frame draws: the nearest are kept.</summary>
    public const int MostVisible = 8192;
    /// <summary>The widest the tiles texture is let be: a frame's decals are as many as its tiles' words have room
    /// for.</summary>
    public const int WidestTiles = 16384;
    public const int DecalsPerTileTexel = 64;
    /// <summary>The decals bound together for the binning passes: a texel of a tile's bits.</summary>
    public const int DecalsPerGroup = DecalsPerTileTexel;
    private const int OrderPerTexel = 4, OrderRows = 1;
    private const int FloatsPerTexel = TexelRecords.FloatsPerTexel, FloatsPerDecal = TexelsPerDecal * FloatsPerTexel;
    /// <summary>What a picture's code is multiplied by for a share beside it: a power of two over a hundred.</summary>
    private const int SharesPerCode = 128;
    private const int FloatsPerRow = DecalsPerRow * FloatsPerDecal;
    private const int FirstCapacity = 64;
    private const float NoPicture = -1;
    /// <summary>The sort orders kept apart, from <see cref="LeastOrder"/> up; past them they are clamped.</summary>
    private const int OrderLevels = 32, LeastOrder = -16;
    /// <summary>Decals numbered within an order: a key of order and number is a float's whole number exactly.</summary>
    private const int Numbers = 1 << 19;
    private const int RadixBits = 8, RadixBuckets = 1 << RadixBits, RadixPasses = 32 / RadixBits;

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly MaterialTable _materials;
    // Each live decal's slot, by its entity's index (slot + 1; nought for none), and the slot's entity.
    private int[] _slotOfEntity = new int[FirstCapacity];
    private EntityId[] _entityOf = new EntityId[FirstCapacity];
    private long[] _seen = new long[FirstCapacity];
    private int[] _number = new int[FirstCapacity];
    private Transform3D[] _placedWas = new Transform3D[FirstCapacity];
    private Decal3D[] _decalWas = new Decal3D[FirstCapacity];
    private float[] _fadeWas = new float[FirstCapacity];
    private Vector4[] _sphereOf = new Vector4[FirstCapacity];
    private float[] _records = new float[FloatsPerRow];
    private int[] _free = new int[FirstCapacity];
    private int _freeCount, _slotsUsed, _capacity = FirstCapacity, _nextNumber, _picturesMoved;
    private int _dirtyFrom = int.MaxValue, _dirtyTo;
    private bool _rewriteAll = true;
    private long _frame;
    // The frame's visible decals: their depths and slots, sorted through the second pair, and what the GPU gets.
    private uint[] _keys = new uint[FirstCapacity], _keysSorting = new uint[FirstCapacity];
    private int[] _visible = new int[FirstCapacity], _visibleSorting = new int[FirstCapacity];
    private readonly int[] _buckets = new int[RadixBuckets];
    private float[] _order = new float[OrderPerRow];
    private int _boundsCapacity = FirstCapacity;
    private bool _warned;

    public DecalList3D(Device device, ResourceManager resources, MaterialTable materials)
    {
        (_device, _resources, _materials) = (device, resources, materials);
        MakeBuffers();
    }

    /// <summary>Each visible decal's tiles on the screen and reach along the view, nearest first, and each group's,
    /// which the GPU works out from the decals' boxes for the binning passes (bound-decals.fxs).</summary>
    public GpuBuffer Bounds { get; private set; }
    public GpuBuffer Groups { get; private set; }
    public int VisibleCount { get; private set; }
    /// <summary>The farthest along the view a visible decal reaches.</summary>
    public float Farthest { get; private set; }
    /// <summary>Whether the bounds' and groups' buffers were made again this frame.</summary>
    public bool Remade { get; private set; }
    /// <summary>Whether the world has had a box decal: the lights texture keeps rows for them from then on.</summary>
    public bool Used => _slotsUsed > 0;
    /// <summary>The rows of the lights texture the records and the order take.</summary>
    public int Rows => RecordRows + OrderRows;
    private int RecordRows => ThreadGroups.For(_capacity, DecalsPerRow);

    /// <summary>The most decals a frame of <paramref name="tilesAcross"/> tiles across bins: as many as its tiles'
    /// words have room for, past each tile's first texel.</summary>
    public static int MostFor(uint tilesAcross) =>
        Math.Clamp((int)(WidestTiles / Math.Max(tilesAcross, 1) - 1) * DecalsPerTileTexel, DecalsPerTileTexel, MostVisible);

    /// <summary>The decals of <paramref name="world"/> laid on surfaces: each one's record written again where it
    /// changed, those <paramref name="camera"/> sees sorted by how far along the view they are, the nearest
    /// <paramref name="most"/> kept.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, int most)
    {
        _frame++;
        Remade = false;
        if (_picturesMoved != _materials.PicturesMoved)
        {
            _picturesMoved = _materials.PicturesMoved;
            WriteAllAgain();
        }
        if (_nextNumber >= Numbers / 2) Renumber();
        Farthest = 0;
        Span<Vector4> planes = stackalloc Vector4[CameraView3D.FrustumPlanes];
        CameraView3D.Planes(camera.PlainViewProjection, planes);
        var viewRow = LightList.ViewDepthRow(camera.View);
        var visible = 0;
        foreach (var chunk in world.Entities.Query<Transform3D, Decal3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var decals = chunk.Column<Decal3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < decals.Length; row++)
            {
                ref readonly var decal = ref decals[row];
                if (!decal.OnSurfaces) continue;
                var slot = SlotOf(entities[row]);
                _seen[slot] = _frame;
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var fade = decal.Fading;
                if (Changed(slot, placed, decal, fade)) Write(slot, placed, decal, fade);
                var sphere = _sphereOf[slot];
                if (fade <= 0 || sphere.W <= 0 || !Inside(planes, sphere)) continue;
                var along = Vector3.Dot(new Vector3(viewRow.X, viewRow.Y, viewRow.Z), new Vector3(sphere.X, sphere.Y, sphere.Z)) + viewRow.W;
                if (visible == _keys.Length) GrowVisible();
                _keys[visible] = SortableBits(along);
                _visible[visible++] = slot;
            }
        }
        FreeUnseen();
        SortVisible(visible);
        if (visible > most)
        {
            if (!_warned) Log.Warning($"the 3D renderer draws at most {most} box decals a frame at this size: the nearest are kept");
            _warned = true;
            visible = most;
        }
        VisibleCount = visible;
        for (var at = 0; at < visible; at++)
        {
            var slot = _visible[at];
            _order[at] = slot;
            var sphere = _sphereOf[slot];
            var along = Vector3.Dot(new Vector3(viewRow.X, viewRow.Y, viewRow.Z), new Vector3(sphere.X, sphere.Y, sphere.Z)) + viewRow.W;
            Farthest = MathF.Max(Farthest, along + sphere.W);
        }
    }

    /// <summary>The records that changed, or all of them where the lights texture was made again, and the frame's
    /// order into the rows <paramref name="lights"/> keeps past its own; the bounds' buffers made again if too
    /// small.</summary>
    public void Upload(LightList lights)
    {
        var first = lights.DecalFirstRow;
        if (lights.TextureRemade || _rewriteAll)
        {
            _rewriteAll = false;
            (_dirtyFrom, _dirtyTo) = (0, _slotsUsed);
        }
        if (_dirtyFrom < _dirtyTo)
        {
            var (fromRow, toRow) = (_dirtyFrom / DecalsPerRow, ThreadGroups.For(_dirtyTo, DecalsPerRow));
            _device.WriteTexture(lights.Texture, MemoryMarshal.AsBytes(_records.AsSpan(fromRow * FloatsPerRow, (toRow - fromRow) * FloatsPerRow)),
                new TextureRegion(0, 0, (uint)(first + fromRow), 0, DecalsPerRow * TexelsPerDecal, (uint)(toRow - fromRow), 1));
            (_dirtyFrom, _dirtyTo) = (int.MaxValue, 0);
        }
        if (VisibleCount == 0) return;
        var texels = ThreadGroups.For(VisibleCount, OrderPerTexel);
        _device.WriteTexture(lights.Texture, MemoryMarshal.AsBytes(_order.AsSpan(0, texels * OrderPerTexel)),
            new TextureRegion(0, 0, (uint)(first + RecordRows), 0, (uint)texels, 1, 1));
        if (VisibleCount > _boundsCapacity)
        {
            _boundsCapacity = Math.Max(VisibleCount, _boundsCapacity * 2);
            DestroyBuffers();
            MakeBuffers();
            Remade = true;
        }
    }

    /// <summary>The lighting block's decal grid: how many are binned, the row their records begin at, texels a tile,
    /// and the row of their order.</summary>
    public Vector4 Grid(LightList lights, uint texelsPerTile) =>
        new(VisibleCount, lights.DecalFirstRow, texelsPerTile, lights.DecalFirstRow + RecordRows);

    private int SlotOf(EntityId entity)
    {
        var index = (int)entity.Index;
        if (index >= _slotOfEntity.Length) Array.Resize(ref _slotOfEntity, Math.Max(_slotOfEntity.Length * 2, index + 1));
        var kept = _slotOfEntity[index] - 1;
        if (kept >= 0 && _entityOf[kept] == entity) return kept;
        // Another decal had this index, or it is new: a slot of its own, written whole.
        if (kept >= 0) Free(kept);
        var slot = _freeCount > 0 ? _free[--_freeCount] : NewSlot();
        _slotOfEntity[index] = slot + 1;
        _entityOf[slot] = entity;
        _number[slot] = Math.Min(_nextNumber++, Numbers - 1);
        _fadeWas[slot] = float.NaN;
        return slot;
    }

    private int NewSlot()
    {
        if (_slotsUsed == _capacity)
        {
            _capacity *= 2;
            Array.Resize(ref _entityOf, _capacity);
            Array.Resize(ref _seen, _capacity);
            Array.Resize(ref _number, _capacity);
            Array.Resize(ref _placedWas, _capacity);
            Array.Resize(ref _decalWas, _capacity);
            Array.Resize(ref _fadeWas, _capacity);
            Array.Resize(ref _sphereOf, _capacity);
            Array.Resize(ref _free, _capacity);
            Array.Resize(ref _records, RecordRows * FloatsPerRow);
            _rewriteAll = true;
        }
        return _slotsUsed++;
    }

    private void Free(int slot)
    {
        var entity = _entityOf[slot];
        if ((int)entity.Index < _slotOfEntity.Length && _slotOfEntity[entity.Index] == slot + 1) _slotOfEntity[entity.Index] = 0;
        _entityOf[slot] = default;
        _sphereOf[slot] = default;
        _free[_freeCount++] = slot;
    }

    /// <summary>The slots of decals despawned, or no longer laid on surfaces, given back.</summary>
    private void FreeUnseen()
    {
        for (var slot = 0; slot < _slotsUsed; slot++)
            if (_seen[slot] != _frame && !_entityOf[slot].IsNone) Free(slot);
    }

    /// <summary>The live decals numbered again from nought, in the order they were numbered, once half the numbers are
    /// used: a quarter of a million decals made since.</summary>
    private void Renumber()
    {
        var live = 0;
        for (var slot = 0; slot < _slotsUsed; slot++)
        {
            if (_entityOf[slot].IsNone) continue;
            if (live == _keys.Length) GrowVisible();
            _keys[live] = (uint)_number[slot];
            _visible[live++] = slot;
        }
        SortVisible(live);
        for (var at = 0; at < live; at++) _number[_visible[at]] = at;
        _nextNumber = live;
        // A record keeps its number.
        WriteAllAgain();
    }

    private void WriteAllAgain()
    {
        for (var slot = 0; slot < _slotsUsed; slot++) _fadeWas[slot] = float.NaN;
    }

    private bool Changed(int slot, in Transform3D placed, in Decal3D decal, float fade)
    {
        var was = decal;
        was.Age = 0;
        if (fade == _fadeWas[slot] && placed.Position == _placedWas[slot].Position && placed.Rotation == _placedWas[slot].Rotation
            && placed.Scale == _placedWas[slot].Scale
            && MemoryMarshal.AsBytes(new ReadOnlySpan<Decal3D>(in was)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Decal3D>(in _decalWas[slot]))))
            return false;
        _placedWas[slot] = placed;
        _decalWas[slot] = was;
        _fadeWas[slot] = fade;
        return true;
    }

    /// <summary>A decal's eight texels: the world into its box's -1 to 1 (three rows), its colour and the colour's blend,
    /// its pictures, its numbers and each channel's blend, every blend faded; and its sphere.</summary>
    private void Write(int slot, in Transform3D placed, in Decal3D decal, float fade)
    {
        var record = _records.AsSpan(slot * FloatsPerDecal, FloatsPerDecal);
        record.Clear();
        var half = Matrix4x4.CreateScale(decal.Size * 0.5f);
        var box = half * placed.Matrix;
        if (!Matrix4x4.Invert(box, out var inverse))
        {
            _sphereOf[slot] = default;
            Dirty(slot);
            return;
        }
        GpuScene.Rows(inverse, out var x, out var y, out var z);
        record.Put(DecalTexel.X, x);
        record.Put(DecalTexel.Y, y);
        record.Put(DecalTexel.Z, z);
        var colour = decal.Tint.LinearRgb;
        record.Put(DecalTexel.Color, new Vector4(colour, Math.Clamp(decal.Tint.A, 0, 1) * fade));
        record.Put(DecalTexel.Maps, new Vector4(_materials.CodeOf(decal.Texture), _materials.CodeOf(decal.NormalTexture), Beside(_materials.CodeOf(decal.SurfaceTexture), decal.AngleFade),
            Beside(_materials.CodeOf(decal.EmissionTexture), decal.DepthFade)));
        var order = Math.Clamp(decal.SortOrder - LeastOrder, 0, OrderLevels - 1);
        record.Put(DecalTexel.Surface, new Vector4(Math.Clamp(decal.Roughness, 0, 1), Math.Clamp(decal.Metallic, 0, 1), Math.Clamp(decal.NormalBlend, 0, 1) * fade,
            (float)order * Numbers + _number[slot]));
        var emission = decal.EmissionColor.LinearRgb * MathF.Max(decal.EmissionIntensity, 0);
        record.Put(DecalTexel.Emission, new Vector4(emission, Math.Clamp(decal.EmissionBlend, 0, 1) * fade));
        record.Put(DecalTexel.Blends, new Vector4(Math.Clamp(decal.RoughnessBlend, 0, 1) * fade, Math.Clamp(decal.MetallicBlend, 0, 1) * fade,
            Math.Clamp(decal.OcclusionBlend, 0, 1) * fade, SideOf(decal)));
        _sphereOf[slot] = new Vector4(box.Translation, Reach(box));
        Dirty(slot);
    }

    /// <summary>A picture's code and a share in hundredths in one number, as decals.fxs takes them apart: the code times a power of two, which
    /// leaves a float room for the last picture's; below nought where there is no picture.</summary>
    private static float Beside(float code, float share)
    {
        var hundredths = MathF.Round(Math.Clamp(share, 0, 1) * 100);
        return code < 0 ? -1 - hundredths : code * SharesPerCode + hundredths;
    }

    private void Dirty(int slot)
    {
        _dirtyFrom = Math.Min(_dirtyFrom, slot);
        _dirtyTo = Math.Max(_dirtyTo, slot + 1);
    }

    /// <summary>The texels across the picture the decal's level of detail is reckoned by: its colour's, or the first it
    /// has; the array's layer on a device without bindless pictures.</summary>
    private float SideOf(in Decal3D decal)
    {
        var handle = !decal.Texture.IsNone ? decal.Texture : !decal.SurfaceTexture.IsNone ? decal.SurfaceTexture
            : !decal.NormalTexture.IsNone ? decal.NormalTexture : decal.EmissionTexture;
        if (handle.IsNone || _resources.Get(handle) is not { } picture) return 1;
        return _materials.Bindless ? picture.Width : _materials.LayerSide;
    }

    /// <summary>How far the box's farthest corner is from its middle: its three half axes added, each sign of their
    /// overlaps taken at its worst.</summary>
    internal static float Reach(in Matrix4x4 box)
    {
        var (x, y, z) = (new Vector3(box.M11, box.M12, box.M13), new Vector3(box.M21, box.M22, box.M23), new Vector3(box.M31, box.M32, box.M33));
        var squared = x.LengthSquared() + y.LengthSquared() + z.LengthSquared()
            + 2 * (MathF.Abs(Vector3.Dot(x, y)) + MathF.Abs(Vector3.Dot(x, z)) + MathF.Abs(Vector3.Dot(y, z)));
        return MathF.Sqrt(squared);
    }

    private static bool Inside(ReadOnlySpan<Vector4> planes, Vector4 sphere)
    {
        var middle = new Vector3(sphere.X, sphere.Y, sphere.Z);
        foreach (var plane in planes)
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), middle) + plane.W < -sphere.W) return false;
        return true;
    }

    /// <summary>A float's bits as a whole number that sorts as the float does.</summary>
    private static uint SortableBits(float value)
    {
        var bits = BitConverter.SingleToUInt32Bits(value);
        return (bits & 0x80000000u) != 0 ? ~bits : bits | 0x80000000u;
    }

    private void GrowVisible()
    {
        var length = _keys.Length * 2;
        Array.Resize(ref _keys, length);
        Array.Resize(ref _keysSorting, length);
        Array.Resize(ref _visible, length);
        Array.Resize(ref _visibleSorting, length);
        if (length > _order.Length) Array.Resize(ref _order, length);
    }

    /// <summary>The first <paramref name="count"/> slots by their keys, least first: a byte at a time from the lowest,
    /// each pass keeping the order of the last.</summary>
    private void SortVisible(int count)
    {
        for (var pass = 0; pass < RadixPasses; pass++)
        {
            var shift = pass * RadixBits;
            Array.Clear(_buckets);
            for (var at = 0; at < count; at++) _buckets[(_keys[at] >> shift) & (RadixBuckets - 1)]++;
            var start = 0;
            for (var bucket = 0; bucket < RadixBuckets; bucket++) (start, _buckets[bucket]) = (start + _buckets[bucket], start);
            for (var at = 0; at < count; at++)
            {
                var to = _buckets[(_keys[at] >> shift) & (RadixBuckets - 1)]++;
                _keysSorting[to] = _keys[at];
                _visibleSorting[to] = _visible[at];
            }
            (_keys, _keysSorting) = (_keysSorting, _keys);
            (_visible, _visibleSorting) = (_visibleSorting, _visible);
        }
    }

    /// <summary>The bounds' and the groups' buffers, with room for the most decals a frame has had.</summary>
    private void MakeBuffers()
    {
        var size = (nuint)Marshal.SizeOf<Vector4>();
        Bounds = _device.CreateBuffer(BufferKind.Storage, (nuint)_boundsCapacity * size, false, "3D decal bounds");
        Groups = _device.CreateBuffer(BufferKind.Storage, (nuint)(ThreadGroups.For(_boundsCapacity, DecalsPerGroup)) * size, false, "3D decal groups");
    }

    private void DestroyBuffers()
    {
        _device.Destroy(Bounds);
        _device.Destroy(Groups);
    }

    public void Dispose() => DestroyBuffers();
}
