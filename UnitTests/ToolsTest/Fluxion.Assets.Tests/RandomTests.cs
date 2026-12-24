// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;

namespace Fluxion.Assets.Tests;

/// <summary>Whatever happens to a project, an index that followed it says what one made anew says.</summary>
static class RandomTests
{
    private const int ActsBetweenComparisons = 150, MostFiles = 80;
    private static readonly int Acts = TestLength.IsLong ? 10_000 : 300;
    private static readonly string[] Folders = ["", "art/", "art/people/", "door/", "levels/", "é ő/"];
    private static readonly string[] Names = ["hero", "door", "Hero", "a-b", "a_b", "3d", "main", "king 2"];
    private static readonly string[] Endings = [".png", ".json", ".txt", ".glb", ".gltf"];

    public static void Run()
    {
        using var project = new TestProject();
        var random = new Random(int.TryParse(Environment.GetEnvironmentVariable("FLUXION_TEST_SEED"), out var seed) ? seed : 1);
        var index = project.Followed();
        var told = new HashSet<string>();
        var renamed = 0;
        for (var act = 1; act <= Acts; act++)
        {
            if (random.Next(25) == 0) renamed += RenameWithCode(project, index, random, told) ? 1 : 0;
            else Act(project, random, told);
            if (random.Next(4) == 0) Follow(project, ref index, random, told);
            if (act % ActsBetweenComparisons != 0) continue;
            index.Follow(told);
            told.Clear();
            while (index.PutRight(index.Problems.Where(problem => problem.Other is not null)).Paths.Count > 0) { }
            Compare(project, index, act);
            if (TestLength.IsLong && act % 1500 == 0) Console.WriteLine($"         {act} changes");
        }
        Expect.True(renamed > Acts / 100, "renames with their code");
    }

    private static void Follow(TestProject project, ref AssetIndex index, Random random, HashSet<string> told)
    {
        switch (random.Next(12))
        {
            // Closed, with and without having kept what it knew; what happens then nobody tells.
            case 0:
                index.Follow(told);
                index.Keep();
                index = project.Open();
                for (var act = 0; act < 5; act++) Act(project, random, []);
                index.Follow(null);
                break;
            case 1:
                index = project.Open();
                index.Follow(null);
                break;
            case 2:
                index.Follow(null);
                break;
            default:
                index.Follow(told);
                break;
        }
        told.Clear();
        if (random.Next(2) == 0) index.PutRight(index.Problems.Where(problem => problem.IsSure));
    }

    private static void Act(TestProject project, Random random, HashSet<string> told)
    {
        var files = FilesOf(project);
        var file = files.Count > 0 ? files[random.Next(files.Count)] : null;
        var to = NewPath(random);
        if (file is null || files.Count < MostFiles && random.Next(3) == 0)
        {
            if (project.Has(to)) return;
            DeleteBeside(to);
            if (random.Next(4) == 0) project.Write(to, Text(project, random, files, to));
            else project.Add(to, Text(project, random, files, to));
            Tell(to);
            return;
        }
        var isWithId = random.Next(4) != 0;
        switch (random.Next(files.Count >= MostFiles ? 3 : 7))
        {
            case 0 or 1:
                Delete(file);
                if (isWithId) DeleteBeside(file);
                Tell(file);
                break;
            case 2:
                var folder = Folders[random.Next(1, Folders.Length)].TrimEnd('/');
                if (random.Next(6) != 0 || !Directory.Exists(project.Whole(folder))) return;
                var other = folder + random.Next(3);
                if (Directory.Exists(project.Whole(other))) Directory.Delete(project.Whole(other), recursive: true);
                project.Move(folder, other);
                told.Add(project.Whole(folder));
                told.Add(project.Whole(other));
                break;
            case 3:
                if (project.Has(to)) return;
                project.Move(file, to);
                if (isWithId)
                {
                    DeleteBeside(to);
                    foreach (var beside in AssetFiles.Beside)
                        if (project.Has(file + beside)) project.Move(file + beside, to + beside);
                }
                Tell(file);
                Tell(to);
                break;
            case 4:
                if (project.Has(to)) return;
                project.Write(to, "");
                project.Delete(to);
                project.Copy(file, to);
                DeleteBeside(to);
                if (isWithId && project.Has(file + ".uid")) project.Copy(file + ".uid", to + ".uid");
                Tell(to);
                break;
            case 5:
                project.Write(file + ".import", Text(project, random, files, file));
                Tell(file + ".import");
                break;
            default:
                project.Write(file, Text(project, random, files, file));
                Tell(file);
                break;
        }

        void Delete(string path)
        {
            if (project.Has(path)) project.Delete(path);
        }

        void DeleteBeside(string path)
        {
            foreach (var beside in AssetFiles.Beside) Delete(path + beside);
        }

        void Tell(string path)
        {
            told.Add(path);
            foreach (var beside in AssetFiles.Beside) told.Add(project.Whole(path + beside));
        }
    }

