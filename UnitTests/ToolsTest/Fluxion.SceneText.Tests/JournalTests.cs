// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using static Fluxion.SceneText.Tests.TestScenes;

namespace Fluxion.SceneText.Tests;

/// <summary>Work that is not saved is brought back to the byte after its program ends, however it ends.</summary>
static class JournalTests
{
    private const string EditUntilKilledCommand = "edit-until-killed";
    private const int Seed = 5, StepsBeforeTheKill = 60, StepsOfEach = 40;

    public static void Run(IReadOnlyList<TestScene> scenes)
    {
        using var folder = new TestFolder();
        foreach (var scene in Written.Append(scenes.MaxBy(scene => scene.Bytes.Length)!)) BringsBackEachStep(folder.Make("each"), scene);
        BringsBackAfterAKill(folder.Make("killed"));
        LeavesOutATornLine(folder.Make("torn"));
        KeepsApart(folder.Make("apart"));
        GoesOnWithoutTheDisk(folder.Make("full"));
        NobodyWaitsForTheDisk(folder.Make("beside"));
        TellsOfALongTextNotKept(folder.Make("too long"));
        TriesOnceMoreAtTheEnd(folder.Make("end"));
        WritesBeforeOthersHear(folder.Make("others"));
        KeepsADamagedJournal(folder.Make("damaged"));
        BringsBackKeys(folder.Make("keys"));
        GoesWithItsFile(folder.Make("moved"));
        LongTextTests.KeepsAJournal(folder.Make("long"));
    }

    public static bool IsChild(string[] arguments) => arguments is [EditUntilKilledCommand, ..];

    /// <summary>What the killed program does: it edits the scene without end, and says after each step how many it did.</summary>
    public static int EditUntilKilled(string[] arguments)
    {
        var file = SceneFile.Open(arguments[2]);
        using var journal = SceneJournal.Begin(arguments[1], file);
        var some = new SomeSteps(file);
        for (var steps = 1; ; steps++)
        {
            some.DoOne();
            Console.WriteLine(steps);
        }
    }

    private static void BringsBackEachStep(string folder, TestScene scene)
    {
        var file = SceneFile.Read([.. scene.Bytes], scene.Name);
        var some = new SomeSteps(file);
        // Begun in the middle of the work, as after a save: steps from before are undone too.
        for (var step = 0; step < StepsOfEach; step++) some.DoOne();
        var opened = file.ToBytes();
        byte[] beforeLast = [];
        using (SceneJournal.Begin(folder, file))
        {
            for (var step = 0; step < StepsOfEach; step++)
            {
                beforeLast = file.ToBytes();
                some.DoOne();
            }
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost.Steps == StepsOfEach && lost.ScenePath == Path.GetFullPath(scene.Name) && DateTime.Now - lost.Last < TimeSpan.FromMinutes(1), $"{scene.Name}: {lost} is found");
        var restored = lost.Restore();
        Expect.SameBytes(restored.ToBytes(), file.ToBytes(), $"{scene.Name}: brought back");
        Expect.SameBytes(lost.Restore(withoutLast: true).ToBytes(), beforeLast, $"{scene.Name}: brought back without the last step");
        Expect.True(restored.History.NextUndo == file.History.NextUndo && restored.History.NextRedo == file.History.NextRedo, $"{scene.Name}: with the steps to undo and redo");
        while (restored.History.Undo() is not null) { }
        while (file.History.CanUndo && !file.ToBytes().AsSpan().SequenceEqual(restored.ToBytes())) file.History.Undo();
        Expect.SameBytes(restored.ToBytes(), file.ToBytes(), $"{scene.Name}: undone as far as the journal goes");
        lost.Discard();
        Expect.Equal(Directory.GetFiles(folder).Length, 0, "nothing is left of a journal thrown away");
    }

