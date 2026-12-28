// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

// What an instance has that its own file does not give it. The file is made once more, as it is, for the time of the writing,
// and each part of the instance is compared with the part of the same steps there.
public sealed partial class SceneWriter
{
    /// <summary>An instance of each file as it is, by its path; none for one that could not be made.</summary>
    private readonly Dictionary<string, EntityId> _templates = [];
    /// <summary>What the templates hang from, which is no part of the scene.</summary>
    private readonly HashSet<EntityId> _holders = [];
    /// <summary>The parts of all instances, by the UUIDs this scene gives them.</summary>
    private readonly Dictionary<Uuid, EntityId> _parts = [];
    /// <summary>All that a template's entity holds, as text, for those that point at no part of their own file: a part of an instance with the
    /// same text differs in nothing, and most are so.</summary>
    private readonly Dictionary<EntityId, byte[]> _templateTexts = [];
    private readonly Dictionary<EntityId, (JsonObject Parts, List<(string Type, JsonObject Json, Script? Script)> Scripts)> _wholeTemplates = [];
    private readonly Dictionary<EntityId, string> _templatePaths = [];
    /// <summary>Whether what was written since it was last set names a part of the template, which each instance calls otherwise.</summary>
    private bool _hasNamedTemplate;
    private readonly ArrayBufferWriter<byte> _compared = new();
    private Utf8JsonWriter? _comparing;
    /// <summary>The template being compared with, whose parts go by the UUIDs they have in the instance <see cref="_templateIs"/>.</summary>
    private EntityId _template;
    private Uuid _templateIs;

    private void MakeTemplates()
    {
        if (_kept is not { } kept) return;
        var instances = kept.Instances.Where(held => _layers?.AwayAt(held.Root) is null && (_options.Root.IsNone || held.Root == _options.Root || World.Tree.IsDescendantOf(held.Root, _options.Root))).ToList();
        if (instances.Count == 0) return;
        if (_options.Resources is not { } resources)
        {
            Log.Warning("the changes to the parts of the scene's instances are saved as they were read, without what was changed since: it is written without the resource manager that reads the instances' files");
            return;
        }
        foreach (var (_, path) in instances)
        {
            if (_templates.ContainsKey(path)) continue;
            try
            {
                _templates[path] = _held.While(resources, () => SceneReader.MakeTemplate(World, path, new SceneLoadOptions { Files = resources.Files, Resources = resources, Problems = [], WithoutCode = kept.WithoutCode }));
                _holders.Add(World.Tree.ParentOf(_templates[path]));
            }
            catch (Exception wrong)
            {
                Log.Warning($"the changes to the parts of the instances of \"{path}\" are saved as they were read, without what was changed since: {wrong.Message}");
                _templates[path] = default;
            }
        }
        kept.Prune();
        foreach (var (part, place) in kept.Parts)
            if (place.Steps is { } steps) _parts[steps.From(World.Tree.UuidOrNew(place.Entity))] = part;
    }

    /// <summary>What the scene calls an entity: a part of an instance goes by the instance's UUID and its steps from there, also
    /// where the world had to give it another.</summary>
    internal Uuid UuidInFile(EntityId entity)
    {
        if (entity == _template)
        {
            _hasNamedTemplate = true;
            return _templateIs;
        }
        if (_kept is null || !_kept.TryPlaceOf(entity, out var place) || place.Steps is not { } steps) return World.Tree.UuidOrNew(entity);
        if (place.Entity != _template) return steps.From(World.Tree.UuidOrNew(place.Entity));
        _hasNamedTemplate = true;
        return steps.From(_templateIs);
    }

    private void WriteInstance(EntityId entity, bool writeParent, string path, EntityId template)
    {
        (_template, _templateIs) = (template, World.Tree.UuidOrNew(entity));
        Json.WriteStartObject();
        WriteNames(entity, writeParent);
        WriteFields(IsAsIn(template, entity) ? [] : Differences(entity, template), path);
        var changes = new JsonArray();
        AddChanges(changes, entity, entity, template, "");
        foreach (var lost in _kept!.LostChangesOf(entity)) changes.Add(Parsed(lost));
        if (changes.Count > 0)
        {
            Json.WritePropertyName(Scene.ChangesKey);
            changes.WriteTo(Json);
        }
        Json.WriteEndObject();
        _template = default;
    }

