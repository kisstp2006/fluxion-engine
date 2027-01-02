// SPDX-License-Identifier: MIT OR Apache-2.0
// The game's files: res://, user:// made when first written to, program://,
// uid:// through the asset database, the system's own paths, and the player's
// settings file read as the application starts and written back as it ends.
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Vfs;
using GameAssets = Fluxion.Core.Tests.GameAssets;

internal static partial class Program
{
    private const string HeroUid = "uid://0f8fad5b-d9cb-469f-a165-70867728950e";
    private const string BuiltUid = "uid://1b4e28ba-2fa1-41d2-883f-0016d3cca427";

    /// <summary>All that this run writes, which goes once every test is passed.</summary>
    private static readonly string RunFolder = Path.Combine(Path.GetTempPath(), "fluxion-core-tests", $"{Environment.ProcessId}");
    /// <summary>The player's folder for every application a test makes: never the real one in the system's.</summary>
    private static readonly string TestUserFolder = Path.Combine(RunFolder, "user");

    /// <summary>An empty folder of this run's own.</summary>
    private static string NewFolder(string name)
    {
        var folder = Path.Combine(RunFolder, name);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Takes away what the tests wrote. Code that was loaded from there stays until the program is over, and is left.</summary>
    private static void RemoveRunFolder()
    {
        if (!Directory.Exists(RunFolder)) return;
        foreach (var folder in Directory.GetDirectories(RunFolder))
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
            }
        }
        if (!Directory.EnumerateFileSystemEntries(RunFolder).Any()) Directory.Delete(RunFolder);
    }

    private static void FilesBySchemes()
    {
        var project = NewFolder("project");
        var user = Path.Combine(NewFolder("player"), "Game");
        Directory.CreateDirectory(Path.Combine(project, "art"));
        File.WriteAllText(Path.Combine(project, "art", "hero.txt"), "hero");
        using (var files = new GameFiles(project, user))
        {
            Check(files.ReadText("res://art/hero.txt") == "hero", "res:// reads the project's folder");
            Check(files.Exists("res://art/hero.txt"), "a file in the project");
            Check(files.Exists("res://art"), "a folder in the project");
            Check(!files.Exists("res://art/gone.txt"), "what is not in the project");
            Check(Throws<FileNotFoundException>(() => files.ReadBytes("res://art/gone.txt")), "reading what is not there throws");
            Check(!files.TryReadText("user://saves/one.json", out _) && !Directory.Exists(user), "reading the player's files makes no folder");
            files.WriteText("user://saves/one.json", "{}");
            Check(File.ReadAllText(Path.Combine(user, "saves", "one.json")) == "{}", "user:// writes into the player's folder, its folders made");
            Check(files.ReadText("user://saves/one.json") == "{}", "and reads it back");
            files.WriteText("user://saves/one.json", "[]");
            Check(File.ReadAllText(Path.Combine(user, "saves", "one.json")) == "[]" && Directory.GetFiles(Path.Combine(user, "saves")).Length == 1,
                  "written over whole, with nothing left beside it");
            Check(Throws<VfsException>(() => files.WriteText("res://art/new.txt", "new")), "a game does not write its project");
            Check(files.Exists("program://" + Path.GetFileName(Environment.ProcessPath)), "program:// is the running program's folder");
            var own = Path.Combine(project, "own", "text.txt");
            files.WriteText(own, "own");
            Check(files.ReadText(own) == "own" && files.Exists(own), "any other path is the system's own");
            using (new FileStream(own, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check(Throws<UnauthorizedAccessException>(() => files.WriteText(own, "newer")), "a file held by another is not written");
            Check(File.ReadAllText(own) == "own" && Directory.GetFiles(Path.GetDirectoryName(own)!).Length == 1, "and stays as it was, with nothing left beside it");
        }
        using (var editing = new GameFiles(project, user, projectWritable: true))
        {
            editing.WriteText("res://art/new.txt", "new");
            Check(File.ReadAllText(Path.Combine(project, "art", "new.txt")) == "new", "an editor writes the project");
        }
    }

    private static void AssetIds()
    {
        var project = NewFolder("assets");
        foreach (var folder in new[] { "art", "levels", "bin" }) Directory.CreateDirectory(Path.Combine(project, folder));
        File.WriteAllText(Path.Combine(project, "art", "hero.txt"), "hero");
        File.WriteAllText(Path.Combine(project, "art", "hero.txt.uid"), HeroUid + "\n");
        File.WriteAllText(Path.Combine(project, "bin", "built.txt"), "built");
        File.WriteAllText(Path.Combine(project, "bin", "built.txt.uid"), BuiltUid + "\n");

        var hero = AssetId.Parse(HeroUid);
        Check(hero.ToString() == HeroUid && !hero.IsNone && AssetId.None.IsNone, "an id is spelt as its .uid file has it");
        Check(AssetId.TryParse(HeroUid.AsSpan(AssetId.Scheme.Length), out var bare) && bare == hero, "a bare UUID is an id too");
        Check(!AssetId.TryParse("res://art/hero.txt", out _), "a path is not an id");

        var assets = new AssetDatabase(project);
        Check(assets.PathOf(hero) == "res://art/hero.txt", "where an asset is: " + assets.PathOf(hero));
        Check(assets.RelativePathOf(hero) == "art/hero.txt", "from the project's root");
        Check(assets.RelativePath(hero, "res://levels") == "../art/hero.txt", "from another folder: " + assets.RelativePath(hero, "res://levels"));
        Check(assets.FileSystemPathOf(hero) == Path.Combine(project, "art", "hero.txt"), "on the disc");
        Check(assets.TryFindId("res://art/hero.txt", out var found) && found == hero, "and back from its path");
        Check(!assets.TryFindId("res://bin/built.txt", out _) && assets.Count == 1, "what a build makes is passed over");

        File.Move(Path.Combine(project, "art", "hero.txt"), Path.Combine(project, "levels", "hero.txt"));
        File.Move(Path.Combine(project, "art", "hero.txt.uid"), Path.Combine(project, "levels", "hero.txt.uid"));
        assets.Rescan();
        Check(assets.PathOf(hero) == "res://levels/hero.txt", "a file moved with its .uid keeps its id");

        using (File.Open(Path.Combine(project, "levels", "hero.txt.uid"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            assets.Rescan();
            Check(assets.Count == 0, "an id another program is writing waits for the next look");
        }
        assets.Rescan();
        Check(assets.PathOf(hero) == "res://levels/hero.txt", "which finds it");

        File.WriteAllText(Path.Combine(project, "levels", "map.txt"), "map");
        var map = assets.EnsureId("res://levels/map.txt");
        Check(File.ReadAllText(Path.Combine(project, "levels", "map.txt.uid")) == map + "\n", "a new id is written beside its file, one line");
        // What a tool kept from the last time is gone by until something is asked for that is not in it.
        var kept = new AssetDatabase(project);
        kept.Take([(map, "levels/gone.txt")], isWhole: false);
        Check(kept.PathOf(map) == "res://levels/gone.txt", "what was known the last time is found without a search");
        Check(kept.TryFindId("res://levels/map.txt", out var searched) && searched == map && kept.PathOf(map) == "res://levels/map.txt", "and what is not among it is looked for in the project");
        var other = new AssetDatabase(project);
        other.TakeFrom(kept);
        Check(other.PathOf(map) == "res://levels/map.txt" && other.Count == kept.Count, "what one database knows another takes over");
        // Taken over and not yet looked through, it follows what is done here all the same.
        var early = new AssetDatabase(project);
        early.Take([(map, "levels/map.txt")], isWhole: false);
        early.Moved("levels", "stages");
        Check(early.PathOf(map) == "res://stages/map.txt", "a move is followed before the project was looked through: " + early.PathOf(map));
        early.Take([(map, "levels/gone.txt")], isWhole: false);
        AssetFiles.Copy(early, "levels/map.txt", "levels/copied.txt");
        var copied = AssetId.Parse(File.ReadAllText(Path.Combine(project, "levels", "copied.txt.uid")).Trim());
        Check(early.PathOf(map) == "res://levels/gone.txt" && early.PathOf(copied) == "res://levels/copied.txt" && early.PathOf(map) == "res://levels/gone.txt", "and so is a copy, without a look through all of it");
        // One that came with its id since, as from Git, is named by it elsewhere already.
        const string Theirs = "uid://77777777-0000-4000-8000-000000000007";
        File.WriteAllText(Path.Combine(project, "levels", "came.txt"), "came");
        File.WriteAllText(Path.Combine(project, "levels", "came.txt.uid"), Theirs + "\n");
        Check(assets.EnsureId("res://levels/came.txt").ToString() == Theirs && File.ReadAllText(Path.Combine(project, "levels", "came.txt.uid")) == Theirs + "\n" && assets.PathOf(AssetId.Parse(Theirs)) == "res://levels/came.txt",
              "a file that came with its id keeps it");
        Check(assets.EnsureId("res://Levels/Came.txt").ToString() == Theirs, "however its path is written");
        File.Copy(Path.Combine(project, "levels", "came.txt"), Path.Combine(project, "levels", "twin.txt"));
        File.Copy(Path.Combine(project, "levels", "came.txt.uid"), Path.Combine(project, "levels", "twin.txt.uid"));
        Check(assets.EnsureId("res://levels/twin.txt").ToString() != Theirs && assets.PathOf(AssetId.Parse(Theirs)) == "res://levels/came.txt", "but not one that is another file's");
        Check(assets.EnsureId("res://levels/map.txt") == map && new AssetDatabase(project).PathOf(map) == "res://levels/map.txt", "and found again");
        Check(Throws<FileNotFoundException>(() => assets.EnsureId("res://levels/gone.txt")), "no id for a file that is not there");

        using var files = new GameFiles(project, TestUserFolder);
        Check(files.ReadText(HeroUid) == "hero", "uid:// reads an asset wherever it is");
        Check(!files.Exists(BuiltUid) && !files.TryReadText(BuiltUid, out _), "an id no file has is no file");
    }

    private static void GeneratedAssets()
    {
        // The project beside the tests: art/hero.txt and art/hero.json, art/hero-sprites/idle_2.txt, art/hero sprites/run.txt,
        // art/art.txt, levels/3d.txt.
        Check(GameAssets.Art.HeroTxt == AssetId.Parse(HeroUid), "a constant per asset, by its UUID");
        Check(!GameAssets.Art.HeroJson.IsNone && GameAssets.Art.HeroJson != GameAssets.Art.HeroTxt, "files of one name keep their kinds apart");
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        Check(files.ReadText(GameAssets.Art.HeroSprites.Idle2.ToString()).Trim() == "idle", "a folder is a class, a name an identifier");
        Check(files.Assets.PathOf(GameAssets.Levels._3d) == "res://levels/3d.txt", "and a name that starts with a digit too");
        Check(files.ReadText(GameAssets.Art.ArtTxt.ToString()).Trim() == "art", "a file called as its folder has its kind added, as a class has no member of its own name");
        Check(files.ReadText(GameAssets.Art.HeroSprites.Run.ToString()).Trim() == "run", "two folders whose names say the same are one class");
    }

    private static void PlayerSettingsFile()
    {
        var project = NewFolder("settings-project");
        var user = NewFolder("settings");
        var written = Path.Combine(user, "settings.json");
        var volume = new IntCVar("test.files.volume", 5, "How loud.", CVarFlags.Save);
        try
        {
            using (var files = new GameFiles(project, user))
            {
                Check(CVars.LoadFrom(files).Count == 0, "no settings file yet is nothing to load");
                volume.Value = 7;
                CVars.SaveTo(files);
                Check(File.ReadAllText(written).Contains("\"test.files.volume\": \"7\""), "the settings go into user://settings.json");
                volume.Reset();
                CVars.LoadFrom(files);
                Check(volume.Value == 7, "and come back from it");
            }
            var headless = new GameApplicationOptions { Backend = Backend.None, ProjectRoot = project, UserRoot = user };
            volume.Reset();
            using (new GameApplication(headless)) Check(volume.Value == 7, "an application reads the player's settings as it starts");
            File.Delete(written);
            using (new GameApplication(headless)) { }
            Check(!File.Exists(written), "a run that changed no setting writes none");
            using (new GameApplication(headless)) volume.Value = 9;
            Check(File.ReadAllText(written).Contains("\"test.files.volume\": \"9\""), "a run that changed one writes it back as it ends");
        }
        finally
        {
            volume.Reset();
            CVars.Unregister(volume);
        }
    }
}
