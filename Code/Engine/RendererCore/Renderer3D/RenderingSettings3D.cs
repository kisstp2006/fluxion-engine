// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;

namespace Fluxion.Renderer3D;

/// <summary>How the 3D world is drawn until the game says otherwise. What the file leaves out is as the renderer has it, and each is the
/// renderer's property of the same name while the game runs.
/// <code>
/// "rendering_3d": { "quality": "medium", "render_scale": 1 }
/// "rendering_3d": { "quality": "handheld", "presets": [{ "name": "handheld", "from": "medium", "render_scale": 0.6 }] }
/// </code></summary>
[ProjectSettings("rendering_3d", Label = "3D rendering")]
public sealed class RenderingSettings3D
{
    /// <summary>The name of the preset the others go over: low, medium, high, ultra, vr, or one of <see cref="Presets"/>' or a plugin's
    /// (<see cref="QualityPresets3D"/>). Empty for none.</summary>
    [Suggested("low", "medium", "high", "ultra", "vr")] public string Quality = "";
    /// <summary>The project's own presets, for <see cref="Quality"/> and the game's options menu.</summary>
    public QualityPresetSettings3D[] Presets = [];

    /// <summary>The share of the picture's width and height the world is drawn at: see <see cref="SceneRenderer3D.RenderScale"/>.</summary>
    [Range(0.25, 1)] public float? RenderScale;
    /// <summary>How the picture's edges are smoothed, where a camera has its frames gathered.</summary>
    public Antialiasing3D? Antialiasing;
    /// <summary>How much FSR sharpens the picture it upscales.</summary>
    [Range(0, 1), UsedWhen(nameof(Antialiasing), nameof(Antialiasing3D.Fsr))] public float? FsrSharpness;
    /// <summary>How many pixels far SMAA follows an edge to its end.</summary>
    [Usual(4, 112), Unit("px"), UsedWhen(nameof(Antialiasing), nameof(Antialiasing3D.Smaa))] public int? SmaaSearch;
    /// <summary>How sharp pictures stay on surfaces seen at a slant, as a road's to the horizon: how many times as long as wide the piece of
    /// a picture may be that a pixel reads.</summary>
    [Range(1, 16)] public int? Anisotropy;

    /// <summary>The side of the texture all shadows share, a power of two.</summary>
    [Range(512, 16384), Unit("px")] public int? ShadowAtlasSize;
    public ShadowFilter3D? ShadowFilter;
    /// <summary>The part of that texture the point, spot and area lights' shadows are made larger to fill, the rest being the suns'.</summary>
    [Range(0, 1)] public float? LampShadowShare;
    /// <summary>How many point, spot and area lights cast shadows at most: those lighting the most of the screen.</summary>
    [Usual(0, 64)] public int? MostShadowedLights;
    /// <summary>Into how many views a sun's shadow is split at most, the near ones finer.</summary>
    [Range(1, 4)] public int? MostSunCascades;
    /// <summary>Whether short rays through what the screen shows add the shadows too fine for the others.</summary>
    public bool? ContactShadows;
    /// <summary>The most steps such a ray takes, half as many where frames are gathered.</summary>
    [Usual(4, 64)] public int? ContactShadowSteps;
    /// <summary>The most readings a soft shadow's widest edge takes, an eighth as many where frames are gathered: fewer show grain.</summary>
    [Usual(16, 256)] public int? SoftShadowSamples;

