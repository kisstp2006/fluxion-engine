// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

// What a scene says of an instance over what the instance's own file says.
public sealed partial class SceneReader
{
    /// <summary>Takes off what the entity's object says its instance's own file gave it and it has not: components, scripts and
    /// groups.</summary>
    private void TakeOff(Utf8JsonReader json, EntityId entity)
    {
        while (NextField(ref json))
        {
            var isGroup = json.ValueTextEquals(Scene.RemovedGroupsKey);
            if (!isGroup && !json.ValueTextEquals(Scene.RemovedKey))
            {
                json.Skip();
                continue;
            }
            var key = isGroup ? Scene.RemovedGroupsKey : Scene.RemovedKey;
            var field = json;
            json.Read();
            try
            {
                if (json.TokenType != JsonTokenType.StartArray) throw Wrong(key, "what its scene gives it that it has not, which is a list of names");
                var names = new List<string>();
                while (NextItem(ref json)) names.Add(Text(ref json, key));
                if (isGroup) foreach (var name in names) World.Tree.RemoveFromGroup(entity, name);
                else TakeOff(entity, names);
            }
            catch (SceneException wrong) when (ListsProblems)
            {
                PassOver(ref json, field, wrong);
            }
        }
    }

    private void TakeOff(EntityId entity, List<string> names)
    {
        var scripts = World.TryGetModule<Scripts>(out var module) ? module.ListOn(entity)?.Where(script => !script.Stopped).ToList() : null;
        World.TryGetModule<SceneKept>(out var kept);
        // The numbers count the scripts as the instance's own file has them, before any goes.
        var stopping = new List<Script>();
        var forgotten = new List<string>();
        foreach (var name in names)
        {
            var component = SceneComponents.Find(name);
            if (component is not null) component.Remove(World.Entities, entity);
            else if (SceneBeside.Find(name) is { } beside && MayUse(beside.GetType())) beside.TakeOff(World, entity);
            else
            {
                var (type, place) = ScriptPlace.Parse(name);
                if (ScriptTypes.Find(type) is { } known && scripts?.Where(script => script.ScriptType == known).ElementAtOrDefault(place) is { } script) stopping.Add(script);
                else if (kept?.UnknownScriptsOf(entity).Where(text => SceneText.TypeOf(text) == type).ElementAtOrDefault(place) is { } text) forgotten.Add(text);
            }
            kept?.Drop(entity, name);
            if (component is not null) kept?.Drop(entity, component.Name);
        }
        foreach (var script in stopping) module!.Remove(script);
        foreach (var text in forgotten) kept!.DropScript(entity, text);
    }

    /// <summary>Keeps the text of what the scene opened says of an instance in it; <paramref name="json"/> is left where it is.</summary>
    private void KeepAsRead(Utf8JsonReader json, EntityId entity, string key)
    {
        if (_instance is null && _change < 0) World.ModuleOrAdd<SceneKept>().KeepAsRead(entity, key, RawText(ref json));
    }

    /// <summary>The changes to the parts of the instance <paramref name="root"/>. One whose part is not there is kept as it is
    /// written, and said.</summary>
    private void ReadChanges(ref Utf8JsonReader json, EntityId root)
    {
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong(Scene.ChangesKey, "the changes to an instance's parts, which are a list");
        for (_change = 0; NextItem(ref json); _change++)
        {
            var item = json;
            try
            {
                ReadChange(ref json, root);
            }
            catch (Exception wrong) when (ListsProblems)
            {
                AddProblem("", wrong);
                json = item;
                json.Skip();
            }
            if (ListsProblems) _entity = World.Tree.UuidOrNew(root);
        }
        _change = -1;
    }

    /// <summary>What is wrong with something that is taken out is nobody's concern.</summary>
    private void ForgetProblemsBelow(EntityId top)
    {
        var (gone, next) = (new HashSet<Uuid>(), new Stack<EntityId>([top]));
        while (next.TryPop(out var at))
        {
            gone.Add(World.Tree.UuidOrNew(at));
            foreach (var child in World.Tree.ChildrenOf(at)) next.Push(child.Id);
        }
        foreach (var problem in _problems!.Where(problem => gone.Contains(problem.Entity)).ToList()) _problems!.Remove(problem);
    }

    private void ReadChange(ref Utf8JsonReader json, EntityId root)
    {
        if (json.TokenType != JsonTokenType.StartObject) throw Wrong("", "a change, which is an object");
        var (uuid, path, isDeleted) = (default(Uuid), "", false);
        var ahead = json;
        while (NextField(ref ahead))
        {
            var isUuid = ahead.ValueTextEquals(Scene.UuidKey);
            var (isPath, isDeletedKey) = (ahead.ValueTextEquals(Scene.PathKey), ahead.ValueTextEquals(Scene.DeletedKey));
            ahead.Read();
            if (isUuid) uuid = UuidOf(ref ahead, Scene.UuidKey);
            else if (isPath) path = Text(ref ahead, Scene.PathKey);
            else if (isDeletedKey) isDeleted = Boolean(ref ahead, Scene.DeletedKey);
            else ahead.Skip();
        }
        var kept = World.ModuleOrAdd<SceneKept>();
        var part = uuid.IsNil ? default : EntityOf(uuid);
        if (part.IsNone || part == root || !kept.IsInsideInstance(part) || !World.Tree.IsDescendantOf(part, root))
        {
            var text = RawText(ref json);
            kept.KeepChange(root, text);
            // The part may be in a layer that is away, and is changed when it comes.
            if (World.TryGetModule<SceneLayers>(out var layers) && layers.TakeChange(root, uuid, text, _scope)) return;
            // A part that is gone and was to be deleted leaves nothing to say.
            if (isDeleted) return;
            var gone = $"the instance has no part {(path.Length > 0 ? path : uuid.ToString())}, and what the scene changes in it is kept and does nothing";
            if (ListsProblems) AddProblem(PlaceOf(""), gone, SceneProblemKind.MissingEntity);
            else Log.Warning($"{Where("")}: {gone} ({uuid})");
        }
        else if (isDeleted)
        {
            if (_problems is { Count: > 0 }) ForgetProblemsBelow(part);
            World.Tree.Destroy(part);
            json.Skip();
        }
        else
        {
            if (ListsProblems) _entity = World.Tree.UuidOrNew(part);
            ReadKeys(ref json, part, isInstance: true);
        }
    }
}

/// <summary>How a script of an entity is named where one is removed: by its type, and by its number among the entity's of that
/// type from the second on, <c>Game.Turret#2</c>.</summary>
internal static class ScriptPlace
{
    private const char Mark = '#';

    public static string Of(string type, int place) => place == 0 ? type : $"{type}{Mark}{place + 1}";

    public static (string Type, int Place) Parse(string name) =>
        name.LastIndexOf(Mark) is > 0 and var mark && int.TryParse(name.AsSpan(mark + 1), out var number) && number > 0 ? (name[..mark], number - 1) : (name, 0);
}
