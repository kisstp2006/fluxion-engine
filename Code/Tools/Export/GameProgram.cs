// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Fluxion.Core.Project;

namespace Fluxion.Export;

/// <summary>A folder with a published program: what of it goes into the copy, and what it needs.</summary>
/// <param name="EngineFolder">The engine it was built with, to know its plugins by; null where nobody says.</param>
internal sealed record GameProgram(string Folder, string? EngineFolder)
{
    private const string SettingsEnd = ".runtimeconfig.json", LibrariesEnd = ".deps.json", RuntimeLibrary = "runtimepack.", ProgramExtension = ".exe", LibraryExtension = ".dll";
    /// <summary>Symbols and the libraries' documentation, which only a debugger and an IDE read.</summary>
    private const string SymbolsExtension = ".pdb", DocumentationExtension = ".xml";

    /// <summary>The file .NET reads as the program starts, <c>MyGame.runtimeconfig.json</c>.</summary>
    private string SettingsFile => Directory.EnumerateFiles(Folder, "*" + SettingsEnd).FirstOrDefault() ?? throw new ExportException($"{Folder} has no program of .NET's");

    /// <summary>The program's files, with the one that starts it called as the game is: <paramref name="start"/>.</summary>
    public IReadOnlyList<ExportFile> Files(string game, out string start)
    {
        var program = Path.GetFileName(SettingsFile)[..^SettingsEnd.Length] + ProgramExtension;
        start = File.Exists(Path.Combine(Folder, program)) ? FileNameOf(game, program) : throw new ExportException($"{Folder} has no {program}");
        var files = new List<ExportFile>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(Folder, file).Replace('\\', '/');
            var extension = Path.GetExtension(path);
            if (extension.Equals(SymbolsExtension, StringComparison.OrdinalIgnoreCase)
                || extension.Equals(DocumentationExtension, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(file, LibraryExtension))) continue;
            files.Add(new ExportFile(path.Equals(program, StringComparison.OrdinalIgnoreCase) ? start : path, file));
        }
        return files;
    }

    /// <summary>Those of its files that are .NET's own and not the game's or the engine's, by their paths; none where the player has to have .NET.</summary>
    public IReadOnlySet<string> RuntimeFiles()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = SettingsFile[..^SettingsEnd.Length] + LibrariesEnd;
        if (!File.Exists(list)) return found;
        using var read = JsonDocument.Parse(File.ReadAllBytes(list));
        foreach (var target in read.RootElement.GetProperty("targets").EnumerateObject())
            foreach (var library in target.Value.EnumerateObject().Where(library => library.Name.StartsWith(RuntimeLibrary, StringComparison.Ordinal)))
                foreach (var kind in (string[])["runtime", "native"])
                    if (library.Value.TryGetProperty(kind, out var files)) found.UnionWith(files.EnumerateObject().Select(file => file.Name));
        return found;
    }

    /// <summary><c>Night Flight.exe</c>: the program finds its library by a name written into it, not by its own.</summary>
    private static string FileNameOf(string game, string otherwise)
    {
        var name = string.Concat(game.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        return name.Length > 0 ? name + ProgramExtension : otherwise;
    }

    /// <summary>The .NET the player's computer needs, <c>Microsoft.NETCore.App 10.0.0</c>; null where it is in the folder.</summary>
    public string? RuntimeNeeded()
    {
        using var settings = JsonDocument.Parse(File.ReadAllBytes(SettingsFile));
        var options = settings.RootElement.GetProperty("runtimeOptions");
        if (options.TryGetProperty("includedFrameworks", out _)) return null;
        var needed = options.TryGetProperty("frameworks", out var several) ? several.EnumerateArray().ToArray() : [options.GetProperty("framework")];
        return string.Join(", ", needed.Select(one => $"{one.GetProperty("name").GetString()} {one.GetProperty("version").GetString()}"));
    }

    /// <summary>The engine's plugins that are in the program without being among <paramref name="enabled"/> or built into
    /// one that is.</summary>
    public IReadOnlyList<string> PluginsLeftOff(IReadOnlyList<string> enabled)
    {
        if (EngineFolder is null) return [];
        var modules = new ProjectCatalog(EngineFolder).Modules.Select(module => (module.Id, Library: Path.GetFileNameWithoutExtension(module.Project))).ToArray();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, library) in modules)
            if (enabled.Contains(id, StringComparer.OrdinalIgnoreCase)) Use(library);
        return [.. modules.Where(module => !used.Contains(module.Library) && File.Exists(PathOf(module.Library))).Select(module => module.Id)];

        string PathOf(string library) => Path.Combine(Folder, library + LibraryExtension);

        // A library and all it is built with.
        void Use(string library)
        {
            if (!used.Add(library) || !File.Exists(PathOf(library))) return;
            using var file = new PEReader(File.OpenRead(PathOf(library)));
            var code = file.GetMetadataReader();
            foreach (var reference in code.AssemblyReferences) Use(code.GetString(code.GetAssemblyReference(reference).Name));
        }
    }
}
