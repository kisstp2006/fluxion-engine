// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Renderer3D;

// What a game, a tool or a test sets: how the picture is made and written, and how much of the GPU it may take.
public sealed partial class SceneRenderer3D
{
    /// <summary>How the picture is written; the target given must be of the format it asks.</summary>
    public Output3D Output { get; set; }
    /// <summary>The nits white paper is shown at on an HDR screen, and the brightest the screen shows: read where <see cref="Output"/> is not
    /// <see cref="Output3D.Sdr"/>.</summary>
    public float PaperWhite { get; set; } = 200;
    public float Peak { get; set; } = 1000;
    /// <summary>How the picture's edges are smoothed: temporal antialiasing by default, for a camera that jitters.</summary>
    public Antialiasing3D Antialiasing { get; set; } = Antialiasing3D.Temporal;

    /// <summary>Whether a camera that jitters has its frames gathered, by temporal antialiasing or FSR: on by default.
    /// Turning it on asks for temporal antialiasing, and off for none.</summary>
    public bool TemporalAntialiasing
    {
        get => Antialiasing is Antialiasing3D.Temporal or Antialiasing3D.Fsr;
        set => Antialiasing = value ? Antialiasing3D.Temporal : Antialiasing3D.None;
    }

    /// <summary>Moves the picture by a part of a pixel, for one that is made as the mean of several, as those of a film: its edges are smooth then. Where frames are gathered
    /// (<see cref="TemporalAntialiasing"/>) they are moved already, and this does nothing.</summary>
    public Vector2 PixelShift { get; set; }

    /// <summary>What a quality preset sets, as it is now: each number the nearest there can be to the one asked for.</summary>
    public QualityPreset3D Preset { get; private set; } = QualityPreset3D.Default;

    /// <summary>Sets what <paramref name="preset"/> holds, as a <see cref="Quality"/> does with its own: a game's own
    /// preset, or one of the engine's changed. Each part of it can be set apart by the property of its name.</summary>
    public void Use(in QualityPreset3D preset)
    {
        var set = Preset = preset.Clamped;
        _shadows.ResizeAtlas(set.ShadowAtlasSize);
        (_shadows.ShadowFilter, _shadows.MostShadowedLights, _shadows.MostSunCascades, _shadows.ContactShadows) =
            (set.ShadowFilter, set.MostShadowedLights, set.MostSunCascades, set.ContactShadows);
        (_shadows.ContactShadowSteps, _shadows.SoftShadowSamples) = (set.ContactShadowSteps, set.SoftShadowSamples);
        if (_gi is not null)
        {
            _gi.Preset = set;
            (_gi.Probes.Spread, _gi.ScreenLightAllowed, _gi.ScreenReflectionsAllowed) = (set.ProbeSpread, set.ScreenLight, set.ScreenReflections);
        }
        _fog.CellPixels = set.FogCellPixels;
        _sky.Steps = set.SkySteps;
        (_post.FocusSamples, _post.BlurSamples, _post.SmaaSearch) = (set.FocusSamples, set.BlurSamples, set.SmaaSearch);
        (_post.GlowLevels, _post.GlowStart) = (set.GlowLevels, set.GlowStart);
        // The materials' pictures are the first renderer's, whose samplers those that draw its scene read them with.
        if (_owner is null) Materials.Anisotropy = set.Anisotropy;
    }

    /// <summary>The quality presets there are by name, for <see cref="Use(string)"/> and an options menu.</summary>
    public QualityPresets3D Presets { get; init; } = new();

    /// <summary>The name of the preset last used by its name; none until one is.</summary>
    public string? PresetName { get; private set; }

    /// <summary>Uses the preset of <see cref="Presets"/> called <paramref name="name"/>; throws where there is none.</summary>
    public void Use(string name)
    {
        Use(Presets[name]);
        PresetName = name;
    }

