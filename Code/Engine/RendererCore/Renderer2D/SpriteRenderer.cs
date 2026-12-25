// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>What the last frame of the 2D world drew: its quads and draws, and the tile maps' chunks drawn and culled,
/// each as one before its tiles are looked at.</summary>
public readonly record struct SpriteRendererStats(int Drawn, int Culled, int DrawCalls, int TileChunksDrawn = 0, int TileChunksCulled = 0);

/// <summary>One quad on the GPU: its first corner and the way to the next, the way to the third and whether it is a
/// triangle, its tint, and its region of the texture.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SpriteInstance
{
    public const int Size = 64;

    public Vector4 Place, Shape, Tint, Region;

    /// <summary>A box <paramref name="width"/> by <paramref name="height"/> whose pivot sits at <paramref name="x"/>,
    /// <paramref name="y"/>, turned by the angle whose cosine and sine are given.</summary>
    public static SpriteInstance Quad(float x, float y, float width, float height, float pivotX, float pivotY, float cosine, float sine,
                                      in Color tint, Vector4 region)
    {
        var acrossX = width * cosine;
        var acrossY = width * sine;
        var downX = -height * sine;
        var downY = height * cosine;
        return new SpriteInstance
        {
            Place = new(x - pivotX * acrossX - pivotY * downX, y - pivotX * acrossY - pivotY * downY, acrossX, acrossY),
            Shape = new(downX, downY, 0, 0),
            Tint = new(tint.R, tint.G, tint.B, tint.A),
            Region = region,
        };
    }
}

/// <summary>Quads gathered after each other with one rank, as a map's tiles and a label's letters are: sorted and drawn
/// together. Their source is a texture of the world's, or a font's atlas when negative. They are in the frame's own
/// buffer or in one of the <see cref="KeptTiles"/>, where those of a chunk that is <see cref="KeptTiles.Settle">settling</see>
/// go next.</summary>
internal struct SpriteRun
{
    public UInt128 Rank;
    public int First, Count, Source, Buffer, Settling;
    public SpriteBlend Blend;

    /// <summary>Whether the quads of <paramref name="next"/> lie right after these.</summary>
    public readonly bool IsBefore(in SpriteRun next) => Buffer == next.Buffer && First + Count == next.First;
}

/// <summary>The frame's numbers every 2D shader reads.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameBlock
{
    public Matrix4x4 Projection;
    public Vector2 ScreenPixelSize;
    public float Time;
    public float ScreenFlip;
}

/// <summary>Draws the running state's 2D world: sprites and text gathered through its camera, what is nowhere near it
/// left out, sorted back to front by layer and order and then grouped by blend and texture, uploaded as one buffer of
/// instances, and drawn with one instanced draw for each run that shares a blend and a texture.</summary>
public sealed class SpriteRenderer : RenderLayer, IDisposable
{
    private const string Label = "2D world";
    private const string ShaderResource = "Fluxion.Renderer2D.sprite.fxs";
    private const string MultiplyShaderResource = "Fluxion.Renderer2D.sprite-multiply.fxs";
    private const uint FrameSlot = 0;
    private const uint TextureSlot = 0;
    private const uint QuadCorners = 4;
    private const int FirstRoom = 256;
    private const int InitialCommands = 256;
    private const int BlendCount = 4;
    /// <summary>A layout not drawn for this many frames is let go of.</summary>
    private const int ForgetAfterFrames = 64;
    private const int LayerShift = 68, OrderShift = 36, BlendShift = 32;
    private const int RankBytes = 11;
    private const int Radix = 256;

    private readonly Graphics2D _library;
    private readonly Device _device;
    private readonly CommandList _commands = new(InitialCommands);
    private readonly Fluxion.Rhi.Shader _plain, _multiply;
    private readonly Pipeline[] _pipelines = new Pipeline[BlendCount];
    private readonly GpuBuffer _quad, _frame;
    private GpuBuffer _instanceBuffer;
    private int _instanceCapacity;

    private SpriteInstance[] _instances = new SpriteInstance[FirstRoom];
    private SpriteInstance[] _sortedInstances = new SpriteInstance[FirstRoom];
    private SpriteRun[] _runs = new SpriteRun[FirstRoom];
    private SpriteRun[] _sortedRuns = new SpriteRun[FirstRoom];
    private readonly int[] _counts = new int[Radix];
    private int _count, _runCount, _keptCount;
    private int _culled;
    private int _chunksDrawn, _chunksCulled;