    /// <summary>The scene's file is moved in the middle of the work, and once more.</summary>
    private static void GoesWithItsFile(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(ByHand), Path.Combine(folder, "before.json"));
        var some = new SomeSteps(file);
        byte[] beforeLast;
        var last = Path.Combine(folder, "last.json");
        using (SceneJournal.Begin(folder, file))
        {
            some.DoOne();
            file.MovedTo(Path.Combine(folder, "between.json"));
            beforeLast = file.ToBytes();
            some.DoOne();
            file.MovedTo(last);
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost.Steps == 2 && lost.ScenePath == last, $"{lost} is found where the file went");
        Expect.True(lost.Restore() is var restored && restored.Name == last, "it goes on there");
        Expect.SameBytes(restored.ToBytes(), file.ToBytes(), "with all of the work");
        Expect.SameBytes(lost.Restore(withoutLast: true).ToBytes(), beforeLast, "the last step is what the person did last, and not the move");
        lost.Discard();
    }

    private static void BringsBackAfterAKill(string folder)
    {
        var path = Path.Combine(folder, "scene.json");
        File.WriteAllText(path, ByHand);
        var journals = Path.Combine(folder, "journals");
        using (var editor = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Fluxion.SceneText.Tests"), [EditUntilKilledCommand, journals, path]) { RedirectStandardOutput = true })!)
        {
            var said = 0;
            while (said < StepsBeforeTheKill) said = int.Parse(editor.StandardOutput.ReadLine() ?? throw new Exception("the editing program ended by itself"), CultureInfo.InvariantCulture);
            Expect.True(SceneJournal.Find(journals).Count == 0, "work in progress is not lost work");
            editor.Kill();
            editor.WaitForExit();
        }
        // The scene is changed by somebody else before the work is looked for.
        File.WriteAllText(path, Plain);
        var lost = SceneJournal.Find(journals).Single();
        Expect.True(lost.Steps >= StepsBeforeTheKill && lost.ScenePath == path, $"{lost.Steps} steps are on the disk");
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(ByHand), path);
        var some = new SomeSteps(file);
        for (var step = 1; step < lost.Steps; step++) some.DoOne();
        Expect.SameBytes(lost.Restore(withoutLast: true).ToBytes(), file.ToBytes(), "what the killed program had before its last step");
        some.DoOne();
        var restored = lost.Restore();
        Expect.SameBytes(restored.ToBytes(), file.ToBytes(), "what the killed program had");
        Expect.Equal(SceneSaver.Check(restored, path), OnDisk.Changed, "the change on the disk is seen");
        lost.Discard();
    }

    private static void LeavesOutATornLine(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "torn.json");
        var texts = new List<byte[]> { file.ToBytes() };
        using (SceneJournal.Begin(folder, file))
        {
            var some = new SomeSteps(file);
            for (var step = 0; step < 3; step++)
            {
                some.DoOne();
                texts.Add(file.ToBytes());
            }
        }
        var path = SceneJournal.Find(folder).Single().Journal;
        var whole = File.ReadAllBytes(path);
        const int Torn = 5;
        File.WriteAllBytes(path, whole[..^Torn]);
        var lost = SceneJournal.Find(folder).Single();
        Expect.Equal(lost.Steps, 2, "a line that is not whole is left out");
        Expect.SameBytes(lost.Restore().ToBytes(), texts[2], "torn");
        var damaged = whole.ToArray();
        damaged[^Torn]++;
        File.WriteAllBytes(path, damaged);
        Expect.SameBytes(SceneJournal.Find(folder).Single().Restore().ToBytes(), texts[2], "nor is one that is damaged used");
        File.WriteAllBytes(path, whole[..Torn]);
        Expect.True(SceneJournal.Find(folder).Count == 0 && Directory.GetFiles(folder).Length == 0, "a journal without a step is tidied away");
    }

    private static void KeepsApart(string folder)
    {
        var (first, second) = (SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "first.json"), SceneFile.Read(Encoding.UTF8.GetBytes(ByHand), "second.json"));
        using (var one = SceneJournal.Begin(folder, first))
        {
            using (SceneJournal.Begin(folder, second))
            {
                Rename(first, "one");
                Rename(second, "other");
                Expect.Equal(SceneJournal.Find(folder).Count, 0, "both are held");
            }
            Expect.Equal(Path.GetFileName(SceneJournal.Find(folder).Single().ScenePath), "second.json", "the one let go is found");
            one.Close(saved: true);
            Rename(first, "after");
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.Equal(lost.Restore().Find(new(Ball))!.Name, "other", "what is saved needs no journal");
        lost.Discard();
        SceneJournal.Begin(folder, first).Dispose();
        Expect.Equal(Directory.GetFiles(folder).Length, 0, "a journal without a step leaves nothing");
    }

    /// <summary>The text of a long scene is written beside the edits, and that it could not be is told with the next step.</summary>
    private static void TellsOfALongTextNotKept(string folder)
    {
        const int Things = 20_000;
        var text = string.Join(",\n", Enumerable.Range(0, Things).Select(number => $"{{ \"uuid\": \"{new Guid(number + 1, 0, 0, new byte[8])}\", \"name\": \"{number}\" }}"));
        var file = SceneFile.Read(Encoding.UTF8.GetBytes($"{{ \"fluxion_scene\": 3, \"entities\": [\n{text}\n] }}"), "long.json");
        // No thread is free to write it before its place is taken.
        ThreadPool.GetMaxThreads(out var threads, out var others);
        ThreadPool.SetMaxThreads(Environment.ProcessorCount, others);
        using var isTaken = new ManualResetEventSlim();
        for (var each = 0; each < Environment.ProcessorCount; each++) ThreadPool.QueueUserWorkItem(_ => isTaken.Wait());
        using var journal = SceneJournal.Begin(folder, file);
        using (File.Create(Path.ChangeExtension(Directory.GetFiles(folder).Single(), SceneJournal.OpenedExtension)))
        {
            isTaken.Set();
            ThreadPool.SetMaxThreads(threads, others);
            const int Longest = 5000, Again = 10;
            for (var waited = 0; journal.Fault is null && waited < Longest; waited += Again) Thread.Sleep(Again);
        }
        Expect.True(journal.Fault is not null && !journal.IsWhole && journal.IsOfNoUse, "the journal says that it does not have the text");
    }

    /// <summary>What was written is there for who reads it at once, also of a program that is killed; and once the disk has it, the journal says so.</summary>
    private static void NobodyWaitsForTheDisk(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "beside.json");
        using var journal = SceneJournal.Begin(folder, file);
        var path = Directory.GetFiles(folder, "*.journal").Single();
        const int Steps = 50;
        for (var step = 1; step <= Steps; step++)
        {
            Rename(file, $"name {step}");
            using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bytes = new byte[other.Length];
            other.ReadExactly(bytes);
            Expect.Equal(bytes.Count(letter => letter == '\n'), step + 1, "the step is in the file as soon as it is done");
        }
        journal.WaitForDisk();
        Expect.True(journal.IsWhole, "and on the disk a moment later");
    }

    private static void GoesOnWithoutTheDisk(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "full.json");
        using (var journal = SceneJournal.Begin(folder, file))
        {
            Rename(file, "one");
            // A lock on what comes next is met as a full disk is: the write fails.
            var path = Directory.GetFiles(folder, "*.journal").Single();
            using (var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                const long Far = 1 << 20;
                other.Lock(other.Length, Far);
                Rename(file, "two");
                Expect.True(journal.Fault is not null && file.Find(new(Ball))!.Name == "two", "the edit is done, and the journal says what it could not write");
                other.Unlock(other.Length, Far);
            }
            Rename(file, "three");
            Expect.True(journal.Fault is null, "what was missing is written with the next step");
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost.Steps == 3 && lost.Restore().Find(new(Ball))!.Name == "three", "nothing is missing");
        Expect.Equal(lost.Restore(withoutLast: true).Find(new(Ball))!.Name, "two", "and each step is there");
    }

    private static void TriesOnceMoreAtTheEnd(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "end.json");
        using (SceneJournal.Begin(folder, file))
        {
            var path = Directory.GetFiles(folder, "*.journal").Single();
            using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            const long Far = 1 << 20;
            other.Lock(other.Length, Far);
            Rename(file, "last");
            other.Unlock(other.Length, Far);
        }
        Expect.Equal(SceneJournal.Find(folder).Single().Restore().Find(new(Ball))!.Name, "last", "the disk took nothing until the journal ended");
    }

    /// <summary>Whoever else hears of a step may fail, or go on editing: the journal has the step before, and in order.</summary>
    private static void WritesBeforeOthersHear(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "others.json");
        file.Changed += Hear;
        using (SceneJournal.Begin(folder, file))
        {
            Rename(file, "one");
            Expect.Throws<NotSupportedException>(() => Rename(file, "fails"), "what another throws is not hidden");
            Rename(file, "a much longer name");
            Rename(file, "goes on");
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost.Steps == 5 && file.Find(new(Ball))!.Json("enabled") == "true", "each step is written");
        Expect.SameBytes(lost.Restore().ToBytes(), file.ToBytes(), "and in order");

        void Hear(SceneStep step)
        {
            var ball = file.Find(new(Ball))!;
            if (ball.Name == "fails") throw new NotSupportedException();
            if (ball.Name != "goes on" || ball.Json("enabled") is not null) return;
            using var edit = file.Edit("go on");
            edit.Set(ball.Key, "enabled", "true");
            edit.Commit();
        }
    }

    private static void KeepsADamagedJournal(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "damaged.json");
        using (SceneJournal.Begin(folder, file))
            foreach (var name in new[] { "one", "two", "three" }) Rename(file, name);
        var whole = SceneJournal.Find(folder).Single();
        Expect.True(!whole.IsDamaged, "a whole journal says so");
        var bytes = File.ReadAllBytes(whole.Journal);
        const int InTheFirstLine = 30, InTheSecondLine = 25;
        Damage(InTheFirstLine);
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost is { Steps: 0, IsDamaged: true, ScenePath: "" } && Directory.GetFiles(folder).Length == 2, "one whose first line is damaged is kept");
        Expect.Throws<InvalidDataException>(() => lost.Restore(), "and gives nothing back");
        Damage(bytes.AsSpan().IndexOf((byte)'\n') + InTheSecondLine);
        lost = SceneJournal.Find(folder).Single();
        Expect.True(lost is { Steps: 0, IsDamaged: true } && Path.GetFileName(lost.ScenePath) == "damaged.json", "so is one whose first step is");
        Expect.SameBytes(lost.Restore(withoutLast: true).ToBytes(), Encoding.UTF8.GetBytes(Plain), "which gives back what it began with");
        lost.Discard();

        void Damage(int place)
        {
            var damaged = bytes.ToArray();
            damaged[place] ^= 1;
            File.WriteAllBytes(whole.Journal, damaged);
        }
    }

    /// <summary>What is brought back is found by the UUIDs it was found by.</summary>
    private static void BringsBackKeys(string folder)
    {
        var file = SceneFile.Read(Encoding.UTF8.GetBytes(Plain), "keys.json");
        using (SceneJournal.Begin(folder, file))
        {
            using var edit = file.Edit("another ball");
            edit.Delete(new Guid(Ball));
            edit.Add($$"""{ "uuid": "{{Ball}}", "name": "Other" }""", null, null);
            edit.Commit();
        }
        var lost = SceneJournal.Find(folder).Single();
        Expect.True(lost.Restore() is var restored && restored.Find(new(Ball))?.Name == "Other" && restored.Entities.All(entity => restored.Find(entity.Key) == entity), "one in the place of another");
        lost.Discard();

        // Two with one UUID go and come back at once.
        file = SceneFile.Read(Encoding.UTF8.GetBytes(ByHand), "keys.json");
        using (SceneJournal.Begin(folder, file))
        {
            using (var edit = file.Edit("both"))
            {
                foreach (var twin in file.Entities.ToArray()[1..3]) edit.Delete(twin.Key);
                edit.Commit();
            }
            file.History.Undo();
        }
        restored = SceneJournal.Find(folder).Single().Restore();
        Expect.True(restored.Entities.All(entity => restored.Find(entity.Key) == entity) && restored.Find(new(Lamp)) == restored.Entities[1], "each has a key of its own");
        Expect.SameBytes(restored.ToBytes(), Encoding.UTF8.GetBytes(ByHand), "both are back");
    }

    private static void Rename(SceneFile file, string name)
    {
        using var edit = file.Edit("rename");
        edit.Set(new(Ball), "name", $"\"{name}\"");
        edit.Commit();
    }

    /// <summary>Random edits with an undo or a redo now and then: the same for the same scene.</summary>
    private sealed class SomeSteps(SceneFile file)
    {
        private const int OneInHowMany = 4;
        private readonly RandomEdits _edits = new(file, Seed);
        private readonly Random _random = new(Seed);

        public void DoOne()
        {
            SceneStep? step;
            do
            {
                step = _random.Next(OneInHowMany) > 0 ? _edits.EditOnce() : _random.Next(2) == 0 ? file.History.Undo() : file.History.Redo();
            }
            while (step is null);
        }
    }
}
