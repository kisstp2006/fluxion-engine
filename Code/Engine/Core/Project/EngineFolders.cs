// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>Where a project's engine and the libraries that it is made of are, as the project's build finds them. The assemblies that build games without
/// the engine have this file too.
///
/// A project names its engine by a number, which one that is installed answers, or the folder of an engine's source that is noted beside it for this computer
/// alone. An older project names the folder of the source itself, and no number.</summary>
internal static class EngineFolders
{
    /// <summary>The file beside a project's folders that names its engine.</summary>
    public const string BuildProps = "Directory.Build.props", BuildTargets = "Directory.Build.targets";
    public const string EngineProps = "Fluxion.props", LocalProps = "Fluxion.local.props", Libraries = "FluxionDeps";
    /// <summary>What a project's build calls the number of its engine, and the folder of the source that stands for it here.</summary>
    public const string VersionProperty = "FluxionVersion", SourceProperty = "FluxionSource";
    /// <summary>The variable that names another folder for the engines that are installed.</summary>
    public const string EnginesVariable = "FluxionEngines";
    private const string BesideProps = "$(MSBuildThisFileDirectory)", InstalledFile = "engine.json";

    public static bool IsEngine(string folder) => IsSource(folder) || File.Exists(Path.Combine(folder, InstalledFile));

    public static bool IsSource(string folder) => File.Exists(Path.Combine(folder, EngineProps));

    /// <summary>An engine's number, which all its packages have.</summary>
    /// <exception cref="InvalidDataException">It does not say one.</exception>
    public static string NumberOf(string engine)
    {
        if (IsSource(engine))
            return Path.Combine(engine, BuildProps) is var props && File.Exists(props) && ValueIn(Load(props), "Version") is { } number ? number
                : throw new InvalidDataException($"{props} says no Version of the engine");
        var installed = Path.Combine(engine, InstalledFile);
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(installed));
            return read.RootElement.GetProperty("version").GetString()!;
        }
        catch (Exception wrong) when (wrong is JsonException or KeyNotFoundException or InvalidOperationException) { throw new InvalidDataException($"{installed}: {wrong.Message}", wrong); }
    }

    /// <summary>The number by which a project names its engine; null for an older one, and for one without C# projects.</summary>
    public static string? VersionNamedBy(string folder) => Path.Combine(folder, BuildProps) is var props && File.Exists(props) ? ValueIn(Load(props), VersionProperty) : null;

    /// <summary>The folder of an engine's source that is noted beside a project; null for none.</summary>
    public static string? SourceNotedBy(string folder) =>
        Path.Combine(folder, LocalProps) is var noted && File.Exists(noted) && ValueIn(Load(noted), SourceProperty) is { } source ? Whole(source, folder) : null;

    /// <summary>Where an engine of this number is installed for this person, whether it is or not.</summary>
    public static string InstalledFolder(string version) =>
        Path.Combine(Environment.GetEnvironmentVariable(EnginesVariable) is { Length: > 0 } moved ? moved
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion", "Engines"), version);

    private static string? ValueIn(XElement props, string property) => props.Descendants(property).FirstOrDefault()?.Value.Trim() is { Length: > 0 } value ? value : null;

    /// <summary>A folder as a file of the project names it.</summary>
    private static string Whole(string named, string folder) =>
        Path.GetFullPath(Regex.Replace(named, Regex.Escape(BesideProps), _ => folder + Path.DirectorySeparatorChar, RegexOptions.IgnoreCase), folder);

    /// <summary>A project file or one like it; one that is broken is named.</summary>
    public static XElement Load(string path)
    {
        try { return XElement.Load(path); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"{path}: {error.Message}", error); }
    }

    /// <summary>The engines that an older project's <c>Directory.Build.props</c> names by their folders, whole ones, in the order they are looked for. They need not be there.</summary>
    public static IEnumerable<(XElement Of, string Engine)> NamedIn(XElement props, string folder)
    {
        foreach (var named in props.Descendants("FluxionEngine"))
            if (named.Value.Trim() is { Length: > 0 } engine && !engine.Replace(BesideProps, "", StringComparison.OrdinalIgnoreCase).Contains("$(", StringComparison.Ordinal)) yield return (named, Whole(engine, folder));
    }

    /// <summary>How a project's <c>Directory.Build.props</c> names an engine: from its own folder, so that both can be moved together, where they are on one drive.</summary>
    public static string NameFor(string folder, string engine)
    {
        var name = Path.GetRelativePath(folder, engine).Replace('\\', '/');
        return Path.IsPathRooted(name) ? name : BesideProps + name;
    }

    /// <summary>The files of an engine's source by which every game is built: where one of them changes, a game is to be built otherwise. An installed engine has none
    /// that change.</summary>
    public static IReadOnlyList<FileInfo> BuildFilesOf(string engine)
    {
        if (!IsSource(engine)) return [];
        var shared = new DirectoryInfo(Path.Combine(engine, "Code", "Engine", "Core", "Package", "buildTransitive"));
        return [.. new DirectoryInfo(engine).EnumerateFiles("Fluxion.*").Where(static file => file.Extension is ".props" or ".targets"), .. shared.Exists ? shared.EnumerateFiles() : []];
    }

    /// <summary>The engine a project's build uses.</summary>
    /// <exception cref="DirectoryNotFoundException">It is not on this computer.</exception>
    public static string EngineOf(string folder)
    {
        string? FromVariable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } set && IsSource(set) ? set : null;
        var props = Path.Combine(folder, BuildProps);
        if (VersionNamedBy(folder) is { } version)
        {
            if (FromVariable(SourceProperty) is { } said) return said;
            if (SourceNotedBy(folder) is { } source)
                return IsSource(source) ? source : throw new DirectoryNotFoundException($"{Path.Combine(folder, LocalProps)} says that the source of the engine is in {source}, where it is not");
            return InstalledFolder(version) is var installed && IsEngine(installed) ? installed : throw new DirectoryNotFoundException($"{props} names Fluxion {version}, which is not installed in {installed}");
        }
        if (FromVariable("FluxionEngine") is { } given) return given;
        if (File.Exists(props) && NamedIn(Load(props), folder).Select(named => named.Engine).FirstOrDefault(IsSource) is { } there) return there;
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
