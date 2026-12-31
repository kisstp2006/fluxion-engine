// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

// What the last frames drew and took, read back for tools and tests.
public sealed partial class SceneRenderer3D
{
    /// <summary>The size the world was last drawn at: the picture's, or less while it is upscaled.</summary>
    public (uint Width, uint Height) DrawnSize => (_width, _height);

    /// <summary>What the shadows drew a few frames ago, as the GPU told it.</summary>
    public ShadowStatistics3D ShadowStatistics => _shadows.Statistics;
    /// <summary>The largest and the smallest of the last frame's shadow views, in texels across, for the tests.</summary>
    internal (int Largest, int Smallest) ShadowViewSides
    {
        get
        {
            var (largest, smallest) = (0, int.MaxValue);
            foreach (ref readonly var view in _shadows.Planner.Views)
                (largest, smallest) = (Math.Max(largest, (int)view.Info.X), Math.Min(smallest, (int)view.Info.X));
            return (largest, smallest);
        }
    }

    /// <summary>How wide a texel of each of the last frame's shadow views is, in metres, in the order the lights stand in, for the tests.</summary>
    internal float[] ShadowViewTexels
    {
        get
        {
            var texels = new float[_shadows.Planner.ViewCount];
            for (var view = 0; view < texels.Length; view++) texels[view] = _shadows.Planner.Views[view].Texel;
            return texels;
        }
    }

    /// <summary>The sprites and labels drawn last frame, for the tests.</summary>
    internal int FlatDrawn => _billboards.Drawn;
    /// <summary>How many pipelines sprites and labels have been given, for the tests.</summary>
    internal int FlatPipelines => _billboards.PipelinesMade;

    /// <summary>The CPU's time over the last frame drawn: gathering the scene, writing what changed and recording and
    /// handing over the passes.</summary>
    public double CpuMilliseconds { get; private set; }

    /// <summary>Whether each pass is timed on the GPU, for <see cref="ReadPassTimings"/>.</summary>
    public bool ProfilePasses
    {
        get => _profiling;
        set
        {
            _profiling = value;
            _graph.Profile(value ? (int)MarkFirstPass : -1, _profiledPast);
        }
    }

    /// <summary>How many of the frame's first passes <see cref="ProfilePasses"/> leaves out: a frame times
    /// <see cref="MostProfiledPasses"/> at most, so the rest are timed in frames of their own.</summary>
    public int ProfiledPast
    {
        get => _profiledPast;
        set
        {
            _profiledPast = value;
            ProfilePasses = _profiling;
        }
    }

    /// <summary>How many passes a frame times at most, while <see cref="ProfilePasses"/>.</summary>
    public int MostProfiledPasses => _graph.MostProfiled;

    /// <summary>The GPU's time over each pass of the frame <see cref="ReadStats"/> last read, while
    /// <see cref="ProfilePasses"/>.</summary>
    public List<(string Pass, double Milliseconds)> ReadPassTimings() => _graph.PassTimings(_timings);

    /// <summary>The marks of the newest frame that the card has finished, without waiting; false where none has since the last time.</summary>
    private bool TakeTimings(out Timings timings)
    {
        _graph.MarksAskedFor();
        return _device.TryGetTimings(out timings);
    }

    /// <summary>For how many frames the same passes are timed for a report.</summary>
    private const int FramesOfPasses = 24;
    private int _framesTimed;
    /// <summary>The renderer whose passes are timed for the report now: the main picture's, then each live camera's and each mirror's, as a frame has marks
    /// for one of them.</summary>
    private SceneRenderer3D? _timed;

    /// <summary>Adds what the passes took on the card to the report that is kept (<see cref="FrameParts"/>). A frame times some of them; the rest come later.</summary>
    private void KeepCardTimes()
    {
        SceneRenderer3D[] all = [this, .. _views?.Renderers ?? [], .. _mirrorViews?.Renderers ?? []];
        // A camera or a mirror may have gone since the last frame.
        var timed = _timed is { } kept && all.Contains(kept) ? kept : TimeFromNowOn(this);
        if (!timed.KeepOwnCardTimes()) return;
        var next = all[(Array.IndexOf(all, timed) + 1) % all.Length];
        if (next == timed) return;
        timed.ProfilePasses = false;
        TimeFromNowOn(next);
    }

