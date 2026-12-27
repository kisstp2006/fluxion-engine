// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Flat pictures in the 3D world: each <see cref="Sprite3D"/>'s picture and each <see cref="Text3D"/>'s letters,
/// laid out as a <see cref="Text2D"/>'s are in the same fonts' atlases (in a world with no 2D renderer, in the default
/// font of a set of its own). Each is made on the CPU each frame into quads,
/// turned as its entity is or facing the camera, and drawn in the transparent pass, an instance a quad
/// (billboards.fxs): a sprite cut by its alpha first, writing depth as the solid surfaces do; what is see-through among
/// the see-through surfaces, the farthest first.</summary>
internal sealed class BillboardRenderer3D : IDisposable
{
    /// <summary>The texture slot a label's font atlas is read at.</summary>
    public const uint GlyphSlot = 8;
    /// <summary>A quad's bytes, as billboards-body.fxs's attributes read them.</summary>
    public const uint QuadBytes = 96;
    /// <summary>The vertices of a quad: a strip of two triangles.</summary>
    public const uint QuadVertices = 4;
    private const int FirstQuads = 256, FirstBatches = 32;
    /// <summary>How many ways there are to blend (<see cref="SpriteBlend"/>) and to meet the depth (<see cref="DepthWay"/>).</summary>
    private const int Blends = 4, DepthWays = 3;
    /// <summary>How many frames a label's layout is kept after it was last drawn.</summary>
    private const ulong ForgetAfterFrames = 120;
    /// <summary>billboards-body.fxs's codes for a quad that reads its batch's own picture: a font's atlas, or a view's.</summary>
    private const float GlyphCode = -1, ViewCode = -3;
    private const float Half = 0.5f;

    /// <summary>A quad as billboards-body.fxs's attributes read it: its corner and sides in the world, its picture's
    /// box, its colour, and how it is drawn (its picture's code, the alpha it is cut at, how it is blended, and how far it
    /// fades out before what is behind it).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Quad
    {
        public Vector4 Corner, Across, Rise, Frame, Tint, How;
    }

    /// <summary>The attributes a quad's instance gives billboards-body.fxs.</summary>
    public static readonly VertexAttribute[] Attributes =
    [
        new(0, VertexFormat.Float4, 0), new(1, VertexFormat.Float4, 16), new(2, VertexFormat.Float4, 32), new(3, VertexFormat.Float4, 48),
        new(4, VertexFormat.Float4, 64), new(5, VertexFormat.Float4, 80),
    ];

    /// <summary>How a batch meets the depth: tested, tested and written (cut by its alpha), or drawn over everything.</summary>
    public enum DepthWay : byte { Tested, Written, None }

    /// <summary>Quads drawn together: a sprite, or a label's letters.</summary>
    private struct Batch
    {
        public int First, Count;
        public Texture Own;
        public Pipeline Pipeline;
        public DepthWay Depth;
        public float Along;
    }

    /// <summary>A quad's corner and its sides in the world.</summary>
    public readonly record struct Corners(Vector3 Corner, Vector3 Across, Vector3 Rise);

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly Func<SpriteBlend, DepthWay, Pipeline> _makePipeline;
    private readonly Pipeline[] _pipelines = new Pipeline[Blends * DepthWays];
    private readonly Dictionary<EntityId, LaidText> _laid = [];
    private GameWorld? _world;
    private readonly Stack<LaidText> _spareLayouts = [];
    private readonly List<EntityId> _forgotten = [];
    private readonly List<GpuBuffer> _retired = [];
    private Fonts2D? _ownFonts;
    private Quad[] _quads = new Quad[FirstQuads];
    private Batch[] _batches = new Batch[FirstBatches];
    private GpuBuffer _buffer;
    /// <summary>The planes of what the frame sees.</summary>
    private readonly Vector4[] _planes = new Vector4[CameraView3D.FrustumPlanes];
    private int _quadCount, _batchCount, _capacity, _next, _solidCount;
    private ulong _frame;

    public BillboardRenderer3D(Device device, ResourceManager resources, Func<SpriteBlend, DepthWay, Pipeline> makePipeline)
    {
        _device = device;
        _resources = resources;
        _makePipeline = makePipeline;
    }

    /// <summary>Whether something is drawn this frame.</summary>
    public bool Drawing => _batchCount > 0;
    /// <summary>The sprites and labels drawn this frame, for the tests.</summary>
    internal int Drawn => _batchCount;
    /// <summary>The kinds of sprites and labels that have their pipeline, for the tests.</summary>
    internal int PipelinesMade => _pipelines.Count(static pipeline => !pipeline.IsNone);

