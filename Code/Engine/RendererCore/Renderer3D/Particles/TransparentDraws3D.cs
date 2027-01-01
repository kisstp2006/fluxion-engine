// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The surfaces drawn after the opaque ones in a frame: those in view, each instance's each, the sorted ones
/// from the farthest to the nearest by the middle of their corners, the order of the instances and surfaces settling
/// a tie so that two at the same depth do not swap from frame to frame; and the weighted ones in any order, each twice,
/// once for its light and once for what it hides. Each draw is its corners in the pool's list of them, of the vertices
/// its instance draws with, and its numbers, its instance's rows among them, in a slot of their own of a uniform
/// buffer.</summary>
internal sealed class TransparentDraws3D : ITakesDrawnAfter, IDisposable
{
    /// <summary>The bytes a draw's slot takes: a uniform buffer's offsets go by this much.</summary>
    public const int SlotBytes = 256;
    /// <summary>The uniform slot the transparent passes read a draw's numbers from, as transparent-draw.fxs names it.</summary>
    public const uint UniformSlot = 4;
    private const int FirstDraws = 64;
    private const int PlaneCount = 6;

    /// <summary>What a draw's pixels write, as transparent-draw.fxs reads it.</summary>
    public enum Mode : uint { Sorted, Accumulate, Reveal }

    private const uint BackDrawnFlag = 1, FrontHiddenFlag = 2, MirroredFlag = 4, ModeShift = 3;

    /// <summary>A draw: how far along the view it is, the order it was offered in, and what it draws: its instance's
    /// rows, its material, its corners and where its vertices start, and its flags.</summary>
    private struct Draw
    {
        public float Depth;
        public int Order;
        public Vector4 WorldX, WorldY, WorldZ;
        public uint Material, FirstIndex, IndexCount, VertexBase, Flags;
        public MaterialFeatures Kind;
    }

    /// <summary>A draw's numbers as transparent-draw.fxs's uniform block lays them out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawBlock
    {
        public Vector4 WorldX, WorldY, WorldZ;
        public uint Material, Flags, UnusedFirst, UnusedSecond;
    }

    /// <summary>The farthest first, and of two as far the one offered first.</summary>
    private readonly struct FarthestFirst : IComparer<Draw>
    {
        public int Compare(Draw first, Draw second)
        {
            var byDepth = second.Depth.CompareTo(first.Depth);
            return byDepth != 0 ? byDepth : first.Order.CompareTo(second.Order);
        }
    }

    private readonly Device _device;
    private readonly Vector4[] _frustum = new Vector4[PlaneCount];
    private Draw[] _sorted = new Draw[FirstDraws], _weighted = new Draw[FirstDraws];
    private byte[] _blocks = new byte[FirstDraws * SlotBytes];
    private GpuBuffer _buffer;
    private int _capacity;
    private Vector4 _depthRow;
    private uint _layers;
    private CameraView3D _camera;

    private readonly MaterialTable _materials;

    public TransparentDraws3D(Device device, MaterialTable materials) => (_device, _materials) = (device, materials);

    /// <summary>The sorted draws this frame, farthest first.</summary>
    public int SortedCount { get; private set; }
    /// <summary>The weighted draws this frame.</summary>
    public int WeightedCount { get; private set; }
    /// <summary>Whether some draw this frame shows what is behind it bent, and needs the colour pyramid.</summary>
    public bool Refracts { get; private set; }

    /// <summary>Starts the frame's list for <paramref name="camera"/>, drawing the layers <paramref name="layers"/>.</summary>
    public void Begin(in CameraView3D camera, uint layers)
    {
        (SortedCount, WeightedCount, Refracts, _depthRow, _layers, _camera) = (0, 0, false, LightList.ViewDepthRow(camera.View), layers, camera);
        CameraView3D.Planes(camera.ViewProjection, _frustum);
    }

