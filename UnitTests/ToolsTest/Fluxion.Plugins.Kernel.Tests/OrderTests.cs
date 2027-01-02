// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Which plugins are on, in which order, and why the others are not.</summary>
static class OrderTests
{
    private const int MadeUpSets = 200, MostCards = 24, Seed = 20261224;
    private static readonly PluginChoices AsTheyAre = new();

    public static void Run(Checks check)
    {
        Reasons(check);
        StandIns(check);
        MadeUp(check);
        MadeUpStandIns(check);
    }

    /// <summary>A card from "a 1.2 needs b 1.0 c 1.0 with d 1.0 for e 1.0": its id and version, and what it asks for.</summary>
    private static PluginCard Card(string text)
    {
        var words = text.Split(' ');
        var asked = new Dictionary<string, Dictionary<string, PluginVersion>> { ["needs"] = [], ["with"] = [], ["for"] = [] };
        var into = asked["needs"];
        for (var index = 2; index < words.Length; index++)
            if (asked.TryGetValue(words[index], out var next)) into = next;
            else into[words[index]] = PluginVersion.Parse(words[++index]);
        return new() { Id = words[0], Title = words[0].ToUpperInvariant(), Version = PluginVersion.Parse(words[1]), Needs = asked["needs"], WorksWith = asked["with"], StandsInFor = asked["for"] };
    }

    private static PluginOrder Solve(PluginChoices choices, params string[] cards) => PluginSolver.Solve([.. cards.Select(Card)], choices);

    private static string Started(PluginOrder order) => string.Join(' ', order.Started.Select(card => card.Id));

    private static void Reasons(Checks check)
    {
        void Is(PluginOrder order, string id, PluginStatus status, string because, params string[] words)
        {
            var state = order.States[id];
            check.Same(state.Status, status, $"{id}, {state.Reason}");
            check.Same(string.Join(' ', state.Because), because, $"what {id} is {status} because of");
            foreach (var word in words) check.That(state.Reason.Contains(word), $"\"{state.Reason}\" says {word}");
        }

        check.Same(Started(Solve(AsTheyAre, "c 1.0", "a 1.0 needs c 1.0", "b 1.0 with a 1.0", "d 1.0 with gone 1.0")), "c a b d", "each after what it needs and works with, and else by id");

        var order = Solve(new() { Off = new HashSet<string> { "a" } },
            "a 1.0", "b 1.0 needs a 1.0", "c 1.0 needs b 1.0 gone 2.1", "d 1.2", "e 1.0 needs d 1.3", "f 1.0");
        check.Same(Started(order), "d f", "what needs nothing that is off is on");
        Is(order, "a", PluginStatus.Off, "", "A is switched off");
        Is(order, "b", PluginStatus.Waiting, "a", "B waits", "A, which is off");
        Is(order, "c", PluginStatus.Waiting, "b gone", "B, which waits itself", "gone 2.1.0, which is not here");
        Is(order, "e", PluginStatus.Waiting, "d", "D 1.3.0, and this is D 1.2.0");
        Is(order, "f", PluginStatus.On, "", "F is on");

        order = Solve(AsTheyAre, "a 1.0 needs b 1.0", "b 1.0 needs c 1.0", "c 1.0 needs a 1.0", "d 1.0 needs c 1.0", "e 1.0");
        check.Same(Started(order), "e", "a circle of needs keeps its members off");
        Is(order, "b", PluginStatus.Circle, "c a", "B needs C, C needs A, A needs B");
        Is(order, "d", PluginStatus.Waiting, "c", "C, which is in a circle");

        // b must come after a, which wants to come after b; e only waits for them, so its own wish is granted.
        order = Solve(AsTheyAre, "a 1.0 with b 1.0", "b 1.0 needs a 1.0", "0 1.0 with a 1.0", "c 1.0 with a 2.0");
        check.Same(Started(order), "c a 0 b", "a circle that a wish closes is cut at the wish");
        Is(order, "a", PluginStatus.On, "b", "A is on", "before B");
        Is(order, "0", PluginStatus.On, "");
        Is(order, "c", PluginStatus.On, "", "A 2.0.0, and this is A 1.0.0");

        PluginCard Api(string id, string version) => new() { Id = id, EditorApi = PluginVersion.Parse(version) };
        PluginCard[] written = [Api("old", "1.9"), Api("fits", "2.1"), Api("new", "2.4")];
        order = PluginSolver.Solve(written, new() { EditorApi = PluginVersion.Parse("2.3") });
        check.Same(Started(order), "fits", "what this program can serve is on");
        Is(order, "old", PluginStatus.TooOld, "", "1.9.0", "2.3.0");
        Is(order, "new", PluginStatus.TooNew, "", "2.4.0", "2.3.0");
        check.Same(PluginSolver.Solve(written, AsTheyAre).Started.Count, 3, "a program that does not say its version takes them all");

        PluginCard Placed(string id, bool ours) => new() { Id = id, Folder = ours ? "ours" : "theirs", Place = new("", FromSource: false, ours) };
        order = PluginSolver.Solve([Placed("ours", true), Placed("theirs", false)], new() { OnlyOurs = true });
        check.Same(Started(order), "ours", "only those that come with the program");
        PluginCard[] asked = [.. ((string[])["known", "new"]).Select(id => new PluginCard { Id = id, Place = new("", FromSource: false, Ours: false, IsAsked: true) }), Placed("here", false)];
        order = PluginSolver.Solve(asked, new() { MayRun = card => card.Id == "known" });
        check.Same(Started(order), "here known", "one from elsewhere waits until somebody says that it may run");
        Is(order, "new", PluginStatus.NotTrusted, "", "trusted");
        check.Same(Started(PluginSolver.Solve(asked, AsTheyAre)), "here", "and a program that does not say has none of them");
        order = PluginSolver.Solve([Placed("a", true), Placed("a", false)], AsTheyAre);
        check.That(order.Started.Single().Folder == "ours" && order.States["a"].Reason.Contains("theirs"), "of one id the first wins, and says so");
    }

