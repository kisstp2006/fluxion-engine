// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;

namespace Fluxion.SceneText;

/// <summary>What a file is made with of things that stand in a scene. What only the engine knows, how a part of an instance is called, it says
/// itself.</summary>
/// <param name="Instance">What the scene names the new file by: <c>uid://…</c>.</param>
/// <param name="Name">What the file is called where something is said of it.</param>
/// <param name="InInstance">What a thing of a file is called in an instance of it: given the instance's UUID and the one the file has.</param>
/// <param name="PartOf">As for <see cref="SceneEdit.Add"/>.</param>
/// <param name="IsThere">Whether a UUID is that of something in the scene. A link to it cannot stand in the file, as other scenes have it not.</param>
/// <param name="PathTo">The names from the first thing to one below it, as they are written beside a change, for people.</param>
public sealed record PrefabMaking(string Instance, string Name, Func<Guid, Guid, Guid> InInstance, Func<Guid, Guid, Guid, Guid?> PartOf, Func<Guid, bool> IsThere, Func<Guid, string> PathTo)
{
    /// <summary>Paths of what the first thing has for where it stands: that stays in the scene, and the file has the default.</summary>
    public IReadOnlyList<string> StaysInScene { get; init; } = [];
}

// A file made of what stands in a scene, an instance that becomes things of the scene, and one that is changed for another.
public sealed partial class SceneEdit
{
    /// <summary>How many names lead to one of an instance's changes: <c>changes/3</c>.</summary>
    private const int PathToChange = 2;

