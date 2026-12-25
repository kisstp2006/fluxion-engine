// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>A list whose items can be given back, for others to take.</summary>
internal interface IGivesRoom
{
    void GiveBack(int at, int count);
    /// <summary>The computer's memory it takes.</summary>
    long ComputerBytes { get; }
}

/// <summary>The room something took in GPU lists, given back all at once when it goes.</summary>
internal sealed class GpuRooms
{
    private readonly List<(IGivesRoom List, int At, int Count)> _taken = [];

    /// <summary>Room for <paramref name="count"/> items one after another; where they start.</summary>
    public int Take<T>(GpuList<T> list, int count) where T : unmanaged
    {
        var at = list.Reserve(count);
        if (count > 0) _taken.Add((list, at, count));
        return at;
    }

    /// <summary>Room for <paramref name="values"/>, which are put there; where they start.</summary>
    public int Take<T>(GpuList<T> list, ReadOnlySpan<T> values) where T : unmanaged
    {
        var at = Take(list, values.Length);
        values.CopyTo(list.Items[at..]);
        return at;
    }

    public void GiveBack()
    {
        foreach (var (list, at, count) in _taken) list.GiveBack(at, count);
        _taken.Clear();
    }
}
