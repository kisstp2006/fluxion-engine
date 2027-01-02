// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>One working out of which plugins are on, for a given set of plugins that may stand in for others.</summary>
internal sealed class SolverAttempt
{
    private readonly Dictionary<string, PluginCard> _cards = [];
    private readonly List<PluginCard> _byId;
    private readonly Dictionary<string, PluginCard> _standInFor = [];
    private readonly Dictionary<string, PluginState> _states = [];
    private readonly List<PluginCard> _unused = [];
    private readonly HashSet<string> _waiting = [];

    public SolverAttempt(IReadOnlyList<PluginCard> cards, PluginChoices choices, IReadOnlyDictionary<string, PluginState> faults, HashSet<string> cannotStandIn)
    {
        foreach (var card in cards)
            if (!_cards.TryAdd(card.Id, card)) _unused.Add(card);
        // By id, so that the order is the same on every computer.
        _byId = [.. _cards.Values.OrderBy(card => card.Id, StringComparer.Ordinal)];

        foreach (var (id, fault) in faults)
            if (!_cards.ContainsKey(id)) _states[id] = fault;
        foreach (var card in _byId)
            if (KeptOff(card, choices, faults) is { } state) _states[card.Id] = state;
        foreach (var card in _byId)
            if (!cannotStandIn.Contains(card.Id)) StandIn(card);
        LeaveOutWaiting();
        LeaveOutCircles();
        LeaveOutWaiting();
        foreach (var id in _waiting) _states[id] = WhyWaiting(_cards[id]);
    }

    private bool IsOn(PluginCard card) => !_waiting.Contains(card.Id) && (!_states.TryGetValue(card.Id, out var state) || state.Status == PluginStatus.On);

    /// <summary>Adds those that stand in for another but are off themselves; whether there were any.</summary>
    public bool StandInsFellOut(HashSet<string> cannotStandIn)
    {
        var before = cannotStandIn.Count;
        foreach (var standIn in _standInFor.Values)
            if (!IsOn(standIn)) cannotStandIn.Add(standIn.Id);
        return cannotStandIn.Count > before;
    }

    private static PluginState? KeptOff(PluginCard card, PluginChoices choices, IReadOnlyDictionary<string, PluginState> faults)
    {
        PluginState Off(PluginStatus status, string reason) => new(status, $"{card.Title} {reason}.", []);
        if (choices.Off.Contains(card.Id)) return Off(PluginStatus.Off, "is switched off");
        if (choices.OnlyOurs && card.Place is not { Ours: true }) return Off(PluginStatus.Off, "is off, as only the plugins that come with the program are started this time");
        if (card.Place is { IsAsked: true } && !choices.MayRun(card)) return Off(PluginStatus.NotTrusted, "has not been trusted to run yet");
        if (card.EditorApi is { } wanted && choices.EditorApi is var has && has != default && !has.Serves(wanted))
            return Off(wanted.CompareTo(has) > 0 ? PluginStatus.TooNew : PluginStatus.TooOld, $"is written for version {wanted} of the program, and this is {has}");
        return faults.GetValueOrDefault(card.Id);
    }

    private void StandIn(PluginCard card)
    {
        if (!IsOn(card)) return;
        string[] places = [.. card.StandsInFor.Keys.Where(id => id != card.Id)];
        // It takes all the places or none: with one of them it would run beside the plugin that has the other.
        if (places.FirstOrDefault(_standInFor.ContainsKey) is { } taken)
        {
            var first = _standInFor[taken];
            _states.TryAdd(card.Id, new(PluginStatus.Replaced, $"{card.Title} stands in for {Title(taken)}, as {first.Title} does already.", [first.Id]));
            return;
        }
        foreach (var replaced in places)
        {
            _standInFor[replaced] = card;
            if (_cards.TryGetValue(replaced, out var original))
                _states.TryAdd(replaced, new(PluginStatus.Replaced, $"{original.Title} is replaced by {card.Title}.", [card.Id]));
        }
    }

    /// <summary>The plugin that is on and does for <paramref name="id"/> in this version, or null.</summary>
    private PluginCard? Giver(string id, PluginVersion wanted)
    {
        if (_standInFor.TryGetValue(id, out var standIn)) return IsOn(standIn) && standIn.StandsInFor[id].Serves(wanted) ? standIn : null;
        return _cards.TryGetValue(id, out var card) && IsOn(card) && card.Version.Serves(wanted) ? card : null;
    }

    private void LeaveOutWaiting()
    {
        while (_byId.Where(card => IsOn(card) && card.Needs.Any(need => Giver(need.Key, need.Value) is null)).ToArray() is { Length: > 0 } without)
            foreach (var card in without) _waiting.Add(card.Id);
    }

    private void LeaveOutCircles()
    {
        var found = _byId.Where(IsOn).Select(card => (Card: card, Circle: WayBack(card, Needed))).Where(each => each.Circle is not null).ToArray();
        foreach (var (card, back) in found)
        {
            var circle = back!;
            var needs = circle.Zip([.. circle.Skip(1), card], (from, to) => $"{from.Title} needs {to.Title}");
            _states[card.Id] = new(PluginStatus.Circle, $"{string.Join(", ", needs)}: none of them can be first.", [.. circle.Skip(1).Select(member => member.Id)]);
        }
    }

