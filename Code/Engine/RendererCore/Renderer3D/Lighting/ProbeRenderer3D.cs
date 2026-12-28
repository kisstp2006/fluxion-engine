// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the lit passes need to know of a probe whose light is in the atlas: its box, where it saw from, its blend and
/// strength, and the rank that says which of overlapping probes weighs more.</summary>
internal readonly record struct ProbeRecord(Vector3 Middle, Vector3 HalfSize, Vector3 CapturedFrom, uint Slot, float BlendDistance, float Intensity, bool BendsToBox, float Rank);

/// <summary>How a capturing renderer draws one face of a probe: the camera, the exposure its light is kept at, and what is done with
/// the frame's light when it is complete.</summary>
internal sealed record ProbeCapture3D(Camera3D Lens, Transform3D Placed, float Ev100, bool Shadows, Action<CommandList, Texture> Copy);

/// <summary>The reflection probes of a world: each one's capture (six faces drawn by a second renderer in capture mode, a probe at a
/// time, or a few faces a frame for the realtime ones), folded into an octahedral map, blurred into the roughness levels and the
/// irradiance map, and kept in its own slot of the sky's atlas. The renderer calls <see cref="Update"/> once a frame before it
/// gathers its lights, <see cref="Enable"/> before its graph runs, <see cref="FrameDone"/> after, and then <see cref="Capture"/>:
/// the faces are drawn once the frame is, from the scene it has gathered, and folded by the next frame's graph.</summary>
internal sealed class ProbeRenderer3D : IDisposable
{
    /// <summary>The side of a probe's block and how many probes there may be until the game or its project says otherwise, and the sides
    /// there can be.</summary>
    public const uint UsualSide = 64, UsualMost = 160, LeastSide = 32, MostSide = 256;
    public const uint FaceCount = 6;
    private const uint ImageGroup = 8, JobStride = 256, AllFaces = (1u << (int)FaceCount) - 1;
    /// <summary>The exposure a capture's light is kept at: a fixed one, so that it is the same whatever the camera does.</summary>
    private const float CaptureEv100 = 0;
    /// <summary>How much a step of priority weighs, as a power of two, and the steps of it counted.</summary>
    private const float PriorityOctaves = 8, MostPriority = 8;
    /// <summary>Frames with nothing left to capture after which the capturing renderer is let go of.</summary>
    private const int IdleFramesBeforeRelease = 300;

    private static readonly (Vector3 Forward, Vector3 Up)[] FaceWays =
    [
        (Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, -Vector3.UnitZ),
        (-Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitY), (-Vector3.UnitZ, Vector3.UnitY),
    ];

    private sealed class Slot
    {
        public int Index;
        public uint Faces;
        public bool Ready, Again, Seen;
    }

    private readonly record struct Found(EntityId Entity, ReflectionProbe3D Probe, Transform3D Placed);

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly GeometryPath3D _path;
    private readonly SceneRenderer3D _owner;
    private readonly SkyRenderer3D _sky;
    private readonly Pipeline _copy, _fold;
    private Texture _strip, _stripInGraph;
    private readonly GpuBuffer _uniform;
    private readonly Sampler _point, _linear;
    private readonly Action<CommandList, Texture>[] _copies = new Action<CommandList, Texture>[FaceCount];
    private readonly Quaternion[] _faceTurns = new Quaternion[FaceCount];
    private readonly Dictionary<EntityId, Slot> _slots = [];
    private readonly Stack<int> _free = new();
    private readonly List<Found> _found = [];
    private readonly NearestFew<Found> _near = new(static places => $"the 3D renderer keeps at most {places} reflection probes: the nearest have their light");
    private readonly List<EntityId> _gone = [];
    private readonly List<ProbeRecord> _ready = [];
    private Camera3D _faceLens;
    private SceneRenderer3D? _capture;
    private NextRenderer3D? _next;
    private GraphResource _gStrip;
    private int _foldPass, _mipsPass, _filterPass;
    private int _processing = -1, _turn, _idleFrames;
    /// <summary>The probe whose six faces are in the strip and are folded by this frame's graph, and the one still gathering its faces.</summary>
    private Slot? _folding, _gathering, _folded;

