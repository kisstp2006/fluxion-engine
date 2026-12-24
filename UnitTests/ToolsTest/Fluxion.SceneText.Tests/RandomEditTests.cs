// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText.Tests;

/// <summary>Many edits made up by a seeded chance on each scene. What each means is worked out beside it on plain JSON,
/// and must be what the text then says.</summary>
static class RandomEditTests
{
    private const int EditsOfEach = 2000, SmallScene = 20_000, ReadEachTime = 100, ReadEvery = 100, ThreadsAtOnce = 3;

    public static void Run(IReadOnlyList<TestScene> scenes) =>
        Parallel.ForEach(scenes.OrderByDescending(scene => scene.Bytes.Length), new ParallelOptions { MaxDegreeOfParallelism = ThreadsAtOnce }, Run);

    private static void Run(TestScene scene)
    {
        var file = SceneFile.Read([.. scene.Bytes], scene.Name);
        var chance = new RandomEdits(file, seed: scene.Bytes.Length);
        var steps = 0;
        for (var number = 0; number < EditsOfEach; number++)
        {
            if (chance.EditOnce() is { } step) steps++;
            else continue;
            // Each touched entity is compared as it is edited; a small scene is read whole again each time at first, and each now and then.
            if (scene.Bytes.Length < SmallScene && number < ReadEachTime || number % ReadEvery == 0) SameScene(file, SceneFile.Read(file.ToBytes(), scene.Name), $"{scene.Name}, edit {number}");
        }
        var last = file.ToBytes();
        SameScene(file, SceneFile.Read(last, scene.Name), scene.Name);
        for (var number = 0; number < steps; number++) file.History.Undo();
        Expect.True(!file.History.CanUndo, $"{scene.Name}: {steps} steps");
        Expect.SameBytes(file.ToBytes(), scene.Bytes, $"{scene.Name}: all undone");
        while (file.History.Redo() is not null) { }
        Expect.SameBytes(file.ToBytes(), last, $"{scene.Name}: all done again");
        BringBack(file, last, scene);
    }

    /// <summary>All of an older version is brought back in one step, after which nothing else is as it was, and one undo gives back the rest.</summary>
    private static void BringBack(SceneFile file, byte[] last, TestScene scene)
    {
        var both = file.Entities.Select(entity => entity.Key).Intersect(SceneFile.Read([.. scene.Bytes], scene.Name).Entities.Select(entity => entity.Key)).ToHashSet();
        var stay = file.Entities.Where(entity => both.Contains(entity.Key)).ToHashSet();
        using (var edit = file.Edit("Bring back"))
        {
            edit.TakeOver(SceneFile.Read([.. scene.Bytes], scene.Name));
            edit.Cancel();
        }
        Expect.SameBytes(file.ToBytes(), last, $"{scene.Name}: brought back and thought better of");
        using (var edit = file.Edit("Bring back"))
        {
            edit.TakeOver(SceneFile.Read([.. scene.Bytes], scene.Name));
            edit.Commit();
        }
        Expect.SameBytes(file.ToBytes(), scene.Bytes, $"{scene.Name}: brought back");
        Expect.True(file.Entities.Where(entity => both.Contains(entity.Key)).All(stay.Contains), $"{scene.Name}: what is in both is the same still");
        file.History.Undo();
        Expect.SameBytes(file.ToBytes(), last, $"{scene.Name}: and undone");
        file.History.Redo();
        Expect.SameBytes(file.ToBytes(), scene.Bytes, $"{scene.Name}: and done again");
        using var nothing = file.Edit("Bring back");
        nothing.TakeOver(SceneFile.Read([.. scene.Bytes], scene.Name));
        Expect.True(nothing.Commit() is null, $"{scene.Name}: the same again is no step");
    }

    private static void SameScene(SceneFile file, SceneFile again, string what)
    {
        Expect.True(file.Entities.Count == again.Entities.Count, $"{what}: as many entities");
        for (var index = 0; index < file.Entities.Count; index++)
        {
            var (one, other) = (file.Entities[index], again.Entities[index]);
            if (one.Parent != other.Parent || one.Name != other.Name || !one.Parts.SequenceEqual(other.Parts)) throw new Exception($"check failed: {what}: entity {index} is another when it is read again");
        }
    }
}
