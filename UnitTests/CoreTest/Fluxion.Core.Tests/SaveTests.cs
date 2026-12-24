// SPDX-License-Identifier: MIT OR Apache-2.0
// A player's saves: a plain object in a named slot, listed with its date, read by
// a later version of the game, deleted, and kept where its file is damaged.
using System.Text.Json;
using System.Text.Json.Serialization;
using Fluxion.Core.Files;

internal static partial class Program
{
    internal sealed class Progress
    {
        public int Level = 1;
        public List<string> Found { get; set; } = [];
        public Vector Place;
        public string AddedLater = "new";
    }

    internal struct Vector
    {
        public float X, Y;
    }

    private static void Saves()
    {
        var user = NewFolder("saves");
        using var files = new GameFiles(NewFolder("saves-project"), user);
        var saves = new SaveSlots<Progress>(files);
        Check(saves.List().Count == 0 && !saves.TryRead("one", out _, out var problem) && problem == SaveProblem.Empty && !saves.Delete("one"), "nothing saved yet");

        saves.Write("one", new Progress { Level = 3, Found = ["key", "lamp"], Place = new Vector { X = 1.5f, Y = -2 } });
        Check(saves.TryRead("one", out var read) && read is { Level: 3, Place: { X: 1.5f, Y: -2 } } && read.Found.SequenceEqual(["key", "lamp"]), "an object comes back as it was");
        Check(saves.Exists("one") && File.Exists(Path.Combine(user, "saves", "one.json")), "in a file of its own");
        Thread.Sleep(20);
        saves.Write("A second one", new Progress());
        var slots = saves.List();
        Check(slots.Select(slot => slot.Name).SequenceEqual(["A second one", "one"]) && slots.All(slot => slot is { Version: 1, Problem: SaveProblem.None } && DateTimeOffset.Now - slot.SavedAt < TimeSpan.FromMinutes(1)),
              "listed with their dates, the last first");
        Check(Throws<ArgumentException>(() => saves.Write("../one", new Progress())) && Throws<ArgumentException>(() => saves.Delete("")), "a slot's name is a file's");

        // A later version counts levels from nought no more, and no longer has what it was told.
        File.WriteAllText(Path.Combine(user, "saves", "old.json"), """{ "version": 1, "saved_at": "2020-01-02T03:04:05Z", "save": { "Level": 4, "Gone": true } }""");
        var later = new SaveSlots<Progress>(files, version: 2, upgrade: (version, save) => save["Level"] = (int)save["Level"]! + version);
        Check(later.TryRead("old", out read) && read is { Level: 5, AddedLater: "new" }, "an older save is brought up to date");
        later.Write("old", read!);
        Check(!saves.TryRead("old", out _, out problem) && problem == SaveProblem.Newer && later.TryRead("old", out read) && read.Level == 5, "and a newer one is left alone by the older game");
        var newer = File.ReadAllText(Path.Combine(user, "saves", "old.json"));
        saves.Write("old", new Progress());
        Check(File.ReadAllText(Path.Combine(user, "saves", "old.newer")) == newer && saves.List().Count == 3, "which keeps a copy, to be there once it saves over it");

        var broken = Path.Combine(user, "saves", "one.json");
        File.WriteAllText(broken, File.ReadAllText(broken)[..40]);
        Check(!saves.TryRead("one", out _, out problem) && problem == SaveProblem.Damaged && File.ReadAllText(Path.Combine(user, "saves", "one.damaged")).Length == 40, "a damaged one is said, and kept");
        Check(saves.List().Single(slot => slot.Name == "one").Problem == SaveProblem.Damaged && saves.List().Count == 3, "and listed as such");
        Check(saves.Delete("one") && !saves.Exists("one") && saves.List().Count == 2, "deleted");

        var compiled = new SaveSlots<Progress>(files, SaveJson.Default.Progress, folder: "user://profiles/");
        compiled.Write("me", new Progress { Level = 9 });
        Check(compiled.TryRead("me", out read) && read.Level == 9 && compiled.List().Count == 1, "in another folder, by a class described as the game is built");
    }

    [JsonSourceGenerationOptions(IncludeFields = true)]
    [JsonSerializable(typeof(Progress))]
    internal sealed partial class SaveJson : JsonSerializerContext;
}
