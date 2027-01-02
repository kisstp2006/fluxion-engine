// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Plugins.Scripting;

/// <summary>Holds a starter's scenes against the description of its code and against its graphs, which is all an editor knows of them: what
/// they name has to be there under that name, and to be explained to who changes it.</summary>
static class SceneAndCode
{
    private const string Scripts = "scripts", Connections = "connections", Instance = "instance", TypeKey = "type", IdEnding = ".uid", AnyEntity = "Entity";
    private const string GraphKey = "graph", GraphFiles = "*.fxgraph", ThingType = "fx_scripting_handle";
    private static readonly string[] OwnKeys = [TypeKey, "enabled", "pause", GraphKey];

    /// <summary>What does not fit, each in a sentence; none for a good starter.</summary>
    /// <param name="sceneFolder">All its scenes: one stands in another as an instance.</param>
    /// <param name="scriptFolder">Where its scripts and graphs are.</param>
    /// <param name="pluginFolder">Where the project's own plugins are: a scene may have an instance of one of theirs.</param>
    public static List<string> Faults(string sceneFolder, string scriptFolder, CodeDescription code, string? pluginFolder = null)
    {
        var faults = new List<string>();
        var used = new HashSet<string>();
        var graphs = Directory.GetFiles(scriptFolder, GraphFiles, SearchOption.AllDirectories).ToDictionary(file => File.ReadAllText(file + IdEnding).Trim(), GraphOf);
        var scenes = Directory.GetFiles(sceneFolder, "*.json", SearchOption.AllDirectories).Concat(ScenesIn(pluginFolder)).ToDictionary(file => file, EntitiesOf);
        var byId = scenes.Where(scene => File.Exists(scene.Key + IdEnding)).ToDictionary(scene => File.ReadAllText(scene.Key + IdEnding).Trim(), scene => scene.Value);
        foreach (var (file, entities) in scenes)
        {
            var before = faults.Count;
            CheckScene(entities);
            for (var index = before; index < faults.Count; index++) faults[index] = $"{Path.GetRelativePath(sceneFolder, file)}: {faults[index]}";
        }
        foreach (var part in code.Parts.Where(part => part is { IsScript: true, OfTheGame: true }))
        {
            if (!used.Contains(part.Name)) faults.Add($"{part.Name} is on nothing in a scene");
            if (string.IsNullOrEmpty(part.Doc)) faults.Add($"{part.Name} does not say what it does");
        }
        foreach (var graph in graphs.Values)
        {
            if (!used.Contains(graph.Name)) faults.Add($"{graph.Name} is on nothing in a scene");
            if (string.IsNullOrEmpty(graph.Doc)) faults.Add($"{graph.Name} does not say what it does");
        }
        return faults;

        void CheckScene(Dictionary<string, JsonElement> entities)
        {
            foreach (var entity in entities.Values)
            {
                foreach (var script in ScriptsOf(entity))
                {
                    var name = script.GetProperty(TypeKey).GetString()!;
                    if (PartOf(name) is not { IsScript: true, CanCreate: true } part)
                    {
                        faults.Add($"no script is called {name}");
                        continue;
                    }
                    var fields = part.Fields;
                    if (script.TryGetProperty(GraphKey, out var id))
                    {
                        if (!graphs.TryGetValue(id.GetString()!, out var graph))
                        {
                            faults.Add($"no graph has the id {id}");
                            continue;
                        }
                        (name, fields) = (graph.Name, graph.Fields);
                    }
                    used.Add(name);
                    foreach (var field in script.EnumerateObject().Where(field => !OwnKeys.Contains(field.Name)))
                    {
                        if (fields.FirstOrDefault(known => known.Key == field.Name) is not { } known) faults.Add($"{name} has no field {field.Name}");
                        else if (known.Shape == FieldShape.Entity) CheckLink(entities, name, known, field.Value.GetString()!);
                    }
                    // A link that is left empty is one the person would have to find out about, unless it says what happens then.
                    foreach (var link in fields.Where(field => field.Shape == FieldShape.Entity && !SaysWhatNoneDoes(field) && !IsSet(entity, script, field.Key)))
                        faults.Add($"{name}.{link.Key} points at nothing, and does not say what it does with none");
                }
                if (entity.TryGetProperty(Instance, out var source) && !byId.ContainsKey(source.GetString()!)) faults.Add($"no scene has the id {source}");
                if (entity.TryGetProperty(Connections, out var connections))
                    foreach (var connection in connections.EnumerateArray()) CheckConnection(entities, entity, connection);
            }
        }

        PartDescription? PartOf(string name) => code.Parts.FirstOrDefault(part => part.Name == name);

        // In the scene itself, in the one that it is an instance of, or in all scenes that have an instance of the entity's own.
        bool IsSet(JsonElement entity, JsonElement script, string field)
        {
            if (Gives(entity, script, field)) return true;
            if (entity.TryGetProperty(Instance, out var source)) return byId.TryGetValue(source.GetString()!, out var inside) && Gives(RootOf(inside), script, field);
            var own = byId.FirstOrDefault(scene => RootOf(scene.Value).GetProperty("uuid").ValueEquals(entity.GetProperty("uuid").GetString())).Key;
            var instances = scenes.Values.SelectMany(scene => scene.Values).Where(each => own is not null && each.TryGetProperty(Instance, out var of) && of.GetString() == own).ToArray();
            return instances.Length > 0 && instances.All(instance => Gives(instance, script, field));
        }

        // The components and scripts on it, by the names a scene gives them. An instance has those of the scene it is of too.
        HashSet<string> PartsOn(JsonElement entity) =>
        [
            .. entity.EnumerateObject().Select(key => key.Name), .. ScriptsOf(entity).Select(script => script.GetProperty(TypeKey).GetString()!),
            .. entity.TryGetProperty(Instance, out var source) && byId.TryGetValue(source.GetString()!, out var inside) ? PartsOn(RootOf(inside)) : [],
        ];

        void CheckLink(Dictionary<string, JsonElement> entities, string script, FieldDescription field, string uuid)
        {
            if (!entities.TryGetValue(uuid, out var target)) faults.Add($"{script}.{field.Key} points at what is not in the scene");
            else if (field.Hints.TryGetValue("pointsAt", out var part) && !PartsOn(target).Contains(part)) faults.Add($"{script}.{field.Key} points at a thing without a {part}");
        }

        void CheckConnection(Dictionary<string, JsonElement> entities, JsonElement sender, JsonElement connection)
        {
            var (on, call) = (connection.GetProperty("on").GetString()!, connection.GetProperty("call").GetString()!);
            var message = PartsOn(sender).Select(PartOf).SelectMany(part => part?.Sends ?? []).FirstOrDefault(sent => sent.Name == on);
            if (message is null) faults.Add($"nothing on the sender sends {on}");
            var target = connection.TryGetProperty("to", out var to) ? entities.GetValueOrDefault(to.GetString()!) : sender;
            var (partName, method) = (call[..call.LastIndexOf('.')], call[(call.LastIndexOf('.') + 1)..]);
            // Some things any entity does, whatever is on it.
            var answers = partName == AnyEntity ? code.EntityAnswers : PartOf(partName)?.Answers;
            if (target.ValueKind != JsonValueKind.Object || partName != AnyEntity && !PartsOn(target).Contains(partName)) faults.Add($"{on} calls a thing without a {partName}");
            else if (answers?.FirstOrDefault(answer => answer.Name == method) is not { } answer) faults.Add($"{partName} has no {method} that may be connected");
            else
                foreach (var parameter in answer.Parameters)
                    if (!connection.TryGetProperty("with", out var with) || !with.TryGetProperty(parameter.Key, out var given))
                    {
                        // One with a value of its own need not be given.
                        if (parameter.Default is null) faults.Add($"{call} is not given its {parameter.Key}");
                    }
                    else if (given.ValueKind == JsonValueKind.Object && given.TryGetProperty("from", out var from) && message?.Fields.Any(field => field.Key == from.GetString()) != true)
                        faults.Add($"{on} has no {from}");
        }
    }

