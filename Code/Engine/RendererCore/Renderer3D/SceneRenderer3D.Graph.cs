// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

// The frame's buffers and pictures by its size, and its passes: what each reads and writes, for the graph to order.
public sealed partial class SceneRenderer3D
{
    /// <summary>What a frame's lists may hold at most: of the runs of meshlets it looks through those of one kind, the clusters it draws and, where it
    /// draws them without mesh shaders, their vertices and indices. What is past them is not drawn. Set apart from these by the tests alone.</summary>
    internal (uint Items, uint Clusters, uint Vertices, uint Indices) MostListed { get; set; } = (MostItemsOf(GeometryPath3D.Compute), 1 << 21, 1 << 22, 1 << 24);

    /// <summary>The most runs of meshlets of one kind a frame may look through on a path: as many as a buffer has room for, and with mesh shaders
    /// as many as one draw takes, a group for each.</summary>
    internal static uint MostItemsOf(GeometryPath3D path) => path == GeometryPath3D.MeshShaders ? GpuConstants.MostMeshGroups : int.MaxValue / (WorkItemBytes * RegionCount);
    private uint MostItems => Math.Min(MostListed.Items, MostItemsOf(Path));

    /// <summary>The words of the counters the lists' lengths are among, and every how many frames they are read back.</summary>
    private const int ListWords = Counter.FullCorners + 1, ListsReadEvery = 8;
    private readonly uint[] _listLengths = new uint[ListWords];
    private Readback _listsRead;
    private bool _readingLists, _toldOfLists;
    private long _listsAskedAt = -ListsReadEvery;
    /// <summary>The most a frame was seen to have of each: more than its meshes' meshlets, where many instances are near.</summary>
    private uint _clustersSeen, _cornersSeen, _indicesSeen;
    /// <summary>How many of the frame's corners there is room for as full ones: with where they were and where they are on the lightmap.</summary>
    private uint _fullCorners;

    /// <summary>The corners there is room for, the full ones among them, beside the second halves of those.</summary>
    private uint CornerCapacity => Math.Min((uint)_corners.Room - _fullCorners, MostListed.Vertices);

    /// <summary>Whether what is drawn is a debug view, whose corners carry their cluster's number: not of the exposure, which is lit.</summary>
    private bool NumbersClusters => _debugView is not (DebugView3D.None or DebugView3D.Exposure);

    /// <summary>After a frame, how long its lists would have to be, a few frames behind it: the next ones are, and what is past the most they
    /// may hold is said once.</summary>
    private void ReadLists()
    {
        if (_readingLists)
        {
            if (!TryTake(_device, _listsRead, _listLengths)) return;
            _readingLists = false;
            var (items, clusters) = (0u, _listLengths[Counter.Clusters]);
            for (var region = 0; region < RegionCount; region++) items = Math.Max(items, _listLengths[region]);
            var most = MostListed;
            var (vertices, indices) = (_listLengths[Counter.Corners] + _listLengths[Counter.FullCorners], _listLengths[Counter.Indices]);
            (_clustersSeen, _cornersSeen, _indicesSeen) = (Math.Max(_clustersSeen, clusters), Math.Max(_cornersSeen, vertices), Math.Max(_indicesSeen, indices));
            if (!_toldOfLists && (items > MostItems || clusters > most.Clusters || Path == GeometryPath3D.Compute && (vertices > most.Vertices || indices > most.Indices)))
            {
                _toldOfLists = true;
                static string Past(uint count, uint most, string what) => count > most ? $" {count} {what} (limit {most})." : "";
                Log.Warning("The frame contains more geometry than the 3D renderer can draw. Some objects are incomplete. Increase LodErrorPixels to reduce the geometry."
                    + Past(items, MostItems, "runs of meshlets") + Past(clusters, most.Clusters, "meshlets") + Past(vertices, most.Vertices, "vertices") + Past(indices, most.Indices, "indices"));
            }
        }
        if (_frame - _listsAskedAt < ListsReadEvery) return;
        _listsRead = _device.ReadBufferLater(_counters, 0, ListWords * sizeof(uint));
        (_readingLists, _listsAskedAt) = (true, _frame);
    }

    /// <summary>The frame's lists made large enough for so many instances, meshlets and work items; true when one was
    /// made again.</summary>
    private bool Size(int instances, int meshlets, uint items)
    {
        var most = MostListed;
        var instanceCapacity = Math.Max((uint)instances, InstancesAtLeast);
        var itemCapacity = Math.Max(items, ItemsAtLeast);
        // What all the instances would draw at their finest is enough. Where that is much, what a frame sees of them is guessed until one is read back.
        var drawable = Scene.Drawable;
        var guessed = Math.Max((long)meshlets * 2, instances);
        var clusterCapacity = Room(drawable.Meshlets, Math.Max(guessed, AmpleClusters), _clustersSeen, ClustersAtLeast, most.Clusters);
        var remade = _items.Hold(itemCapacity, MostItems) | _retests.Hold(instanceCapacity, int.MaxValue) | _clusters.Hold(clusterCapacity, most.Clusters);
        if (Path == GeometryPath3D.Compute)
        {
            var corners = Room(drawable.Vertices, Math.Max(guessed * GpuConstants.MeshletVertexLimit, AmpleCorners), _cornersSeen, CornersAtLeast, most.Vertices);
            _fullCorners = NumbersClusters ? corners : (uint)Math.Min(Scene.FullCorners, corners);
            remade |= _corners.Hold(corners + _fullCorners, most.Vertices * 2);
            remade |= _clusterIndices.Hold(Room(drawable.Indices, Math.Max(guessed * GpuConstants.MeshletTriangleLimit * 3, AmpleIndices), _indicesSeen, IndicesAtLeast, most.Indices), most.Indices);
        }
        return remade;

        static uint Room(long drawable, long guessed, uint seen, uint least, uint most) =>
            (uint)Math.Clamp(Math.Max(Math.Min(drawable, guessed), seen), Math.Min(least, most), most);
    }

