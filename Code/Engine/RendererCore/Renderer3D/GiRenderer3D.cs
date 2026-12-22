// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Rhi;
using Uuid = Fluxion.Id.Uuid;

namespace Fluxion.Renderer3D;

[InlineArray(4)] internal struct GiVectors4 { private Vector4 _first; }
[InlineArray(8)] internal struct GiVectors8 { private Vector4 _first; }
[InlineArray(3)] internal struct GiVectors3 { private Vector4 _first; }
[InlineArray(4)] internal struct GiWordRows { private GiWords _first; }

[StructLayout(LayoutKind.Sequential)]
internal record struct GiWords(uint X, uint Y, uint Z, uint W);

/// <summary>The light from everywhere's uniform block, as gi-block.fxs lays it out at slot 7.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GiBlock
{
    public const int Size = 928;

    public Vector4 AtlasSize, Settings;
    public GiVectors4 ProbeCascades;
    public Vector4 ProbeGrid, ProbePlaces, ProbeRows, ProbeSettings;
    public GiWords ProbeUpdate;
    public GiVectors4 FieldCascades;
    public Vector4 FieldGrid, FieldAtlas, ScreenPlaces, ScreenSize, ScreenSettings, Lightmap, LightmapSettings;
    public GiVectors8 VolumeCorners, VolumeCounts, VolumeSettings;
    public GiVectors3 RayTurn;
    public GiWordRows Lights;
    public Vector4 Eye, ScreenTrace, StirLow, StirHigh;
    public uint Flags, Frame, VolumeCount, LightCount;
}

/// <summary>What gi-block.fxs's gi_flags says the frame has.</summary>
[Flags]
internal enum GiFlags : uint
{
    None = 0,
    Probes = 1,
    Screen = 2,
    Reflections = 4,
    Lightmap = 8,
    Volumes = 16,
    Bounces = 32,
    Field = 64,
    EveryProbe = 128,
}

/// <summary>The light from everywhere of the world's <see cref="GlobalIllumination3D"/>, kept for the frames of a
/// <see cref="SceneRenderer3D"/>: the distance fields (<see cref="DistanceFields3D"/>), the probes traced through them
/// (<see cref="ProbeGi3D"/>), and the GI atlas the lit passes read at texture 8, with its block at uniform 7. Light in
/// the atlas is kept in units of <see cref="AtlasUnit"/> nits, so a half float holds a sunlit wall and a candle's
/// corner alike.</summary>
internal sealed class GiRenderer3D : IDisposable
{
    /// <summary>The nearest together probes may stand, in metres, and the most of its light a probe may keep each turn.</summary>
    private const float LeastSpacing = 0.05f, MostHysteresis = 0.995f;
    /// <summary>The side of the copying passes' groups, in texels.</summary>
    private const int ImageGroup = 8;
    public const uint AtlasSlot = 8, UniformSlot = 7;
    /// <summary>Nits a unit of the atlas is.</summary>
    public const float AtlasUnit = 16;
    /// <summary>The brightest a ray's light is let be, in nits: what keeps a small bright thing from speckling the probes.</summary>
    public const float MostRayNits = 64000;
    /// <summary>The most lights beside the suns that light what a probe's ray meets: the brightest near the camera.</summary>
    public const int MostHitLights = 16;
    private const float FieldVoxelsPerSpacing = 8, StopVoxels = 0.2f, MostSteps = 96;
    private const float NormalBias = 0.15f, ViewBias = 0.6f, VisibilityReach = 2, EdgeProbes = 1;

