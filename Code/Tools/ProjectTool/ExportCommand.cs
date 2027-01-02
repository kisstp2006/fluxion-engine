// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Project;
using Fluxion.Export;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion export</c>: a copy of the game that runs on another computer.</summary>
internal static class ExportCommand
{
    public const string Usage = "fluxion export <folder> [--project <the game's folder>] [--zip] [--without-runtime] [--without-made-ahead] [--without-test-start] [-- <arguments for dotnet publish>]";
    private const string Help = """
        Make a copy of the game that runs on another computer, in a new or empty folder outside the project. Into the
        folder of an earlier export, only what changed is copied. Without --project, the game is the one in this folder.

        .NET goes with the game where this computer has the files of it. Where not, or with --without-runtime, the
        player installs it, and the export says which one. The game's code is compiled ahead (ReadyToRun), so that it
        starts sooner, where this computer has the package that does it; the export says whether it was.
        -- -p:PublishReadyToRun=false leaves it out.

        What a player's first start would wait for goes with the game too: its shaders compiled for the graphics
        interfaces that export.graphics in the project file names, its pictures and its meshes. The game's program is run
        for it with nothing to see. --without-made-ahead leaves it out, for a smaller copy.

        The finished copy is then started in its own folder, with nothing to see or hear, and plays a second. What goes
        wrong there is told. --without-test-start leaves that out, as for a computer without a screen.
        --zip packs the copy into one file too, beside its folder, unless it did not start.

        The exit code is 1 when the copy could not be made or does not start, and when a scene names an asset it has not.
        """;
    private const double BytesInMegabyte = 1 << 20;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        if (arguments is ["--help" or "-h"])
        {
            Console.WriteLine(Usage);
            Console.WriteLine(Help);
            return 0;
        }
        var separator = arguments.IndexOf("--");
        var ours = separator < 0 ? arguments : arguments[..separator];
        string? folder = null, project = null;
        var (withRuntime, withMadeAhead, withTest, zip) = (true, true, true, false);
        for (var at = 0; at < ours.Length; at++)
        {
            if (ours[at] == "--project" && project is null && at + 1 < ours.Length) project = ours[++at];
            else if (ours[at] == "--without-runtime") withRuntime = false;
            else if (ours[at] == "--without-made-ahead") withMadeAhead = false;
            else if (ours[at] == "--without-test-start") withTest = false;
            else if (ours[at] == "--zip") zip = true;
            else if (folder is null && !ours[at].StartsWith('-') && !string.IsNullOrWhiteSpace(ours[at])) folder = ours[at];
            else folder = "";
        }
        if (string.IsNullOrEmpty(folder))
        {
            Console.Error.WriteLine("usage: " + Usage);
            return 2;
        }
        project ??= ".";
        if (File.Exists(Path.Combine(project, ProjectFile.FileName)) && !GameFolder.HasGame(project)) return 1;

        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler stopping = (_, pressed) =>
        {
            pressed.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += stopping;
        try
        {
            var export = new GameExport(new ExportOptions
            {
                ProjectFolder = project, Folder = folder, WithRuntime = withRuntime, WithMadeAhead = withMadeAhead, TestFrames = withTest ? ExportOptions.UsualTestFrames : 0, Zip = zip,
                BuildArguments = separator < 0 ? [] : arguments[(separator + 1)..].ToArray(),
            });
            var last = ExportStep.Reading;
            export.Progressed += progress =>
            {
                if (progress.Step is ExportStep.Publishing or ExportStep.MakingAhead) Console.WriteLine(progress.Count > 0 ? $"  {progress.Done} of {progress.Count}: {progress.About}" : "  " + progress.About);
                else if (progress.Step == ExportStep.Starting) Console.WriteLine($"Starting {progress.About}");
                else if (progress.Step != last && progress.Count > 0) Console.WriteLine($"{progress.Step} {progress.Count} files");
                last = progress.Step;
            };
            return Say(export.Run(stop.Token), withRuntime);
        }
        finally
        {
            Console.CancelKeyPress -= stopping;
        }
    }

    private static int Say(ExportResult result, bool runtimeAsked)
    {
        if (result.Outcome != ExportOutcome.Done)
        {
            Console.Error.WriteLine(result.Outcome == ExportOutcome.Stopped ? "Stopped. Export again to go on." : string.Join('\n', result.Faults));
            return 1;
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{result.Program}\n{result.Files} files, {result.Bytes / BytesInMegabyte:0.0} MB: {result.Copied} copied, {result.Removed} taken away, the rest as they were"));
        foreach (var part in result.Parts) Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {part.Bytes / BytesInMegabyte,8:0.0} MB  {Named(part.Kind)}, {part.Files} files"));
        if (result.Zip.Length > 0) Console.WriteLine($"{result.Zip} is the copy in one file");
        if (result.TestedFrames > 0) Console.WriteLine($"The copy was started and played {result.TestedFrames} frames: {result.TestPicture}");
        foreach (var fault in result.TestFaults) Console.Error.WriteLine($"As the copy was started: {fault}");
        foreach (var problem in result.NotMadeAhead) Console.Error.WriteLine($"Not made ahead, and made at the player's first start instead: {problem}");
        if (!result.WithRuntime)
            Console.WriteLine($"The copy is without .NET: the player's computer needs {result.Runtime}." + (runtimeAsked ? " This computer has not the files that would go with the game." : ""));
        if (result.HasSecrets) Console.WriteLine("The secret settings of the project are in the copy: whoever gets it can read them.");
        foreach (var plugin in result.UnusedPlugins) Console.WriteLine($"{plugin} is in the copy and turned off: take it out of {ProjectTemplate.PluginsProject} to leave it out");
        if (result.NotUsed.Count > 0) Console.WriteLine($"Nothing was found that uses these files. Where the game does not need them, export.leave_out in {ProjectFile.FileName} leaves them out:\n  {string.Join("\n  ", result.NotUsed)}");
        foreach (var here in result.OnlyHere) Console.Error.WriteLine($"{here.File} names a place on this computer alone: {here.Named}");
        foreach (var missing in result.Missing) Console.Error.WriteLine($"{missing.File} names {missing.Named}, which is not there");
        return result.Missing.Count > 0 || result.TestFaults.Count > 0 ? 1 : 0;
    }

    private static string Named(ExportPartKind kind) => kind switch
    {
        ExportPartKind.Runtime => ".NET", ExportPartKind.Program => "the engine, its plugins and the game's code", ExportPartKind.Assets => "the project's files",
        _ => "shaders, pictures and meshes made ahead, so that the first start is as fast as the later ones",
    };
}
