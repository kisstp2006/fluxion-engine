// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The probes round the camera that hold the light from everywhere (Majercik et al. 2019's dynamic diffuse
/// global illumination): cascades of 16x8x16 probes, each twice as far apart as the last, kept wrapped round in their
/// slots so that a probe stays put in the world as the camera moves. Each frame the nearest cascade and one of the
/// others are lit again: those a surface may read, those read of late where a ray ended away from one, those new to
/// their place and every one a turn in eight are listed (gi-probe-wake), the rest left with their last light; every
/// listed probe sends 64 rays through the distance field (gi-probe-trace), each shaded where it ended (gi-probe-shade), and
/// asks what glows for its light (gi-probe-glow),
/// and the probe takes them into its irradiance and distances and is pushed out of what it stands in (gi-probe-blend);
/// then they are put in the GI atlas (gi-probe-publish).</summary>
internal sealed class ProbeGi3D : IDisposable
{
    public const int Cascades = 4, Across = 16, Up = 8, Deep = 16, PerCascade = Across * Up * Deep, Count = PerCascade * Cascades;
    /// <summary>A probe's rays a turn, those of its last turn it sends again besides where the light may have changed (one in
    /// <see cref="RepeatedApart"/> of them), and all of them.</summary>
    public const int Rays = 64, Repeated = 8, RepeatedApart = Rays / Repeated, AllRays = Rays + Repeated;
    public const int IrradianceTexels = 36, MomentTexels = 196, IrradianceSide = 8, VisibilitySide = 16;
    /// <summary>As gi-block.fxs has them too.</summary>
    public const int ProbesPerRow = 256, PairsPerRow = 128, DataPerRow = 2048;
    public const int IrradianceHeight = Count / ProbesPerRow * IrradianceSide, VisibilityHeight = Count / 2 / PairsPerRow * VisibilitySide;
    public const int DataHeight = Count / DataPerRow;
    /// <summary>The texels the probes take in the atlas, across and down.</summary>
    public const int Width = ProbesPerRow * IrradianceSide, Height = IrradianceHeight + VisibilityHeight + DataHeight;
    /// <summary>Probes lit a frame: the nearest cascade's and one other's.</summary>
    public const int Updated = 2 * PerCascade;
    private const int StateBytes = 32, RayBytes = 16, IrradianceBytes = 16, MomentBytes = 8, EchoBytes = (Repeated + 2 + 2 * Sides) * sizeof(float), AtlasTexelBytes = 8;
    /// <summary>The sides of the world a probe holds the light of its last few turns apart by.</summary>
    private const int Sides = 6;
    /// <summary>What a probe keeps of asking what glows a turn (gi-glows.fxs's glow_answers), and the threads of the pass that reads what they give off.</summary>
    private const int GlowAnswers = 17, GlowGroup = 64;
    /// <summary>The probes woken a group, and the words of a bit for each probe.</summary>
    private const int WakeGroup = 64, HeldWords = Count / 32;
    /// <summary>Where the passes that read the probes where a ray ended in the open find <see cref="ReadMarks"/>.</summary>
    public const uint ReadSlot = 5;
    /// <summary>Where the passes of the rays find their ways (gi-probe-rays.fxs), and how large the block is.</summary>
    private const uint RayWaysSlot = 1;
    private const int RayWaysBytes = 2 * AllRays * 16;
    /// <summary>The turns after which the rays' ways are turned as a whole, some way of its own each time.</summary>
    private const uint TurnsACycle = 32;

