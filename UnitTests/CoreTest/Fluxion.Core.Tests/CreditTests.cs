// SPDX-License-Identifier: MIT OR Apache-2.0
// The credits: each says whose work it is, under what licence and where it is from, and nothing of anyone else's is
// in the engine, its libraries or beside the program without one. And the engine's icons.
using System.Reflection;
using Fluxion.Core.Credits;
using Fluxion.Core.Graphics;

internal static partial class Program
{
    /// <summary>What is never the engine's own when it is found among its files.</summary>
    private static readonly string[] FontFiles = ["*.ttf", "*.otf", "*.woff", "*.woff2"];
    private const string OutsideFolder = "ThirdParty";

    private static void Credits()
    {
        string Place(string key) => Path.GetFullPath(typeof(Echo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(item => item.Key == key).Value!);
        var (engine, libraries) = (Place("EngineRoot"), Place("LibrariesRoot"));
        var credits = EngineCredits.All;
        Check(credits.Count > 10, $"there are credits: {credits.Count}");
        foreach (var credit in credits.Prepend(EngineCredits.Engine))
        {
            string[] words = [credit.Name, credit.Use, credit.Author, credit.Licence, credit.Text];
            Check(words.All(word => word.Trim().Length > 0), $"{credit.Name} says all there is to say");
            Check(Uri.TryCreate(credit.Link, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps, $"{credit.Name} says where it is from: {credit.Link}");
            Check(!credit.Text.Contains('\r') && !credit.Text.Contains('\uFFFD'), $"the licence of {credit.Name} is read as it was written");
        }
        Check(credits.Select(credit => credit.Name).Distinct().Count() == credits.Count, "each once");
        Check(credits.Any(credit => credit.IsPublicDomain) && credits.Any(credit => !credit.IsPublicDomain), "some ask for the credit and some, in the public domain, do not");

        string[] covered = [.. credits.SelectMany(credit => credit.Covers)];
        string PathOf(string cover) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(cover.StartsWith("../") ? libraries + cover[3..] : engine + cover));
        // A library's file by its name is one that lies beside the program.
        string[] beside = [.. covered.Where(cover => !cover.Contains('/'))], paths = [.. covered.Except(beside).Select(PathOf)];
        var gone = paths.Where(path => !File.Exists(path) && !Directory.Exists(path)).ToArray();
        Check(gone.Length == 0, $"what a credit is for is there: {string.Join(", ", gone)}");
        string[] roots = [engine, .. LibrariesOf(engine).Select(name => libraries + name)];
        Check(roots.Length > 10 && roots.All(Directory.Exists), $"the engine and its libraries are looked through: {roots.Length}");
        var outside = roots.AsParallel().SelectMany(Outside).ToArray();
        Check(outside.Length > 5, $"there is work of others: {outside.Length}");
        var uncredited = outside.Where(file => !paths.Any(path => file.Equals(path, StringComparison.OrdinalIgnoreCase) || file.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))).ToArray();
        Check(uncredited.Length == 0, $"and none of it is without a credit: {string.Join(", ", uncredited)}");
        var strangers = Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll").Select(path => Path.GetFileName(path)).Where(name => !name.StartsWith("fluxion", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(strangers.Length > 0 && strangers.All(beside.Contains), $"nor is a library beside the program: {string.Join(", ", strangers.Except(beside))}");

        Check(Icons.Font.Length > 100_000 && Icons.Font.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 1, 0, 0]), "the icons' font is in the engine");
        Check(Icons.Home.Length == 1 && Icons.Home[0] >= Icons.First && Icons.Home[0] <= Icons.Last, "and an icon is a character of it");
    }

    /// <summary>The libraries any project of the engine is built from.</summary>
    private static IEnumerable<string> LibrariesOf(string engine) =>
        Directory.EnumerateFiles(engine + "Code", "*.csproj", SearchOption.AllDirectories)
            .SelectMany(project => File.ReadAllText(project).Split("$(FluxionDeps)").Skip(1).Select(rest => rest.Split('/')[0])).Where(name => name.StartsWith("fluxion-")).Distinct();

    /// <summary>The fonts and the folders of outside code among a repository's own files; what builds leave is none.</summary>
    private static IEnumerable<string> Outside(string root)
    {
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (Path.GetFileName(folder) is "bin" or "obj" or "zig-pkg" or "zig-out" or "artifacts" or [ '.', .. ]) continue;
            if (Path.GetFileName(folder) == OutsideFolder)
                foreach (var part in Directory.EnumerateFileSystemEntries(folder)) yield return Path.GetFullPath(part);
            else
                foreach (var found in Outside(folder)) yield return found;
        }
        foreach (var kind in FontFiles)
            foreach (var font in Directory.EnumerateFiles(root, kind)) yield return Path.GetFullPath(font);
    }
}
