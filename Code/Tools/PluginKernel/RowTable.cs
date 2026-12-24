// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Plugins.Kernel;

/// <summary>All rows of the plugins that are on, with what replaces, wraps and hides what.</summary>
internal sealed class RowTable
{
    private readonly Dictionary<string, PluginRow> _byId = [];
    private readonly Dictionary<string, string> _replacedBy = [];
    private readonly Dictionary<string, List<PluginRow>> _roundIt = [];
    private readonly PluginRow[] _shown;

    /// <param name="rows">In the order of their plugins: of two that want the same, the first has it.</param>
    /// <param name="hidden">The ids of rows that are not to be shown.</param>
    public RowTable(IReadOnlyList<PluginRow> rows, IEnumerable<string> hidden)
    {
        foreach (var row in rows)
            if (!_byId.TryAdd(row.Card.Id, row)) Refuse(row, $"{_byId[row.Card.Id].PluginId} has a row called {row.Card.Id} already");
        foreach (var row in rows)
            if (row.Card.Replaces is { } replaced) Replace(row, replaced);
        foreach (var row in rows)
            if (row.Card.Wraps is { } wrapped) Wrap(row, wrapped);
        var away = hidden.Select(Follow).ToHashSet();
        _shown = [.. rows.Where(row => _byId[row.Card.Id] == row && row.Card.Wraps is null && !_replacedBy.ContainsKey(row.Card.Id) && !away.Contains(row.Card.Id))
            .OrderBy(row => int.TryParse(row.Card.Values.GetValueOrDefault("order"), CultureInfo.InvariantCulture, out var place) ? place : 0)];
        foreach (var giving in _shown.Where(row => row.Card.Kind == ServiceAttribute.Kind).GroupBy(row => row.Card.Values.GetValueOrDefault(ServiceAttribute.GivesValue)).Where(group => group.Key is not null))
            foreach (var second in giving.Skip(1)) Refuse(second, $"{giving.First().PluginId} gives {giving.Key} already, and that one is used");
    }

    /// <summary>What could not be granted: whose row, what it wanted, and why not.</summary>
    public List<(PluginRow Row, string Why)> Refused { get; } = [];

    public IEnumerable<PluginRow> OfKind(string kind) => _shown.Where(row => row.Card.Kind == kind);

    /// <summary>The row an id leads to, or null where it is not shown.</summary>
    public PluginRow? Find(string id)
    {
        var last = Follow(id);
        return Array.Find(_shown, row => row.Card.Id == last);
    }

    /// <summary>The rows that wrap one, from the inside out.</summary>
    public IReadOnlyList<PluginRow> RoundIt(PluginRow row) => _roundIt.GetValueOrDefault(row.Card.Id) ?? [];

    private void Refuse(PluginRow row, string why) => Refused.Add((row, why));

    private void Replace(PluginRow row, string replaced)
    {
        if (_byId.TryGetValue(replaced, out var original) && original.Card.Kind != row.Card.Kind)
            Refuse(row, $"{replaced} is a {original.Card.Kind} and {row.Card.Id} a {row.Card.Kind}, so it cannot take its place");
        else if (Follow(row.Card.Id) == replaced)
            Refuse(row, $"{row.Card.Id} and {replaced} want to replace each other");
        else if (!_replacedBy.TryAdd(replaced, row.Card.Id))
        {
            Refuse(row, $"{replaced} is replaced by {_replacedBy[replaced]} already");
            // It would else stand beside the one that has the place.
            _replacedBy.TryAdd(row.Card.Id, _replacedBy[replaced]);
        }
    }

    private void Wrap(PluginRow row, string wrapped)
    {
        var inner = Follow(wrapped);
        // Whose plugin is off: there is nothing to wrap.
        if (!_byId.TryGetValue(inner, out var original)) return;
        if (original.Card.Wraps is not null) Refuse(row, $"{row.Card.Id} and {wrapped} want to wrap each other");
        else if (original.Card.Kind != row.Card.Kind) Refuse(row, $"{wrapped} is a {original.Card.Kind} and {row.Card.Id} a {row.Card.Kind}, so it cannot wrap it");
        else if (_roundIt.TryGetValue(inner, out var round)) round.Add(row);
        else _roundIt[inner] = [row];
    }

    /// <summary>The id of what stands where one is looked for: what replaced it, or what is inside where it wraps.</summary>
    private string Follow(string id)
    {
        var passed = new HashSet<string>();
        while (passed.Add(id))
        {
            if (_replacedBy.TryGetValue(id, out var next)) id = next;
            else if (_byId.TryGetValue(id, out var row) && row.Card.Wraps is { } inner) id = inner;
        }
        return id;
    }
}
