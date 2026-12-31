// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The sky of the world's <see cref="Sky3D"/> or <see cref="SkyPicture3D"/>, kept for the frames of a <see cref="SceneRenderer3D"/>: the
/// atmosphere's lookups (made when the air changes), the sky-view lookup (made when the sun, the moon or the eye's height
/// change), aerial perspective (made each frame), the sun and the moon as the lights that say they are, and the atlas that lights the lit
/// passes. The renderer calls <see cref="Update"/> once a frame, then <see cref="Build"/>'s passes run, and the lit
/// passes <see cref="Bind"/> what they read. A headset's second eye reads its first eye's lookups, environment and atlas,
/// and makes only its own aerial perspective, in the atlas's row under the first eye's, and its own clouds; so does what draws
/// a mirror's picture, in the row under those.</summary>
internal sealed class SkyRenderer3D : IDisposable
{
    private const float MetresPerKilometre = 1000;
    /// <summary>The least height over the ground the sky is seen from, in metres.</summary>
    private const float LeastEyeHeight = 1;
    private const int SecondsPerDay = 86_400;
    public const uint UniformSlot = 5, AtlasSlot = 0;
    public const uint TransmittanceWidth = 256, TransmittanceHeight = 64, MultiscatterSide = 32, SkyViewWidth = 192, SkyViewHeight = 108;
    public const uint AtlasWidth = 2048, AerialSide = 32;
    /// <summary>A block of the atlas as a probe's or the sky's holds its environment: the side of its level 0 (a block is one and a half
    /// of it across and one down), the levels of roughness it keeps and the roughness filter's samples.</summary>
    public const uint SkyBlockSide = 128, FilterSamples = 32, EnvironmentLevels = 6;
    /// <summary>The most steps the clouds are worked out in, along a ray and from each of those toward the light.</summary>
    internal const int MostCloudSteps = QualityPreset3D.MostSteps, MostCloudLightSteps = 64;
    /// <summary>The probes' sides next to each other in the atlas, whose width their blocks fit in then.</summary>
    private const uint ProbeSidesAcross = 1280;
    /// <summary>The most texels a texture may have down.</summary>
    private const uint MostAtlasHeight = 16384;
    private const uint ImageGroup = 8, MultiscatterDirections = 64, JobStride = 256, MipLevels = 4;
    /// <summary>The sides of the clouds' coverage picture and of the volume their billows are in, how many cells of a cloud's width the coverage picture spans, and how many
    /// of its tiles the wind's offset is kept within so that it never loses precision however long the game runs.</summary>
    private const uint CoverageSide = 256, VolumeSide = 96, VolumeGroup = 4;
    /// <summary>How often the environment is made again when nothing it depends on changed, how many frames it is made on after a
    /// change, and how far the eye's height (in kilometres) may move before that counts as a change.</summary>
    private const int EnvironmentEveryFrames = 8, EnvironmentSettleFrames = 4;
    private const float EnvironmentHeightStep = 0.005f;
    /// <summary>After so many frames it was made on, an environment without clouds is as it will stay: the ground gives back the light of the
    /// sky as the frame before left it, which the second already does.</summary>
    private const int EnvironmentRounds = 12;
    private const double CoverageCells = 8, WindPeriodInTiles = 64;
    /// <summary>How many of the cloud picture's texels round a pixel its clouds read the depth over: the one its filter
    /// reads past its own, and the ring round that one.</summary>
    private const float CloudReachTexels = 3;
    /// <summary>The smallest share of the picture's width and height the clouds are worked out at.</summary>
    private const float LeastCloudResolution = 0.1f;
    /// <summary>How much light a cloud takes from a metre of its thickest part, per metre.</summary>
    private const float CloudExtinction = 0.012f;
    /// <summary>The share of a frame's clouds that replaces the history's, with a history and without.</summary>
    private const float CloudGather = 0.05f, CloudFirstGather = 1;
    /// <summary>The share of it that replaces the history's once the clouds are others, and after how many frames of that nothing is left of
    /// how they were.</summary>
    private const float CloudChangedGather = 0.5f;
    private const int FramesToForgetClouds = 32;
    /// <summary>The side of a block of the clouds' picture, of which a frame marches one texel.</summary>
    private const uint CloudBlock = 2;
    /// <summary>The colour of the night sky's own glow (the upper air's green line mixed with starlight's grey), of a luminance of one.</summary>
    private static readonly Vector3 AirglowColour = new(0.85f, 1.06f, 0.9f);

    /// <summary>The atlas's rows of aerial perspective under the first eye's own: a second eye's, and one that every mirror's picture in turn
    /// writes and reads.</summary>
    public const uint SecondEyeAerial = AerialSide, MirroredAerial = AerialSide * 2;