    /// <summary>Over how many frames each probe of the light from everywhere is lit anew, 1, 2, 4 or 8: more take less time, and light
    /// that changes is seen later.</summary>
    [Range(1, 8)] public int? ProbeSpread;
    /// <summary>Whether the screen adds its light from nearby, and its reflections, where the world's light from everywhere asks for them.</summary>
    public bool? ScreenLight, ScreenReflections;
    /// <summary>In how many directions round a place that light from nearby is looked for, and in how many steps each way.</summary>
    [Usual(1, 8)] public int? ScreenLightSlices;
    [Usual(4, 32)] public int? ScreenLightSteps;
    /// <summary>The most steps a reflection takes through what the screen shows: fewer lose what is far off.</summary>
    [Usual(16, 256)] public int? ReflectionSteps;
    /// <summary>How many samples a pixel gathers the light under skin and the like by.</summary>
    [Usual(4, 64)] public int? SubsurfaceSamples;
    /// <summary>In how many steps along a way the light the air scatters is gathered, for the sky.</summary>
    [Usual(8, 128)] public int? SkySteps;
    /// <summary>How many pixels a cell of the fog's grid spans, a power of two: fewer show finer beams of light and take longer.</summary>
    [Range(4, 32), Unit("px")] public uint? FogCellPixels;

    /// <summary>How many samples each pixel's depth of field and its motion blur gather.</summary>
    [Usual(4, 64)] public int? FocusSamples, BlurSamples;
    /// <summary>Over how many levels the glow is spread, each twice as wide as the one before.</summary>
    [Range(1, 7)] public int? GlowLevels;
    /// <summary>How many times the picture is halved for the finest of them.</summary>
    [Range(1, 2)] public int? GlowStart;

    /// <summary>How bright white paper is shown on an HDR screen, and the brightest the screen shows, where the game asks the renderer for an
    /// HDR picture (<see cref="SceneRenderer3D.Output"/>).</summary>
    [Usual(80, 500), Unit("cd/m²")] public float? PaperWhite;
    [Usual(400, 10_000), Unit("cd/m²")] public float? Peak;

    /// <summary>How much of the graphics card's memory meshes' finer levels may take, streamed as they are seen; nought keeps every mesh
    /// whole.</summary>
    [Usual(0, 8L << 30), Unit("B")] public long? GeometryBudget;
    /// <summary>How much of them is brought in a frame.</summary>
    [Usual(1 << 20, 256 << 20), Unit("B")] public long? GeometryPerFrame;
    /// <summary>How much of the graphics card's memory surfaces' pictures may take, their finer levels streamed as they are seen; nought keeps
    /// every picture whole.</summary>
    [Usual(0, 8L << 30), Unit("B")] public long? TextureBudget;
    /// <summary>How much of them is brought in a frame.</summary>
    [Usual(1 << 20, 256 << 20), Unit("B")] public long? TexturePerFrame;
    /// <summary>The side every surface's picture is made on a graphics card without a table of pictures, as with Direct3D 11, a power of two:
    /// each takes a third of a megabyte at 256, and four times as much at twice the side.</summary>
    [Range(16, 4096), Unit("px")] public int? PictureLayerSize;

    /// <summary>The side of a reflection probe's map of the light round it, a power of two: 64 is for rough floors and walls, and mirrors want
    /// more, each step up taking four times the memory.</summary>
    [Range(32, 256), Unit("px")] public int? ReflectionProbeSize;
    /// <summary>How many reflection probes keep their light at most: the nearest.</summary>
    [Usual(8, 1024)] public int? MostReflectionProbes;
    /// <summary>How many of a realtime probe's six faces are drawn a frame: more follow what moves sooner, and take longer.</summary>
    [Range(1, 6)] public int? ProbeFacesPerFrame;

    /// <summary>The side of a sheet of the decals on characters, a power of two: one takes three megabytes at 512, and four times as much at
    /// twice the side.</summary>
    [Range(64, 4096), Unit("px")] public int? CharacterDecalSize;

    /// <summary>How far from the camera things still have their corners moved by a shader that reads where they are in the world: beyond it they rest
    /// and take no memory of their own. Nought moves them wherever they are.</summary>
    [Usual(0, 200), Unit("m")] public float? MovementDistance;

    /// <summary>Whether the renderer is made only as something first asks for <see cref="Graphics3D.Renderer"/>, for a program that
    /// seldom shows anything of 3D. A game's is made as it starts, before its first world is there to wait for it.</summary>
    public bool MadeWhenAsked;

