// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Project;

namespace Fluxion.Export;

/// <summary>Makes a copy of a game that runs on another computer: a plain folder with the game's program, .NET, the
/// project file, scenes and assets, and the licences of what it is made with. Made again into the same folder, it copies
/// only what changed.
/// <code>
/// var export = new GameExport(new ExportOptions { ProjectFolder = game, Folder = "D:/Night Flight" });
/// export.Progressed += progress => bar.Show(progress);
/// var result = await Task.Run(() => export.Run(stop.Token));
/// foreach (var missing in result.Missing) list.Add($"{missing.File} names {missing.Named}");
/// </code></summary>
public sealed class GameExport(ExportOptions options)
{
    /// <summary>Where the program is built, in the project's folder: apart from every other build, and kept, so that the
    /// next export builds only what changed.</summary>
    private const string WorkFolder = ".fluxion/export";

    /// <summary>Comes on the thread that runs the export.</summary>
    public event Action<ExportProgress>? Progressed;

    /// <summary>Makes the copy and returns when it is made, failed or was stopped. What goes wrong is in the result and
    /// not thrown.</summary>
    public ExportResult Run(CancellationToken stop = default)
    {
        try
        {
            return Make(stop);
        }
        catch (OperationCanceledException)
        {
            return new ExportResult(ExportOutcome.Stopped);
        }
        catch (ExportException wrong)
        {
            return new ExportResult(ExportOutcome.Failed) { Faults = wrong.Faults };
        }
        catch (Exception wrong) when (wrong is IOException or UnauthorizedAccessException or FormatException or System.ComponentModel.Win32Exception)
        {
            return new ExportResult(ExportOutcome.Failed) { Faults = [wrong.Message] };
        }
    }

    private ExportResult Make(CancellationToken stop)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.ProjectFolder));
        Tell(ExportStep.Reading, root);
        if (!File.Exists(Path.Combine(root, ProjectFile.FileName))) throw new ExportException($"{root} has no {ProjectFile.FileName}: it is not a game's folder");
        using var project = ProjectFile.FromText(File.ReadAllText(Path.Combine(root, ProjectFile.FileName)));
        var settings = SettingsOf(project);
        var name = project.Name.Length > 0 ? project.Name : Path.GetFileName(root);
        // Before the build, which takes the longest: a folder that is refused is refused at once.
        var folder = ExportFolder.Open(options.Folder, name, root);

        GameProgram program;
        if (options.ProgramFolder is { } published) program = new GameProgram(Path.GetFullPath(published), EngineFolder: null);
        else
        {
            var publish = new ProgramPublish(options, root, Path.Combine(root, WorkFolder), name, project, said => Tell(ExportStep.Publishing, said));
            program = publish.Run(stop);
        }

        var files = new List<ExportFile>();
        var all = ProjectFiles.Of(root, settings);
        // The ids are in one list, which a game reads at once.
        var game = all.Where(path => !path.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase)).ToList();
        files.Add(new ExportFile(AssetDatabase.ListFile, null, AssetDatabase.ListOf(root, all)));
        var programs = program.Files(name, out var start);
        var players = programs.First(file => file.Path == start).Source!;
        var work = Path.Combine(root, WorkFolder);
        void Making(string said) => Tell(ExportStep.MakingAhead, said);
        var made = new PlayersFiles(options.Makers, root, work, new GameDescription(players, root, work, Making, stop), Making);
        foreach (var path in game) files.Add(made.Make(path, stop));
        if (made.Faults.Count > 0) throw new ExportException(made.Faults);
        files.AddRange(programs);
        var ahead = new MadeAhead(root, work, Making);
        if (options.WithMadeAhead) files.AddRange(ahead.Files(players, settings, made.Folder, stop));
        files.AddRange(LicenceFiles.For(files));
        var (copied, removed) = folder.Write(files, (done, path) => Progressed?.Invoke(new(ExportStep.Copying, done, files.Count, path)), stop);

        var check = new AssetCheck(folder.Root, root);
        for (var at = 0; at < game.Count; at++)
        {
            stop.ThrowIfCancellationRequested();
            Progressed?.Invoke(new(ExportStep.Checking, at, game.Count, game[at]));
            check.Read(game[at], made.IsMade(game[at]) ? Path.Combine(root, game[at]) : null);
        }
        var runtime = program.RuntimeNeeded();
        long BytesOf(IEnumerable<ExportFile> some) => some.Sum(file => new FileInfo(Path.Combine(folder.Root, file.Path)).Length);
        return new ExportResult(ExportOutcome.Done)
        {
            Program = Path.Combine(folder.Root, start), WithRuntime = runtime is null, Runtime = runtime ?? "",
            Files = files.Count, Bytes = BytesOf(files),
            MadeAheadBytes = BytesOf(files.Where(file => file.Path.StartsWith(DiskCache.MadeFolder + "/", StringComparison.Ordinal))), NotMadeAhead = ahead.Problems,
            Copied = copied, Removed = removed,
            Missing = check.Missing, OnlyHere = check.OnlyHere, UnusedPlugins = program.PluginsLeftOff(project.EnabledPlugins), HasSecrets = game.Contains(ProjectFiles.Secrets),
        };
    }

    /// <summary>What the project says of its export. A value it cannot have ends the export, where a game would only warn: the copy
    /// would have what its author wants left out.</summary>
    private static ExportSettings SettingsOf(ProjectFile project)
    {
        var descriptor = SettingsCatalog.Find(typeof(ExportSettings))!;
        var settings = project.ReadSettings(descriptor);
        if (!project.TryGetSection(descriptor.Section, out var said)) return (ExportSettings)settings;
        using var read = JsonDocument.Parse(ProjectFile.SectionText(descriptor, settings, secrets: false));
        var wrong = descriptor.Fields.Where(field => said.TryGetProperty(field.Key, out var value) && value.ValueKind != JsonValueKind.Null
            && !(read.RootElement.TryGetProperty(field.Key, out var held) && JsonElement.DeepEquals(value, held)));
        string[] faults = [.. wrong.Select(field => $"{ProjectFile.FileName}: {descriptor.Section}.{field.Key} cannot be {said.GetProperty(field.Key).GetRawText()}")];
        return faults.Length == 0 ? (ExportSettings)settings : throw new ExportException(faults);
    }

    private void Tell(ExportStep step, string about) => Progressed?.Invoke(new(step, 0, 0, about));
}
