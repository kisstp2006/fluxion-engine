// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Configuration;

namespace Fluxion.Plugins.XR;

/// <summary>What the player bears in a headset, whatever the game has: kept from run to run, for a game's options menu to offer.</summary>
public static class XrComfort
{
    /// <summary>How much the view's edges darken while the player is moved, from 0 for not at all to 1; less than nought as the game has it.</summary>
    public static readonly FloatCVar Vignette = new("xr.vignette", -1, "How much the view's edges darken while you are moved in a headset, from 0 to 1; -1 as the game has it", CVarFlags.Save, -1, 1);
    /// <summary>What every buzz of the controllers is multiplied by: 0 for none.</summary>
    public static readonly FloatCVar Buzz = new("xr.buzz", 1, "How hard the controllers buzz in your hands, times what the game has; 0 for not at all", CVarFlags.Save, 0, 4);

    /// <summary><paramref name="games"/> vignette, or the player's own.</summary>
    public static float VignetteOver(float games) => Vignette.Value >= 0 ? Vignette.Value : games;

    /// <summary>Has both known to the settings the player saved and to the console, before anything asks for them.</summary>
    internal static void Declare() => _ = (Vignette.Value, Buzz.Value);
}
