// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Things that frames handed to the graphics card may still read, such as textures and places in a table: each is let go
/// once the card is past those frames, however many or few they are.</summary>
/// <param name="letGo">Lets one of them go.</param>
internal sealed class LeavingThings<T>(Device device, Action<T> letGo)
{
    /// <summary>What left since the last frame began: a list of that frame may name it that was not handed over yet.</summary>
    private readonly List<T> _new = [];
    private readonly List<(T Thing, WorkPoint Point)> _waiting = [];

    public void Add(T thing) => _new.Add(thing);

    /// <summary>As a frame begins, with all lists of the one before handed over: what the card is past goes.</summary>
    public void NewFrame()
    {
        if (_new.Count > 0)
        {
            var point = device.PointNow();
            foreach (var thing in _new) _waiting.Add((thing, point));
            _new.Clear();
        }
        for (var at = _waiting.Count - 1; at >= 0; at--)
        {
            if (!device.HasPassed(_waiting[at].Point)) continue;
            letGo(_waiting[at].Thing);
            _waiting[at] = _waiting[^1];
            _waiting.RemoveAt(_waiting.Count - 1);
        }
    }

    /// <summary>All of them at once, when the card reads nothing any more.</summary>
    public void LetAllGo()
    {
        foreach (var thing in _new) letGo(thing);
        foreach (var (thing, _) in _waiting) letGo(thing);
        _new.Clear();
        _waiting.Clear();
    }
}
