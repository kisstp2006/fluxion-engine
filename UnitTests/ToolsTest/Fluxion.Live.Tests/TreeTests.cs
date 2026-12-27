// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Play;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>What lives in the running world.</summary>
internal static class TreeTests
{
    private static string Names(IReadOnlyList<LiveRow>? rows) => string.Join(' ', (rows ?? []).Select(row => row.Name ?? "-"));

    public static void Lists()
    {
        using var game = new Watched();
        var house = game.World.Named("House");
        var lamp = game.World.Named("Lamp");
        lamp.Add(new Lantern());
        lamp.Add(new Weight());
        var door = game.World.Named("Door");
        door.SetParent(house);
        var turning = door.AddScript<Turning>();
        game.Live.Open(LiveGame.Top, 0, 200);
        game.Until(() => game.Rows.Last is { Rows.Count: 2 }, "what hangs from nothing is told");
        var top = game.Rows.Last!;
        Check(top is { Parent: 0, From: 0, Count: 2 } && top.World == game.World.Number, "with how many there are");
        Check(top.Rows[0] is { Name: "House", Children: 1, IsScripted: false, IsOff: false } && top.Rows[1] is { Name: "Lamp", Children: 0 } && top.Rows[1].Id == lamp.Id.Value, "names, children, numbers: " + string.Join(", ", top.Rows));
        Check(top.Rows[1].Parts.Split(' ').Order().SequenceEqual(["Lantern", "Weight"]) && top.Rows[0].Parts == "", "what each is made of: " + top.Rows[1].Parts);
        game.Live.Open(house.Id.Value, 0, 200);
        game.Until(() => game.Rows.LastOf(rows => rows.Parent == house.Id.Value)?.Rows is [{ Name: "Door", IsScripted: true }], "what hangs from another");

        var before = game.Rows.Count;
        game.Rest();
        Check(turning.Turns > 0.1f, "while the game runs on");
        Same(game.Rows.Count, before, "what is as it was is not told again");

        lamp.Name = "Old lamp";
        game.Until(() => Names(game.Rows.Last?.Rows) == "House Old lamp", "a new name");
        lamp.Enabled = false;
        game.Until(() => game.Rows.Last!.Rows[1].IsOff, "switched off");
        lamp.Remove<Weight>();
        game.Until(() => game.Rows.Last!.Rows[1].Parts == "Lantern", "with a component less");
        lamp.SetParent(house);
        game.Until(() => Names(game.Rows.LastOf(rows => rows.Parent == 0)?.Rows) == "House" && Names(game.Rows.LastOf(rows => rows.Parent == house.Id.Value)?.Rows) == "Door Old lamp", "moved to another");
        house.Despawn();
        game.Until(() => game.Rows.Last is { Parent: 0, Count: 0, Rows: [] }, "and gone");

        game.Live.Close(LiveGame.Top);
        game.Rest(0.2);
        before = game.Rows.Count;
        game.World.Named("Unseen");
        game.Rest();
        Same(game.Rows.Count, before, "a folded list is not told");
    }

    public static void Windows()
    {
        const int Many = 1000;
        using var game = new Watched();
        var crowd = game.World.Named("Crowd");
        var all = new Entity[Many];
        for (var each = 0; each < Many; each++) (all[each] = game.World.Named("Person " + each)).SetParent(crowd);
        game.Live.Open(crowd.Id.Value, 400, 3);
        game.Until(() => game.Rows.Last is { From: 400, Count: Many } rows && Names(rows.Rows) == "Person 400 Person 401 Person 402", "a window in the middle of many");
        // A hole in the family's list.
        all[10].Despawn();
        game.Until(() => game.Rows.Last is { Count: Many - 1 } rows && Names(rows.Rows) == "Person 401 Person 402 Person 403", "one before it that is gone");
        game.Live.Open(crowd.Id.Value, Many - 3, 50);
        game.Until(() => game.Rows.Last is { From: Many - 3 } rows && Names(rows.Rows) == "Person 998 Person 999", "at the end");
        game.Live.Open(crowd.Id.Value, Many * 2, 50);
        game.Until(() => game.Rows.Last is { From: Many * 2, Rows: [] }, "and past it");
        game.Live.Open(crowd.Id.Value, 0, 100_000);
        game.Until(() => game.Rows.Last is { From: 0 } rows && rows.Rows.Count == Many - 1, "all that it has");
        // Those that hang from nothing are partly placed and partly not.
        for (var each = 0; each < 5; each++) game.World.Named("Loose " + each);
        game.Live.Open(LiveGame.Top, 2, 2);
        game.Until(() => game.Rows.Last is { Parent: 0, Count: 6 } rows && Names(rows.Rows) == "Loose 1 Loose 2", "a window of what hangs from nothing");
    }