    public ProbeRenderer3D(Device device, ShaderLibrary3D shaders, SkyRenderer3D sky, ResourceManager resources, GeometryPath3D path, SceneRenderer3D owner)
    {
        (_device, _sky, _resources, _path, _owner) = (device, sky, resources, path, owner);
        using var halfMade = new HalfMade(this);
        _copy = shaders.CreateCompute("probe-capture");
        _fold = shaders.CreateCompute("probe-fold");
        _point = device.CreateSampler(Samplers3D.Nearest);
        _linear = device.CreateSampler(Samplers3D.Linear);
        for (var face = 0; face < FaceCount; face++)
        {
            var (forward, up) = FaceWays[face];
            _faceTurns[face] = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, forward, up));
            var captured = face;
            _copies[face] = (list, light) => CopyFace(list, light, captured);
        }
        _uniform = device.CreateBuffer(BufferKind.Uniform, FoldOffset + FoldBytes, true, "3D reflection probe jobs");
        LayOut(UsualSide, UsualMost);
        halfMade.IsWhole();
    }

    /// <summary>The side of a probe's map of the light round it, in texels, and that of a face it is folded from.</summary>
    public uint Side { get; private set; }
    private uint FaceSide => Side * 2;
    /// <summary>How many probes keep their light at most.</summary>
    public uint Most { get; private set; }
    /// <summary>How many faces of a realtime probe are drawn a frame.</summary>
    public int FacesAFrame { get; set; } = 1;

    /// <summary>Makes room for <paramref name="most"/> probes <paramref name="side"/> texels across, or as many as the atlas can hold: every one is
    /// captured again.</summary>
    public void Resize(uint side, uint most)
    {
        side = BitOperations.RoundUpToPowerOf2(Math.Clamp(side, LeastSide, MostSide));
        most = Math.Clamp(most, 1, SkyRenderer3D.MostProbes(side));
        if (side == Side && most == Most) return;
        _sky.LayOutProbes(side, most);
        LayOut(side, most);
    }

    private void LayOut(uint side, uint most)
    {
        (Side, Most) = (side, most);
        if (!_strip.IsNone) _device.Destroy(_strip);
        _strip = _device.CreateTexture(new TextureDesc
        {
            Width = FaceSide * FaceCount, Height = FaceSide, Format = Format.Rgba16Float, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D reflection probe faces");
        _slots.Clear();
        _free.Clear();
        for (var slot = (int)most - 1; slot >= 0; slot--) _free.Push(slot);
        (_gathering, _folding, _folded, _processing) = (null, null, null, -1);
        // A face sees a texel past its quarter turn on each side, so that reading it bilinearly does not meet the next face.
        _faceLens = Camera3D.Perspective(2 * MathF.Atan(FaceSide / (float)(FaceSide - 2)));
        WriteJobs();
    }

    /// <summary>The probes whose light is in the atlas, for the lights to carry.</summary>
    public IReadOnlyList<ProbeRecord> Ready => _ready;

    /// <summary>The six faces' strip.</summary>
    internal Texture Strip => _strip;

    /// <summary>Whether a probe is being captured or kept: the capture renderer exists.</summary>
    internal bool Capturing => _capture is not null;
    internal int ShadowViews => _capture?.ShadowStatistics.Views ?? 0;
    /// <summary>What the capturing renderer is set to, and whether a probe has a place in the atlas: for the tests.</summary>
    internal QualityPreset3D? CapturedWith => _capture?.Preset;
    internal bool HasSlot(EntityId probe) => _slots.ContainsKey(probe);

    /// <summary>The faces' copy jobs and the fold's numbers, the same for every probe of a size: the faces' turns are fixed, and a direction (with no
    /// place of its own) reads the same from wherever a probe saw.</summary>
    private void WriteJobs()
    {
        var nitsPerExposed = Exposures.NitsAt(CaptureEv100);
        Span<Vector4> job = stackalloc Vector4[1];
        for (var face = 0; face < FaceCount; face++)
        {
            job[0] = new Vector4(face, FaceSide, nitsPerExposed, 0);
            _device.UpdateBuffer<Vector4>(_uniform, (nuint)(face * JobStride), job);
        }
        Span<Vector4> fold = stackalloc Vector4[(int)FaceCount * 4 + 1];
        for (var face = 0; face < FaceCount; face++)
        {
            var view = CameraView3D.From(_faceLens, Transform3D.At(Vector3.Zero) with { Rotation = _faceTurns[face] }, FaceSide, FaceSide, 0).PlainViewProjection;
            fold[face * 4] = new Vector4(view.M11, view.M12, view.M13, view.M14);
            fold[face * 4 + 1] = new Vector4(view.M21, view.M22, view.M23, view.M24);
            fold[face * 4 + 2] = new Vector4(view.M31, view.M32, view.M33, view.M34);
            fold[face * 4 + 3] = new Vector4(view.M41, view.M42, view.M43, view.M44);
        }
        fold[(int)FaceCount * 4] = new Vector4(FaceSide, Side, 0, 0);
        _device.UpdateBuffer<Vector4>(_uniform, FoldOffset, fold);
    }

    /// <summary>Where the fold's numbers lie after the faces' copy jobs, and how many bytes they take: twenty-four rows and a size, to a stride.</summary>
    private const uint FoldOffset = JobStride * FaceCount, FoldBytes = 512;

    /// <summary>Finds the world's probes, the nearest to <paramref name="eye"/> where there are more than the atlas holds, and says which of
    /// them the lights carry: those whose light is in the atlas.</summary>
    public void Update(GameWorld world, Transforms3D transforms, Vector3 eye, float alpha)
    {
        _ready.Clear();
        _found.Clear();
        foreach (var chunk in world.Entities.Query<Transform3D, ReflectionProbe3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var probes = chunk.Column<ReflectionProbe3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < probes.Length; row++)
                if (transforms.TryResolve(entities[row], places[row], alpha, out var placed)) _found.Add(new Found(entities[row], probes[row], placed));
        }
        if (_found.Count > Most) KeepNearest(eye);
        KeepSlots();
        // The probe whose six faces the last frame drew is folded by this frame's graph.
        (_folded, _folding) = (_folding, null);
        _processing = _folded?.Index ?? -1;
        foreach (var found in _found)
        {
            var slot = _slots[found.Entity];
            if (!slot.Ready) continue;
            var probe = found.Probe;
            var half = HalfSize(found);
            var volume = MathF.Max(8 * half.X * half.Y * half.Z, 1);
            var rank = MathF.Pow(2, Math.Clamp((float)probe.Priority, -MostPriority, MostPriority) * PriorityOctaves) / volume;
            _ready.Add(new ProbeRecord(found.Placed.Position, half, found.Placed.Position + probe.CaptureOffset, (uint)slot.Index,
                MathF.Max(probe.BlendDistance, 0), MathF.Max(probe.Intensity, 0), probe.BoxProjection, rank));
        }
    }

    private static Vector3 HalfSize(in Found found) => Vector3.Abs(found.Probe.Extents * found.Placed.Scale);

    /// <summary>Those whose boxes are nearest to <paramref name="eye"/>: one that comes near is captured then, in the place of the farthest.</summary>
    private void KeepNearest(Vector3 eye)
    {
        _near.Clear();
        foreach (var found in _found)
        {
            var past = Vector3.Max(Vector3.Abs(eye - found.Placed.Position) - HalfSize(found), Vector3.Zero);
            _near.Add(found, past.Length(), hasPlace: _slots.ContainsKey(found.Entity));
        }
        _found.Clear();
        _found.AddRange(_near.Take((int)Most));
    }

    private bool AnyRealtime()
    {
        foreach (var found in _found)
            if (found.Probe.Update == ProbeUpdate3D.Realtime) return true;
        return false;
    }

    /// <summary>Every probe captured again, from the start.</summary>
    public void CaptureAgain()
    {
        foreach (var slot in _slots.Values)
        {
            slot.Again = true;
            slot.Faces = 0;
        }
        _gathering = _folding = null;
    }

    /// <summary>The slots kept in step with the probes there are: a new one given one, one gone let go of.</summary>
    private void KeepSlots()
    {
        foreach (var slot in _slots.Values) slot.Seen = false;
        var everyoneHasOne = true;
        foreach (var found in _found)
        {
            if (!_slots.TryGetValue(found.Entity, out var slot))
            {
                // One gone or farther gives its own back below, for the next frame.
                everyoneHasOne &= _free.Count > 0;
                if (_free.Count == 0) continue;
                _slots[found.Entity] = slot = new Slot { Index = _free.Pop() };
            }
            slot.Seen = true;
        }
        _gone.Clear();
        foreach (var (entity, slot) in _slots)
            if (!slot.Seen) _gone.Add(entity);
        foreach (var entity in _gone)
        {
            var slot = _slots[entity];
            if (_folding == slot) _folding = null;
            if (_gathering == slot) _gathering = null;
            _free.Push(slot.Index);
            _slots.Remove(entity);
        }
        if (!everyoneHasOne) _found.RemoveAll(found => !_slots.ContainsKey(found.Entity));
    }

    /// <summary>The frame is done: its probe is in the atlas.</summary>
    public void FrameDone()
    {
        if (_folded is null) return;
        (_folded.Ready, _folded.Again) = (true, false);
        _folded = null;
    }

    /// <summary>Draws this frame's faces, from the scene the frame has gathered: all six of a probe that is captured once where nothing is held up
    /// by it, as before the first frame is seen; else as many of the next probe as are asked for. The probe whose last face is drawn is folded by the
    /// next frame's graph.</summary>
    public void Capture(GraphicsDevice graphics, GameWorld world)
    {
        var worked = false;
        if (_found.Count > 0 && Next() is var (found, slot, at))
        {
            worked = true;
            var faces = !IsThere(graphics) ? 0 : _owner.MakesNow && found.Probe.Update == ProbeUpdate3D.Once ? (int)FaceCount : FacesAFrame;
            while (faces-- > 0 && slot.Faces != AllFaces) DrawFace(graphics, world, found, slot);
            if (slot.Faces == AllFaces)
            {
                (slot.Faces, _folding, _gathering, _turn) = (0, slot, null, at + 1);
            }
            else _gathering = slot;
        }
        CapturingOnce = worked && !AnyRealtime();
        _idleFrames = worked ? 0 : _idleFrames + 1;
        // With nothing left to capture the second renderer, with its buffers, is let go of; the next capture makes it again.
        if ((_found.Count == 0 || _idleFrames > IdleFramesBeforeRelease && !AnyRealtime()) && (_capture is not null || _next is not null)) LetGoOfCapturing();
    }

    /// <summary>Whether the renderer that draws the faces is there: made over some frames, unless nothing is held up by it.</summary>
    private bool IsThere(GraphicsDevice graphics)
    {
        if (_capture is not null) return true;
        _next ??= new NextRenderer3D(_owner, () => new SceneRenderer3D(graphics, _resources, _path, _owner));
        if (!_next.GoOn()) return false;
        _capture = _next.Take();
        return true;
    }

    private void LetGoOfCapturing()
    {
        _next?.Dispose();
        _capture?.Dispose();
        (_next, _capture) = (null, null);
    }

    /// <summary>The probe to draw a face of next: the one halfway through its faces (it holds the strip); else a probe not captured
    /// yet or asked to be again; else the next realtime probe, round the probes.</summary>
    private (Found Found, Slot Slot, int At)? Next()
    {
        for (var at = 0; at < _found.Count; at++)
            if (_gathering is not null && _slots[_found[at].Entity] == _gathering) return (_found[at], _gathering, at);
        _gathering = null;
        for (var at = 0; at < _found.Count; at++)
        {
            var slot = _slots[_found[at].Entity];
            if (_found[at].Probe.Update == ProbeUpdate3D.Once && (!slot.Ready || slot.Again)) return (_found[at], slot, at);
        }
        for (var step = 0; step < _found.Count; step++)
        {
            var at = (_turn + step) % _found.Count;
            if (_found[at].Probe.Update == ProbeUpdate3D.Realtime) return (_found[at], _slots[_found[at].Entity], at);
        }
        return null;
    }

    /// <summary>Whether probes that are captured once are still being so; those of each frame never come to an end.</summary>
    internal bool CapturingOnce { get; private set; }

    private void DrawFace(GraphicsDevice graphics, GameWorld world, in Found found, Slot slot)
    {
        var face = BitOperations.TrailingZeroCount(~slot.Faces);
        var capture = _capture!;
        // One hand-over, since each may make the shadows' atlas anew. A face is far smaller than a picture: a larger atlas or coarser fog than
        // the renderer starts with would be memory for nothing and a grid of a few cells.
        var asked = _owner.Preset;
        capture.Use(asked with
        {
            ShadowAtlasSize = Math.Min(asked.ShadowAtlasSize, QualityPreset3D.Default.ShadowAtlasSize), FogCellPixels = Math.Min(asked.FogCellPixels, QualityPreset3D.Default.FogCellPixels),
        });
        capture.World = world;
        var probe = found.Probe;
        var lens = _faceLens with { Near = MathF.Max(probe.Near, Least.Size), Far = MathF.Max(probe.Far, probe.Near * 2), CullMask = probe.CullMask };
        var from = found.Placed.Position + probe.CaptureOffset;
        capture.Capture = new ProbeCapture3D(lens, Transform3D.At(from) with { Rotation = _faceTurns[face] }, CaptureEv100, probe.Shadows, _copies[face]);
        try
        {
            capture.Render(graphics, new RenderTarget(default, default, FaceSide, FaceSide, null));
        }
        finally
        {
            capture.Capture = null;
        }
        slot.Faces |= 1u << face;
    }

    /// <summary>The passes that fold a probe's faces into its block of the atlas, in <paramref name="graph"/>.</summary>
    public void Build(RenderGraph graph)
    {
        _gStrip = graph.Import(_strip, "reflection probe faces", storage: true);
        _stripInGraph = _strip;
        _foldPass = graph.AddPass("probe fold", Fold).Reads(_gStrip).Writes(_sky.ScratchResource).Index;
        _mipsPass = graph.AddPass("probe mips", Mips).Writes(_sky.ScratchResource).Index;
        _filterPass = graph.AddPass("probe filter", FilterProbe).Reads(_sky.ScratchResource).Writes(_sky.AtlasResource).Index;
    }

    public void Enable(RenderGraph graph)
    {
        if (_stripInGraph != _strip) graph.Replace(_gStrip, _stripInGraph = _strip);
        var on = _processing >= 0;
        graph.SetEnabled(_foldPass, on);
        graph.SetEnabled(_mipsPass, on);
        graph.SetEnabled(_filterPass, on);
    }

    private uint Job => (uint)_processing + 1;

    private void Fold(CommandList list)
    {
        list.SetPipeline(_fold);
        list.SetUniformBuffer(1, _uniform, FoldOffset, FoldBytes);
        list.SetTexture(0, _strip, _linear);
        list.SetStorageTexture(0, _sky.Scratch);
        list.Dispatch(Side / ImageGroup, Side / ImageGroup);
    }

    private void Mips(CommandList list) => _sky.MipsOf(list, Job, Side);

    private void FilterProbe(CommandList list) => _sky.FilterInto(list, Job, Side, _sky.Atlas);

    /// <summary>What a capturing renderer does with its frame's light, in the frame: the light as nits into the face's square.</summary>
    private void CopyFace(CommandList list, Texture light, int face)
    {
        list.Barrier(_strip, Access.Storage);
        list.SetPipeline(_copy);
        list.SetUniformBuffer(1, _uniform, (uint)face * JobStride, JobStride);
        list.SetTexture(0, light, _point);
        list.SetStorageTexture(0, _strip);
        list.Dispatch(FaceSide / ImageGroup, FaceSide / ImageGroup);
        list.Barrier(_strip, Access.Read);
    }

    public void Dispose()
    {
        LetGoOfCapturing();
        _device.Destroy(_copy);
        _device.Destroy(_fold);
        _device.Destroy(_strip);
        _device.Destroy(_uniform);
        _device.Destroy(_point);
        _device.Destroy(_linear);
    }
}