    /// <summary>Takes things out of the scene into a file of their own, and has an instance of it stand in their place. The things keep their
    /// UUIDs in the file, and what the scene says of them follows to what they are called in the instance. A link from them to something else
    /// in the scene is empty in the file, and is what differs in this instance.</summary>
    /// <param name="top">What the rest hangs from. Where it is an instance itself, the file is a variant of that one's.</param>
    /// <param name="below">All that hangs from it, in instances below it too.</param>
    /// <returns>The file, which is nowhere on the disk yet.</returns>
    public SceneFile MakePrefab(Guid top, IReadOnlyCollection<Guid> below, PrefabMaking making)
    {
        var target = Target(top);
        var own = below.Select(Target).Append(target).ToHashSet();
        var moved = _file.Entities.Where(own.Contains).ToList();
        var keys = moved.ToDictionary(entity => entity.Key, entity => entity == target ? top : making.InInstance(top, entity.Key));
        var instances = moved.Where(entity => entity.Instance is not null).Select(entity => entity.Key).ToList();
        var links = moved.SelectMany(LinksOutOf).ToList();

        var file = SceneFile.Read(Encoding.UTF8.GetBytes($"{{{_file.NewLine}  \"{SceneSyntax.Header}\": {SceneSyntax.Version},{_file.NewLine}  \"{SceneSyntax.Entities}\": []{_file.NewLine}}}{_file.NewLine}"), making.Name);
        using (var writing = file.Edit(Name))
        {
            foreach (var entity in moved)
            {
                // What is said of the first one is said of what stands in the scene for it.
                var (notesAbove, notesBehind) = (Array.Empty<byte>(), Array.Empty<byte>());
                if (entity != target) (notesAbove, notesBehind) = TakeOut(_file.IndexOf(entity));
                var whole = new SceneEntity(entity.Key, entity.Uuid == entity.Key ? entity.Text : _rewriter.Set(entity.Text.ToArray(), entity.Start, SceneSyntax.Uuid, Quoted(entity.Key)));
                whole.Text = WithReferences(whole, uuid => IsLinkOut(uuid) ? "null"u8.ToArray() : null);
                if (entity == target) whole.Text = WithParent(whole, null);
                writing.PutIn(file.Entities.Count, new(entity.Key, whole.Body.ToArray()), notesAbove, notesBehind);
            }
            foreach (var path in making.StaysInScene) writing.Remove(top, path);
            writing.Commit();
        }

        // What differs in an instance is said by its UUID, so it has one from now on.
        if (target.Uuid != top) Rewrite(target, _rewriter.Set(target.Text.ToArray(), target.Start, SceneSyntax.Uuid, Quoted(top)));
        var staying = making.StaysInScene.Select(path => (Path: path, Json: target.Json(path))).Where(static each => each.Json is not null).ToList();
        foreach (var name in target.Parts.Append(SceneSyntax.Name)) Remove(top, SceneSyntax.PathOf(name));
        Set(top, SceneSyntax.Instance, Text(making.Instance));
        foreach (var (path, json) in staying) Set(top, path, json!);
        foreach (var link in links) SetLink(link);
        Rename(NameNow, target);
        _calledNow.Add(keys);
        return SceneFile.Read(file.ToBytes(), making.Name);

        bool IsInside(Guid uuid) => keys.ContainsKey(uuid) || instances.Exists(instance => making.PartOf(instance, instance, uuid) is not null);
        bool IsLinkOut(Guid uuid) => !IsInside(uuid) && making.IsThere(uuid);

        // What was taken out is called in the scene now; null for all else.
        Guid? NameNow(Guid uuid)
        {
            if (keys.TryGetValue(uuid, out var now)) return now == uuid ? null : now;
            foreach (var instance in instances)
                if (instance != top && making.PartOf(instance, keys[instance], uuid) is { } part) return part;
            return null;
        }

        IEnumerable<LinkOut> LinksOutOf(SceneEntity entity)
        {
            var said = new HashSet<string>();
            foreach (var use in SceneUse.In(entity.Key, entity.Object))
            {
                if (!IsLinkOut(use.Named)) continue;
                var names = SceneSyntax.Split(use.Path);
                var change = names[0] == SceneSyntax.Changes ? entity.Changes[Number(names[1])] : null;
                var whole = WholeField(entity, names, change is null ? 0 : PathToChange);
                if (!said.Add(PathOf(whole))) continue;
                var json = Encoding.UTF8.GetString(Renamed(Encoding.UTF8.GetBytes(entity.Json(PathOf(whole))!)));
                var field = change is null ? whole : whole[PathToChange..];
                var (part, path) = (keys[entity.Key], entity == target ? "" : making.PathTo(entity.Key));
                if (change is { Part: { } changed })
                {
                    part = entity == target ? changed : making.PartOf(entity.Key, part, changed) ?? changed;
                    path = path.Length == 0 ? change.Path ?? "" : $"{path}/{change.Path}";
                }
                if (field[0] != SceneSyntax.Scripts) yield return new(part, path, null, PathOf(field), json);
                else
                {
                    var types = ItemsOf(entity, PathOf(whole[..^(field.Length - 1)]), "scripts", TypeOf);
                    var index = Number(field[1]);
                    yield return new(part, path, new(types[index]!, types.Take(index).Count(type => type == types[index])), PathOf(field[2..]), json);
                }
            }
        }

        // A link is a value of a component or a script; one in a list is said with the whole list, as a scene changes no item alone.
        static string[] WholeField(SceneEntity entity, string[] names, int from)
        {
            const int PathToScript = 2;
            for (var count = from + (names[from] == SceneSyntax.Scripts ? PathToScript : 0) + 1; count < names.Length; count++)
                if (entity.Json(PathOf(names[..count])) is ['[', ..]) return names[..count];
            return names;
        }

        static string PathOf(string[] names) => string.Join('/', names.Select(SceneSyntax.PathOf));
        static int Number(string item) => int.Parse(item, CultureInfo.InvariantCulture);

        byte[] Renamed(byte[] json)
        {
            const string Key = "a";
            var holder = new SceneEntity(Guid.Empty, (byte[])[.. Encoding.UTF8.GetBytes($"{{\"{Key}\":"), .. json, (byte)'}']);
            holder.Text = WithReferences(holder, uuid => NameNow(uuid) is { } now ? Quoted(now) : null);
            return Encoding.UTF8.GetBytes(holder.Json(Key)!);
        }

        void SetLink(LinkOut link)
        {
            if (link.Script is { } script) SetScriptInside(top, link.Part, link.PartPath, script, link.Field, link.Json);
            else SetInside(top, link.Part, link.PartPath, link.Field, link.Json);
        }
    }

