// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>Where a resource is kept on the GPU, by each table that keeps it: a renderer has tables of its own, and
/// several may draw one resource, side by side or one after another. The first table's place is found at once, as most
/// resources have only that one.</summary>
internal struct GpuPlaces
{
    /// <summary>What a table that does not keep the resource finds.</summary>
    public const int Nowhere = -1;

    private object? _first;
    private int _place;
    private List<(object Table, int Place)>? _more;

    /// <summary>The place in <paramref name="table"/>, or <see cref="Nowhere"/>.</summary>
    public readonly int In(object table)
    {
        if (ReferenceEquals(_first, table)) return _place;
        if (_more is not null)
            foreach (var (other, place) in _more)
                if (ReferenceEquals(other, table)) return place;
        return Nowhere;
    }

    /// <summary>Every table that keeps the resource.</summary>
    public readonly IEnumerable<object> Tables
    {
        get
        {
            var tables = new List<object>();
            if (_first is not null) tables.Add(_first);
            if (_more is not null)
                foreach (var (table, _) in _more) tables.Add(table);
            return tables;
        }
    }

    public void Put(object table, int place)
    {
        if (_first is null && In(table) == Nowhere || ReferenceEquals(_first, table))
        {
            (_first, _place) = (table, place);
            return;
        }
        _more ??= [];
        for (var at = 0; at < _more.Count; at++)
            if (ReferenceEquals(_more[at].Table, table))
            {
                _more[at] = (table, place);
                return;
            }
        _more.Add((table, place));
    }

    /// <summary>The table keeps the resource no more, or is gone itself.</summary>
    public void Forget(object table)
    {
        if (ReferenceEquals(_first, table)) _first = null;
        else _more?.RemoveAll(other => ReferenceEquals(other.Table, table));
    }
}
