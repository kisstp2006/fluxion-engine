// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Plugins.Kernel;

/// <summary>All rows of the plugins that are on, with what replaces, wraps and hides what.</summary>
internal sealed class RowTable
{
    private readonly Dictionary<string, PluginRow> _byId = [];
    private readonly Dictionary<string, string> _replacedBy = [];
    /// <summary>What each row that wraps is put round. One that replaces such a row has its place here too.</summary>
    private readonly Dictionary<string, string> _wraps = [];
    private readonly Dictionary<string, List<PluginRow>> _roundIt = [];
    private readonly HashSet<string> _hidden;
    private readonly PluginRow[] _shown;
    private readonly Dictionary<string, IReadOnlyList<PluginRow>> _byKind;
    private readonly Dictionary<string, PluginRow> _shownById;

    /// <param name="given">In the order of their plugins: of two that want the same, the first has it.</param>
    /// <param name="hidden">The ids of rows that are not to be shown.</param>
    public RowTable(IReadOnlyList<PluginRow> given, IEnumerable<string> hidden)
    {
        var rows = new List<PluginRow>();
        foreach (var row in given)
            if (_byId.TryAdd(row.Card.Id, row)) rows.Add(row);
            else Refuse(row, $"{_byId[row.Card.Id].PluginId} has a row called {row.Card.Id} already");
        foreach (var row in rows)
            if (row.Card.Replaces is { } replaced) Replace(row, replaced);
        _hidden = [.. hidden.Select(Standing)];
        foreach (var row in rows)
            if (row.Card.Wraps is { } wrapped) _wraps[Standing(row.Card.Id)] = wrapped;
        foreach (var row in rows)
            if (row.Card.Wraps is { } wrapped) Wrap(row, wrapped);
        _shown = [.. rows.Where(row => !_replacedBy.ContainsKey(row.Card.Id) && !_wraps.ContainsKey(row.Card.Id) && !_hidden.Contains(row.Card.Id))
            .OrderBy(row => int.TryParse(row.Card.Values.GetValueOrDefault("order"), CultureInfo.InvariantCulture, out var place) ? place : 0)];
        _byKind = _shown.GroupBy(row => row.Card.Kind).ToDictionary(group => group.Key, group => (IReadOnlyList<PluginRow>)Array.AsReadOnly(group.ToArray()));
        _shownById = _shown.ToDictionary(row => row.Card.Id);
        foreach (var giving in _shown.Where(row => row.Card.Kind == ServiceAttribute.Kind).GroupBy(row => row.Card.Gives).Where(group => group.Key is not null))
            foreach (var second in giving.Skip(1)) Refuse(second, $"{giving.First().PluginId} gives {giving.Key} already, and that one is used");
    }

    /// <summary>What could not be granted: whose row, what it wanted, and why not.</summary>
    public List<(PluginRow Row, string Why)> Refused { get; } = [];

    /// <summary>Those of a kind in their order: always the same list for as long as the rows are the same.</summary>
    public IReadOnlyList<PluginRow> OfKind(string kind) => _byKind.GetValueOrDefault(kind) ?? [];

    /// <summary>The row an id leads to, or null where it is not shown.</summary>
    public PluginRow? Find(string id)
    {
        // Nearly every one that is asked for stands there itself.
        if (_shownById.GetValueOrDefault(id) is { } shown) return shown;
        if (_hidden.Contains(Standing(id))) return null;
        return Inside(id) is { } last ? _shownById.GetValueOrDefault(last) : null;
    }

    /// <summary>The rows that wrap one, from the inside out.</summary>
    public IReadOnlyList<PluginRow> RoundIt(PluginRow row) => _roundIt.GetValueOrDefault(row.Card.Id) ?? [];

    /// <summary>The rows that one is put round, from the inside out: none for a row that wraps nothing.</summary>
    public IReadOnlyList<PluginRow> Under(PluginRow row)
    {
        var place = Standing(row.Card.Id);
        if (!_wraps.ContainsKey(place) || Inside(place) is not { } inside || !_byId.TryGetValue(inside, out var original)) return [];
        return [original, .. RoundIt(original).TakeWhile(round => round.Card.Id != place)];
    }

    private void Refuse(PluginRow row, string why) => Refused.Add((row, why));

    private void Replace(PluginRow row, string replaced)
    {
        if (_byId.TryGetValue(replaced, out var original) && Unlike(original, row) is { } unlike) Refuse(row, unlike + ", so it cannot take its place");
        else if (Standing(row.Card.Id) == replaced) Refuse(row, $"{row.Card.Id} and {replaced} want to replace each other");
        else if (!_replacedBy.TryAdd(replaced, row.Card.Id))
        {
            Refuse(row, $"{replaced} is replaced by {_replacedBy[replaced]} already");
            // It would else stand beside the one that has the place.
            _replacedBy.TryAdd(row.Card.Id, _replacedBy[replaced]);
        }
    }

    private void Wrap(PluginRow row, string wrapped)
    {
        if (Inside(wrapped) is not { } inside) Refuse(row, $"{row.Card.Id} and {wrapped} want to wrap each other");
        // Else its plugin is off, and there is nothing to wrap.
        else if (_byId.TryGetValue(inside, out var original))
        {
            var place = Standing(row.Card.Id);
            if (Unlike(original, row) is { } unlike) Refuse(row, unlike + ", so it cannot wrap it");
            else if (_hidden.Contains(place)) return;
            else if (_roundIt.TryGetValue(inside, out var round)) round.Add(_byId[place]);
            else _roundIt[inside] = [_byId[place]];
        }
    }

    /// <summary>Why one row cannot do for another, or null where it can.</summary>
    private static string? Unlike(PluginRow original, PluginRow row)
    {
        var (first, second) = (original.Card, row.Card);
        if (first.Kind != second.Kind) return $"{first.Id} is a {first.Kind} and {second.Id} a {second.Kind}";
        return first.Kind == ServiceAttribute.Kind && first.Gives != second.Gives ? $"{first.Id} gives {first.Gives} and {second.Id} gives {second.Gives}" : null;
    }

    /// <summary>The id of what has the place of a row: its own, or that of what replaced it.</summary>
    private string Standing(string id)
    {
        var passed = new HashSet<string>();
        while (passed.Add(id) && _replacedBy.TryGetValue(id, out var next)) id = next;
        return id;
    }

    /// <summary>The id of what stands where one is looked for, and within all that wraps it. Null where rows wrap each other
    /// in a circle.</summary>
    private string? Inside(string id)
    {
        var passed = new HashSet<string>();
        while (passed.Add(id = Standing(id)))
        {
            if (!_wraps.TryGetValue(id, out var inner)) return id;
            id = inner;
        }
        return null;
    }
}
