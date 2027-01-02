// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.PluginPackages;

/// <summary>What a file of a plugin is for, by the folder it lies in.</summary>
public enum PackagePart
{
    /// <summary>The license, the description and what else tells of the plugin: they always come along.</summary>
    About,
    /// <summary>The half that runs in the game.</summary>
    Engine,
    /// <summary>The half that runs in the editor.</summary>
    Editor,
    Assets,
    Example,
    /// <summary>C# to read, of a plugin whose halves come compiled.</summary>
    Source,
}

/// <summary>A file of a plugin, with what belongs to it and goes where it goes (<see cref="AssetFiles.Beside"/>).</summary>
/// <param name="Path">From the plugin's folder, with <c>/</c> between the names.</param>
/// <param name="Id">By which scenes name it, for an asset.</param>
/// <param name="Beside">The endings of the files that belong to it.</param>
public sealed record PackageFile(string Path, PackagePart Part, long Size, AssetId? Id, IReadOnlyList<string> Beside)
{
    private static readonly string[] CodeEndings = [".cs", ".dll", ".csproj"];

    /// <summary>Whether it runs, and so who installs it is to trust its author.</summary>
    public bool IsCode => Part != PackagePart.About && CodeEndings.Contains(System.IO.Path.GetExtension(Path), StringComparer.OrdinalIgnoreCase);

    internal static PackagePart PartOf(string path) =>
        path.IndexOf('/') is > 0 and var end && Enum.TryParse<PackagePart>(path.AsSpan(0, end), ignoreCase: true, out var part) ? part : PackagePart.About;
}
