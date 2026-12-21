// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// The eye's <see cref="HiddenArea3D"/> as its renderer draws it. Its triangles are painted over the picture at the
/// clear colour (lens-clear.fxs) and into the depth handed to the headset at nothing (lens-depth.fxs). Every surface is
/// drawn into the frame's depth as without the area, so that what reads that depth sees the scene: the culling, the
/// streaming, the shadows and the fog. Once they have read it, the hidden tiles of <see cref="TilePixels"/> farther from
/// every seen pixel than the frame's <see cref="Margin"/> have their depth filled at the near plane (lens-fill.fxs),
/// where nothing is shaded; the temporal resolve keeps nothing of them (lighting.fxs, <c>lens_filled</c>). The margin is
/// how far round it a seen pixel's picture reads through the passes on, one after another, and how far the view's last
/// move, taken <see cref="MoveAhead"/> times over, carries the picture over the <see cref="HistoryFrames"/> frames of
/// history it holds; a pass whose reach has no bound, the refraction, fills nothing, nor does a frame with no view
/// before it. So what the eye sees is drawn as without the area while it is still and while its view moves no faster
/// than that: a view that jumps, as at a cut, or a thing that moves across the ring by itself, may give the ring's outer
/// pixels a shorter history for a frame. The meter and the glow count only what the lenses show and the ring of hidden
/// pixels round it that is shaded: they take nothing of the filled tiles (<c>lens_unseen</c>). The area is placed again
/// when the drawn size changes, or the eye's lens moves it on the picture by <see cref="Moved"/> or more.
/// </summary>
internal sealed class LensMask3D(Device device, ShaderLibrary3D shaders) : IDisposable
{
    public const int TilePixels = 8;
    /// <summary>How far, in pixels, the lens must move a point of the area on the picture for it to be placed again.</summary>
    private const float Moved = 1f / 8;
    /// <summary>How many times its last frame's move the view is taken to move by the next.</summary>
    private const float MoveAhead = 2;
    /// <summary>The frames of the gathered history whose moves the margin holds: a seen pixel's history reaches that many
    /// frames back into the ring before it comes to a filled tile. Two were the fewest that kept a turning view's picture
    /// as without the area to the last of its eight bits.</summary>
    private const float HistoryFrames = 3;
    /// <summary>How far off a point of the picture is taken to be when the view's turn alone moves it.</summary>
    private const float FarAway = 10_000;
    /// <summary>A tile with no seen pixel anywhere on the picture.</summary>
    private const int Unreached = int.MaxValue / 2;
    private const uint MarginBytes = 16;
    private static readonly VertexAttribute[] Corner = [new(0, VertexFormat.Float3)];
    private static readonly uint CornerStride = (uint)Unsafe.SizeOf<Vector3>();
    private static readonly DepthState NoDepth = new(false, false);

    private readonly List<Vector3> _corners = [];
    private byte[] _hidden = [];
    private int[] _rings = [];
    private GpuBuffer _buffer, _margin;
    private Pipeline _depth, _fill, _clear;
    private Format _depthFormat, _fillFormat, _clearFormat;
    private HiddenArea3D? _area;
    private int _revision;
    /// <summary>The tangents of the lens the area was placed for: left, right, up and down.</summary>
    private Vector4 _tangents;
    private uint _width, _height;
    /// <summary>The hidden triangles' corners, first in the buffer at depth nought, and the tiles' after them, each with
    /// how far its tile is from the nearest seen pixel.</summary>
    private uint _triangleCorners, _tileCorners;
    /// <summary>How far the farthest tile is from the nearest seen pixel: a margin as wide fills nothing.</summary>
    private float _farthest;

    /// <summary>Whether the eye this frame draws hides anything.</summary>
    public bool On { get; private set; }

    /// <summary>How far round every seen pixel, in pixels, the hidden tiles are left unfilled this frame.</summary>
    public float Margin { get; private set; }

    /// <summary>Whether this frame fills any tile.</summary>
    public bool Fills => On && Margin < _farthest;

    /// <summary>How many times the area was placed on the picture or a pipeline made, for the tests.</summary>
    public int Made { get; private set; }

    /// <summary>Readies the frame: for an eye, its area placed again where it changed; for a picture that is not an
    /// eye's, nothing hidden.</summary>
    public void Prepare(bool stereo, in StereoEye3D eye, uint width, uint height)
    {
        if (stereo) Place(eye.Hidden, eye.Lens, width, height);
        On = stereo && _triangleCorners > 0;
    }

