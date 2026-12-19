// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// The eye's <see cref="HiddenArea3D"/> as its renderer draws it, made again when the area, the eye's lens or the drawn
/// size changes. The hidden triangles are painted over the picture at the clear colour (lens-clear.fxs) and into the
/// depth handed to the headset at nothing (lens-depth.fxs). The tiles of <see cref="TilePixels"/> it hides together with
/// every tile round them have their depth filled at the near plane before the prepass, so that no surface is drawn,
/// shaded or lit there, and the passes that read the depth leave them out (lighting.fxs, <c>lens_prefilled</c>). The
/// ring of hidden tiles next to what the eye sees is shaded as before: what the gathering, the antialiasing and the
/// filters read around a seen pixel stays as it was.
/// </summary>
internal sealed class LensMask3D(Device device, ShaderLibrary3D shaders) : IDisposable
{
    public const int TilePixels = 8;
    private const int TriangleCorners = 3;
    private static readonly VertexAttribute[] Corner = [new(0, VertexFormat.Float3)];
    private static readonly uint CornerStride = (uint)Unsafe.SizeOf<Vector3>();
    private static readonly DepthState Overwrite = new(true, true, Compare.Always);
    private static readonly DepthState NoDepth = new(false, false);

    private readonly List<Vector3> _corners = [];
    private byte[] _hidden = [];
    private bool[] _full = [];
    private GpuBuffer _buffer;
    private Pipeline _depth, _clear;
    private Format _depthFormat, _clearFormat;
    private HiddenArea3D? _area;
    private int _revision;
    private FieldOfView3D _lens;
    private uint _width, _height;

    /// <summary>Whether the eye this frame draws hides anything.</summary>
    public bool On { get; private set; }

    /// <summary>The hidden triangles' corners, first in the buffer, at depth nought.</summary>
    public uint TrianglesCorners { get; private set; }

    /// <summary>The corners of the rectangles over the filled tiles, after the triangles', at depth one.</summary>
    public uint TilesCorners { get; private set; }

    /// <summary>The tiles filled, in which nothing is shaded, and those the drawn picture has.</summary>
    public int FilledTiles { get; private set; }
    public int Tiles { get; private set; }

    /// <summary>Readies the frame: for an eye, its area made again where it changed; for a picture that is not an eye's,
    /// nothing hidden.</summary>
    public void Prepare(bool stereo, in StereoEye3D eye, uint width, uint height)
    {
        if (stereo) Update(eye.Hidden, eye.Lens, width, height);
        On = stereo && TrianglesCorners > 0;
    }

    /// <summary>Clears <paramref name="depth"/>, <paramref name="width"/> by <paramref name="height"/>, to nothing and
    /// fills the hidden tiles at the near plane, before the prepass.</summary>
    public void FillDepth(CommandList list, Texture depth, Format format, uint width, uint height)
    {
        list.BeginPass(new PassDesc { Depth = new DepthAttachment { Texture = depth, Load = LoadOp.Clear, ClearDepth = 0 } });
        list.SetViewport(new Viewport(0, 0, width, height));
        if (TilesCorners > 0)
        {
            list.SetPipeline(DepthPipeline(format));
            list.SetVertexBuffer(0, _buffer);
            list.Draw(TilesCorners, 1, TrianglesCorners);
        }
        list.EndPass();
    }

    /// <summary>The hidden triangles at the eyes' clear colour, black, into the picture of <paramref name="format"/> the
    /// pass begun draws, over its whole viewport.</summary>
    public void PaintColour(CommandList list, Format format) => Paint(list, ClearPipeline(format));

    /// <summary>The hidden triangles at no depth into the depth of <paramref name="format"/> the pass begun draws.</summary>
    public void PaintDepth(CommandList list, Format format) => Paint(list, DepthPipeline(format));

    private void Paint(CommandList list, Pipeline pipeline)
    {
        list.SetPipeline(pipeline);
        list.SetVertexBuffer(0, _buffer);
        list.Draw(TrianglesCorners);
    }

    private void Update(HiddenArea3D? area, in FieldOfView3D lens, uint width, uint height)
    {
        if (area == _area && (area is null || area.Revision == _revision) && lens == _lens && width == _width && height == _height) return;
        (_area, _revision, _lens, _width, _height) = (area, area?.Revision ?? 0, lens, width, height);
        (TrianglesCorners, TilesCorners, FilledTiles, Tiles) = (0, 0, 0, 0);
        _corners.Clear();
        if (!_buffer.IsNone) device.Destroy(_buffer);
        _buffer = default;
        var (left, right, up, down) = (MathF.Tan(lens.Left), MathF.Tan(lens.Right), MathF.Tan(lens.Up), MathF.Tan(lens.Down));
        if (area is null || area.IsEmpty || !(right > left) || !(up > down) || width == 0 || height == 0) return;

        var pixels = (int)(width * height);
        if (_hidden.Length < pixels) _hidden = new byte[pixels];
        Array.Clear(_hidden, 0, pixels);
        var size = new Vector2(width, height);
        // A point of the area on the picture, in pixels from its top left.
        Vector2 Placed(Vector2 tangent) => new Vector2((tangent.X - left) / (right - left), (up - tangent.Y) / (up - down)) * size;
        var points = area.Points;
        var corners = area.Corners;
        for (var first = 0; first < corners.Length; first += TriangleCorners)
        {
            if (corners[first] >= points.Length || corners[first + 1] >= points.Length || corners[first + 2] >= points.Length) continue;
            var (a, b, c) = (Placed(points[(int)corners[first]]), Placed(points[(int)corners[first + 1]]), Placed(points[(int)corners[first + 2]]));
            foreach (var corner in (ReadOnlySpan<Vector2>)[a, b, c]) _corners.Add(OnPicture(corner, size, 0));
            Hide(a, b, c);
        }
        TrianglesCorners = (uint)_corners.Count;
        if (TrianglesCorners == 0) return;
        FillTiles(size);
        TilesCorners = (uint)_corners.Count - TrianglesCorners;
        _buffer = device.CreateBuffer<Vector3>(BufferKind.Vertex, CollectionsMarshal.AsSpan(_corners), label: "3D lens's hidden area");
    }

