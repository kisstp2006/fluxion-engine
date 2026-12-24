// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText.Tests;

/// <summary>An entity with a long text, as a large tile map, is changed in pieces: with the same bytes as when all of it is gone
/// over, and with what is known of it right after every step, undone and done again.</summary>
static class LongTextTests
{
    private const int Chunks = 60, Rounds = 400, MostGiven = 9, OneIn = 5;
    private const string Map = "11111111-1111-4111-8111-111111111111";

    public static void Run(IReadOnlyList<TestScene> scenes)
    {
        var before = SceneIndex.LongText;
        try
        {
            foreach (var isOnLines in (bool[])[true, false]) SameAsTheLongWay(isOnLines);
            // Whatever is done to an entity, what is known of it follows.
            SceneIndex.LongText = 0;
            foreach (var scene in scenes)
            {
                var file = SceneFile.Read([.. scene.Bytes], scene.Name);
                var chance = new RandomEdits(file, seed: Chunks);
                for (var round = 0; round < Rounds; round++)
                {
                    if (chance.EditOnce() is not null) IndexIsRight(file, round);
                    if (round % OneIn != 0) continue;
                    file.History.Undo();
                    IndexIsRight(file, round);
                }
                while (file.History.Undo() is not null) { }
                Expect.SameBytes(file.ToBytes(), scene.Bytes, $"{scene.Name}: all undone in pieces");
            }
        }
        finally { SceneIndex.LongText = before; }
    }

    /// <summary>A journal of a text of megabytes is begun beside the edit, and its first step waits for it.</summary>
    public static void KeepsAJournal(string folder)
    {
        const int Megabytes = 4 << 20;
        var file = SceneFile.Read(Encoding.UTF8.GetBytes($"{{ \"fluxion_scene\": 3, \"entities\": [\n  {{ \"uuid\": \"{Map}\",\n    \"Label\": {{ \"text\": \"{new string('a', Megabytes)}\" }},\n    \"cells\": {{ \"0,0\": \"one\" }} }} ] }}"), "long.json");
        using (SceneJournal.Begin(folder, file))
            for (var round = 0; round < OneIn; round++)
            {
                using var edit = file.Edit("chance");
                edit.Set(new(Map), "cells/0,0", $"{round}");
                edit.Commit();
            }
        var lost = SceneJournal.Find(folder).Single();
        Expect.SameBytes(lost.Restore().ToBytes(), file.ToBytes(), "a long text is brought back");
        lost.Discard();
    }

    private static void SameAsTheLongWay(bool isOnLines)
    {
        var line = isOnLines ? "\n      " : " ";
        var cells = string.Join(",", Enumerable.Range(0, Chunks).Select(at => $"{line}\"{at},0\": \"{at:0000}\""));
        var text = Encoding.UTF8.GetBytes($$"""
            {
              "fluxion_scene": 3,
              "entities": [
                { "uuid": "22222222-2222-4222-8222-222222222222", "name": "before" },
                {
                  "uuid": "{{Map}}",
                  "TileMap": { "tint": 1 },
                  "cells": {{{cells}} }, // the ground
                  "Transform2D": { "x": 1 }
                },
                { "uuid": "33333333-3333-4333-8333-333333333333", "Points": { "at": "{{Map}}" } }
              ]
            }
            """);
        var (file, longWay) = (SceneFile.Read(text, "pieces"), SceneFile.Read([.. text], "whole"));
        var random = new Random(Chunks);
        var key = new Guid(Map);
        var (steps, inPieces) = (0, 0);
        for (var round = 0; round < Rounds; round++)
        {
            var values = new List<KeyValuePair<string, string?>>();
            var first = random.Next(Chunks);
            for (var given = random.Next(1, MostGiven); given > 0; given--) values.Add(new($"{(random.Next(OneIn) == 0 ? random.Next(Chunks * 2) : first + given)},0", random.Next(OneIn) < 2 ? null : $"\"{random.Next(100_000)}\""));
            var before = file.Find(key)!.Object;
            var (one, other) = (Step(file, isLong: true), Step(longWay, isLong: false));
            Expect.SameBytes(file.ToBytes(), longWay.ToBytes(), $"round {round}: the same bytes in pieces");
            Expect.True((one is null) == (other is null), "and a step where there is one");
            if (one is null) continue;
            steps++;
            if (file.Find(key)!.ChangeSince(before) is not null) inPieces++;
            IndexIsRight(file, round);
            if (random.Next(OneIn) > 0) continue;
            SceneIndex.LongText = 0;
            var now = file.ToBytes();
            file.History.Undo();
            IndexIsRight(file, round);
            file.History.Redo();
            IndexIsRight(file, round);
            Expect.SameBytes(file.ToBytes(), now, $"round {round}: undone and done again");

            SceneStep? Step(SceneFile file, bool isLong)
            {
                SceneIndex.LongText = isLong ? 0 : int.MaxValue;
                using var edit = file.Edit("chance");
                switch (round % OneIn)
                {
                    case 0: edit.Set(key, "Transform2D/x", $"{round}"); break;
                    case 1 when round % 2 == 0: edit.Remove(key, "TileMap/tint"); break;
                    case 1: edit.Set(key, "TileMap/tint", $"{{ \"r\": {round} }}"); break;
                    case 2 when round % 4 == 0 && file.Find(new("33333333-3333-4333-8333-333333333333")) is { } next: edit.Move(next.Key, null, round % 3 == 0 ? key : null); break;
                    default: edit.SetWithin(key, "cells", values); break;
                }
                return edit.Commit();
            }
        }
        Expect.True(inPieces > steps * 2 / 3, $"{inPieces} of {steps} steps went in pieces");
        SceneIndex.LongText = 0;
        for (; steps > 0; steps--) file.History.Undo();
        Expect.SameBytes(file.ToBytes(), text, "all undone");
        IndexIsRight(file, Rounds);
    }

    /// <summary>What is known of each entity is what its text says when it is gone over anew.</summary>
    public static void IndexIsRight(SceneFile file, int round)
    {
        foreach (var entity in file.Entities)
        {
            if (entity.Index is not { } index) continue;
            var again = new SceneEntity(entity.Key, entity.Text);
            var right = again.Index!;
            Expect.True(entity.Start == again.Start && entity.Uuid == again.Uuid && entity.Parent == again.Parent && entity.Name == again.Name && entity.Instance == again.Instance, $"step {round}: what it says of itself");
            Expect.True(Same(index.Fields, right.Fields), $"step {round}: its keys are where they are");
            // Which of two is the longest may be another by now, and any is right.
            if (index.InsideName is { } name) Expect.True(Same(index.Inside!, SceneSyntax.ItemsAt(entity.Text.Span, right.Fields.All[right.Fields.IndexOf(name)].ValueStart)!), $"step {round}: the fields of {name} too");
        }

        static bool Same(SceneItems one, SceneItems other) => one.Open == other.Open && one.Close == other.Close && one.All.SequenceEqual(other.All);
    }
}
