// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A picture of where gathered meshes are seen, drawn by a shader that has a place on the picture for each: what tools draw over a finished picture by.</summary>
internal sealed class MeshMask3D : IDisposable
{
    /// <summary>A place on the picture is given as the rows of its matrix.</summary>
    private const int Rows = 4, PlaceBytes = Rows * 4 * sizeof(float);
    private const int FirstRoom = 16;
    /// <summary>How far apart the uniforms of two groups stand, as every card takes it.</summary>
    private const uint ColourStride = 256;
    private const Format DepthFormat = Format.Depth32Float;

    /// <param name="Colour">Given to the shader, for one that asks for it.</param>
    public readonly record struct Group(StoodMeshes3D Meshes, Vector4 Colour);

    private readonly string _label;
    private readonly Device _device;
    private readonly Shader _shader;
    private readonly Pipeline _pipeline;
    private readonly Format _format;
    private readonly bool _nearestWins, _hasColours, _readsDepth;
    private Matrix4x4[] _onPicture = [];
    private GpuBuffer _places, _colours;
    private int _room = FirstRoom, _colourRoom;
    private Texture _picture, _ownDepth;
    private uint _width, _height;

    /// <param name="shader">The name of its file: it may read how far away what is seen is, and a group's colour.</param>
    /// <param name="nearestWins">The picture has the nearest of them at each pixel; else any.</param>
    public MeshMask3D(GraphicsDevice graphics, string shader, Format format, bool nearestWins, string label)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        (_device, _format, _nearestWins, _label) = (graphics.Device, format, nearestWins, label);
        (_shader, var module) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(MeshMask3D).Assembly, shader), label);
        (_hasColours, _readsDepth) = (module.Blocks.Length > 0, module.Textures.Length > 0);
        _pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = _shader, Cull = Cull.None, ColorFormats = [format], Label = label,
            Depth = nearestWins ? new DepthState(true, true, Compare.Greater) : default, DepthFormat = nearestWins ? DepthFormat : Format.None,
            UniformBlocks = [.. module.Blocks.Select(static block => block.Name)], Textures = [.. module.Textures.Select(static texture => texture.Name)],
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

    /// <summary>Draws all of <paramref name="groups"/> into <see cref="Picture"/>.</summary>
    /// <param name="depth">How far away what is seen is, for a shader that reads it.</param>
    /// <returns>False where there is no mesh, and nothing was drawn.</returns>
    public bool Draw(CommandList commands, ReadOnlySpan<Group> groups, ViewCamera3D camera, uint width, uint height, Texture depth = default)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var count = 0;
        foreach (var group in groups) count += group.Meshes.Count;
        if (count == 0) return false;
        Fit(width, height);
        Upload(groups, count, CameraView3D.From(camera.Lens, camera.Placed, width, height, 0).PlainViewProjection);

        commands.BeginPass(new RenderTarget(default, _picture, _width, _height, new Color4(0, 0, 0, 0)).Pass() with { Depth = _nearestWins ? new DepthAttachment { Texture = _ownDepth, Load = LoadOp.Clear, ClearDepth = 0 } : default });
        commands.SetViewport(new Viewport(0, 0, _width, _height));
        commands.SetPipeline(_pipeline);
        if (_readsDepth) commands.SetTexture(0, depth, Sampler);
        var first = 0;
        for (var at = 0; at < groups.Length; at++)
        {
            if (_hasColours) commands.SetUniformBuffer(0, _colours, (uint)at * ColourStride, (uint)Marshal.SizeOf<Vector4>());
            foreach (var (shape, places) in groups[at].Meshes.Placed)
            {
                if (places.Count == 0) continue;
                commands.SetVertexBuffer(0, shape.Corners);
                commands.SetVertexBuffer(1, _places, (uint)(first * PlaceBytes));
                commands.SetIndexBuffer(shape.Indices, IndexFormat.U32);
                commands.DrawIndexed(shape.Count, (uint)places.Count);
                first += places.Count;
            }
        }
        commands.EndPass();
        return true;
    }

    private void Fit(uint width, uint height)
    {
        if (!_picture.IsNone && (width, height) == (_width, _height)) return;
        LetGoOfPictures();
        (_width, _height) = (width, height);
        _picture = Made(_format, Usage.RenderTarget | Usage.Sampled);
        if (_nearestWins) _ownDepth = Made(DepthFormat, Usage.RenderTarget);

        Texture Made(Format format, Usage usage) =>
            _device.CreateTexture(new TextureDesc { Dimension = Dimension.D2, Width = width, Height = height, Format = format, Usage = usage }, label: _label);
    }

    private void LetGoOfPictures()
    {
        if (!_picture.IsNone) _device.Destroy(_picture);
        if (!_ownDepth.IsNone) _device.Destroy(_ownDepth);
        (_picture, _ownDepth) = (default, default);
    }

    private void Upload(ReadOnlySpan<Group> groups, int count, in Matrix4x4 seen)
    {
        if (_room < count)
        {
            _room = (int)BitOperations.RoundUpToPowerOf2((uint)count);
            _device.Destroy(_places);
            _places = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * PlaceBytes), true, _label);
        }
        if (_onPicture.Length < count) _onPicture = new Matrix4x4[_room];
        var first = 0;
        foreach (var group in groups)
            foreach (var places in group.Meshes.Placed.Values)
                foreach (ref readonly var place in CollectionsMarshal.AsSpan(places)) _onPicture[first++] = place * seen;
        _device.UpdateBuffer<Matrix4x4>(_places, 0, _onPicture.AsSpan(0, count));
        if (_hasColours) UploadColours(groups);
    }

    private void UploadColours(ReadOnlySpan<Group> groups)
    {
        if (_colourRoom < groups.Length)
        {
            if (!_colours.IsNone) _device.Destroy(_colours);
            _colourRoom = (int)BitOperations.RoundUpToPowerOf2((uint)groups.Length);
            _colours = _device.CreateBuffer(BufferKind.Uniform, (nuint)(_colourRoom * ColourStride), true, _label);
        }
        for (var at = 0; at < groups.Length; at++)
        {
            var colour = groups[at].Colour;
            _device.UpdateBuffer<Vector4>(_colours, (nuint)(at * ColourStride), new ReadOnlySpan<Vector4>(in colour));
        }
    }

    public void Dispose()
    {
        LetGoOfPictures();
        if (!_colours.IsNone) _device.Destroy(_colours);
        _device.Destroy(_places);
        _device.Destroy(Sampler);
        _device.Destroy(_pipeline);
        _device.Destroy(_shader);
    }
}