    private void Resize(uint width, uint height, uint outWidth, uint outHeight)
    {
        Resizes++;
        // Drawn at another share of the same picture, the frames gathered go on.
        var pictureChanges = (outWidth, outHeight) != (_outWidth, _outHeight);
        (_width, _height) = (Math.Max(width, 1), Math.Max(height, 1));
        (_outWidth, _outHeight) = (Math.Max(outWidth, 1), Math.Max(outHeight, 1));
        _post.Resize(_width, _height, _outWidth, _outHeight);
        _cameraPasses.Resize(_width, _height, _outWidth, _outHeight);
        _shadows.Resize(_width, _height);
        _pyramidWidth = Math.Max((_width + 1) / 2, 1);
        _pyramidHeight = Math.Max((_height + 1) / 2, 1);
        _pyramidLevels = (uint)BitOperations.Log2(Math.Max(_pyramidWidth, _pyramidHeight)) + 1;
        if (!_pyramid.IsNone) _device.Destroy(_pyramid);
        _pyramid = _device.CreateTexture(new TextureDesc
        {
            Width = _pyramidWidth, Height = _pyramidHeight, MipLevels = _pyramidLevels, Format = PyramidFormat, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D depth pyramid");
        _pyramidHolds = false;
        if (!_subsurfaceTiles.IsNone) _device.Destroy(_subsurfaceTiles);
        var tiles = (ThreadGroups.For(_width, SubsurfaceTileSide)) * (ThreadGroups.For(_height, SubsurfaceTileSide));
        _subsurfaceTiles = _device.CreateBuffer(BufferKind.Vertex, tiles * sizeof(uint), false, "3D subsurface tiles", BufferUsage.Storage);
        // The next frame reads them as the frame before's, so they begin at nought.
        if (!_surfaces.IsNone) _device.Destroy(_surfaces);
        _surfaces = _device.CreateTexture(Attachment(ScreenGi3D.SurfaceFormat), Nought.For(_device, _width * _height * SurfaceBytes), "3D surfaces");
        _gi?.Resize((int)_width, (int)_height);
        _eyeGi?.Resize((int)_width, (int)_height);
        foreach (var textures in (ReadOnlySpan<WorkTextures>)[_fsrTextures, _scatteredTextures, _weightedTextures, _colourTextures, _customTextures, _writableLight]) textures.Reshape();
        ClearColourPyramid();
        TakeEffectTextures();
        if (pictureChanges)
        {
            _gatheredTextures.Reshape();
            TakeHistory();
            MakeLocalExposure();
        }
        if (!_built) return;
        _graph.Replace(_gPyramid, _pyramid);
        _graph.Replace(_gSurfaces, _surfaces);
        _gi?.Reimport(_graph);
        _graph.Replace(_gSubsurfaceTiles, _subsurfaceTiles);
        _graph.Resize(_gDepth, Attachment(DepthFormat));
        _graph.Resize(_gPrepass, Attachment(PrepassFormat));
        _graph.Resize(_gLight, LightDesc());
        foreach (var left in _gLeft) _graph.Resize(left, Attachment(LeftFormat));
        _graph.Resize(_gTiles, TilesDesc());
        _graph.Replace(_gLocalCounts, _localCounts);
        _graph.Replace(_gLocalBlurred, _localBlurred);
    }

    /// <summary>What temporal antialiasing keeps of a frame for the next, at the picture's size, which the world may be drawn smaller than:
    /// the light, the depth and the toon share, each twice, as one is written while the other is read.</summary>
    private (TextureDesc, string)[] GatheredShapes()
    {
        return [Kept(LightFormat, "3D history"), Kept(LightFormat, "3D history"), Kept(HistoryDepthFormat, "3D history depth"), Kept(HistoryDepthFormat, "3D history depth"),
            Kept(HistoryToonFormat, "3D history toon share"), Kept(HistoryToonFormat, "3D history toon share")];

        (TextureDesc, string) Kept(Format format, string label) =>
            (new TextureDesc { Width = _outWidth, Height = _outHeight, Format = format, Usage = Usage.Storage | Usage.Sampled }, label);
    }

    /// <summary>Has what temporal antialiasing gathers in there or on its way while it is <paramref name="wanted"/>, and not when it is not;
    /// whether it is there to gather in.</summary>
    private bool HoldHistory(bool wanted, bool now)
    {
        if (_gatheredTextures.Hold(wanted, now)) TakeHistory();
        return wanted && _gatheredTextures.AreMade;
    }

    /// <summary>The frames gathered begin anew in the textures there are now.</summary>
    private void TakeHistory()
    {
        _temporalFrames = 0;
        for (var at = 0; at < 2; at++)
        {
            (_history[at], _historyDepth[at], _historyToon[at]) = (_gatheredTextures[at], _gatheredTextures[at + 2], _gatheredTextures[at + 4]);
            if (!_built) continue;
            _graph.Replace(_gHistory[at], _history[at]);
            _graph.Replace(_gHistoryDepth[at], _historyDepth[at]);
            _graph.Replace(_gHistoryToon[at], _historyToon[at]);
        }
    }

    /// <summary>The other effects' textures as they are now, for the passes and the graph.</summary>
    private void TakeEffectTextures()
    {
        _colourPyramid = _colourTextures[0];
        if (!_built) return;
        _graph.Replace(_gColourPyramid, _colourPyramid);
        _graph.Replace(_gFsrMotion, _fsrTextures[0]);
        _graph.Replace(_gFsrLight, _fsrTextures[1]);
        _graph.Replace(_gScattered, _scatteredTextures[0]);
        _graph.Replace(_gCustomLayers, CustomLayers);
        _graph.Replace(_gAccumulated, _weightedTextures[0]);
        _graph.Replace(_gRevealed, _weightedTextures[1]);
    }

    /// <summary>Has what an effect works in there or on its way while it is <paramref name="wanted"/>, and not when it is not; whether the
    /// effect is on: wanted, and with all it works in.</summary>
    private bool Hold(WorkTextures textures, bool wanted, bool now)
    {
        if (textures.Hold(wanted, now))
        {
            if (textures == _colourTextures) ClearColourPyramid();
            TakeEffectTextures();
        }
        return wanted && textures.AreMade;
    }

    private TextureDesc ColourPyramidDesc()
    {
        var (width, height) = ((_width + 1) / 2, (_height + 1) / 2);
        return new TextureDesc
        {
            Width = width, Height = height, MipLevels = Math.Min((uint)BitOperations.Log2(Math.Max(width, height)) + 1, ColourPyramidLevels), Format = LightFormat,
            Usage = Usage.Storage | Usage.Sampled,
        };
    }

    /// <summary>The colour pyramid just made begins at nought, where the device does not make it so.</summary>
    private void ClearColourPyramid()
    {
        if (!_colourTextures.AreMade || Nought.IsGiven(_device)) return;
        var shape = ColourPyramidDesc();
        for (var level = 0; level < shape.MipLevels; level++)
        {
            var (width, height) = (Math.Max(shape.Width >> level, 1), Math.Max(shape.Height >> level, 1));
            _device.WriteTexture(_colourTextures[0], Nought.For(_device, width * height * LightBytes), new TextureRegion((uint)level, 0, 0, 0, width, height, 1));
        }
    }

    /// <summary>Has ready at once what the effects that are on in <paramref name="owner"/> work in, for a second eye's first frame.</summary>
    private void HoldAs(SceneRenderer3D owner)
    {
        _post.HoldAs(owner._post);
        _cameraPasses.HoldAs(owner._cameraPasses);
        Hold(_fsrTextures, owner._fsrTextures.AreMade, now: true);
        Hold(_scatteredTextures, owner._scatteredTextures.AreMade, now: true);
        Hold(_customTextures, owner._customTextures.AreMade, now: true);
        Hold(_weightedTextures, owner._weightedTextures.AreMade, now: true);
        Hold(_colourTextures, owner._colourTextures.AreMade, now: true);
    }

    /// <summary>Whether the frame's light can be written in place, as line art, depth of field and traced paths do: from when the texture
    /// for it is there, which is made beside the frames unless <paramref name="now"/>. It stays so.</summary>
    private bool MakeLightWritable(bool now)
    {
        if (_lightStorage) return true;
        _writableLight.Hold(true, now);
        if (!_writableLight.AreMade) return false;
        _lightStorage = true;
        _graph.Adopt(_writableLight.TakeAway()[0], LightDesc());
        _graph.Resize(_gLight, LightDesc());
        return true;
    }

    /// <summary>The effects whose textures there are, for the tests.</summary>
    internal IEnumerable<string> EffectsHeld => new[]
        {
            ("temporal antialiasing", _gatheredTextures), ("FSR", _fsrTextures), ("subsurface", _scatteredTextures), ("weighted transparency", _weightedTextures),
            ("colour pyramid", _colourTextures), ("custom surfaces", _customTextures),
        }.Where(effect => effect.Item2.AreMade).Select(effect => effect.Item1).Concat(_post.Held).Concat(_cameraPasses.Holds ? ["picture passes"] : []);

    /// <summary>Local exposure's grid at the picture's size, started over.</summary>
    private void MakeLocalExposure()
    {
        (_localWidth, _localHeight) = (ThreadGroups.For(_outWidth, LocalCellPixels), ThreadGroups.For(_outHeight, LocalCellPixels));
        var words = _localWidth * _localHeight * LocalDepth * 2;
        if (!_localCounts.IsNone) _device.Destroy(_localCounts);
        _localCounts = _device.CreateBuffer<uint>(BufferKind.Storage, new uint[words], false, words * sizeof(uint), "3D local exposure counts");
        if (!_localBlurred.IsNone) _device.Destroy(_localBlurred);
        _localBlurred = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = _localWidth, Height = _localHeight, DepthOrLayers = LocalDepth, Format = Format.Rgba16Float,
            Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D local exposure");
    }

    private TextureDesc Attachment(Format format) => new() { Width = _width, Height = _height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled };

    /// <summary>The frame's light: drawn into, read, and written in place by line art once a material is toon.</summary>
    private TextureDesc LightDesc() => LightDesc(_lightStorage);

    private TextureDesc LightDesc(bool writable) => Attachment(LightFormat) with
    {
        Usage = Usage.RenderTarget | Usage.Sampled | (writable ? Usage.Storage : 0),
    };

    /// <summary>The layers the custom surface shaders write, or those without any where there is nothing to run.</summary>
    private Texture CustomLayers => _customTextures.AreMade ? _customTextures[0] : _custom.Untouched1x1;

    private TextureDesc ScatteredDesc() => new() { Width = _width, Height = _height, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled };

    private TextureDesc FsrMotionDesc() => new() { Width = _width, Height = _height, Format = Format.Rg16Float, Usage = Usage.Storage | Usage.Sampled };

    private TextureDesc FsrLightDesc() => new() { Width = _outWidth, Height = _outHeight, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled };

    /// <summary>Every buffer the graph knows, as they are now: some were made again, larger.</summary>
    private void Reimport()
    {
        _graph.Replace(_gInstances, Scene.Instances.Buffer);
        _graph.Replace(_gChanged, Scene.Instances.Packed);
        _graph.Replace(_gTargets, Scene.Instances.Targets);
        _graph.Replace(_gMeshes, Pool.Meshes.Buffer);
        _graph.Replace(_gLevels, Pool.Levels.Buffer);
        _graph.Replace(_gMeshlets, Pool.Meshlets.Buffer);
        _graph.Replace(_gMeshletData, Pool.MeshletData.Buffer);
        _graph.Replace(_gPool, Pool.Vertices.Buffer);
        _graph.Replace(_gAfterIndices, Pool.AfterIndices.Buffer);
        _graph.Replace(_gSkinVertices, Pool.SkinVertices.Buffer);
        _graph.Replace(_gMorphRanges, Pool.MorphRanges.Buffer);
        _graph.Replace(_gMorphDeltas, Pool.MorphDeltas.Buffer);
        _graph.Replace(_gMeshletSkins, Pool.MeshletSkins.Buffer);
        _graph.Replace(_gMeshletBones, Pool.MeshletBones.Buffer);
        _graph.Replace(_gBones, Scene.Bones.Buffer);
        _graph.Replace(_gWeights, Scene.MorphWeights.Buffer);
        _graph.Replace(_gSkinJobs, Scene.SkinJobs.Buffer);
        _graph.Replace(_gBoundsJobs, Scene.BoundsJobs.Buffer);
        _graph.Replace(_gBounds, Scene.Bounds.Buffer);
        _graph.Replace(_gItems, _items.Buffer);
        _graph.Replace(_gRetests, _retests.Buffer);
        _graph.Replace(_gClusters, _clusters.Buffer);
        if (Path != GeometryPath3D.Compute) return;
        _graph.Replace(_gCorners, _corners.Buffer);
        _graph.Replace(_gClusterIndices, _clusterIndices.Buffer);
    }

    /// <summary>The frame's passes, once: what each reads and writes, for the graph to order and put barriers between.</summary>
    private void Build()
    {
        Pool.Upload();
        Scene.Upload();
        var graph = _graph;
        _gInstances = graph.Import(Scene.Instances.Buffer, "instances");
        _gMeshes = graph.Import(Pool.Meshes.Buffer, "meshes");
        _gLevels = graph.Import(Pool.Levels.Buffer, "mesh levels");
        _gMeshlets = graph.Import(Pool.Meshlets.Buffer, "meshlets");
        _gMeshletData = graph.Import(Pool.MeshletData.Buffer, "meshlet words");
        _gPool = graph.Import(Pool.Vertices.Buffer, "vertices");
        _gAfterIndices = graph.Import(Pool.AfterIndices.Buffer, "corners drawn after");
        _gSkinVertices = graph.Import(Pool.SkinVertices.Buffer, "joints and weights");
        _gMorphRanges = graph.Import(Pool.MorphRanges.Buffer, "morph ranges");
        _gMorphDeltas = graph.Import(Pool.MorphDeltas.Buffer, "morph deltas");
        _gMeshletSkins = graph.Import(Pool.MeshletSkins.Buffer, "meshlet joints");
        _gMeshletBones = graph.Import(Pool.MeshletBones.Buffer, "meshlet joint list");
        _gBones = graph.Import(Scene.Bones.Buffer, "bones");
        _gWeights = graph.Import(Scene.MorphWeights.Buffer, "morph weights");
        _gSkinJobs = graph.Import(Scene.SkinJobs.Buffer, "skin jobs");
        _gBoundsJobs = graph.Import(Scene.BoundsJobs.Buffer, "bounds jobs");
        _gBounds = graph.Import(Scene.Bounds.Buffer, "bent bounds");
        _gCounters = graph.Import(_counters, "counters");
        _gArguments = graph.Import(_arguments, "arguments");
        _gItems = graph.Import(_items.Buffer, "work items");
        _gRetests = graph.Import(_retests.Buffer, "retests");
        _gClusters = graph.Import(_clusters.Buffer, "clusters");
        (_gCorners, _gClusterIndices) = Path == GeometryPath3D.Compute
            ? (graph.Import(_corners.Buffer, "cluster corners"), graph.Import(_clusterIndices.Buffer, "cluster indices"))
            : (GraphResource.None, GraphResource.None);
        _gChanged = graph.Import(Scene.Instances.Packed, "changed instances");
        _gTargets = graph.Import(Scene.Instances.Targets, "changed instances' slots");
        _gPyramid = graph.Import(_pyramid, "depth pyramid", storage: true);
        _gDepth = graph.Transient(Attachment(DepthFormat), "depth");
        _gPrepass = graph.Transient(Attachment(PrepassFormat), "normals and motion");
        _gLight = graph.Transient(LightDesc(), "light");
        _gLeft = [.. LeftNames.Select(name => graph.Transient(Attachment(LeftFormat), name))];
        _gFsrMotion = graph.Import(_fsrTextures[0], "motion for FSR", storage: true);
        _gFsrLight = graph.Import(_fsrTextures[1], "light FSR gathered", storage: true);
        _gToonAtlas = graph.Import(_toon.Atlas, "toon atlas");
        _gScattered = graph.Import(_scatteredTextures[0], "light under the surfaces", storage: true);
        _gCustomLayers = graph.Import(CustomLayers, "what custom surfaces say");
        _gSubsurfaceDraws = graph.Import(_subsurfaceDraws, "subsurface draws");
        _gSubsurfaceTiles = graph.Import(_subsurfaceTiles, "subsurface tiles");
        _gColourPyramid = graph.Import(_colourPyramid, "colour pyramid", storage: true);
        _gSurfaces = graph.Import(_surfaces, "surfaces");
        _gAccumulated = graph.Import(_weightedTextures[0], "weighted light");
        _gRevealed = graph.Import(_weightedTextures[1], "weighted revealage");
        _gTiles = graph.Transient(TilesDesc(), "light tiles");
        _gSpheres = graph.Import(_lights.Spheres, "light spheres");
        _gDecalBounds = graph.Import(_decals.Bounds, "decal bounds");
        _gDecalGroups = graph.Import(_decals.Groups, "decal groups");
        _gMeshDecals = graph.Import(_meshDecals.Buffer, "mesh decals");
        _gSheets = graph.Import(_characterDecals.Sheets, "decal sheets");
        _sky.Build(graph);
        _probes?.Build(graph);
        _gi?.Build(graph, _sky.AtlasResource);
        _eyeGi?.Build(graph, _sky.AtlasResource);
        for (var at = 0; at < 2; at++)
        {
            _gHistory[at] = graph.Import(_history[at], $"gathered light {at}", storage: true);
            _gHistoryDepth[at] = graph.Import(_historyDepth[at], $"gathered depth {at}", storage: true);
            _gHistoryToon[at] = graph.Import(_historyToon[at], $"gathered toon share {at}", storage: true);
        }
        _gExposure = graph.Import(_exposureState, "exposure", storage: true);
        _gHistogram = graph.Import(_histogramCounts, "exposure histogram");
        _gLocalCounts = graph.Import(_localCounts, "local exposure counts");
        _gLocalBlurred = graph.Import(_localBlurred, "local exposure", storage: true);

        _pictureLayersPass = graph.AddPass("live pictures", DrawPictureLayers).Index;
        graph.AddPass("reset", Reset).Writes(_gCounters);
        _scatterPass = graph.AddPass("changed instances", Scatter).Binds(_gChanged).Binds(_gTargets).Writes(_gInstances).Index;
        _skinPass = graph.AddPass("bend", Bend, GraphQueue.AsyncCompute)
            .Binds(_gSkinJobs).Binds(_gSkinVertices).Binds(_gBones).Binds(_gMorphRanges).Binds(_gMorphDeltas).Binds(_gWeights).Writes(_gPool).Index;
        // On the queue that draws, as it reads the materials' pictures.
        _movePass = graph.AddPass("move corners", MoveCorners).Binds(_gInstances).Writes(_gPool).Index;
        _boundPass = graph.AddPass("bound bent meshlets", BoundBent, GraphQueue.AsyncCompute)
            .Binds(_gBoundsJobs).Binds(_gMeshlets).Binds(_gMeshletSkins).Binds(_gMeshletBones).Binds(_gBones).Writes(_gBounds).Index;
        for (var phase = GpuConstants.FirstPhase; phase <= GpuConstants.SecondPhase; phase++)
        {
            var at = phase;
            var first = phase == GpuConstants.FirstPhase;
            var cull = graph.AddPass(first ? "cull instances" : "cull the hidden instances again", list => CullInstances(list, at))
                .Binds(_gInstances).Binds(_gMeshes).Binds(_gLevels).Reads(_gPyramid).Writes(_gCounters).Writes(_gItems).Writes(_gRetests);
            if (!first) cull.Reads(_gArguments);
            graph.AddPass(first ? "arguments for the meshlets" : "arguments for the hidden meshlets", list => Arguments(list, at, AfterInstances))
                .Writes(_gCounters).Writes(_gArguments);
            if (Path == GeometryPath3D.Compute)
            {
                graph.AddPass(first ? "cull meshlets" : "cull the hidden meshlets again", list => CullMeshlets(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gBounds).Reads(_gPyramid).Reads(_gArguments)
                    .Writes(_gItems).Writes(_gCounters).Writes(_gClusters);
                graph.AddPass(first ? "arguments for emission" : "arguments for the hidden's emission", list => Arguments(list, at, AfterMeshlets))
                    .Writes(_gCounters).Writes(_gArguments);
                graph.AddPass(first ? "emit clusters" : "emit the hidden clusters", list => Emit(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gClusters).Reads(_gArguments)
                    .Writes(_gCounters).Writes(_gCorners).Writes(_gClusterIndices);
                graph.AddPass(first ? "arguments for the draws" : "arguments for the hidden's draws", list => Arguments(list, at, AfterEmission))
                    .Writes(_gCounters).Writes(_gArguments);
                graph.AddPass(first ? "prepass" : "prepass of the hidden", list => PrepassCompute(list, at))
                    .Reads(_gCorners).Reads(_gClusterIndices).Reads(_gArguments).Draws(_gDepth).Draws(_gPrepass);
            }
            else
            {
                graph.AddPass(first ? "mesh prepass" : "mesh prepass of the hidden", list => PrepassMesh(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gBounds).Reads(_gPyramid).Reads(_gArguments)
                    .Writes(_gItems).Writes(_gCounters).Writes(_gClusters).Draws(_gDepth).Draws(_gPrepass);
                if (!first)
                    graph.AddPass("arguments for shading", list => Arguments(list, at, AfterMeshlets)).Writes(_gCounters).Writes(_gArguments);
            }
            // The toon outlines' hulls, into the second phase's depth: the next frame's culling sees them.
            if (!first)
                _outlinePrepassPass = graph.AddPass("toon outlines' prepass", list => Outlines(list, true))
                    .Reads(_gPool).Reads(_gAfterIndices).Draws(_gDepth).Draws(_gPrepass).Index;
            if (!first && MirrorsSeen is not null)
                _mirrorDepthPass = graph.AddPass("mirrors' glass prepass", list => DrawMirrorGlass(list, true)).Draws(_gDepth).Draws(_gPrepass).Index;
            graph.AddPass(first ? "depth pyramid" : "depth pyramid for the next frame", list => BuildPyramid(list, at)).Reads(_gDepth).Writes(_gPyramid);
        }
        _shadows.AddPasses(graph, new ShadowRenderer3D.Inputs(_gInstances, _gMeshes, _gLevels, _gMeshlets, _gMeshletData, _gPool, _gAfterIndices, _gBounds, _gDepth, Scene, Pool));
        _fog.Build(graph, _gPyramid, pass =>
        {
            pass.Binds(_gSpheres).Reads(_gExposure).Reads(_sky.AtlasResource);
            _shadows.ReadBy(pass);
        });
        var particlesPass = graph.AddPass("particles", RecordParticles).Binds(_gSpheres).Reads(_gExposure).Reads(_sky.AtlasResource);
        _shadows.ReadBy(particlesPass);
        _particlesPass = particlesPass.Index;
        _toonShadowPass = graph.AddPass("toon own shadows", ToonShadows).Reads(_gPool).Reads(_gAfterIndices).Draws(_gToonAtlas).Index;
        // The box decals are bound on the screen and binned with the lights; the mesh decals drawn into their buffer
        // once the depth is known.
        _boundDecalsPass = graph.AddPass("bound decals", BoundDecals).Writes(_gDecalBounds).Writes(_gDecalGroups).Index;
        _binDepthPass = graph.AddPass("bin lights by depth", BinByDepth).Binds(_gSpheres).Binds(_gDecalBounds).Binds(_gDecalGroups).Writes(_gTiles).Index;
        var binTiles = graph.AddPass("bin lights into tiles", BinIntoTiles).Binds(_gSpheres).Reads(_gPyramid).Reads(_gDepth).Writes(_gTiles);
        _shadows.CoarseReadBy(binTiles);
        _binTilesPass = binTiles.Index;
        _binDecalTilesPass = graph.AddPass("bin decals into tiles", BinDecalsIntoTiles).Binds(_gDecalBounds).Binds(_gDecalGroups)
            .Reads(_gPyramid).Writes(_gTiles).Index;
        _bodiesPass = graph.AddPass("shade of figures", ShadeByBodies).Binds(graph.Import(_bodies.Told, "figures' bodies")).Reads(_gDepth).Reads(_gPrepass).Writes(_gTiles).Index;
        _meshDecalPass = graph.AddPass("mesh decals", DrawMeshDecals).Draws(_gDepth).Draws(_gMeshDecals).Index;
        // The decals stamped on bent meshes, into their sheets where the bend left their vertices.
        _stampPass = graph.AddPass("stamp decals", list => _characterDecals.Draw(list, _bindPictures, Pool.Vertices.Buffer))
            .Reads(_gPool).Draws(_gSheets).Index;
        var screenInputs = new ScreenInputs3D(_gDepth, _gPrepass, _gSurfaces, _gColourPyramid, _gExposure, BindScreenFrame);
        _gi?.BuildScreen(graph, screenInputs);
        _eyeGi?.BuildScreen(graph, screenInputs);
        _lensFillPass = graph.AddPass("lens fill", FillLens).Draws(_gDepth).Index;
        // What the solid surfaces' own shaders say of them, for the shading to read.
        var custom = graph.AddPass("custom surfaces", RunCustomSurfaces).Reads(_gArguments).Reads(_gExposure).Draws(_gDepth).Draws(_gCustomLayers);
        _customPass = custom.Index;
        if (Path == GeometryPath3D.Compute) custom.Reads(_gCorners).Reads(_gClusterIndices);
        else custom.Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters);
        if (Path == GeometryPath3D.Compute)
        {
            _shadePass = graph.AddPass("shade", list => Shade(list, false))
                .Reads(_gCorners).Reads(_gClusterIndices).Reads(_gArguments).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource)
                .Draws(_gDepth).Draws(_gLight).Index;
            _overdrawPass = graph.AddPass("overdraw", list => Shade(list, true))
                .Reads(_gCorners).Reads(_gClusterIndices).Reads(_gArguments).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource)
                .Draws(_gDepth).Draws(_gLight).Index;
        }
        else
        {
            _shadePass = graph.AddPass("shade", list => Shade(list, false))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Draws(_gDepth).Draws(_gLight).Index;
            _overdrawPass = graph.AddPass("overdraw", list => Shade(list, true))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Draws(_gDepth).Draws(_gLight).Index;
        }
        foreach (var pass in (ReadOnlySpan<int>)[_shadePass, _overdrawPass])
        {
            var shades = new RenderGraph.PassBuilder(graph, pass).Reads(_gToonAtlas).Reads(_gCustomLayers).Draws(_gSurfaces);
            foreach (var left in _gLeft) shades.Draws(left);
        }
        var around = graph.AddPass("light from everywhere", LightAround).Reads(_gDepth).Reads(_gPrepass).Reads(_gSurfaces).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource);
        foreach (var left in _gLeft) around.Reads(left);
        _aroundPass = around.Draws(_gLight).Index;
        _outlinePass = graph.AddPass("toon outlines", list => Outlines(list, false))
            .Reads(_gPool).Reads(_gAfterIndices).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Reads(_gToonAtlas)
            .Draws(_gDepth).Draws(_gLight).Index;
        _lineArtPass = graph.AddPass("line art", LineArt).Reads(_gDepth).Reads(_gPrepass).Writes(_gLight).Index;
        _sky.BuildClouds(graph, _gDepth);
        _skyDrawPass = graph.AddPass("sky", DrawSky)
            .Reads(_sky.SkyViewResource).Reads(_sky.TransmittanceResource).Reads(_sky.AtlasResource).Reads(_sky.CloudsResource(0)).Reads(_sky.CloudsResource(1)).Reads(_gExposure).Draws(_gDepth).Draws(_gLight).Index;
        new RenderGraph.PassBuilder(graph, _shadePass).Reads(_gMeshDecals).Reads(_gSheets);
        _subsurfacePass = graph.AddPass("subsurface", Subsurface).Reads(_gLight).Reads(_gDepth)
            .Writes(_gScattered).Writes(_gSubsurfaceDraws).Writes(_gSubsurfaceTiles).Index;
        _subsurfaceBackPass = graph.AddPass("subsurface back", SubsurfaceBack).Reads(_gScattered).Reads(_gSubsurfaceDraws).Reads(_gSubsurfaceTiles)
            .Draws(_gLight).Index;
        _fog.BuildApply(graph, _gLight, _gDepth, pass => pass.Reads(_gExposure).Reads(_sky.AtlasResource));
        if (MirrorsSeen is { } mirrors)
        {
            // What a mirror shows is drawn once all it reads of this frame's is there, the shadows of the characters' own among it.
            var views = graph.AddWorkBetween("mirrors", () => mirrors.Render(_graphics, World!)).Reads(_sky.AtlasResource).Reads(_gExposure).Reads(_gToonAtlas).Reads(_gSheets);
            _shadows.ReadBy(views);
            if ((_gi?.AtlasResource ?? _eyeGi?.AtlasResource) is { } lightEverywhere) views.Reads(lightEverywhere);
            _mirrorViewsPass = views.Reads(_gLight).Index;
            _mirrorLightPass = graph.AddPass("mirrors' glass", list => DrawMirrorGlass(list, false)).Reads(_gExposure).Draws(_gDepth).Draws(_gLight).Index;
        }
        _colourPyramidPass = graph.AddPass("colour pyramid", list => ColourPyramid(list, _colourPyramidFirst)).Reads(_gLight).Reads(_gDepth).Reads(_gExposure).Writes(_gColourPyramid).Index;
        _colourLevelsPass = graph.AddPass("colour pyramid levels", ColourLevels).Reads(_gColourPyramid).Index;
        // The weighted surfaces first, then the sorted ones over them.
        _accumulatePass = graph.AddPass("weighted transparency", list => DrawAfter(list, TransparentDraws3D.Mode.Accumulate))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gAccumulated).Index;
        _revealPass = graph.AddPass("weighted revealage", list => DrawAfter(list, TransparentDraws3D.Mode.Reveal))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gRevealed).Index;
        _compositePass = graph.AddPass("weighted composite", Composite).Reads(_gAccumulated).Reads(_gRevealed).Draws(_gLight).Index;
        _transparentPass = graph.AddPass("transparent", list => DrawAfter(list, TransparentDraws3D.Mode.Sorted))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gLight).Index;
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _shadePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _overdrawPass));
        if ((_gi?.AtlasResource ?? _eyeGi?.AtlasResource) is { } giAtlas)
            foreach (var pass in (ReadOnlySpan<int>)[_shadePass, _overdrawPass, _aroundPass, _outlinePass, _accumulatePass, _revealPass, _transparentPass])
                new RenderGraph.PassBuilder(graph, pass).Reads(giAtlas);
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _outlinePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _accumulatePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _revealPass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _transparentPass));
        foreach (var pass in (ReadOnlySpan<int>)[_accumulatePass, _revealPass, _transparentPass]) _fog.ReadBy(new RenderGraph.PassBuilder(graph, pass));
        _paths?.Build(graph, _gLight, _gExposure, _sky.AtlasResource);
        // The colour pyramid again once all is drawn, for the next frame's screen GI to read what this one showed.
        _giColourPass = graph.AddPass("colour pyramid for the GI", list => ColourPyramid(list, _giColourFirst)).Reads(_gLight).Reads(_gDepth).Reads(_gSurfaces).Reads(_gExposure).Writes(_gColourPyramid).Index;
        _giColourLevelsPass = graph.AddPass("colour pyramid levels for the GI", ColourLevels).Reads(_gColourPyramid).Index;
        // A probe's face: the light as it is when the sky is on it, copied out for the probes' renderer.
        _probeCopyPass = graph.AddPass("probe capture", list => Capture?.Copy(list, _graph.TextureOf(_gLight))).Reads(_gLight).Index;
        // The game's passes that follow the edges of things, and depth of field, into the light before it is gathered.
        _cameraPasses.BuildOverLight(graph, _gLight, _gDepth, _gPrepass);
        _post.BuildFocus(graph, _gLight, _gDepth);
        // Two passes, one for each way round the histories go, so the graph knows each history's state from frame to
        // frame; one of them runs.
        for (var written = 0; written < 2; written++)
            _temporalPasses[written] = graph.AddPass("temporal antialiasing", Temporal)
                .Reads(_gLight).Reads(_gDepth).Reads(_gPrepass).Reads(_gHistory[written ^ 1]).Reads(_gHistoryDepth[written ^ 1]).Reads(_gHistoryToon[written ^ 1]).Reads(_gExposure)
                .Writes(_gHistory[written]).Writes(_gHistoryDepth[written]).Writes(_gHistoryToon[written]).Index;
        // FSR gathers the light again beside temporal antialiasing, which keeps the coverage and toon share it leaves.
        _fsrMotionPass = graph.AddPass("motion for FSR", FsrMotion).Reads(_gDepth).Reads(_gPrepass).Writes(_gFsrMotion).Index;
        _fsrPass = graph.AddPass("FSR", Fsr).Reads(_gLight).Reads(_gDepth).Reads(_gFsrMotion).Writes(_gFsrLight).Index;
        _fsrCoveragePass = graph.AddPass("coverage after FSR", FsrCoverage).Reads(_gHistory[0]).Reads(_gHistory[1]).Writes(_gFsrLight).Index;
        ReadOnlySpan<GraphResource> gathered = [_gLight, _gHistory[0], _gHistory[1], _gFsrLight];
        _post.BuildBlur(graph, gathered, _gDepth, _gPrepass);
        _cameraPasses.BuildOverGathered(graph, [.. gathered, _post.BlurredResource], () => BlurredLight);
        // Whichever of them the frame's light is (FrameLight).
        ReadOnlySpan<GraphResource> frameLight = [.. gathered, _post.BlurredResource, .. _cameraPasses.GatheredResources];
        _histogramPass = graph.AddPass("exposure histogram", Histogram).ReadsAll(frameLight).Reads(_gExposure).Writes(_gHistogram).Index;
        // The glow first: the grid is filled with the light as the picture shows it, or it would be empty where only the glow is so bright.
        _post.BuildGlowAndGrading(graph, frameLight);
        _localSplatPass = graph.AddPass("local exposure grid", LocalSplat).ReadsAll(frameLight).Reads(_post.GlowResource).Writes(_gLocalCounts).Index;
        _localBlurPass = graph.AddPass("local exposure blur", LocalBlur).Binds(_gLocalCounts).Writes(_gLocalBlurred).Index;
        _adaptPass = graph.AddPass("adapt exposure", Adapt).Writes(_gHistogram).Writes(_gLocalCounts).Writes(_gExposure).Index;
        ReadOnlySpan<GraphResource> toned = [.. frameLight, _gHistoryToon[0], _gHistoryToon[1], _gLocalBlurred, _post.GlowResource, _post.LookupResource, _post.ColorLookupResource];
        _tonePass = graph.AddPass("tone", Tone).ReadsAll(toned).Reads(_gDepth).Reads(_gPrepass).Reads(_gExposure)
            .Draws(_post.TonedResource).Draws(_cameraPasses.FinishedResources[0]).Index;
        _cameraPasses.BuildOverFinished(graph, _post.TonedResource, DrawPassesOverPicture);
        _mirrorPass = graph.AddPass("mirror", Mirror).ReadsAll(toned).ReadsAll(_cameraPasses.FinishedResources).Index;
        _post.BuildSmaa(graph, () => _target, MarkShadedIn);
        // Nothing more is done to what a mirror shows: its light is left to be read by whom it is drawn for.
        _mirroredPass = graph.AddPass("mirrored", _ => { }).Reads(_gLight).Reads(_gHistory[0]).Reads(_gHistory[1]).Index;
        _overlayDepthPass = graph.AddPass("depth for overlays", OverlayDepth).Reads(_gDepth).Index;
        graph.Compile();
        _built = true;
    }
}
