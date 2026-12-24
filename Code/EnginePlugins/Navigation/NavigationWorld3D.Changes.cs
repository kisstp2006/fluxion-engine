// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Navigation;

/// <summary>Agents noticing that the map changed under them. Each change of a region or a link (come, gone, moved, baked
/// again) is remembered as the box it is in: a way that goes through one is found again, and so is every way that ended
/// short of its target, which a door opened or a floor come may let through. Of many agents, a few are done a frame.</summary>
public sealed partial class NavigationWorld3D
{
    /// <summary>How many ways are found again in a frame because the map changed; the others wait for the next
    /// ones.</summary>
    public int MostRefindsPerFrame { get; set; } = 8;

    /// <summary>How near a way may be to what changed and be taken to go through it: its corners are on the floor, and a
    /// floor's box is flat.</summary>
    private const float ChangeMargin = 0.5f;
    /// <summary>The changes remembered. An agent that has missed more finds its way again.</summary>
    private const int MostChanges = 64;

    /// <summary>Where the map changed, and the number it had then.</summary>
    private readonly record struct MapChange(uint Version, Vector3 Low, Vector3 High);

    private readonly List<MapChange> _changes = [];
    /// <summary>Counts up each time the map is made of something else, and the last change no longer remembered.</summary>
    private uint _mapVersion, _forgottenVersion;
    private ulong _lookedFrame = ulong.MaxValue;
    private int _refinds;

    /// <summary>Makes the map again if it changed, once a frame however many agents ask.</summary>
    private void LookAtMap()
    {
        if (_lookedFrame == World.Time.Frame) return;
        _lookedFrame = World.Time.Frame;
        _refinds = 0;
        _ = Map;
    }

    /// <summary>Whether the way of an agent at <paramref name="at"/> is no longer to be gone by. One the change does not
    /// touch is good for the map as it is now.</summary>
    private bool ChangedUnder(AgentState state, Vector3 at, float clearance)
    {
        if (state.MapSeen == _mapVersion) return false;
        if (state.Partial || state.MapSeen < _forgottenVersion || GoesThroughChange(state, at, clearance + ChangeMargin)) return true;
        state.MapSeen = _mapVersion;
        return false;
    }

    /// <summary>Whether it is this agent's turn to find its way again.</summary>
    private bool TakeRefind() => _refinds < MostRefindsPerFrame && ++_refinds > 0;

    private bool GoesThroughChange(AgentState state, Vector3 at, float margin)
    {
        var path = CollectionsMarshal.AsSpan(state.Path);
        foreach (ref readonly var change in CollectionsMarshal.AsSpan(_changes))
        {
            if (change.Version <= state.MapSeen) continue;
            var (low, high) = (change.Low - new Vector3(margin), change.High + new Vector3(margin));
            var from = at;
            foreach (var to in path[Math.Min(state.Next, path.Length)..])
            {
                if (LegMeets(from, to, low, high)) return true;
                from = to;
            }
        }
        return false;
    }

    /// <summary>Whether the straight way between two points goes through a box.</summary>
    private static bool LegMeets(Vector3 from, Vector3 to, Vector3 low, Vector3 high)
    {
        float enters = 0, leaves = 1;
        for (var axis = 0; axis < 3; axis++)
        {
            var (start, along) = (from[axis], to[axis] - from[axis]);
            if (MathF.Abs(along) < Still)
            {
                if (start < low[axis] || start > high[axis]) return false;
                continue;
            }
            var (first, second) = ((low[axis] - start) / along, (high[axis] - start) / along);
            enters = MathF.Max(enters, MathF.Min(first, second));
            leaves = MathF.Min(leaves, MathF.Max(first, second));
        }
        return enters <= leaves;
    }

    /// <summary>Remembers where the regions and links the map is made of now differ from those it was made of.</summary>
    private void NoteChanges(List<RegionKey> regionsBefore, List<LinkKey> linksBefore, bool everywhere)
    {
        var version = _mapVersion + 1;
        if (everywhere) _changes.Add(new MapChange(version, new Vector3(float.NegativeInfinity), new Vector3(float.PositiveInfinity)));
        foreach (var region in _regions)
            if (!regionsBefore.Contains(region)) Note(version, region);
        foreach (var region in regionsBefore)
            if (!_regions.Contains(region)) Note(version, region);
        foreach (var link in _links)
            if (!linksBefore.Contains(link)) Note(version, link);
        foreach (var link in linksBefore)
            if (!_links.Contains(link)) Note(version, link);
        if (_changes.Count == 0 || _changes[^1].Version != version) return;
        _mapVersion = version;
        var many = _changes.Count - MostChanges;
        if (many <= 0) return;
        _forgottenVersion = _changes[many - 1].Version;
        _changes.RemoveRange(0, many);
    }

    private void Note(uint version, in RegionKey region)
    {
        var (low, high) = (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));
        foreach (var vertex in region.Mesh.Vertices)
        {
            var placed = Vector3.Transform(vertex, region.ToWorld);
            (low, high) = (Vector3.Min(low, placed), Vector3.Max(high, placed));
        }
        _changes.Add(new MapChange(version, low, high));
    }

    private void Note(uint version, in LinkKey link) =>
        _changes.Add(new MapChange(version, Vector3.Min(link.Jump.Start, link.Jump.End), Vector3.Max(link.Jump.Start, link.Jump.End)));
}
