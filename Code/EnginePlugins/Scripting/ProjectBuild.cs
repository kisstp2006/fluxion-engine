// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>What building a C# project gave: its assembly and symbols, written by MSBuild or compiled in memory, or
/// what was wrong, with file, line and column.</summary>
public sealed class ProjectBuildResult(string project, string? assemblyPath, IReadOnlyList<Diagnostic> diagnostics)
{
    /// <summary>Code compiled in memory, as <see cref="ProjectCompiler"/> gives it.</summary>
    public ProjectBuildResult(string project, IReadOnlyList<Diagnostic> diagnostics, byte[] image, byte[]? symbols)
        : this(project, null, diagnostics)
    {
        Image = image;
        Symbols = symbols;
    }

    /// <summary>The project file built.</summary>
    public string Project { get; } = project;

    /// <summary>Where the build wrote the project's assembly; null when it failed or compiled in memory.</summary>
    public string? AssemblyPath { get; } = assemblyPath;

    /// <summary>The assembly compiled in memory, and its portable symbols; null for one MSBuild wrote.</summary>
    public byte[]? Image { get; }

    public byte[]? Symbols { get; }

    /// <summary>Every error and warning, as MSBuild said them.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; } = diagnostics;

    public bool Succeeded => AssemblyPath is not null || Image is not null;
}

/// <summary>Builds a C# project with MSBuild, through <c>dotnet build</c>, and reads what it says: the errors and
/// warnings in MSBuild's own form, <c>File.cs(12,5): error CS0103: …</c>, and where the assembly was written.</summary>
public static partial class ProjectBuild
{
    /// <summary>How MSBuild says an error or warning of a file.</summary>
    [GeneratedRegex(@"^\s*(?<file>.+?)\((?<line>\d+),(?<column>\d+)(?:,\d+,\d+)?\): (?<severity>error|warning)(?: (?<code>[A-Za-z]*(?<number>\d+))| ): (?<message>.*?)(?: \[[^\]]+\])?$")]
    private static partial Regex FileDiagnostic();

    /// <summary>How MSBuild says an error of no file, such as a project that cannot be read.</summary>
    [GeneratedRegex(@"^\s*(?<where>.*?) ?: (?<severity>error|warning)(?: (?<code>[A-Za-z]*(?<number>\d+))| ): (?<message>.*?)(?: \[[^\]]+\])?$")]
    private static partial Regex OtherDiagnostic();

    /// <summary>What a compiler and MSBuild say of a file that they cannot write, as another program has it open for a moment: an IDE that builds the same libraries, or a
    /// virus scanner. They do not try again themselves, as MSBuild does with a file that it copies.</summary>
    private static readonly string[] CannotWrite = ["CS0016", "CS2012", "MSB3491"];

    /// <summary>How often a build is begun again that failed for such files alone, and how long after.</summary>
    private const int TimesAgain = 3;
    private static readonly TimeSpan BeforeAgain = TimeSpan.FromSeconds(2);

    /// <summary>The mutexes that are held while MSBuild builds a project, by whichever program of this person started it, in the order they are taken.</summary>
    public static IReadOnlyList<string> TurnsOf(string project) => SharedBuild.TurnsOf(project);

    /// <summary>Builds <paramref name="project"/>, a <c>.csproj</c>, in its Debug configuration, with what it
    /// references. <paramref name="restore"/> false skips the package restore, for a rebuild whose project file has
    /// not changed.</summary>
    public static ProjectBuildResult Run(string project, bool restore = true, CancellationToken cancel = default)
    {
        var (output, succeeded) = Build(project, restore, cancel);
        return Read(project, output, succeeded);
    }

    /// <summary>Builds <paramref name="project"/> once, and gives what that says of it and of
    /// <paramref name="reference"/>, which it references; null for the reference where the build failed or left it out:
    /// it is then to be built alone.</summary>
    public static (ProjectBuildResult Built, ProjectBuildResult? Reference) RunWith(string project, string reference)
    {
        var (output, succeeded) = Build(project, restore: true, default);
        var referenced = Read(reference, output, succeeded);
        return (Read(project, output, succeeded), referenced.Succeeded ? referenced : null);
    }

    /// <summary>Has MSBuild build a game's program and write what the compilers of its project and of the project it references
    /// are given, each into a folder of its own in <paramref name="codeFolder"/>, where no other build reads
    /// or writes. The engine's projects are built as in any build, in the configuration the game is
    /// played in: an engine that is built already is not built once more. It ends with this program, and has a compiler of its own, which compiles
    /// all its projects and ends with it: another build would lose the one they shared. It has the priority of any program: with a lower
    /// one a busy computer never comes to it. Gives what it said.</summary>
    /// <param name="inputsAlone">Writes only what the compilers are given and runs none, for code that does not compile.</param>
    /// <param name="tell">Is told how far it is, on this thread.</param>
    internal static (IReadOnlyList<Diagnostic> Said, bool Succeeded) BuildInto(string codeFolder, string project, bool inputsAlone, Action<BuildProgress>? tell = null)
    {
        var folder = codeFolder.Replace('\\', '/').Replace("%", "%25").Replace(";", "%3B").Replace(",", "%2C");
        var (output, succeeded) = Build(project, restore: true, default, Path.Combine(codeFolder, Path.GetFileNameWithoutExtension(project), "obj"), tell, inputsAlone ? "-t:Compile" : "-t:Build",
            inputsAlone ? "-p:FluxionInputsAlone=true" : "-p:CopyRetryCount=2", "-p:Configuration=Release", "-nodeReuse:false", $"-p:SharedCompilationId=fluxion-{Guid.NewGuid():N}", "-p:FluxionCodeFolder=" + folder);
        return (Read(project, output, succeeded).Diagnostics, succeeded);
    }