    /// <summary>A place on the picture in pixels as the vertex shader takes it, at <paramref name="depth"/>.</summary>
    private static Vector3 OnPicture(Vector2 place, Vector2 size, float depth) => new(place.X / size.X * 2 - 1, 1 - place.Y / size.Y * 2, depth);

    /// <summary>Marks the pixels whose middles the triangle covers, a row at a time.</summary>
    private void Hide(Vector2 a, Vector2 b, Vector2 c)
    {
        var (width, height) = ((int)_width, (int)_height);
        var top = Math.Max((int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - 0.5f), 0);
        var bottom = Math.Min((int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) - 0.5f), height);
        ReadOnlySpan<(Vector2 From, Vector2 To)> edges = [(a, b), (b, c), (c, a)];
        for (var row = top; row < bottom; row++)
        {
            var middle = row + 0.5f;
            var (from, to) = (float.MaxValue, float.MinValue);
            foreach (var (start, end) in edges)
            {
                if ((start.Y <= middle) == (end.Y <= middle)) continue;
                var across = start.X + (middle - start.Y) * (end.X - start.X) / (end.Y - start.Y);
                (from, to) = (MathF.Min(from, across), MathF.Max(to, across));
            }
            if (!(to > from)) continue;
            var first = Math.Max((int)MathF.Ceiling(from - 0.5f), 0);
            var last = Math.Min((int)MathF.Ceiling(to - 0.5f), width);
            if (last > first) _hidden.AsSpan(row * width + first, last - first).Fill(1);
        }
    }

    /// <summary>The rectangles, a run of tiles along each row of tiles, over the tiles hidden with all eight round them
    /// (off the picture counts as hidden), after the triangles' corners.</summary>
    private void FillTiles(Vector2 size)
    {
        var (width, height) = ((int)_width, (int)_height);
        var (across, down) = ((width + TilePixels - 1) / TilePixels, (height + TilePixels - 1) / TilePixels);
        Tiles = across * down;
        if (_full.Length < Tiles) _full = new bool[Tiles];
        for (var tileRow = 0; tileRow < down; tileRow++)
            for (var tile = 0; tile < across; tile++)
            {
                var (x, y) = (tile * TilePixels, tileRow * TilePixels);
                var (wide, tall) = (Math.Min(TilePixels, width - x), Math.Min(TilePixels, height - y));
                var full = true;
                for (var row = y; row < y + tall && full; row++) full = _hidden.AsSpan(row * width + x, wide).IndexOf((byte)0) < 0;
                _full[tileRow * across + tile] = full;
            }
        bool Full(int tile, int tileRow) => tile < 0 || tileRow < 0 || tile >= across || tileRow >= down || _full[tileRow * across + tile];
        bool Filled(int tile, int tileRow)
        {
            for (var row = tileRow - 1; row <= tileRow + 1; row++)
                for (var column = tile - 1; column <= tile + 1; column++)
                    if (!Full(column, row)) return false;
            return true;
        }
        for (var tileRow = 0; tileRow < down; tileRow++)
            for (var tile = 0; tile < across; tile++)
            {
                if (!Filled(tile, tileRow)) continue;
                var start = tile;
                while (tile + 1 < across && Filled(tile + 1, tileRow)) tile++;
                FilledTiles += tile - start + 1;
                var topLeft = new Vector2(start * TilePixels, tileRow * TilePixels);
                var bottomRight = Vector2.Min(new Vector2((tile + 1) * TilePixels, (tileRow + 1) * TilePixels), size);
                var (topRight, bottomLeft) = (new Vector2(bottomRight.X, topLeft.Y), new Vector2(topLeft.X, bottomRight.Y));
                foreach (var corner in (ReadOnlySpan<Vector2>)[topLeft, topRight, bottomRight, topLeft, bottomRight, bottomLeft])
                    _corners.Add(OnPicture(corner, size, 1));
            }
    }

    private Pipeline DepthPipeline(Format format)
    {
        if (_depth.IsNone || format != _depthFormat)
        {
            Replace(ref _depth, Make("lens-depth", Overwrite, [], format, depthOnly: true));
            _depthFormat = format;
        }
        return _depth;
    }

    private Pipeline ClearPipeline(Format format)
    {
        if (_clear.IsNone || format != _clearFormat)
        {
            Replace(ref _clear, Make("lens-clear", NoDepth, [format], Format.None, depthOnly: false));
            _clearFormat = format;
        }
        return _clear;
    }

    private Pipeline Make(string name, DepthState depth, Format[] colours, Format depthFormat, bool depthOnly)
    {
        var (shader, _) = shaders.Create(name, depthOnly: depthOnly);
        var pipeline = device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Attributes = Corner, Buffers = [new VertexBufferLayout(CornerStride)], Depth = depth, Cull = Cull.None,
            ColorFormats = colours, DepthFormat = depthFormat, Label = name,
        });
        device.Destroy(shader);
        return pipeline;
    }

    private void Replace(ref Pipeline pipeline, Pipeline made)
    {
        if (!pipeline.IsNone) device.Destroy(pipeline);
        pipeline = made;
    }

    public void Dispose()
    {
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_depth, _clear])
            if (!pipeline.IsNone) device.Destroy(pipeline);
        if (!_buffer.IsNone) device.Destroy(_buffer);
    }
}
