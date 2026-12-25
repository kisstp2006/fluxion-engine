// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;

namespace Fluxion.Renderer3D;

/// <summary>What asks for one of a frame's few places: where more asks than there are places the nearest to the eye have them, which is
/// said in the log the first time. While there is a place for each, nothing is chosen, and all stay in the order they came.
/// <code>
/// _near.Clear();
/// foreach (…) _near.Add(volume, distance);
/// foreach (ref readonly var volume in _near.Take(MostVolumes)) …
/// </code></summary>
/// <param name="told">What the log says of it, with the number of places.</param>
internal sealed class NearestFew<T>(Func<int, string> told)
{
    private const int FirstRoom = 16;
    /// <summary>What has a place already counts as this share as far as it is, so that two as far away as each other do not take it from
    /// one another every frame.</summary>
    private const float StaysNearer = 0.9f;

    private T[] _asking = new T[FirstRoom];
    private float[] _distances = new float[FirstRoom];
    private int[] _order = new int[FirstRoom];
    private int _count;
    private bool _isTold;

    public void Clear() => _count = 0;

    public void Add(in T asking, float distance, bool hasPlace = false)
    {
        if (_count == _asking.Length)
        {
            Array.Resize(ref _asking, _count * 2);
            Array.Resize(ref _distances, _count * 2);
            Array.Resize(ref _order, _count * 2);
        }
        _asking[_count] = asking;
        _distances[_count] = hasPlace ? distance * StaysNearer : distance;
        _order[_count] = _count++;
    }

    /// <summary>Those that have a place where there are <paramref name="places"/>, in the order they were added.</summary>
    public ReadOnlySpan<T> Take(int places)
    {
        if (_count <= places) return _asking.AsSpan(0, _count);
        if (!_isTold) Log.Warning(told(places));
        _isTold = true;
        Array.Sort(_distances, _order, 0, _count);
        Array.Sort(_order, 0, places);
        // Each comes from its own place or a later one.
        for (var at = 0; at < places; at++) _asking[at] = _asking[_order[at]];
        _count = places;
        return _asking.AsSpan(0, places);
    }
}
