// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Project;

namespace Fluxion.Export;

/// <summary>Builds the game's program for players with <c>dotnet publish</c>: optimised, without symbols, and, where this
/// computer has the files for it, with .NET and compiled ahead (ReadyToRun). It is built apart from every other build of
/// the game and of the engine, and nothing is fetched from the network for .NET's sake.</summary>
internal sealed class ProgramPublish(ExportOptions options, string projectRoot, string workFolder, string name, ProjectFile project, Action<ExportProgress> progressed)
{
    private const string Configuration = "Release", BaseFramework = "Microsoft.NETCore.App", RuntimePlace = "**RID**";
    private const string CompiledAhead = "PublishReadyToRun", NativeAhead = "PublishAot";
    private const string ErrorMark = ": error ", WarningMark = ": warning ", BuiltMark = " -> ", IconName = "icon.ico", ProjectListEnd = ".nuget.dgspec.json";

    /// <summary>The kind of computer the game is for: this one's, as the engine's native libraries are.</summary>
    private static readonly string Computer = RuntimeInformation.RuntimeIdentifier;

    public GameProgram Run(CancellationToken stop)
    {
        var game = Path.GetFullPath(Path.Combine(projectRoot, options.GameProject));
        if (!File.Exists(game)) throw new ExportException($"there is no {game} to build");
        Say("asking the project what it is built with");
        var (engine, hasRuntime, compiler) = Ask(game, stop);
        var withRuntime = options.WithRuntime && hasRuntime;

        // Emptied, as a build leaves in it what the game no longer uses.
        var program = Path.Combine(workFolder, "program");
        if (Directory.Exists(program)) Directory.Delete(program, recursive: true);
        Directory.CreateDirectory(workFolder);
        var settings = project.Settings<ApplicationSettings>();
        List<string> arguments =
        [
            "publish", game, "--configuration", Configuration, "--runtime", Computer, "--self-contained", withRuntime ? "true" : "false",
            "--artifacts-path", Path.Combine(workFolder, "build"), "--output", program, "-nologo", "-v:m", "-tl:off", "-clp:NoSummary", "-nodeReuse:false",
            // Symbols have the paths of this computer in them.
            "-p:DebugType=none",
            // Each project has the libraries in its folder: one file under many names, rather than hundreds of megabytes.
            "-p:CreateHardLinksForCopyLocalIfPossible=true", "-p:CreateHardLinksForCopyFilesToOutputDirectoryIfPossible=true",
            "-p:CreateHardLinksForAdditionalFilesIfPossible=true", "-p:CreateHardLinksForPublishFilesIfPossible=true",
            "-p:DisableTransitiveFrameworkReferenceDownloads=true",
            // Fluxion.props reads these.
            "-p:FluxionExport=true", "-p:FluxionExportName=" + BuildValue.Of(name), "-p:FluxionExportVersion=" + BuildValue.Of(settings.Version),
        ];
        if (MakeIcon(settings.Icon) is { } icon) arguments.Add("-p:FluxionExportIcon=" + BuildValue.Of(icon));
        // What the game's project or the caller says about it stands.
        if (compiler is { } ahead && !options.BuildArguments.Any(argument => argument.Contains(CompiledAhead) || argument.Contains(NativeAhead)))
        {
            if (ahead.IsHere) arguments.Add($"-p:{CompiledAhead}=true");
            Say(ahead.IsHere ? $"the game's code is compiled ahead with {ahead.Name}, so it starts sooner"
                : $"the game's code is compiled as it runs: {ahead.Name} is not on this computer, which compiling it ahead takes, and nothing is fetched for it");
        }
        arguments.AddRange(options.BuildArguments);

        var (errors, built, count) = (new List<string>(), new HashSet<string>(), 0);
        var code = DotNet(arguments, line =>
        {
            if (line.Contains(ErrorMark, StringComparison.Ordinal) && !errors.Contains(line)) errors.Add(line);
            else if (line.Contains(WarningMark, StringComparison.Ordinal)) Say(line);
            // "Fluxion.Core -> C:/…/Fluxion.Core.dll": one more project is built. The game's own says it once more as it is published.
            else if (line.IndexOf(BuiltMark, StringComparison.Ordinal) is > 0 and var arrow && line[..arrow].Trim() is var project && built.Add(project))
            {
                if (count == 0) count = ProjectsIn(Path.Combine(workFolder, "build", "obj", Path.GetFileNameWithoutExtension(game), Path.GetFileName(game) + ProjectListEnd));
                // What only helps the compiler, as the engine's generators, is not in the list.
                progressed(new(ExportStep.Publishing, built.Count, Math.Max(count, built.Count), project));
            }
        }, stop);
        if (code != 0) throw new ExportException(errors.Count > 0 ? errors : [$"the build failed and said no error: run dotnet publish on {game} to see why"]);
        return new GameProgram(program, engine);
    }

    private void Say(string what) => progressed(new(ExportStep.Publishing, 0, 0, what));

