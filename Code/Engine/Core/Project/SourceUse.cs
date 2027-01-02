// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Text;

namespace Fluxion.Core.Project;

/// <summary>What lies in the folder of a project that is built with the engine's source on this computer, beside what it says for everybody: the file that says where
/// the source is, and a solution with the engine's projects, as an IDE restores only what its solution lists. Neither belongs in the project's Git, and both are made
/// anew from the rest whenever they are to be others.</summary>
internal static class SourceUse
{
    private const string Ending = ".Source.slnx", Solution = "*.slnx";

    /// <summary>The files of this sort that a project has.</summary>
    public static IEnumerable<string> FilesIn(string project) =>
        Directory.EnumerateFiles(project, EngineFolders.LocalProps).Concat(Directory.EnumerateFiles(project, "*" + Ending));

    /// <summary>The file that says where the engine's source is.</summary>
    public static byte[] Note(string project, string engine) => Encoding.UTF8.GetBytes($"""
        <Project>
          <!-- On this computer the game is built with this source of the engine, and not with an installed one. It is no file for the project's Git. -->
          <PropertyGroup>
            <{EngineFolders.SourceProperty} Condition="'$({EngineFolders.SourceProperty})' == ''">{SecurityElement.Escape(EngineFolders.NameFor(project, engine))}</{EngineFolders.SourceProperty}>
          </PropertyGroup>
        </Project>

        """.ReplaceLineEndings("\n"));

    /// <summary>The solutions that are to be written: each of the project's own with every project of the engine that the game is built with. None where they are so already.</summary>
    /// <param name="modules">All that the game has of the engine's.</param>
    public static IEnumerable<FileChange> Solutions(string project, ProjectCatalog catalog, IReadOnlyList<ProjectModule> modules)
    {
        foreach (var own in Directory.EnumerateFiles(project, Solution).Where(file => !IsOfSource(file)))
        {
            var path = PathFor(own);
            var solution = new XmlFileText(own);
            var (before, after) = (File.Exists(path) ? File.ReadAllBytes(path) : [], IdeFiles.WithProjects(project, solution, catalog, modules)?.After ?? solution.Bytes);
            if (!before.AsSpan().SequenceEqual(after)) yield return new(path, before, after);
        }
    }

    private static bool IsOfSource(string solution) => solution.EndsWith(Ending, StringComparison.OrdinalIgnoreCase);

    /// <summary>The solution with the engine's projects that goes with one of the project's own.</summary>
    public static string PathFor(string solution) => Path.ChangeExtension(solution, null) + Ending;
}
