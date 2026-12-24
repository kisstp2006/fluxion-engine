// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Renderer2D;

/// <summary>Every component of every engine module, by its name: read, written, its defaults, and what is said of its
/// fields.</summary>
internal static class EngineComponents
{
    public static void Run()
    {
        using var world = new GameWorld();
        foreach (var component in SceneComponents.All)
        {
            var text = SceneParts.Defaults(component.Name);
            using var defaults = JsonDocument.Parse(text);
            Program.Check(defaults.RootElement.EnumerateObject().Select(field => field.Name).SequenceEqual(component.Fields.SelectMany(field => field.Name.Split(", "))),
                          $"{component.Name}'s defaults name each of its fields, in order: {text}");
            var entity = world.Spawn();
            SceneParts.Set(entity, component.Name, "{}");
            var given = SceneParts.Get(entity, component.Name)!;
            SceneParts.Set(entity, component.Name, given);
            Program.Check(SceneParts.Get(entity, component.Name) == given, $"{component.Name} given back what it gave is as it was: {given}");
            FieldByField(world, component, defaults.RootElement, given);
        }
        KeptBesideTheComponent(world);
        Program.Check(Log.ErrorCount + Log.WarningCount == 0, "nothing is wrong with any of them");
    }

    /// <summary>Each field given its default alone changes nothing: a text beside the component is kept though it is empty.
    /// A default no scene may give, such as an endless number or a mesh of none, is written as null.</summary>
    private static void FieldByField(GameWorld world, SceneComponent component, JsonElement defaults, string given)
    {
        foreach (var field in defaults.EnumerateObject())
        {
            if (field.Value.ValueKind == JsonValueKind.Null) continue;
            var entity = world.Spawn();
            var alone = $$"""{"{{field.Name}}":{{field.Value.GetRawText()}}}""";
            SceneParts.Set(entity, component.Name, alone);
            var after = SceneParts.Get(entity, component.Name);
            Program.Check(after == given || after == alone, $"{component.Name}.{field.Name} given its default is as without it: {after}");
        }
    }

    /// <summary>Fields that are not in the component's own value, such as a label's words, are given, refused and taken off
    /// with those that are.</summary>
    private static void KeptBesideTheComponent(GameWorld world)
    {
        foreach (var (name, given, refused) in ((string, string, string)[])
                 [
                     ("Text2D", """{"size":20,"text":"before"}""", """{ "text": "after", "size": "far" }"""),
                     ("Control", """{"tooltip_text":"before"}""", """{ "tooltip_text": "after", "theme": 1 }"""),
                     ("ControlShader", """{"values":{"glow":0.5}}""", """{ "values": { "tint": [1, 0, 0, 1], "glow": "far" } }"""),
                 ])
        {
            var entity = world.Spawn();
            CheckRefused(entity, name, refused);
            Program.Check(SceneParts.Get(entity, name) is null, $"a wrong value puts no {name} on");
            SceneParts.Set(entity, name, "{}");
            Program.Check(SceneParts.Get(entity, name) == "{}", $"and leaves nothing for the next {name}: {SceneParts.Get(entity, name)}");
            SceneParts.Set(entity, name, given);
            CheckRefused(entity, name, refused);
            Program.Check(SceneParts.Get(entity, name) == given, $"a wrong value after right ones changes nothing of a {name}: {SceneParts.Get(entity, name)}");
            SceneParts.Remove(entity, name);
            SceneParts.Set(entity, name, "{}");
            Program.Check(SceneParts.Get(entity, name) == "{}", $"a {name} taken off and given again is at its defaults: {SceneParts.Get(entity, name)}");
        }
        var label = world.Spawn();
        label.SetText("said before it was a label");
        SceneParts.Set(label, "Text2D", "{}");
        Program.Check(SceneParts.Get(label, "Text2D") == "{}", "a component put on starts at its defaults, whatever was kept for the entity");
    }

    private static void CheckRefused(Entity entity, string component, string json)
    {
        try
        {
            SceneParts.Set(entity, component, json);
        }
        catch (SceneException)
        {
            return;
        }
        Program.Check(false, $"{component} is refused {json}");
    }
}
