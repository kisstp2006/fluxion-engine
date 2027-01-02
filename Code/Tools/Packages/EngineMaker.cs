// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Fluxion.Core.Project;

namespace Fluxion.EnginePackages;

/// <summary>Makes of the engine's source the folder of an installed one: a package of each project that a game can be built with, laid out as NuGet lays them out, so
/// that a build needs no network; the templates; <c>engine.json</c> with what the engine offers; and <c>release.json</c> with what each package was made of.</summary>
/// <param name="target">The new engine's folder.</param>
/// <param name="work">Where all is built. What stands in it is used again.</param>
/// <param name="isTrial">Takes source that is not committed.</param>
internal sealed class EngineMaker(ProjectCatalog source, string target, string work, bool isTrial)
{
    private const string PackingProject = "Code/Tools/Packages/Packages.proj", PackageSettings = "Package/Package.props", ReleaseFile = "release.json";
    private const string PackageExtension = ".nupkg";
    private static readonly JsonWriterOptions Readable = new() { Indented = true };
    /// <summary>How many projects are built at the same time: half of the processors are left to what else is open.</summary>
    private static readonly int AtOnce = Math.Max(2, Environment.ProcessorCount / 2);

    public void Make()
    {
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new IOException($"Choose a new or empty folder. Already in use: {target}");
        var version = source.Version;
        // All that the engine's plugins are made of, each library once; a program that is given away has what it uses of them.
        var all = source.SolutionProjects(source.Modules).Where(project => !HelpsCompiler(project)).ToArray();
        var beside = all.SelectMany(PackedBeside).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var packed = all.Where(project => !beside.Contains(project)).ToArray();
        if (packed.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() > 1) is { } twice)
            throw new InvalidDataException($"Two projects would be the package {twice.Key}: {string.Join(", ", twice)}");
        var commits = packed.ToDictionary(project => project, CommitOf);

        Say($"{packed.Length} packages of Fluxion {version}");
        var packages = Path.Combine(work, "packages");
        // One of an earlier number would be taken for one of these.
        if (Directory.Exists(packages)) Directory.Delete(packages, recursive: true);
        DotNet(["msbuild", Path.Combine(source.EngineFolder, PackingProject), "-nologo", "-v:m", $"-m:{AtOnce}", "-nodeReuse:false"], new()
        {
            ["Packed"] = string.Join(';', packed), ["Beside"] = string.Join(';', beside), ["PackagesVersion"] = version,
            ["PackagesEngine"] = WithSlash(source.EngineFolder), ["PackagesWork"] = work.Replace('\\', '/'),
        });
        var made = Directory.GetFiles(packages, "*" + PackageExtension).ToDictionary(NameIn, StringComparer.OrdinalIgnoreCase);