    /// <summary>How many projects a restore lists in the file it writes for itself; nought where it wrote none.</summary>
    private static int ProjectsIn(string list)
    {
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(list));
            return read.RootElement.GetProperty("projects").EnumerateObject().Count();
        }
        catch (Exception unread) when (unread is IOException or JsonException or KeyNotFoundException)
        {
            // It is only not known how far the build is.
            return 0;
        }
    }

    /// <summary>The engine a game is built with; whether this computer has the .NET that would go with it, which is what
    /// NuGet calls a runtime pack, of each framework the game uses; and the package that compiles the game ahead, or the
    /// one that is not here for it: null where the game's project says itself how it is compiled.</summary>
    private (string? Engine, bool HasRuntime, (string Name, bool IsHere)? Compiler) Ask(string game, CancellationToken stop)
    {
        var (answer, errors) = (new System.Text.StringBuilder(), new List<string>());
        var code = DotNet(["msbuild", game, "-nologo", "-p:Configuration=" + Configuration, $"-getProperty:FluxionEngine,TargetFramework,NuGetPackageRoot,NetCoreTargetingPackRoot,{CompiledAhead},{NativeAhead}",
            "-getItem:KnownFrameworkReference,FrameworkReference,KnownCrossgen2Pack"], line =>
        {
            answer.AppendLine(line);
            if (line.Contains(ErrorMark, StringComparison.Ordinal)) errors.Add(line);
        }, stop);
        if (code != 0) throw new ExportException(errors.Count > 0 ? errors : [$"{game} cannot be read as a project"]);
        using var read = JsonDocument.Parse(answer.ToString());
        var (properties, items) = (read.RootElement.GetProperty("Properties"), read.RootElement.GetProperty("Items"));
        string Property(string property) => properties.GetProperty(property).GetString() ?? "";

        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } moved ? moved
            : Property("NuGetPackageRoot") is { Length: > 0 } given ? given
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        // NuGet names its folders in small letters.
        bool IsHere(string pack, string version) =>
            Directory.Exists(Path.Combine(packages, pack.ToLowerInvariant(), version)) || Directory.Exists(Path.Combine(Property("NetCoreTargetingPackRoot"), pack, version));
        var used = items.GetProperty("FrameworkReference").EnumerateArray().Select(framework => framework.GetProperty("Identity").GetString()!).Append(BaseFramework).ToHashSet();
        var known = items.GetProperty("KnownFrameworkReference").EnumerateArray()
            .Where(framework => framework.GetProperty("TargetFramework").GetString() == Property("TargetFramework") && used.Contains(framework.GetProperty("Identity").GetString()!)).ToArray();
        var hasRuntime = known.Length > 0 && Array.TrueForAll(known, framework =>
            IsHere(framework.GetProperty("RuntimePackNamePatterns").GetString()!.Split(';')[0].Replace(RuntimePlace, Computer), framework.GetProperty("LatestRuntimeFrameworkVersion").GetString()!));

        (string, bool)? compiler = null;
        if (Property(CompiledAhead).Length == 0 && !Property(NativeAhead).Equals("true", StringComparison.OrdinalIgnoreCase))
            foreach (var pack in items.GetProperty("KnownCrossgen2Pack").EnumerateArray().Where(pack => pack.GetProperty("TargetFramework").GetString() == Property("TargetFramework")))
            {
                var (name, version) = (pack.GetProperty("Crossgen2PackNamePattern").GetString()!.Replace(RuntimePlace, Computer), pack.GetProperty("Crossgen2PackVersion").GetString()!);
                // It compiles against the files of .NET itself, also for a game that goes without them.
                compiler = hasRuntime ? ($"{name} {version}", IsHere(name, version)) : ($"the runtime pack of {BaseFramework}", false);
            }
        return (Property("FluxionEngine") is { Length: > 0 } engine && ProjectCatalog.IsEngine(engine) ? engine : Installed(), hasRuntime, compiler);
    }

    /// <summary>The installed engine that the project names; null where it names none, or one that is not on this computer.</summary>
    private string? Installed()
    {
        try { return EngineFolders.EngineOf(projectRoot); }
        catch (Exception unknown) when (unknown is IOException or InvalidDataException) { return null; }
    }

    /// <summary>The project's window icon as an icon file, for a program whose C# project names none; null where the
    /// project has no icon, or one that cannot be read, which the game itself says.</summary>
    private string? MakeIcon(string icon)
    {
        if (icon.Length == 0) return null;
        try
        {
            using var files = new Core.Files.GameFiles(projectRoot, Path.Combine(workFolder, "user"));
            var made = Path.Combine(workFolder, IconName);
            var bytes = IconFile.Of(Core.Graphics.PictureFormats.Read(files, icon));
            // A file written again would have the program compiled again.
            if (!File.Exists(made) || !File.ReadAllBytes(made).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(made, bytes);
            return made;
        }
        catch (Exception wrong) when (wrong is IOException or UnauthorizedAccessException or Image.ImageException)
        {
            Say($"the program has no icon of the project's: {wrong.Message}");
            return null;
        }
    }

    /// <summary>Runs <c>dotnet</c> and tells each line it says; ended with all it started when asked to stop.</summary>
    private int DotNet(IEnumerable<string> arguments, Action<string> line, CancellationToken stop)
    {
        var start = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = projectRoot,
        };
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["DOTNET_NOLOGO"] = "1";
        using var program = Process.Start(start) ?? throw new IOException("dotnet did not start");
        program.StandardInput.Close();
        using var stopping = stop.Register(() => End(program));
        // Read beside the output, so that neither fills up and holds the program.
        var errors = program.StandardError.ReadToEndAsync(CancellationToken.None);
        while (program.StandardOutput.ReadLine() is { } said) line(said);
        foreach (var said in errors.GetAwaiter().GetResult().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) line(said);
        program.WaitForExit();
        stop.ThrowIfCancellationRequested();
        return program.ExitCode;
    }

    private static void End(Process program)
    {
        try
        {
            program.Kill(entireProcessTree: true);
        }
        catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It ended by itself meanwhile.
        }
    }
}