    private static void StandIns(Checks check)
    {
        var order = Solve(AsTheyAre, "tree 1.6", "better 2.0 for tree 1.4", "x 1.0 needs tree 1.3", "y 1.0 needs tree 1.5");
        check.Same(Started(order), "better x", "one plugin stands in for another");
        check.That(order.States["tree"] is { Status: PluginStatus.Replaced, Reason: "TREE is replaced by BETTER." }, "which is said");
        check.That(order.States["y"].Reason.Contains("BETTER stands in for TREE 1.4.0 only"), order.States["y"].Reason);
        order = Solve(AsTheyAre, "tree 1.6", "better 2.0 needs gone 1.0 for tree 1.4", "y 1.0 needs tree 1.5");
        check.Same(Started(order), "tree y", "and gives the place back where it is off itself");
        order = Solve(AsTheyAre, "tree 1.6", "better 2.0 needs y 1.0 for tree 1.4", "y 1.0 needs tree 1.5");
        check.Same(Started(order), "tree y better", "or where it would keep off what it needs");
        order = Solve(AsTheyAre, "tree 1.0", "a 1.0 for tree 1.0", "b 1.0 for tree 1.0");
        check.That(Started(order) == "a" && order.States["b"] is { Status: PluginStatus.Replaced, Because: ["a"] }, "of two stand-ins the first stays");
        order = Solve(AsTheyAre, "tree 1.0", "list 1.0", "a 1.0 for tree 1.0", "b 1.0 for tree 1.0 list 1.0");
        check.That(Started(order) == "a list" && order.States["b"] is { Status: PluginStatus.Replaced, Because: ["a"] }, "one that would have only some of the places has none: " + order.States["b"].Reason);
        order = Solve(AsTheyAre, "tree 1.0", "list 1.0", "a 1.0 for list 1.0", "b 1.0 for tree 1.0 list 1.0");
        check.That(Started(order) == "a tree" && order.States["b"] is { Status: PluginStatus.Replaced, Because: ["a"] }, "in whatever order it names them");
        check.Same(Started(Solve(AsTheyAre, "a 1.0 needs b 1.0 for b 1.0", "b 1.0")), "a", "one that needs what it stands in for has it");
        check.Same(Started(Solve(AsTheyAre, "a 1.0 for b 1.0", "b 1.0 for a 1.0")), "a", "two that stand in for each other");
        check.Same(Started(Solve(AsTheyAre, "x 1.0 needs lost 1.0", "a 1.0 for lost 1.2")), "a x", "one that stands in for a plugin that is not here");
    }

