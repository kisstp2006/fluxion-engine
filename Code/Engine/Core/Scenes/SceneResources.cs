// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>What the scenes of a world have loaded of files, held once however many things name it: until the world goes, or the scene it came with is left for
/// another. The layers that come and go hold theirs themselves.</summary>
internal sealed class SceneResources
{
    /// <summary>What came with scenes that were left, each with the things that outlived its scene and may use it still.</summary>
    private readonly List<(HeldResources Held, List<Entity> Outlived)> _left = [];
    private HeldResources _now = new();

    /// <summary>Takes over what a scene that is open now has loaded.</summary>
    public void Take(HeldResources held) => held.MoveTo(_now);

    /// <summary>Notes what is loaded from now on, as while a component is read anew, until what this gives is disposed of. Whoever notes it already goes on to.</summary>
    public HeldResources.Noting Note(ResourceManager? resources) => new(resources, resources?.Noting ?? _now);

    /// <summary>The scenes that are open are left for another.</summary>
    /// <param name="outlived">What stays of them.</param>
    /// <returns>What nothing uses any more. It is to be let go of when the other scene is there, so that what both name is not read again.</returns>
    public HeldResources Leave(IEnumerable<Entity> outlived)
    {
        var unused = new HeldResources();
        foreach (var (held, _) in _left.Where(static scene => !scene.Outlived.Exists(static entity => entity.IsAlive))) held.MoveTo(unused);
        _left.RemoveAll(static scene => scene.Held.IsEmpty);
        // What outlived an earlier scene came with that one.
        var stay = outlived.Where(entity => !_left.Exists(scene => scene.Outlived.Contains(entity))).ToList();
        if (stay.Count == 0) _now.MoveTo(unused);
        else if (!_now.IsEmpty) _left.Add((_now, stay));
        _now = new();
        return unused;
    }

    /// <summary>All of it, for the owner of a world that ends.</summary>
    public HeldResources HandOver()
    {
        var all = new HeldResources();
        foreach (var (held, _) in _left) held.MoveTo(all);
        _left.Clear();
        _now.MoveTo(all);
        return all;
    }
}