    /// <summary>A value of something taken into a file that names what stays in the scene, as the scene says it of the instance.</summary>
    /// <param name="Script">The script it is a field of; null for a component's.</param>
    /// <param name="Json">The value with the names the scene has now.</param>
    private sealed record LinkOut(Guid Part, string PartPath, ScriptPlace? Script, string Field, string Json);

    /// <summary>Has an instance be what it is made of: things of the scene, which follow its file no longer. They have the UUIDs the scene knew
    /// them by, so whatever names them still does.</summary>
    /// <param name="json">The things as a list, each with its UUID and its parent's, the instance itself first: as the engine writes them.</param>
    public void Unpack(Guid instance, string json)
    {
        var target = Target(instance);
        if (target.Instance is null) throw new ArgumentException($"{_file.PathOf(target)} is no instance, and there is nothing to unpack");
        var text = SceneRewriter.ValueOf(json);
        if (SceneSyntax.ItemsAt(text, 0) is not { IsList: true, All: { Count: > 0 } items }) throw new ArgumentException("what an instance is made of is a list of entities");
        var things = items.Select(item => new SceneEntity(Guid.Empty, text[item.ValueStart..item.ValueEnd])).Select(static read => new SceneEntity(read.Uuid ?? Guid.Empty, read.Text)).ToList();
        if (things[0].Key != instance) throw new ArgumentException("the first of what an instance is made of is the instance itself");
        if (things.Skip(1).FirstOrDefault(thing => thing.Key == Guid.Empty || _file.HasKey(thing.Key)) is { } taken) throw new ArgumentException($"{_file.Name} has an entity {taken.Key} already");

        var parent = target.Parent;
        var isLocked = target.Json(SceneSyntax.Locked);
        Rewrite(target, (byte[])[.. target.Gap, .. _rewriter.Fit(things[0].Text.ToArray(), SceneGaps.IndentOf(SceneGaps.SeparatorOf(target.Gap)))]);
        Rewrite(target, WithParent(target, parent));
        if (isLocked is not null && target.Json(SceneSyntax.Locked) is null) Set(instance, SceneSyntax.Locked, isLocked);
        var place = _file.IndexOf(target) + 1;
        foreach (var thing in things.Skip(1)) PutIn(place++, thing);
    }

    /// <summary>Has an instance be one of another file. What differs in it stays, each on the part <paramref name="partOf"/> says, and what the
    /// scene says of its parts follows to them.</summary>
    /// <param name="partOf">What a part is called now, and its path there; null for one the other file has not, or one with the same name: its
    /// differences are kept, and go to nothing until they are pointed elsewhere.</param>
    public void Swap(Guid instance, string source, Func<Guid, (Guid Part, string Path)?> partOf)
    {
        var target = Target(instance);
        if (target.Instance is null) throw new ArgumentException($"{_file.PathOf(target)} is no instance, and nothing it could be one of instead");
        Set(instance, SceneSyntax.Instance, Text(source));
        for (var index = 0; index < target.Changes.Count; index++)
            if (target.Changes[index] is { Part: { } part } change && partOf(part) is { } now && now.Path != change.Path) Set(instance, $"{SceneSyntax.Changes}/{index}/{SceneSyntax.Path}", Text(now.Path));
        Rename(uuid => partOf(uuid)?.Part);
    }

    /// <summary>Has all that the scene says of others follow to what these are called now: links, what hangs from them, and what differs in
    /// parts of instances.</summary>
    /// <param name="nameNow">What a UUID is now; null for one that stays.</param>
    public void Rename(Func<Guid, Guid?> nameNow) => Rename(nameNow, null);

    private void Rename(Func<Guid, Guid?> nameNow, SceneEntity? without)
    {
        ThrowIfOver();
        foreach (var each in _file.Entities)
            if (each != without && (each.Names(IsChanged) || each.Parent is { } parent && IsChanged(parent)))
                Rewrite(each, WithReferences(each, uuid => IsChanged(uuid) ? Quoted(nameNow(uuid)!.Value) : null));

        bool IsChanged(Guid uuid) => nameNow(uuid) is { } now && now != uuid;
    }
}