    /// <summary>The quality last set, which sets the render scale, the shadows, the GI's probes and screen
    /// passes, the fog's grid and the picture passes' samples together; none until one is set, each setting as it is.</summary>
    public Quality3D? Quality
    {
        get => PresetName switch { "low" => Quality3D.Low, "medium" => Quality3D.Medium, "high" => Quality3D.High, "ultra" => Quality3D.Ultra, _ => null };
        set
        {
            if (value is { } quality) Use(QualityPresets3D.NameOf(quality));
            else PresetName = null;
        }
    }

    /// <summary>The share of the picture's width and height the world is drawn at while its frames are gathered, which
    /// upscales them to the picture: one draws it at the picture's size, and a quarter is the least.</summary>
    public float RenderScale { get => Preset.RenderScale; set => Use(Preset with { RenderScale = value }); }

    /// <summary>The shadow atlas's side in texels, a power of two from 512 to 16384: every shadowed light's views share it.</summary>
    public int ShadowAtlasSize { get => Preset.ShadowAtlasSize; set => Use(Preset with { ShadowAtlasSize = value }); }

    /// <summary>How the lit passes filter a shadow's edge.</summary>
    public ShadowFilter3D ShadowFilter { get => Preset.ShadowFilter; set => Use(Preset with { ShadowFilter = value }); }

    /// <summary>How many point, spot and area lights cast shadows in full: those lighting the most of the screen. The others' shadows are coarser, and follow
    /// what moves every few frames. At nought none of them casts any.</summary>
    public int MostShadowedLights { get => Preset.MostShadowedLights; set => Use(Preset with { MostShadowedLights = value }); }

    /// <summary>The most views a sun's shadow is split into, up to four, whatever its <see cref="Shadow3D.Cascades"/> ask.</summary>
    public int MostSunCascades { get => Preset.MostSunCascades; set => Use(Preset with { MostSunCascades = value }); }

    /// <summary>Whether short rays through the frame's depth add the shadows too fine for the atlas.</summary>
    public bool ContactShadows { get => Preset.ContactShadows; set => Use(Preset with { ContactShadows = value }); }

    /// <summary>The most steps a contact shadow's ray takes, and the most readings a soft shadow's widest edge does, in a picture drawn
    /// alone: half the steps and an eighth of the readings where frames are gathered, which smooth what is left.</summary>
    public int ContactShadowSteps { get => Preset.ContactShadowSteps; set => Use(Preset with { ContactShadowSteps = value }); }
    public int SoftShadowSamples { get => Preset.SoftShadowSamples; set => Use(Preset with { SoftShadowSamples = value }); }

    /// <summary>Over how many frames each probe of the light from everywhere is lit anew, 1, 2, 4 or 8: more take less time, and light
    /// that changes is seen later.</summary>
    public int ProbeSpread { get => Preset.ProbeSpread; set => Use(Preset with { ProbeSpread = value }); }

    /// <summary>Whether the screen may add its light from nearby, and trace its reflections, where the world's
    /// <see cref="GlobalIllumination3D"/> asks for them.</summary>
    public bool ScreenLight { get => Preset.ScreenLight; set => Use(Preset with { ScreenLight = value }); }
    public bool ScreenReflections { get => Preset.ScreenReflections; set => Use(Preset with { ScreenReflections = value }); }

    /// <summary>In how many directions round a place the screen's light from nearby is looked for, in how many steps each way, and the
    /// most steps a reflection takes through what the screen shows.</summary>
    public int ScreenLightSlices { get => Preset.ScreenLightSlices; set => Use(Preset with { ScreenLightSlices = value }); }
    public int ScreenLightSteps { get => Preset.ScreenLightSteps; set => Use(Preset with { ScreenLightSteps = value }); }
    public int ReflectionSteps { get => Preset.ReflectionSteps; set => Use(Preset with { ReflectionSteps = value }); }

    /// <summary>How many samples a pixel gathers the light under skin and the like by, and in how many steps along a way the sky's light is
    /// gathered.</summary>
    public int SubsurfaceSamples { get => Preset.SubsurfaceSamples; set => Use(Preset with { SubsurfaceSamples = value }); }
    public int SkySteps { get => Preset.SkySteps; set => Use(Preset with { SkySteps = value }); }