    /// <summary>A plugin has other files of JSON too: its description, its words.</summary>
    private static IEnumerable<string> ScenesIn(string? folder) => !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Where(static file =>
    {
        using var read = JsonDocument.Parse(File.ReadAllText(file));
        return read.RootElement.ValueKind == JsonValueKind.Object && read.RootElement.TryGetProperty("entities", out _);
    });

    private static Dictionary<string, JsonElement> EntitiesOf(string sceneFile)
    {
        using var scene = JsonDocument.Parse(File.ReadAllText(sceneFile));
        return scene.RootElement.GetProperty("entities").EnumerateArray().ToDictionary(entity => entity.GetProperty("uuid").GetString()!, entity => entity.Clone());
    }

    private static JsonElement RootOf(Dictionary<string, JsonElement> scene) => scene.Values.First(each => !each.TryGetProperty("parent", out _));

    private static bool Gives(JsonElement entity, JsonElement script, string field) =>
        ScriptsOf(entity).Any(each => new[] { TypeKey, GraphKey }.All(key => Said(each, key) == Said(script, key)) && each.TryGetProperty(field, out _));

    private static string? Said(JsonElement holder, string key) => holder.TryGetProperty(key, out var said) ? said.GetString() : null;

    /// <summary>A graph as a scene knows it: its file's name, and as fields the variables that it shows.</summary>
    private static (string Name, string? Doc, FieldDescription[] Fields) GraphOf(string file)
    {
        using var graph = JsonDocument.Parse(File.ReadAllText(file));
        var fields = graph.RootElement.GetProperty("variables").EnumerateArray().Where(variable => variable.TryGetProperty("exported", out var shown) && shown.GetBoolean()).Select(variable =>
        {
            var (name, type) = (Said(variable, "name")!, Said(variable, "type")!);
            var hints = variable.TryGetProperty("hints", out var given) ? given.EnumerateObject().ToDictionary(hint => hint.Name, hint => hint.Value.ToString()) : [];
            return new FieldDescription(name, name, type == ThingType ? FieldShape.Entity : FieldShape.Other, type, Default: null, Said(variable, "doc"), Choices: [], hints, FormerNames: [], Fields: [], Item: null);
        });
        return (Path.GetFileName(file), Said(graph.RootElement, "doc"), [.. fields]);
    }

    private static bool SaysWhatNoneDoes(FieldDescription link) => link.Doc?.Contains("With none", StringComparison.Ordinal) == true;

    private static IEnumerable<JsonElement> ScriptsOf(JsonElement entity) => entity.TryGetProperty(Scripts, out var scripts) ? scripts.EnumerateArray() : [];
}