    /// <summary>Sets what the file says on <paramref name="renderer"/>, and leaves the rest of it as it is. The file's own presets are among
    /// the renderer's then.</summary>
    public void ApplyTo(SceneRenderer3D renderer)
    {
        foreach (var preset in Presets) preset.AddTo(renderer.Presets);
        if (Quality.Length > 0)
            if (renderer.Presets.TryGet(Quality, out _)) renderer.Use(Quality);
            else Log.Warning($"{ProjectFile.FileName}: rendering_3d.quality: {renderer.Presets.None(Quality)}");
        renderer.Use(Over(renderer.Preset));
        if (Antialiasing is { } antialiasing) renderer.Antialiasing = antialiasing;
        if (FsrSharpness is { } sharpness) renderer.FsrSharpness = sharpness;
        if (PaperWhite is { } white) renderer.PaperWhite = white;
        if (Peak is { } peak) renderer.Peak = peak;
        if (GeometryBudget is { } geometry) renderer.GeometryBudget = geometry;
        if (GeometryPerFrame is { } geometryPerFrame) renderer.GeometryPerFrame = geometryPerFrame;
        if (TextureBudget is { } textures) renderer.TextureBudget = textures;
        if (TexturePerFrame is { } texturePerFrame) renderer.TexturePerFrame = texturePerFrame;
        if (LampShadowShare is { } lamps) renderer.LampShadowShare = lamps;
        if (CharacterDecalSize is { } decals) renderer.CharacterDecalSize = decals;
        if (MovementDistance is { } moving) renderer.MovementDistance = moving;
        if (ReflectionProbeSize is { } side) renderer.ReflectionProbeSize = side;
        if (MostReflectionProbes is { } most) renderer.MostReflectionProbes = most;
        if (ProbeFacesPerFrame is { } faces) renderer.ProbeFacesPerFrame = faces;
        if (PictureLayerSize is { } layer) renderer.PictureLayerSize = layer;
        renderer.Disturb();
    }

    /// <summary><paramref name="preset"/> with what is said here of it.</summary>
    internal QualityPreset3D Over(in QualityPreset3D preset) => new(
        RenderScale ?? preset.RenderScale, ShadowAtlasSize ?? preset.ShadowAtlasSize, ShadowFilter ?? preset.ShadowFilter, MostShadowedLights ?? preset.MostShadowedLights,
        MostSunCascades ?? preset.MostSunCascades, ContactShadows ?? preset.ContactShadows, ProbeSpread ?? preset.ProbeSpread, ScreenLight ?? preset.ScreenLight,
        ScreenReflections ?? preset.ScreenReflections, FogCellPixels ?? preset.FogCellPixels, FocusSamples ?? preset.FocusSamples, BlurSamples ?? preset.BlurSamples,
        GlowLevels ?? preset.GlowLevels, GlowStart ?? preset.GlowStart, SmaaSearch ?? preset.SmaaSearch, Anisotropy ?? preset.Anisotropy)
    {
        ContactShadowSteps = ContactShadowSteps ?? preset.ContactShadowSteps, SoftShadowSamples = SoftShadowSamples ?? preset.SoftShadowSamples,
        ScreenLightSlices = ScreenLightSlices ?? preset.ScreenLightSlices, ScreenLightSteps = ScreenLightSteps ?? preset.ScreenLightSteps,
        ReflectionSteps = ReflectionSteps ?? preset.ReflectionSteps, SubsurfaceSamples = SubsurfaceSamples ?? preset.SubsurfaceSamples, SkySteps = SkySteps ?? preset.SkySteps,
    };

    /// <summary>Whether every preset named here is in <paramref name="presets"/> or here: one may be a plugin's, which has yet to add it.</summary>
    internal bool FindsItsPresets(QualityPresets3D presets)
    {
        bool IsThere(string name) => name.Length == 0 || presets.TryGet(name, out _) || Presets.Any(preset => preset.Name == name);
        return IsThere(Quality) && Presets.All(preset => IsThere(preset.From));
    }
}