    /// <summary>An instance's surfaces drawn after the opaque ones, where the instance is in view.</summary>
    public void Offer(GeometryPool.AfterSurface[] surfaces, in Matrix4x4 world, in GpuInstance gpu)
    {
        if ((gpu.Layers & _layers) == 0 || !gpu.SeenSoFar(_camera) || !InView(gpu.Sphere)) return;
        var mirrored = (gpu.Flags & (uint)InstanceFlags.Mirrored) != 0 ? MirroredFlag : 0;
        var worn = gpu.Material != GpuConstants.NoMaterial;
        foreach (var surface in surfaces)
        {
            var middle = Vector3.Transform(surface.Middle, world);
            var material = worn ? gpu.Material : surface.Material;
            var draw = new Draw
            {
                Depth = Vector3.Dot(new Vector3(_depthRow.X, _depthRow.Y, _depthRow.Z), middle) + _depthRow.W,
                WorldX = gpu.WorldX, WorldY = gpu.WorldY, WorldZ = gpu.WorldZ,
                Material = material, Kind = _materials.AfterKind((int)material),
                FirstIndex = (uint)surface.FirstIndex, IndexCount = (uint)surface.IndexCount, VertexBase = gpu.VertexBase,
            };
            Refracts |= surface.Refracts;
            var back = worn ? (gpu.Flags & (uint)InstanceFlags.BackDrawn) != 0 : surface.Cull != Cull3D.Back;
            var front = worn ? (gpu.Flags & (uint)InstanceFlags.FrontHidden) == 0 : surface.Cull != Cull3D.Front;
            if (surface.Weighted) Add(ref _weighted, WeightedCount++, draw with { Flags = mirrored | (back ? BackDrawnFlag : 0) | (front ? 0 : FrontHiddenFlag) });
            else
            {
                // Its backs are behind its fronts.
                if (back) Add(ref _sorted, SortedCount, draw with { Order = SortedCount++, Flags = mirrored | BackDrawnFlag | FrontHiddenFlag });
                if (front) Add(ref _sorted, SortedCount, draw with { Order = SortedCount++, Flags = mirrored });
            }
        }
    }

    /// <summary>The sorted draws put in order and every draw's numbers written to the GPU: the sorted ones' slots first,
    /// then the weighted ones' for their light, then for what they hide.</summary>
    public void Finish()
    {
        _sorted.AsSpan(0, SortedCount).Sort(new FarthestFirst());
        var slots = SortedCount + 2 * WeightedCount;
        if (slots == 0) return;
        if (slots > _capacity)
        {
            if (!_buffer.IsNone) _device.Destroy(_buffer);
            _capacity = (int)BitOperations.RoundUpToPowerOf2((uint)slots);
            _buffer = _device.CreateBuffer(BufferKind.Uniform, (uint)(_capacity * SlotBytes), true, "3D transparent draws");
            _blocks = new byte[_capacity * SlotBytes];
        }
        for (var at = 0; at < SortedCount; at++) Write(at, _sorted[at], Mode.Sorted);
        for (var at = 0; at < WeightedCount; at++)
        {
            Write(SortedCount + at, _weighted[at], Mode.Accumulate);
            Write(SortedCount + WeightedCount + at, _weighted[at], Mode.Reveal);
        }
        _device.UpdateBuffer<byte>(_buffer, 0, _blocks.AsSpan(0, slots * SlotBytes));
    }

    /// <summary>Records the draws of <paramref name="mode"/>, the pass and its pipeline already set.</summary>
    public void Record(CommandList list, Mode mode) => Record(list, mode, null, null);

    /// <summary>The draws of <paramref name="mode"/>, each with what <paramref name="use"/> binds for its kind of material; before each sorted one,
    /// <paramref name="drawFartherThan"/> draws what else is farther along the view, with bindings of its own.</summary>
    public void Record(CommandList list, Mode mode, Func<CommandList, float, bool>? drawFartherThan, Action<CommandList, MaterialFeatures>? use)
    {
        MaterialFeatures? used = null;
        var (first, count, draws) = mode switch
        {
            Mode.Sorted => (0, SortedCount, _sorted),
            Mode.Accumulate => (SortedCount, WeightedCount, _weighted),
            _ => (SortedCount + WeightedCount, WeightedCount, _weighted),
        };
        for (var at = 0; at < count; at++)
        {
            if (drawFartherThan is not null && drawFartherThan(list, draws[at].Depth)) used = null;
            if (use is not null && used != draws[at].Kind)
            {
                use(list, draws[at].Kind);
                used = draws[at].Kind;
            }
            list.SetUniformBuffer(UniformSlot, _buffer, (uint)((first + at) * SlotBytes), SlotBytes);
            list.DrawIndexed(draws[at].IndexCount, 1, draws[at].FirstIndex, (int)draws[at].VertexBase);
        }
    }

    private void Write(int slot, in Draw draw, Mode mode)
    {
        var block = new DrawBlock
        {
            WorldX = draw.WorldX, WorldY = draw.WorldY, WorldZ = draw.WorldZ, Material = draw.Material, Flags = draw.Flags | (uint)mode << (int)ModeShift,
        };
        MemoryMarshal.Write(_blocks.AsSpan(slot * SlotBytes, Unsafe.SizeOf<DrawBlock>()), in block);
    }

    private static void Add(ref Draw[] draws, int at, in Draw draw)
    {
        if (at == draws.Length) Array.Resize(ref draws, draws.Length * 2);
        draws[at] = draw;
    }

    private bool InView(Vector4 sphere)
    {
        foreach (var plane in _frustum)
            if (plane.X * sphere.X + plane.Y * sphere.Y + plane.Z * sphere.Z + plane.W < -sphere.W) return false;
        return true;
    }

    public void Dispose()
    {
        if (!_buffer.IsNone) _device.Destroy(_buffer);
    }
}