        Say("unpacking them as NuGet does");
        LayOut(packages, made);
        Say("templates and what the engine offers");
        source.WriteInstalled(target);
        WriteRelease(version, packed, made, commits);
        Say($"done: {target}");
    }

    private static void Say(string what) => Console.WriteLine(what);

    private static string WithSlash(string folder) => Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;

    /// <summary>Whether a project runs in the compiler, as the engine's generators: those are in the packages of whoever is compiled with them.</summary>
    private static bool HelpsCompiler(string project) => XElement.Load(project).Descendants("IsRoslynComponent").Any(says => says.Value.Trim() == "true");

    /// <summary>The projects whose DLLs lie in the package of this one.</summary>
    private static IEnumerable<string> PackedBeside(string project)
    {
        var folder = Path.GetDirectoryName(project)!;
        var settings = Path.Combine(folder, PackageSettings);
        if (!File.Exists(settings)) return [];
        return XElement.Load(settings).Descendants("PackedBeside").Attributes("Include")
            .Select(named => Path.GetFullPath(named.Value.Replace("$(MSBuildThisFileDirectory)", WithSlash(Path.GetDirectoryName(settings)!)), folder));
    }

    private static string NameIn(string package)
    {
        var (name, _) = Split(package);
        return name;
    }

    /// <summary><c>Fluxion.Core.1.0.0-alpha.1.nupkg</c>: the number begins with the first part that is one.</summary>
    private static (string Name, string Version) Split(string package)
    {
        var parts = Path.GetFileNameWithoutExtension(package).Split('.');
        var number = Array.FindIndex(parts, part => part.Length > 0 && char.IsAsciiDigit(part[0]));
        return (string.Join('.', parts[..number]), string.Join('.', parts[number..]));
    }

    /// <summary>Has NuGet restore all packages into the engine's folder, where a build looks for them before it asks the network.</summary>
    private void LayOut(string packages, IReadOnlyDictionary<string, string> made)
    {
        var folder = Path.Combine(work, "restore");
        Directory.CreateDirectory(folder);
        var installed = Path.Combine(target, InstalledEngine.PackagesFolder);
        var project = Path.Combine(folder, "restore.csproj");
        new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup",
                new XElement("TargetFramework", "net10.0"),
                // Nothing of .NET's own is to come along.
                new XElement("DisableImplicitFrameworkReferences", "true"),
                new XElement("RestoreSources", packages),
                new XElement("RestorePackagesPath", installed)),
            new XElement("ItemGroup", made.Keys.Select(name => new XElement("PackageReference", new XAttribute("Include", name), new XAttribute("Version", $"[{Split(made[name]).Version}]")))))
            .Save(project);
        DotNet(["restore", project, "-nologo", "-v:m", "--force"], []);
        foreach (var name in made.Keys)
            if (Path.Combine(installed, name, Split(made[name]).Version, "ahead", "win-x64", name + ".dll") is var ahead && !File.Exists(ahead)) throw new InvalidDataException($"The package {name} is not whole: {ahead} is missing");
        // It is known by what it unpacked; the packed file would be there twice.
        foreach (var package in Directory.GetFiles(installed, "*" + PackageExtension, SearchOption.AllDirectories)) File.Delete(package);
    }

    private void WriteRelease(string version, IEnumerable<string> packed, IReadOnlyDictionary<string, string> made, IReadOnlyDictionary<string, string> commits)
    {
        using var file = File.Create(Path.Combine(target, ReleaseFile));
        using var writer = new Utf8JsonWriter(file, Readable);
        writer.WriteStartObject();
        writer.WriteString("version", version);
        writer.WriteStartArray("packages");
        foreach (var project in packed)
        {
            var (name, number) = Split(made[Path.GetFileNameWithoutExtension(project)]);
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WriteString("version", number);
            writer.WriteString("commit", commits[project]);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private readonly Dictionary<string, string> _commits = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The commit that a project is built of. One that is changed since is taken for a trial alone, and said to be.</summary>
    private string CommitOf(string project)
    {
        var folder = Path.GetDirectoryName(project)!;
        var root = Git(folder, "rev-parse", "--show-toplevel");
        if (_commits.TryGetValue(root, out var known)) return known;
        var commit = Git(root, "rev-parse", "HEAD");
        if (Git(root, "status", "--porcelain").Length > 0)
        {
            if (!isTrial) throw new InvalidDataException($"{root} has changes that are not committed: nobody could say what the packages are made of. Commit them, or make a trial (--trial).");
            commit += " with changes";
        }
        return _commits[root] = commit;
    }

    private static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", ["-C", folder, .. arguments]) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var git = Process.Start(start) ?? throw new IOException("git did not start");
        var said = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();
        return git.ExitCode == 0 ? said : throw new InvalidDataException($"{folder} is in no Git repository: nobody could say what its package is made of");
    }

    private void DotNet(IEnumerable<string> arguments, Dictionary<string, string> environment)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { UseShellExecute = false, WorkingDirectory = source.EngineFolder };
        foreach (var (name, value) in environment) start.Environment[name] = value;
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        using var program = Process.Start(start) ?? throw new IOException("dotnet did not start");
        program.WaitForExit();
        if (program.ExitCode != 0) throw new InvalidDataException("the packages could not be made: see above");
    }
}