    public static void Ways()
    {
        using var game = new Watched();
        var street = game.World.Named("Street");
        var house = game.World.Named("House");
        for (var each = 0; each < 5; each++) game.World.Named("Tree " + each).SetParent(street);
        var lamp = game.World.Named("Lamp");
        lamp.SetParent(street);
        var bulb = game.World.Named("Bulb");
        bulb.SetParent(lamp);
        var uuid = Guid.Parse("7a3f2f0e-6a3a-4a53-9a0c-1f0f5d2f8a11");
        Check(game.World.Tree.TrySetUuid(bulb.Id, Fluxion.Id.Uuid.Parse(uuid.ToString())), "it is called so by nothing else");
        game.Until(() => game.Live.State.World == game.World.Number, "the world is there");

        LiveWay Of(Task<LiveWay> asked)
        {
            game.Until(() => asked.IsCompleted, "an answer");
            return asked.Result;
        }
        string Shown(LiveWay way) => string.Join(' ', way.Rows.Select(row => $"{row.Name}@{row.At}"));
        Same(Shown(Of(game.Live.WhereAsync(bulb.Id.Value))), "Street@0 Lamp@5 Bulb@0", "from the top down to it");
        Same(Shown(Of(game.Live.WhereAsync(uuid))), "Street@0 Lamp@5 Bulb@0", "by what its scene calls it");
        Check(Of(game.Live.WhereAsync(house.Id.Value)) is { Thing: { Name: "House", At: 1 }, Rows.Count: 1 } way && way.World == game.World.Number, "one that hangs from nothing");
        Check(Of(game.Live.WhereAsync(Guid.NewGuid())) is { Thing: null, Rows: [] }, "one that no scene has");
        var gone = lamp.Id.Value;
        lamp.Despawn();
        Check(Of(game.Live.WhereAsync(gone)).Thing is null && Of(game.Live.WhereAsync(uuid)).Thing is null, "one that is gone");
    }

    public static void Search()
    {
        using var game = new Watched();
        var house = game.World.Named("House");
        var hall = game.World.Named("Hall");
        hall.SetParent(house);
        var lamp = game.World.Named("Hall lamp");
        lamp.SetParent(hall);
        lamp.Add(new Lantern());
        var stone = game.World.Named("Stone");
        stone.Add(new Weight());
        var door = game.World.Named("Entrance");
        door.SetParent(house);
        door.AddScript<Door>();

        string Shown(LiveFound? found) => string.Join(' ', (found?.Rows ?? []).Select(row => new string('>', row.Depth) + (row.IsPassed ? $"({row.Name})" : row.Name)));
        game.Live.Find("lamp", [], 50);
        game.Until(() => game.Found.Last is { IsDone: true, Text: "lamp", HasMore: false } found && Shown(found) == "(House) >(Hall) >>Hall lamp", "by a part of its name, with what it hangs from");
        game.Live.Find("HALL", [], 50);
        game.Until(() => game.Found.Last is { IsDone: true, Text: "HALL" } found && Shown(found) == "(House) >Hall >>Hall lamp", "each once, in the tree's order");
        game.Live.Find("weigh", [], 50);
        game.Until(() => game.Found.Last is { IsDone: true, Text: "weigh" } found && Shown(found) == "Stone", "by what it is made of");
        game.Live.Find("lámpás", ["Lantern"], 50);
        game.Until(() => game.Found.Last is { IsDone: true, Text: "lámpás" } found && Shown(found) == "(House) >(Hall) >>Hall lamp", "as the person's language calls that");
        game.Live.Find("door", [], 50);
        game.Until(() => game.Found.Last is { IsDone: true, Text: "door" } found && Shown(found) == "(House) >Entrance", "by its script");

        game.World.Named("Trapdoor");
        game.Until(() => game.Found.Last is { IsDone: true } found && Shown(found) == "(House) >Entrance Trapdoor", "one that came later");
        var before = game.Found.Count;
        game.Rest(1.3);
        Same(game.Found.Count, before, "what is as it was is not told again");
        game.Live.Find("", [], 50);
        game.World.Named("Another door");
        game.Rest(1.3);
        Same(game.Found.Count, before, "and nothing once nothing is looked for");

        for (var each = 0; each < 40; each++) game.World.Named("Grain");
        game.Live.Find("grain", [], 10);
        game.Until(() => game.Found.Last is { IsDone: true, HasMore: true, Rows.Count: >= 10 and < 40 }, "no more than are wanted, and that there are more");
    }
}