    private readonly Device _device;
    private readonly uint _aerialTop;
    /// <summary>The first eye's sky, whose lookups, environment and atlas this one reads; none for a sky of its own.</summary>
    private readonly SkyRenderer3D? _leader;
    private readonly Pipeline _transmittance, _multiscatter, _skyView, _aerial, _draw, _capture, _mips, _filter, _cloudCoverage, _cloudVolume, _cloudMarch;
    private readonly Texture _transmittanceLut, _multiscatterLut, _skyViewLut, _coverage, _volume;
    private Texture _ownAtlas, _ownScratch, _atlasInGraph;
    private readonly Texture[] _clouds = new Texture[2];
    private readonly GpuBuffer _uniform;
    private GpuBuffer _jobs;
    private Vector4 _probeLayout;
    private readonly Sampler _linear, _point, _repeat, _smooth, _allRound;
    private readonly NamedPicture3D _moonPicture, _skyPicture;
    /// <summary>Whether the sky is a picture, and whether it is another than the environment was made of.</summary>
    private bool _isPicture, _pictureChanged;
    private SkyBlock _block;
    private SkyBlock _lastAir;
    private AtmosphereModel _model;
    private bool _airChanged = true, _active, _cloudsOn, _cloudShapeMade, _cloudHistory, _cloudsResized;
    private (Vector4 Layer, float Tile, Color Colour, float WindDirection) _lastClouds;
    private int _framesOfClouds;
    private uint _cloudWidth = 1, _cloudHeight = 1;
    private int _cloudNow, _environmentAge = int.MaxValue, _settleFrames;
    /// <summary>Whether the environment is made again for a sky that is another, and not only as every so often.</summary>
    private bool _settles;
    /// <summary>How far the wind had taken the clouds when the environment was last begun to be made again.</summary>
    private Vector2 _environmentWind = new(float.NaN);
    private SkyBlock _lastEnvironment, _lastView;
    /// <summary>The frames the environment was made on since anything it depends on changed, and the eye's height at the last of them.</summary>
    private int _environmentRounds;
    private float _environmentHeight;
    private readonly GraphResource[] _gClouds = new GraphResource[2];
    private readonly int[] _cloudPasses = new int[2];
    private int _coveragePass, _volumePass;
    private GraphResource _gCoverage, _gVolume;
    private float _moonPhase = 1;
    private int _transmittancePass, _multiscatterPass, _skyViewPass, _aerialPass, _capturePass, _mipsPass, _filterPass;
    private GraphResource _gTransmittance, _gMultiscatter, _gSkyView, _gScratch;

    /// <summary>In how many steps along a way the sky's light is gathered.</summary>
    public int Steps { get; set; } = QualityPreset3D.Default.SkySteps;

    /// <summary>Whether the light the atlas has of the sky still changes, though the sky does not.</summary>
    public bool Settling => _active && _settles && _settleFrames > 0;

    /// <summary>Binds the frame's view block and its lighting block (the camera's rays among its numbers) at their uniform slots,
    /// for the passes that march them: set by the renderer that owns it.</summary>
    public Action<CommandList>? BindFrame;

    /// <summary>The frame's depth, for the clouds' pass: set by the renderer that owns it.</summary>
    public Func<Texture>? DepthOf;

