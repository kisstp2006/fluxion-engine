// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The two atlases of the meshes' distance fields, how far each voxel is from its mesh and which of its surfaces is nearest,
/// which grow deeper. What is written goes into the deeper ones on their way too.</summary>
internal sealed class FieldAtlases3D : GrowingStore, IDisposable
{
    public const uint Side = 256;
    /// <summary>The bytes of a voxel in both.</summary>
    public const int VoxelBytes = 2 + 4;
    /// <summary>The slices a dispatch copies are a whole number of its groups deep.</summary>
    private const uint Group = 4;

    private readonly Device _device;
    private readonly Pipeline _copy;
    private readonly Sampler _linear;
    /// <summary>The first slice copied and the one after the last.</summary>
    private readonly GpuBuffer _slices;
    private readonly CommandList _list = new(capacity: 12);
    /// <summary>The deeper ones, and whether they are there.</summary>
    private TexturesInMaking? _deeper;
    private bool _isDeeperMade;

    public FieldAtlases3D(Device device, ShaderLibrary3D shaders, Sampler linear, uint depth)
    {
        (_device, _linear, Depth) = (device, linear, depth);
        _copy = shaders.CreateCompute("gi-mesh-field-grow");
        _slices = device.CreateBuffer(BufferKind.Uniform, SlicesBytes, true, "3D mesh field slices");
        (Distances, Surfaces) = (device.CreateTexture(OneVoxel(Format.R16Float)), device.CreateTexture(OneVoxel(Format.Rgba8Unorm)));
    }

    /// <summary>What stands for a texture of voxels that nothing needs yet.</summary>
    internal static TextureDesc OneVoxel(Format format) => new()
    {
        Dimension = Dimension.D3, Width = 1, Height = 1, DepthOrLayers = 1, MipLevels = 1, Format = format, Usage = Usage.Sampled | Usage.Storage,
    };

    /// <summary>Makes them as deep as they begin. Until then they are a voxel each, and no field is put in.</summary>
    public void MakeFirst()
    {
        _device.Destroy(Distances);
        _device.Destroy(Surfaces);
        var ((distances, distancesLabel), (surfaces, surfacesLabel)) = (OfDistances(Depth), OfSurfaces(Depth));
        (Distances, Surfaces) = (_device.CreateTexture(distances, label: distancesLabel), _device.CreateTexture(surfaces, label: surfacesLabel));
    }

    private const int SlicesBytes = 16;
    public Texture Distances { get; private set; }
    public Texture Surfaces { get; private set; }
    /// <summary>The slices there are.</summary>
    public uint Depth { get; private set; }

    protected override uint PartsAFrame => (uint)CopiedAFrame / (Side * Side * VoxelBytes) / Group * Group;

    private static TextureDesc Volume(uint depth, Format format) => new()
    {
        Dimension = Dimension.D3, Width = Side, Height = Side, DepthOrLayers = depth, MipLevels = 1, Format = format, Usage = Usage.Sampled | Usage.Storage,
    };

    private static (TextureDesc, string) OfDistances(uint depth) => (Volume(depth, Format.R16Float), "3D mesh distance fields");
    private static (TextureDesc, string) OfSurfaces(uint depth) => (Volume(depth, Format.Rgba8Unorm), "3D mesh field surfaces");

    public void Write(ReadOnlySpan<byte> distances, ReadOnlySpan<byte> surfaces, in TextureRegion region)
    {
        _device.WriteTexture(Distances, distances, region);
        _device.WriteTexture(Surfaces, surfaces, region);
        if (!_isDeeperMade) return;
        _device.WriteTexture(_deeper![0], distances, region);
        _device.WriteTexture(_deeper![1], surfaces, region);
    }

    protected override void Begin(uint room) => _deeper = new TexturesInMaking(_device, OfDistances(room), OfSurfaces(room));

    protected override bool Make(bool now) => _isDeeperMade = _deeper!.Continue(now);

    protected override void Fill(uint from, uint to)
    {
        from = from / Group * Group;
        _device.UpdateBuffer<uint>(_slices, 0, [from, to, 0, 0]);
        _list.Clear();
        _list.Barrier(_deeper![0], Access.Storage);
        _list.Barrier(_deeper![1], Access.Storage);
        _list.SetPipeline(_copy);
        _list.SetUniformBuffer(0, _slices, 0, SlicesBytes);
        _list.SetTexture(0, Distances, _linear);
        _list.SetTexture(1, Surfaces, _linear);
        _list.SetStorageTexture(0, _deeper![0]);
        _list.SetStorageTexture(1, _deeper![1]);
        _list.Dispatch(Side / Group, Side / Group, ThreadGroups.For(to - from, Group));
        _list.Barrier(_deeper![0], Access.Read);
        _list.Barrier(_deeper![1], Access.Read);
        _device.Submit(_list);
    }

    protected override void TakeOver()
    {
        _device.Destroy(Distances);
        _device.Destroy(Surfaces);
        (Distances, Surfaces, Depth) = (_deeper![0], _deeper[1], Coming);
        (_deeper, _isDeeperMade) = (null, false);
    }

    protected override void Abandon()
    {
        _deeper!.LetGo();
        (_deeper, _isDeeperMade) = (null, false);
    }

    public void Dispose()
    {
        Stop();
        _device.Destroy(_copy);
        _device.Destroy(_slices);
        _device.Destroy(Distances);
        _device.Destroy(Surfaces);
    }
}
