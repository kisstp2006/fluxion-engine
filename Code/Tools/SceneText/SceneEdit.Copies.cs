// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

public sealed partial class SceneEdit
{
    /// <summary>Copies entities with all that hangs from them, each copy behind what it is of. What the copies say of each other leads to the
    /// copies, and all else still names what it named. The scene is gone over once, however many there are.</summary>
    /// <param name="entities">One that hangs from another of them is copied with that one.</param>
    /// <param name="partOf">As for <see cref="Add"/>.</param>
    /// <returns>The copies of those that hang from no other of them, as the scene has them one behind the other.</returns>
    public IReadOnlyList<(Guid Of, Guid Copy)> Copy(IReadOnlyCollection<Guid> entities, Func<Guid, Guid, Guid, Guid?>? partOf = null)
    {
        var branches = BranchesOf([.. entities.Select(Target)]);
        var keys = branches.Values.SelectMany(branch => branch).ToDictionary(entity => entity.Key, _ => Guid.NewGuid());
        var instances = partOf is null ? [] : keys.Where(copy => _file.Find(copy.Key)!.Instance is not null).ToList();

        _listBefore ??= [.. _file.Entities];
        var (list, copies) = (new List<SceneEntity>(_file.Entities.Count + keys.Count), new List<(Guid, Guid)>(branches.Count));
        for (var index = 0; index < _file.Entities.Count; index++)
        {
            var top = _file.Entities[index];
            list.Add(top);
            if (!branches.TryGetValue(top, out var branch)) continue;
            // What hangs from it and stands right behind it stays there.
            var own = branch.ToHashSet();
            while (index + 1 < _file.Entities.Count && own.Contains(_file.Entities[index + 1])) list.Add(_file.Entities[++index]);
            var hasNext = index + 1 < _file.Entities.Count;
            var next = hasNext ? _file.Entities[index + 1] : _file.End;
            foreach (var entity in branch)
            {
                var copy = CopyOf(entity);
                // The first of all may stand on the line of the bracket, so where there is another, that one shows the way.
                copy.Text = Between(copy, next.Gap.ToArray(), SceneGaps.SeparatorOf((list.Count > 1 || !hasNext ? list[^1] : next).Gap), hasPrevious: true, next, hasNext);
                list.Add(copy);
            }
            copies.Add((top.Key, keys[top.Key]));
        }
        _calledNow.Add(keys);
        _file.PutAll(list);
        return copies;

        SceneEntity CopyOf(SceneEntity entity)
        {
            var key = keys[entity.Key];
            var copy = new SceneEntity(key, _rewriter.Set(entity.Text.ToArray(), entity.Start, SceneSyntax.Uuid, Quoted(key)));
            // Few name any other, which is known of each without its text being gone over again.
            if (instances.Count > 0 || entity.Names(keys.ContainsKey) || entity.Parent is { } parent && keys.ContainsKey(parent))
                copy.Text = WithReferences(copy, uuid => NewOf(uuid) is { } changed ? Quoted(changed) : null);
            return copy;
        }

        Guid? NewOf(Guid uuid)
        {
            if (keys.TryGetValue(uuid, out var changed)) return changed;
            foreach (var (from, to) in instances)
                if (partOf!(from, to, uuid) is { } part) return part;
            return null;
        }
    }

    /// <summary>Gives entities other UUIDs, which all that the scene says of them follows to, as when something else is to be called what they are.</summary>
    /// <param name="partOf">As for <see cref="Add"/>.</param>
    /// <returns>What each is called now.</returns>
    public IReadOnlyDictionary<Guid, Guid> Renew(IReadOnlyCollection<Guid> entities, Func<Guid, Guid, Guid, Guid?>? partOf = null)
    {
        var keys = entities.Select(Target).ToDictionary(static entity => entity.Key, static _ => Guid.NewGuid());
        if (keys.Count == 0) return keys;
        var instances = partOf is null ? [] : keys.Where(renewed => _file.Find(renewed.Key)!.Instance is not null).ToList();
        _listBefore ??= [.. _file.Entities];
        _file.PutAll([.. _file.Entities.Select(entity => keys.TryGetValue(entity.Key, out var key)
            ? new SceneEntity(key, _rewriter.Set(entity.Text.ToArray(), entity.Start, SceneSyntax.Uuid, Quoted(key))) : entity)]);
        foreach (var called in _calledNow)
            foreach (var (of, copy) in called.ToArray())
                if (keys.TryGetValue(copy, out var now)) called[of] = now;
        _calledNow.Add(new(keys));
        Rename(NowOf);
        return keys;

        Guid? NowOf(Guid uuid)
        {
            if (keys.TryGetValue(uuid, out var now)) return now;
            foreach (var (from, to) in instances)
                if (partOf!(from, to, uuid) is { } part) return part;
            return null;
        }
    }

    /// <summary>What hangs from each of these, itself first and in the file's order. Those that hang from another of them are left to that one.</summary>
    private Dictionary<SceneEntity, List<SceneEntity>> BranchesOf(HashSet<SceneEntity> entities)
    {
        var tops = new Dictionary<SceneEntity, SceneEntity?>();
        var branches = new Dictionary<SceneEntity, List<SceneEntity>>(entities.Count);
        foreach (var entity in _file.Entities)
            if (TopOf(entity) == entity) branches.Add(entity, [entity]);
        foreach (var entity in _file.Entities)
            if (tops[entity] is { } top && top != entity) branches[top].Add(entity);
        return branches;

        // The highest of them that it hangs from, or itself; null for one that is not copied.
        SceneEntity? TopOf(SceneEntity entity)
        {
            if (tops.TryGetValue(entity, out var known)) return known;
            var own = tops[entity] = entities.Contains(entity) ? entity : null;
            return tops[entity] = _file.ParentOf(entity) is { } parent && TopOf(parent) is { } above ? above : own;
        }
    }
}
