// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Enumeration;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Project;

namespace Fluxion.Export;

/// <summary>Which files of a project a game reads as it runs, and so go with it: all but the code, what a build makes and
/// what is hidden. A project leaves out more in its project file: <see cref="ExportSettings.LeaveOut"/>.</summary>
internal static class ProjectFiles
{
    public static readonly string Secrets = ProjectFile.SecretsPath[GameFiles.ProjectScheme.Length..];

    /// <summary>What only a build, an IDE or the author reads.</summary>
    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".csproj", ".sln", ".slnx", ".props", ".targets", ".user", ".resx", ".manifest", ".pdb" };
    private static readonly HashSet<string> CodeFiles = new(StringComparer.OrdinalIgnoreCase) { "launchSettings.json", "global.json", "NuGet.config" };
    private const string CodeProject = "*.csproj", IconExtension = ".ico", NotesExtension = ".md", Libraries = ".dll";
    /// <summary>What stands beside the parts of a plugin for whoever installs it or looks at it.</summary>
    private static readonly string[] PluginFiles = ["package.json", "installed.json", "README.md"];

    /// <summary>Their paths from the project's folder, with <c>/</c> between the names, in order.</summary>
    public static IReadOnlyList<string> Of(string root, ExportSettings settings)
    {
        var (found, leftOut) = (new List<string>(), Array.ConvertAll(settings.LeaveOut, pattern => pattern.Replace('\\', '/')));
        Add(root, "");
        // The secret settings are kept out of version control and not out of the game, which could not read them otherwise.
        if (File.Exists(Path.Combine(root, Secrets))) found.Add(Secrets);
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;

        void Add(string folder, string within)
        {
            var hasCode = Directory.EnumerateFiles(folder, CodeProject).Any();
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                var path = within + name;
                // What stands beside an asset goes where the asset goes.
                var asset = name.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase) ? name[..^AssetDatabase.UidExtension.Length] : name;
                var extension = Path.GetExtension(asset);
                if (name.StartsWith('.') || CodeExtensions.Contains(extension) || CodeFiles.Contains(name)) continue;
                // The program's icon is in the program, and what stands at the top to be read is for who builds the game.
                if (hasCode && extension.Equals(IconExtension, StringComparison.OrdinalIgnoreCase)) continue;
                if (within.Length == 0 && extension.Equals(NotesExtension, StringComparison.OrdinalIgnoreCase)) continue;
                if (IsOfPluginAlone(within + asset)) continue;
                if (path != ProjectFile.FileName && Array.Exists(leftOut, pattern => Matches(pattern, path, asset))) continue;
                found.Add(path);
            }
            foreach (var inner in Directory.EnumerateDirectories(folder))
                if (!AssetDatabase.IsPassedOver(Path.GetFileName(inner))) Add(inner, within + Path.GetFileName(inner) + "/");
        }
    }

    /// <summary>Whether only the editor, the author or a person who looks at a plugin reads a file of it. Its DLLs are in the program.</summary>
    private static bool IsOfPluginAlone(string path) => !PluginParts.IsForGame(path)
        || PluginParts.Of(path) == PluginParts.Engine && path.EndsWith(Libraries, StringComparison.OrdinalIgnoreCase)
        || path.Split('/') is [ProjectTemplate.PluginsFolder, _, var file] && PluginFiles.Contains(file, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a file shows how a plugin is used, which a game has only where it uses it itself.</summary>
    public static bool IsExample(string path) => PluginParts.Of(path) == PluginParts.Example;

    private static bool Matches(string pattern, string path, string asset)
    {
        var wholePath = path[..(path.LastIndexOf('/') + 1)] + asset;
        return FileSystemName.MatchesSimpleExpression(pattern, pattern.Contains('/') ? wholePath : asset);
    }
}
