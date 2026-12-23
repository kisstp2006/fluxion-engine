// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>A place plugins are looked for in: a plugin's own folder, or one with plugins up to two folders deep, as the
/// installed ones lie by id and version.</summary>
/// <param name="FromSource">Its plugins are being written: they are loaded from memory, so that no build finds its DLL held
/// and Windows does not look each new one over first, and they may be reloaded.</param>
/// <param name="Ours">Its plugins come with the program.</param>
public sealed record PluginFolder(string Path, bool FromSource, bool Ours);