    /// <summary>Moves a file, writes what that changes, and looks that all who named something name the same still.</summary>
    private static bool RenameWithCode(TestProject project, AssetIndex index, Random random, HashSet<string> told)
    {
        index.Follow(told);
        told.Clear();
        index.PutRight(index.Problems.Where(problem => problem.Other is not null));
        var assets = index.Files.Where(file => !file.Id.IsNone).ToList();
        if (assets.Count == 0) return false;
        var (from, to) = (assets[random.Next(assets.Count)].Path, NewPath(random));
        // Another kind of file is read in another way.
        to = Path.ChangeExtension(to, Path.GetExtension(from));
        if (random.Next(3) == 0 && from.Contains('/')) (from, to) = (from.Split('/')[0], "renamed " + random.Next(1000));
        var database = new AssetDatabase(project.Root);
        database.Take(index.Assets);
        var changes = NameChanges.Of(index, [new(from, to)]);
        var before = index.Files.ToDictionary(file => file.Path, file => index.Uses(file.Path).Where(used => !used.Id.IsNone).Select(used => used.Id).ToList());
        try { AssetFiles.Move(database, from, to); }
        catch (IOException) { return false; }
        Expect.Same(database.List(), new AssetDatabase(project.Root).List(), "a database that follows a move");
        foreach (var text in changes.Texts()) File.WriteAllBytes(project.Whole(text.FileNow), text.Now);
        index.Follow([from, to, .. changes.Texts().Select(text => text.FileNow)]);
        var byHand = changes.Lines.Where(line => !line.CanChange).Select(line => line.File).ToHashSet();
        foreach (var (file, uses) in before)
        {
            if (byHand.Contains(file) || byHand.Contains(file + ".import")) continue;
            var now = index.Uses(Moved(file)).Select(used => used.Id).ToHashSet();
            Expect.True(uses.TrueForAll(now.Contains), $"{file} names after moving {from} to {to} what it named");
        }
        return true;

        string Moved(string path) => path.Equals(from, StringComparison.OrdinalIgnoreCase) ? to : path.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase) ? to + path[from.Length..] : path;
    }

    private static string NewPath(Random random) => random.Next(5) == 0 ? $"Game/{Names[random.Next(Names.Length)]}.cs" : Folders[random.Next(Folders.Length)] + Names[random.Next(Names.Length)] + Endings[random.Next(Endings.Length)];

    private static List<string> FilesOf(TestProject project) =>
        [.. Directory.EnumerateFiles(project.Root, "*", SearchOption.AllDirectories).Where(file => !AssetFiles.Beside.Contains(Path.GetExtension(file))).Select(file => Path.GetRelativePath(project.Root, file).Replace('\\', '/'))];

    /// <summary>A text that names some files of the project in all ways, and some that are not there.</summary>
    private static string Text(TestProject project, Random random, List<string> files, string path)
    {
        var text = new StringBuilder(random.Next(4) == 0 ? "x" : "{ ");
        for (var names = random.Next(5); names > 0 && files.Count > 0; names--)
        {
            var file = files[random.Next(files.Count)];
            if (path.EndsWith(".gltf", StringComparison.Ordinal) && random.Next(2) == 0)
                text.Append($"\"uri\": \"{Path.GetRelativePath(project.Whole(Path.GetDirectoryName(path)!), project.Whole(file)).Replace('\\', '/')}\", ");
            text.Append(random.Next(4) switch
            {
                0 => $"\"res://{file}\", ",
                1 => $"GameAssets.{Name(random)}.{Name(random)}; ",
                2 => $"GameAssets.{Name(random)}.ToString() ",
                _ => project.Has(file + ".uid") ? $"\"{project.Text(file + ".uid").Trim()}#mesh/0\"\n" : "\n",
            });
        }
        return text.Append(random.Next()).ToString();

        static string Name(Random random) => ((string[])["Art", "Door", "Hero", "People", "AB", "HeroPng", "_3d", "Main", "DoorGlb", "Levels"])[random.Next(10)];
    }

    private static void Compare(TestProject project, AssetIndex index, int act)
    {
        var fresh = AssetIndex.Open(project.Root, project.Kept + " fresh");
        fresh.Follow(null);
        Expect.Same(Told(index), Told(fresh), $"after {act} acts");
        Expect.Same(index.NotUsed([]).Select(file => file.Path), fresh.NotUsed([]).Select(file => file.Path), $"what is not used after {act} acts");
    }

    private static IEnumerable<string> Told(AssetIndex index) =>
        index.Files.Select(file => $"{file} {index.CodeNameOf(file.Path)} uses {string.Join(", ", index.Uses(file.Path).Select(used => used.Path))}; used by {string.Join(", ", index.UsedBy(file.Path))}")
            .Concat(index.Problems.Select(problem => $"{problem.Kind} {problem.Path} {problem.Id} {problem.Name}"));
}