    /// <summary>The next frames' marks are those of <paramref name="renderer"/>'s passes, and none written before.</summary>
    private SceneRenderer3D TimeFromNowOn(SceneRenderer3D renderer)
    {
        renderer._graph.ForgetMarks();
        return _timed = renderer;
    }

    /// <summary>The same for the passes of this one's picture; true once all of them had their turn.</summary>
    private bool KeepOwnCardTimes()
    {
        if (!_profiling) ProfilePasses = true;
        if (!TakeTimings(out _timings)) return false;
        var timings = ReadPassTimings();
        foreach (var (pass, milliseconds) in timings) FrameParts.AddCard(pass, milliseconds);
        if (++_framesTimed < FramesOfPasses) return false;
        _framesTimed = 0;
        ProfiledPast = _graph.RanOutOfMarks ? ProfiledPast + MostProfiledPasses : 0;
        return ProfiledPast == 0;
    }

    /// <summary>The renderers of the render views, for the tests.</summary>
    internal IEnumerable<SceneRenderer3D>? Views => _views?.Renderers;
    /// <summary>For tests: whether a camera's picture that is turned on for the first time is drawn at once.</summary>
    internal bool IsNextViewReady => _views is { IsNextReady: true } && !_pictureLayer.IsNone;

    /// <summary>The depth pyramid's levels and the size of its first, for the tests.</summary>
    internal (uint Width, uint Height, uint Levels) PyramidSize => (_pyramidWidth, _pyramidHeight, _pyramidLevels);

    /// <summary>A level of the depth pyramid as the last frame left it, for the tests: as the device reads a texture
    /// back, eight bits a channel, the depth in red.</summary>
    internal void ReadPyramid(uint level, Span<byte> rgba) => _device.ReadTexture(_pyramid, rgba, new Subresource(level, 0));

    /// <summary>The surfaces the last frame's shading left, their roughness and how far along the view each is, cleared to
    /// one where nothing was shaded: for the tests.</summary>
    internal Texture ShadedSurfaces => _surfaces;

    /// <summary>How many times the lens's hidden area was placed on the eye's picture or a pipeline made for it, for the
    /// tests.</summary>
    internal int LensMade => _lens.Made;
    /// <summary>Whether the graphics card itself followed the last frame's paths.</summary>
    internal bool PathsByCard => _paths is { ByCard: true };

    /// <summary>A colour texture's texels as they are, four floats each, the top row first: half floats and ten-bit
    /// ones too, which the rhi reads back only as eight bits. What an HDR capture reads.</summary>
    public void ReadLinear(Texture texture, Span<float> into)
    {
        var info = _device.InfoOf(texture);
        var count = info.Width * info.Height * 4;
        if (into.Length < count) throw new ArgumentException($"{count} floats are needed, not {into.Length}", nameof(into));
        if (_readTexels.IsNone) _readTexels = _shaders.CreateCompute("read-texels");
        var floats = _device.CreateBuffer(BufferKind.Storage, count * sizeof(float), false, "3D texels read");
        var list = new CommandList(capacity: 8);
        list.Barrier(floats, Access.Storage);
        list.SetPipeline(_readTexels);
        list.SetTexture(0, texture, _point);
        list.SetStorageBuffer(0, floats);
        list.Dispatch(ThreadGroups.For(info.Width, ImageGroup), ThreadGroups.For(info.Height, ImageGroup));
        list.Barrier(floats, Access.Read);
        _device.Submit(list);
        _device.ReadBuffer(floats, 0, into[..(int)count]);
        _device.Destroy(floats);
    }

