// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>How much of the GPU a frame asks for. High holds 120 frames a second at 1080p on a card like a GTX 1660
/// Ti, Low holds 60 on an integrated Vega 10, Medium lies between, and Ultra spends more where it shows.</summary>
public enum Quality3D : byte { Low, Medium, High, Ultra }

/// <summary>What a <see cref="Quality3D"/> sets on the renderer; each can be set apart afterwards.</summary>
/// <param name="RenderScale">The share of the picture's width and height the world is drawn at, upscaled by the
/// temporal gathering or by FSR.</param>
/// <param name="SunCascades">The most views a sun's shadow is split into.</param>
/// <param name="ContactShadows">Whether short rays through the frame's depth add the shadows too fine for the atlas.</param>
/// <param name="ProbeSpread">Over how many frames each GI probe's update is spread.</param>
/// <param name="ScreenLight">Whether the screen adds its light from nearby where the world's GI asks for it.</param>
/// <param name="ScreenReflections">Whether the screen's reflections are traced where the world's GI asks for them.</param>
/// <param name="FogCellPixels">The drawn pixels a fog cell spans across and down.</param>
/// <param name="GlowStart">How many halvings of the picture's width and height the glow's finest level is.</param>
public readonly record struct QualityPreset3D(
    float RenderScale, int ShadowAtlasSize, ShadowFilter3D ShadowFilter, int MostShadowedLights, int SunCascades, bool ContactShadows,
    int ProbeSpread, bool ScreenLight, bool ScreenReflections, uint FogCellPixels, int FocusSamples, int BlurSamples, int GlowLevels,
    int GlowStart, int SmaaSearch)
{
    public static QualityPreset3D Of(Quality3D quality) => quality switch
    {
        Quality3D.Low => new(0.4f, 2048, ShadowFilter3D.Soft, 4, 2, false, 8, false, false, 16, 12, 8, 3, 2, 16),
        Quality3D.Medium => new(0.75f, 4096, ShadowFilter3D.Soft, 8, 4, true, 4, true, true, 8, 16, 12, 5, 1, 24),
        Quality3D.High => new(0.85f, 4096, ShadowFilter3D.Soft, 16, 4, true, 2, true, true, 8, 24, 16, 6, 1, 32),
        _ => new(1, 8192, ShadowFilter3D.Soft, 64, 4, true, 1, true, true, 8, 32, 24, 7, 1, 48),
    };

    /// <summary>A measured starting point a game may choose for a headset: drawn at seven tenths of the headset's size and
    /// upscaled, with lighter shadows, fog and GI and no light or reflections from the screen, which cost both eyes a frame's
    /// time: a game that has it sets them on over this, and both eyes show them. The engine does not apply it itself.</summary>
    public static QualityPreset3D Vr { get; } = new(0.7f, 2048, ShadowFilter3D.Soft, 4, 3, false, 8, false, false, 32, 12, 8, 4, 2, 16);
}
