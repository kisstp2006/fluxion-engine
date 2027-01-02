// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Xml.Linq;
using Fluxion.Core.Project;

namespace Fluxion.PluginPackages;

/// <summary>Compiles the two halves of a plugin, each into a DLL of its own, as they are built in the project that they lie in.</summary>
/// <param name="folder">The plugin's, in the folder <c>Plugins</c> of a project.</param>
/// <param name="work">Where all that is made goes.</param>
internal sealed class PluginCompiler(string folder, PackageDescription about, string work)
{
    private const int LinesTold = 12;
    private static readonly string[] References = ["PackageReference", "ProjectReference", "Reference"];

    private readonly string _project = Path.GetFullPath(Path.Combine(folder, "..", ".."));

    /// <returns>The path in the package and the file of each that was made.</returns>
    /// <exception cref="PackageException">It does not compile; the message has the compiler's first lines.</exception>
    public IEnumerable<(string Path, string File)> Compile(Action<string>? said)
    {
        if (HasCode(PluginParts.Engine))
        {
            said?.Invoke("the half for the game");
            var made = Build(EngineProject(), "engine");
            yield return ($"{PluginParts.Engine}/{about.Id}.dll", Path.Combine(made, about.Id + ".dll"));
        }
        if (HasCode(PluginParts.Editor))
        {
            var project = Directory.GetFiles(Path.Combine(folder, PluginParts.Editor), "*.csproj") is [var only] ? only : throw new PackageException($"{Path.Combine(folder, PluginParts.Editor)} needs one C# project for the editor's half.");
            said?.Invoke("the half for the editor");
            var made = Build(project, "editor");
            foreach (var file in Directory.EnumerateFiles(made, "*", SearchOption.AllDirectories).Where(file => Path.GetExtension(file) is not ".pdb" && !file.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase)))
                yield return (PluginParts.Editor + "/" + Path.GetRelativePath(made, file).Replace('\\', '/'), file);
        }
    }

    private bool HasCode(string half) => Path.Combine(folder, half) is var place && Directory.Exists(place) && Directory.EnumerateFiles(place, "*.cs", SearchOption.AllDirectories).Any();

    /// <summary>A project for the engine's half alone, which is otherwise compiled with all other plugins of the game: it takes what theirs refers to. It lies in the game's
    /// own work folder, where it finds the same engine as the game's projects.</summary>
    private string EngineProject()
    {
        var plugins = Path.Combine(_project, ProjectTemplate.PluginsProject);
        var path = Path.Combine(_project, ".fluxion", "packing", about.Id, about.Id + ".csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var references = !File.Exists(plugins) ? [] : XElement.Load(plugins).Descendants().Where(item => References.Contains(item.Name.LocalName)).Select(item => new XElement(item)).ToArray();
        foreach (var included in references.Attributes("Include").Where(included => included.Value.StartsWith('.'))) included.Value = Path.GetFullPath(included.Value, Path.GetDirectoryName(plugins)!);
        new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup", new XElement("AssemblyName", about.Id), new XElement("EnableDefaultItems", "false")),
            new XElement("ItemGroup", new XElement("Compile", new XAttribute("Include", Path.Combine(folder, PluginParts.Engine, "**", "*.cs")))),
            new XElement("ItemGroup", references)).Save(path);
        return path;
    }

    private string Build(string project, string name)
    {
        var made = Path.Combine(work, name);
        var start = new ProcessStartInfo("dotnet", ["build", project, "-c", "Release", "-p:OutputPath=" + BuildValue.OfFolder(made), "-nologo", "-v:q", "-clp:NoSummary", "-nodeReuse:false"])
        {
            WorkingDirectory = _project, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        };
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        using var program = Process.Start(start) ?? throw new PackageException("dotnet could not be started.");
        var told = program.StandardOutput.ReadToEnd();
        program.WaitForExit();
        if (program.ExitCode == 0) return made;
        var lines = told.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct();
        throw new PackageException($"The plugin does not compile:\n{string.Join('\n', lines.Where(line => line.Contains("error", StringComparison.Ordinal)).Take(LinesTold))}");
    }
}