    /// <summary>A 3D texture's red channel as it is, a float a texel, x fastest, then y, then z: for the tests.</summary>
    internal float[] ReadVolume(Texture texture)
    {
        var info = _device.InfoOf(texture);
        var count = info.Width * info.Height * info.DepthOrLayers;
        if (_readVolume.IsNone) _readVolume = _shaders.CreateCompute("read-volume");
        var floats = _device.CreateBuffer(BufferKind.Storage, count * sizeof(float), false, "3D volume read");
        var list = new CommandList(capacity: 8);
        list.Barrier(floats, Access.Storage);
        list.SetPipeline(_readVolume);
        list.SetTexture(0, texture, _point);
        list.SetStorageBuffer(0, floats);
        list.Dispatch(ThreadGroups.For(info.Width, VolumeGroup), ThreadGroups.For(info.Height, VolumeGroup), ThreadGroups.For(info.DepthOrLayers, VolumeGroup));
        list.Barrier(floats, Access.Read);
        _device.Submit(list);
        var into = new float[count];
        _device.ReadBuffer(floats, 0, into.AsSpan());
        _device.Destroy(floats);
        return into;
    }

    /// <summary>The render graph's passes in the order they run.</summary>
    public IEnumerable<string> Passes => _graph.Order;

    /// <summary>Whether the bending runs on the compute queue beside the drawing.</summary>
    public bool BendsBeside => _graph.HasComputeQueue;

    /// <summary>Instances written to the GPU in the last frame: none for a still world.</summary>
    public int InstancesWritten => Scene.Written;

    /// <summary>What the last frame streamed of meshes' levels.</summary>
    public GeometryStreaming3D GeometryStreaming => Pool.Streaming.Stats;

    /// <summary>What the last frame streamed of materials' pictures.</summary>
    public PictureStreaming3D TextureStreaming => Materials.Streaming.Stats;

    /// <summary>How many times the fog's grid's textures were made, for the tests.</summary>
    internal int FogGridsMade => _fog.GridsMade;

    /// <summary>Whether the shadows' atlas is there at its full size.</summary>
    internal bool HasShadowAtlas => _shadows.IsReadied;
    /// <summary>The shadow views planned for the last frame, and the texels across one of them, for the tests.</summary>
    internal int ShadowViews => _shadows.PlannedViews;
    internal int ShadowViewSide(int view) => _shadows.ViewSide(view);

    /// <summary>What the frame's lists of clusters, corners and indices take, how many full corners the frame has room for, and the most the instances
    /// would draw, for the tests.</summary>
    internal (long Bytes, uint FullCorners, GeometryPool.DrawnMost Drawable) ListRoom =>
        ((long)_clusters.Room * ClusterBytes + (long)_corners.Room * CornerBytes + (long)_clusterIndices.Room * sizeof(uint), _fullCorners, Scene.Drawable);

    /// <summary>How many tiles the last frame listed whose light scatters under their surfaces, and how many the list has room for, for the tests.</summary>
    internal (uint Listed, uint Room) SubsurfaceTiles
    {
        get
        {
            Span<uint> draw = stackalloc uint[(int)SubsurfaceDrawWords];
            _device.ReadBuffer(_subsurfaceDraws, 0, draw);
            return (draw[1], ThreadGroups.For(_width, SubsurfaceTileSide) * ThreadGroups.For(_height, SubsurfaceTileSide));
        }
    }

    /// <summary>The most groups one of the last frame's draws or dispatches of runs of meshlets asked for, for the tests.</summary>
    internal uint MostItemGroups
    {
        get
        {
            const int WordsASlot = (int)ArgumentSlot.Stride / sizeof(uint);
            Span<uint> words = stackalloc uint[(int)RegionCount * WordsASlot];
            _device.ReadBuffer(_arguments, ArgumentSlot.Offset(ArgumentSlot.Items), words);
            var most = 0u;
            for (var slot = 0; slot < words.Length; slot += WordsASlot) most = Math.Max(most, words[slot] * words[slot + 1]);
            return most;
        }
    }

    /// <summary>How many times the renderer was sized again, for the tests.</summary>
    internal int Resizes { get; private set; }

    /// <summary>How many times the tone pass's pipeline, the mirror's pipeline or the mirror's picture was made, for the
    /// tests.</summary>
    internal int OutputsMade { get; private set; }

