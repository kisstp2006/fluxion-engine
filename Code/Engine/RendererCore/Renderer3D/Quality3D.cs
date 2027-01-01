// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>How much of the GPU a frame asks for. High holds 120 frames a second at 1080p on a card like a GTX 1660
/// Ti, Low holds 60 on an integrated Vega 10, Medium lies between, and Ultra spends more where it shows. A project, a plugin and
/// the game have presets of their own beside these in <see cref="QualityPresets3D"/>.</summary>
public enum Quality3D : byte { Low, Medium, High, Ultra }

/// <summary>What a quality preset sets on the renderer; each can be set apart afterwards, by the renderer's property of that name.</summary>
/// <param name="RenderScale">The share of the picture's width and height the world is drawn at, upscaled by the
/// temporal gathering or by FSR.</param>
/// <param name="MostSunCascades">The most views a sun's shadow is split into.</param>
/// <param name="ContactShadows">Whether short rays through the frame's depth add the shadows too fine for the atlas.</param>
/// <param name="ProbeSpread">Over how many frames each GI probe's update is spread.</param>
/// <param name="ScreenLight">Whether the screen adds its light from nearby where the world's GI asks for it.</param>
/// <param name="ScreenReflections">Whether the screen's reflections are traced where the world's GI asks for them.</param>
/// <param name="FogCellPixels">The drawn pixels a fog cell spans across and down.</param>
/// <param name="GlowStart">How many halvings of the picture's width and height the glow's finest level is.</param>
/// <param name="Anisotropy">How many times as long as wide the piece of a picture may be that a pixel seen at a slant reads.</param>
public readonly record struct QualityPreset3D(
    float RenderScale, int ShadowAtlasSize, ShadowFilter3D ShadowFilter, int MostShadowedLights, int MostSunCascades, bool ContactShadows,
    int ProbeSpread, bool ScreenLight, bool ScreenReflections, uint FogCellPixels, int FocusSamples, int BlurSamples, int GlowLevels,
    int GlowStart, int SmaaSearch, int Anisotropy = QualityPreset3D.UsualAnisotropy)
{
    /// <summary>The most steps a contact shadow's ray takes through the frame's depth; half as many where frames are gathered.</summary>
    public int ContactShadowSteps { get; init; } = 8;
    /// <summary>The most readings a soft shadow's widest edge takes; an eighth as many where frames are gathered, which smooth it.</summary>
    public int SoftShadowSamples { get; init; } = 64;
    /// <summary>In how many directions round a place the screen's light from nearby is looked for, and in how many steps each way.</summary>
    public int ScreenLightSlices { get; init; } = 2;
    public int ScreenLightSteps { get; init; } = 8;
    /// <summary>The most steps a reflection takes through what the screen shows.</summary>
    public int ReflectionSteps { get; init; } = 64;
    /// <summary>How many samples a pixel gathers the light under skin and the like by.</summary>
    public int SubsurfaceSamples { get; init; } = 12;
    /// <summary>In how many steps along a way the light the air scatters is gathered, for the sky.</summary>
    public int SkySteps { get; init; } = 30;
    /// <summary>How fine a level of a mesh is drawn: at 2 one may be off by half as many pixels as at 1, at 0.5 by twice as many.</summary>
    public float DetailScale { get; init; } = 1;
    /// <summary>How many times as far as they say themselves things are seen that go out of sight far off.</summary>
    public float DrawDistance { get; init; } = 1;

    private const float LeastRenderScale = 0.25f, LeastDetailScale = 1 / 64f, MostDetailScale = 64;
    /// <summary>The most a loop of the card's takes, so that no number makes it seem to hang.</summary>
    internal const int MostSteps = 512, MostSlices = 32;
    private const int LeastShadowAtlas = 512, MostShadowAtlas = 16384, MostAnisotropy = 16, UsualAnisotropy = 8;

    /// <summary>What a renderer starts with until a preset is used.</summary>
    public static QualityPreset3D Default { get; } = new(1, 4096, ShadowFilter3D.Soft, 64, 4, true, 1, true, true, 8, 24, 12, 6, 1, 32);

    /// <summary>The engine's own preset of a quality, whatever a project says instead of it.</summary>
    public static QualityPreset3D Of(Quality3D quality) => quality switch
    {
        // So few steps close the gap between a thing and its shadow, whose texels are large there.
        Quality3D.Low => new(0.4f, 2048, ShadowFilter3D.Soft, 4, 2, true, 8, false, false, 16, 12, 8, 3, 2, 16) { ContactShadowSteps = 4 },
        Quality3D.Medium => new(0.75f, 4096, ShadowFilter3D.Soft, 8, 4, true, 4, true, true, 8, 16, 12, 5, 1, 24),
        Quality3D.High => new(0.85f, 4096, ShadowFilter3D.Soft, 16, 4, true, 2, true, true, 8, 24, 16, 6, 1, 32),
        _ => new(1, 8192, ShadowFilter3D.Soft, 64, 4, true, 1, true, true, 8, 32, 24, 7, 1, 48),
    };

    /// <summary>A measured starting point a game may choose for a headset: drawn at seven tenths of the headset's size and
    /// upscaled, with lighter shadows, fog and GI and no light or reflections from the screen, which cost both eyes a frame's
    /// time: a game that has it sets them on over this, and both eyes show them. The engine does not apply it itself.</summary>
    public static QualityPreset3D Vr { get; } = new(0.7f, 2048, ShadowFilter3D.Soft, 4, 3, false, 8, false, false, 32, 12, 8, 4, 2, 16);

    /// <summary>Each number the nearest there can be: sizes and spreads that are to be powers of two the next one up.</summary>
    internal QualityPreset3D Clamped => this with
    {
        RenderScale = Math.Clamp(RenderScale, LeastRenderScale, 1), ShadowAtlasSize = PowerOfTwo(ShadowAtlasSize, LeastShadowAtlas, MostShadowAtlas),
        MostShadowedLights = Math.Max(MostShadowedLights, 0), MostSunCascades = Math.Clamp(MostSunCascades, 1, ShadowPlanner.MostSunCascades),
        ProbeSpread = PowerOfTwo(ProbeSpread, 1, ProbeGi3D.MostSpread), FogCellPixels = BitOperations.RoundUpToPowerOf2(Math.Clamp(FogCellPixels, FogRenderer3D.LeastCellPixels, FogRenderer3D.MostCellPixels)),
        FocusSamples = Math.Clamp(FocusSamples, 1, MostSteps), BlurSamples = Math.Clamp(BlurSamples, 2, MostSteps), GlowLevels = Math.Clamp(GlowLevels, 1, PostRenderer3D.MostGlowLevels),
        GlowStart = Math.Clamp(GlowStart, 1, PostRenderer3D.MostGlowStart), SmaaSearch = Math.Clamp(SmaaSearch, 1, MostSteps), Anisotropy = Math.Clamp(Anisotropy, 1, MostAnisotropy),
        ContactShadowSteps = Math.Clamp(ContactShadowSteps, 1, MostSteps), SoftShadowSamples = Math.Clamp(SoftShadowSamples, 8, MostSteps),
        ScreenLightSlices = Math.Clamp(ScreenLightSlices, 1, MostSlices), ScreenLightSteps = Math.Clamp(ScreenLightSteps, 1, MostSteps),
        ReflectionSteps = Math.Clamp(ReflectionSteps, 1, MostSteps), SubsurfaceSamples = Math.Clamp(SubsurfaceSamples, 4, MostSteps), SkySteps = Math.Clamp(SkySteps, 4, MostSteps),
        DetailScale = Math.Clamp(DetailScale, LeastDetailScale, MostDetailScale), DrawDistance = MathF.Max(DrawDistance, 0),
    };

    private static int PowerOfTwo(int value, int least, int most) => (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(value, least, most));
}

