// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

// One frame from its world: what changed is written, the light and the exposure are set and the passes are run.
public sealed partial class SceneRenderer3D
{
    /// <summary>The frame being drawn: what its steps hand on to each other.</summary>
    private struct FrameAtWork
    {
        public GraphicsDevice Graphics;
        public GameWorld World;
        public Scene3D Scene;
        /// <summary>The probe's face drawn in place of a camera's picture, if one is.</summary>
        public ProbeCapture3D? Capturing;
        /// <summary>The camera from outside the world it is seen through, if it is.</summary>
        public ViewCamera3D? Through;
        /// <summary>The viewer mirrored in the glass whose picture is drawn, if one is.</summary>
        public MirroredCamera3D? InMirror;
        /// <summary>Whether it becomes a picture for someone to look at, and not a probe's face or what a mirror's glass shows.</summary>
        public readonly bool IsPicture => Capturing is null && InMirror is null;
        /// <summary>Whether it is seen through a camera of the world, which has a lens and a film of its own.</summary>
        public readonly bool HasOwnCamera => IsPicture && Through is null;
        /// <summary>Whether it is the world's own: it gathers and uploads the scene, which captures, views and a second eye draw as it
        /// stands.</summary>
        public bool IsMain;
        /// <summary>The camera's entity, or the one an outside camera is to look like.</summary>
        public Entity Camera;
        public Camera3D Lens;
        /// <summary>Where the camera is; and in stereo the head, about which the eye stands at <see cref="Placed"/>.</summary>
        public Core.Spatial.Transform3D Placed, Head;
        /// <summary>The angles an eye sees through, which are not alike to both sides.</summary>
        public FieldOfView3D? OffAxis;
        /// <summary>After how many frames the camera's jitter begins again.</summary>
        public int JitterLength;
        /// <summary>What the camera asks of the picture, where the frame takes it.</summary>
        public PathTracing3D? Paths;
        public DepthOfField3D? Focus;
        public Lens3D? Effects;
        /// <summary>What both eyes see, where their view is not too wide for shadows and the fog's cells seen from behind them both.</summary>
        public FogView? BothEyes;
        /// <summary>Whether it is lit by the lights and shadows the first eye gathered.</summary>
        public bool BorrowsLights;
        /// <summary>Whether the eye is toned once more for the window; whether light scatters under skin; whether lines are drawn on toon
        /// surfaces; whether its colours are kept for the screen's light of the next.</summary>
        public bool Mirrored, Scatters, DrawsLineArt, KeepsColour;
    }

    /// <summary>Whether the frame shows the world as it is lit, not a debug view of it.</summary>
    private bool ShowsLight => _debugView == DebugView3D.None;

