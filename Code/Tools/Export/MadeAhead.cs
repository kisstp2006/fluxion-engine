// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Rhi;

namespace Fluxion.Export;

/// <summary>What a player's computer would otherwise make at the first start and keep: the game's shaders compiled, its models' and
/// materials' pictures compressed, its meshes' levels and fields. The game's own program makes it here, run once for each graphics
/// interface with nothing to see (<c>--make-ahead</c>), and the copy has it beside the program. A project says for which interfaces,
/// and with an empty list for none:
/// <code>
/// "export": { "graphics": ["d3d12", "d3d11"] }
/// </code>
/// Without it they are made for the interface that <c>rendering.backend</c> names. Shaders are made ahead for Direct3D; Vulkan's
/// and OpenGL's are written as fast as they are read, and each driver's own last step is always the player's.</summary>
internal sealed class MadeAhead(string projectRoot, string workFolder, Action<string> said)
{
    private const string Section = "export", GraphicsKey = "graphics";
    /// <summary>How long a program may take to say, by making the folder, that it makes ahead rather than plays: one that reads its
    /// command line in its own way would play on.</summary>
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromMinutes(1);
    private const int LookEveryMilliseconds = 100;

    private readonly List<string> _problems = [];

    /// <summary>Why something was not made ahead: the player's computer then makes it, as it would without an export.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The files for the copy, made by <paramref name="program"/>.</summary>
    public IReadOnlyList<ExportFile> Files(string program, ProjectFile project, CancellationToken stop)
    {
        var made = Path.Combine(workFolder, DiskCache.MadeFolder);
        // Emptied, as what a game no longer uses would stay in it; what is made is copied from this computer's own, and so again soon.
        if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
        foreach (var graphics in GraphicsOf(project))
        {
            var folder = Path.Combine(workFolder, "making");
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            said($"what is slow to make, for {graphics}");
            if (Run(program, graphics, folder, stop) is { } problem) _problems.Add($"{graphics}: {problem}");
            if (Directory.Exists(folder)) MoveInto(made, folder);
        }
        if (!Directory.Exists(made)) return [];
        return [.. Directory.EnumerateFiles(made, "*", SearchOption.AllDirectories)
            .Select(file => new ExportFile(DiskCache.MadeFolder + "/" + Path.GetRelativePath(made, file).Replace('\\', '/'), file)).OrderBy(file => file.Path, StringComparer.Ordinal)];
    }

    private static IReadOnlyList<Backend> GraphicsOf(ProjectFile project)
    {
        if (project.TryGetSection(Section, out var export) && export.TryGetProperty(GraphicsKey, out var listed))
        {
            if (listed.ValueKind != JsonValueKind.Array) throw Wrong();
            return [.. listed.EnumerateArray().Select(name => name.ValueKind == JsonValueKind.String && Enum.TryParse<Backend>(name.GetString(), ignoreCase: true, out var named) ? named : throw Wrong()).Distinct()];
        }
        // Where a game does not say, it is drawn with Direct3D 11.
        return [project.Settings<RenderingSettings>().Backend is var asked && asked == Backend.Auto ? Backend.D3D11 : asked];

        static ExportException Wrong() => new($"{ProjectFile.FileName}: {Section}.{GraphicsKey} is a list of graphics interfaces, as \"d3d11\", \"d3d12\" and \"vulkan\"");
    }

    /// <summary>Has the program make it into the folder; what went wrong, or null.</summary>
    private string? Run(string program, Backend graphics, string folder, CancellationToken stop)
    {
        var start = new ProcessStartInfo(program, ["--project", projectRoot, "--user", Path.Combine(workFolder, "user"), "--backend", graphics.ToString(), "--make-ahead", folder])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = projectRoot,
        };
        try
        {
            using var game = Process.Start(start) ?? throw new IOException("it did not start");
            var last = "";
            // Both are read as they come, so that neither fills up and holds the program.
            game.OutputDataReceived += (_, line) => Heard(line.Data);
            game.ErrorDataReceived += (_, line) => Heard(line.Data);
            game.BeginOutputReadLine();
            game.BeginErrorReadLine();
            var began = Stopwatch.StartNew();
            while (!game.WaitForExit(LookEveryMilliseconds))
            {
                var isDeaf = began.Elapsed > AnswersWithin && !Directory.Exists(folder);
                if (!isDeaf && !stop.IsCancellationRequested) continue;
                game.Kill(entireProcessTree: true);
                stop.ThrowIfCancellationRequested();
                return "the game's program does not take --make-ahead: it gives its command line to GameApplicationOptions.FromArguments to do so";
            }
            game.WaitForExit();
            return game.ExitCode == 0 ? null : last;

            void Heard(string? line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                // An error's first line says what it is, and those after it where.
                if (!line.StartsWith("   at ", StringComparison.Ordinal)) last = line.Trim();
                said(line.Trim());
            }
        }
        catch (Exception wrong) when (wrong is System.ComponentModel.Win32Exception or IOException)
        {
            return wrong.Message;
        }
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
