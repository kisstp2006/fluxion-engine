// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A picture of where chosen meshes are seen, white on black: what a tool's <see cref="Outline3D"/> and <see cref="Veil3D"/> are drawn by. A mesh that
/// bends with a skeleton is in it as it was made, not as it is posed.</summary>
internal sealed class ChosenMask3D : IDisposable
{
    private const string WholeShader = "Fluxion.Renderer3D.outline-mask.fxs", SeenShader = "Fluxion.Renderer3D.veil-mask.fxs";
    /// <summary>A place on the picture is given as the rows of its matrix.</summary>
    private const int Rows = 4, PlaceBytes = Rows * 4 * sizeof(float);
    private const int FirstRoom = 16;

    private readonly record struct Shape(GpuBuffer Corners, GpuBuffer Indices, uint Count);
    /// <summary>Those of one shape, by where each is in the world.</summary>
    private readonly Dictionary<Shape, List<Matrix4x4>> _placed = [];
    private Matrix4x4[] _onPicture = [];
    /// <summary>What <see cref="_placed"/> was gathered from; null where a mesh was not there yet or went.</summary>
    private (IReadOnlyList<Entity> Chosen, int Changes)? _gathered;
    private readonly HashSet<EntityId> _met = [];

    private readonly string _label;
    private readonly bool _isHidden;
    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly Shader _shader;
    private readonly Pipeline _pipeline;
    private readonly Dictionary<Mesh3D, Shape> _shapes = [];
    private GpuBuffer _places;
    private int _room = FirstRoom;
    private Texture _picture;
    private uint _width, _height;

    /// <param name="isHidden">What stands before the chosen ones hides them; else they are in it whole.</param>
    public ChosenMask3D(GraphicsDevice graphics, ResourceManager resources, bool isHidden, string label)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        (_device, _resources, _isHidden, _label) = (graphics.Device, resources, isHidden, label);
        (_shader, _) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(ChosenMask3D).Assembly, isHidden ? SeenShader : WholeShader), label);
        _pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = _shader, Cull = Cull.None, ColorFormats = [Format.R8Unorm], Label = label,
            Attributes =
            [
                new(0, VertexFormat.Float3, 0, 0),
                .. Enumerable.Range(0, Rows).Select(row => new VertexAttribute((uint)row + 1, VertexFormat.Float4, (uint)(row * PlaceBytes / Rows), 1)),
            ],
            Buffers = [new((uint)Marshal.SizeOf<Vector3>()), new(PlaceBytes, VertexStep.PerInstance)],
        });
        _places = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * PlaceBytes), true, label);
        Sampler = _device.CreateSampler(Samplers3D.LinearOfFirst);
    }

    public Texture Picture => _picture;
    public Sampler Sampler { get; }

    /// <summary>Draws the meshes of <paramref name="chosen"/> and of all that hangs from them into <see cref="Picture"/>. Those that are not visible are not in it.</summary>
    /// <param name="depth">How far away what is seen is, for a mask of what is not hidden.</param>
    /// <param name="changes">Another number each time something in the world changed. With the number and the list of the last time only the
    /// camera is another, and thousands of things are not looked at again; null where nobody counts.</param>
    /// <returns>False where there is none, and nothing was drawn.</returns>
    public bool Draw(CommandList commands, IReadOnlyList<Entity> chosen, ViewCamera3D camera, uint width, uint height, int? changes, Texture depth = default)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(camera);
        if (changes is null || _gathered is not { } last || last.Chosen != chosen || last.Changes != changes)
        {
            foreach (var places in _placed.Values) places.Clear();
            _met.Clear();
            _gathered = (chosen, changes ?? 0);
            foreach (var entity in chosen) Gather(entity);
        }
        if (_placed.Values.All(places => places.Count == 0)) return false;
        Fit(width, height);
        Upload(CameraView3D.From(camera.Lens, camera.Placed, width, height, 0).PlainViewProjection);

        commands.BeginPass(new RenderTarget(default, _picture, _width, _height, new Color4(0, 0, 0, 0)).Pass());
        commands.SetViewport(new Viewport(0, 0, _width, _height));
        commands.SetPipeline(_pipeline);
        if (_isHidden) commands.SetTexture(0, depth, Sampler);
        var first = 0;
        foreach (var (shape, places) in _placed)
        {
            if (places.Count == 0) continue;
            commands.SetVertexBuffer(0, shape.Corners);
            commands.SetVertexBuffer(1, _places, (uint)(first * PlaceBytes));
            commands.SetIndexBuffer(shape.Indices, IndexFormat.U32);
            commands.DrawIndexed(shape.Count, (uint)places.Count);
            first += places.Count;
        }
        commands.EndPass();
        return true;
    }

    private void Gather(Entity entity)
    {
        // One that is chosen itself and hangs from another chosen one is drawn once.
        if (!entity.IsAlive || !_met.Add(entity.Id)) return;
        if (entity.TryGet<MeshInstance3D>(out var instance) && instance.Value.Visible && !instance.Value.Mesh.IsNone)
        {
            var mesh = _resources.Get(instance.Value.Mesh);
            if (mesh is null) _gathered = null;
            else if (mesh.Indices.Length > 0 && entity.TryGet<Transform3D>(out var local)
                && entity.World.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, entity.World.Time.Alpha, out var placed))
                Place(ShapeOf(mesh), placed.Matrix);
        }
        foreach (var child in entity.Children) Gather(child);
    }

    private void Place(in Shape shape, in Matrix4x4 inWorld)
    {
        if (!_placed.TryGetValue(shape, out var places)) _placed[shape] = places = [];
        places.Add(inWorld);
    }

    private Shape ShapeOf(Mesh3D mesh)
    {
        if (_shapes.TryGetValue(mesh, out var shape)) return shape;
        shape = new Shape(_device.CreateBuffer<Vector3>(BufferKind.Vertex, mesh.Positions, false, 0, _label),
                          _device.CreateBuffer<uint>(BufferKind.Index, mesh.Indices, false, 0, _label), (uint)mesh.Indices.Length);
        mesh.LetGo += Forget;
        return _shapes[mesh] = shape;
    }

    private void Forget(Mesh3D mesh)
    {
        mesh.LetGo -= Forget;
        _gathered = null;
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
        }, label: _label);
    }

    private void Upload(in Matrix4x4 seen)
    {
        var count = _placed.Values.Sum(places => places.Count);
        if (_room < count)
        {
            _room = (int)BitOperations.RoundUpToPowerOf2((uint)count);
            _device.Destroy(_places);
            _places = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * PlaceBytes), true, _label);
        }
        if (_onPicture.Length < count) _onPicture = new Matrix4x4[_room];
        var first = 0;
        foreach (var places in _placed.Values)
            foreach (ref readonly var place in CollectionsMarshal.AsSpan(places)) _onPicture[first++] = place * seen;
        _device.UpdateBuffer<Matrix4x4>(_places, 0, _onPicture.AsSpan(0, count));
    }

    public void Dispose()
    {
        foreach (var mesh in _shapes.Keys.ToArray()) Forget(mesh);
        if (!_picture.IsNone) _device.Destroy(_picture);
        _device.Destroy(_places);
        _device.Destroy(Sampler);
        _device.Destroy(_pipeline);
        _device.Destroy(_shader);
    }
}