    /// <summary>How fine the levels of detail are that meshes are drawn at, over the world's own <see cref="Scene3D.LodErrorPixels"/>: at 2 a level
    /// may be off by half as many pixels, and at 0.5 by twice as many, which draws fewer triangles.</summary>
    public float DetailScale { get => Preset.DetailScale; set => Use(Preset with { DetailScale = value }); }

    /// <summary>How many times as far as their <see cref="MeshInstance3D.VisibleFrom"/> and <see cref="MeshInstance3D.VisibleTo"/> say things are seen.</summary>
    public float DrawDistance { get => Preset.DrawDistance; set => Use(Preset with { DrawDistance = value }); }

    /// <summary>Whether what stands wholly behind something else is found on the GPU and not drawn: on, as it starts, and the picture is the
    /// same without, which shows what it saves.</summary>
    public bool OcclusionCulling { get; set; } = true;

    /// <summary>Whether each tile of the screen has the lamps that reach it found first, so that a pixel goes through those alone: on, as it
    /// starts, and the picture is the same without.</summary>
    public bool LightTiles { get; set; } = true;

    /// <summary>Whether plain surfaces, and those OpenPBR draws with no more than its base, are lit by shaders without the code only the rest
    /// need: on, as it starts, and the picture is the same without.</summary>
    public bool ShadersByKind { get; set; } = true;

    /// <summary>How many drawn pixels a cell of the fog's grid spans across and down, a power of two from 4 to 32.</summary>
    public uint FogCellPixels { get => Preset.FogCellPixels; set => Use(Preset with { FogCellPixels = value }); }

    /// <summary>How many samples each pixel's depth of field and its motion blur gather.</summary>
    public int FocusSamples { get => Preset.FocusSamples; set => Use(Preset with { FocusSamples = value }); }
    public int BlurSamples { get => Preset.BlurSamples; set => Use(Preset with { BlurSamples = value }); }

    /// <summary>Over how many levels the glow is spread, each twice as wide as the one before, up to seven; and how many halvings of the
    /// picture's width and height the finest of them is, one or two.</summary>
    public int GlowLevels { get => Preset.GlowLevels; set => Use(Preset with { GlowLevels = value }); }
    public int GlowStart { get => Preset.GlowStart; set => Use(Preset with { GlowStart = value }); }

    /// <summary>How many pixels far <see cref="Antialiasing3D.Smaa"/> follows an edge to its end.</summary>
    public int SmaaSearch { get => Preset.SmaaSearch; set => Use(Preset with { SmaaSearch = value }); }

    /// <summary>How sharp materials' pictures stay on surfaces seen at a slant, a road's to the horizon: how many times as long as wide
    /// the piece of a picture may be that a pixel reads, from 1 to 16.</summary>
    public int Anisotropy { get => Preset.Anisotropy; set => Use(Preset with { Anisotropy = value }); }

    /// <summary>How much <see cref="Antialiasing3D.Fsr"/> sharpens what it gathers, from 0 to 1.</summary>
    public float FsrSharpness { get => _fsrSharpness; set => _fsrSharpness = Math.Clamp(value, 0, 1); }

    private float _fsrSharpness = 0.2f;

    /// <summary>The part of the shadow atlas the point, spot and area lights' shadows are made larger to fill, from nought to one, the rest
    /// being the suns': an indoor game without a sun gives them all of it.</summary>
    public float LampShadowShare { get => _shadows.LampsShare; set => _shadows.LampsShare = Math.Clamp(value, 0, 1); }

    /// <summary>The texels across a <see cref="ReflectionProbe3D"/>'s map of the light round it, a power of two from 32 to 256, and how many probes keep
    /// theirs at most, the nearest: 64 and 160 take ten megabytes with the sky's, and twice as wide four times as much. Either said anew has
    /// every probe captured again.</summary>
    public int ReflectionProbeSize { get => (int)ProbesKept.Side; set => ProbesKept.Resize((uint)Math.Max(value, 0), ProbesKept.Most); }
    public int MostReflectionProbes { get => (int)ProbesKept.Most; set => ProbesKept.Resize(ProbesKept.Side, (uint)Math.Max(value, 0)); }