    private readonly Device _device;
    /// <summary>The block as the world's own camera reads it, and as another one does, to which the light found on the
    /// screen means nothing.</summary>
    private readonly GpuBuffer _uniform, _elsewhere;
    private readonly Sampler _linear, _point;
    private GiBlock _block;
    private int _unsettled;
    /// <summary>Whether the probes were lit while meshes' fields were still being made: what they saw through walls not
    /// yet in the field would linger, a bounce at a time, so once it is whole they are forgotten.</summary>
    private bool _litBeforeFields;
    /// <summary>The most frames the probes wait for the distance field to be whole.</summary>
    private const int MostFramesWaited = 30;
    private GraphResource _gAtlas, _gEarlier;
    /// <summary>The atlas from before the screen's size changed it, until its probes are copied into the new one; and a
    /// texel that stands for it when there is none.</summary>
    private Texture _earlier;
    private readonly Texture _noEarlier;
    private readonly Pipeline _copy;
    private int _copyPass;
    private bool _copying, _copied;
    private readonly ResourceManager _resources;
    private readonly Pipeline _lightmapCopy;
    /// <summary>The world's lightmap, its three planes one under another as uploaded, and its instances' places by
    /// their entities' ids.</summary>
    private Lightmap3D? _lightmap;
    private Texture _lightmapPlanes;
    private readonly Dictionary<Uuid, Vector4> _lightmapPlaces = [];
    private IReadOnlyDictionary<Uuid, Vector4>? _placesGiven;
    private float _lightmapEnergy;
    private GraphResource _gLightmapPlanes;
    private int _lightmapPass;
    /// <summary>Whether the lightmap's planes are put in the atlas this frame: it is new, or the atlas is.</summary>
    private bool _lightmapCopying;
    private readonly ProbeStir3D _stir = new();
    private readonly int[] _hitLights = new int[MostHitLights];
    private readonly float[] _hitScores = new float[MostHitLights];