    /// <summary>How far along the view the next see-through batch not drawn yet is; negative infinity for none.</summary>
    public float NextAlong => _next < _batchCount ? _batches[_next].Along : float.NegativeInfinity;

    /// <summary>The sprites and labels of <paramref name="world"/> on <paramref name="layers"/>, made into quads for a
    /// frame seen through <paramref name="camera"/>; <paramref name="depthRow"/> says how far along the view a point
    /// is. Their pictures are put in <paramref name="materials"/>' table.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, uint layers, MaterialTable materials, Vector4 depthRow,
                       ViewPictures views)
    {
        foreach (var buffer in _retired) _device.Destroy(buffer);
        _retired.Clear();
        (_quadCount, _batchCount, _next, _solidCount) = (0, 0, 0, 0);
        _frame++;
        // A label of another world is not the one of the same id laid out before.
        if (!ReferenceEquals(world, _world)) _laid.Clear();
        _world = world;
        CameraView3D.Planes(camera.ViewProjection, _planes);
        GatherSprites(world, transforms, camera, alpha, layers, materials, depthRow, views);
        GatherLabels(world, transforms, camera, alpha, layers, depthRow);
        Forget();
        // The cut first, as they came; then the see-through, the farthest first.
        _batches.AsSpan(0, _batchCount).Sort(static (first, second) =>
            first.Depth == DepthWay.Written != (second.Depth == DepthWay.Written) ? (first.Depth == DepthWay.Written ? -1 : 1) : second.Along.CompareTo(first.Along));
        while (_solidCount < _batchCount && _batches[_solidCount].Depth == DepthWay.Written) _solidCount++;
        _next = _solidCount;
    }

    private void GatherSprites(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, uint layers, MaterialTable materials, Vector4 depthRow,
                               ViewPictures views)
    {
        foreach (var chunk in world.Entities.Query<Transform3D, Sprite3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var sprites = chunk.Column<Sprite3D>(1);
            // A sprite with a ViewTexture shows what its view drew, nothing until it has drawn.
            var shows = chunk.Optional<ViewTexture>();
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref readonly var sprite = ref sprites[row];
                if ((sprite.RenderLayers & layers) == 0) continue;
                Handle<Picture> shown;
                var own = default(Texture);
                int pictureWidth, pictureHeight;
                if (!shows.IsEmpty && !shows[row].View.IsNone)
                {
                    if (!views.TryGet(world.EntityOf(shows[row].View), out var drawn)) continue;
                    (pictureWidth, pictureHeight) = ((int)drawn.Width, (int)drawn.Height);
                    // Without a table a picture in it is a small layer of an array: the view's is read as it was drawn.
                    if (materials.Bindless) shown = materials.PictureOfView(shows[row].View);
                    else (shown, own) = (default, drawn.Texture);
                }
                else if (sprite.Picture.IsNone || _resources.Get(sprite.Picture) is not { } picture) continue;
                else (shown, pictureWidth, pictureHeight) = (sprite.Picture, picture.Width, picture.Height);
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                if (!sprite.DoubleSided && sprite.Billboard == Billboard3D.Disabled && !FrontSeen(camera, placed)) continue;
                var across = Math.Max(sprite.FramesAcross, (ushort)1);
                var down = Math.Max(sprite.FramesDown, (ushort)1);
                var frame = sprite.Frame % (uint)(across * down);
                var (column, line) = (frame % across, frame / across);
                var region = sprite.Region;
                var frameWidth = (region.U1 - region.U0) / across;
                var frameHeight = (region.V1 - region.V0) / down;
                var uv = new Vector4(region.U0 + frameWidth * column, region.V0 + frameHeight * line, region.U0 + frameWidth * (column + 1),
                    region.V0 + frameHeight * (line + 1));
                if (sprite.FlipX) (uv.X, uv.Z) = (uv.Z, uv.X);
                if (sprite.FlipY) (uv.Y, uv.W) = (uv.W, uv.Y);
                var (width, height) = SizeOf(sprite, pictureWidth, pictureHeight);
                if (!(width > 0 && height > 0)) continue;
                if (CornersOf(camera, placed, sprite.Billboard, BoxOf(width, height, sprite.PivotX, sprite.PivotY)) is not { } corners) continue;
                // Its picture is in the table, and what draws it is made, before it is first seen.
                var code = own.IsNone ? materials.CodeOf(shown) : ViewCode;
                var cut = sprite.Blend == SpriteBlend.Alpha && sprite.AlphaCut > 0;
                var depth = sprite.NoDepthTest ? DepthWay.None : cut ? DepthWay.Written : DepthWay.Tested;
                var pipeline = PipelineOf(sprite.Blend, depth);
                if (OutOfView(_planes, corners)) continue;
                var first = _quadCount;
                AddQuad(corners, code, cut ? sprite.AlphaCut : 0, sprite.Blend, uv, sprite.Tint.Linear);
                AddBatch(new Batch { First = first, Count = 1, Own = own, Pipeline = pipeline, Depth = depth, Along = AlongOf(depthRow, corners) });
            }
        }
    }

    private void GatherLabels(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, uint layers, Vector4 depthRow)
    {
        if (!world.TryGetModule<Texts2D>(out var texts)) return;
        // A world with no 2D renderer has its labels laid out in fonts of the renderer's own.
        var fonts = world.TryGetModule<Scene2D>(out var scene) && scene.Library is { } library ? library.Fonts 
            : OwnFonts(world);
        var before = (_quadCount, _batchCount);
        fonts.BeginPass();
        do
        {
            (_quadCount, _batchCount) = before;
            GatherLabels(world, texts, fonts, transforms, camera, alpha, layers, depthRow);
        }
        while (fonts.MustGatherAgain());
    }

    private Fonts2D OwnFonts(GameWorld world)
    {
        if (_ownFonts is null) _resources.AddReloader(_ownFonts = new Fonts2D(_device, _resources.Files, world.ModuleOrAdd<Scene3D>().Text));
        return _ownFonts;
    }

    private void GatherLabels(GameWorld world, Texts2D texts, Fonts2D fonts, Transforms3D transforms, in CameraView3D camera, float alpha, uint layers, Vector4 depthRow)
    {
        foreach (var chunk in world.Entities.Query<Transform3D, Text3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var labels = chunk.Column<Text3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < labels.Length; row++)
            {
                ref readonly var label = ref labels[row];
                var entity = entities[row];
                if ((label.RenderLayers & layers) == 0 || label.Color.A <= 0) continue;
                var text = texts.Of(entity);
                if (text.IsEmpty || fonts.FaceOf(label.Font) is not { } face) continue;
                if (!transforms.TryResolve(entity, places[row], alpha, out var placed)) continue;
                if (!label.DoubleSided && label.Billboard == Billboard3D.Disabled && !FrontSeen(camera, placed)) continue;
                var laid = LayOut(face, label, text, texts.VersionOf(entity), entity);
                if (laid.Glyphs.Count == 0 || !(laid.Width > 0 && laid.Height > 0)) continue;
                var box = BoxOf(laid.Width * label.PixelSize, laid.Height * label.PixelSize, label.PivotX, label.PivotY);
                if (CornersOf(camera, placed, label.Billboard, box) is not { } whole) continue;
                // What draws it is made before it is first seen, and its letters are on the card.
                var depth = label.NoDepthTest ? DepthWay.None : DepthWay.Tested;
                var pipeline = PipelineOf(SpriteBlend.Alpha, depth);
                var texel = 1f / face.Side;
                // The lines are laid out from where they are aligned to: the words' left, middle or right.
                var from = laid.Width * label.Alignment switch { TextAlignment.Center => Half, TextAlignment.Right => 1, _ => 0 };
                if (OutOfView(_planes, PartOf(whole, laid, from, laid.LettersFrom, laid.LettersTo))) continue;
                face.Touch(laid);
                var tint = label.Color.Linear;
                var first = _quadCount;
                foreach (var glyph in laid.Glyphs)
                    AddQuad(PartOf(whole, laid, from, glyph.From, glyph.To), GlyphCode, 0, SpriteBlend.Alpha,
                        new Vector4(glyph.U0 * texel, glyph.V0 * texel, glyph.U1 * texel, glyph.V1 * texel), tint);
                AddBatch(new Batch
                {
                    First = first, Count = _quadCount - first, Own = face.Texture, Pipeline = pipeline, Depth = depth, Along = AlongOf(depthRow, whole),
                });
            }
        }
    }

    /// <summary>The corners of a part of a label, from its left top to its right bottom as it was laid out, in
    /// <paramref name="whole"/>, the box of its lines, which start <paramref name="from"/> before their origin.</summary>
    private static Corners PartOf(in Corners whole, LaidText laid, float from, Vector2 leftTop, Vector2 rightBottom)
    {
        var left = (leftTop.X + from) / laid.Width;
        var right = (rightBottom.X + from) / laid.Width;
        var top = 1 - leftTop.Y / laid.Height;
        var bottom = 1 - rightBottom.Y / laid.Height;
        return new Corners(whole.Corner + whole.Across * left + whole.Rise * bottom, whole.Across * (right - left), whole.Rise * (top - bottom));
    }

    /// <summary>The label's layout, made again where its text or how it is laid out changed.</summary>
    private LaidText LayOut(FontFace face, in Text3D label, ReadOnlySpan<char> text, uint version, EntityId entity)
    {
        var asText = TextOf(label);
        if (!_laid.TryGetValue(entity, out var laid))
        {
            laid = _spareLayouts.Count > 0 ? _spareLayouts.Pop() : new LaidText();
            laid.Hash = 0;
            _laid[entity] = laid;
        }
        laid.UsedAt = _frame;
        laid.Fit(face, asText, text, version);
        return laid;
    }

    /// <summary>The <see cref="Text2D"/> a label is laid out as.</summary>
    public static Text2D TextOf(in Text3D label) => new()
    {
        Font = label.Font, Size = label.Size, Color = label.Color, Alignment = label.Alignment, LineSpacing = label.LineSpacing, WrapWidth = label.WrapWidth,
    };

    /// <summary>Lets go of the layouts of labels not drawn for a while.</summary>
    private void Forget()
    {
        if (_frame % ForgetAfterFrames != 0) return;
        foreach (var (entity, laid) in _laid)
            if (laid.UsedAt + ForgetAfterFrames < _frame) _forgotten.Add(entity);
        foreach (var entity in _forgotten)
        {
            _spareLayouts.Push(_laid[entity]);
            _laid.Remove(entity);
        }
        _forgotten.Clear();
    }

    /// <summary>How large a frame of <paramref name="sprite"/> is in its own metres, of a picture of so many texels.</summary>
    public static (float Width, float Height) SizeOf(in Sprite3D sprite, int pictureWidth, int pictureHeight)
    {
        var region = sprite.Region;
        var (across, down) = (Math.Max(sprite.FramesAcross, (ushort)1), Math.Max(sprite.FramesDown, (ushort)1));
        return (MathF.Abs(region.U1 - region.U0) / across * pictureWidth * sprite.PixelSize, MathF.Abs(region.V1 - region.V0) / down * pictureHeight * sprite.PixelSize);
    }

    /// <summary>A box <paramref name="width"/> by <paramref name="height"/> about its pivot: its left, right, bottom and
    /// top.</summary>
    public static Vector4 BoxOf(float width, float height, float pivotX, float pivotY) =>
        new(-pivotX * width, (1 - pivotX) * width, -(1 - pivotY) * height, pivotY * height);

    /// <summary>A box's corners in the world: turned as its entity is, or facing the camera.</summary>
    public static Corners? CornersOf(in CameraView3D camera, in Transform3D placed, Billboard3D billboard, Vector4 box)
    {
        var (left, right, bottom, top) = (box.X, box.Y, box.Z, box.W);
        if (billboard == Billboard3D.Disabled)
        {
            var matrix = placed.Matrix;
            var corner = Vector3.Transform(new Vector3(left, bottom, 0), matrix);
            return new Corners(corner, Vector3.Transform(new Vector3(right, bottom, 0), matrix) - corner, Vector3.Transform(new Vector3(left, top, 0), matrix) - corner);
        }
        if (Facing(camera, placed.Position, billboard) is not var (sideways, upward)) return null;
        var across = sideways * MathF.Abs(placed.Scale.X);
        var up = upward * MathF.Abs(placed.Scale.Y);
        return new Corners(placed.Position + across * left + up * bottom, across * (right - left), up * (top - bottom));
    }

    /// <summary>Whether the camera is before the front of a flat thing facing <paramref name="placed"/>'s +z, not behind it nor
    /// in its plane.</summary>
    public static bool FrontSeen(in CameraView3D camera, in Transform3D placed) =>
        Vector3.Dot(camera.Orthographic ? -camera.Forward : camera.Eye - placed.Position, Vector3.Transform(Vector3.UnitZ, placed.Rotation)) > 0;

    /// <summary>The camera's right and up; or, turning only about the world's up, the way across toward it and up.</summary>
    private static (Vector3 Across, Vector3 Up)? Facing(in CameraView3D camera, Vector3 at, Billboard3D billboard)
    {
        if (billboard != Billboard3D.YOnly)
            return (new Vector3(camera.View.M11, camera.View.M21, camera.View.M31), new Vector3(camera.View.M12, camera.View.M22, camera.View.M32));
        var toward = camera.Orthographic ? -camera.Forward : camera.Eye - at;
        var flat = new Vector3(toward.X, 0, toward.Z);
        if (flat.LengthSquared() <= Least.Squared) return null;
        return (Vector3.Cross(Vector3.UnitY, Vector3.Normalize(flat)), Vector3.UnitY);
    }

    /// <summary>Whether every corner is outside one and the same of the view's planes, by more than rounding.</summary>
    internal static bool OutOfView(ReadOnlySpan<Vector4> planes, in Corners corners)
    {
        foreach (var plane in planes)
        {
            var inward = new Vector3(plane.X, plane.Y, plane.Z);
            var farthestIn = Vector3.Dot(inward, corners.Corner) + plane.W + MathF.Max(Vector3.Dot(inward, corners.Across), 0) + MathF.Max(Vector3.Dot(inward, corners.Rise), 0);
            if (farthestIn < -Least.Size) return true;
        }
        return false;
    }

    private static float AlongOf(Vector4 depthRow, in Corners corners)
    {
        var middle = corners.Corner + (corners.Across + corners.Rise) * Half;
        return Vector3.Dot(new Vector3(depthRow.X, depthRow.Y, depthRow.Z), middle) + depthRow.W;
    }

    private void AddQuad(in Corners corners, float code, float cut, SpriteBlend blend, Vector4 frame, Vector4 tint)
    {
        if (_quadCount == _quads.Length) Array.Resize(ref _quads, _quads.Length * 2);
        _quads[_quadCount++] = new Quad
        {
            Corner = new Vector4(corners.Corner, 0), Across = new Vector4(corners.Across, 0), Rise = new Vector4(corners.Rise, 0),
            Frame = frame, Tint = tint, How = new Vector4(code, cut, (float)blend, 0),
        };
    }

    private void AddBatch(in Batch batch)
    {
        if (_batchCount == _batches.Length) Array.Resize(ref _batches, _batches.Length * 2);
        _batches[_batchCount++] = batch;
    }

    /// <summary>The frame's quads to the GPU, before its passes run.</summary>
    public void Upload()
    {
        if (_quadCount == 0) return;
        if (_quadCount > _capacity)
        {
            if (!_buffer.IsNone) _retired.Add(_buffer);
            _capacity = (int)BitOperations.RoundUpToPowerOf2((uint)_quadCount);
            _buffer = _device.CreateBuffer(BufferKind.Vertex, (uint)_capacity * QuadBytes, true, "3D billboards");
        }
        _device.UpdateBuffer<Quad>(_buffer, 0, _quads.AsSpan(0, _quadCount));
    }

    /// <summary>The sprites cut by their alpha, at the start of the transparent pass; whether any was drawn.</summary>
    public bool DrawSolid(CommandList list, Texture blank, Sampler linear)
    {
        for (var at = 0; at < _solidCount; at++) DrawBatch(list, _batches[at], blank, linear);
        return _solidCount > 0;
    }

    /// <summary>The next see-through batch, the farthest not drawn yet.</summary>
    public void DrawNext(CommandList list, Texture blank, Sampler linear) => DrawBatch(list, _batches[_next++], blank, linear);

    /// <summary>What sprites and labels of a kind are drawn with, made once.</summary>
    private Pipeline PipelineOf(SpriteBlend blend, DepthWay depth)
    {
        ref var pipeline = ref _pipelines[(int)blend * DepthWays + (int)depth];
        if (pipeline.IsNone) pipeline = _makePipeline(blend, depth);
        return pipeline;
    }

    private void DrawBatch(CommandList list, in Batch batch, Texture blank, Sampler linear)
    {
        list.SetPipeline(batch.Pipeline);
        list.SetVertexBuffer(0, _buffer, (uint)batch.First * QuadBytes);
        list.SetTexture(GlyphSlot, batch.Own.IsNone ? blank : batch.Own, linear);
        list.Draw(QuadVertices, (uint)batch.Count);
    }

    public void Dispose()
    {
        foreach (var buffer in _retired) _device.Destroy(buffer);
        if (!_buffer.IsNone) _device.Destroy(_buffer);
        foreach (var pipeline in _pipelines)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        if (_ownFonts is not null) _resources.RemoveReloader(_ownFonts);
        _ownFonts?.Dispose();
    }
}
