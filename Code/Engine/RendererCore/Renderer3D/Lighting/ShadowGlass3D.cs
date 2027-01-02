// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What takes the surfaces drawn after the opaque ones, as <see cref="GpuScene.OfferDrawnAfter"/> hands them over.</summary>
internal interface ITakesDrawnAfter
{
    /// <summary>The surfaces of an instance that are drawn after the opaque ones.</summary>
    void Offer(GeometryPool.AfterSurface[] surfaces, in Matrix4x4 world, in GpuInstance gpu);
}

/// <summary>
/// What glass does to the light of the lamps and suns that cast shadows: for each of their views, how much of each colour all the glass in it lets
/// through, and where the nearest of it is. It is drawn below the moments of the shadows' atlas (shadow-glass-draw.fxs), a view's as large there as
/// its moments are, and read by all that reads shadows (shadow-moments.fxs). A view is drawn again only when something of it changed.
/// </summary>
internal sealed class ShadowGlass3D(Device device, MaterialTable materials) : ITakesDrawnAfter, IDisposable
{
    /// <summary>The bytes a draw's slot takes: a uniform buffer's offsets go by this much.</summary>
    private const int SlotBytes = 256;
    private const uint DrawSlot = 4;
    private const int FirstDraws = 16;

    /// <summary>A surface that lets light through: its instance's rows and the sphere round it, its material and corners, and whether both its faces
    /// are seen.</summary>
    private readonly record struct Pane(Vector4 WorldX, Vector4 WorldY, Vector4 WorldZ, Vector4 Sphere, uint Material, uint FirstIndex, uint IndexCount, uint VertexBase,
        bool IsSheet, bool IsBent);

    /// <summary>A draw's numbers as shadow-glass-draw.fxs's uniform block lays them out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawBlock
    {
        public Matrix4x4 SeenBy;
        public Vector4 WorldX, WorldY, WorldZ;
        public uint Material, IsSheet, UnusedFirst, UnusedSecond;
    }

    /// <summary>A view to draw again: its place in the texture, and its draws.</summary>
    private readonly record struct Work(TexelRect Place, int FirstDraw, int DrawCount);

    private readonly List<Pane> _panes = [];
    private readonly List<int> _seen = [];
    private readonly List<Work> _work = [];
    private readonly List<Pane> _draws = [];
    private byte[] _blocks = new byte[FirstDraws * SlotBytes];
    private GpuBuffer _buffer;
    private int _capacity;
    private CameraView3D _camera;
    private long _frame;

    /// <summary>Whether anything that lets light through casts a shadow.</summary>
    public bool IsThere => _panes.Count > 0;
    /// <summary>How many views are drawn this frame.</summary>
    public int ViewsDrawn => _work.Count;

    /// <summary>Starts a frame seen by <paramref name="camera"/>.</summary>
    public void Begin(in CameraView3D camera)
    {
        (_camera, _frame) = (camera, _frame + 1);
        _panes.Clear();
        _work.Clear();
    }

    public void Offer(GeometryPool.AfterSurface[] surfaces, in Matrix4x4 world, in GpuInstance gpu)
    {
        if ((gpu.Flags & (uint)InstanceFlags.CastsShadow) == 0 || gpu.Layers == 0 || !gpu.SeenSoFar(_camera)) return;
        var isWorn = gpu.Material != GpuConstants.NoMaterial;
        foreach (var surface in surfaces)
        {
            var material = isWorn ? gpu.Material : surface.Material;
            // What is shown as it is, lit by nothing, is a glow or a sign rather than glass.
            if (materials.At((int)material).Unlit) continue;
            var isSheet = isWorn ? (gpu.Flags & (uint)InstanceFlags.BackDrawn) != 0 && (gpu.Flags & (uint)InstanceFlags.FrontHidden) == 0 : surface.Cull == Cull3D.Disabled;
            _panes.Add(new Pane(gpu.WorldX, gpu.WorldY, gpu.WorldZ, gpu.Sphere, material, (uint)surface.FirstIndex, (uint)surface.IndexCount,
                gpu.VertexBase, isSheet, (gpu.Flags & (uint)InstanceFlags.Bent) != 0));
        }
    }