    private readonly Device _device;
    private readonly Pipeline _dim, _reset, _wake, _trace, _shade, _lightGlows, _askGlows, _blend, _publish;
    private readonly Sampler _repeat, _point;
    private readonly GpuBuffer _states, _echoes, _list, _arguments, _held, _read, _rayWays, _glowLight;
    /// <summary>The large ones, twenty megabytes: only as large as one answer until a world has this light.</summary>
    private GpuBuffer _rays, _irradiance, _moments, _glowGiven;
    private const int AnswerBytes = 16;
    private bool _isWhole;
    /// <summary>The probes' states, rays and irradiance, the frame's probes to light and the indirect dispatch they are
    /// lit by, whose first word is how many were lit, for the tests to look into.</summary>
    internal GpuBuffer States => _states;
    internal GpuBuffer RayResults => _rays;
    internal GpuBuffer Irradiance => _irradiance;
    internal GpuBuffer Moments => _moments;
    internal GpuBuffer Listed => _list;
    internal GpuBuffer LitArguments => _arguments;
    internal Vector4 CascadePlace(int cascade) => _cascades[cascade];
    /// <summary>The cascades lit the last frame, the first's probes before the second's: for the tests.</summary>
    internal (int First, int Second) LitCascades => (_first, _second);
    /// <summary>The frame after the one each probe was last read in, where a ray ended in the open (gi-probes-read.fxs),
    /// and the buffer in the graph.</summary>
    public GpuBuffer ReadMarks => _read;
    public GraphResource ReadResource { get; private set; }
    private readonly Vector4[] _cascades = new Vector4[Cascades];
    /// <summary>The ways of the rays of the frame's two cascades.</summary>
    private readonly Vector4[] _turned = new Vector4[2 * AllRays];
    /// <summary>A bit for each probe held awake by what the field leaves out, and the bits last uploaded.</summary>
    private readonly uint[] _heldWords = new uint[HeldWords], _heldUploaded = new uint[HeldWords];
    private Vector3 _anchor;
    private int _first, _second;
    private uint _frames;
    private GraphResource _gStates, _gRays, _gIrradiance, _gMoments, _gEchoes, _gList, _gArguments, _gHeld, _gGlows, _gGlowLight, _gGlowGiven;
    private int _dimPass, _resetPass, _wakePass, _tracePass, _shadePass, _lightGlowsPass, _askGlowsPass, _blendPass, _publishPass;

