// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.PluginPackages;

/// <summary>A package that cannot be made, opened or installed, with the reason in a sentence for a person.</summary>
public sealed class PackageException(string message, Exception? inner = null) : Exception(message, inner);
