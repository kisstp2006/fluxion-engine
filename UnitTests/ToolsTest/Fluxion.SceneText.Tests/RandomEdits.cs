// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.SceneText.Tests;

/// <summary>Edits made up by a seeded chance: the same ones for the same scene and seed.</summary>
sealed class RandomEdits(SceneFile file, int seed)
{
    private const int MostDepth = 4, OneInHowMany = 4;
    private static readonly string[] Values =
    [
        "1", "0.25", "-3e2", "true", "null", "\"text\"", "\"é, } ] // \\\" /* \"", "{}", "[]", "[1, 2, 3]", "{ \"x\": 1, \"y\": 2 }", "{\"x\":{\"z\":[{}]}}",
        "{\n  \"r\": 1, // red\n  \"g\": 0.5,\n}", "[\r\n    1,\r\n    2\r\n  ]",
    ];
    private static readonly string[] NewNames = ["Sprite", "Label", "x", "y", "groups", "enabled", "scripts", "ő \"q\""];

    private static readonly JsonDocumentOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private readonly Random _random = new(seed);
    private int _added;

    /// <summary>One edit of one to three changes; null when it changed nothing.</summary>
    public SceneStep? EditOnce()
    {
        using var edit = file.Edit("chance");
        for (var changes = _random.Next(1, 4); changes > 0; changes--) Change(edit);
        return edit.Commit();
    }

    private void Change(SceneEdit edit)
    {
        var entity = file.Entities.Count == 0 ? null : Any(file.Entities);
        switch (_random.Next(12))
        {
            case 0:
                Add(edit);
                break;
            // With all that hangs from it, so seldom, for much to be left.
            case 2 when entity is not null && _random.Next(OneInHowMany) == 0:
                Delete(edit, entity);
                break;
            case 3 or 4 when entity is not null:
                Move(edit, entity);
                break;
            case 5 or 6 when entity is not null && PathIn(entity, mayBeNew: false) is { } path:
                Remove(edit, entity, path);
                break;
            case 7 when entity is not null && PathIn(entity, mayBeNew: false) is { } path:
                MoveItemOrRename(edit, entity, path);
                break;
            case 1 or > 7 when entity is not null && PathIn(entity, mayBeNew: true) is { } path:
                Set(edit, entity, path, Any(Values));
                break;
        }
    }

    private void Set(SceneEdit edit, SceneEntity entity, string path, string json)
    {
        var wanted = AsNode(entity);
        var (holder, name) = Holder(wanted, path);
        if (holder is JsonArray list)
        {
            var index = int.Parse(name);
            if (index == list.Count) list.Add(Node(json));
            else list[index] = Node(json);
        }
        else ((JsonObject)holder)[name] = Node(json);
        edit.Set(entity.Key, path, json);
        Same(entity, wanted, $"{path} set to {json}");
    }

    private void Remove(SceneEdit edit, SceneEntity entity, string path)
    {
        var wanted = AsNode(entity);
        var (holder, name) = Holder(wanted, path);
        if (holder is JsonArray list) list.RemoveAt(int.Parse(name));
        else ((JsonObject)holder).Remove(name);
        edit.Remove(entity.Key, path);
        Same(entity, wanted, $"{path} removed");
    }

    private void MoveItemOrRename(SceneEdit edit, SceneEntity entity, string path)
    {
        var wanted = AsNode(entity);
        var (holder, name) = Holder(wanted, path);
        if (holder is JsonArray list)
        {
            var (from, to) = (int.Parse(name), _random.Next(list.Count));
            var item = list[from];
            list.RemoveAt(from);
            list.Insert(to, item);
            edit.MoveItem(entity.Key, path[..path.LastIndexOf('/')], from, to);
        }
        else
        {
            var newKey = Any(NewNames);
            if (holder[newKey] is not null || ((JsonObject)holder).ContainsKey(newKey)) return;
            var value = holder[name];
            ((JsonObject)holder).Remove(name);
            holder[newKey] = value;
            edit.RenameKey(entity.Key, path, newKey);
        }
        Same(entity, wanted, $"{path} moved or renamed");
    }

    private void Add(SceneEdit edit)
    {
        var parent = AnyParent();
        var before = file.Entities.Count;
        // The UUIDs are counted, so that the same edits give the same bytes.
        var first = NewUuid();
        string[] made = [$$"""{ "uuid": "{{first}}", "name": "new" }""", $$$"""{"uuid":"{{{first}}}","Sprite":{"width":{{{_random.Next(9)}}}}}""",
            $$"""[{ "uuid": "{{NewUuid()}}", "parent": "{{first}}" }, { "name": "above", "uuid": "{{first}}" }]""", "{\n  \"uuid\": \"" + first + "\", // new\n  \"Box\": {\n    \"size\": 1\n  }\n}"];
        var after = AnyChildOf(parent);
        var keys = edit.Add(Any(made), parent, after);
        Expect.True(file.Entities.Count == before + keys.Count && file.Find(first)!.Parent == parent, "added");
        StandsBehind(file.Find(first)!, after);
    }

