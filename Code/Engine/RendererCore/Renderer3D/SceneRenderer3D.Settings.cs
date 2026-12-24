// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Renderer3D;

// What a game, a tool or a test sets: how the picture is made and written, and how much of the GPU it may take.
public sealed partial class SceneRenderer3D
{
    /// <summary>How the picture is written; the target given must be of the format it asks.</summary>
    public Output3D Output { get; set; }
    /// <summary>The nits white paper is shown at on an HDR screen, and the brightest the screen shows.</summary>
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

    private const float LeastRenderScale = 0.25f;

    /// <summary>The share of the picture's width and height the world is drawn at while its frames are gathered, which
    /// upscales them to the picture: one draws it at the picture's size.</summary>
    public float RenderScale
    {
        get => _renderScale;
        set => _renderScale = Math.Clamp(value, LeastRenderScale, 1);
    }

    private float _renderScale = 1;

    private const int DefaultShadowAtlas = 4096, LeastShadowAtlas = 512, MostShadowAtlas = 16384;

    /// <summary>The shadow atlas's side in texels, a power of two: every shadowed light's views share it.</summary>
    public int ShadowAtlasSize
    {
        get => _shadows.AtlasSide;
        set => _shadows.ResizeAtlas((int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(value, LeastShadowAtlas, MostShadowAtlas)));
    }

    /// <summary>How the lit passes filter a shadow's edge.</summary>
    public ShadowFilter3D ShadowFilter { get => _shadows.ShadowFilter; set => _shadows.ShadowFilter = value; }

    /// <summary>How many point, spot and area lights cast shadows at most: those lighting the most of the screen.</summary>
    public int MostShadowedLights { get => _shadows.MostShadowedLights; set => _shadows.MostShadowedLights = Math.Max(value, 0); }

    /// <summary>The most views a sun's shadow is split into, whatever its <see cref="Shadow3D.Cascades"/> ask.</summary>
    public int MostSunCascades { get => _shadows.MostSunCascades; set => _shadows.MostSunCascades = Math.Clamp(value, 1, ShadowPlanner.MostSunCascades); }

    /// <summary>Whether short rays through the frame's depth add the shadows too fine for the atlas.</summary>
    public bool ContactShadows { get => _shadows.ContactShadows; set => _shadows.ContactShadows = value; }

    /// <summary>The quality preset last set, which sets the render scale, the shadows, the GI's probes and screen
    /// passes, the fog's grid and the picture passes' samples together; none until one is set, each setting as it is.</summary>
    public Quality3D? Quality
    {
        get => _quality;
        set
        {
            _quality = value;
            if (value is { } quality) Use(QualityPreset3D.Of(quality));
        }
    }

    private Quality3D? _quality;

    /// <summary>Sets what <paramref name="preset"/> holds, as a <see cref="Quality"/> does with its own: a game's own
    /// preset, or one of the four changed.</summary>
    public void Use(in QualityPreset3D preset)
    {
        RenderScale = preset.RenderScale;
        ShadowAtlasSize = preset.ShadowAtlasSize;
        ShadowFilter = preset.ShadowFilter;
        MostShadowedLights = preset.MostShadowedLights;
        MostSunCascades = preset.SunCascades;
        ContactShadows = preset.ContactShadows;
        if (_gi is not null)
        {
            _gi.Probes.Spread = preset.ProbeSpread;
            _gi.ScreenLightAllowed = preset.ScreenLight;
            _gi.ScreenReflectionsAllowed = preset.ScreenReflections;
        }
        _fog.CellPixels = preset.FogCellPixels;
        _post.FocusSamples = preset.FocusSamples;
        _post.BlurSamples = preset.BlurSamples;
        _post.GlowLevels = preset.GlowLevels;
        _post.GlowStart = preset.GlowStart;
        _post.SmaaSearch = preset.SmaaSearch;
    }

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