    private readonly KeptTiles _keptTiles;

    /// <summary>The labels laid out, of every world drawn: two worlds' labels may have one id.</summary>
    private readonly Dictionary<Entity, LaidText> _laid = [];
    private readonly List<Entity> _forgotten = [];
    private readonly Stack<LaidText> _spareLayouts = [];
    private ulong _frameNumber;
    private Entity _drawWorld;
    private bool _hasSeparateWorlds;

    internal SpriteRenderer(Graphics2D library, GraphicsDevice graphics)
    {
        _library = library;
        _device = graphics.Device;
        _keptTiles = new KeptTiles(_device);
        var (plain, plainModule) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(SpriteRenderer).Assembly, ShaderResource), "sprites");
        var (multiply, multiplyModule) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(SpriteRenderer).Assembly, MultiplyShaderResource), "multiplied sprites");
        (_plain, _multiply) = (plain, multiply);
        _pipelines[(int)SpriteBlend.Alpha] = PipelineFor(plain, plainModule, BlendState.Alpha);
        _pipelines[(int)SpriteBlend.Additive] = PipelineFor(plain, plainModule, BlendState.Additive);
        _pipelines[(int)SpriteBlend.Subtractive] = PipelineFor(plain, plainModule, ColourOnly(BlendFactor.SrcAlpha, BlendFactor.One, BlendOp.ReverseSubtract));
        _pipelines[(int)SpriteBlend.Multiply] = PipelineFor(multiply, multiplyModule, ColourOnly(BlendFactor.DstColor, BlendFactor.Zero, BlendOp.Add));
        ReadOnlySpan<float> corners = [0, 0, 1, 0, 0, 1, 1, 1];
        _quad = _device.CreateBuffer(BufferKind.Vertex, corners, false, 0, "unit quad");
        _frame = _device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<FrameBlock>(), true, Label);
        _instanceCapacity = FirstRoom;
        _instanceBuffer = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_instanceCapacity * SpriteInstance.Size), true, Label);
    }

    public override int Order => RenderOrder.World2D;

    /// <summary>What the last frame drew.</summary>
    public SpriteRendererStats Stats { get; private set; }

    /// <summary>Whether tiles that stay as they are stay on the card; off only for a test that looks at every quad.</summary>
    internal bool KeepsTiles { get; set; } = true;

    /// <summary>How many of the last frame's tiles were on the card already.</summary>
    internal int KeptDrawn => _keptCount;

    /// <summary>The last frame's quads in the order they were drawn, without those kept on the card.</summary>
    internal ReadOnlySpan<SpriteInstance> LastDrawn => _sortedInstances.AsSpan(0, _count);

    /// <summary>Finds the render texture named by a sprite's ViewTexture component.</summary>
    public Func<Entity, TextureId?>? ViewTextureOf { get; set; }

    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        var world = _library.World;
        BeginMain(world);
        DrawWorld(world, target);
    }

    /// <summary>Draws <paramref name="world"/>, the running state's or any other the 2D renderer's plugin has readied, through
    /// <paramref name="view"/> into <paramref name="target"/>, over the world's own background where it has one: a scene
    /// looked at from elsewhere than its cameras.</summary>
    public void Render(GameWorld world, in View2D view, in RenderTarget target)
    {
        ArgumentNullException.ThrowIfNull(world);
        BeginMain(world);
        DrawWorld(world, target, view);
    }

    /// <summary>The main world of <paramref name="world"/> is drawn next, without the separate ones in it.</summary>
    private void BeginMain(GameWorld? world)
    {
        _keptTiles.BeginFrame(++_frameNumber);
        _drawWorld = Entity.None;
        _hasSeparateWorlds = world is not null && HasSeparateWorlds(world);
    }

    internal static bool HasSeparateWorlds(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<RenderView2D>())
            if (!chunk.Entities.IsEmpty) return true;
        return false;
    }

    /// <summary>Draws the contents belonging to a separate 2D world into a target.</summary>
    public void RenderWorld(Entity worldRoot, in RenderTarget target)
    {
        if (worldRoot.IsNone || !worldRoot.Has<RenderView2D>()) throw new ArgumentException("the entity has no World2D", nameof(worldRoot));
        _drawWorld = worldRoot;
        _hasSeparateWorlds = true;
        DrawWorld(worldRoot.World, target);
    }

    /// <summary>Whether an entity is in the world being drawn; asked only when there is a world but the main one, as
    /// the walk up its parents is the cost of a sprite.</summary>
    private bool InDrawWorld(GameWorld world, EntityId entity) => World2DOwnership.Of(world.EntityOf(entity)) == _drawWorld;

    /// <summary>What <see cref="_drawWorld"/> holds of <paramref name="world"/>, through <paramref name="from"/> or its own
    /// camera.</summary>
    private void DrawWorld(GameWorld? world, in RenderTarget target, View2D? from = null)
    {
        var clear = target.Clear;
        _count = _runCount = _keptCount = _culled = _chunksDrawn = _chunksCulled = 0;
        var time = 0f;
        var view = from ?? View2D.Screen(target.Width, target.Height);
        if (world is not null && world.TryGetModule<Scene2D>(out var scene))
        {
            if (_drawWorld.IsNone && clear is not null && scene.Background is { } own) clear = own;
            if (from is null) view = scene.ViewOn(_drawWorld, target.Width, target.Height);
            time = (float)world.Time.Elapsed;
            var transforms = world.ModuleOrAdd<Transforms2D>();
            var alpha = world.Time.Alpha;
            GatherSprites(world, transforms, view, alpha);
            GatherTiles(world, transforms, view, alpha);
            GatherWords(world, transforms, view, alpha);
            Forget();
            Sort();
            if (_keptTiles.HasSettling) _keptTiles.Keep(_sortedRuns.AsSpan(0, _runCount), _sortedInstances, _instances);
            Upload();
        }

        var pass = (target with { Clear = clear }).Pass();
        _commands.Clear();
        _commands.BeginPass(pass);
        var draws = _runCount > 0 ? Record(view, target.Width, target.Height, time) : 0;
        _commands.EndPass();
        _device.Submit(_commands);
        Stats = new SpriteRendererStats(_count + _keptCount, _culled, draws, _chunksDrawn, _chunksCulled);
    }

    private void GatherSprites(GameWorld world, Transforms2D transforms, in View2D view, float alpha)
    {
        var (left, top, right, bottom) = view.Bounds;
        var separate = _hasSeparateWorlds;
        var textures = _library.Textures;
        foreach (var chunk in world.Entities.Query<Transform2D, Sprite2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var sprites = chunk.Column<Sprite2D>(1);
            // Found once a chunk: empty where its sprites show their own textures, as nearly all do.
            var views = chunk.Optional<ViewTexture>();
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref readonly var sprite = ref sprites[row];
                if (separate && !InDrawWorld(world, entities[row])) continue;
                if (!sprite.Visible || sprite.Tint.A <= 0) continue;
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var shown = views.IsEmpty ? sprite.Texture : ViewTextureOf?.Invoke(world.EntityOf(views[row].View)) ?? sprite.Texture;
                ref readonly var texture = ref textures.EntryOf(shown);
                var size = sprite.SizeOn(texture.Width, texture.Height);
                var width = size.X * placed.ScaleX;
                var height = size.Y * placed.ScaleY;
                var reach = MathF.Abs(width) + MathF.Abs(height);
                if (placed.X + reach < left || placed.X - reach > right || placed.Y + reach < top || placed.Y - reach > bottom)
                {
                    _culled++;
                    continue;
                }
                var (sine, cosine) = placed.SineCosine;
                var region = sprite.ShownRegion;
                var source = texture.Live ? (int)texture.DrawnAs : 0;
                Add(SpriteInstance.Quad(placed.X, placed.Y, width, height, sprite.PivotX, sprite.PivotY, cosine, sine, sprite.Tint,
                        new Vector4(region.U0, region.V0, region.U1, region.V1)),
                    RankOf(sprite.SortLayer, sprite.SortOrder, sprite.Blend, (uint)source), source, sprite.Blend);
            }
        }
    }

    /// <summary>Every tile of every chunk near the camera, as one quad each: a chunk is culled as a whole, and the
    /// tiles of one sheet are one draw. A turned cell is a quad turned a quarter about its middle: see
    /// <see cref="TileCell.DrawnFrom"/>.</summary>
    private void GatherTiles(GameWorld world, Transforms2D transforms, in View2D view, float alpha)
    {
        if (!world.TryGetModule<TileMaps>(out var maps) || maps.Maps.IsEmpty) return;
        var (left, top, right, bottom) = view.Bounds;
        var separate = _hasSeparateWorlds;
        var textures = _library.Textures;
        var resources = _library.Resources;
        foreach (var chunk in world.Entities.Query<Transform2D, TileMap2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var tileMaps = chunk.Column<TileMap2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < tileMaps.Length; row++)
            {
                ref readonly var map = ref tileMaps[row];
                if (separate && !InDrawWorld(world, entities[row])) continue;
                if (!map.Visible || map.Tint.A <= 0) continue;
                var tiles = maps.ChunksOf(entities[row]);
                if (tiles.IsEmpty || !transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var set = resources.Get(map.TileSet);
                var tileWidth = (float)(set?.TileWidth ?? TileSet.DefaultTileSize);
                var tileHeight = (float)(set?.TileHeight ?? TileSet.DefaultTileSize);
                var (sine, cosine) = placed.SineCosine;
                // One cell to the right and one down, in the world: a tile's quad is these two, and a turned tile's is
                // the same quad a quarter turn round, the second backwards and then the first.
                var across = new Vector2(cosine, sine) * (tileWidth * placed.ScaleX);
                var down = new Vector2(-sine, cosine) * (tileHeight * placed.ScaleY);
                // How far a chunk reaches from its middle, however it is turned: a quad is one cell, so no tile leaves it.
                var reach = (Vector2.Abs(across) + Vector2.Abs(down)) * (TileChunk.Side / 2f);
                var origin = new Vector2(placed.X, placed.Y);
                var tint = new Vector4(map.Tint.R, map.Tint.G, map.Tint.B, map.Tint.A);
                var white = RankOf(map.SortLayer, map.SortOrder, SpriteBlend.Alpha, 0);
                var (sheet, sheetSource, rank) = (default(TileSheet), -1, white);
                var look = new TileLook(set?.SheetsVersion(textures) ?? 0, origin, across, down, tint);
                foreach (var held in tiles)
                {
                    var centre = origin + across * (held.X * TileChunk.Side + TileChunk.Side / 2f) + down * (held.Y * TileChunk.Side + TileChunk.Side / 2f);
                    if (centre.X + reach.X < left || centre.X - reach.X > right || centre.Y + reach.Y < top || centre.Y - reach.Y > bottom)
                    {
                        _chunksCulled++;
                        continue;
                    }
                    _chunksDrawn++;
                    var settling = 0;
                    if (KeepsTiles)
                    {
                        var kept = _keptTiles.Find(held, look);
                        foreach (ref readonly var piece in CollectionsMarshal.AsSpan(kept.Pieces))
                            AddKept(piece, RankOf(map.SortLayer, map.SortOrder, SpriteBlend.Alpha, (uint)piece.Source));
                        if (kept.Pieces.Count > 0) continue;
                        settling = _keptTiles.Settle(kept);
                    }
                    // The middle of the chunk's first cell, so a turned quad turns about its own.
                    var first = origin + across * (held.X * TileChunk.Side + 0.5f) + down * (held.Y * TileChunk.Side + 0.5f);
                    var cells = held.Cells;
                    for (var index = 0; index < cells.Length; index++)
                    {
                        var cell = cells[index];
                        if (cell.IsEmpty) continue;
                        // A map with no tile set draws white squares its tint colours.
                        if (cell.Source != sheetSource && set is not null)
                        {
                            (sheet, sheetSource) = (set.SheetOf(textures, cell.Source), cell.Source);
                            rank = sheet.Texture.IsNone ? white : RankOf(map.SortLayer, map.SortOrder, SpriteBlend.Alpha, sheet.Texture.Index);
                        }
                        var (region, turned) = cell.DrawnFrom(sheet.RegionOf(cell));
                        var middle = first + across * (index % TileChunk.Side) + down * (index / TileChunk.Side);
                        var (edge, side) = turned ? (-down, across) : (across, down);
                        var corner = middle - 0.5f * edge - 0.5f * side;
                        Add(new SpriteInstance
                            {
                                Place = new(corner.X, corner.Y, edge.X, edge.Y), Shape = new(side.X, side.Y, sheet.Texture.IsNone ? 0 : -0.5f / sheet.Height, sheet.Texture.IsNone ? 0 : 0.5f / sheet.Width), Tint = tint,
                                Region = new(region.U0, region.V0, region.U1, region.V1),
                            },
                            rank, (int)sheet.Texture.Index, SpriteBlend.Alpha, settling);
                    }
                }
            }
        }
    }

    private void GatherWords(GameWorld world, Transforms2D transforms, in View2D view, float alpha)
    {
        if (!world.TryGetModule<Texts2D>(out var texts)) return;
        var before = (_count, _runCount, _culled);
        _library.Fonts.BeginPass();
        do
        {
            (_count, _runCount, _culled) = before;
            GatherText(world, texts, transforms, view, alpha);
        }
        while (_library.Fonts.MustGatherAgain());
    }

    private void GatherText(GameWorld world, Texts2D texts, Transforms2D transforms, in View2D view, float alpha)
    {
        var (left, top, right, bottom) = view.Bounds;
        var separate = _hasSeparateWorlds;
        var fonts = _library.Fonts;
        foreach (var chunk in world.Entities.Query<Transform2D, Text2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var labels = chunk.Column<Text2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < labels.Length; row++)
            {
                ref readonly var label = ref labels[row];
                var entity = entities[row];
                if (separate && !InDrawWorld(world, entity)) continue;
                var text = texts.Of(entity);
                if (!label.Visible || text.IsEmpty || label.Color.A <= 0) continue;
                if (!transforms.TryResolve(entity, places[row], alpha, out var placed)) continue;
                var fontIndex = label.Font.IsNone ? fonts.Default.Index : label.Font.Index;
                if (fonts.FaceOf(label.Font) is not { } face) continue;
                var named = world.EntityOf(entity);
                if (!_laid.TryGetValue(named, out var laid))
                {
                    laid = _spareLayouts.Count > 0 ? _spareLayouts.Pop() : new LaidText();
                    laid.Hash = 0;
                    _laid[named] = laid;
                }
                laid.UsedAt = _frameNumber;
                laid.Fit(face, label, text, texts.VersionOf(entity));
                var scale = MathF.Max(MathF.Abs(placed.ScaleX), MathF.Abs(placed.ScaleY));
                var reach = laid.Width * MathF.Abs(placed.ScaleX) + laid.Height * MathF.Abs(placed.ScaleY) + label.Size * 2 * scale;
                if (placed.X + reach < left || placed.X - reach > right || placed.Y + reach < top || placed.Y - reach > bottom)
                {
                    _culled++;
                    continue;
                }
                face.Touch(laid);
                var (sine, cosine) = placed.SineCosine;
                var rank = RankOf(label.SortLayer, label.SortOrder, SpriteBlend.Alpha, fontIndex);
                var source = -(int)fontIndex;
                var texel = 1f / face.Side;
                foreach (var glyph in laid.Glyphs)
                {
                    var at = placed.Apply(glyph.X, glyph.Y);
                    Add(SpriteInstance.Quad(at.X, at.Y, glyph.Width * placed.ScaleX, glyph.Height * placed.ScaleY, 0, 0, cosine, sine, label.Color,
                            new Vector4(glyph.U0 * texel, glyph.V0 * texel, glyph.U1 * texel, glyph.V1 * texel)),
                        rank, source, SpriteBlend.Alpha);
                }
            }
        }
    }

    /// <summary>Lets go of the layouts of labels not drawn for a while: gone, hidden, or out of sight.</summary>
    private void Forget()
    {
        if (_frameNumber % ForgetAfterFrames != 0) return;
        foreach (var (entity, laid) in _laid)
            if (laid.UsedAt + ForgetAfterFrames < _frameNumber) _forgotten.Add(entity);
        foreach (var entity in _forgotten)
        {
            _spareLayouts.Push(_laid[entity]);
            _laid.Remove(entity);
        }
        _forgotten.Clear();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(in SpriteInstance instance, UInt128 rank, int source, SpriteBlend blend, int settling = 0)
    {
        if (_count == _instances.Length) Grow();
        _instances[_count] = instance;
        if (_runCount > 0)
        {
            ref var last = ref _runs[_runCount - 1];
            // The blend is part of the rank, but a font's number may be a texture's too.
            if (last.Rank == rank && last.Source == source && last.Settling == settling && last.Buffer == KeptTiles.FrameBuffer)
            {
                last.Count++;
                _count++;
                return;
            }
        }
        if (_runCount == _runs.Length) GrowRuns();
        _runs[_runCount++] = new SpriteRun { Rank = rank, First = _count++, Count = 1, Source = source, Blend = blend, Settling = settling };
    }

    /// <summary>Has tiles that are on the card drawn from there.</summary>
    private void AddKept(in TilePiece piece, UInt128 rank)
    {
        _keptCount += piece.Count;
        var run = new SpriteRun { Rank = rank, First = piece.First, Count = piece.Count, Source = piece.Source, Buffer = piece.Buffer, Blend = SpriteBlend.Alpha };
        if (_runCount > 0)
        {
            ref var last = ref _runs[_runCount - 1];
            if (last.Rank == rank && last.IsBefore(run))
            {
                last.Count += run.Count;
                return;
            }
        }
        if (_runCount == _runs.Length) GrowRuns();
        _runs[_runCount++] = run;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow()
    {
        var room = _instances.Length * 2;
        Array.Resize(ref _instances, room);
        _sortedInstances = new SpriteInstance[room];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowRuns()
    {
        Array.Resize(ref _runs, _runs.Length * 2);
        _sortedRuns = new SpriteRun[_runs.Length];
    }

    /// <summary>Back to front: the layer, then the order, then the blend and the texture, each run of them kept in the
    /// order it was found.</summary>
    internal static UInt128 RankOf(short layer, float order, SpriteBlend blend, uint source)
    {
        var biased = (uint)(ushort)layer ^ 0x8000u;
        var orderBits = BitConverter.SingleToUInt32Bits(order == 0 ? 0 : order);
        orderBits = orderBits >> 31 != 0 ? ~orderBits : orderBits | 0x8000_0000u;
        return ((UInt128)biased << LayerShift) | ((UInt128)orderBits << OrderShift) | ((UInt128)(uint)blend << BlendShift) | source;
    }

    /// <summary>A stable radix sort of the runs a byte at a time, over only the bytes that differ; a world found in order
    /// already is left as it is.</summary>
    private void Sort()
    {
        var runs = _runs.AsSpan(0, _runCount);
        var sorted = true;
        for (var at = 1; at < runs.Length && sorted; at++) sorted = runs[at - 1].Rank <= runs[at].Rank;
        if (sorted)
        {
            // In order as gathered: the gathered instances are the ones drawn, and the next frame gathers into the others.
            (_sortedInstances, _instances) = (_instances, _sortedInstances);
            (_sortedRuns, _runs) = (_runs, _sortedRuns);
            return;
        }
        UInt128 differ = 0;
        var first = runs[0].Rank;
        foreach (ref readonly var run in runs) differ |= run.Rank ^ first;
        var (from, into) = (_runs, _sortedRuns);
        for (var place = 0; place < RankBytes; place++)
        {
            var shift = place * 8;
            if ((byte)(differ >> shift) == 0) continue;
            Array.Clear(_counts);
            foreach (ref readonly var run in from.AsSpan(0, _runCount)) _counts[(byte)(run.Rank >> shift)]++;
            var total = 0;
            for (var digit = 0; digit < Radix; digit++) (total, _counts[digit]) = (total + _counts[digit], total);
            foreach (ref readonly var run in from.AsSpan(0, _runCount)) into[_counts[(byte)(run.Rank >> shift)]++] = run;
            (from, into) = (into, from);
        }
        (_sortedRuns, _runs) = (from, into);
        var placed = 0;
        foreach (ref var run in _sortedRuns.AsSpan(0, _runCount))
        {
            if (run.Buffer != KeptTiles.FrameBuffer) continue;
            _instances.AsSpan(run.First, run.Count).CopyTo(_sortedInstances.AsSpan(placed));
            run.First = placed;
            placed += run.Count;
        }
    }

    private void Upload()
    {
        if (_count == 0) return;
        if (_count > _instanceCapacity)
        {
            _device.Destroy(_instanceBuffer);
            _instanceCapacity = (int)BitOperations.RoundUpToPowerOf2((uint)_count);
            _instanceBuffer = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_instanceCapacity * SpriteInstance.Size), true, Label);
        }
        _device.UpdateBuffer<SpriteInstance>(_instanceBuffer, 0, _sortedInstances.AsSpan(0, _count));
    }

    private int Record(in View2D view, uint width, uint height, float time)
    {
        var block = new FrameBlock
        {
            Projection = view.Matrix,
            ScreenPixelSize = new Vector2(1f / Math.Max(width, 1), 1f / Math.Max(height, 1)),
            Time = time,
            ScreenFlip = -1,
        };
        _device.UpdateBuffer<FrameBlock>(_frame, 0, new ReadOnlySpan<FrameBlock>(in block));
        _commands.SetViewport(new Viewport(0, 0, width, height));
        _commands.SetUniformBuffer(FrameSlot, _frame);
        _commands.SetVertexBuffer(0, _quad);
        var textures = _library.Textures;
        var fonts = _library.Fonts;
        var linear = textures.SamplerFor(TextureFilter.Linear, TextureWrap.Clamp);
        var draws = 0;
        var blend = -1;
        for (var next = 0; next < _runCount;)
        {
            var drawn = _sortedRuns[next++];
            // Runs apart only in their order are still one draw.
            for (; next < _runCount && _sortedRuns[next].Source == drawn.Source && _sortedRuns[next].Blend == drawn.Blend && drawn.IsBefore(_sortedRuns[next]); next++)
                drawn.Count += _sortedRuns[next].Count;
            if ((int)drawn.Blend != blend)
            {
                blend = (int)drawn.Blend;
                _commands.SetPipeline(_pipelines[blend]);
            }
            if (drawn.Source >= 0)
            {
                ref readonly var texture = ref textures.EntryOf(new TextureId((uint)drawn.Source));
                _commands.SetTexture(TextureSlot, texture.Gpu, texture.Sampler);
            }
            else if (fonts.FaceOf(new FontId((uint)-drawn.Source)) is { } face) _commands.SetTexture(TextureSlot, face.Texture, linear);
            var buffer = drawn.Buffer == KeptTiles.FrameBuffer ? _instanceBuffer : _keptTiles[drawn.Buffer];
            _commands.SetVertexBuffer(1, buffer, (uint)(drawn.First * SpriteInstance.Size));
            _commands.Draw(QuadCorners, (uint)drawn.Count);
            draws++;
        }
        return draws;
    }

    private Pipeline PipelineFor(Fluxion.Rhi.Shader shader, Fluxion.ShaderCompiler.CompiledShader module, BlendState blend) => _device.CreatePipeline(new PipelineSetup
    {
        Shader = shader,
        Attributes =
        [
            new(0, VertexFormat.Float2, 0, 0),
            new(1, VertexFormat.Float4, 0, 1),
            new(2, VertexFormat.Float4, 16, 1),
            new(3, VertexFormat.Float4, 32, 1),
            new(4, VertexFormat.Float4, 48, 1),
        ],
        Buffers = [new(sizeof(float) * 2), new(SpriteInstance.Size, VertexStep.PerInstance)],
        Topology = Topology.TriangleStrip,
        Blend = blend,
        UniformBlocks = [.. module.Blocks.Select(block => block.Name)],
        Textures = [.. module.Textures.Select(texture => texture.Name)],
        ColorFormats = [GraphicsDevice.ColorFormat],
        Label = Label,
    });

    /// <summary>A blend of the colour that leaves the alpha as it was.</summary>
    private static BlendState ColourOnly(BlendFactor source, BlendFactor destination, BlendOp operation) =>
        new(true, source, destination, operation, BlendFactor.Zero, BlendFactor.One, BlendOp.Add);

    public void Dispose()
    {
        foreach (var pipeline in _pipelines) _device.Destroy(pipeline);
        _device.Destroy(_plain);
        _device.Destroy(_multiply);
        _device.Destroy(_quad);
        _device.Destroy(_frame);
        _device.Destroy(_instanceBuffer);
        _keptTiles.Dispose();
    }
}