    /// <summary>How many of a realtime probe's six faces are drawn a frame, from 1 to 6: more follow what moves sooner, each a picture of the world
    /// to draw.</summary>
    public int ProbeFacesPerFrame { get => ProbesKept.FacesAFrame; set => ProbesKept.FacesAFrame = Math.Clamp(value, 1, (int)ProbeRenderer3D.FaceCount); }

    private ProbeRenderer3D ProbesKept => _probes ?? _owner!.ProbesKept;

    /// <summary>The texels across a sheet of the decals on characters, of which each has one for every material they fall on, three megabytes at
    /// 512 and four times as much at twice the side. A power of two from 64 to 4096. Set before the first decal is laid on a character: the
    /// sheets there are keep their size.</summary>
    public int CharacterDecalSize
    {
        get => _characterDecals.SheetSide;
        set => _characterDecals.SheetSide = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(value, CharacterDecals3D.LeastSide, CharacterDecals3D.MostSide));
    }

    /// <summary>How far from the camera, in metres, a thing still has its corners moved by a shader that reads where it is in the world. It takes a copy
    /// of its mesh of its own, which it gives back as it comes to rest farther off, moving less and less before; nought moves it wherever it is. Things
    /// whose shader does not ask where they are share one copy and always move.</summary>
    public float MovementDistance { get => _movementDistance; set => _movementDistance = MathF.Max(value, 0); }
    private float _movementDistance;

    /// <summary>Whether something drawn after the opaque passes reads the shadows' moments, so that they are kept. The
    /// fog keeps them while it is worked out in its grid, whatever this says.</summary>
    public bool ShadowMomentsWanted { get; set; }

    /// <summary>Bytes of the GPU the finer levels of unbent meshes may take, streamed a page at a time by the error each
    /// frame asks for; nought, as it starts, keeps every mesh whole. Set before the first mesh is drawn: a mesh is kept
    /// whole or streamed from the frame it is first drawn in.</summary>
    public long GeometryBudget
    {
        get => Pool.Streaming.Budget;
        set => Pool.Streaming.Budget = value;
    }

    /// <summary>Bytes of pages brought in a frame, after the first, which brings all it asks for.</summary>
    public long GeometryPerFrame
    {
        get => Pool.Streaming.FrameBytes;
        set => Pool.Streaming.FrameBytes = value;
    }

    /// <summary>Bytes of the GPU the levels of materials' pictures may take, each kept from its coarsest up to the
    /// finest a meshlet seen needs; nought, as it starts, keeps every level. Set before the first picture is drawn: a
    /// picture is kept whole or streamed from the frame it is first drawn in. Only where the device has a picture
    /// table.</summary>
    public long TextureBudget
    {
        get => Materials.Streaming.Budget;
        set => Materials.Streaming.Budget = value;
    }

    /// <summary>Bytes of the pictures' levels brought in a frame.</summary>
    public long TexturePerFrame
    {
        get => Materials.Streaming.FrameBytes;
        set => Materials.Streaming.FrameBytes = value;
    }

    /// <summary>The side in texels materials' pictures are made on a device without a picture table, as Direct3D 11 is: there they are the
    /// layers of one array, all of one size, and each takes about five bytes a texel of this, a third of a megabyte at 256. A power of two from 16 to
    /// 4096. Those drawn already are made again, which takes as long as making them took.</summary>
    public int PictureLayerSize { get => Materials.LayerSide; set => Materials.LayerSide = value; }

    /// <summary>Whether the second eye, when it is made, integrates this renderer's fog cells, seen around both eyes,
    /// rather than working out cells of its own: for the tests to weigh the one against the other.</summary>
    internal bool ShareFogGrid { get; set; } = true;

    /// <summary>Whether both eyes read shadows this renderer draws once, and light with the lights it gathered, while their
    /// view is not too wide to share: for the tests to weigh against each eye drawing its own.</summary>
    internal bool ShareShadows { get; set; } = true;
    /// <summary>Whether the opaque surfaces are shaded by the lights hidden from their tiles too, which changes nothing
    /// but the time it takes: for the tests.</summary>
    internal bool LightsHiddenToo { get; set; }
}