    private static void MadeUp(Checks check)
    {
        var random = new Random(Seed);
        var (on, off, cut) = (0, 0, 0);
        for (var set = 0; set < MadeUpSets; set++)
        {
            var cards = MakeUp(random);
            var order = PluginSolver.Solve(cards, AsTheyAre);
            var shuffled = cards.ToArray();
            random.Shuffle(shuffled);
            var again = PluginSolver.Solve(shuffled, AsTheyAre);
            check.Same(Started(again), Started(order), $"set {set} in another order");
            check.That(cards.All(card => again.States[card.Id].Reason == order.States[card.Id].Reason), $"the reasons of set {set} in another order");

            var place = order.Started.Select((card, index) => (card.Id, index)).ToDictionary();
            check.That(order.Started.All(card => card.Needs.All(need => place[need.Key] < place[card.Id])), $"each of set {set} stands after what it needs");
            check.That(order.Started.All(card => card.WorksWith.Keys.All(id => !place.TryGetValue(id, out var with) || with < place[card.Id] || order.States[card.Id].Because.Contains(id))),
                $"and after what it works with, or says why not");
            check.That(cards.All(card => order.States[card.Id] is { Reason.Length: > 0 } state && (state.Status == PluginStatus.On) == place.ContainsKey(card.Id)
                && (state.Status == PluginStatus.On || state.Because.Count > 0)), $"each one of set {set} that is off has a reason");

            foreach (var gone in cards)
            {
                var without = PluginSolver.Solve([.. cards.Where(card => card != gone)], AsTheyAre).Started.Select(card => card.Id).ToHashSet();
                var builtOnIt = BuiltOn(gone.Id, order.Started);
                check.That(without.SetEquals(place.Keys.Where(id => !builtOnIt.Contains(id))), $"set {set} without {gone.Id} lacks those built on it, and no others");
            }
            on += order.Started.Count;
            off += cards.Count - order.Started.Count;
            cut += order.States.Values.Count(state => state is { Status: PluginStatus.On, Because.Count: > 0 });
        }
        check.That(on > MadeUpSets && off > MadeUpSets && cut > 0, $"the made-up plugins are of every sort: {on} on, {off} off, {cut} before what they work with");
    }

    /// <summary>Plugins that stand in for others, two or three at once.</summary>
    private static void MadeUpStandIns(Checks check)
    {
        var random = new Random(Seed);
        var replaced = 0;
        for (var set = 0; set < MadeUpSets; set++)
        {
            // They need nothing, and no place wanted is that of another that wants one: so each has all it wants or is off.
            var cards = Enumerable.Range(0, random.Next(2, MostCards)).Select(index => new PluginCard { Id = "p" + index }).ToArray();
            var those = cards.Length / 3;
            for (var index = 0; index < those; index++)
                cards[index] = cards[index] with { StandsInFor = Enumerable.Range(0, random.Next(1, 4)).Select(_ => "p" + random.Next(those, cards.Length + 1)).Distinct().ToDictionary(id => id, _ => new PluginVersion(1, 0, 0)) };
            var order = PluginSolver.Solve(cards, AsTheyAre);
            var on = order.Started.Select(card => card.Id).ToHashSet();
            check.That(order.Started.All(card => card.StandsInFor.Keys.All(id => id == card.Id || !on.Contains(id))), $"none of set {set} runs beside the one whose place it has");
            check.That(order.Started.SelectMany(card => card.StandsInFor.Keys.Where(id => id != card.Id)).GroupBy(id => id).All(place => place.Count() == 1), $"no two of set {set} have one place");
            check.That(cards.All(card => order.States[card.Id] is var state && (state.Status == PluginStatus.On || state.Status == PluginStatus.Replaced && state.Because.All(on.Contains))), $"each of set {set} that is off is so because of one that is on");
            random.Shuffle(cards);
            check.Same(Started(PluginSolver.Solve(cards, AsTheyAre)), Started(order), $"set {set} of stand-ins in another order");
            replaced += order.States.Values.Count(state => state.Status == PluginStatus.Replaced);
        }
        check.That(replaced > MadeUpSets, $"there are such: {replaced}");
    }

    private static List<PluginCard> MakeUp(Random random)
    {
        var count = random.Next(1, MostCards);
        // Up to two more than there are: holes.
        string Any() => "p" + random.Next(count + 2);
        var cards = new List<PluginCard>();
        for (var index = 0; index < count; index++)
        {
            // Most needs go one way, so that not every set is one circle.
            var needs = new Dictionary<string, PluginVersion>();
            for (var left = random.Next(3); left > 0; left--) needs[random.Next(12) == 0 || index == 0 ? Any() : "p" + random.Next(index)] = new(1, random.Next(3), 0);
            needs.Remove("p" + index);
            var with = new Dictionary<string, PluginVersion>();
            for (var left = random.Next(3); left > 0; left--) with[Any()] = new(1, 0, 0);
            with.Remove("p" + index);
            cards.Add(new() { Id = "p" + index, Version = new(1, 1 + random.Next(3), 0), Needs = needs, WorksWith = with });
        }
        return cards;
    }

    /// <summary>A plugin and all that need it, straight or through others.</summary>
    private static HashSet<string> BuiltOn(string id, IReadOnlyList<PluginCard> started)
    {
        var found = new HashSet<string> { id };
        while (started.Where(card => !found.Contains(card.Id) && card.Needs.Keys.Any(found.Contains)).ToArray() is { Length: > 0 } more)
            foreach (var card in more) found.Add(card.Id);
        return found;
    }
}
