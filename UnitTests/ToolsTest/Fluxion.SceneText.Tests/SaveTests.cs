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
        SeesOtherPrograms(folder.Make("others"));
        LeavesTheOldFileWhole(folder.Make("locked"));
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
        var kept = Directory.GetFiles(Path.Combine(older, "room.json")).Order().Select(each => SceneFile.Open(each).Find(new(Lamp))!.Json("SpotLight3D/intensity")).ToArray();
        Expect.Equal(string.Join(' ', kept), string.Join(' ', Enumerable.Range(Saves - Kept, Kept)), "the last ten, the newest last");
        Expect.Equal(string.Join(' ', Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order()), "older room.json", "and nothing else");
        var elsewhere = Path.Combine(folder, "new folder", "room.json");
        SceneSaver.Save(file, elsewhere, Path.Combine(folder, "older still"));
        Expect.True(File.Exists(elsewhere) && !Directory.Exists(Path.Combine(folder, "older still")), "a new file has no older version");
        SceneSaver.Save(file, path, olderFolder: null);
        Expect.Equal(Directory.GetFiles(older, "*", SearchOption.AllDirectories).Length, Kept, "without a folder none is kept");
    }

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
        File.Delete(path);
        Expect.Equal(SceneSaver.Check(file, path), OnDisk.Gone, "a deleted file is seen");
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
