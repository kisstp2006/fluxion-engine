// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Assets;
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
        var zip = options.Zip ? CopyZip.Beside(folder.Root, name) : null;

        GameProgram program;
        if (options.ProgramFolder is { } published) program = new GameProgram(Path.GetFullPath(published), EngineFolder: null);
        else
        {
            var publish = new ProgramPublish(options, root, Path.Combine(root, WorkFolder), name, project, progress => Progressed?.Invoke(progress));
            program = publish.Run(stop);
        }

        var all = ProjectFiles.Of(root, settings);
        if (all.Where(ProjectFiles.IsExample).ToArray() is [_, ..] examples)
        {
            var notUsed = NotUsed(root, Path.Combine(root, WorkFolder, "index"), examples);
            // What stands beside an asset begins with its path.
            all = [.. all.Where(path => !ProjectFiles.IsExample(path) || !notUsed.Any(example => path.StartsWith(example, StringComparison.OrdinalIgnoreCase)))];
        }
        // The ids are in one list, which a game reads at once.
        var game = all.Where(path => !path.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase)).ToList();
        List<ExportFile> assets = [new ExportFile(AssetDatabase.ListFile, null, AssetDatabase.ListOf(root, all))];
        var programs = program.Files(name, out var start);
        var players = programs.First(file => file.Path == start).Source!;
        var work = Path.Combine(root, WorkFolder);
        void Making(string said) => Tell(ExportStep.MakingAhead, said);
        var made = new PlayersFiles(options.Makers, root, work, new GameDescription(players, root, work, Making, stop), Making);
        foreach (var path in game) assets.Add(made.Make(path, stop));
        if (made.Faults.Count > 0) throw new ExportException(made.Faults);
        var ahead = new MadeAhead(root, work, progress => Progressed?.Invoke(progress));
        var madeAhead = options.WithMadeAhead ? ahead.Files(players, settings, made.Folder, stop) : [];
        var licences = LicenceFiles.For([.. assets, .. programs, .. madeAhead]);
        var ofRuntime = program.RuntimeFiles();
        var parts = new Dictionary<ExportPartKind, IReadOnlyList<ExportFile>>
        {
            [ExportPartKind.Runtime] = [.. programs.Where(file => ofRuntime.Contains(file.Path))], [ExportPartKind.Program] = [.. programs.Where(file => !ofRuntime.Contains(file.Path)), .. licences],
            [ExportPartKind.Assets] = assets, [ExportPartKind.MadeAhead] = madeAhead,
        };
        ExportFile[] files = [.. parts.Values.SelectMany(static part => part)];
        var (copied, removed) = folder.Write(files, (done, path) => Progressed?.Invoke(new(ExportStep.Copying, done, files.Length, path)), stop);

        var check = new AssetCheck(folder.Root, root);
        for (var at = 0; at < game.Count; at++)
        {
            stop.ThrowIfCancellationRequested();
            Progressed?.Invoke(new(ExportStep.Checking, at, game.Count, game[at]));
            check.Read(game[at], made.IsMade(game[at]) ? Path.Combine(root, game[at]) : null);
        }
        var started = Path.Combine(folder.Root, start);
        var test = new TestStart(started, work, options.TestFrames);
        var picture = "";
        if (options.TestFrames > 0)
        {
            Tell(ExportStep.Starting, started);
            picture = test.Run(stop);
        }
        // What does not start is given to nobody.
        var isPacked = zip is not null && test.Faults.Count == 0;
        if (isPacked) zip!.Write(folder.Root, [.. files.Select(file => file.Path)], (done, path) => Progressed?.Invoke(new(ExportStep.Packing, done, files.Length, path)), stop);

        var runtime = program.RuntimeNeeded();
        ExportPart Counted(ExportPartKind kind) => new(kind, parts[kind].Count, parts[kind].Sum(file => new FileInfo(Path.Combine(folder.Root, file.Path)).Length));
        ExportPart[] counted = [.. parts.Keys.Order().Select(Counted).Where(part => part.Files > 0)];
        return new ExportResult(ExportOutcome.Done)
        {
            Program = started, WithRuntime = runtime is null, Runtime = runtime ?? "", Zip = isPacked ? zip!.File : "",
            Files = files.Length, Bytes = counted.Sum(part => part.Bytes), Parts = counted, NotMadeAhead = ahead.Problems, Licences = licences.Count - 1,
            Copied = copied, Removed = removed, TestedFrames = picture.Length > 0 ? options.TestFrames : 0, TestPicture = picture, TestFaults = test.Faults,
            Missing = check.Missing, OnlyHere = check.OnlyHere, UnusedPlugins = program.PluginsLeftOff(project.EnabledPlugins), HasSecrets = game.Contains(ProjectFiles.Secrets),
            NotUsed = NotUsed(root, Path.Combine(work, "index"), game),
        };
    }

    /// <summary>The files of the copy that nothing leads to: not the project file, not what it leads to, and not the code.</summary>
    private static string[] NotUsed(string root, string keptIn, IReadOnlyList<string> game)
    {
        var index = AssetIndex.Open(root, keptIn);
        index.Follow(null);
        index.Keep();
        var inCopy = game.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. index.NotUsed([]).Select(file => file.Path).Where(inCopy.Contains)];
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