    private void Delete(SceneEdit edit, SceneEntity entity)
    {
        var uuid = entity.Uuid;
        edit.Delete(entity.Key);
        Expect.True(file.Find(entity.Key) is null, "deleted");
        var isShared = file.Entities.Any(other => uuid is not null && other.Uuid == uuid);
        Expect.True(isShared || file.Entities.All(other => other.Parent != entity.Key), "with what hung from it");
    }

    private void Move(SceneEdit edit, SceneEntity entity)
    {
        var parent = AnyParent();
        for (var above = parent; above is { } key; above = file.Find(key)?.Parent)
            if (key == entity.Key) return;
        var after = AnyChildOf(parent);
        if (after == entity.Key) return;
        edit.Move(entity.Key, parent, after);
        Expect.True(entity.Parent == parent, "moved");
        StandsBehind(entity, after);
    }

    private void StandsBehind(SceneEntity entity, Guid? after)
    {
        var siblings = file.Entities.Where(each => each.Parent == entity.Parent).ToList();
        var place = siblings.IndexOf(entity);
        Expect.True((place == 0 ? null : (Guid?)siblings[place - 1].Key) == after, "it stands behind its sibling");
    }

    private Guid NewUuid() => new(seed, 0, 0x4000, BitConverter.GetBytes((long)++_added));

    /// <summary>Something other entities can hang from: one that is known by its own UUID, in no circle.</summary>
    private Guid? AnyParent()
    {
        if (file.Entities.Count == 0 || _random.Next(OneInHowMany) == 0) return null;
        var parent = Any(file.Entities);
        var met = new HashSet<Guid>();
        for (var above = parent; above is not null; above = above.Parent is { } key ? file.Find(key) : null)
            if (!met.Add(above.Key)) return null;
        return parent.Uuid == parent.Key ? parent.Key : null;
    }

    private Guid? AnyChildOf(Guid? parent)
    {
        var children = file.Entities.Where(entity => entity.Parent == parent).ToList();
        var place = _random.Next(children.Count + 1);
        return place == children.Count ? null : children[place].Key;
    }

    /// <summary>A path of something the entity has, or of something new beside it.</summary>
    private string? PathIn(SceneEntity entity, bool mayBeNew)
    {
        JsonNode at = AsNode(entity);
        var path = "";
        for (var depth = 0; depth < MostDepth; depth++)
        {
            var names = at is JsonObject fields ? [.. fields.Select(field => field.Key)] : Enumerable.Range(0, ((JsonArray)at).Count).Select(index => $"{index}").ToList();
            if (depth == 0) names.RemoveAll(name => name is "uuid" or "parent" or "name");
            if (mayBeNew && (names.Count == 0 || _random.Next(OneInHowMany) == 0)) return path + (at is JsonArray list ? $"{list.Count}" : Any(NewNames));
            if (names.Count == 0) return null;
            var name = Any(names);
            path += name;
            var inside = at is JsonArray items ? items[int.Parse(name)] : at[name];
            if (inside is not (JsonObject or JsonArray) || _random.Next(OneInHowMany) == 0) return path;
            at = inside;
            path += "/";
        }
        return path.TrimEnd('/');
    }

    private static (JsonNode Holder, string Name) Holder(JsonNode node, string path)
    {
        var names = path.Split('/');
        foreach (var name in names.AsSpan(..^1)) node = node is JsonArray list ? list[int.Parse(name)]! : node[name]!;
        return (node, names[^1]);
    }

    private static void Same(SceneEntity entity, JsonNode wanted, string what)
    {
        var node = AsNode(entity);
        if (!JsonNode.DeepEquals(node, wanted)) throw new Exception($"check failed: {what}:\n{node}\nand not\n{wanted}");
        Expect.True(true, what);
    }

    /// <summary>The whole entity as plain JSON.</summary>
    private static JsonObject AsNode(SceneEntity entity) => JsonNode.Parse(entity.Body, documentOptions: Reading)!.AsObject();

    private static JsonNode? Node(string json) => JsonNode.Parse(json, documentOptions: Reading);

    private T Any<T>(IReadOnlyList<T> all) => all[_random.Next(all.Count)];
}
