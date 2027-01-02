// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Rhi;

namespace Fluxion.Export;

/// <summary>What a player's computer would otherwise make at the first start and keep: the game's shaders compiled, its models' and
/// materials' pictures compressed, its meshes' levels and fields. The game's own program makes it here, run once for each graphics
/// interface with nothing to see (<c>--make-ahead</c>), and the copy has it beside the program. A project says for which interfaces:
/// <see cref="ExportSettings.Graphics"/>, or it is the one the game is drawn with by itself. Shaders are made ahead for Direct3D; Vulkan's
/// and OpenGL's are written as fast as they are read, and each driver's own last step is always the player's.</summary>
internal sealed class MadeAhead(string projectRoot, string workFolder, Action<ExportProgress> progressed)
{
    private readonly List<string> _problems = [];

    /// <summary>Why something was not made ahead: the player's computer then makes it, as it would without an export.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The files for the copy, made by <paramref name="program"/>.</summary>
    /// <param name="overlay">A folder with what the copy has otherwise than the project; null where it has nothing so.</param>
    public IReadOnlyList<ExportFile> Files(string program, ExportSettings settings, string? overlay, CancellationToken stop)
    {
        var made = Path.Combine(workFolder, DiskCache.MadeFolder);
        // Emptied, as what a game no longer uses would stay in it; what is made is copied from this computer's own, and so again soon.
        if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
        Backend[] all = settings.Graphics is { } named ? [.. named.Distinct()] : [Backend.Auto];
        for (var at = 0; at < all.Length; at++)
        {
            var (before, graphics) = (at, all[at]);
            var folder = Path.Combine(workFolder, "making");
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            var isNamed = graphics != Backend.Auto;
            progressed(new(ExportStep.MakingAhead, 0, 0, isNamed ? $"what is slow to make, for {graphics}" : "what is slow to make"));
            // The program goes through all the files for each interface.
            void Said(string line) => progressed(MakingAhead.Read(line) is var (file, count, path) ? new(ExportStep.MakingAhead, before * count + file, all.Length * count, path) : new(ExportStep.MakingAhead, 0, 0, line));
            string[] more = overlay is null ? ["--backend", graphics.ToString()] : ["--backend", graphics.ToString(), "--overlay", overlay];
            if (ProgramRun.ForFolder(program, projectRoot, workFolder, "--make-ahead", folder, more, Said, stop) is { } problem) _problems.Add(isNamed ? $"{graphics}: {problem}" : problem);
            if (Directory.Exists(folder)) MoveInto(made, folder);
        }
        if (!Directory.Exists(made)) return [];
        return [.. Directory.EnumerateFiles(made, "*", SearchOption.AllDirectories)
            .Select(file => new ExportFile(DiskCache.MadeFolder + "/" + Path.GetRelativePath(made, file).Replace('\\', '/'), file)).OrderBy(file => file.Path, StringComparer.Ordinal)];
    }

    private static void MoveInto(string made, string from)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(made, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(file, to, overwrite: true);
        }
        Directory.Delete(from, recursive: true);
    }
}