    /// <summary>The frame into <paramref name="target"/>; false with no world or camera, when it is only cleared.</summary>
    private bool Draw(GraphicsDevice graphics, in RenderTarget target)
    {
        var started = Stopwatch.GetTimestamp();
        _frame++;
        _target = target;
        if (!TryFindCamera(graphics, out var frame))
        {
            ClearOnly(target);
            return false;
        }
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D sizes")) ChooseSizes(ref frame);
        bool remade;
        using (FrameParts.Of("3D things")) remade = GatherScene(frame);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D shaders")) RemakeShading();
        using (FrameParts.Of("3D materials"))
            if (frame.IsMain) Materials.Send();
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D camera")) PlaceCamera(ref frame, remade);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D lights")) GatherLights(ref frame);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D shadows")) PlanShadows(frame);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D decals")) GatherDecals(frame);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D light from everywhere")) UploadLights(frame);
        WorkInTurns.MayPause();
        using (FrameParts.Of("3D passes chosen"))
        {
            PreparePicture(ref frame);
            WorkInTurns.MayPause();
            EnableScenePasses(ref frame);
            EnableTransparentPasses(ref frame);
            EnableToonPasses(ref frame);
            EnablePicturePasses(frame);
        }
        WorkInTurns.MayPause();
        Submit(frame);
        WorkInTurns.MayPause();
        CpuMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        FinishFrame(frame);
        return true;
    }

    /// <summary>The world to draw and the camera it is seen through; false where one of them is missing.</summary>
    private bool TryFindCamera(GraphicsDevice graphics, out FrameAtWork frame)
    {
        frame = default;
        var world = World;
        var scene = world is not null && world.TryGetModule<Scene3D>(out var found) ? found : null;
        var capturing = Capture;
        _viewPictures = graphics.Views;
        var viewing = !ViewOf.IsNone;
        var inMirror = _mirrored;
        var main = capturing is null && !viewing && _owner is null;
        var through = main && !_stereo ? CameraOfTool(scene) ?? Through : null;
        var hasCamera = capturing is not null || through is not null || inMirror is not null ? scene is not null
            : viewing ? scene is not null && scene.TryCamera(ViewOf, out frame.Camera, out frame.Lens, out frame.Placed)
            : scene is not null && scene.TryFindCamera(out frame.Camera, out frame.Lens, out frame.Placed);
        if (capturing is not null) (frame.Lens, frame.Placed) = (capturing.Lens, capturing.Placed);
        if (inMirror is { } seen) (frame.Lens, frame.Placed, frame.Camera) = (seen.Lens, seen.Placed, seen.Viewer);
        if (through is not null && scene is not null)
        {
            (frame.Lens, frame.Placed) = (through.Lens, through.Placed);
            frame.Camera = through.LooksLike;
            if (!frame.Camera.IsAlive || frame.Camera.World != world) scene.TryFindCamera(out frame.Camera, out _, out _);
        }
        // Without a camera nothing of it is seen but what is behind: in a flat scene that is the 2D world's, which is drawn over it.
        _background = through?.Backdrop?.Linear ?? scene?.Background ?? (hasCamera ? null : FlatBackground(world)) ?? new Background3D().Color;
        if (world is null || scene is null || !hasCamera) return false;
        (frame.Graphics, frame.World, frame.Scene) = (graphics, world, scene);
        (frame.Capturing, frame.Through, frame.InMirror, frame.IsMain) = (capturing, through, inMirror, main);
        var (isSame, isCut) = (ReferenceEquals(world, _lastWorld), IsCut(frame));
        // What the frames before gathered is another world's, or another shot's.
        if (_lastWorld is not null && (!isSame || isCut)) ForgetFrames();
        if (isSame) return true;
        _mirrorViews?.RemoveAll();
        _lastWorld = world;
        return true;
    }

    /// <summary>Whether what this renderer sees follows the world's cameras, and one of them was cut to since it last drew.</summary>
    private bool IsCut(in FrameAtWork frame)
    {
        if (frame.Capturing is not null || frame.Through is not null || !ViewOf.IsNone) return false;
        var before = _shot;
        _shot = frame.World.TryGetModule<CameraCuts>(out var cuts) ? cuts.Shot : 0;
        return _shot != before;
    }

    private int _shot;
    private ViewCamera3D? _cameraOfTool;

    /// <summary>Where a tool looks at the running world from (<see cref="Core.Spatial.Viewpoint3D.Tool"/>), with the lens of the world's camera; null for nowhere.</summary>
    private ViewCamera3D? CameraOfTool(Scene3D? scene)
    {
        if (scene is null || !scene.World.TryGetModule<Core.Spatial.Viewpoint3D>(out var seen) || seen.Tool is not { } tool) return null;
        var lens = scene.TryFindCamera(out _, out var own, out _) ? own : Camera3D.Perspective();
        (lens.Projection, lens.FieldOfView) = (Projection3D.Perspective, tool.FieldOfView ?? lens.FieldOfView);
        // Its frames are gathered, as those of any tool's camera are.
        lens.Jitter = true;
        _cameraOfTool ??= new ViewCamera3D { Headlamp = false };
        (_cameraOfTool.Lens, _cameraOfTool.Placed, _cameraOfTool.DebugView) = (lens, tool.Placed, scene.DebugView);
        return _cameraOfTool;
    }

    /// <summary>What the frame shows, where an eye stands, and the size the world is drawn at.</summary>
    private void ChooseSizes(ref FrameAtWork frame)
    {
        ref var lens = ref frame.Lens;
        _debugView = frame.Through?.DebugView ?? frame.Scene.DebugView;
        frame.Head = frame.Placed;
        if (_stereo)
        {
            // The eye where the runtime puts it about the head, which is the camera, seeing through its own angles.
            _worldPerMetre = frame.Placed.Scale.X;
            frame.Placed = Core.Spatial.Transform3D.Compose(frame.Placed, Core.Spatial.Transform3D.At(_eye.Position) with { Rotation = _eye.Rotation });
            lens.FieldOfView = _eye.Lens.Up - _eye.Lens.Down;
            // A headset's eyes are gathered over frames whatever the camera says, so that the render scale draws them
            // smaller and upscales them.
            lens.Jitter = true;
        }
        frame.Paths = frame.IsMain && !_stereo && frame.Through is null && ShowsLight && frame.Camera.TryGet<PathTracing3D>(out var paths) ? paths.Value : null;
        // Paths go through all of each pixel by themselves: there is nothing for the jitter to add.
        lens.Jitter &= frame.Paths is null;
        frame.OffAxis = _stereo ? _eye.Lens : frame.InMirror?.Angles;
        // Frames are gathered once there is what to gather them in. The world is drawn smaller and upscaled where they are and the scale asks.
        var gathers = lens.Jitter && TemporalAntialiasing && ShowsLight;
        lens.Jitter &= HoldHistory(gathers, MakesNow) || !gathers;
        SizeTo(_target.Width, _target.Height, frame.Capturing is null && gathers && lens.Jitter && RenderScale < 1);
        if (_owner is null) Materials.MipBias = _upscaled ? MathF.Log2((float)_width / _outWidth) : 0;
        // Only gathering needs the jitter; the longer the cycle, the more of each picture pixel's places the drawn
        // world's samples fall on (FSR's eight times the square of the upscale).
        lens.Jitter &= TemporalAntialiasing;
        frame.JitterLength = CameraView3D.JitterCycle(_outWidth, _width);
    }

    /// <summary>The world's instances, meshes and materials gathered, and what changed of them written; whether a buffer the passes read
    /// was made again. A capture draws what its owner has gathered and uploaded, from a view the last frame did not see; a render view
    /// what its owner has, from its own camera.</summary>
    private bool GatherScene(in FrameAtWork frame)
    {
        if (!frame.IsMain)
        {
            if (frame.Capturing is not null) (_hasPrevious, _pyramidHolds) = (false, false);
            return true;
        }
        var (world, scene, alpha) = (frame.World, frame.Scene, frame.World.Time.Alpha);
        _screens!.Update(world, Scene);
        WorkInTurns.MayPause();
        if (_gi is not null) Scene.LightmapPlaces = _gi.FindLightmap(world);
        Scene.SpreadsNewMeshes = Mirroring;
        (Scene.Eye, Scene.MovementDistance, Scene.DrawDistance) = (_camera.Eye, MovementDistance, DrawDistance);
        Scene.Gather(world, alpha, ClockOf(world));
        WorkInTurns.MayPause();
        _meshDecals.Gather(world, scene.Transforms, alpha);
        _characterDecals.Gather(world, scene.Transforms, alpha, Scene, Pool);
        Pool.Streaming.Update(Scene, ViewFrom(frame), LodErrorPixels(scene), _outHeight);
        WorkInTurns.MayPause();
        var remade = Pool.Upload() | _remadeBetween;
        _remadeBetween = false;
        WorkInTurns.MayPause();
        remade |= Scene.Upload();
        WorkInTurns.MayPause();
        Materials.PlaceLive(frame.Graphics.Views, world);
        Materials.Update(ClockOf(world));
        return remade;
    }

    /// <summary>The camera at the size drawn, with this frame's jitter.</summary>
    private CameraView3D ViewFrom(in FrameAtWork frame) => CameraView3D.From(frame.Lens, frame.Placed, _width, _height, _frame, frame.JitterLength, frame.OffAxis,
        frame.InMirror is null ? CameraView3D.LeastFar : CameraView3D.LeastFarMirrored, frame.Paths is null ? PixelShift : default);

    /// <summary>What the camera asks of the picture, the buffers large enough for the scene, and the view everything after is drawn
    /// from.</summary>
    private void PlaceCamera(ref FrameAtWork frame, bool remade)
    {
        // A headset's eyes leave out the depth of field, as the wearer's own eyes focus, and the motion blur, which would
        // smear the world as the head turns.
        var ownCamera = frame.HasOwnCamera && !_stereo;
        frame.Focus = ownCamera && frame.Camera.TryGet<DepthOfField3D>(out var focus) ? Focused(focus.Value, frame) : null;
        // Nor do a camera's lens and film change them; debug views show what is drawn as it is. A camera outside the world has
        // none of the three.
        frame.Effects = ownCamera && ShowsLight && frame.Camera.TryGet<Lens3D>(out var effects) ? effects.Value.Clamped : null;
        if ((_toon.Made || frame.Focus is not null || frame.Paths is not null) && !MakeLightWritable(MakesNow || frame.Paths is not null)) frame.Focus = null;
        _itemsNeeded = ItemsNeeded();
        remade |= Size(Scene.Count, Pool.Meshlets.Count, _itemsNeeded);
        if (remade) Reimport();
        _viewLayers = frame.Lens.CullMask & ~(_stereo ? RenderLayers3D.OthersEyes : RenderLayers3D.OwnEyes);
        _camera = ViewFrom(frame);
        // The mirrors it looks into, a headset's second eye beside the first; a debug view shows none.
        if (MirrorsSeen is { } mirrors) mirrors.Find(frame.Graphics, frame.World, frame.Scene.Transforms, _camera, frame.Lens, frame.Camera, _owner is not null, shown: ShowsLight);
        if (!frame.IsMain) return;
        var (world, scene) = (frame.World, frame.Scene);
        (scene.Seen, scene.SeenSize, scene.SeenThrough, scene.SeenLayers) = (_camera, new Vector2(_outWidth, _outHeight), frame.Effects ?? default, _viewLayers);
        // The window only mirrors a headset's eyes: there a hand points, or nothing does.
        var mouse = world.Input.Mouse;
        PointScreens(world, scene, _stereo || mouse.Locked || !mouse.Inside ? new Vector2(-1, -1) : mouse.Position);
    }

    /// <summary>A lens that is sharp where its target is, or as far as it says where that has no place.</summary>
    private static DepthOfField3D Focused(DepthOfField3D focus, in FrameAtWork frame)
    {
        const float Nearest = 0.01f;
        if (focus.Target.IsNone) return focus;
        ref var place = ref frame.World.Entities.Find<Transform3D>(focus.Target);
        if (Unsafe.IsNullRef(ref place) || !frame.Scene.Transforms.TryResolve(focus.Target, place, frame.World.Time.Alpha, out var target)) return focus;
        focus.FocusDistance = MathF.Max(Vector3.Dot(target.Apply(focus.TargetPoint) - frame.Placed.Position, frame.Placed.Forward), Nearest);
        return focus;
    }

    /// <summary>The sky, the probes, the lights, the toon characters, the fog and what is flat in the world, as the camera sees them.</summary>
    private void GatherLights(ref FrameAtWork frame)
    {
        var (world, transforms, alpha) = (frame.World, frame.Scene.Transforms, frame.World.Time.Alpha);
        ref readonly var lens = ref frame.Lens;
        WriteView(frame.Scene);
        _sky.Update(world, transforms, _camera, alpha, _frame, world.Time.Elapsed, _width, _height, isForLight: frame.Capturing is not null);
        WorkInTurns.MayPause();
        _probes?.Update(world, transforms, _camera.Eye, alpha);
        WorkInTurns.MayPause();
        // A second eye shows its owner's probes, whose light is in the atlas both read. Their faces are drawn between the two eyes, but only
        // the owner's next frame puts them there.
        // What a mirror shows is lit as what is before it is.
        var probes = _stereo || frame.InMirror is not null ? _probes ?? _owner?._probes : _probes;
        frame.BorrowsLights = _stereo && _owner is { _sharesShadows: true };
        if (frame.BorrowsLights) _lights.CopyFrom(_owner!._lights);
        else _lights.Gather(world, transforms, _camera, alpha, _sky, probes, frame.Capturing?.Shadows ?? true,
            frame.Through is { Headlamp: true } && !_sky.Active ? HeadlampLux(frame.Camera, lens) : 0);
        WorkInTurns.MayPause();
        _bodies.Gather(frame.Capturing is null && world.TryGetModule<Bodies3D>(out var bodies) ? bodies : null, _camera);
        if (frame.Capturing is null) _toon.Gather(world, transforms, alpha, _camera, _height);
        if (_toon.AtlasMade) _graph.Replace(_gToonAtlas, _toon.Atlas);
        frame.BothEyes = _pairedEye is { } paired ? FogView.Between(lens, frame.Head, _eye, paired, DrawnShare, _frame, _fog.WorkedCells, _fog.CellPixels) : null;
        _fog.Update(world, transforms, _camera, alpha, _lights, _sky.Active, ShowsLight, frame.Capturing is not null,
            _frame, _width, _height, SecondEye?._fog.HasPartner == true ? frame.BothEyes : null);
        GatherFlat(world, frame.Scene, lens, frame.Capturing is null && ShowsLight);
    }

    /// <summary>Which lights' shadows are drawn, and where: what both eyes read is lit by lamps either sees and by the sun as far as
    /// either sees.</summary>
    private void PlanShadows(in FrameAtWork frame)
    {
        ref readonly var lens = ref frame.Lens;
        _shadows.MomentReaders = ShadowMomentsWanted || _particles.Lighting ? MomentReaders.Everything : _fog.ReadsShadows;
        _shadows.Lit = _lit;
        var noisy = lens.Jitter && TemporalAntialiasing && ShowsLight;
        _sharesShadows = frame.BothEyes is not null && ShareShadows;
        if (frame.BorrowsLights) _shadows.Borrow(Scene, _camera, noisy, _frame);
        else if (frame.BothEyes is { } union && (ShareShadows || _fog.SharesCells)) _shadows.Plan(_lights, Scene, union.Camera, lens.Near, noisy, _frame, SecondEye?._shadows);
        else _shadows.Plan(_lights, Scene, _camera, lens.Near, noisy, _frame);
    }

    /// <summary>The box decals in view, whose rows in the lights' texture follow the lights'; with them all lights are known, and written.</summary>
    private void GatherDecals(in FrameAtWork frame)
    {
        _decals.Gather(frame.World, frame.Scene.Transforms, _camera, frame.World.Time.Alpha, DecalList3D.MostFor(TilesAcross));
        _lights.ReserveDecalRows(_decals.Used || _characterDecals.Used ? _decals.Rows + _characterDecals.Rows : 0);
        _lights.Upload();
    }

    /// <summary>The light from everywhere brought up to date, the decals written, and what the passes read of both made large enough.</summary>
    private void UploadLights(in FrameAtWork frame)
    {
        if (_gi is not null && frame.Capturing is null
            && _gi.Update(frame.World, Scene, Pool, Materials, _lights, _camera.Eye, noScreen: _camera.Orthographic, _stereo, Repeatable, (uint)_frame))
            _gi.Reimport(_graph);
        _eyeGi?.Update(_graph, _lights, _camera.Eye);
        WorkInTurns.MayPause();
        _decals.Upload(_lights);
        _characterDecals.Upload(_lights, _lights.DecalFirstRow + _decals.Rows);
        if (frame.Capturing is null) Materials.WritePictures();
        if (_lights.Remade) _graph.Replace(_gSpheres, _lights.Spheres);
        if (_decals.Remade)
        {
            _graph.Replace(_gDecalBounds, _decals.Bounds);
            _graph.Replace(_gDecalGroups, _decals.Groups);
        }
        SizeTiles((uint)_lights.BinnedCount, (uint)_decals.VisibleCount, _bodies.Count > 0);
        _meshDecalsOn = ShowsLight && _meshDecals.Count > 0;
        if (_meshDecalsOn)
        {
            _meshDecals.MakePipeline(Materials.Bindless, DepthFormat);
            if (_meshDecals.Fit(_width, _height)) _graph.Replace(_gMeshDecals, _meshDecals.Buffer);
        }
        // Stamps are drawn whatever the frame shows: they are made once.
        if (_characterDecals.Drawing) _characterDecals.MakePipelines(Materials.Bindless);
        if (_characterDecals.Fit()) _graph.Replace(_gSheets, _characterDecals.Sheets);
    }

    /// <summary>How the lit frame becomes the picture: its frames gathered, its exposure, and what the camera's lens and the passes
    /// after the light do to it.</summary>
    private void PreparePicture(ref FrameAtWork frame)
    {
        var world = frame.World;
        ref readonly var lens = ref frame.Lens;
        var isPicture = frame.IsPicture;
        _temporalOn = ShowsLight && lens.Jitter;
        _lens.Prepare(_stereo, _eye, _width, _height);
        // FSR sees through a perspective camera alone.
        _fsrOn = Hold(_fsrTextures, _temporalOn && _upscaler && Antialiasing == Antialiasing3D.Fsr && !_camera.Orthographic && isPicture, MakesNow);
        (_fsrNear, _fsrFar, _fsrFov, _frameSeconds) = (lens.Near, lens.Far, lens.FieldOfView, world.Time.Delta);
        _meteredOn = ShowsLight && isPicture;
        // A second eye reads the exposure its owner metered.
        if (_stereo) _meteredOn &= _owner is null;
        if (!_temporalOn) _temporalFrames = 0;
        if (_temporalOn) _parity ^= 1;
        _stillFrames = _hasPrevious && _camera.PlainViewProjection == _previousPlain ? Math.Min(_stillFrames + 1, MostTemporalFrames) : 0;
        CountUnchangedFrames();
        var environment = EnvironmentOf(world);
        var smooths = isPicture && Antialiasing == Antialiasing3D.Smaa;
        if (smooths) _post.TonedFor(OutputFormat());
        PreparePasses(frame);
        WriteLighting(world, environment, frame.Camera, lens);
        var blur = frame.HasOwnCamera && !_stereo && frame.Camera.TryGet<MotionBlur3D>(out var blurGiven) ? blurGiven.Value : (MotionBlur3D?)null;
        WorkInTurns.MayPause();
        TracePaths(frame.Paths, world, frame.Scene, environment);
        _lensEffects.Prepare(frame.Effects, _lights, _camera);
        // The window shows the left eye a frame late, when its light is gone: it is toned beside the eye now.
        frame.Mirrored = FirstEye && Mirroring;
        if (frame.Mirrored) MakeMirrorPicture(OutputFormat());
        var mirror = frame.Mirrored ? _device.InfoOf(_mirrorPicture) : default;
        _post.Prepare(new PostRenderer3D.Frame(lens, frame.Focus, blur, environment, _camera.Jitter, world.Time.Delta, _frame, ShowsLight && isPicture, MakesNow,
            _upscaled && _temporalOn, smooths, LinearTarget(), mirror.Width, mirror.Height));
    }

    /// <summary>The passes that bring the scene up to date, bin its lights and shade its opaque surfaces.</summary>
    private void EnableScenePasses(ref FrameAtWork frame)
    {
        // A probe's face is drawn once, whole.
        var (main, now) = (frame.IsMain, MakesNow || frame.Capturing is not null);
        _graph.SetEnabled(_scatterPass, main && Scene.Instances.ScatteredCount > 0);
        _graph.SetEnabled(_skinPass, main && Scene.SkinJobs.Count > 0);
        _graph.SetEnabled(_movePass, main && Scene.Corners.HasJobs);
        _graph.SetEnabled(_boundPass, main && Scene.BoundsJobs.Count > 0);
        _graph.SetEnabled(_meshDecalPass, _meshDecalsOn);
        if (MirrorsSeen is { } mirrors)
            foreach (var pass in (ReadOnlySpan<int>)[_mirrorDepthPass, _mirrorViewsPass, _mirrorLightPass]) _graph.SetEnabled(pass, mirrors.Any);
        _graph.SetEnabled(_stampPass, main && _characterDecals.Drawing);
        _graph.SetEnabled(_pictureLayersPass, main && Materials.DrawsLive);
        var (binsDecals, binsAny) = (_decals.VisibleCount > 0, _lights.BinnedCount > 0 || _decals.VisibleCount > 0);
        _graph.SetEnabled(_boundDecalsPass, binsDecals);
        _graph.SetEnabled(_binDepthPass, binsAny);
        _graph.SetEnabled(_binTilesPass, binsAny);
        _graph.SetEnabled(_binDecalTilesPass, binsDecals);
        _graph.SetEnabled(_bodiesPass, _bodies.Count > 0);
        var showsOverdraw = _debugView == DebugView3D.Overdraw;
        _graph.SetEnabled(_shadePass, !showsOverdraw);
        _graph.SetEnabled(_overdrawPass, showsOverdraw);
        _graph.SetEnabled(_aroundPass, _debugView == DebugView3D.None);
        if (showsOverdraw) MakeOverdraw();
        else if (!ShowsLight) MakeViewed(ref _viewed, ref _viewedOf, Shading, default);
        _customOn = Hold(_customTextures, Materials.SolidDrawn.Count > 0, now);
        _graph.SetEnabled(_customPass, _customOn);
        // Asked for by the materials there are, so that the textures are made while their shaders are.
        var scatters = Hold(_scatteredTextures, (Materials.Features & MaterialFeatures.Subsurface) != 0 && Materials.Profiles.Count > 0, now);
        frame.Scatters = scatters && !showsOverdraw && (_lit.Features & MaterialFeatures.Subsurface) != 0;
        if (frame.Scatters) WriteProfiles();
        _graph.SetEnabled(_subsurfacePass, frame.Scatters);
        _graph.SetEnabled(_subsurfaceBackPass, frame.Scatters);
    }

    /// <summary>The passes of what is drawn after the opaque surfaces, and the levels of the light it and the screen's light read.</summary>
    private void EnableTransparentPasses(ref FrameAtWork frame)
    {
        _after.Begin(_camera, _viewLayers);
        if (ShowsLight) Scene.OfferDrawnAfter(_after);
        _after.Finish();
        // None are drawn before the passes that draw them are made (RemakeShading).
        var now = MakesNow || frame.Capturing is not null;
        var weighted = Hold(_weightedTextures, (Materials.Features & MaterialFeatures.WeightedBlend) != 0, now) && _after.WeightedCount > 0 && !_lit.Accumulate.IsNone;
        // Kept as soon as the screen's light is asked for, which begins with what the frame before showed. What refracts is never without.
        frame.KeepsColour = frame.Capturing is null && (_gi?.ScreenWanted ?? _eyeGi?.ScreenWanted ?? false);
        frame.KeepsColour &= Hold(_colourTextures, frame.KeepsColour || _after.Refracts || (Materials.Features & MaterialFeatures.Transmission) != 0, now || _after.Refracts);
        _graph.SetEnabled(_colourPyramidPass, _after.Refracts);
        _graph.SetEnabled(_colourLevelsPass, _after.Refracts);
        _graph.SetEnabled(_giColourPass, frame.KeepsColour);
        _graph.SetEnabled(_giColourLevelsPass, frame.KeepsColour);
        _graph.SetEnabled(_accumulatePass, weighted);
        _graph.SetEnabled(_revealPass, weighted);
        _graph.SetEnabled(_compositePass, weighted);
        _graph.SetEnabled(_transparentPass, _after.SortedCount > 0 || _particles.Drawing || _billboards.Drawing);
        _graph.SetEnabled(_particlesPass, _particles.Count > 0);
    }

    /// <summary>The passes of the toon surfaces' own shadows, outlines and lines.</summary>
    private void EnableToonPasses(ref FrameAtWork frame)
    {
        _toon.Begin(_camera, _viewLayers, Pool.Vertices.Buffer);
        if (_toon.Made && frame.Capturing is null) Scene.OfferToon(_toon);
        _toon.Finish();
        _graph.SetEnabled(_toonShadowPass, _toon.Made && _toon.Shadows);
        _graph.SetEnabled(_outlinePrepassPass, ShowsLight && _toon.OutlineCount > 0);
        _graph.SetEnabled(_outlinePass, ShowsLight && _toon.OutlineCount > 0);
        frame.DrawsLineArt = ShowsLight && _lightStorage && _toon.LineArt && _toon.InViewCount > 0;
        _graph.SetEnabled(_lineArtPass, frame.DrawsLineArt);
    }

    /// <summary>The passes that make the picture of the light: the sky behind it, its frames gathered, metered and toned, and what the
    /// headset's lens hides filled.</summary>
    private void EnablePicturePasses(in FrameAtWork frame)
    {
        _graph.SetEnabled(_skyDrawPass, _sky.Active && ShowsLight && frame.Through is not { Backdrop: not null });
        _graph.SetEnabled(_tonePass, frame.IsPicture);
        _graph.SetEnabled(_mirroredPass, frame.InMirror is not null);
        _graph.SetEnabled(_mirrorPass, frame.Mirrored);
        _graph.SetEnabled(_probeCopyPass, frame.Capturing is not null);
        _graph.SetEnabled(_temporalPasses[0], _temporalOn && _parity == 0);
        _graph.SetEnabled(_temporalPasses[1], _temporalOn && _parity == 1);
        foreach (var pass in (ReadOnlySpan<int>)[_fsrMotionPass, _fsrPass, _fsrCoveragePass]) _graph.SetEnabled(pass, _fsrOn);
        // Set by hand, the exposure asks no meter; without local exposure nothing reads its grid.
        _graph.SetEnabled(_histogramPass, _meteredOn && !_exposedByHand);
        _graph.SetEnabled(_localSplatPass, _meteredOn && _exposesLocally);
        _graph.SetEnabled(_localBlurPass, _meteredOn && _exposesLocally);
        _graph.SetEnabled(_adaptPass, _meteredOn);
        if (_lens.On)
            _lens.Reach(LensReads(frame.DrawsLineArt, frame.Scatters), _camera.PlainViewProjection, _hasPrevious ? _previousPlain : null, _camera.Eye, _camera.Forward,
                MathF.Max(_shadows.NearestSeen, _camera.Near));
        _graph.SetEnabled(_lensFillPass, _lens.Fills);
        _shadows.SetEnabled(_graph);
    }

    /// <summary>What the frame is drawn with written to the GPU, and its passes handed over.</summary>
    private void Submit(in FrameAtWork frame)
    {
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes);
        _sky.Enable(_graph);
        _fog.Enable(_graph);
        _probes?.Enable(_graph);
        _gi?.Enable(_graph);
        _eyeGi?.Enable(_graph);
        _paths?.Enable(_graph);
        WorkInTurns.MayPause();
        _sky.Upload();
        _fog.Upload();
        _particles.Upload();
        _billboards.Upload();
        WorkInTurns.MayPause();
        // An eye's depth goes to its own image, for the headset.
        var overlaid = _stereo ? !_eye.Depth.IsNone : frame.IsMain && (_intoPicture ? DepthWanted : frame.Graphics.WorldDepthWanted);
        if (overlaid && !_stereo && !HasDepthElsewhere) MakeOverlayDepth();
        _graph.SetEnabled(_overlayDepthPass, overlaid);
        // A frame of two eyes is timed from the first eye's first pass to the second eye's last.
        _graph.Execute(FirstEye ? (int)MarkFrameStart : -1, _stereo && _owner is not null ? (int)MarkFrameEnd : -1);
        if (frame.IsMain && !_stereo && !_intoPicture)
            frame.Graphics.World3D = new WorldView3D(_camera.PlainViewProjection, overlaid ? _overlayDepth : default, DepthFormat, ReversedDepth: true);
        if (frame.IsMain) Materials.Streaming.Read(_counters, _camera.Projection, _height, Materials.MaterialCount);
        _shadows.AfterFrame();
        ReadLists();
    }

    /// <summary>What the next frame needs of this one kept, and the probes and render views of the same world drawn.</summary>
    private void FinishFrame(in FrameAtWork frame)
    {
        _pyramidHolds = true;
        _previousPlain = _camera.PlainViewProjection;
        _previousViewRow = LightList.ViewDepthRow(_camera.View);
        _hasPrevious = true;
        if (_temporalOn) _temporalFrames = Math.Min(_temporalFrames + 1, MostTemporalFrames);
        _fsrBefore = _fsrOn;
        _meteredBefore |= _meteredOn;
        if ((_gi?.Screen ?? _eyeGi?.Screen) is { } screenGi) screenGi.ColourHeld = frame.KeepsColour;
        WorkInTurns.MayPause();
        _probes?.FrameDone();
        _probes?.Capture(frame.Graphics, frame.World);
        _views?.Render(frame.Graphics, frame.World);
        if (!_stereo) _views?.Show(frame.Graphics);
        if (frame.IsMain) CountQuietFrames(frame.World, frame.Scene.Transforms, frame.Through);
        if (frame.IsMain && !_stereo && FrameParts.AreKept) KeepCardTimes();
    }

    /// <summary>The next frame is drawn as a first one: nothing of the ones before is in it.</summary>
    private void ForgetFrames()
    {
        (_hasPrevious, _pyramidHolds, _meteredBefore, _fsrBefore) = (false, false, false, false);
        (_temporalFrames, _stillFrames, _unchangedFrames, _quietFrames) = (0, 0, 0, 0);
        if ((_gi?.Screen ?? _eyeGi?.Screen) is { } screenGi) screenGi.ColourHeld = false;
        _sky.ForgetFrames();
        _fog.ForgetFrames();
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
    /// after a texel saying which of them it has (bin-decal-tiles.fxs); the depth bins (bin-depth.fxs) are in the rows after those, and what
    /// figures keep from the surfaces (body-shade.fxs) in the last, once a frame has had some.</summary>
    private void SizeTiles(uint binned, uint decals, bool bodies)
    {
        var texels = Math.Max(ThreadGroups.For(binned, LightsPerTileTexel), 1);
        var decalTexels = 1 + ThreadGroups.For(decals, LightsPerTileTexel);
        if (texels <= _texelsPerTile && decalTexels <= _decalTexelsPerTile && (decals == 0 || _tilesHoldDecals) && (!bodies || _tilesHoldBodies)) return;
        if (texels > _texelsPerTile) _texelsPerTile = Math.Max(texels, _texelsPerTile * 2);
        if (decalTexels > _decalTexelsPerTile) _decalTexelsPerTile = Math.Max(decalTexels, _decalTexelsPerTile * 2);
        _tilesHoldDecals |= decals > 0;
        _tilesHoldBodies |= bodies;
        _graph.Resize(_gTiles, TilesDesc());
    }

    /// <summary>Texels a tile for the decals: no more than the widest the tiles may be has room for.</summary>
    private uint DecalTexelsPerTile => Math.Min(_decalTexelsPerTile, (uint)DecalList3D.WidestTiles / TilesAcross);

    private TextureDesc TilesDesc() => new()
    {
        Width = TilesWidth, Height = FirstBodyRow + (_tilesHoldBodies ? ThreadGroups.For(_height, BodyShade3D.PixelsPerTexel) : 0), Format = Format.Rgba32Float,
        Usage = Usage.Storage | Usage.Sampled,
    };

    private uint TilesWidth => Math.Max(TilesAcross * Math.Max(_texelsPerTile, _tilesHoldDecals ? DecalTexelsPerTile : 1),
        _tilesHoldBodies ? ThreadGroups.For(_width, BodyShade3D.PixelsPerTexel) : 1);
    private uint FirstBinRow => TilesDown * (_tilesHoldDecals ? 3u : 2u);
    private uint FirstBodyRow => FirstBinRow + ThreadGroups.For(DepthBins, TilesWidth);

    private uint TilesAcross => ThreadGroups.For(_width, TilePixels);
    private uint TilesDown => ThreadGroups.For(_height, TilePixels);

    /// <summary>The world's time in seconds, begun again before a float of it grows coarse.</summary>
    private static float ClockOf(GameWorld world) => (float)(world.Time.Elapsed % ClockSeconds);

    /// <summary>The light from everywhere, in nits. The world's sky lights what the ambient colour would: with one there is no
    /// stand-in.</summary>
    private Vector3 Ambient(in Environment3D environment) =>
        _sky.Active ? Vector3.Zero : environment.AmbientColor.LinearRgb * environment.AmbientIntensity;

    /// <summary>The most of the picture the meter leaves out.</summary>
    private const float MostIgnored = 0.99f;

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
        // The meter reads something in any case.
        var darkest = Math.Clamp(exposure.DarkestIgnored, 0, MostIgnored);
        var brightest = Math.Clamp(exposure.BrightestIgnored, 0, MostIgnored - darkest);
        Matrix4x4.Invert(_camera.PlainViewProjection, out var inverse);
        var viewRow = LightList.ViewDepthRow(_camera.View);
        var near = MathF.Max(lens.Near, Least.Near);
        var far = Math.Clamp(MathF.Max(_lights.Farthest, _decals.Farthest), near * 2, MathF.Max(lens.Far, near * 2));
        // The eyes leave local exposure out: the second meters none, and each eye's would differ from the other's.
        (_exposedByHand, _exposesLocally) = (manual > 0, exposure.Local && !_stereo);
        var flags = _lights.Flags | (_exposesLocally ? LocalExposureFlag : 0) | (_sky.Active ? SkyFlag : 0) | (_meshDecalsOn ? MeshDecalsFlag : 0)
            | (_characterDecals.Used ? StampsFlag : 0) | (_temporalOn ? TemporalFlag : 0) | (_lens.On ? LensFlag : 0)
            | (_shadows.CoarseTells ? CoarseShadowsFlag : 0) | (LightsHiddenToo ? HiddenTooFlag : 0) | (LightTiles ? 0 : EveryLightFlag)
            | (_bodies.Count > 0 ? BodiesFlag : 0);
        _frameExtras = (MaterialFeatures)((flags & LightList.Extras) * LightList.ExtraOfFlag)
            | ((flags & (MeshDecalsFlag | StampsFlag)) != 0 || _decals.VisibleCount > 0 ? MaterialFeatures.FrameDecals : MaterialFeatures.None)
            | (_bodies.Count > 0 ? MaterialFeatures.FrameProbes : MaterialFeatures.None)
            | _shadows.Extras;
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
            Clock = new Vector4(ClockOf(world), darkest, 1 - brightest, SubsurfaceSamples),
            Rest = new Vector4(_unchangedFrames, FirstBinRow, TilesWidth, OutputKind()),
            DecalGrid = _decals.Grid(_lights, DecalTexelsPerTile),
            BodyGrid = new Vector4(_bodies.Count, FirstBodyRow, 0, 0),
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

    private static Vector4? FlatBackground(GameWorld? world) => world is not null && world.TryGetModule<Scene2D>(out var flat) ? flat.Background?.Linear : null;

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
    private uint ItemsNeeded() => (uint)Math.Min(Scene.MeshletRuns + 1, MostItems);
}
