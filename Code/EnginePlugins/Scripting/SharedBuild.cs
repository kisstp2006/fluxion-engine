// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Project;

namespace Fluxion.Plugins.Scripting;

/// <summary>MSBuild runs that write into folders which games share, those of their engine and of its libraries: one at a time for each such folder, whichever program of
/// this person starts it, and past what an earlier one left half written. Games of engines that have nothing in common are built at the same time.</summary>
internal static class SharedBuild
{
    private const string TurnName = "Fluxion.ProjectBuild.", LibraryFolders = "fluxion-*";

    /// <summary>How MSBuild is told to build a project with several programs, each of which takes one of the engine's projects at a time. They leave half of the
    /// processors to the editor and to what else is open.</summary>
    public static string SeveralPrograms { get; } = $"-m:{Math.Max(2, Environment.ProcessorCount / 2)}";

    /// <summary>The mutexes that are held while a project is built, always taken in this order: two builds at once, as of two editors opened together, would give each other
    /// files written by half. There is one for the engine that the project is built with, and one for each folder with libraries of it.</summary>
    public static IReadOnlyList<string> TurnsOf(string project)
    {
        var game = GameOf(project);
        string[] folders;
        try
        {
            var engine = EngineFolders.EngineOf(game);
            var libraries = Directory.EnumerateDirectories(EngineFolders.LibrariesOf(engine), LibraryFolders).Where(folder => !EngineFolders.IsEngine(folder));
            folders = [Real(engine), .. libraries.Select(library => Path.GetDirectoryName(Real(library))!)];
        }
        // It has no engine, and its build will say so.
        catch (Exception unknown) when (unknown is IOException or UnauthorizedAccessException or InvalidDataException) { folders = [Real(game)]; }
        return [.. folders.Distinct(StringComparer.OrdinalIgnoreCase).Select(NameOf).Order(StringComparer.Ordinal)];
    }

    /// <summary>The folder of the engine that a project is built with; null where the game's folder says none.</summary>
    public static string? EngineOf(string project)
    {
        try { return EngineFolders.EngineOf(GameOf(project)); }
        catch (Exception unknown) when (unknown is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>The nearest folder above a project that says what it is built with, or else the project's own.</summary>
    private static string GameOf(string project)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(project))!;
        for (var above = new DirectoryInfo(folder); above is not null; above = above.Parent)
            if (File.Exists(Path.Combine(above.FullName, EngineFolders.BuildProps))) return above.FullName;
        return folder;
    }

    private static string NameOf(string folder) => TurnName + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())));

    /// <summary>A folder by the one path that leads there through no link.</summary>
    private static string Real(string folder)
    {
        var at = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
        if (at.LinkTarget is not null) at = at.ResolveLinkTarget(returnFinalTarget: true) as DirectoryInfo ?? at;
        return at.Parent is { } parent ? Path.Combine(Real(parent.FullName), at.Name) : at.FullName;
    }

    /// <summary>The file in a project's folder for intermediate files by which a restore says all projects that are built with it.</summary>
    internal static string ProjectsOf(string project, string? intermediate) =>
        Path.Combine(intermediate ?? Path.Combine(Path.GetDirectoryName(project)!, "obj"), Path.GetFileName(project) + ".nuget.dgspec.json");

    /// <summary>Runs a build once it is its turn, on this thread.</summary>
    /// <param name="intermediate">The project's folder for intermediate files, where it is not the usual one.</param>
    public static T Run<T>(string project, string? intermediate, Func<T> build, CancellationToken cancel)
    {
        var held = new Stack<Mutex>();
        try
        {
            foreach (var name in TurnsOf(project))
            {
                var turn = new Mutex(false, name);
                try { WaitFor(turn, cancel); }
                catch (OperationCanceledException)
                {
                    turn.Dispose();
                    throw;
                }
                held.Push(turn);
            }
            // Before a project's first build they are not known.
            var projects = ProjectsOf(project, intermediate);
            var areKnown = File.Exists(projects);
            if (areKnown) TakeOutWhatWasCut(projects);
            var built = build();
            return areKnown || TakeOutWhatWasCut(projects) == 0 ? built : build();
        }
        finally
        {
            while (held.TryPop(out var turn))
            {
                turn.ReleaseMutex();
                turn.Dispose();
            }
        }
    }

    private static void WaitFor(Mutex turn, CancellationToken cancel)
    {
        try
        {
            if (WaitHandle.WaitAny([turn, cancel.WaitHandle]) != 0) throw new OperationCanceledException(cancel);
        }
        // Whoever had it was ended meanwhile, and its build with it.
        catch (AbandonedMutexException) { }
    }

    /// <summary>Deletes the assemblies that a compiler did not write to their end, as it was ended meanwhile, with the program that built or with the computer. MSBuild takes
    /// them for built, being newer than their sources, and gives them to every game from then on.</summary>
    /// <returns>How many there were.</returns>
    private static int TakeOutWhatWasCut(string projects)
    {
        var cut = 0;
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(projects));
            foreach (var project in read.RootElement.GetProperty("projects").EnumerateObject())
                if (project.Value.TryGetProperty("restore", out var its) && its.TryGetProperty("outputPath", out var folder) && Directory.Exists(folder.GetString()))
                    foreach (var assembly in Directory.EnumerateFiles(folder.GetString()!, "*.dll", SearchOption.AllDirectories))
                        if (TakeOutIfCut(assembly)) cut++;
        }
        // A list that cannot be read is written anew by the build.
        catch (Exception held) when (held is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { }
        return cut;
    }

    private static bool TakeOutIfCut(string assembly)
    {
        try
        {
            using (var file = File.OpenRead(assembly))
                if (IsWhole(file)) return false;
            File.Delete(assembly);
            return true;
        }
        // Another program, as an IDE, is writing it just now.
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsWhole(FileStream assembly)
    {
        try
        {
            using var reader = new PEReader(assembly, PEStreamOptions.LeaveOpen);
            // One that is all zeros, as after the computer lost its power, is read as an object file with nothing in it.
            return !reader.PEHeaders.IsCoffOnly && reader.PEHeaders.SectionHeaders.All(section => (long)section.PointerToRawData + section.SizeOfRawData <= assembly.Length);
        }
        catch (BadImageFormatException) { return false; }
    }
}