    public SkyRenderer3D(Device device, ShaderLibrary3D shaders, ResourceManager resources, SkyRenderer3D? leader = null, uint aerialTop = 0)
    {
        _aerialTop = leader is null ? 0 : aerialTop;
        _device = device;
        _leader = leader;
        (_moonPicture, _skyPicture) = (new NamedPicture3D(device, resources), new NamedPicture3D(device, resources));
        using var halfMade = new HalfMade(this);
        _aerial = shaders.CreateCompute("sky-aerial");
        _cloudMarch = shaders.CreateCompute("cloud-march");
        var (drawShader, _) = shaders.Create("sky-draw");
        _draw = device.MakePipeline(new PipelineSetup
        {
            Shader = drawShader, Attributes = [], Buffers = [], Depth = new DepthState(true, false, Compare.Equal), Cull = Cull.None,
            ColorFormats = [Format.Rgba16Float], DepthFormat = Format.Depth32Float, Label = "sky",
        });
        _linear = device.CreateSampler(Samplers3D.Linear);
        _point = device.CreateSampler(Samplers3D.Nearest);
        _smooth = device.CreateSampler(Samplers3D.Trilinear);
        _allRound = device.CreateSampler(Samplers3D.Trilinear with { WrapU = Wrap.Repeat });
        _repeat = device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Nearest, WrapU = Wrap.Repeat, WrapV = Wrap.Repeat, WrapW = Wrap.Repeat,
        });
        for (var at = 0; at < 2; at++) _clouds[at] = Lookup(1, 1, "3D clouds");
        _uniform = device.CreateBuffer(BufferKind.Uniform, SkyBlock.Size, true, "3D sky");
        if (leader is not null)
        {
            (_coverage, _volume, _transmittanceLut, _multiscatterLut, _skyViewLut) = (leader._coverage, leader._volume, leader._transmittanceLut, leader._multiscatterLut, leader._skyViewLut);
            halfMade.IsWhole();
            return;
        }
        // What only a sky of its own runs: the lookups, the environment and what the clouds are made of.
        _transmittance = shaders.CreateCompute("sky-transmittance");
        _multiscatter = shaders.CreateCompute("sky-multiscatter");
        _skyView = shaders.CreateCompute("sky-view");
        _capture = shaders.CreateCompute("sky-env-capture");
        _mips = shaders.CreateCompute("env-mips");
        _filter = shaders.CreateCompute("env-filter");
        _cloudCoverage = shaders.CreateCompute("cloud-coverage");
        _cloudVolume = shaders.CreateCompute("cloud-volume");
        _coverage = Lookup(CoverageSide, CoverageSide, "3D cloud coverage");
        _volume = device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = VolumeSide, Height = VolumeSide, DepthOrLayers = VolumeSide, Format = Format.Rgba8Unorm, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D cloud billows");
        _transmittanceLut = Lookup(TransmittanceWidth, TransmittanceHeight, "3D sky transmittance");
        _multiscatterLut = Lookup(MultiscatterSide, MultiscatterSide, "3D sky multiple scattering");
        _skyViewLut = Lookup(SkyViewWidth, SkyViewHeight * 2, "3D sky view");
        LayOutProbes(ProbeRenderer3D.UsualSide, ProbeRenderer3D.UsualMost);
        halfMade.IsWhole();
    }

    /// <summary>How many probes of a side the atlas can hold at most.</summary>
    public static uint MostProbes(uint side) => ProbeSidesAcross / side * ((MostAtlasHeight - SkyBlockSide) / side);

    /// <summary>Makes the atlas with room for <paramref name="most"/> probes whose blocks are <paramref name="side"/> across, a power of two from 32 to
    /// 256, under the sky's: empty, so that the sky's part of it is made again too.</summary>
    public void LayOutProbes(uint side, uint most)
    {
        var across = ProbeSidesAcross / side;
        var height = SkyBlockSide + (most + across - 1) / across * side;
        _probeLayout = new Vector4(height, side, across, 0);
        if (!_ownAtlas.IsNone)
        {
            _device.Destroy(_ownAtlas);
            _device.Destroy(_ownScratch);
            _device.Destroy(_jobs);
        }
        _ownAtlas = Lookup(AtlasWidth, height, "3D sky atlas");
        // A block is folded and blurred here before it goes to its place.
        var largest = Math.Max(SkyBlockSide, side);
        _ownScratch = Lookup(largest * 3 / 2, largest, "3D sky environment scratch");
        // Job 0 makes the sky's block; the next ones each a probe slot's, in the order the atlas lays them out.
        _jobs = _device.CreateBuffer(BufferKind.Uniform, JobStride * (1 + most), true, "3D sky jobs");
        Span<Vector4> job = [new Vector4(0, 0, SkyBlockSide, FilterSamples)];
        _device.UpdateBuffer<Vector4>(_jobs, 0, job);
        for (var slot = 0u; slot < most; slot++)
        {
            job[0] = new Vector4(slot % across * (side * 3 / 2), SkyBlockSide + slot / across * side, side, FilterSamples);
            _device.UpdateBuffer<Vector4>(_jobs, (nuint)((1 + slot) * JobStride), job);
        }
        (_cloudShapeMade, _environmentAge, _lastEnvironment) = (false, int.MaxValue, default);
        MakeEnvironmentAgain();
    }

    /// <summary>What the lit passes read the sky, the aerial perspective and the probes from: sky.fxs lays it out.</summary>
    public Texture Atlas => _leader?.Atlas ?? _ownAtlas;
    public GraphResource AtlasResource { get; private set; }
    /// <summary>The scratch map the environment is folded and blurred in, for what makes the same of a probe's capture.</summary>
    public GraphResource ScratchResource => _gScratch;
    internal Texture Scratch => _leader?.Scratch ?? _ownScratch;
    /// <summary>What the sky's drawing reads.</summary>
    public GraphResource SkyViewResource => _gSkyView;
    public GraphResource CloudsResource(int index) => _gClouds[index];
    public GraphResource TransmittanceResource => _gTransmittance;
    /// <summary>The lookups, for the tests.</summary>
    internal Texture TransmittanceLut => _transmittanceLut;
    internal Texture MultiscatterLut => _multiscatterLut;
    internal Texture SkyViewLut => _skyViewLut;
    /// <summary>Whether the world has a sky this frame.</summary>
    public bool Active => _active;

    /// <summary>How far round a pixel of a picture <paramref name="width"/> across, in its pixels, the clouds it shows read
    /// the frame's depth: the texels its filter reads, and the ring round each of those whose depth says whether it is
    /// marched (cloud-march.fxs); none without clouds.</summary>
    public float CloudReach(uint width) => _active && _cloudsOn ? CloudReachTexels * width / _cloudWidth : 0;
    public AtmosphereModel Model => _model;
    internal ref readonly SkyBlock Block => ref _block;

    private Texture Lookup(uint width, uint height, string label) => _device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = Format.Rgba16Float, Usage = Usage.Storage | Usage.Sampled,
    }, label: label);

    /// <summary>Finds the world's sky and the bodies in it, and says what the frame's passes have to make.</summary>
    /// <param name="isForLight">Whether the picture is one that lights things, as a probe's: the sun and the moon, which are lights of their own, are
    /// left out of it, as they are of the environment.</param>
    public void Update(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, long frame, double seconds, uint width, uint height, bool isForLight)
    {
        _cloudsOn = false;
        _active = _isPicture = TryFind(world, out SkyPicture3D pictured) & PictureOf(pictured) is not null;
        if (_isPicture)
        {
            _block = PicturedBlock(pictured, camera, frame, isForLight);
            return;
        }
        _active = TryFind(world, out Sky3D sky);
        if (!_active)
        {
            _environmentAge = int.MaxValue;
            MakeEnvironmentAgain();
            return;
        }
        _model = new AtmosphereModel(sky);
        var moonPicture = MoonPicture(sky.MoonPicture);
        // An eye under the ground is taken as just over it.
        var eyeHeight = camera.Eye.Y + sky.Altitude;
        var eyeRadius = _model.Bottom + MathF.Max(eyeHeight, LeastEyeHeight) / MetresPerKilometre;
        var block = new SkyBlock
        {
            Planet = new Vector4(_model.Bottom, _model.Top, eyeRadius, MathF.Max(sky.AerialRangeKm, 1)),
            Rayleigh = new Vector4(_model.Rayleigh, 1 / AtmosphereModel.RayleighScaleHeight),
            MieScattering = new Vector4(_model.MieScattering, 1 / AtmosphereModel.MieScaleHeight),
            MieExtinction = new Vector4(_model.MieExtinction, _model.MieAnisotropy),
            OzoneAbsorption = new Vector4(_model.Ozone, 0),
            GroundAlbedo = new Vector4(_model.GroundAlbedo, _model.GroundAlbedo, _model.GroundAlbedo, 0),
            Night = new Vector4(AirglowColour * MathF.Max(sky.AirglowNits, 0) * sky.AirglowColor.LinearRgb, MathF.Max(sky.StarBrightness, 0)),
            Galaxy = new Vector4(MathF.Max(sky.MilkyWay, 0), Math.Clamp(sky.StarAmount, 0, Sky3D.MostStars), Steps, 0),
            MilkyWayColour = new Vector4(sky.MilkyWayColor.LinearRgb, 0),
            StarsTurn = StarsTurn(sky),
            StarSeed = (uint)sky.StarSeed,
            CloudColour = new Vector4(sky.CloudColor.LinearRgb, 0),
            Clock = new Vector4((float)(seconds % SecondsPerDay), 0, 0, GroundHeight(camera, sky.Altitude)),
            Flags = SkyBlock.HasSky | (moonPicture is null ? 0 : SkyBlock.MoonPictured),
            Frame = (uint)frame,
            AerialTop = _aerialTop,
        };
        PlanClouds(ref block, sky, seconds, width, height);
        Vector3 sunToward = Vector3.UnitY, moonToward = -Vector3.UnitY;
        var (sunSeen, moonSeen) = (false, false);
        foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<DirectionalLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                ref readonly var light = ref lights[row];
                if (light.Body == CelestialBody3D.None || !transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                var toward = -at.Forward;
                var lux = new Vector4(light.Color.LinearRgb * MathF.Max(light.Illuminance, 0), sky.SunDisc && !isForLight ? 1 : 0);
                var radius = MathF.Max(light.AngularSize, 0) * 0.5f;
                if (light.Body == CelestialBody3D.Sun && !sunSeen)
                {
                    (sunToward, sunSeen) = (toward, true);
                    block.SunToward = new Vector4(toward, radius);
                    block.SunLux = lux;
                }
                else if (light.Body == CelestialBody3D.Moon && !moonSeen)
                {
                    (moonToward, moonSeen) = (toward, true);
                    block.MoonToward = new Vector4(toward, radius);
                    block.MoonLux = new Vector4(new Vector3(lux.X, lux.Y, lux.Z), sky.MoonDisc && !isForLight ? 1 : 0);
                }
            }
        }
        var phased = moonSeen && sunSeen && sky.MoonPhaseFromSun;
        _moonPhase = phased ? MoonPhase.Brightness(sunToward, moonToward) : 1;
        block.MoonDisc = new Vector4(phased ? MoonDisc.MeanShading(sunToward, moonToward) : 0.5f, phased ? 1 : 0, moonPicture?.Width ?? 0, 0);
        block.MoonLux = new Vector4(new Vector3(block.MoonLux.X, block.MoonLux.Y, block.MoonLux.Z) * _moonPhase, block.MoonLux.W);
        _airChanged |= !AirIs(block);
        _block = block;
        _lastAir = block;
    }

    private static bool TryFind<TSky>(GameWorld world, out TSky sky) where TSky : unmanaged
    {
        foreach (var chunk in world.Entities.Query<TSky>())
            if (chunk.Length > 0)
            {
                sky = chunk.Column<TSky>(0)[0];
                return true;
            }
        sky = default;
        return false;
    }

    /// <summary>How high the ground is that nothing below is lit through: just under an eye that is under it.</summary>
    private static float GroundHeight(in CameraView3D camera, float altitude) => camera.Eye.Y + altitude > 0 ? -altitude : camera.Eye.Y - LeastEyeHeight;

    /// <summary>The picture that is the sky, the first eye's for what reads its sky; null where none is named, or it has yet to load.</summary>
    private Picture? PictureOf(in SkyPicture3D sky)
    {
        if (_leader is null) _pictureChanged |= _skyPicture.Follow(sky.Picture);
        return SkyPictureNow.Picture;
    }

    private NamedPicture3D SkyPictureNow => _leader is null ? _skyPicture : _leader.SkyPictureNow;

    private SkyBlock PicturedBlock(in SkyPicture3D sky, in CameraView3D camera, long frame, bool isForLight)
    {
        var luminance = MathF.Max(sky.Luminance, 0);
        return new SkyBlock
        {
            Clock = new Vector4(0, 0, 0, GroundHeight(camera, 0)),
            PictureLight = new Vector4(sky.Tint.LinearRgb * luminance, sky.BrightestLight > 0 ? sky.BrightestLight * luminance : float.MaxValue),
            PictureTurn = new Vector4(MathF.Cos(sky.Turn), MathF.Sin(sky.Turn), SkyPictureNow.Picture!.Width, 0),
            Flags = SkyBlock.HasSky | SkyBlock.IsPicture | (isForLight ? SkyBlock.IsPictureHeld : 0),
            Frame = (uint)frame,
        };
    }

    /// <summary>What reaches the camera of the light of a body of the sky: its colour and its light above the air, as the
    /// air leaves it. White without a sky, and where it is a picture, which has no air.</summary>
    public Vector3 Tint(in DirectionalLight3D light, Vector3 forward)
    {
        if (!_active || _isPicture || light.Body == CelestialBody3D.None) return Vector3.One;
        var eyeRadius = _block.Planet.Z;
        return _model.BodyTransmittance(-forward, MathF.Max(light.AngularSize, 0) * 0.5f, eyeRadius) * (light.Body == CelestialBody3D.Moon ? _moonPhase : 1);
    }

    /// <summary>How finely each <see cref="CloudQuality3D"/> works the clouds out: the picture's side against the frame's, the
    /// steps along a ray and the steps toward the light.</summary>
    internal static (float Scale, float Steps, float LightSteps) Quality(in Sky3D sky) => sky.CloudQuality switch
    {
        CloudQuality3D.Low => (0.5f, 24, 3),
        CloudQuality3D.High => (7f / 8, 64, 6),
        CloudQuality3D.Custom => (Math.Clamp(sky.CloudResolution, LeastCloudResolution, 1), Math.Clamp(sky.CloudSteps, 1, MostCloudSteps), Math.Clamp(sky.CloudLightSteps, 1, MostCloudLightSteps)),
        _ => (2f / 3, 40, 4),
    };

    /// <summary>The moon's picture, the first eye's for what reads its sky.</summary>
    private Picture? MoonPicture(Handle<Picture> named)
    {
        if (_leader is null) _moonPicture.Follow(named);
        return MoonPictures.Picture;
    }

    private NamedPicture3D MoonPictures => _leader is null ? _moonPicture : _leader.MoonPictures;

    /// <summary>The turn from a way in the world to the one among the stars that is there now: back by what the sky has turned.</summary>
    private static Quaternion StarsTurn(in Sky3D sky) => sky.StarTurn == 0 || sky.StarAxis.LengthSquared() < Least.Squared
        ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(sky.StarAxis), -sky.StarTurn);

    private static double Wrapped(double value, double period) => value - Math.Floor(value / period) * period;

    /// <summary>Says what the clouds are this frame in the block: their layer, where the wind has taken them, how they are
    /// marched, and the picture they are marched into (made again when its size changes).</summary>
    private void PlanClouds(ref SkyBlock block, in Sky3D sky, double seconds, uint width, uint height)
    {
        _cloudsOn = sky.CloudCoverage > 0 && sky.CloudDensity > 0 && sky.CloudTop > sky.CloudBottom && width > 0 && height > 0;
        if (!_cloudsOn) return;
        var (scale, steps, lightSteps) = Quality(sky);
        var (pictureWidth, pictureHeight) = (InBlocks(width * scale), InBlocks(height * scale));
        var resized = pictureWidth != _cloudWidth || pictureHeight != _cloudHeight;
        if (resized) ResizeClouds(pictureWidth, pictureHeight);
        else _cloudNow ^= 1;
        var tile = Math.Max(sky.CloudScale, 1) * CoverageCells;
        var travelled = Math.Max(sky.CloudWindSpeed, 0) * seconds;
        var period = tile * WindPeriodInTiles;
        var windX = Wrapped(Math.Cos(sky.CloudWindDirection) * travelled, period);
        var windZ = Wrapped(-Math.Sin(sky.CloudWindDirection) * travelled, period);
        block.CloudLayer = new Vector4(sky.CloudBottom - sky.Altitude, MathF.Max(sky.CloudTop, sky.CloudBottom + 1) - sky.Altitude,
            Math.Clamp(sky.CloudCoverage, 0, 1), MathF.Max(sky.CloudDensity, 0) * CloudExtinction);
        block.CloudWind = new Vector4((float)-windX, (float)-windZ, (float)(1 / tile), Math.Clamp(sky.CloudShadows, 0, 1));
        block.CloudMarch = new Vector4(steps, lightSteps, MathF.Max(sky.CloudDistance, 100), GatherOfClouds(block.CloudLayer, (float)tile, sky, resized));
        block.Clock = block.Clock with { Y = pictureWidth, Z = pictureHeight };
        block.Flags |= SkyBlock.HasClouds;
    }

    /// <summary>How much of a frame's clouds replaces the history's: more for a while after what the clouds are was changed, by a tool or a game.</summary>
    private float GatherOfClouds(Vector4 layer, float tile, in Sky3D sky, bool resized)
    {
        var clouds = (layer, tile, sky.CloudColor, sky.CloudWindDirection);
        _framesOfClouds = clouds == _lastClouds ? Math.Min(_framesOfClouds + 1, FramesToForgetClouds) : 0;
        _lastClouds = clouds;
        if (!_cloudHistory || resized) return CloudFirstGather;
        return _framesOfClouds < FramesToForgetClouds ? CloudChangedGather : CloudGather;
    }

    /// <summary>The next frame gathers its clouds anew: what the last ones hold was seen from elsewhere.</summary>
    public void ForgetFrames() => _cloudHistory = false;

    /// <summary>A side of the clouds' picture, in whole blocks.</summary>
    private static uint InBlocks(float side) => Math.Max((uint)MathF.Round(side / CloudBlock), 1) * CloudBlock;

    private void ResizeClouds(uint width, uint height)
    {
        for (var at = 0; at < 2; at++)
        {
            _device.Destroy(_clouds[at]);
            _clouds[at] = Lookup(width, height, "3D clouds");
        }
        (_cloudWidth, _cloudHeight, _cloudsResized, _cloudHistory) = (width, height, true, false);
    }

    private bool AirIs(in SkyBlock other) =>
        other.Planet.X == _lastAir.Planet.X && other.Planet.Y == _lastAir.Planet.Y && other.Rayleigh == _lastAir.Rayleigh
        && other.MieScattering == _lastAir.MieScattering && other.MieExtinction == _lastAir.MieExtinction && other.OzoneAbsorption == _lastAir.OzoneAbsorption
        && other.GroundAlbedo == _lastAir.GroundAlbedo;

    /// <summary>The passes that make the sky's lookups and aerial perspective, in <paramref name="graph"/>.</summary>
    public void Build(RenderGraph graph)
    {
        _gTransmittance = graph.Import(_transmittanceLut, "sky transmittance", storage: true);
        _gMultiscatter = graph.Import(_multiscatterLut, "sky multiple scattering", storage: true);
        _gSkyView = graph.Import(_skyViewLut, "sky view", storage: true);
        AtlasResource = graph.Import(Atlas, "sky atlas", storage: true);
        _atlasInGraph = Atlas;
        _gScratch = graph.Import(Scratch, "sky environment scratch", storage: true);
        _transmittancePass = graph.AddPass("sky transmittance", Transmittance).Writes(_gTransmittance).Index;
        _multiscatterPass = graph.AddPass("sky multiple scattering", Multiscatter).Reads(_gTransmittance).Writes(_gMultiscatter).Index;
        _skyViewPass = graph.AddPass("sky view", SkyView).Reads(_gTransmittance).Reads(_gMultiscatter).Writes(_gSkyView).Index;
        _aerialPass = graph.AddPass("aerial perspective", Aerial).Reads(_gTransmittance).Reads(_gMultiscatter).Writes(AtlasResource).Index;
        _gCoverage = graph.Import(_coverage, "cloud coverage", storage: true);
        _gVolume = graph.Import(_volume, "cloud billows", storage: true);
        for (var at = 0; at < 2; at++) _gClouds[at] = graph.Import(_clouds[at], $"clouds {at}", storage: true);
        _coveragePass = graph.AddPass("cloud coverage", CloudCoverage).Writes(_gCoverage).Writes(AtlasResource).Index;
        _volumePass = graph.AddPass("cloud billows", CloudVolume).Writes(_gVolume).Index;
        _capturePass = graph.AddPass("sky environment", Capture).Reads(_gSkyView).Reads(_gTransmittance).Reads(AtlasResource).Reads(_gCoverage).Writes(_gScratch).Index;
        _mipsPass = graph.AddPass("sky environment mips", Mips).Writes(_gScratch).Index;
        _filterPass = graph.AddPass("sky environment filter", FilterEnvironment).Reads(_gScratch).Writes(AtlasResource).Index;
    }

    /// <summary>The passes that march the clouds, in <paramref name="graph"/>: after the frame's depth is drawn, which says where
    /// there is sky to march them for, and before the sky is drawn.</summary>
    public void BuildClouds(RenderGraph graph, GraphResource depth)
    {
        for (var at = 0; at < 2; at++)
        {
            var written = at;
            _cloudPasses[at] = graph.AddPass("clouds", list => CloudMarch(list, written))
                .Reads(_gSkyView).Reads(_gTransmittance).Reads(AtlasResource).Reads(_gCoverage).Reads(_gVolume).Reads(_gClouds[at ^ 1]).Reads(depth).Writes(_gClouds[at]).Index;
        }
    }

    /// <summary>Turns the passes on for a frame: the air's lookups only when the air changed, the sky view's when what it shows did, the
    /// environment's when that did or when it is time to follow the clouds; for a second eye only its aerial perspective and its clouds.</summary>
    public void Enable(RenderGraph graph)
    {
        var leads = _leader is null;
        var hasAir = _active && !_isPicture;
        if (_atlasInGraph != Atlas)
        {
            graph.Replace(AtlasResource, Atlas);
            graph.Replace(_gScratch, Scratch);
            _atlasInGraph = Atlas;
        }
        graph.SetEnabled(_transmittancePass, leads && hasAir && _airChanged);
        graph.SetEnabled(_multiscatterPass, leads && hasAir && _airChanged);
        var viewChanged = leads && hasAir && (_airChanged || !ViewIs(_block));
        if (viewChanged) _lastView = _block;
        graph.SetEnabled(_skyViewPass, viewChanged);
        graph.SetEnabled(_aerialPass, hasAir);
        if (_cloudsResized)
        {
            for (var at = 0; at < 2; at++) graph.Replace(_gClouds[at], _clouds[at]);
            _cloudsResized = false;
        }
        var makesShape = leads && _active && _cloudsOn && !_cloudShapeMade;
        graph.SetEnabled(_coveragePass, makesShape);
        graph.SetEnabled(_volumePass, makesShape);
        for (var at = 0; at < 2; at++) graph.SetEnabled(_cloudPasses[at], _active && _cloudsOn && at == _cloudNow);
        if (_active && _cloudsOn) _cloudShapeMade = true;
        _cloudHistory = _active && _cloudsOn;
        var environment = leads && _active && RefreshEnvironment();
        graph.SetEnabled(_capturePass, environment);
        graph.SetEnabled(_mipsPass, environment);
        graph.SetEnabled(_filterPass, environment);
        if (hasAir) _airChanged = false;
    }

    /// <summary>Whether the environment map is made again this frame: when the air, the bodies, the eye's height or the clouds changed
    /// (and for a few frames after, as the ground's bounce of the sky settles), and every so often to follow the wind and the eye's
    /// smaller steps up and down: under a clear sky no more once it is as it will stay.</summary>
    private bool RefreshEnvironment()
    {
        var changed = (_isPicture ? _pictureChanged : _airChanged) || !EnvironmentIs(_block);
        _pictureChanged = false;
        if (changed || _environmentAge >= EnvironmentEveryFrames)
        {
            var wind = new Vector2(_block.CloudWind.X, _block.CloudWind.Y);
            _settles = changed || wind != _environmentWind;
            (_settleFrames, _environmentWind) = (EnvironmentSettleFrames, wind);
        }
        if (changed) _lastEnvironment = _block;
        if (changed || _block.Planet.Z != _environmentHeight) MakeEnvironmentAgain();
        else if (!_cloudsOn && _environmentRounds >= EnvironmentRounds) _settleFrames = 0;
        if (_settleFrames <= 0)
        {
            _environmentAge++;
            return false;
        }
        (_settleFrames, _environmentAge) = (_settleFrames - 1, 0);
        (_environmentRounds, _environmentHeight) = (_environmentRounds + 1, _block.Planet.Z);
        return true;
    }

    /// <summary>The environment is made as often again as it takes to settle, though nothing it depends on changed.</summary>
    internal void MakeEnvironmentAgain() => _environmentRounds = 0;

    /// <summary>Whether all the sky-view lookup is made from, but the air, is as it was when it was made.</summary>
    private bool ViewIs(in SkyBlock other) =>
        other.Planet.Z == _lastView.Planet.Z && other.SunToward == _lastView.SunToward && other.SunLux == _lastView.SunLux
        && other.MoonToward == _lastView.MoonToward && other.MoonLux == _lastView.MoonLux && other.Galaxy.Z == _lastView.Galaxy.Z;

    private bool EnvironmentIs(in SkyBlock other) =>
        other.SunToward == _lastEnvironment.SunToward && other.SunLux == _lastEnvironment.SunLux && other.MoonToward == _lastEnvironment.MoonToward
        && other.MoonLux == _lastEnvironment.MoonLux && other.Night == _lastEnvironment.Night && other.Galaxy == _lastEnvironment.Galaxy
        && MathF.Abs(other.Planet.Z - _lastEnvironment.Planet.Z) < EnvironmentHeightStep && other.Flags == _lastEnvironment.Flags
        && other.CloudLayer == _lastEnvironment.CloudLayer && other.CloudWind.Z == _lastEnvironment.CloudWind.Z && other.CloudWind.W == _lastEnvironment.CloudWind.W
        && other.CloudColour == _lastEnvironment.CloudColour && other.PictureLight == _lastEnvironment.PictureLight
        && other.PictureTurn == _lastEnvironment.PictureTurn;

    /// <summary>The sky's numbers to the GPU: before the frame's passes run.</summary>
    public void Upload()
    {
        var block = _block with { ProbeLayout = _leader?._probeLayout ?? _probeLayout };
        _device.UpdateBuffer<SkyBlock>(_uniform, 0, MemoryMarshal.CreateReadOnlySpan(ref block, 1));
    }

    /// <summary>What the lit passes read of the sky, at uniform slot 5 and texture slot 0.</summary>
    public void Bind(CommandList list)
    {
        list.SetUniformBuffer(UniformSlot, _uniform, 0, SkyBlock.Size);
        list.SetTexture(AtlasSlot, Atlas, _linear);
    }

    /// <summary>Draws the sky, over a pass's pixels nothing was drawn on: the caller has begun the pass and bound the view and
    /// the lighting.</summary>
    public void Draw(CommandList list)
    {
        list.SetPipeline(_draw);
        BindUniform(list);
        list.SetTexture(0, _skyViewLut, _linear);
        list.SetTexture(1, _transmittanceLut, _linear);
        list.SetTexture(2, Atlas, _linear);
        list.SetTexture(3, _clouds[_cloudNow], _linear);
        list.SetTexture(4, MoonPictures.TextureOr(_transmittanceLut), _smooth);
        list.SetTexture(5, SkyPictureNow.TextureOr(_transmittanceLut), _allRound);
        list.Draw(3);
    }

    private void BindUniform(CommandList list) => list.SetUniformBuffer(UniformSlot, _uniform, 0, SkyBlock.Size);

    private void Transmittance(CommandList list)
    {
        list.SetPipeline(_transmittance);
        BindUniform(list);
        list.SetStorageTexture(0, _transmittanceLut);
        list.Dispatch(TransmittanceWidth / ImageGroup, TransmittanceHeight / ImageGroup);
    }

    private void Multiscatter(CommandList list)
    {
        list.SetPipeline(_multiscatter);
        BindUniform(list);
        list.SetTexture(0, _transmittanceLut, _linear);
        list.SetTexture(1, _transmittanceLut, _linear);
        list.SetStorageTexture(0, _multiscatterLut);
        list.Dispatch(MultiscatterSide, MultiscatterSide);
    }

    private void SkyView(CommandList list)
    {
        list.SetPipeline(_skyView);
        BindUniform(list);
        list.SetTexture(0, _transmittanceLut, _linear);
        list.SetTexture(1, _multiscatterLut, _linear);
        list.SetStorageTexture(0, _skyViewLut);
        list.Dispatch(SkyViewWidth / ImageGroup, SkyViewHeight * 2 / ImageGroup);
    }

    private void Aerial(CommandList list)
    {
        list.SetPipeline(_aerial);
        BindFrame!(list);
        BindUniform(list);
        list.SetTexture(0, _transmittanceLut, _linear);
        list.SetTexture(1, _multiscatterLut, _linear);
        list.SetStorageTexture(0, Atlas);
        list.Dispatch(AerialSide / ImageGroup, AerialSide / ImageGroup);
    }

    private void Capture(CommandList list)
    {
        list.SetPipeline(_capture);
        BindFrame!(list);
        BindUniform(list);
        list.SetTexture(0, _skyViewLut, _linear);
        list.SetTexture(1, _transmittanceLut, _linear);
        list.SetTexture(2, Atlas, _linear);
        list.SetTexture(3, _coverage, _repeat);
        list.SetTexture(4, SkyPictureNow.TextureOr(_transmittanceLut), _allRound);
        list.SetStorageTexture(0, _ownScratch);
        list.Dispatch(SkyBlockSide / ImageGroup, SkyBlockSide / ImageGroup);
    }

    private void CloudCoverage(CommandList list)
    {
        list.SetPipeline(_cloudCoverage);
        BindUniform(list);
        list.SetStorageTexture(0, _coverage);
        list.SetStorageTexture(1, Atlas);
        list.Dispatch(CoverageSide / ImageGroup, CoverageSide / ImageGroup);
    }

    private void CloudVolume(CommandList list)
    {
        const uint Groups = VolumeSide / VolumeGroup;
        list.SetPipeline(_cloudVolume);
        list.SetStorageTexture(0, _volume);
        list.Dispatch(Groups, Groups, Groups);
    }

    /// <summary>Marches the clouds into picture <paramref name="written"/>, gathering them with the other's.</summary>
    private void CloudMarch(CommandList list, int written)
    {
        list.SetPipeline(_cloudMarch);
        BindFrame!(list);
        BindUniform(list);
        list.SetTexture(0, _skyViewLut, _linear);
        list.SetTexture(1, _transmittanceLut, _linear);
        list.SetTexture(2, Atlas, _linear);
        list.SetTexture(3, _coverage, _repeat);
        list.SetTexture(4, _clouds[written ^ 1], _linear);
        list.SetTexture(5, DepthOf!(), _point);
        list.SetTexture(6, _volume, _repeat);
        list.SetStorageTexture(0, _clouds[written]);
        list.Dispatch(ThreadGroups.For(_cloudWidth / CloudBlock, ImageGroup), ThreadGroups.For(_cloudHeight / CloudBlock, ImageGroup));
    }

    private void Mips(CommandList list) => MipsOf(list, 0, SkyBlockSide);

    private void FilterEnvironment(CommandList list) => FilterInto(list, 0, SkyBlockSide, Atlas);

    /// <summary>The scratch map's level 0 averaged down to its levels 1 to 4, for the job at <paramref name="job"/> (a slot of
    /// the jobs buffer) whose level 0 is <paramref name="side"/> across.</summary>
    internal void MipsOf(CommandList list, uint job, uint side)
    {
        list.SetPipeline(_mips);
        list.SetUniformBuffer(1, _jobs, job * JobStride, JobStride);
        list.SetStorageTexture(0, _ownScratch);
        list.Dispatch(side / 2 / ImageGroup, side / 2 / ImageGroup, MipLevels);
    }

    /// <summary>The scratch map filtered into <paramref name="target"/>'s block of the job: its roughness levels and its irradiance.</summary>
    internal void FilterInto(CommandList list, uint job, uint side, Texture target)
    {
        list.SetPipeline(_filter);
        list.SetUniformBuffer(1, _jobs, job * JobStride, JobStride);
        list.SetTexture(0, _ownScratch, _linear);
        list.SetStorageTexture(0, target);
        list.Dispatch(side / ImageGroup, side / ImageGroup, EnvironmentLevels);
    }

    public void Dispose()
    {
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_aerial, _draw, _cloudMarch]) _device.Destroy(pipeline);
        foreach (var texture in _clouds) _device.Destroy(texture);
        _device.Destroy(_uniform);
        if (_leader is null)
        {
            foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_transmittance, _multiscatter, _skyView, _capture, _mips, _filter, _cloudCoverage, _cloudVolume]) _device.Destroy(pipeline);
            foreach (var texture in (ReadOnlySpan<Texture>)[_transmittanceLut, _multiscatterLut, _skyViewLut, _ownAtlas, _ownScratch, _coverage, _volume]) _device.Destroy(texture);
            _device.Destroy(_jobs);
        }
        _device.Destroy(_linear);
        _device.Destroy(_point);
        _device.Destroy(_repeat);
        _device.Destroy(_smooth);
        _device.Destroy(_allRound);
        _moonPicture.Dispose();
        _skyPicture.Dispose();
    }
}