    /// <summary>Made ready before <paramref name="eye"/>'s first frame: its area placed on the picture drawn
    /// <paramref name="width"/> by <paramref name="height"/>, and the pipelines that draw it into depth of
    /// <paramref name="depthFormat"/> and pictures of <paramref name="pictureFormat"/>.</summary>
    public void Ready(in StereoEye3D eye, uint width, uint height, Format depthFormat, Format pictureFormat)
    {
        Place(eye.Hidden, eye.Lens, width, height);
        if (eye.Hidden is not { IsEmpty: false }) return;
        DepthPipeline(depthFormat);
        FillPipeline(depthFormat);
        ClearPipeline(pictureFormat);
    }

    /// <summary>The frame's <see cref="Margin"/>: <paramref name="reads"/>, how far round it a seen pixel's picture reads,
    /// and how far the view's move from <paramref name="before"/> to <paramref name="now"/> carried a point of the picture
    /// no nearer than <paramref name="nearest"/> along <paramref name="forward"/> from <paramref name="eye"/>, as many times
    /// as the next frame may move more and the margin holds frames. A frame with no view before it, whose move is not
    /// known, fills nothing.</summary>
    public void Reach(float reads, in Matrix4x4 now, in Matrix4x4? before, Vector3 eye, Vector3 forward, float nearest)
    {
        Margin = before is { } then ? reads + HistoryFrames * MoveAhead * Travelled(now, then, eye, forward, nearest) : float.PositiveInfinity;
        if (!Fills) return;
        if (_margin.IsNone) _margin = device.CreateBuffer(BufferKind.Uniform, MarginBytes, true, "3D lens's margin");
        Span<float> block = [Margin, 0, 0, 0];
        device.UpdateBuffer<float>(_margin, 0, block);
    }

    /// <summary>The farthest, in pixels across or down, the view's move from <paramref name="before"/> to
    /// <paramref name="now"/> carried a point of the picture: weighed at its corners, the middles of its sides and its
    /// middle, at <paramref name="nearest"/> along the view and far off.</summary>
    private float Travelled(in Matrix4x4 now, in Matrix4x4 before, Vector3 eye, Vector3 forward, float nearest)
    {
        if (now == before) return 0;
        if (!Matrix4x4.Invert(now, out var back)) return float.PositiveInfinity;
        var half = new Vector2(_width, _height) / 2;
        var farthest = 0f;
        for (var down = -1; down <= 1; down++)
            for (var across = -1; across <= 1; across++)
            {
                var place = new Vector2(across, down);
                // Where the way through this place meets the near plane (one, as depth is reversed).
                var onNear = Vector4.Transform(new Vector4(place, 1, 1), back);
                var way = Vector3.Normalize(new Vector3(onNear.X, onNear.Y, onNear.Z) / onNear.W - eye);
                var along = MathF.Max(Vector3.Dot(way, forward), float.Epsilon);
                foreach (var distance in (ReadOnlySpan<float>)[nearest, FarAway])
                {
                    var then = Vector4.Transform(new Vector4(eye + way * (distance / along), 1), before);
                    if (!(then.W > 0)) return float.PositiveInfinity;
                    var moved = Vector2.Abs((new Vector2(then.X, then.Y) / then.W - place) * half);
                    farthest = MathF.Max(farthest, MathF.Max(moved.X, moved.Y));
                }
            }
        return farthest;
    }

    /// <summary>Fills the depth of <paramref name="format"/>, <paramref name="width"/> by <paramref name="height"/>, at the
    /// near plane over the tiles farther than the margin from every seen pixel.</summary>
    public void Fill(CommandList list, Texture depth, Format format, uint width, uint height)
    {
        list.BeginPass(new PassDesc { Depth = new DepthAttachment { Texture = depth, Load = LoadOp.Keep } });
        list.SetViewport(new Viewport(0, 0, width, height));
        list.SetPipeline(FillPipeline(format));
        list.SetUniformBuffer(0, _margin, 0, MarginBytes);
        list.SetVertexBuffer(0, _buffer);
        list.Draw(_tileCorners, 1, _triangleCorners);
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
        list.Draw(_triangleCorners);
    }

