// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A mesh laid onto what is under it instead of drawn as a surface of its own, beside a <c>Transform3D</c>:
/// a crack modelled over a wall's corner, a road marking following a kerb, a stain shaped to a step. Its triangles are
/// drawn once the frame's depth is known, onto the surfaces they lie on or just above, into a buffer the lit passes
/// read: its materials' colour by their alpha, their normal maps, roughness, metal and occlusion, each by its own
/// blend. Decals of a higher <see cref="SortOrder"/> are laid over those of a lower one; box decals over them
/// all.</summary>
[Component(Name = "MeshDecal", SnakeCaseFields = true)]
public struct MeshDecal3D
{
    public Handle<Mesh3D> Mesh;
    /// <summary>How much of the surface's colour the materials' colour replaces, times their alpha.</summary>
    public float ColorBlend = 1;
    /// <summary>How much of the surface's normal the decal's replaces, times the materials' alpha.</summary>
    public float NormalBlend = 1;
    /// <summary>How much of the surface's roughness, metal and occlusion the decal's replace, times the materials'
    /// alpha.</summary>
    public float SurfaceBlend = 1;
    public int SortOrder;
    public bool Visible = true;

    public MeshDecal3D() { }
}

/// <summary>The frame's mesh decals drawn into the decal buffer, a texture array of three layers (mesh-decal-draw.fxs
/// lists them), one pass a layer after the prepass, for decals.fxs to read under the box decals. The buffer is made
/// the first frame that has a mesh decal; each mesh's vertices and indices are kept in buffers of its own from the
/// first frame it is laid; nothing is allocated a frame once the lists are as long as the most draws a frame has
/// had.</summary>
internal sealed class MeshDecalRenderer3D : IDisposable
{
    public const int Layers = 3;
    public const Format BufferFormat = Format.Rgba8Unorm;
    private const uint DrawSlot = 3, DrawBytes = 256;
    private const int FirstDraws = 16;
    /// <summary>What a layer starts as: nothing laid, all of the surface left.</summary>
    private static readonly Color4 Untouched = new(0, 0, 0, 1);
    /// <summary>A mesh decal's vertex: its place, its normal and its place on the pictures.</summary>
    private static readonly VertexAttribute[] Attributes =
        [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.Float3, 12), new(2, VertexFormat.Float2, 24)];
    private const uint VertexStride = 32;
    /// <summary>Over what the decal is laid on as its colours are: what it adds, then what is left.</summary>
    private static readonly BlendState Laid = new(true, BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOp.Add, BlendFactor.Zero,
        BlendFactor.OneMinusSrcAlpha, BlendOp.Add);
    /// <summary>Drawn where its triangles are no farther than the surface, pulled a little toward the eye.</summary>
    private static readonly DepthState OnSurfaces = new(true, false, Compare.GreaterEqual, 64, 1);

    [StructLayout(LayoutKind.Sequential)]
    private struct DrawBlock
    {
        public Vector4 WorldX, WorldY, WorldZ, NormalX, NormalY, NormalZ;
        public uint Material, Layer;
        public float Blend, Unused;
    }

    private struct DecalDraw
    {
        public MeshBuffers Buffers;
        public int FirstIndex, IndexCount, SortOrder, Material;
        public uint Order;
        public Matrix4x4 World;
        public float ColorBlend, NormalBlend, SurfaceBlend;
    }

    private sealed class MeshBuffers(GpuBuffer vertices, GpuBuffer indices)
    {
        public readonly GpuBuffer Vertices = vertices, Indices = indices;
    }

    /// <summary>Draws by their sort order, then by the order their entities were made in.</summary>
    private sealed class ByOrder : IComparer<DecalDraw>
    {
        public static readonly ByOrder Instance = new();

        public int Compare(DecalDraw first, DecalDraw second) =>
            first.SortOrder != second.SortOrder ? first.SortOrder.CompareTo(second.SortOrder) : first.Order.CompareTo(second.Order);
    }

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly ResourceManager _resources;
    private readonly MaterialTable _materials;
    private readonly Dictionary<Mesh3D, MeshBuffers> _meshes = new(ReferenceEqualityComparer.Instance);
    private DecalDraw[] _draws = new DecalDraw[FirstDraws];
    private byte[] _blocks = new byte[FirstDraws * Layers * DrawBytes];
    private GpuBuffer _uniforms;
    private int _uniformCapacity = FirstDraws;
    private Pipeline _pipeline;
    private bool _bindless;
    private Texture _buffer;
    private uint _bufferWidth, _bufferHeight;

    public MeshDecalRenderer3D(Device device, ShaderLibrary3D shaders, ResourceManager resources, MaterialTable materials)
    {
        (_device, _shaders, _resources, _materials) = (device, shaders, resources, materials);
        _uniforms = device.CreateBuffer(BufferKind.Uniform, (nuint)(FirstDraws * Layers * DrawBytes), true, "3D mesh decal draws");
        var untouched = new byte[Layers * 4];
        for (var layer = 0; layer < Layers; layer++) untouched[layer * 4 + 3] = 255;
        Untouched1x1 = device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2Array, Width = 1, Height = 1, DepthOrLayers = Layers, Format = BufferFormat, Usage = Usage.Sampled,
        }, untouched, "3D no mesh decals");
    }

    /// <summary>A decal buffer a texel across with nothing laid in it: what the passes that do not read the frame's
    /// read.</summary>
    public Texture Untouched1x1 { get; }
    /// <summary>The decal buffer once a frame has had mesh decals; until then <see cref="Untouched1x1"/>.</summary>
    public Texture Buffer => _buffer.IsNone ? Untouched1x1 : _buffer;
    public int Count { get; private set; }

    /// <summary>The decal buffer made for a frame <paramref name="width"/> by <paramref name="height"/>, if it is not
    /// that size yet; whether it was.</summary>
    public bool Fit(uint width, uint height)
    {
        if (!_buffer.IsNone && width == _bufferWidth && height == _bufferHeight) return false;
        if (!_buffer.IsNone) _device.Destroy(_buffer);
        (_bufferWidth, _bufferHeight) = (width, height);
        _buffer = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2Array, Width = width, Height = height, DepthOrLayers = Layers, Format = BufferFormat,
            Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D mesh decals");
        return true;
    }

    /// <summary>The pass that draws into <paramref name="layer"/> of <paramref name="buffer"/>, cleared to nothing
    /// laid, tested against <paramref name="depth"/>.</summary>
    public static PassDesc LayerPass(Texture buffer, uint layer, Texture depth)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = buffer, Layer = layer, Load = LoadOp.Clear, ClearColor = Untouched };
        pass.Depth = new DepthAttachment { Texture = depth, Load = LoadOp.Keep };
        return pass;
    }

    /// <summary>The world's visible mesh decals, a draw for each of their meshes' surfaces, in their order; each
    /// draw's three layers' numbers written. Their materials are put in the table before it is uploaded.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, float alpha)
    {
        Count = 0;
        foreach (var chunk in world.Entities.Query<Transform3D, MeshDecal3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var decals = chunk.Column<MeshDecal3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < decals.Length; row++)
            {
                ref readonly var decal = ref decals[row];
                if (!decal.Visible || decal.Mesh.IsNone || _resources.Get(decal.Mesh) is not { } mesh) continue;
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var buffers = BuffersOf(mesh);
                foreach (var surface in mesh.Surfaces)
                {
                    if (Count == _draws.Length) Array.Resize(ref _draws, _draws.Length * 2);
                    _draws[Count++] = new DecalDraw
                    {
                        Buffers = buffers, FirstIndex = surface.FirstIndex, IndexCount = surface.IndexCount, SortOrder = decal.SortOrder,
                        Material = _materials.Resolve(surface.Material).Index, Order = entities[row].Index, World = placed.Matrix,
                        ColorBlend = Math.Clamp(decal.ColorBlend, 0, 1), NormalBlend = Math.Clamp(decal.NormalBlend, 0, 1),
                        SurfaceBlend = Math.Clamp(decal.SurfaceBlend, 0, 1),
                    };
                }
            }
        }
        if (Count == 0) return;
        Array.Sort(_draws, 0, Count, ByOrder.Instance);
        Write();
    }

    /// <summary>The pipeline for pictures from the table or from the array, made the first time it is asked for.</summary>
    public void MakePipeline(bool bindless, Format depthFormat)
    {
        if (!_pipeline.IsNone && bindless == _bindless) return;
        if (!_pipeline.IsNone) _device.Destroy(_pipeline);
        _bindless = bindless;
        var name = bindless ? "mesh-decal" : "mesh-decal-array";
        var (shader, _) = _shaders.Create(name);
        _pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader,
            Attributes = Attributes,
            Buffers = [new VertexBufferLayout(VertexStride)],
            Depth = OnSurfaces,
            Blend = Laid,
            Cull = Cull.None,
            ColorFormats = [BufferFormat],
            DepthFormat = depthFormat,
            Label = name,
        });
        _device.Destroy(shader);
    }

    public void Use(CommandList list) => list.SetPipeline(_pipeline);

    /// <summary>The decals into <paramref name="layer"/> of the pass begun, once <see cref="Use"/> has set the pipeline
    /// and the view and the materials' pictures are bound.</summary>
    public void Draw(CommandList list, uint layer)
    {
        for (var at = 0; at < Count; at++)
        {
            ref readonly var draw = ref _draws[at];
            list.SetUniformBuffer(DrawSlot, _uniforms, (uint)((at * Layers + (int)layer) * DrawBytes), (uint)Unsafe.SizeOf<DrawBlock>());
            list.SetVertexBuffer(0, draw.Buffers.Vertices);
            list.SetIndexBuffer(draw.Buffers.Indices, IndexFormat.U32);
            list.DrawIndexed((uint)draw.IndexCount, 1, (uint)draw.FirstIndex, 0);
        }
    }

    /// <summary>Each draw's numbers, once a layer: its rows, its normals' rows, its material, the layer and that
    /// layer's blend.</summary>
    private void Write()
    {
        if (Count > _uniformCapacity)
        {
            _uniformCapacity = Math.Max(Count, _uniformCapacity * 2);
            _device.Destroy(_uniforms);
            _uniforms = _device.CreateBuffer(BufferKind.Uniform, (nuint)(_uniformCapacity * Layers * DrawBytes), true, "3D mesh decal draws");
            _blocks = new byte[_uniformCapacity * Layers * DrawBytes];
        }
        for (var at = 0; at < Count; at++)
        {
            ref readonly var draw = ref _draws[at];
            var block = new DrawBlock { Material = (uint)draw.Material };
            GpuScene.Rows(draw.World, out block.WorldX, out block.WorldY, out block.WorldZ);
            var turned = Matrix4x4.Invert(draw.World, out var inverse) ? Matrix4x4.Transpose(inverse) : draw.World;
            GpuScene.Rows(turned, out block.NormalX, out block.NormalY, out block.NormalZ);
            for (var layer = 0; layer < Layers; layer++)
            {
                block.Layer = (uint)layer;
                block.Blend = layer switch { 0 => draw.ColorBlend, 1 => draw.NormalBlend, _ => draw.SurfaceBlend };
                MemoryMarshal.Write(_blocks.AsSpan((at * Layers + layer) * (int)DrawBytes), in block);
            }
        }
        _device.UpdateBuffer<byte>(_uniforms, 0, _blocks.AsSpan(0, Count * Layers * (int)DrawBytes));
    }

    /// <summary>A mesh's vertices and indices on the GPU, made the first time it is laid.</summary>
    private MeshBuffers BuffersOf(Mesh3D mesh)
    {
        if (_meshes.TryGetValue(mesh, out var kept)) return kept;
        var vertices = new float[mesh.VertexCount * (int)(VertexStride / sizeof(float))];
        for (var at = 0; at < mesh.VertexCount; at++)
        {
            var (place, normal) = (mesh.Positions[at], mesh.Normals.Length > at ? mesh.Normals[at] : Vector3.UnitY);
            var uv = mesh.Uvs.Length > at ? mesh.Uvs[at] : Vector2.Zero;
            var start = at * (int)(VertexStride / sizeof(float));
            (vertices[start], vertices[start + 1], vertices[start + 2]) = (place.X, place.Y, place.Z);
            (vertices[start + 3], vertices[start + 4], vertices[start + 5]) = (normal.X, normal.Y, normal.Z);
            (vertices[start + 6], vertices[start + 7]) = (uv.X, uv.Y);
        }
        var made = new MeshBuffers(
            _device.CreateBuffer<float>(BufferKind.Vertex, vertices, label: $"3D mesh decal {mesh.Name}"),
            _device.CreateBuffer<uint>(BufferKind.Index, mesh.Indices, label: $"3D mesh decal {mesh.Name} indices"));
        _meshes.Add(mesh, made);
        mesh.LetGo += Forget;
        return made;
    }

    private void Forget(Mesh3D mesh)
    {
        mesh.LetGo -= Forget;
        if (!_meshes.Remove(mesh, out var buffers)) return;
        _device.Destroy(buffers.Vertices);
        _device.Destroy(buffers.Indices);
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes.Keys.ToArray()) Forget(mesh);
        _device.Destroy(_uniforms);
        _device.Destroy(Untouched1x1);
        if (!_buffer.IsNone) _device.Destroy(_buffer);
        if (!_pipeline.IsNone) _device.Destroy(_pipeline);
    }
}
