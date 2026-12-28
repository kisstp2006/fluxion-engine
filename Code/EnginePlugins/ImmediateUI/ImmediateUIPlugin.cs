// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Platform;

namespace Fluxion.Plugins.ImmediateUI;

/// <summary>The engine's tool interface: Fluxion GUI drawn over the game, with the developer console (its menu, the
/// console, the log, the frame's numbers and the settings) and each system's time, opened by their keys, and the game's own windows through <see cref="ToolInterface.Draw"/>. Turned on
/// by <c>"ImmediateUI"</c> in <c>plugins.enabled</c>.</summary>
[Plugin("Immediate UI", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Tool windows over the game: the console of commands and settings, metrics and the systems' profile.")]
[UsesIfPresent(typeof(AnimationPlugin))]
public sealed class ImmediateUIPlugin : GamePlugin;

/// <summary>The keys that open the tool windows, and how large the interface is drawn.</summary>
[ProjectSettings("immediate_ui", Label = "Immediate UI")]
public sealed class ImmediateUISettings
{
    /// <summary>Opens the developer console. <see cref="Key.Unknown"/> is no key, here and for the others.</summary>
    public Key ConsoleKey = Key.F1;
    /// <summary>Opens the developer console too: the key left of 1.</summary>
    public Key SecondConsoleKey = Key.GraveAccent;
    /// <summary>Opens the menu bar without the console.</summary>
    public Key MenuKey = Key.F9;
    public Key MetricsKey = Key.F2;
    public Key ProfileKey = Key.F3;
    /// <summary>How large the interface's text and widgets are, 1 for as designed.</summary>
    [Usual(0.5, 3)] public float Scale = 1;
}
