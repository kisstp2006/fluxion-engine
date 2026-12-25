// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>A scene is saved whole or not at all, and the versions before are kept.</summary>
static class SaveTests
{
    private const int Kept = 10;

    public static void Run()
    {
        using var folder = new TestFolder();
        KeepsOlderVersions(folder.Make("older"));
        KeepsTheNewestWhateverTheClock(folder.Make("clock"));
        SeesOtherPrograms(folder.Make("others"));
        LeavesTheOldFileWhole(folder.Make("locked"));
        MakesNew(folder.Make("new"));
    }

    private static void KeepsOlderVersions(string folder)
    {
        var (path, older) = (Path.Combine(folder, "room.json"), Path.Combine(folder, "older"));
        File.WriteAllText(path, Plain);
        var file = SceneFile.Open(path);
        const int Saves = 13;
        for (var intensity = 1; intensity <= Saves; intensity++)
        {
            Dim(file, intensity);
            SceneSaver.Save(file, path, older);
            Expect.SameBytes(File.ReadAllBytes(path), file.ToBytes(), "what is saved");
        }
        Expect.Equal(Versions(older), string.Join(' ', Enumerable.Range(Saves - Kept, Kept)), "the last ten, the newest last");
        Expect.Equal(string.Join(' ', Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order()), "older room.json", "and nothing else");
        var elsewhere = Path.Combine(folder, "new folder", "room.json");
        SceneSaver.Save(file, elsewhere, Path.Combine(folder, "older still"));
        Expect.True(File.Exists(elsewhere) && !Directory.Exists(Path.Combine(folder, "older still")), "a new file has no older version");
        SceneSaver.Save(file, path, olderFolder: null);
        Expect.Equal(Directory.GetFiles(older, "*", SearchOption.AllDirectories).Length, Kept, "without a folder none is kept");
    }

    /// <summary>A clock set back must not make the newest versions the oldest.</summary>
    private static void KeepsTheNewestWhateverTheClock(string folder)
    {
        var (path, older) = (Path.Combine(folder, "room.json"), Path.Combine(folder, "older"));
        File.WriteAllText(path, Plain);
        var file = SceneFile.Open(path);
        const int Before = 11, After = 3;
        for (var intensity = 1; intensity <= Before; intensity++) SaveDimmed(intensity);
        foreach (var version in Directory.GetFiles(Path.Combine(older, "room.json")))
        {
            var name = Path.GetFileName(version);
            var year = int.Parse(name[..4]);
            File.Move(version, Path.Combine(older, "room.json", $"{year + 1}{name[4..]}"));
        }
        for (var intensity = Before + 1; intensity <= Before + After; intensity++) SaveDimmed(intensity);
        Expect.Equal(Versions(older), string.Join(' ', Enumerable.Range(Before + After - Kept, Kept)), "the last ten, though the clock went back");

        void SaveDimmed(int intensity)
        {
            Dim(file, intensity);
            SceneSaver.Save(file, path, older);
        }
    }

    /// <summary>What the lamp was in each older version, in the order of their names.</summary>
    private static string Versions(string older) =>
        string.Join(' ', Directory.GetFiles(Path.Combine(older, "room.json")).Order(StringComparer.Ordinal).Select(each => SceneFile.Open(each).Find(new(Lamp))!.Json("SpotLight3D/intensity")));

    private static void SeesOtherPrograms(string folder)
    {
        var path = Path.Combine(folder, "room.json");
        File.WriteAllText(path, Plain);
        var file = SceneFile.Open(path);
        Dim(file, 1);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Same, "an edit is no change on the disk");
        SceneSaver.Save(file, path, Path.Combine(folder, "older"));
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Same, "nor is a save");
        File.WriteAllText(path, ByHand);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Changed, "another program's is");
        SceneSaver.Accept(file, path);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Same, "once it is known here it is none");
        File.WriteAllText(path, Plain);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Changed, "but the next one is");
        File.Delete(path);
        SceneSaver.Accept(file, path);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Gone, "a deleted file is seen");
    }

    /// <summary>A new file is there whole or not at all, and never in place of another.</summary>
    private static void MakesNew(string folder)
    {
        var path = Path.Combine(folder, "deep", "new.json");
        SceneSaver.SaveNew("one"u8.ToArray(), path);
        var isRefused = false;
        try { SceneSaver.SaveNew("two"u8.ToArray(), path); }
        catch (IOException) { isRefused = true; }
        Expect.True(isRefused && File.ReadAllText(path) == "one", "one that is there stays");
        Expect.Equal(Directory.GetFiles(Path.GetDirectoryName(path)!).Length, 1, "and nothing is left beside it");
    }

    private static void LeavesTheOldFileWhole(string folder)
    {
        var (path, older) = (Path.Combine(folder, "room.json"), Path.Combine(folder, "older"));
        File.WriteAllText(path, Plain);
        var file = SceneFile.Open(path);
        Dim(file, 1);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) Fails("a file another program holds");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) Fails("a file nobody else may read", isReadable: false);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Fails("a read-only file");
        File.SetAttributes(path, FileAttributes.Normal);
        // The folder of older versions cannot be made where a file stands.
        older = Path.Combine(folder, "a file");
        File.WriteAllText(older, "");
        Fails("an older version that cannot be kept");
        older = Path.Combine(folder, "older");
        Expect.Equal(file.Find(new(Lamp))!.Json("SpotLight3D/intensity"), "1", "the work is still there");
        SceneSaver.Save(file, path, older);
        Expect.SameBytes(File.ReadAllBytes(path), file.ToBytes(), "and is saved once it can be");

        void Fails(string what, bool isReadable = true)
        {
            var before = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            var wrong = Expect.Throws<IOException>(() => SceneSaver.Save(file, path, older), what);
            Expect.True(wrong.Message.Contains(path) && wrong.Message.Contains("not saved"), $"{what} is said: {wrong.Message}");
            if (isReadable) Expect.SameBytes(File.ReadAllBytes(path), Encoding.UTF8.GetBytes(Plain), what + " stays whole");
            Expect.True(Directory.GetFiles(folder, "*", SearchOption.AllDirectories).SequenceEqual(before), what + " leaves nothing behind");
        }
    }

    private static void Dim(SceneFile file, int intensity)
    {
        using var edit = file.Edit("dim");
        edit.Set(new(Lamp), "SpotLight3D/intensity", $"{intensity}");
        edit.Commit();
    }
}
