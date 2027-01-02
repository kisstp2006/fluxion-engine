// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.Export;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;

namespace Fluxion.Upgrades;

/// <summary>Whether a project works with the engine that it names: it is built, and each of its scenes is opened once by the game's own program, with nothing to see or hear.</summary>
public static class UpgradeCheck
{
    private const string Frames = "2", SceneEnding = ".json", SceneHeader = "\"fluxion_scene\"";
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    /// <param name="building">Called as the build begins.</param>
    /// <param name="opening">Told each scene, from the project's folder, as it is opened.</param>
    /// <returns>What is wrong, in words; empty where all is well.</returns>
    public static IReadOnlyList<string> Run(string project, Action? building = null, Action<string>? opening = null, CancellationToken stop = default)
    {
        building?.Invoke();
        var built = ProjectBuild.Run(Path.Combine(project, ProjectTemplate.GameProject), cancel: stop);
        if (built.AssemblyPath is not { } assembly) return [.. built.Diagnostics.Where(static said => said.Severity == Severity.Error).Select(said => $"{Path.GetRelativePath(project, said.File).Replace('\\', '/')}({said.Line},{said.Column}): {said.Message}").DefaultIfEmpty("The game could not be built")];
        var user = Directory.CreateTempSubdirectory("fluxion-upgrade-").FullName;
        try
        {
            var problems = new List<string>();
            foreach (var scene in ScenesOf(project))
            {
                stop.ThrowIfCancellationRequested();
                opening?.Invoke(scene);
                var game = new SupervisedGame(Path.ChangeExtension(assembly, ".exe"), Longest);
                game.Run(project, ["--project", project, "--user", user, "--headless", "--scene", scene, "--frames", Frames], stop);
                problems.AddRange(game.Faults.Concat(game.Warnings.Where(warning => warning.Contains(scene, StringComparison.OrdinalIgnoreCase))).Select(fault => fault.Contains(scene, StringComparison.OrdinalIgnoreCase) ? fault : $"{scene}: {fault}"));
            }
            return [.. problems.Distinct()];
        }
        finally { Directory.Delete(user, recursive: true); }
    }

    private static IEnumerable<string> ScenesOf(string project) => UpgradeJob.FilesOf(project).Where(file => file.EndsWith(SceneEnding, StringComparison.OrdinalIgnoreCase) && IsScene(Path.Combine(project, file)));

    /// <summary>A scene says so at its beginning.</summary>
    private static bool IsScene(string file)
    {
        using var read = File.OpenText(file);
        Span<char> first = stackalloc char[256];
        return first[..read.ReadBlock(first)].Contains(SceneHeader, StringComparison.Ordinal);
    }
}