    /// <summary>The area placed on the picture drawn <paramref name="width"/> by <paramref name="height"/> through
    /// <paramref name="lens"/>, where it is not yet.</summary>
    private void Place(HiddenArea3D? area, in FieldOfView3D lens, uint width, uint height)
    {
        var tangents = new Vector4(MathF.Tan(lens.Left), MathF.Tan(lens.Right), MathF.Tan(lens.Up), MathF.Tan(lens.Down));
        if (area == _area && width == _width && height == _height && (area is null || (area.Revision == _revision && !Moves(area, tangents)))) return;
        (_area, _revision, _tangents, _width, _height) = (area, area?.Revision ?? 0, tangents, width, height);
        (_triangleCorners, _tileCorners, _farthest) = (0, 0, 0);
        _corners.Clear();
        if (!_buffer.IsNone) device.Destroy(_buffer);
        _buffer = default;
        if (area is null || area.IsEmpty || !(tangents.Y > tangents.X) || !(tangents.Z > tangents.W) || width == 0 || height == 0) return;

        Made++;
        var pixels = (int)(width * height);
        if (_hidden.Length < pixels) _hidden = new byte[pixels];
        Array.Clear(_hidden, 0, pixels);
        var size = new Vector2(width, height);
        var points = area.Points;
        var corners = area.Corners;
        for (var first = 0; first < corners.Length; first += HiddenArea3D.TriangleCorners)
        {
            if (corners[first] >= points.Length || corners[first + 1] >= points.Length || corners[first + 2] >= points.Length) continue;
            var (one, two, three) = (Placed(points[(int)corners[first]], tangents), Placed(points[(int)corners[first + 1]], tangents),
                Placed(points[(int)corners[first + 2]], tangents));
            foreach (var corner in (ReadOnlySpan<Vector2>)[one, two, three]) _corners.Add(OnPicture(corner, size, 0));
            Hide(one, two, three);
        }
        _triangleCorners = (uint)_corners.Count;
        if (_triangleCorners == 0) return;
        AddTiles(size);
        _tileCorners = (uint)_corners.Count - _triangleCorners;
        _buffer = device.CreateBuffer<Vector3>(BufferKind.Vertex, CollectionsMarshal.AsSpan(_corners), label: "3D lens's hidden area");
    }

    /// <summary>Whether a lens of <paramref name="tangents"/> puts a point of <paramref name="area"/> <see cref="Moved"/>
    /// or more from where the area was placed.</summary>
    private bool Moves(HiddenArea3D area, Vector4 tangents)
    {
        if (tangents == _tangents) return false;
        foreach (var point in area.Points)
            if (Vector2.Distance(Placed(point, tangents), Placed(point, _tangents)) >= Moved) return true;
        return false;
    }

    /// <summary>A point of the area on the picture, in pixels from its top left, through a lens of
    /// <paramref name="tangents"/>.</summary>
    private Vector2 Placed(Vector2 tangent, Vector4 tangents) =>
        new Vector2((tangent.X - tangents.X) / (tangents.Y - tangents.X), (tangents.Z - tangent.Y) / (tangents.Z - tangents.W)) * new Vector2(_width, _height);

    /// <summary>A place on the picture in pixels as the vertex shader takes it, at <paramref name="depth"/>.</summary>
    private static Vector3 OnPicture(Vector2 place, Vector2 size, float depth) => new(place.X / size.X * 2 - 1, 1 - place.Y / size.Y * 2, depth);