    public GiRenderer3D(Device device, ShaderLibrary3D shaders, ResourceManager resources, bool bindless)
    {
        (_device, _resources) = (device, resources);
        _lightmapCopy = shaders.CreateCompute("gi-lightmap-copy");
        Fields = new DistanceFields3D(device, shaders);
        Probes = new ProbeGi3D(device, shaders, bindless);
        Screen = new ScreenGi3D(device, shaders, bindless);
        Baker = new LightmapBaker3D(device, shaders, bindless);
        _copy = shaders.CreateCompute("gi-atlas-copy");
        _noEarlier = _lightmapPlanes = device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Sampled }, new byte[8], "3D GI no atlas");
        _uniform = device.CreateBuffer(BufferKind.Uniform, GiBlock.Size, true, "3D global illumination");
        _elsewhere = device.CreateBuffer(BufferKind.Uniform, GiBlock.Size, true, "3D global illumination elsewhere");
        _linear = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp });
        _point = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest });
        AtlasWidth = ProbeGi3D.Width;
        AtlasHeight = ProbeGi3D.Height + Screen.AtlasHeight;
        Atlas = MakeAtlas();
        Fields.BindBlock = Probes.BindBlock = Screen.BindBlock = Baker.BindBlock = BindBlock;
        UploadBlock();
    }

    public DistanceFields3D Fields { get; }
    public ProbeGi3D Probes { get; }
    public ScreenGi3D Screen { get; }
    public LightmapBaker3D Baker { get; }
    public Texture Atlas { get; private set; }
    public int AtlasWidth { get; private set; }
    public int AtlasHeight { get; private set; }
    /// <summary>Whether the world has a <see cref="GlobalIllumination3D"/> this frame.</summary>
    public bool Active { get; private set; }
    public GlobalIllumination3D Settings { get; private set; }
    public GraphResource AtlasResource => _gAtlas;
    /// <summary>The lights beside the suns a probe's ray is lit by this frame, for the tests.</summary>
    internal uint HitLightCount => _block.LightCount;
    /// <summary>Where the light changed of late, for the tests to look into.</summary>
    internal ProbeStir3D Stir => _stir;

    /// <summary>For the probes' and reflections' shading passes: binds what the lit passes bind for the lights, the
    /// materials and the sky; the atlas, which what a ray met is lit by for the bounces after the first, beside it; and
    /// where the probes read where a ray ended in the open are marked.</summary>
    public Action<CommandList>? BindShading
    {
        get => _bindShading;
        set
        {
            _bindShading = value;
            Probes.BindShading = Screen.BindShading = Baker.BindShading = list =>
            {
                value?.Invoke(list);
                list.SetTexture(AtlasSlot, Atlas, _linear);
                list.SetStorageBuffer(ProbeGi3D.ReadSlot, Probes.ReadMarks);
            };
        }
    }
    private Action<CommandList>? _bindShading;

    /// <summary>Whether the frame's screen passes run: the light from nearby, and the reflections.</summary>
    /// <summary>Whether the screen may add its light from nearby and trace its reflections where the world's GI asks
    /// for them: the quality presets turn them off where the GPU has no time for them.</summary>
    public bool ScreenLightAllowed { get; set; } = true;
    public bool ScreenReflectionsAllowed { get; set; } = true;

    public bool ScreenLight { get; private set; }
    public bool ScreenReflections { get; private set; }

    /// <summary>Makes the screen's textures for a picture <paramref name="width"/> by <paramref name="height"/>, and
    /// the atlas again where they no longer fit it, the probes' part copied over the next frame.</summary>
    public void Resize(int width, int height)
    {
        Screen.Resize(width, height);
        FitAtlas();
    }

    /// <summary>Makes the atlas again where the probes, the screen's pictures and the lightmap no longer fit it.</summary>
    private void FitAtlas()
    {
        var (lightmapWidth, lightmapHeight) = _lightmap is { } lightmap ? (lightmap.Width, lightmap.Height * Lightmap3D.Planes) : (0, 0);
        var (atlasWidth, atlasHeight) = (Math.Max(Math.Max(ProbeGi3D.Width, Screen.AtlasWidth), lightmapWidth), ProbeGi3D.Height + Screen.AtlasHeight + lightmapHeight);
        if (atlasWidth == AtlasWidth && atlasHeight == AtlasHeight) return;
        (AtlasWidth, AtlasHeight) = (atlasWidth, atlasHeight);
        // Resized again after the copy, the frame before: the one between holds the probes, and the first goes.
        if (_copied)
        {
            _device.Destroy(_earlier);
            (_earlier, _copied) = (default, false);
        }
        // Resized again before the copy: the first atlas still holds the probes, the one between nothing.
        if (_earlier.IsNone) _earlier = Atlas;
        else _device.Destroy(Atlas);
        Atlas = MakeAtlas();
        _copying = true;
        _lightmapCopying = _lightmap is not null;
    }

    /// <summary>Finds the world's lightmap, the first <see cref="LightmapGI"/>'s with its data, and readies its planes
    /// for the atlas. Returns where its instances' lightmap UVs go, by their entities' ids, or null for none: the same
    /// dictionary while the lightmap is the same.</summary>
    public IReadOnlyDictionary<Uuid, Vector4>? FindLightmap(GameWorld world)
    {
        Lightmap3D? found = null;
        _lightmapEnergy = 0;
        foreach (var chunk in world.Entities.Query<LightmapGI>())
        {
            foreach (ref readonly var settings in chunk.Column<LightmapGI>(0))
                if (!settings.Data.IsNone && _resources.Get(settings.Data) is { } data)
                {
                    (found, _lightmapEnergy) = (data, MathF.Max(settings.Energy, 0));
                    break;
                }
            if (found is not null) break;
        }
        if (ReferenceEquals(found, _lightmap)) return _placesGiven;
        if (_lightmap is not null) _device.Destroy(_lightmapPlanes);
        _lightmap = found;
        _lightmapPlanes = _noEarlier;
        _lightmapPlaces.Clear();
        _placesGiven = null;
        if (found is not null)
        {
            _lightmapPlanes = _device.CreateTexture(new TextureDesc
            {
                Width = (uint)found.Width, Height = (uint)(found.Height * Lightmap3D.Planes), Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Sampled,
            }, MemoryMarshal.AsBytes(found.Coefficients.AsSpan()), "3D lightmap");
            foreach (var place in found.Places) _lightmapPlaces[place.Entity] = new Vector4(place.Scale, place.Offset.X, place.Offset.Y);
            // A new dictionary each time, so the scene sees that the places changed.
            _placesGiven = new Dictionary<Uuid, Vector4>(_lightmapPlaces);
            _lightmapCopying = true;
        }
        _lightmapChanged = true;
        FitAtlas();
        return _placesGiven;
    }

    private bool _lightmapChanged;

    private Texture MakeAtlas() =>
        // Nought to begin with: a probe not yet lit weighs nothing.
        _device.CreateTexture(new TextureDesc
        {
            Width = (uint)AtlasWidth, Height = (uint)AtlasHeight, Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Sampled | Usage.Storage,
        }, new byte[AtlasWidth * AtlasHeight * 8], "3D GI atlas");

    /// <summary>Reads the world's settings and readies the frame's fields, probes and block round
    /// <paramref name="eye"/>, the screen's passes left out where <paramref name="noScreen"/>. Returns whether a texture
    /// or buffer the graph holds was made again.</summary>
    public bool Update(GameWorld world, GpuScene scene, GeometryPool pool, MaterialTable materials, LightList lights, Vector3 eye, bool noScreen, uint frame)
    {
        var remade = false;
        if (_copied)
        {
            _device.Destroy(_earlier);
            _earlier = default;
            _copied = false;
            remade = true;
        }
        remade |= _lightmapChanged;
        Active = false;
        ScreenLight = ScreenReflections = false;
        foreach (var chunk in world.Entities.Query<GlobalIllumination3D>())
            if (chunk.Length > 0)
            {
                Settings = chunk.Column<GlobalIllumination3D>(0)[0];
                Active = true;
                break;
            }
        if (!Active)
        {
            // The lit passes still read the block: its flags say there is nothing, or only the lightmap.
            var only = _lightmap is not null ? GiFlags.Lightmap : 0;
            if (_block.Flags != (uint)only || _lightmapChanged || (_lightmap is not null && _block.Lightmap != LightmapPlace()))
            {
                _block = default;
                _block.AtlasSize = new Vector4(AtlasWidth, AtlasHeight, 1f / AtlasWidth, 1f / AtlasHeight);
                FillLightmap();
                _block.Flags = (uint)only;
                UploadBlock();
            }
            _lightmapChanged = false;
            return remade | Baker.Update(ready: false);
        }
        var settings = Settings;
        var spacing = MathF.Max(settings.ProbeSpacing, LeastSpacing);
        remade |= Fields.Update(scene, pool, materials, eye, spacing / FieldVoxelsPerSpacing);
        Probes.Update(eye, spacing, Fields.LeftOut, NormalBias);
        _block = default;
        _block.AtlasSize = new Vector4(AtlasWidth, AtlasHeight, 1f / AtlasWidth, 1f / AtlasHeight);
        var hysteresis = Math.Clamp(settings.Hysteresis, 0, MostHysteresis);
        _block.Settings = new Vector4(MathF.Max(settings.Intensity, 0), AtlasUnit, MostRayNits / AtlasUnit, hysteresis);
        _stir.Update(world, Fields);
        _stir.Fill(ref _block, hysteresis);
        Probes.Fill(ref _block, 0, NormalBias, ViewBias, VisibilityReach, EdgeProbes);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) _block.FieldCascades[cascade] = Fields.CascadeCorner(cascade);
        _block.FieldGrid = new Vector4(DistanceFields3D.Side, DistanceFields3D.Cascades, StopVoxels, MostSteps);
        _block.FieldAtlas = Fields.AtlasScale;
        TurnRays(frame);
        _block.Eye = new Vector4(eye, 1);
        Screen.Fill(ref _block, ProbeGi3D.Height, settings);
        ChooseHitLights(lights, eye);
        var flags = GiFlags.Probes | GiFlags.Field;
        if (settings.Bounce) flags |= GiFlags.Bounces;
        // The screen's passes take the view as a perspective camera's, and a picture no other view of the frame shares.
        ScreenLight = settings.ScreenSpace && ScreenLightAllowed && !noScreen;
        ScreenReflections = settings.Reflections && ScreenReflectionsAllowed && !noScreen;
        if (ScreenLight) flags |= GiFlags.Screen;
        if (ScreenReflections) flags |= GiFlags.Reflections;
        if (_lightmap is not null) flags |= GiFlags.Lightmap;
        // A bake reads the probes where its rays end, and keeps what it read: every probe is lit while it runs.
        if (Baker.Baking) flags |= GiFlags.EveryProbe;
        FillLightmap();
        _lightmapChanged = false;
        _block.Flags = (uint)flags;
        _block.Frame = frame;
        UploadBlock();
        return remade | Baker.Update(ready: Fields.Pending == 0 && Fields.Waiting == 0);
    }

    /// <summary>Starts baking the world's lightmap with <paramref name="settings"/>: the frames drawn after take it
    /// further while the world has a <see cref="GlobalIllumination3D"/>, whose field and probes it is lit through.</summary>
    public LightmapBake3D BakeLightmap(GameWorld world, LightmapGI settings) => Baker.Start(world, _resources, settings);

    /// <summary>A turn of the probes' rays for the frame, its axis and angle from the frame's number, the same each run.</summary>
    private void TurnRays(uint frame)
    {
        var random = new XorShift(frame);
        var rise = random.Next() * 2 - 1;
        var around = random.Next() * MathF.Tau;
        var across = MathF.Sqrt(MathF.Max(1 - rise * rise, 0));
        var axis = new Vector3(across * MathF.Cos(around), rise, across * MathF.Sin(around));
        var turn = Matrix4x4.CreateFromAxisAngle(axis, random.Next() * MathF.Tau);
        _block.RayTurn[0] = new Vector4(turn.M11, turn.M21, turn.M31, 0);
        _block.RayTurn[1] = new Vector4(turn.M12, turn.M22, turn.M32, 0);
        _block.RayTurn[2] = new Vector4(turn.M13, turn.M23, turn.M33, 0);
    }

    /// <summary>The brightest lights near the eye beside the suns, by their light over their distance squared: those a
    /// probe's ray is lit by where it meets something.</summary>
    private void ChooseHitLights(LightList lights, Vector3 eye)
    {
        var count = 0;
        var far = Fields.VoxelOf(DistanceFields3D.Cascades - 1) * DistanceFields3D.Side * 0.5f;
        for (var index = lights.DirectionalCount; index < lights.DirectionalCount + lights.BinnedCount; index++)
        {
            ReadOnlySpan<float> record = lights.Uploaded(index);
            var kind = (uint)(record.Get(LightTexel.Way).W + 0.5f);
            if (kind > LightList.KindTube) continue;
            var placed = record.Get(LightTexel.Place);
            var (place, reach) = (placed.AsVector3(), placed.W);
            var distance = Vector3.Distance(place, eye);
            if (distance - reach > far) continue;
            var strength = Color.Luminance(record.Get(LightTexel.Color).AsVector3());
            if (kind >= LightList.KindRectangle)
                strength *= 4 * record.Get(LightTexel.Right).AsVector3().Length() * record.Get(LightTexel.Up).AsVector3().Length();
            var past = MathF.Max(distance - reach * 0.5f, 1);
            var score = strength / (past * past);
            if (score <= 0) continue;
            int at;
            if (count < MostHitLights) at = count++;
            else if (score > _hitScores[MostHitLights - 1]) at = MostHitLights - 1;
            else continue;
            _hitScores[at] = score;
            _hitLights[at] = index;
            // Kept brightest first.
            for (; at > 0 && _hitScores[at] > _hitScores[at - 1]; at--)
            {
                (_hitScores[at], _hitScores[at - 1]) = (_hitScores[at - 1], _hitScores[at]);
                (_hitLights[at], _hitLights[at - 1]) = (_hitLights[at - 1], _hitLights[at]);
            }
        }
        for (var at = 0; at < count; at++)
        {
            ref var words = ref _block.Lights[at / 4];
            switch (at % 4)
            {
                case 0: words.X = (uint)_hitLights[at]; break;
                case 1: words.Y = (uint)_hitLights[at]; break;
                case 2: words.Z = (uint)_hitLights[at]; break;
                default: words.W = (uint)_hitLights[at]; break;
            }
        }
        _block.LightCount = (uint)count;
    }

    /// <summary>Where the lightmap's first plane is in the atlas, under the probes and the screen's pictures, and its
    /// size.</summary>
    private Vector4 LightmapPlace() =>
        _lightmap is { } lightmap ? new Vector4(0, ProbeGi3D.Height + Screen.AtlasHeight, lightmap.Width, lightmap.Height) : default;

    private void FillLightmap()
    {
        _block.Lightmap = LightmapPlace();
        _block.LightmapSettings = new Vector4(_lightmapEnergy, 0, 0, 0);
    }

    /// <summary>The fields' and probes' passes; the probes' rays read the sky's atlas, <paramref name="skyAtlas"/>.</summary>
    public void Build(RenderGraph graph, GraphResource skyAtlas)
    {
        _skyAtlas = skyAtlas;
        _gAtlas = graph.Import(Atlas, "GI atlas", storage: true);
        _gEarlier = graph.Import(_earlier.IsNone ? _noEarlier : _earlier, "GI atlas before", storage: false);
        _copyPass = graph.AddPass("keep the probes over a resize", CopyProbes).Reads(_gEarlier).Writes(_gAtlas).Index;
        _gLightmapPlanes = graph.Import(_lightmapPlanes, "lightmap planes", storage: false);
        _lightmapPass = graph.AddPass("put the lightmap in the GI atlas", CopyLightmap).Reads(_gLightmapPlanes).Writes(_gAtlas).Index;
        Fields.Build(graph);
        Probes.Build(graph, _gAtlas, Fields, skyAtlas);
        Baker.Build(graph, Fields, _gAtlas, skyAtlas, Probes.ReadResource);
    }

    private GraphResource _skyAtlas;

    /// <summary>The screen's passes, where the frame's depth is drawn and before it is shaded.</summary>
    public void BuildScreen(RenderGraph graph, in ScreenInputs3D frame) => Screen.Build(graph, frame, _gAtlas, Fields, _skyAtlas, Probes.ReadResource);

    private void CopyProbes(CommandList list)
    {
        list.SetPipeline(_copy);
        list.SetTexture(0, _earlier, _point);
        list.SetStorageTexture(0, Atlas);
        list.Dispatch((uint)ThreadGroups.For(ProbeGi3D.Width, ImageGroup), (uint)ThreadGroups.For(ProbeGi3D.Height, ImageGroup));
    }

    private void CopyLightmap(CommandList list)
    {
        if (_lightmap is not { } lightmap) return;
        list.SetPipeline(_lightmapCopy);
        BindBlock(list);
        list.SetTexture(0, _lightmapPlanes, _point);
        list.SetStorageTexture(0, Atlas);
        list.Dispatch((uint)ThreadGroups.For(lightmap.Width, ImageGroup), (uint)ThreadGroups.For(lightmap.Height * Lightmap3D.Planes, ImageGroup));
    }

    /// <summary>The textures and buffers made again this frame, put in the graph in place of the old.</summary>
    public void Reimport(RenderGraph graph)
    {
        Fields.Reimport(graph);
        Screen.Reimport(graph);
        Baker.Reimport(graph);
        graph.Replace(_gAtlas, Atlas);
        graph.Replace(_gEarlier, _earlier.IsNone ? _noEarlier : _earlier);
        graph.Replace(_gLightmapPlanes, _lightmapPlanes);
    }

    public void Enable(RenderGraph graph)
    {
        Fields.Enable(graph, Active);
        // Probes traced through a field still being built would see the sky through walls not yet in it, and keep
        // that a while: they wait for it, but not for ever where the world keeps more changing than a frame composes.
        _unsettled = Active && (Fields.Pending > 0 || Fields.Waiting > 0) ? _unsettled + 1 : 0;
        var probesLit = Active && (_unsettled == 0 || _unsettled > MostFramesWaited);
        Probes.Enable(graph, probesLit);
        if (probesLit && Fields.Pending > 0) _litBeforeFields = true;
        else if (_litBeforeFields && _unsettled == 0)
        {
            // They begin again from nought, as they would had the fields come in time, whatever the machine's load.
            _litBeforeFields = false;
            Probes.Forget(Atlas);
        }
        Screen.Enable(graph, ScreenLight, ScreenReflections, Active);
        Baker.Enable(graph);
        graph.SetEnabled(_copyPass, _copying);
        graph.SetEnabled(_lightmapPass, _lightmapCopying);
        _lightmapCopying = false;
        _copied = _copying;
        _copying = false;
    }

    private void UploadBlock()
    {
        _device.UpdateBuffer(_uniform, 0, MemoryMarshal.CreateReadOnlySpan(ref _block, 1));
        var elsewhere = _block;
        elsewhere.Flags &= ~(uint)(GiFlags.Screen | GiFlags.Reflections);
        _device.UpdateBuffer(_elsewhere, 0, MemoryMarshal.CreateReadOnlySpan(ref elsewhere, 1));
    }

    /// <summary>The GI block, for the GI's own passes.</summary>
    public void BindBlock(CommandList list) => list.SetUniformBuffer(UniformSlot, _uniform, 0, GiBlock.Size);

    /// <summary>What the lit passes read of the light from everywhere: the atlas and the block, its flags nought when the
    /// world has none. Another camera than the world's own, <paramref name="elsewhere"/>, reads no light of the screen's.</summary>
    public void Bind(CommandList list, bool elsewhere = false)
    {
        list.SetUniformBuffer(UniformSlot, elsewhere ? _elsewhere : _uniform, 0, GiBlock.Size);
        list.SetTexture(AtlasSlot, Atlas, _linear);
    }

    public void Dispose()
    {
        Fields.Dispose();
        Probes.Dispose();
        Screen.Dispose();
        Baker.Dispose();
        _device.Destroy(_copy);
        _device.Destroy(_lightmapCopy);
        if (_lightmap is not null) _device.Destroy(_lightmapPlanes);
        _device.Destroy(_noEarlier);
        if (!_earlier.IsNone) _device.Destroy(_earlier);
        _device.Destroy(_uniform);
        _device.Destroy(_elsewhere);
        _device.Destroy(_linear);
        _device.Destroy(_point);
        _device.Destroy(Atlas);
    }
}
