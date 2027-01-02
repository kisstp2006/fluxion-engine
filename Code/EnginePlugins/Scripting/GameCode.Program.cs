// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.RegularExpressions;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>The program that lies in the code's own folder: MSBuild made it with all that it needs beside it, and the game's own
/// code in it is written anew with each compile here. So a save is played without another build, and one of the engine is asked
/// for only when a file of it changed.</summary>
internal sealed partial class GameCode
{
    private const string Aside = ".aside";

    /// <summary>What a project file has only MSBuild do: tasks of its own, files with more of it but for the engine's own, and warnings
    /// that are errors. A program compiled here would lack it.</summary>
    [GeneratedRegex("""<UsingTask\s|<Target\s(?![^>]*Name="Fluxion)|<Import\s(?![^>]*Fluxion\.(?:local\.)?(?:props|targets)")|BuildEvent>|WarningsAsErrors|CodeAnalysisRuleSet|[=:]\s*error\b""", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyByMSBuild();

    /// <summary>When MSBuild began with the program that is there, until that is known to be whole.</summary>
    private DateTime? _programBegun;
    /// <summary>What MSBuild said of it then, the warnings of all that it compiled, until the compile it was asked for is over.</summary>
    private IReadOnlyList<Diagnostic>? _programSaid;
    private bool _isProgramWanted;

    /// <summary>The program of the files as last looked at and compiled, to be started as it is; null where only a build of the
    /// project itself makes it whole, or where it was not made.</summary>
    public string? Program() => _projects[^1].Compiler is { } game && !NeedsMSBuild() && IsProgramWhole() ? game.OutputPath : null;

    /// <summary>Whether a program that is not whole can be made so by building it anew, as when a file of the engine or one that lies
    /// beside the program is another by now. The next compile has MSBuild do so.</summary>
    public bool WantsProgram() => _isProgramWanted = _projects[^1].Compiler is not null && !NeedsMSBuild();

    private string ProgramFile => Path.Combine(codeFolder, "whole-program.txt");

    private bool IsProgramWhole() => File.Exists(ProgramFile) && File.Exists(_projects[^1].Compiler!.OutputPath) && File.ReadAllText(ProgramFile) == IdOf(ProgramSources());

    /// <summary>Builds the program and writes what the compilers are given, or only that where the code has an error, or where a game
    /// that runs holds a file; what was wrong with a project file, or null.</summary>
    private ProjectBuildResult? Build()
    {
        var didEnd = File.Exists(ProgramFile);
        File.Delete(ProgramFile);
        _programBegun = null;
        if (!SaysOnlyByMSBuild())
        {
            if (!didEnd) TakeOutProgram();
            var begun = DateTime.UtcNow;
            var (said, succeeded) = ProjectBuild.BuildInto(codeFolder, _projects[^1].Path, inputsAlone: false, tell);
            if (succeeded)
            {
                (_programBegun, _programSaid) = (begun, said);
                return null;
            }
        }
        return WriteInputs();
    }

    /// <summary>Takes away the program of a build that is not known to have come to its end. A file that was being copied then has its whole length but
    /// not all that belongs in it, and is newer than what it is a copy of, so MSBuild would leave it as it is for ever.</summary>
    private void TakeOutProgram()
    {
        var folder = Path.Combine(codeFolder, Path.GetFileNameWithoutExtension(_projects[^1].Path), "bin");
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            try { File.Delete(file); }
            // What a game that runs holds is whole.
            catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Remembers what the program was built of. One of which a file was written while it was built is not whole.</summary>
    private void KeepProgram()
    {
        if (_programBegun is not { } begun) return;
        _programBegun = null;
        var sources = ProgramSources();
        if (sources.All(file => file.LastWriteTimeUtc < begun)) File.WriteAllText(ProgramFile, IdOf(sources));
    }

    /// <summary>All the program is made of but the game's own code and project files, which are followed anyway: the files of the
    /// engine and its libraries, and what lies beside the program.</summary>
    private List<FileInfo> ProgramSources()
    {
        var made = _projects.Select(project => project.Compiler).OfType<ProjectCompiler>().Select(compiler => compiler.Made).ToList();
        var folders = Uses.Where(used => used.Project.Length > 0).Select(used => EngineFolderOf(used.Project, made)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
        // What the build itself made there, as the program's starter, is none of what it is made of.
        var ownFolder = Path.GetFullPath(codeFolder) + Path.DirectorySeparatorChar;
        return [.. folders.SelectMany(folder => FilesIn(folder, _ => true)), .. made.SelectMany(parts => parts.Beside).Where(file => !file.StartsWith(ownFolder, StringComparison.OrdinalIgnoreCase)).Select(file => new FileInfo(file))];
    }

    /// <summary>The folder of the engine, or of the one of its libraries, that a project lies in; null for another's.</summary>
    private static string? EngineFolderOf(string project, IReadOnlyList<ProjectCompiler.ProgramParts> made)
    {
        foreach (var parts in made)
        {
            if (parts.Engine.Length > 0 && Path.GetRelativePath(parts.Engine, project) is var inEngine && IsInside(inEngine)) return Path.GetFullPath(parts.Engine);
            if (parts.Libraries.Length > 0 && Path.GetRelativePath(parts.Libraries, project) is var inLibrary && IsInside(inLibrary))
                return Path.GetFullPath(inLibrary.Split(Path.DirectorySeparatorChar)[0], parts.Libraries);
        }
        return null;

        static bool IsInside(string relative) => !Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal);
    }

    /// <summary>Whether the game is made of something that is not followed here: another project of its own, files inside its
    /// assembly, or what a project file has MSBuild do.</summary>
    private bool NeedsMSBuild()
    {
        var made = _projects.Select(project => project.Compiler).OfType<ProjectCompiler>().Select(compiler => compiler.Made).ToList();
        return SaysOnlyByMSBuild() || made.Any(parts => parts.Inside.Count > 0)
            || Uses.Select(used => used.Project).Concat(made.SelectMany(parts => parts.Makers)).Any(project => project.Length > 0 && EngineFolderOf(project, made) is null);
    }

    private bool SaysOnlyByMSBuild() => ProjectFiles().Any(file => OnlyByMSBuild().IsMatch(File.ReadAllText(file.FullName)));

    /// <summary>Writes an assembly and its symbols. A game that runs holds the ones there are, which can be laid aside but not
    /// written.</summary>
    private static void Put(ProjectBuildResult built, string assembly)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
        Put(assembly, built.Image!);
        Put(Path.ChangeExtension(assembly, ".pdb"), built.Symbols!);

        static void Put(string file, byte[] bytes)
        {
            try { File.WriteAllBytes(file, bytes); }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException && File.Exists(file))
            {
                File.Move(file, $"{file}.{Guid.NewGuid():N}{Aside}");
                File.WriteAllBytes(file, bytes);
            }
        }
    }

    /// <summary>Takes away what was laid aside for games that have ended by now.</summary>
    private void ClearAside()
    {
        foreach (var folder in _projects.Select(project => Path.GetDirectoryName(project.Compiler?.OutputPath)).OfType<string>().Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(folder, "*" + Aside))
                try { File.Delete(file); }
                catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
    }
}