    /// <summary>What <c>dotnet build</c> says of a project, and whether it built.</summary>
    /// <param name="intermediate">The folder of its own for intermediate files, where it is built beside others and ends with this program.</param>
    private static (string Output, bool Succeeded) Build(string project, bool restore, CancellationToken cancel, string? intermediate = null, Action<BuildProgress>? tell = null, params ReadOnlySpan<string> options)
    {
        var endsWithUs = intermediate is not null;
        project = Path.GetFullPath(project);
        var follower = tell is null ? null : new BuildFollower(SharedBuild.ProjectsOf(project, intermediate), tell);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(project)!,
            // With a language it is told, dotnet writes so whatever the console's letters are.
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in (string[])["build", project, "-nologo", "-v:m", "-tl:off", "-clp:NoSummary", "-p:GenerateFullPaths=true", SharedBuild.SeveralPrograms])
            start.ArgumentList.Add(argument);
        if (!restore) start.ArgumentList.Add("--no-restore");
        foreach (var option in options) start.ArgumentList.Add(option);
        if (follower is not null)
            foreach (var option in BuildFollower.OptionsOf(SharedBuild.EngineOf(project))) start.ArgumentList.Add(option);
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["DOTNET_NOLOGO"] = "1";
        return SharedBuild.Run(project, intermediate, () => RunPastHeldFiles(project, start, endsWithUs, follower, cancel), cancel);
    }

    private static (string Output, bool Succeeded) RunPastHeldFiles(string project, ProcessStartInfo start, bool endsWithUs, BuildFollower? follower, CancellationToken cancel)
    {
        var built = Run(start, endsWithUs, follower, cancel);
        for (var again = 0; again < TimesAgain && !built.Succeeded && FailedForHeldFiles(project, built.Output); again++)
        {
            if (cancel.WaitHandle.WaitOne(BeforeAgain)) break;
            built = Run(start, endsWithUs, follower, cancel);
        }
        return built;
    }

    private static bool FailedForHeldFiles(string project, string output) =>
        Read(project, output, succeeded: false).Diagnostics.Where(said => said.Severity == Severity.Error)
            .All(error => CannotWrite.Any(code => error.Message.StartsWith(code + ":", StringComparison.Ordinal)));

    private static (string Output, bool Succeeded) Run(ProcessStartInfo start, bool endsWithUs, BuildFollower? follower, CancellationToken cancel)
    {
        follower?.Begin();
        // Its compiler goes on waiting for work after it, with all that it read in memory.
        using var together = endsWithUs ? new EndsWithUs() : null;
        using var build = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start");
        together?.Take(build);
        build.StandardInput.Close();
        var errors = build.StandardError.ReadToEndAsync(cancel);
        var output = new StringBuilder();
        while (build.StandardOutput.ReadLine() is { } line)
            if (follower?.Read(line) != true) output.Append(line).Append('\n');
        build.WaitForExit();
        follower?.End();
        return (output.Append(errors.GetAwaiter().GetResult()).ToString(), build.ExitCode == 0);
    }

    /// <summary>What MSBuild's output says of <paramref name="project"/>'s build: each diagnostic once, and the
    /// assembly from its <c>Name -&gt; path</c> line.</summary>
    public static ProjectBuildResult Read(string project, string output, bool succeeded)
    {
        var said = new HashSet<string>(StringComparer.Ordinal);
        var diagnostics = new List<Diagnostic>();
        string? assembly = null;
        var built = Path.GetFileNameWithoutExtension(project) + " -> ";
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var arrow = line.IndexOf(built, StringComparison.Ordinal);
            if (arrow >= 0 && line.AsSpan(0, arrow).Trim().IsEmpty && line.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                assembly = line[(arrow + built.Length)..].Trim();
                continue;
            }
            if (!said.Add(line)) continue;
            if (FileDiagnostic().Match(line) is { Success: true } inFile)
                diagnostics.Add(new Diagnostic(SeverityOf(inFile), TextOf(inFile),
                    inFile.Groups["file"].Value.Trim(), uint.Parse(inFile.Groups["line"].Value), uint.Parse(inFile.Groups["column"].Value),
                    NumberOf(inFile)));
            else if (OtherDiagnostic().Match(line) is { Success: true } other)
                diagnostics.Add(new Diagnostic(SeverityOf(other), TextOf(other),
                    other.Groups["where"].Value.Trim(), 0, 0, NumberOf(other)));
        }
        if (!succeeded && !diagnostics.Exists(diagnostic => diagnostic.Severity == Severity.Error))
            diagnostics.Add(new Diagnostic(Severity.Error, $"the build failed and said no error. The last it said: {output.Split('\n').LastOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? "nothing"}", project, 0, 0, 0));
        return new ProjectBuildResult(project, succeeded ? assembly : null, diagnostics);
    }

    private static Severity SeverityOf(Match match) => match.Groups["severity"].Value == "error" ? Severity.Error : Severity.Warning;

    /// <summary>What is said, after its code where it has one: a tool that a build runs and a check in a project file may give none.</summary>
    private static string TextOf(Match match) => match.Groups["code"].Success ? $"{match.Groups["code"].Value}: {match.Groups["message"].Value}" : match.Groups["message"].Value;

    private static int NumberOf(Match match) => match.Groups["number"].Success ? int.Parse(match.Groups["number"].Value) : 0;
}
