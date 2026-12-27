// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Fluxion.Plugins.Scripting;

/// <summary>MSBuild runs that write into folders which every game shares, those of the engine's projects: one at a time, whichever program of this person starts it, and
/// past what an earlier one left half written.</summary>
internal static class SharedBuild
{
    /// <summary>The mutex held while MSBuild runs: two at once, as of two editors opened together, would give each other files written by half.</summary>
    public const string TurnName = "Fluxion.ProjectBuild";

    /// <summary>The file in a project's folder for intermediate files by which a restore says all projects that are built with it.</summary>
    public static string ProjectsOf(string project, string? intermediate = null) =>
        Path.Combine(intermediate ?? Path.Combine(Path.GetDirectoryName(project)!, "obj"), Path.GetFileName(project) + ".nuget.dgspec.json");

    /// <summary>Runs a build once it is its turn, on this thread.</summary>
    /// <param name="projects">Where <see cref="ProjectsOf"/> has them. Before a project's first build they are not known.</param>
    public static T Run<T>(string projects, Func<T> build, CancellationToken cancel)
    {
        using var turn = new Mutex(false, TurnName);
        WaitFor(turn, cancel);
        try
        {
            var areKnown = File.Exists(projects);
            if (areKnown) TakeOutWhatWasCut(projects);
            var built = build();
            return areKnown || TakeOutWhatWasCut(projects) == 0 ? built : build();
        }
        finally { turn.ReleaseMutex(); }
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
