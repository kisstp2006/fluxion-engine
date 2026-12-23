// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Plugins.XR;

/// <summary>The project's settings for a headset, in the project file's <c>xr</c> section. Lengths are in metres and
/// angles in degrees.</summary>
[ProjectSettings("xr", Label = "VR headset")]
public sealed class XrSettings
{
    /// <summary>The refresh rate asked of the headset, in hertz; it keeps its own where it does not offer this one. A
    /// game may offer its player the others with <see cref="XrHeadset.RefreshRates"/>.</summary>
    public float RefreshRate = 72;

    /// <summary>Whether the fixed step, physics' among it, runs at the headset's refresh rate while it shows the game, so that
    /// what a hand carries moves in every frame. Without it the game's own rate is kept.</summary>
    public bool StepWithHeadset = true;

    /// <summary>The size in pixels the 2D world, the interface and the tools are drawn at. More pixels than the headset has
    /// over the screen make text small, not sharper.</summary>
    public int ScreenPixelsAcross = 1280, ScreenPixelsDown = 720;

    /// <summary>The big screen a 2D game is played on: how wide it is and how far in front of the player it starts.</summary>
    public float ScreenWidth = 2.5f, ScreenDistance = 2.5f;

    /// <summary>Whether a 3D game's flat layers are shown on a panel before the player.</summary>
    public bool ShowInterface = true;
    /// <summary>That panel: how wide it is, how far away, and how far below the eyes its middle is.</summary>
    public float InterfaceWidth = 1.6f, InterfaceDistance = 1.5f, InterfaceDrop = 0.1f;
    /// <summary>How far the head turns or moves away from the panel before it glides back in front.</summary>
    public float InterfaceTurn = 35, InterfaceReach = 0.5f;

    /// <summary>Whether the hand controllers are a controller and a mouse to the game.</summary>
    public bool ControllersAsGamepad = true, ControllersAsMouse = true;

    /// <summary>Whether the player's bare hands are followed, where the headset can, and stand in for controllers.</summary>
    public bool HandTracking = true;
}