    public ProbeGi3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        _device = device;
        using var halfMade = new HalfMade(this);
        _dim = shaders.CreateCompute("gi-probe-dim");
        _reset = shaders.CreateCompute("gi-probe-list-reset");
        _wake = shaders.CreateCompute("gi-probe-wake");
        _trace = shaders.CreateCompute("gi-probe-trace");
        _shade = shaders.CreateCompute(bindless ? "gi-probe-shade" : "gi-probe-shade-array");
        _lightGlows = shaders.CreateCompute(bindless ? "gi-glow-light" : "gi-glow-light-array");
        _askGlows = shaders.CreateCompute("gi-probe-glow");
        _blend = shaders.CreateCompute("gi-probe-blend");
        _publish = shaders.CreateCompute("gi-probe-publish");
        _repeat = device.CreateSampler(Samplers3D.Repeated);
        _point = device.CreateSampler(Samplers3D.NearestOfFirst);
        // Nought everywhere: no probe has been anywhere yet.
        _states = device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * StateBytes], label: "3D probe states");
        _rays = device.CreateBuffer(BufferKind.Storage, AnswerBytes);
        _irradiance = device.CreateBuffer(BufferKind.Storage, AnswerBytes);
        _moments = device.CreateBuffer(BufferKind.Storage, AnswerBytes);
        _glowGiven = device.CreateBuffer(BufferKind.Storage, AnswerBytes);
        _echoes = device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * EchoBytes], label: "3D probe echoes");
        _list = device.CreateBuffer(BufferKind.Storage, (nuint)(Updated * sizeof(uint)), label: "3D probes to light");
        _arguments = device.CreateBuffer<uint>(BufferKind.Storage, [0, 1, 1, 0], label: "3D probes to light, counted", usage: BufferUsage.Indirect);
        _held = device.CreateBuffer<uint>(BufferKind.Storage, _heldWords, label: "3D probes held awake");
        _read = device.CreateBuffer<uint>(BufferKind.Storage, new uint[Count], label: "3D probes read in the open");
        _glowLight = device.CreateBuffer(BufferKind.Storage, Glows3D.Most * 16, label: "3D glows' light");
        _rayWays = device.CreateBuffer(BufferKind.Uniform, RayWaysBytes, true, "3D probe rays' ways");
        halfMade.IsWhole();
    }

    /// <summary>Makes what the probes are lit in, for the first world with this light; true where it did.</summary>
    public bool MakeWhole()
    {
        if (_isWhole) return false;
        _isWhole = true;
        foreach (var small in (ReadOnlySpan<GpuBuffer>)[_rays, _irradiance, _moments, _glowGiven]) _device.Destroy(small);
        _rays = _device.CreateBuffer(BufferKind.Storage, (nuint)(Updated * AllRays * RayBytes), label: "3D probe rays");
        // Nought everywhere, as the states are.
        _irradiance = _device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * IrradianceTexels * IrradianceBytes], label: "3D probe irradiance");
        _moments = _device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * MomentTexels * MomentBytes], label: "3D probe distances");
        _glowGiven = _device.CreateBuffer(BufferKind.Storage, (nuint)(Updated * GlowAnswers * AnswerBytes), label: "3D glows' light at the probes");
        return true;
    }

    /// <summary>The ways of a cascade's rays for its turn this frame, and after them those of its last turn it repeats.</summary>
    private void TurnRays(int cascade, Span<Vector4> ways)
    {
        var turn = _frames / (uint)(Spread * (cascade == 0 ? 1 : Cascades - 1));
        TurnRays(cascade, turn - 1, ways);
        for (var ray = 0; ray < Repeated; ray++) ways[Rays + ray] = ways[ray * RepeatedApart];
        TurnRays(cascade, turn, ways);
    }

    /// <summary>The ways of a cascade's rays in a turn, spread evenly over the sphere (a spherical Fibonacci set). Each
    /// turn slides them along and round the sphere between those of the turns before, by a sequence that fills the gaps
    /// evenly (Roberts' R2), so that what a probe keeps of many turns is spread better than chance would have it too.</summary>
    private static void TurnRays(int cascade, uint turn, Span<Vector4> ways)
    {
        const float goldenTurn = 0.618034f, slideAlong = 0.7548777f, slideRound = 0.5698403f;
        var within = turn % TurnsACycle;
        var (along, round) = (within * slideAlong % 1, within * slideRound % 1);
        var turned = AnyRotation(turn / TurnsACycle * Cascades + (uint)cascade);
        for (var ray = 0; ray < Rays; ray++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * (ray * goldenTurn + round));
            var rise = 1 - 2 * (ray + along) / Rays;
            var across = MathF.Sqrt(MathF.Max(1 - rise * rise, 0));
            ways[ray] = new Vector4(Vector3.Transform(new Vector3(cosine * across, sine * across, rise), turned), 0);
        }
    }

    /// <summary>A rotation, every one as likely (Shoemake 1992), the same for the same seed.</summary>
    private static Quaternion AnyRotation(uint seed)
    {
        var random = new XorShift(seed + 1);
        var share = random.Next();
        var (sine, cosine) = MathF.SinCos(MathF.Tau * random.Next());
        var (otherSine, otherCosine) = MathF.SinCos(MathF.Tau * random.Next());
        var (most, rest) = (MathF.Sqrt(1 - share), MathF.Sqrt(share));
        return new Quaternion(most * sine, most * cosine, rest * otherSine, rest * otherCosine);
    }

    /// <summary>Forgets every probe's light, distances and place, and their texels in <paramref name="atlas"/> (its
    /// first rows): each is lit next as if it had never been anywhere, as when the probes begin.</summary>
    public void Forget(Texture atlas)
    {
        var nought = new byte[Math.Max(Count * MomentTexels * MomentBytes, Width * Height * AtlasTexelBytes)];
        _device.UpdateBuffer<byte>(_states, 0, nought.AsSpan(0, Count * StateBytes));
        _device.UpdateBuffer<byte>(_irradiance, 0, nought.AsSpan(0, Count * IrradianceTexels * IrradianceBytes));
        _device.UpdateBuffer<byte>(_moments, 0, nought.AsSpan(0, Count * MomentTexels * MomentBytes));
        _device.WriteTexture(atlas, nought.AsSpan(0, Width * Height * AtlasTexelBytes), new TextureRegion(0, 0, 0, 0, Width, Height, 1));
    }

    public const int MostSpread = 8;

    /// <summary>Over how many frames each probe's update is spread: one lights every probe of the frame's two cascades
    /// each frame, two half of them, four a quarter and eight an eighth, their pairs taken in turn. The probes keep as
    /// much of their light a frame as they would. A power of two up to <see cref="MostSpread"/>.</summary>
    public int Spread { get; set; } = 1;
    /// <summary>In how many frames every probe is lit once: those near the camera sooner, as the cascades after the first take turns.</summary>
    public int FramesATurn => Spread * (Cascades - 1);

    /// <summary>The most times a second the frame's cascades are lit: where more frames are drawn the probes keep their light over some of them, and
    /// follow a change in as many seconds as at this many frames.</summary>
    public const float MostTurnsASecond = 60;
    /// <summary>How little may be missing of a turn for it to be taken, for frames that come just that often.</summary>
    private const float NearlyDue = 0.05f;
    /// <summary>What has gathered of the next turn.</summary>
    private float _due;
    /// <summary>Whether the frame's cascades are lit in it.</summary>
    public bool TakesTurn { get; private set; }

    /// <summary>Whether every probe's light becomes darker or brighter this frame, lit in it or not, as all that shines did (<see cref="Dimming3D"/>).</summary>
    public bool AreDimmed { get; set; }

    /// <summary>How many probes are lit this frame.</summary>
    private uint LitNow => (uint)(Updated / Spread);

    /// <summary>Binds the GI block; and, for the shading pass, what the lit passes bind for the lights, the materials,
    /// their pictures and the sky.</summary>
    public Action<CommandList>? BindBlock, BindShading;

    /// <summary>Each cascade's first probe in the world and its spacing, and the frame's lit cascades, round
    /// <paramref name="eye"/> with the nearest probes <paramref name="spacing"/> apart; and the probes held awake by
    /// <paramref name="leftOut"/>, the spheres of what the field leaves out, whose surfaces read the probes too, lifted
    /// off them by <paramref name="normalBias"/> spacings. The probes' places are counted from <paramref name="anchor"/>,
    /// and go with it as it goes. <paramref name="seconds"/> is how long the frame before took: where that is not known every frame is a turn.</summary>
    public void Update(Vector3 eye, Vector3 anchor, float spacing, ReadOnlySpan<Vector4> leftOut, float normalBias, float seconds)
    {
        _due = seconds > 0 ? MathF.Min(_due + seconds * MostTurnsASecond, 2) : 1;
        // Those new to their place are lit in the frame they come in.
        TakesTurn = _due >= 1 - NearlyDue || anchor != _anchor;
        _anchor = anchor;
        eye -= anchor;
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            var apart = spacing * (1 << cascade);
            // One more layer above the eye than below: a floor is nearer the eye than a ceiling.
            var first = new Vector3(MathF.Floor(eye.X / apart) - Across / 2, MathF.Floor(eye.Y / apart) - (Up / 2 - 1), MathF.Floor(eye.Z / apart) - Deep / 2);
            var cascadeNow = new Vector4(anchor + first * apart, apart);
            TakesTurn |= cascadeNow != _cascades[cascade];
            _cascades[cascade] = cascadeNow;
        }
        Hold(leftOut, normalBias);
        if (!TakesTurn) return;
        _due = MathF.Max(_due - 1, 0);
        (_first, _second) = (0, 1 + (int)(_frames % (Cascades - 1)));
        _frames++;
        TurnRays(_first, _turned.AsSpan(0, AllRays));
        TurnRays(_second, _turned.AsSpan(AllRays));
        _device.UpdateBuffer<Vector4>(_rayWays, 0, _turned);
    }

    /// <summary>Holds awake every probe a point of a sphere may read: one within a spacing of the probe along each axis
    /// once lifted off its surface by the bias.</summary>
    private void Hold(ReadOnlySpan<Vector4> spheres, float normalBias)
    {
        Array.Clear(_heldWords);
        foreach (var sphere in spheres)
        {
            if (!float.IsFinite(sphere.X + sphere.Y + sphere.Z + sphere.W)) continue;
            var centre = new Vector3(sphere.X, sphere.Y, sphere.Z) - _anchor;
            for (var cascade = 0; cascade < Cascades; cascade++)
            {
                var apart = _cascades[cascade].W;
                var first = Vector3.Round((_cascades[cascade].AsVector3() - _anchor) / apart);
                var reach = new Vector3(sphere.W + (1 + normalBias) * apart);
                var low = Vector3.Max((centre - reach) / apart, first);
                var high = Vector3.Min((centre + reach) / apart, first + new Vector3(Across - 1, Up - 1, Deep - 1));
                if (low.X > high.X || low.Y > high.Y || low.Z > high.Z) continue;
                for (var z = (int)MathF.Ceiling(low.Z); z <= (int)MathF.Floor(high.Z); z++)
                    for (var y = (int)MathF.Ceiling(low.Y); y <= (int)MathF.Floor(high.Y); y++)
                        for (var x = (int)MathF.Ceiling(low.X); x <= (int)MathF.Floor(high.X); x++)
                        {
                            var probe = cascade * PerCascade + ((z & (Deep - 1)) * Up + (y & (Up - 1))) * Across + (x & (Across - 1));
                            _heldWords[probe / 32] |= 1u << (probe % 32);
                        }
            }
        }
        if (_heldWords.AsSpan().SequenceEqual(_heldUploaded)) return;
        _device.UpdateBuffer<uint>(_held, 0, _heldWords);
        _heldWords.CopyTo(_heldUploaded.AsSpan());
    }

    /// <summary>The probes' part of the GI block, their texels from row <paramref name="top"/> of the atlas.</summary>
    public void Fill(ref GiBlock block, int top, float normalBias, float viewBias, float reach, float edge)
    {
        for (var cascade = 0; cascade < Cascades; cascade++) block.ProbeCascades[cascade] = _cascades[cascade];
        block.ProbeAnchor = new Vector4(_anchor, 0);
        block.ProbeGrid = new Vector4(Across, Up, Deep, Cascades);
        block.ProbePlaces = new Vector4(0, top, 0, top + IrradianceHeight);
        block.ProbeRows = new Vector4(0, top + IrradianceHeight + VisibilityHeight, 0, 0);
        block.ProbeSettings = new Vector4(normalBias, viewBias, reach, edge);
        block.ProbeUpdate = new GiWords((uint)_first, (uint)_second, LitNow, _frames);
    }

    public void Build(RenderGraph graph, GraphResource atlas, DistanceFields3D fields, GraphResource skyAtlas)
    {
        _gStates = graph.Import(_states, "probe states");
        _gRays = graph.Import(_rays, "probe rays");
        _gIrradiance = graph.Import(_irradiance, "probe irradiance");
        _gMoments = graph.Import(_moments, "probe distances");
        _gEchoes = graph.Import(_echoes, "probe echoes");
        _gList = graph.Import(_list, "probes to light");
        _gArguments = graph.Import(_arguments, "probes to light, counted");
        _gHeld = graph.Import(_held, "probes held awake");
        ReadResource = graph.Import(_read, "probes read in the open");
        _dimPass = graph.AddPass("dim probes", list => Dim(list, graph.TextureOf(atlas))).Writes(_gIrradiance).Writes(_gEchoes).Writes(atlas).Index;
        _resetPass = graph.AddPass("empty the probes to light", ResetList).Writes(_gArguments).Index;
        var wake = graph.AddPass("wake probes", Wake).Binds(_gStates).Writes(_gArguments).Writes(_gList).Binds(_gHeld).Binds(ReadResource);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) wake.Reads(fields.DistancesResource(cascade));
        _wakePass = wake.Index;
        var trace = graph.AddPass("trace probes", Trace).Binds(_gStates).Writes(_gRays).Binds(_gList).Reads(_gArguments);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) trace.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _tracePass = trace.Index;
        var shade = graph.AddPass("shade probe rays", list => Shade(list, fields)).Binds(_gStates).Writes(_gRays).Binds(fields.InstancesResource)
            .Binds(fields.MeshFieldsResource).Binds(fields.MaterialsResource).Reads(fields.MeshSurfacesResource).Reads(atlas).Reads(skyAtlas).Binds(_gList).Reads(_gArguments).Writes(ReadResource);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) shade.Reads(fields.DistancesResource(cascade));
        _shadePass = shade.Index;
        _gGlows = graph.Import(fields.Glows.Parts.Buffer, "glows");
        _gGlowLight = graph.Import(_glowLight, "glows' light");
        _gGlowGiven = graph.Import(_glowGiven, "glows' light at the probes");
        _lightGlowsPass = graph.AddPass("light glows", LightGlows).Binds(_gGlows).Writes(_gGlowLight).Index;
        var ask = graph.AddPass("ask glows", AskGlows).Binds(_gStates).Binds(_gGlows).Binds(_gGlowLight).Writes(_gGlowGiven).Binds(_gList).Reads(_gArguments);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) ask.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _askGlowsPass = ask.Index;
        _blendPass = graph.AddPass("blend probes", Blend).Binds(_gGlows).Binds(_gGlowGiven).Writes(_gStates).Binds(_gRays).Writes(_gIrradiance).Writes(_gMoments).Writes(_gEchoes).Binds(_gList).Reads(_gArguments).Index;
        _publishPass = graph.AddPass("publish probes", list => Publish(list, graph.TextureOf(atlas)))
            .Binds(_gStates).Binds(_gIrradiance).Binds(_gMoments).Writes(atlas).Index;
        Fields = fields;
    }

    private DistanceFields3D? Fields { get; set; }

    public void Enable(RenderGraph graph, bool on)
    {
        GlowsLit = on && !TraceOnly && Fields!.Glows.Parts.Count > 0;
        graph.SetEnabled(_dimPass, _isWhole && AreDimmed);
        on &= TakesTurn;
        graph.SetEnabled(_resetPass, on);
        graph.SetEnabled(_wakePass, on);
        graph.SetEnabled(_tracePass, on);
        graph.SetEnabled(_shadePass, on && !TraceOnly);
        graph.SetEnabled(_lightGlowsPass, on && GlowsLit);
        graph.SetEnabled(_askGlowsPass, on && GlowsLit);
        graph.SetEnabled(_blendPass, on && !TraceOnly);
        graph.SetEnabled(_publishPass, on && !TraceOnly);
    }

    /// <summary>Whether what glows is asked for its light this frame, and what each part of it gives off (gi-glow-light).</summary>
    public bool GlowsLit { get; private set; }
    public GpuBuffer GlowLight => _glowLight;
    public GraphResource GlowsResource => _gGlows;
    public GraphResource GlowLightResource => _gGlowLight;

    /// <summary>Whether the rays are only traced, their ends left in the rays buffer: for the tests to look into.</summary>
    internal bool TraceOnly { get; set; }

    private void Dim(CommandList list, Texture atlas)
    {
        list.SetPipeline(_dim);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _irradiance);
        list.SetStorageBuffer(1, _echoes);
        list.SetStorageTexture(0, atlas);
        list.Dispatch(Count / 2);
    }

    private void ResetList(CommandList list)
    {
        list.SetPipeline(_reset);
        list.SetStorageBuffer(0, _arguments);
        list.Dispatch(1);
    }

    private void Wake(CommandList list)
    {
        list.SetPipeline(_wake);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _arguments);
        list.SetStorageBuffer(2, _list);
        list.SetStorageBuffer(3, _held);
        list.SetStorageBuffer(4, _read);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)cascade, Fields!.Distances[cascade], _repeat);
        list.Dispatch(ThreadGroups.For(LitNow, WakeGroup));
    }

    private void Trace(CommandList list)
    {
        list.SetPipeline(_trace);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        BindFields(list);
        list.SetStorageBuffer(4, _list);
        list.SetUniformBuffer(RayWaysSlot, _rayWays, 0, RayWaysBytes);
        list.DispatchIndirect(_arguments);
    }

    private void Shade(CommandList list, DistanceFields3D fields)
    {
        list.SetPipeline(_shade);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        list.SetStorageBuffer(2, fields.Instances.Buffer);
        list.SetStorageBuffer(3, fields.MeshFields.Buffer);
        list.SetStorageBuffer(6, fields.Materials.Buffer);
        list.SetTexture(7, fields.MeshSurfaces, _point);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)(10 + cascade), fields.Distances[cascade], _repeat);
        list.SetStorageBuffer(4, _list);
        list.SetUniformBuffer(RayWaysSlot, _rayWays, 0, RayWaysBytes);
        list.DispatchIndirect(_arguments);
    }

    /// <summary>What glows made again this frame, put in the graph in place of the old.</summary>
    public void Reimport(RenderGraph graph)
    {
        graph.Replace(_gGlows, Fields!.Glows.Parts.Buffer);
        graph.Replace(_gRays, _rays);
        graph.Replace(_gIrradiance, _irradiance);
        graph.Replace(_gMoments, _moments);
        graph.Replace(_gGlowGiven, _glowGiven);
    }

    private void LightGlows(CommandList list)
    {
        list.SetPipeline(_lightGlows);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, Fields!.Glows.Parts.Buffer);
        list.SetStorageBuffer(1, _glowLight);
        list.Dispatch((uint)ThreadGroups.For(Fields.Glows.Parts.Count, GlowGroup));
    }

    private void AskGlows(CommandList list)
    {
        list.SetPipeline(_askGlows);
        BindBlock?.Invoke(list);
        BindFields(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, Fields!.Glows.Parts.Buffer);
        list.SetStorageBuffer(2, _glowLight);
        list.SetStorageBuffer(3, _glowGiven);
        list.SetStorageBuffer(4, _list);
        list.DispatchIndirect(_arguments);
    }

    /// <summary>The cascades' distances and owners, for rays through them.</summary>
    private void BindFields(CommandList list)
    {
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            list.SetTexture((uint)cascade, Fields!.Distances[cascade], _repeat);
            list.SetTexture((uint)(DistanceFields3D.Cascades + cascade), Fields.Owners[cascade], _point);
        }
    }

    private void Blend(CommandList list)
    {
        list.SetPipeline(_blend);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        list.SetStorageBuffer(2, _irradiance);
        list.SetStorageBuffer(3, _moments);
        list.SetStorageBuffer(4, _list);
        list.SetStorageBuffer(5, _echoes);
        list.SetStorageBuffer(6, _glowGiven);
        list.SetStorageBuffer(7, Fields!.Glows.Parts.Buffer);
        list.SetUniformBuffer(RayWaysSlot, _rayWays, 0, RayWaysBytes);
        list.DispatchIndirect(_arguments);
    }

    private void Publish(CommandList list, Texture atlas)
    {
        list.SetPipeline(_publish);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _irradiance);
        list.SetStorageBuffer(2, _moments);
        list.SetStorageTexture(0, atlas);
        list.Dispatch(LitNow / 2);
    }

    public void Dispose()
    {
        _device.Destroy(_dim);
        _device.Destroy(_reset);
        _device.Destroy(_wake);
        _device.Destroy(_trace);
        _device.Destroy(_shade);
        _device.Destroy(_lightGlows);
        _device.Destroy(_askGlows);
        _device.Destroy(_glowLight);
        _device.Destroy(_glowGiven);
        _device.Destroy(_blend);
        _device.Destroy(_publish);
        _device.Destroy(_repeat);
        _device.Destroy(_point);
        _device.Destroy(_states);
        _device.Destroy(_rays);
        _device.Destroy(_irradiance);
        _device.Destroy(_moments);
        _device.Destroy(_echoes);
        _device.Destroy(_list);
        _device.Destroy(_arguments);
        _device.Destroy(_held);
        _device.Destroy(_read);
        _device.Destroy(_rayWays);
    }
}
