// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Plugins.Scripting;

/// <summary>Holds a starter's scene against the description of its code, which is all an editor knows of it: what the scene names has to be
/// there under that name, and to be explained to who changes it.</summary>
static class SceneAndCode
{
    private const string Scripts = "scripts", Connections = "connections", TypeKey = "type";
    private static readonly string[] OwnKeys = [TypeKey, "enabled", "pause"];

    /// <summary>What does not fit, each in a sentence; none for a good starter.</summary>
    public static List<string> Faults(string sceneFile, CodeDescription code)
    {
        var faults = new List<string>();
        using var scene = JsonDocument.Parse(File.ReadAllText(sceneFile));
        var entities = scene.RootElement.GetProperty("entities").EnumerateArray().ToDictionary(entity => entity.GetProperty("uuid").GetString()!);
        var used = new HashSet<string>();
        foreach (var entity in entities.Values)
        {
            foreach (var script in ScriptsOf(entity))
            {
                var name = script.GetProperty(TypeKey).GetString()!;
                used.Add(name);
                if (PartOf(name) is not { IsScript: true, CanCreate: true } part)
                {
                    faults.Add($"no script is called {name}");
                    continue;
                }
                foreach (var field in script.EnumerateObject().Where(field => !OwnKeys.Contains(field.Name)))
                {
                    if (part.Fields.FirstOrDefault(known => known.Key == field.Name) is not { } known) faults.Add($"{name} has no field {field.Name}");
                    else if (known.Shape == FieldShape.Entity) CheckLink(name, known, field.Value.GetString()!);
                }
                // A link that is left empty in the scene is one the person would have to find out about.
                foreach (var link in part.Fields.Where(field => field.Shape == FieldShape.Entity && !script.TryGetProperty(field.Key, out _)))
                    faults.Add($"{name}.{link.Key} points at nothing");
            }
            if (entity.TryGetProperty(Connections, out var connections))
                foreach (var connection in connections.EnumerateArray()) CheckConnection(entity, connection);
        }
        foreach (var part in code.Parts.Where(part => part is { IsScript: true, OfTheGame: true }))
        {
            if (!used.Contains(part.Name)) faults.Add($"{part.Name} is on nothing in the scene");
            if (string.IsNullOrEmpty(part.Doc)) faults.Add($"{part.Name} does not say what it does");
        }
        return faults;

        PartDescription? PartOf(string name) => code.Parts.FirstOrDefault(part => part.Name == name);

        void CheckLink(string script, FieldDescription field, string uuid)
        {
            if (!entities.TryGetValue(uuid, out var target)) faults.Add($"{script}.{field.Key} points at what is not in the scene");
            else if (field.Hints.TryGetValue("pointsAt", out var part) && !PartsOn(target).Contains(part)) faults.Add($"{script}.{field.Key} points at a thing without a {part}");
        }

        void CheckConnection(JsonElement sender, JsonElement connection)
        {
            var (on, call) = (connection.GetProperty("on").GetString()!, connection.GetProperty("call").GetString()!);
            var message = PartsOn(sender).Select(PartOf).SelectMany(part => part?.Sends ?? []).FirstOrDefault(sent => sent.Name == on);
            if (message is null) faults.Add($"nothing on the sender sends {on}");
            var target = connection.TryGetProperty("to", out var to) ? entities.GetValueOrDefault(to.GetString()!) : sender;
            var (partName, method) = (call[..call.LastIndexOf('.')], call[(call.LastIndexOf('.') + 1)..]);
            if (target.ValueKind != JsonValueKind.Object || !PartsOn(target).Contains(partName)) faults.Add($"{on} calls a thing without a {partName}");
            else if (PartOf(partName)?.Answers.FirstOrDefault(answer => answer.Name == method) is not { } answer) faults.Add($"{partName} has no {method} that may be connected");
            else
                foreach (var parameter in answer.Parameters)
                    if (!connection.TryGetProperty("with", out var with) || !with.TryGetProperty(parameter.Key, out var given)) faults.Add($"{call} is not given its {parameter.Key}");
                    else if (given.ValueKind == JsonValueKind.Object && given.TryGetProperty("from", out var from) && message?.Fields.Any(field => field.Key == from.GetString()) != true)
                        faults.Add($"{on} has no {from}");
        }
    }

    private static IEnumerable<JsonElement> ScriptsOf(JsonElement entity) => entity.TryGetProperty(Scripts, out var scripts) ? scripts.EnumerateArray() : [];

    /// <summary>The components and scripts on it, by the names a scene gives them.</summary>
    private static HashSet<string> PartsOn(JsonElement entity) =>
        [.. entity.EnumerateObject().Select(key => key.Name), .. ScriptsOf(entity).Select(script => script.GetProperty(TypeKey).GetString()!)];
}