    /// <summary>The passes the last frame turned on, for the tests.</summary>
    internal IEnumerable<string> PassesOn => _graph.Enabled;

    /// <summary>The last frame's counters, read back from the GPU (which waits for it), and its timings where the
    /// device keeps them.</summary>
    public Renderer3DStats ReadStats()
    {
        Span<uint> counters = stackalloc uint[Counter.Count];
        _device.ReadBuffer(_counters, 0, counters);
        double culling = 0, frame = 0;
        if (!TakeTimings(out _timings)) _timings = default;
        ref readonly var timings = ref _timings;
        if ((timings.Kept & (1u << (int)MarkCulled)) != 0)
        {
            culling = (timings.Marks[(int)MarkCulled] - timings.Marks[(int)MarkStart]) / NanosecondsPerMillisecond;
            if ((timings.Kept & (1u << (int)MarkShaded)) != 0)
                frame = (timings.Marks[(int)MarkShaded] - timings.Marks[(int)MarkStart]) / NanosecondsPerMillisecond;
        }
        Span<int> read = MemoryMarshal.Cast<uint, int>(counters);
        return new Renderer3DStats(
            Scene.Taken, read[Counter.InstancesTested], read[Counter.InstancesSeen], read[Counter.InstancesSeenLate],
            read[Counter.MeshletsTested], read[Counter.MeshletsSeen],
            read[Counter.MeshletsDropped + (int)CullResult.OutsideFrustum], read[Counter.MeshletsDropped + (int)CullResult.FacingAway],
            read[Counter.MeshletsDropped + (int)CullResult.TooSmall], read[Counter.MeshletsDropped + (int)CullResult.Hidden],
            read[Counter.Clusters], read[Counter.Triangles], read[Counter.Overflow], culling, frame);
    }

    /// <summary>The GPU's time over the newest frame <see cref="RenderEyes"/> drew that the GPU has finished, in
    /// milliseconds: <paramref name="frame"/> from the first pass of the left eye's graph, the light from everywhere and
    /// the sky made once a frame among them, to the last of the right eye's, the window's mirror between; and
    /// <paramref name="eyes"/>, each eye's own from its start to its picture as <see cref="ReadStats"/> times a frame, added
    /// together. It never waits: false where the device keeps no timings or the frames finished since the device's timings
    /// were last read were not drawn for two eyes. Reading closes the timings of the frames drawn since, so it is read once
    /// a frame, after the eyes.</summary>
    public bool TryReadStereoMilliseconds(out double frame, out double eyes)
    {
        (frame, eyes) = (0, 0);
        if (!TakeTimings(out var timings) || (timings.Kept & StereoMarks) != StereoMarks) return false;
        var marks = timings.Marks;
        frame = (marks[(int)MarkFrameEnd] - marks[(int)MarkFrameStart]) / NanosecondsPerMillisecond;
        eyes = (marks[(int)MarkFirstEyeShaded] - marks[(int)MarkFirstEyeStart] + marks[(int)MarkShaded] - marks[(int)MarkStart]) / NanosecondsPerMillisecond;
        return true;
    }

    /// <summary>For the tests, which hold pictures against each other to the last bit: a frame hangs on nothing that comes
    /// when it is ready. No shaders are changed between two frames, those the materials ask for are waited for, and so is
    /// what the GPU tells of the frame before.</summary>
    internal static bool Repeatable;

    /// <summary>How many custom surface shaders have a pass that runs them, on solid surfaces and on corners.</summary>
    internal int CustomSurfaces => _custom.Count;
    internal int CornerMovers => _movers.Count;

    /// <summary>What the GPU copied for <paramref name="readback"/>, where it has, or once it has where frames are
    /// <see cref="Repeatable"/>.</summary>
    internal static bool TryTake(Device device, Readback readback, Span<uint> into)
    {
        if (device.TryTake(readback, into)) return true;
        if (!Repeatable) return false;
        device.Flush();
        while (!device.TryTake(readback, into)) Thread.Yield();
        return true;
    }
}