    /// <summary>Marks the pixels whose middles the triangle covers, a row at a time.</summary>
    private void Hide(Vector2 one, Vector2 two, Vector2 three)
    {
        var (width, height) = ((int)_width, (int)_height);
        var top = Math.Max((int)MathF.Ceiling(MathF.Min(one.Y, MathF.Min(two.Y, three.Y)) - 0.5f), 0);
        var bottom = Math.Min((int)MathF.Ceiling(MathF.Max(one.Y, MathF.Max(two.Y, three.Y)) - 0.5f), height);
        ReadOnlySpan<(Vector2 From, Vector2 To)> edges = [(one, two), (two, three), (three, one)];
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

    /// <summary>The rectangles over the tiles with no seen pixel, a run of tiles as far from the nearest seen pixel along
    /// each row of tiles, after the triangles' corners: each corner with that distance, in pixels across or down.</summary>
    private void AddTiles(Vector2 size)
    {
        var (width, height) = ((int)_width, (int)_height);
        var (across, down) = ((width + TilePixels - 1) / TilePixels, (height + TilePixels - 1) / TilePixels);
        if (_rings.Length < across * down) _rings = new int[across * down];
        for (var tileRow = 0; tileRow < down; tileRow++)
            for (var tile = 0; tile < across; tile++)
            {
                var (left, top) = (tile * TilePixels, tileRow * TilePixels);
                var (wide, tall) = (Math.Min(TilePixels, width - left), Math.Min(TilePixels, height - top));
                var hidden = true;
                for (var row = top; row < top + tall && hidden; row++) hidden = _hidden.AsSpan(row * width + left, wide).IndexOf((byte)0) < 0;
                _rings[tileRow * across + tile] = hidden ? Unreached : 0;
            }
        // How many tiles, across, down or aslant, each is from the nearest with a seen pixel: from above and the left,
        // then from below and the right. Off the picture nothing is seen.
        int Ring(int tile, int tileRow) => tile < 0 || tileRow < 0 || tile >= across || tileRow >= down ? Unreached : _rings[tileRow * across + tile];
        for (var tileRow = 0; tileRow < down; tileRow++)
            for (var tile = 0; tile < across; tile++)
            {
                var before = Math.Min(Math.Min(Ring(tile - 1, tileRow), Ring(tile - 1, tileRow - 1)), Math.Min(Ring(tile, tileRow - 1), Ring(tile + 1, tileRow - 1)));
                _rings[tileRow * across + tile] = Math.Min(_rings[tileRow * across + tile], before + 1);
            }
        for (var tileRow = down - 1; tileRow >= 0; tileRow--)
            for (var tile = across - 1; tile >= 0; tile--)
            {
                var after = Math.Min(Math.Min(Ring(tile + 1, tileRow), Ring(tile + 1, tileRow + 1)), Math.Min(Ring(tile, tileRow + 1), Ring(tile - 1, tileRow + 1)));
                _rings[tileRow * across + tile] = Math.Min(_rings[tileRow * across + tile], after + 1);
            }
        for (var tileRow = 0; tileRow < down; tileRow++)
            for (var tile = 0; tile < across; tile++)
            {
                var ring = _rings[tileRow * across + tile];
                if (ring == 0) continue;
                var start = tile;
                while (tile + 1 < across && _rings[tileRow * across + tile + 1] == ring) tile++;
                // A pixel of a tile so many tiles from one with a seen pixel is at least this far from that pixel.
                var away = ring >= Unreached ? float.MaxValue : (ring - 1) * TilePixels + 1;
                _farthest = MathF.Max(_farthest, away);
                var topLeft = new Vector2(start * TilePixels, tileRow * TilePixels);
                var bottomRight = Vector2.Min(new Vector2((tile + 1) * TilePixels, (tileRow + 1) * TilePixels), size);
                var (topRight, bottomLeft) = (new Vector2(bottomRight.X, topLeft.Y), new Vector2(topLeft.X, bottomRight.Y));
                foreach (var corner in (ReadOnlySpan<Vector2>)[topLeft, topRight, bottomRight, topLeft, bottomRight, bottomLeft])
                    _corners.Add(OnPicture(corner, size, away));
            }
    }

    private Pipeline DepthPipeline(Format format) => Make(ref _depth, ref _depthFormat, "lens-depth", SceneRenderer3D.Overwrite, format, true);

    private Pipeline FillPipeline(Format format) => Make(ref _fill, ref _fillFormat, "lens-fill", SceneRenderer3D.Overwrite, format, true);

    private Pipeline ClearPipeline(Format format) => Make(ref _clear, ref _clearFormat, "lens-clear", NoDepth, format, false);

    /// <summary>The pipeline <paramref name="name"/> draws with into a depth (where <paramref name="depthOnly"/>) or a
    /// picture of <paramref name="format"/>, made again where it was made for another.</summary>
    private Pipeline Make(ref Pipeline pipeline, ref Format madeFor, string name, DepthState depth, Format format, bool depthOnly)
    {
        if (!pipeline.IsNone && format == madeFor) return pipeline;
        if (!pipeline.IsNone) device.Destroy(pipeline);
        var (shader, _) = shaders.Create(name, depthOnly: depthOnly);
        pipeline = device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Attributes = Corner, Buffers = [new VertexBufferLayout(CornerStride)], Depth = depth, Cull = Cull.None,
            ColorFormats = depthOnly ? [] : [format], DepthFormat = depthOnly ? format : Format.None, Label = name,
        });
        device.Destroy(shader);
        madeFor = format;
        Made++;
        return pipeline;
    }

    public void Dispose()
    {
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_depth, _fill, _clear])
            if (!pipeline.IsNone) device.Destroy(pipeline);
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_buffer, _margin])
            if (!buffer.IsNone) device.Destroy(buffer);
    }
}