    private PluginState WhyWaiting(PluginCard card)
    {
        var missing = card.Needs.Where(need => Giver(need.Key, need.Value) is null).OrderBy(need => need.Key, StringComparer.Ordinal).ToArray();
        return new(PluginStatus.Waiting, $"{card.Title} waits: it needs {string.Join(" and ", missing.Select(need => Lacking(need.Key, need.Value)))}.", [.. missing.Select(need => need.Key)]);
    }

    /// <summary>What is wrong with a plugin that is needed: "Curves, which is off".</summary>
    private string Lacking(string id, PluginVersion wanted)
    {
        var title = Title(id);
        if (_standInFor.TryGetValue(id, out var standIn) && IsOn(standIn)) return $"{title} {wanted}, and {standIn.Title} stands in for {title} {standIn.StandsInFor[id]} only";
        if (_waiting.Contains(id)) return title + ", which waits itself";
        if (_states.TryGetValue(id, out var state)) return title + state.Status switch
        {
            PluginStatus.Off => ", which is off",
            PluginStatus.DllMissing => ", which has files missing",
            PluginStatus.Broken => ", which is broken",
            PluginStatus.TooOld => ", which is too old for this program",
            PluginStatus.TooNew => ", which is too new for this program",
            PluginStatus.Circle => ", which is in a circle of plugins that need each other",
            PluginStatus.Replaced => ", which is replaced",
            _ => ", which is not trusted yet",
        };
        return _cards.TryGetValue(id, out var card) ? $"{title} {wanted}, and this is {title} {card.Version}" : $"{title} {wanted}, which is not here";
    }

    private string Title(string id) => _cards.TryGetValue(id, out var card) ? card.Title : id;

    private IEnumerable<PluginCard> Needed(PluginCard card) => Givers(card, card.Needs);

    /// <summary>What it is to come after: a plugin may stand in for what it needs itself, and is not put after itself.</summary>
    private IEnumerable<PluginCard> Before(PluginCard card) => Needed(card).Concat(Givers(card, card.WorksWith)).DistinctBy(before => before.Id);

    private IEnumerable<PluginCard> Givers(PluginCard card, IReadOnlyDictionary<string, PluginVersion> wanted) =>
        wanted.Select(each => Giver(each.Key, each.Value)).OfType<PluginCard>().Where(giver => giver.Id != card.Id);

    /// <summary>The shortest way from a plugin back to itself, beginning with it; null where there is none.</summary>
    private static List<PluginCard>? WayBack(PluginCard start, Func<PluginCard, IEnumerable<PluginCard>> next)
    {
        var cameFrom = new Dictionary<string, PluginCard>();
        var open = new Queue<PluginCard>([start]);
        while (open.TryDequeue(out var card))
            foreach (var after in next(card))
            {
                if (after.Id == start.Id)
                {
                    var way = new List<PluginCard> { card };
                    while (way[^1].Id != start.Id) way.Add(cameFrom[way[^1].Id]);
                    way.Reverse();
                    return way;
                }
                if (cameFrom.TryAdd(after.Id, card)) open.Enqueue(after);
            }
        return null;
    }

    /// <summary>The order those that are on are started in: each after what it needs and what it works with, else by id.</summary>
    public PluginOrder Order()
    {
        var left = _byId.Where(IsOn).ToList();
        PluginCard[] leftOut = [.. _byId.Where(card => !IsOn(card))];
        var placed = new HashSet<string>();
        var order = new List<PluginCard>();
        var builtOn = new Dictionary<string, IReadOnlyList<string>>();
        while (left.Count > 0)
        {
            var next = left.Find(card => Before(card).All(IsPlaced)) ?? FirstOfCircle();
            string[] tooLate = [.. Before(next).Where(card => !IsPlaced(card)).Select(card => card.Id)];
            builtOn[next.Id] = [.. Before(next).Where(IsPlaced).Select(card => card.Id)];
            _states[next.Id] = new(PluginStatus.On, WhyOn(next, tooLate), tooLate);
            left.Remove(next);
            placed.Add(next.Id);
            order.Add(next);
        }
        return new(order, _states) { BuiltOn = builtOn, LeftOut = leftOut };

        bool IsPlaced(PluginCard card) => placed.Contains(card.Id);

        // All that are left wait for each other, which only wishes to work with another can bring about. The one to go first
        // has all it needs, and waits only for plugins that wait for it: no wish is dropped that could be granted.
        PluginCard FirstOfCircle()
        {
            var after = left.ToDictionary(card => card.Id, AllBefore);
            return left.First(card => Needed(card).All(IsPlaced) && after[card.Id].All(other => after[other].Contains(card.Id)));
        }

        HashSet<string> AllBefore(PluginCard card)
        {
            var found = new HashSet<string>();
            var open = new Stack<PluginCard>([card]);
            while (open.TryPop(out var from))
                foreach (var before in Before(from))
                    if (!IsPlaced(before) && found.Add(before.Id)) open.Push(before);
            return found;
        }
    }

    private string WhyOn(PluginCard card, string[] tooLate)
    {
        var text = card.Title + " is on.";
        if (tooLate.Length > 0) text += $" It is started before {string.Join(" and ", tooLate.Select(Title))}, though it works with that: each wants to come after the other.";
        foreach (var (id, wanted) in card.WorksWith)
            if (Giver(id, wanted) is null && _cards.TryGetValue(id, out var other) && IsOn(other)) text += $" It works with {other.Title} {wanted}, and this is {other.Title} {other.Version}.";
        foreach (var other in _unused.Where(other => other.Id == card.Id)) text += $" Version {other.Version} in {other.Folder} is not used, as this one was found first.";
        return text;
    }
}