    /// <summary>Finds which views have glass in them, and which of these are drawn again.</summary>
    /// <param name="isGone">Nothing that was drawn is there any more.</param>
    public void Plan(ShadowPlanner planner, bool isGone)
    {
        _draws.Clear();
        for (var view = 0; view < planner.ViewCount; view++)
        {
            _seen.Clear();
            var where = TexelRect.Empty;
            for (var pane = 0; pane < _panes.Count; pane++)
            {
                if (planner.PlaceIn(view, _panes[pane].Sphere) is not { IsEmpty: false } place) continue;
                _seen.Add(pane);
                where = where.Union(place);
            }
            ref var drawn = ref planner.GlassDrawnIn(view);
            if (_seen.Count == 0)
            {
                drawn = 0;
                continue;
            }
            ref readonly var into = ref planner.Views[view];
            var looks = LooksOf(into);
            planner.SetGlass(view, where);
            if (looks == drawn && !isGone) continue;
            drawn = looks;
            var (left, top, side) = ((int)into.Tile.X >> ShadowAtlas3D.MomentShift, ((int)into.Tile.Y + planner.AtlasSide) >> ShadowAtlas3D.MomentShift, (int)into.Info.X >> ShadowAtlas3D.MomentShift);
            _work.Add(new Work(new TexelRect(left, top, left + side, top + side), _draws.Count, _seen.Count));
            foreach (var pane in _seen) Write(_panes[pane], into.ViewProjection);
        }
        if (_draws.Count == 0) return;
        if (_draws.Count > _capacity)
        {
            if (!_buffer.IsNone) device.Destroy(_buffer);
            _capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(_draws.Count, FirstDraws));
            _buffer = device.CreateBuffer(BufferKind.Uniform, (uint)(_capacity * SlotBytes), true, "3D glass in shadows");
        }
        device.UpdateBuffer<byte>(_buffer, 0, _blocks.AsSpan(0, _draws.Count * SlotBytes));
    }

    /// <summary>A number for all that says how the glass seen in a view looks, never nought.</summary>
    private int LooksOf(in ShadowView view)
    {
        var looks = new HashCode();
        looks.Add(view.ViewProjection);
        looks.Add(view.Tile);
        looks.Add(materials.WrittenRevision);
        looks.Add(materials.PicturesMoved);
        foreach (var pane in _seen)
        {
            looks.Add(_panes[pane]);
            // Its corners are others each frame.
            if (_panes[pane].IsBent) looks.Add(_frame);
        }
        return looks.ToHashCode() | 1;
    }

    private void Write(in Pane pane, in Matrix4x4 seenBy)
    {
        var at = _draws.Count * SlotBytes;
        if (at == _blocks.Length) Array.Resize(ref _blocks, _blocks.Length * 2);
        var block = new DrawBlock { SeenBy = seenBy, WorldX = pane.WorldX, WorldY = pane.WorldY, WorldZ = pane.WorldZ, Material = pane.Material, IsSheet = pane.IsSheet ? 1u : 0 };
        MemoryMarshal.Write(_blocks.AsSpan(at, Unsafe.SizeOf<DrawBlock>()), in block);
        _draws.Add(pane);
    }

    /// <summary>Draws the views <see cref="Plan"/> found into <paramref name="texture"/>.</summary>
    /// <param name="bind">Binds what the materials are read from.</param>
    public void Record(CommandList list, Texture texture, LitPipelines3D lit, GeometryPool geometry, Action<CommandList> bind)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = texture, Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetPipeline(lit.ShadowGlassClear);
        foreach (var work in _work)
        {
            Place(list, work.Place);
            list.Draw(3);
        }
        list.SetPipeline(lit.ShadowGlass);
        bind(list);
        list.SetVertexBuffer(0, geometry.Vertices.Buffer);
        list.SetIndexBuffer(geometry.AfterIndices.Buffer, IndexFormat.U32);
        foreach (var work in _work)
        {
            Place(list, work.Place);
            for (var at = work.FirstDraw; at < work.FirstDraw + work.DrawCount; at++)
            {
                list.SetUniformBuffer(DrawSlot, _buffer, (uint)(at * SlotBytes), SlotBytes);
                list.DrawIndexed(_draws[at].IndexCount, 1, _draws[at].FirstIndex, (int)_draws[at].VertexBase);
            }
        }
        list.NoScissor();
        list.EndPass();
    }

    private static void Place(CommandList list, TexelRect rect)
    {
        list.SetViewport(new Viewport(rect.Left, rect.Top, rect.Width, rect.Height));
        list.SetScissor(new Rect(rect.Left, rect.Top, (uint)rect.Width, (uint)rect.Height));
    }

    // --- Its pipelines ------------------------------------------------------------

    private static readonly VertexAttribute[] Attributes = [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.Float2, 16)];
    /// <summary>What light passes is multiplied with what passed the others; the nearest of their depths is kept, one being nearest.</summary>
    private static readonly BlendState Passing = new(true, BlendFactor.Zero, BlendFactor.SrcColor, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Max);

    /// <summary>The shader the glass is drawn by, and the one its place is cleared by.</summary>
    public static (string Draw, string Clear) Shaders(bool isBindless) => (isBindless ? "shadow-glass" : "shadow-glass-array", "shadow-glass-clear");

    /// <summary>Has the pipelines made with the lit passes, where the last of these have none.</summary>
    public static void BeginPipelines(LitPipelines3D lit, ShaderLibrary3D shaders, bool isBindless)
    {
        if (lit.Kept is { ShadowGlass.IsNone: false }) return;
        PipelineSetup Setup(string name, VertexAttribute[] attributes, BlendState blend) => new()
        {
            Shader = shaders.Create(name, optimization: lit.Optimization).Shader,
            Attributes = attributes,
            Buffers = attributes.Length > 0 ? [new VertexBufferLayout((uint)Unsafe.SizeOf<GpuVertex>())] : [],
            Blend = blend,
            Cull = Cull.None,
            ColorFormats = [ShadowAtlas3D.MomentFormat],
            Label = name,
        };
        var (draw, clear) = Shaders(isBindless);
        lit.Begin(Setup(draw, Attributes, Passing), made => lit.ShadowGlass = made);
        lit.Begin(Setup(clear, [], default), made => lit.ShadowGlassClear = made);
    }

    public void Dispose()
    {
        if (!_buffer.IsNone) device.Destroy(_buffer);
    }
}
