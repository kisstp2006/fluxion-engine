// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Draws an edge round chosen meshes over a finished picture of their world, for a tool to show what is picked. The
/// edge goes round all of what is chosen as one, and shows through whatever stands before it. A mesh that bends with a
/// skeleton is outlined as it was made, not as it is posed.</summary>
public sealed class Outline3D : IDisposable
{
    private const string Label = "outline";
    private const string MaskShader = "Fluxion.Renderer3D.outline-mask.fxs", EdgeShader = "Fluxion.Renderer3D.outline-edge.fxs";
    /// <summary>A place on the picture is given as the rows of its matrix.</summary>
    private const int Rows = 4, PlaceBytes = Rows * 4 * sizeof(float);
    private const int FirstRoom = 16;

    /// <summary>The widest edge: how far outline-edge.fxs looks.</summary>
    public const float MostWidth = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct EdgeBlock
    {
        public Vector4 Color;
        public float Width;
        private readonly Vector3 _unused;
    }

    private readonly record struct Shape(GpuBuffer Corners, GpuBuffer Indices, uint Count);
    /// <summary>Those of one shape, by where each is on the picture.</summary>
    private readonly Dictionary<Shape, List<Matrix4x4>> _placed = [];
    private readonly HashSet<EntityId> _met = [];

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly Shader _maskShader;
    private readonly Pipeline _mask, _edge;
    private readonly GpuBuffer _edgeBlock;
    private readonly Sampler _sampler;
    private readonly CommandList _commands = new();
    private readonly Dictionary<Mesh3D, Shape> _shapes = [];
    private GpuBuffer _places;
    private int _room = FirstRoom;
    private Texture _picture;
    private uint _width, _height;