    /// <summary>Writes the fields, and the instance's file where a scene has it: behind what the entity is called.</summary>
    private void WriteFields(JsonObject fields, string instance)
    {
        foreach (var key in (ReadOnlySpan<string>)[Scene.NameKey, Scene.EnabledKey, Scene.GroupsKey])
        {
            if (!fields.TryGetPropertyValue(key, out var value)) continue;
            Json.WritePropertyName(key);
            value!.WriteTo(Json);
            fields.Remove(key);
        }
        Json.WriteString(Scene.InstanceKey, instance);
        foreach (var (key, value) in fields)
        {
            Json.WritePropertyName(key);
            WriteNode(value);
        }
    }

    private void WriteNode(JsonNode? value)
    {
        if (value is null) Json.WriteNullValue();
        else value.WriteTo(Json);
    }

    /// <summary>Adds what differs in the parts below <paramref name="partAbove"/> from those below the template's part
    /// <paramref name="above"/>, each under its path.</summary>
    private void AddChanges(JsonArray changes, EntityId instance, EntityId partAbove, EntityId above, string pathAbove)
    {
        var tree = World.Tree;
        foreach (var child in tree.ChildrenOf(above))
        {
            var path = PathIn(above, child.Id, pathAbove);
            var uuid = UuidInFile(child.Id);
            var change = new JsonObject();
            if (!_parts.TryGetValue(uuid, out var part) || !tree.IsDescendantOf(part, instance))
            {
                if (!part.IsNone) Log.Warning($"{path} hangs outside its instance, where no scene can put it: it is saved as deleted there");
                change[Scene.DeletedKey] = true;
                AddChange(uuid, path, change);
                continue;
            }
            if (!tree.IsSaved(part)) continue;
            if (tree.ParentOf(part) != partAbove) Log.Warning($"{path} hangs from another part of its instance now, which no scene can say: it is saved where the instance's own file has it");
            if (!IsAsIn(child.Id, part) && Differences(part, child.Id) is { Count: > 0 } differences) AddChange(uuid, path, differences);
            // What is in a layer that is away is as it was.
            if (_layers?.IsAway(part) != true) AddChanges(changes, instance, part, child.Id, path);
        }

        void AddChange(Uuid uuid, string path, JsonObject differences)
        {
            var change = new JsonObject { [Scene.UuidKey] = uuid.ToString(), [Scene.PathKey] = path };
            foreach (var (key, value) in differences) change[key] = value?.DeepClone();
            changes.Add((JsonNode)change);
        }
    }

    /// <summary>The path of a template's part, which is the same for every instance.</summary>
    private string PathIn(EntityId above, EntityId child, string pathAbove)
    {
        if (_templatePaths.TryGetValue(child, out var known)) return known;
        var names = new HashSet<string>();
        foreach (var each in World.Tree.ChildrenOf(above)) _templatePaths[each.Id] = SceneInstancers.Join(pathAbove, SceneInstancers.StepOf(each.Name, names));
        return _templatePaths[child];
    }

    /// <summary>Whether <paramref name="entity"/> is found to have just what <paramref name="template"/> has, by their texts; false where that
    /// has to be looked at one by one.</summary>
    private bool IsAsIn(EntityId template, EntityId entity)
    {
        var tree = World.Tree;
        if (tree.NameOf(entity) != tree.NameOf(template) || tree.IsEnabled(entity) != tree.IsEnabled(template) || !tree.GroupsOf(entity).SequenceEqual(tree.GroupsOf(template))) return false;
        if (_layers?.HasEmptyLinks(entity) == true) return false;
        if (!_templateTexts.TryGetValue(template, out var text))
        {
            _hasNamedTemplate = false;
            text = TextOf(template).ToArray();
            if (!_hasNamedTemplate) _templateTexts[template] = text;
        }
        return TextOf(entity).SequenceEqual(text);
    }

