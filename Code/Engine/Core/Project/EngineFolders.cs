// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>Where a project's engine and the libraries that it is made of are, as the project's build finds them. The assemblies that build games without
/// the engine have this file too.</summary>
internal static class EngineFolders
{
    /// <summary>The file beside a project's folders that names its engine.</summary>
    public const string BuildProps = "Directory.Build.props";
    public const string EngineProps = "Fluxion.props", LocalProps = "Fluxion.local.props", Libraries = "FluxionDeps";

    public static bool IsEngine(string folder) => File.Exists(Path.Combine(folder, EngineProps));

    /// <summary>A project file or one like it; one that is broken is named.</summary>
    public static XElement Load(string path)
    {
        try { return XElement.Load(path); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"{path}: {error.Message}", error); }
    }

    /// <summary>The engine a project's build uses, as <c>Directory.Build.props</c> of a new project looks for it.</summary>
    public static string EngineOf(string folder)
    {
        var props = Path.Combine(folder, BuildProps);
        string? FromVariable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } set && IsEngine(set) ? set : null;
        if (FromVariable("FluxionEngine") is { } given) return given;
        if (File.Exists(props))
            foreach (var named in Load(props).Descendants("FluxionEngine"))
            {
                var engine = Regex.Replace(named.Value.Trim(), @"\$\(MSBuildThisFileDirectory\)", _ => folder + Path.DirectorySeparatorChar, RegexOptions.IgnoreCase);
                if (engine.Length > 0 && !engine.Contains("$(", StringComparison.Ordinal) && IsEngine(Path.GetFullPath(engine, folder))) return Path.GetFullPath(engine, folder);
            }
        return FromVariable("FLUXION_ENGINE") ?? throw new DirectoryNotFoundException($"{props} names no engine that is there: name it, or set FLUXION_ENGINE to its folder");
    }

    /// <summary>Where the libraries of an engine are: where the computer says, else where the engine's tool noted it as it was built, else beside
    /// the engine.</summary>
    /// <returns>The folder, whole, with a slash at its end.</returns>
    public static string LibrariesOf(string engineFolder)
    {
        var noted = Path.Combine(engineFolder, LocalProps);
        var folder = Environment.GetEnvironmentVariable(Libraries) is { Length: > 0 } said ? said
            : File.Exists(noted) && Load(noted).Descendants(Libraries).FirstOrDefault()?.Value is { } given && Directory.Exists(given) ? given
            : Path.Combine(engineFolder, "..");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
    }
}