    public Outline3D(GraphicsDevice graphics, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        (_device, _resources) = (graphics.Device, resources);
        var (shader, _) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(Outline3D).Assembly, MaskShader), Label);
        _maskShader = shader;
        _mask = _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Cull = Cull.None, ColorFormats = [Format.R8Unorm], Label = Label,
            Attributes =
            [
                new(0, VertexFormat.Float3, 0, 0),
                .. Enumerable.Range(0, Rows).Select(row => new VertexAttribute((uint)row + 1, VertexFormat.Float4, (uint)(row * PlaceBytes / Rows), 1)),
            ],
            Buffers = [new((uint)Marshal.SizeOf<Vector3>()), new(PlaceBytes, VertexStep.PerInstance)],
        });
        _edge = graphics.CreatePicturePipeline(typeof(Outline3D).Assembly, EdgeShader, GraphicsDevice.ColorFormat, BlendState.Alpha);
        _edgeBlock = _device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<EdgeBlock>(), true, Label);
        _places = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * PlaceBytes), true, Label);
        _sampler = _device.CreateSampler(Samplers3D.LinearOfFirst);
    }

    /// <summary>The edge's colour, as the screen shows it.</summary>
    public Vector4 Color { get; set; } = Vector4.One;

    /// <summary>In pixels, up to <see cref="MostWidth"/>.</summary>
    public float Width { get; set; } = 2;

    /// <summary>Draws the edge round the meshes of <paramref name="chosen"/> and of all that hangs from them, as
    /// <paramref name="camera"/> sees them, over <paramref name="target"/>. Hidden ones have none.</summary>
    public void Draw(IReadOnlyList<Entity> chosen, ViewCamera3D camera, in RenderTarget target)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(camera);
        foreach (var places in _placed.Values) places.Clear();
        _met.Clear();
        var seen = CameraView3D.From(camera.Lens, camera.Placed, target.Width, target.Height, 0).PlainViewProjection;
        foreach (var entity in chosen) Gather(entity, seen);
        if (_placed.Values.All(places => places.Count == 0)) return;
        Fit(target.Width, target.Height);
        Upload();

        _commands.Clear();
        _commands.BeginPass(new RenderTarget(default, _picture, _width, _height, new Color4(0, 0, 0, 0)).Pass());
        _commands.SetViewport(new Viewport(0, 0, _width, _height));
        _commands.SetPipeline(_mask);
        var first = 0;
        foreach (var (shape, places) in _placed)
        {
            if (places.Count == 0) continue;
            _commands.SetVertexBuffer(0, shape.Corners);
            _commands.SetVertexBuffer(1, _places, (uint)(first * PlaceBytes));
            _commands.SetIndexBuffer(shape.Indices, IndexFormat.U32);
            _commands.DrawIndexed(shape.Count, (uint)places.Count);
            first += places.Count;
        }
        _commands.EndPass();
        _commands.BeginPass((target with { Clear = null }).Pass());
        _commands.SetViewport(new Viewport(0, 0, target.Width, target.Height));
        _commands.SetPipeline(_edge);
        _commands.SetUniformBuffer(0, _edgeBlock);
        _commands.SetTexture(0, _picture, _sampler);
        _commands.Draw(3);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    private void Gather(Entity entity, in Matrix4x4 seen)
    {
        // One that is chosen itself and hangs from another chosen one is drawn once.
        if (!entity.IsAlive || !_met.Add(entity.Id)) return;
        if (entity.TryGet<MeshInstance3D>(out var instance) && instance.Value.Visible && !instance.Value.Mesh.IsNone && _resources.Get(instance.Value.Mesh) is { Indices.Length: > 0 } mesh
            && entity.TryGet<Transform3D>(out var local)
            && entity.World.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, entity.World.Time.Alpha, out var placed))
            Place(ShapeOf(mesh), placed.Matrix * seen);
        foreach (var child in entity.Children) Gather(child, seen);
    }

    private void Place(in Shape shape, in Matrix4x4 onPicture)
    {
        if (!_placed.TryGetValue(shape, out var places)) _placed[shape] = places = [];
        places.Add(onPicture);
    }

    private Shape ShapeOf(Mesh3D mesh)
    {
        if (_shapes.TryGetValue(mesh, out var shape)) return shape;
        shape = new Shape(_device.CreateBuffer<Vector3>(BufferKind.Vertex, mesh.Positions, false, 0, Label),
                          _device.CreateBuffer<uint>(BufferKind.Index, mesh.Indices, false, 0, Label), (uint)mesh.Indices.Length);
        mesh.LetGo += Forget;
        return _shapes[mesh] = shape;
    }

    private void Forget(Mesh3D mesh)
    {
        mesh.LetGo -= Forget;
        if (!_shapes.Remove(mesh, out var shape)) return;
        _placed.Remove(shape);
        _device.Destroy(shape.Corners);
        _device.Destroy(shape.Indices);
    }

    private void Fit(uint width, uint height)
    {
        if (!_picture.IsNone && (width, height) == (_width, _height)) return;
        if (!_picture.IsNone) _device.Destroy(_picture);
        (_width, _height) = (width, height);
        _picture = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2, Width = width, Height = height, Format = Format.R8Unorm, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: Label);
    }

    private void Upload()
    {
        var count = _placed.Values.Sum(places => places.Count);
        if (_room < count)
        {
            _room = (int)BitOperations.RoundUpToPowerOf2((uint)count);
            _device.Destroy(_places);
            _places = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * PlaceBytes), true, Label);
        }
        var first = 0;
        foreach (var places in _placed.Values)
        {
            if (places.Count > 0) _device.UpdateBuffer<Matrix4x4>(_places, (nuint)(first * PlaceBytes), CollectionsMarshal.AsSpan(places));
            first += places.Count;
        }
        var block = new EdgeBlock { Color = Color, Width = Math.Clamp(Width, 0, MostWidth) };
        _device.UpdateBuffer<EdgeBlock>(_edgeBlock, 0, new ReadOnlySpan<EdgeBlock>(in block));
    }

    public void Dispose()
    {
        foreach (var mesh in _shapes.Keys.ToArray()) Forget(mesh);
        if (!_picture.IsNone) _device.Destroy(_picture);
        _device.Destroy(_places);
        _device.Destroy(_edgeBlock);
        _device.Destroy(_sampler);
        _device.Destroy(_mask);
        _device.Destroy(_edge);
        _device.Destroy(_maskShader);
    }
}