    /// <summary>What <see cref="WriteAllOf(EntityId)"/> tells, in the quickest way, only to see whether it is as it was; good until the next is asked for.</summary>
    internal ReadOnlySpan<byte> LookOf(EntityId entity)
    {
        LookAtWorld();
        return TextOf(entity, withNames: true);
    }

    /// <summary>What is written is a running thing, with no scene around it.</summary>
    private void LookAtWorld()
    {
        _kept = World.ModuleOrAdd<SceneKept>();
        _scripts = World.TryGetModule<Scripts>(out var scripts) ? scripts : null;
    }

    /// <summary>Everything an entity holds, with every field; good until the next is asked for.</summary>
    private ReadOnlySpan<byte> TextOf(EntityId entity, bool withNames = false)
    {
        var (json, writesAll) = (Json, WritesAll);
        _compared.ResetWrittenCount();
        _comparing ??= new Utf8JsonWriter(_compared, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        _comparing.Reset();
        (Json, WritesAll) = (_comparing, true);
        try
        {
            Json.WriteStartObject();
            if (withNames)
            {
                Json.WriteString(Scene.NameKey, World.Tree.NameOf(entity));
                Json.WriteBoolean(EnabledKey, World.Tree.IsEnabled(entity));
                foreach (var group in World.Tree.GroupsOf(entity)) Json.WriteString(Scene.GroupsKey, group);
            }
            WriteParts(entity);
            foreach (var (key, kept) in _kept!.UnknownOf(entity)) Json.WriteString(key, kept);
            Json.WriteStartArray(ScriptsKey);
            foreach (var script in _scripts?.ListOn(entity) ?? [])
                if (Writable(script)) WriteAllOf(script);
            foreach (var kept in _kept.UnknownScriptsOf(entity)) Json.WriteStringValue(kept);
            Json.WriteEndArray();
            Json.WriteEndObject();
            Json.Flush();
        }
        finally
        {
            (Json, WritesAll) = (json, writesAll);
        }
        return _compared.WrittenSpan;
    }

    /// <summary>What an entity has that its template has not or has otherwise, as an entity's object in a scene says it.</summary>
    private JsonObject Differences(EntityId entity, EntityId template)
    {
        var tree = World.Tree;
        var found = new JsonObject();
        if (tree.NameOf(entity) is { } name && name != tree.NameOf(template)) found[Scene.NameKey] = name;
        if (tree.IsEnabled(entity) != tree.IsEnabled(template)) found[Scene.EnabledKey] = tree.IsEnabled(entity);
        string[] groups = [.. tree.GroupsOf(entity)], given = [.. tree.GroupsOf(template)];
        AddNames(found, Scene.GroupsKey, groups.Except(given));
        AddNames(found, Scene.RemovedGroupsKey, given.Except(groups));

        var parts = PartsOf(entity);
        var (before, scriptsBefore) = WholeTemplate(template);
        foreach (var (key, value) in parts)
            if (value is JsonObject) Filled(value, entity, key, null, before[key] as JsonObject);
        var removed = before.Select(static part => part.Key).Where(key => !parts.ContainsKey(key)).ToList();
        var scripts = ScriptDifferences(entity, scriptsBefore, removed);
        AddNames(found, Scene.RemovedKey, removed);
        foreach (var (key, value) in parts)
            if (!before.TryGetPropertyValue(key, out var old)) found[key] = Shortened(entity, key, value!);
            else if (Difference(value, old) is { } difference) found[key] = difference;
        if (scripts.Count > 0) found[Scene.ScriptsKey] = scripts;
        return found;
    }

    /// <summary>What a template's entity holds, to be read only: once for all instances, unless it points at a part of its own file.</summary>
    private (JsonObject Parts, List<(string Type, JsonObject Json, Script? Script)> Scripts) WholeTemplate(EntityId template)
    {
        if (_wholeTemplates.TryGetValue(template, out var known)) return known;
        _hasNamedTemplate = false;
        var whole = (PartsOf(template), ScriptsOf(template));
        if (!_hasNamedTemplate) _wholeTemplates[template] = whole;
        return whole;
    }

    /// <summary>A component the template has not, without the fields that hold their defaults.</summary>
    private JsonNode Shortened(EntityId entity, string key, JsonNode all) =>
        SceneComponents.Named(key) is { } component && component.IsEnabled(World.Entities, entity) is { } on
            ? Filled(Captured(() => component.Write(this, entity, disabled: !on), all: false), entity, key, null) : all.DeepClone();

    private static void AddNames(JsonObject to, string key, IEnumerable<string> names)
    {
        var list = new JsonArray();
        foreach (var name in names) list.Add((JsonNode)name);
        if (list.Count > 0) to[key] = list;
    }

    /// <summary>The fields of <paramref name="value"/> that are other than in <paramref name="old"/>; null for none.</summary>
    private static JsonNode? Difference(JsonNode? value, JsonNode? old)
    {
        if (JsonNode.DeepEquals(value, old)) return null;
        if (value is not JsonObject fields || old is not JsonObject oldFields) return value?.DeepClone();
        var found = new JsonObject();
        foreach (var (key, field) in fields)
        {
            oldFields.TryGetPropertyValue(key, out var oldField);
            // One set to nothing is a difference too, which null stands for.
            if (!JsonNode.DeepEquals(field, oldField)) found[key] = Difference(field, oldField);
        }
        return found.Count > 0 ? found : null;
    }

    /// <summary>Everything an entity's object holds beside its names and scripts, each with every field.</summary>
    private JsonObject PartsOf(EntityId entity)
    {
        var parts = Captured(() =>
        {
            Json.WriteStartObject();
            WriteParts(entity);
            Json.WriteEndObject();
        }, all: true).AsObject();
        foreach (var (key, json) in _kept!.UnknownOf(entity)) parts[key] = Parsed(json);
        return parts;
    }

    private void WriteParts(EntityId entity)
    {
        ListComponents(entity);
        foreach (var (component, _) in _written)
        {
            Json.WritePropertyName(component.Name);
            component.WriteAll(this, entity);
        }
        foreach (var beside in SceneBeside.All) beside.Write(this, entity);
    }

    /// <summary>See <see cref="SceneParts.All"/>. A number no JSON has is left out.</summary>
    internal void WriteAllOf(EntityId entity)
    {
        LookAtWorld();
        var tree = World.Tree;
        var all = new JsonObject();
        if (tree.NameOf(entity) is { } name) all[Scene.NameKey] = name;
        if (!tree.IsEnabled(entity)) all[Scene.EnabledKey] = false;
        AddNames(all, Scene.GroupsKey, tree.GroupsOf(entity).ToArray());
        foreach (var component in SceneComponents.All)
        {
            if (component.IsEnabled(World.Entities, entity) is not { } on) continue;
            var every = Captured(() => component.WriteAll(this, entity), all: true).AsObject();
            var given = Captured(() => component.Write(this, entity, disabled: !on), all: false).AsObject();
            foreach (var nothing in every.Where(field => field.Value is null && !given.ContainsKey(field.Key)).Select(field => field.Key).ToList()) every.Remove(nothing);
            if (every[Scene.EnabledKey]?.GetValue<bool>() == true) every.Remove(Scene.EnabledKey);
            all[component.Name] = every;
        }
        foreach (var beside in SceneBeside.All)
            if (Captured(() => { Json.WriteStartObject(); beside.Write(this, entity); Json.WriteEndObject(); }, all: true)[beside.Key] is { } value) all[beside.Key] = value.DeepClone();
        foreach (var (key, json) in _kept!.UnknownOf(entity)) all[key] = Parsed(json);
        var list = new JsonArray();
        foreach (var script in ScriptsOf(entity)) list.Add((JsonNode)script.Json);
        if (list.Count > 0) all[Scene.ScriptsKey] = list;
        all.WriteTo(Json);
    }

    /// <summary>The scripts that are new or changed. One is known by its type and its number among those of its type, so one that
    /// has not changed is there by its type alone where a later one of its type has.</summary>
    private JsonArray ScriptDifferences(EntityId entity, List<(string Type, JsonObject Json, Script? Script)> before, List<string> removed)
    {
        var scripts = ScriptsOf(entity);
        var said = new List<(string Type, JsonNode Json, bool IsNeeded)>();
        foreach (var (type, all, script) in scripts)
        {
            var place = said.Count(other => other.Type == type);
            var difference = new JsonObject { [Scene.ScriptTypeKey] = type };
            if (before.Where(other => other.Type == type).Select(static other => other.Json).ElementAtOrDefault(place) is not { } old)
            {
                said.Add((type, script is null ? all.DeepClone() : Filled(Captured(() => WriteScript(script), all: false), entity, null, script), true));
                continue;
            }
            if (script is not null) Filled(all, entity, null, script, old);
            foreach (var (key, value) in all)
                if (!old.TryGetPropertyValue(key, out var oldValue) || !JsonNode.DeepEquals(value, oldValue)) difference[key] = value?.DeepClone();
            said.Add((type, difference, difference.Count > 1));
        }
        foreach (var type in before.Select(static script => script.Type).Distinct())
            for (var place = scripts.Count(script => script.Type == type); place < before.Count(script => script.Type == type); place++)
                removed.Add(ScriptPlace.Of(type, place));
        var found = new JsonArray();
        for (var at = 0; at < said.Count; at++)
            if (said.Skip(at).Any(later => later.IsNeeded && later.Type == said[at].Type)) found.Add(said[at].Json);
        return found;
    }

    /// <summary>The entity's scripts a scene can hold, each with every field; no script for one kept as its text.</summary>
    private List<(string Type, JsonObject Json, Script? Script)> ScriptsOf(EntityId entity)
    {
        var found = new List<(string, JsonObject, Script?)>();
        foreach (var script in _scripts?.ListOn(entity) ?? [])
        {
            if (!Writable(script)) continue;
            var all = Captured(() => WriteAllOf(script), all: true).AsObject();
            found.Add((script.ScriptType.EncodedName.ToString(), all, script));
        }
        foreach (var json in _kept!.UnknownScriptsOf(entity))
            if (SceneText.TypeOf(json) is { } type) found.Add((type, Parsed(json).AsObject(), null));
        return found;
    }

    private void WriteAllOf(Script script)
    {
        Json.WriteStartObject();
        Json.WriteString(ScriptTypeKey, script.ScriptType.EncodedName);
        Json.WriteBoolean(EnabledKey, script.Enabled);
        Member(Scene.PauseKey, (long)script.Pause, PauseNames);
        script.ScriptType.WriteAll(this, script);
        if (script is IScriptVariables own) own.WriteVariables(this);
        Json.WriteEndObject();
    }

    /// <summary>Writes the object that <paramref name="write"/> writes, where two of its values are under the word for a switch, with one of them: on where both are.</summary>
    internal void WriteOneSwitch(string key, Action write)
    {
        var (json, text) = (Json, new ArrayBufferWriter<byte>());
        Json = new Utf8JsonWriter(text, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        try
        {
            write();
            Json.Flush();
        }
        finally
        {
            Json = json;
        }
        using var written = JsonDocument.Parse(text.WrittenMemory);
        var fields = written.RootElement.EnumerateObject().ToList();
        json.WriteStartObject();
        json.WriteBoolean(key, fields.Where(field => field.NameEquals(key)).All(field => field.Value.GetBoolean()));
        foreach (var field in fields)
            if (!field.NameEquals(key)) field.WriteTo(json);
        json.WriteEndObject();
    }

    /// <summary>What <paramref name="write"/> writes, apart from the scene; with <paramref name="all"/> fields that hold their
    /// defaults too.</summary>
    private JsonNode Captured(Action write, bool all)
    {
        var (json, writesAll) = (Json, WritesAll);
        var text = new ArrayBufferWriter<byte>();
        (Json, WritesAll) = (new Utf8JsonWriter(text, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), all);
        try
        {
            write();
            Json.Flush();
        }
        finally
        {
            (Json, WritesAll) = (json, writesAll);
        }
        return JsonNode.Parse(text.WrittenSpan)!;
    }

    private static JsonNode Parsed(string json) =>
        JsonNode.Parse(json, documentOptions: HandWrittenJson.Document)!;
}
