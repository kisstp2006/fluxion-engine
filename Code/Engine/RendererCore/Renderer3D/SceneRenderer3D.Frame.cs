// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

// One frame from its world: what changed is written, the light and the exposure are set and the passes are run.
public sealed partial class SceneRenderer3D
{
    /// <summary>The frame into <paramref name="target"/>; false with no world or camera, when it is only cleared.</summary>
    private bool Draw(GraphicsDevice graphics, in RenderTarget target)
    {
        var started = Stopwatch.GetTimestamp();
        _frame++;
        _target = target;
        var world = World;
        Camera3D lens = default;
        Core.Spatial.Transform3D placed = default;
        Entity cameraEntity = default;
        var scene = world is not null && world.TryGetModule<Scene3D>(out var found) ? found : null;
        var capturing = Capture;
        _viewPictures = graphics.Views;
        var viewing = !ViewOf.IsNone;
        // The world's own frame: it gathers and uploads the scene, which captures, views and a second eye draw as it stands.
        var main = capturing is null && !viewing && _owner is null;
        var through = main && !_stereo ? Through : null;
        var hasCamera = capturing is not null || through is not null ? scene is not null
            : viewing ? scene is not null && scene.TryCamera(ViewOf, out cameraEntity, out lens, out placed)
            : scene is not null && scene.TryFindCamera(out cameraEntity, out lens, out placed);
        if (capturing is not null) (lens, placed) = (capturing.Lens, capturing.Placed);
        if (through is not null && scene is not null)
        {
            (lens, placed) = (through.Lens, through.Placed);
            cameraEntity = through.LooksLike;
            if (!cameraEntity.IsAlive || cameraEntity.World != world) scene.TryFindCamera(out cameraEntity, out _, out _);
        }
        _background = scene?.Background ?? new Background3D().Color;
        if (world is null || scene is null || !hasCamera)
        {
            ClearOnly(target);
            return false;
        }
        if (!ReferenceEquals(world, _lastWorld))
        {
            // What the frames before gathered is another world's.
            if (_lastWorld is not null) ForgetFrames();
            _lastWorld = world;
        }
        var debugView = _debugView = through?.DebugView ?? scene.DebugView;
        var head = placed;
        if (_stereo)
        {
            // The eye where the runtime puts it about the head, which is the camera, seeing through its own angles.
            _worldPerMetre = placed.Scale.X;
            placed = Core.Spatial.Transform3D.Compose(placed, Core.Spatial.Transform3D.At(_eye.Position) with { Rotation = _eye.Rotation });
            lens.FieldOfView = _eye.Lens.Up - _eye.Lens.Down;
            // A headset's eyes are gathered over frames whatever the camera says, so that the render scale draws them
            // smaller and upscales them.
            lens.Jitter = true;
        }
        PathTracing3D? paths = main && !_stereo && through is null && debugView == DebugView3D.None && cameraEntity.TryGet<PathTracing3D>(out var pathsAsked)
            ? pathsAsked.Value : null;
        // Paths go through all of each pixel by themselves: there is nothing for the jitter to add.
        lens.Jitter &= paths is null;
        FieldOfView3D? offAxis = _stereo ? _eye.Lens : null;
        // The world is drawn smaller and upscaled where its frames are gathered and the scale asks.
        SizeTo(target.Width, target.Height, capturing is null && lens.Jitter && TemporalAntialiasing && _renderScale < 1 && debugView == DebugView3D.None);
        if (_owner is null) Materials.MipBias = _upscaled ? MathF.Log2((float)_width / _outWidth) : 0;
        // Only gathering needs the jitter; the longer the cycle, the more of each picture pixel's places the drawn
        // world's samples fall on (FSR's eight times the square of the upscale).
        lens.Jitter &= TemporalAntialiasing;
        var jitterLength = CameraView3D.JitterCycle(_outWidth, _width);
        // A capture draws what its owner has gathered and uploaded, from a view the last frame did not see; a render
        // view what its owner has, from its own camera.
        var remade = !main;
        if (main)
        {
            _screens!.Update(world, Scene);
            if (_gi is not null) Scene.LightmapPlaces = _gi.FindLightmap(world);
            Scene.SpreadsNewMeshes = Mirroring;
            Scene.Gather(world, world.Time.Alpha);
            _meshDecals.Gather(world, scene.Transforms, world.Time.Alpha);
            _characterDecals.Gather(world, scene.Transforms, world.Time.Alpha, Scene, Pool);
            Pool.Streaming.Update(Scene, CameraView3D.From(lens, placed, _width, _height, _frame, jitterLength, offAxis), scene.LodErrorPixels, _outHeight);
            remade = Pool.Upload() | _remadeBetween;
            _remadeBetween = false;
            remade |= Scene.Upload();
            Materials.PlaceLive(graphics.Views, world);
            Materials.Upload(ClockOf(world));
        }
        else if (capturing is not null) (_hasPrevious, _pyramidHolds) = (false, false);
        RemakeShading();
        WorkInTurns.MayPause();
        // A headset's eyes leave out the depth of field, as the wearer's own eyes focus, and the motion blur, which would
        // smear the world as the head turns.
        var focus = capturing is null && !_stereo && through is null && cameraEntity.TryGet<DepthOfField3D>(out var focusGiven) ? focusGiven.Value : (DepthOfField3D?)null;
        // Nor do a camera's lens and film change them; debug views show what is drawn as it is. A camera outside the world has
        // none of the three.
        var effects = capturing is null && !_stereo && through is null && debugView == DebugView3D.None && cameraEntity.TryGet<Lens3D>(out var effectsGiven)
            ? effectsGiven.Value.Clamped : (Lens3D?)null;
        if ((_toon.Made || focus is not null || paths is not null) && !_lightStorage)
        {
            _lightStorage = true;
            _graph.Resize(_gLight, LightDesc());
        }
        _itemsNeeded = ItemsNeeded();
        remade |= Size(Scene.Count, Pool.Meshlets.Count, _itemsNeeded);
        if (remade) Reimport();
        _viewLayers = lens.CullMask & ~(_stereo ? RenderLayers3D.OthersEyes : RenderLayers3D.OwnEyes);
        _camera = CameraView3D.From(lens, placed, _width, _height, _frame, jitterLength, offAxis);
        if (main)
        {
            (scene.Seen, scene.SeenSize, scene.SeenThrough) = (_camera, new Vector2(_outWidth, _outHeight), effects ?? default);
            // The window only mirrors a headset's eyes: there a hand points, or nothing does.
            var mouse = world.Input.Mouse;
            PointScreens(world, scene, _stereo || mouse.Locked || !mouse.Inside ? new Vector2(-1, -1) : mouse.Position);
        }
        WorkInTurns.MayPause();
        WriteView(scene);
        _sky.Update(world, scene.Transforms, _camera, world.Time.Alpha, _frame, world.Time.Elapsed, _width, _height);
        _probes?.Update(world, scene.Transforms, world.Time.Alpha);
        // In stereo the reflection probes are left out: the second eye has none.
        var borrows = _stereo && _owner is { _sharesShadows: true };
        if (borrows) _lights.CopyFrom(_owner!._lights);
        else _lights.Gather(world, scene.Transforms, _camera, world.Time.Alpha, _sky, _stereo ? null : _probes, capturing?.Shadows ?? true,
            through is { Headlamp: true } && !_sky.Active ? HeadlampLux(cameraEntity, lens) : 0);
        if (capturing is null) _toon.Gather(world, scene.Transforms, world.Time.Alpha, _camera, _height);
        if (_toon.AtlasMade) _graph.Replace(_gToonAtlas, _toon.Atlas);
        // Two eyes read shadows and the fog's cells seen from behind them both, where their view is not too wide for that.
        FogView? both = _pairedEye is { } paired ? FogView.Between(lens, head, _eye, paired, DrawnShare, _frame, _fog.WorkedCells, _fog.CellPixels) : null;
        _fog.Update(world, scene.Transforms, _camera, world.Time.Alpha, _lights, _sky.Active, debugView == DebugView3D.None, capturing is not null,
            _frame, _width, _height, SecondEye?._fog.HasPartner == true ? both : null);
        GatherFlat(world, scene, lens, capturing is null && debugView == DebugView3D.None);
        WorkInTurns.MayPause();
        _shadows.MomentsWanted = ShadowMomentsWanted || _fog.CellsOn || _particles.Lighting;
        var noisy = lens.Jitter && TemporalAntialiasing && debugView == DebugView3D.None;
        // What both eyes read is lit by lamps either sees and by the sun as far as either sees.
        _sharesShadows = both is not null && ShareShadows;
        if (borrows) _shadows.Borrow(Scene, _camera, noisy, _frame);
        else if (both is { } union && (ShareShadows || _fog.SharesCells)) _shadows.Plan(_lights, Scene, union.Camera, lens.Near, noisy, _frame, SecondEye?._shadows);
        else _shadows.Plan(_lights, Scene, _camera, lens.Near, noisy, _frame);
        _decals.Gather(world, scene.Transforms, _camera, world.Time.Alpha, DecalList3D.MostFor(TilesAcross));
        _lights.ReserveDecalRows(_decals.Used || _characterDecals.Used ? _decals.Rows + _characterDecals.Rows : 0);
        _lights.Upload();
        WorkInTurns.MayPause();
        // In stereo the screen's light is left out too: the second eye would see the left eye's.
        if (_gi is not null && capturing is null && _gi.Update(world, Scene, Pool, Materials, _lights, _camera.Eye, _camera.Orthographic || _stereo, (uint)_frame))
            _gi.Reimport(_graph);
        _decals.Upload(_lights);
        _characterDecals.Upload(_lights, _lights.DecalFirstRow + _decals.Rows);
        if (capturing is null) Materials.WritePictures();
        if (_lights.Remade) _graph.Replace(_gSpheres, _lights.Spheres);
        if (_decals.Remade)
        {
            _graph.Replace(_gDecalBounds, _decals.Bounds);
            _graph.Replace(_gDecalGroups, _decals.Groups);
        }
        SizeTiles((uint)_lights.BinnedCount, (uint)_decals.VisibleCount);
        var lit = _debugView == DebugView3D.None;
        _meshDecalsOn = lit && _meshDecals.Count > 0;
        if (_meshDecalsOn)
        {
            _meshDecals.MakePipeline(Materials.Bindless, DepthFormat);
            if (_meshDecals.Fit(_width, _height)) _graph.Replace(_gMeshDecals, _meshDecals.Buffer);
        }
        // Stamps are drawn whatever the frame shows: they are made once.
        if (_characterDecals.Drawing) _characterDecals.MakePipelines(Materials.Bindless);
        if (_characterDecals.Fit()) _graph.Replace(_gSheets, _characterDecals.Sheets);
        WorkInTurns.MayPause();
        _temporalOn = lit && lens.Jitter;
        _lens.Prepare(_stereo, _eye, _width, _height);
        // FSR sees through a perspective camera alone.
        _fsrOn = _temporalOn && _upscaler && Antialiasing == Antialiasing3D.Fsr && !_camera.Orthographic && capturing is null;
        (_fsrNear, _fsrFar, _fsrFov, _frameSeconds) = (lens.Near, lens.Far, lens.FieldOfView, world.Time.Delta);
        _meteredOn = lit && capturing is null;
        // A second eye reads the exposure its owner metered.
        if (_stereo) _meteredOn &= _owner is null;
        if (!_temporalOn) _temporalFrames = 0;
        if (_temporalOn) _parity ^= 1;
        _stillFrames = _hasPrevious && _camera.PlainViewProjection == _previousPlain ? Math.Min(_stillFrames + 1, MostTemporalFrames) : 0;
        var environment = EnvironmentOf(world);
        if (capturing is null && Antialiasing == Antialiasing3D.Smaa) _post.TonedFor(ToneFormat());
        WriteLighting(world, environment, cameraEntity, lens);
        var blur = capturing is null && !_stereo && through is null && cameraEntity.TryGet<MotionBlur3D>(out var blurGiven) ? blurGiven.Value : (MotionBlur3D?)null;
        WorkInTurns.MayPause();
        TracePaths(paths, world, scene, environment);
        _lensEffects.Prepare(effects, _lights, _camera);
        // The window shows the left eye a frame late, when its light is gone: it is toned beside the eye now.
        var mirrored = _stereo && _owner is null && Mirroring;
        if (mirrored) MakeMirrorPicture(ToneFormat());
        var mirror = mirrored ? _device.InfoOf(_mirrorPicture) : default;
        _post.Prepare(new PostRenderer3D.Frame(lens, focus, blur, environment, _camera.Jitter, world.Time.Delta, _frame, lit && capturing is null,
            _upscaled && _temporalOn, capturing is null && Antialiasing == Antialiasing3D.Smaa, LinearTarget(), mirror.Width, mirror.Height));
        var binned = _lights.BinnedCount > 0 || _decals.VisibleCount > 0;
        _graph.SetEnabled(_scatterPass, main && Scene.Instances.ScatteredCount > 0);
        _graph.SetEnabled(_skinPass, main && Scene.SkinJobs.Count > 0);
        _graph.SetEnabled(_boundPass, main && Scene.BoundsJobs.Count > 0);
        _graph.SetEnabled(_meshDecalPass, _meshDecalsOn);
        _graph.SetEnabled(_stampPass, main && _characterDecals.Drawing);
        _graph.SetEnabled(_pictureLayersPass, main && Materials.DrawsLive);
        _graph.SetEnabled(_boundDecalsPass, _decals.VisibleCount > 0);
        _graph.SetEnabled(_binDepthPass, binned);
        _graph.SetEnabled(_binTilesPass, binned);
        _graph.SetEnabled(_binDecalTilesPass, _decals.VisibleCount > 0);
        _graph.SetEnabled(_shadePass, debugView != DebugView3D.Overdraw);
        _graph.SetEnabled(_overdrawPass, debugView == DebugView3D.Overdraw);
        if (debugView == DebugView3D.Overdraw) MakeOverdraw();
        else if (debugView != DebugView3D.None) MakeViewed(ref _viewed, ref _viewedOf, Shading, default);
        var scatters = debugView != DebugView3D.Overdraw && (_lit.Features & MaterialFeatures.Subsurface) != 0 && Materials.Profiles.Count > 0;
        if (scatters) WriteProfiles();
        _graph.SetEnabled(_subsurfacePass, scatters);
        _graph.SetEnabled(_subsurfaceBackPass, scatters);
        _after.Begin(_camera.ViewProjection, LightList.ViewDepthRow(_camera.View), _viewLayers);
        if (lit) Scene.OfferDrawnAfter(_after);
        _after.Finish();
        // None are drawn before the passes that draw them are made (RemakeShading).
        var weighted = _after.WeightedCount > 0 && !_lit.Accumulate.IsNone;
        _graph.SetEnabled(_colourPyramidPass, _after.Refracts);
        _graph.SetEnabled(_colourLevelsPass, _after.Refracts);
        var screenGi = capturing is null && _gi is not null && (_gi.ScreenLight || _gi.ScreenReflections);
        _graph.SetEnabled(_giColourPass, screenGi);
        _graph.SetEnabled(_giColourLevelsPass, screenGi);
        _graph.SetEnabled(_accumulatePass, weighted);
        _graph.SetEnabled(_revealPass, weighted);
        _graph.SetEnabled(_compositePass, weighted);
        _graph.SetEnabled(_transparentPass, _after.SortedCount > 0 || _particles.Drawing || _billboards.Drawing);
        _graph.SetEnabled(_particlesPass, _particles.Count > 0);
        _toon.Begin(_camera.ViewProjection, _viewLayers, Pool.Vertices.Buffer);
        if (_toon.Made && capturing is null) Scene.OfferToon(_toon);
        _toon.Finish();
        _graph.SetEnabled(_toonShadowPass, _toon.Made && _toon.Shadows);
        _graph.SetEnabled(_outlinePrepassPass, lit && _toon.OutlineCount > 0);
        _graph.SetEnabled(_outlinePass, lit && _toon.OutlineCount > 0);
        var lineArt = lit && _lightStorage && _toon.LineArt && _toon.InViewCount > 0;
        _graph.SetEnabled(_lineArtPass, lineArt);
        _graph.SetEnabled(_skyDrawPass, _sky.Active && lit);
        _graph.SetEnabled(_tonePass, capturing is null);
        _graph.SetEnabled(_mirrorPass, mirrored);
        _graph.SetEnabled(_probeCopyPass, capturing is not null);
        _graph.SetEnabled(_temporalPasses[0], _temporalOn && _parity == 0);
        _graph.SetEnabled(_temporalPasses[1], _temporalOn && _parity == 1);
        foreach (var pass in (ReadOnlySpan<int>)[_fsrMotionPass, _fsrPass, _fsrCoveragePass]) _graph.SetEnabled(pass, _fsrOn);
        _graph.SetEnabled(_histogramPass, _meteredOn);
        _graph.SetEnabled(_localSplatPass, _meteredOn);
        _graph.SetEnabled(_localBlurPass, _meteredOn);
        _graph.SetEnabled(_adaptPass, _meteredOn);
        if (_lens.On)
            _lens.Reach(LensReads(lineArt, scatters), _camera.PlainViewProjection, _hasPrevious ? _previousPlain : null, _camera.Eye, _camera.Forward,
                MathF.Max(_shadows.NearestSeen, _camera.Near));
        _graph.SetEnabled(_lensFillPass, _lens.Fills);
        _shadows.SetEnabled(_graph);
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes);
        _sky.Enable(_graph);
        _fog.Enable(_graph);
        _probes?.Enable(_graph);
        _gi?.Enable(_graph);
        _paths?.Enable(_graph);
        _sky.Upload();
        _fog.Upload();
        _particles.Upload();
        _billboards.Upload();
        // An eye's depth goes to its own image, for the headset.
        var overlaid = _stereo ? !_eye.Depth.IsNone : main && (_intoPicture ? DepthWanted : graphics.WorldDepthWanted);
        if (overlaid && !_stereo) MakeOverlayDepth();
        _graph.SetEnabled(_overlayDepthPass, overlaid);
        // A frame of two eyes is timed from the first eye's first pass to the second eye's last.
        _graph.Execute(FirstEye ? (int)MarkFrameStart : -1, _stereo && _owner is not null ? (int)MarkFrameEnd : -1);
        if (main && !_stereo && !_intoPicture) graphics.World3D = new WorldView3D(_camera.PlainViewProjection, overlaid ? _overlayDepth : default, DepthFormat, ReversedDepth: true);
        if (main) Materials.Streaming.Read(_counters, _camera.Projection, _height, Materials.MaterialCount);
        _shadows.AfterFrame();
        CpuMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _pyramidHolds = true;
        _previousPlain = _camera.PlainViewProjection;
        _previousViewRow = LightList.ViewDepthRow(_camera.View);
        _hasPrevious = true;
        if (_temporalOn) _temporalFrames = Math.Min(_temporalFrames + 1, MostTemporalFrames);
        _fsrBefore = _fsrOn;
        _meteredBefore |= _meteredOn;
        _probes?.FrameDone();
        _probes?.Capture(graphics, world);
        _views?.Render(graphics, world);
        if (!_stereo) _views?.Show(graphics);
        if (main) CountQuietFrames(world, scene.Transforms, through);
        return true;
    }

    /// <summary>The next frame is drawn as a first one: nothing of the ones before is in it.</summary>
    private void ForgetFrames()
    {
        (_hasPrevious, _pyramidHolds, _meteredBefore, _fsrBefore) = (false, false, false, false);
        (_temporalFrames, _stillFrames, _quietFrames) = (0, 0, 0);
    }

    /// <summary>The lux a white wall facing the camera needs to be as bright as the exposure of <paramref name="looksLike"/> is
    /// set to by hand, or, for one that follows the light, about as much as the usual light from everywhere, so that sides show.</summary>
    private static float HeadlampLux(Entity looksLike, in Camera3D lens)
    {
        const float IndoorLux = 3000, WallShare = 0.8f;
        if (looksLike.IsNone || !looksLike.TryGet<Exposure3D>(out var exposure)) return IndoorLux;
        return exposure.Value.Mode switch
        {
            ExposureMode3D.Fixed => MathF.PI * WallShare * Exposures.NitsAt(exposure.Value.Ev100),
            ExposureMode3D.Camera => MathF.PI * WallShare * Exposures.NitsAt(lens.Ev100),
            _ => IndoorLux,
        };
    }

    /// <summary>Readies the paths the camera asks for, once the frame's light is written: what they gather hangs on the
    /// view, the light from everywhere and the sky, once that has settled.</summary>
    private void TracePaths(in PathTracing3D? asked, GameWorld world, Scene3D scene, in Environment3D environment)
    {
        if (_paths is null) return;
        var seen = new Seen(_camera.PlainViewProjection, Ambient(environment), _sky.Settling ? _frame : 0);
        _paths.Update(asked, world, Scene, Materials, _lights, _width, _height, MemoryMarshal.AsBytes(new ReadOnlySpan<Seen>(in seen)), _graph);
        scene.PathsTraced = _paths.Gathered;
    }

    private readonly record struct Seen(Matrix4x4 View, Vector3 Ambient, long Frame);

    /// <summary>The tiles' texture as wide as the frame's binned lights and box decals need: four words of sixteen a
    /// texel. A block of rows for the lights that reach into each tile, one for those that light an opaque surface there
    /// (bin-tiles.fxs) and, once a frame has had decals, one for theirs, each tile's decal words
    /// after a texel saying which of them it has (bin-decal-tiles.fxs).</summary>
    private void SizeTiles(uint binned, uint decals)
    {
        var texels = Math.Max(ThreadGroups.For(binned, LightsPerTileTexel), 1);
        var decalTexels = 1 + ThreadGroups.For(decals, LightsPerTileTexel);
        if (texels <= _texelsPerTile && decalTexels <= _decalTexelsPerTile && (decals == 0 || _tilesHoldDecals)) return;
        if (texels > _texelsPerTile) _texelsPerTile = Math.Max(texels, _texelsPerTile * 2);
        if (decalTexels > _decalTexelsPerTile) _decalTexelsPerTile = Math.Max(decalTexels, _decalTexelsPerTile * 2);
        _tilesHoldDecals |= decals > 0;
        _graph.Resize(_gTiles, TilesDesc());
    }

    /// <summary>Texels a tile for the decals: no more than the widest the tiles may be has room for.</summary>
    private uint DecalTexelsPerTile => Math.Min(_decalTexelsPerTile, (uint)DecalList3D.WidestTiles / TilesAcross);

    private TextureDesc TilesDesc() => new()
    {
        Width = TilesAcross * Math.Max(_texelsPerTile, _tilesHoldDecals ? DecalTexelsPerTile : 1),
        Height = TilesDown * (_tilesHoldDecals ? 3u : 2u), Format = Format.Rgba32Float, Usage = Usage.Storage | Usage.Sampled,
    };

    private uint TilesAcross => ThreadGroups.For(_width, TilePixels);
    private uint TilesDown => ThreadGroups.For(_height, TilePixels);

    /// <summary>The world's time in seconds, begun again before a float of it grows coarse.</summary>
    private static float ClockOf(GameWorld world) => (float)(world.Time.Elapsed % ClockSeconds);

    /// <summary>The light from everywhere, in nits. The world's sky lights what the ambient colour would: with one there is no
    /// stand-in.</summary>
    private Vector3 Ambient(in Environment3D environment) =>
        _sky.Active ? Vector3.Zero : environment.AmbientColor.LinearRgb * environment.AmbientIntensity;

    /// <summary>The frame's light and how it is exposed and pictured, from the world's <see cref="Environment3D"/> and
    /// <see cref="Background3D"/>, the camera's <see cref="Exposure3D"/> and the renderer's output.</summary>
    private void WriteLighting(GameWorld world, in Environment3D environment, Entity cameraEntity, in Camera3D lens)
    {
        var exposure = Capture is { } capturing ? Exposure3D.At(capturing.Ev100) : !cameraEntity.IsNone && cameraEntity.TryGet<Exposure3D>(out var given) ? given.Value : new Exposure3D();
        var manual = exposure.Mode switch
        {
            ExposureMode3D.Camera => Exposure(lens.Ev100 - exposure.Compensation),
            ExposureMode3D.Fixed => Exposure(exposure.Ev100 - exposure.Compensation),
            _ => 0f,
        };
        Matrix4x4.Invert(_camera.PlainViewProjection, out var inverse);
        var viewRow = LightList.ViewDepthRow(_camera.View);
        var near = MathF.Max(lens.Near, Least.Near);
        var far = Math.Clamp(MathF.Max(_lights.Farthest, _decals.Farthest), near * 2, MathF.Max(lens.Far, near * 2));
        // The eyes leave local exposure out: the second meters none, and each eye's would differ from the other's.
        var flags = _lights.Flags | (exposure.Local && !_stereo ? LocalExposureFlag : 0) | (_sky.Active ? SkyFlag : 0) | (_meshDecalsOn ? MeshDecalsFlag : 0)
            | (_characterDecals.Used ? StampsFlag : 0) | (_temporalOn ? TemporalFlag : 0) | (_lens.On ? LensFlag : 0)
            | (_shadows.CoarseTells ? CoarseShadowsFlag : 0) | (LightsHiddenToo ? HiddenTooFlag : 0);
        _frameHasExtras = (flags & (LightList.Extras | MeshDecalsFlag | StampsFlag)) != 0 || _decals.VisibleCount > 0;
        var block = new LightingBlock
        {
            InverseViewProjection = inverse,
            ViewDepthRow = viewRow,
            PreviousViewDepthRow = _hasPrevious ? _previousViewRow : viewRow,
            EyePlace = new Vector4(_camera.Eye, _camera.Orthographic ? 1 : 0),
            EyeForward = new Vector4(_camera.Forward, near),
            Ambient = new Vector4(Ambient(environment), 0),
            TileGrid = new Vector4(TilesAcross, TilesDown, _texelsPerTile, TilePixels),
            DepthGrid = new Vector4(near, far, DepthBins, 1 / (far - near)),
            ExposureSettings = new Vector4(manual, exposure.Compensation, exposure.MinEv100, exposure.MaxEv100),
            Adaptation = new Vector4(exposure.AdaptToBright, exposure.AdaptToDark, _meteredBefore ? world.Time.UnscaledDelta : 0, (float)exposure.Metering),
            LocalExposure = new Vector4(exposure.HighlightContrast, exposure.ShadowContrast, exposure.Detail, LocalStops),
            LocalGrid = new Vector4(_localWidth, _localHeight, LocalDepth, _localWidth * _localHeight * LocalDepth * 2),
            PictureSettings = new Vector4((float)environment.Tonemap, ToneOutput(), PaperWhite, MathF.Max(Peak, PaperWhite)),
            Background = _background,
            Temporal = new Vector4(_stillFrames, StillFramesBeforeOpening, LeastCurrentShare, _temporalFrames),
            Clock = new Vector4(ClockOf(world), 0, 0, 0),
            DecalGrid = _decals.Grid(_lights, DecalTexelsPerTile),
            DirectionalCount = (uint)_lights.DirectionalCount, BinnedCount = (uint)_lights.BinnedCount, LightFlags = flags, LightingFrame = (uint)_frame,
        };
        MemoryMarshal.Write(_uniformBytes.AsSpan(LightingOffset), in block);
    }

    /// <summary>The world's <see cref="Environment3D"/>, or one as it starts.</summary>
    private static Environment3D EnvironmentOf(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<Environment3D>())
            if (chunk.Length > 0) return chunk.Column<Environment3D>(0)[0];
        return new Environment3D();
    }

    private void ClearOnly(in RenderTarget target)
    {
        _clearOnly.Clear();
        var pass = target.Pass();
        if (target.Clear is not null) pass.Colors[0].ClearColor = HoldsLight() ? new Color4(_background.X, _background.Y, _background.Z, _background.W) : Encoded(_background);
        _clearOnly.BeginPass(pass);
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    /// <summary>A linear colour as the eight-bit picture keeps it.</summary>
    private static Color4 Encoded(Vector4 linear) => Core.Graphics.Color.FromLinear(linear.X, linear.Y, linear.Z, linear.W);

    /// <summary>Work items enough for every instance's meshlets, in runs of 32 of one kind.</summary>
    private uint ItemsNeeded() => (uint)Math.Min(Scene.MeshletRuns + 1, int.MaxValue / (WorkItemBytes * RegionCount));
}