/// <summary>A quality preset a project has of its own: another one with what is said here changed, by the same keys as the section's.
/// <code>
/// { "name": "handheld", "from": "medium", "render_scale": 0.6, "most_shadowed_lights": 4 }
/// </code></summary>
/// <param name="From">The preset it begins with, one there already or listed before it; empty for what the renderer starts with.</param>
/// <param name="Changes">What it has otherwise: only what a <see cref="QualityPreset3D"/> holds.</param>
public sealed record QualityPresetSettings3D(string Name, string From, RenderingSettings3D Changes) : ISettingValue<QualityPresetSettings3D>
{
    private const string NameKey = "name", FromKey = "from";

    /// <summary>The settings' fields that a preset holds.</summary>
    private static readonly string[] Held =
    [
        nameof(RenderingSettings3D.RenderScale), nameof(RenderingSettings3D.ShadowAtlasSize), nameof(RenderingSettings3D.ShadowFilter),
        nameof(RenderingSettings3D.MostShadowedLights), nameof(RenderingSettings3D.MostSunCascades), nameof(RenderingSettings3D.ContactShadows),
        nameof(RenderingSettings3D.ProbeSpread), nameof(RenderingSettings3D.ScreenLight), nameof(RenderingSettings3D.ScreenReflections),
        nameof(RenderingSettings3D.FogCellPixels), nameof(RenderingSettings3D.FocusSamples), nameof(RenderingSettings3D.BlurSamples),
        nameof(RenderingSettings3D.GlowLevels), nameof(RenderingSettings3D.GlowStart), nameof(RenderingSettings3D.SmaaSearch), nameof(RenderingSettings3D.Anisotropy),
        nameof(RenderingSettings3D.ContactShadowSteps), nameof(RenderingSettings3D.SoftShadowSamples), nameof(RenderingSettings3D.ScreenLightSlices),
        nameof(RenderingSettings3D.ScreenLightSteps), nameof(RenderingSettings3D.ReflectionSteps), nameof(RenderingSettings3D.SubsurfaceSamples),
        nameof(RenderingSettings3D.SkySteps),
    ];

    private static SettingsDescriptor Described => SettingsCatalog.Find(typeof(RenderingSettings3D))!;

    private static bool IsHeld(string key) => Described.Fields.Any(field => field.Key == key && Held.Contains(field.Name));

    /// <summary>Adds it to <paramref name="presets"/>, or says that what it begins with is not there.</summary>
    internal void AddTo(QualityPresets3D presets)
    {
        var from = QualityPreset3D.Default;
        if (From.Length > 0 && !presets.TryGet(From, out from))
        {
            Log.Warning($"{ProjectFile.FileName}: rendering_3d.presets: {Name} begins with another, and {presets.None(From)}");
            return;
        }
        presets.Add(Name, Changes.Over(from));
    }

    static bool ISettingValue<QualityPresetSettings3D>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out QualityPresetSettings3D? read)
    {
        read = null;
        if (value.ValueKind != JsonValueKind.Object) return false;
        var (name, from) = ("", "");
        foreach (var field in value.EnumerateObject())
            if (field.Name is NameKey or FromKey)
            {
                if (field.Value.ValueKind != JsonValueKind.String) return false;
                if (field.Name == NameKey) name = field.Value.GetString()!;
                else from = field.Value.GetString()!;
            }
            else if (!IsHeld(field.Name)) return false;
        if (name.Length == 0) return false;
        read = new QualityPresetSettings3D(name, from, new RenderingSettings3D());
        Described.Read(read.Changes, value, secrets: false);
        return true;
    }

    static void ISettingValue<QualityPresetSettings3D>.WriteSetting(Utf8JsonWriter writer, QualityPresetSettings3D value)
    {
        writer.WriteStartObject();
        writer.WriteString(NameKey, value.Name);
        if (value.From.Length > 0) writer.WriteString(FromKey, value.From);
        using var changes = JsonDocument.Parse(ProjectFile.SectionText(Described, value.Changes, secrets: false));
        foreach (var field in changes.RootElement.EnumerateObject())
            if (IsHeld(field.Name)) field.WriteTo(writer);
        writer.WriteEndObject();
    }
}