/// <summary>The quality presets there are, by the names a project file and an options menu know them by: the engine's low, medium, high,
/// ultra and vr, and those the project (<see cref="RenderingSettings3D.Presets"/>), a plugin or the game adds. One added under a name
/// there is already takes its place.
/// <code>
/// // In a plugin's service, whose constructor takes Graphics3D: the project file can name it then.
/// graphics.Presets.Add("handheld", QualityPreset3D.Of(Quality3D.Medium) with { RenderScale = 0.6f });
/// // In the game's menu.
/// graphics.Renderer?.Use("handheld");
/// </code></summary>
public sealed class QualityPresets3D
{
    private readonly List<string> _names = [];
    private readonly Dictionary<string, QualityPreset3D> _presets = [];

    public QualityPresets3D()
    {
        foreach (var quality in (ReadOnlySpan<Quality3D>)[Quality3D.Low, Quality3D.Medium, Quality3D.High, Quality3D.Ultra]) Add(NameOf(quality), QualityPreset3D.Of(quality));
        Add("vr", QualityPreset3D.Vr);
    }

    /// <summary>In the order they were added.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>The preset called <paramref name="name"/>; throws where there is none.</summary>
    public QualityPreset3D this[string name] => _presets.TryGetValue(name, out var preset) ? preset : throw new KeyNotFoundException(None(name));

    public bool TryGet(string name, out QualityPreset3D preset) => _presets.TryGetValue(name, out preset);

    public void Add(string name, in QualityPreset3D preset)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!_presets.ContainsKey(name)) _names.Add(name);
        _presets[name] = preset;
    }

    public static string NameOf(Quality3D quality) => quality switch { Quality3D.Low => "low", Quality3D.Medium => "medium", Quality3D.High => "high", _ => "ultra" };

    /// <summary>What to say where there is none of that name.</summary>
    internal string None(string name) => $"Quality preset '{name}' does not exist. Available presets: {string.Join(", ", _names)}.";
}
