// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Plugins;
using Fluxion.Renderer3D;

namespace HandheldPresets;

/// <summary>A plugin that has a quality preset of its own, for the project's file to name.</summary>
[Plugin("Handheld presets"), DependsOn(typeof(Renderer3DPlugin))]
public sealed class HandheldPresetsPlugin : GamePlugin;

public sealed class HandheldPresetsService : GameService
{
    public const string Preset = "small screens";
    public const int GlowLevels = 2;

    public HandheldPresetsService(Graphics3D graphics) => graphics.Presets.Add(Preset, QualityPreset3D.Of(Quality3D.Low) with { GlowLevels = GlowLevels });
}
